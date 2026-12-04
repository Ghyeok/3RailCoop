using System;

/// <summary>
/// 온라인 인게임 시도의 출발 시각·시드·게스트 준비 경고 규칙 (S-402, D-024).
/// </summary>
public static class OnlineStageRules
{
    /// <summary>호스트가 출발 시각을 정한 뒤 두 PC가 시작 위치에서 기다리는 시간(초).</summary>
    public const double START_DELAY_SECONDS = 1.0;

    /// <summary>게스트의 시계 추정 완료 알림을 이만큼(초) 기다려도 오지 않으면 호스트가 경고 로그를 한 번 남긴다.</summary>
    public const double GUEST_READY_WARNING_SECONDS = 10.0;

    /// <summary>지금 정하는 출발 시각.</summary>
    public static double StartTimeFrom(double now)
    {
        return now + START_DELAY_SECONDS;
    }

    /// <summary>
    /// 시도의 패턴 시드. 시드를 지정했으면(자동 테스트) 첫 시도는 그 값, 이후 시도는 1씩 더한 값이고, 아니면 무작위다.
    /// </summary>
    public static int SeedFor(int attempt, int? seedOverride, Func<int> randomSeed)
    {
        return seedOverride is int seed ? unchecked(seed + attempt - 1) : randomSeed();
    }

    /// <summary>게스트의 시계 추정 완료 알림을 기다린 시간이 경고할 만큼 지났는지.</summary>
    public static bool ShouldWarnGuestNotReady(double now, double waitingSince, bool started, bool alreadyWarned)
    {
        return !started && !alreadyWarned && now - waitingSince >= GUEST_READY_WARNING_SECONDS;
    }
}
