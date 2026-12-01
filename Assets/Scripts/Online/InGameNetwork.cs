using System;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// 온라인 인게임 동기화 (S-402, D-024). NGO가 실행 중일 때 InGameScene에 들어오면 호스트·게스트 역할로
/// <see cref="CoopController"/>와 <see cref="StageController"/>를 전환하고, NGO 이름 있는 메시지로 다음을 주고받는다.
/// - 게스트: 0.5초마다 핑으로 호스트 시각을 추정해(<see cref="HostClockEstimator"/>) 준비되면 알리고, 자기 입력을 누른 공통 시각과 함께 보낸다.
/// - 호스트: 게스트가 준비되면 '지금 + 1초'를 출발 시각으로 정해 패턴 시드와 함께 보내고, 판정한 레일과 스테이지 상태, 사망·암살 기록(S-601)을 보낸다.
/// 공통 시간은 호스트 시계(호스트의 실시간)다. 연결이 끊기면 남은 쪽이 그 자리에서 멈추고, LobbyScene의 흐름이 3초 뒤 대기방·메인 메뉴로 돌린다(S-702, D-027).
/// 네트워크 없이 실행하면 꺼져 있고 두 컴포넌트는 한 기기 로컬 플레이로 동작한다.
/// </summary>
public class InGameNetwork : MonoBehaviour
{
    private const double PING_INTERVAL_SECONDS = 0.5;
    private const int ROUND_TRIP_LOG_EVERY = 10;
    private const string LOG_PREFIX = "[NET] ";

    [SerializeField] private CoopController coopController;
    [SerializeField] private StageController stageController;
    [SerializeField] private ObstacleSpawner obstacleSpawner;

    private NetworkManager manager;
    private OnlineRole role = OnlineRole.Local;
    private HostClockEstimator hostClock;
    private bool disconnected;

    private int cachedFrame = -1;
    private double cachedNow;

    // 게스트
    private double nextPingTime;
    private bool sentClockReady;

    // 호스트
    private bool guestReady;
    private double waitingSince;
    private bool warnedGuestNotReady;
    private ObstacleSpawner.PatternOrder? patternOrderOverride;
    private int? seedOverride;

    // 자동 테스트가 인게임에 들어가기 전에 정한 값. 첫 시도가 게스트 준비 직후에 시작돼도 빠지지 않게 Awake에서 가져온다.
    private static ObstacleSpawner.PatternOrder? nextPatternOrderOverride;
    private static int? nextSeedOverride;

    public OnlineRole Role => role;

    /// <summary>지금 시도 번호. 첫 출발 전에는 0이다.</summary>
    public int Attempt { get; private set; }

    /// <summary>지금 시도의 출발 시각(공통 시간).</summary>
    public double AttemptStartTime { get; private set; }

    /// <summary>상대와 연결이 끊겼는지.</summary>
    public bool IsDisconnected => disconnected;

    /// <summary>
    /// 공통 시간(호스트 시계). 호스트는 자기 실시간(프레임 시작 시각, 시간 배율과 무관), 게스트는 핑으로 추정한 호스트 시각이다.
    /// 한 프레임 안에서는 같은 값이다. 호스트는 NGO ServerTime을 읽지 않는다. NGO가 메시지를 EarlyUpdate에서 처리하고
    /// ServerTime은 PreUpdate에서 갱신해, 메시지를 받은 프레임에는 지난 프레임 값이 읽히기 때문이다 (S-402 리뷰).
    /// </summary>
    public double Now
    {
        get
        {
            if (role != OnlineRole.Guest) return Time.unscaledTimeAsDouble;

            if (cachedFrame != Time.frameCount)
            {
                cachedFrame = Time.frameCount;
                cachedNow = hostClock.HostTimeAt(Time.realtimeSinceStartupAsDouble);
            }

            return cachedNow;
        }
    }

    /// <summary>두 PC가 시도를 시작할 때 (시도 번호, 출발 시각, 시드, 패턴 순서). 자동 테스트 STATE 줄에 쓴다.</summary>
    public event Action<int, double, int, ObstacleSpawner.PatternOrder> AttemptStarted;

    /// <summary>호스트가 판정한 레일을 보냈을 때(호스트)·받았을 때(게스트) (시도 번호, 판정 시각, 레일).</summary>
    public event Action<int, double, LaneSnapshot> LanesSynced;

    /// <summary>호스트가 정한 스테이지 상태를 보냈을 때(호스트)·받았을 때(게스트) (시도 번호, 상태, 시각).</summary>
    public event Action<int, StageSyncKind, double> StageSynced;

    /// <summary>호스트가 판정한 사망·암살 기록을 보냈을 때(호스트)·받아 표시했을 때(게스트) (시도 번호, 기록, S-601).</summary>
    public event Action<int, KillDeathSnapshot> RecordSynced;

    /// <summary>상대와 연결이 끊겼을 때.</summary>
    public event Action Disconnected;

    /// <summary>NGO 상태로 이 PC의 역할을 정한다. 실행 중이 아니면 로컬이다.</summary>
    public static OnlineRole DetectRole(NetworkManager networkManager)
    {
        if (networkManager == null || !networkManager.IsListening) return OnlineRole.Local;
        if (networkManager.IsServer) return OnlineRole.Host;
        return networkManager.IsClient ? OnlineRole.Guest : OnlineRole.Local;
    }

    private void Awake()
    {
        manager = NetworkManager.Singleton;
        role = DetectRole(manager);
        if (role == OnlineRole.Local)
        {
            enabled = false;
            return;
        }

        if (coopController == null || stageController == null)
        {
            Debug.LogError(LOG_PREFIX + "CoopController와 StageController를 설정해야 온라인 인게임을 진행할 수 있습니다.", this);
            role = OnlineRole.Local;
            enabled = false;
            return;
        }

        if (role == OnlineRole.Guest) hostClock = new HostClockEstimator();
        // 지정은 바로 다음 인게임 한 번에만 쓴다.
        patternOrderOverride = nextPatternOrderOverride;
        seedOverride = nextSeedOverride;
        nextPatternOrderOverride = null;
        nextSeedOverride = null;

        // 첫 Update 전에 전환되므로, 로컬처럼 바로 출발하지 않고 호스트의 출발 시각을 기다린다.
        // 두 컴포넌트의 Awake보다 먼저 불려도 되게 되어 있다(씬 오브젝트의 Awake 순서는 정해져 있지 않다).
        coopController.AttachNetwork(this, role);
        stageController.AttachNetwork(this, role);
        if (role == OnlineRole.Host)
        {
            coopController.LanesJudged += OnLanesJudged;
            stageController.StageJudged += OnStageJudged;
            stageController.RecordJudged += OnRecordJudged;
        }

        manager.CustomMessagingManager.RegisterNamedMessageHandler(InGameMessageCodec.MESSAGE_NAME, OnMessage);
        manager.OnClientDisconnectCallback += OnClientDisconnect;
        manager.OnClientStopped += OnLocalStopped;
        manager.OnServerStopped += OnLocalStopped;

        waitingSince = Now;
        Debug.Log(LOG_PREFIX + $"온라인 인게임을 시작합니다: {role}");
    }

    private void OnDestroy()
    {
        if (role == OnlineRole.Local || manager == null) return;

        if (manager.CustomMessagingManager != null)
            manager.CustomMessagingManager.UnregisterNamedMessageHandler(InGameMessageCodec.MESSAGE_NAME);
        manager.OnClientDisconnectCallback -= OnClientDisconnect;
        manager.OnClientStopped -= OnLocalStopped;
        manager.OnServerStopped -= OnLocalStopped;
        if (coopController != null) coopController.LanesJudged -= OnLanesJudged;
        if (stageController != null)
        {
            stageController.StageJudged -= OnStageJudged;
            stageController.RecordJudged -= OnRecordJudged;
        }
    }

    /// <summary>
    /// 호스트: 자동 테스트가 다음에 들어갈 인게임의 패턴 순서와 첫 시도 시드를 지정한다 (S-402). 이후 시도는 시드에 1씩 더한다.
    /// 인게임 씬을 불러오기 전에 부른다. null이면 씬 설정과 무작위 시드를 쓴다.
    /// </summary>
    public static void SetPatternOverrideForNextInGame(ObstacleSpawner.PatternOrder? patternOrder, int? seed)
    {
        nextPatternOrderOverride = patternOrder;
        nextSeedOverride = seed;
    }

    /// <summary>호스트: 재시도. 두 PC가 1초 뒤 함께 다시 출발한다 (D-024).</summary>
    public void RequestNextAttempt()
    {
        if (role != OnlineRole.Host || disconnected || !guestReady) return;

        BeginNextAttempt();
    }

    /// <summary>게스트: 자기(Player2) 입력을 누른 공통 시각과 함께 호스트로 보낸다.</summary>
    public void SendGuestInput(double pressedTime, int move, bool split)
    {
        if (role != OnlineRole.Guest) return;

        SendToServer(InGameMessage.Input(Attempt, pressedTime, move, split), NetworkDelivery.ReliableSequenced);
    }

    private void Update()
    {
        if (disconnected) return;

        if (role == OnlineRole.Guest)
        {
            double localNow = Time.realtimeSinceStartupAsDouble;
            if (localNow >= nextPingTime)
            {
                nextPingTime = localNow + PING_INTERVAL_SECONDS;
                SendToServer(InGameMessage.Ping(localNow), NetworkDelivery.Unreliable);
            }

            if (!sentClockReady && hostClock.IsReady)
            {
                sentClockReady = true;
                Debug.Log(LOG_PREFIX + $"호스트 시각 추정을 마쳤습니다: 최소 왕복 {hostClock.MinRoundTripSeconds * 1000:0.0}ms (표본 {hostClock.SampleCount})");
                SendToServer(InGameMessage.ClockReady(), NetworkDelivery.ReliableSequenced);
            }

            return;
        }

        if (OnlineStageRules.ShouldWarnGuestNotReady(Now, waitingSince, Attempt > 0, warnedGuestNotReady))
        {
            warnedGuestNotReady = true;
            Debug.LogWarning(LOG_PREFIX + $"게스트의 시계 준비 알림이 {OnlineStageRules.GUEST_READY_WARNING_SECONDS:0}초 동안 오지 않아 출발하지 않고 기다립니다.");
        }
    }

    private void BeginNextAttempt()
    {
        Attempt++;
        AttemptStartTime = OnlineStageRules.StartTimeFrom(Now);
        int seed = OnlineStageRules.SeedFor(Attempt, seedOverride, () => UnityEngine.Random.Range(int.MinValue, int.MaxValue));
        ObstacleSpawner.PatternOrder order = patternOrderOverride
            ?? (obstacleSpawner != null ? obstacleSpawner.CurrentPatternOrder : ObstacleSpawner.PatternOrder.Fixed);

        SendToGuests(InGameMessage.StartAttempt(Attempt, AttemptStartTime, seed, order));
        Debug.Log(LOG_PREFIX + $"시도 {Attempt} 출발 시각 {AttemptStartTime:0.000}, 시드 {seed}, 패턴 {order}");
        stageController.BeginOnlineAttempt(AttemptStartTime, seed, order);
        AttemptStarted?.Invoke(Attempt, AttemptStartTime, seed, order);

        // 시도마다 기록(재시도는 누적, 클리어 뒤에는 0)을 보내 게스트가 같은 값에서 시작한다 (S-601).
        OnRecordJudged(stageController.Record.Snapshot());
    }

    private void OnLanesJudged(double time, LaneSnapshot lanes)
    {
        SendToGuests(InGameMessage.LaneState(Attempt, time, lanes));
        LanesSynced?.Invoke(Attempt, time, lanes);
    }

    private void OnStageJudged(StageSyncKind kind, double time)
    {
        SendToGuests(InGameMessage.StageState(Attempt, kind, time));
        StageSynced?.Invoke(Attempt, kind, time);
    }

    private void OnRecordJudged(KillDeathSnapshot record)
    {
        SendToGuests(InGameMessage.RecordState(Attempt, record));
        RecordSynced?.Invoke(Attempt, record);
    }

    private void OnMessage(ulong senderClientId, FastBufferReader reader)
    {
        if (disconnected) return;

        if (!InGameMessageCodec.TryRead(ref reader, out InGameMessage message))
        {
            Debug.LogWarning(LOG_PREFIX + "알 수 없는 인게임 메시지를 받아 버립니다.");
            return;
        }

        if (role == OnlineRole.Host) HandleOnHost(senderClientId, message);
        else HandleOnGuest(message);
    }

    private void HandleOnHost(ulong sender, InGameMessage message)
    {
        switch (message.Type)
        {
            case InGameMessageType.Ping:
                Send(InGameMessage.Pong(message.Time, Now), sender, NetworkDelivery.Unreliable);
                break;
            case InGameMessageType.ClockReady:
                guestReady = true;
                if (Attempt == 0) BeginNextAttempt();
                break;
            case InGameMessageType.Input:
                ReceiveGuestInput(message);
                break;
        }
    }

    private void ReceiveGuestInput(InGameMessage message)
    {
        GuestInputOutcome outcome;
        double extraDelay;
        if (message.Attempt != Attempt)
        {
            outcome = GuestInputOutcome.Ignored;
            extraDelay = double.NaN;
        }
        else
        {
            outcome = coopController.ReceiveGuestInput(message.Time, message.Move, message.Split, out extraDelay);
        }

        string input = message.Split ? "Split" : message.Move < 0 ? "Left" : message.Move > 0 ? "Right" : "None";
        Debug.Log(LOG_PREFIX + $"게스트 입력 시도 {message.Attempt} {input} 누른 시각 {message.Time - AttemptStartTime:0.000} 추가 지연 {extraDelay * 1000:0.0}ms {outcome}");
    }

    private void HandleOnGuest(InGameMessage message)
    {
        switch (message.Type)
        {
            case InGameMessageType.Pong:
                if (hostClock.AddSample(message.Time, message.HostTime, Time.realtimeSinceStartupAsDouble)
                    && hostClock.SampleCount % ROUND_TRIP_LOG_EVERY == 0)
                {
                    Debug.Log(LOG_PREFIX + $"왕복 시간 최근 {hostClock.LastRoundTripSeconds * 1000:0.0}ms, 최근 {HostClockEstimator.SAMPLE_WINDOW}개 중 최소 {hostClock.MinRoundTripSeconds * 1000:0.0}ms (표본 {hostClock.SampleCount})");
                }
                break;
            case InGameMessageType.StartAttempt:
                Attempt = message.Attempt;
                AttemptStartTime = message.Time;
                Debug.Log(LOG_PREFIX + $"시도 {Attempt} 출발 시각 {AttemptStartTime:0.000}, 시드 {message.Seed}, 패턴 {message.PatternOrder}");
                stageController.BeginOnlineAttempt(message.Time, message.Seed, message.PatternOrder);
                AttemptStarted?.Invoke(Attempt, AttemptStartTime, message.Seed, message.PatternOrder);
                break;
            case InGameMessageType.Lanes:
                if (message.Attempt != Attempt) return;
                coopController.ApplyHostLanes(message.Lanes);
                LanesSynced?.Invoke(Attempt, message.Time, message.Lanes);
                break;
            case InGameMessageType.Stage:
                if (message.Attempt != Attempt) return;
                stageController.ApplyHostStage(message.Stage, message.Time);
                StageSynced?.Invoke(Attempt, message.Stage, message.Time);
                break;
            case InGameMessageType.Record:
                if (!stageController.ApplyHostRecord(message.Attempt, message.Record)) return;
                RecordSynced?.Invoke(Attempt, message.Record);
                break;
        }
    }

    private void OnClientDisconnect(ulong clientId)
    {
        // 호스트는 게스트가 나간 경우, 게스트는 자기 연결이 끊긴 경우다.
        if (role == OnlineRole.Host && clientId == NetworkManager.ServerClientId) return;

        HandleDisconnect();
    }

    private void OnLocalStopped(bool wasHost)
    {
        HandleDisconnect();
    }

    private void HandleDisconnect()
    {
        if (disconnected) return;

        disconnected = true;
        Debug.Log(LOG_PREFIX + $"상대와 연결이 끊겼습니다: 시도 {Attempt}, 공통 시간 {Now:0.000}");
        stageController.OnPeerDisconnected();
        Disconnected?.Invoke();
    }

    private void SendToServer(in InGameMessage message, NetworkDelivery delivery)
    {
        Send(message, NetworkManager.ServerClientId, delivery);
    }

    private void SendToGuests(in InGameMessage message)
    {
        if (manager == null) return;

        foreach (ulong clientId in manager.ConnectedClientsIds)
        {
            if (clientId != NetworkManager.ServerClientId) Send(message, clientId, NetworkDelivery.ReliableSequenced);
        }
    }

    private void Send(in InGameMessage message, ulong clientId, NetworkDelivery delivery)
    {
        if (disconnected || manager == null || !manager.IsListening || manager.CustomMessagingManager == null) return;

        var writer = new FastBufferWriter(InGameMessageCodec.MAX_SIZE, Allocator.Temp);
        try
        {
            InGameMessageCodec.Write(ref writer, message);
            manager.CustomMessagingManager.SendNamedMessage(InGameMessageCodec.MESSAGE_NAME, clientId, writer, delivery);
        }
        finally
        {
            writer.Dispose();
        }
    }
}
