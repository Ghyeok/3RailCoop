using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;

/// <summary>
/// 충돌 → 게임 오버 → 재시도, 목표 거리 클리어의 씬 통합 (S-302), 무작위 모드의 자동 클리어 지점 (S-502),
/// 사망 기록·진행 바 (S-602), 클리어 판정 뒤 여유 시간과 클리어 화면 (S-306).
/// </summary>
public class StageControllerTests
{
    private const BindingFlags FIELD_FLAGS = BindingFlags.NonPublic | BindingFlags.Instance;
    private const float CLEAR_MARGIN = 1f;

    private readonly List<Object> created = new List<Object>();
    private Transform player1;
    private Transform player2;
    private CoopController coop;

    [TearDown]
    public void TearDown()
    {
        // 스포너가 만든 장애물은 created에 없으므로, 테스트가 중간에 실패해도 다음 테스트에 남지 않게 지운다.
        foreach (Obstacle obstacle in Object.FindObjectsByType<Obstacle>(FindObjectsSortMode.None))
            Object.Destroy(obstacle.gameObject);

        foreach (Object o in created)
        {
            if (o != null) Object.Destroy(o);
        }

        created.Clear();
    }

    [UnityTest]
    public IEnumerator Collision_GameOver_ThenRetryResetsToStart()
    {
        // Player1(1번 레일, x=-4) 앞에 장애물을 둔다.
        CreateObstacle(new Vector3(-4f, 0f, 1.5f));
        StageController stage = CreateStage(1000f);

        yield return WaitUntilOrTimeout(() => stage.State != StageState.Playing, 2f);
        Assert.AreEqual(StageState.GameOver, stage.State, "한 명이 부딪히면 공동 게임 오버");
        Assert.IsFalse(coop.enabled, "게임 오버 중 이동·분리 입력과 전진을 멈춘다");

        float stoppedZ = player2.position.z;
        yield return new WaitForSeconds(0.1f);
        Assert.AreEqual(stoppedZ, player2.position.z, "진행이 멈춘다");

        stage.Retry();

        Assert.AreEqual(StageState.Playing, stage.State);
        Assert.IsTrue(coop.enabled);
        Assert.AreEqual(new Vector3(-4f, 0f, 0f), player1.position);
        Assert.AreEqual(new Vector3(4f, 0f, 0f), player2.position);
    }

    [UnityTest]
    public IEnumerator Retry_ResetsMergeState()
    {
        StageController stage = CreateStage(1000f);
        yield return null;

        // 1번·3번에서 중앙으로 들어와 합체한 상태를 만든다.
        CoopLanes lanes = GetLanes();
        MergeAtCenterNow(lanes);
        Assert.IsTrue(lanes.IsMerged);

        // 게임 오버로 만든 뒤 재시도한다.
        typeof(StageController).GetMethod("OnHitObstacle", FIELD_FLAGS).Invoke(stage, new object[] { player1.GetComponent<PlayerHitbox>() });
        stage.Retry();

        CoopLanes reset = GetLanes();
        Assert.IsFalse(reset.IsMerged);
        Assert.AreEqual(CoopLanes.LEFT_LANE, reset.Player1Lane);
        Assert.AreEqual(CoopLanes.RIGHT_LANE, reset.Player2Lane);
    }

    [UnityTest]
    public IEnumerator ReachingTargetDistance_Clears_ThenRetryRestarts()
    {
        StageController stage = CreateStage(1f);

        yield return WaitUntilOrTimeout(() => stage.State != StageState.Playing, 2f);
        Assert.AreEqual(StageState.Cleared, stage.State);
        Assert.IsFalse(coop.enabled);

        stage.Retry();

        Assert.AreEqual(StageState.Playing, stage.State);
        Assert.AreEqual(0f, player1.position.z);
    }

    [UnityTest]
    public IEnumerator Retry_IsIgnoredWhilePlaying()
    {
        StageController stage = CreateStage(1000f);
        yield return new WaitForSeconds(0.1f);
        float z = player1.position.z;

        stage.Retry();

        Assert.AreEqual(StageState.Playing, stage.State);
        Assert.AreEqual(z, player1.position.z, "진행 중 재시도는 위치를 되돌리지 않는다");
    }

    [UnityTest]
    public IEnumerator RandomMode_ClearsJustAfterLastObstacle_ThenRetryClearsAgain()
    {
        // 고정 목표 거리(1000)가 아니라 스포너가 정한 클리어 지점(마지막 장애물 직후)에서 클리어한다 (S-502).
        StageController stage = CreateStage(1000f);
        ObstacleSpawner spawner = CreateRandomSpawner(2);
        SetStageField(stage, "obstacleSpawner", spawner);
        SetStageField(stage, "clearMarginAfterLastObstacle", CLEAR_MARGIN);
        spawner.gameObject.SetActive(true);

        for (int attempt = 0; attempt < 2; attempt++)
        {
            yield return WaitUntilOrTimeout(() => stage.State != StageState.Playing, 5f);

            Assert.AreEqual(StageState.Clearing, stage.State);
            AssertConfirmedJustAfterLastObstacle(spawner);

            yield return WaitUntilOrTimeout(() => stage.State == StageState.Cleared, 5f);
            Assert.AreEqual(StageState.Cleared, stage.State);

            stage.Retry();
            Assert.AreEqual(StageState.Playing, stage.State);
        }
    }

    [UnityTest]
    public IEnumerator FixedMode_ClearsJustAfterLastObstacle_WithoutWaitingForTrailingEmptyCycles()
    {
        // 고정 순서 모드도 Inspector 목표 거리(1000)가 아니라 마지막 장애물 직후에 판정한다 (D-017).
        StageController stage = CreateStage(1000f);
        ObstacleSpawner spawner = CreateSpawner(new List<int> { 0, 2, 0, 0, 0 }, ObstacleSpawner.PatternOrder.Fixed);
        SetSpawnerField(spawner, "cycleIntervalSeconds", 0.5f);
        SetStageField(stage, "obstacleSpawner", spawner);
        SetStageField(stage, "clearMarginAfterLastObstacle", CLEAR_MARGIN);
        spawner.gameObject.SetActive(true);

        yield return WaitUntilOrTimeout(() => stage.State != StageState.Playing, 5f);

        Assert.AreEqual(StageState.Clearing, stage.State);
        Assert.IsFalse(spawner.HasFinishedSpawning, "마지막 장애물 뒤 빈 사이클을 기다리지 않는다");
        AssertConfirmedJustAfterLastObstacle(spawner);
    }

    [UnityTest]
    public IEnumerator Clearing_IgnoresCollision_KeepsMoving_ThenShowsClearAfterLastObstacleDespawned()
    {
        StageController stage = CreateStage(1000f);
        ObstacleSpawner spawner = CreateRandomSpawner(2);
        SetStageField(stage, "obstacleSpawner", spawner);
        SetStageField(stage, "clearMarginAfterLastObstacle", CLEAR_MARGIN);
        spawner.gameObject.SetActive(true);
        int hits = 0;
        player1.GetComponent<PlayerHitbox>().HitObstacle += _ => hits++;

        yield return WaitUntilOrTimeout(() => stage.State != StageState.Playing, 5f);
        Assert.AreEqual(StageState.Clearing, stage.State);
        Assert.AreEqual(1f, stage.ProgressValue, "판정하면 진행 바가 가득 찬다");

        // 판정 뒤 Player1 앞에 장애물을 두어 부딪히게 한다.
        CreateObstacle(new Vector3(-4f, 0f, player1.position.z + 1.5f));
        float judgedZ = player1.position.z;
        yield return WaitUntilOrTimeout(() => hits > 0, 1f);

        Assert.AreEqual(1, hits, "판정 뒤 장애물에 닿았다");
        Assert.AreEqual(StageState.Clearing, stage.State, "판정 뒤 충돌은 게임 오버가 아니다");
        Assert.AreEqual(0, stage.Record.GetDeaths(0), "판정 뒤 충돌은 사망이 아니다");
        Assert.IsTrue(coop.enabled, "판정 뒤에도 이동·분리 입력을 받는다");
        Assert.That(player1.position.z, Is.GreaterThan(judgedZ), "판정 뒤에도 전진한다");
        Assert.IsTrue(HoldsClearScreen(spawner), "마지막 장애물이 아직 남아 있다");

        yield return WaitUntilOrTimeout(() => stage.State == StageState.Cleared, 5f);

        Assert.AreEqual(StageState.Cleared, stage.State);
        Assert.IsFalse(HoldsClearScreen(spawner), "마지막 장애물 사이클이 지워진 뒤 띄운다");
        Assert.IsFalse(coop.enabled, "클리어 화면에서는 전진·입력을 멈춘다");
        Assert.AreEqual(1f, stage.ProgressValue);
        float stoppedZ = player1.position.z;
        yield return new WaitForSeconds(0.1f);
        Assert.AreEqual(stoppedZ, player1.position.z);
    }

    [UnityTest]
    public IEnumerator Retry_IgnoredBeforeClearShown_ThenResetsRecordAndProgress()
    {
        StageController stage = CreateStage(1000f);
        ObstacleSpawner spawner = CreateRandomSpawner(2);
        SetStageField(stage, "obstacleSpawner", spawner);
        SetStageField(stage, "clearMarginAfterLastObstacle", CLEAR_MARGIN);
        spawner.gameObject.SetActive(true);
        yield return null;

        // 사망 기록을 하나 남기고 다시 시작한다.
        typeof(StageController).GetMethod("OnHitObstacle", FIELD_FLAGS).Invoke(stage, new object[] { player1.GetComponent<PlayerHitbox>() });
        stage.Retry();
        Assert.AreEqual(1, stage.Record.GetDeaths(0));

        yield return WaitUntilOrTimeout(() => stage.State != StageState.Playing, 5f);
        Assert.AreEqual(StageState.Clearing, stage.State);
        float z = player1.position.z;

        stage.Retry();

        Assert.AreEqual(StageState.Clearing, stage.State, "클리어 화면 전의 재시도는 무시한다");
        Assert.AreEqual(z, player1.position.z, "위치를 되돌리지 않는다");
        Assert.AreEqual(1, stage.Record.GetDeaths(0));
        Assert.AreEqual(1f, stage.ProgressValue);

        yield return WaitUntilOrTimeout(() => stage.State == StageState.Cleared, 5f);
        Assert.AreEqual(StageState.Cleared, stage.State);

        stage.Retry();

        Assert.AreEqual(StageState.Playing, stage.State);
        Assert.AreEqual(0f, player1.position.z);
        Assert.AreEqual(0, stage.Record.GetDeaths(0), "클리어 화면 뒤 다시 시작하면 기록을 0으로 만든다");
        Assert.AreEqual(0f, stage.ProgressValue, "진행 바를 0으로 만든다");
    }

    [UnityTest]
    public IEnumerator Disconnect_WhileClearing_ClearsAtOnce_ShowsBothMessages_IgnoresRetry()
    {
        // S-402, D-024: 클리어 확정 뒤 연결이 끊기면 장애물이 사라지기를 기다리지 않고 바로 클리어로 처리한다.
        StageController stage = CreateStage(1000f);
        TMP_Text message = CreateMessageText(stage);
        ObstacleSpawner spawner = CreateRandomSpawner(2);
        SetStageField(stage, "obstacleSpawner", spawner);
        SetStageField(stage, "clearMarginAfterLastObstacle", CLEAR_MARGIN);
        spawner.gameObject.SetActive(true);

        yield return WaitUntilOrTimeout(() => stage.State != StageState.Playing, 5f);
        Assert.AreEqual(StageState.Clearing, stage.State);
        Assert.IsTrue(HoldsClearScreen(spawner));

        LogAssert.Expect(LogType.Log, new Regex("연결이 끊긴 뒤 확정"));
        stage.OnPeerDisconnected();

        Assert.AreEqual(StageState.Cleared, stage.State, "바로 클리어 화면");
        Assert.IsTrue(stage.IsConnectionLost);
        Assert.IsFalse(coop.enabled, "그 자리에서 멈춘다");
        Assert.IsTrue(message.gameObject.activeSelf);
        Assert.AreEqual("CLEAR!\nConnection lost", message.text);

        float z = player1.position.z;
        stage.Retry();
        yield return null;
        Assert.AreEqual(StageState.Cleared, stage.State, "연결이 끊긴 뒤 재시도는 무시한다");
        Assert.AreEqual(z, player1.position.z);
    }

    [UnityTest]
    public IEnumerator Disconnect_WhilePlaying_FreezesInPlace_IgnoresCollisionAndRetry()
    {
        StageController stage = CreateStage(1000f);
        TMP_Text message = CreateMessageText(stage);
        yield return new WaitForSeconds(0.1f);

        stage.OnPeerDisconnected();
        float z = player1.position.z;
        yield return new WaitForSeconds(0.1f);

        Assert.AreEqual(StageState.Playing, stage.State, "진행 중이면 상태는 그대로 멈춘다");
        Assert.IsFalse(coop.enabled);
        Assert.AreEqual(z, player1.position.z, "전진하지 않는다");
        Assert.AreEqual("Connection lost", message.text);
        Assert.IsTrue(message.gameObject.activeSelf);

        typeof(StageController).GetMethod("OnHitObstacle", FIELD_FLAGS).Invoke(stage, new object[] { player1.GetComponent<PlayerHitbox>() });
        Assert.AreEqual(StageState.Playing, stage.State, "끊긴 뒤 충돌은 판정하지 않는다");
        Assert.AreEqual(0, stage.Record.GetDeaths(0));
    }

    [UnityTest]
    public IEnumerator Disconnect_AfterGameOver_KeepsGameOver_ShowsConnectionLost()
    {
        StageController stage = CreateStage(1000f);
        TMP_Text message = CreateMessageText(stage);
        yield return null;
        typeof(StageController).GetMethod("OnHitObstacle", FIELD_FLAGS).Invoke(stage, new object[] { player1.GetComponent<PlayerHitbox>() });
        Assert.AreEqual(StageState.GameOver, stage.State);

        stage.OnPeerDisconnected();
        stage.Retry();

        Assert.AreEqual(StageState.GameOver, stage.State, "재시도는 무시한다");
        Assert.AreEqual("GAME OVER\nConnection lost", message.text);
    }

    [UnityTest]
    public IEnumerator Guest_FollowsHostStage_IgnoresOwnCollisionAndRetry()
    {
        // S-402: 게스트는 충돌·클리어를 판정하지 않고 호스트가 정한 상태를 따른다. 게임 오버 때 호스트가 멈춘 시각의 위치로 맞춘다.
        StageController stage = CreateStage(1000f);
        TMP_Text message = CreateMessageText(stage);
        coop.AttachNetwork(null, OnlineRole.Guest);
        stage.AttachNetwork(null, OnlineRole.Guest);

        double start = Time.time + 0.1;
        stage.BeginOnlineAttempt(start, 1, ObstacleSpawner.PatternOrder.Fixed);
        yield return new WaitUntil(() => Time.time > start + 0.1);
        Assert.Greater(player1.position.z, 0f, "출발 시각부터 전진");

        typeof(StageController).GetMethod("OnHitObstacle", FIELD_FLAGS).Invoke(stage, new object[] { player1.GetComponent<PlayerHitbox>() });
        Assert.AreEqual(StageState.Playing, stage.State, "게스트 화면의 충돌은 판정하지 않는다");

        stage.ApplyHostStage(StageSyncKind.GameOver, start + 0.04);
        Assert.AreEqual(StageState.GameOver, stage.State);
        Assert.IsFalse(coop.enabled);
        Assert.AreEqual(0.2f, player1.position.z, 0.0001f, "호스트가 멈춘 위치(속도 5 × 0.04초)");
        Assert.AreEqual("GAME OVER\nWaiting for host", message.text);

        stage.Retry();
        Assert.AreEqual(StageState.GameOver, stage.State, "게스트의 재시도는 무시한다");

        // 호스트의 재시도: 두 번째 시도가 시작 위치에서 다시 출발한다.
        start = Time.time + 0.1;
        stage.BeginOnlineAttempt(start, 2, ObstacleSpawner.PatternOrder.Fixed);
        Assert.AreEqual(StageState.Playing, stage.State);
        Assert.AreEqual(0f, player1.position.z);
        Assert.IsTrue(coop.enabled);
        Assert.IsFalse(message.gameObject.activeSelf);

        stage.ApplyHostStage(StageSyncKind.Clearing, start + 0.05);
        Assert.AreEqual(StageState.Clearing, stage.State);
        LogAssert.Expect(LogType.Log, new Regex("스테이지 클리어를 확정했습니다"));
        stage.ApplyHostStage(StageSyncKind.Cleared, start + 0.06);
        Assert.AreEqual(StageState.Cleared, stage.State);
        Assert.AreEqual("CLEAR!\nWaiting for host", message.text);
        yield return null;
    }

    [UnityTest]
    public IEnumerator Host_ReportsGameOverWithPositionTime_AndWaitsForNetworkToRetry()
    {
        StageController stage = CreateStage(1000f);
        coop.AttachNetwork(null, OnlineRole.Host);
        stage.AttachNetwork(null, OnlineRole.Host);
        var judged = new List<(StageSyncKind Kind, double Time)>();
        stage.StageJudged += (kind, time) => judged.Add((kind, time));

        double start = Time.time + 0.2;
        stage.BeginOnlineAttempt(start, 1, ObstacleSpawner.PatternOrder.Fixed);
        yield return null;
        Assert.AreEqual(0f, player1.position.z, "출발 전에는 서 있다");

        yield return new WaitUntil(() => Time.time > start + 0.1);
        typeof(StageController).GetMethod("OnHitObstacle", FIELD_FLAGS).Invoke(stage, new object[] { player1.GetComponent<PlayerHitbox>() });

        Assert.AreEqual(StageState.GameOver, stage.State);
        Assert.AreEqual(1, judged.Count);
        Assert.AreEqual(StageSyncKind.GameOver, judged[0].Kind);
        Assert.AreEqual(coop.PositionTime, judged[0].Time, "멈춘 위치를 계산한 시각");
        Assert.AreEqual(coop.DistanceAt(judged[0].Time), player1.position.z, 0.0001f);

        // 호스트 재시도는 네트워크가 출발 시각을 정해야 진행된다.
        stage.Retry();
        Assert.AreEqual(StageState.GameOver, stage.State);
    }

    [UnityTest]
    public IEnumerator Guest_ShowsHostRecord_IgnoresOtherAttemptAndOwnCollision()
    {
        // S-601: 게스트는 호스트가 보낸 사망·암살 횟수를 그대로 표시하고, 지금 시도의 기록이 아니면 버린다.
        StageController stage = CreateStage(1000f);
        (TMP_Text p1Text, TMP_Text p2Text) = CreateRecordTexts(stage);
        coop.AttachNetwork(null, OnlineRole.Guest);
        stage.AttachNetwork(null, OnlineRole.Guest);
        yield return null;

        Assert.IsFalse(stage.ApplyHostRecord(1, new KillDeathSnapshot(1, 1, 1, 1)), "첫 시도를 시작하기 전");
        stage.BeginOnlineAttempt(Time.time + 0.1, 1, ObstacleSpawner.PatternOrder.Fixed);

        Assert.IsTrue(stage.ApplyHostRecord(1, new KillDeathSnapshot(2, 1, 3, 4)));
        Assert.AreEqual("P1 Deaths 2 / Kills 1", p1Text.text);
        Assert.AreEqual("P2 Deaths 3 / Kills 4", p2Text.text);

        Assert.IsFalse(stage.ApplyHostRecord(2, new KillDeathSnapshot(9, 9, 9, 9)), "다음 시도의 기록");
        Assert.IsFalse(stage.ApplyHostRecord(0, new KillDeathSnapshot(9, 9, 9, 9)), "이전 시도의 기록");
        Assert.AreEqual("P1 Deaths 2 / Kills 1", p1Text.text);
        Assert.AreEqual("P2 Deaths 3 / Kills 4", p2Text.text);

        typeof(StageController).GetMethod("OnHitObstacle", FIELD_FLAGS).Invoke(stage, new object[] { player2.GetComponent<PlayerHitbox>() });
        Assert.AreEqual(new KillDeathSnapshot(2, 1, 3, 4), stage.Record.Snapshot(), "게스트 화면의 충돌은 기록하지 않는다");

        // 호스트의 재시도: 두 번째 시도의 기록을 받는다.
        stage.ApplyHostStage(StageSyncKind.GameOver, Time.time);
        stage.BeginOnlineAttempt(Time.time + 0.1, 2, ObstacleSpawner.PatternOrder.Fixed);
        Assert.IsTrue(stage.ApplyHostRecord(2, new KillDeathSnapshot(3, 1, 3, 4)));
        Assert.AreEqual("P1 Deaths 3 / Kills 1", p1Text.text);
    }

    [UnityTest]
    public IEnumerator Host_ReportsRecordForEachDeath_IgnoresHostRecord()
    {
        // S-601: 호스트는 사망을 기록할 때마다 횟수를 알린다. 같은 충돌의 두 번째 사망은 게임 오버를 알린 뒤에 온다.
        StageController stage = CreateStage(1000f);
        coop.AttachNetwork(null, OnlineRole.Host);
        stage.AttachNetwork(null, OnlineRole.Host);
        var events = new List<string>();
        var records = new List<KillDeathSnapshot>();
        stage.StageJudged += (kind, time) => events.Add(kind.ToString());
        stage.RecordJudged += record =>
        {
            events.Add("Record");
            records.Add(record);
        };

        double start = Time.time + 0.1;
        stage.BeginOnlineAttempt(start, 1, ObstacleSpawner.PatternOrder.Fixed);
        yield return new WaitUntil(() => Time.time > start + 0.05);

        Assert.IsFalse(stage.ApplyHostRecord(1, new KillDeathSnapshot(5, 5, 5, 5)), "호스트는 받은 기록을 쓰지 않는다");

        MethodInfo hit = typeof(StageController).GetMethod("OnHitObstacle", FIELD_FLAGS);
        hit.Invoke(stage, new object[] { player1.GetComponent<PlayerHitbox>() });
        hit.Invoke(stage, new object[] { player2.GetComponent<PlayerHitbox>() });

        CollectionAssert.AreEqual(new[] { "Record", "GameOver", "Record" }, events);
        CollectionAssert.AreEqual(new[] { new KillDeathSnapshot(1, 0, 0, 0), new KillDeathSnapshot(1, 0, 1, 0) }, records);
    }

    [UnityTest]
    public IEnumerator Local_DoesNotReportRecord_IgnoresHostRecord()
    {
        StageController stage = CreateStage(1000f);
        (TMP_Text p1Text, _) = CreateRecordTexts(stage);
        var records = new List<KillDeathSnapshot>();
        stage.RecordJudged += records.Add;
        yield return null;

        typeof(StageController).GetMethod("OnHitObstacle", FIELD_FLAGS).Invoke(stage, new object[] { player1.GetComponent<PlayerHitbox>() });

        Assert.AreEqual(1, stage.Record.GetDeaths(0));
        CollectionAssert.IsEmpty(records, "로컬은 기록을 보내지 않는다");
        Assert.IsFalse(stage.ApplyHostRecord(0, new KillDeathSnapshot(5, 5, 5, 5)));
        Assert.AreEqual("P1 Deaths 1 / Kills 0", p1Text.text);
    }

    [UnityTest]
    public IEnumerator FirstOnlineAttempt_RestartsRunThatEndedBeforeStart()
    {
        // 출발 전에 상태가 바뀌었어도 첫 시도는 처음 상태에서 시작한다 (S-402 리뷰).
        StageController stage = CreateStage(1000f);
        coop.AttachNetwork(null, OnlineRole.Host);
        stage.AttachNetwork(null, OnlineRole.Host);
        yield return null;
        typeof(StageController).GetMethod("OnHitObstacle", FIELD_FLAGS).Invoke(stage, new object[] { player1.GetComponent<PlayerHitbox>() });
        Assert.AreEqual(StageState.GameOver, stage.State);

        stage.BeginOnlineAttempt(Time.time + 0.1, 1, ObstacleSpawner.PatternOrder.Fixed);

        Assert.AreEqual(StageState.Playing, stage.State);
        Assert.IsTrue(coop.enabled);
    }

    [UnityTest]
    public IEnumerator RandomMode_InactiveSpawner_UsesInspectorTargetDistance()
    {
        // 무작위 모드 스포너가 비활성이면 클리어 지점이 정해지지 않으므로 Inspector 목표 거리로 클리어한다.
        StageController stage = CreateStage(1f);
        SetStageField(stage, "obstacleSpawner", CreateRandomSpawner(2));

        yield return WaitUntilOrTimeout(() => stage.State != StageState.Playing, 2f);

        Assert.AreEqual(StageState.Cleared, stage.State);
    }

    [UnityTest]
    public IEnumerator RandomMode_NoObstacles_UsesInspectorTargetDistance()
    {
        // 설정 오류로 장애물이 하나도 없으면 생성 거리 직후가 아니라 Inspector 목표 거리에서 클리어한다.
        StageController stage = CreateStage(6f);
        ObstacleSpawner spawner = CreateRandomSpawner(0);
        SetStageField(stage, "obstacleSpawner", spawner);
        LogAssert.Expect(LogType.Error, new Regex(@"장애물 없음"));
        LogAssert.Expect(LogType.Error, new Regex(@"난이도 1에 유효한 패턴이 없습니다"));
        LogAssert.Expect(LogType.Error, new Regex(@"장애물이 있는 유효한 패턴이 없어 장애물 없이 진행합니다"));
        spawner.gameObject.SetActive(true);

        yield return WaitUntilOrTimeout(() => stage.State != StageState.Playing, 3f);

        Assert.AreEqual(StageState.Cleared, stage.State);
        Assert.That(coop.TravelledDistance, Is.GreaterThanOrEqualTo(6f));
    }

    [UnityTest]
    public IEnumerator Collision_RecordsDeathOfHitPlayer_AndRetryAccumulates()
    {
        // Player1(1번 레일) 앞에만 장애물이 있다. 재시도해도 같은 장애물에 다시 부딪힌다.
        CreateObstacle(new Vector3(-4f, 0f, 1.5f));
        StageController stage = CreateStage(1000f);

        for (int attempt = 1; attempt <= 2; attempt++)
        {
            yield return WaitUntilOrTimeout(() => stage.State != StageState.Playing, 2f);
            Assert.AreEqual(StageState.GameOver, stage.State);
            Assert.AreEqual(attempt, stage.Record.GetDeaths(0), "부딪힌 Player1의 사망이 재시도 동안 누적된다");
            Assert.AreEqual(0, stage.Record.GetDeaths(1), "부딪히지 않은 Player2는 사망이 아니다");
            Assert.AreEqual(0, stage.Record.GetKills(0) + stage.Record.GetKills(1), "로컬은 공용 분리 키라 암살이 없다");

            stage.Retry();
        }
    }

    [UnityTest]
    public IEnumerator MergedCollision_RecordsDeathForBothPlayers()
    {
        StageController stage = CreateStage(1000f);
        yield return null;

        // 1번·3번에서 중앙으로 들어와 합체하고, 두 플레이어 앞에 장애물을 둔다.
        MergeAtCenterNow(GetLanes());
        Assert.IsTrue(GetLanes().IsMerged);
        player1.position = new Vector3(0f, 0f, player1.position.z);
        player2.position = new Vector3(0f, 0f, player2.position.z);
        CreateObstacle(new Vector3(0f, 0f, player1.position.z + 1.5f));

        yield return WaitUntilOrTimeout(() => stage.State != StageState.Playing, 2f);

        Assert.AreEqual(StageState.GameOver, stage.State);
        Assert.AreEqual(1, stage.Record.GetDeaths(0));
        Assert.AreEqual(1, stage.Record.GetDeaths(1), "게임 오버가 된 프레임에 함께 닿은 플레이어도 사망이다");
    }

    [UnityTest]
    public IEnumerator Clear_KeepsRecord_ThenRetryResetsIt()
    {
        GameObject obstacle = CreateObstacle(new Vector3(-4f, 0f, 1.5f));
        StageController stage = CreateStage(1000f);
        yield return WaitUntilOrTimeout(() => stage.State != StageState.Playing, 2f);
        Assert.AreEqual(1, stage.Record.GetDeaths(0));

        // 장애물을 치우고 짧은 목표 거리로 클리어한다.
        Object.Destroy(obstacle);
        SetStageField(stage, "targetDistance", 1f);
        stage.Retry();
        yield return WaitUntilOrTimeout(() => stage.State != StageState.Playing, 2f);
        Assert.AreEqual(StageState.Cleared, stage.State);
        Assert.AreEqual(1, stage.Record.GetDeaths(0), "클리어 화면에서는 기록을 유지한다");

        stage.Retry();

        Assert.AreEqual(0, stage.Record.GetDeaths(0), "클리어 뒤 다시 시작하면 0부터 센다");
    }

    [UnityTest]
    public IEnumerator ProgressBar_RisesEveryFrame_FullAtClear_ResetsOnRetry()
    {
        StageController stage = CreateStage(3f);
        RectTransform fill = CreateProgressFill();
        SetStageField(stage, "progressFill", fill);

        float previous = 0f;
        int risingFrames = 0;
        while (stage.State == StageState.Playing)
        {
            yield return null;
            Assert.That(stage.ProgressValue, Is.GreaterThanOrEqualTo(previous), "진행 바는 줄어들지 않는다");
            if (stage.ProgressValue > previous) risingFrames++;
            previous = stage.ProgressValue;
            Assert.AreEqual(stage.ProgressValue, fill.anchorMax.x, 1e-6f, "채움 앵커가 진행 값을 따른다");
        }

        Assert.AreEqual(StageState.Cleared, stage.State);
        Assert.That(risingFrames, Is.GreaterThan(3), "여러 프레임에 걸쳐 조금씩 올라간다");
        Assert.AreEqual(1f, stage.ProgressValue);

        stage.Retry();

        Assert.AreEqual(0f, stage.ProgressValue);
        Assert.AreEqual(0f, fill.anchorMax.x);
    }

    [UnityTest]
    public IEnumerator RandomMode_ProgressUsesEstimateBeforeLastObstacle()
    {
        StageController stage = CreateStage(1000f);
        ObstacleSpawner spawner = CreateRandomSpawner(2);
        SetSpawnerField(spawner, "cycleIntervalSeconds", 1f);
        SetStageField(stage, "obstacleSpawner", spawner);
        SetStageField(stage, "clearMarginAfterLastObstacle", CLEAR_MARGIN);
        spawner.gameObject.SetActive(true);

        yield return new WaitForSeconds(0.5f);

        // 빈 사이클 1개 뒤 장애물: 예상 마지막 Z = 시작 Z + 생성 거리(2) + 1 × 간격(1초) × 속도.
        Assert.IsFalse(spawner.HasFinishedSpawning, "마지막 장애물을 아직 생성하지 않았다");
        float estimatedClear = 2f + coop.ForwardSpeed + CLEAR_MARGIN;
        Assert.That(stage.ProgressValue, Is.GreaterThan(0f), "클리어 지점이 정해지기 전에도 진행 바가 올라간다");
        Assert.AreEqual(coop.TravelledDistance / estimatedClear, stage.ProgressValue, 0.05f);

        yield return WaitUntilOrTimeout(() => stage.State != StageState.Playing, 5f);

        Assert.AreEqual(StageState.Clearing, stage.State);
        Assert.AreEqual(1f, stage.ProgressValue);
    }

    /// <summary>
    /// 판정이 클리어 지점(마지막 장애물 Z + 여유)을 넘은 첫 프레임에 일어났는지 확인한다.
    /// </summary>
    private void AssertConfirmedJustAfterLastObstacle(ObstacleSpawner spawner)
    {
        Assert.IsTrue(spawner.LastObstacleZ.HasValue);
        float clearDistance = spawner.LastObstacleZ.Value - coop.StartZ + CLEAR_MARGIN;
        Assert.That(coop.TravelledDistance, Is.GreaterThanOrEqualTo(clearDistance));
        Assert.That(coop.TravelledDistance, Is.LessThanOrEqualTo(clearDistance + coop.ForwardSpeed * Time.maximumDeltaTime),
            "클리어는 클리어 지점을 넘은 첫 프레임에 일어난다");
    }

    private TMP_Text CreateMessageText(StageController stage)
    {
        var messageObject = new GameObject("TestMessageText");
        created.Add(messageObject);
        TMP_Text message = messageObject.AddComponent<TextMeshPro>();
        SetStageField(stage, "messageText", message);
        return message;
    }

    private (TMP_Text Player1, TMP_Text Player2) CreateRecordTexts(StageController stage)
    {
        var player1Object = new GameObject("TestPlayer1RecordText");
        var player2Object = new GameObject("TestPlayer2RecordText");
        created.Add(player1Object);
        created.Add(player2Object);
        TMP_Text player1Text = player1Object.AddComponent<TextMeshPro>();
        TMP_Text player2Text = player2Object.AddComponent<TextMeshPro>();
        SetStageField(stage, "player1RecordText", player1Text);
        SetStageField(stage, "player2RecordText", player2Text);
        return (player1Text, player2Text);
    }

    private RectTransform CreateProgressFill()
    {
        var fill = new GameObject("TestProgressFill", typeof(RectTransform));
        created.Add(fill);
        var rect = (RectTransform)fill.transform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = new Vector2(0.5f, 1f);
        return rect;
    }

    private StageController CreateStage(float targetDistance)
    {
        player1 = CreatePlayer("TestPlayer1", -4f);
        player2 = CreatePlayer("TestPlayer2", 4f);

        var coopObject = new GameObject("TestCoopController");
        coopObject.SetActive(false);
        created.Add(coopObject);
        coop = coopObject.AddComponent<CoopController>();
        typeof(CoopController).GetField("player1", FIELD_FLAGS).SetValue(coop, player1);
        typeof(CoopController).GetField("player2", FIELD_FLAGS).SetValue(coop, player2);

        var stageObject = new GameObject("TestStageController");
        stageObject.SetActive(false);
        created.Add(stageObject);
        StageController stage = stageObject.AddComponent<StageController>();
        SetStageField(stage, "coopController", coop);
        SetStageField(stage, "targetDistance", targetDistance);
        SetStageField(stage, "playerHitboxes", new[]
        {
            player1.GetComponent<PlayerHitbox>(),
            player2.GetComponent<PlayerHitbox>()
        });

        coopObject.SetActive(true);
        stageObject.SetActive(true);
        return stage;
    }

    private Transform CreatePlayer(string name, float x)
    {
        var player = new GameObject(name);
        created.Add(player);
        player.transform.position = new Vector3(x, 0f, 0f);
        player.AddComponent<CapsuleCollider>().isTrigger = true;
        var body = player.AddComponent<Rigidbody>();
        body.isKinematic = true;
        body.useGravity = false;
        player.AddComponent<PlayerHitbox>();
        return player.transform;
    }

    private GameObject CreateObstacle(Vector3 position)
    {
        var obstacle = new GameObject("TestObstacle");
        created.Add(obstacle);
        obstacle.transform.position = position;
        obstacle.AddComponent<BoxCollider>();
        obstacle.AddComponent<Obstacle>();
        return obstacle;
    }

    private CoopLanes GetLanes()
    {
        return (CoopLanes)typeof(CoopController).GetField("lanes", FIELD_FLAGS).GetValue(coop);
    }

    /// <summary>1번·3번에서 지금 함께 중앙으로 들어온다. 쿨타임과 합체 확인 시간을 0으로 넣어 바로 합체한다.</summary>
    private static void MergeAtCenterNow(CoopLanes lanes)
    {
        lanes.Step(Time.time, new[] { new CoopInput(0, 1, false), new CoopInput(1, -1, false) }, 0f, 0f);
    }

    /// <summary>
    /// 빈 사이클 1개 뒤 사이클 하나짜리 패턴을 생성하는 무작위 모드 스포너. 2번 레일(가운데)에는 플레이어가 없다.
    /// </summary>
    private ObstacleSpawner CreateRandomSpawner(int cycle)
    {
        return CreateSpawner(new List<int> { cycle }, ObstacleSpawner.PatternOrder.Random);
    }

    /// <summary>
    /// 패턴 하나짜리 스포너. 무작위 모드는 패턴 앞에 빈 사이클 1개를 넣는다.
    /// </summary>
    private ObstacleSpawner CreateSpawner(List<int> cycles, ObstacleSpawner.PatternOrder order)
    {
        var prefab = new GameObject("TestSpawnedObstacle");
        prefab.AddComponent<Obstacle>();
        var pattern = ScriptableObject.CreateInstance<ObstaclePattern>();
        typeof(ObstaclePattern).GetField("cycles", FIELD_FLAGS).SetValue(pattern, cycles);

        var spawnerObject = new GameObject("TestSpawner");
        spawnerObject.SetActive(false);
        ObstacleSpawner spawner = spawnerObject.AddComponent<ObstacleSpawner>();
        SetSpawnerField(spawner, "obstaclePrefab", prefab);
        SetSpawnerField(spawner, "forwardReference", player1);
        SetSpawnerField(spawner, "stageClock", coop); // 출시 씬과 같이 CoopController 시계로 생성 시각·위치를 정한다
        SetSpawnerField(spawner, "spawnDistance", 2f);
        SetSpawnerField(spawner, "cycleIntervalSeconds", 0.1f);
        SetSpawnerField(spawner, "patternOrder", order);
        SetSpawnerField(spawner, "patterns", new List<ObstaclePattern> { pattern });
        SetSpawnerField(spawner, "randomPatternPool", new List<ObstaclePattern> { pattern });
        SetSpawnerField(spawner, "randomPatternCount", 1);
        SetSpawnerField(spawner, "difficultyShares", new List<ObstacleSpawner.DifficultyShare> { new ObstacleSpawner.DifficultyShare() });
        SetSpawnerField(spawner, "emptyCyclesBetweenPatterns", 1);

        created.AddRange(new Object[] { prefab, pattern, spawnerObject });
        return spawner;
    }

    /// <summary>마지막 장애물 사이클의 장애물이 남아 클리어 화면을 미루는지 (D-017). 거리 인자는 이 판정과 관계없다.</summary>
    private static bool HoldsClearScreen(ObstacleSpawner spawner)
    {
        return spawner.GetClearPoint(0f, 0f, 0f, 0f).HoldsClearScreen;
    }

    private static void SetSpawnerField(ObstacleSpawner spawner, string name, object value)
    {
        typeof(ObstacleSpawner).GetField(name, FIELD_FLAGS).SetValue(spawner, value);
    }

    private static void SetStageField(StageController stage, string name, object value)
    {
        typeof(StageController).GetField(name, FIELD_FLAGS).SetValue(stage, value);
    }

    private static IEnumerator WaitUntilOrTimeout(System.Func<bool> condition, float timeoutSeconds)
    {
        float end = Time.time + timeoutSeconds;
        while (!condition() && Time.time < end) yield return null;
    }
}
