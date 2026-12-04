/// <summary>
/// 클리어 지점 규칙 (D-017). 두 모드 모두 마지막 장애물 사이클을 생성하면 그 Z + 여유를 클리어 판정 거리로 쓰고, 뒤따르는 빈 사이클은 기다리지 않는다.
/// 스포너가 없거나 비활성이거나 장애물을 하나도 생성하지 않으면(설정 오류) Inspector 목표 거리를 쓴다.
/// 거리는 모두 플레이어가 시작 위치부터 전진한 거리다.
/// </summary>
public readonly struct ClearPoint
{
    /// <summary><see cref="StageRun"/>이 클리어 확정(Clearing)으로 바뀌는 거리. 아직 모르면 무한대다.</summary>
    public readonly float JudgeDistance;

    /// <summary>진행 바 분모. 판정 거리를 모르면 마지막 장애물 Z 예상으로 정하고, 그것도 없으면 무한대다.</summary>
    public readonly float ProgressDistance;

    /// <summary>마지막 장애물 사이클의 장애물이 남아 있어 클리어 화면을 미루는지 (S-305 정리 기준).</summary>
    public readonly bool HoldsClearScreen;

    private ClearPoint(float judgeDistance, float progressDistance, bool holdsClearScreen)
    {
        JudgeDistance = judgeDistance;
        ProgressDistance = progressDistance;
        HoldsClearScreen = holdsClearScreen;
    }

    /// <summary>스포너가 없거나 비활성일 때. Inspector 목표 거리에서 판정하고 기다릴 장애물이 없다.</summary>
    public static ClearPoint WithoutSpawner(float fallbackDistance)
    {
        return new ClearPoint(fallbackDistance, fallbackDistance, false);
    }

    /// <summary>
    /// 스포너의 이번 시도 일정으로 클리어 지점을 정한다. schedule이 null이면 스포너가 아직 시도를 계획하지 않은 것(Start 전)이라 판정 거리를 모른다.
    /// 설정 오류로 생성할 수 없는 스포너는 빈 일정을 두므로 바로 목표 거리를 쓴다.
    /// </summary>
    public static ClearPoint From(ObstacleSchedule schedule, int remainingObstacles, float playerStartZ, float margin,
        float fallbackDistance, float cycleIntervalSeconds, float forwardSpeed)
    {
        if (schedule == null) return new ClearPoint(float.PositiveInfinity, float.PositiveInfinity, false);

        float judgeDistance;
        if (schedule.HasSpawnedFinalObstacle && schedule.LatestObstacleZ is float finalObstacleZ)
            judgeDistance = DistanceAfter(finalObstacleZ, playerStartZ, margin);
        else
            judgeDistance = schedule.IsComplete ? fallbackDistance : float.PositiveInfinity;

        float progressDistance = judgeDistance;
        if (float.IsPositiveInfinity(judgeDistance))
        {
            progressDistance = schedule.EstimateFinalObstacleZ(cycleIntervalSeconds, forwardSpeed) is float estimatedZ
                ? DistanceAfter(estimatedZ, playerStartZ, margin)
                : float.PositiveInfinity;
        }

        bool holdsClearScreen = schedule.HasSpawnedFinalObstacle && remainingObstacles > 0;
        return new ClearPoint(judgeDistance, progressDistance, holdsClearScreen);
    }

    /// <summary>장애물 Z보다 margin만큼 뒤의 지점을 플레이어가 시작 위치부터 전진한 거리로 바꾼다.</summary>
    private static float DistanceAfter(float obstacleZ, float playerStartZ, float margin)
    {
        return obstacleZ - playerStartZ + margin;
    }
}
