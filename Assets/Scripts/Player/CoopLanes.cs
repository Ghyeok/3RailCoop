using System.Collections.Generic;

/// <summary>
/// 두 플레이어의 레일 이동·합체·분리를 누른 시각 순서대로 판정한다 (D-018, Game_Design §4). 레일 번호는 1~3이다.
/// 입력 수집(키보드·네트워크)과 분리되어 있어 로컬과 호스트가 같은 판정 코드를 쓴다.
/// 상대가 있는 레일에 들어가면 합체 확인 시간 동안 기다리고, 그 사이 상대가 떠나지 않으면 합체한다.
/// </summary>
public class CoopLanes
{
    public const int LEFT_LANE = RailLayout.LEFT;
    public const int CENTER_LANE = RailLayout.CENTER;
    public const int RIGHT_LANE = RailLayout.RIGHT;

    private readonly int player1StartLane;
    private readonly int player2StartLane;
    private LaneMovement player1;
    private LaneMovement player2;

    // 이번 합체를 위해 다른 레일에서 들어온 플레이어의 출발 레일. 원래 그 레일에 있던 플레이어는 null.
    private int? player1EntryLane;
    private int? player2EntryLane;

    // 합체를 확정할 시각(상대가 있는 레일에 들어간 시각 + 합체 확인 시간). 확인 중이 아니면 null.
    // 들어간 순간 계산해 저장한다. float 필드에 저장해야 같은 시각과 비교할 때 중간 계산 정밀도에 따라 경계가 흔들리지 않는다.
    private float? mergeConfirmTime;

    /// <summary>합체가 확정되었는지. 합체 확인 중에는 같은 레일에 있어도 false다.</summary>
    public bool IsMerged { get; private set; }
    public int Player1Lane => player1.CurrentLane;
    public int Player2Lane => player2.CurrentLane;

    public CoopLanes(int player1StartLane, int player2StartLane)
    {
        this.player1StartLane = player1StartLane;
        this.player2StartLane = player2StartLane;
        ResetToStart();

        // 출발 레일 기록 없이 합체한 상태는 분리 목적지를 정할 수 없다.
        if (player1.CurrentLane == player2.CurrentLane)
            throw new System.ArgumentException("두 플레이어는 서로 다른 레일에서 시작해야 합니다.");
    }

    /// <summary>
    /// 시작 레일, 합체 해제, 합체 확인 취소, 분리 기록 삭제, 쿨타임 해제 상태로 되돌린다 (재시도).
    /// </summary>
    public void ResetToStart()
    {
        player1 = new LaneMovement(player1StartLane, LEFT_LANE, RIGHT_LANE);
        player2 = new LaneMovement(player2StartLane, LEFT_LANE, RIGHT_LANE);
        player1EntryLane = null;
        player2EntryLane = null;
        mergeConfirmTime = null;
        IsMerged = false;
    }

    /// <summary>
    /// time에 누른 입력을 모두 반영한 뒤 판정한다. 시각 순서대로 호출하고, 같은 시각의 입력은 한 번에 넣는다.
    /// 먼저 time까지 확인 시간이 지난 합체를 확정하므로, 확정 시각과 같은 시각의 입력은 합체 뒤에 반영한다.
    /// 입력이 없어도 호출해야 확인 시간이 지난 합체를 확정한다. mergeConfirmSeconds는 상대가 있는 레일에 들어간 순간의 값을 쓴다.
    /// 합체 중에는 이동을 무시하고, 분리 입력이 하나라도 있으면 한 번만 분리한다. 합체가 확정되기 전의 분리 입력은 버린다.
    /// 반환값은 이번 시각에 실제로 일어난 이동과 분리다 (암살 판정, D-015·D-019).
    /// </summary>
    public CoopStepResult Step(float time, IReadOnlyList<CoopInput> inputs, float cooldownSeconds, float mergeConfirmSeconds)
    {
        ConfirmMergeIfDue(time);

        int move1 = 0;
        int move2 = 0;
        bool split1 = false;
        bool split2 = false;
        foreach (CoopInput input in inputs)
        {
            if (input.Player == 0)
            {
                move1 += System.Math.Sign(input.Move);
                split1 |= input.Split;
            }
            else if (input.Player == 1)
            {
                move2 += System.Math.Sign(input.Move);
                split2 |= input.Split;
            }
            else
            {
                // 입력을 조용히 버리지 않는다. 네트워크 등에서 플레이어 번호를 잘못 매기면 바로 드러나게 한다.
                throw new System.ArgumentOutOfRangeException(nameof(inputs), input.Player, "플레이어 번호는 0(Player1)·1(Player2)이어야 합니다.");
            }
        }

        CoopStepResult result = Apply(time, move1, move2, split1, split2, cooldownSeconds, mergeConfirmSeconds);

        // 확인 시간이 0이면 들어간 시각에 바로 합체한다.
        ConfirmMergeIfDue(time);
        return result;
    }

    /// <summary>
    /// 두 플레이어가 같은 레일에 있으면(합체 확인 중·합체 중) 지금 분리할 때 각자 갈 레일을 주고 true를 반환한다 (D-021 표시).
    /// 실제 분리와 같은 규칙으로 계산한다. 다른 레일에 있으면 현재 레일을 주고 false를 반환한다.
    /// </summary>
    public bool TryGetSplitLanes(out int player1Lane, out int player2Lane)
    {
        if (player1.CurrentLane != player2.CurrentLane)
        {
            player1Lane = player1.CurrentLane;
            player2Lane = player2.CurrentLane;
            return false;
        }

        GetSplitDestinations(out player1Lane, out player2Lane);
        return true;
    }

    private void ConfirmMergeIfDue(float time)
    {
        if (mergeConfirmTime is float confirmTime && time >= confirmTime)
        {
            mergeConfirmTime = null;
            IsMerged = true;
        }
    }

    private CoopStepResult Apply(float time, int move1, int move2, bool split1, bool split2, float cooldownSeconds, float mergeConfirmSeconds)
    {
        // 분리한 시각의 이동 입력은 버린다.
        if (IsMerged)
        {
            if (!split1 && !split2) return default;

            Split(time, cooldownSeconds);
            return new CoopStepResult(false, false, split1, split2);
        }

        // 들어간 플레이어는 확인 시간 동안 기다리므로 그 이동을 버린다. 원래 있던 상대만 떠날 수 있다 (D-020).
        if (mergeConfirmTime.HasValue)
        {
            if (player1EntryLane.HasValue) move1 = 0;
            if (player2EntryLane.HasValue) move2 = 0;
        }

        int from1 = player1.CurrentLane;
        int from2 = player2.CurrentLane;
        bool moved1 = player1.TryMove(move1, time, cooldownSeconds);
        bool moved2 = player2.TryMove(move2, time, cooldownSeconds);
        var result = new CoopStepResult(moved1, moved2, false, false);

        if (player1.CurrentLane != player2.CurrentLane)
        {
            // 확인 중 상대가 떠나면 합체하지 않는다 (자리 바꾸기·추격).
            mergeConfirmTime = null;
            player1EntryLane = null;
            player2EntryLane = null;
            return result;
        }

        // 확인 중 아무도 레일을 바꾸지 않았으면 그대로 기다린다.
        if (!moved1 && !moved2) return result;

        // 상대가 있는 레일에 들어갔다. 같은 시각에 양쪽에서 들어왔으면 두 출발 레일을 모두 기록한다.
        mergeConfirmTime = time + mergeConfirmSeconds;
        player1EntryLane = moved1 ? from1 : (int?)null;
        player2EntryLane = moved2 ? from2 : (int?)null;
        return result;
    }

    private void Split(float time, float cooldownSeconds)
    {
        GetSplitDestinations(out int destination1, out int destination2);
        player1.MoveTo(destination1, time, cooldownSeconds);
        player2.MoveTo(destination2, time, cooldownSeconds);

        // 이전 합체의 기록이 다음 분리에 영향을 주지 않도록 삭제한다.
        player1EntryLane = null;
        player2EntryLane = null;
        IsMerged = false;
    }

    /// <summary>같은 레일에 있는 두 플레이어가 분리할 때 갈 레일. 분리와 분리 방향 표시가 함께 쓴다.</summary>
    private void GetSplitDestinations(out int destination1, out int destination2)
    {
        int mergedLane = player1.CurrentLane;

        if (mergedLane == CENTER_LANE)
        {
            // 들어온 플레이어는 출발 레일로, 원래 중앙에 있던 플레이어는 반대쪽 끝 레일로 간다.
            destination1 = player1EntryLane ?? Opposite(player2EntryLane.Value);
            destination2 = player2EntryLane ?? Opposite(player1EntryLane.Value);
        }
        else
        {
            // 끝 레일 합체: 들어온 플레이어만 출발 레일(중앙)로 돌아가고 원래 있던 플레이어는 남는다.
            destination1 = player1EntryLane ?? mergedLane;
            destination2 = player2EntryLane ?? mergedLane;
        }
    }

    private static int Opposite(int edgeLane)
    {
        return LEFT_LANE + RIGHT_LANE - edgeLane;
    }
}

/// <summary>
/// 한 플레이어가 한 시각에 누른 이동·분리 입력 (D-018). 누른 시각은 <see cref="CoopLanes.Step"/>에 함께 넘긴다.
/// 같은 시각에 같은 플레이어의 입력이 여럿이면 이동 방향을 더하고(반대 방향은 상쇄), 분리는 하나라도 있으면 분리로 본다.
/// </summary>
public readonly struct CoopInput
{
    /// <summary>0(Player1)·1(Player2).</summary>
    public readonly int Player;

    /// <summary>부호가 방향이다. 음수는 왼쪽, 양수는 오른쪽, 0은 이동 없음.</summary>
    public readonly int Move;

    public readonly bool Split;

    public CoopInput(int player, int move, bool split)
    {
        Player = player;
        Move = move;
        Split = split;
    }
}

/// <summary>
/// <see cref="CoopLanes.Step"/> 한 번에서 실제로 일어난 일. 이동은 자기 입력으로 레일이 바뀐 경우만,
/// 분리는 합체 중 분리가 일어났을 때 그 시각에 분리 입력을 넣은 플레이어만 true다.
/// 두 플레이어가 모두 true면 분리 시각이 같아 분리한 플레이어가 없다 (D-019).
/// </summary>
public readonly struct CoopStepResult
{
    public readonly bool Player1Moved;
    public readonly bool Player2Moved;
    public readonly bool Player1Split;
    public readonly bool Player2Split;

    public CoopStepResult(bool player1Moved, bool player2Moved, bool player1Split, bool player2Split)
    {
        Player1Moved = player1Moved;
        Player2Moved = player2Moved;
        Player1Split = player1Split;
        Player2Split = player2Split;
    }

    /// <summary>player는 0(Player1)·1(Player2)이다.</summary>
    public bool HasMoved(int player)
    {
        return player == 0 ? Player1Moved : Player2Moved;
    }
}
