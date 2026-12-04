using System;

/// <summary>자동 테스트 단계 하나의 판정 (S-801).</summary>
public enum AutoTestStepVerdict
{
    /// <summary>아직 기다린다.</summary>
    Waiting,

    /// <summary>완료 조건이 참이 되었다.</summary>
    Done,

    /// <summary>로비 실패나 상대 끊김이 있어 단계를 멈춘다.</summary>
    Aborted,

    /// <summary>제한 시간이 지났다.</summary>
    TimedOut
}

/// <summary>
/// 자동 테스트 단계 하나를 판정한다 (S-801). 순서는 중단 → 완료 → 시간 초과다. 로비 실패·상대 끊김이 이미 있으면
/// 완료 조건이 함께 참이어도 중단이다. 클리어 확정 중 끊겨 바로 클리어가 되어도 PASS로 끝내지 않는다 (S-802).
/// 시각은 초 단위이고 호출하는 쪽이 같은 시계로 넘긴다. 시작 시각 + 제한 시간에 도달하면 시간 초과다.
/// </summary>
public sealed class AutoTestStepGate
{
    private double deadline = double.PositiveInfinity;

    /// <summary>단계를 시작한다. 시간 제한 없이 기다리는 단계(지연)는 <see cref="double.PositiveInfinity"/>를 넘긴다.</summary>
    public void Begin(double now, double timeoutSeconds)
    {
        if (!(timeoutSeconds > 0))
            throw new ArgumentOutOfRangeException(nameof(timeoutSeconds), "제한 시간은 0보다 커야 합니다.");

        deadline = now + timeoutSeconds;
    }

    /// <summary>지금 단계를 판정한다. 중단이면 완료 조건을 부르지 않는다.</summary>
    public AutoTestStepVerdict Check(double now, bool aborted, Func<bool> done)
    {
        if (aborted) return AutoTestStepVerdict.Aborted;
        if (done()) return AutoTestStepVerdict.Done;
        return now >= deadline ? AutoTestStepVerdict.TimedOut : AutoTestStepVerdict.Waiting;
    }
}
