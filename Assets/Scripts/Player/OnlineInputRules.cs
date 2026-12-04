using System;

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
/// 온라인 호스트가 입력을 <see cref="CoopInputTimeline"/>에 넣기 전에 쓰는 시각 규칙 (S-402, D-024).
/// </summary>
public static class OnlineInputRules
{
    /// <summary>
    /// 입력을 누른 시각. 보낸 쪽 시계가 앞서 도착 시각보다 뒤라고 적혀 와도 도착 시각보다 늦게 보지 않는다.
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

    /// <summary>판정 코드가 정한 도착 결과를 로그용 처리 결과로 옮긴다.</summary>
    public static GuestInputOutcome ToOutcome(InputArrival arrival)
    {
        switch (arrival)
        {
            case InputArrival.OnTime: return GuestInputOutcome.OnTime;
            case InputArrival.Late: return GuestInputOutcome.Late;
            case InputArrival.Dropped: return GuestInputOutcome.Dropped;
            default: throw new System.ArgumentOutOfRangeException(nameof(arrival), arrival, "처리 결과가 정해지지 않은 도착 결과");
        }
    }
}
