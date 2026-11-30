using System;
using UnityEngine;
using Steamworks;

// SteamLobby보다 먼저 Update해, 같은 프레임의 Steam 준비 대기 판정이 이번 초기화 시도 결과를 보게 한다 (S-403).
// runInBackground가 꺼져 있어 Steam 창을 보는 동안 게임이 멈췄다가 돌아온 첫 프레임에도 그렇다.
[DefaultExecutionOrder(-100)]
public class SteamBootstrap : MonoBehaviour
{
    /// <summary>
    /// 초기화에 실패하면 이 간격(초)으로 다시 시도한다. 버튼과 관계없이 시도해,
    /// 게임 뒤에 켠 Steam에도 게임을 다시 켜지 않고 연결한다 (S-403).
    /// </summary>
    private const double INIT_RETRY_INTERVAL_SECONDS = 1;

    public static bool IsSteamInitialized { get; private set; }

    /// <summary>
    /// Steam 초기화에 성공하면 알린다. 이 이벤트로 늦게 초기화된 Steam의 콜백을 등록한다.
    /// </summary>
    public static event Action SteamInitialized;

    private static SteamBootstrap instance;

    private readonly SteamInitRetry initRetry = new SteamInitRetry(INIT_RETRY_INTERVAL_SECONDS);
    private bool hasLoggedInitFailure;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    private void Awake()
    {
        if(instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        DontDestroyOnLoad(gameObject);

        TryInitializeWhenDue();
    }

    private void Update()
    {
        if (!IsSteamInitialized)
            TryInitializeWhenDue();

        if (IsSteamInitialized)
        {
            SteamAPI.RunCallbacks(); // 매 프레임 스팀 콜백 확인
        }
    }

    private void OnDestroy()
    {
        if (instance != this) return;

        if (IsSteamInitialized)
        {
            SteamAPI.Shutdown();
            IsSteamInitialized = false;
        }

        instance = null;
    }

    /// <summary>
    /// 아직 초기화되지 않았으면 재시도 간격과 관계없이 지금 시도한다.
    /// Create Room처럼 지금 Steam 상태로 판단해야 할 때 쓴다 (S-403).
    /// </summary>
    public static void TryInitializeNow()
    {
        if (!IsSteamInitialized && instance != null)
            instance.TryInitialize();
    }

    private void TryInitializeWhenDue()
    {
        if (initRetry.ShouldTry(Time.realtimeSinceStartupAsDouble))
            TryInitialize();
    }

    private void TryInitialize()
    {
        var result = SteamAPI.InitEx(out string errorMessage);
        IsSteamInitialized = result == ESteamAPIInitResult.k_ESteamAPIInitResult_OK;

        if (IsSteamInitialized)
        {
            Debug.Log($"스팀 연결 성공! 현재 사용자: {SteamFriends.GetPersonaName()}");
            SteamInitialized?.Invoke();
        }
        else if (!hasLoggedInitFailure)
        {
            // 재시도마다 남기지 않고 처음 실패만 남긴다.
            hasLoggedInitFailure = true;
            Debug.LogError("스팀 연결 실패! PC에 스팀 클라이언트가 켜져 있고 로그인되어 있는지 확인하세요. " +
                $"{INIT_RETRY_INTERVAL_SECONDS}초마다 다시 시도합니다. ({result}: {errorMessage})");
        }
    }
}
