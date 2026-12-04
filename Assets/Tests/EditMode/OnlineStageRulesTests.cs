using NUnit.Framework;

/// <summary>
/// 온라인 인게임 시도의 출발 시각·시드·게스트 준비 경고 규칙 (S-402, D-024).
/// </summary>
public class OnlineStageRulesTests
{
    [Test]
    public void StartTime_IsOneSecondLater()
    {
        Assert.AreEqual(11.5, OnlineStageRules.StartTimeFrom(10.5), 1e-9);
    }

    [Test]
    public void Seed_UsesOverridePlusAttempt_OrRandom()
    {
        Assert.AreEqual(77, OnlineStageRules.SeedFor(1, 77, () => 5));
        Assert.AreEqual(78, OnlineStageRules.SeedFor(2, 77, () => 5));
        Assert.AreEqual(int.MinValue, OnlineStageRules.SeedFor(2, int.MaxValue, () => 5), "넘치면 감싼다");
        Assert.AreEqual(5, OnlineStageRules.SeedFor(3, null, () => 5));
    }

    [Test]
    public void GuestNotReady_WarnsOnceAfterTenSeconds()
    {
        Assert.IsFalse(OnlineStageRules.ShouldWarnGuestNotReady(19.9, 10.0, false, false));
        Assert.IsTrue(OnlineStageRules.ShouldWarnGuestNotReady(20.0, 10.0, false, false));
        Assert.IsFalse(OnlineStageRules.ShouldWarnGuestNotReady(25.0, 10.0, false, true), "한 번만");
        Assert.IsFalse(OnlineStageRules.ShouldWarnGuestNotReady(25.0, 10.0, true, false), "이미 출발했으면 경고하지 않는다");
    }
}
