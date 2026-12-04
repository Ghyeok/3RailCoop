using NUnit.Framework;

/// <summary>
/// 클리어 지점 규칙: 판정 거리, 진행 바 분모, 클리어 화면 보류 (S-306, D-017, D-015).
/// </summary>
public class ClearPointTests
{
    private const float START_Z = 10f;
    private const float MARGIN = 2f;
    private const float FALLBACK = 100f;
    private const float INTERVAL = 1f;
    private const float SPEED = 5f;

    [Test]
    public void WithoutSpawner_UsesFallbackAndDoesNotHold()
    {
        ClearPoint clear = ClearPoint.WithoutSpawner(FALLBACK);

        Assert.AreEqual(FALLBACK, clear.JudgeDistance);
        Assert.AreEqual(FALLBACK, clear.ProgressDistance);
        Assert.IsFalse(clear.HoldsClearScreen);
    }

    [Test]
    public void BeforeSpawnerPlans_Unknown()
    {
        // 스포너가 활성이지만 아직 Start 전: 목표 거리로 바꾸면 진행 바 분모가 한 프레임 바뀌므로 무한대로 둔다.
        ClearPoint clear = From(null, 0);

        Assert.IsTrue(float.IsPositiveInfinity(clear.JudgeDistance));
        Assert.IsTrue(float.IsPositiveInfinity(clear.ProgressDistance));
        Assert.IsFalse(clear.HoldsClearScreen);
    }

    [Test]
    public void EmptySchedule_UsesFallback()
    {
        // 설정 오류(프리팹·전진 기준 없음)로 생성할 수 없는 스포너는 빈 일정을 둔다.
        ClearPoint clear = From(new ObstacleSchedule(new int[0]), 0);

        Assert.AreEqual(FALLBACK, clear.JudgeDistance);
        Assert.AreEqual(FALLBACK, clear.ProgressDistance);
        Assert.IsFalse(clear.HoldsClearScreen);
    }

    [Test]
    public void BeforeFinalObstacle_JudgeUnknown_ProgressUsesEstimate()
    {
        var schedule = new ObstacleSchedule(new[] { 0, 0, 0, 1, 0 });
        schedule.MarkSpawned(12f, false);

        ClearPoint clear = From(schedule, 0);

        Assert.IsTrue(float.IsPositiveInfinity(clear.JudgeDistance));
        Assert.AreEqual(27f - START_Z + MARGIN, clear.ProgressDistance, 1e-5f, "예상 Z 27 + 여유");
        Assert.IsFalse(clear.HoldsClearScreen);
    }

    [Test]
    public void BeforeFirstCycle_ProgressUnknown()
    {
        ClearPoint clear = From(new ObstacleSchedule(new[] { 0, 1 }), 0);

        Assert.IsTrue(float.IsPositiveInfinity(clear.JudgeDistance));
        Assert.IsTrue(float.IsPositiveInfinity(clear.ProgressDistance));
    }

    [Test]
    public void AfterFinalObstacle_JudgesAtFinalObstaclePlusMargin_WithoutWaitingForEmptyCycles()
    {
        var schedule = new ObstacleSchedule(new[] { 0, 1, 0, 0 });
        schedule.MarkSpawned(12f, false);
        schedule.MarkSpawned(160f, true);

        ClearPoint clear = From(schedule, 1);

        Assert.AreEqual(152f, clear.JudgeDistance, 1e-4f, "160 − 10 + 2");
        Assert.AreEqual(clear.JudgeDistance, clear.ProgressDistance);
        Assert.IsTrue(clear.HoldsClearScreen, "마지막 장애물 사이클이 남아 있다");
    }

    [Test]
    public void AllCyclesSpawned_StillHoldsWhileFinalObstaclesRemain()
    {
        // 뒤따르는 빈 사이클까지 모두 생성해도 장애물이 남아 있으면 클리어 화면을 미루고, 판정 거리는 목표 거리가 아니라 마지막 장애물 기준이다.
        var schedule = new ObstacleSchedule(new[] { 1, 0, 0 });
        schedule.MarkSpawned(20f, true);
        schedule.MarkSpawned(25f, false);
        schedule.MarkSpawned(30f, false);

        ClearPoint clear = From(schedule, 1);

        Assert.IsTrue(schedule.IsComplete);
        Assert.IsTrue(clear.HoldsClearScreen);
        Assert.AreEqual(20f - START_Z + MARGIN, clear.JudgeDistance, 1e-5f);
    }

    [Test]
    public void AfterFinalObstacle_ReleasesClearScreen_WhenNoObstacleRemains()
    {
        var schedule = new ObstacleSchedule(new[] { 1, 0 });
        schedule.MarkSpawned(20f, true);

        Assert.IsFalse(From(schedule, 0).HoldsClearScreen);
    }

    [Test]
    public void BeforeFinalObstacle_DoesNotHold_EvenIfObstaclesRemain()
    {
        // 앞 패턴의 장애물이 남아 있어도 마지막 장애물 사이클을 아직 생성하지 않았으면 클리어 화면을 미룰 이유가 아니다.
        var schedule = new ObstacleSchedule(new[] { 1, 0, 1 });
        schedule.MarkSpawned(20f, true);

        Assert.IsFalse(From(schedule, 3).HoldsClearScreen);
    }

    [Test]
    public void CompleteWithoutObstacles_UsesFallback()
    {
        var schedule = new ObstacleSchedule(new[] { 0, 0 });
        schedule.MarkSpawned(12f, false);
        Assert.IsTrue(float.IsPositiveInfinity(From(schedule, 0).JudgeDistance), "남은 사이클이 있으면 아직 모른다");

        schedule.MarkSpawned(17f, false);
        ClearPoint clear = From(schedule, 0);

        Assert.AreEqual(FALLBACK, clear.JudgeDistance);
        Assert.AreEqual(FALLBACK, clear.ProgressDistance);
        Assert.IsFalse(clear.HoldsClearScreen);
    }

    private static ClearPoint From(ObstacleSchedule schedule, int remainingObstacles)
    {
        return ClearPoint.From(schedule, remainingObstacles, START_Z, MARGIN, FALLBACK, INTERVAL, SPEED);
    }
}
