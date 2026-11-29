using NUnit.Framework;

/// <summary>
/// 인게임 진행 바 값 (S-602, D-015).
/// </summary>
public class StageProgressTests
{
    [Test]
    public void Ratio_IsDistanceOverClearDistance()
    {
        Assert.AreEqual(0.25f, StageProgress.GetRatio(25f, 100f), 1e-6f);
    }

    [TestCase(-5f, 100f, 0f)]
    [TestCase(150f, 100f, 1f)]
    [TestCase(10f, float.PositiveInfinity, 0f)]
    [TestCase(10f, 0f, 0f)]
    public void Ratio_ClampsAndHandlesUnknownClearDistance(float distance, float clearDistance, float expected)
    {
        Assert.AreEqual(expected, StageProgress.GetRatio(distance, clearDistance));
    }

    [Test]
    public void Update_RisesEveryFrameWithDistance()
    {
        var progress = new StageProgress();

        progress.Update(10f, 100f);
        Assert.AreEqual(0.1f, progress.Value, 1e-6f);

        progress.Update(10.5f, 100f);
        Assert.AreEqual(0.105f, progress.Value, 1e-6f);
    }

    [Test]
    public void Update_DoesNotDecreaseWhenClearDistanceGrows()
    {
        // 무작위 모드에서 예상 클리어 거리가 조금 더 긴 실제 값으로 바뀌어도 진행 바가 뒤로 가지 않는다.
        var progress = new StageProgress();
        progress.Update(90f, 100f);

        progress.Update(91f, 110f);
        Assert.AreEqual(0.9f, progress.Value, 1e-6f);

        progress.Update(108f, 110f);
        Assert.AreEqual(108f / 110f, progress.Value, 1e-6f);
    }

    [Test]
    public void Update_KeepsValueWhileClearDistanceUnknown()
    {
        var progress = new StageProgress();
        progress.Update(30f, 100f);

        progress.Update(31f, float.PositiveInfinity);

        Assert.AreEqual(0.3f, progress.Value, 1e-6f);
    }

    [Test]
    public void Reset_ReturnsToZero()
    {
        var progress = new StageProgress();
        progress.Update(100f, 100f);

        progress.Reset();

        Assert.AreEqual(0f, progress.Value);
    }

    [Test]
    public void EstimateLastObstacleZ_AdvancesByIntervalTimesSpeedPerRemainingCycle()
    {
        // 최근 사이클 생성 Z 12, 남은 사이클 3, 간격 1초, 속도 5.
        Assert.AreEqual(27f, StageProgress.EstimateLastObstacleZ(12f, 3, 1f, 5f), 1e-6f);
        Assert.AreEqual(12f, StageProgress.EstimateLastObstacleZ(12f, 0, 1f, 5f), 1e-6f);
    }
}
