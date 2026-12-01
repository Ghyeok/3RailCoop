using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>시나리오의 입력 한 개. 시각은 시도 출발 시각부터 초 단위다 (S-801).</summary>
public readonly struct AutoTestInput
{
    public readonly float Time;
    public readonly CoopInput Input;

    /// <summary>이 입력을 넣을 시도 번호(1부터). null이면 모든 시도에 넣는다 (S-601).</summary>
    public readonly int? Attempt;

    public AutoTestInput(float time, CoopInput input, int? attempt = null)
    {
        Time = time;
        Input = input;
        Attempt = attempt;
    }
}

/// <summary>
/// 자동 테스트 시나리오(JSON)를 읽고 검증해 역할별 입력 시각표로 나눈다 (S-801).
/// 형식: { "name": "connect", "inputs": [ { "time": 1.5, "player": 1, "input": "Right", "attempt": 2 } ], "attempts": 2, "patternOrder": "random", "seed": 77 }.
/// player는 1·2, input은 Left·Right·Split이고, 시각은 시도마다 출발 시각부터 초 단위다. 호스트는 Player1, 게스트는 Player2 입력만 넣는다.
/// attempts(기본 1)는 게임 오버·클리어 뒤 호스트가 자동으로 재시도해 진행할 시도 수, patternOrder(fixed·random)와 seed는
/// 호스트의 패턴 순서와 첫 시도 시드(이후 시도는 1씩 더함)다. 둘 다 생략하면 씬 설정과 무작위 시드를 쓴다 (S-402).
/// 입력의 attempt(1부터 attempts까지)를 주면 그 시도에만 넣고, 생략하면 모든 시도에 넣는다 (S-601).
/// rounds(기본 1)는 인게임에 들어가는 횟수다. 한 판에서 attempts만큼 시도한 뒤 판이 남았으면 호스트가 대기방으로 돌아가고(Esc 경로),
/// 두 PC가 다시 준비해 같은 시도를 되풀이한다. 시도 번호와 시드는 판마다 처음부터다 (S-702).
/// </summary>
public sealed class AutoTestScenario
{
    public const int MAX_ATTEMPTS = 10;
    public const int MAX_ROUNDS = 5;

    // JSON에 seed가 없다는 뜻. JsonUtility는 없는 필드에 필드 초기값을 남긴다.
    private const long NO_SEED = long.MinValue;

    // 입력에 attempt가 없다는 뜻(모든 시도에 넣는다).
    private const int NO_ATTEMPT = int.MinValue;

    private readonly List<AutoTestInput> inputs;

    private AutoTestScenario(string name, List<AutoTestInput> inputs, int attempts, int rounds, ObstacleSpawner.PatternOrder? patternOrder, int? seed)
    {
        Name = name;
        this.inputs = inputs;
        Attempts = attempts;
        Rounds = rounds;
        PatternOrder = patternOrder;
        Seed = seed;
    }

    public string Name { get; }

    /// <summary>한 판에서 진행할 시도 수(1 이상).</summary>
    public int Attempts { get; }

    /// <summary>인게임에 들어가는 판 수(1 이상). 마지막 판의 마지막 시도가 끝나면 DONE이다 (S-702).</summary>
    public int Rounds { get; }

    /// <summary>호스트가 쓸 패턴 순서. null이면 씬 설정이다.</summary>
    public ObstacleSpawner.PatternOrder? PatternOrder { get; }

    /// <summary>호스트의 첫 시도 시드. null이면 무작위다.</summary>
    public int? Seed { get; }

    /// <summary>모든 입력. 시각 순서이고, 같은 시각은 파일 순서를 지킨다.</summary>
    public IReadOnlyList<AutoTestInput> Inputs => inputs;

    /// <summary>호스트는 Player1(1), 게스트는 Player2(2)를 맡는다.</summary>
    public static int PlayerOf(AutoTestRole role)
    {
        return role == AutoTestRole.Host ? 1 : 2;
    }

    /// <summary>역할이 맡은 플레이어의 입력만 시각 순서로 준다. 시도를 지정한 입력도 모두 포함한다.</summary>
    public IReadOnlyList<AutoTestInput> InputsFor(AutoTestRole role)
    {
        int playerIndex = PlayerOf(role) - 1;
        return inputs.Where(input => input.Input.Player == playerIndex).ToList();
    }

    /// <summary>역할이 맡은 플레이어가 그 시도에 넣을 입력(시도를 지정하지 않은 입력과 그 시도로 지정한 입력)을 시각 순서로 준다 (S-601).</summary>
    public IReadOnlyList<AutoTestInput> InputsFor(AutoTestRole role, int attempt)
    {
        int playerIndex = PlayerOf(role) - 1;
        return inputs.Where(input => input.Input.Player == playerIndex && (input.Attempt == null || input.Attempt == attempt)).ToList();
    }

    public static bool TryParse(string json, out AutoTestScenario scenario, out string error)
    {
        scenario = null;
        if (string.IsNullOrWhiteSpace(json))
        {
            error = "empty";
            return false;
        }

        ScenarioData data;
        try
        {
            data = JsonUtility.FromJson<ScenarioData>(json);
        }
        catch (ArgumentException)
        {
            error = "invalid-json";
            return false;
        }

        if (data == null || string.IsNullOrWhiteSpace(data.name))
        {
            error = "no-name";
            return false;
        }

        // 입력의 시도 번호를 attempts로 검사하므로 먼저 확인한다.
        if (data.attempts < 1 || data.attempts > MAX_ATTEMPTS)
        {
            error = $"attempts={data.attempts}";
            return false;
        }

        if (data.rounds < 1 || data.rounds > MAX_ROUNDS)
        {
            error = $"rounds={data.rounds}";
            return false;
        }

        var parsed = new List<AutoTestInput>();
        InputData[] items = data.inputs ?? Array.Empty<InputData>();
        for (int i = 0; i < items.Length; i++)
        {
            if (!TryParseInput(items[i], data.attempts, out AutoTestInput input, out string reason))
            {
                error = $"input[{i}] {reason}";
                return false;
            }

            parsed.Add(input);
        }

        ObstacleSpawner.PatternOrder? patternOrder;
        switch (data.patternOrder)
        {
            case null:
            case "":
                patternOrder = null;
                break;
            case "fixed":
                patternOrder = ObstacleSpawner.PatternOrder.Fixed;
                break;
            case "random":
                patternOrder = ObstacleSpawner.PatternOrder.Random;
                break;
            default:
                error = $"patternOrder={data.patternOrder}";
                return false;
        }

        int? seed = null;
        if (data.seed != NO_SEED)
        {
            if (data.seed < int.MinValue || data.seed > int.MaxValue)
            {
                error = $"seed={data.seed}";
                return false;
            }

            seed = (int)data.seed;
        }

        scenario = new AutoTestScenario(data.name, parsed.OrderBy(input => input.Time).ToList(), data.attempts, data.rounds, patternOrder, seed);
        error = null;
        return true;
    }

    private static bool TryParseInput(InputData item, int attempts, out AutoTestInput input, out string reason)
    {
        input = default;
        if (item == null)
        {
            reason = "missing";
            return false;
        }

        if (float.IsNaN(item.time))
        {
            // JSON에는 NaN이 없으므로 NaN은 time이 빠졌다는 뜻이다.
            reason = "no-time";
            return false;
        }

        if (float.IsInfinity(item.time) || item.time < 0f)
        {
            reason = $"time={item.time}";
            return false;
        }

        if (item.player != 1 && item.player != 2)
        {
            reason = $"player={item.player}";
            return false;
        }

        int? attempt = null;
        if (item.attempt != NO_ATTEMPT)
        {
            if (item.attempt < 1 || item.attempt > attempts)
            {
                reason = $"attempt={item.attempt}";
                return false;
            }

            attempt = item.attempt;
        }

        int playerIndex = item.player - 1;
        switch (item.input)
        {
            case "Left":
                input = new AutoTestInput(item.time, new CoopInput(playerIndex, -1, false), attempt);
                break;
            case "Right":
                input = new AutoTestInput(item.time, new CoopInput(playerIndex, 1, false), attempt);
                break;
            case "Split":
                input = new AutoTestInput(item.time, new CoopInput(playerIndex, 0, true), attempt);
                break;
            default:
                reason = $"input={item.input}";
                return false;
        }

        reason = null;
        return true;
    }

    [Serializable]
    private class ScenarioData
    {
        public string name;
        public InputData[] inputs = Array.Empty<InputData>();
        public int attempts = 1;
        public int rounds = 1;
        public string patternOrder;
        public long seed = NO_SEED;
    }

    [Serializable]
    private class InputData
    {
        public float time = float.NaN;
        public int player;
        public string input;
        public int attempt = NO_ATTEMPT;
    }
}
