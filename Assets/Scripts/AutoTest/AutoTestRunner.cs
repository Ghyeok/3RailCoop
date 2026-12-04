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
/// 단계마다 [AUTOTEST] 줄을 남긴 뒤 DONE PASS|FAIL로 끝나면 게임을 종료한다. 단계 순서는 <see cref="Plan"/> 한 곳에 있다.
/// 시나리오는 빌드 옆 AutoTest/&lt;이름&gt;.json이다. 인게임에서는 시도마다 자기 플레이어 입력을 출발 시각 기준으로
/// 온라인 입력 경로에 넣고, 호스트가 판정한 레일·스테이지 상태(S-402)와 사망·암살 기록(S-601)을 STATE 줄로 남긴다.
/// 판(rounds)이 남았으면 호스트가 대기방으로 돌아가고 두 PC가 대기방·준비 해제를 STATE 줄로 남긴 뒤 다시 시작한다 (S-702).
/// 인게임 중 연결이 끊기면 남은 쪽은 돌아간 화면을 STEP 줄로 남기고 DONE FAIL disconnected로 끝나며, 화면을 확인하도록 종료하지 않는다.
/// </summary>
public class AutoTestRunner : MonoBehaviour
{
    private const string SCENARIO_FOLDER = "AutoTest";
    private const string IN_GAME_SCENE = InGameSceneFlow.IN_GAME_SCENE;
    private const int PLAYER_COUNT = LobbyStartRules.MIN_PLAYERS;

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
    private const double RETRY_DELAY_SECONDS = 1;
    private const float QUIT_DELAY_SECONDS = 3f;

    private readonly AutoTestStepGate gate = new AutoTestStepGate();
    private AutoTestArgs args;
    private SteamLobby steamLobby;
    private UI_LobbyCanvas lobbyCanvas;
    private LobbyFailure? lobbyFailure;
    private CSteamID peer;
    private string peerFailReason;
    private CSteamID peerLobby;
    private double nextLobbyDataRequest;
    private string pendingException;
    // 호스트: 인게임 씬 불러오기가 끝났으면 시간 안에 불러오지 못한 클라이언트가 있었는지. 아직 끝나지 않았으면 null이다.
    private bool? loadTimedOutClients;
    private bool finished;
    private AutoTestScenario scenario;
    private string inGameFailure;

    // 인게임 씬과 그 안의 참조. 씬이 들어올 때 한 번 찾고 단계는 읽기만 한다. 참조는 다음 인게임 씬이 들어올 때까지 둔다.
    // 씬이 내려가는 동안에도 진행 중인 단계가 읽을 수 있어야 해서다(끊김 없이 씬이 내려가면 그 단계는 시간 초과로 끝난다).
    private Scene inGameScene;
    private CoopController coop;
    private StageController stage;
    private InGameNetwork inGameNetwork;

    // STATE 줄 시각의 기준인 지금 시도와 그 출발 시각. 게스트는 다른 시도의 메시지를 버리고, 호스트는 지금 시도만 보낸다.
    private int syncedAttempt;
    private double syncedAttemptStart;

    private static double Now => Time.realtimeSinceStartupAsDouble;

    /// <summary>로비 실패나 인게임 끊김이 있어 진행 중인 단계를 멈춰야 하는지.</summary>
    private bool Aborted => lobbyFailure.HasValue || inGameFailure != null;

    /// <summary>인게임 씬이 불러와져 있는지. 내리기 시작하면 바로 false다.</summary>
    private bool InGame => inGameScene.IsValid() && inGameScene.isLoaded;

    /// <summary>인게임 씬이 내려가고 로비 캔버스가 다시 켜졌는지.</summary>
    private bool LobbyViewBack => !InGame && lobbyCanvas != null && lobbyCanvas.isActiveAndEnabled;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        var parsed = AutoTestArgs.Parse(Environment.GetCommandLineArgs(), Debug.isDebugBuild);
        foreach (string warning in parsed.Warnings)
            Debug.LogWarning(AutoTestLog.Line(AutoTestLog.WARN, warning));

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

        // 로비 캔버스는 인게임 동안 꺼진 채 LobbyScene에 남으므로 처음에 한 번 찾는다.
        lobbyCanvas = FindFirstObjectByType<UI_LobbyCanvas>(FindObjectsInactive.Include);
    }

    /// <summary>
    /// 인게임 씬의 Awake 직후(Start·Update 전)에 씬 참조를 찾고 STATE 줄 이벤트를 구독한다. 첫 시도는 게스트 준비 직후에
    /// 시작될 수 있어 단계 진행을 기다리지 않는다 (S-402). 판마다 새로 불린 인게임 씬을 구독한다 (S-702).
    /// </summary>
    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != IN_GAME_SCENE)
            return;

        DetachInGame();
        inGameScene = scene;
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (coop == null) coop = root.GetComponentInChildren<CoopController>(true);
            if (stage == null) stage = root.GetComponentInChildren<StageController>(true);
            if (inGameNetwork == null) inGameNetwork = root.GetComponentInChildren<InGameNetwork>(true);
        }

        // 레일은 CoopController.Awake에서 시작 레일로 정해진다. 시도 STATE 줄보다 먼저 남긴다.
        if (coop != null)
        {
            Log(AutoTestLog.STATE, AutoTestStateLine.InGame(scene.name, coop.Player1Lane, coop.Player2Lane, coop.IsMerged));
        }

        if (inGameNetwork == null) return;

        inGameNetwork.Synced += OnSynced;
        inGameNetwork.Disconnected += OnInGameDisconnected;
        // 첫 시도는 게스트의 준비 알림을 받아야 시작하므로 여기서 패턴 순서·시드를 정해도 늦지 않는다 (S-402).
        if (args.Role == AutoTestRole.Host) inGameNetwork.OverridePatterns(scenario.PatternOrder, scenario.Seed);
    }

    /// <summary>이전 인게임 씬의 이벤트 구독을 풀고 참조를 비운다.</summary>
    private void DetachInGame()
    {
        if (inGameNetwork != null)
        {
            inGameNetwork.Synced -= OnSynced;
            inGameNetwork.Disconnected -= OnInGameDisconnected;
        }

        inGameScene = default;
        coop = null;
        stage = null;
        inGameNetwork = null;
        syncedAttempt = 0;
    }

    private IEnumerator Start()
    {
        Log(AutoTestLog.START, $"role={args.Role.ToString().ToLowerInvariant()} scenario={args.Scenario}");
        if (!TryLoadScenario(out scenario, out string error))
        {
            Finish(false, $"scenario {error}");
            yield break;
        }

        // 시도마다 넣을 입력 수(시도를 지정한 입력이 있으면 시도마다 다르다, S-601).
        string inputCounts = string.Join(",", Enumerable.Range(1, scenario.Attempts).Select(n => scenario.InputsFor(args.Role, n).Count));
        Log(AutoTestLog.STEP, $"scenario {scenario.Name} inputs={inputCounts} attempts={scenario.Attempts} rounds={scenario.Rounds}");

        foreach (Func<IEnumerator> step in Plan())
        {
            yield return step();
            // 실패로 끝났으면 다음 단계를 부르지 않으므로 DONE 뒤에는 게임을 조작하지 않는다.
            if (finished) yield break;
        }

        Finish(true, null);
    }

    /// <summary>
    /// 역할·판·시도로 펼친 단계 목록. STEP 순서는 Docs/TwoPC_AutoTest.md 5장 표와 같다.
    /// 단계는 "동작 하나 뒤 대기 하나", "대기 하나", "동작 하나" 가운데 하나다. 대기 뒤의 동작은 다음 단계로 둔다.
    /// </summary>
    private IEnumerable<Func<IEnumerator>> Plan()
    {
        bool host = args.Role == AutoTestRole.Host;
        yield return WaitSteam;
        yield return WaitPeer;
        if (host)
        {
            yield return CreateLobby;
            yield return InviteGuest;
        }
        else
        {
            yield return FindPeerLobby;
            yield return JoinPeerLobby;
        }
        yield return Do(LogLobbyState);

        for (int round = 1; round <= scenario.Rounds; round++)
        {
            int endedRound = round - 1;
            if (round > 1)
            {
                yield return WaitForRoom;
                yield return Do(() => Log(AutoTestLog.STATE, AutoTestStateLine.Room(endedRound, steamLobby.MemberCount)));
            }

            yield return Ready;
            yield return Do(() => Log(AutoTestLog.STATE, AutoTestStateLine.Ready(LobbyPlayer.Spawned.Count)));
            if (host)
                yield return HostStartGame;
            else
                yield return GuestWaitInGame;
            yield return Do(CheckInGame);

            for (int attempt = 1; attempt <= scenario.Attempts; attempt++)
            {
                int current = attempt;
                yield return () => WaitAttemptStart(current);
                yield return () => Play(current);
                // 시도가 남았으면 호스트가 게임 오버·클리어 화면에서 1초 뒤 재시도한다.
                if (host && current < scenario.Attempts)
                {
                    yield return Delay(RETRY_DELAY_SECONDS);
                    yield return Do(() => stage.Retry());
                }
            }

            // 판이 남았으면 게임 오버·클리어 화면에서 Esc와 같은 경로로 두 PC를 대기방으로 돌린다 (S-702).
            if (host && round < scenario.Rounds)
            {
                yield return Delay(RETRY_DELAY_SECONDS);
                yield return Do(RequestReturnToRoom);
            }
        }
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
        DetachInGame();
    }

    private void OnLogMessageReceived(string message, string stackTrace, LogType type)
    {
        if (type == LogType.Exception && pendingException == null)
            pendingException = message;
    }

    #region Steps

    private IEnumerator WaitSteam()
    {
        return Wait("steam", STEAM_TIMEOUT_SECONDS, () =>
            FindSteamLobby() != null && SteamBootstrap.IsSteamInitialized && SteamUser.BLoggedOn());
    }

    private IEnumerator WaitPeer()
    {
        steamLobby.OnLobbyFailed += OnLobbyFailed;

        // 로그인 직후에는 친구 이름이 아직 오지 않았을 수 있어 제한 시간 동안 다시 찾는다.
        return Wait("peer", PEER_FIND_TIMEOUT_SECONDS, TryFindPeer, () => $"peer {peerFailReason}");
    }

    private IEnumerator CreateLobby()
    {
        steamLobby.CreateLobby();
        return Wait("create", CREATE_TIMEOUT_SECONDS, () => steamLobby.IsInLobby && NetworkManager.Singleton.IsServer);
    }

    private IEnumerator InviteGuest()
    {
        steamLobby.SendInvite(peer);
        return Wait("guest", PEER_WAIT_TIMEOUT_SECONDS, () =>
            LobbyPlayer.Spawned.Count >= PLAYER_COUNT && steamLobby.MemberCount >= PLAYER_COUNT);
    }

    private IEnumerator FindPeerLobby()
    {
        return Wait("find-lobby", PEER_WAIT_TIMEOUT_SECONDS, TryFindPeerLobby);
    }

    private IEnumerator JoinPeerLobby()
    {
        steamLobby.JoinLobby(peerLobby);
        return Wait("join", JOIN_TIMEOUT_SECONDS, () =>
            steamLobby.IsInLobby && NetworkManager.Singleton.IsConnectedClient &&
            LobbyPlayer.Local != null && LobbyPlayer.Spawned.Count >= PLAYER_COUNT && steamLobby.MemberCount >= PLAYER_COUNT);
    }

    private void LogLobbyState()
    {
        Log(AutoTestLog.STATE, AutoTestStateLine.Lobby(steamLobby.CurrentLobbyId.m_SteamID, steamLobby.MemberCount));
    }

    /// <summary>
    /// 호스트가 해제한 자기 플레이어의 준비가 꺼진 것을 보고, 인게임 씬이 내려가 대기방 화면이 열릴 때까지 기다린다 (S-702).
    /// 상대 플레이어의 준비는 보지 않는다. 먼저 돌아온 쪽이 바로 다시 준비하면 상대 PC에는 꺼진 상태가 전달되지 않을 수 있어서다.
    /// 자기 준비는 이 단계가 끝난 뒤에만 다시 켜므로 꺼진 순간을 놓치지 않는다. 두 PC가 같은 줄을 남긴다.
    /// </summary>
    private IEnumerator WaitForRoom()
    {
        bool ownReadyCleared = false;
        return Wait("room", ROOM_TIMEOUT_SECONDS, () =>
        {
            LobbyPlayer local = LobbyPlayer.Local;
            if (local != null && !local.isReady.Value)
                ownReadyCleared = true;

            return ownReadyCleared && LobbyViewBack && lobbyCanvas.IsWaitingRoomOpen &&
                LobbyPlayer.Spawned.Count >= PLAYER_COUNT && steamLobby.MemberCount >= PLAYER_COUNT;
        });
    }

    private IEnumerator Ready()
    {
        LobbyPlayer local = LobbyPlayer.Local;
        if (local != null && !local.isReady.Value)
            local.ToggleReady();

        return Wait("ready", READY_TIMEOUT_SECONDS, () =>
            LobbyPlayer.Spawned.Count >= PLAYER_COUNT && LobbyPlayer.Spawned.All(player => player.isReady.Value));
    }

    private IEnumerator HostStartGame()
    {
        loadTimedOutClients = null;
        var sceneManager = NetworkManager.Singleton.SceneManager;
        sceneManager.OnLoadEventCompleted += OnLoadEventCompleted;
        steamLobby.StartGame();
        yield return Wait("start", START_TIMEOUT_SECONDS, () => loadTimedOutClients.HasValue);
        sceneManager.OnLoadEventCompleted -= OnLoadEventCompleted;
    }

    private IEnumerator GuestWaitInGame()
    {
        return Wait("start", START_TIMEOUT_SECONDS, () => InGame);
    }

    /// <summary>인게임에 들어온 뒤: 호스트 불러오기에 늦은 클라이언트가 없고, 씬 참조를 찾았고, 온라인 역할인지 확인한다.</summary>
    private void CheckInGame()
    {
        if (loadTimedOutClients == true)
            Finish(false, "start client-timeout");
        else if (coop == null || stage == null || inGameNetwork == null)
            Finish(false, "ingame no-controller");
        else if (inGameNetwork.Role == OnlineRole.Local)
            Finish(false, "ingame offline");
    }

    private IEnumerator WaitAttemptStart(int attempt)
    {
        return Wait($"attempt {attempt}", ATTEMPT_START_TIMEOUT_SECONDS,
            () => inGameNetwork.Attempt >= attempt && coop.AttemptStartTime.HasValue);
    }

    /// <summary>
    /// 자기 플레이어 입력을 출발 시각 기준으로 온라인 입력 경로에 넣고, 게임 오버·클리어 화면이 될 때까지 기다린다 (S-402).
    /// </summary>
    private IEnumerator Play(int attempt)
    {
        IReadOnlyList<AutoTestInput> inputs = scenario.InputsFor(args.Role, attempt);
        double start = coop.AttemptStartTime.Value;
        int next = 0;
        return Wait($"play {attempt}", PLAY_TIMEOUT_SECONDS, () =>
        {
            // 누른 시각은 시나리오 시각 그대로다. 그 시각이 지난 프레임에 넣는다.
            while (next < inputs.Count && coop.ClockNow >= start + inputs[next].Time)
            {
                AutoTestInput input = inputs[next++];
                coop.SubmitOwnInput(input.Input.Move, input.Input.Split, start + input.Time);
            }

            return stage.State == StageState.GameOver || stage.State == StageState.Cleared;
        });
    }

    private void RequestReturnToRoom()
    {
        if (!stage.RequestReturnToRoom())
            Finish(false, $"return-room refused state={stage.State}");
    }

    /// <summary>동작 하나만 하고 바로 끝나는 단계.</summary>
    private static Func<IEnumerator> Do(Action action)
    {
        return () => RunAction(action);
    }

    private static IEnumerator RunAction(Action action)
    {
        action();
        yield break;
    }

    /// <summary>seconds초 기다리는 단계. STEP 줄을 남기지 않고, 기다리는 동안 로비 실패·끊김이 있으면 그 경로로 끝낸다.</summary>
    private Func<IEnumerator> Delay(double seconds)
    {
        return () =>
        {
            double until = Now + seconds;
            return Wait(null, double.PositiveInfinity, () => Now >= until);
        };
    }

    /// <summary>
    /// 조건이 될 때까지 기다린다. 판정 순서는 <see cref="AutoTestStepGate"/>를 따른다. 로비 실패·끊김이 있으면 그 경로로,
    /// 시간이 지나면 FAIL로 끝낸다. 시간 초과 사유는 timeoutReason이 있으면 그 값, 없으면 <c>timeout 단계</c>다.
    /// step이 null이면 STEP 줄을 남기지 않는다(지연).
    /// </summary>
    private IEnumerator Wait(string step, double timeoutSeconds, Func<bool> done, Func<string> timeoutReason = null)
    {
        if (finished) yield break;

        if (step != null) Log(AutoTestLog.STEP, step);
        gate.Begin(Now, timeoutSeconds);
        while (!finished)
        {
            switch (gate.Check(Now, Aborted, done))
            {
                case AutoTestStepVerdict.Done:
                    yield break;
                case AutoTestStepVerdict.Aborted:
                    yield return FinishAborted();
                    yield break;
                case AutoTestStepVerdict.TimedOut:
                    Finish(false, timeoutReason != null ? timeoutReason() : $"timeout {step}");
                    yield break;
            }

            yield return null;
        }
    }

    /// <summary>
    /// 로비 실패면 바로 FAIL로 끝낸다. 인게임 끊김이면 남은 쪽이 돌아간 화면(호스트 대기방, 게스트 메인 메뉴)을 STEP 줄로 남기고
    /// FAIL로 끝낸다. 사람이 돌아간 화면과 팝업을 확인하도록 게임은 종료하지 않는다 (S-702, D-027).
    /// </summary>
    private IEnumerator FinishAborted()
    {
        if (lobbyFailure.HasValue)
        {
            Finish(false, $"lobby {lobbyFailure.Value}");
            yield break;
        }

        yield return LogReturnAfterDisconnect();
        Finish(false, inGameFailure, quit: false);
    }

    /// <summary>인게임 씬이 내려가고 로비 캔버스가 다시 켜질 때까지 기다린 뒤 열린 화면을 남긴다. 그 사이 다른 이유로 끝났으면 남기지 않는다.</summary>
    private IEnumerator LogReturnAfterDisconnect()
    {
        double deadline = Now + DISCONNECT_RETURN_TIMEOUT_SECONDS;
        while (!finished && !LobbyViewBack && Now < deadline)
            yield return null;
        if (finished) yield break;

        string screen = !LobbyViewBack ? "timeout" : lobbyCanvas.IsWaitingRoomOpen ? "room" : "menu";
        Log(AutoTestLog.STEP, $"returned screen={screen} inLobby={steamLobby.IsInLobby.ToString().ToLowerInvariant()} players={LobbyPlayer.Spawned.Count}");
    }

    #endregion

    // 아래 STATE 줄의 값은 모두 호스트가 정해 보낸 값이라 두 PC에서 같아야 한다. 시각은 시도 출발 시각부터 초 단위다.
    private void OnSynced(InGameMessage message)
    {
        int attempt = message.Attempt;
        switch (message.Type)
        {
            case InGameMessageType.StartAttempt:
                syncedAttempt = attempt;
                syncedAttemptStart = message.Time;
                Log(AutoTestLog.STATE, AutoTestStateLine.Attempt(attempt, message.Seed, message.PatternOrder));
                break;
            case InGameMessageType.Lanes:
                Log(AutoTestLog.STATE, AutoTestStateLine.Lanes(attempt, RelativeTime(attempt, message.Time), message.Lanes));
                break;
            case InGameMessageType.Stage:
                Log(AutoTestLog.STATE, AutoTestStateLine.Stage(attempt, message.Stage, RelativeTime(attempt, message.Time)));
                break;
            case InGameMessageType.Record:
                Log(AutoTestLog.STATE, AutoTestStateLine.Record(attempt, message.Record));
                break;
        }
    }

    private void OnInGameDisconnected()
    {
        if (inGameFailure == null) inGameFailure = "disconnected";
    }

    private string RelativeTime(int attempt, double time)
    {
        return AutoTestStateLine.Seconds(attempt == syncedAttempt ? syncedAttemptStart : (double?)null, time);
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

    /// <summary>
    /// 상대가 연 로비를 친구 게임 정보에서 찾는다. 로비 ID는 호스트가 로비 데이터(호스트 Steam ID)를 쓰기 전에
    /// 보일 수 있으므로, 참가할 수 있게 될 때까지 로비 데이터를 다시 요청하며 기다린다.
    /// </summary>
    private bool TryFindPeerLobby()
    {
        if (!SteamFriends.GetFriendGamePlayed(peer, out FriendGameInfo_t game) ||
            game.m_gameID.AppID() != SteamUtils.GetAppID() || !game.m_steamIDLobby.IsValid())
            return false;

        if (SteamLobby.HasHostData(game.m_steamIDLobby))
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

    private void OnLobbyFailed(LobbyFailure failure)
    {
        lobbyFailure = failure;
    }

    private void OnLoadEventCompleted(string sceneName, LoadSceneMode loadSceneMode, List<ulong> clientsCompleted, List<ulong> clientsTimedOut)
    {
        if (sceneName != IN_GAME_SCENE)
            return;

        loadTimedOutClients = clientsTimedOut.Count > 0;
    }

    private void Finish(bool passed, string reason, bool quit = true)
    {
        if (finished)
            return;

        finished = true;
        Log(AutoTestLog.DONE, AutoTestLog.DoneDetail(passed, reason));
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
