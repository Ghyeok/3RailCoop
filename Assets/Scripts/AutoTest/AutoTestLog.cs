using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

/// <summary>
/// 자동 테스트 로그 한 줄의 형식 (S-801). 모든 줄은 <c>[AUTOTEST] 종류 내용</c>이다.
/// STATE 줄은 두 PC가 같은 순서·내용으로 남겨야 하는 상태이고, 나머지(START·STEP·DONE·WARN)는 역할마다 다르다.
/// </summary>
public static class AutoTestLog
{
    public const string PREFIX = "[AUTOTEST] ";
    public const string STATE = "STATE";

    public static string Line(string kind, string detail)
    {
        return string.IsNullOrEmpty(detail) ? PREFIX + kind : $"{PREFIX}{kind} {detail}";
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
    private const string DONE_PREFIX = AutoTestLog.PREFIX + "DONE";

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
        return done == DONE_PREFIX + " PASS";
    }
}
