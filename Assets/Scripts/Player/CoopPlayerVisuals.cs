using TMPro;
using UnityEngine;

/// <summary>
/// 각 플레이어 머리 위의 1P·2P 라벨과 합체 Material로 분리 방향을 보여 준다 (D-021, Game_Design §4 분리·§6 인게임 UI).
/// 판정은 <see cref="CoopController"/>가 하고, 이 컴포넌트는 그 프레임의 판정이 끝난 뒤(LateUpdate) 결과를 보여 주기만 한다.
/// </summary>
public class CoopPlayerVisuals : MonoBehaviour
{
    [SerializeField] private CoopController coopController;
    [Tooltip("Player1·Player2 캡슐의 Renderer. 시작할 때의 Material을 원래 Material로 기억한다.")]
    [SerializeField] private Renderer player1Renderer;
    [SerializeField] private Renderer player2Renderer;

    [Header("Labels")]
    [SerializeField] private TMP_Text player1Label;
    [SerializeField] private TMP_Text player2Label;
    [Tooltip("라벨이 바라볼 카메라. 비우면 Main Camera를 쓴다.")]
    [SerializeField] private Transform cameraTransform;
    [Tooltip("플레이어 위치에서 라벨까지의 높이.")]
    [SerializeField] private float labelHeight = 1.6f;
    [Tooltip("같은 레일에 있을 때 라벨을 분리 시 갈 레일 쪽으로 벌리는 거리.")]
    [SerializeField, Min(0f)] private float labelSpread = 0.5f;
    [SerializeField, Min(0.01f)] private float labelFontSize = 6f;

    [Header("Merged Materials (D-021)")]
    [Tooltip("분리 시 Player1이 왼쪽으로 갈 때의 합체 Material. Player1 색이 왼쪽 반이다.")]
    [SerializeField] private Material mergedPlayer1Left;
    [Tooltip("분리 시 Player2가 왼쪽으로 갈 때의 합체 Material. Player2 색이 왼쪽 반이다.")]
    [SerializeField] private Material mergedPlayer2Left;

    private Material player1Material;
    private Material player2Material;

    private void Awake()
    {
        if (coopController == null || player1Renderer == null || player2Renderer == null)
        {
            Debug.LogError("CoopController와 두 플레이어 Renderer를 설정해야 합니다.", this);
            enabled = false;
            return;
        }

        if (mergedPlayer1Left == null || mergedPlayer2Left == null)
            Debug.LogError("합체 Material(Player1 왼쪽용·Player2 왼쪽용)을 설정해야 합니다. 설정하지 않으면 합체해도 원래 Material로 보입니다.", this);

        player1Material = player1Renderer.sharedMaterial;
        player2Material = player2Renderer.sharedMaterial;
    }

    private void LateUpdate()
    {
        // 카메라를 지정하지 않았으면 Main Camera를 쓴다. 이 컴포넌트보다 늦게 생긴 카메라도 찾도록 찾을 때까지 매 프레임 본다.
        if (cameraTransform == null && Camera.main != null) cameraTransform = Camera.main.transform;

        // 같은 레일(합체 확인 중·합체 중)이면 각 라벨을 분리 시 갈 레일 쪽으로 벌린다. 끝 레일에서 남는 플레이어는 바깥쪽이다.
        bool sameLane = coopController.TryGetSplitLanes(out int lane1, out int lane2);
        float side1 = sameLane ? Mathf.Sign(lane1 - lane2) : 0f;
        PlaceLabel(player1Label, player1Renderer.transform, side1);
        PlaceLabel(player2Label, player2Renderer.transform, -side1);

        // 합체 연출은 확정 뒤에 보여 준다 (D-018). 분리 시 왼쪽으로 갈 플레이어 색이 왼쪽 반이다.
        Material merged = coopController.IsMerged ? (lane1 < lane2 ? mergedPlayer1Left : mergedPlayer2Left) : null;
        player1Renderer.sharedMaterial = merged != null ? merged : player1Material;
        player2Renderer.sharedMaterial = merged != null ? merged : player2Material;
    }

    private void PlaceLabel(TMP_Text label, Transform player, float side)
    {
        if (label == null) return;

        label.fontSize = labelFontSize;
        label.transform.position = player.position + new Vector3(side * labelSpread, labelHeight, 0f);
        if (cameraTransform != null) label.transform.rotation = cameraTransform.rotation;
    }
}
