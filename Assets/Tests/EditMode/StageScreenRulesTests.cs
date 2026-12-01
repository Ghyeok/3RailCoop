using NUnit.Framework;

/// <summary>
/// 게임 오버·클리어 화면의 R·Esc 처리와 메시지 (S-702, D-027).
/// </summary>
public class StageScreenRulesTests
{
    [TestCase(StageState.GameOver)]
    [TestCase(StageState.Cleared)]
    public void Host_RetriesWithR_ReturnsToRoomWithEsc(StageState state)
    {
        Assert.AreEqual(StageScreenAction.Retry, StageScreenRules.Decide(OnlineRole.Host, state, false, true, false));
        Assert.AreEqual(StageScreenAction.ReturnToRoom, StageScreenRules.Decide(OnlineRole.Host, state, false, false, true));
        Assert.AreEqual(StageScreenAction.None, StageScreenRules.Decide(OnlineRole.Host, state, false, false, false));
    }

    [Test]
    public void Host_BothKeysInSameFrame_RetryFirst()
    {
        Assert.AreEqual(StageScreenAction.Retry, StageScreenRules.Decide(OnlineRole.Host, StageState.GameOver, false, true, true));
    }

    [TestCase(StageState.GameOver)]
    [TestCase(StageState.Cleared)]
    public void Local_RetriesWithR_IgnoresEsc(StageState state)
    {
        Assert.AreEqual(StageScreenAction.Retry, StageScreenRules.Decide(OnlineRole.Local, state, false, true, false));
        Assert.AreEqual(StageScreenAction.None, StageScreenRules.Decide(OnlineRole.Local, state, false, false, true));
    }

    [TestCase(StageState.GameOver)]
    [TestCase(StageState.Cleared)]
    public void Guest_IgnoresBothKeys(StageState state)
    {
        Assert.AreEqual(StageScreenAction.None, StageScreenRules.Decide(OnlineRole.Guest, state, false, true, true));
    }

    [TestCase(OnlineRole.Local, StageState.Playing)]
    [TestCase(OnlineRole.Local, StageState.Clearing)]
    [TestCase(OnlineRole.Host, StageState.Playing)]
    [TestCase(OnlineRole.Host, StageState.Clearing)]
    public void WhilePlayingOrBeforeClearScreen_IgnoresBothKeys(OnlineRole role, StageState state)
    {
        Assert.AreEqual(StageScreenAction.None, StageScreenRules.Decide(role, state, false, true, true));
    }

    [TestCase(OnlineRole.Local, StageState.GameOver)]
    [TestCase(OnlineRole.Host, StageState.GameOver)]
    [TestCase(OnlineRole.Host, StageState.Cleared)]
    public void AfterConnectionLost_IgnoresBothKeys(OnlineRole role, StageState state)
    {
        Assert.AreEqual(StageScreenAction.None, StageScreenRules.Decide(role, state, true, true, true));
    }

    [TestCase(OnlineRole.Local, StageState.GameOver, "GAME OVER\nPress R to retry")]
    [TestCase(OnlineRole.Local, StageState.Cleared, "CLEAR!\nPress R to play again")]
    [TestCase(OnlineRole.Host, StageState.GameOver, "GAME OVER\nR: Retry  Esc: Back to room")]
    [TestCase(OnlineRole.Host, StageState.Cleared, "CLEAR!\nR: Play again  Esc: Back to room")]
    [TestCase(OnlineRole.Guest, StageState.GameOver, "GAME OVER\nWaiting for host")]
    [TestCase(OnlineRole.Guest, StageState.Cleared, "CLEAR!\nWaiting for host")]
    public void Message_ByRoleAndState(OnlineRole role, StageState state, string expected)
    {
        Assert.AreEqual(expected, StageScreenRules.Message(role, state, false));
    }

    [TestCase(OnlineRole.Host)]
    [TestCase(OnlineRole.Guest)]
    public void Message_ConnectionLost_KeepsHeadline(OnlineRole role)
    {
        Assert.AreEqual("Connection lost", StageScreenRules.Message(role, StageState.Playing, true));
        Assert.AreEqual("Connection lost", StageScreenRules.Message(role, StageState.Clearing, true));
        Assert.AreEqual("GAME OVER\nConnection lost", StageScreenRules.Message(role, StageState.GameOver, true));
        Assert.AreEqual("CLEAR!\nConnection lost", StageScreenRules.Message(role, StageState.Cleared, true));
    }

    [TestCase(OnlineRole.Local)]
    [TestCase(OnlineRole.Host)]
    [TestCase(OnlineRole.Guest)]
    public void Message_WhilePlaying_None(OnlineRole role)
    {
        Assert.IsNull(StageScreenRules.Message(role, StageState.Playing, false));
        Assert.IsNull(StageScreenRules.Message(role, StageState.Clearing, false));
    }
}
