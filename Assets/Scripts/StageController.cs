using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// 스테이지 진행·게임 오버·재시도·클리어 흐름을 연결한다 (MVP, 대기방 없음).
/// 상태 전이 규칙은 <see cref="StageRun"/>이 맡고, 이 컴포넌트는 씬 오브젝트를 멈추거나 시작 상태로 되돌린다.
/// 사망·암살 기록(<see cref="KillDeathRecord"/>)과 진행 바(<see cref="StageProgress"/>)를 상단 UI에 표시한다 (D-015).
/// </summary>
public class StageController : MonoBehaviour
{
    private const string GAME_OVER_MESSAGE = "GAME OVER\nPress R to retry";
    private const string CLEAR_MESSAGE = "CLEAR!\nPress R to play again";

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
    [Tooltip("한 플레이어만 분리한 뒤 이 시간(초) 안에 상대가 직접 이동하지 않은 채 사망하면 암살로 기록한다 (D-015).")]
    [SerializeField, Min(0f)] private float assassinationWindowSeconds = 0.5f;

    private StageRun run;
    private KillDeathRecord record;
    private readonly StageProgress progress = new StageProgress();

    public StageState State => run.State;
    public KillDeathRecord Record => record;
    public float ProgressValue => progress.Value;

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

    private void Update()
    {
        if (run.IsPlaying)
        {
            float target = GetTargetDistance();
            run.SetTargetDistance(target);

            // 플레이어가 실제로 전진한 거리를 기준으로 진행한다.
            run.Advance(coopController.TravelledDistance - run.Distance);

            // 마지막 장애물을 생성하기 전까지 클리어 지점을 몰라 예상 클리어 거리로 진행 바를 채운다. 클리어를 확정하면 가득 찬다.
            progress.Update(run.Distance, float.IsPositiveInfinity(target) ? GetEstimatedClearDistance() : target);
            UpdateProgressFill();

            // 기다릴 장애물이 없으면(설정 오류) 판정한 프레임에 바로 클리어 화면을 띄운다.
            if (run.State == StageState.Clearing) TryShowClear();
            return;
        }

        // 클리어 화면을 띄우기 전에는 전진·조작을 계속하고 재시도 입력은 무시한다 (D-017).
        if (run.State == StageState.Clearing)
        {
            TryShowClear();
            return;
        }

        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && keyboard[retryKey].wasPressedThisFrame) Retry();
    }

    /// <summary>
    /// 게임 오버나 클리어 화면 뒤 스테이지 처음부터 다시 시작한다. 진행 중이거나 클리어 화면을 띄우기 전이면 무시한다.
    /// </summary>
    public void Retry()
    {
        // 재시도 동안 사망·암살 횟수를 누적하고, 클리어 뒤 다시 시작하면 0부터 센다 (D-015).
        bool resetRecord = run.State == StageState.Cleared;
        if (!enabled || !run.Restart()) return;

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
        if (waitsForLastObstacle || !run.ShowClear()) return;

        EndRun();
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
        // 게임 오버가 된 물리 단계에 닿은 플레이어는 모두 사망으로 센다. 합체 중이면 두 히트박스가 함께 닿는다 (D-015).
        float time = Time.time;
        if (!run.CountsAsDeath(time)) return;

        int player = Array.IndexOf(playerHitboxes, hitbox);
        record.AssassinationWindowSeconds = assassinationWindowSeconds;
        if (player >= 0 && player < KillDeathRecord.PLAYER_COUNT && record.RecordDeath(time, player)) UpdateRecordTexts();

        if (run.ReportCollision(time)) EndRun();
    }

    private void EndRun()
    {
        // 진행을 멈추고 이동·분리 입력을 받지 않는다. 카메라는 CoopController가 꺼지면 멈춘다.
        coopController.enabled = false;
        if (obstacleSpawner != null) obstacleSpawner.StopSpawning();
        UpdateMessage();
    }

    private void UpdateMessage()
    {
        if (messageText == null) return;

        messageText.gameObject.SetActive(run.State == StageState.GameOver || run.State == StageState.Cleared);
        messageText.text = run.State == StageState.GameOver ? GAME_OVER_MESSAGE : CLEAR_MESSAGE;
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
