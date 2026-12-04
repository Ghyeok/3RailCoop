using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

/// <summary>
/// 자동 테스트 로그 한 줄의 형식 (S-801). 모든 줄은 <c>[AUTOTEST] 종류 내용</c>이다.
/// STATE 줄은 두 PC가 같은 순서·내용으로 남겨야 하는 상태이고(<see cref="AutoTestStateLine"/>), 나머지(START·STEP·DONE·WARN)는 역할마다 다르다.
/// </summary>
public static class AutoTestLog
{
    public const string PREFIX = "[AUTOTEST] ";
    public const string START = "START";
    public const string STEP = "STEP";
    public const string STATE = "STATE";
    public const string DONE = "DONE";
    public const string WARN = "WARN";
    public const string PASS = "PASS";

    public static string Line(string kind, string detail)
    {
        return string.IsNullOrEmpty(detail) ? PREFIX + kind : $"{PREFIX}{kind} {detail}";
    }

    /// <summary>DONE 줄의 내용. 통과면 <c>PASS</c>, 실패면 <c>FAIL 사유</c>다.</summary>
    public static string DoneDetail(bool passed, string reason)
    {
        return passed ? PASS : $"FAIL {reason}";
    }
}

/// <summary>
/// 두 PC가 같은 순서·내용으로 남겨야 하는 STATE 줄의 내용 (S-801). <c>Docs/TwoPC_AutoTest.md</c> 5장 표가 이 형식의 문서다.
/// 시각은 시도 출발 시각부터 초 단위로 소수점 셋째 자리까지 쓴다.
/// </summary>
public static class AutoTestStateLine
{
    public static string Lobby(ulong lobbyId, int members)
    {
        return $"lobby id={lobbyId} members={members}";
    }

    public static string Ready(int count)
    {
        return $"ready count={count}";
    }

    public static string InGame(string scene, int player1Lane, int player2Lane, bool merged)
    {
        return $"ingame scene={scene} p1Lane={player1Lane} p2Lane={player2Lane} merged={Lower(merged)}";
    }

    public static string Attempt(int attempt, int seed, ObstacleSpawner.PatternOrder order)
    {
        return $"attempt n={attempt} seed={seed} order={order.ToString().ToLowerInvariant()}";
    }

    public static string Lanes(int attempt, string time, LaneSnapshot lanes)
    {
        string split = lanes.SameLane ? $"{lanes.Player1SplitLane},{lanes.Player2SplitLane}" : "-";
        return $"lanes n={attempt} t={time} p1={lanes.Player1Lane} p2={lanes.Player2Lane} merged={Lower(lanes.Merged)} split={split}";
    }

    public static string Stage(int attempt, StageSyncKind kind, string time)
    {
        return $"stage n={attempt} {kind.ToString().ToLowerInvariant()} t={time}";
    }

    /// <summary>사망/암살 횟수 (S-601).</summary>
    public static string Record(int attempt, KillDeathSnapshot record)
    {
        return $"record n={attempt} p1={record.Player1Deaths}/{record.Player1Kills} p2={record.Player2Deaths}/{record.Player2Kills}";
    }

    /// <summary>끝난 판 번호 n과 로비 멤버 수 (S-702). 자기 플레이어의 준비가 꺼진 것을 본 뒤 남긴다.</summary>
    public static string Room(int round, int members)
    {
        return $"room n={round} members={members} ownReady=false";
    }

    /// <summary>시도 출발 시각부터 time까지의 초. 출발 시각을 모르면 <c>?</c>다.</summary>
    public static string Seconds(double? attemptStartTime, double time)
    {
        return attemptStartTime is double start ? (time - start).ToString("0.000", CultureInfo.InvariantCulture) : "?";
    }

    private static string Lower(bool value)
    {
        return value.ToString().ToLowerInvariant();
    }
}

/// <summary>두 PC 로그의 STATE 줄 비교 결과 (S-801).</summary>
public sealed class AutoTestComparison
{
    public AutoTestComparison(bool statesMatch, bool bothPassed, string report)
    {
        StatesMatch = statesMatch;
        BothPassed = bothPassed;
        Report = report;
    }

    /// <summary>STATE 줄이 하나 이상 있고 개수·순서·내용이 모두 같다.</summary>
    public bool StatesMatch { get; }

    /// <summary>두 로그의 마지막 DONE 줄이 모두 PASS다.</summary>
    public bool BothPassed { get; }

    public string Report { get; }
}

/// <summary>
/// 호스트·게스트 Player.log의 <c>[AUTOTEST] STATE</c> 줄을 순서대로 비교한다 (S-801).
/// A의 Unity 에디터에서 <c>unity command script eval</c>로 <see cref="CompareFiles"/>를 부른다.
/// </summary>
public static class AutoTestLogComparer
{
    private const string STATE_PREFIX = AutoTestLog.PREFIX + AutoTestLog.STATE;
    private const string DONE_PREFIX = AutoTestLog.PREFIX + AutoTestLog.DONE;

    public static string CompareFiles(string hostLogPath, string guestLogPath)
    {
        return Compare(File.ReadAllLines(hostLogPath), File.ReadAllLines(guestLogPath)).Report;
    }

    public static AutoTestComparison Compare(IEnumerable<string> hostLog, IEnumerable<string> guestLog)
    {
        List<string> hostLines = hostLog.Select(line => line.TrimEnd()).ToList();
        List<string> guestLines = guestLog.Select(line => line.TrimEnd()).ToList();
        List<string> hostStates = hostLines.Where(IsStateLine).ToList();
        List<string> guestStates = guestLines.Where(IsStateLine).ToList();

        var report = new StringBuilder();
        int shared = System.Math.Min(hostStates.Count, guestStates.Count);
        int firstDifference = -1;
        for (int i = 0; i < shared; i++)
        {
            if (hostStates[i] == guestStates[i])
                continue;

            firstDifference = i;
            report.AppendLine($"STATE {i + 1}번째 줄이 다르다.");
            report.AppendLine($"  host:  {hostStates[i]}");
            report.AppendLine($"  guest: {guestStates[i]}");
            break;
        }

        bool statesMatch = hostStates.Count > 0 && hostStates.Count == guestStates.Count && firstDifference < 0;
        if (hostStates.Count == 0 && guestStates.Count == 0)
            report.AppendLine("비교할 STATE 줄이 없다.");
        else if (hostStates.Count != guestStates.Count)
            report.AppendLine($"STATE 줄 개수가 다르다: host {hostStates.Count}, guest {guestStates.Count}.");
        else if (statesMatch)
            report.AppendLine($"STATE {hostStates.Count}줄 일치.");

        string hostDone = LastDone(hostLines);
        string guestDone = LastDone(guestLines);
        report.AppendLine($"host  {hostDone ?? "DONE 없음"}");
        report.Append($"guest {guestDone ?? "DONE 없음"}");

        bool bothPassed = IsPass(hostDone) && IsPass(guestDone);
        return new AutoTestComparison(statesMatch, bothPassed, report.ToString());
    }

    private static bool IsStateLine(string line)
    {
        return line == STATE_PREFIX || line.StartsWith(STATE_PREFIX + " ", System.StringComparison.Ordinal);
    }

    private static string LastDone(List<string> lines)
    {
        return lines.LastOrDefault(line => line.StartsWith(DONE_PREFIX + " ", System.StringComparison.Ordinal));
    }

    private static bool IsPass(string done)
    {
        return done == DONE_PREFIX + " " + AutoTestLog.PASS;
    }
}
