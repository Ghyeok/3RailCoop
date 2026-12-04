using Steamworks;
using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

public class LobbyPlayer : NetworkBehaviour
{
    public static event Action<LobbyPlayer> OnLobbyPlayerSpawned;
    public static event Action<LobbyPlayer> OnLobbyPlayerDespawned;

    private static readonly List<LobbyPlayer> spawned = new List<LobbyPlayer>();

    /// <summary>지금 스폰된 LobbyPlayer들. 스폰될 때 더하고 디스폰될 때 뺀다.</summary>
    public static IReadOnlyList<LobbyPlayer> Spawned => spawned;

    /// <summary>도메인을 다시 불러오지 않는 Play 모드 설정에서도 지난 실행의 항목이 남지 않게 실행마다 비운다.</summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSpawned()
    {
        spawned.Clear();
    }

    /// <summary>이 PC의 LobbyPlayer. 아직 스폰되지 않았으면 null이다.</summary>
    public static LobbyPlayer Local
    {
        get
        {
            foreach (LobbyPlayer player in spawned)
            {
                if (player.IsLocalPlayer) return player;
            }
            return null;
        }
    }

    /// <summary>
    /// 준비 상태를 모든 플레이어에게 실시간으로 동기화하는 변수
    /// </summary>
    public NetworkVariable<bool> isReady = new NetworkVariable<bool>(
        false,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server
    );

    /// <summary>
    /// 각 플레이어의 고유 Steam ID를 동기화하기 위한 변수
    /// </summary>
    public NetworkVariable<ulong> steamId = new NetworkVariable<ulong>(
        0,
        NetworkVariableReadPermission.Everyone,
        NetworkVariableWritePermission.Server
        );

    public override void OnNetworkSpawn()
    {
        isReady.OnValueChanged -= OnReadyChanged;
        isReady.OnValueChanged += OnReadyChanged;
        spawned.Add(this);
        OnLobbyPlayerSpawned?.Invoke(this);

        if (IsOwner)
        {
            ulong mySteamId = SteamUser.GetSteamID().m_SteamID;
            SetSteamIdServerRpc(mySteamId );
        }
    }

    [ServerRpc]
    private void SetSteamIdServerRpc(ulong id)
    {
        steamId.Value = id;
    }

    /// <summary>
    /// UI의 [준비 완료] 버튼을 눌렀을 때 호출할 함수
    /// </summary>
    public void ToggleReady()
    {
        if (IsOwner)
        {
            SetReadyServerRpc(!isReady.Value);
        }
    }

    [ServerRpc]
    private void SetReadyServerRpc(bool newReadyState)
    {
        isReady.Value = newReadyState;
    }

    /// <summary>
    /// 호스트: 인게임에서 대기방으로 돌아갈 때 준비를 해제한다 (S-702, D-027).
    /// </summary>
    public void ClearReadyOnServer()
    {
        if (IsServer) isReady.Value = false;
    }

    private void OnReadyChanged(bool prevValue, bool newValue)
    {
        Debug.Log($"준비 상태 변경 : {prevValue} -> {newValue}");
    }

    public override void OnNetworkDespawn()
    {
        spawned.Remove(this);
        OnLobbyPlayerDespawned?.Invoke(this);
        isReady.OnValueChanged -= OnReadyChanged;
    }
}
