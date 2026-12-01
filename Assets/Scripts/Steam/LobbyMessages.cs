using System;

/// <summary>
/// 로비 생성·참가 과정에서 오류 팝업으로 알리는 실패 (S-403, D-010).
/// </summary>
public enum LobbyFailure
{
    SteamNotInstalled,
    SteamStartTimeout,
    SteamOffline,
    LobbyCreateFailed,
    LobbyCreateTimeout,
    LobbyJoinFailed,
    LobbyJoinTimeout,
    HostConnectionTimeout,

    /// <summary>인게임 중 게스트의 연결이 끊겨 호스트가 대기방으로 돌아왔다 (S-702).</summary>
    OtherPlayerLeft,

    /// <summary>인게임 중 호스트와 연결이 끊겨 게스트가 메인 메뉴로 돌아왔다 (S-702).</summary>
    HostConnectionLost,

    /// <summary>인게임 중 호스트 자신의 네트워크가 멈춰 로비를 떠나 메인 메뉴로 돌아왔다 (S-702).</summary>
    ConnectionLost,
}

/// <summary>
/// 로비 화면에 보여 줄 영문 문구 (S-403). 오류 팝업은 원인과 다음에 할 일을 적는다.
/// 인게임 연결 종료 뒤 돌아온 화면의 팝업도 같은 팝업을 쓴다 (S-702, D-027).
/// </summary>
public static class LobbyMessages
{
    public static string ForFailure(LobbyFailure failure)
    {
        switch (failure)
        {
            case LobbyFailure.SteamNotInstalled:
                return "Steam is not installed.\nInstall Steam and try again.";
            case LobbyFailure.SteamStartTimeout:
                return $"Steam did not start or sign in within {SteamStartupWait.LAUNCH_TIMEOUT_SECONDS:0} seconds.\nSign in to Steam and try again.";
            case LobbyFailure.SteamOffline:
                return "Steam is offline.\nMake sure Steam is online and try again.";
            case LobbyFailure.LobbyCreateFailed:
                return "Could not create a room.\nPlease try again.";
            case LobbyFailure.LobbyCreateTimeout:
                return "Creating a room timed out.\nPlease try again.";
            case LobbyFailure.LobbyJoinFailed:
                return "Could not join the room.\nThe room may be closed or full.";
            case LobbyFailure.LobbyJoinTimeout:
                return "Joining the room timed out.\nAsk the host for a new invite.";
            case LobbyFailure.HostConnectionTimeout:
                return "Connecting to the host timed out.\nAsk the host for a new invite.";
            case LobbyFailure.OtherPlayerLeft:
                return "The other player left the game.";
            case LobbyFailure.HostConnectionLost:
                return "Lost connection to the host.";
            case LobbyFailure.ConnectionLost:
                return "The network connection was lost.";
            default:
                throw new ArgumentOutOfRangeException(nameof(failure), failure, null);
        }
    }

    /// <summary>
    /// Steam 준비를 기다리는 동안 방 만들기 화면에 표시할 상태.
    /// </summary>
    public static string ForSteamWait(SteamStartupDecision reason)
    {
        switch (reason)
        {
            case SteamStartupDecision.LaunchSteam:
                return "Starting Steam...";
            case SteamStartupDecision.WaitForSignIn:
                return "Connecting to Steam...";
            default:
                throw new ArgumentOutOfRangeException(nameof(reason), reason, null);
        }
    }
}
