using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Steamworks;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 실행 인자로 켜는 2PC 자동 테스트 모드 (S-801). 개발 빌드에서만 동작한다.
/// 기존 SteamLobby 진입점으로 방 만들기·초대·참가·준비·시작을 클릭 없이 진행하고,
/// 단계마다 [AUTOTEST] 줄을 남긴 뒤 DONE PASS|FAIL로 끝나면 게임을 종료한다.
/// 시나리오는 빌드 옆 AutoTest/&lt;이름&gt;.json이다. 입력 재생은 S-402에서 연결한다.
/// </summary>
public class AutoTestRunner : MonoBehaviour
{
    private const string SCENARIO_FOLDER = "AutoTest";
    private const string IN_GAME_SCENE = "InGameScene";
    private const int PLAYER_COUNT = 2;

    private const double STEAM_TIMEOUT_SECONDS = 60;
    private const double PEER_FIND_TIMEOUT_SECONDS = 30;
    private const double LOBBY_DATA_REQUEST_INTERVAL_SECONDS = 1;
    private const double CREATE_TIMEOUT_SECONDS = 40;
    private const double PEER_WAIT_TIMEOUT_SECONDS = 180;
    private const double JOIN_TIMEOUT_SECONDS = 60;
    private const double READY_TIMEOUT_SECONDS = 60;
    private const double START_TIMEOUT_SECONDS = 60;
    private const float QUIT_DELAY_SECONDS = 3f;

    private readonly AutoTestStepTimer timer = new AutoTestStepTimer();
    private AutoTestArgs args;
    private SteamLobby steamLobby;
    private LobbyFailure? lobbyFailure;
    private CSteamID peer;
    private string peerFailReason;
    private CSteamID peerLobby;
    private double nextLobbyDataRequest;
    private string pendingException;
    private bool sceneLoadCompleted;
    private bool sceneLoadTimedOutClients;
    private bool finished;

    private static double Now => Time.realtimeSinceStartupAsDouble;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        var parsed = AutoTestArgs.Parse(Environment.GetCommandLineArgs(), Debug.isDebugBuild);
        foreach (string warning in parsed.Warnings)
            Debug.LogWarning(AutoTestLog.Line("WARN", warning));

        if (!parsed.Enabled)
            return;

        var runnerObject = new GameObject(nameof(AutoTestRunner));
        DontDestroyOnLoad(runnerObject);
        runnerObject.AddComponent<AutoTestRunner>().args = parsed;
    }

    private void Awake()
    {
        Application.logMessageReceived += OnLogMessageReceived;
    }

    private IEnumerator Start()
    {
        Log("START", $"role={args.Role.ToString().ToLowerInvariant()} scenario={args.Scenario}");
        if (!TryLoadScenario(out AutoTestScenario scenario, out string error))
        {
            Finish(false, $"scenario {error}");
            yield break;
        }

        Log("STEP", $"scenario {scenario.Name} inputs={scenario.InputsFor(args.Role).Count}");
        yield return args.Role == AutoTestRole.Host ? RunHost() : RunGuest();
    }

    private void Update()
    {
        // 처리하지 못한 예외로 단계 코루틴이 멈추면 DONE 없이 남지 않도록 FAIL로 끝낸다.
        if (pendingException != null)
            Finish(false, $"exception {pendingException}");
    }

    private void OnDestroy()
    {
        Application.logMessageReceived -= OnLogMessageReceived;
        if (steamLobby != null)
            steamLobby.OnLobbyFailed -= OnLobbyFailed;
    }

    private void OnLogMessageReceived(string message, string stackTrace, LogType type)
    {
        if (type == LogType.Exception && pendingException == null)
            pendingException = message;
    }

    private IEnumerator RunHost()
    {
        yield return PrepareSteamAndPeer();
        if (finished) yield break;

        steamLobby.CreateLobby();
        yield return Wait("create", CREATE_TIMEOUT_SECONDS, () => steamLobby.IsInLobby && NetworkManager.Singleton.IsServer);
        if (finished) yield break;

        steamLobby.SendInvite(peer);
        yield return Wait("guest", PEER_WAIT_TIMEOUT_SECONDS, () => LobbyPlayers().Count >= PLAYER_COUNT && LobbyMemberCount() >= PLAYER_COUNT);
        if (finished) yield break;

        LogLobbyState();
        yield return Ready();
        if (finished) yield break;

        var sceneManager = NetworkManager.Singleton.SceneManager;
        sceneManager.OnLoadEventCompleted += OnLoadEventCompleted;
        steamLobby.StartGame();
        yield return Wait("start", START_TIMEOUT_SECONDS, () => sceneLoadCompleted);
        sceneManager.OnLoadEventCompleted -= OnLoadEventCompleted;
        if (finished) yield break;

        if (sceneLoadTimedOutClients)
        {
            Finish(false, "start client-timeout");
            yield break;
        }

        yield return LogInGameStateAndFinish();
    }

    private IEnumerator RunGuest()
    {
        yield return PrepareSteamAndPeer();
        if (finished) yield break;

        yield return Wait("find-lobby", PEER_WAIT_TIMEOUT_SECONDS, TryFindPeerLobby);
        if (finished) yield break;

        steamLobby.JoinLobby(peerLobby);
        yield return Wait("join", JOIN_TIMEOUT_SECONDS, () =>
            steamLobby.IsInLobby && NetworkManager.Singleton.IsConnectedClient &&
            LocalLobbyPlayer() != null && LobbyPlayers().Count >= PLAYER_COUNT && LobbyMemberCount() >= PLAYER_COUNT);
        if (finished) yield break;

        LogLobbyState();
        yield return Ready();
        if (finished) yield break;

        yield return Wait("start", START_TIMEOUT_SECONDS, () => SceneManager.GetActiveScene().name == IN_GAME_SCENE);
        if (finished) yield break;

        yield return LogInGameStateAndFinish();
    }

    private IEnumerator PrepareSteamAndPeer()
    {
        yield return Wait("steam", STEAM_TIMEOUT_SECONDS, () =>
            FindSteamLobby() != null && SteamBootstrap.IsSteamInitialized && SteamUser.BLoggedOn());
        if (finished) yield break;

        steamLobby.OnLobbyFailed += OnLobbyFailed;

        // 로그인 직후에는 친구 이름이 아직 오지 않았을 수 있어 제한 시간 동안 다시 찾는다.
        yield return Wait("peer", PEER_FIND_TIMEOUT_SECONDS, TryFindPeer, () => $"peer {peerFailReason}");
    }

    private bool TryFindPeer()
    {
        int count = SteamFriends.GetFriendCount(EFriendFlags.k_EFriendFlagImmediate);
        var friends = new List<AutoTestFriend>();
        for (int i = 0; i < count; i++)
        {
            CSteamID id = SteamFriends.GetFriendByIndex(i, EFriendFlags.k_EFriendFlagImmediate);
            friends.Add(new AutoTestFriend(id.m_SteamID, SteamFriends.GetFriendPersonaName(id)));
        }

        if (!AutoTestPeerFinder.TryFind(friends, args.Peer, out ulong peerId, out peerFailReason))
            return false;

        peer = new CSteamID(peerId);
        return true;
    }

    private IEnumerator Ready()
    {
        LobbyPlayer local = LocalLobbyPlayer();
        if (local != null && !local.isReady.Value)
            local.ToggleReady();

        yield return Wait("ready", READY_TIMEOUT_SECONDS, () =>
        {
            List<LobbyPlayer> players = LobbyPlayers();
            return players.Count >= PLAYER_COUNT && players.All(player => player.isReady.Value);
        });
        if (finished) yield break;

        Log(AutoTestLog.STATE, $"ready count={LobbyPlayers().Count}");
    }

    private IEnumerator LogInGameStateAndFinish()
    {
        // 씬의 Start가 레일을 정한 뒤에 읽는다.
        yield return null;

        var coop = FindFirstObjectByType<CoopController>();
        if (coop == null)
        {
            Finish(false, "ingame no-controller");
            yield break;
        }

        Log(AutoTestLog.STATE,
            $"ingame scene={SceneManager.GetActiveScene().name} p1Lane={coop.Player1Lane} p2Lane={coop.Player2Lane} merged={coop.IsMerged.ToString().ToLowerInvariant()}");
        Finish(true, null);
    }

    /// <summary>
    /// 조건이 될 때까지 기다린다. 로비 실패나 시간 초과면 FAIL로 끝낸다.
    /// 시간 초과 사유는 timeoutReason이 있으면 그 값, 없으면 <c>timeout 단계</c>다.
    /// </summary>
    private IEnumerator Wait(string step, double timeoutSeconds, Func<bool> done, Func<string> timeoutReason = null)
    {
        timer.Begin(step, Now, timeoutSeconds);
        Log("STEP", step);
        while (!finished && !done())
        {
            if (lobbyFailure.HasValue)
            {
                Finish(false, $"lobby {lobbyFailure.Value}");
                yield break;
            }

            if (timer.IsTimedOut(Now))
            {
                Finish(false, timeoutReason != null ? timeoutReason() : $"timeout {step}");
                yield break;
            }

            yield return null;
        }
    }

    private bool TryLoadScenario(out AutoTestScenario scenario, out string error)
    {
        string folder = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? string.Empty, SCENARIO_FOLDER);
        string path = Path.Combine(folder, args.Scenario + ".json");
        if (!File.Exists(path))
        {
            scenario = null;
            error = "not-found";
            return false;
        }

        string json;
        try
        {
            json = File.ReadAllText(path);
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
        {
            scenario = null;
            error = $"unreadable {e.GetType().Name}";
            return false;
        }

        return AutoTestScenario.TryParse(json, out scenario, out error);
    }

    private SteamLobby FindSteamLobby()
    {
        if (steamLobby == null)
            steamLobby = FindFirstObjectByType<SteamLobby>();
        return steamLobby;
    }

    /// <summary>
    /// 상대가 연 로비를 친구 게임 정보에서 찾는다. 로비 ID는 호스트가 로비 데이터(호스트 Steam ID)를 쓰기 전에
    /// 보일 수 있으므로, 그 값이 보일 때까지 로비 데이터를 다시 요청하며 기다린다.
    /// </summary>
    private bool TryFindPeerLobby()
    {
        if (!SteamFriends.GetFriendGamePlayed(peer, out FriendGameInfo_t game) ||
            game.m_gameID.AppID() != SteamUtils.GetAppID() || !game.m_steamIDLobby.IsValid())
            return false;

        if (!string.IsNullOrEmpty(SteamMatchmaking.GetLobbyData(game.m_steamIDLobby, SteamLobby.HOST_STEAM_ID_KEY)))
        {
            peerLobby = game.m_steamIDLobby;
            return true;
        }

        if (Now >= nextLobbyDataRequest)
        {
            SteamMatchmaking.RequestLobbyData(game.m_steamIDLobby);
            nextLobbyDataRequest = Now + LOBBY_DATA_REQUEST_INTERVAL_SECONDS;
        }

        return false;
    }

    private static List<LobbyPlayer> LobbyPlayers()
    {
        var manager = NetworkManager.Singleton;
        if (manager == null || manager.SpawnManager == null)
            return new List<LobbyPlayer>();

        return manager.SpawnManager.SpawnedObjectsList
            .Select(networkObject => networkObject.GetComponent<LobbyPlayer>())
            .Where(player => player != null)
            .ToList();
    }

    private static LobbyPlayer LocalLobbyPlayer()
    {
        var manager = NetworkManager.Singleton;
        NetworkObject local = manager != null && manager.SpawnManager != null ? manager.SpawnManager.GetLocalPlayerObject() : null;
        return local != null ? local.GetComponent<LobbyPlayer>() : null;
    }

    /// <summary>Steam 로비 멤버 수. NGO 접속과 Steam 멤버 갱신은 순서가 정해져 있지 않아 둘 다 기다린다.</summary>
    private int LobbyMemberCount()
    {
        return steamLobby.IsInLobby ? SteamMatchmaking.GetNumLobbyMembers(steamLobby.CurrentLobbyId) : 0;
    }

    private void LogLobbyState()
    {
        Log(AutoTestLog.STATE, $"lobby id={steamLobby.CurrentLobbyId.m_SteamID} members={LobbyMemberCount()}");
    }

    private void OnLobbyFailed(LobbyFailure failure)
    {
        lobbyFailure = failure;
    }

    private void OnLoadEventCompleted(string sceneName, LoadSceneMode loadSceneMode, List<ulong> clientsCompleted, List<ulong> clientsTimedOut)
    {
        if (sceneName != IN_GAME_SCENE)
            return;

        sceneLoadTimedOutClients = clientsTimedOut.Count > 0;
        sceneLoadCompleted = true;
    }

    private void Finish(bool passed, string reason)
    {
        if (finished)
            return;

        finished = true;
        Log("DONE", passed ? "PASS" : $"FAIL {reason}");
        StartCoroutine(QuitAfterDelay());
    }

    private static IEnumerator QuitAfterDelay()
    {
        // 상대가 마지막 메시지를 받을 시간을 둔다.
        yield return new WaitForSecondsRealtime(QUIT_DELAY_SECONDS);
        Application.Quit();
    }

    private static void Log(string kind, string detail)
    {
        Debug.Log(AutoTestLog.Line(kind, detail));
    }
}
