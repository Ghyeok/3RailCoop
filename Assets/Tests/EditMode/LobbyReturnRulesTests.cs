using NUnit.Framework;

/// <summary>
/// 인게임 씬을 불러온 순간의 상대 끊김 판단과 로비 화면 선택 (S-702, D-027). 복귀 시점·팝업은 <see cref="LobbyReturnStateTests"/>가 확인한다.
/// </summary>
public class LobbyReturnRulesTests
{
    [Test]
    public void PeerGoneOnLoad_NetworkStopped()
    {
        // 게스트: 호스트의 불러오기 이벤트를 받은 뒤 씬이 들어오기 전에 NGO가 멈췄다.
        Assert.IsTrue(LobbyReturnRules.IsPeerGoneOnLoad(false, false, 0));
    }

    [Test]
    public void PeerGoneOnLoad_HostWithoutGuest()
    {
        Assert.IsTrue(LobbyReturnRules.IsPeerGoneOnLoad(true, true, 1));
        Assert.IsFalse(LobbyReturnRules.IsPeerGoneOnLoad(true, true, 2));
    }

    [Test]
    public void PeerGoneOnLoad_ConnectedGuest_NotGone()
    {
        Assert.IsFalse(LobbyReturnRules.IsPeerGoneOnLoad(true, false, 0));
    }

    [Test]
    public void ShowsWaitingRoom_HostInLobby()
    {
        Assert.IsTrue(LobbyReturnRules.ShowsWaitingRoom(true, true, true));
    }

    [Test]
    public void ShowsWaitingRoom_GuestConnectedInLobby()
    {
        Assert.IsTrue(LobbyReturnRules.ShowsWaitingRoom(true, false, true));
    }

    [Test]
    public void ShowsCreateRoom_AfterLeavingLobby()
    {
        // 호스트와 끊긴 게스트는 Steam 로비를 떠나 메인 메뉴(방 만들기 화면)로 간다.
        Assert.IsFalse(LobbyReturnRules.ShowsWaitingRoom(false, false, false));
        Assert.IsFalse(LobbyReturnRules.ShowsWaitingRoom(false, true, true), "NGO가 남아 있어도 로비 밖이면 방 만들기 화면");
    }

    [Test]
    public void ShowsCreateRoom_GuestStillConnectingToHost()
    {
        // 로비에 들어갔지만 NGO 연결 전인 게스트는 연결되면(OnLobbyReady) 대기방이 열린다.
        Assert.IsFalse(LobbyReturnRules.ShowsWaitingRoom(true, false, false));
    }
}
