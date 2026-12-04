using NUnit.Framework;

/// <summary>레일 번호(1~3)와 월드 X 좌표 변환 (S-101, S-301).</summary>
public class RailLayoutTests
{
    [TestCase(1, -4f)]
    [TestCase(2, 0f)]
    [TestCase(3, 4f)]
    public void LaneX_MapsLaneToRailCenter(int lane, float expectedX)
    {
        Assert.AreEqual(expectedX, RailLayout.LaneX(lane, 0f, 4f));
    }

    [Test]
    public void LaneX_UsesCenterAndSpacing()
    {
        Assert.AreEqual(7f, RailLayout.LaneX(RailLayout.LEFT, 10f, 3f));
        Assert.AreEqual(13f, RailLayout.LaneX(RailLayout.RIGHT, 10f, 3f));
    }

    [TestCase(1)]
    [TestCase(2)]
    [TestCase(3)]
    public void LaneFromX_InvertsLaneX(int lane)
    {
        Assert.AreEqual(lane, RailLayout.LaneFromX(RailLayout.LaneX(lane, 1.5f, 4f), 1.5f, 4f));
    }

    [TestCase(-1.9f, 2, Description = "가까운 레일로 반올림")]
    [TestCase(-2.1f, 1)]
    [TestCase(-100f, 1, Description = "레일 밖은 가장 가까운 끝 레일")]
    [TestCase(100f, 3)]
    public void LaneFromX_RoundsToNearestLaneAndClamps(float x, int expectedLane)
    {
        Assert.AreEqual(expectedLane, RailLayout.LaneFromX(x, 0f, 4f));
    }
}
