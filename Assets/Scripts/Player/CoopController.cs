using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 두 플레이어의 입력·이동·합체·분리와 전진을 맡는다.
/// 한 기기 로컬 플레이(MVP, D-007)는 키보드 입력에 누른 시각(프레임 시각)을 붙여
/// <see cref="CoopInputTimeline"/>(전송 여유 0)과 <see cref="CoopLanes"/>로 판정한다 (D-018).
/// 온라인(S-402, D-024)에서 호스트는 Player1을 조작하고 자기 입력과 게스트 입력을 같은 판정 코드로 판정하며,
/// 게스트는 Player2 입력을 호스트로 보내고 호스트가 판정한 레일을 받은 대로 보여 준다.
/// 전진 위치는 출발 시각부터 지난 시간으로 계산한다. 로컬은 프레임 시각, 온라인은 공통 시간(호스트 시계)을 쓴다.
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
    [Tooltip("온라인 호스트는 입력을 누른 시각 + 이 시간(초)에 반영한다. 호스트 자신의 입력도 기다린다. 한 기기 로컬 플레이는 0을 쓴다. 2PC 플레이 테스트로 조정한다 (D-018, D-024).")]
    [SerializeField, Min(0f)] private float transmissionMarginSeconds = 0.06f;
    [Tooltip("반영 예정 시각보다 이 시간(초) 이상 늦게 도착한 입력은 버리고, 미만이면 도착한 순간에 반영한다. 2PC 플레이 테스트로 조정한다 (D-018, D-024).")]
    [SerializeField, Min(0f)] private float lateInputLimitSeconds = 0.1f;

    // 한 기기 로컬 플레이는 전송 여유가 0이라 누른 시각에 바로 판정한다 (D-018). 로컬도 온라인과 같은 입력 계층을 거친다 (D-022).
    private const float LOCAL_TRANSMISSION_MARGIN_SECONDS = 0f;

    private const int PLAYER1 = 0;
    private const int PLAYER2 = 1;

    private CoopLanes lanes;
    private CoopInputTimeline timeline;
    private Vector3 player1StartPosition;
    private Vector3 player2StartPosition;
    private int player1StartLane;
    private int player2StartLane;

    private OnlineRole role = OnlineRole.Local;
    private InGameNetwork network;
    private double? attemptStartTime;

    // 호스트: 마지막으로 알린 판정 결과. 게스트: 호스트에게 받은 판정 결과.
    private LaneSnapshot publishedLanes;
    private LaneSnapshot hostLanes;

    /// <summary>입력을 판정한 시각마다 이동·분리 결과를 알린다. 로컬은 키보드가 있으면 프레임마다 한 번이다 (암살 판정, D-015). 게스트는 판정하지 않는다.</summary>
    public event Action<CoopStepResult> Stepped;

    /// <summary>호스트가 판정한 레일·합체 상태가 바뀌면 판정 시각과 함께 알린다 (게스트에 보냄, S-402).</summary>
    public event Action<double, LaneSnapshot> LanesJudged;

    public float ForwardSpeed => forwardSpeed;

    /// <summary>온라인 호스트가 입력에 더하는 전송 여유(초). 로컬은 쓰지 않는다.</summary>
    public float TransmissionMarginSeconds => transmissionMarginSeconds;

    /// <summary>반영 예정 시각보다 이만큼 이상 늦게 도착한 입력은 버린다(초).</summary>
    public float LateInputLimitSeconds => lateInputLimitSeconds;

    public OnlineRole Role => role;

    /// <summary>
    /// 지금 시각. 로컬은 프레임 시각(<see cref="Time.time"/>), 온라인은 공통 시간(호스트 시계)이다. 한 프레임 안에서는 같은 값이다.
    /// </summary>
    public double ClockNow => role == OnlineRole.Local || network == null ? Time.time : network.Now;

    /// <summary>이번 시도의 출발 시각. 온라인에서 호스트가 정하기 전에는 null이고, 그동안 시작 위치에서 기다린다.</summary>
    public double? AttemptStartTime => attemptStartTime;

    /// <summary>지금 두 플레이어 위치를 계산한 시각. 게임 오버 때 게스트가 이 시각으로 위치를 맞춘다.</summary>
    public double PositionTime { get; private set; }

    /// <summary>합체가 확정되었는지. 합체 확인 중에는 false다 (D-018).</summary>
    public bool IsMerged => lanes != null && (role == OnlineRole.Guest ? hostLanes.Merged : lanes.IsMerged);

    /// <summary>Player1의 현재 레일(1~3). 시작하지 못했으면 0이다 (S-801 자동 테스트 로그).</summary>
    public int Player1Lane => lanes == null ? 0 : role == OnlineRole.Guest ? hostLanes.Player1Lane : lanes.Player1Lane;

    /// <summary>Player2의 현재 레일(1~3). 시작하지 못했으면 0이다 (S-801 자동 테스트 로그).</summary>
    public int Player2Lane => lanes == null ? 0 : role == OnlineRole.Guest ? hostLanes.Player2Lane : lanes.Player2Lane;

    /// <summary>
    /// 두 플레이어가 같은 레일에 있으면 지금 분리할 때 각자 갈 레일(1~3)을 주고 true를 반환한다 (D-021 표시).
    /// 설정 오류로 시작하지 못했거나 다른 레일에 있으면 false다. 게스트는 호스트가 보낸 값을 준다.
    /// </summary>
    public bool TryGetSplitLanes(out int player1Lane, out int player2Lane)
    {
        if (lanes == null)
        {
            player1Lane = 0;
            player2Lane = 0;
            return false;
        }

        if (role == OnlineRole.Guest)
        {
            player1Lane = hostLanes.SameLane ? hostLanes.Player1SplitLane : hostLanes.Player1Lane;
            player2Lane = hostLanes.SameLane ? hostLanes.Player2SplitLane : hostLanes.Player2Lane;
            return hostLanes.SameLane;
        }

        return lanes.TryGetSplitLanes(out player1Lane, out player2Lane);
    }

    /// <summary>진행 거리(TravelledDistance)의 기준인 Player1 시작 Z.</summary>
    public float StartZ => player1StartPosition.z;

    /// <summary>시작 위치에서 실제로 전진한 거리. 설정 오류로 시작하지 못했으면 0이다.</summary>
    public float TravelledDistance => lanes == null ? 0f : player1.position.z - player1StartPosition.z;

    /// <summary>이번 시도의 출발 시각부터 time까지 전진한 거리.</summary>
    public float DistanceAt(double time)
    {
        return OnlineStageRules.DistanceAt(time, attemptStartTime, forwardSpeed);
    }

    private void Awake()
    {
        if (player1 == null || player2 == null)
        {
            Debug.LogError("두 플레이어를 설정해야 합니다.", this);
            enabled = false;
            return;
        }

        player1StartLane = LaneFromX(player1.position.x);
        player2StartLane = LaneFromX(player2.position.x);
        if (player1StartLane == player2StartLane)
        {
            Debug.LogError("두 플레이어는 서로 다른 레일에서 시작해야 합니다.", this);
            enabled = false;
            return;
        }

        lanes = new CoopLanes(player1StartLane, player2StartLane);
        timeline = new CoopInputTimeline(lanes);
        hostLanes = LaneSnapshot.AtStart(player1StartLane, player2StartLane);
        publishedLanes = LaneSnapshot.From(lanes);
        AlignPlayers();
        player1StartPosition = player1.position;
        player2StartPosition = player2.position;

        // 씬 오브젝트의 Awake 순서는 정해져 있지 않아 InGameNetwork가 먼저 온라인으로 전환했을 수 있다. 그때는 출발 시각을 기다린다.
        attemptStartTime = role == OnlineRole.Local ? ClockNow : (double?)null;
        PositionTime = ClockNow;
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
    /// 온라인 인게임으로 전환한다 (S-402). 첫 Update 전에 불러, 호스트가 출발 시각을 정할 때까지 시작 위치에서 기다린다.
    /// 이 컴포넌트의 Awake보다 먼저 불려도 된다.
    /// </summary>
    public void AttachNetwork(InGameNetwork inGameNetwork, OnlineRole onlineRole)
    {
        network = inGameNetwork;
        role = onlineRole;
        if (role != OnlineRole.Local) attemptStartTime = null;
    }

    /// <summary>
    /// 두 플레이어 위치와 합체 상태·분리 기록·쿨타임을 스테이지 시작 상태로 되돌린다 (재시도).
    /// 로컬은 지금 바로 다시 출발하고, 온라인은 <see cref="BeginAttempt"/>로 출발 시각을 받을 때까지 기다린다.
    /// </summary>
    public void ResetToStart()
    {
        if (lanes == null) return;

        player1.position = player1StartPosition;
        player2.position = player2StartPosition;
        timeline.Clear();
        lanes.ResetToStart();
        hostLanes = LaneSnapshot.AtStart(player1StartLane, player2StartLane);

        // 시작 상태는 출발 메시지로 맞추므로 따로 알리지 않는다. 이후 바뀐 판정만 출발 메시지 뒤에 보낸다.
        publishedLanes = LaneSnapshot.From(lanes);
        attemptStartTime = role == OnlineRole.Local ? ClockNow : (double?)null;
        PositionTime = ClockNow;
    }

    /// <summary>온라인 시도를 startTime에 출발하도록 시작 상태로 되돌리고 켠다 (S-402, D-024).</summary>
    public void BeginAttempt(double startTime)
    {
        if (lanes == null) return;

        ResetToStart();
        attemptStartTime = startTime;
        enabled = true;
    }

    /// <summary>게스트: 호스트가 멈춘 시각의 위치로 맞추고 멈춘다 (게임 오버·클리어, D-024).</summary>
    public void StopAt(double time)
    {
        enabled = false;
        if (lanes == null || attemptStartTime == null) return;

        SetForwardPosition(time);
        AlignPlayers();
    }

    /// <summary>
    /// 이 PC가 조작하는 플레이어의 입력을 pressedTime(공통 시간)에 누른 것으로 넣는다 (온라인 키보드·자동 테스트, S-402).
    /// 호스트는 Player1 입력을 전송 여유를 더해 판정하고, 게스트는 Player2 입력을 호스트로 보낸다. 출발 전이면 버린다.
    /// </summary>
    public void SubmitOwnInput(int move, bool split, double pressedTime)
    {
        if (lanes == null || !isActiveAndEnabled || role == OnlineRole.Local) return;
        if (!OnlineStageRules.AcceptsInput(pressedTime, attemptStartTime)) return;
        if (move == 0 && !split) return;

        if (role == OnlineRole.Guest)
        {
            if (network != null) network.SendGuestInput(pressedTime, move, split);
            return;
        }

        double now = ClockNow;
        timeline.Receive(new CoopInput(PLAYER1, move, split), (float)Math.Min(pressedTime, now), (float)now,
            transmissionMarginSeconds, lateInputLimitSeconds);
    }

    /// <summary>
    /// 호스트: 게스트가 pressedTime에 누른 Player2 입력이 지금 도착했다 (S-402). 처리 결과와 추가 지연을 돌려준다.
    /// 진행 중이 아니거나 출발 전에 누른 입력이면 <see cref="GuestInputOutcome.Ignored"/>다.
    /// </summary>
    public GuestInputOutcome ReceiveGuestInput(double pressedTime, int move, bool split, out double extraDelay)
    {
        double arrival = ClockNow;
        double pressed = OnlineStageRules.ClampPressedTime(pressedTime, arrival);
        extraDelay = OnlineStageRules.ExtraDelay(pressed, arrival, transmissionMarginSeconds);
        if (lanes == null || !isActiveAndEnabled || role != OnlineRole.Host || !OnlineStageRules.AcceptsInput(pressed, attemptStartTime))
            return GuestInputOutcome.Ignored;

        bool accepted = timeline.Receive(new CoopInput(PLAYER2, Math.Sign(move), split), (float)pressed, (float)arrival,
            transmissionMarginSeconds, lateInputLimitSeconds);
        return OnlineStageRules.ClassifyGuestInput(accepted, (float)pressed, (float)arrival, transmissionMarginSeconds);
    }

    /// <summary>게스트: 호스트가 판정한 레일·합체 상태를 받은 대로 보여 준다 (S-402).</summary>
    public void ApplyHostLanes(LaneSnapshot snapshot)
    {
        if (lanes == null || role != OnlineRole.Guest) return;

        hostLanes = snapshot;
        AlignPlayers();
    }

    private void Update()
    {
        // Awake에서 설정 오류로 꺼진 뒤 Inspector에서 다시 켜진 경우
        if (lanes == null) return;

        // 온라인은 호스트가 출발 시각을 정할 때까지 시작 위치에서 기다린다 (D-024).
        if (!(attemptStartTime is double start)) return;

        double now = ClockNow;
        SetForwardPosition(now);

        Keyboard keyboard = Keyboard.current;
        if (keyboard != null)
        {
            if (role == OnlineRole.Local) ReadLocalKeyboard(keyboard);
            else if (now >= start) ReadOwnKeyboard(keyboard, now);
        }

        if (role == OnlineRole.Guest)
        {
            AlignPlayers();
            return;
        }

        // 입력이 없는 프레임에도 판정해야 확인 시간이 지난 합체를 확정한다.
        IReadOnlyList<TimedCoopStep> steps = timeline.Advance((float)now, moveCooldownSeconds, mergeConfirmSeconds);

        AlignPlayers();
        for (int i = 0; i < steps.Count; i++) Stepped?.Invoke(steps[i].Result);

        if (role == OnlineRole.Host) PublishLanesIfChanged(steps, now);
    }

    /// <summary>한 기기에서 두 플레이어 키를 함께 읽는다. 이번 프레임에 누른 입력은 프레임 시각에 누른 것으로 본다.</summary>
    private void ReadLocalKeyboard(Keyboard keyboard)
    {
        // 한 기기에서는 누가 분리 키를 눌렀는지 구분할 수 없어 두 플레이어가 같은 시각에 분리한 것으로 넘긴다.
        // 분리 시각이 같으면 분리한 플레이어가 없으므로 로컬에서는 암살이 기록되지 않는다 (D-019).
        bool split = keyboard[splitKey].wasPressedThisFrame;
        ReceiveLocalInput(new CoopInput(PLAYER1, ReadMove(keyboard, player1LeftKey, player1RightKey), split));
        ReceiveLocalInput(new CoopInput(PLAYER2, ReadMove(keyboard, player2LeftKey, player2RightKey), split));
    }

    /// <summary>온라인은 두 키 묶음 모두로 자기 플레이어를 움직인다 (D-024).</summary>
    private void ReadOwnKeyboard(Keyboard keyboard, double now)
    {
        bool left = keyboard[player1LeftKey].wasPressedThisFrame || keyboard[player2LeftKey].wasPressedThisFrame;
        bool right = keyboard[player1RightKey].wasPressedThisFrame || keyboard[player2RightKey].wasPressedThisFrame;
        int move = left == right ? 0 : left ? -1 : 1;
        SubmitOwnInput(move, keyboard[splitKey].wasPressedThisFrame, now);
    }

    /// <summary>한 기기의 입력은 누른 순간 도착하고 전송 여유 없이 판정한다 (D-018).</summary>
    private void ReceiveLocalInput(CoopInput input)
    {
        timeline.Receive(input, Time.time, Time.time, LOCAL_TRANSMISSION_MARGIN_SECONDS, lateInputLimitSeconds);
    }

    /// <summary>호스트: 판정한 레일·합체 상태가 바뀌었으면 알린다. 입력을 판정했으면 마지막 판정 시각, 합체 확정만 있으면 지금 시각이다.</summary>
    private void PublishLanesIfChanged(IReadOnlyList<TimedCoopStep> steps, double now)
    {
        LaneSnapshot current = LaneSnapshot.From(lanes);
        if (current.Equals(publishedLanes)) return;

        publishedLanes = current;
        LanesJudged?.Invoke(steps.Count > 0 ? steps[steps.Count - 1].Time : now, current);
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

    /// <summary>출발 시각부터 time까지 전진한 위치에 두 플레이어를 둔다.</summary>
    private void SetForwardPosition(double time)
    {
        PositionTime = time;
        float distance = DistanceAt(time);
        SetZ(player1, player1StartPosition.z + distance);
        SetZ(player2, player2StartPosition.z + distance);
    }

    private static void SetZ(Transform player, float z)
    {
        Vector3 position = player.position;
        position.z = z;
        player.position = position;
    }

    private void AlignPlayers()
    {
        SetLaneX(player1, Player1Lane);
        SetLaneX(player2, Player2Lane);
    }

    private void SetLaneX(Transform player, int lane)
    {
        Vector3 position = player.position;
        position.x = ObstacleCycle.GetLaneX(lane, centerLaneX, laneSpacing);
        player.position = position;
    }
}
