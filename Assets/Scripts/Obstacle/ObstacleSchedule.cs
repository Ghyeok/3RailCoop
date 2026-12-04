using System.Collections.Generic;

/// <summary>
/// 한 시도에 생성할 사이클 목록과 생성 진행 상태 (D-017). <see cref="ObstacleSpawner"/>가 시도마다 계획한 사이클로 새로 만든다.
/// 사이클 번호는 이 목록 기준이다. 마지막 장애물 사이클은 0이 아닌 마지막 사이클이고, 뒤따르는 빈 사이클은 클리어 판정에서 기다리지 않는다.
/// </summary>
public sealed class ObstacleSchedule
{
    private readonly List<int> cycles;
    private float latestCycleZ;

    public ObstacleSchedule(IEnumerable<int> cycles)
    {
        this.cycles = new List<int>(cycles);
        FinalObstacleCycle = this.cycles.FindLastIndex(cycle => cycle != 0);
    }

    public IReadOnlyList<int> Cycles => cycles;

    /// <summary>마지막 장애물 사이클 번호. 장애물이 있는 사이클이 없으면 -1이다.</summary>
    public int FinalObstacleCycle { get; }

    /// <summary>다음에 생성할 사이클 번호.</summary>
    public int NextCycleIndex { get; private set; }

    /// <summary>모든 사이클을 생성했는지. 사이클이 없으면 처음부터 true다.</summary>
    public bool IsComplete => NextCycleIndex >= cycles.Count;

    /// <summary>마지막 장애물 사이클을 생성했는지. 뒤따르는 빈 사이클은 기다리지 않는다.</summary>
    public bool HasSpawnedFinalObstacle => FinalObstacleCycle >= 0 && NextCycleIndex > FinalObstacleCycle;

    /// <summary>지금까지 마지막으로 장애물을 생성한 월드 Z. 아직 없으면 null이다.</summary>
    public float? LatestObstacleZ { get; private set; }

    /// <summary>다음 사이클을 z에 생성했다. hadObstacle은 그 사이클에서 장애물을 하나 이상 만들었는지다.</summary>
    public void MarkSpawned(float z, bool hadObstacle)
    {
        if (hadObstacle) LatestObstacleZ = z;
        latestCycleZ = z;
        NextCycleIndex++;
    }

    /// <summary>
    /// 마지막 장애물 Z를 생성 전에 예상한다 (진행 바, D-015). 아직 한 사이클도 생성하지 않았거나 장애물이 없으면 null이다.
    /// 가장 최근 사이클의 생성 Z에서 남은 사이클마다 사이클 간격 × 전진 속도만큼 앞으로 간다고 본다. 실제 생성은 프레임 지연만큼 조금 더 뒤지만,
    /// 사이클마다 실제 생성 Z로 다시 맞추므로 지연이 쌓이지 않는다. 마지막 장애물을 생성했으면 뒤따르는 빈 사이클과 관계없이 실제 Z다.
    /// </summary>
    public float? EstimateFinalObstacleZ(float cycleIntervalSeconds, float forwardSpeed)
    {
        if (FinalObstacleCycle < 0 || NextCycleIndex == 0) return null;
        if (HasSpawnedFinalObstacle) return LatestObstacleZ;

        int remainingCycles = FinalObstacleCycle - (NextCycleIndex - 1);
        return latestCycleZ + remainingCycles * cycleIntervalSeconds * forwardSpeed;
    }
}
