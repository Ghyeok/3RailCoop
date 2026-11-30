using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>
/// 1P·2P 라벨이 분리 방향으로 벌어지고, 합체가 확정되면 합체 Material로 바뀌는 씬 통합 (S-603, D-021).
/// </summary>
public class CoopPlayerVisualsTests
{
    private const BindingFlags FIELD_FLAGS = BindingFlags.NonPublic | BindingFlags.Instance;
    private const float LABEL_HEIGHT = 1.5f;
    private const float LABEL_SPREAD = 0.4f;
    private const float CONFIRM_SECONDS = 0.3f;

    // 코루틴은 Update 뒤·LateUpdate 앞에 재개된다. 라벨·Material은 LateUpdate에서 바뀌므로 프레임 끝에서 본다.
    private static readonly WaitForEndOfFrame EndOfFrame = new WaitForEndOfFrame();

    private readonly List<Object> created = new List<Object>();
    private CoopController coop;
    private CoopPlayerVisuals visuals;
    private Transform player1;
    private Transform player2;
    private Transform cameraTransform;
    private TMP_Text label1;
    private TMP_Text label2;
    private Material material1;
    private Material material2;
    private Material mergedPlayer1Left;
    private Material mergedPlayer2Left;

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
    public IEnumerator Labels_FollowPlayersAndFaceCamera()
    {
        yield return CreateScene(-4f, 4f);

        AssertLabelAt(label1, player1, 0f);
        AssertLabelAt(label2, player2, 0f);
        Assert.AreEqual(cameraTransform.rotation, label1.transform.rotation, "카메라를 향한다");
        Assert.AreEqual(cameraTransform.rotation, label2.transform.rotation);
    }

    [UnityTest]
    public IEnumerator NoCameraAssigned_FacesMainCameraCreatedLater()
    {
        Assert.IsNull(Camera.main, "전제: 테스트 씬에 Main Camera가 없다");
        yield return CreateScene(-4f, 4f, () => SetField(visuals, "cameraTransform", null));

        GameObject mainCamera = Track(new GameObject("TestMainCamera", typeof(Camera)));
        mainCamera.tag = "MainCamera";
        mainCamera.transform.rotation = Quaternion.Euler(30f, 10f, 0f);
        yield return NextFrameEnd();

        Assert.AreEqual(mainCamera.transform.rotation, label1.transform.rotation, "나중에 생긴 Main Camera를 향한다");
    }

    [TestCase("mergedPlayer1Left", ExpectedResult = null)]
    [TestCase("mergedPlayer2Left", ExpectedResult = null)]
    [UnityTest]
    public IEnumerator MissingMergedMaterial_LogsError(string materialField)
    {
        LogAssert.Expect(LogType.Error, new Regex("합체 Material"));

        yield return CreateScene(-4f, 4f, () => SetField(visuals, materialField, null));
    }

    [UnityTest]
    public IEnumerator Labels_SpreadTowardSplitLanes_AndReturnWhenApart()
    {
        // Player1 1번, Player2 2번. Player2가 1번으로 들어오면 분리 시 Player1은 남고(벽 쪽) Player2는 2번으로 간다.
        yield return CreateScene(-4f, 0f);

        StepNow(new CoopInput(1, -1, false));
        yield return NextFrameEnd();
        AssertLabelAt(label1, player1, -LABEL_SPREAD);
        AssertLabelAt(label2, player2, LABEL_SPREAD);

        yield return new WaitForSeconds(CONFIRM_SECONDS * 1.5f);
        yield return EndOfFrame;
        Assert.IsTrue(coop.IsMerged);
        AssertLabelAt(label1, player1, -LABEL_SPREAD);
        AssertLabelAt(label2, player2, LABEL_SPREAD);

        StepNow(new CoopInput(0, 0, true));
        yield return NextFrameEnd();
        AssertLabelAt(label1, player1, 0f);
        AssertLabelAt(label2, player2, 0f);
    }

    [TestCase(-4f, 0f, 1, -1, true, ExpectedResult = null, Description = "1번 합체: Player1이 남아 왼쪽, Player2가 2번(오른쪽)으로")]
    [TestCase(4f, 0f, 1, 1, false, ExpectedResult = null, Description = "3번 합체: Player2가 들어와 2번(왼쪽)으로, Player1이 남아 오른쪽")]
    [UnityTest]
    public IEnumerator MergedMaterial_AfterConfirmOnly_RestoredOnSplitAndRetry(
        float x1, float x2, int mover, int direction, bool player1Left)
    {
        yield return CreateScene(x1, x2);
        Material expected = player1Left ? mergedPlayer1Left : mergedPlayer2Left;

        StepNow(new CoopInput(mover, direction, false));
        yield return NextFrameEnd();
        AssertMaterials(material1, material2, "확인 중에는 원래 Material");

        yield return new WaitForSeconds(CONFIRM_SECONDS * 1.5f);
        yield return EndOfFrame;
        Assert.IsTrue(coop.IsMerged);
        AssertMaterials(expected, expected, "합체 확정 뒤 분리 방향에 맞는 합체 Material");

        StepNow(new CoopInput(0, 0, true));
        yield return NextFrameEnd();
        AssertMaterials(material1, material2, "분리하면 원래 Material");

        // 분리 쿨타임이 끝난 뒤 다시 합체하고 재시도한다.
        yield return new WaitForSeconds(0.3f);
        StepNow(new CoopInput(mover, direction, false));
        yield return new WaitForSeconds(CONFIRM_SECONDS * 1.5f);
        Assert.IsTrue(coop.IsMerged, "다시 합체");
        coop.ResetToStart();
        yield return NextFrameEnd();
        AssertMaterials(material1, material2, "재시도하면 원래 Material");
    }

    private void AssertLabelAt(TMP_Text label, Transform player, float sideOffset)
    {
        Vector3 expected = player.position + new Vector3(sideOffset, LABEL_HEIGHT, 0f);
        Assert.AreEqual(expected.x, label.transform.position.x, 0.0001f, $"{label.text} X");
        Assert.AreEqual(expected.y, label.transform.position.y, 0.0001f, $"{label.text} Y");
        Assert.AreEqual(expected.z, label.transform.position.z, 0.0001f, $"{label.text} Z");
    }

    private void AssertMaterials(Material expected1, Material expected2, string message)
    {
        Assert.AreSame(expected1, player1.GetComponent<Renderer>().sharedMaterial, message + " (Player1)");
        Assert.AreSame(expected2, player2.GetComponent<Renderer>().sharedMaterial, message + " (Player2)");
    }

    /// <summary>두 플레이어·CoopController·라벨·CoopPlayerVisuals를 만든다. configure는 켜기 전에 설정을 바꿀 때 쓴다.</summary>
    private IEnumerator CreateScene(float x1, float x2, System.Action configure = null)
    {
        material1 = Track(new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "TestPlayer1" });
        material2 = Track(new Material(material1) { name = "TestPlayer2" });
        mergedPlayer1Left = Track(new Material(material1) { name = "TestMergedPlayer1Left" });
        mergedPlayer2Left = Track(new Material(material1) { name = "TestMergedPlayer2Left" });

        player1 = CreatePlayer("TestPlayer1", x1, material1);
        player2 = CreatePlayer("TestPlayer2", x2, material2);

        var coopObject = new GameObject("TestCoopController");
        coopObject.SetActive(false);
        Track(coopObject);
        coop = coopObject.AddComponent<CoopController>();
        SetField(coop, "player1", player1);
        SetField(coop, "player2", player2);
        SetField(coop, "mergeConfirmSeconds", CONFIRM_SECONDS);

        var cameraObject = Track(new GameObject("TestCamera"));
        cameraTransform = cameraObject.transform;
        cameraTransform.rotation = Quaternion.Euler(25f, 0f, 0f);

        label1 = CreateLabel("TestLabel1", "1P");
        label2 = CreateLabel("TestLabel2", "2P");

        var visualsObject = new GameObject("TestVisuals");
        visualsObject.SetActive(false);
        Track(visualsObject);
        visuals = visualsObject.AddComponent<CoopPlayerVisuals>();
        SetField(visuals, "coopController", coop);
        SetField(visuals, "player1Renderer", player1.GetComponent<Renderer>());
        SetField(visuals, "player2Renderer", player2.GetComponent<Renderer>());
        SetField(visuals, "player1Label", label1);
        SetField(visuals, "player2Label", label2);
        SetField(visuals, "cameraTransform", cameraTransform);
        SetField(visuals, "mergedPlayer1Left", mergedPlayer1Left);
        SetField(visuals, "mergedPlayer2Left", mergedPlayer2Left);
        SetField(visuals, "labelHeight", LABEL_HEIGHT);
        SetField(visuals, "labelSpread", LABEL_SPREAD);

        configure?.Invoke();
        coopObject.SetActive(true);
        visualsObject.SetActive(true);
        yield return NextFrameEnd();
    }

    /// <summary>다음 프레임의 Update·LateUpdate가 모두 끝난 뒤까지 기다린다.</summary>
    private static IEnumerator NextFrameEnd()
    {
        yield return null;
        yield return EndOfFrame;
    }

    private Transform CreatePlayer(string name, float x, Material material)
    {
        GameObject player = Track(GameObject.CreatePrimitive(PrimitiveType.Capsule));
        player.name = name;
        player.transform.position = new Vector3(x, 1f, 0f);
        player.GetComponent<Renderer>().sharedMaterial = material;
        return player.transform;
    }

    private TMP_Text CreateLabel(string name, string text)
    {
        var labelObject = Track(new GameObject(name));
        TextMeshPro label = labelObject.AddComponent<TextMeshPro>();
        label.text = text;
        return label;
    }

    /// <summary>키 입력 대신 이번 프레임 시각에 누른 입력을 판정 코드에 넣는다 (CoopControllerTests와 같은 방식).</summary>
    private void StepNow(params CoopInput[] inputs)
    {
        var lanes = (CoopLanes)typeof(CoopController).GetField("lanes", FIELD_FLAGS).GetValue(coop);
        float cooldown = (float)typeof(CoopController).GetField("moveCooldownSeconds", FIELD_FLAGS).GetValue(coop);
        lanes.Step(Time.time, inputs, cooldown, CONFIRM_SECONDS);
    }

    private T Track<T>(T o) where T : Object
    {
        created.Add(o);
        return o;
    }

    private static void SetField(object target, string name, object value)
    {
        target.GetType().GetField(name, FIELD_FLAGS).SetValue(target, value);
    }
}
