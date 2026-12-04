using NUnit.Framework;

/// <summary>
/// 온라인 호스트가 입력을 판정 코드에 넣기 전의 시각 규칙과 처리 결과 (S-402, D-024).
/// </summary>
public class OnlineInputRulesTests
{
    private const float MARGIN = 0.06f;

    [Test]
    public void PressedTime_IsNotLaterThanArrival()
    {
        Assert.AreEqual(5.0, OnlineInputRules.ClampPressedTime(5.2, 5.0), 1e-9, "보낸 쪽 시계가 앞선 경우");
        Assert.AreEqual(4.9, OnlineInputRules.ClampPressedTime(4.9, 5.0), 1e-9);
    }

    [Test]
    public void ExtraDelay_IsArrivalAfterDueTime()
    {
        Assert.AreEqual(-0.02, OnlineInputRules.ExtraDelay(10.0, 10.04, MARGIN), 1e-6);
        Assert.AreEqual(0.05, OnlineInputRules.ExtraDelay(10.0, 10.11, MARGIN), 1e-6);
    }

    [TestCase(InputArrival.OnTime, GuestInputOutcome.OnTime)]
    [TestCase(InputArrival.Late, GuestInputOutcome.Late)]
    [TestCase(InputArrival.Dropped, GuestInputOutcome.Dropped)]
    public void Outcome_FollowsTimelineArrival(InputArrival arrival, GuestInputOutcome expected)
    {
        Assert.AreEqual(expected, OnlineInputRules.ToOutcome(arrival));
    }
}
