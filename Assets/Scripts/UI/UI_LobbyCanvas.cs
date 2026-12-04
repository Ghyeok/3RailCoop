using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Serialization;

public class UI_LobbyCanvas : MonoBehaviour
{
    [SerializeField] private SteamLobby steamLobby;

    [SerializeField] private GameObject createRoomPanel;
    [SerializeField] private GameObject waitingRoomPanel;

    [FormerlySerializedAs("playerSlot_host")]
    [SerializeField] private UI_PlayerSlot playerSlotHost;
    [FormerlySerializedAs("playerSlot_client")]
    [SerializeField] private UI_PlayerSlot playerSlotClient;

    [Tooltip("대기방의 시작 버튼. 호스트에게만 보인다 (S-701).")]
    [SerializeField] private GameObject startButton;

    [Tooltip("방 만들기 화면에서 Steam 준비 대기 상태를 표시한다 (S-403).")]
    [SerializeField] private TMP_Text statusText;
    [Tooltip("로비 실패 원인을 알리는 오류 팝업 프리팹 (S-403).")]
    [SerializeField] private UI_Popup errorPopup;
    [Tooltip("Steam 오버레이가 꺼져 있을 때 여는 친구 초대 팝업 프리팹.")]
    [SerializeField] private UI_Popup friendInvitePopup;

    /// <summary>대기방 화면이 열려 있는지. 인게임에서 돌아온 화면 로그(InGameSceneFlow)와 자동 테스트(S-702)가 쓴다.</summary>
    public bool IsWaitingRoomOpen => waitingRoomPanel.activeInHierarchy;

    private void OnEnable()
    {
        LobbyPlayer.OnLobbyPlayerSpawned -= OnLobbyPlayerSpawned;
        LobbyPlayer.OnLobbyPlayerSpawned += OnLobbyPlayerSpawned;

        LobbyPlayer.OnLobbyPlayerDespawned -= OnLobbyPlayerDespawned;
        LobbyPlayer.OnLobbyPlayerDespawned += OnLobbyPlayerDespawned;

        steamLobby.OnLobbyReady -= RefreshPanels;
        steamLobby.OnLobbyReady += RefreshPanels;

        steamLobby.OnLobbyClosed -= RefreshPanels;
        steamLobby.OnLobbyClosed += RefreshPanels;

        steamLobby.OnLobbyFailed -= ShowLobbyError;
        steamLobby.OnLobbyFailed += ShowLobbyError;

        steamLobby.OnSteamWaitStarted -= ShowSteamWaitStatus;
        steamLobby.OnSteamWaitStarted += ShowSteamWaitStatus;

        steamLobby.OnSteamWaitEnded -= ClearStatus;
        steamLobby.OnSteamWaitEnded += ClearStatus;

        steamLobby.OnFriendPickerRequested -= OpenFriendPicker;
        steamLobby.OnFriendPickerRequested += OpenFriendPicker;

        // 처음 켜질 때는 방 만들기 화면이다. 인게임에서 돌아와 다시 켜지면 꺼진 동안의 로비 이벤트를 받지 못했으므로
        // 지금 로비 상태로 화면을 고르고, 대기방이면 슬롯을 다시 채운다 (S-702, S-706).
        RefreshPanels();
    }

    private void OnDisable()
    {
        steamLobby.OnLobbyReady -= RefreshPanels;
        steamLobby.OnLobbyClosed -= RefreshPanels;
        steamLobby.OnLobbyFailed -= ShowLobbyError;
        steamLobby.OnSteamWaitStarted -= ShowSteamWaitStatus;
        steamLobby.OnSteamWaitEnded -= ClearStatus;
        steamLobby.OnFriendPickerRequested -= OpenFriendPicker;

        LobbyPlayer.OnLobbyPlayerSpawned -= OnLobbyPlayerSpawned;
        LobbyPlayer.OnLobbyPlayerDespawned -= OnLobbyPlayerDespawned;
    }

    /// <summary>
    /// 지금 로비 상태로 화면을 고른다. Steam 로비에 있고 NGO 연결이 되어 있으면 대기방(시작 버튼은 호스트만, 슬롯 다시 채움),
    /// 아니면 방 만들기 화면(메인 메뉴)이다. 로비가 열리고 닫히는 이벤트도 화면을 직접 바꾸지 않고 이것을 다시 부른다.
    /// </summary>
    private void RefreshPanels()
    {
        var manager = NetworkManager.Singleton;
        bool waitingRoom = manager != null &&
            LobbyScreenRules.ShowsWaitingRoom(steamLobby.IsInLobby, manager.IsServer, manager.IsConnectedClient);

        createRoomPanel.SetActive(!waitingRoom);
        waitingRoomPanel.SetActive(waitingRoom);
        if (!waitingRoom) return;

        startButton.SetActive(manager.IsServer);

        // 호스트 플레이어가 이미 생성된 경우도 처리
        foreach (LobbyPlayer player in LobbyPlayer.Spawned)
            SlotFor(player).Bind(player);
    }

    private void ShowSteamWaitStatus(SteamStartupDecision reason)
    {
        statusText.text = LobbyMessages.ForSteamWait(reason);
    }

    private void ClearStatus()
    {
        statusText.text = string.Empty;
    }

    /// <summary>
    /// 실패 원인을 적은 오류 팝업을 띄우고, 확인을 누르면 방 만들기 화면으로 돌아간다 (S-403).
    /// 인게임 연결 종료 뒤 돌아온 화면의 원인 팝업도 이것을 쓴다 (S-702).
    /// </summary>
    public void ShowLobbyError(LobbyFailure failure)
    {
        string message = LobbyMessages.ForFailure(failure);
        var popup = UIManager.Instance != null ? UIManager.Instance.OpenPopup(errorPopup) : null;
        if (popup == null)
        {
            Debug.LogError($"오류 팝업을 열지 못했습니다: {message}");
            return;
        }

        // 확인을 누르면 그때 로비 상태로 화면을 고른다. 팝업을 띄운 채 오버레이로 다른 초대를 수락해 대기방에 들어갔으면 대기방이다.
        popup.GetComponent<UI_Popup_Error>().Init(message, RefreshPanels);
    }

    /// <summary>
    /// Steam 오버레이가 꺼져 있을 때 게임 안 친구 목록 팝업을 열고, 고른 친구를 로비에 초대한다.
    /// </summary>
    private void OpenFriendPicker()
    {
        var popup = UIManager.Instance.OpenPopup(friendInvitePopup);
        popup.GetComponent<UI_Popup_FriendInvite>().Init(steamLobby.SendInvite);
    }

    public void OnReadyClicked()
    {
        LobbyPlayer localPlayer = LobbyPlayer.Local;
        if (localPlayer != null)
            localPlayer.ToggleReady();
    }

    public void OnLeaveClicked()
    {
        steamLobby.LeaveLobby();
    }

    /// <summary>
    /// 방 만들기 화면의 게임 종료 버튼 (S-701). 에디터에서는 Play 모드를 멈춘다.
    /// </summary>
    public void OnQuitClicked()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    private void OnLobbyPlayerSpawned(LobbyPlayer player)
    {
        if (!waitingRoomPanel.activeInHierarchy) return;

        SlotFor(player).Bind(player);
    }

    private void OnLobbyPlayerDespawned(LobbyPlayer player)
    {
        UI_PlayerSlot slot = SlotFor(player);
        if (slot.IsBoundTo(player))
            slot.UnBind();
    }

    private UI_PlayerSlot SlotFor(LobbyPlayer player)
    {
        return player.OwnerClientId == NetworkManager.ServerClientId ? playerSlotHost : playerSlotClient;
    }
}
