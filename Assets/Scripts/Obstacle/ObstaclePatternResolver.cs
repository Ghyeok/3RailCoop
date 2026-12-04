using System;
using System.Collections.Generic;

/// <summary>
/// 패턴 목록에서 잘못된 패턴(빈 참조, 유효하지 않은 사이클)을 같은 목록의 유효한 패턴으로 대체할 자리를 정한다 (D-009).
/// </summary>
public static class ObstaclePatternResolver
{
    public const int NO_REPLACEMENT = -1;

    /// <summary>
    /// 패턴이 유효한지 확인한다. 빈 참조(null)나 유효하지 않은 사이클이 있으면 false.
    /// </summary>
    public static bool IsValid(IReadOnlyList<int> cycles)
    {
        return cycles != null && FindInvalidCycle(cycles) == null;
    }

    /// <summary>처음 걸린 유효하지 않은 사이클. 모두 유효하면 null이다. cycles는 null이 아니어야 한다.</summary>
    private static int? FindInvalidCycle(IReadOnlyList<int> cycles)
    {
        foreach (int cycle in cycles)
        {
            if (!ObstacleCycle.IsValid(cycle)) return cycle;
        }

        return null;
    }

    /// <summary>
    /// 장애물 패턴으로 쓸 수 없으면(빈 참조, 유효하지 않은 사이클, 장애물 없음) 이유를 돌려준다. 쓸 수 있으면 null이다.
    /// 고정 순서 모드는 장애물 없는 유효한 패턴도 그대로 쓰므로, 잘못된 자리(<see cref="IsValid"/>가 false)에만 부른다.
    /// </summary>
    public static PatternIssue? FindIssue(int index, IReadOnlyList<int> cycles, int replacement = NO_REPLACEMENT)
    {
        if (cycles == null) return new PatternIssue(index, PatternProblem.MissingReference, 0, replacement);
        if (FindInvalidCycle(cycles) is int invalidCycle) return new PatternIssue(index, PatternProblem.InvalidCycle, invalidCycle, replacement);
        if (!HasObstacle(cycles)) return new PatternIssue(index, PatternProblem.NoObstacle, 0, replacement);
        return null;
    }

    /// <summary>
    /// 각 자리에서 생성할 패턴의 인덱스를 돌려준다. 유효한 자리는 자기 인덱스, 잘못된 자리는
    /// 장애물이 하나 이상 있는 유효한 패턴 중 pickIndex(후보 수)로 고른 인덱스, 후보가 없으면 NO_REPLACEMENT다.
    /// </summary>
    public static int[] Resolve(IReadOnlyList<IReadOnlyList<int>> patterns, Func<int, int> pickIndex)
    {
        var candidates = new List<int>();
        for (int i = 0; i < patterns.Count; i++)
        {
            if (IsValid(patterns[i]) && HasObstacle(patterns[i])) candidates.Add(i);
        }

        var resolved = new int[patterns.Count];
        for (int i = 0; i < patterns.Count; i++)
        {
            if (IsValid(patterns[i])) resolved[i] = i;
            else if (candidates.Count == 0) resolved[i] = NO_REPLACEMENT;
            else resolved[i] = candidates[pickIndex(candidates.Count)];
        }

        return resolved;
    }

    /// <summary>
    /// 고정 순서 모드: 각 자리의 패턴을 <see cref="Resolve"/>로 정해 사이클을 이어 붙인다. 대체 불가 자리는 건너뛴다.
    /// 잘못된 자리는 자리 순서대로 issues에 더한다(대체 인덱스 또는 NO_REPLACEMENT 포함).
    /// </summary>
    public static List<int> ResolveCycles(IReadOnlyList<IReadOnlyList<int>> patterns, Func<int, int> pickIndex, List<PatternIssue> issues)
    {
        int[] resolved = Resolve(patterns, pickIndex);

        var cycles = new List<int>();
        for (int i = 0; i < resolved.Length; i++)
        {
            // Resolve는 IsValid가 false인 자리만 바꾼다. IsValid가 false면 빈 참조이거나 FindInvalidCycle이 값을 돌려주므로 FindIssue가 늘 이유를 돌려준다.
            if (resolved[i] != i) issues.Add(FindIssue(i, patterns[i], resolved[i]).Value);
            if (resolved[i] != NO_REPLACEMENT) cycles.AddRange(patterns[resolved[i]]);
        }

        return cycles;
    }

    /// <summary>
    /// 패턴에 장애물이 있는 사이클(0이 아닌 사이클)이 하나 이상 있는지 확인한다.
    /// </summary>
    public static bool HasObstacle(IReadOnlyList<int> cycles)
    {
        foreach (int cycle in cycles)
        {
            if (cycle != 0) return true;
        }

        return false;
    }
}

public enum PatternProblem
{
    /// <summary>빈 참조.</summary>
    MissingReference,

    /// <summary>유효하지 않은 사이클이 있다.</summary>
    InvalidCycle,

    /// <summary>유효하지만 장애물이 있는 사이클이 없다(무작위 후보에서만 문제다).</summary>
    NoObstacle
}

/// <summary>패턴 목록에서 쓰지 못한 패턴과 이유 (D-009, D-012). 스포너가 패턴 이름을 붙여 오류 로그를 남긴다.</summary>
public readonly struct PatternIssue
{
    /// <summary>고정 순서: 패턴 목록 자리, 무작위: 후보 목록 자리.</summary>
    public readonly int Index;
    public readonly PatternProblem Problem;

    /// <summary><see cref="PatternProblem.InvalidCycle"/>일 때 처음 걸린 사이클, 아니면 0.</summary>
    public readonly int InvalidCycle;

    /// <summary>고정 순서 모드에서 대신 쓸 패턴 자리. 대체할 패턴이 없거나 무작위 후보면 <see cref="ObstaclePatternResolver.NO_REPLACEMENT"/>다.</summary>
    public readonly int Replacement;

    public PatternIssue(int index, PatternProblem problem, int invalidCycle, int replacement)
    {
        Index = index;
        Problem = problem;
        InvalidCycle = invalidCycle;
        Replacement = replacement;
    }
}
