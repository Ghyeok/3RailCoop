using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 저장소의 S-402 자동 테스트 시나리오를 실제 판정 코드(<see cref="CoopInputTimeline"/>·<see cref="CoopLanes"/>)와
/// InGameScene의 고정 순서 스테이지로 재생해, 2PC에서 기대하는 결과(합체·분리, 교차, 클리어, 사망·암살 기록(S-601))가 나오는지 미리 확인한다.
/// 호스트가 판정하듯 두 플레이어 입력에 전송 여유를 더하고, 게스트 입력이 늦게 도착하는 경우도 본다.
/// </summary>
public class AutoTestScenarioPlaybackTests
{
    private const string IN_GAME_SCENE_PATH = "Assets/Scenes/InGameScene.unity";
    private const string OBSTACLE_PREFAB_PATH = "Assets/Prefabs/Obstacle.prefab";
    private const BindingFlags FIELD_FLAGS = BindingFlags.NonPublic | BindingFlags.Instance;
    private const float STEP_SECONDS = 0.005f;

    private Scene scene;
    private bool wasInHierarchy;
    private bool loadedByTest;
    private FixedStage stage;

    private sealed class FixedStage
    {
        public List<int> Cycles;
        public float Interval;
        public float SpawnDistance;
        public float Speed;
        public float Cooldown;
        public float ConfirmSeconds;
        public float Margin;
        public float LateLimit;
        public int Player1StartLane;
        public int Player2StartLane;
        public float HitDistance;
        public float ClearMargin;
        public float AssassinationWindow;

        public float CycleZ(int index) => StageTiming.CycleSpawnZ(0f, index, Interval, Speed, SpawnDistance);

        public float ClearTime => (CycleZ(Cycles.FindLastIndex(cycle => cycle != 0)) + ClearMargin) / Speed;
    }

    private sealed class Playback
    {
        public readonly List<(float Time, LaneSnapshot Lanes)> Changes = new List<(float, LaneSnapshot)>();
        public float? CollisionTime;
        public int CollisionCycle = -1;
        public readonly List<int> DeadPlayers = new List<int>();
        public bool EverMerged;
    }

    [OneTimeSetUp]
    public void OpenScene()
    {
        scene = SceneManager.GetSceneByPath(IN_GAME_SCENE_PATH);
        wasInHierarchy = scene.IsValid();
        loadedByTest = !scene.isLoaded;
        if (loadedByTest)
            scene = EditorSceneManager.OpenScene(IN_GAME_SCENE_PATH, OpenSceneMode.Additive);

        stage = LoadFixedStage();
    }

    [OneTimeTearDown]
    public void CloseScene()
    {
        if (!loadedByTest || SceneManager.sceneCount <= 1)
            return;

        Assert.IsTrue(EditorSceneManager.CloseScene(scene, !wasInHierarchy), "InGameScene을 닫지 못했습니다.");
    }

    [Test]
    public void RepoScenarios_AreValid()
    {
        foreach (string name in new[] { "connect", "merge-split", "cross", "clear", "retry", "record", "return-room" })
        {
            AutoTestScenario scenario = LoadScenario(name);
            Assert.AreEqual(name, scenario.Name);
        }

        AutoTestScenario retry = LoadScenario("retry");
        Assert.AreEqual(2, retry.Attempts);
        Assert.AreEqual(ObstacleSpawner.PatternOrder.Random, retry.PatternOrder);
        Assert.AreEqual(402, retry.Seed);
    }

    [TestCase(0f)]
    [TestCase(0.05f)]
    [TestCase(0.09f)]
    public void ReturnRoom_EachRound_GameOverThenClear(float guestDelay)
    {
        // S-702: 판마다 1회 게임 오버(1P 분리 암살) → R 재시도 → 2회 클리어 뒤 호스트가 대기방으로 돌아간다.
        // 다음 판은 새 인게임 씬이라 기록이 0부터이므로 판마다 같은 결과다.
        AutoTestScenario scenario = LoadScenario("return-room");
        Assert.AreEqual(ObstacleSpawner.PatternOrder.Fixed, scenario.PatternOrder);
        Assert.AreEqual(2, scenario.Attempts);
        Assert.AreEqual(2, scenario.Rounds);
        float endTime = stage.ClearTime + 1f;

        for (int round = 1; round <= scenario.Rounds; round++)
        {
            var record = new KillDeathRecord(stage.AssassinationWindow);

            Playback first = Play(scenario, guestDelay, endTime, attempt: 1, record: record);
            Assert.AreEqual(8, first.CollisionCycle, $"판 {round}");
            CollectionAssert.AreEquivalent(new[] { 1 }, first.DeadPlayers);
            AssertRecord(record, 0, 1, 1, 0);

            record.StartNextAttempt(false);
            Playback second = Play(scenario, guestDelay, endTime, attempt: 2, record: record);
            Assert.IsNull(second.CollisionTime, $"판 {round}: 사이클 {second.CollisionCycle}에서 {second.CollisionTime:0.000}초에 부딪힘");
            AssertRecord(record, 0, 1, 1, 0);
        }
    }

    [TestCase(0f)]
    [TestCase(0.05f)]
    [TestCase(0.09f)]
    public void Clear_DodgesEveryObstacleOfFixedStage(float guestDelay)
    {
        AutoTestScenario scenario = LoadScenario("clear");
        Assert.AreEqual(ObstacleSpawner.PatternOrder.Fixed, scenario.PatternOrder);

        Playback playback = Play(scenario, guestDelay, stage.ClearTime + 1f);

        Assert.IsNull(playback.CollisionTime,
            $"게스트 지연 {guestDelay}초: 사이클 {playback.CollisionCycle}에서 {playback.CollisionTime:0.000}초에 부딪힘");
        Assert.IsTrue(playback.EverMerged);
    }

    [TestCase(0f)]
    [TestCase(0.09f)]
    public void Cross_SwapsAndLeavesWithoutMerging_ThenHitsFirstObstacle(float guestDelay)
    {
        Playback playback = Play(LoadScenario("cross"), guestDelay, 20f);

        Assert.IsFalse(playback.EverMerged, "교차와 확인 시간 안에 떠나기는 합체하지 않는다");
        LaneSnapshot afterSwap = LanesAt(playback, 3f);
        Assert.AreEqual(3, afterSwap.Player1Lane);
        Assert.AreEqual(2, afterSwap.Player2Lane);
        LaneSnapshot afterLeave = LanesAt(playback, 5f);
        Assert.AreEqual(2, afterLeave.Player1Lane);
        Assert.AreEqual(1, afterLeave.Player2Lane);

        // 첫 장애물 사이클(12)이 1·2번을 막는다.
        Assert.AreEqual(3, playback.CollisionCycle);
    }

    [TestCase(0f)]
    [TestCase(0.09f)]
    public void MergeSplit_MergesAtCenter_ThenSplitsToBothEnds(float guestDelay)
    {
        // 무작위 패턴이라 장애물은 보지 않고 레일만 확인한다.
        Playback playback = Play(LoadScenario("merge-split"), guestDelay, 4f, checkObstacles: false);

        // 2P가 들어간 시각(1.56초, 늦으면 도착 시각)과 합체 확정(+0.1초) 사이.
        LaneSnapshot confirming = LanesAt(playback, 1.6f + guestDelay / 2f);
        Assert.AreEqual(2, confirming.Player1Lane);
        Assert.AreEqual(2, confirming.Player2Lane);
        Assert.IsTrue(confirming.SameLane);
        Assert.AreEqual(1, confirming.Player1SplitLane, "가운데에 있던 1P는 반대쪽 끝");
        Assert.AreEqual(3, confirming.Player2SplitLane, "들어온 2P는 왔던 레일");
        Assert.IsTrue(LanesAt(playback, 2.2f).Merged);

        LaneSnapshot split = LanesAt(playback, 3.5f);
        Assert.AreEqual(1, split.Player1Lane);
        Assert.AreEqual(3, split.Player2Lane);
        Assert.IsFalse(split.Merged);
    }

    [TestCase(0f)]
    [TestCase(0.05f)]
    [TestCase(0.09f)]
    public void Record_KillsBySplitter_AccumulateAcrossRetries_KeptOnClear_ResetAfterClear(float guestDelay)
    {
        // S-601: 호스트처럼 판정한 분리·이동과 충돌을 KillDeathRecord에 넣어 시도마다 기대 기록을 확인한다.
        AutoTestScenario scenario = LoadScenario("record");
        Assert.AreEqual(ObstacleSpawner.PatternOrder.Fixed, scenario.PatternOrder);
        Assert.AreEqual(4, scenario.Attempts);
        var record = new KillDeathRecord(stage.AssassinationWindow);
        float endTime = stage.ClearTime + 1f;

        // 1: 1번 레일 합체(2P가 2번에서 들어옴) 중 1P(호스트)가 분리 → 2P가 2번으로 돌아가 23 장애물에 사망 → 1P 암살.
        Playback first = Play(scenario, guestDelay, endTime, attempt: 1, record: record);
        Assert.AreEqual(8, first.CollisionCycle);
        CollectionAssert.AreEquivalent(new[] { 1 }, first.DeadPlayers);
        AssertRecord(record, 0, 1, 1, 0);

        // 2: 2번 레일 합체(1P가 1번에서 들어옴) 중 2P(게스트)가 분리 → 1P가 1번으로 돌아가 1 장애물에 사망 → 2P 암살, 기록 누적.
        record.StartNextAttempt(false);
        Playback second = Play(scenario, guestDelay, endTime, attempt: 2, record: record);
        Assert.AreEqual(13, second.CollisionCycle);
        CollectionAssert.AreEquivalent(new[] { 0 }, second.DeadPlayers);
        AssertRecord(record, 1, 1, 1, 1);

        // 3: 클리어해도 기록은 그대로다.
        record.StartNextAttempt(false);
        Playback third = Play(scenario, guestDelay, endTime, attempt: 3, record: record);
        Assert.IsNull(third.CollisionTime, $"사이클 {third.CollisionCycle}에서 {third.CollisionTime:0.000}초에 부딪힘");
        AssertRecord(record, 1, 1, 1, 1);

        // 4: 클리어 뒤 다시 시작하면 0부터. 1번 레일에 합체한 채 1 장애물에 함께 사망한다.
        record.StartNextAttempt(true);
        AssertRecord(record, 0, 0, 0, 0);
        Playback fourth = Play(scenario, guestDelay, endTime, attempt: 4, record: record);
        Assert.AreEqual(13, fourth.CollisionCycle);
        CollectionAssert.AreEquivalent(new[] { 0, 1 }, fourth.DeadPlayers);
        AssertRecord(record, 1, 0, 1, 0);
    }

    private static void AssertRecord(KillDeathRecord record, int deaths1, int kills1, int deaths2, int kills2)
    {
        Assert.AreEqual(new KillDeathSnapshot(deaths1, kills1, deaths2, kills2), record.Snapshot());
    }

    /// <summary>
    /// 호스트 판정처럼 입력을 누른 시각 + 전송 여유에 판정한다. 게스트(Player2) 입력은 guestDelay만큼 늦게 도착한다.
    /// attempt번째 시도에 넣을 입력만 쓴다. 장애물을 보면 첫 충돌 시각과 사이클, 닿은 플레이어를 기록하고 멈춘다.
    /// record를 주면 판정한 분리·이동과 닿은 플레이어의 사망을 판정 시각으로 기록한다.
    /// </summary>
    private Playback Play(AutoTestScenario scenario, float guestDelay, float endTime, bool checkObstacles = true, int attempt = 1,
        KillDeathRecord record = null)
    {
        var lanes = new CoopLanes(stage.Player1StartLane, stage.Player2StartLane);
        var timeline = new CoopInputTimeline(lanes);
        var playback = new Playback();
        var pending = scenario.InputsForAttempt(attempt).ToList();
        LaneSnapshot last = LaneSnapshot.From(lanes);
        var blocked = new List<int>();

        for (int step = 0; step * STEP_SECONDS <= endTime; step++)
        {
            float now = step * STEP_SECONDS;
            for (int i = 0; i < pending.Count;)
            {
                AutoTestInput input = pending[i];
                float arrival = input.Time + (input.Input.Player == 1 ? guestDelay : 0f);
                if (arrival > now)
                {
                    i++;
                    continue;
                }

                Assert.AreNotEqual(InputArrival.Dropped, timeline.Receive(input.Input, input.Time, now, stage.Margin, stage.LateLimit), $"{input.Time}초 입력이 버려짐");
                pending.RemoveAt(i);
            }

            IReadOnlyList<TimedCoopStep> steps = timeline.Advance(now, stage.Cooldown, stage.ConfirmSeconds);
            if (record != null)
            {
                foreach (TimedCoopStep judged in steps) record.RecordStep(judged.Time, judged.Result);
            }

            LaneSnapshot current = LaneSnapshot.From(lanes);
            playback.EverMerged |= current.Merged;
            if (!current.Equals(last))
            {
                playback.Changes.Add((now, current));
                last = current;
            }

            if (!checkObstacles) continue;

            float z = stage.Speed * now;
            for (int cycle = 0; cycle < stage.Cycles.Count; cycle++)
            {
                if (Mathf.Abs(z - stage.CycleZ(cycle)) >= stage.HitDistance) continue;

                ObstacleCycle.TryGetLanes(stage.Cycles[cycle], blocked);
                if (blocked.Contains(current.Player1Lane)) playback.DeadPlayers.Add(0);
                if (blocked.Contains(current.Player2Lane)) playback.DeadPlayers.Add(1);
                if (playback.DeadPlayers.Count > 0)
                {
                    playback.CollisionTime = now;
                    playback.CollisionCycle = cycle;
                    foreach (int player in playback.DeadPlayers) record?.RecordDeath(now, player);
                    return playback;
                }
            }
        }

        return playback;
    }

    private static LaneSnapshot LanesAt(Playback playback, float time)
    {
        LaneSnapshot result = default;
        bool found = false;
        foreach ((float changeTime, LaneSnapshot lanes) in playback.Changes)
        {
            if (changeTime > time) break;
            result = lanes;
            found = true;
        }

        Assert.IsTrue(found, $"{time}초까지 바뀐 레일이 없습니다");
        return result;
    }

    [Test]
    public void ClearPath_IsSameInClearRecordAndReturnRoom()
    {
        // record 3회차와 return-room 2회차는 clear의 입력(클리어 경로)을 그대로 쓴다. 한 파일만 고치면 기대 결과가 서로 어긋난다.
        var clear = Describe(LoadScenario("clear").InputsForAttempt(1));

        CollectionAssert.AreEqual(clear, Describe(LoadScenario("record").InputsForAttempt(3)), "record 3회차");
        CollectionAssert.AreEqual(clear, Describe(LoadScenario("return-room").InputsForAttempt(2)), "return-room 2회차");
    }

    private static List<(float time, int player, int move, bool split)> Describe(IEnumerable<AutoTestInput> inputs)
    {
        return inputs.Select(input => (input.Time, input.Input.Player, input.Input.Move, input.Input.Split)).ToList();
    }

    private static AutoTestScenario LoadScenario(string name)
    {
        string path = Path.Combine(Directory.GetCurrentDirectory(), "AutoTest", name + ".json");
        Assert.IsTrue(AutoTestScenario.TryParse(File.ReadAllText(path), out AutoTestScenario scenario, out string error), $"{name}: {error}");
        return scenario;
    }

    private FixedStage LoadFixedStage()
    {
        ObstacleSpawner spawner = FindInScene<ObstacleSpawner>().Single();
        CoopController coop = FindInScene<CoopController>().Single();
        StageController stageController = FindInScene<StageController>().Single();
        Transform player1 = GetField<Transform>(coop, "player1");
        Transform player2 = GetField<Transform>(coop, "player2");
        Assert.AreSame(player1, GetField<Transform>(spawner, "forwardReference"), "장애물 위치 기준은 Player1");

        var obstacle = AssetDatabase.LoadAssetAtPath<GameObject>(OBSTACLE_PREFAB_PATH);
        var box = obstacle.GetComponentInChildren<BoxCollider>();
        float obstacleHalfDepth = box.size.z * box.transform.lossyScale.z / 2f;
        float playerRadius = player1.GetComponent<CapsuleCollider>().radius * player1.lossyScale.z;

        float centerLaneX = GetField<float>(coop, "centerLaneX");
        float laneSpacing = GetField<float>(coop, "laneSpacing");

        return new FixedStage
        {
            Cycles = GetField<List<ObstaclePattern>>(spawner, "patterns").SelectMany(pattern => pattern.Cycles).ToList(),
            Interval = GetField<float>(spawner, "cycleIntervalSeconds"),
            SpawnDistance = GetField<float>(spawner, "spawnDistance"),
            Speed = coop.ForwardSpeed,
            Cooldown = GetField<float>(coop, "moveCooldownSeconds"),
            ConfirmSeconds = GetField<float>(coop, "mergeConfirmSeconds"),
            Margin = coop.TransmissionMarginSeconds,
            LateLimit = coop.LateInputLimitSeconds,
            Player1StartLane = LaneOf(player1.position.x, centerLaneX, laneSpacing),
            Player2StartLane = LaneOf(player2.position.x, centerLaneX, laneSpacing),
            HitDistance = obstacleHalfDepth + playerRadius,
            ClearMargin = GetField<float>(stageController, "clearMarginAfterLastObstacle"),
            AssassinationWindow = GetField<float>(stageController, "assassinationWindowSeconds"),
        };
    }

    private static int LaneOf(float x, float centerLaneX, float laneSpacing)
    {
        for (int lane = CoopLanes.LEFT_LANE; lane <= CoopLanes.RIGHT_LANE; lane++)
        {
            if (Mathf.Approximately(RailLayout.LaneX(lane, centerLaneX, laneSpacing), x)) return lane;
        }

        Assert.Fail($"x={x}는 레일 위치가 아닙니다");
        return 0;
    }

    private List<T> FindInScene<T>() where T : Component
    {
        return scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<T>(true))
            .ToList();
    }

    private static T GetField<T>(object target, string name)
    {
        FieldInfo field = target.GetType().GetField(name, FIELD_FLAGS);
        Assert.IsNotNull(field, $"{target.GetType().Name}.{name}");
        return (T)field.GetValue(target);
    }
}
