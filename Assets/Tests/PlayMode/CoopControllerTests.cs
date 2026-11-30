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
