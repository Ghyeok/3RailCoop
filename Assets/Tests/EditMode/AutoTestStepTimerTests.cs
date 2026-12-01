using System;
using NUnit.Framework;

/// <summary>
/// 자동 테스트 단계 시간 제한 판정 (S-801).
/// </summary>
public class AutoTestStepTimerTests
{
    [Test]
    public void BeforeBegin_NotTimedOut()
    {
        var timer = new AutoTestStepTimer();

        Assert.IsNull(timer.Step);
        Assert.IsFalse(timer.IsTimedOut(1000));
    }

    [Test]
    public void JustBeforeDeadline_NotTimedOut()
    {
        var timer = new AutoTestStepTimer();
        timer.Begin("join", 10, 5);

        Assert.AreEqual("join", timer.Step);
        Assert.IsFalse(timer.IsTimedOut(14.999));
    }

    [Test]
    public void AtOrAfterDeadline_TimedOut()
    {
        var timer = new AutoTestStepTimer();
        timer.Begin("join", 10, 5);

        Assert.IsTrue(timer.IsTimedOut(15));
        Assert.IsTrue(timer.IsTimedOut(20));
    }

    [Test]
    public void NewStep_RestartsDeadline()
    {
        var timer = new AutoTestStepTimer();
        timer.Begin("join", 10, 5);
        timer.Begin("ready", 14, 5);

        Assert.AreEqual("ready", timer.Step);
        Assert.IsFalse(timer.IsTimedOut(18.9));
        Assert.IsTrue(timer.IsTimedOut(19));
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void NonPositiveTimeout_Throws(double timeout)
    {
        var timer = new AutoTestStepTimer();

        Assert.Throws<ArgumentOutOfRangeException>(() => timer.Begin("join", 0, timeout));
    }

    [Test]
    public void EmptyStep_Throws()
    {
        Assert.Throws<ArgumentException>(() => new AutoTestStepTimer().Begin("", 0, 1));
    }
}
