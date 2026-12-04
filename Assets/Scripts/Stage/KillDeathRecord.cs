/// <summary>
/// 플레이어별 사망·암살 횟수를 스테이지 재시도 동안 누적하고 암살을 판정한다 (D-015, Game_Design §4 사망과 암살 기록).
/// 플레이어 번호는 0(Player1)·1(Player2)이다.
/// 암살: 한 플레이어만 분리한 뒤 정해진 시간 안에 상대가 직접 이동하지 않은 채 사망하면 분리한 플레이어의 암살을 올린다.
/// 분리한 플레이어가 같은 시도에서 함께 사망하면 암살이 아니다(분리한 플레이어는 살아 있어야 한다, D-016).
/// 분리한 플레이어는 먼저 누른 한 명이고, 두 플레이어의 분리 시각이 같으면 분리한 플레이어가 없다 (D-019).
/// </summary>
public class KillDeathRecord
{
    public const int PLAYER_COUNT = 2;

    private readonly int[] deaths = new int[PLAYER_COUNT];
    private readonly int[] kills = new int[PLAYER_COUNT];
    private readonly bool[] diedThisAttempt = new bool[PLAYER_COUNT];

    // 암살 후보: 분리한 플레이어와 분리 시각. 상대가 직접 이동하거나 두 플레이어의 분리 시각이 같으면 지운다.
    private int? splitter;
    private float splitTime;

    // 이번 시도에서 암살을 받은 플레이어. 같은 프레임의 사망은 어느 순서로든 기록되므로, 나중에 그 플레이어가 사망하면 되돌린다.
    private int? killAwardedTo;

    public KillDeathRecord(float assassinationWindowSeconds)
    {
        AssassinationWindowSeconds = assassinationWindowSeconds;
    }

    /// <summary>분리 뒤 이 시간(초) 안의 상대 사망을 암살로 본다. 플레이 중에 바꾸면 다음 사망 판정부터 적용한다.</summary>
    public float AssassinationWindowSeconds { get; set; }

    public int GetDeaths(int player) => deaths[player];
    public int GetKills(int player) => kills[player];

    /// <summary>지금 횟수 (온라인 호스트가 게스트에 보낸다, S-601).</summary>
    public KillDeathSnapshot Snapshot()
    {
        return new KillDeathSnapshot(deaths[0], kills[0], deaths[1], kills[1]);
    }

    /// <summary>게스트: 호스트가 보낸 횟수를 그대로 쓴다. 게스트는 사망·암살을 판정하지 않는다 (S-601).</summary>
    public void Apply(KillDeathSnapshot snapshot)
    {
        deaths[0] = snapshot.Player1Deaths;
        kills[0] = snapshot.Player1Kills;
        deaths[1] = snapshot.Player2Deaths;
        kills[1] = snapshot.Player2Kills;
    }

    /// <summary>
    /// 한 판정 시각의 분리·이동 결과(<see cref="CoopLanes.Step"/>)를 반영한다. 나중에 누른 분리는 CoopLanes가 무시해 여기에 오지 않는다.
    /// </summary>
    public void RecordStep(float time, CoopStepResult step)
    {
        if (step.Player1Split || step.Player2Split)
        {
            // 두 플레이어의 분리 시각이 같으면 분리한 플레이어가 없어 암살로 기록하지 않는다. 한 기기의 공용 분리 키가 이 경우다 (D-019).
            splitter = step.Player1Split && step.Player2Split ? (int?)null : step.Player1Split ? 0 : 1;
            splitTime = time;
            return;
        }

        // 상대가 직접 이동해 레일이 바뀌었으면 이후 사망은 암살이 아니다. 쿨타임으로 무시된 입력은 이동이 아니다.
        if (splitter is int s && step.HasMoved(Opponent(s))) splitter = null;
    }

    /// <summary>
    /// 플레이어의 사망을 기록한다. 이번 시도에서 이미 사망했으면 무시하고 false를 반환한다.
    /// </summary>
    public bool RecordDeath(float time, int player)
    {
        if (diedThisAttempt[player]) return false;

        diedThisAttempt[player] = true;
        deaths[player]++;

        if (killAwardedTo == player)
        {
            kills[player]--;
            killAwardedTo = null;
        }

        if (splitter is int s && s != player && !diedThisAttempt[s] && time - splitTime <= AssassinationWindowSeconds)
        {
            kills[s]++;
            killAwardedTo = s;
        }

        return true;
    }

    /// <summary>
    /// 다음 시도를 시작한다. 재시도는 횟수를 이어서 누적하고, 클리어 뒤에는 resetCounts로 0부터 시작한다.
    /// </summary>
    public void StartNextAttempt(bool resetCounts)
    {
        splitter = null;
        killAwardedTo = null;
        for (int i = 0; i < PLAYER_COUNT; i++)
        {
            diedThisAttempt[i] = false;
            if (!resetCounts) continue;

            deaths[i] = 0;
            kills[i] = 0;
        }
    }

    private static int Opponent(int player)
    {
        return 1 - player;
    }
}

/// <summary>두 플레이어의 사망·암살 횟수 (S-601). 온라인에서 호스트가 판정한 기록을 게스트에 보낼 때 쓴다.</summary>
public readonly struct KillDeathSnapshot : System.IEquatable<KillDeathSnapshot>
{
    public readonly int Player1Deaths;
    public readonly int Player1Kills;
    public readonly int Player2Deaths;
    public readonly int Player2Kills;

    public KillDeathSnapshot(int player1Deaths, int player1Kills, int player2Deaths, int player2Kills)
    {
        Player1Deaths = player1Deaths;
        Player1Kills = player1Kills;
        Player2Deaths = player2Deaths;
        Player2Kills = player2Kills;
    }

    public bool Equals(KillDeathSnapshot other)
    {
        return Player1Deaths == other.Player1Deaths && Player1Kills == other.Player1Kills
            && Player2Deaths == other.Player2Deaths && Player2Kills == other.Player2Kills;
    }

    public override bool Equals(object obj) => obj is KillDeathSnapshot other && Equals(other);

    public override int GetHashCode() => (((Player1Deaths * 397) ^ Player1Kills) * 397 ^ Player2Deaths) * 397 ^ Player2Kills;

    /// <summary>테스트 실패 메시지·디버그용 표기(사망/암살). 자동 테스트 STATE 줄은 이 값에 기대지 않고 <c>AutoTestStateLine.Record</c>가 만든다.</summary>
    public override string ToString() => $"p1={Player1Deaths}/{Player1Kills} p2={Player2Deaths}/{Player2Kills}";
}
