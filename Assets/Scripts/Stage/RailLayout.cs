using System;

/// <summary>
/// 레일 번호(1~3)와 레일 번호 → 월드 X 변환식의 유일한 정의다. 플레이어 위치와 장애물 위치가 같은 식을 쓴다.
/// 식에 넣는 중앙 X·간격은 <see cref="CoopController"/>와 <see cref="ObstacleSpawner"/>에 따로 설정하므로,
/// 두 값이 같은지는 <c>InGameSceneSetupTests</c>가 InGameScene에서 확인한다.
/// </summary>
public static class RailLayout
{
    public const int LEFT = 1;
    public const int CENTER = 2;
    public const int RIGHT = 3;

    /// <summary>레일 번호(1~3)를 월드 X 좌표로 변환한다. 중앙 레일이 centerLaneX다.</summary>
    public static float LaneX(int lane, float centerLaneX, float laneSpacing)
    {
        return centerLaneX + (lane - CENTER) * laneSpacing;
    }

    /// <summary><see cref="LaneX"/>를 거꾸로 적용해 가장 가까운 레일을 찾는다. 레일 밖 위치는 가장 가까운 끝 레일로 본다.</summary>
    public static int LaneFromX(float x, float centerLaneX, float laneSpacing)
    {
        float leftLaneX = LaneX(LEFT, centerLaneX, laneSpacing);
        int lane = (int)Math.Round((x - leftLaneX) / laneSpacing) + LEFT;
        return lane < LEFT ? LEFT : lane > RIGHT ? RIGHT : lane;
    }
}
