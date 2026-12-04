using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

/// <summary>
/// 인게임 씬을 Additive로 불러오고 내릴 때 LobbyScene 화면을 끄고 켜며, 호스트 Esc 복귀와 연결 종료 뒤 3초 복귀가
/// 인게임 씬을 내리는지 확인한다 (S-702, D-027). NGO·Steam 없이 실행하므로 인게임 씬은 이 PC에서만 내린다.
/// 두 PC가 함께 돌아가는 것과 대기방 슬롯·팝업은 2PC [수동]으로 확인한다.
/// </summary>
public class InGameSceneFlowTests
{
    private const BindingFlags MEMBER_FLAGS = BindingFlags.NonPublic | BindingFlags.Instance;
    private const float TIMEOUT_SECONDS = 5f;

    private GameObject lobbyView;
    private GameObject flowObject;
    private InGameSceneFlow flow;

    [UnitySetUp]
    public IEnumerator SetUp()
    {
        lobbyView = new GameObject("LobbyView");
        flowObject = new GameObject("InGameSceneFlow");
        flowObject.SetActive(false);
        flow = flowObject.AddComponent<InGameSceneFlow>();
        typeof(InGameSceneFlow).GetField("lobbyViewObjects", MEMBER_FLAGS).SetValue(flow, new[] { lobbyView });
        flowObject.SetActive(true);

        yield return SceneManager.LoadSceneAsync(InGameSceneFlow.IN_GAME_SCENE, LoadSceneMode.Additive);
    }

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        Scene scene = SceneManager.GetSceneByName(InGameSceneFlow.IN_GAME_SCENE);
        if (scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene);
        float deadline = Time.realtimeSinceStartup + TIMEOUT_SECONDS;
        while (SceneManager.GetSceneByName(InGameSceneFlow.IN_GAME_SCENE).IsValid() && Time.realtimeSinceStartup < deadline) yield return null;

        Object.Destroy(flowObject);
        Object.Destroy(lobbyView);
    }

    [Test]
    public void LoadingInGameScene_HidesLobbyView_AndMakesItActiveScene()
    {
        Assert.IsTrue(flow.IsInGame);
        Assert.IsFalse(lobbyView.activeSelf, "인게임 동안 LobbyScene 화면을 끈다");
        InGameNetwork network = FindInGame<InGameNetwork>();
        Assert.AreEqual(OnlineRole.Local, network.Role, "NGO 없이 불렀으므로 로컬 플레이");
        Assert.IsFalse(network.enabled, "로컬 플레이는 판정 결과를 보내지 않는다");
        Assert.AreEqual(InGameSceneFlow.IN_GAME_SCENE, SceneManager.GetActiveScene().name, "새 오브젝트와 조명이 인게임 씬을 따른다");
    }

    [UnityTest]
    public IEnumerator HostReturnToRoom_UnloadsInGameScene_AndRestoresLobbyView()
    {
        StageController stage = FindInGame<StageController>();
        CoopController coop = FindInGame<CoopController>();
        Assert.IsFalse(stage.RequestReturnToRoom(), "로컬 플레이는 대기방 복귀가 없다");

        coop.AttachNetwork(OnlineRole.Host);
        stage.AttachNetwork(OnlineRole.Host);
        Assert.IsFalse(stage.RequestReturnToRoom(), "진행 중에는 돌아가지 않는다");

        MakeHostGameOver(stage);

        Assert.IsTrue(stage.RequestReturnToRoom());
        Assert.IsFalse(stage.RequestReturnToRoom(), "이미 골랐다");
        stage.Retry();
        Assert.AreEqual(StageState.GameOver, stage.State, "복귀를 고른 뒤에는 재시도하지 않는다");

        yield return WaitUntilUnloaded();

        Assert.IsFalse(flow.IsInGame);
        Assert.IsTrue(lobbyView.activeSelf, "LobbyScene 화면을 다시 켠다");
        Assert.AreEqual(flowObject.scene, SceneManager.GetActiveScene());
    }

    [UnityTest]
    public IEnumerator Return_TurnsOffInGameObjectsBeforeUnloading()
    {
        // 씬을 내리는 동안 오브젝트는 여러 프레임에 걸쳐 파괴된다. 남은 카메라·라벨이 이미 파괴된 플레이어를 보지 않도록
        // 내리기 시작할 때 인게임 오브젝트를 먼저 끈다 (S-702 2PC에서 발견).
        StageController stage = FindInGame<StageController>();
        GameObject cameraObject = FindInGame<QuarterViewCameraController>().gameObject;
        GameObject visualsObject = FindInGame<CoopPlayerVisuals>().gameObject;
        MakeHostGameOver(stage);

        Assert.IsTrue(stage.RequestReturnToRoom());
        yield return null;

        Assert.IsTrue(cameraObject == null || !cameraObject.activeInHierarchy, "카메라");
        Assert.IsTrue(visualsObject == null || !visualsObject.activeInHierarchy, "라벨·합체 표시");
        yield return WaitUntilUnloaded();
    }

    [UnityTest]
    public IEnumerator Disconnect_ShowsFrozenScreenForThreeSeconds_ThenUnloads()
    {
        InGameNetwork network = FindInGame<InGameNetwork>();
        StageController stage = FindInGame<StageController>();

        // 네트워크 없이 불렀으므로 로드 중 끊김 알림으로 연결 끊김을 낸다. 흐름은 InGameNetwork의 끊김 이벤트로 기록한다.
        double disconnectedAt = Time.realtimeSinceStartupAsDouble;
        network.ReportPeerGoneOnLoad();
        Assert.IsTrue(network.IsDisconnected);
        Assert.IsTrue(stage.IsConnectionLost, "그 자리에서 멈추고 Connection lost를 띄운다");

        yield return WaitUntilUnloaded();
        double elapsed = Time.realtimeSinceStartupAsDouble - disconnectedAt;

        Assert.GreaterOrEqual(elapsed, LobbyReturnState.DISCONNECT_RETURN_DELAY_SECONDS, "멈춘 화면을 3초 보여 준다");
        Assert.Less(elapsed, LobbyReturnState.DISCONNECT_RETURN_DELAY_SECONDS + 1.0);
        Assert.IsTrue(lobbyView.activeSelf);
    }

    /// <summary>호스트 게임 오버 화면을 만든다.</summary>
    private static void MakeHostGameOver(StageController stage)
    {
        FindInGame<CoopController>().AttachNetwork(OnlineRole.Host);
        stage.AttachNetwork(OnlineRole.Host);
        var hitboxes = (PlayerHitbox[])typeof(StageController).GetField("playerHitboxes", MEMBER_FLAGS).GetValue(stage);
        typeof(StageController).GetMethod("OnHitObstacle", MEMBER_FLAGS).Invoke(stage, new object[] { hitboxes[0] });
        Assert.AreEqual(StageState.GameOver, stage.State);
    }

    private static T FindInGame<T>() where T : Component
    {
        foreach (GameObject root in SceneManager.GetSceneByName(InGameSceneFlow.IN_GAME_SCENE).GetRootGameObjects())
        {
            T found = root.GetComponentInChildren<T>(true);
            if (found != null) return found;
        }

        Assert.Fail($"인게임 씬에 {typeof(T).Name}이 없다");
        return null;
    }

    /// <summary>
    /// 인게임 씬이 다 내려갈 때까지 기다린다. 내리기 시작하면 isLoaded가 바로 false가 되지만 sceneUnloaded는 다 내린 뒤에
    /// 불리므로, 씬이 목록에서 사라질(IsValid가 false) 때까지 본다.
    /// </summary>
    private static IEnumerator WaitUntilUnloaded()
    {
        float deadline = Time.realtimeSinceStartup + TIMEOUT_SECONDS;
        while (SceneManager.GetSceneByName(InGameSceneFlow.IN_GAME_SCENE).IsValid() && Time.realtimeSinceStartup < deadline)
            yield return null;

        Assert.IsFalse(SceneManager.GetSceneByName(InGameSceneFlow.IN_GAME_SCENE).IsValid(), "인게임 씬을 내린다");
    }
}
