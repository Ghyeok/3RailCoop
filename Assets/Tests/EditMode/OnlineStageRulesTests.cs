using NUnit.Framework;

/// <summary>
/// 온라인 인게임의 출발·전진·장애물 시각, 게스트 입력 처리, 연결 끊김, 판정 결과 규칙 (S-402, D-024).
/// </summary>
public class OnlineStageRulesTests
{
    private const float MARGIN = 0.06f;
    private const float LIMIT = 0.1f;

    [Test]
    public void StartTime_IsOneSecondLater()
    {
        Assert.AreEqual(11.5, OnlineStageRules.StartTimeFrom(10.5), 1e-9);
    }

    [TestCase(9.99, false)]
    [TestCase(10.0, true)]
    [TestCase(12.0, true)]
    public void Input_BeforeStart_IsIgnored(double pressedTime, bool accepted)
    {
        Assert.AreEqual(accepted, OnlineStageRules.AcceptsInput(pressedTime, 10.0));
    }

    [Test]
    public void Input_WithoutStartTime_IsIgnored()
    {
        Assert.IsFalse(OnlineStageRules.AcceptsInput(100.0, null), "출발 시각을 받기 전(대기 중)");
    }

    [Test]
    public void Distance_CountsFromStartTime()
    {
        Assert.AreEqual(0f, OnlineStageRules.DistanceAt(9.0, 10.0, 5f), "출발 전에는 시작 위치");
        Assert.AreEqual(0f, OnlineStageRules.DistanceAt(10.0, 10.0, 5f));
        Assert.AreEqual(7.5f, OnlineStageRules.DistanceAt(11.5, 10.0, 5f), 1e-5f);
        Assert.AreEqual(0f, OnlineStageRules.DistanceAt(11.5, null, 5f), "출발 시각이 없으면 0");
    }

    [Test]
    public void CycleTimeAndZ_DependOnlyOnIndex()
    {
        // 사이클 간격 1.5초, 속도 5, 생성 거리 20 → 사이클 i는 출발 + 1.5i초에 시작 Z + 7.5i + 20.
        Assert.AreEqual(10.0, OnlineStageRules.CycleSpawnTime(10.0, 0, 1.5f), 1e-9);
        Assert.AreEqual(14.5, OnlineStageRules.CycleSpawnTime(10.0, 3, 1.5f), 1e-9);
        Assert.AreEqual(20f, OnlineStageRules.CycleSpawnZ(0f, 0, 1.5f, 5f, 20f), 1e-5f);
        Assert.AreEqual(1f + 22.5f + 20f, OnlineStageRules.CycleSpawnZ(1f, 3, 1.5f, 5f, 20f), 1e-4f);
    }

    [Test]
    public void CycleZ_EqualsForwardPositionAtCycleTime_PlusSpawnDistance()
    {
        // 생성 위치는 그 사이클 시각의 전진 기준 위치 + 생성 거리다. 생성하는 프레임이 늦어도 같은 위치다.
        const double start = 100.0;
        const float interval = 1.5f;
        for (int i = 0; i < 30; i++)
        {
            double cycleTime = OnlineStageRules.CycleSpawnTime(start, i, interval);
            float expected = 2f + OnlineStageRules.DistanceAt(cycleTime, start, 5f) + 20f;
            Assert.AreEqual(expected, OnlineStageRules.CycleSpawnZ(2f, i, interval, 5f, 20f), 1e-3f, $"사이클 {i}");
        }
    }

    [Test]
    public void Seed_UsesOverridePlusAttempt_OrRandom()
    {
        Assert.AreEqual(77, OnlineStageRules.SeedFor(1, 77, () => 5));
        Assert.AreEqual(78, OnlineStageRules.SeedFor(2, 77, () => 5));
        Assert.AreEqual(int.MinValue, OnlineStageRules.SeedFor(2, int.MaxValue, () => 5), "넘치면 감싼다");
        Assert.AreEqual(5, OnlineStageRules.SeedFor(3, null, () => 5));
    }

    [Test]
    public void GuestNotReady_WarnsOnceAfterTenSeconds()
    {
        Assert.IsFalse(OnlineStageRules.ShouldWarnGuestNotReady(19.9, 10.0, false, false));
        Assert.IsTrue(OnlineStageRules.ShouldWarnGuestNotReady(20.0, 10.0, false, false));
        Assert.IsFalse(OnlineStageRules.ShouldWarnGuestNotReady(25.0, 10.0, false, true), "한 번만");
        Assert.IsFalse(OnlineStageRules.ShouldWarnGuestNotReady(25.0, 10.0, true, false), "이미 출발했으면 경고하지 않는다");
    }

    [Test]
    public void PressedTime_IsNotLaterThanArrival()
    {
        Assert.AreEqual(5.0, OnlineStageRules.ClampPressedTime(5.2, 5.0), 1e-9, "게스트 시계가 앞선 경우");
        Assert.AreEqual(4.9, OnlineStageRules.ClampPressedTime(4.9, 5.0), 1e-9);
    }

    [Test]
    public void ExtraDelay_IsArrivalAfterDueTime()
    {
        Assert.AreEqual(-0.02, OnlineStageRules.ExtraDelay(10.0, 10.04, MARGIN), 1e-6);
        Assert.AreEqual(0.05, OnlineStageRules.ExtraDelay(10.0, 10.11, MARGIN), 1e-6);
    }

    [TestCase(10.03f, GuestInputOutcome.OnTime)]
    [TestCase(10.06f, GuestInputOutcome.OnTime)]
    [TestCase(10.1f, GuestInputOutcome.Late)]
    [TestCase(10.2f, GuestInputOutcome.Dropped)]
    public void GuestInput_GoesThroughTimeline_WithHostMargin(float arrival, GuestInputOutcome expected)
    {
        // 호스트는 게스트 입력을 같은 판정 코드(S-202)에 전송 여유·한도로 넣는다.
        var timeline = new CoopInputTimeline(new CoopLanes(1, 3));
        bool accepted = timeline.Receive(new CoopInput(1, -1, false), 10f, arrival, MARGIN, LIMIT);

        Assert.AreEqual(expected, OnlineStageRules.ClassifyGuestInput(accepted, 10f, arrival, MARGIN));
    }

    [Test]
    public void HostAndGuestInputs_PressedTogether_AreJudgedTogetherAfterMargin()
    {
        // 호스트(P1 1→2)와 게스트(P2 3→2)가 같은 시각에 눌렀고 게스트 입력이 여유 안에 도착했다 → 함께 판정해 가운데에서 합체 확인.
        var lanes = new CoopLanes(1, 3);
        var timeline = new CoopInputTimeline(lanes);
        timeline.Receive(new CoopInput(0, 1, false), 10f, 10f, MARGIN, LIMIT);
        timeline.Receive(new CoopInput(1, -1, false), 10f, 10.03f, MARGIN, LIMIT);

        timeline.Advance(10.05f, 0.2f, 0.1f);
        Assert.AreEqual(1, lanes.Player1Lane, "반영 예정 시각 전에는 판정하지 않는다");

        var steps = timeline.Advance(10.07f, 0.2f, 0.1f);
        Assert.AreEqual(1, steps.Count, "같은 시각 한 번에 판정");
        Assert.AreEqual((float)(10f + MARGIN), steps[0].Time);
        Assert.AreEqual(2, lanes.Player1Lane);
        Assert.AreEqual(2, lanes.Player2Lane);
    }

    [TestCase(StageState.Playing, false)]
    [TestCase(StageState.Clearing, true)]
    [TestCase(StageState.GameOver, false)]
    [TestCase(StageState.Cleared, false)]
    public void Disconnect_ClearsOnlyAfterClearConfirmed(StageState state, bool clears)
    {
        Assert.AreEqual(clears, OnlineStageRules.ClearsOnDisconnect(state));
    }

    [Test]
    public void LaneSnapshot_FromLanes_CarriesSplitLanesWhenSameLane()
    {
        var lanes = new CoopLanes(1, 3);
        Assert.AreEqual(LaneSnapshot.AtStart(1, 3), LaneSnapshot.From(lanes));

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
    public void LaneSnapshot_DifferentLanes_HasNoSplitLanes()
    {
        var snapshot = new LaneSnapshot(1, 3, false, false, 2, 2);

        Assert.AreEqual(0, snapshot.Player1SplitLane);
        Assert.AreEqual(0, snapshot.Player2SplitLane);
        Assert.AreEqual(LaneSnapshot.AtStart(1, 3), snapshot);
    }
}
