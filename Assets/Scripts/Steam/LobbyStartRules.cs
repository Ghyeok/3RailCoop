/// <summary>대기방에서 호스트가 게임을 시작할 수 있는지 (S-701, D-027).</summary>
public static class LobbyStartRules
{
    /// <summary>게임을 시작하는 데 필요한 인원.</summary>
    public const int MIN_PLAYERS = 2;

    /// <summary>
    /// 호스트가 본 연결 인원과 그 가운데 준비한 인원으로 시작할 수 있는지. 인원이 차고 모두 준비했으면 true다.
    /// 호스트인지는 부르는 쪽이 먼저 확인한다(연결 목록은 호스트에서만 읽을 수 있다).
    /// </summary>
    public static bool CanStart(int connectedCount, int readyCount)
    {
        return connectedCount >= MIN_PLAYERS && readyCount == connectedCount;
    }
}
