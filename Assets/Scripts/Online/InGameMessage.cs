using System;
using Unity.Netcode;

/// <summary>인게임 동기화 메시지 종류 (S-402). 게스트→호스트: Ping·ClockReady·Input, 호스트→게스트: Pong·StartAttempt·Lanes·Stage·Record(S-601).</summary>
public enum InGameMessageType : byte
{
    Ping = 1,
    Pong = 2,
    ClockReady = 3,
    Input = 4,
    StartAttempt = 5,
    Lanes = 6,
    Stage = 7,
    Record = 8
}

/// <summary>호스트가 게스트에 알리는 스테이지 상태 (S-402, D-024). 바이트 값은 메시지 형식이다.</summary>
public enum StageSyncKind : byte
{
    GameOver = 1,
    Clearing = 2,
    Cleared = 3
}

/// <summary>
/// 인게임 동기화 메시지 하나 (S-402, D-024). 종류마다 쓰는 필드만 채운다. 시각은 모두 호스트 시계(공통 시간)이고,
/// 핑의 보낸 시각만 게스트 시계다.
/// </summary>
public readonly struct InGameMessage
{
    public readonly InGameMessageType Type;

    /// <summary>시도 번호(1부터). Input·StartAttempt·Lanes·Stage·Record에 쓴다.</summary>
    public readonly int Attempt;

    /// <summary>Ping·Pong: 게스트가 핑을 보낸 게스트 시각. Input: 누른 시각. StartAttempt: 출발 시각. Lanes·Stage: 판정 시각.</summary>
    public readonly double Time;

    /// <summary>Pong: 호스트가 답한 호스트 시각.</summary>
    public readonly double HostTime;

    /// <summary>StartAttempt: 패턴 시드.</summary>
    public readonly int Seed;

    /// <summary>StartAttempt: 패턴 순서.</summary>
    public readonly ObstacleSpawner.PatternOrder PatternOrder;

    /// <summary>Input: -1 왼쪽, 0 없음, 1 오른쪽.</summary>
    public readonly int Move;

    /// <summary>Input: 분리.</summary>
    public readonly bool Split;

    public readonly LaneSnapshot Lanes;
    public readonly StageSyncKind Stage;

    /// <summary>Record: 호스트가 판정한 사망·암살 횟수 (S-601).</summary>
    public readonly KillDeathSnapshot Record;

    private InGameMessage(InGameMessageType type, int attempt = 0, double time = 0, double hostTime = 0, int seed = 0,
        ObstacleSpawner.PatternOrder patternOrder = ObstacleSpawner.PatternOrder.Fixed, int move = 0, bool split = false,
        LaneSnapshot lanes = default, StageSyncKind stage = default, KillDeathSnapshot record = default)
    {
        Type = type;
        Attempt = attempt;
        Time = time;
        HostTime = hostTime;
        Seed = seed;
        PatternOrder = patternOrder;
        Move = move;
        Split = split;
        Lanes = lanes;
        Stage = stage;
        Record = record;
    }

    public static InGameMessage Ping(double guestSentTime) => new InGameMessage(InGameMessageType.Ping, time: guestSentTime);

    public static InGameMessage Pong(double guestSentTime, double hostTime) =>
        new InGameMessage(InGameMessageType.Pong, time: guestSentTime, hostTime: hostTime);

    public static InGameMessage ClockReady() => new InGameMessage(InGameMessageType.ClockReady);

    public static InGameMessage Input(int attempt, double pressedTime, int move, bool split) =>
        new InGameMessage(InGameMessageType.Input, attempt, pressedTime, move: Math.Sign(move), split: split);

    public static InGameMessage StartAttempt(int attempt, double startTime, int seed, ObstacleSpawner.PatternOrder patternOrder) =>
        new InGameMessage(InGameMessageType.StartAttempt, attempt, startTime, seed: seed, patternOrder: patternOrder);

    public static InGameMessage LaneState(int attempt, double time, LaneSnapshot lanes) =>
        new InGameMessage(InGameMessageType.Lanes, attempt, time, lanes: lanes);

    public static InGameMessage StageState(int attempt, StageSyncKind stage, double time) =>
        new InGameMessage(InGameMessageType.Stage, attempt, time, stage: stage);

    public static InGameMessage RecordState(int attempt, KillDeathSnapshot record) =>
        new InGameMessage(InGameMessageType.Record, attempt, record: record);
}

/// <summary>
/// <see cref="InGameMessage"/>를 NGO 이름 있는 메시지(CustomMessagingManager)로 주고받는 형식 (S-402).
/// 씬에 NetworkObject를 두지 않고 연결만 있으면 보낼 수 있다. 순서를 지키는 신뢰 전송(ReliableSequenced)으로 보낸다.
/// </summary>
public static class InGameMessageCodec
{
    public const string MESSAGE_NAME = "3RailCoop.InGame";

    /// <summary>메시지 하나의 최대 바이트 수.</summary>
    public const int MAX_SIZE = 32;

    public static void Write(ref FastBufferWriter writer, in InGameMessage message)
    {
        writer.WriteValueSafe((byte)message.Type);
        switch (message.Type)
        {
            case InGameMessageType.Ping:
                writer.WriteValueSafe(message.Time);
                break;
            case InGameMessageType.Pong:
                writer.WriteValueSafe(message.Time);
                writer.WriteValueSafe(message.HostTime);
                break;
            case InGameMessageType.ClockReady:
                break;
            case InGameMessageType.Input:
                writer.WriteValueSafe(message.Attempt);
                writer.WriteValueSafe(message.Time);
                writer.WriteValueSafe((sbyte)message.Move);
                writer.WriteValueSafe(message.Split);
                break;
            case InGameMessageType.StartAttempt:
                writer.WriteValueSafe(message.Attempt);
                writer.WriteValueSafe(message.Time);
                writer.WriteValueSafe(message.Seed);
                writer.WriteValueSafe((byte)message.PatternOrder);
                break;
            case InGameMessageType.Lanes:
                writer.WriteValueSafe(message.Attempt);
                writer.WriteValueSafe(message.Time);
                LaneSnapshot lanes = message.Lanes;
                writer.WriteValueSafe((byte)lanes.Player1Lane);
                writer.WriteValueSafe((byte)lanes.Player2Lane);
                writer.WriteValueSafe((byte)((lanes.Merged ? 1 : 0) | (lanes.SameLane ? 2 : 0)));
                writer.WriteValueSafe((byte)lanes.Player1SplitLane);
                writer.WriteValueSafe((byte)lanes.Player2SplitLane);
                break;
            case InGameMessageType.Stage:
                writer.WriteValueSafe(message.Attempt);
                writer.WriteValueSafe((byte)message.Stage);
                writer.WriteValueSafe(message.Time);
                break;
            case InGameMessageType.Record:
                writer.WriteValueSafe(message.Attempt);
                KillDeathSnapshot record = message.Record;
                writer.WriteValueSafe(record.Player1Deaths);
                writer.WriteValueSafe(record.Player1Kills);
                writer.WriteValueSafe(record.Player2Deaths);
                writer.WriteValueSafe(record.Player2Kills);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(message), message.Type, "알 수 없는 인게임 메시지 종류입니다.");
        }
    }

    /// <summary>메시지를 읽는다. 종류를 모르거나 값이 모자라거나 잘못되면 false다.</summary>
    public static bool TryRead(ref FastBufferReader reader, out InGameMessage message)
    {
        message = default;
        try
        {
            reader.ReadValueSafe(out byte typeByte);
            switch ((InGameMessageType)typeByte)
            {
                case InGameMessageType.Ping:
                {
                    reader.ReadValueSafe(out double sent);
                    message = InGameMessage.Ping(sent);
                    return true;
                }
                case InGameMessageType.Pong:
                {
                    reader.ReadValueSafe(out double sent);
                    reader.ReadValueSafe(out double hostTime);
                    message = InGameMessage.Pong(sent, hostTime);
                    return true;
                }
                case InGameMessageType.ClockReady:
                    message = InGameMessage.ClockReady();
                    return true;
                case InGameMessageType.Input:
                {
                    reader.ReadValueSafe(out int attempt);
                    reader.ReadValueSafe(out double pressed);
                    reader.ReadValueSafe(out sbyte move);
                    reader.ReadValueSafe(out bool split);
                    message = InGameMessage.Input(attempt, pressed, move, split);
                    return true;
                }
                case InGameMessageType.StartAttempt:
                {
                    reader.ReadValueSafe(out int attempt);
                    reader.ReadValueSafe(out double start);
                    reader.ReadValueSafe(out int seed);
                    reader.ReadValueSafe(out byte order);
                    if (!Enum.IsDefined(typeof(ObstacleSpawner.PatternOrder), (int)order)) return false;
                    message = InGameMessage.StartAttempt(attempt, start, seed, (ObstacleSpawner.PatternOrder)order);
                    return true;
                }
                case InGameMessageType.Lanes:
                {
                    reader.ReadValueSafe(out int attempt);
                    reader.ReadValueSafe(out double time);
                    reader.ReadValueSafe(out byte lane1);
                    reader.ReadValueSafe(out byte lane2);
                    reader.ReadValueSafe(out byte flags);
                    reader.ReadValueSafe(out byte split1);
                    reader.ReadValueSafe(out byte split2);
                    bool sameLane = (flags & 2) != 0;
                    if (!IsLane(lane1) || !IsLane(lane2) || sameLane != (lane1 == lane2)
                        || (sameLane ? !IsLane(split1) || !IsLane(split2) : split1 != 0 || split2 != 0))
                        return false;

                    var lanes = new LaneSnapshot(lane1, lane2, (flags & 1) != 0, sameLane, split1, split2);
                    message = InGameMessage.LaneState(attempt, time, lanes);
                    return true;
                }
                case InGameMessageType.Stage:
                {
                    reader.ReadValueSafe(out int attempt);
                    reader.ReadValueSafe(out byte stage);
                    reader.ReadValueSafe(out double time);
                    if (!Enum.IsDefined(typeof(StageSyncKind), stage)) return false;
                    message = InGameMessage.StageState(attempt, (StageSyncKind)stage, time);
                    return true;
                }
                case InGameMessageType.Record:
                {
                    reader.ReadValueSafe(out int attempt);
                    reader.ReadValueSafe(out int deaths1);
                    reader.ReadValueSafe(out int kills1);
                    reader.ReadValueSafe(out int deaths2);
                    reader.ReadValueSafe(out int kills2);
                    if (deaths1 < 0 || kills1 < 0 || deaths2 < 0 || kills2 < 0) return false;
                    message = InGameMessage.RecordState(attempt, new KillDeathSnapshot(deaths1, kills1, deaths2, kills2));
                    return true;
                }
                default:
                    return false;
            }
        }
        catch (OverflowException)
        {
            return false;
        }
    }

    private static bool IsLane(int lane)
    {
        return lane >= CoopLanes.LEFT_LANE && lane <= CoopLanes.RIGHT_LANE;
    }
}
