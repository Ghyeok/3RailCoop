using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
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
/// 시나리오는 빌드 옆 AutoTest/&lt;이름&gt;.json이다. 인게임에서는 시도마다 자기 플레이어 입력을 출발 시각 기준으로
/// 온라인 입력 경로에 넣고, 호스트가 판정한 레일·스테이지 상태(S-402)와 사망·암살 기록(S-601)을 STATE 줄로 남긴다.
/// 판(rounds)이 남았으면 호스트가 대기방으로 돌아가고 두 PC가 대기방·준비 해제를 STATE 줄로 남긴 뒤 다시 시작한다 (S-702).
/// 인게임 중 연결이 끊기면 남은 쪽은 돌아간 화면을 STEP 줄로 남기고 DONE FAIL disconnected로 끝나며, 화면을 확인하도록 종료하지 않는다.
/// </summary>
public class AutoTestRunner : MonoBehaviour
{
    private const string SCENARIO_FOLDER = "AutoTest";
    private const string IN_GAME_SCENE = InGameSceneFlow.IN_GAME_SCENE;
    private const int PLAYER_COUNT = 2;

    private const double STEAM_TIMEOUT_SECONDS = 60;
    private const double PEER_FIND_TIMEOUT_SECONDS = 30;
    private const double LOBBY_DATA_REQUEST_INTERVAL_SECONDS = 1;
    private const double CREATE_TIMEOUT_SECONDS = 40;
    private const double PEER_WAIT_TIMEOUT_SECONDS = 180;
    private const double JOIN_TIMEOUT_SECONDS = 60;
    private const double READY_TIMEOUT_SECONDS = 60;
    private const double START_TIMEOUT_SECONDS = 60;
    private const double ATTEMPT_START_TIMEOUT_SECONDS = 60;
    private const double PLAY_TIMEOUT_SECONDS = 300;
    private const double ROOM_TIMEOUT_SECONDS = 30;
    private const double DISCONNECT_RETURN_TIMEOUT_SECONDS = 15;
    private const float RETRY_DELAY_SECONDS = 1f;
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
    private AutoTestScenario scenario;
    private InGameNetwork inGameNetwork;
    private StageController stage;
    private string inGameFailure;
    private readonly Dictionary<int, double> attemptStartTimes = new Dictionary<int, double>();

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
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    /// <summary>
    /// 인게임 씬의 Awake 직후(Start·Update 전)에 STATE 줄 이벤트를 구독한다. 첫 시도는 게스트 준비 직후에 시작될 수 있어
    /// 단계 진행을 기다리지 않는다 (S-402). 판마다 새로 불린 인게임 씬을 구독한다 (S-702).
    /// </summary>
    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != IN_GAME_SCENE)
            return;

        UnsubscribeInGame();
        inGameNetwork = null;
        attemptStartTimes.Clear();

        // 레일은 CoopController.Awake에서 시작 레일로 정해진다. 시도 STATE 줄보다 먼저 남긴다.
        var coop = FindFirstObjectByType<CoopController>();
        if (coop != null)
        {
            Log(AutoTestLog.STATE,
                $"ingame scene={scene.name} p1Lane={coop.Player1Lane} p2Lane={coop.Player2Lane} merged={coop.IsMerged.ToString().ToLowerInvariant()}");
        }

        inGameNetwork = FindFirstObjectByType<InGameNetwork>();
        if (inGameNetwork != null)
            SubscribeInGame();
    }

    private IEnumerator Start()
    {
        Log("START", $"role={args.Role.ToString().ToLowerInvariant()} scenario={args.Scenario}");
        if (!TryLoadScenario(out scenario, out string error))
        {
            Finish(false, $"scenario {error}");
            yield break;
        }

        // 시도마다 넣을 입력 수(시도를 지정한 입력이 있으면 시도마다 다르다, S-601).
        string inputCounts = string.Join(",", Enumerable.Range(1, scenario.Attempts).Select(n => scenario.InputsFor(args.Role, n).Count));
        Log("STEP", $"scenario {scenario.Name} inputs={inputCounts} attempts={scenario.Attempts} rounds={scenario.Rounds}");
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
        SceneManager.sceneLoaded -= OnSceneLoaded;
        if (steamLobby != null)
            steamLobby.OnLobbyFailed -= OnLobbyFailed;
        UnsubscribeInGame();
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
        for (int round = 1; round <= scenario.Rounds; round++)
        {
            if (round > 1)
            {
                yield return WaitForRoom(round - 1);
                if (finished) yield break;
            }

            yield return Ready();
            if (finished) yield break;

            // 첫 시도는 게스트 준비 직후에 시작될 수 있으므로 인게임 씬을 불러오기 전에 패턴 순서·시드를 정해 둔다 (S-402).
            InGameNetwork.SetPatternOverrideForNextInGame(scenario.PatternOrder, scenario.Seed);

            sceneLoadCompleted = false;
            sceneLoadTimedOutClients = false;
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

            yield return RunInGame();
            if (finished) yield break;

            // 판이 남았으면 게임 오버·클리어 화면에서 Esc와 같은 경로로 두 PC를 대기방으로 돌린다 (S-702).
            if (round < scenario.Rounds)
            {
                yield return new WaitForSecondsRealtime(RETRY_DELAY_SECONDS);
                if (finished) yield break;

                // 기다리는 동안 끊겼으면 복귀 요청은 거절되므로 끊김 경로로 끝낸다.
                if (inGameFailure != null)
                {
                    yield return FinishInGameFailure();
                    yield break;
                }

                if (!stage.RequestReturnToRoom())
                {
                    Finish(false, $"return-room refused state={stage.State}");
                    yield break;
                }
            }
        }

        Finish(true, null);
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
        for (int round = 1; round <= scenario.Rounds; round++)
        {
            if (round > 1)
            {
                yield return WaitForRoom(round - 1);
                if (finished) yield break;
            }

            yield return Ready();
            if (finished) yield break;

            yield return Wait("start", START_TIMEOUT_SECONDS, () => SceneManager.GetActiveScene().name == IN_GAME_SCENE);
            if (finished) yield break;

            yield return RunInGame();
            if (finished) yield break;
        }

        Finish(true, null);
    }

    /// <summary>
    /// 두 플레이어의 준비가 해제되고, 인게임 씬이 내려가 대기방 화면이 열릴 때까지 기다린다 (S-702).
    /// 준비 해제는 처음 본 순간의 상태를 남긴다. 먼저 돌아온 쪽이 다시 준비해도 늦게 돌아온 쪽이 기다리지 않게 하기 위해서다.
    /// 두 PC가 같은 줄을 남긴다(준비 상태는 NGO 클라이언트 번호 순서).
    /// </summary>
    private IEnumerator WaitForRoom(int round)
    {
        string clearedReady = null;
        yield return Wait("room", ROOM_TIMEOUT_SECONDS, () =>
        {
            List<LobbyPlayer> players = LobbyPlayers();
            if (clearedReady == null && players.Count >= PLAYER_COUNT && players.All(player => !player.isReady.Value))
                clearedReady = ReadyStates(players);

            return clearedReady != null && !SceneManager.GetSceneByName(IN_GAME_SCENE).isLoaded && IsWaitingRoomOpen() &&
                players.Count >= PLAYER_COUNT && LobbyMemberCount() >= PLAYER_COUNT;
        });
        if (finished) yield break;

        Log(AutoTestLog.STATE, $"room n={round} members={LobbyMemberCount()} ready={clearedReady}");
    }

    private static string ReadyStates(List<LobbyPlayer> players)
    {
        return string.Join(",", players.OrderBy(player => player.OwnerClientId)
            .Select(player => player.isReady.Value.ToString().ToLowerInvariant()));
    }

    private static bool IsWaitingRoomOpen()
    {
        var canvas = FindFirstObjectByType<UI_LobbyCanvas>();
        return canvas != null && canvas.IsWaitingRoomOpen;
    }

    /// <summary>
    /// 인게임 중 연결이 끊겼을 때: 남은 쪽이 돌아간 화면(호스트 대기방, 게스트 메인 메뉴)을 STEP 줄로 남기고 DONE FAIL로 끝낸다.
    /// 사람이 돌아간 화면과 팝업을 확인하도록 게임은 종료하지 않는다 (S-702, D-027).
    /// </summary>
    private IEnumerator FinishInGameFailure()
    {
        yield return LogReturnAfterDisconnect();
        Finish(false, inGameFailure, quit: false);
    }

    /// <summary>인게임 씬이 내려가고 로비 캔버스가 다시 켜질 때까지 기다린 뒤, 열린 화면을 남긴다.</summary>
    private IEnumerator LogReturnAfterDisconnect()
    {
        double deadline = Now + DISCONNECT_RETURN_TIMEOUT_SECONDS;
        UI_LobbyCanvas canvas = null;
        while (Now < deadline)
        {
            canvas = SceneManager.GetSceneByName(IN_GAME_SCENE).isLoaded ? null : FindFirstObjectByType<UI_LobbyCanvas>();
            if (canvas != null) break;
            yield return null;
        }

        string screen = canvas == null ? "timeout" : canvas.IsWaitingRoomOpen ? "room" : "menu";
        Log("STEP", $"returned screen={screen} inLobby={steamLobby.IsInLobby.ToString().ToLowerInvariant()} players={LobbyPlayers().Count}");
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

    /// <summary>
    /// 인게임에서 시나리오의 시도를 차례로 진행한다 (S-402). 시도마다 출발을 기다려 자기 플레이어 입력을 출발 시각 기준으로
    /// 온라인 입력 경로에 넣고, 게임 오버·클리어 화면이 되면 다음 시도로 간다. 호스트는 1초 뒤 재시도한다.
    /// </summary>
    private IEnumerator RunInGame()
    {
        // 씬의 Start가 레일을 정한 뒤에 읽는다.
        yield return null;

        var coop = FindFirstObjectByType<CoopController>();
        stage = FindFirstObjectByType<StageController>();
        if (coop == null || stage == null || inGameNetwork == null)
        {
            Finish(false, "ingame no-controller");
            yield break;
        }

        if (inGameNetwork.Role == OnlineRole.Local)
        {
            Finish(false, "ingame offline");
            yield break;
        }

        for (int attempt = 1; attempt <= scenario.Attempts; attempt++)
        {
            int current = attempt;
            IReadOnlyList<AutoTestInput> inputs = scenario.InputsFor(args.Role, current);
            yield return Wait($"attempt {current}", ATTEMPT_START_TIMEOUT_SECONDS,
                () => inGameNetwork.Attempt >= current && coop.AttemptStartTime.HasValue);
            if (finished) yield break;

            double start = coop.AttemptStartTime.Value;
            int next = 0;
            yield return Wait($"play {current}", PLAY_TIMEOUT_SECONDS, () =>
            {
                // 누른 시각은 시나리오 시각 그대로다. 그 시각이 지난 프레임에 넣는다.
                while (next < inputs.Count && coop.ClockNow >= start + inputs[next].Time)
                {
                    AutoTestInput input = inputs[next++];
                    coop.SubmitOwnInput(input.Input.Move, input.Input.Split, start + input.Time);
                }

                return stage.State == StageState.GameOver || stage.State == StageState.Cleared;
            });
            if (finished) yield break;

            if (current < scenario.Attempts && args.Role == AutoTestRole.Host)
            {
                yield return new WaitForSecondsRealtime(RETRY_DELAY_SECONDS);
                if (finished) yield break;

                stage.Retry();
            }
        }
    }

    private void SubscribeInGame()
    {
        inGameNetwork.AttemptStarted += OnAttemptStarted;
        inGameNetwork.LanesSynced += OnLanesSynced;
        inGameNetwork.StageSynced += OnStageSynced;
        inGameNetwork.RecordSynced += OnRecordSynced;
        inGameNetwork.Disconnected += OnInGameDisconnected;
    }

    private void UnsubscribeInGame()
    {
        if (inGameNetwork == null) return;

        inGameNetwork.AttemptStarted -= OnAttemptStarted;
        inGameNetwork.LanesSynced -= OnLanesSynced;
        inGameNetwork.StageSynced -= OnStageSynced;
        inGameNetwork.RecordSynced -= OnRecordSynced;
        inGameNetwork.Disconnected -= OnInGameDisconnected;
    }

    // 아래 STATE 줄의 값은 모두 호스트가 정해 보낸 값이라 두 PC에서 같아야 한다. 시각은 시도 출발 시각부터 초 단위다.
    private void OnAttemptStarted(int attempt, double startTime, int seed, ObstacleSpawner.PatternOrder patternOrder)
    {
        attemptStartTimes[attempt] = startTime;
        Log(AutoTestLog.STATE, $"attempt n={attempt} seed={seed} order={patternOrder.ToString().ToLowerInvariant()}");
    }

    private void OnLanesSynced(int attempt, double time, LaneSnapshot lanes)
    {
        string split = lanes.SameLane ? $"{lanes.Player1SplitLane},{lanes.Player2SplitLane}" : "-";
        Log(AutoTestLog.STATE,
            $"lanes n={attempt} t={RelativeTime(attempt, time)} p1={lanes.Player1Lane} p2={lanes.Player2Lane} merged={lanes.Merged.ToString().ToLowerInvariant()} split={split}");
    }

    private void OnStageSynced(int attempt, StageSyncKind kind, double time)
    {
        Log(AutoTestLog.STATE, $"stage n={attempt} {kind.ToString().ToLowerInvariant()} t={RelativeTime(attempt, time)}");
    }

    private void OnRecordSynced(int attempt, KillDeathSnapshot record)
    {
        Log(AutoTestLog.STATE, $"record n={attempt} {record}");
    }

    private void OnInGameDisconnected()
    {
        if (inGameFailure == null) inGameFailure = "disconnected";
    }

    private string RelativeTime(int attempt, double time)
    {
        return attemptStartTimes.TryGetValue(attempt, out double start)
            ? (time - start).ToString("0.000", CultureInfo.InvariantCulture)
            : "?";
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

            if (inGameFailure != null)
            {
                yield return FinishInGameFailure();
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

    private void Finish(bool passed, string reason, bool quit = true)
    {
        if (finished)
            return;

        finished = true;
        Log("DONE", passed ? "PASS" : $"FAIL {reason}");
        if (quit)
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
