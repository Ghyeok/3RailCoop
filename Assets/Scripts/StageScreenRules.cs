/// <summary>게임 오버·클리어 화면에서 누른 키로 할 일 (S-702, D-027).</summary>
public enum StageScreenAction
{
    None,

    /// <summary>같은 스테이지를 처음부터 다시 한다.</summary>
    Retry,

    /// <summary>두 PC가 함께 대기방으로 돌아간다 (온라인 호스트만).</summary>
    ReturnToRoom
}

/// <summary>
/// 게임 오버·클리어 화면의 키 처리와 메시지 (S-702, D-027).
/// 온라인 호스트는 R로 다시 하고 Esc로 대기방에 돌아간다. 게스트는 호스트를 기다리고, 로컬 플레이는 R만 쓴다.
/// 연결이 끊긴 뒤에는 키를 받지 않는다(남은 쪽은 정해진 시간 뒤 자동으로 돌아간다).
/// </summary>
public static class StageScreenRules
{
    public const string GAME_OVER_LOCAL_MESSAGE = "GAME OVER\nPress R to retry";
    public const string CLEAR_LOCAL_MESSAGE = "CLEAR!\nPress R to play again";
    public const string GAME_OVER_HOST_MESSAGE = "GAME OVER\nR: Retry  Esc: Back to room";
    public const string CLEAR_HOST_MESSAGE = "CLEAR!\nR: Play again  Esc: Back to room";
    public const string GAME_OVER_GUEST_MESSAGE = "GAME OVER\nWaiting for host";
    public const string CLEAR_GUEST_MESSAGE = "CLEAR!\nWaiting for host";
    public const string GAME_OVER_HEADLINE = "GAME OVER";
    public const string CLEAR_HEADLINE = "CLEAR!";
    public const string CONNECTION_LOST_MESSAGE = "Connection lost";

    /// <summary>이 프레임에 누른 키로 할 일. 둘 다 눌렀으면 다시 하기를 먼저 본다.</summary>
    public static StageScreenAction Decide(OnlineRole role, StageState state, bool connectionLost, bool retryPressed, bool returnPressed)
    {
        if (connectionLost || role == OnlineRole.Guest) return StageScreenAction.None;
        if (state != StageState.GameOver && state != StageState.Cleared) return StageScreenAction.None;

        if (retryPressed) return StageScreenAction.Retry;
        if (returnPressed && role == OnlineRole.Host) return StageScreenAction.ReturnToRoom;
        return StageScreenAction.None;
    }

    /// <summary>메시지 자리에 띄울 문구. 띄울 것이 없으면 null이다.</summary>
    public static string Message(OnlineRole role, StageState state, bool connectionLost)
    {
        string headline = state == StageState.GameOver ? GAME_OVER_HEADLINE : state == StageState.Cleared ? CLEAR_HEADLINE : null;
        if (connectionLost) return headline == null ? CONNECTION_LOST_MESSAGE : $"{headline}\n{CONNECTION_LOST_MESSAGE}";

        switch (state)
        {
            case StageState.GameOver:
                return role == OnlineRole.Guest ? GAME_OVER_GUEST_MESSAGE : role == OnlineRole.Host ? GAME_OVER_HOST_MESSAGE : GAME_OVER_LOCAL_MESSAGE;
            case StageState.Cleared:
                return role == OnlineRole.Guest ? CLEAR_GUEST_MESSAGE : role == OnlineRole.Host ? CLEAR_HOST_MESSAGE : CLEAR_LOCAL_MESSAGE;
            default:
                return null;
        }
    }
}
