using NUnit.Framework;

/// <summary>
/// 온라인 인게임 한 판의 시도·준비·끊김 규칙 (S-402, D-024): 출발 시각, 시드, 게스트 준비 경고, 재시도 조건, 지난 시도 메시지, 끊김.
/// </summary>
public class InGameSessionTests
{
    private const ObstacleSpawner.PatternOrder SCENE_ORDER = ObstacleSpawner.PatternOrder.Fixed;

    [Test]
    public void StartNextAttempt_NumbersFromOne_StartsOneSecondLater()
    {
        var session = new InGameSession(OnlineRole.Host, 0.0);

        InGameMessage first = session.StartNextAttempt(10.5, SCENE_ORDER, () => 5);
        InGameMessage second = session.StartNextAttempt(20.0, SCENE_ORDER, () => 6);

        Assert.AreEqual(InGameMessageType.StartAttempt, first.Type);
        Assert.AreEqual(1, first.Attempt);
        Assert.AreEqual(11.5, first.Time, 1e-9);
        Assert.AreEqual(5, first.Seed, "지정이 없으면 무작위 시드");
        Assert.AreEqual(SCENE_ORDER, first.PatternOrder, "지정이 없으면 씬 설정");
        Assert.AreEqual(2, second.Attempt);
        Assert.AreEqual(6, second.Seed);
        Assert.AreEqual(2, session.Attempt);
        Assert.AreEqual(21.0, session.AttemptStartTime, 1e-9);
    }

    [Test]
    public void OverridePatterns_SeedAddsAttempt_AndOrderOverridesScene()
    {
        var session = new InGameSession(OnlineRole.Host, 0.0);
        session.OverridePatterns(ObstacleSpawner.PatternOrder.Random, 77);

        InGameMessage first = session.StartNextAttempt(0.0, SCENE_ORDER, () => 5);
        InGameMessage second = session.StartNextAttempt(0.0, SCENE_ORDER, () => 5);

        Assert.AreEqual(77, first.Seed);
        Assert.AreEqual(78, second.Seed);
        Assert.AreEqual(ObstacleSpawner.PatternOrder.Random, first.PatternOrder);
    }

    [Test]
    public void OverridePatterns_SeedWrapsOnOverflow()
    {
        var session = new InGameSession(OnlineRole.Host, 0.0);
        session.OverridePatterns(null, int.MaxValue);
        session.StartNextAttempt(0.0, SCENE_ORDER, () => 5);

        Assert.AreEqual(int.MinValue, session.StartNextAttempt(0.0, SCENE_ORDER, () => 5).Seed);
    }

    [Test]
    public void OverridePatterns_IgnoredAfterFirstAttempt_AndOnGuest()
    {
        var host = new InGameSession(OnlineRole.Host, 0.0);
        host.StartNextAttempt(0.0, SCENE_ORDER, () => 5);
        host.OverridePatterns(ObstacleSpawner.PatternOrder.Random, 77);
        Assert.AreEqual(6, host.StartNextAttempt(0.0, SCENE_ORDER, () => 6).Seed, "첫 시도 뒤에는 바꾸지 않는다");

        var guest = new InGameSession(OnlineRole.Guest, 0.0);
        guest.OverridePatterns(ObstacleSpawner.PatternOrder.Random, 77);
        Assert.AreEqual(5, guest.StartNextAttempt(0.0, SCENE_ORDER, () => 5).Seed);
    }

    [Test]
    public void GuestClockReady_StartsFirstAttemptOnlyOnce()
    {
        var session = new InGameSession(OnlineRole.Host, 0.0);

        Assert.IsTrue(session.OnGuestClockReady());
        session.StartNextAttempt(0.0, SCENE_ORDER, () => 5);

        Assert.IsFalse(session.OnGuestClockReady(), "준비 알림이 다시 와도 첫 시도는 한 번");
    }

    [Test]
    public void CanStartNextAttempt_OnlyHostAfterGuestReady_UntilDisconnected()
    {
        var session = new InGameSession(OnlineRole.Host, 0.0);
        Assert.IsFalse(session.CanStartNextAttempt, "게스트 준비 전");

        session.OnGuestClockReady();
        Assert.IsTrue(session.CanStartNextAttempt);

        session.MarkDisconnected();
        Assert.IsFalse(session.CanStartNextAttempt, "끊긴 뒤");

        var guest = new InGameSession(OnlineRole.Guest, 0.0);
        guest.OnGuestClockReady();
        Assert.IsFalse(guest.CanStartNextAttempt, "게스트는 재시도를 정하지 않는다");
    }

    [Test]
    public void GuestNotReady_WarnsOnceAfterTenSeconds()
    {
        var session = new InGameSession(OnlineRole.Host, 10.0);

        Assert.IsFalse(session.ConsumeGuestNotReadyWarning(19.9));
        Assert.IsTrue(session.ConsumeGuestNotReadyWarning(20.0));
        Assert.IsFalse(session.ConsumeGuestNotReadyWarning(25.0), "한 번만");
    }

    [Test]
    public void GuestNotReady_NoWarningAfterFirstAttempt()
    {
        var session = new InGameSession(OnlineRole.Host, 10.0);
        session.StartNextAttempt(11.0, SCENE_ORDER, () => 5);

        Assert.IsFalse(session.ConsumeGuestNotReadyWarning(25.0));
    }

    [Test]
    public void Guest_AppliesStart_AndDropsOtherAttemptMessages()
    {
        var session = new InGameSession(OnlineRole.Guest, 0.0);
        Assert.IsTrue(session.IsCurrent(InGameMessage.RecordState(0, default)), "첫 시도 전 시도 번호 0");

        session.ApplyStart(InGameMessage.StartAttempt(2, 12.5, 7, SCENE_ORDER));

        Assert.AreEqual(2, session.Attempt);
        Assert.AreEqual(12.5, session.AttemptStartTime, 1e-9);
        Assert.IsTrue(session.IsCurrent(InGameMessage.LaneState(2, 13.0, default)));
        Assert.IsFalse(session.IsCurrent(InGameMessage.LaneState(1, 13.0, default)), "지난 시도");
        Assert.IsFalse(session.IsCurrent(InGameMessage.StageState(3, StageSyncKind.GameOver, 13.0)), "다음 시도");
    }

    [Test]
    public void MarkDisconnected_OnlyFirstTime()
    {
        var session = new InGameSession(OnlineRole.Guest, 0.0);

        Assert.IsTrue(session.MarkDisconnected());
        Assert.IsTrue(session.IsDisconnected);
        Assert.IsFalse(session.MarkDisconnected());
    }
}
