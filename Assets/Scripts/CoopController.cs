using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 한 기기에서 두 플레이어를 조작한다 (MVP, D-007). 키보드 입력에 누른 시각(프레임 시각)을 붙여
/// <see cref="CoopInputTimeline"/>(로컬은 전송 여유 0)과 <see cref="CoopLanes"/>로 이동·합체·분리를 판정하고 (D-018),
/// 전진 속도를 한 곳에서 관리한다.
/// </summary>
public class CoopController : MonoBehaviour
{
    [Header("Players")]
    [SerializeField] private Transform player1;
    [SerializeField] private Transform player2;

    [Header("Input")]
    [SerializeField] private Key player1LeftKey = Key.A;
    [SerializeField] private Key player1RightKey = Key.D;
    [SerializeField] private Key player2LeftKey = Key.LeftArrow;
    [SerializeField] private Key player2RightKey = Key.RightArrow;
    [Tooltip("합체 중 누르면 분리한다. 한 기기에서는 두 플레이어가 같은 키를 쓴다.")]
    [SerializeField] private Key splitKey = Key.Space;

    [Header("Lanes")]
    [SerializeField] private float centerLaneX;
    [SerializeField, Min(0.01f)] private float laneSpacing = 4f;

    [Header("Movement")]
    [Tooltip("두 플레이어와 카메라가 함께 쓰는 +Z 전진 속도.")]
    [SerializeField, Min(0f)] private float forwardSpeed = 5f;
    [Tooltip("레일이 바뀐 뒤·분리 직후 다음 이동을 받기까지의 시간(초). 최종값은 플레이 테스트로 정한다 (O-01).")]
    [SerializeField, Min(0f)] private float moveCooldownSeconds = 0.2f;
    [Tooltip("상대가 있는 레일에 들어간 뒤 합체를 확정하기까지 기다리는 시간(초). 이 시간 안에 상대가 떠나면 합체하지 않는다. 최종값은 플레이 테스트로 정한다 (D-018).")]
    [SerializeField, Min(0f)] private float mergeConfirmSeconds = 0.1f;

    [Header("Online (S-402)")]
    [Tooltip("온라인 호스트는 입력을 누른 시각 + 이 시간(초)에 반영한다. 호스트 자신의 입력도 기다린다. 한 기기 로컬 플레이는 0을 쓴다. 실제 연결로 조정한다 (D-018).")]
    [SerializeField, Min(0f)] private float transmissionMarginSeconds = 0.06f;
    [Tooltip("반영 예정 시각보다 이 시간(초) 이상 늦게 도착한 입력은 버리고, 미만이면 도착한 순간에 반영한다. 실제 연결로 조정한다 (D-018).")]
    [SerializeField, Min(0f)] private float lateInputLimitSeconds = 0.1f;

    // 한 기기 로컬 플레이는 전송 여유가 0이라 누른 시각에 바로 판정한다 (D-018). 로컬도 온라인과 같은 입력 계층을 거친다 (D-022).
    private const float LOCAL_TRANSMISSION_MARGIN_SECONDS = 0f;

    private CoopLanes lanes;
    private CoopInputTimeline timeline;
    private Vector3 player1StartPosition;
    private Vector3 player2StartPosition;

    /// <summary>입력을 판정한 시각마다 이동·분리 결과를 알린다. 로컬은 키보드가 있으면 프레임마다 한 번이다 (암살 판정, D-015).</summary>
    public event Action<CoopStepResult> Stepped;

    public float ForwardSpeed => forwardSpeed;

    /// <summary>온라인 호스트가 입력에 더할 전송 여유(초). 로컬은 쓰지 않는다 (S-402에서 연결).</summary>
    public float TransmissionMarginSeconds => transmissionMarginSeconds;

    /// <summary>반영 예정 시각보다 이만큼 이상 늦게 도착한 입력은 버린다(초).</summary>
    public float LateInputLimitSeconds => lateInputLimitSeconds;

    /// <summary>합체가 확정되었는지. 합체 확인 중에는 false다 (D-018).</summary>
    public bool IsMerged => lanes != null && lanes.IsMerged;

    /// <summary>Player1의 현재 레일(1~3). 시작하지 못했으면 0이다 (S-801 자동 테스트 로그).</summary>
    public int Player1Lane => lanes == null ? 0 : lanes.Player1Lane;

    /// <summary>Player2의 현재 레일(1~3). 시작하지 못했으면 0이다 (S-801 자동 테스트 로그).</summary>
    public int Player2Lane => lanes == null ? 0 : lanes.Player2Lane;

    /// <summary>
    /// 두 플레이어가 같은 레일에 있으면 지금 분리할 때 각자 갈 레일(1~3)을 주고 true를 반환한다 (D-021 표시).
    /// 설정 오류로 시작하지 못했거나 다른 레일에 있으면 false다.
    /// </summary>
    public bool TryGetSplitLanes(out int player1Lane, out int player2Lane)
    {
        if (lanes == null)
        {
            player1Lane = 0;
            player2Lane = 0;
            return false;
        }

        return lanes.TryGetSplitLanes(out player1Lane, out player2Lane);
    }

    /// <summary>진행 거리(TravelledDistance)의 기준인 Player1 시작 Z.</summary>
    public float StartZ => player1StartPosition.z;

    /// <summary>시작 위치에서 실제로 전진한 거리. 설정 오류로 시작하지 못했으면 0이다.</summary>
    public float TravelledDistance => lanes == null ? 0f : player1.position.z - player1StartPosition.z;

    private void Awake()
    {
        if (player1 == null || player2 == null)
        {
            Debug.LogError("두 플레이어를 설정해야 합니다.", this);
            enabled = false;
            return;
        }

        int player1StartLane = LaneFromX(player1.position.x);
        int player2StartLane = LaneFromX(player2.position.x);
        if (player1StartLane == player2StartLane)
        {
            Debug.LogError("두 플레이어는 서로 다른 레일에서 시작해야 합니다.", this);
            enabled = false;
            return;
        }

        lanes = new CoopLanes(player1StartLane, player2StartLane);
        timeline = new CoopInputTimeline(lanes);
        AlignPlayers();
        player1StartPosition = player1.position;
        player2StartPosition = player2.position;
    }

    private void OnValidate()
    {
        // 들어간 플레이어는 합체 확인 시간 동안 이동할 수 없어, 쿨타임이 더 짧으면 쿨타임이 끝난 이동 입력도 버려진다 (D-020).
        if (moveCooldownSeconds < mergeConfirmSeconds)
        {
            Debug.LogWarning(
                $"이동 쿨타임({moveCooldownSeconds}초)이 합체 확인 시간({mergeConfirmSeconds}초)보다 짧습니다. "
                + "상대 레일에 들어간 플레이어는 확인 시간 동안 이동할 수 없어, 쿨타임이 끝난 뒤 누른 이동도 확인 중에는 버려집니다 (D-020).",
                this);
        }
    }

    /// <summary>
    /// 두 플레이어 위치와 합체 상태·분리 기록·쿨타임을 스테이지 시작 상태로 되돌린다 (재시도).
    /// </summary>
    public void ResetToStart()
    {
        if (lanes == null) return;

        player1.position = player1StartPosition;
        player2.position = player2StartPosition;
        timeline.Clear();
        lanes.ResetToStart();
    }

    private void Update()
    {
        // Awake에서 설정 오류로 꺼진 뒤 Inspector에서 다시 켜진 경우
        if (lanes == null) return;

        Vector3 forward = Vector3.forward * (forwardSpeed * Time.deltaTime);
        player1.position += forward;
        player2.position += forward;

        // 이번 프레임에 누른 입력은 프레임 시각에 누른 것으로 본다.
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            // 한 기기에서는 누가 분리 키를 눌렀는지 구분할 수 없어 두 플레이어가 같은 시각에 분리한 것으로 넘긴다.
            // 분리 시각이 같으면 분리한 플레이어가 없으므로 로컬에서는 암살이 기록되지 않는다 (D-019).
            bool split = keyboard[splitKey].wasPressedThisFrame;
            ReceiveLocalInput(new CoopInput(0, ReadMove(keyboard, player1LeftKey, player1RightKey), split));
            ReceiveLocalInput(new CoopInput(1, ReadMove(keyboard, player2LeftKey, player2RightKey), split));
        }

        // 입력이 없는 프레임에도 판정해야 확인 시간이 지난 합체를 확정한다.
        IReadOnlyList<TimedCoopStep> steps = timeline.Advance(Time.time, moveCooldownSeconds, mergeConfirmSeconds);

        AlignPlayers();
        for (int i = 0; i < steps.Count; i++) Stepped?.Invoke(steps[i].Result);
    }

    /// <summary>한 기기의 입력은 누른 순간 도착하고 전송 여유 없이 판정한다 (D-018).</summary>
    private void ReceiveLocalInput(CoopInput input)
    {
        timeline.Receive(input, Time.time, Time.time, LOCAL_TRANSMISSION_MARGIN_SECONDS, lateInputLimitSeconds);
    }

    private static int ReadMove(Keyboard keyboard, Key leftKey, Key rightKey)
    {
        bool left = keyboard[leftKey].wasPressedThisFrame;
        bool right = keyboard[rightKey].wasPressedThisFrame;
        if (left == right) return 0;
        return left ? -1 : 1;
    }

    private int LaneFromX(float x)
    {
        // SetLaneX와 같은 변환(ObstacleCycle.GetLaneX)을 거꾸로 적용하고, 레일 밖 위치는 가장 가까운 끝 레일로 본다.
        float leftLaneX = ObstacleCycle.GetLaneX(CoopLanes.LEFT_LANE, centerLaneX, laneSpacing);
        int lane = Mathf.RoundToInt((x - leftLaneX) / laneSpacing) + CoopLanes.LEFT_LANE;
        return Mathf.Clamp(lane, CoopLanes.LEFT_LANE, CoopLanes.RIGHT_LANE);
    }

    private void AlignPlayers()
    {
        SetLaneX(player1, lanes.Player1Lane);
        SetLaneX(player2, lanes.Player2Lane);
    }

    private void SetLaneX(Transform player, int lane)
    {
        Vector3 position = player.position;
        position.x = ObstacleCycle.GetLaneX(lane, centerLaneX, laneSpacing);
        player.position = position;
    }
}
