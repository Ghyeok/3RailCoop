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
    public void DisconnectNotice_HostHearsOtherPlayerLeft_GuestHearsHostLost()
    {
        Assert.AreEqual(LobbyFailure.OtherPlayerLeft, LobbyReturnRules.DisconnectNotice(OnlineRole.Host));
        Assert.AreEqual(LobbyFailure.HostConnectionLost, LobbyReturnRules.DisconnectNotice(OnlineRole.Guest));
    }

    [Test]
    public void DisconnectNotice_Local_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => LobbyReturnRules.DisconnectNotice(OnlineRole.Local));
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
