using System;
using NUnit.Framework;

/// <summary>
/// Create Room을 눌렀을 때의 결정과 Steam 준비 대기 시간 판정 (S-403, D-010, D-023).
/// </summary>
public class SteamStartupWaitTests
{
    [Test]
    public void Decide_CreatesRoomWhenInitializedAndLoggedOn()
    {
        Assert.AreEqual(SteamStartupDecision.CreateRoom, SteamStartupWait.Decide(true, true, true));
        Assert.AreEqual(SteamStartupDecision.CreateRoom, SteamStartupWait.Decide(true, true, false), "초기화됐으면 설치 확인 결과는 보지 않는다");
    }

    [Test]
    public void Decide_WaitsForSignInWhenInitializedButNotLoggedOn()
    {
        Assert.AreEqual(SteamStartupDecision.WaitForSignIn, SteamStartupWait.Decide(true, false, true));
        Assert.AreEqual(SteamStartupDecision.WaitForSignIn, SteamStartupWait.Decide(true, false, false));
    }

    [Test]
    public void Decide_LaunchesSteamWhenNotInitializedButInstalled()
    {
        Assert.AreEqual(SteamStartupDecision.LaunchSteam, SteamStartupWait.Decide(false, false, true));
    }

    [Test]
    public void Decide_ReportsNotInstalledWhenNotInitializedAndNotInstalled()
    {
        Assert.AreEqual(SteamStartupDecision.NotInstalled, SteamStartupWait.Decide(false, false, false));
    }

    [Test]
    public void LaunchWait_TimesOutAfterThirtySeconds()
    {
        var wait = new SteamStartupWait();
        wait.Begin(SteamStartupDecision.LaunchSteam, 10);

        Assert.IsTrue(wait.IsWaiting);
        Assert.AreEqual(SteamWaitResult.Waiting, wait.Evaluate(10, false, false));
        Assert.AreEqual(SteamWaitResult.Waiting, wait.Evaluate(39.9, false, false));
        Assert.AreEqual(SteamWaitResult.TimedOut, wait.Evaluate(40, false, false));
        Assert.IsFalse(wait.IsWaiting);
        Assert.AreEqual(LobbyFailure.SteamStartTimeout, wait.TimeoutFailure);
    }

    [Test]
    public void LaunchWait_InitializedButNotLoggedOnAtDeadline_IsStartTimeout()
    {
        // Steam을 실행해 기다리는 동안 초기화만 되고 로그인되지 않으면 30초 안에 준비·로그인되지 않은 것이다.
        var wait = new SteamStartupWait();
        wait.Begin(SteamStartupDecision.LaunchSteam, 0);

        Assert.AreEqual(SteamWaitResult.Waiting, wait.Evaluate(20, true, false));
        Assert.AreEqual(SteamWaitResult.TimedOut, wait.Evaluate(30, true, false));
        Assert.AreEqual(LobbyFailure.SteamStartTimeout, wait.TimeoutFailure);
    }

    [Test]
    public void LaunchWait_ReadyWhenInitializedAndLoggedOn()
    {
        var wait = new SteamStartupWait();
        wait.Begin(SteamStartupDecision.LaunchSteam, 0);

        Assert.AreEqual(SteamWaitResult.Waiting, wait.Evaluate(5, true, false), "초기화만 되면 로그인을 더 기다린다");
        Assert.AreEqual(SteamWaitResult.Ready, wait.Evaluate(12, true, true));
        Assert.IsFalse(wait.IsWaiting);
    }

    [Test]
    public void SignInWait_TimesOutAfterFiveSecondsAsOffline()
    {
        var wait = new SteamStartupWait();
        wait.Begin(SteamStartupDecision.WaitForSignIn, 10);

        Assert.AreEqual(SteamWaitResult.Waiting, wait.Evaluate(14.9, true, false));
        Assert.AreEqual(SteamWaitResult.TimedOut, wait.Evaluate(15, true, false));
        Assert.IsFalse(wait.IsWaiting);
        Assert.AreEqual(LobbyFailure.SteamOffline, wait.TimeoutFailure);
    }

    [Test]
    public void SignInWait_ReadyWhenLoggedOnWithinFiveSeconds()
    {
        var wait = new SteamStartupWait();
        wait.Begin(SteamStartupDecision.WaitForSignIn, 10);

        Assert.AreEqual(SteamWaitResult.Ready, wait.Evaluate(12, true, true));
        Assert.IsFalse(wait.IsWaiting);
    }

    [Test]
    public void Evaluate_ReadyWinsAtDeadline()
    {
        var wait = new SteamStartupWait();
        wait.Begin(SteamStartupDecision.LaunchSteam, 0);

        Assert.AreEqual(SteamWaitResult.Ready, wait.Evaluate(30, true, true));
    }

    [Test]
    public void Begin_AfterWaitEnded_UsesNewDeadlineAndReason()
    {
        var wait = new SteamStartupWait();
        wait.Begin(SteamStartupDecision.LaunchSteam, 0);
        Assert.AreEqual(SteamWaitResult.TimedOut, wait.Evaluate(30, false, false));

        wait.Begin(SteamStartupDecision.WaitForSignIn, 100);

        Assert.AreEqual(SteamStartupDecision.WaitForSignIn, wait.Reason);
        Assert.AreEqual(SteamWaitResult.Waiting, wait.Evaluate(104, true, false));
        Assert.AreEqual(SteamWaitResult.TimedOut, wait.Evaluate(105, true, false));
        Assert.AreEqual(LobbyFailure.SteamOffline, wait.TimeoutFailure);
    }

    [TestCase(SteamStartupDecision.CreateRoom)]
    [TestCase(SteamStartupDecision.NotInstalled)]
    public void Begin_RejectsDecisionThatDoesNotWait(SteamStartupDecision decision)
    {
        var wait = new SteamStartupWait();

        Assert.Throws<ArgumentException>(() => wait.Begin(decision, 0));
        Assert.IsFalse(wait.IsWaiting);
    }

    [Test]
    public void Begin_WhileWaiting_Throws()
    {
        var wait = new SteamStartupWait();
        wait.Begin(SteamStartupDecision.LaunchSteam, 0);

        Assert.Throws<InvalidOperationException>(() => wait.Begin(SteamStartupDecision.WaitForSignIn, 1));
        Assert.AreEqual(SteamStartupDecision.LaunchSteam, wait.Reason, "기존 대기는 그대로다");
    }

    [Test]
    public void Evaluate_WhenNotWaiting_Throws()
    {
        var wait = new SteamStartupWait();

        Assert.Throws<InvalidOperationException>(() => wait.Evaluate(0, true, true));
    }
}
