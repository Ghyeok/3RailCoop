using System.Collections.Generic;
using System.Linq;
using Netcode.Transports;
using NUnit.Framework;
using TMPro;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// LobbyScene의 Steam·NGO 연결 설정이 맞는지 확인한다 (S-401).
/// 실제 Steam 로비·접속은 [수동] 절차로 확인한다.
/// </summary>
public class LobbySceneSetupTests
{
    private const string LOBBY_SCENE_PATH = "Assets/Scenes/LobbyScene.unity";

    private Scene scene;
    private bool wasInHierarchy;
    private bool loadedByTest;

    [OneTimeSetUp]
    public void OpenScene()
    {
        scene = SceneManager.GetSceneByPath(LOBBY_SCENE_PATH);
        wasInHierarchy = scene.IsValid();
        loadedByTest = !scene.isLoaded;
        if (loadedByTest)
            scene = EditorSceneManager.OpenScene(LOBBY_SCENE_PATH, OpenSceneMode.Additive);
    }

    [OneTimeTearDown]
    public void CloseScene()
    {
        // 테스트 전 상태로 되돌린다. 남은 씬이 하나뿐이면 닫을 수 없으므로 그대로 둔다.
        if (!loadedByTest || SceneManager.sceneCount <= 1)
            return;

        Assert.IsTrue(EditorSceneManager.CloseScene(scene, !wasInHierarchy), "LobbyScene을 닫지 못했습니다.");
    }

    private List<T> FindInScene<T>() where T : Component
    {
        return scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<T>(true))
            .ToList();
    }

    [Test]
    public void Scene_HasOneSteamBootstrapAndSteamLobby()
    {
        Assert.AreEqual(1, FindInScene<SteamBootstrap>().Count);
        Assert.AreEqual(1, FindInScene<SteamLobby>().Count);
    }

    [Test]
    public void NetworkManager_UsesSteamNetworkingSocketsTransport()
    {
        var managers = FindInScene<NetworkManager>();

        Assert.AreEqual(1, managers.Count);
        Assert.IsInstanceOf<SteamNetworkingSocketsTransport>(managers[0].NetworkConfig.NetworkTransport);
    }

    [Test]
    public void NetworkManager_PlayerPrefabHasLobbyPlayer()
    {
        var manager = FindInScene<NetworkManager>().Single();
        GameObject prefab = manager.NetworkConfig.PlayerPrefab;

        Assert.IsNotNull(prefab);
        Assert.IsNotNull(prefab.GetComponent<NetworkObject>());
        Assert.IsNotNull(prefab.GetComponent<LobbyPlayer>());
    }

    [Test]
    public void SteamBootstrap_UpdatesBeforeSteamLobby()
    {
        // S-403: Steam 준비 대기 판정이 같은 프레임의 초기화 시도 결과를 보도록 SteamBootstrap이 먼저 Update한다.
        int Order<T>() => (typeof(T).GetCustomAttributes(typeof(DefaultExecutionOrder), false)
            .SingleOrDefault() as DefaultExecutionOrder)?.order ?? 0;

        Assert.Less(Order<SteamBootstrap>(), Order<SteamLobby>());
    }

    [Test]
    public void LobbyCanvas_HasStatusTextAndErrorPopup()
    {
        // S-403: Steam 대기 상태는 방 만들기 화면에 표시하고, 오류 팝업은 문구와 확인 버튼을 가진다.
        var canvas = new SerializedObject(FindInScene<UI_LobbyCanvas>().Single());

        var statusText = canvas.FindProperty("statusText").objectReferenceValue as TMP_Text;
        Assert.IsNotNull(statusText, "statusText");
        Assert.AreEqual("CreateRoomPanel", statusText.transform.parent.name);
        Assert.AreEqual(string.Empty, statusText.text, "평소에는 상태를 비워 둔다");

        var popup = canvas.FindProperty("errorPopup").objectReferenceValue as UI_Popup;
        Assert.IsNotNull(popup, "errorPopup");
        var error = popup.GetComponent<UI_Popup_Error>();
        Assert.IsNotNull(error, "UI_Popup_Error");

        var errorFields = new SerializedObject(error);
        Assert.IsNotNull(errorFields.FindProperty("messageText").objectReferenceValue, "messageText");
        Assert.IsNotNull(errorFields.FindProperty("confirmButton").objectReferenceValue, "confirmButton");
    }

    [Test]
    public void LobbyCanvas_HasFriendInvitePopup()
    {
        // Steam 오버레이가 꺼져 있으면 SteamLobby가 알리고, 캔버스가 게임 안 친구 목록 팝업을 연다.
        var canvas = new SerializedObject(FindInScene<UI_LobbyCanvas>().Single());

        var popup = canvas.FindProperty("friendInvitePopup").objectReferenceValue as UI_Popup;
        Assert.IsNotNull(popup, "friendInvitePopup");
        Assert.IsNotNull(popup.GetComponent<UI_Popup_FriendInvite>(), "UI_Popup_FriendInvite");
    }

    [Test]
    public void LobbyCanvas_HasStartButtonInWaitingRoom()
    {
        // S-701: 호스트에게만 보이도록 UI_LobbyCanvas가 켜고 끄는 시작 버튼은 대기방 안에서 StartGame을 부른다.
        var canvas = new SerializedObject(FindInScene<UI_LobbyCanvas>().Single());

        var startButton = canvas.FindProperty("startButton").objectReferenceValue as GameObject;
        Assert.IsNotNull(startButton, "startButton");
        var waitingRoom = canvas.FindProperty("waitingRoomPanel").objectReferenceValue as GameObject;
        Assert.IsNotNull(waitingRoom, "waitingRoomPanel");
        Assert.IsTrue(startButton.transform.IsChildOf(waitingRoom.transform), "대기방 패널 안에 있다");

        var button = startButton.GetComponent<UnityEngine.UI.Button>();
        Assert.IsNotNull(button, "startButton에 Button이 있다");
        var onClick = button.onClick;
        Assert.AreEqual(1, onClick.GetPersistentEventCount());
        Assert.IsInstanceOf<SteamLobby>(onClick.GetPersistentTarget(0));
        Assert.AreEqual(nameof(SteamLobby.StartGame), onClick.GetPersistentMethodName(0));
    }

    [Test]
    public void CreateRoomPanel_HasQuitButton()
    {
        // S-701: 방 만들기 화면의 종료 버튼은 UI_LobbyCanvas.OnQuitClicked를 부른다.
        var lobbyCanvas = FindInScene<UI_LobbyCanvas>().Single();
        var createRoom = new SerializedObject(lobbyCanvas).FindProperty("createRoomPanel").objectReferenceValue as GameObject;
        Assert.IsNotNull(createRoom, "createRoomPanel");

        var quitButtons = createRoom.GetComponentsInChildren<UnityEngine.UI.Button>(true)
            .Where(button => button.onClick.GetPersistentEventCount() == 1 &&
                             button.onClick.GetPersistentMethodName(0) == nameof(UI_LobbyCanvas.OnQuitClicked))
            .ToList();
        Assert.AreEqual(1, quitButtons.Count, "종료 버튼이 하나 있다");
        Assert.AreSame(lobbyCanvas, quitButtons[0].onClick.GetPersistentTarget(0));
    }

    [Test]
    public void InGameSceneFlow_HidesOnlyLobbyViewWhileInGame()
    {
        // S-702: 인게임 동안 LobbyScene은 카메라·조명·볼륨·캔버스만 끄고 Steam·NGO·SteamLobby·흐름 오브젝트는 남긴다.
        var flow = FindInScene<InGameSceneFlow>().Single();
        var fields = new SerializedObject(flow);
        Assert.AreSame(FindInScene<UI_LobbyCanvas>().Single(), fields.FindProperty("lobbyCanvas").objectReferenceValue, "lobbyCanvas");

        SerializedProperty views = fields.FindProperty("lobbyViewObjects");
        var viewObjects = Enumerable.Range(0, views.arraySize)
            .Select(i => views.GetArrayElementAtIndex(i).objectReferenceValue as GameObject)
            .ToList();
        CollectionAssert.AllItemsAreNotNull(viewObjects);
        CollectionAssert.AreEquivalent(
            new[] { FindInScene<Camera>().Single().gameObject, FindInScene<Light>().Single().gameObject,
                scene.GetRootGameObjects().Single(root => root.name == "Global Volume"), FindInScene<UI_LobbyCanvas>().Single().gameObject },
            viewObjects);

        foreach (GameObject view in viewObjects)
        {
            Assert.IsEmpty(view.GetComponentsInChildren<NetworkManager>(true), view.name);
            Assert.IsEmpty(view.GetComponentsInChildren<SteamBootstrap>(true), view.name);
            Assert.IsEmpty(view.GetComponentsInChildren<SteamLobby>(true), view.name);
            Assert.IsEmpty(view.GetComponentsInChildren<InGameSceneFlow>(true), view.name);
        }
    }
}
