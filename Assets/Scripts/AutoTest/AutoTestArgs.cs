using System;
using System.Collections.Generic;
using System.IO;

/// <summary>2PC 자동 테스트 모드에서 이 PC가 맡는 역할 (S-801).</summary>
public enum AutoTestRole
{
    Host,
    Guest
}

/// <summary>
/// 실행 인자에서 자동 테스트 모드 설정을 읽는다 (S-801).
/// 개발 빌드에서만 켜고, 인자 이름은 대소문자까지 같아야 한다. 하나라도 잘못되면 경고만 남기고 켜지 않는다.
/// 자동 테스트 인자가 하나도 없으면 경고 없이 꺼진 상태다.
/// </summary>
public sealed class AutoTestArgs
{
    public const string SCENARIO_ARG = "-autotest";
    public const string ROLE_ARG = "-autotestRole";
    public const string PEER_ARG = "-autotestPeer";

    private static readonly string[] ARG_NAMES = { SCENARIO_ARG, ROLE_ARG, PEER_ARG };

    private readonly List<string> warnings = new List<string>();

    private AutoTestArgs()
    {
    }

    public bool Enabled { get; private set; }
    public string Scenario { get; private set; }
    public AutoTestRole Role { get; private set; }
    public string Peer { get; private set; }
    public IReadOnlyList<string> Warnings => warnings;

    public static AutoTestArgs Parse(IReadOnlyList<string> args, bool isDevelopmentBuild)
    {
        var result = new AutoTestArgs();
        var values = new Dictionary<string, string>();
        bool valid = true;

        for (int i = 0; i < args.Count; i++)
        {
            string name = FindArgName(args[i]);
            if (name == null)
                continue;

            if (args[i] != name)
            {
                result.warnings.Add($"인자 '{args[i]}'의 대소문자가 '{name}'과 다릅니다.");
                valid = false;
            }

            if (i + 1 >= args.Count || FindArgName(args[i + 1]) != null)
            {
                result.warnings.Add($"인자 '{name}' 뒤에 값이 없습니다.");
                valid = false;
                continue;
            }

            if (values.ContainsKey(name))
            {
                result.warnings.Add($"인자 '{name}'이 두 번 있습니다.");
                valid = false;
            }

            values[name] = args[++i];
        }

        if (values.Count == 0 && valid)
            return result;

        if (!isDevelopmentBuild)
        {
            result.warnings.Add("개발 빌드가 아니라 자동 테스트 모드를 켜지 않습니다.");
            return result;
        }

        foreach (string name in ARG_NAMES)
        {
            if (!values.ContainsKey(name))
            {
                result.warnings.Add($"인자 '{name}'이 없습니다.");
                valid = false;
            }
        }

        if (values.TryGetValue(SCENARIO_ARG, out string scenario))
        {
            if (!IsScenarioName(scenario))
            {
                result.warnings.Add($"시나리오 이름 '{scenario}'에 쓸 수 없는 문자가 있습니다.");
                valid = false;
            }

            result.Scenario = scenario;
        }

        if (values.TryGetValue(ROLE_ARG, out string role))
        {
            if (role == "host")
            {
                result.Role = AutoTestRole.Host;
            }
            else if (role == "guest")
            {
                result.Role = AutoTestRole.Guest;
            }
            else
            {
                result.warnings.Add($"역할 '{role}'은 host 또는 guest여야 합니다.");
                valid = false;
            }
        }

        if (values.TryGetValue(PEER_ARG, out string peer))
        {
            if (string.IsNullOrWhiteSpace(peer))
            {
                result.warnings.Add("상대 Steam 친구 이름이 비어 있습니다.");
                valid = false;
            }

            result.Peer = peer;
        }

        result.Enabled = valid;
        return result;
    }

    private static string FindArgName(string arg)
    {
        foreach (string name in ARG_NAMES)
        {
            if (string.Equals(arg, name, StringComparison.OrdinalIgnoreCase))
                return name;
        }

        return null;
    }

    private static bool IsScenarioName(string scenario)
    {
        return !string.IsNullOrWhiteSpace(scenario) &&
               scenario.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
               scenario != "." && scenario != "..";
    }
}
