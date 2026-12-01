using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEngine;

/// <summary>
/// 로비 캔버스가 다시 켜질 때 지금 로비 상태로 화면을 고른다 (S-702, S-706).
/// Steam·NGO 없이는 로비 밖이므로 방 만들기 화면을 확인한다. 로비 안에서 대기방 슬롯을 다시 채우는 것은 2PC [수동]으로 확인한다.
/// </summary>
public class LobbyCanvasTests
{
    private GameObject root;
    private GameObject createRoom;
    private GameObject waitingRoom;

    [SetUp]
    public void SetUp()
    {
        root = new GameObject("LobbyCanvas");
        root.SetActive(false);
        var canvas = root.AddComponent<UI_LobbyCanvas>();

        createRoom = CreateChild("CreateRoomPanel");
        waitingRoom = CreateChild("WaitingRoomPanel");
        waitingRoom.SetActive(false);
        var steamLobby = CreateChild("SteamLobby").AddComponent<SteamLobby>();

        SetField(canvas, "steamLobby", steamLobby);
        SetField(canvas, "createRoomPanel", createRoom);
        SetField(canvas, "waitingRoomPanel", waitingRoom);
        SetField(canvas, "startButton", CreateChild("StartButton"));
        SetField(canvas, "statusText", CreateChild("StatusText").AddComponent<TextMeshProUGUI>());
    }

    [TearDown]
    public void TearDown()
    {
        if (root != null) Object.Destroy(root);
    }

    [Test]
    public void FirstEnable_ShowsCreateRoom()
    {
        root.SetActive(true);

        Assert.IsTrue(createRoom.activeSelf);
        Assert.IsFalse(waitingRoom.activeSelf);
    }

    [Test]
    public void ReEnable_OutsideLobby_ReplacesStaleWaitingRoomWithCreateRoom()
    {
        // 인게임 중 호스트와 끊겨 로비를 떠난 게스트: 꺼질 때 대기방이었어도 다시 켜지면 메인 메뉴(방 만들기 화면)다.
        root.SetActive(true);
        createRoom.SetActive(false);
        waitingRoom.SetActive(true);

        root.SetActive(false);
        root.SetActive(true);

        Assert.IsTrue(createRoom.activeSelf);
        Assert.IsFalse(waitingRoom.activeSelf);
        Assert.IsFalse(root.GetComponent<UI_LobbyCanvas>().IsWaitingRoomOpen);
    }

    private GameObject CreateChild(string name)
    {
        var child = new GameObject(name);
        child.transform.SetParent(root.transform, false);
        return child;
    }

    private static void SetField(object target, string name, object value)
    {
        FieldInfo field = target.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.IsNotNull(field, name);
        field.SetValue(target, value);
    }
}
