using System.Collections.Generic;
using NUnit.Framework;

/// <summary>
/// 전송 여유와 늦은 입력 처리 (S-202, D-018, Game_Design §4 네트워크 입력과 지연 처리).
/// 레일 번호는 1~3, 플레이어 번호는 0(Player1)·1(Player2)이다. 판정 규칙 자체는 CoopLanesTests가 맡는다.
/// </summary>
public class CoopInputTimelineTests
{
    private const int P1 = 0;
    private const int P2 = 1;
    private const float COOLDOWN = 0.2f;
    private const float W = 0.1f;
    private const float L = 0.06f;
    private const float LIMIT = 0.1f;

    // 경계 테스트용. 이진수로 정확히 나타나는 값이라 '정확히 한도만큼 늦음'이 부동소수 오차 없이 정해진다.
    private const float EXACT_L = 0.0625f;
    private const float EXACT_LIMIT = 0.125f;

    private static CoopInput Move(int player, int direction) => new CoopInput(player, direction, false);
    private static CoopInput Split(int player) => new CoopInput(player, 0, true);

    private static InputArrival Receive(CoopInputTimeline timeline, CoopInput input, float pressedTime, float arrivalTime)
    {
        return timeline.Receive(input, pressedTime, arrivalTime, L, LIMIT);
    }

    /// <summary>now까지 판정하고, 이번에 일어난 판정을 복사해 돌려준다.</summary>
    private static List<TimedCoopStep> Advance(CoopInputTimeline timeline, float now)
    {
        return new List<TimedCoopStep>(timeline.Advance(now, COOLDOWN, W));
    }

    private static void AssertLanes(CoopLanes lanes, int expected1, int expected2)
    {
        Assert.AreEqual(expected1, lanes.Player1Lane, "Player1 레일");
        Assert.AreEqual(expected2, lanes.Player2Lane, "Player2 레일");
    }

    /// <summary>1번 레일에서 합체한 상태를 만든다. Player2가 2→1로 들어와 0.16에 확정된다.</summary>
    private static CoopInputTimeline CreateMerged(out CoopLanes lanes)
    {
        lanes = new CoopLanes(1, 2);
        var timeline = new CoopInputTimeline(lanes);
        Receive(timeline, Move(P2, -1), 0f, 0f);
        Advance(timeline, 0.2f);
        Assert.IsTrue(lanes.IsMerged, "준비: 1번 레일에서 합체");
        return timeline;
    }

    // ---- 전송 여유 ----

    [Test]
    public void OnTimeInput_AppliedAtPressedTimePlusMargin()
    {
        var lanes = new CoopLanes(1, 3);
        var timeline = new CoopInputTimeline(lanes);

        Assert.AreEqual(InputArrival.OnTime, Receive(timeline, Move(P1, 1), 1f, 1.03f));
        Advance(timeline, 1.03f);
        Advance(timeline, 1.05f);
        AssertLanes(lanes, 1, 3);

        List<TimedCoopStep> steps = Advance(timeline, 1.1f);

        AssertLanes(lanes, 2, 3);
        Assert.AreEqual(1, steps.Count);
        Assert.AreEqual(1f + L, steps[0].Time, 1e-6f, "누른 시각 + 전송 여유에 판정");
        Assert.IsTrue(steps[0].Result.Player1Moved);
    }

    [Test]
    public void HostInput_AlsoWaitsTransmissionMargin()
    {
        // 호스트 자신의 입력은 누른 순간 도착한다.
        var lanes = new CoopLanes(1, 3);
        var timeline = new CoopInputTimeline(lanes);
        Receive(timeline, Move(P1, 1), 1f, 1f);

        Advance(timeline, 1f);
        AssertLanes(lanes, 1, 3);

        Advance(timeline, 1f + L);
        AssertLanes(lanes, 2, 3);
    }

    [TestCase(0.31f, Description = "누른 순서대로 도착")]
    [TestCase(0.35f, Description = "나중에 누른 Player1 분리가 먼저 도착")]
    public void OnTimeInputs_AppliedInPressedOrder_RegardlessOfArrivalOrder(float player2ArrivalTime)
    {
        CoopInputTimeline timeline = CreateMerged(out CoopLanes lanes);
        var steps = new List<TimedCoopStep>();

        // Player2가 0.30, Player1이 0.32에 분리를 누른다. 둘 다 반영 예정 시각 전에 도착한다.
        var arrivals = new List<(float time, CoopInput input, float pressed)>
        {
            (player2ArrivalTime, Split(P2), 0.30f),
            (0.33f, Split(P1), 0.32f),
        };
        arrivals.Sort((a, b) => a.time.CompareTo(b.time));
        foreach (var arrival in arrivals)
        {
            Assert.AreEqual(InputArrival.OnTime, Receive(timeline, arrival.input, arrival.pressed, arrival.time));
            steps.AddRange(Advance(timeline, arrival.time));
        }
        steps.AddRange(Advance(timeline, 0.5f));

        TimedCoopStep split = steps.Find(s => s.Result.Player1Split || s.Result.Player2Split);
        Assert.IsTrue(split.Result.Player2Split, "먼저 누른 Player2가 분리한 플레이어");
        Assert.IsFalse(split.Result.Player1Split, "나중에 누른 분리는 무시");
        Assert.AreEqual(1, steps.FindAll(s => s.Result.Player1Split || s.Result.Player2Split).Count, "분리는 한 번");
        AssertLanes(lanes, 1, 2);
    }

    [Test]
    public void InputsWithSameDueTime_AppliedTogether()
    {
        // 같은 시각에 누른 두 분리는 도착 시각이 달라도 한 번에 넣어, 분리한 플레이어가 없다 (D-019).
        CoopInputTimeline timeline = CreateMerged(out CoopLanes lanes);
        var steps = new List<TimedCoopStep>();

        Receive(timeline, Split(P1), 0.3f, 0.31f);
        steps.AddRange(Advance(timeline, 0.31f));
        Receive(timeline, Split(P2), 0.3f, 0.35f);
        steps.AddRange(Advance(timeline, 0.5f));

        TimedCoopStep split = steps.Find(s => s.Result.Player1Split || s.Result.Player2Split);
        Assert.IsTrue(split.Result.Player1Split && split.Result.Player2Split, "두 분리를 같은 시각에 반영");
        Assert.IsFalse(lanes.IsMerged);
    }

    [Test]
    public void ZeroMargin_AppliesAtPressedTime()
    {
        // 한 기기 로컬 플레이는 전송 여유가 0이다 (D-018).
        var lanes = new CoopLanes(1, 3);
        var timeline = new CoopInputTimeline(lanes);
        timeline.Receive(Move(P1, 1), 1f, 1f, 0f, LIMIT);

        List<TimedCoopStep> steps = Advance(timeline, 1f);

        AssertLanes(lanes, 2, 3);
        Assert.AreEqual(1, steps.Count);
        Assert.AreEqual(1f, steps[0].Time);
    }

    [Test]
    public void Advance_ConfirmsMergeWithoutNewInputs()
    {
        var lanes = new CoopLanes(1, 2);
        var timeline = new CoopInputTimeline(lanes);
        Receive(timeline, Move(P2, -1), 0f, 0f);

        Advance(timeline, 0.15f);
        Assert.IsFalse(lanes.IsMerged, "들어간 시각 0.06 + 확인 시간 0.1 전");

        Advance(timeline, 0.17f);
        Assert.IsTrue(lanes.IsMerged);
    }

    // ---- 늦은 입력 ----

    [Test]
    public void LateInputWithinLimit_AppliedAtArrivalTime()
    {
        var lanes = new CoopLanes(1, 3);
        var timeline = new CoopInputTimeline(lanes);

        // 반영 예정 시각 1.06보다 0.04 늦게 도착한다.
        Assert.AreEqual(InputArrival.Late, Receive(timeline, Move(P1, 1), 1f, 1.1f));
        List<TimedCoopStep> steps = Advance(timeline, 1.1f);

        AssertLanes(lanes, 2, 3);
        Assert.AreEqual(1, steps.Count);
        Assert.AreEqual(1.1f, steps[0].Time, "도착한 순간의 판정 시각");
    }

    [TestCase(0.18f, 2, Description = "제때 도착: 반영 예정 시각 0.21은 쿨타임 중이라 버린다")]
    [TestCase(0.28f, 1, Description = "늦게 도착: 도착 시각 0.28은 쿨타임(0.26까지)이 끝나 이동한다")]
    public void LateInput_CooldownCheckedAtArrivalTime(float secondArrivalTime, int expectedLane)
    {
        var lanes = new CoopLanes(1, 3);
        var timeline = new CoopInputTimeline(lanes);
        Receive(timeline, Move(P1, 1), 0f, 0f);
        Advance(timeline, 0.1f);
        AssertLanes(lanes, 2, 3);

        Receive(timeline, Move(P1, -1), 0.15f, secondArrivalTime);
        Advance(timeline, secondArrivalTime);
        Advance(timeline, 0.5f);

        Assert.AreEqual(expectedLane, lanes.Player1Lane);
    }

    [Test]
    public void LateEntry_MergeConfirmStartsAtArrivalTime()
    {
        // Player2가 0에 누른 진입이 0.12에 늦게 도착해 0.12에 들어간다. 합체 확정은 0.22다.
        // Player1이 0.20에 떠나면 합체하지 않는다. 반영 예정 시각(0.06)을 기준으로 했다면 0.16에 합체해 떠나지 못한다.
        var lanes = new CoopLanes(1, 2);
        var timeline = new CoopInputTimeline(lanes);

        Assert.AreEqual(InputArrival.Late, Receive(timeline, Move(P2, -1), 0f, 0.12f));
        Advance(timeline, 0.12f);
        AssertLanes(lanes, 1, 1);

        Receive(timeline, Move(P1, 1), 0.14f, 0.15f);
        Advance(timeline, 0.15f);
        Advance(timeline, 0.18f);
        Assert.IsFalse(lanes.IsMerged, "0.16에는 아직 확인 중");

        Advance(timeline, 0.5f);

        Assert.IsFalse(lanes.IsMerged);
        AssertLanes(lanes, 2, 1);
    }

    [Test]
    public void LateSplit_SplitterComparedAtArrivalTime()
    {
        // Player1이 먼저(0.30) 눌렀지만 반영 예정 시각 0.36보다 늦게 0.38에 도착해 0.38에 판정된다.
        // Player2는 0.31에 눌러 제때 도착해 0.37에 판정된다. 두 입력을 한 번에 판정해도 판정 시각 순서를 따른다.
        CoopInputTimeline timeline = CreateMerged(out _);
        var steps = new List<TimedCoopStep>();

        Receive(timeline, Split(P2), 0.31f, 0.33f);
        steps.AddRange(Advance(timeline, 0.33f));
        Assert.AreEqual(InputArrival.Late, Receive(timeline, Split(P1), 0.3f, 0.38f));
        steps.AddRange(Advance(timeline, 0.38f));

        List<TimedCoopStep> splits = steps.FindAll(s => s.Result.Player1Split || s.Result.Player2Split);
        Assert.AreEqual(1, splits.Count, "분리는 한 번");
        Assert.IsTrue(splits[0].Result.Player2Split, "판정 시각이 빠른 Player2가 분리한 플레이어");
        Assert.IsFalse(splits[0].Result.Player1Split);
    }

    [Test]
    public void LateSplit_AtSameJudgedTimeAsOpponent_NoSplitter()
    {
        CoopInputTimeline timeline = CreateMerged(out _);
        float player2DueTime = 0.33f + L;

        Receive(timeline, Split(P2), 0.33f, 0.35f);
        Advance(timeline, 0.35f);
        Assert.AreEqual(InputArrival.Late, Receive(timeline, Split(P1), 0.3f, player2DueTime), "준비: 한도 미만으로 늦음");
        List<TimedCoopStep> steps = Advance(timeline, player2DueTime);

        TimedCoopStep split = steps.Find(s => s.Result.Player1Split || s.Result.Player2Split);
        Assert.IsTrue(split.Result.Player1Split && split.Result.Player2Split, "같은 판정 시각이라 분리한 플레이어가 없다");
    }

    [Test]
    public void LateInput_DoesNotUndoConfirmedMerge()
    {
        // Player1의 이탈(0.05에 누름)이 제때 왔다면 0.11에 떠나 합체를 막았다. 0.20에 늦게 도착하면 이미 0.16에 합체해 무시한다.
        var lanes = new CoopLanes(1, 2);
        var timeline = new CoopInputTimeline(lanes);
        Receive(timeline, Move(P2, -1), 0f, 0f);
        Advance(timeline, 0.17f);
        Assert.IsTrue(lanes.IsMerged, "준비: 합체 확정");

        Assert.AreEqual(InputArrival.Late, Receive(timeline, Move(P1, 1), 0.05f, 0.2f));
        List<TimedCoopStep> steps = Advance(timeline, 0.2f);

        Assert.IsTrue(lanes.IsMerged);
        AssertLanes(lanes, 1, 1);
        Assert.IsFalse(steps.Exists(s => s.Result.Player1Moved));
    }

    [Test]
    public void LateInput_DoesNotUndoAppliedMove()
    {
        // Player1이 0.00에 누른 왼쪽 이동이 0.15에 늦게 도착한다. 그 사이 0.04에 누른 오른쪽 이동이 0.10에 이미 반영되었다.
        // 늦은 입력은 0.15에 판정되어 쿨타임으로 버려지고, 반영한 이동은 되돌리지 않는다.
        var lanes = new CoopLanes(2, 1);
        var timeline = new CoopInputTimeline(lanes);

        Receive(timeline, Move(P1, 1), 0.04f, 0.06f);
        Advance(timeline, 0.1f);
        AssertLanes(lanes, 3, 1);

        Assert.AreEqual(InputArrival.Late, Receive(timeline, Move(P1, -1), 0f, 0.15f));
        Advance(timeline, 0.15f);
        Advance(timeline, 0.5f);

        AssertLanes(lanes, 3, 1);
    }

    // ---- 한도 경계 ----

    [Test]
    public void ArrivingExactlyAtDueTime_IsOnTime()
    {
        // 한도 0이면 늦은 입력은 모두 버린다. 반영 예정 시각에 도착한 입력은 늦은 것이 아니다.
        var lanes = new CoopLanes(1, 3);
        var timeline = new CoopInputTimeline(lanes);

        Assert.AreEqual(InputArrival.OnTime, timeline.Receive(Move(P1, 1), 1f, 1.0625f, EXACT_L, 0f));
        Advance(timeline, 1.0625f);

        AssertLanes(lanes, 2, 3);
    }

    [Test]
    public void LateInputJustUnderLimit_Applied()
    {
        var lanes = new CoopLanes(1, 3);
        var timeline = new CoopInputTimeline(lanes);

        // 반영 예정 시각 1.0625보다 0.109375 늦다 (한도 0.125 미만).
        Assert.AreEqual(InputArrival.Late, timeline.Receive(Move(P1, 1), 1f, 1.171875f, EXACT_L, EXACT_LIMIT));
        Advance(timeline, 1.171875f);

        AssertLanes(lanes, 2, 3);
    }

    [TestCase(1.1875f, Description = "정확히 한도만큼 늦음")]
    [TestCase(1.3f, Description = "한도보다 더 늦음")]
    public void LateInputAtOrBeyondLimit_DroppedAndNeverApplied(float arrivalTime)
    {
        var lanes = new CoopLanes(1, 3);
        var timeline = new CoopInputTimeline(lanes);

        Assert.AreEqual(InputArrival.Dropped, timeline.Receive(Move(P1, 1), 1f, arrivalTime, EXACT_L, EXACT_LIMIT));
        List<TimedCoopStep> steps = Advance(timeline, arrivalTime);
        steps.AddRange(Advance(timeline, 5f));

        AssertLanes(lanes, 1, 3);
        Assert.IsFalse(steps.Exists(s => s.Result.Player1Moved));
    }

    [Test]
    public void DroppedInput_DoesNotDropOtherInputsArrivingTogether()
    {
        // 한 패킷에 담겨 같은 시각에 도착해도 너무 늦은 입력만 버린다.
        var lanes = new CoopLanes(1, 3);
        var timeline = new CoopInputTimeline(lanes);

        Assert.AreEqual(InputArrival.Dropped, Receive(timeline, Move(P1, 1), 0f, 0.5f));
        Assert.AreEqual(InputArrival.OnTime, Receive(timeline, Move(P2, -1), 0.45f, 0.5f));
        Advance(timeline, 1f);

        AssertLanes(lanes, 1, 2);
    }

    // ---- 재시도·호출 순서 ----

    [Test]
    public void Clear_DropsPendingInputs()
    {
        var lanes = new CoopLanes(1, 3);
        var timeline = new CoopInputTimeline(lanes);
        Receive(timeline, Move(P1, 1), 1f, 1f);

        timeline.Clear();
        lanes.ResetToStart();
        Advance(timeline, 2f);

        AssertLanes(lanes, 1, 3);
    }

    [Test]
    public void InputArrivingAtAlreadyJudgedTime_JudgedAtNextJudgedTime()
    {
        // 1.0의 판정이 끝난 뒤 1.0에 도착한 입력은 그 판정에 넣을 수 없다. 같은 시각을 두 번 판정하지 않고 다음 판정 시각에 판정한다.
        var lanes = new CoopLanes(1, 3);
        var timeline = new CoopInputTimeline(lanes);
        Advance(timeline, 1f);

        Assert.AreEqual(InputArrival.OnTime, timeline.Receive(Move(P1, 1), 1f, 1f, 0f, LIMIT));
        List<TimedCoopStep> steps = Advance(timeline, 1f);
        AssertLanes(lanes, 1, 3);
        Assert.AreEqual(0, steps.Count, "판정할 새 시각이 없다");

        steps = Advance(timeline, 1.02f);

        AssertLanes(lanes, 2, 3);
        Assert.AreEqual(1, steps.Count);
        Assert.AreEqual(1.02f, steps[0].Time);
    }

    [Test]
    public void InputArrivingAtAlreadyJudgedTime_JoinsEarliestNextBatch()
    {
        // Player1 분리가 1.0의 판정이 끝난 뒤 1.0에 도착한다. 다음 판정은 Player2 분리의 반영 예정 시각(약 1.005)이라 함께 판정되고,
        // 분리 시각이 같아 분리한 플레이어가 없다. 그 뒤 프레임 시각(1.016)까지 미루면 나중에 누른 Player2가 분리한 플레이어가 된다.
        CoopInputTimeline timeline = CreateMerged(out _);
        float player2DueTime = 0.945f + L;
        Receive(timeline, Split(P2), 0.945f, 0.95f);
        Advance(timeline, 1f);

        Assert.AreEqual(InputArrival.Late, Receive(timeline, Split(P1), 0.9f, 1f), "준비: 한도 미만으로 늦음");
        List<TimedCoopStep> steps = Advance(timeline, 1.016f);

        TimedCoopStep split = steps.Find(s => s.Result.Player1Split || s.Result.Player2Split);
        Assert.AreEqual(player2DueTime, split.Time);
        Assert.IsTrue(split.Result.Player1Split && split.Result.Player2Split, "같은 판정 시각이라 분리한 플레이어가 없다");
    }

    [TestCase(1f)]
    [TestCase(2.3f)]
    [TestCase(7.77f)]
    [TestCase(13.37f)]
    [TestCase(42.42f)]
    [TestCase(100.01f)]
    public void LateByDefaultLimit_Dropped(float pressedTime)
    {
        // 처음 값(0.06·0.1)은 이진수로 정확하지 않다. 반영 예정 시각 + 한도에 도착한 입력은 반올림과 관계없이 버린다.
        var lanes = new CoopLanes(1, 3);
        var timeline = new CoopInputTimeline(lanes);
        float dueTime = pressedTime + L;
        float arrivalTime = dueTime + LIMIT;

        Assert.AreEqual(InputArrival.Dropped, Receive(timeline, Move(P1, 1), pressedTime, arrivalTime));
    }

    [TestCase(-1)]
    [TestCase(2)]
    public void Receive_RejectsUnknownPlayer(int player)
    {
        // 판정 중에 예외가 나면 앞서 판정한 입력이 목록에 남아 다시 판정된다. 받을 때 거부한다.
        var lanes = new CoopLanes(1, 3);
        var timeline = new CoopInputTimeline(lanes);
        Receive(timeline, Move(P1, 1), 0f, 0f);

        Assert.Throws<System.ArgumentOutOfRangeException>(() => Receive(timeline, Move(player, 1), 0.01f, 0.01f));
        Advance(timeline, 1f);
        Advance(timeline, 2f);

        AssertLanes(lanes, 2, 3);
    }

    [Test]
    public void Receive_RejectsArrivalBeforeJudgedTime()
    {
        // 이미 판정한 시각보다 앞선 시각에 반영하면 시각 순서가 깨진다.
        var lanes = new CoopLanes(1, 3);
        var timeline = new CoopInputTimeline(lanes);
        Advance(timeline, 1f);

        Assert.Throws<System.ArgumentOutOfRangeException>(() => Receive(timeline, Move(P1, 1), 0.5f, 0.9f));
    }

    // ---- 온라인 호스트의 처음 값 (S-402, D-024) ----

    [TestCase(10.03f, InputArrival.OnTime)]
    [TestCase(10.06f, InputArrival.OnTime)]
    [TestCase(10.1f, InputArrival.Late)]
    [TestCase(10.2f, InputArrival.Dropped)]
    public void GuestInput_WithHostMarginAndLimit_ReportsArrival(float arrival, InputArrival expected)
    {
        // 호스트는 게스트 입력을 같은 판정 코드에 전송 여유·한도로 넣는다.
        var timeline = new CoopInputTimeline(new CoopLanes(1, 3));

        Assert.AreEqual(expected, timeline.Receive(new CoopInput(P2, -1, false), 10f, arrival, L, LIMIT));
    }

    [Test]
    public void HostAndGuestInputs_PressedTogether_AreJudgedTogetherAfterMargin()
    {
        // 호스트(P1 1→2)와 게스트(P2 3→2)가 같은 시각에 눌렀고 게스트 입력이 여유 안에 도착했다 → 함께 판정해 가운데에서 합체 확인.
        var lanes = new CoopLanes(1, 3);
        var timeline = new CoopInputTimeline(lanes);
        timeline.Receive(Move(P1, 1), 10f, 10f, L, LIMIT);
        timeline.Receive(Move(P2, -1), 10f, 10.03f, L, LIMIT);

        timeline.Advance(10.05f, COOLDOWN, W);
        Assert.AreEqual(1, lanes.Player1Lane, "반영 예정 시각 전에는 판정하지 않는다");

        var steps = timeline.Advance(10.07f, COOLDOWN, W);
        Assert.AreEqual(1, steps.Count, "같은 시각 한 번에 판정");
        Assert.AreEqual((float)(10f + L), steps[0].Time);
        AssertLanes(lanes, 2, 2);
    }
}
