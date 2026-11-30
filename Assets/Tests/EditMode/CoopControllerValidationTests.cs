using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>
/// 이동 쿨타임이 합체 확인 시간보다 짧으면 Inspector 값을 바꿀 때 경고한다 (S-201, D-020).
/// 온라인 전송 여유·늦은 입력 한도의 처음 값 (S-202, D-018).
/// </summary>
public class CoopControllerValidationTests
{
    private const BindingFlags FIELD_FLAGS = BindingFlags.NonPublic | BindingFlags.Instance;

    private GameObject controllerObject;

    [TearDown]
    public void TearDown()
    {
        if (controllerObject != null) Object.DestroyImmediate(controllerObject);
    }

    [Test]
    public void CooldownShorterThanConfirmTime_LogsWarning()
    {
        CoopController controller = Create(0.05f, 0.1f);
        LogAssert.Expect(LogType.Warning, new Regex("합체 확인 시간"));

        Validate(controller);
    }

    [TestCase(0.1f, 0.1f, Description = "같으면 확인 시간이 끝나 합체한 뒤 쿨타임이 끝난다")]
    [TestCase(0.2f, 0.1f, Description = "기본값")]
    public void CooldownNotShorterThanConfirmTime_DoesNotWarn(float cooldown, float confirm)
    {
        CoopController controller = Create(cooldown, confirm);

        Validate(controller);

        LogAssert.NoUnexpectedReceived();
    }

    [Test]
    public void OnlineInputDelay_DefaultsToInitialValues()
    {
        controllerObject = new GameObject("TestCoopController");
        CoopController controller = controllerObject.AddComponent<CoopController>();

        Assert.AreEqual(0.06f, controller.TransmissionMarginSeconds, "전송 여유");
        Assert.AreEqual(0.1f, controller.LateInputLimitSeconds, "늦은 입력 한도");
    }

    private CoopController Create(float cooldown, float confirm)
    {
        controllerObject = new GameObject("TestCoopController");
        CoopController controller = controllerObject.AddComponent<CoopController>();
        typeof(CoopController).GetField("moveCooldownSeconds", FIELD_FLAGS).SetValue(controller, cooldown);
        typeof(CoopController).GetField("mergeConfirmSeconds", FIELD_FLAGS).SetValue(controller, confirm);
        return controller;
    }

    private static void Validate(CoopController controller)
    {
        // Inspector에서 값을 바꾸면 Unity가 OnValidate를 부른다.
        typeof(CoopController).GetMethod("OnValidate", FIELD_FLAGS).Invoke(controller, null);
    }
}
