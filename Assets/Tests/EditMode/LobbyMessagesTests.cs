using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

/// <summary>
/// 실패 종류별 오류 팝업 문구와 Steam 대기 상태 문구 선택 (S-403, D-010).
/// </summary>
public class LobbyMessagesTests
{
    private static IEnumerable<LobbyFailure> AllFailures =>
        Enum.GetValues(typeof(LobbyFailure)).Cast<LobbyFailure>();

    [Test]
    public void ForFailure_EveryFailureHasDistinctMessage()
    {
        var messages = AllFailures.Select(LobbyMessages.ForFailure).ToList();

        CollectionAssert.AllItemsAreNotNull(messages);
        Assert.IsTrue(messages.All(m => m.Trim().Length > 0), "빈 문구가 있다");
        CollectionAssert.AllItemsAreUnique(messages);
    }

    [TestCase(LobbyFailure.SteamNotInstalled, "Steam is not installed")]
    [TestCase(LobbyFailure.SteamStartTimeout, "Steam did not start or sign in within 30 seconds")]
    [TestCase(LobbyFailure.SteamOffline, "Steam is offline")]
    [TestCase(LobbyFailure.LobbyCreateFailed, "Could not create a room")]
    [TestCase(LobbyFailure.LobbyCreateTimeout, "Creating a room timed out")]
    [TestCase(LobbyFailure.LobbyJoinFailed, "Could not join the room")]
    [TestCase(LobbyFailure.LobbyJoinTimeout, "Joining the room timed out")]
    [TestCase(LobbyFailure.HostConnectionTimeout, "Connecting to the host timed out")]
    [TestCase(LobbyFailure.OtherPlayerLeft, "The other player left the game.")]
    [TestCase(LobbyFailure.HostConnectionLost, "Lost connection to the host.")]
    [TestCase(LobbyFailure.ConnectionLost, "The network connection was lost.")]
    public void ForFailure_StartsWithCause(LobbyFailure failure, string cause)
    {
        StringAssert.StartsWith(cause, LobbyMessages.ForFailure(failure));
    }

    [Test]
    public void ForFailure_UnknownFailure_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => LobbyMessages.ForFailure((LobbyFailure)999));
    }

    [TestCase(SteamStartupDecision.LaunchSteam, "Starting Steam...")]
    [TestCase(SteamStartupDecision.WaitForSignIn, "Connecting to Steam...")]
    public void ForSteamWait_ShowsWhatTheGameIsWaitingFor(SteamStartupDecision reason, string expected)
    {
        Assert.AreEqual(expected, LobbyMessages.ForSteamWait(reason));
    }

    [TestCase(SteamStartupDecision.CreateRoom)]
    [TestCase(SteamStartupDecision.NotInstalled)]
    public void ForSteamWait_DecisionThatDoesNotWait_Throws(SteamStartupDecision reason)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => LobbyMessages.ForSteamWait(reason));
    }
}
