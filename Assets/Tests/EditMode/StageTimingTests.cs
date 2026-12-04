using NUnit.Framework;

/// <summary>
/// 출발 시각 기준의 입력·전진·장애물 시각 규칙 (S-402, D-024).
/// </summary>
public class StageTimingTests
{
    [TestCase(9.99, false)]
    [TestCase(10.0, true)]
    [TestCase(12.0, true)]
    public void Input_BeforeStart_IsIgnored(double pressedTime, bool accepted)
    {
        Assert.AreEqual(accepted, StageTiming.AcceptsInput(pressedTime, 10.0));
    }

    [Test]
    public void Input_WithoutStartTime_IsIgnored()
    {
        Assert.IsFalse(StageTiming.AcceptsInput(100.0, null), "출발 시각을 받기 전(대기 중)");
    }

    [Test]
    public void Distance_CountsFromStartTime()
    {
        Assert.AreEqual(0f, StageTiming.DistanceAt(9.0, 10.0, 5f), "출발 전에는 시작 위치");
        Assert.AreEqual(0f, StageTiming.DistanceAt(10.0, 10.0, 5f));
        Assert.AreEqual(7.5f, StageTiming.DistanceAt(11.5, 10.0, 5f), 1e-5f);
        Assert.AreEqual(0f, StageTiming.DistanceAt(11.5, null, 5f), "출발 시각이 없으면 0");
    }

    [Test]
    public void CycleTimeAndZ_DependOnlyOnIndex()
    {
        // 사이클 간격 1.5초, 속도 5, 생성 거리 20 → 사이클 i는 출발 + 1.5i초에 시작 Z + 7.5i + 20.
        Assert.AreEqual(10.0, StageTiming.CycleSpawnTime(10.0, 0, 1.5f), 1e-9);
        Assert.AreEqual(14.5, StageTiming.CycleSpawnTime(10.0, 3, 1.5f), 1e-9);
        Assert.AreEqual(20f, StageTiming.CycleSpawnZ(0f, 0, 1.5f, 5f, 20f), 1e-5f);
        Assert.AreEqual(1f + 22.5f + 20f, StageTiming.CycleSpawnZ(1f, 3, 1.5f, 5f, 20f), 1e-4f);
    }

    [Test]
    public void CycleZ_EqualsForwardPositionAtCycleTime_PlusSpawnDistance()
    {
        // 생성 위치는 그 사이클 시각의 전진 기준 위치 + 생성 거리다. 생성하는 프레임이 늦어도 같은 위치다.
        const double start = 100.0;
        const float interval = 1.5f;
        for (int i = 0; i < 30; i++)
        {
            double cycleTime = StageTiming.CycleSpawnTime(start, i, interval);
            float expected = 2f + StageTiming.DistanceAt(cycleTime, start, 5f) + 20f;
            Assert.AreEqual(expected, StageTiming.CycleSpawnZ(2f, i, interval, 5f, 20f), 1e-3f, $"사이클 {i}");
        }
    }
}
