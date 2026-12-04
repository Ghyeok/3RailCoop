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
/// 시도·준비·끊김 규칙은 <see cref="InGameSession"/>이 정하고, 이 컴포넌트는 NGO 메시지와 시계, 두 컨트롤러 호출을 맡는다.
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
    // 네트워크 없이 실행하면 로컬 세션으로 꺼져 있다. 꺼져 있어도 로드 중 끊김 알림(ReportPeerGoneOnLoad)은 받는다.
    private InGameSession session = new InGameSession(OnlineRole.Local, 0.0);
    private HostClockEstimator hostClock;

    private int cachedFrame = -1;
    private double cachedNow;

    // 게스트
    private double nextPingTime;
    private bool sentClockReady;

    public OnlineRole Role => session.Role;

    /// <summary>지금 시도 번호. 첫 출발 전에는 0이다.</summary>
    public int Attempt => session.Attempt;

    /// <summary>상대와 연결이 끊겼는지.</summary>
    public bool IsDisconnected => session.IsDisconnected;

    /// <summary>
    /// 공통 시간(호스트 시계). 호스트는 자기 실시간(프레임 시작 시각, 시간 배율과 무관), 게스트는 핑으로 추정한 호스트 시각이다.
    /// 한 프레임 안에서는 같은 값이다. 호스트는 NGO ServerTime을 읽지 않는다. NGO가 메시지를 EarlyUpdate에서 처리하고
    /// ServerTime은 PreUpdate에서 갱신해, 메시지를 받은 프레임에는 지난 프레임 값이 읽히기 때문이다 (S-402 리뷰).
    /// </summary>
    public double Now
    {
        get
        {
            if (session.Role != OnlineRole.Guest) return Time.unscaledTimeAsDouble;

            if (cachedFrame != Time.frameCount)
            {
                cachedFrame = Time.frameCount;
                cachedNow = hostClock.HostTimeAt(Time.realtimeSinceStartupAsDouble);
            }

            return cachedNow;
        }
    }

    /// <summary>
    /// 호스트가 정한 값을 이 PC가 갖게 된 순간 그 메시지를 알린다. 자동 테스트 STATE 줄에 쓴다.
    /// 시도 시작(<see cref="InGameMessageType.StartAttempt"/>)은 이 PC가 시도를 시작한 뒤, 레일·스테이지 상태·사망·암살 기록(S-601)은
    /// 호스트가 보낸 뒤와 게스트가 받아 적용한 뒤다.
    /// </summary>
    public event Action<InGameMessage> Synced;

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
        OnlineRole role = DetectRole(manager);
        if (role == OnlineRole.Local)
        {
            enabled = false;
            return;
        }

        if (coopController == null || stageController == null)
        {
            Debug.LogError(LOG_PREFIX + "CoopController와 StageController를 설정해야 온라인 인게임을 진행할 수 있습니다.", this);
            enabled = false;
            return;
        }

        if (role == OnlineRole.Guest) hostClock = new HostClockEstimator();
        // 호스트의 Now는 실시간이다. 게스트는 준비 경고를 쓰지 않는다.
        session = new InGameSession(role, Time.unscaledTimeAsDouble);

        // 첫 Update 전에 전환되므로, 로컬처럼 바로 출발하지 않고 호스트의 출발 시각을 기다린다.
        // 두 컴포넌트의 Awake보다 먼저 불려도 되게 되어 있다(씬 오브젝트의 Awake 순서는 정해져 있지 않다).
        coopController.AttachNetwork(role, () => Now);
        stageController.AttachNetwork(role);
        if (role == OnlineRole.Host)
        {
            coopController.LanesJudged += OnLanesJudged;
            stageController.StageJudged += OnStageJudged;
            stageController.RecordJudged += OnRecordJudged;
            stageController.RetryRequested += OnRetryRequested;
        }
        else
        {
            coopController.OwnInputSubmitted += OnOwnInputSubmitted;
        }

        manager.CustomMessagingManager.RegisterNamedMessageHandler(InGameMessageCodec.MESSAGE_NAME, OnMessage);
        manager.OnClientDisconnectCallback += OnClientDisconnect;
        manager.OnClientStopped += OnLocalStopped;
        manager.OnServerStopped += OnLocalStopped;

        Debug.Log(LOG_PREFIX + $"온라인 인게임을 시작합니다: {role}");
    }

    private void OnDestroy()
    {
        if (session.Role == OnlineRole.Local || manager == null) return;

        if (manager.CustomMessagingManager != null)
            manager.CustomMessagingManager.UnregisterNamedMessageHandler(InGameMessageCodec.MESSAGE_NAME);
        manager.OnClientDisconnectCallback -= OnClientDisconnect;
        manager.OnClientStopped -= OnLocalStopped;
        manager.OnServerStopped -= OnLocalStopped;
        if (coopController != null)
        {
            coopController.LanesJudged -= OnLanesJudged;
            coopController.OwnInputSubmitted -= OnOwnInputSubmitted;
        }

        if (stageController != null)
        {
            stageController.StageJudged -= OnStageJudged;
            stageController.RecordJudged -= OnRecordJudged;
            stageController.RetryRequested -= OnRetryRequested;
        }
    }

    /// <summary>
    /// 호스트: 이번 인게임의 패턴 순서와 첫 시도 시드를 지정한다 (자동 테스트, S-402). 이후 시도는 시드에 1씩 더한다.
    /// 첫 시도는 게스트의 준비 알림을 받아야 시작하므로, 인게임 씬이 불린 직후(sceneLoaded)에 부르면 늦지 않는다.
    /// null이면 씬 설정과 무작위 시드를 쓴다. 첫 시도를 시작한 뒤와 게스트에서는 무시한다.
    /// </summary>
    public void OverridePatterns(ObstacleSpawner.PatternOrder? patternOrder, int? seed)
    {
        session.OverridePatterns(patternOrder, seed);
    }

    /// <summary>
    /// 인게임 씬을 불러오는 동안 상대가 나갔다 (S-702). 끊김 이벤트를 구독하기 전에 지나가 받지 못했으므로, LobbyScene의 흐름이
    /// 들어온 순간의 NGO 상태로 알아내 부른다. 연결이 끊긴 것과 같이 그 자리에서 멈추고 <see cref="Disconnected"/>를 알린다.
    /// NGO가 멈춰 꺼져 있어도(로컬 역할) 부를 수 있다.
    /// </summary>
    public void ReportPeerGoneOnLoad()
    {
        HandleDisconnect();
    }

    /// <summary>호스트: 재시도. 두 PC가 1초 뒤 함께 다시 출발한다 (D-024).</summary>
    private void OnRetryRequested()
    {
        if (!session.CanStartNextAttempt) return;

        BeginNextAttempt();
    }

    /// <summary>게스트: 자기(Player2) 입력을 누른 공통 시각과 함께 호스트로 보낸다.</summary>
    private void OnOwnInputSubmitted(double pressedTime, int move, bool split)
    {
        SendToServer(InGameMessage.Input(session.Attempt, pressedTime, move, split), NetworkDelivery.ReliableSequenced);
    }

    private void Update()
    {
        if (session.IsDisconnected) return;

        if (session.Role == OnlineRole.Guest)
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

        if (session.ConsumeGuestNotReadyWarning(Now))
            Debug.LogWarning(LOG_PREFIX + $"게스트의 시계 준비 알림이 {InGameSession.GUEST_READY_WARNING_SECONDS:0}초 동안 오지 않아 출발하지 않고 기다립니다.");
    }

    /// <summary>호스트: 다음 시도를 정해 게스트에 보내고 함께 시작한다.</summary>
    private void BeginNextAttempt()
    {
        ObstacleSpawner.PatternOrder sceneOrder = obstacleSpawner != null ? obstacleSpawner.CurrentPatternOrder : ObstacleSpawner.PatternOrder.Fixed;
        InGameMessage start = session.StartNextAttempt(Now, sceneOrder, () => UnityEngine.Random.Range(int.MinValue, int.MaxValue));

        SendToGuests(start);
        StartAttempt(start);

        // 시도마다 기록(재시도는 누적, 클리어 뒤에는 0)을 보내 게스트가 같은 값에서 시작한다 (S-601).
        OnRecordJudged(stageController.Record.Snapshot());
    }

    /// <summary>호스트·게스트: 출발 메시지대로 이 PC의 시도를 시작한다.</summary>
    private void StartAttempt(in InGameMessage start)
    {
        Debug.Log(LOG_PREFIX + $"시도 {start.Attempt} 출발 시각 {start.Time:0.000}, 시드 {start.Seed}, 패턴 {start.PatternOrder}");
        stageController.BeginOnlineAttempt(start.Time, start.Seed, start.PatternOrder);
        Synced?.Invoke(start);
    }

    private void OnLanesJudged(double time, LaneSnapshot lanes)
    {
        Relay(InGameMessage.LaneState(session.Attempt, time, lanes));
    }

    private void OnStageJudged(StageSyncKind kind, double time)
    {
        Relay(InGameMessage.StageState(session.Attempt, kind, time));
    }

    private void OnRecordJudged(KillDeathSnapshot record)
    {
        Relay(InGameMessage.RecordState(session.Attempt, record));
    }

    /// <summary>호스트: 판정 결과를 게스트에 보내고 알린다. 연결이 끊긴 뒤(끊긴 순간의 클리어 확정 포함)에는 보내지도 알리지도 않는다.</summary>
    private void Relay(in InGameMessage message)
    {
        if (session.IsDisconnected) return;

        SendToGuests(message);
        Synced?.Invoke(message);
    }

    private void OnMessage(ulong senderClientId, FastBufferReader reader)
    {
        if (session.IsDisconnected) return;

        if (!InGameMessageCodec.TryRead(ref reader, out InGameMessage message))
        {
            Debug.LogWarning(LOG_PREFIX + "알 수 없는 인게임 메시지를 받아 버립니다.");
            return;
        }

        if (session.Role == OnlineRole.Host) HandleOnHost(senderClientId, message);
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
                if (session.OnGuestClockReady()) BeginNextAttempt();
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
        if (!session.IsCurrent(message))
        {
            outcome = GuestInputOutcome.Ignored;
            extraDelay = double.NaN;
        }
        else
        {
            outcome = coopController.ReceiveGuestInput(message.Time, message.Move, message.Split, out extraDelay);
        }

        string input = message.Split ? "Split" : message.Move < 0 ? "Left" : message.Move > 0 ? "Right" : "None";
        Debug.Log(LOG_PREFIX + $"게스트 입력 시도 {message.Attempt} {input} 누른 시각 {message.Time - session.AttemptStartTime:0.000} 추가 지연 {extraDelay * 1000:0.0}ms {outcome}");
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
                session.ApplyStart(message);
                StartAttempt(message);
                break;
            case InGameMessageType.Lanes:
                if (!session.IsCurrent(message)) return;
                coopController.ApplyHostLanes(message.Lanes);
                Synced?.Invoke(message);
                break;
            case InGameMessageType.Stage:
                if (!session.IsCurrent(message)) return;
                stageController.ApplyHostStage(message.Stage, message.Time);
                Synced?.Invoke(message);
                break;
            case InGameMessageType.Record:
                if (!session.IsCurrent(message) || !stageController.ApplyHostRecord(message.Record)) return;
                Synced?.Invoke(message);
                break;
        }
    }

    private void OnClientDisconnect(ulong clientId)
    {
        // 호스트는 게스트가 나간 경우, 게스트는 자기 연결이 끊긴 경우다.
        if (session.Role == OnlineRole.Host && clientId == NetworkManager.ServerClientId) return;

        HandleDisconnect();
    }

    private void OnLocalStopped(bool wasHost)
    {
        HandleDisconnect();
    }

    private void HandleDisconnect()
    {
        if (!session.MarkDisconnected()) return;

        Debug.Log(LOG_PREFIX + $"상대와 연결이 끊겼습니다: 시도 {session.Attempt}, 공통 시간 {Now:0.000}");
        // 로드 중 끊김은 설정을 확인하지 않은 로컬 역할에서도 오므로 확인한다.
        if (stageController != null) stageController.OnPeerDisconnected();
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
        if (session.IsDisconnected || manager == null || !manager.IsListening || manager.CustomMessagingManager == null) return;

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
