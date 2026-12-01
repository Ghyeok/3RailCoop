using System;

/// <summary>
/// 인게임에서 대기방·메인 메뉴(방 만들기 화면)로 돌아가는 규칙 (S-702, D-027).
/// 호스트가 Esc로 고르면 바로, 연결이 끊기면 그 자리에서 멈춘 화면을 정해진 시간 보여 준 뒤 돌아가고, 도착한 화면에 원인 팝업을 띄운다.
/// 호스트는 Steam 로비에 남아 대기방으로, 게스트는 로비를 떠나 메인 메뉴로 간다.
/// </summary>
public static class LobbyReturnRules
{
    /// <summary>연결이 끊긴 뒤 돌아가기 전까지 멈춘 화면(`Connection lost`)을 보여 주는 시간(초).</summary>
    public const double DISCONNECT_RETURN_DELAY_SECONDS = 3.0;

    /// <summary>연결이 끊긴 시각부터 돌아갈 시간이 됐는지.</summary>
    public static bool IsDisconnectReturnDue(double now, double disconnectedAt)
    {
        return now - disconnectedAt >= DISCONNECT_RETURN_DELAY_SECONDS;
    }

    /// <summary>지금 인게임 씬을 내리기 시작할지. 호스트가 복귀를 골랐거나, 연결이 끊긴 뒤 정해진 시간이 지났으면 돌아간다.</summary>
    public static bool IsReturnDue(bool returnRequested, double? disconnectedAt, double now)
    {
        return returnRequested || disconnectedAt is double at && IsDisconnectReturnDue(now, at);
    }

    /// <summary>
    /// 연결이 끊겨 돌아간 화면에 띄울 팝업. 호스트는 자기 NGO가 아직 실행 중이면 상대가 나간 것이고(대기방에 남음),
    /// 자기 네트워크가 멈췄으면 연결을 잃은 것이다(로비를 떠나 메인 메뉴). 게스트는 호스트와 끊겼음을 알린다.
    /// 인게임 씬을 불러오는 동안 NGO가 멈춰 역할을 정하지 못했으면(Local) 연결을 잃었다고만 알린다.
    /// </summary>
    public static LobbyFailure DisconnectNotice(OnlineRole role, bool hostStillRunning)
    {
        switch (role)
        {
            case OnlineRole.Host:
                return hostStillRunning ? LobbyFailure.OtherPlayerLeft : LobbyFailure.ConnectionLost;
            case OnlineRole.Guest:
                return LobbyFailure.HostConnectionLost;
            case OnlineRole.Local:
                return LobbyFailure.ConnectionLost;
            default:
                throw new ArgumentOutOfRangeException(nameof(role), role, null);
        }
    }

    /// <summary>
    /// 로비에서 불러온 인게임 씬이 들어온 순간 상대가 이미 없는지. 씬을 불러오는 동안 끊기면 인게임 쪽이 끊김 이벤트를
    /// 구독하기 전이라 받지 못하므로, 들어온 순간의 NGO 상태로 본다. NGO가 멈췄거나, 호스트에 접속한 클라이언트가
    /// 자신뿐이면 끊긴 것이다.
    /// </summary>
    public static bool IsPeerGoneOnLoad(bool isListening, bool isServer, int connectedClientCount)
    {
        return !isListening || isServer && connectedClientCount < 2;
    }

    /// <summary>
    /// 로비 화면을 다시 열 때 대기방을 열지(true) 방 만들기 화면을 열지(false). Steam 로비에 있고 NGO가 호스트로 실행 중이거나
    /// 호스트에 연결된 게스트면 대기방이다. 로비에 들어갔지만 아직 NGO 연결을 기다리는 게스트는 연결되면 대기방이 열린다.
    /// </summary>
    public static bool ShowsWaitingRoom(bool inLobby, bool isServer, bool isConnectedClient)
    {
        return inLobby && (isServer || isConnectedClient);
    }
}
