using NUnit.Framework;

/// <summary>
/// 한 시도의 사이클 생성 진행 상태: 마지막 장애물 사이클과 예상 Z (S-306, D-017, D-015).
/// </summary>
public class ObstacleScheduleTests
{
    // 사이클 0 1 0 2 0 0: 마지막 장애물 사이클은 3이다.
    private static readonly int[] Cycles = { 0, 1, 0, 2, 0, 0 };

    [Test]
    public void FinalObstacleCycle_IsLastNonEmptyCycle()
    {
        Assert.AreEqual(3, new ObstacleSchedule(Cycles).FinalObstacleCycle);
        Assert.AreEqual(-1, new ObstacleSchedule(new[] { 0, 0 }).FinalObstacleCycle, "장애물 없음");
    }

    [Test]
    public void HasSpawnedFinalObstacle_FalseUntilFinalObstacleCycle()
    {
        var schedule = new ObstacleSchedule(Cycles);
        Assert.IsFalse(schedule.HasSpawnedFinalObstacle, "생성 전");

        SpawnCycles(schedule, 2);
        Assert.IsFalse(schedule.HasSpawnedFinalObstacle, "앞 패턴의 장애물만 생성");

        SpawnCycles(schedule, 1);
        Assert.IsFalse(schedule.HasSpawnedFinalObstacle);

        SpawnCycles(schedule, 1);
        Assert.IsTrue(schedule.HasSpawnedFinalObstacle);
    }

    [Test]
    public void HasSpawnedFinalObstacle_DoesNotWaitForTrailingEmptyCycles()
    {
        var schedule = new ObstacleSchedule(Cycles);
        SpawnCycles(schedule, 4);

        Assert.IsTrue(schedule.HasSpawnedFinalObstacle, "뒤따르는 빈 사이클 4, 5가 남아 있어도 판정 지점을 안다");
        Assert.IsFalse(schedule.IsComplete);

        SpawnCycles(schedule, 2);
        Assert.IsTrue(schedule.HasSpawnedFinalObstacle);
        Assert.IsTrue(schedule.IsComplete);
    }

    [Test]
    public void WithoutObstacles_NeverSpawnsFinalObstacle()
    {
        var schedule = new ObstacleSchedule(new[] { 0, 0 });
        SpawnCycles(schedule, 2);

        Assert.IsTrue(schedule.IsComplete);
        Assert.IsFalse(schedule.HasSpawnedFinalObstacle);
        Assert.IsNull(schedule.LatestObstacleZ);
    }

    [Test]
    public void EmptySchedule_IsCompleteFromStart()
    {
        var schedule = new ObstacleSchedule(new int[0]);

        Assert.IsTrue(schedule.IsComplete, "설정 오류로 생성할 수 없는 스포너");
        Assert.IsNull(schedule.EstimateFinalObstacleZ(1f, 5f));
    }

    [Test]
    public void LatestObstacleZ_KeepsLastCycleWithObstacles()
    {
        var schedule = new ObstacleSchedule(Cycles);
        schedule.MarkSpawned(10f, false);
        Assert.IsNull(schedule.LatestObstacleZ);

        schedule.MarkSpawned(15f, true);
        schedule.MarkSpawned(20f, false);
        Assert.AreEqual(15f, schedule.LatestObstacleZ);
        Assert.AreEqual(3, schedule.NextCycleIndex);
    }

    [Test]
    public void Estimate_AdvancesByIntervalTimesSpeedPerRemainingCycle()
    {
        var schedule = new ObstacleSchedule(new[] { 0, 0, 0, 1, 0 });
        Assert.IsNull(schedule.EstimateFinalObstacleZ(1f, 5f), "한 사이클도 생성하기 전");

        // 사이클 0을 Z 12에 생성 → 마지막 장애물 사이클 3까지 남은 사이클 3, 간격 1초, 속도 5.
        schedule.MarkSpawned(12f, false);
        Assert.AreEqual(27f, schedule.EstimateFinalObstacleZ(1f, 5f).Value, 1e-6f);

        // 실제 생성 Z로 다시 맞춘다.
        schedule.MarkSpawned(18f, false);
        Assert.AreEqual(28f, schedule.EstimateFinalObstacleZ(1f, 5f).Value, 1e-6f);
    }

    [Test]
    public void Estimate_UsesActualZ_AfterFinalObstacle()
    {
        var schedule = new ObstacleSchedule(new[] { 0, 1, 0, 0 });
        schedule.MarkSpawned(12f, false);
        schedule.MarkSpawned(17f, true);
        schedule.MarkSpawned(22f, false);

        Assert.AreEqual(17f, schedule.EstimateFinalObstacleZ(1f, 5f), "뒤따르는 빈 사이클과 관계없이 실제 Z");
    }

    [Test]
    public void Estimate_NullWithoutObstacles()
    {
        var schedule = new ObstacleSchedule(new[] { 0, 0 });
        schedule.MarkSpawned(12f, false);

        Assert.IsNull(schedule.EstimateFinalObstacleZ(1f, 5f));
    }

    private static void SpawnCycles(ObstacleSchedule schedule, int count)
    {
        for (int i = 0; i < count; i++)
        {
            int index = schedule.NextCycleIndex;
            schedule.MarkSpawned(index * 5f, schedule.Cycles[index] != 0);
        }
    }
}
