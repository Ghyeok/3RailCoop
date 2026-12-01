using System;

/// <summary>
/// 자동 테스트 단계의 시간 제한을 판정한다 (S-801). 시각은 초 단위이고, 호출하는 쪽이 같은 시계로 넘긴다.
/// 시작 시각 + 제한 시간에 도달하면 시간 초과다.
/// </summary>
public sealed class AutoTestStepTimer
{
    private double deadline;

    /// <summary>지금 진행 중인 단계 이름. 시작 전에는 null이다.</summary>
    public string Step { get; private set; }

    public void Begin(string step, double now, double timeoutSeconds)
    {
        if (string.IsNullOrEmpty(step))
            throw new ArgumentException("단계 이름이 비어 있습니다.", nameof(step));
        if (timeoutSeconds <= 0)
            throw new ArgumentOutOfRangeException(nameof(timeoutSeconds), "제한 시간은 0보다 커야 합니다.");

        Step = step;
        deadline = now + timeoutSeconds;
    }

    public bool IsTimedOut(double now)
    {
        return Step != null && now >= deadline;
    }
}
