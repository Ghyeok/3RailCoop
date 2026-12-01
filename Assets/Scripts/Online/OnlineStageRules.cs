using System;

/// <summary>인게임에서 이 PC가 맡은 역할. 네트워크 없이 실행하면 한 기기 로컬 플레이다 (S-402).</summary>
public enum OnlineRole
{
    Local,

    /// <summary>Player1을 조작하고 판정한다.</summary>
    Host,

    /// <summary>Player2를 조작하고 호스트의 판정 결과를 보여 준다.</summary>
    Guest
}

/// <summary>호스트가 게스트에 알리는 스테이지 상태 (S-402, D-024).</summary>
public enum StageSyncKind : byte
{
    GameOver = 1,
    Clearing = 2,
    Cleared = 3
}

/// <summary>호스트가 받은 게스트 입력의 처리 결과 (로그, D-024).</summary>
public enum GuestInputOutcome
{
    /// <summary>반영 예정 시각(누른 시각 + 전송 여유)까지 도착했다.</summary>
    OnTime,

    /// <summary>늦게 도착했지만 한도 미만이라 도착한 순간에 반영했다.</summary>
    Late,

    /// <summary>한도 이상 늦어 버렸다.</summary>
    Dropped,

    /// <summary>출발 전에 눌렀거나 진행 중이 아니어서(게임 오버·클리어·다른 시도) 판정에 넣지 않았다.</summary>
    Ignored
}

/// <summary>
/// 온라인 인게임의 출발·전진·장애물 시각 규칙 (S-402, D-024). 로컬도 같은 계산을 쓴다.
/// </summary>
public static class OnlineStageRules
{
    /// <summary>호스트가 출발 시각을 정한 뒤 두 PC가 시작 위치에서 기다리는 시간(초).</summary>
    public const double START_DELAY_SECONDS = 1.0;

    /// <summary>게스트의 시계 추정 완료 알림을 이만큼(초) 기다려도 오지 않으면 호스트가 경고 로그를 한 번 남긴다.</summary>
    public const double GUEST_READY_WARNING_SECONDS = 10.0;

    /// <summary>지금 정하는 출발 시각.</summary>
    public static double StartTimeFrom(double now)
    {
        return now + START_DELAY_SECONDS;
    }

    /// <summary>출발 시각이 정해졌고 그 뒤에 누른 입력만 받는다. 출발 전 입력은 버린다.</summary>
    public static bool AcceptsInput(double pressedTime, double? attemptStartTime)
    {
        return attemptStartTime is double start && pressedTime >= start;
    }

    /// <summary>출발 시각부터 time까지 전진한 거리. 출발 전이거나 출발 시각이 없으면 0이다.</summary>
    public static float DistanceAt(double time, double? attemptStartTime, float forwardSpeed)
    {
        return attemptStartTime is double start ? forwardSpeed * (float)Math.Max(0.0, time - start) : 0f;
    }

    /// <summary>장애물 사이클 index를 생성할 시각. 첫 사이클은 출발 시각이다.</summary>
    public static double CycleSpawnTime(double attemptStartTime, int cycleIndex, float cycleIntervalSeconds)
    {
        return attemptStartTime + cycleIndex * (double)cycleIntervalSeconds;
    }

    /// <summary>
    /// 장애물 사이클 index의 생성 Z. 출발할 때 전진 기준의 Z에 그 사이클 시각까지 전진한 거리와 생성 거리를 더한다.
    /// 프레임 시각과 관계없이 정해지므로 두 PC가 같은 위치에 만든다.
    /// </summary>
    public static float CycleSpawnZ(float referenceStartZ, int cycleIndex, float cycleIntervalSeconds, float forwardSpeed, float spawnDistance)
    {
        return referenceStartZ + forwardSpeed * (float)(cycleIndex * (double)cycleIntervalSeconds) + spawnDistance;
    }

    /// <summary>
    /// 시도의 패턴 시드. 시드를 지정했으면(자동 테스트) 첫 시도는 그 값, 이후 시도는 1씩 더한 값이고, 아니면 무작위다.
    /// </summary>
    public static int SeedFor(int attempt, int? seedOverride, Func<int> randomSeed)
    {
        return seedOverride is int seed ? unchecked(seed + attempt - 1) : randomSeed();
    }

    /// <summary>게스트의 시계 추정 완료 알림을 기다린 시간이 경고할 만큼 지났는지.</summary>
    public static bool ShouldWarnGuestNotReady(double now, double waitingSince, bool started, bool alreadyWarned)
    {
        return !started && !alreadyWarned && now - waitingSince >= GUEST_READY_WARNING_SECONDS;
    }

    /// <summary>
    /// 연결이 끊긴 순간 클리어로 처리해야 하는지. 클리어가 확정(Clearing)된 뒤면 장애물이 사라지기를 기다리지 않고 바로 클리어 화면으로 확정한다.
    /// 진행 중이면 그 자리에서 멈추기만 하고, 게임 오버·클리어 화면이면 그대로 둔다 (D-024).
    /// </summary>
    public static bool ClearsOnDisconnect(StageState state)
    {
        return state == StageState.Clearing;
    }

    /// <summary>
    /// 게스트가 누른 시각. 게스트 시계가 앞서 도착 시각보다 뒤라고 적혀 와도 도착 시각보다 늦게 보지 않는다.
    /// </summary>
    public static double ClampPressedTime(double pressedTime, double arrivalTime)
    {
        return Math.Min(pressedTime, arrivalTime);
    }

    /// <summary>반영 예정 시각(누른 시각 + 전송 여유)보다 늦게 도착한 시간(초). 제때 도착했으면 0 이하다.</summary>
    public static double ExtraDelay(double pressedTime, double arrivalTime, float transmissionMarginSeconds)
    {
        return arrivalTime - (pressedTime + transmissionMarginSeconds);
    }

    /// <summary>
    /// <see cref="CoopInputTimeline.Receive"/>의 결과와 시각으로 처리 결과를 나눈다. 받아들였으면 반영 예정 시각까지 도착했는지로 제때·늦음을 가른다.
    /// 경계는 Receive와 같게 반영 예정 시각을 float로 맞춰 비교한다.
    /// </summary>
    public static GuestInputOutcome ClassifyGuestInput(bool accepted, float pressedTime, float arrivalTime, float transmissionMarginSeconds)
    {
        if (!accepted) return GuestInputOutcome.Dropped;

        float dueTime = (float)(pressedTime + transmissionMarginSeconds);
        return arrivalTime > dueTime ? GuestInputOutcome.Late : GuestInputOutcome.OnTime;
    }
}

/// <summary>
/// 호스트가 판정한 두 플레이어 레일과 합체 상태. 게스트는 받은 대로 보여 준다 (S-402).
/// 같은 레일(합체 확인 중·합체 중)이면 지금 분리할 때 각자 갈 레일도 담는다 (D-021 표시).
/// </summary>
public readonly struct LaneSnapshot : IEquatable<LaneSnapshot>
{
    public readonly int Player1Lane;
    public readonly int Player2Lane;
    public readonly bool Merged;
    public readonly bool SameLane;
    public readonly int Player1SplitLane;
    public readonly int Player2SplitLane;

    public LaneSnapshot(int player1Lane, int player2Lane, bool merged, bool sameLane, int player1SplitLane, int player2SplitLane)
    {
        Player1Lane = player1Lane;
        Player2Lane = player2Lane;
        Merged = merged;
        SameLane = sameLane;
        Player1SplitLane = sameLane ? player1SplitLane : 0;
        Player2SplitLane = sameLane ? player2SplitLane : 0;
    }

    public static LaneSnapshot From(CoopLanes lanes)
    {
        bool sameLane = lanes.TryGetSplitLanes(out int split1, out int split2);
        return new LaneSnapshot(lanes.Player1Lane, lanes.Player2Lane, lanes.IsMerged, sameLane, split1, split2);
    }

    /// <summary>시작 레일 상태 (합체·확인 없음).</summary>
    public static LaneSnapshot AtStart(int player1Lane, int player2Lane)
    {
        return new LaneSnapshot(player1Lane, player2Lane, false, false, 0, 0);
    }

    public bool Equals(LaneSnapshot other)
    {
        return Player1Lane == other.Player1Lane && Player2Lane == other.Player2Lane && Merged == other.Merged
            && SameLane == other.SameLane && Player1SplitLane == other.Player1SplitLane && Player2SplitLane == other.Player2SplitLane;
    }

    public override bool Equals(object obj)
    {
        return obj is LaneSnapshot other && Equals(other);
    }

    public override int GetHashCode()
    {
        return (((Player1Lane * 4 + Player2Lane) * 2 + (Merged ? 1 : 0)) * 2 + (SameLane ? 1 : 0)) * 16 + Player1SplitLane * 4 + Player2SplitLane;
    }
}
