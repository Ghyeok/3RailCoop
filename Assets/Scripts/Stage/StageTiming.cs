using System;

/// <summary>
/// 출발 시각 기준의 입력·전진·장애물 시각 규칙 (S-402, D-024). 로컬과 온라인이 같은 계산을 쓴다.
/// </summary>
public static class StageTiming
{
    /// <summary>출발 시각이 정해졌고 그 뒤에 누른 입력만 받는다. 출발 전 입력은 버린다.</summary>
    public static bool AcceptsInput(double pressedTime, double? attemptStartTime)
    {
        return attemptStartTime is double start && pressedTime >= start;
    }

    /// <summary>출발 시각부터 time까지 전진한 거리. 출발 전이거나 출발 시각이 없으면 0이다.</summary>
    public static float DistanceAt(double time, double? attemptStartTime, float forwardSpeed)
    {
        return attemptStartTime is double start ? forwardSpeed * (float)Math.Max(0.0, time - start) : 0f;
    }

    /// <summary>장애물 사이클 index를 생성할 시각. 첫 사이클은 출발 시각이다.</summary>
    public static double CycleSpawnTime(double attemptStartTime, int cycleIndex, float cycleIntervalSeconds)
    {
        return attemptStartTime + cycleIndex * (double)cycleIntervalSeconds;
    }

    /// <summary>
    /// 장애물 사이클 index의 생성 Z. 출발할 때 전진 기준의 Z에 그 사이클 시각까지 전진한 거리와 생성 거리를 더한다.
    /// 프레임 시각과 관계없이 정해지므로 두 PC가 같은 위치에 만든다.
    /// </summary>
    public static float CycleSpawnZ(float referenceStartZ, int cycleIndex, float cycleIntervalSeconds, float forwardSpeed, float spawnDistance)
    {
        return referenceStartZ + forwardSpeed * (float)(cycleIndex * (double)cycleIntervalSeconds) + spawnDistance;
    }
}
