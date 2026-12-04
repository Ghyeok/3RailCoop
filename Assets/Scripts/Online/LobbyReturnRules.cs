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
}
