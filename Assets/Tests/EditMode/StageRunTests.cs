using NUnit.Framework;

/// <summary>
/// 진행·게임 오버·클리어 상태 전이 (S-302), 클리어 판정과 화면 표시 분리 (S-306).
/// </summary>
public class StageRunTests
{
    private const float TARGET = 100f;

    [Test]
    public void StartsPlayingAtZeroDistance()
    {
        var run = new StageRun(TARGET);

        Assert.AreEqual(StageState.Playing, run.State);
        Assert.AreEqual(0f, run.Distance);
        Assert.IsTrue(run.IsPlaying);
    }

    [Test]
    public void SetTargetDistance_ClearsAtNewTarget()
    {
        // 무작위 모드는 클리어 지점이 정해지기 전까지 목표 거리를 무한대로 둔다 (S-502).
        var run = new StageRun(float.PositiveInfinity);
        run.Advance(500f);
        Assert.IsTrue(run.IsPlaying);

        run.SetTargetDistance(510f);
        run.Advance(9f);
        Assert.IsTrue(run.IsPlaying);
        run.Advance(1f);

        Assert.AreEqual(StageState.Clearing, run.State);
    }

    [Test]
    public void Collision_CausesSharedGameOver()
    {
        var run = new StageRun(TARGET);

        Assert.IsTrue(run.ReportCollision(0f));

        Assert.AreEqual(StageState.GameOver, run.State);
        Assert.IsFalse(run.IsPlaying);
    }

    [Test]
    public void SecondCollision_IsIgnored()
    {
        var run = new StageRun(TARGET);
        run.ReportCollision(0f);

        // 두 플레이어가 함께 부딪혀도 게임 오버는 한 번이다.
        Assert.IsFalse(run.ReportCollision(0f));
        Assert.AreEqual(StageState.GameOver, run.State);
    }

    [Test]
    public void GameOver_IgnoresAdvance()
    {
        var run = new StageRun(TARGET);
        run.Advance(10f);
        run.ReportCollision(0f);

        run.Advance(TARGET);

        Assert.AreEqual(10f, run.Distance);
        Assert.AreEqual(StageState.GameOver, run.State);
    }

    [Test]
    public void IsPlaying_OnlyBeforeGameOverOrClear()
    {
        // StageController는 IsPlaying인 동안만 진행 거리를 늘린다. 게임 오버와 클리어 화면에서는 이동·분리 입력도 멈춘다.
        var run = new StageRun(TARGET);
        Assert.IsTrue(run.IsPlaying);

        run.ReportCollision(0f);
        Assert.IsFalse(run.IsPlaying, "게임 오버");

        run.Restart();
        Assert.IsTrue(run.IsPlaying);

        run.Advance(TARGET);
        Assert.IsFalse(run.IsPlaying, "클리어 확정");
    }

    [Test]
    public void ReachingTargetDistance_ConfirmsClear_BeforeShowingIt()
    {
        var run = new StageRun(TARGET);

        run.Advance(TARGET - 1f);
        Assert.AreEqual(StageState.Playing, run.State);

        run.Advance(1f);
        Assert.AreEqual(StageState.Clearing, run.State, "판정한 순간 클리어가 확정되고 화면 표시를 기다린다 (D-017)");
        Assert.IsFalse(run.IsPlaying);
    }

    [Test]
    public void ShowClear_OnlyWhileClearing()
    {
        var run = new StageRun(TARGET);
        Assert.IsFalse(run.ShowClear(), "진행 중");

        run.Advance(TARGET);
        Assert.IsTrue(run.ShowClear());
        Assert.AreEqual(StageState.Cleared, run.State);
        Assert.IsFalse(run.ShowClear(), "이미 띄움");

        var gameOver = new StageRun(TARGET);
        gameOver.ReportCollision(0f);
        Assert.IsFalse(gameOver.ShowClear(), "게임 오버");
        Assert.AreEqual(StageState.GameOver, gameOver.State);
    }

    [Test]
    public void Collision_WhileClearing_IsIgnored()
    {
        // 판정 뒤 화면 표시 전의 충돌은 게임 오버·사망이 아니다 (D-017).
        var run = new StageRun(TARGET);
        run.Advance(TARGET);

        Assert.IsFalse(run.CountsAsDeath(1f));
        Assert.IsFalse(run.ReportCollision(1f));
        Assert.AreEqual(StageState.Clearing, run.State);
    }

    [Test]
    public void Collision_AfterClear_IsIgnored()
    {
        var run = new StageRun(TARGET);
        run.Advance(TARGET);
        run.ShowClear();

        Assert.IsFalse(run.ReportCollision(0f));
        Assert.AreEqual(StageState.Cleared, run.State);
    }

    [Test]
    public void Restart_FromGameOver_ResetsToStart()
    {
        var run = new StageRun(TARGET);
        run.Advance(30f);
        run.ReportCollision(0f);

        Assert.IsTrue(run.Restart());

        Assert.AreEqual(StageState.Playing, run.State);
        Assert.AreEqual(0f, run.Distance);
    }

    [Test]
    public void Restart_FromClear_ResetsToStart()
    {
        var run = new StageRun(TARGET);
        run.Advance(TARGET);
        run.ShowClear();

        Assert.IsTrue(run.Restart());

        Assert.AreEqual(StageState.Playing, run.State);
        Assert.AreEqual(0f, run.Distance);
    }

    [Test]
    public void Restart_WhileClearing_IsIgnored()
    {
        // 클리어 화면을 띄우기 전의 재시도는 무시한다 (D-017).
        var run = new StageRun(TARGET);
        run.Advance(TARGET);

        Assert.IsFalse(run.Restart());
        Assert.AreEqual(StageState.Clearing, run.State);
        Assert.AreEqual(TARGET, run.Distance);
    }

    [Test]
    public void ConfirmClear_WhilePlaying_ConfirmsRegardlessOfDistance()
    {
        // 게스트는 호스트가 확정한 클리어를 거리와 관계없이 따른다 (S-402).
        var run = new StageRun(TARGET);
        run.Advance(30f);

        Assert.IsTrue(run.ConfirmClear());
        Assert.AreEqual(StageState.Clearing, run.State);
        Assert.IsFalse(run.ReportCollision(1f), "확정 뒤 충돌은 무시");
        Assert.IsTrue(run.ShowClear());
    }

    [TestCase(StageState.GameOver)]
    [TestCase(StageState.Clearing)]
    [TestCase(StageState.Cleared)]
    public void ConfirmClear_WhenNotPlaying_IsIgnored(StageState state)
    {
        var run = new StageRun(TARGET);
        if (state == StageState.GameOver) run.ReportCollision(1f);
        else run.Advance(TARGET);
        if (state == StageState.Cleared) run.ShowClear();

        Assert.IsFalse(run.ConfirmClear());
        Assert.AreEqual(state, run.State);
    }

    [TestCase(StageState.Playing)]
    [TestCase(StageState.Clearing)]
    [TestCase(StageState.GameOver)]
    [TestCase(StageState.Cleared)]
    public void Reset_FromAnyState_StartsOver(StageState state)
    {
        // 온라인 시도는 호스트가 정하므로 이전 시도가 끝나지 않았어도 처음 상태로 되돌린다 (S-402).
        var run = new StageRun(TARGET);
        if (state == StageState.Playing || state == StageState.GameOver) run.Advance(30f);
        else run.Advance(TARGET);
        if (state == StageState.GameOver) run.ReportCollision(1f);
        if (state == StageState.Cleared) run.ShowClear();
        Assert.AreEqual(state, run.State);

        run.Reset();

        Assert.AreEqual(StageState.Playing, run.State);
        Assert.AreEqual(0f, run.Distance);
        Assert.IsTrue(run.ReportCollision(2f), "다시 충돌을 받는다");
    }

    [Test]
    public void Restart_WhilePlaying_IsIgnored()
    {
        var run = new StageRun(TARGET);
        run.Advance(30f);

        Assert.IsFalse(run.Restart());
        Assert.AreEqual(30f, run.Distance);
    }

    [Test]
    public void CountsAsDeath_WhilePlaying()
    {
        var run = new StageRun(TARGET);

        Assert.IsTrue(run.CountsAsDeath(1f));
    }

    [Test]
    public void CountsAsDeath_OnlyInGameOverPhysicsStep()
    {
        // 게임 오버가 된 물리 단계의 충돌만 사망으로 센다. 같은 렌더 프레임의 다음 물리 단계는 세지 않는다 (D-015).
        var run = new StageRun(TARGET);
        run.ReportCollision(1f);

        Assert.IsTrue(run.CountsAsDeath(1f));
        Assert.IsFalse(run.CountsAsDeath(1.02f));
    }

    [Test]
    public void CountsAsDeath_FalseAfterClear()
    {
        var run = new StageRun(TARGET);
        run.Advance(TARGET);

        Assert.IsFalse(run.CountsAsDeath(1f));
    }

    [Test]
    public void CountsAsDeath_RestartForgetsGameOverStep()
    {
        var run = new StageRun(TARGET);
        run.ReportCollision(1f);
        run.Restart();
        run.Advance(TARGET);

        Assert.IsFalse(run.CountsAsDeath(1f));
    }
}
