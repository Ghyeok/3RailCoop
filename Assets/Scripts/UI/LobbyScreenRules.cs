/// <summary>로비 캔버스가 지금 로비 상태로 고르는 화면 (S-702, S-706).</summary>
public static class LobbyScreenRules
{
    /// <summary>
    /// 대기방을 열지(true) 방 만들기 화면을 열지(false). Steam 로비에 있고 NGO가 호스트로 실행 중이거나
    /// 호스트에 연결된 게스트면 대기방이다. 로비에 들어갔지만 아직 NGO 연결을 기다리는 게스트는 연결되면 대기방이 열린다.
    /// </summary>
    public static bool ShowsWaitingRoom(bool inLobby, bool isServer, bool isConnectedClient)
    {
        return inLobby && (isServer || isConnectedClient);
    }
}
