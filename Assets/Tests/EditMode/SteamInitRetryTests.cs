using NUnit.Framework;

/// <summary>
/// 버튼과 관계없는 Steam 초기화 주기 재시도 (S-403).
/// </summary>
public class SteamInitRetryTests
{
    [TestCase(0)]
    [TestCase(5.5)]
    public void ShouldTry_FirstCallTriesImmediately(double now)
    {
        var retry = new SteamInitRetry(1);

        Assert.IsTrue(retry.ShouldTry(now));
    }

    [Test]
    public void ShouldTry_WaitsIntervalBetweenTries()
    {
        var retry = new SteamInitRetry(1);
        Assert.IsTrue(retry.ShouldTry(0));

        Assert.IsFalse(retry.ShouldTry(0));
        Assert.IsFalse(retry.ShouldTry(0.5));
        Assert.IsFalse(retry.ShouldTry(0.99));
        Assert.IsTrue(retry.ShouldTry(1));
        Assert.IsFalse(retry.ShouldTry(1.5));
        Assert.IsTrue(retry.ShouldTry(2));
    }

    [Test]
    public void ShouldTry_AfterLongGap_TriesOnceThenWaitsFullInterval()
    {
        // 프레임이 오래 멈춰도 밀린 횟수만큼 몰아서 시도하지 않는다.
        var retry = new SteamInitRetry(1);
        Assert.IsTrue(retry.ShouldTry(0));

        Assert.IsTrue(retry.ShouldTry(10));
        Assert.IsFalse(retry.ShouldTry(10));
        Assert.IsFalse(retry.ShouldTry(10.9));
        Assert.IsTrue(retry.ShouldTry(11));
    }
}
