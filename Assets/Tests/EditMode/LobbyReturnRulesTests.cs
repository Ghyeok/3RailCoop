using System;
using NUnit.Framework;

/// <summary>
/// 인게임 연결 종료 뒤 돌아가는 시점·팝업과 로비 화면 선택 (S-702, D-027).
/// </summary>
public class LobbyReturnRulesTests
{
    [Test]
    public void DisconnectReturn_WaitsThreeSeconds()
    {
        Assert.AreEqual(3.0, LobbyReturnRules.DISCONNECT_RETURN_DELAY_SECONDS);

        Assert.IsFalse(LobbyReturnRules.IsDisconnectReturnDue(10.0, 10.0));
        Assert.IsFalse(LobbyReturnRules.IsDisconnectReturnDue(12.999, 10.0));
        Assert.IsTrue(LobbyReturnRules.IsDisconnectReturnDue(13.0, 10.0));
        Assert.IsTrue(LobbyReturnRules.IsDisconnectReturnDue(20.0, 10.0));
    }

    [Test]
    public void ReturnDue_WhenHostChoseRoom_OrThreeSecondsAfterDisconnect()
    {
        Assert.IsFalse(LobbyReturnRules.IsReturnDue(false, null, 100.0), "고르지도 끊기지도 않았다");
        Assert.IsTrue(LobbyReturnRules.IsReturnDue(true, null, 100.0), "호스트가 Esc로 골랐으면 바로");
        Assert.IsFalse(LobbyReturnRules.IsReturnDue(false, 98.0, 100.0), "끊긴 뒤 2초");
        Assert.IsTrue(LobbyReturnRules.IsReturnDue(false, 97.0, 100.0), "끊긴 뒤 3초");
        Assert.IsTrue(LobbyReturnRules.IsReturnDue(true, 99.5, 100.0), "복귀를 고른 뒤 끊겨도 기다리지 않는다");
    }

    [Test]
    public void DisconnectNotice_HostStillHosting_OtherPlayerLeft()
    {
        Assert.AreEqual(LobbyFailure.OtherPlayerLeft, LobbyReturnRules.DisconnectNotice(OnlineRole.Host, true));
    }

    [Test]
    public void DisconnectNotice_HostOwnNetworkStopped_ConnectionLost()
    {
        // 호스트 자신의 NGO가 멈추면 로비를 떠나 메인 메뉴로 가므로 상대가 나갔다고 알리지 않는다.
        Assert.AreEqual(LobbyFailure.ConnectionLost, LobbyReturnRules.DisconnectNotice(OnlineRole.Host, false));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void DisconnectNotice_Guest_HostConnectionLost(bool hostStillRunning)
    {
        Assert.AreEqual(LobbyFailure.HostConnectionLost, LobbyReturnRules.DisconnectNotice(OnlineRole.Guest, hostStillRunning));
    }

    [Test]
    public void DisconnectNotice_RoleUnknownBecauseNetworkStoppedDuringLoad_ConnectionLost()
    {
        Assert.AreEqual(LobbyFailure.ConnectionLost, LobbyReturnRules.DisconnectNotice(OnlineRole.Local, false));
    }

    [Test]
    public void DisconnectNotice_UnknownRole_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => LobbyReturnRules.DisconnectNotice((OnlineRole)99, false));
    }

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
