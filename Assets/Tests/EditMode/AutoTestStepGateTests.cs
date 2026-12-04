using System;
using NUnit.Framework;

/// <summary>
/// 자동 테스트 단계 판정 (S-801): 제한 시간과, 중단 → 완료 → 시간 초과 순서 (S-802).
/// </summary>
public class AutoTestStepGateTests
{
    private static readonly Func<bool> NOT_DONE = () => false;
    private static readonly Func<bool> DONE = () => true;

    [Test]
    public void BeforeBegin_NotTimedOut()
    {
        Assert.AreEqual(AutoTestStepVerdict.Waiting, new AutoTestStepGate().Check(1000, false, NOT_DONE));
    }

    [Test]
    public void JustBeforeDeadline_Waiting()
    {
        var gate = new AutoTestStepGate();
        gate.Begin(10, 5);

        Assert.AreEqual(AutoTestStepVerdict.Waiting, gate.Check(14.999, false, NOT_DONE));
    }

    [Test]
    public void AtOrAfterDeadline_TimedOut()
    {
        var gate = new AutoTestStepGate();
        gate.Begin(10, 5);

        Assert.AreEqual(AutoTestStepVerdict.TimedOut, gate.Check(15, false, NOT_DONE));
        Assert.AreEqual(AutoTestStepVerdict.TimedOut, gate.Check(20, false, NOT_DONE));
    }

    [Test]
    public void NewStep_RestartsDeadline()
    {
        var gate = new AutoTestStepGate();
        gate.Begin(10, 5);
        gate.Begin(14, 5);

        Assert.AreEqual(AutoTestStepVerdict.Waiting, gate.Check(18.9, false, NOT_DONE));
        Assert.AreEqual(AutoTestStepVerdict.TimedOut, gate.Check(19, false, NOT_DONE));
    }

    [TestCase(0)]
    [TestCase(-1)]
    [TestCase(double.NaN)]
    public void NonPositiveTimeout_Throws(double timeout)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new AutoTestStepGate().Begin(0, timeout));
    }

    [Test]
    public void InfiniteTimeout_NeverTimesOut()
    {
        // 지연 단계는 시간 초과 없이 기다린다.
        var gate = new AutoTestStepGate();
        gate.Begin(10, double.PositiveInfinity);

        Assert.AreEqual(AutoTestStepVerdict.Waiting, gate.Check(1e9, false, NOT_DONE));
    }

    [Test]
    public void Done_BeforeDeadline()
    {
        var gate = new AutoTestStepGate();
        gate.Begin(10, 5);

        Assert.AreEqual(AutoTestStepVerdict.Done, gate.Check(11, false, DONE));
    }

    [Test]
    public void Done_WinsOverTimeout()
    {
        var gate = new AutoTestStepGate();
        gate.Begin(10, 5);

        Assert.AreEqual(AutoTestStepVerdict.Done, gate.Check(20, false, DONE), "마지막 확인에서 완료됐으면 완료다");
    }

    [Test]
    public void Aborted_WinsOverDone()
    {
        // S-802: 클리어 확정 중 끊기면 같은 호출에서 클리어가 되고 끊김도 기록된다. PASS가 아니라 끊김 경로다.
        var gate = new AutoTestStepGate();
        gate.Begin(10, 5);

        Assert.AreEqual(AutoTestStepVerdict.Aborted, gate.Check(11, true, DONE));
    }

    [Test]
    public void Aborted_WinsOverTimeout_WithoutCallingDone()
    {
        var gate = new AutoTestStepGate();
        gate.Begin(10, 5);
        bool called = false;

        Assert.AreEqual(AutoTestStepVerdict.Aborted, gate.Check(20, true, () => called = true));
        Assert.IsFalse(called, "중단이면 완료 조건(입력 넣기 포함)을 부르지 않는다");
    }
}
