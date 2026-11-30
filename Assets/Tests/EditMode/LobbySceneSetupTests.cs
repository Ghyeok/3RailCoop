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
}
