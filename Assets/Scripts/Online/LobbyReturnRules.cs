/// <summary>
/// 로비와 인게임 사이를 오갈 때 NGO 상태로 정하는 규칙 (S-702, D-027). 복귀 상태는 <see cref="LobbyReturnState"/>가 가진다.
/// </summary>
public static class LobbyReturnRules
{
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
