using NUnit.Framework;
using Unity.Collections;
using Unity.Netcode;

/// <summary>인게임 동기화 메시지를 쓰고 읽으면 같은 값이 나온다 (S-402).</summary>
public class InGameMessageCodecTests
{
    private static InGameMessage RoundTrip(InGameMessage message)
    {
        var writer = new FastBufferWriter(InGameMessageCodec.MAX_SIZE, Allocator.Temp);
        try
        {
            InGameMessageCodec.Write(ref writer, message);
            var reader = new FastBufferReader(writer, Allocator.Temp);
            try
            {
                Assert.IsTrue(InGameMessageCodec.TryRead(ref reader, out InGameMessage read));
                return read;
            }
            finally
            {
                reader.Dispose();
            }
        }
        finally
        {
            writer.Dispose();
        }
    }

    private static bool TryReadBytes(byte[] bytes, out InGameMessage message)
    {
        var writer = new FastBufferWriter(bytes.Length + 1, Allocator.Temp);
        try
        {
            foreach (byte b in bytes) writer.WriteByteSafe(b);
            var reader = new FastBufferReader(writer, Allocator.Temp);
            try
            {
                return InGameMessageCodec.TryRead(ref reader, out message);
            }
            finally
            {
                reader.Dispose();
            }
        }
        finally
        {
            writer.Dispose();
        }
    }

    [Test]
    public void PingAndPong_KeepTimes()
    {
        InGameMessage ping = RoundTrip(InGameMessage.Ping(12.345678901));
        Assert.AreEqual(InGameMessageType.Ping, ping.Type);
        Assert.AreEqual(12.345678901, ping.Time);

        InGameMessage pong = RoundTrip(InGameMessage.Pong(12.345678901, 987.654321));
        Assert.AreEqual(InGameMessageType.Pong, pong.Type);
        Assert.AreEqual(12.345678901, pong.Time);
        Assert.AreEqual(987.654321, pong.HostTime);
    }

    [Test]
    public void ClockReady_HasNoFields()
    {
        Assert.AreEqual(InGameMessageType.ClockReady, RoundTrip(InGameMessage.ClockReady()).Type);
    }

    [TestCase(-1, false)]
    [TestCase(1, false)]
    [TestCase(0, true)]
    public void Input_KeepsAttemptTimeMoveSplit(int move, bool split)
    {
        InGameMessage input = RoundTrip(InGameMessage.Input(3, 45.125, move, split));

        Assert.AreEqual(InGameMessageType.Input, input.Type);
        Assert.AreEqual(3, input.Attempt);
        Assert.AreEqual(45.125, input.Time);
        Assert.AreEqual(move, input.Move);
        Assert.AreEqual(split, input.Split);
    }

    [TestCase(ObstacleSpawner.PatternOrder.Fixed)]
    [TestCase(ObstacleSpawner.PatternOrder.Random)]
    public void StartAttempt_KeepsStartSeedOrder(ObstacleSpawner.PatternOrder order)
    {
        InGameMessage start = RoundTrip(InGameMessage.StartAttempt(2, 100.5, -123456789, order));

        Assert.AreEqual(InGameMessageType.StartAttempt, start.Type);
        Assert.AreEqual(2, start.Attempt);
        Assert.AreEqual(100.5, start.Time);
        Assert.AreEqual(-123456789, start.Seed);
        Assert.AreEqual(order, start.PatternOrder);
    }

    [Test]
    public void Lanes_KeepSnapshot()
    {
        var snapshot = new LaneSnapshot(2, 2, true, true, 1, 3);
        InGameMessage lanes = RoundTrip(InGameMessage.LaneState(4, 7.06, snapshot));

        Assert.AreEqual(InGameMessageType.Lanes, lanes.Type);
        Assert.AreEqual(4, lanes.Attempt);
        Assert.AreEqual(7.06, lanes.Time);
        Assert.AreEqual(snapshot, lanes.Lanes);
    }

    [TestCase(StageSyncKind.GameOver)]
    [TestCase(StageSyncKind.Clearing)]
    [TestCase(StageSyncKind.Cleared)]
    public void Stage_KeepsKindAndTime(StageSyncKind kind)
    {
        InGameMessage stage = RoundTrip(InGameMessage.StageState(1, kind, 33.25));

        Assert.AreEqual(InGameMessageType.Stage, stage.Type);
        Assert.AreEqual(1, stage.Attempt);
        Assert.AreEqual(kind, stage.Stage);
        Assert.AreEqual(33.25, stage.Time);
    }

    [TestCase(0, 3, 0, 0, 0, TestName = "LaneZero")]
    [TestCase(1, 4, 0, 0, 0, TestName = "LaneFour")]
    [TestCase(2, 2, 1, 0, 0, TestName = "SameLaneWithoutFlag")]
    [TestCase(1, 3, 2, 1, 3, TestName = "DifferentLanesWithSameLaneFlag")]
    [TestCase(1, 3, 0, 1, 3, TestName = "SplitLanesWhileApart")]
    [TestCase(2, 2, 3, 0, 3, TestName = "MissingSplitLane")]
    public void Lanes_OutOfRangeOrInconsistent_IsRejected(int lane1, int lane2, int flags, int split1, int split2)
    {
        var bytes = new byte[1 + 4 + 8 + 5];
        bytes[0] = (byte)InGameMessageType.Lanes;
        bytes[13] = (byte)lane1;
        bytes[14] = (byte)lane2;
        bytes[15] = (byte)flags;
        bytes[16] = (byte)split1;
        bytes[17] = (byte)split2;

        Assert.IsFalse(TryReadBytes(bytes, out _));
    }

    [Test]
    public void UnknownType_IsRejected()
    {
        Assert.IsFalse(TryReadBytes(new byte[] { 99 }, out _));
    }

    [Test]
    public void TruncatedMessage_IsRejected()
    {
        // Pong은 종류 뒤에 double 두 개가 와야 한다.
        Assert.IsFalse(TryReadBytes(new byte[] { (byte)InGameMessageType.Pong, 1, 2, 3 }, out _));
    }

    [Test]
    public void UnknownStageKind_IsRejected()
    {
        var bytes = new byte[1 + 4 + 1 + 8];
        bytes[0] = (byte)InGameMessageType.Stage;
        bytes[5] = 9;
        Assert.IsFalse(TryReadBytes(bytes, out _));
    }
}
