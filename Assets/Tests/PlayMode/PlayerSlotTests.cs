using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 대기방 슬롯이 처음 켜질 때 프리팹의 기본 글자를 지운다 (S-701).
/// Steam 이름·아바타·준비 표시는 [수동] 절차로 확인한다.
/// </summary>
public class PlayerSlotTests
{
    private GameObject root;

    [TearDown]
    public void TearDown()
    {
        if (root != null) Object.Destroy(root);
    }

    [Test]
    public void FirstEnable_ClearsDefaultTextAndHidesHostBadge()
    {
        // 대기방 패널처럼 꺼진 채 만들어 두고 켜서, 처음 켜질 때의 동작을 본다.
        root = new GameObject("PlayerSlot");
        root.SetActive(false);
        var slot = root.AddComponent<UI_PlayerSlot>();

        var nameText = CreateText("Name");
        var hostBadge = CreateText("Host");
        var readyText = CreateText("Ready!");
        SetField(slot, "avatar", CreateChild<RawImage>("Avatar"));
        SetField(slot, "nameText", nameText);
        SetField(slot, "hostBadgeText", hostBadge);
        SetField(slot, "readyStateText", readyText);

        root.SetActive(true);

        Assert.AreEqual(string.Empty, nameText.text, "이름");
        Assert.AreEqual(string.Empty, readyText.text, "준비 상태");
        Assert.IsFalse(hostBadge.gameObject.activeSelf, "호스트 배지");
    }

    private T CreateChild<T>(string name) where T : Component
    {
        var child = new GameObject(name);
        child.transform.SetParent(root.transform, false);
        return child.AddComponent<T>();
    }

    private TextMeshProUGUI CreateText(string defaultText)
    {
        var text = CreateChild<TextMeshProUGUI>(defaultText);
        text.text = defaultText;
        return text;
    }

    private static void SetField(object target, string name, object value)
    {
        FieldInfo field = target.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.IsNotNull(field, name);
        field.SetValue(target, value);
    }
}
