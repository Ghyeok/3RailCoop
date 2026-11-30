using NUnit.Framework;

/// <summary>
/// 타임라인 판정과 합체 확인 시간 (S-201, D-018, D-019), 합체·분리 규칙 (S-203, Game_Design §4).
/// 레일 번호는 기획과 같은 1~3, 플레이어 번호는 0(Player1)·1(Player2)이다.
/// </summary>
public class CoopLanesTests
{
    private const int P1 = 0;
    private const int P2 = 1;
    private const float COOLDOWN = 0.2f;
    private const float W = 0.1f;

    private static CoopInput Move(int player, int direction) => new CoopInput(player, direction, false);
    private static CoopInput Split(int player) => new CoopInput(player, 0, true);

    /// <summary>time에 누른 입력을 한 번에 넣는다.</summary>
    private static CoopStepResult Step(CoopLanes lanes, float time, params CoopInput[] inputs)
    {
        return lanes.Step(time, inputs, COOLDOWN, W);
    }

    /// <summary>time에 상대가 있는 레일로 들어가고, 확인 시간이 지나 합체를 확정한다.</summary>
    private static void Merge(CoopLanes lanes, float time, params CoopInput[] inputs)
    {
        Step(lanes, time, inputs);
        Step(lanes, time + W);
        Assert.IsTrue(lanes.IsMerged, "확인 시간이 지나 합체");
    }

    private static void AssertLanes(CoopLanes lanes, int expected1, int expected2)
    {
        Assert.AreEqual(expected1, lanes.Player1Lane, "Player1 레일");
        Assert.AreEqual(expected2, lanes.Player2Lane, "Player2 레일");
    }

    [Test]
    public void Constructor_RejectsSameStartLane()
    {
        Assert.Throws<System.ArgumentException>(() => new CoopLanes(2, 2));
    }

    [TestCase(-1)]
    [TestCase(2)]
    public void Step_RejectsUnknownPlayer(int player)
    {
        var lanes = new CoopLanes(1, 3);

        Assert.Throws<System.ArgumentOutOfRangeException>(() => Step(lanes, 0f, Move(player, 1)));
    }

    // ---- 합체 확인 시간 ----

    [Test]
    public void EnteringOpponentLane_WaitsConfirmTimeBeforeMerge()
    {
        var lanes = new CoopLanes(1, 2);

        Step(lanes, 0f, Move(P2, -1));
        AssertLanes(lanes, 1, 1);
        Assert.IsFalse(lanes.IsMerged, "들어간 순간에는 합체하지 않는다");

        Step(lanes, W * 0.9f);
        Assert.IsFalse(lanes.IsMerged, "확인 시간 미만");
    }

    [Test]
    public void Merge_ConfirmedAtEntryTimePlusConfirmTime()
    {
        var lanes = new CoopLanes(1, 2);
        Step(lanes, 0.5f, Move(P2, -1));

        Step(lanes, 0.5f + W);

        Assert.IsTrue(lanes.IsMerged);
        AssertLanes(lanes, 1, 1);
    }

    [Test]
    public void ZeroConfirmTime_MergesAtEntry()
    {
        var lanes = new CoopLanes(1, 2);

        lanes.Step(0f, new[] { Move(P2, -1) }, COOLDOWN, 0f);

        Assert.IsTrue(lanes.IsMerged);
    }

    // ---- 자리 바꾸기 ----

    [Test]
    public void Swap_OpponentLeavesWithinConfirmTime_DoesNotMerge()
    {
        var lanes = new CoopLanes(1, 2);
        Step(lanes, 0f, Move(P1, 1));

        Step(lanes, W * 0.5f, Move(P2, -1));
        Step(lanes, 1f);

        Assert.IsFalse(lanes.IsMerged);
        AssertLanes(lanes, 2, 1);
    }

    [Test]
    public void Swap_SameTime_DoesNotMerge()
    {
        var lanes = new CoopLanes(1, 2);

        Step(lanes, 0f, Move(P1, 1), Move(P2, -1));
        Step(lanes, 1f);

        Assert.IsFalse(lanes.IsMerged);
        AssertLanes(lanes, 2, 1);
    }

    [TestCase(W, Description = "정확히 확인 시간에 떠나면 이미 합체했다")]
    [TestCase(W + 0.05f)]
    public void OpponentMoveAfterConfirmTime_IgnoredBecauseMerged(float leaveTime)
    {
        var lanes = new CoopLanes(1, 2);
        Step(lanes, 0f, Move(P1, 1));

        CoopStepResult step = Step(lanes, leaveTime, Move(P2, -1));

        Assert.IsTrue(lanes.IsMerged);
        AssertLanes(lanes, 2, 2);
        Assert.IsFalse(step.Player2Moved, "합체 중 이동은 무시한다");
    }

    [Test]
    public void SameTimeMovesToDifferentLanes_DoesNotMerge()
    {
        // 기획 §4 예: 1P 2→1, 2P 3→2가 같은 시각이면 최종 위치가 달라 합체하지 않는다.
        var lanes = new CoopLanes(2, 3);

        Step(lanes, 0f, Move(P1, -1), Move(P2, -1));
        Step(lanes, 1f);

        Assert.IsFalse(lanes.IsMerged);
        AssertLanes(lanes, 1, 2);
    }

    [Test]
    public void OpponentLeavesWithinConfirmTime_ToDifferentLanes_DoesNotMerge()
    {
        // 기획 §4 예: 2P가 3→2로 들어온 뒤 확인 시간 안에 1P가 2→1로 떠나면 합체하지 않는다.
        var lanes = new CoopLanes(2, 3);
        Step(lanes, 0f, Move(P2, -1));

        Step(lanes, W * 0.5f, Move(P1, -1));
        Step(lanes, 1f);

        Assert.IsFalse(lanes.IsMerged);
        AssertLanes(lanes, 1, 2);
    }

    // ---- 추격 ----

    [TestCase(0f, W * 0.5f, Description = "1P가 먼저 들어가고 2P가 확인 시간 안에 떠난다")]
    [TestCase(W * 0.5f, 0f, Description = "2P가 먼저 떠난 뒤 1P가 들어간다")]
    [TestCase(0f, 0f, Description = "같은 시각")]
    public void Chase_WithinConfirmTime_DoesNotMerge(float player1Time, float player2Time)
    {
        var lanes = new CoopLanes(1, 2);

        if (player1Time == player2Time)
        {
            Step(lanes, player1Time, Move(P1, 1), Move(P2, 1));
        }
        else if (player1Time < player2Time)
        {
            Step(lanes, player1Time, Move(P1, 1));
            Step(lanes, player2Time, Move(P2, 1));
        }
        else
        {
            Step(lanes, player2Time, Move(P2, 1));
            Step(lanes, player1Time, Move(P1, 1));
        }

        Step(lanes, 1f);

        Assert.IsFalse(lanes.IsMerged);
        AssertLanes(lanes, 2, 3);
    }

    // ---- 가운데로 모이기 ----

    [TestCase(P1, 0f, Description = "같은 시각")]
    [TestCase(P1, W * 0.5f, Description = "확인 시간 안의 시간 차")]
    [TestCase(P1, 1f, Description = "쿨타임보다 긴 시간 차")]
    [TestCase(P2, W * 0.5f, Description = "2P가 먼저 들어온다")]
    public void GatherToCenter_WithTimeGap_MergesAndSplitsToOwnEdges(int firstPlayer, float gap)
    {
        var lanes = new CoopLanes(1, 3);
        CoopInput first = firstPlayer == P1 ? Move(P1, 1) : Move(P2, -1);
        CoopInput second = firstPlayer == P1 ? Move(P2, -1) : Move(P1, 1);

        if (gap == 0f)
        {
            Merge(lanes, 0f, first, second);
        }
        else
        {
            Step(lanes, 0f, first);
            Merge(lanes, gap, second);
        }

        AssertLanes(lanes, 2, 2);
        Step(lanes, 5f, Split(P1));

        AssertLanes(lanes, 1, 3);
    }

    // ---- 분리 목적지와 분리 기록 (S-203 회귀) ----

    [Test]
    public void Split_Lane1Merge_EnteredPlayerReturnsToCenter()
    {
        var lanes = new CoopLanes(1, 2);
        Merge(lanes, 0f, Move(P2, -1));

        Step(lanes, 1f, Split(P1));

        Assert.IsFalse(lanes.IsMerged);
        AssertLanes(lanes, 1, 2);
    }

    [Test]
    public void Split_Lane3Merge_EnteredPlayerReturnsToCenter()
    {
        var lanes = new CoopLanes(2, 3);
        Merge(lanes, 0f, Move(P1, 1));

        Step(lanes, 1f, Split(P2));

        AssertLanes(lanes, 2, 3);
    }

    [TestCase(1, 2, P1, 1, 1, 3, Description = "Player1이 1번에서 중앙으로 진입")]
    [TestCase(2, 3, P2, -1, 1, 3, Description = "Player2가 3번에서 중앙으로 진입")]
    [TestCase(3, 2, P1, -1, 3, 1, Description = "Player1이 3번에서 중앙으로 진입")]
    public void Split_CenterMerge_EnteredReturnsAndOtherGoesOpposite(
        int start1, int start2, int mover, int direction, int expected1, int expected2)
    {
        var lanes = new CoopLanes(start1, start2);
        Merge(lanes, 0f, Move(mover, direction));

        Step(lanes, 1f, Split(P1));

        AssertLanes(lanes, expected1, expected2);
    }

    [Test]
    public void Merged_IgnoresMoveInput()
    {
        var lanes = new CoopLanes(1, 2);
        Merge(lanes, 0f, Move(P2, -1));

        Step(lanes, 1f, Move(P1, 1), Move(P2, 1));

        Assert.IsTrue(lanes.IsMerged);
        AssertLanes(lanes, 1, 1);
    }

    [Test]
    public void Split_ClearsRecord_NextMergeUsesNewRecord()
    {
        // 기획 §4 예: 1P가 2→1로 합체·분리 후, 2P가 1→2로 들어와 합체하면 2P는 1번, 1P는 3번으로 간다.
        var lanes = new CoopLanes(2, 1);
        Merge(lanes, 0f, Move(P1, -1));
        Step(lanes, 1f, Split(P1));
        AssertLanes(lanes, 2, 1);

        Merge(lanes, 2f, Move(P2, 1));
        Step(lanes, 3f, Split(P1));

        AssertLanes(lanes, 3, 1);
    }

    [Test]
    public void ResetToStart_RestoresStartLanesMergeRecordAndCooldown()
    {
        // 2번 레일에서 합체한 상태(Player1이 1번에서 진입)를 만든다.
        var lanes = new CoopLanes(1, 3);
        Step(lanes, 0f, Move(P2, -1));
        Merge(lanes, 1f, Move(P1, 1));

        lanes.ResetToStart();

        Assert.IsFalse(lanes.IsMerged);
        AssertLanes(lanes, 1, 3);

        // 쿨타임이 풀려 바로 이동할 수 있고, 새 합체는 이전 분리 기록을 쓰지 않는다.
        Step(lanes, 1.1f, Move(P2, -1));
        Merge(lanes, 1.2f, Move(P1, 1));
        Step(lanes, 2f, Split(P1));
        AssertLanes(lanes, 1, 3);
    }

    [Test]
    public void ResetToStart_CancelsMergeConfirmation()
    {
        var lanes = new CoopLanes(1, 2);
        Step(lanes, 0f, Move(P2, -1));

        lanes.ResetToStart();
        Step(lanes, 1f);

        Assert.IsFalse(lanes.IsMerged, "재시도 전의 확인으로 합체하지 않는다");
        AssertLanes(lanes, 1, 2);
    }

    // ---- 확인 중 분리 ----

    [Test]
    public void SplitDuringConfirmation_IsIgnored_AndNotAppliedLater()
    {
        var lanes = new CoopLanes(1, 2);
        Step(lanes, 0f, Move(P2, -1));

        CoopStepResult step = Step(lanes, W * 0.5f, Split(P1), Split(P2));
        Assert.IsFalse(step.Player1Split || step.Player2Split);

        Step(lanes, W);
        Step(lanes, 1f);

        Assert.IsTrue(lanes.IsMerged, "확인 중 분리 입력은 확정 뒤에도 실행하지 않는다");
        AssertLanes(lanes, 1, 1);
    }

    [Test]
    public void SplitAtConfirmTime_SplitsAfterMerge()
    {
        // 확정 시각과 같은 시각의 입력은 합체를 확정한 뒤 반영한다.
        var lanes = new CoopLanes(1, 2);
        Step(lanes, 0f, Move(P2, -1));

        CoopStepResult step = Step(lanes, W, Split(P1));

        Assert.IsTrue(step.Player1Split);
        Assert.IsFalse(lanes.IsMerged);
        AssertLanes(lanes, 1, 2);
    }

    [Test]
    public void EnteredPlayer_MoveDuringConfirmation_IsIgnored()
    {
        // 들어간 플레이어는 확인 시간 동안 기다린다. 쿨타임이 확인 시간보다 짧아도 그 레일을 떠나지 않는다 (D-020).
        var lanes = new CoopLanes(1, 2);
        lanes.Step(0f, new[] { Move(P1, 1) }, 0f, W);

        CoopStepResult step = lanes.Step(W * 0.5f, new[] { Move(P1, -1) }, 0f, W);
        lanes.Step(W, new CoopInput[0], 0f, W);

        Assert.IsFalse(step.Player1Moved);
        Assert.IsTrue(lanes.IsMerged);
        AssertLanes(lanes, 2, 2);
    }

    [Test]
    public void OpponentMoveTowardWall_DoesNotLeave_MergesAfterConfirmTime()
    {
        var lanes = new CoopLanes(2, 1);
        Step(lanes, 0f, Move(P1, -1));

        Step(lanes, W * 0.5f, Move(P2, -1));
        Step(lanes, W);

        Assert.IsTrue(lanes.IsMerged);
        AssertLanes(lanes, 1, 1);
    }

    // ---- 같은 시각 입력의 순서 ----

    [TestCase(1, 2, 1, -1, Description = "자리 바꾸기")]
    [TestCase(1, 3, 1, -1, Description = "양쪽에서 중앙으로")]
    [TestCase(2, 3, -1, -1, Description = "1P 2→1, 2P 3→2")]
    [TestCase(1, 2, 1, 1, Description = "추격")]
    public void SameTimeMoves_InputOrderDoesNotChangeResult(int start1, int start2, int move1, int move2)
    {
        var forward = new CoopLanes(start1, start2);
        var reversed = new CoopLanes(start1, start2);

        CoopStepResult forwardStep = Step(forward, 0f, Move(P1, move1), Move(P2, move2));
        CoopStepResult reversedStep = Step(reversed, 0f, Move(P2, move2), Move(P1, move1));
        Step(forward, 1f);
        Step(reversed, 1f);

        AssertLanes(reversed, forward.Player1Lane, forward.Player2Lane);
        Assert.AreEqual(forward.IsMerged, reversed.IsMerged);
        Assert.AreEqual(forwardStep, reversedStep);
    }

    [Test]
    public void SameTimeSplitAndMove_InputOrderDoesNotChangeResult()
    {
        var forward = new CoopLanes(1, 2);
        var reversed = new CoopLanes(1, 2);
        Merge(forward, 0f, Move(P2, -1));
        Merge(reversed, 0f, Move(P2, -1));

        CoopStepResult forwardStep = Step(forward, 1f, Split(P1), Move(P2, 1), Split(P2));
        CoopStepResult reversedStep = Step(reversed, 1f, Split(P2), Move(P2, 1), Split(P1));

        AssertLanes(reversed, forward.Player1Lane, forward.Player2Lane);
        Assert.AreEqual(forward.IsMerged, reversed.IsMerged);
        Assert.AreEqual(forwardStep, reversedStep);
    }

    // ---- 쿨타임 ----

    [Test]
    public void Cooldown_CheckedAtInputTime()
    {
        var lanes = new CoopLanes(1, 3);
        Step(lanes, 0f, Move(P1, 1));

        Step(lanes, COOLDOWN * 0.9f, Move(P1, -1));
        AssertLanes(lanes, 2, 3);

        Step(lanes, COOLDOWN, Move(P1, -1));
        AssertLanes(lanes, 1, 3);
    }

    [Test]
    public void InputDuringCooldown_IsNotAppliedLater()
    {
        var lanes = new CoopLanes(1, 3);
        Step(lanes, 0f, Move(P1, 1));
        Step(lanes, COOLDOWN * 0.5f, Move(P1, -1));

        Step(lanes, 1f);

        AssertLanes(lanes, 2, 3);
    }

    [Test]
    public void EdgeLaneOutwardInput_DoesNotStartCooldown()
    {
        var lanes = new CoopLanes(1, 3);
        Step(lanes, 0f, Move(P1, -1));

        Step(lanes, 0.01f, Move(P1, 1));

        AssertLanes(lanes, 2, 3);
    }

    [Test]
    public void Split_AppliesCooldownToBothPlayers()
    {
        var lanes = new CoopLanes(1, 2);
        Merge(lanes, 0f, Move(P2, -1));
        Step(lanes, 1f, Split(P1));
        AssertLanes(lanes, 1, 2);

        // 그대로 남은 Player1도, 돌아간 Player2도 쿨타임 중이다.
        Step(lanes, 1f + COOLDOWN / 2f, Move(P1, 1), Move(P2, 1));
        AssertLanes(lanes, 1, 2);

        Step(lanes, 1f + COOLDOWN, Move(P2, 1));
        AssertLanes(lanes, 1, 3);
    }

    // ---- 분리한 플레이어 (D-019) ----

    [Test]
    public void SameTimeSplit_HappensOnce_ReportsBothPlayers()
    {
        // 두 시각이 같으면 분리한 플레이어가 없다. 결과에 두 플레이어가 모두 담긴다 (로컬 공용 키).
        var lanes = new CoopLanes(1, 2);
        Merge(lanes, 0f, Move(P2, -1));

        CoopStepResult step = Step(lanes, 1f, Split(P1), Split(P2));

        Assert.IsFalse(lanes.IsMerged);
        AssertLanes(lanes, 1, 2);
        Assert.IsTrue(step.Player1Split && step.Player2Split);
    }

    [Test]
    public void LaterSplit_IsIgnored_FirstPresserIsSplitter()
    {
        var lanes = new CoopLanes(1, 2);
        Merge(lanes, 0f, Move(P2, -1));

        CoopStepResult first = Step(lanes, 1f, Split(P2));
        CoopStepResult later = Step(lanes, 1.01f, Split(P1));

        Assert.IsTrue(first.Player2Split && !first.Player1Split, "먼저 누른 Player2만 분리한 플레이어다");
        Assert.IsFalse(later.Player1Split || later.Player2Split, "이미 분리된 뒤의 분리는 무시한다");
        AssertLanes(lanes, 1, 2);
    }

    [Test]
    public void SplitInput_IgnoredWhenNotMerged()
    {
        var lanes = new CoopLanes(1, 3);

        CoopStepResult step = Step(lanes, 0f, Split(P1), Split(P2));

        Assert.IsFalse(lanes.IsMerged);
        AssertLanes(lanes, 1, 3);
        Assert.IsFalse(step.Player1Split || step.Player2Split, "분리가 일어나지 않았으면 분리로 보고하지 않는다");
    }

    // ---- 분리 방향 표시 (S-603, D-021) ----

    [TestCase(1, 2, 0, -1, 1, 2, Description = "1번 레일 합체: 들어온 Player2만 2번으로")]
    [TestCase(2, 3, 1, 0, 2, 3, Description = "3번 레일 합체: 들어온 Player1만 2번으로")]
    [TestCase(1, 2, 1, 0, 1, 3, Description = "2번 합체: Player1이 1번에서 진입")]
    [TestCase(2, 3, 0, -1, 1, 3, Description = "2번 합체: Player2가 3번에서 진입")]
    [TestCase(3, 2, -1, 0, 3, 1, Description = "2번 합체: Player1이 3번에서 진입")]
    [TestCase(1, 3, 1, -1, 1, 3, Description = "2번 합체: 양쪽에서 같은 시각에 진입")]
    public void SplitLanes_DuringConfirmationAndMerge_MatchActualSplit(
        int start1, int start2, int move1, int move2, int expected1, int expected2)
    {
        var lanes = new CoopLanes(start1, start2);
        Step(lanes, 0f, Move(P1, move1), Move(P2, move2));

        Assert.IsTrue(lanes.TryGetSplitLanes(out int confirming1, out int confirming2), "확인 중에도 분리 방향을 준다");
        Assert.AreEqual((expected1, expected2), (confirming1, confirming2), "확인 중");

        Step(lanes, W);
        Assert.IsTrue(lanes.TryGetSplitLanes(out int merged1, out int merged2));
        Assert.AreEqual((expected1, expected2), (merged1, merged2), "합체 중");

        Step(lanes, 1f, Split(P1));
        AssertLanes(lanes, expected1, expected2);
    }

    [Test]
    public void SplitLanes_DifferentLanes_ReturnsFalse()
    {
        var lanes = new CoopLanes(1, 2);
        Assert.IsFalse(lanes.TryGetSplitLanes(out _, out _));

        Merge(lanes, 0f, Move(P2, -1));
        Step(lanes, 1f, Split(P1));

        Assert.IsFalse(lanes.TryGetSplitLanes(out _, out _), "분리한 뒤");
    }

    // ---- 판정 결과 보고 (암살 판정, D-015) ----

    [Test]
    public void StepResult_ReportsOnlyMovesThatChangedLane()
    {
        // 암살 판정은 실제로 레일이 바뀐 이동만 상대의 회피로 본다 (D-015).
        var lanes = new CoopLanes(1, 3);

        CoopStepResult moved = Step(lanes, 0f, Move(P1, -1), Move(P2, -1));
        Assert.IsFalse(moved.Player1Moved, "끝 레일에서 바깥 이동은 레일이 바뀌지 않는다");
        Assert.IsTrue(moved.Player2Moved);

        CoopStepResult cooling = Step(lanes, COOLDOWN / 2f, Move(P2, -1));
        Assert.IsFalse(cooling.Player2Moved, "쿨타임으로 무시된 입력은 이동이 아니다");
    }

    [Test]
    public void StepResult_MoveIntoOpponentLane_ReportsMove()
    {
        var lanes = new CoopLanes(1, 2);

        CoopStepResult step = Step(lanes, 0f, Move(P2, -1));

        Assert.IsTrue(step.Player2Moved);
        Assert.IsFalse(step.Player1Moved);
    }

    [TestCase(true, false)]
    [TestCase(false, true)]
    [TestCase(true, true)]
    public void StepResult_Split_ReportsWhoSplitAndNoMoves(bool split1, bool split2)
    {
        var lanes = new CoopLanes(1, 2);
        Merge(lanes, 0f, Move(P2, -1));

        var inputs = new System.Collections.Generic.List<CoopInput> { Move(P1, 1), Move(P2, 1) };
        if (split1) inputs.Add(Split(P1));
        if (split2) inputs.Add(Split(P2));
        CoopStepResult step = lanes.Step(1f, inputs, COOLDOWN, W);

        Assert.IsFalse(lanes.IsMerged);
        Assert.AreEqual(split1, step.Player1Split);
        Assert.AreEqual(split2, step.Player2Split);
        Assert.IsFalse(step.Player1Moved || step.Player2Moved, "분리한 시각의 이동 입력은 버린다");
    }

    [Test]
    public void StepResult_MergedWithoutSplit_ReportsNothing()
    {
        var lanes = new CoopLanes(1, 2);
        Merge(lanes, 0f, Move(P2, -1));

        CoopStepResult step = Step(lanes, 1f, Move(P1, 1), Move(P2, 1));

        Assert.IsTrue(lanes.IsMerged);
        Assert.IsFalse(step.Player1Moved || step.Player2Moved || step.Player1Split || step.Player2Split);
    }
}
