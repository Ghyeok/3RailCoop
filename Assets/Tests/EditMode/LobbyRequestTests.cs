using System;
using NUnit.Framework;

/// <summary>
/// 한 번에 하나만 진행하는 로비 요청 (S-401, S-403): 티켓, 응답 대기 시간, 요청을 시작할 수 있는지, 끝난 요청의 늦은 응답 정리.
/// </summary>
public class LobbyRequestTests
{
    private const ulong LOBBY_A = 101;
    private const ulong LOBBY_B = 202;

    [Test]
    public void Begin_RecordsKindAndLobby_TicketIsCurrentUntilEnd()
    {
        var request = new LobbyRequest();
        int ticket = request.Begin(LobbyRequestKind.Join, LOBBY_A, 0.0);

        Assert.AreEqual(LobbyRequestKind.Join, request.Kind);
        Assert.AreEqual(LOBBY_A, request.Lobby);
        Assert.IsTrue(request.IsCurrent(ticket));

        request.End();

        Assert.AreEqual(LobbyRequestKind.None, request.Kind);
        Assert.AreEqual(0UL, request.Lobby);
        Assert.IsFalse(request.IsCurrent(ticket), "끝난 요청의 응답은 늦은 응답이다");
    }

    [Test]
    public void OldTicket_IsNotCurrentAfterNextRequest()
    {
        var request = new LobbyRequest();
        int first = request.Begin(LobbyRequestKind.Join, LOBBY_A, 0.0);
        request.End();
        int second = request.Begin(LobbyRequestKind.Join, LOBBY_A, 1.0);

        Assert.AreNotEqual(first, second);
        Assert.IsFalse(request.IsCurrent(first), "같은 로비에 다시 참가해도 이전 요청의 응답은 늦은 응답이다");
        Assert.IsTrue(request.IsCurrent(second));
    }

    [Test]
    public void Begin_WhileActive_Throws()
    {
        var request = new LobbyRequest();
        request.Begin(LobbyRequestKind.Create, 0, 0.0);

        Assert.Throws<InvalidOperationException>(() => request.Begin(LobbyRequestKind.Join, LOBBY_A, 0.0));
        Assert.AreEqual(LobbyRequestKind.Create, request.Kind, "진행 중인 요청은 그대로다");
    }

    [Test]
    public void Begin_None_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new LobbyRequest().Begin(LobbyRequestKind.None, 0, 0.0));
    }

    [TestCase(LobbyRequestKind.Create, 20.0)]
    [TestCase(LobbyRequestKind.Join, 20.0)]
    [TestCase(LobbyRequestKind.ConnectToHost, 30.0)]
    public void TryExpire_EndsRequestAtDeadline(LobbyRequestKind kind, double timeoutSeconds)
    {
        var request = new LobbyRequest();
        int ticket = request.Begin(kind, LOBBY_A, 10.0);

        Assert.IsFalse(request.TryExpire(10.0 + timeoutSeconds - 0.001, out _, out _));
        Assert.IsTrue(request.IsCurrent(ticket));

        Assert.IsTrue(request.TryExpire(10.0 + timeoutSeconds, out LobbyRequestKind expiredKind, out ulong expiredLobby));
        Assert.AreEqual(kind, expiredKind);
        Assert.AreEqual(LOBBY_A, expiredLobby);
        Assert.AreEqual(LobbyRequestKind.None, request.Kind);
        Assert.IsFalse(request.IsCurrent(ticket), "시간이 지난 요청의 응답은 늦은 응답이다");
        Assert.IsFalse(request.TryExpire(100.0, out _, out _), "한 번만");
    }

    [Test]
    public void TimeoutConstants()
    {
        Assert.AreEqual(20.0, LobbyRequest.CREATE_TIMEOUT_SECONDS);
        Assert.AreEqual(20.0, LobbyRequest.JOIN_TIMEOUT_SECONDS);
        Assert.AreEqual(30.0, LobbyRequest.CONNECT_TIMEOUT_SECONDS);
    }

    [Test]
    public void TryExpire_WithoutRequest_False()
    {
        Assert.IsFalse(new LobbyRequest().TryExpire(1000.0, out LobbyRequestKind kind, out _));
        Assert.AreEqual(LobbyRequestKind.None, kind);
    }

    [Test]
    public void CheckCreate_Free()
    {
        Assert.AreEqual(LobbyCreateCheck.Free, LobbyRequestRules.CheckCreate(LobbyRequestKind.None, false, false, false));
    }

    [Test]
    public void CheckCreate_PressedAgainWhileCreating_AlreadyCreating()
    {
        // 생성 중 다시 누른 것은 조용히 무시한다.
        Assert.AreEqual(LobbyCreateCheck.AlreadyCreating, LobbyRequestRules.CheckCreate(LobbyRequestKind.Create, false, false, false));
        Assert.AreEqual(LobbyCreateCheck.AlreadyCreating, LobbyRequestRules.CheckCreate(LobbyRequestKind.Create, true, true, true));
    }

    [TestCase(LobbyRequestKind.Join, false, false, false)]
    [TestCase(LobbyRequestKind.ConnectToHost, true, true, false)]
    [TestCase(LobbyRequestKind.None, true, false, false)]
    [TestCase(LobbyRequestKind.None, false, true, false)]
    [TestCase(LobbyRequestKind.None, false, false, true)]
    public void CheckCreate_LobbyOrNetworkInUse(LobbyRequestKind active, bool inLobby, bool listening, bool shuttingDown)
    {
        Assert.AreEqual(LobbyCreateCheck.InUse, LobbyRequestRules.CheckCreate(active, inLobby, listening, shuttingDown));
    }

    [Test]
    public void CanJoin_Free()
    {
        Assert.IsTrue(LobbyRequestRules.CanJoin(false, LobbyRequestKind.None, false, false, false));
    }

    [TestCase(true, LobbyRequestKind.None, false, false, false)]
    [TestCase(false, LobbyRequestKind.Create, false, false, false)]
    [TestCase(false, LobbyRequestKind.Join, false, false, false)]
    [TestCase(false, LobbyRequestKind.ConnectToHost, true, true, false)]
    [TestCase(false, LobbyRequestKind.None, true, false, false)]
    [TestCase(false, LobbyRequestKind.None, false, true, false)]
    [TestCase(false, LobbyRequestKind.None, false, false, true)]
    public void CanJoin_BusyOrSteamWaiting_False(bool steamWaiting, LobbyRequestKind active, bool inLobby, bool listening, bool shuttingDown)
    {
        Assert.IsFalse(LobbyRequestRules.CanJoin(steamWaiting, active, inLobby, listening, shuttingDown));
    }

    [Test]
    public void LateLobby_EnteredUnusedLobby_Leaves()
    {
        Assert.IsTrue(LobbyRequestRules.ShouldLeaveLateLobby(true, LOBBY_A, 0, LobbyRequestKind.None, 0));
        Assert.IsTrue(LobbyRequestRules.ShouldLeaveLateLobby(true, LOBBY_A, LOBBY_B, LobbyRequestKind.None, 0));
        Assert.IsTrue(LobbyRequestRules.ShouldLeaveLateLobby(true, LOBBY_A, 0, LobbyRequestKind.Join, LOBBY_B), "다른 로비에 참가 중");
        Assert.IsTrue(LobbyRequestRules.ShouldLeaveLateLobby(true, LOBBY_A, 0, LobbyRequestKind.Create, 0));
    }

    [Test]
    public void LateLobby_NotEntered_Stays()
    {
        Assert.IsFalse(LobbyRequestRules.ShouldLeaveLateLobby(false, LOBBY_A, 0, LobbyRequestKind.None, 0));
    }

    [Test]
    public void LateLobby_CurrentLobby_Stays()
    {
        // 같은 로비에 다시 들어가 쓰는 중이면 오래된 응답으로 현재 연결을 끊지 않는다.
        Assert.IsFalse(LobbyRequestRules.ShouldLeaveLateLobby(true, LOBBY_A, LOBBY_A, LobbyRequestKind.None, 0));
        Assert.IsFalse(LobbyRequestRules.ShouldLeaveLateLobby(true, LOBBY_A, LOBBY_A, LobbyRequestKind.ConnectToHost, LOBBY_A));
    }

    [Test]
    public void LateLobby_LobbyBeingJoinedAgain_Stays()
    {
        Assert.IsFalse(LobbyRequestRules.ShouldLeaveLateLobby(true, LOBBY_A, 0, LobbyRequestKind.Join, LOBBY_A));
    }
}
