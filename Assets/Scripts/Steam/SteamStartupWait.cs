using System;

/// <summary>
/// Create Room을 눌렀을 때 Steam 상태에 따라 할 일 (S-403).
/// </summary>
public enum SteamStartupDecision
{
    /// <summary>Steam이 초기화되고 서버에 로그인되어 있어 바로 방을 만든다.</summary>
    CreateRoom,
    /// <summary>Steam이 초기화되지 않았고 설치되어 있지도 않다.</summary>
    NotInstalled,
    /// <summary>Steam이 초기화되지 않아 Steam을 실행하고 준비·로그인을 기다린다 (D-010).</summary>
    LaunchSteam,
    /// <summary>Steam은 초기화됐지만 서버에 로그인되지 않아 잠깐 기다린다 (D-023).</summary>
    WaitForSignIn,
}

public enum SteamWaitResult
{
    Waiting,
    Ready,
    TimedOut,
}

/// <summary>
/// Create Room 뒤 Steam이 준비·로그인될 때까지 기다리는 시간을 판정한다 (S-403).
/// Steam을 실행해 기다리면 30초(D-010), 초기화됐지만 로그인되지 않아 기다리면 5초(D-023)까지 기다린다.
/// 시각은 초 단위이고, 호출하는 쪽이 같은 시계로 넘긴다.
/// </summary>
public sealed class SteamStartupWait
{
    public const double LAUNCH_TIMEOUT_SECONDS = 30;
    public const double SIGN_IN_TIMEOUT_SECONDS = 5;

    private double deadline;

    public bool IsWaiting { get; private set; }

    /// <summary>마지막으로 시작한 대기의 이유. LaunchSteam 또는 WaitForSignIn이다.</summary>
    public SteamStartupDecision Reason { get; private set; }

    /// <summary>마지막 대기가 시간 초과로 끝났을 때 알릴 실패.</summary>
    public LobbyFailure TimeoutFailure =>
        Reason == SteamStartupDecision.LaunchSteam ? LobbyFailure.SteamStartTimeout : LobbyFailure.SteamOffline;

    /// <summary>
    /// Create Room을 눌렀을 때 할 일을 정한다. 설치 여부는 Steam이 초기화되지 않았을 때만 본다.
    /// </summary>
    public static SteamStartupDecision Decide(bool isInitialized, bool isLoggedOn, bool isInstalled)
    {
        if (isInitialized)
            return isLoggedOn ? SteamStartupDecision.CreateRoom : SteamStartupDecision.WaitForSignIn;

        return isInstalled ? SteamStartupDecision.LaunchSteam : SteamStartupDecision.NotInstalled;
    }

    /// <summary>
    /// now부터 기다리기 시작한다. 이유는 LaunchSteam 또는 WaitForSignIn이어야 한다.
    /// </summary>
    public void Begin(SteamStartupDecision reason, double now)
    {
        double timeout;
        switch (reason)
        {
            case SteamStartupDecision.LaunchSteam:
                timeout = LAUNCH_TIMEOUT_SECONDS;
                break;
            case SteamStartupDecision.WaitForSignIn:
                timeout = SIGN_IN_TIMEOUT_SECONDS;
                break;
            default:
                throw new ArgumentException($"기다릴 이유가 아닙니다: {reason}", nameof(reason));
        }

        if (IsWaiting)
            throw new InvalidOperationException("이미 Steam 준비를 기다리는 중입니다.");

        Reason = reason;
        deadline = now + timeout;
        IsWaiting = true;
    }

    /// <summary>
    /// now의 Steam 상태로 대기를 판정한다. 초기화·로그인되면 Ready, 대기 시간이 다 되면 TimedOut이고,
    /// 둘 다 해당하면 Ready다. Ready·TimedOut이면 대기가 끝난다.
    /// </summary>
    public SteamWaitResult Evaluate(double now, bool isInitialized, bool isLoggedOn)
    {
        if (!IsWaiting)
            throw new InvalidOperationException("Steam 준비를 기다리는 중이 아닙니다.");

        if (isInitialized && isLoggedOn)
        {
            IsWaiting = false;
            return SteamWaitResult.Ready;
        }

        if (now >= deadline)
        {
            IsWaiting = false;
            return SteamWaitResult.TimedOut;
        }

        return SteamWaitResult.Waiting;
    }
}
