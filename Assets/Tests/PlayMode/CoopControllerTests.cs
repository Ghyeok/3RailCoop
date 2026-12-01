using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>
/// CoopController 씬 통합: 전진 속도 통합과 시작 레일 검증 (S-203), 합체 확인 시간 (S-201), 로컬 입력의 전송 여유 0 (S-202).
/// </summary>
public class CoopControllerTests
{
    private const BindingFlags FIELD_FLAGS = BindingFlags.NonPublic | BindingFlags.Instance;

    private readonly List<Object> created = new List<Object>();

    [TearDown]
    public void TearDown()
    {
        foreach (Object o in created)
        {
            if (o != null) Object.Destroy(o);
        }

        created.Clear();
    }

    [UnityTest]
    public IEnumerator PlayersAndCamera_AdvanceAtSharedForwardSpeed()
    {
        CoopController controller = CreateController(-4f, 4f, out Transform player1, out Transform player2);
        SetField(controller, "forwardSpeed", 10f);

        var cameraObject = new GameObject("TestCamera");
        cameraObject.SetActive(false);
        created.Add(cameraObject);
        var camera = cameraObject.AddComponent<QuarterViewCameraController>();
        typeof(QuarterViewCameraController).GetField("movementMode", FIELD_FLAGS)
            .SetValue(camera, System.Enum.Parse(typeof(QuarterViewCameraController).GetNestedType("MovementMode", BindingFlags.NonPublic), "ConstantSpeed"));
        typeof(QuarterViewCameraController).GetField("forwardSource", FIELD_FLAGS).SetValue(camera, controller);

        controller.gameObject.SetActive(true);
        cameraObject.SetActive(true);

        // 활성화한 프레임에는 카메라 LateUpdate만 돌 수 있고, 코루틴은 Update와 LateUpdate 사이에 재개된다.
        // 그래서 다음 프레임부터, 두 컴포넌트가 모두 갱신된 프레임 끝에서 이동량을 잰다.
        yield return null;
        yield return new WaitForEndOfFrame();
        float player1Start = player1.position.z;
        float cameraStart = cameraObject.transform.position.z;
        yield return new WaitForSeconds(0.3f);
        yield return new WaitForEndOfFrame();

        float player1Delta = player1.position.z - player1Start;
        Assert.Greater(player1Delta, 0f);
        Assert.AreEqual(player1.position.z, player2.position.z, 0.0001f);
        Assert.AreEqual(player1Delta, cameraObject.transform.position.z - cameraStart, 0.0001f, "카메라도 같은 속도로 전진");
    }

    [UnityTest]
    public IEnumerator SwapWithinConfirmTime_DoesNotMerge()
    {
        // Player1은 1번(x=-4), Player2는 2번(x=0). 프레임 시간이 길어도 확인 시간 안에 들도록 확인 시간을 넉넉히 둔다.
        const float confirmSeconds = 1f;
        CoopController controller = CreateController(-4f, 0f, out Transform player1, out Transform player2);
        SetField(controller, "mergeConfirmSeconds", confirmSeconds);
        controller.gameObject.SetActive(true);
        yield return null;

        CoopLanes lanes = GetLanes(controller);
        StepNow(controller, new CoopInput(0, 1, false));
        yield return null;
        Assert.AreEqual(0f, player1.position.x, 0.0001f, "확인 중에도 들어간 레일에 보인다");
        Assert.AreEqual(0f, player2.position.x, 0.0001f);
        Assert.IsFalse(lanes.IsMerged);

        StepNow(controller, new CoopInput(1, -1, false));
        yield return new WaitForSeconds(confirmSeconds * 1.5f);

        Assert.IsFalse(lanes.IsMerged, "확인 시간 안에 상대가 떠나 합체하지 않는다");
        Assert.AreEqual(0f, player1.position.x, 0.0001f);
        Assert.AreEqual(-4f, player2.position.x, 0.0001f);
    }

    [UnityTest]
    public IEnumerator Merge_ConfirmedAfterConfirmTime()
    {
        const float confirmSeconds = 0.3f;
        CoopController controller = CreateController(-4f, 0f, out _, out _);
        SetField(controller, "mergeConfirmSeconds", confirmSeconds);
        controller.gameObject.SetActive(true);
        yield return null;

        CoopLanes lanes = GetLanes(controller);
        float mergeTime = Time.time + confirmSeconds;
        StepNow(controller, new CoopInput(0, 1, false));

        // 코루틴은 Update 뒤에 재개되므로, 매 프레임 컨트롤러가 그 프레임 시각으로 판정한 결과를 본다.
        // 확정 시각 바로 근처 프레임은 float 계산 정밀도에 따라 갈릴 수 있어 검사하지 않는다.
        const float boundaryTolerance = 0.001f;
        while (Time.time < mergeTime + boundaryTolerance)
        {
            if (Time.time < mergeTime - boundaryTolerance)
                Assert.IsFalse(lanes.IsMerged, $"확인 시간 전에는 합체하지 않는다 (남은 시간 {mergeTime - Time.time:0.000}초)");
            yield return null;
        }

        Assert.IsTrue(lanes.IsMerged, "확인 시간이 지난 프레임에 합체를 확정한다");
    }

    [UnityTest]
    public IEnumerator LocalInput_AppliedNextFrame_IgnoringOnlineTransmissionMargin()
    {
        // 한 기기 로컬 플레이는 전송 여유가 0이다 (D-018). 온라인용 값을 크게 두어도 로컬 입력은 기다리지 않는다.
        CoopController controller = CreateController(-4f, 4f, out Transform player1, out _);
        SetField(controller, "transmissionMarginSeconds", 1f);
        controller.gameObject.SetActive(true);
        yield return null;

        ReceiveLocalInput(controller, new CoopInput(0, 1, false));
        yield return null;

        Assert.AreEqual(0f, player1.position.x, 0.0001f, "다음 프레임 판정에서 2번 레일로 이동");
    }

    [UnityTest]
    public IEnumerator ResetToStart_DropsInputsNotYetJudged()
    {
        CoopController controller = CreateController(-4f, 4f, out Transform player1, out _);
        controller.gameObject.SetActive(true);
        yield return null;

        ReceiveLocalInput(controller, new CoopInput(0, 1, false));
        controller.ResetToStart();
        yield return null;

        Assert.AreEqual(-4f, player1.position.x, 0.0001f, "재시도 전에 받은 입력은 재시도 뒤에 판정하지 않는다");
    }

    [UnityTest]
    public IEnumerator SameStartLane_LogsErrorAndDisables()
    {
        return AssertStartLaneRejected(-4f, -4.5f);
    }

    [UnityTest]
    public IEnumerator BothBeyondSameEdge_LogsErrorAndDisables()
    {
        // x=-8은 레일 밖이지만 1번 레일로 보므로 x=-4(1번)와 같은 레일이다.
        return AssertStartLaneRejected(-8f, -4f);
    }

    [UnityTest]
    public IEnumerator Online_WaitsAtStartUntilStartTime_AndIgnoresInputsBefore()
    {
        // S-402: 온라인은 호스트가 정한 출발 시각까지 시작 위치에서 기다리고, 출발 전 입력은 버린다.
        CoopController controller = CreateController(-4f, 4f, out Transform player1, out _);
        controller.gameObject.SetActive(true);
        controller.AttachNetwork(null, OnlineRole.Host);
        yield return null;
        yield return null;
        Assert.AreEqual(0f, player1.position.z, "출발 시각을 받기 전에는 전진하지 않는다");

        double start = Time.time + 0.3;
        controller.BeginAttempt(start);
        controller.SubmitOwnInput(1, false, Time.time);
        Assert.AreEqual(GuestInputOutcome.Ignored, controller.ReceiveGuestInput(Time.time, -1, false, out _));
        yield return null;
        Assert.AreEqual(0f, player1.position.z, "출발 시각 전");

        yield return new WaitUntil(() => Time.time > start + 0.3);
        Assert.AreEqual(-4f, player1.position.x, 0.0001f, "출발 전 입력은 판정하지 않는다");
        Assert.AreEqual(4f, ((Transform)typeof(CoopController).GetField("player2", FIELD_FLAGS).GetValue(controller)).position.x, 0.0001f);
        Assert.AreEqual(controller.DistanceAt(controller.PositionTime), player1.position.z, 0.0001f, "출발 시각부터 지난 시간만큼 전진");
        Assert.Greater(player1.position.z, 0f);
    }

    [UnityTest]
    public IEnumerator Online_AttachedBeforeAwake_StillWaitsForStartTime()
    {
        // 씬 오브젝트의 Awake 순서는 정해져 있지 않다. InGameNetwork가 먼저 전환해도 출발 시각을 기다린다 (S-402 리뷰).
        CoopController controller = CreateController(-4f, 4f, out Transform player1, out _);
        controller.AttachNetwork(null, OnlineRole.Guest);
        controller.gameObject.SetActive(true);
        yield return null;
        yield return null;

        Assert.IsNull(controller.AttemptStartTime);
        Assert.AreEqual(0f, player1.position.z, "출발 시각을 받기 전에는 전진하지 않는다");
    }

    [UnityTest]
    public IEnumerator Host_JudgesGuestInputAfterMargin_DropsTooLate_AndPublishesLanes()
    {
        // S-402: 호스트는 게스트 입력을 누른 시각 + 전송 여유에 판정하고, 바뀐 레일을 판정 시각과 함께 알린다.
        CoopController controller = CreateController(-4f, 4f, out _, out Transform player2);
        SetField(controller, "transmissionMarginSeconds", 0.2f);
        controller.gameObject.SetActive(true);
        controller.AttachNetwork(null, OnlineRole.Host);
        // 아래 늦은 입력의 누른 시각도 출발 뒤가 되도록 출발 시각을 앞에 둔다.
        controller.BeginAttempt(Time.time - 5.0);
        var published = new List<(double Time, LaneSnapshot Lanes)>();
        controller.LanesJudged += (time, lanes) => published.Add((time, lanes));
        yield return null;

        double pressed = Time.time;
        Assert.AreEqual(GuestInputOutcome.OnTime, controller.ReceiveGuestInput(pressed, -1, false, out double extraDelay));
        Assert.Less(extraDelay, 0.0);
        yield return null;
        Assert.AreEqual(4f, player2.position.x, 0.0001f, "반영 예정 시각 전");

        yield return new WaitUntil(() => Time.time > pressed + 0.25);
        Assert.AreEqual(0f, player2.position.x, 0.0001f, "Player2가 3번에서 2번으로");
        Assert.AreEqual(1, published.Count);
        Assert.AreEqual((float)((float)pressed + 0.2f), (float)published[0].Time, "판정 시각 = 누른 시각 + 전송 여유");
        Assert.AreEqual(LaneSnapshot.AtStart(1, 2), published[0].Lanes);

        // 한도(0.1초) 이상 늦게 도착한 입력은 버린다.
        Assert.AreEqual(GuestInputOutcome.Dropped, controller.ReceiveGuestInput(Time.time - 0.5, 1, false, out double lateDelay));
        Assert.AreEqual(0.3, lateDelay, 0.01);
        yield return new WaitForSeconds(0.3f);
        Assert.AreEqual(0f, player2.position.x, 0.0001f);
        Assert.AreEqual(1, published.Count);
    }

    [UnityTest]
    public IEnumerator Guest_ShowsHostLanes_IgnoresOwnJudgement_AndStopsAtHostTime()
    {
        // S-402: 게스트는 판정하지 않고 호스트가 보낸 레일·합체 상태를 보여 주며, 게임 오버 때 호스트가 멈춘 시각의 위치로 맞춘다.
        CoopController controller = CreateController(-4f, 4f, out Transform player1, out Transform player2);
        controller.gameObject.SetActive(true);
        controller.AttachNetwork(null, OnlineRole.Guest);
        double start = Time.time;
        controller.BeginAttempt(start);
        yield return null;

        controller.ApplyHostLanes(new LaneSnapshot(2, 2, true, true, 3, 1));
        Assert.AreEqual(0f, player1.position.x, 0.0001f);
        Assert.AreEqual(0f, player2.position.x, 0.0001f);
        Assert.IsTrue(controller.IsMerged);
        Assert.IsTrue(controller.TryGetSplitLanes(out int split1, out int split2));
        Assert.AreEqual(3, split1);
        Assert.AreEqual(1, split2);
        Assert.AreEqual(2, controller.Player1Lane);

        yield return new WaitForSeconds(0.2f);
        controller.StopAt(start + 0.1);

        Assert.IsFalse(controller.enabled);
        Assert.AreEqual(0.5f, player1.position.z, 0.0001f, "속도 5 × 0.1초");
        Assert.AreEqual(0.5f, player2.position.z, 0.0001f);
        Assert.AreEqual(0f, player1.position.x, 0.0001f, "레일은 호스트가 보낸 값 그대로");
    }

    private IEnumerator AssertStartLaneRejected(float x1, float x2)
    {
        CoopController controller = CreateController(x1, x2, out Transform player1, out _);
        LogAssert.Expect(LogType.Error, new Regex("서로 다른 레일"));

        controller.gameObject.SetActive(true);
        yield return null;
        yield return null;

        Assert.IsFalse(controller.enabled);
        Assert.AreEqual(0f, player1.position.z, "비활성화되어 전진하지 않음");
    }

    private CoopController CreateController(float x1, float x2, out Transform player1, out Transform player2)
    {
        player1 = new GameObject("TestPlayer1").transform;
        player2 = new GameObject("TestPlayer2").transform;
        player1.position = new Vector3(x1, 0f, 0f);
        player2.position = new Vector3(x2, 0f, 0f);

        var controllerObject = new GameObject("TestCoopController");
        controllerObject.SetActive(false);
        CoopController controller = controllerObject.AddComponent<CoopController>();
        SetField(controller, "player1", player1);
        SetField(controller, "player2", player2);

        created.AddRange(new Object[] { player1.gameObject, player2.gameObject, controllerObject });
        return controller;
    }

    private static void SetField(CoopController target, string name, object value)
    {
        typeof(CoopController).GetField(name, FIELD_FLAGS).SetValue(target, value);
    }

    private static CoopLanes GetLanes(CoopController controller)
    {
        return (CoopLanes)typeof(CoopController).GetField("lanes", FIELD_FLAGS).GetValue(controller);
    }

    /// <summary>
    /// 키 입력 대신 이번 프레임 시각에 누른 입력을 판정 코드에 넣는다. 쿨타임·확인 시간은 컨트롤러 값을 쓴다.
    /// 컨트롤러 Update가 같은 시각으로 이미 판정했으므로 같은 시각의 두 번째 호출이 된다. 테스트 중에는 키를 누르지 않아
    /// 첫 호출의 입력이 아무 일도 하지 않으므로, 이 입력을 같은 시각에 한 번에 넣은 것과 결과가 같다.
    /// </summary>
    private static void StepNow(CoopController controller, params CoopInput[] inputs)
    {
        float cooldown = (float)typeof(CoopController).GetField("moveCooldownSeconds", FIELD_FLAGS).GetValue(controller);
        float confirm = (float)typeof(CoopController).GetField("mergeConfirmSeconds", FIELD_FLAGS).GetValue(controller);
        GetLanes(controller).Step(Time.time, inputs, cooldown, confirm);
    }

    /// <summary>
    /// 키 입력 대신 이번 프레임 시각에 누른 로컬 입력을 컨트롤러에 넘긴다. 컨트롤러 Update가 이번 프레임 판정을 마친 뒤라
    /// 다음 프레임 판정에서 반영된다.
    /// </summary>
    private static void ReceiveLocalInput(CoopController controller, CoopInput input)
    {
        typeof(CoopController).GetMethod("ReceiveLocalInput", FIELD_FLAGS).Invoke(controller, new object[] { input });
    }
}
