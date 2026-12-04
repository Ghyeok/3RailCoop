using NUnit.Framework;

/// <summary>
/// 두 PC가 비교하는 STATE 줄과 DONE 줄의 형식 (S-801). 기대값은 Docs/TwoPC_AutoTest.md 5장 표의 예시 줄이다.
/// </summary>
public class AutoTestStateLineTests
{
    [Test]
    public void Lobby()
    {
        Assert.AreEqual("lobby id=109775241158227421 members=2", AutoTestStateLine.Lobby(109775241158227421UL, 2));
    }

    [Test]
    public void Ready()
    {
        Assert.AreEqual("ready count=2", AutoTestStateLine.Ready(2));
    }

    [Test]
    public void InGame()
    {
        Assert.AreEqual("ingame scene=InGameScene p1Lane=1 p2Lane=3 merged=false", AutoTestStateLine.InGame("InGameScene", 1, 3, false));
    }

    [Test]
    public void Attempt()
    {
        Assert.AreEqual("attempt n=1 seed=402 order=random", AutoTestStateLine.Attempt(1, 402, ObstacleSpawner.PatternOrder.Random));
        Assert.AreEqual("attempt n=2 seed=7 order=fixed", AutoTestStateLine.Attempt(2, 7, ObstacleSpawner.PatternOrder.Fixed));
    }

    [Test]
    public void Lanes()
    {
        Assert.AreEqual("lanes n=1 t=1.060 p1=2 p2=3 merged=false split=-",
            AutoTestStateLine.Lanes(1, "1.060", new LaneSnapshot(2, 3, false, false, 0, 0)));
        Assert.AreEqual("lanes n=1 t=2.000 p1=2 p2=2 merged=true split=1,3",
            AutoTestStateLine.Lanes(1, "2.000", new LaneSnapshot(2, 2, true, true, 1, 3)));
    }

    [Test]
    public void Stage()
    {
        Assert.AreEqual("stage n=1 gameover t=8.316", AutoTestStateLine.Stage(1, StageSyncKind.GameOver, "8.316"));
        Assert.AreEqual("stage n=3 clearing t=?", AutoTestStateLine.Stage(3, StageSyncKind.Clearing, "?"));
        Assert.AreEqual("stage n=3 cleared t=30.500", AutoTestStateLine.Stage(3, StageSyncKind.Cleared, "30.500"));
    }

    [Test]
    public void Record()
    {
        Assert.AreEqual("record n=1 p1=0/1 p2=1/0", AutoTestStateLine.Record(1, new KillDeathSnapshot(0, 1, 1, 0)));
    }

    [Test]
    public void Room()
    {
        Assert.AreEqual("room n=1 members=2 ownReady=false", AutoTestStateLine.Room(1, 2));
    }

    [Test]
    public void Seconds_FromAttemptStart_ThreeDecimals()
    {
        Assert.AreEqual("1.060", AutoTestStateLine.Seconds(100.0, 101.06));
        Assert.AreEqual("0.000", AutoTestStateLine.Seconds(100.0, 100.0));
        Assert.AreEqual("?", AutoTestStateLine.Seconds(null, 101.06), "출발 시각을 모르면");
    }

    [Test]
    public void DoneLines_AreReadByComparer()
    {
        string state = AutoTestLog.Line(AutoTestLog.STATE, AutoTestStateLine.Ready(2));
        string pass = AutoTestLog.Line(AutoTestLog.DONE, AutoTestLog.DoneDetail(true, null));
        string fail = AutoTestLog.Line(AutoTestLog.DONE, AutoTestLog.DoneDetail(false, "timeout start"));

        Assert.AreEqual("[AUTOTEST] DONE PASS", pass);
        Assert.AreEqual("[AUTOTEST] DONE FAIL timeout start", fail);
        Assert.IsTrue(AutoTestLogComparer.Compare(new[] { state, pass }, new[] { state, pass }).BothPassed);
        Assert.IsFalse(AutoTestLogComparer.Compare(new[] { state, pass }, new[] { state, fail }).BothPassed);
    }
}
