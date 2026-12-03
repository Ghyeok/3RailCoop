using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

/// <summary>
/// 패턴의 사이클을 사이클 간격마다 전진 기준 앞에 생성하고, 지나간 장애물을 지운다.
/// 사이클 i는 출발 시각 + i × 간격에 생성한다. 스테이지 시계(<see cref="CoopController"/>)를 연결하면 생성 위치도
/// 출발 위치 + 그 시각까지 전진한 거리로 정해, 온라인 두 PC가 같은 위치에 만든다 (S-402, D-024).
/// 패턴 선택과 잘못된 패턴 대체는 시도마다 받은 시드로 해 같은 시드면 같은 장애물이 나온다 (S-501 합침).
/// </summary>
public class ObstacleSpawner : MonoBehaviour
{
    public enum PatternOrder
    {
        /// <summary>패턴 목록을 적힌 순서대로 생성한다 (D-008 테스트 스테이지).</summary>
        Fixed,

        /// <summary>후보 목록에서 난이도 비율대로 무작위로 골라 생성한다 (D-012).</summary>
        Random
    }

    [Serializable]
    public class DifficultyShare
    {
        [Min(1)] public int difficulty = 1;
        [Min(0f)] public float percent = 100f;
    }

    [SerializeField] private GameObject obstaclePrefab;
    [SerializeField] private Transform forwardReference;
    [Tooltip("출발 시각·지금 시각·전진 속도를 가져올 스테이지 시계. 비워 두면 프레임 시각으로 생성 시각을 재고 생성 순간의 전진 기준 위치에 만든다.")]
    [SerializeField] private CoopController stageClock;
    [SerializeField] private float spawnDistance = 12f;
    [Tooltip("전진 기준 오브젝트보다 이 거리 이상 뒤로 지나간 장애물을 지운다. 화면 안에서 사라지지 않도록, 카메라가 기준보다 뒤에 있는 거리 이상으로 둔다.")]
    [SerializeField, Min(0f)] private float despawnDistanceBehind = 6f;
    [SerializeField] private float centerLaneX;
    [SerializeField, Min(0.01f)] private float laneSpacing = 4f;
    [SerializeField, Min(0.01f)] private float cycleIntervalSeconds = 1f;
    [SerializeField] private PatternOrder patternOrder = PatternOrder.Fixed;

    [Header("고정 순서")]
    [SerializeField] private List<ObstaclePattern> patterns = new List<ObstaclePattern>();

    [Header("무작위 (D-012)")]
    [SerializeField] private List<ObstaclePattern> randomPatternPool = new List<ObstaclePattern>();
    [SerializeField, Min(1)] private int randomPatternCount = 6;
    [SerializeField] private List<DifficultyShare> difficultyShares = new List<DifficultyShare>();
    [Tooltip("시작과 패턴 사이에 넣는 빈 사이클 수.")]
    [SerializeField, Min(0)] private int emptyCyclesBetweenPatterns = 3;

    private readonly List<int> lanesBuffer = new List<int>();
    private readonly List<GameObject> spawnedObstacles = new List<GameObject>();
    private readonly List<ObstaclePattern> attemptPatterns = new List<ObstaclePattern>();
    private readonly List<int> attemptCycles = new List<int>();
    private bool canSpawn;
    private bool spawning;
    private System.Random attemptRandom;
    private int nextCycleIndex;
    private double standaloneStartTime;
    private float referenceStartZ;
    private int lastObstacleCycleIndex = -1;
    private int latestCycleIndex = -1;
    private float latestCycleZ;

    /// <summary>지금 쓰는 패턴 순서. 온라인 호스트가 게스트에 같은 순서를 알린다 (S-402).</summary>
    public PatternOrder CurrentPatternOrder => patternOrder;

    /// <summary>이번 시도의 사이클을 모두 생성했는지. 생성할 수 없는 설정이면 처음부터 true다.</summary>
    public bool HasFinishedSpawning { get; private set; }

    /// <summary>이번 시도에서 마지막으로 장애물을 생성한 월드 Z. 아직 없거나 장애물이 하나도 없으면 null이다.</summary>
    public float? LastObstacleZ { get; private set; }

    /// <summary>이번 시도의 마지막 장애물 사이클을 생성했는지. 뒤따르는 빈 사이클은 기다리지 않는다 (클리어 판정, D-017).</summary>
    public bool HasSpawnedLastObstacle => StageClearTiming.HasSpawnedLastObstacle(latestCycleIndex, lastObstacleCycleIndex);

    /// <summary>이번 시도의 마지막 장애물 사이클이 모두 지워졌는지 (클리어 화면, D-017).</summary>
    public bool HasDespawnedLastObstacle =>
        StageClearTiming.HasDespawnedLastObstacle(latestCycleIndex, lastObstacleCycleIndex, spawnedObstacles.Count);

    /// <summary>
    /// 이번 시도의 마지막 장애물 Z를 생성 전에 예상한다 (진행 바, D-015). 아직 계획하지 않았거나 장애물이 없으면 null이다.
    /// 사이클마다 실제 생성 Z로 다시 맞추므로 대기 지연이 쌓여도 예상이 크게 어긋나지 않는다.
    /// </summary>
    public float? EstimateLastObstacleZ(float forwardSpeed)
    {
        if (lastObstacleCycleIndex < 0 || latestCycleIndex < 0) return null;

        // 마지막 장애물을 이미 생성했으면 뒤따르는 빈 사이클과 관계없이 실제 Z를 쓴다.
        if (latestCycleIndex >= lastObstacleCycleIndex) return LastObstacleZ;

        int remainingCycles = Math.Max(0, lastObstacleCycleIndex - latestCycleIndex);
        return StageProgress.EstimateLastObstacleZ(latestCycleZ, remainingCycles, cycleIntervalSeconds, forwardSpeed);
    }

    private void Start()
    {
        if (obstaclePrefab == null || forwardReference == null)
        {
            Debug.LogError("장애물 프리팹과 전진 기준 오브젝트를 설정해야 합니다. 장애물 없이 진행합니다.", this);
            HasFinishedSpawning = true;
            return;
        }

        // 로컬인데 출발 시각이 없으면 스테이지 시계가 설정 오류로 시작하지 못한 것이다. 시계 없이 프레임 시각으로 생성한다.
        if (stageClock != null && stageClock.Role == OnlineRole.Local && stageClock.AttemptStartTime == null)
        {
            Debug.LogError("스테이지 시계(CoopController)가 시작하지 못해 프레임 시각으로 장애물을 생성합니다.", this);
            stageClock = null;
        }

        canSpawn = true;
        BeginAttempt(NewRandomSeed(), null);
    }

    private void Update()
    {
        if (!canSpawn || forwardReference == null) return;

        if (spawning) SpawnDueCycles();

        // 기준은 앞으로만 가고 재시도 때 목록을 비우므로 목록은 생성 순서(Z 오름차순)다. 앞에서부터 지나간 것만 지운다.
        float referenceZ = forwardReference.position.z;
        int passed = 0;
        while (passed < spawnedObstacles.Count)
        {
            GameObject obstacle = spawnedObstacles[passed];
            if (obstacle != null && !ObstacleDespawn.IsPassed(obstacle.transform.position.z, referenceZ, despawnDistanceBehind)) break;

            if (obstacle != null) DespawnObstacle(obstacle);
            passed++;
        }

        spawnedObstacles.RemoveRange(0, passed);
    }

    /// <summary>
    /// 남은 사이클 생성을 멈춘다 (게임 오버·클리어).
    /// </summary>
    public void StopSpawning()
    {
        spawning = false;
    }

    /// <summary>
    /// 생성한 장애물을 모두 지우고 새로 고른 패턴으로 첫 사이클부터 다시 생성한다 (로컬 재시도).
    /// </summary>
    public void Restart()
    {
        Restart(NewRandomSeed(), null);
    }

    /// <summary>
    /// 생성한 장애물을 모두 지우고 seed로 패턴을 골라 첫 사이클부터 다시 생성한다 (온라인 시도, S-402).
    /// order를 주면 이번 시도부터 그 패턴 순서를 쓴다(자동 테스트 지정). 스테이지 시계를 연결했으면 시계의 출발 시각부터 생성한다.
    /// </summary>
    public void Restart(int seed, PatternOrder? order)
    {
        StopSpawning();

        foreach (GameObject obstacle in spawnedObstacles)
        {
            if (obstacle != null) DespawnObstacle(obstacle);
        }

        spawnedObstacles.Clear();

        if (canSpawn) BeginAttempt(seed, order);
    }

    /// <summary>
    /// 이번 시도의 사이클을 정하고 생성을 시작한다. 첫 사이클은 출발 시각에 생성하므로 출발했으면 바로 생성한다.
    /// 전진 기준은 시작 위치에 있어야 한다(재시도는 플레이어를 되돌린 뒤 부른다).
    /// </summary>
    private void BeginAttempt(int seed, PatternOrder? order)
    {
        if (order is PatternOrder attemptOrder) patternOrder = attemptOrder;

        attemptRandom = new System.Random(seed);
        HasFinishedSpawning = false;
        LastObstacleZ = null;
        if (patternOrder == PatternOrder.Random) PlanRandomAttemptCycles();
        else ResolveFixedAttemptCycles();

        latestCycleIndex = -1;
        lastObstacleCycleIndex = attemptCycles.FindLastIndex(cycle => cycle != 0);
        if (lastObstacleCycleIndex < 0)
        {
            Debug.LogError("장애물 패턴 설정 오류: 장애물이 있는 유효한 패턴이 없어 장애물 없이 진행합니다.", this);
        }

        nextCycleIndex = 0;
        standaloneStartTime = Time.timeAsDouble;
        referenceStartZ = forwardReference.position.z;
        spawning = true;
        SpawnDueCycles();
    }

    /// <summary>생성 시각이 된 사이클을 차례로 생성한다. 프레임이 길면 한 프레임에 여러 사이클을 생성한다.</summary>
    private void SpawnDueCycles()
    {
        if (!TryGetAttemptClock(out double now, out double start)) return;

        while (nextCycleIndex < attemptCycles.Count
               && now >= OnlineStageRules.CycleSpawnTime(start, nextCycleIndex, cycleIntervalSeconds))
        {
            float spawnZ = GetCycleSpawnZ(nextCycleIndex);
            if (SpawnCycle(attemptCycles[nextCycleIndex], spawnZ)) LastObstacleZ = spawnZ;
            latestCycleIndex = nextCycleIndex;
            latestCycleZ = spawnZ;
            nextCycleIndex++;
        }

        if (nextCycleIndex >= attemptCycles.Count)
        {
            HasFinishedSpawning = true;
            spawning = false;
        }
    }

    /// <summary>
    /// 생성 시각을 잴 시계. 스테이지 시계를 연결했으면 그 시계와 출발 시각이고, 출발 시각이 아직 없으면(온라인 대기) false다.
    /// 연결하지 않았으면 프레임 시각과 이번 시도를 시작한 시각이다.
    /// </summary>
    private bool TryGetAttemptClock(out double now, out double start)
    {
        if (stageClock == null)
        {
            now = Time.timeAsDouble;
            start = standaloneStartTime;
            return true;
        }

        now = stageClock.ClockNow;
        start = stageClock.AttemptStartTime ?? 0;
        return stageClock.AttemptStartTime.HasValue;
    }

    /// <summary>
    /// 스테이지 시계를 연결했으면 출발 위치에 그 사이클 시각까지 전진한 거리를 더한 위치(두 PC가 같음),
    /// 아니면 생성하는 순간의 전진 기준 위치 앞이다.
    /// </summary>
    private float GetCycleSpawnZ(int cycleIndex)
    {
        if (stageClock == null) return forwardReference.position.z + spawnDistance;

        return OnlineStageRules.CycleSpawnZ(referenceStartZ, cycleIndex, cycleIntervalSeconds, stageClock.ForwardSpeed, spawnDistance);
    }

    private static int NewRandomSeed()
    {
        return Random.Range(int.MinValue, int.MaxValue);
    }

    /// <summary>
    /// 이번 시도에 생성할 패턴을 정한다. 잘못된 패턴은 유효한 패턴으로 무작위 대체하고 오류 로그를 남긴다 (D-009).
    /// </summary>
    private void ResolveFixedAttemptCycles()
    {
        var cycles = new List<IReadOnlyList<int>>(patterns.Count);
        foreach (ObstaclePattern pattern in patterns)
        {
            cycles.Add(pattern != null ? pattern.Cycles : null);
        }

        int[] resolved = ObstaclePatternResolver.Resolve(cycles, count => attemptRandom.Next(count));

        attemptPatterns.Clear();
        for (int i = 0; i < resolved.Length; i++)
        {
            if (resolved[i] != i) LogPatternError(i, resolved[i]);
            if (resolved[i] != ObstaclePatternResolver.NO_REPLACEMENT) attemptPatterns.Add(patterns[resolved[i]]);
        }

        attemptCycles.Clear();
        foreach (ObstaclePattern pattern in attemptPatterns) attemptCycles.AddRange(pattern.Cycles);
    }

    /// <summary>
    /// 후보 목록에서 난이도 비율대로 패턴을 골라 섞고, 시작과 패턴 사이에 빈 사이클을 넣는다 (D-012, D-013).
    /// </summary>
    private void PlanRandomAttemptCycles()
    {
        var shares = new List<(int Difficulty, float Percent)>(difficultyShares.Count);
        foreach (DifficultyShare share in difficultyShares) shares.Add((share.difficulty, share.percent));

        var pool = new List<(IReadOnlyList<int> Cycles, int Difficulty)>(randomPatternPool.Count);
        foreach (ObstaclePattern pattern in randomPatternPool)
        {
            pool.Add(pattern != null ? (pattern.Cycles, pattern.Difficulty) : (null, 0));
        }

        StagePatternPlanner.Plan plan = StagePatternPlanner.Create(randomPatternCount, shares, pool, count => attemptRandom.Next(count));

        foreach (int index in plan.UnusablePoolIndices) LogUnusablePoolPattern(index);
        if (plan.NoAllowedDifficulty)
        {
            Debug.LogError("난이도 비율 설정 오류: 비율이 0보다 큰 난이도가 없습니다.", this);
        }

        if (plan.PercentSumAdjusted)
        {
            Debug.LogError($"난이도 비율 설정 오류: 비율 합이 {plan.PercentSum:0.##}%입니다. 비율대로 다시 계산해 진행합니다.", this);
        }

        string missingResult = plan.PatternIndices.Count > 0 ? "그 개수를 남은 난이도에 비율대로 나눕니다" : "나눌 난이도가 남지 않았습니다";
        foreach (int difficulty in plan.MissingDifficulties)
        {
            Debug.LogError($"난이도 비율 설정 오류: 난이도 {difficulty}에 유효한 패턴이 없습니다. {missingResult}.", this);
        }

        attemptCycles.Clear();
        foreach (int index in plan.PatternIndices)
        {
            for (int i = 0; i < emptyCyclesBetweenPatterns; i++) attemptCycles.Add(0);
            attemptCycles.AddRange(randomPatternPool[index].Cycles);
        }
    }

    private void LogUnusablePoolPattern(int index)
    {
        ObstaclePattern pattern = randomPatternPool[index];
        string reason;
        if (pattern == null) reason = "빈 참조";
        else if (!ObstaclePatternResolver.IsValid(pattern.Cycles)) reason = $"{pattern.name}, 유효하지 않은 사이클 {FindInvalidCycle(pattern)}";
        else reason = $"{pattern.name}, 장애물 없음";

        Object context = pattern != null ? (Object)pattern : this;
        Debug.LogError($"장애물 패턴 설정 오류: 무작위 후보 {index + 1}번째 패턴({reason}). 후보에서 제외합니다.", context);
    }

    private void LogPatternError(int index, int replacement)
    {
        ObstaclePattern pattern = patterns[index];
        string reason = pattern == null ? "빈 참조" : $"{pattern.name}, 유효하지 않은 사이클 {FindInvalidCycle(pattern)}";
        string result = replacement == ObstaclePatternResolver.NO_REPLACEMENT
            ? "대체할 패턴이 없어 건너뜁니다"
            : $"{patterns[replacement].name}(으)로 대체합니다";

        Object context = pattern != null ? (Object)pattern : this;
        Debug.LogError($"장애물 패턴 설정 오류: {index + 1}번째 패턴({reason}). {result}.", context);
    }

    private static int FindInvalidCycle(ObstaclePattern pattern)
    {
        foreach (int cycle in pattern.Cycles)
        {
            if (!ObstacleCycle.IsValid(cycle)) return cycle;
        }

        return 0;
    }

    /// <summary>
    /// 사이클의 장애물을 spawnZ에 생성한다. 장애물을 하나 이상 생성했으면 true다.
    /// </summary>
    private bool SpawnCycle(int cycle, float spawnZ)
    {
        float spawnY = transform.position.y;

        // 사이클은 시도 시작 때 검증해 복사한 값이다. 플레이 중 Inspector에서 패턴을 바꾸면 다음 시도부터 반영된다.
        ObstacleCycle.TryGetLanes(cycle, lanesBuffer);
        foreach (int lane in lanesBuffer)
        {
            float spawnX = ObstacleCycle.GetLaneX(lane, centerLaneX, laneSpacing);
            SpawnObstacle(spawnX, spawnY, spawnZ);
        }

        return lanesBuffer.Count > 0;
    }

    // 장애물 생성과 삭제는 SpawnObstacle·DespawnObstacle만 거친다. 생성이 늘어 병목이 생기면 이 두 곳을 풀링으로 바꾼다 (D-014, O-10).
    private void SpawnObstacle(float x, float y, float z)
    {
        spawnedObstacles.Add(Instantiate(obstaclePrefab, new Vector3(x, y, z), obstaclePrefab.transform.rotation));
    }

    private static void DespawnObstacle(GameObject obstacle)
    {
        Destroy(obstacle);
    }
}
