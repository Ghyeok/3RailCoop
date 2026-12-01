using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 대기방과 인게임 사이 흐름 (S-702, D-027). LobbyScene에 두고, 인게임 씬은 호스트가 NGO로 Additive로 불러온다.
/// 인게임 동안 LobbyScene은 화면(카메라·조명·볼륨·캔버스)만 끄고 Steam 로비·NGO·SteamLobby는 그대로 둔다.
/// - 호스트가 게임 오버·클리어 화면에서 Esc를 누르면 두 플레이어의 준비를 해제하고 인게임 씬을 내려 두 PC가 대기방으로 돌아간다.
/// - 연결이 끊기면 멈춘 화면(`Connection lost`)을 3초 보여 준 뒤 인게임 씬을 내리고, 돌아온 화면(호스트는 대기방,
///   게스트는 Steam 로비를 떠났으므로 메인 메뉴)에 원인 팝업을 띄운다.
/// 인게임 씬이 내려가면 LobbyScene 화면을 다시 켜고, 캔버스가 지금 로비 상태로 화면을 고른다.
/// </summary>
public class InGameSceneFlow : MonoBehaviour
{
    public const string IN_GAME_SCENE = "InGameScene";

    // 인게임 씬을 내리지 못했으면(다른 씬 이벤트 진행 중 등) 이만큼 뒤에 다시 시도한다.
    private const double RETURN_RETRY_SECONDS = 1.0;

    [SerializeField] private UI_LobbyCanvas lobbyCanvas;
    [Tooltip("인게임 동안 끄는 LobbyScene 화면 오브젝트(카메라·조명·볼륨·캔버스). Steam·NGO 오브젝트와 SteamLobby는 넣지 않는다.")]
    [SerializeField] private GameObject[] lobbyViewObjects = new GameObject[0];

    private Scene inGameScene;
    private GameObject[] inGameRoots;
    private StageController stage;
    private InGameNetwork network;
    private NetworkSceneManager unloadSource;

    // 이번 인게임의 복귀 상태. 인게임 씬이 내려가면 모두 처음으로 돌린다.
    private bool returnRequested;
    private double? disconnectedAt;
    private OnlineRole disconnectedRole;
    private double? retryAt;
    private bool returning;

    /// <summary>인게임 씬이 불려 있는지.</summary>
    public bool IsInGame => inGameScene.IsValid() && inGameScene.isLoaded;

    private void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
        SceneManager.sceneUnloaded += OnSceneUnloaded;
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneUnloaded -= OnSceneUnloaded;
        DetachInGame();
    }

    private void Update()
    {
        if (returning || !IsInGame) return;

        double now = Time.realtimeSinceStartupAsDouble;
        if (!LobbyReturnRules.IsReturnDue(returnRequested, disconnectedAt, now)) return;
        if (retryAt is double retry && now < retry) return;

        if (BeginReturn()) retryAt = null;
        else retryAt = now + RETURN_RETRY_SECONDS;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != IN_GAME_SCENE) return;

        inGameScene = scene;
        ResetReturnState();
        // 새로 만드는 오브젝트(장애물)와 조명 설정이 인게임 씬을 따르도록 활성 씬으로 둔다. 내리면 함께 정리된다.
        SceneManager.SetActiveScene(scene);
        SetLobbyView(false);
        AttachInGame(scene);
        Debug.Log("인게임 씬에 들어갔습니다.");

        // 씬을 불러오는 동안 끊겼으면 끊김 이벤트를 놓쳤으므로 들어오자마자 멈추고 정해진 시간 뒤 돌아간다.
        // 로비 없이 인게임 씬만 부른 경우(NetworkManager 없음)는 로컬 플레이라 보지 않는다.
        var manager = NetworkManager.Singleton;
        if (manager == null) return;

        bool peerGone = (network != null && network.IsDisconnected) ||
            LobbyReturnRules.IsPeerGoneOnLoad(manager.IsListening, manager.IsServer, manager.IsServer ? manager.ConnectedClientsIds.Count : 0);
        if (!peerGone) return;

        Debug.LogWarning("인게임 씬을 불러오는 동안 상대와 연결이 끊겼습니다.");
        if (stage != null) stage.OnPeerDisconnected();
        MarkDisconnected(network != null ? network.Role : OnlineRole.Local);
    }

    private void OnSceneUnloaded(Scene scene)
    {
        if (scene != inGameScene) return;

        // 복귀를 시작한 뒤에 끊겨도 원인 팝업을 띄운다. 호스트는 자기 NGO가 아직 실행 중이면(게스트가 나감) 대기방에 남는다.
        LobbyFailure? notice = disconnectedAt == null ? (LobbyFailure?)null
            : LobbyReturnRules.DisconnectNotice(disconnectedRole, IsHostRunning(NetworkManager.Singleton));

        DetachInGame();
        inGameScene = default;
        ResetReturnState();

        SceneManager.SetActiveScene(gameObject.scene);
        // 캔버스가 다시 켜지며 지금 로비 상태로 대기방·방 만들기 화면을 고른다.
        SetLobbyView(true);
        bool waitingRoom = lobbyCanvas != null && lobbyCanvas.IsWaitingRoomOpen;
        Debug.Log(waitingRoom ? "대기방으로 돌아왔습니다." : "메인 메뉴로 돌아왔습니다.");

        if (notice is LobbyFailure failure && lobbyCanvas != null)
            lobbyCanvas.ShowLobbyError(failure);
    }

    private void ResetReturnState()
    {
        returnRequested = false;
        disconnectedAt = null;
        retryAt = null;
        returning = false;
    }

    private void AttachInGame(Scene scene)
    {
        DetachInGame();
        // 내리기 시작하면 씬이 '불린 상태'가 아니게 되어 루트를 다시 얻을 수 없으므로 미리 둔다.
        inGameRoots = scene.GetRootGameObjects();
        foreach (GameObject root in inGameRoots)
        {
            if (stage == null) stage = root.GetComponentInChildren<StageController>(true);
            if (network == null) network = root.GetComponentInChildren<InGameNetwork>(true);
        }

        if (stage != null) stage.ReturnToRoomRequested += OnReturnToRoomRequested;
        if (network != null) network.Disconnected += OnDisconnected;

        // 게스트는 호스트가 보낸 이벤트로 NGO가 씬을 내리므로, 내리기 시작하는 순간을 NGO 이벤트로 받는다.
        var manager = NetworkManager.Singleton;
        if (manager != null && manager.IsListening && manager.SceneManager != null)
        {
            unloadSource = manager.SceneManager;
            unloadSource.OnUnload += OnNetworkUnload;
        }
    }

    private void DetachInGame()
    {
        if (stage != null) stage.ReturnToRoomRequested -= OnReturnToRoomRequested;
        if (network != null) network.Disconnected -= OnDisconnected;
        if (unloadSource != null) unloadSource.OnUnload -= OnNetworkUnload;
        stage = null;
        network = null;
        unloadSource = null;
        inGameRoots = null;
    }

    /// <summary>NGO가 이 PC에서 씬을 내리기 시작했다(호스트의 복귀, 게스트가 받은 복귀).</summary>
    private void OnNetworkUnload(ulong clientId, string sceneName, AsyncOperation asyncOperation)
    {
        if (sceneName == IN_GAME_SCENE) FreezeInGame();
    }

    /// <summary>
    /// 인게임 오브젝트를 모두 끈다. 씬을 내리는 동안 오브젝트는 여러 프레임에 걸쳐 파괴되므로, 남은 카메라·라벨 등의
    /// Update가 이미 파괴된 플레이어를 보지 않게 내리기 시작할 때 먼저 끈다 (S-702 2PC에서 발견).
    /// </summary>
    private void FreezeInGame()
    {
        if (inGameRoots == null) return;

        foreach (GameObject root in inGameRoots)
        {
            if (root != null) root.SetActive(false);
        }
    }

    /// <summary>호스트가 Esc로 복귀를 골랐다. 다음 Update에서 인게임 씬을 내리고, 내리지 못하면 다시 시도한다.</summary>
    private void OnReturnToRoomRequested()
    {
        returnRequested = true;
    }

    private void OnDisconnected()
    {
        MarkDisconnected(network.Role);
    }

    private void MarkDisconnected(OnlineRole role)
    {
        if (disconnectedAt != null) return;

        disconnectedAt = Time.realtimeSinceStartupAsDouble;
        disconnectedRole = role;
        if (!returning && !returnRequested)
            Debug.Log($"연결이 끊겨 {LobbyReturnRules.DISCONNECT_RETURN_DELAY_SECONDS:0}초 뒤 돌아갑니다.");
    }

    /// <summary>
    /// 인게임 씬을 내린다. NGO 호스트로 실행 중이면 준비를 해제하고 NGO로 내려 게스트도 함께 돌아오고,
    /// NGO가 꺼졌으면(연결이 끊긴 게스트, 자기 네트워크가 멈춘 호스트) 이 PC에서만 내린다. 내리지 못했으면 false다.
    /// </summary>
    private bool BeginReturn()
    {
        var manager = NetworkManager.Singleton;
        if (IsHostRunning(manager))
        {
            ClearReady(manager);
            SceneEventProgressStatus status = manager.SceneManager.UnloadScene(inGameScene);
            if (status != SceneEventProgressStatus.Started)
            {
                Debug.LogWarning($"인게임 씬을 내리지 못해 {RETURN_RETRY_SECONDS:0}초 뒤 다시 시도합니다: {status}");
                return false;
            }
        }
        else if (SceneManager.UnloadSceneAsync(inGameScene) == null)
        {
            Debug.LogWarning($"인게임 씬을 내리지 못해 {RETURN_RETRY_SECONDS:0}초 뒤 다시 시도합니다.");
            return false;
        }

        // NGO로 내리면 OnUnload에서 이미 껐다. 이 PC에서만 내리는 경우를 위해 여기서도 끈다(파괴는 다음 프레임부터 일어난다).
        FreezeInGame();
        returning = true;
        Debug.Log(disconnectedAt == null ? "대기방으로 돌아갑니다." : "연결이 끊겨 돌아갑니다.");
        return true;
    }

    private static bool IsHostRunning(NetworkManager manager)
    {
        return manager != null && manager.IsServer && manager.IsListening && !manager.ShutdownInProgress;
    }

    /// <summary>대기방으로 돌아가면 두 플레이어 모두 다시 준비해야 시작할 수 있다 (D-027).</summary>
    private static void ClearReady(NetworkManager manager)
    {
        foreach (NetworkObject networkObject in manager.SpawnManager.SpawnedObjectsList)
        {
            if (networkObject.TryGetComponent(out LobbyPlayer player)) player.ClearReadyOnServer();
        }
    }

    private void SetLobbyView(bool visible)
    {
        foreach (GameObject viewObject in lobbyViewObjects)
        {
            if (viewObject != null) viewObject.SetActive(visible);
        }
    }
}
