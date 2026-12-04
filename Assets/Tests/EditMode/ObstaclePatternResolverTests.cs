using System.Collections.Generic;
using NUnit.Framework;

/// <summary>
/// 잘못된 장애물 패턴을 유효한 패턴으로 대체하는 규칙 (S-303, D-009).
/// </summary>
public class ObstaclePatternResolverTests
{
    private const int NONE = ObstaclePatternResolver.NO_REPLACEMENT;

    private static readonly IReadOnlyList<int> ValidA = new[] { 12, 12 };
    private static readonly IReadOnlyList<int> ValidB = new[] { 13, 0, 2 };
    private static readonly IReadOnlyList<int> Empty = new[] { 0, 0, 0 };
    private static readonly IReadOnlyList<int> NoCycles = new int[0];
    private static readonly IReadOnlyList<int> InvalidCycle = new[] { 2, 123 };

    [Test]
    public void Resolve_AllValid_KeepsOrder()
    {
        int[] resolved = Resolve(new[] { ValidA, Empty, ValidB }, _ => 0);

        CollectionAssert.AreEqual(new[] { 0, 1, 2 }, resolved);
    }

    [Test]
    public void Resolve_NullReference_ReplacedByValidPattern()
    {
        int[] resolved = Resolve(new[] { null, ValidA }, _ => 0);

        CollectionAssert.AreEqual(new[] { 1, 1 }, resolved);
    }

    [Test]
    public void Resolve_InvalidCycle_ReplacedByValidPattern()
    {
        int[] resolved = Resolve(new[] { ValidA, InvalidCycle }, _ => 0);

        CollectionAssert.AreEqual(new[] { 0, 0 }, resolved);
    }

    [Test]
    public void Resolve_PicksAmongCandidatesWithObstacles()
    {
        // 후보는 장애물이 있는 유효한 패턴(0, 3)뿐이다. 빈 패턴(1)·사이클 없는 패턴(4)·잘못된 패턴(2)은 제외된다.
        var counts = new List<int>();
        int[] resolved = Resolve(new[] { ValidA, Empty, InvalidCycle, ValidB, NoCycles }, count =>
        {
            counts.Add(count);
            return 1;
        });

        CollectionAssert.AreEqual(new[] { 2 }, counts);
        CollectionAssert.AreEqual(new[] { 0, 1, 3, 3, 4 }, resolved);
    }

    [Test]
    public void Resolve_PicksEachInvalidSlotSeparately()
    {
        var picks = new Queue<int>(new[] { 0, 1 });
        int[] resolved = Resolve(new[] { null, ValidA, InvalidCycle, ValidB }, _ => picks.Dequeue());

        CollectionAssert.AreEqual(new[] { 1, 1, 3, 3 }, resolved);
    }

    [Test]
    public void Resolve_NoCandidates_MarksNoReplacement()
    {
        int[] resolved = Resolve(new[] { null, Empty, InvalidCycle }, _ =>
        {
            Assert.Fail("후보가 없으면 고르지 않는다");
            return 0;
        });

        CollectionAssert.AreEqual(new[] { NONE, 1, NONE }, resolved);
    }

    [Test]
    public void IsValid_RejectsNullAndInvalidCycle()
    {
        Assert.IsFalse(ObstaclePatternResolver.IsValid(null));
        Assert.IsFalse(ObstaclePatternResolver.IsValid(InvalidCycle));
        Assert.IsTrue(ObstaclePatternResolver.IsValid(Empty));
        Assert.IsTrue(ObstaclePatternResolver.IsValid(ValidB));
    }

    [Test]
    public void FindIssue_ReportsReason()
    {
        PatternIssue? missing = ObstaclePatternResolver.FindIssue(0, null, 2);
        PatternIssue? invalid = ObstaclePatternResolver.FindIssue(1, InvalidCycle);
        PatternIssue? empty = ObstaclePatternResolver.FindIssue(2, Empty);

        Assert.AreEqual(PatternProblem.MissingReference, missing.Value.Problem);
        Assert.AreEqual(2, missing.Value.Replacement);
        Assert.AreEqual(PatternProblem.InvalidCycle, invalid.Value.Problem);
        Assert.AreEqual(123, invalid.Value.InvalidCycle);
        Assert.AreEqual(1, invalid.Value.Index);
        Assert.AreEqual(NONE, invalid.Value.Replacement);
        Assert.AreEqual(PatternProblem.NoObstacle, empty.Value.Problem);
        Assert.AreEqual(PatternProblem.NoObstacle, ObstaclePatternResolver.FindIssue(4, NoCycles).Value.Problem, "사이클 없음");
        Assert.IsNull(ObstaclePatternResolver.FindIssue(3, ValidA), "장애물이 있는 유효한 패턴");
    }

    [Test]
    public void FindIssue_ReportsFirstInvalidCycle()
    {
        Assert.AreEqual(4, ObstaclePatternResolver.FindIssue(0, new[] { 1, 4, 123 }).Value.InvalidCycle);
    }

    [Test]
    public void ResolveCycles_ExpandsResolvedPatterns_AndSkipsNoReplacement()
    {
        // 후보는 ValidB(2)·ValidA(4)다. 자리 0(빈 참조) → 후보 0번 ValidB, 자리 1(빈 패턴)은 유효해서 그대로,
        // 자리 2 ValidB, 자리 3(잘못됨) → 후보 1번 ValidA, 자리 4 ValidA.
        var picks = new Queue<int>(new[] { 0, 1 });
        var issues = new List<PatternIssue>();
        List<int> cycles = ObstaclePatternResolver.ResolveCycles(new[] { null, Empty, ValidB, InvalidCycle, ValidA },
            _ => picks.Dequeue(), issues);

        CollectionAssert.AreEqual(new[] { 13, 0, 2, 0, 0, 0, 13, 0, 2, 12, 12, 12, 12 }, cycles);
        Assert.AreEqual(2, issues.Count, "잘못된 자리만, 자리 순서대로");
        Assert.AreEqual(0, issues[0].Index);
        Assert.AreEqual(PatternProblem.MissingReference, issues[0].Problem);
        Assert.AreEqual(2, issues[0].Replacement);
        Assert.AreEqual(3, issues[1].Index);
        Assert.AreEqual(PatternProblem.InvalidCycle, issues[1].Problem);
        Assert.AreEqual(123, issues[1].InvalidCycle);
        Assert.AreEqual(4, issues[1].Replacement);
    }

    [Test]
    public void ResolveCycles_NoCandidates_SkipsInvalidSlots()
    {
        var issues = new List<PatternIssue>();
        List<int> cycles = ObstaclePatternResolver.ResolveCycles(new[] { null, Empty }, _ => 0, issues);

        CollectionAssert.AreEqual(Empty, cycles);
        Assert.AreEqual(1, issues.Count);
        Assert.AreEqual(NONE, issues[0].Replacement);
    }

    private static int[] Resolve(IReadOnlyList<int>[] patterns, System.Func<int, int> pick)
    {
        return ObstaclePatternResolver.Resolve(patterns, pick);
    }
}
