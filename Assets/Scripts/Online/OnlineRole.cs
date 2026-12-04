/// <summary>인게임에서 이 PC가 맡은 역할. 네트워크 없이 실행하면 한 기기 로컬 플레이다 (S-402).</summary>
public enum OnlineRole
{
    Local,

    /// <summary>Player1을 조작하고 판정한다.</summary>
    Host,

    /// <summary>Player2를 조작하고 호스트의 판정 결과를 보여 준다.</summary>
    Guest
}
