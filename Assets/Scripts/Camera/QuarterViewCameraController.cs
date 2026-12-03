using UnityEngine;

public class QuarterViewCameraController : MonoBehaviour
{
    private enum MovementMode
    {
        FollowTarget,
        ConstantSpeed
    }

    [Header("Rotation")]
    [SerializeField] private float pitch = 25f;
    [SerializeField] private float yaw;
    [SerializeField] private float roll;

    [Header("Movement")]
    [SerializeField] private MovementMode movementMode = MovementMode.FollowTarget;
    [SerializeField] private Transform target;
    [SerializeField] private Vector3 offset = new Vector3(0f, 6f, -6f);
    [Tooltip("ConstantSpeed 모드에서 전진 거리를 가져올 대상. 플레이어가 전진한 거리만큼 따라간다.")]
    [SerializeField] private CoopController forwardSource;

    private Vector3 startPosition;

    private void Awake()
    {
        startPosition = transform.position;
    }

    /// <summary>
    /// 스테이지 시작 위치로 되돌린다 (재시도).
    /// </summary>
    public void ResetToStart()
    {
        transform.position = startPosition;
    }

    private void Start()
    {
        if (movementMode == MovementMode.ConstantSpeed && forwardSource == null)
            Debug.LogError("ConstantSpeed 모드에는 전진 속도를 가져올 CoopController가 필요합니다.", this);
    }

    private void LateUpdate()
    {
        transform.rotation = Quaternion.Euler(pitch, yaw, roll);

        if (movementMode == MovementMode.FollowTarget)
        {
            if (target != null)
                transform.position = target.position + offset;
        }
        else if (forwardSource != null)
        {
            // 플레이어가 전진한 거리만큼 따라간다. 온라인은 전진 위치를 공통 시간으로 계산하므로(게임 오버 때 위치를 맞추는 경우 포함)
            // 프레임 시간을 더하지 않고 같은 거리를 쓴다 (S-402).
            Vector3 position = transform.position;
            position.z = startPosition.z + forwardSource.TravelledDistance;
            transform.position = position;
        }
    }
}
