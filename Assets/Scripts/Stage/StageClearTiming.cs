/// <summary>
/// 클리어 판정 지점을 아는 시점과 클리어 화면을 띄우는 시점을 정한다 (D-017).
/// 사이클 인덱스는 이번 시도의 사이클 목록 기준이고, 마지막 장애물 사이클이 없으면 -1이다.
/// </summary>
public static class StageClearTiming
{
    /// <summary>
    /// 마지막 장애물 사이클을 생성했으면 true다. 뒤따르는 빈 사이클은 기다리지 않는다.
    /// </summary>
    public static bool HasSpawnedLastObstacle(int latestCycleIndex, int lastObstacleCycleIndex)
    {
        return lastObstacleCycleIndex >= 0 && latestCycleIndex >= lastObstacleCycleIndex;
    }

    /// <summary>
    /// 마지막 장애물 사이클을 생성했고 남은 장애물이 없으면 true다. 장애물은 생성 순서대로 지워지므로
    /// 마지막 장애물 사이클 생성 뒤 남은 장애물이 없으면 그 사이클도 모두 지워진 것이다 (S-305).
    /// </summary>
    public static bool HasDespawnedLastObstacle(int latestCycleIndex, int lastObstacleCycleIndex, int remainingObstacleCount)
    {
        return HasSpawnedLastObstacle(latestCycleIndex, lastObstacleCycleIndex) && remainingObstacleCount == 0;
    }
}
