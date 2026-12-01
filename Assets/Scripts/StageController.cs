using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 스테이지 진행·게임 오버·재시도·클리어 흐름을 연결한다.
/// 상태 전이 규칙은 <see cref="StageRun"/>이 맡고, 이 컴포넌트는 씬 오브젝트를 멈추거나 시작 상태로 되돌린다.
/// 사망·암살 기록(<see cref="KillDeathRecord"/>)과 진행 바(<see cref="StageProgress"/>)를 상단 UI에 표시한다 (D-015).
/// 온라인(S-402, D-024)에서는 호스트만 충돌·게임 오버·클리어를 판정해 알리고, 게스트는 받은 상태를 따른다.
/// 재시도는 호스트만 하며 두 PC가 호스트가 정한 출발 시각에 함께 다시 출발한다.
/// 사망·암살 기록도 호스트만 판정하고, 게스트는 호스트가 보낸 횟수를 그대로 표시한다 (S-601).
/// 온라인 게임 오버·클리어 화면에서 호스트가 Esc를 누르면 대기방 복귀를 요청한다(<see cref="ReturnToRoomRequested"/>, S-702, D-027).
/// </summary>
public class StageController : MonoBehaviour
{
    [SerializeField] private CoopController coopController;
    [SerializeField] private ObstacleSpawner obstacleSpawner;
    [SerializeField] private QuarterViewCameraController cameraController;
    [Tooltip("순서대로 Player1, Player2의 히트박스. 사망 기록을 이 순서로 플레이어에 맞춘다.")]
    [SerializeField] private PlayerHitbox[] playerHitboxes = new PlayerHitbox[0];
    [SerializeField] private TMP_Text messageText;

    [Header("Top UI (D-015)")]
    [SerializeField] private TMP_Text player1RecordText;
    [SerializeField] private TMP_Text player2RecordText;
    [Tooltip("진행 바 채움. 왼쪽부터 진행도만큼 가로 앵커를 늘린다.")]
    [SerializeField] private RectTransform progressFill;

    [Tooltip("스포너가 없거나 꺼져 있거나 장애물을 하나도 생성하지 않을 때(설정 오류)만 이 거리만큼 전진하면 클리어한다. 평소에는 두 모드 모두 마지막 장애물 직후에 클리어한다 (D-017).")]
    [SerializeField, Min(0.01f)] private float targetDistance = 100f;
    [Tooltip("클리어 지점을 마지막 장애물보다 이만큼 뒤에 둔다.")]
    [SerializeField, Min(0f)] private float clearMarginAfterLastObstacle = 2f;
    [SerializeField] private Key retryKey = Key.R;
    [Tooltip("온라인 호스트가 게임 오버·클리어 화면에서 두 PC를 함께 대기방으로 돌리는 키 (S-702, D-027).")]
    [SerializeField] private Key returnToRoomKey = Key.Escape;
    [Tooltip("한 플레이어만 분리한 뒤 이 시간(초) 안에 상대가 직접 이동하지 않은 채 사망하면 암살로 기록한다 (D-015).")]
    [SerializeField, Min(0f)] private float assassinationWindowSeconds = 0.5f;

    private StageRun run;
    private KillDeathRecord record;
    private readonly StageProgress progress = new StageProgress();

    private OnlineRole role = OnlineRole.Local;
    private InGameNetwork network;

    // 이 PC가 시작한 온라인 시도 수. 호스트는 시도 번호를 1부터 차례로 정해 두 PC 모두 시도마다 BeginOnlineAttempt를 부르므로,
    // 지금 시도 번호와 같다(게스트가 받은 기록의 시도 확인에 쓴다).
    private int onlineAttemptCount;
    private bool connectionLost;

    // 호스트가 대기방 복귀를 고른 뒤에는 씬이 내려갈 때까지 재시도·복귀 키를 받지 않는다 (S-702).
    private bool returnToRoomRequested;

    public StageState State => run.State;
    public KillDeathRecord Record => record;
    public float ProgressValue => progress.Value;

    /// <summary>상대와 연결이 끊겨 그 자리에서 멈췄는지 (D-024).</summary>
    public bool IsConnectionLost => connectionLost;

    /// <summary>호스트가 게임 오버·클리어 확정·클리어 화면을 정하면 위치를 계산한 시각과 함께 알린다 (게스트에 보냄, S-402).</summary>
    public event Action<StageSyncKind, double> StageJudged;

    /// <summary>호스트가 사망을 기록해 사망·암살 횟수가 정해졌을 때 (게스트에 보냄, S-601). 같은 충돌의 두 번째 사망은 게임 오버를 알린 뒤에 온다.</summary>
    public event Action<KillDeathSnapshot> RecordJudged;

    /// <summary>온라인 호스트가 게임 오버·클리어 화면에서 대기방 복귀를 골랐을 때 (S-702). 씬 전환은 LobbyScene의 흐름이 맡는다.</summary>
    public event Action ReturnToRoomRequested;

    private void Awake()
    {
        run = new StageRun(targetDistance);
        record = new KillDeathRecord(assassinationWindowSeconds);

        if (coopController == null)
        {
            Debug.LogError("CoopController를 설정해야 합니다.", this);
            enabled = false;
            return;
        }

        if (playerHitboxes.Length == 0)
            Debug.LogError("플레이어 히트박스가 없어 충돌 게임 오버가 일어나지 않습니다.", this);

        UpdateMessage();
        UpdateRecordTexts();
        UpdateProgressFill();
    }

    private void OnEnable()
    {
        if (coopController != null) coopController.Stepped += OnCoopStepped;
        foreach (PlayerHitbox hitbox in playerHitboxes)
        {
            if (hitbox != null) hitbox.HitObstacle += OnHitObstacle;
        }
    }

    private void OnDisable()
    {
        if (coopController != null) coopController.Stepped -= OnCoopStepped;
        foreach (PlayerHitbox hitbox in playerHitboxes)
        {
            if (hitbox != null) hitbox.HitObstacle -= OnHitObstacle;
        }
    }

    /// <summary>온라인 인게임으로 전환한다 (S-402). 첫 Update 전에 부르며, 이 컴포넌트의 Awake보다 먼저 불려도 된다.</summary>
    public void AttachNetwork(InGameNetwork inGameNetwork, OnlineRole onlineRole)
    {
        network = inGameNetwork;
        role = onlineRole;
        UpdateMessage();
    }

    private void Update()
    {
        // 연결이 끊기면 그 자리에서 멈춘다. LobbyScene의 흐름이 3초 뒤 돌아간다 (D-024, D-027).
        if (connectionLost) return;

        if (role == OnlineRole.Guest)
        {
            UpdateGuestProgress();
            return;
        }

        if (run.IsPlaying)
        {
            // 온라인은 호스트가 출발 시각을 정할 때까지 기다린다.
            if (coopController.AttemptStartTime == null) return;

            float target = GetTargetDistance();
            run.SetTargetDistance(target);

            // 플레이어가 실제로 전진한 거리를 기준으로 진행한다.
            run.Advance(coopController.TravelledDistance - run.Distance);

            // 마지막 장애물을 생성하기 전까지 클리어 지점을 몰라 예상 클리어 거리로 진행 바를 채운다. 클리어를 확정하면 가득 찬다.
            progress.Update(run.Distance, float.IsPositiveInfinity(target) ? GetEstimatedClearDistance() : target);
            UpdateProgressFill();

            if (run.State == StageState.Clearing)
            {
                if (role == OnlineRole.Host) StageJudged?.Invoke(StageSyncKind.Clearing, coopController.PositionTime);

                // 기다릴 장애물이 없으면(설정 오류) 판정한 프레임에 바로 클리어 화면을 띄운다.
                TryShowClear();
            }

            return;
        }

        // 클리어 화면을 띄우기 전에는 전진·조작을 계속하고 재시도 입력은 무시한다 (D-017).
        if (run.State == StageState.Clearing)
        {
            TryShowClear();
            return;
        }

        Keyboard keyboard = Keyboard.current;
        if (keyboard == null || returnToRoomRequested) return;

        switch (StageScreenRules.Decide(role, run.State, connectionLost, keyboard[retryKey].wasPressedThisFrame, keyboard[returnToRoomKey].wasPressedThisFrame))
        {
            case StageScreenAction.Retry:
                Retry();
                break;
            case StageScreenAction.ReturnToRoom:
                RequestReturnToRoom();
                break;
        }
    }

    /// <summary>
    /// 온라인 호스트: 게임 오버·클리어 화면에서 두 PC를 함께 대기방으로 돌린다 (S-702, D-027). 그 밖의 경우(게스트·로컬·진행 중·
    /// 클리어 화면 전·연결이 끊긴 뒤·이미 고른 뒤)에는 무시하고 false를 반환한다. 고른 뒤에는 재시도도 받지 않는다.
    /// </summary>
    public bool RequestReturnToRoom()
    {
        if (!enabled || returnToRoomRequested ||
            StageScreenRules.Decide(role, run.State, connectionLost, false, true) != StageScreenAction.ReturnToRoom) return false;

        returnToRoomRequested = true;
        Debug.Log($"대기방 복귀를 요청합니다: 상태 {run.State}");
        ReturnToRoomRequested?.Invoke();
        return true;
    }

    /// <summary>
    /// 게임 오버나 클리어 화면 뒤 스테이지 처음부터 다시 시작한다. 진행 중이거나 클리어 화면을 띄우기 전이면 무시한다.
    /// 온라인은 호스트만 재시도할 수 있고, 두 PC가 호스트가 정한 출발 시각에 함께 출발한다. 연결이 끊긴 뒤와 대기방 복귀를 고른 뒤에는 무시한다.
    /// </summary>
    public void Retry()
    {
        if (!enabled || connectionLost || returnToRoomRequested || role == OnlineRole.Guest) return;

        if (role == OnlineRole.Host)
        {
            if ((run.State == StageState.GameOver || run.State == StageState.Cleared) && network != null) network.RequestNextAttempt();
            return;
        }

        // 재시도 동안 사망·암살 횟수를 누적하고, 클리어 뒤 다시 시작하면 0부터 센다 (D-015).
        bool resetRecord = run.State == StageState.Cleared;
        if (!run.Restart()) return;

        record.StartNextAttempt(resetRecord);
        progress.Reset();

        // 스포너가 첫 사이클을 기준 오브젝트 위치에서 바로 생성하므로, 위치를 모두 되돌린 뒤 생성을 다시 시작한다.
        coopController.ResetToStart();
        coopController.enabled = true;
        if (cameraController != null) cameraController.ResetToStart();
        if (obstacleSpawner != null) obstacleSpawner.Restart();
        UpdateMessage();
        UpdateRecordTexts();
        UpdateProgressFill();
    }

    /// <summary>
    /// 온라인 시도를 시작한다 (호스트·게스트, S-402). 두 PC가 startTime까지 시작 위치에서 기다렸다가 함께 출발하고,
    /// 같은 시드와 패턴 순서로 같은 장애물을 만든다. 첫 시도가 아니면 재시도로 센다.
    /// </summary>
    public void BeginOnlineAttempt(double startTime, int seed, ObstacleSpawner.PatternOrder patternOrder)
    {
        if (!enabled || connectionLost) return;

        // 첫 시도라도 진행 중이 아니면(출발 전에 상태가 바뀐 경우) 처음 상태로 되돌린다.
        // 시도는 호스트가 정하므로, 이전 시도가 끝나기 전에 받았어도 경고만 남기고 처음 상태에서 시작한다.
        if (onlineAttemptCount > 0 || run.State != StageState.Playing)
        {
            bool resetRecord = run.State == StageState.Cleared;
            if (run.State != StageState.GameOver && run.State != StageState.Cleared)
                Debug.LogWarning($"스테이지가 끝나기 전에 다음 시도를 받았습니다 (상태 {run.State}).", this);
            run.Reset();
            record.StartNextAttempt(resetRecord);
        }

        onlineAttemptCount++;
        progress.Reset();

        coopController.BeginAttempt(startTime);
        if (cameraController != null) cameraController.ResetToStart();
        if (obstacleSpawner != null) obstacleSpawner.Restart(seed, patternOrder);
        UpdateMessage();
        UpdateRecordTexts();
        UpdateProgressFill();
    }

    /// <summary>
    /// 게스트: 호스트가 정한 스테이지 상태를 따른다 (S-402). 게임 오버·클리어 화면이면 호스트가 멈춘 시각의 위치로 맞춘다.
    /// </summary>
    public void ApplyHostStage(StageSyncKind kind, double time)
    {
        if (!enabled || connectionLost || role != OnlineRole.Guest) return;

        switch (kind)
        {
            case StageSyncKind.GameOver:
                if (run.ReportCollision((float)time)) EndRun(time);
                break;
            case StageSyncKind.Clearing:
                run.ConfirmClear();
                break;
            case StageSyncKind.Cleared:
                run.ConfirmClear();
                CompleteClear(time);
                break;
        }
    }

    /// <summary>
    /// 게스트: 호스트가 판정한 사망·암살 횟수를 그대로 표시한다 (S-601). 지금 시도의 기록이 아니면 버리고 false를 반환한다.
    /// </summary>
    public bool ApplyHostRecord(int attempt, KillDeathSnapshot snapshot)
    {
        if (!enabled || connectionLost || role != OnlineRole.Guest || attempt != onlineAttemptCount) return false;

        record.Apply(snapshot);
        UpdateRecordTexts();
        return true;
    }

    /// <summary>
    /// 상대와 연결이 끊겼다 (D-024, D-027). 그 자리에서 전진·장애물 생성·입력·재시도를 멈추고 `Connection lost`를 띄운다.
    /// 클리어가 확정된 뒤였으면 장애물이 사라지기를 기다리지 않고 바로 클리어로 처리한다.
    /// </summary>
    public void OnPeerDisconnected()
    {
        if (connectionLost) return;

        connectionLost = true;
        Debug.Log($"상대와 연결이 끊겨 멈춥니다: 상태 {run.State}, 시각 {coopController.PositionTime:0.000}, 진행 거리 {coopController.TravelledDistance:0.00}");

        if (OnlineStageRules.ClearsOnDisconnect(run.State))
        {
            CompleteClear(null);
        }
        else
        {
            coopController.enabled = false;
            if (obstacleSpawner != null) obstacleSpawner.StopSpawning();
        }

        UpdateMessage();
    }

    /// <summary>게스트: 진행 바만 같은 거리로 채운다. 클리어·게임 오버는 호스트가 알린다.</summary>
    private void UpdateGuestProgress()
    {
        if (run.State != StageState.Playing && run.State != StageState.Clearing) return;
        if (coopController.AttemptStartTime == null) return;

        float target = GetTargetDistance();
        progress.Update(coopController.TravelledDistance, float.IsPositiveInfinity(target) ? GetEstimatedClearDistance() : target);
        UpdateProgressFill();
    }

    /// <summary>
    /// 두 모드 모두 마지막 장애물 사이클을 생성하면 그 직후를 클리어 지점으로 쓴다. 뒤따르는 빈 사이클은 기다리지 않는다 (D-012, D-017).
    /// 스포너가 없거나 비활성이거나 장애물을 하나도 생성하지 않았으면(설정 오류) Inspector 목표 거리를 쓴다.
    /// </summary>
    private float GetTargetDistance()
    {
        if (obstacleSpawner == null || !obstacleSpawner.isActiveAndEnabled) return targetDistance;

        if (obstacleSpawner.HasSpawnedLastObstacle && obstacleSpawner.LastObstacleZ is float lastObstacleZ)
            return StagePatternPlanner.GetClearDistance(coopController.StartZ, lastObstacleZ, clearMarginAfterLastObstacle);

        return obstacleSpawner.HasFinishedSpawning ? targetDistance : float.PositiveInfinity;
    }

    /// <summary>
    /// 클리어 확정 뒤 마지막 장애물 사이클이 모두 지워지면 클리어 화면을 띄운다 (D-017, S-305 정리 기준).
    /// 클리어 지점을 Inspector 목표 거리로 정했으면(스포너 없음·비활성·장애물 없음) 기다릴 장애물이 없어 바로 띄운다.
    /// </summary>
    private void TryShowClear()
    {
        bool waitsForLastObstacle = obstacleSpawner != null && obstacleSpawner.isActiveAndEnabled
            && obstacleSpawner.HasSpawnedLastObstacle && !obstacleSpawner.HasDespawnedLastObstacle;
        if (waitsForLastObstacle) return;

        CompleteClear(null);
    }

    /// <summary>
    /// 클리어를 확정해 클리어 화면을 띄우는 유일한 경로다 (D-024). 정상 흐름, 연결 끊김, 게스트가 받은 호스트 확정이 모두 이곳을 거친다.
    /// 해금 기록(S-704)은 이 지점에 연결한다. 클리어 확정(Clearing) 상태가 아니면 무시하고 false를 반환한다.
    /// 게스트는 호스트가 멈춘 시각(stopTime)의 위치로 맞춘다.
    /// </summary>
    private bool CompleteClear(double? stopTime)
    {
        if (!run.ShowClear()) return false;

        Debug.Log(connectionLost ? "스테이지 클리어를 확정했습니다 (연결이 끊긴 뒤 확정)." : "스테이지 클리어를 확정했습니다.");
        EndRun(stopTime);
        if (role == OnlineRole.Host && !connectionLost) StageJudged?.Invoke(StageSyncKind.Cleared, coopController.PositionTime);
        return true;
    }

    /// <summary>
    /// 마지막 장애물을 생성하기 전의 예상 클리어 거리. 스포너가 아직 계획하지 않았으면 무한대다.
    /// </summary>
    private float GetEstimatedClearDistance()
    {
        return obstacleSpawner.EstimateLastObstacleZ(coopController.ForwardSpeed) is float lastObstacleZ
            ? StagePatternPlanner.GetClearDistance(coopController.StartZ, lastObstacleZ, clearMarginAfterLastObstacle)
            : float.PositiveInfinity;
    }

    private void OnCoopStepped(CoopStepResult step)
    {
        // 분리는 Update의 실제 시각으로 기록한다. 사망을 기록하는 물리 콜백에서 Time.time은 그 물리 단계 시각이라 같은 시계로 잰다.
        record.RecordStep(Time.time, step);
    }

    private void OnHitObstacle(PlayerHitbox hitbox)
    {
        // 게스트 화면의 충돌은 판정에 쓰지 않는다 (D-024). 연결이 끊긴 뒤에도 판정하지 않는다.
        if (role == OnlineRole.Guest || connectionLost) return;

        // 게임 오버가 된 물리 단계에 닿은 플레이어는 모두 사망으로 센다. 합체 중이면 두 히트박스가 함께 닿는다 (D-015).
        float time = Time.time;
        if (!run.CountsAsDeath(time)) return;

        int player = Array.IndexOf(playerHitboxes, hitbox);
        record.AssassinationWindowSeconds = assassinationWindowSeconds;
        if (player >= 0 && player < KillDeathRecord.PLAYER_COUNT && record.RecordDeath(time, player))
        {
            UpdateRecordTexts();
            if (role == OnlineRole.Host) RecordJudged?.Invoke(record.Snapshot());
        }

        if (!run.ReportCollision(time)) return;

        EndRun(null);
        if (role == OnlineRole.Host) StageJudged?.Invoke(StageSyncKind.GameOver, coopController.PositionTime);
    }

    /// <summary>진행을 멈추고 이동·분리 입력을 받지 않는다. stopTime을 주면(게스트) 그 시각의 위치로 맞춘다.</summary>
    private void EndRun(double? stopTime)
    {
        if (stopTime is double time) coopController.StopAt(time);
        else coopController.enabled = false;

        if (obstacleSpawner != null) obstacleSpawner.StopSpawning();
        UpdateMessage();
    }

    private void UpdateMessage()
    {
        if (messageText == null || run == null) return;

        string message = StageScreenRules.Message(role, run.State, connectionLost);
        messageText.gameObject.SetActive(message != null);
        if (message != null) messageText.text = message;
    }

    private void UpdateRecordTexts()
    {
        if (player1RecordText != null) player1RecordText.text = FormatRecord(0);
        if (player2RecordText != null) player2RecordText.text = FormatRecord(1);
    }

    private string FormatRecord(int player)
    {
        return $"P{player + 1} Deaths {record.GetDeaths(player)} / Kills {record.GetKills(player)}";
    }

    private void UpdateProgressFill()
    {
        if (progressFill == null) return;

        progressFill.anchorMax = new Vector2(progress.Value, progressFill.anchorMax.y);
    }
}
