using NUnit.Framework;

/// <summary>
/// 로비 캔버스가 지금 로비 상태로 고르는 화면 (S-702, S-706).
/// </summary>
public class LobbyScreenRulesTests
{
    [Test]
    public void ShowsWaitingRoom_HostInLobby()
    {
        Assert.IsTrue(LobbyScreenRules.ShowsWaitingRoom(true, true, true));
    }

    [Test]
    public void ShowsWaitingRoom_GuestConnectedInLobby()
    {
        Assert.IsTrue(LobbyScreenRules.ShowsWaitingRoom(true, false, true));
    }

    [Test]
    public void ShowsCreateRoom_AfterLeavingLobby()
    {
        // 호스트와 끊긴 게스트는 Steam 로비를 떠나 메인 메뉴(방 만들기 화면)로 간다.
        Assert.IsFalse(LobbyScreenRules.ShowsWaitingRoom(false, false, false));
        Assert.IsFalse(LobbyScreenRules.ShowsWaitingRoom(false, true, true), "NGO가 남아 있어도 로비 밖이면 방 만들기 화면");
    }

    [Test]
    public void ShowsCreateRoom_GuestStillConnectingToHost()
    {
        // 로비에 들어갔지만 NGO 연결 전인 게스트는 연결되면(OnLobbyReady) 대기방이 열린다.
        Assert.IsFalse(LobbyScreenRules.ShowsWaitingRoom(true, false, false));
    }
}
