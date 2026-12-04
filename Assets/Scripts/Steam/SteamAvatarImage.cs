using Steamworks;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// RawImage 하나에 Steam 아바타를 보여 주고, 이 클래스가 만든 텍스처를 바꾸거나 지울 때 파괴한다.
/// LobbyScene은 내려가지 않아 텍스처가 자동으로 정리되지 않으므로, 슬롯은 사라지거나 비울 때 <see cref="Clear"/>를 부른다.
/// </summary>
public sealed class SteamAvatarImage
{
    private readonly RawImage image;
    private Texture2D texture;

    public SteamAvatarImage(RawImage image)
    {
        this.image = image;
    }

    /// <summary>
    /// steamId의 아바타를 보여 준다. Steam이 아직 아바타를 내려받지 못해 텍스처가 없으면,
    /// keepWhenMissing이 true일 때 지금 그림을 그대로 두고 false일 때 비운다.
    /// </summary>
    public void Show(CSteamID steamId, bool keepWhenMissing)
    {
        Texture2D next = SteamAvatarUtility.GetSteamAvatar(steamId);
        if (next == null && keepWhenMissing) return;

        Replace(next);
    }

    /// <summary>보여 주던 아바타를 지우고 텍스처를 파괴한다.</summary>
    public void Clear()
    {
        Replace(null);
    }

    private void Replace(Texture2D next)
    {
        if (texture != null) Object.Destroy(texture);
        texture = next;

        // 슬롯이 파괴될 때는 RawImage가 먼저 파괴되었을 수 있다.
        if (image != null) image.texture = next;
    }
}
