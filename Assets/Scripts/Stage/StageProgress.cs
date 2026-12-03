/// <summary>
/// 인게임 진행 바 값(진행 거리 ÷ 클리어 거리, 0~1)을 계산한다 (D-015, Game_Design §6 인게임 UI).
/// 진행 중에는 값이 줄어들지 않는다. 마지막 장애물을 생성해 예상 클리어 거리가 실제 값으로 바뀌어도 진행 바가 뒤로 가지 않는다.
/// </summary>
public class StageProgress
{
    public float Value { get; private set; }

    /// <summary>
    /// 이번 프레임의 진행 거리와 클리어 거리로 값을 올린다. 클리어 거리를 모르면(무한대·0 이하) 값을 유지한다.
    /// </summary>
    public float Update(float distance, float clearDistance)
    {
        Value = System.Math.Max(Value, GetRatio(distance, clearDistance));
        return Value;
    }

    public void Reset()
    {
        Value = 0f;
    }

    public static float GetRatio(float distance, float clearDistance)
    {
        if (!(clearDistance > 0f) || float.IsPositiveInfinity(clearDistance)) return 0f;

        float ratio = distance / clearDistance;
        if (ratio < 0f) return 0f;
        return ratio > 1f ? 1f : ratio;
    }

    /// <summary>
    /// 마지막 장애물을 생성하기 전에 그 Z를 예상한다. 가장 최근 사이클의 생성 Z에서 남은 사이클마다
    /// 사이클 간격 × 전진 속도만큼 앞으로 간다고 본다. 실제 생성은 프레임 지연만큼 조금 더 뒤다.
    /// </summary>
    public static float EstimateLastObstacleZ(float latestCycleZ, int remainingCycles, float cycleIntervalSeconds, float forwardSpeed)
    {
        return latestCycleZ + remainingCycles * cycleIntervalSeconds * forwardSpeed;
    }
}
