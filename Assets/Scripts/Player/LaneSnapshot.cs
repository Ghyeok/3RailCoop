using System;

/// <summary>
/// 두 플레이어 레일과 합체 상태. 온라인 게스트는 호스트가 판정한 값을 받은 대로 보여 준다 (S-402).
/// 같은 레일(합체 확인 중·합체 중)이면 지금 분리할 때 각자 갈 레일도 담는다 (D-021 표시).
/// </summary>
public readonly struct LaneSnapshot : IEquatable<LaneSnapshot>
{
    public readonly int Player1Lane;
    public readonly int Player2Lane;
    public readonly bool Merged;
    public readonly bool SameLane;
    public readonly int Player1SplitLane;
    public readonly int Player2SplitLane;

    public LaneSnapshot(int player1Lane, int player2Lane, bool merged, bool sameLane, int player1SplitLane, int player2SplitLane)
    {
        Player1Lane = player1Lane;
        Player2Lane = player2Lane;
        Merged = merged;
        SameLane = sameLane;
        Player1SplitLane = sameLane ? player1SplitLane : 0;
        Player2SplitLane = sameLane ? player2SplitLane : 0;
    }

    public static LaneSnapshot From(CoopLanes lanes)
    {
        bool sameLane = lanes.TryGetSplitLanes(out int split1, out int split2);
        return new LaneSnapshot(lanes.Player1Lane, lanes.Player2Lane, lanes.IsMerged, sameLane, split1, split2);
    }

    /// <summary>시작 레일 상태 (합체·확인 없음).</summary>
    public static LaneSnapshot AtStart(int player1Lane, int player2Lane)
    {
        return new LaneSnapshot(player1Lane, player2Lane, false, false, 0, 0);
    }

    public bool Equals(LaneSnapshot other)
    {
        return Player1Lane == other.Player1Lane && Player2Lane == other.Player2Lane && Merged == other.Merged
            && SameLane == other.SameLane && Player1SplitLane == other.Player1SplitLane && Player2SplitLane == other.Player2SplitLane;
    }

    public override bool Equals(object obj)
    {
        return obj is LaneSnapshot other && Equals(other);
    }

    public override int GetHashCode()
    {
        return (((Player1Lane * 4 + Player2Lane) * 2 + (Merged ? 1 : 0)) * 2 + (SameLane ? 1 : 0)) * 16 + Player1SplitLane * 4 + Player2SplitLane;
    }
}
