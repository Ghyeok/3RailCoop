using System.IO;
using NUnit.Framework;

/// <summary>
/// 두 PC Player.log의 [AUTOTEST] STATE 줄 비교 (S-801).
/// </summary>
public class AutoTestLogComparerTests
{
    private static readonly string[] HOST =
    {
        "Mono path[0] = ...",
        "[AUTOTEST] START role=host scenario=connect",
        "[AUTOTEST] STEP create",
        "[AUTOTEST] STATE lobby id=42 members=2",
        "",
        "[AUTOTEST] STATE ready count=2",
        "[AUTOTEST] STATE ingame scene=InGameScene p1Lane=1 p2Lane=3 merged=false",
        "[AUTOTEST] DONE PASS",
    };

    private static readonly string[] GUEST =
    {
        "[AUTOTEST] START role=guest scenario=connect",
        "[AUTOTEST] STEP find-lobby",
        "[AUTOTEST] STATE lobby id=42 members=2  ",
        "[AUTOTEST] STATE ready count=2",
        "[AUTOTEST] STATE ingame scene=InGameScene p1Lane=1 p2Lane=3 merged=false",
        "[AUTOTEST] DONE PASS",
    };

    [Test]
    public void SameStates_MatchAndIgnoreRoleLines()
    {
        AutoTestComparison result = AutoTestLogComparer.Compare(HOST, GUEST);

        Assert.IsTrue(result.StatesMatch, result.Report);
        Assert.IsTrue(result.BothPassed, result.Report);
        StringAssert.Contains("STATE 3줄 일치", result.Report);
    }

    [Test]
    public void DifferentState_ReportsLine()
    {
        string[] guest = (string[])GUEST.Clone();
        guest[4] = "[AUTOTEST] STATE ingame scene=InGameScene p1Lane=2 p2Lane=3 merged=false";

        AutoTestComparison result = AutoTestLogComparer.Compare(HOST, guest);

        Assert.IsFalse(result.StatesMatch);
        StringAssert.Contains("STATE 3번째 줄이 다르다", result.Report);
        StringAssert.Contains("p1Lane=2", result.Report);
    }

    [Test]
    public void DifferentStateCount_NoMatch()
    {
        string[] guest = { GUEST[0], GUEST[2], GUEST[5] };

        AutoTestComparison result = AutoTestLogComparer.Compare(HOST, guest);

        Assert.IsFalse(result.StatesMatch);
        StringAssert.Contains("개수가 다르다: host 3, guest 1", result.Report);
        StringAssert.DoesNotContain("번째 줄이 다르다", result.Report, "앞의 줄은 같다");
    }

    [Test]
    public void DifferentStateCount_AlsoReportsFirstDifferentLine()
    {
        string[] guest = { "[AUTOTEST] STATE lobby id=42 members=1", "[AUTOTEST] STATE ready count=2" };

        AutoTestComparison result = AutoTestLogComparer.Compare(HOST, guest);

        Assert.IsFalse(result.StatesMatch);
        StringAssert.Contains("STATE 1번째 줄이 다르다", result.Report);
        StringAssert.Contains("members=1", result.Report);
        StringAssert.Contains("개수가 다르다: host 3, guest 2", result.Report);
    }

    [Test]
    public void NoStates_NoMatch()
    {
        AutoTestComparison result = AutoTestLogComparer.Compare(new[] { "[AUTOTEST] DONE PASS" }, new[] { "[AUTOTEST] DONE PASS" });

        Assert.IsFalse(result.StatesMatch);
        StringAssert.Contains("비교할 STATE 줄이 없다", result.Report);
    }

    [Test]
    public void FailedOrMissingDone_NotBothPassed()
    {
        string[] guest = (string[])GUEST.Clone();
        guest[5] = "[AUTOTEST] DONE FAIL timeout start";
        string[] hostWithoutDone = { HOST[3], HOST[5], HOST[6] };

        AutoTestComparison failed = AutoTestLogComparer.Compare(HOST, guest);
        AutoTestComparison missing = AutoTestLogComparer.Compare(hostWithoutDone, GUEST);

        Assert.IsTrue(failed.StatesMatch);
        Assert.IsFalse(failed.BothPassed);
        StringAssert.Contains("guest [AUTOTEST] DONE FAIL timeout start", failed.Report);
        Assert.IsFalse(missing.BothPassed);
        StringAssert.Contains("host  DONE 없음", missing.Report);
    }

    [Test]
    public void DonePrefixMustBeWholeWord()
    {
        string[] host = { HOST[3], HOST[5], HOST[6], HOST[7], "[AUTOTEST] DONEX later" };

        AutoTestComparison result = AutoTestLogComparer.Compare(host, GUEST);

        Assert.IsTrue(result.BothPassed, result.Report);
    }

    [Test]
    public void StatePrefixMustBeWholeWord()
    {
        AutoTestComparison result = AutoTestLogComparer.Compare(
            new[] { "[AUTOTEST] STATEX lobby", "[AUTOTEST] STATE a" },
            new[] { "[AUTOTEST] STATE a" });

        Assert.IsTrue(result.StatesMatch, result.Report);
    }

    [Test]
    public void CompareFiles_ReadsBothLogs()
    {
        string hostPath = Path.GetTempFileName();
        string guestPath = Path.GetTempFileName();
        try
        {
            File.WriteAllLines(hostPath, HOST);
            File.WriteAllLines(guestPath, GUEST);

            StringAssert.Contains("STATE 3줄 일치", AutoTestLogComparer.CompareFiles(hostPath, guestPath));
        }
        finally
        {
            File.Delete(hostPath);
            File.Delete(guestPath);
        }
    }
}
