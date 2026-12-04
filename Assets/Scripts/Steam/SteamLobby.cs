using Netcode.Transports;
using Steamworks;
using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

public class SteamLobby : MonoBehaviour
{
    private const int MAX_PLAYER = 2;

    private CSteamID currentLobbyId = CSteamID.Nil;
    private readonly LobbyRequest request = new LobbyRequest();
    // 응답을 기다리는 Steam CallResult. 끝난 요청의 늦은 응답도 받아 정리해야 하므로 응답이 올 때까지 남긴다.
    private readonly List<IDisposable> pendingCalls = new List<IDisposable>();
    private NetworkManager registeredNetworkManager;
    private readonly SteamStartupWait steamWait = new SteamStartupWait();

    public event Action OnLobbyReady;
    public event Action OnLobbyClosed;

    /// <summary>
    /// Steam 로비에 들어가 있으면 true다 (호스트는 생성 뒤, 게스트는 입장 뒤).
    /// </summary>
    public bool IsInLobby => currentLobbyId.IsValid();

    /// <summary>
    /// 지금 들어가 있는 Steam 로비. 로비 밖이면 Nil이다 (S-801 자동 테스트 로그).
    /// </summary>
    public CSteamID CurrentLobbyId => currentLobbyId;

    /// <summary>지금 Steam 로비의 멤버 수. 로비 밖이면 0이다 (S-801 자동 테스트).</summary>
    public int MemberCount => IsInLobby ? SteamMatchmaking.GetNumLobbyMembers(currentLobbyId) : 0;

    /// <summary>
    /// 로비 생성·참가 과정의 실패. UI가 원인을 적은 오류 팝업을 띄운다 (S-403).
    /// </summary>
    public event Action<LobbyFailure> OnLobbyFailed;

    /// <summary>
    /// Create Room 뒤 Steam 준비를 기다리기 시작할 때와 끝날 때 (S-403).
    /// </summary>
    public event Action<SteamStartupDecision> OnSteamWaitStarted;
    public event Action OnSteamWaitEnded;

    /// <summary>
    /// Steam 오버레이가 꺼져 있어 게임 안 친구 목록으로 초대해야 할 때. UI가 목록을 열고 <see cref="SendInvite"/>로 초대한다.
    /// </summary>
    public event Action OnFriendPickerRequested;

    /// <summary>
    /// 로비 참가 요청을 받을 콜백 변수
    /// </summary>
    protected Callback<GameLobbyJoinRequested_t> gameLobbyJoinRequested;
    private Callback<SteamServersDisconnected_t> steamServersDisconnected;
    private Callback<SteamServersConnected_t> steamServersConnected;

    /// <summary>호스트가 로비 데이터에 남기는 자기 Steam ID 키. 게스트는 입장할 때 이 값으로 호스트에 접속한다.</summary>
    private const string HOST_STEAM_ID_KEY = "HostSteamId";

    private static double Now => Time.realtimeSinceStartupAsDouble;

    #region Lifecycle

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    private void Start()
    {
        if (SteamBootstrap.IsSteamInitialized)
            RegisterCallbacks();
        else
            SteamBootstrap.SteamInitialized += RegisterCallbacks; // Steam을 나중에 켜면 그때 등록한다 (S-403).
    }

    private void Update()
    {
        if (steamWait.IsWaiting)
            UpdateSteamWait();

        // 생성·참가·호스트 연결 응답을 기다린 시간이 지났는지 본다 (S-401, S-403).
        if (request.TryExpire(Now, out LobbyRequestKind kind, out ulong lobby))
            OnRequestTimedOut(kind, new CSteamID(lobby));
    }

    private void UpdateSteamWait()
    {
        bool isInitialized = SteamBootstrap.IsSteamInitialized;
        bool isLoggedOn = isInitialized && SteamUser.BLoggedOn();
        var result = steamWait.Evaluate(Now, isInitialized, isLoggedOn);
        if (result == SteamWaitResult.Waiting) return;

        OnSteamWaitEnded?.Invoke();

        if (result == SteamWaitResult.Ready)
        {
            Debug.Log("Steam이 준비되어 방 만들기를 이어갑니다.");
            StartLobbyCreation();
            return;
        }

        Debug.LogWarning($"Steam 준비 대기 시간이 초과되었습니다: {steamWait.Reason}");
        OnLobbyFailed?.Invoke(steamWait.TimeoutFailure);
    }

    private void RegisterCallbacks()
    {
        SteamBootstrap.SteamInitialized -= RegisterCallbacks;

        // Steam 콜백 등록
        gameLobbyJoinRequested = Callback<GameLobbyJoinRequested_t>.Create(OnLobbyJoinRequested);
        steamServersDisconnected = Callback<SteamServersDisconnected_t>.Create(OnSteamServersDisconnected);
        steamServersConnected = Callback<SteamServersConnected_t>.Create(OnSteamServersConnected);

        // NGO 콜백 등록. LobbyScene의 NetworkManager는 OnEnable에서 Singleton을 정하므로 이 Start보다 먼저 준비되어 있다.
        // 그래서 여기서 한 번만 등록하고, 로비 요청마다 다시 등록하지 않는다 (LobbySceneSetupTests가 씬 구성을 확인한다).
        if (!RegisterNetworkCallbacks(NetworkManager.Singleton))
            Debug.LogError("NetworkManager를 찾을 수 없어 NGO 콜백을 등록하지 못했습니다.");
    }

    private void OnDestroy()
    {
        SteamBootstrap.SteamInitialized -= RegisterCallbacks;
        gameLobbyJoinRequested?.Dispose();
        steamServersDisconnected?.Dispose();
        steamServersConnected?.Dispose();
        foreach (var call in pendingCalls)
            call.Dispose();
        pendingCalls.Clear();

        if (registeredNetworkManager != null)
        {
            registeredNetworkManager.OnConnectionEvent -= OnLobbyConnected;
            registeredNetworkManager.OnClientStopped -= OnClientStopped;
        }
    }

    #endregion

    #region Lobby and UI actions

    /// <summary>
    /// UI 버튼에 연결할 방 만들기 함수
    /// </summary>
    public void CreateLobby()
    {
        if (steamWait.IsWaiting)
        {
            Debug.LogWarning("Steam 준비를 기다리는 중입니다.");
            return;
        }

        // Steam이 준비되지 않았으면 실행·로그인을 기다린 뒤 방 만들기를 이어간다 (S-403, D-010, D-023).
        // 재시도 간격 사이에 Steam이 준비됐을 수 있어 판단 전에 한 번 더 초기화를 시도한다.
        SteamBootstrap.TryInitializeNow();
        bool isInitialized = SteamBootstrap.IsSteamInitialized;
        bool isLoggedOn = isInitialized && SteamUser.BLoggedOn();
        var decision = SteamStartupWait.Decide(isInitialized, isLoggedOn, SteamClientApp.IsInstalled());
        switch (decision)
        {
            case SteamStartupDecision.CreateRoom:
                StartLobbyCreation();
                return;
            case SteamStartupDecision.NotInstalled:
                Debug.LogError("Steam이 설치되어 있지 않습니다.");
                OnLobbyFailed?.Invoke(LobbyFailure.SteamNotInstalled);
                return;
            case SteamStartupDecision.LaunchSteam:
                Debug.Log("Steam을 실행하고 준비를 기다립니다.");
                SteamClientApp.Launch();
                break;
            case SteamStartupDecision.WaitForSignIn:
                Debug.LogWarning("Steam 서버 로그인을 기다립니다.");
                break;
        }

        steamWait.Begin(decision, Now);
        OnSteamWaitStarted?.Invoke(decision);
    }

    /// <summary>
    /// Steam이 초기화되고 로그인된 상태에서 로비 생성을 요청한다.
    /// </summary>
    private void StartLobbyCreation()
    {
        var manager = NetworkManager.Singleton;
        if (manager == null)
        {
            Debug.LogError("NetworkManager를 찾을 수 없습니다.");
            OnLobbyFailed?.Invoke(LobbyFailure.LobbyCreateFailed);
            return;
        }

        switch (LobbyRequestRules.CheckCreate(request.Kind, currentLobbyId.IsValid(), manager.IsListening, manager.ShutdownInProgress))
        {
            // 생성 중 다시 누른 것은 조용히 무시한다.
            case LobbyCreateCheck.AlreadyCreating:
                Debug.LogWarning("이미 로비를 생성 중입니다.");
                return;
            // 그 밖에 로비·네트워크가 아직 사용 중이면 방을 만들 수 없음을 알린다.
            case LobbyCreateCheck.InUse:
                Debug.LogWarning("로비에 참가 중이거나 네트워크가 실행·종료 중이라 로비를 생성할 수 없습니다.");
                OnLobbyFailed?.Invoke(LobbyFailure.LobbyCreateFailed);
                return;
        }

        var call = SteamMatchmaking.CreateLobby(ELobbyType.k_ELobbyTypeFriendsOnly, MAX_PLAYER);
        if (call == SteamAPICall_t.Invalid)
        {
            Debug.LogError("Steam 로비 생성 요청에 실패했습니다.");
            OnLobbyFailed?.Invoke(LobbyFailure.LobbyCreateFailed);
            return;
        }

        int ticket = request.Begin(LobbyRequestKind.Create, 0, Now);
        AwaitCall<LobbyCreated_t>(call, (result, ioFailure) => OnLobbyCreationResult(ticket, result, ioFailure));
    }

    /// <summary>
    /// UI 버튼에 연결할 사용자가 로비를 떠날 때 호출되는 함수
    /// </summary>
    public void LeaveLobby()
    {
        LeaveLobby(currentLobbyId);
    }

    /// <summary>
    /// lobbyId의 Steam 로비를 떠나고 NGO를 멈춘 뒤, UI가 방 만들기 화면으로 돌아가도록 알린다.
    /// </summary>
    private void LeaveLobby(CSteamID lobbyId)
    {
        EndHostConnectionWait();

        if (SteamBootstrap.IsSteamInitialized && lobbyId.IsValid())
        {
            SteamMatchmaking.LeaveLobby(lobbyId);
        }

        currentLobbyId = CSteamID.Nil;

        var manager = NetworkManager.Singleton;
        if (manager != null && manager.IsListening && !manager.ShutdownInProgress)
            manager.Shutdown();

        OnLobbyClosed?.Invoke();
        Debug.Log("로비를 나갑니다.");
    }

    /// <summary>
    /// UI 버튼에 연결할 게임 시작 함수
    /// </summary>
    public void StartGame()
    {
        var manager = NetworkManager.Singleton;
        if (manager.IsServer && LobbyStartRules.CanStart(manager.ConnectedClientsList.Count, CountReadyPlayers(manager.ConnectedClientsList)))
        {
            // LobbyScene을 남겨 두고 인게임 씬을 더한다. 이 컴포넌트와 Steam 로비·연결 종료 처리가 인게임 동안에도 살아 있고,
            // 대기방 복귀는 인게임 씬을 내리는 것이다 (S-702, InGameSceneFlow).
            var status = manager.SceneManager.LoadScene(InGameSceneFlow.IN_GAME_SCENE, LoadSceneMode.Additive);
            if (status != SceneEventProgressStatus.Started)
                Debug.LogError($"인게임 씬을 불러오지 못했습니다: {status}");
        }
        else
        {
            Debug.LogError("모든 플레이어가 준비되지 않았습니다.");
        }
    }

    /// <summary>
    /// UI 버튼에 연결할 친구 초대 함수.
    /// 만약 Steam Overlay가 비활성화 되어 있다면 UI가 게임 안 친구 목록을 띄워 초대한다.
    /// </summary>
    public void InviteFriends()
    {
        if (!SteamBootstrap.IsSteamInitialized)
        {
            Debug.LogWarning("Steam이 초기화되지 않았습니다.");
            return;
        }

        if (!currentLobbyId.IsValid())
        {
            Debug.LogWarning("아직 입장한 로비가 없습니다.");
            return;
        }

        bool isOverlayEnabled = SteamUtils.IsOverlayEnabled();
        Debug.Log($"Overlay enabled: {isOverlayEnabled}");

        // 오버레이 권한이 활성화 되어 있으면 오버레이, 아니면 게임 안 친구 목록
        if (isOverlayEnabled)
            SteamFriends.ActivateGameOverlayInviteDialog(currentLobbyId);
        else
            OnFriendPickerRequested?.Invoke();
    }

    #endregion

    #region Steam and NGO callbacks

    private void OnLobbyCreationResult(int ticket, LobbyCreated_t callback, bool ioFailure)
    {
        if (!request.IsCurrent(ticket))
        {
            // 시간 초과·Steam 끊김으로 포기한 요청의 늦은 응답이다. 그 사이 만들어진 로비는 쓰지 않으므로 떠난다.
            var lateLobbyId = new CSteamID(callback.m_ulSteamIDLobby);
            bool created = !ioFailure && callback.m_eResult == EResult.k_EResultOK && lateLobbyId.IsValid();
            if (LobbyRequestRules.ShouldLeaveLateLobby(created, lateLobbyId.m_SteamID, currentLobbyId.m_SteamID, request.Kind, request.Lobby) &&
                SteamBootstrap.IsSteamInitialized)
            {
                SteamMatchmaking.LeaveLobby(lateLobbyId);
                Debug.LogWarning("시간 초과 후 생성된 Steam 로비를 떠났습니다.");
            }
            return;
        }

        request.End();
        if (ioFailure)
        {
            Debug.LogError("Steam 로비 생성 응답을 받는 중 통신 오류가 발생했습니다.");
            OnLobbyFailed?.Invoke(LobbyFailure.LobbyCreateFailed);
            return;
        }

        OnLobbyCreated(callback);
    }

    /// <summary>
    /// 스팀 서버가 로비를 다 만들고 나서 호출해주는 콜백
    /// </summary>
    /// <param name="callback"></param>
    private void OnLobbyCreated(LobbyCreated_t callback)
    {
        if(callback.m_eResult != EResult.k_EResultOK)
        {
            Debug.LogError($"Steam 로비 생성 실패: {callback.m_eResult}");
            OnLobbyFailed?.Invoke(LobbyFailure.LobbyCreateFailed);
            return;
        }

        var createdLobbyId = new CSteamID(callback.m_ulSteamIDLobby);
        if (!createdLobbyId.IsValid())
        {
            Debug.LogError("생성된 Steam 로비 ID가 유효하지 않습니다.");
            OnLobbyFailed?.Invoke(LobbyFailure.LobbyCreateFailed);
            return;
        }

        if (!SteamBootstrap.IsSteamInitialized || !SteamUser.BLoggedOn())
        {
            AbandonCreatedLobby(createdLobbyId, LobbyFailure.SteamOffline, "Steam 서버 연결이 끊겨 생성된 로비를 사용할 수 없습니다.");
            return;
        }
        var manager = NetworkManager.Singleton;
        if (manager == null || manager.IsListening || manager.ShutdownInProgress)
        {
            AbandonCreatedLobby(createdLobbyId, LobbyFailure.LobbyCreateFailed, "네트워크를 시작할 수 없어 생성된 Steam 로비를 떠납니다.");
            return;
        }

        // 호스트 본인의 Steam ID를 가져와서 문자열로 변환
        string hostSteamId = SteamUser.GetSteamID().ToString();

        // 방금 만들어진 로비(m_ulSteamIDLobby)에 방장 주소 기록
        if (!SteamMatchmaking.SetLobbyData(createdLobbyId, HOST_STEAM_ID_KEY, hostSteamId))
        {
            AbandonCreatedLobby(createdLobbyId, LobbyFailure.LobbyCreateFailed, "호스트의 Steam ID를 로비 데이터에 저장하지 못했습니다.");
            return;
        }

        // 방장이 서버 겸 클라이언트로 네트워크 통신 시작
        if (!manager.StartHost())
        {
            AbandonCreatedLobby(createdLobbyId, LobbyFailure.LobbyCreateFailed, "호스트 시작에 실패해 생성된 Steam 로비를 떠납니다.");
            return;
        }

        currentLobbyId = createdLobbyId;
        Debug.Log("스팀 로비 생성 성공!");

        // 로비가 완료되면 UI 갱신
        OnLobbyReady?.Invoke();
    }

    /// <summary>
    /// 로비에 참여하는 클라이언트 대상 콜백 함수
    /// </summary>
    /// <param name="callback"></param>
    private void OnLobbyEntered(LobbyEnter_t callback)
    {
        if (callback.m_EChatRoomEnterResponse != (uint)EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess)
        {
            Debug.LogError("입장 실패!");
            OnLobbyFailed?.Invoke(LobbyFailure.LobbyJoinFailed);
            return;
        }

        var lobbyId = new CSteamID(callback.m_ulSteamIDLobby);

        // 참가 중 기존 호스트가 떠나 게스트가 소유자가 되었는지 확인
        bool isMyLobby = SteamMatchmaking.GetLobbyOwner(lobbyId) == SteamUser.GetSteamID();
        if (isMyLobby)
        {
            Debug.LogWarning("로비 참가 중 소유자가 변경되어 참가를 취소합니다.");
            LeaveLobby(lobbyId);
            OnLobbyFailed?.Invoke(LobbyFailure.LobbyJoinFailed);
            return;
        }

        // 호스트가 적어둔 주소를 HostAddress 라는 Key로 꺼내옴
        string hostSteamId = SteamMatchmaking.GetLobbyData(lobbyId, HOST_STEAM_ID_KEY);
        if (!ulong.TryParse(hostSteamId, out ulong parsedHostId) || parsedHostId == 0)
        {
            AbandonJoinedLobby(lobbyId, "호스트 Steam ID가 올바르지 않습니다!");
            return;
        }

        // Transport가 Steam 통신에 사용할 SteamNetworkingSocketsTransport인지 확인
        var manager = NetworkManager.Singleton;
        if (manager == null)
        {
            AbandonJoinedLobby(lobbyId, "NetworkManager를 찾을 수 없습니다.");
            return;
        }

        var transport = manager.NetworkConfig.NetworkTransport as SteamNetworkingSocketsTransport;
        if (transport == null)
        {
            AbandonJoinedLobby(lobbyId, "Transport가 Null 입니다!");
            return;
        }

        // Transport에 연결할 Host Id를 제공
        transport.ConnectToSteamID = parsedHostId;

        // 현재 로비 아이디 캐싱
        currentLobbyId = lobbyId;

        // 설정한 호스트 ID로 NGO 클라이언트로 접속 시작
        if (!manager.StartClient())
        {
            AbandonJoinedLobby(lobbyId, "NGO 클라이언트를 시작하지 못했습니다.");
            return;
        }

        // 로비는 유효하지만 NGO 클라이언트 연결이 완료되지 않은 상태
        if (!manager.IsConnectedClient)
        {
            EndHostConnectionWait();
            request.Begin(LobbyRequestKind.ConnectToHost, currentLobbyId.m_SteamID, Now);
        }

        Debug.Log($"로비 입장 성공! 호스트 ID는 : {hostSteamId}");
    }

    /// <summary>
    /// 초대 수락, 로비 참가 요청 콜백
    /// </summary>
    /// <param name="callback"></param>
    private void OnLobbyJoinRequested(GameLobbyJoinRequested_t callback)
    {
        JoinLobby(callback.m_steamIDLobby);
    }

    /// <summary>
    /// 호스트가 로비 데이터에 자기 Steam ID를 남겼는지. 남기기 전에 참가하면 호스트에 접속할 수 없어 참가에 실패한다.
    /// 자동 테스트 게스트(S-801)는 이것이 참이 된 뒤 참가한다.
    /// </summary>
    public static bool HasHostData(CSteamID lobbyId)
    {
        return !string.IsNullOrEmpty(SteamMatchmaking.GetLobbyData(lobbyId, HOST_STEAM_ID_KEY));
    }

    /// <summary>
    /// 로비에 참가한다. 초대 수락과 자동 테스트 모드(S-801)가 같은 경로를 쓴다.
    /// </summary>
    public void JoinLobby(CSteamID lobbyId)
    {
        var manager = NetworkManager.Singleton;

        if (manager == null)
        {
            Debug.LogError("NetworkManager를 찾을 수 없습니다.");
            OnLobbyFailed?.Invoke(LobbyFailure.LobbyJoinFailed);
            return;
        }

        // Steam 준비 대기·다른 로비 요청 중이거나 로비에 있을 때, NGO가 실행 혹은 종료 중일 때 새 참가 요청을 무시
        if (!LobbyRequestRules.CanJoin(steamWait.IsWaiting, request.Kind, currentLobbyId.IsValid(), manager.IsListening, manager.ShutdownInProgress))
        {
            Debug.LogError("이미 로비를 사용 중이거나 네트워크가 종료 중입니다.");
            return;
        }

        // 사용 중 검사 뒤에 확인해, 대기방에 있는 동안에는 오류 팝업을 띄우지 않는다.
        if (!SteamBootstrap.IsSteamInitialized || !SteamUser.BLoggedOn())
        {
            Debug.LogWarning("Steam 서버에 연결되지 않아 로비에 참가할 수 없습니다.");
            OnLobbyFailed?.Invoke(LobbyFailure.SteamOffline);
            return;
        }

        var call = SteamMatchmaking.JoinLobby(lobbyId);
        if (call == SteamAPICall_t.Invalid)
        {
            Debug.LogError("Steam 로비 참가 요청을 시작하지 못했습니다.");
            OnLobbyFailed?.Invoke(LobbyFailure.LobbyJoinFailed);
            return;
        }

        int ticket = request.Begin(LobbyRequestKind.Join, lobbyId.m_SteamID, Now);
        AwaitCall<LobbyEnter_t>(call, (result, ioFailure) => OnLobbyJoinResult(ticket, lobbyId, result, ioFailure));
    }

    private void OnLobbyJoinResult(int ticket, CSteamID requestedLobbyId, LobbyEnter_t result, bool ioFailure)
    {
        bool entered = !ioFailure &&
            result.m_EChatRoomEnterResponse == (uint)EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess;
        var resultLobbyId = new CSteamID(result.m_ulSteamIDLobby);

        if (!request.IsCurrent(ticket))
        {
            // 같은 로비를 다시 사용 중이면 오래된 응답으로 현재 연결을 끊지 않는다.
            if (LobbyRequestRules.ShouldLeaveLateLobby(entered && resultLobbyId.IsValid(), resultLobbyId.m_SteamID, currentLobbyId.m_SteamID, request.Kind, request.Lobby) &&
                SteamBootstrap.IsSteamInitialized)
                SteamMatchmaking.LeaveLobby(resultLobbyId);
            return;
        }

        request.End();
        if (ioFailure || resultLobbyId != requestedLobbyId)
        {
            if (SteamBootstrap.IsSteamInitialized)
            {
                if (requestedLobbyId.IsValid())
                    SteamMatchmaking.LeaveLobby(requestedLobbyId);
                if (entered && resultLobbyId.IsValid() && resultLobbyId != requestedLobbyId)
                    SteamMatchmaking.LeaveLobby(resultLobbyId);
            }
            Debug.LogError("Steam 로비 참가 응답을 확인하지 못했습니다.");
            OnLobbyFailed?.Invoke(LobbyFailure.LobbyJoinFailed);
            return;
        }

        // 이전 요청의 늦은 성공으로 이미 들어간 동일 로비도 정리한다.
        if (!entered && SteamBootstrap.IsSteamInitialized && requestedLobbyId.IsValid())
            SteamMatchmaking.LeaveLobby(requestedLobbyId);

        OnLobbyEntered(result);
    }

    /// <summary>
    /// 로비 연결 콜백, Steam이 아닌 NGO 콜백을 사용한다.
    /// </summary>
    /// <param name="manager"></param>
    /// <param name="data"></param>
    private void OnLobbyConnected(NetworkManager manager, ConnectionEventData data)
    {
        Debug.Log(
            $"[NGO 연결 이벤트] 종류: {data.EventType}, " +
            $"ClientId: {data.ClientId}, " +
            $"IsServer: {manager.IsServer}, " +
            $"IsListening: {manager.IsListening}, " +
            $"ShutdownInProgress: {manager.ShutdownInProgress}"
         );

        // 게스트의 NGO 연결이 완료되면 대기방을 연다.
        if (data.EventType == ConnectionEvent.ClientConnected && !manager.IsServer)
        {
            EndHostConnectionWait();
            OnLobbyReady?.Invoke();
        }
    }

    private void OnClientStopped(bool wasHost)
    {
        // 연결 대기 중에 멈췄으면 호스트에 연결하지 못한 것이다. Steam 전송이 NGO 대기 시간보다 먼저
        // 연결 시도를 끊는 경우도 NGO 연결 시간 초과로 알린다 (S-403).
        bool wasConnecting = EndHostConnectionWait();

        if (!currentLobbyId.IsValid())
            return;

        Debug.LogWarning(wasHost ? "호스트의 NGO 네트워크가 종료되었습니다." : "게스트의 NGO 클라이언트가 종료되었습니다.");
        LeaveLobby();

        if (wasConnecting)
            OnLobbyFailed?.Invoke(LobbyFailure.HostConnectionTimeout);
    }

    private void OnSteamServersDisconnected(SteamServersDisconnected_t callback)
    {
        Debug.LogWarning($"Steam 서버 연결이 끊어졌습니다. 재연결을 기다립니다: {callback.m_eResult}");

        // 생성·참가 응답은 포기하고, 늦게 오는 응답은 끝난 요청으로 정리한다. 호스트 연결 대기는 NGO가 판단하므로 그대로 둔다.
        switch (request.Kind)
        {
            case LobbyRequestKind.Create:
                request.End();
                OnLobbyFailed?.Invoke(LobbyFailure.SteamOffline);
                break;
            case LobbyRequestKind.Join:
                // 참가는 요청한 로비 ID가 있으므로 그 로비를 떠난다. 생성은 응답 전이라 떠날 로비 ID가 없다.
                var lobbyId = new CSteamID(request.Lobby);
                request.End();
                if (SteamBootstrap.IsSteamInitialized && lobbyId.IsValid())
                    SteamMatchmaking.LeaveLobby(lobbyId);
                OnLobbyFailed?.Invoke(LobbyFailure.SteamOffline);
                break;
        }
    }

    private void OnSteamServersConnected(SteamServersConnected_t callback)
    {
        Debug.Log("Steam 서버 연결이 복구되었습니다.");
    }

    #endregion

    #region Helpers

    private bool RegisterNetworkCallbacks(NetworkManager manager)
    {
        if (manager == null)
            return false;
        // Steam이 다시 초기화되어 RegisterCallbacks가 다시 불려도 한 번만 등록한다.
        if (registeredNetworkManager == manager)
            return true;

        registeredNetworkManager = manager;
        manager.OnConnectionEvent -= OnLobbyConnected;
        manager.OnConnectionEvent += OnLobbyConnected;
        manager.OnClientStopped -= OnClientStopped;
        manager.OnClientStopped += OnClientStopped;
        return true;
    }

    /// <summary>Steam 비동기 요청의 응답을 기다린다. 응답이 오면 CallResult를 정리하고 onResult를 부른다.</summary>
    private void AwaitCall<T>(SteamAPICall_t call, Action<T, bool> onResult)
    {
        CallResult<T> callResult = null;
        callResult = CallResult<T>.Create((result, ioFailure) =>
        {
            pendingCalls.Remove(callResult);
            callResult.Dispose();
            onResult(result, ioFailure);
        });
        pendingCalls.Add(callResult);
        callResult.Set(call);
    }

    private void OnRequestTimedOut(LobbyRequestKind kind, CSteamID lobbyId)
    {
        switch (kind)
        {
            case LobbyRequestKind.Create:
                Debug.LogWarning("Steam 로비 생성 응답 시간이 초과되었습니다.");
                OnLobbyFailed?.Invoke(LobbyFailure.LobbyCreateTimeout);
                break;
            case LobbyRequestKind.Join:
                // Steam 요청은 취소할 수 없으므로 늦게 도착하는 결과도 계속 감시한다.
                if (SteamBootstrap.IsSteamInitialized && lobbyId.IsValid())
                    SteamMatchmaking.LeaveLobby(lobbyId);
                Debug.LogWarning("Steam 로비 참가 응답 시간이 초과되었습니다.");
                OnLobbyFailed?.Invoke(LobbyFailure.LobbyJoinTimeout);
                break;
            case LobbyRequestKind.ConnectToHost:
                var manager = NetworkManager.Singleton;
                if (currentLobbyId != lobbyId || manager != null && manager.IsConnectedClient)
                    return;

                Debug.LogWarning("NGO 연결 대기 시간이 초과되었습니다.");
                LeaveLobby();
                OnLobbyFailed?.Invoke(LobbyFailure.HostConnectionTimeout);
                break;
        }
    }

    /// <summary>호스트 NGO 연결 대기를 끝낸다. 기다리던 중이었으면 true다.</summary>
    private bool EndHostConnectionWait()
    {
        if (request.Kind != LobbyRequestKind.ConnectToHost)
            return false;

        request.End();
        return true;
    }

    /// <summary>
    /// 만든 로비를 쓰지 못할 때: 그 Steam 로비만 떠나고(NGO·화면은 건드리지 않는다) 실패를 알린다.
    /// </summary>
    private void AbandonCreatedLobby(CSteamID lobbyId, LobbyFailure failure, string reason)
    {
        if (SteamBootstrap.IsSteamInitialized)
            SteamMatchmaking.LeaveLobby(lobbyId);
        Debug.LogError(reason);
        OnLobbyFailed?.Invoke(failure);
    }

    /// <summary>
    /// 들어간 로비를 쓰지 못할 때: 로비를 떠나고(NGO 종료·대기방 닫기 포함) 참가 실패를 알린다.
    /// </summary>
    private void AbandonJoinedLobby(CSteamID lobbyId, string reason)
    {
        Debug.LogError(reason);
        LeaveLobby(lobbyId);
        OnLobbyFailed?.Invoke(LobbyFailure.LobbyJoinFailed);
    }

    /// <summary>연결된 클라이언트 가운데 준비한 LobbyPlayer를 가진 수.</summary>
    private static int CountReadyPlayers(IReadOnlyList<NetworkClient> clients)
    {
        int ready = 0;
        foreach (var client in clients)
        {
            if (client.PlayerObject != null &&
                client.PlayerObject.TryGetComponent<LobbyPlayer>(out var player) &&
                player.isReady.Value)
                ready++;
        }

        return ready;
    }

    /// <summary>
    /// 친구에게 초대를 보내는 메서드. 친구 초대 팝업과 자동 테스트 모드(S-801)가 쓴다.
    /// </summary>
    /// <param name="friendId"></param>
    public void SendInvite(CSteamID friendId)
    {
        if (!currentLobbyId.IsValid()) return;

        bool sent = SteamMatchmaking.InviteUserToLobby(currentLobbyId, friendId);
        if (!sent)
            Debug.LogWarning("로비 초대를 보내지 못했습니다.");
    }

    #endregion

}
