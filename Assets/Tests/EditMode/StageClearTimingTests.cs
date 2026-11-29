using NUnit.Framework;

/// <summary>
/// 클리어 판정 지점을 아는 시점과 클리어 화면 표시 조건 (S-306, D-017).
/// </summary>
public class StageClearTimingTests
{
    [Test]
    public void HasSpawnedLastObstacle_FalseUntilLastObstacleCycle()
    {
        // 사이클 0 1 0 2 0 0: 마지막 장애물 사이클은 3이다.
        Assert.IsFalse(StageClearTiming.HasSpawnedLastObstacle(-1, 3), "생성 전");
        Assert.IsFalse(StageClearTiming.HasSpawnedLastObstacle(1, 3), "앞 패턴의 장애물만 생성");
        Assert.IsFalse(StageClearTiming.HasSpawnedLastObstacle(2, 3));
        Assert.IsTrue(StageClearTiming.HasSpawnedLastObstacle(3, 3));
    }

    [Test]
    public void HasSpawnedLastObstacle_DoesNotWaitForTrailingEmptyCycles()
    {
        // 마지막 장애물 뒤 빈 사이클 4, 5가 남아 있어도 판정 지점을 안다.
        Assert.IsTrue(StageClearTiming.HasSpawnedLastObstacle(3, 3));
        Assert.IsTrue(StageClearTiming.HasSpawnedLastObstacle(4, 3));
        Assert.IsTrue(StageClearTiming.HasSpawnedLastObstacle(5, 3));
    }

    [Test]
    public void HasSpawnedLastObstacle_FalseWithoutObstacles()
    {
        Assert.IsFalse(StageClearTiming.HasSpawnedLastObstacle(5, -1));
    }

    [Test]
    public void HasDespawnedLastObstacle_WaitsUntilNoObstacleRemains()
    {
        Assert.IsFalse(StageClearTiming.HasDespawnedLastObstacle(3, 3, 2), "마지막 장애물 사이클이 남아 있다");
        Assert.IsFalse(StageClearTiming.HasDespawnedLastObstacle(5, 3, 1), "빈 사이클을 다 생성해도 장애물이 남아 있다");
        Assert.IsTrue(StageClearTiming.HasDespawnedLastObstacle(3, 3, 0));
        Assert.IsTrue(StageClearTiming.HasDespawnedLastObstacle(4, 3, 0), "뒤따르는 빈 사이클이 남아 있어도 띄운다");
    }

    [Test]
    public void HasDespawnedLastObstacle_FalseBeforeLastObstacleSpawned()
    {
        // 앞 패턴의 장애물이 모두 지워져 남은 장애물이 없어도 마지막 장애물 사이클을 아직 생성하지 않았다.
        Assert.IsFalse(StageClearTiming.HasDespawnedLastObstacle(2, 3, 0));
    }

    [Test]
    public void HasDespawnedLastObstacle_FalseWithoutObstacles()
    {
        Assert.IsFalse(StageClearTiming.HasDespawnedLastObstacle(5, -1, 0));
    }
}
