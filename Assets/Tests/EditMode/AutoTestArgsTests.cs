using NUnit.Framework;

/// <summary>
/// 자동 테스트 모드 실행 인자 해석 (S-801). 개발 빌드에서만, 인자 이름 대소문자까지 맞아야 켠다.
/// </summary>
public class AutoTestArgsTests
{
    private static readonly string[] VALID_HOST =
        { "3RailCoop.exe", "-autotest", "connect", "-autotestRole", "host", "-autotestPeer", "Konyaku" };

    [Test]
    public void ValidArgs_DevelopmentBuild_Enabled()
    {
        var args = AutoTestArgs.Parse(VALID_HOST, true);

        Assert.IsTrue(args.Enabled);
        Assert.AreEqual("connect", args.Scenario);
        Assert.AreEqual(AutoTestRole.Host, args.Role);
        Assert.AreEqual("Konyaku", args.Peer);
        CollectionAssert.IsEmpty(args.Warnings);
    }

    [Test]
    public void GuestRole_Parsed()
    {
        var args = AutoTestArgs.Parse(new[] { "-autotestPeer", "혁건", "-autotestRole", "guest", "-autotest", "connect" }, true);

        Assert.IsTrue(args.Enabled);
        Assert.AreEqual(AutoTestRole.Guest, args.Role);
        Assert.AreEqual("혁건", args.Peer);
    }

    [Test]
    public void NoAutoTestArgs_DisabledWithoutWarning()
    {
        var args = AutoTestArgs.Parse(new[] { "3RailCoop.exe", "-logFile", "out.log" }, true);

        Assert.IsFalse(args.Enabled);
        CollectionAssert.IsEmpty(args.Warnings);
    }

    [Test]
    public void NotDevelopmentBuild_DisabledWithWarning()
    {
        var args = AutoTestArgs.Parse(VALID_HOST, false);

        Assert.IsFalse(args.Enabled);
        Assert.AreEqual(1, args.Warnings.Count);
        StringAssert.Contains("개발 빌드", args.Warnings[0]);
    }

    [TestCase("-AutoTest", "connect", "-autotestRole", "host", "-autotestPeer", "Konyaku")]
    [TestCase("-autotest", "connect", "-autotestrole", "host", "-autotestPeer", "Konyaku")]
    [TestCase("-autotest", "connect", "-autotestRole", "host", "-AUTOTESTPEER", "Konyaku")]
    public void ArgNameCaseMismatch_DisabledWithWarning(params string[] raw)
    {
        var args = AutoTestArgs.Parse(raw, true);

        Assert.IsFalse(args.Enabled);
        Assert.IsTrue(args.Warnings[0].Contains("대소문자"), args.Warnings[0]);
    }

    [TestCase("Host")]
    [TestCase("client")]
    [TestCase("")]
    public void InvalidRole_DisabledWithWarning(string role)
    {
        var args = AutoTestArgs.Parse(new[] { "-autotest", "connect", "-autotestRole", role, "-autotestPeer", "Konyaku" }, true);

        Assert.IsFalse(args.Enabled);
        CollectionAssert.IsNotEmpty(args.Warnings);
    }

    [Test]
    public void MissingArg_DisabledWithWarning()
    {
        var args = AutoTestArgs.Parse(new[] { "-autotest", "connect", "-autotestRole", "host" }, true);

        Assert.IsFalse(args.Enabled);
        Assert.IsTrue(args.Warnings[0].Contains("-autotestPeer"), args.Warnings[0]);
    }

    [Test]
    public void MissingValue_DisabledWithWarning()
    {
        var args = AutoTestArgs.Parse(new[] { "-autotest", "-autotestRole", "host", "-autotestPeer", "Konyaku" }, true);

        Assert.IsFalse(args.Enabled);
        Assert.IsTrue(args.Warnings[0].Contains("값이 없습니다"), args.Warnings[0]);
    }

    [TestCase("../connect")]
    [TestCase("..")]
    [TestCase("a/b")]
    public void ScenarioNameWithPath_DisabledWithWarning(string scenario)
    {
        var args = AutoTestArgs.Parse(new[] { "-autotest", scenario, "-autotestRole", "host", "-autotestPeer", "Konyaku" }, true);

        Assert.IsFalse(args.Enabled);
        CollectionAssert.IsNotEmpty(args.Warnings);
    }

    [Test]
    public void DuplicatedArg_DisabledWithWarning()
    {
        var args = AutoTestArgs.Parse(
            new[] { "-autotest", "connect", "-autotest", "other", "-autotestRole", "host", "-autotestPeer", "Konyaku" }, true);

        Assert.IsFalse(args.Enabled);
        Assert.IsTrue(args.Warnings[0].Contains("두 번"), args.Warnings[0]);
    }
}
