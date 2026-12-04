using System;

/// <summary>
/// 온라인 인게임 한 판의 시도·준비·끊김 상태 (S-402, D-024). <see cref="InGameNetwork"/>가 메시지를 주고받고, 이 클래스가 다음 규칙을 정한다.
/// - 호스트는 게스트의 시계 준비 알림을 받으면 첫 시도를 시작하고, 준비 전과 끊긴 뒤에는 재시도를 받지 않는다.
/// - 출발 시각은 정한 시각 + <see cref="START_DELAY_SECONDS"/>이고, 시도 번호는 1부터 차례로 센다.
/// - 지난 시도의 메시지는 버리고, 끊김은 한 번만 처리한다.
/// </summary>
public sealed class InGameSession
{
    /// <summary>호스트가 출발 시각을 정한 뒤 두 PC가 시작 위치에서 기다리는 시간(초).</summary>
    public const double START_DELAY_SECONDS = 1.0;

    /// <summary>게스트의 시계 추정 완료 알림을 이만큼(초) 기다려도 오지 않으면 호스트가 경고 로그를 한 번 남긴다.</summary>
    public const double GUEST_READY_WARNING_SECONDS = 10.0;

    private readonly double waitingSince;
    private ObstacleSpawner.PatternOrder? patternOrderOverride;
    private int? seedOverride;
    private bool guestReady;
    private bool warnedGuestNotReady;

    /// <param name="role">이 PC의 역할.</param>
    /// <param name="now">게스트 준비를 기다리기 시작한 시각(호스트 시계). 호스트만 쓴다.</param>
    public InGameSession(OnlineRole role, double now)
    {
        Role = role;
        waitingSince = now;
    }

    public OnlineRole Role { get; }

    /// <summary>지금 시도 번호. 첫 출발 전에는 0이다.</summary>
    public int Attempt { get; private set; }

    /// <summary>지금 시도의 출발 시각(공통 시간).</summary>
    public double AttemptStartTime { get; private set; }

    /// <summary>상대와 연결이 끊겼는지.</summary>
    public bool IsDisconnected { get; private set; }

    /// <summary>호스트: 다음 재시도를 시작할 수 있는지. 게스트가 준비되기 전과 끊긴 뒤에는 false다.</summary>
    public bool CanStartNextAttempt => Role == OnlineRole.Host && guestReady && !IsDisconnected;

    /// <summary>
    /// 호스트: 이번 인게임의 패턴 순서와 첫 시도 시드를 지정한다 (자동 테스트, S-402). 이후 시도는 시드에 1씩 더한다.
    /// null이면 씬 설정과 무작위 시드를 쓴다. 첫 시도를 시작한 뒤와 게스트에서는 무시한다.
    /// </summary>
    public void OverridePatterns(ObstacleSpawner.PatternOrder? patternOrder, int? seed)
    {
        if (Role != OnlineRole.Host || Attempt > 0) return;

        patternOrderOverride = patternOrder;
        seedOverride = seed;
    }

    /// <summary>호스트: 게스트가 시계 준비를 알렸다. 첫 시도를 지금 시작해야 하면(아직 시작하지 않았으면) true다.</summary>
    public bool OnGuestClockReady()
    {
        guestReady = true;
        return Attempt == 0;
    }

    /// <summary>
    /// 호스트: 다음 시도를 정한다. 출발 시각은 now + <see cref="START_DELAY_SECONDS"/>이고, 시드는 지정값이 없으면 randomSeed로 정한다.
    /// 게스트에 보낼 출발 메시지를 돌려준다.
    /// </summary>
    public InGameMessage StartNextAttempt(double now, ObstacleSpawner.PatternOrder scenePatternOrder, Func<int> randomSeed)
    {
        Attempt++;
        AttemptStartTime = now + START_DELAY_SECONDS;
        int seed = seedOverride is int first ? unchecked(first + Attempt - 1) : randomSeed();
        return InGameMessage.StartAttempt(Attempt, AttemptStartTime, seed, patternOrderOverride ?? scenePatternOrder);
    }

    /// <summary>호스트: 게스트 준비를 기다린 지 <see cref="GUEST_READY_WARNING_SECONDS"/>가 지났으면 한 번만 true다. 첫 시도를 시작했으면 false다.</summary>
    public bool ConsumeGuestNotReadyWarning(double now)
    {
        bool due = Attempt == 0 && !warnedGuestNotReady && now - waitingSince >= GUEST_READY_WARNING_SECONDS;
        if (due) warnedGuestNotReady = true;
        return due;
    }

    /// <summary>게스트: 호스트가 보낸 출발 메시지로 시도 번호와 출발 시각을 맞춘다.</summary>
    public void ApplyStart(in InGameMessage start)
    {
        Attempt = start.Attempt;
        AttemptStartTime = start.Time;
    }

    /// <summary>지금 시도의 메시지인지. 지난 시도의 메시지는 버린다.</summary>
    public bool IsCurrent(in InGameMessage message)
    {
        return message.Attempt == Attempt;
    }

    /// <summary>연결이 끊겼다. 처음일 때만 true다.</summary>
    public bool MarkDisconnected()
    {
        if (IsDisconnected) return false;

        IsDisconnected = true;
        return true;
    }
}
