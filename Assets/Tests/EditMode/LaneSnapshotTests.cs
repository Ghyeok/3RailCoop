using NUnit.Framework;

/// <summary>두 플레이어 레일·합체 상태와 분리할 때 갈 레일 (S-402, D-021).</summary>
public class LaneSnapshotTests
{
    [Test]
    public void FromLanes_CarriesSplitLanesWhenSameLane()
    {
        var lanes = new CoopLanes(1, 3);
        Assert.AreEqual(new LaneSnapshot(1, 3, false, false, 0, 0), LaneSnapshot.From(lanes), "시작 상태");

        lanes.Step(1f, new[] { new CoopInput(0, 1, false), new CoopInput(1, -1, false) }, 0f, 0.1f);
        LaneSnapshot confirming = LaneSnapshot.From(lanes);
        Assert.AreEqual(2, confirming.Player1Lane);
        Assert.AreEqual(2, confirming.Player2Lane);
        Assert.IsFalse(confirming.Merged, "확인 중");
        Assert.IsTrue(confirming.SameLane);
        Assert.AreEqual(1, confirming.Player1SplitLane, "왔던 레일로");
        Assert.AreEqual(3, confirming.Player2SplitLane);

        lanes.Step(1.1f, new CoopInput[0], 0f, 0.1f);
        LaneSnapshot merged = LaneSnapshot.From(lanes);
        Assert.IsTrue(merged.Merged);
        Assert.AreNotEqual(confirming, merged, "합체 확정은 바뀐 결과");
    }

    [Test]
    public void DifferentLanes_HasNoSplitLanes()
    {
        var snapshot = new LaneSnapshot(1, 3, false, false, 2, 2);

        Assert.AreEqual(0, snapshot.Player1SplitLane);
        Assert.AreEqual(0, snapshot.Player2SplitLane);
        Assert.AreEqual(new LaneSnapshot(1, 3, false, false, 0, 0), snapshot);
    }
}
