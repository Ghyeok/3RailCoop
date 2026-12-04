using System;
using NUnit.Framework;

/// <summary>
/// 인게임에서 대기방·메인 메뉴로 돌아가는 시점, 다시 시도, 끊김 기록, 팝업 (S-702, D-027).
/// </summary>
public class LobbyReturnStateTests
{
    [Test]
    public void NothingHappened_DoesNotReturn()
    {
        Assert.IsFalse(new LobbyReturnState().ShouldBeginReturn(100.0));
    }

    [Test]
    public void HostChoseRoom_ReturnsAtOnce()
    {
        var state = new LobbyReturnState();
        state.RequestReturn();

        Assert.IsTrue(state.ShouldBeginReturn(100.0));
        Assert.IsTrue(state.IsReturnChosen);
    }

    [Test]
    public void Disconnect_WaitsThreeSeconds()
    {
        Assert.AreEqual(3.0, LobbyReturnState.DISCONNECT_RETURN_DELAY_SECONDS);
        var state = new LobbyReturnState();
        state.MarkDisconnected(OnlineRole.Host, 10.0);

        Assert.IsFalse(state.ShouldBeginReturn(10.0));
        Assert.IsFalse(state.ShouldBeginReturn(12.999));
        Assert.IsTrue(state.ShouldBeginReturn(13.0));
        Assert.IsTrue(state.ShouldBeginReturn(20.0));
    }

    [Test]
    public void DisconnectAfterChoosingRoom_DoesNotWait()
    {
        var state = new LobbyReturnState();
        state.RequestReturn();
        state.MarkDisconnected(OnlineRole.Host, 99.5);

        Assert.IsTrue(state.ShouldBeginReturn(100.0), "복귀를 고른 뒤 끊겨도 기다리지 않는다");
        Assert.IsTrue(state.IsReturnChosen, "끊김을 알리는 로그를 남기지 않는다");
    }

    [Test]
    public void MarkDisconnected_KeepsFirstTimeAndRole()
    {
        var state = new LobbyReturnState();

        Assert.IsTrue(state.MarkDisconnected(OnlineRole.Guest, 10.0));
        Assert.IsFalse(state.MarkDisconnected(OnlineRole.Host, 12.0), "두 번째 끊김은 기록하지 않는다");

        Assert.IsTrue(state.IsDisconnected);
        Assert.IsFalse(state.IsReturnChosen);
        Assert.IsTrue(state.ShouldBeginReturn(13.0), "처음 끊긴 시각부터 3초");
        Assert.AreEqual(LobbyFailure.HostConnectionLost, state.NoticeOnUnload(true), "처음 기록한 역할");
    }

    [Test]
    public void FailedReturn_RetriesOneSecondLater()
    {
        Assert.AreEqual(1.0, LobbyReturnState.RETURN_RETRY_SECONDS);
        var state = new LobbyReturnState();
        state.RequestReturn();
        state.OnReturnFailed(100.0);

        Assert.IsFalse(state.ShouldBeginReturn(100.5));
        Assert.IsTrue(state.ShouldBeginReturn(101.0));
    }

    [Test]
    public void StartedReturn_DoesNotBeginAgain()
    {
        var state = new LobbyReturnState();
        state.RequestReturn();
        state.OnReturnFailed(100.0);
        state.OnReturnStarted();

        Assert.IsFalse(state.ShouldBeginReturn(200.0));
        Assert.IsTrue(state.IsReturnChosen);
    }

    [Test]
    public void Notice_NullWithoutDisconnect()
    {
        var state = new LobbyReturnState();
        state.RequestReturn();

        Assert.IsNull(state.NoticeOnUnload(true));
    }

    [Test]
    public void Notice_HostStillHosting_OtherPlayerLeft()
    {
        Assert.AreEqual(LobbyFailure.OtherPlayerLeft, Notice(OnlineRole.Host, true));
    }

    [Test]
    public void Notice_HostOwnNetworkStopped_ConnectionLost()
    {
        // 호스트 자신의 NGO가 멈추면 로비를 떠나 메인 메뉴로 가므로 상대가 나갔다고 알리지 않는다.
        Assert.AreEqual(LobbyFailure.ConnectionLost, Notice(OnlineRole.Host, false));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Notice_Guest_HostConnectionLost(bool hostStillRunning)
    {
        Assert.AreEqual(LobbyFailure.HostConnectionLost, Notice(OnlineRole.Guest, hostStillRunning));
    }

    [Test]
    public void Notice_RoleUnknownBecauseNetworkStoppedDuringLoad_ConnectionLost()
    {
        Assert.AreEqual(LobbyFailure.ConnectionLost, Notice(OnlineRole.Local, false));
    }

    [Test]
    public void Notice_UnknownRole_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Notice((OnlineRole)99, false));
    }

    private static LobbyFailure? Notice(OnlineRole role, bool hostStillRunning)
    {
        var state = new LobbyReturnState();
        state.MarkDisconnected(role, 0.0);
        return state.NoticeOnUnload(hostStillRunning);
    }
}
