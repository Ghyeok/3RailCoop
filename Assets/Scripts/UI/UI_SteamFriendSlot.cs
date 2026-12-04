using Steamworks;
using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class UI_SteamFriendSlot : MonoBehaviour
{
    [SerializeField] RawImage friendAvatar;
    [SerializeField] TextMeshProUGUI friendText;
    [SerializeField] Button inviteButton;

    private SteamAvatarImage avatarImage;
    private CSteamID friendId;
    private Callback<AvatarImageLoaded_t> avatarImageLoaded;

    private void Awake()
    {
        avatarImage = new SteamAvatarImage(friendAvatar);
    }

    private void Start()
    {
        avatarImageLoaded = Callback<AvatarImageLoaded_t>.Create(ReloadAvatar);
    }

    /// <summary>
    /// 스팀 친구 UI 요소들과 데이터 연결
    /// </summary>
    /// <param name="friendId"></param>
    /// <param name="onInvite"></param>
    public void Bind(CSteamID friendId, Action<CSteamID> onInvite)
    {
        this.friendId = friendId;

        friendText.text = SteamFriends.GetFriendPersonaName(friendId);
        avatarImage.Show(friendId, keepWhenMissing: false);

        inviteButton.onClick.AddListener(() => onInvite?.Invoke(friendId));
    }

    private void ReloadAvatar(AvatarImageLoaded_t callback)
    {
        if (callback.m_steamID != friendId) return;

        // 다시 받은 아바타가 아직 없으면 지금 그림을 둔다.
        avatarImage.Show(friendId, keepWhenMissing: true);
    }

    private void OnDestroy()
    {
        avatarImageLoaded?.Dispose();

        // 아바타 텍스처는 이 슬롯이 만든 것이라 팝업을 닫을 때 함께 지운다. LobbyScene은 내려가지 않아 자동으로 정리되지 않는다.
        avatarImage.Clear();
    }
}
