using UnityEngine;

public class UI_Popup : MonoBehaviour
{
    public void Close()
    {
        if (UIManager.Instance != null)
        {
            UIManager.Instance.ClosePopup(this);
        }
    }
}
