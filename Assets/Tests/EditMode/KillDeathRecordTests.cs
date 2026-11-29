using NUnit.Framework;

/// <summary>
/// 사망·암살 누적·초기화와 실시간 암살 판정 (S-602, D-015). 플레이어 번호는 0(Player1)·1(Player2)이다.
/// </summary>
public class KillDeathRecordTests
{
    private const float WINDOW = 0.5f;

    private static readonly CoopStepResult Player1Split = new CoopStepResult(false, false, true, false);
    private static readonly CoopStepResult Player2Split = new CoopStepResult(false, false, false, true);
    private static readonly CoopStepResult BothSplit = new CoopStepResult(false, false, true, true);
    private static readonly CoopStepResult Player1Moved = new CoopStepResult(true, false, false, false);
    private static readonly CoopStepResult Player2Moved = new CoopStepResult(false, true, false, false);
    private static readonly CoopStepResult NoChange = default;

    private static void AssertCounts(KillDeathRecord record, int deaths1, int kills1, int deaths2, int kills2)
    {
        Assert.AreEqual(deaths1, record.GetDeaths(0), "Player1 사망");
        Assert.AreEqual(kills1, record.GetKills(0), "Player1 암살");
        Assert.AreEqual(deaths2, record.GetDeaths(1), "Player2 사망");
        Assert.AreEqual(kills2, record.GetKills(1), "Player2 암살");
    }

    [Test]
    public void StartsAtZero()
    {
        AssertCounts(new KillDeathRecord(WINDOW), 0, 0, 0, 0);
    }

    [Test]
    public void Death_CountsOnlyThatPlayer()
    {
        var record = new KillDeathRecord(WINDOW);

        Assert.IsTrue(record.RecordDeath(1f, 1));

        AssertCounts(record, 0, 0, 1, 0);
    }

    [Test]
    public void Death_BothPlayersInSameAttempt_CountsEach()
    {
        // 합체 중 충돌이면 두 플레이어가 함께 사망한다.
        var record = new KillDeathRecord(WINDOW);

        record.RecordDeath(1f, 0);
        record.RecordDeath(1f, 1);

        AssertCounts(record, 1, 0, 1, 0);
    }

    [Test]
    public void Death_SamePlayerTwiceInOneAttempt_CountsOnce()
    {
        var record = new KillDeathRecord(WINDOW);
        record.RecordDeath(1f, 0);

        Assert.IsFalse(record.RecordDeath(1f, 0));

        AssertCounts(record, 1, 0, 0, 0);
    }

    [Test]
    public void Retry_AccumulatesCounts()
    {
        var record = new KillDeathRecord(WINDOW);
        record.RecordDeath(1f, 0);

        record.StartNextAttempt(false);
        record.RecordDeath(2f, 0);

        AssertCounts(record, 2, 0, 0, 0);
    }

    [Test]
    public void StartAfterClear_ResetsCounts()
    {
        var record = new KillDeathRecord(WINDOW);
        record.RecordStep(0f, Player1Split);
        record.RecordDeath(0.1f, 1);
        AssertCounts(record, 0, 1, 1, 0);

        record.StartNextAttempt(true);

        AssertCounts(record, 0, 0, 0, 0);
    }

    [Test]
    public void Assassination_OnePlayerSplitThenOpponentDiesWithinWindow()
    {
        var record = new KillDeathRecord(WINDOW);
        record.RecordStep(1f, Player1Split);
        record.RecordStep(1.1f, NoChange);

        record.RecordDeath(1f + WINDOW, 1);

        AssertCounts(record, 0, 1, 1, 0);
    }

    [Test]
    public void Assassination_Player2Split_CountsForPlayer2()
    {
        var record = new KillDeathRecord(WINDOW);
        record.RecordStep(1f, Player2Split);

        record.RecordDeath(1.2f, 0);

        AssertCounts(record, 1, 0, 0, 1);
    }

    [Test]
    public void NoAssassination_AfterWindow()
    {
        var record = new KillDeathRecord(WINDOW);
        record.RecordStep(1f, Player1Split);

        record.RecordDeath(1f + WINDOW + 0.01f, 1);

        AssertCounts(record, 0, 0, 1, 0);
    }

    [Test]
    public void NoAssassination_WhenOpponentMovedAfterSplit()
    {
        // 상대가 직접 이동해 피하려다 사망하면 암살이 아니다.
        var record = new KillDeathRecord(WINDOW);
        record.RecordStep(1f, Player1Split);
        record.RecordStep(1.2f, Player2Moved);

        record.RecordDeath(1.3f, 1);

        AssertCounts(record, 0, 0, 1, 0);
    }

    [Test]
    public void Assassination_WhenOpponentMoveIgnoredByCooldown()
    {
        // 쿨타임으로 무시된 이동 입력은 CoopLanes가 이동으로 보고하지 않는다(레일이 바뀌지 않음).
        var lanes = new CoopLanes(1, 2);
        var record = new KillDeathRecord(WINDOW);
        lanes.Step(0f, 0, -1, false, false, 0.2f);
        Assert.IsTrue(lanes.IsMerged);

        record.RecordStep(1f, lanes.Step(1f, 0, 0, true, false, 0.2f));
        record.RecordStep(1.1f, lanes.Step(1.1f, 0, 1, false, false, 0.2f));
        Assert.AreEqual(CoopLanes.CENTER_LANE, lanes.Player2Lane, "분리 직후 쿨타임으로 이동 입력이 무시된다");

        record.RecordDeath(1.2f, 1);

        AssertCounts(record, 0, 1, 1, 0);
    }

    [Test]
    public void Assassination_WhenOnlySplitterMoved()
    {
        var record = new KillDeathRecord(WINDOW);
        record.RecordStep(1f, Player1Split);
        record.RecordStep(1.2f, Player1Moved);

        record.RecordDeath(1.3f, 1);

        AssertCounts(record, 0, 1, 1, 0);
    }

    [Test]
    public void NoAssassination_WhenBothSplitInSameFrame()
    {
        // 한 기기의 공용 분리 키는 두 플레이어의 동시 분리다.
        var record = new KillDeathRecord(WINDOW);
        record.RecordStep(1f, BothSplit);

        record.RecordDeath(1.1f, 1);

        AssertCounts(record, 0, 0, 1, 0);
    }

    [Test]
    public void NoAssassination_WhenSplitterDies()
    {
        var record = new KillDeathRecord(WINDOW);
        record.RecordStep(1f, Player1Split);

        record.RecordDeath(1.1f, 0);

        AssertCounts(record, 1, 0, 0, 0);
    }

    [Test]
    public void NoAssassination_WhenSplitterDiesInSameCollision_OpponentRecordedFirst()
    {
        // 분리한 플레이어는 살아 있어야 한다 (D-016). 같은 프레임의 사망 기록 순서와 관계없다.
        var record = new KillDeathRecord(WINDOW);
        record.RecordStep(1f, Player1Split);

        record.RecordDeath(1.2f, 1);
        record.RecordDeath(1.2f, 0);

        AssertCounts(record, 1, 0, 1, 0);
    }

    [Test]
    public void NoAssassination_WhenSplitterDiesInSameCollision_SplitterRecordedFirst()
    {
        var record = new KillDeathRecord(WINDOW);
        record.RecordStep(1f, Player2Split);

        record.RecordDeath(1.2f, 1);
        record.RecordDeath(1.2f, 0);

        AssertCounts(record, 1, 0, 1, 0);
    }

    [Test]
    public void EarlierAttemptKill_IsKeptWhenSplitterDiesLater()
    {
        // 이전 시도에서 얻은 암살은 다음 시도의 사망으로 되돌리지 않는다.
        var record = new KillDeathRecord(WINDOW);
        record.RecordStep(1f, Player1Split);
        record.RecordDeath(1.2f, 1);

        record.StartNextAttempt(false);
        record.RecordDeath(5f, 0);

        AssertCounts(record, 1, 1, 1, 0);
    }

    [Test]
    public void NoAssassination_ForSplitInPreviousAttempt()
    {
        var record = new KillDeathRecord(WINDOW);
        record.RecordStep(1f, Player1Split);
        record.RecordDeath(1.1f, 0);

        record.StartNextAttempt(false);
        record.RecordDeath(1.2f, 1);

        AssertCounts(record, 1, 0, 1, 0);
    }

    [Test]
    public void WindowChange_AppliesToNextDeath()
    {
        var record = new KillDeathRecord(WINDOW);
        record.RecordStep(1f, Player1Split);

        record.AssassinationWindowSeconds = 1f;
        record.RecordDeath(1.8f, 1);

        AssertCounts(record, 0, 1, 1, 0);
    }

    [Test]
    public void LaterSplit_ReplacesEarlierSplitter()
    {
        var record = new KillDeathRecord(WINDOW);
        record.RecordStep(1f, Player1Split);
        record.RecordStep(1.2f, Player2Split);

        record.RecordDeath(1.3f, 0);

        AssertCounts(record, 1, 0, 0, 1);
    }
}
