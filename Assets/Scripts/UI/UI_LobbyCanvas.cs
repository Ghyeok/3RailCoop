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

    /// <summary>대기방 화면이 열려 있는지 (S-702 자동 테스트).</summary>
    public bool IsWaitingRoomOpen => waitingRoomPanel.activeInHierarchy;

    private void OnEnable()
    {
        LobbyPlayer.OnLobbyPlayerSpawned -= OnLobbyPlayerSpawned;
        LobbyPlayer.OnLobbyPlayerSpawned += OnLobbyPlayerSpawned;

        LobbyPlayer.OnLobbyPlayerDespawned -= OnLobbyPlayerDespawned;
        LobbyPlayer.OnLobbyPlayerDespawned += OnLobbyPlayerDespawned;

        steamLobby.OnLobbyReady -= ActiveWaitingRoomPanel;
        steamLobby.OnLobbyReady += ActiveWaitingRoomPanel;

        steamLobby.OnLobbyClosed -= ReturnToCreateRoomPanel;
        steamLobby.OnLobbyClosed += ReturnToCreateRoomPanel;

        steamLobby.OnLobbyFailed -= ShowLobbyError;
        steamLobby.OnLobbyFailed += ShowLobbyError;

        steamLobby.OnSteamWaitStarted -= ShowSteamWaitStatus;
        steamLobby.OnSteamWaitStarted += ShowSteamWaitStatus;

        steamLobby.OnSteamWaitEnded -= ClearStatus;
        steamLobby.OnSteamWaitEnded += ClearStatus;

        // 처음 켜질 때는 방 만들기 화면이다. 인게임에서 돌아와 다시 켜지면 꺼진 동안의 로비 이벤트를 받지 못했으므로
        // 지금 로비 상태로 화면을 고르고, 대기방이면 슬롯을 다시 채운다 (S-702, S-706).
        RefreshPanels();
    }

    private void OnDisable()
    {
        steamLobby.OnLobbyReady -= ActiveWaitingRoomPanel;
        steamLobby.OnLobbyClosed -= ReturnToCreateRoomPanel;
        steamLobby.OnLobbyFailed -= ShowLobbyError;
        steamLobby.OnSteamWaitStarted -= ShowSteamWaitStatus;
        steamLobby.OnSteamWaitEnded -= ClearStatus;

        LobbyPlayer.OnLobbyPlayerSpawned -= OnLobbyPlayerSpawned;
        LobbyPlayer.OnLobbyPlayerDespawned -= OnLobbyPlayerDespawned;
    }

    /// <summary>
    /// 대기방 패널을 활성화 시킨다.
    /// </summary>
    private void ActiveWaitingRoomPanel()
    {
        createRoomPanel.SetActive(false);
        waitingRoomPanel.SetActive(true);
        startButton.SetActive(NetworkManager.Singleton.IsServer);

        // 호스트 플레이어가 이미 생성된 경우도 처리
        foreach(var p in NetworkManager.Singleton.SpawnManager.SpawnedObjectsList)
        {
            if(p.TryGetComponent(out LobbyPlayer player))
                OnLobbyPlayerSpawned(player);
        }
    }

    private void ReturnToCreateRoomPanel()
    {
        createRoomPanel.SetActive(true);
        waitingRoomPanel.SetActive(false);
    }

    /// <summary>
    /// Steam 로비에 있고 NGO 연결이 되어 있으면 대기방(슬롯 다시 채움), 아니면 방 만들기 화면(메인 메뉴)을 연다.
    /// </summary>
    private void RefreshPanels()
    {
        var manager = NetworkManager.Singleton;
        bool waitingRoom = manager != null &&
            LobbyReturnRules.ShowsWaitingRoom(steamLobby.IsInLobby, manager.IsServer, manager.IsConnectedClient);

        if (waitingRoom) ActiveWaitingRoomPanel();
        else ReturnToCreateRoomPanel();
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

        popup.GetComponent<UI_Popup_Error>().Init(message, OnErrorConfirmed);
    }

    private void OnErrorConfirmed()
    {
        // 팝업을 띄운 채 오버레이로 다른 초대를 수락해 이미 대기방에 들어갔으면 그대로 둔다.
        if (!steamLobby.IsInLobby)
            ReturnToCreateRoomPanel();
    }

    public void OnReadyClicked()
    {
        var manager = NetworkManager.Singleton;
        if (manager == null || manager.SpawnManager == null) return;

        var localPlayer = manager.SpawnManager.GetLocalPlayerObject();
        if (localPlayer != null &&
            localPlayer.TryGetComponent(out LobbyPlayer player))
        {
            player.ToggleReady();
        }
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

        UI_PlayerSlot slot =
            player.OwnerClientId == NetworkManager.ServerClientId
            ? playerSlotHost
            : playerSlotClient;

        slot.Bind(player);
    }

    private void OnLobbyPlayerDespawned(LobbyPlayer player)
    {
        UI_PlayerSlot slot =
            player.OwnerClientId == NetworkManager.ServerClientId
            ? playerSlotHost
            : playerSlotClient;

        if (slot.IsBoundTo(player))
            slot.UnBind();
    }
}
