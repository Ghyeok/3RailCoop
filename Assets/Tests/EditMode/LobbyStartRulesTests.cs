using NUnit.Framework;

/// <summary>
/// 대기방에서 호스트가 게임을 시작할 수 있는지 (S-701, D-027): 인원이 차고 연결된 플레이어가 모두 준비해야 한다.
/// </summary>
public class LobbyStartRulesTests
{
    [Test]
    public void TwoPlayersAllReady_CanStart()
    {
        Assert.AreEqual(2, LobbyStartRules.MIN_PLAYERS);
        Assert.IsTrue(LobbyStartRules.CanStart(2, 2));
    }

    [Test]
    public void HostAlone_CannotStart()
    {
        Assert.IsFalse(LobbyStartRules.CanStart(1, 1), "혼자 준비해도 인원이 모자라다");
        Assert.IsFalse(LobbyStartRules.CanStart(0, 0));
    }

    [TestCase(0)]
    [TestCase(1)]
    public void NotEveryoneReady_CannotStart(int readyCount)
    {
        Assert.IsFalse(LobbyStartRules.CanStart(2, readyCount));
    }
}
