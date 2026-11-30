using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 원인을 적은 오류 문구와 확인 버튼 하나를 보여 주는 팝업 (S-403).
/// 세부 모양은 O-08 결정 전까지 최소 형태로 둔다.
/// </summary>
public class UI_Popup_Error : MonoBehaviour
{
    [SerializeField] private TMP_Text messageText;
    [SerializeField] private Button confirmButton;

    private Action onConfirm;

    private void Awake()
    {
        confirmButton.onClick.AddListener(Confirm);
    }

    public void Init(string message, Action confirmed)
    {
        messageText.text = message;
        onConfirm = confirmed;
    }

    private void Confirm()
    {
        GetComponent<UI_Popup>().Close();
        onConfirm?.Invoke();
    }
}
