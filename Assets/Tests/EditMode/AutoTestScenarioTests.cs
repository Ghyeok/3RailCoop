using System.IO;
using System.Linq;
using NUnit.Framework;

/// <summary>
/// 자동 테스트 시나리오 JSON 해석·검증과 역할별 입력 분리 (S-801).
/// </summary>
public class AutoTestScenarioTests
{
    private const string MIXED =
        "{ \"name\": \"mixed\", \"inputs\": [" +
        "{ \"time\": 2.0, \"player\": 2, \"input\": \"Left\" }," +
        "{ \"time\": 1.0, \"player\": 1, \"input\": \"Right\" }," +
        "{ \"time\": 1.0, \"player\": 1, \"input\": \"Split\" }," +
        "{ \"time\": 0.5, \"player\": 2, \"input\": \"Split\" }" +
        "] }";

    [Test]
    public void ValidScenario_ParsedInTimeOrder()
    {
        Assert.IsTrue(AutoTestScenario.TryParse(MIXED, out AutoTestScenario scenario, out string error), error);

        Assert.AreEqual("mixed", scenario.Name);
        CollectionAssert.AreEqual(new[] { 0.5f, 1.0f, 1.0f, 2.0f }, scenario.Inputs.Select(input => input.Time).ToArray());
    }

    [Test]
    public void SameTime_KeepsFileOrder()
    {
        AutoTestScenario.TryParse(MIXED, out AutoTestScenario scenario, out _);

        AutoTestInput first = scenario.Inputs[1];
        AutoTestInput second = scenario.Inputs[2];
        Assert.AreEqual(1, first.Input.Move, "Right가 먼저");
        Assert.IsTrue(second.Input.Split, "Split이 다음");
    }

    [Test]
    public void InputNames_MapToCoopInput()
    {
        AutoTestScenario.TryParse(MIXED, out AutoTestScenario scenario, out _);

        CoopInput left = scenario.Inputs[3].Input;
        Assert.AreEqual(1, left.Player, "player 2는 인덱스 1");
        Assert.AreEqual(-1, left.Move);
        Assert.IsFalse(left.Split);

        CoopInput split = scenario.Inputs[0].Input;
        Assert.AreEqual(0, split.Move);
        Assert.IsTrue(split.Split);
    }

    [Test]
    public void InputsFor_SplitsByRole()
    {
        AutoTestScenario.TryParse(MIXED, out AutoTestScenario scenario, out _);

        var host = scenario.InputsFor(AutoTestRole.Host, 1);
        var guest = scenario.InputsFor(AutoTestRole.Guest, 1);

        Assert.AreEqual(2, host.Count);
        Assert.IsTrue(host.All(input => input.Input.Player == 0), "호스트는 Player1");
        CollectionAssert.AreEqual(new[] { 1.0f, 1.0f }, host.Select(input => input.Time).ToArray());
        Assert.AreEqual(2, guest.Count);
        Assert.IsTrue(guest.All(input => input.Input.Player == 1), "게스트는 Player2");
        CollectionAssert.AreEqual(new[] { 0.5f, 2.0f }, guest.Select(input => input.Time).ToArray());
    }

    [Test]
    public void InputAttempt_LimitsInputToThatAttempt()
    {
        // S-601: attempt를 준 입력은 그 시도에만, 생략한 입력은 모든 시도에 넣는다.
        string json = "{ \"name\": \"record\", \"attempts\": 3, \"inputs\": [" +
            "{ \"time\": 1.0, \"player\": 1, \"input\": \"Right\" }," +
            "{ \"time\": 2.0, \"player\": 1, \"input\": \"Split\", \"attempt\": 2 }," +
            "{ \"time\": 3.0, \"player\": 2, \"input\": \"Left\", \"attempt\": 3 }" +
            "] }";
        Assert.IsTrue(AutoTestScenario.TryParse(json, out AutoTestScenario scenario, out string error), error);

        Assert.IsNull(scenario.Inputs[0].Attempt);
        Assert.AreEqual(2, scenario.Inputs[1].Attempt);
        Assert.AreEqual(3, scenario.Inputs[2].Attempt);
        CollectionAssert.AreEqual(new[] { 1.0f }, scenario.InputsFor(AutoTestRole.Host, 1).Select(input => input.Time).ToArray());
        CollectionAssert.AreEqual(new[] { 1.0f, 2.0f }, scenario.InputsFor(AutoTestRole.Host, 2).Select(input => input.Time).ToArray());
        CollectionAssert.AreEqual(new[] { 1.0f }, scenario.InputsFor(AutoTestRole.Host, 3).Select(input => input.Time).ToArray());
        CollectionAssert.IsEmpty(scenario.InputsFor(AutoTestRole.Guest, 2));
        CollectionAssert.AreEqual(new[] { 3.0f }, scenario.InputsFor(AutoTestRole.Guest, 3).Select(input => input.Time).ToArray());
        CollectionAssert.AreEqual(new[] { 1.0f, 3.0f }, scenario.InputsForAttempt(3).Select(input => input.Time).ToArray(), "두 플레이어");
    }

    [Test]
    public void NoInputs_Valid()
    {
        Assert.IsTrue(AutoTestScenario.TryParse("{ \"name\": \"connect\" }", out AutoTestScenario scenario, out string error), error);

        CollectionAssert.IsEmpty(scenario.Inputs);
        CollectionAssert.IsEmpty(scenario.InputsFor(AutoTestRole.Guest, 1));
    }

    [Test]
    public void AttemptsOrderSeed_DefaultToOneSceneAndRandom()
    {
        // S-402: 생략하면 한 번 진행하고, 패턴 순서는 씬 설정, 시드는 무작위다.
        Assert.IsTrue(AutoTestScenario.TryParse("{ \"name\": \"connect\" }", out AutoTestScenario scenario, out string error), error);

        Assert.AreEqual(1, scenario.Attempts);
        Assert.AreEqual(1, scenario.Rounds, "S-702: 생략하면 인게임에 한 번 들어간다");
        Assert.IsNull(scenario.PatternOrder);
        Assert.IsNull(scenario.Seed);
    }

    [Test]
    public void Rounds_Parsed()
    {
        // S-702: 판마다 attempts만큼 시도하고 호스트가 대기방으로 돌아가 다시 시작한다.
        Assert.IsTrue(AutoTestScenario.TryParse("{ \"name\": \"x\", \"attempts\": 2, \"rounds\": 5 }", out AutoTestScenario scenario, out string error), error);

        Assert.AreEqual(2, scenario.Attempts);
        Assert.AreEqual(5, scenario.Rounds);
    }

    [TestCase("fixed", ObstacleSpawner.PatternOrder.Fixed)]
    [TestCase("random", ObstacleSpawner.PatternOrder.Random)]
    public void AttemptsOrderSeed_Parsed(string order, ObstacleSpawner.PatternOrder expected)
    {
        string json = $"{{ \"name\": \"retry\", \"attempts\": 2, \"patternOrder\": \"{order}\", \"seed\": -77 }}";
        Assert.IsTrue(AutoTestScenario.TryParse(json, out AutoTestScenario scenario, out string error), error);

        Assert.AreEqual(2, scenario.Attempts);
        Assert.AreEqual(expected, scenario.PatternOrder);
        Assert.AreEqual(-77, scenario.Seed);
    }

    [Test]
    public void SeedZero_IsKept()
    {
        Assert.IsTrue(AutoTestScenario.TryParse("{ \"name\": \"x\", \"seed\": 0 }", out AutoTestScenario scenario, out string error), error);

        Assert.AreEqual(0, scenario.Seed);
    }

    [TestCase("", "empty")]
    [TestCase("not json", "invalid-json")]
    [TestCase("{ \"inputs\": [] }", "no-name")]
    [TestCase("{ \"name\": \"x\", \"inputs\": [ { \"time\": -1, \"player\": 1, \"input\": \"Left\" } ] }", "input[0] time=-1")]
    [TestCase("{ \"name\": \"x\", \"inputs\": [ { \"tme\": 2, \"player\": 1, \"input\": \"Right\" } ] }", "input[0] no-time")]
    [TestCase("{ \"name\": \"x\", \"inputs\": [ { \"time\": 1, \"player\": 3, \"input\": \"Left\" } ] }", "input[0] player=3")]
    [TestCase("{ \"name\": \"x\", \"inputs\": [ { \"time\": 1, \"input\": \"Left\" } ] }", "input[0] player=0")]
    [TestCase("{ \"name\": \"x\", \"inputs\": [ { \"time\": 1, \"player\": 1, \"input\": \"Jump\" } ] }", "input[0] input=Jump")]
    [TestCase("{ \"name\": \"x\", \"inputs\": [ { \"time\": 1, \"player\": 1, \"input\": \"left\" } ] }", "input[0] input=left")]
    [TestCase("{ \"name\": \"x\", \"inputs\": [ { \"time\": 1, \"player\": 1, \"input\": \"Left\" }, { \"time\": 2, \"player\": 2 } ] }", "input[1] input=")]
    [TestCase("{ \"name\": \"x\", \"attempts\": 0 }", "attempts=0")]
    [TestCase("{ \"name\": \"x\", \"attempts\": 11 }", "attempts=11")]
    [TestCase("{ \"name\": \"x\", \"rounds\": 0 }", "rounds=0")]
    [TestCase("{ \"name\": \"x\", \"rounds\": 6 }", "rounds=6")]
    [TestCase("{ \"name\": \"x\", \"patternOrder\": \"Random\" }", "patternOrder=Random")]
    [TestCase("{ \"name\": \"x\", \"patternOrder\": \"shuffle\" }", "patternOrder=shuffle")]
    [TestCase("{ \"name\": \"x\", \"seed\": 3000000000 }", "seed=3000000000")]
    [TestCase("{ \"name\": \"x\", \"attempts\": 2, \"inputs\": [ { \"time\": 1, \"player\": 1, \"input\": \"Left\", \"attempt\": 3 } ] }", "input[0] attempt=3")]
    [TestCase("{ \"name\": \"x\", \"inputs\": [ { \"time\": 1, \"player\": 1, \"input\": \"Left\", \"attempt\": 0 } ] }", "input[0] attempt=0")]
    [TestCase("{ \"name\": \"x\", \"attempts\": 11, \"inputs\": [ { \"time\": 1, \"player\": 1, \"input\": \"Left\", \"attempt\": 11 } ] }", "attempts=11")]
    public void InvalidScenario_Rejected(string json, string expectedError)
    {
        Assert.IsFalse(AutoTestScenario.TryParse(json, out AutoTestScenario scenario, out string error));
        Assert.IsNull(scenario);
        Assert.AreEqual(expectedError, error);
    }

    [Test]
    public void RepoConnectScenario_IsValid()
    {
        // 개발 빌드가 exe 옆에 복사하는 기본 시나리오 (AutoTestBuildCopy).
        string path = Path.Combine(Directory.GetCurrentDirectory(), "AutoTest", "connect.json");

        Assert.IsTrue(AutoTestScenario.TryParse(File.ReadAllText(path), out AutoTestScenario scenario, out string error), error);
        Assert.AreEqual("connect", scenario.Name);
        CollectionAssert.IsEmpty(scenario.Inputs);
    }
}
