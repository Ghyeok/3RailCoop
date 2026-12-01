using NUnit.Framework;

/// <summary>
/// 게스트의 호스트 시각 추정 (S-402, D-024): 최근 표본 중 왕복 시간이 가장 짧은 표본의 시차, 서서히 따라가기와 크게 어긋날 때 바로 맞추기.
/// </summary>
public class HostClockEstimatorTests
{
    private const double TOLERANCE = 1e-9;

    [Test]
    public void FirstSample_UsesHalfRoundTrip()
    {
        // 게스트 10초에 보내 10.1초에 받았고 호스트는 답할 때 50초였다 → 받은 순간 호스트는 50.05초.
        var clock = new HostClockEstimator();

        Assert.IsTrue(clock.AddSample(10.0, 50.0, 10.1));

        Assert.AreEqual(50.05, clock.HostTimeAt(10.1), TOLERANCE);
        Assert.AreEqual(0.1, clock.MinRoundTripSeconds, TOLERANCE);
        Assert.AreEqual(0.1, clock.LastRoundTripSeconds, TOLERANCE);
    }

    [Test]
    public void IsReady_AfterThreeSamples()
    {
        var clock = new HostClockEstimator();

        for (int i = 0; i < HostClockEstimator.READY_SAMPLE_COUNT; i++)
        {
            Assert.IsFalse(clock.IsReady);
            clock.AddSample(i, 40 + i, i + 0.05);
        }

        Assert.IsTrue(clock.IsReady);
        Assert.AreEqual(3, clock.SampleCount);
    }

    [Test]
    public void SlowSample_IsFiltered_ByShortestRoundTrip()
    {
        // 짧은 왕복(0.04초) 표본의 시차는 40초다. 지연이 튄 표본(왕복 0.5초, 호스트 답이 늦게 처리됨)은 시차가 다르지만 쓰지 않는다.
        var clock = new HostClockEstimator();
        clock.AddSample(0.0, 40.02, 0.04);
        clock.AddSample(1.0, 41.4, 1.5);

        Assert.AreEqual(0.04, clock.MinRoundTripSeconds, TOLERANCE);
        Assert.AreEqual(0.5, clock.LastRoundTripSeconds, TOLERANCE);
        Assert.AreEqual(42.0, clock.HostTimeAt(2.0), TOLERANCE);
    }

    [Test]
    public void OldSamples_LeaveWindow()
    {
        // 짧은 왕복 표본도 최근 10개 밖으로 밀려나면 쓰지 않는다.
        var clock = new HostClockEstimator();
        clock.AddSample(0.0, 40.01, 0.02);
        for (int i = 1; i <= HostClockEstimator.SAMPLE_WINDOW; i++)
            clock.AddSample(i, 40 + i + 0.05, i + 0.1);

        Assert.AreEqual(0.1, clock.MinRoundTripSeconds, TOLERANCE);
    }

    [Test]
    public void SmallChange_IsFollowedSlowly()
    {
        var clock = new HostClockEstimator();
        clock.AddSample(0.0, 40.05, 0.1);
        Assert.AreEqual(40.1, clock.HostTimeAt(0.1), TOLERANCE, "시차 40초");

        // 더 짧은 왕복 표본이 시차 40.1초를 알려 준다(0.1초 차이, 0.25초 미만).
        clock.AddSample(1.0, 41.11, 1.02);

        // 1초 지나면 0.05초만 따라간다.
        Assert.AreEqual(1.1 + 40.05, clock.HostTimeAt(1.1), TOLERANCE);
        Assert.AreEqual(2.1 + 40.1, clock.HostTimeAt(2.1), TOLERANCE, "다음 1초 뒤 새 시차에 닿는다");
        Assert.AreEqual(5.0 + 40.1, clock.HostTimeAt(5.0), TOLERANCE, "닿은 뒤에는 넘어가지 않는다");
    }

    [Test]
    public void LargeChange_IsAppliedAtOnce()
    {
        var clock = new HostClockEstimator();
        clock.AddSample(0.0, 40.05, 0.1);
        clock.HostTimeAt(0.1);

        // 시차가 0.25초 이상 바뀌면 바로 맞춘다.
        clock.AddSample(1.0, 41.3, 1.0);

        Assert.AreEqual(1.0 + 40.3, clock.HostTimeAt(1.0), TOLERANCE);
    }

    [Test]
    public void ExactlySnapThreshold_IsAppliedAtOnce()
    {
        var clock = new HostClockEstimator();
        clock.AddSample(0.0, 40.0, 0.0);
        clock.HostTimeAt(0.0);

        clock.AddSample(1.0, 1.0 + 40.0 + HostClockEstimator.SNAP_THRESHOLD_SECONDS, 1.0);

        Assert.AreEqual(1.0 + 40.0 + HostClockEstimator.SNAP_THRESHOLD_SECONDS, clock.HostTimeAt(1.0), TOLERANCE);
    }

    [Test]
    public void ReceivedBeforeSent_IsRejected()
    {
        var clock = new HostClockEstimator();

        Assert.IsFalse(clock.AddSample(1.0, 40.0, 0.9));
        Assert.AreEqual(0, clock.SampleCount);
        Assert.AreEqual(5.0, clock.HostTimeAt(5.0), TOLERANCE, "표본이 없으면 시차 0");
    }
}
