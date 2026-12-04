# 01 코어 게임플레이 (로컬 규칙·스테이지 루프) 상세 리뷰

- 기준: `main` `aced6ee`. 작업 트리의 `Maplestory Bold SDF.asset`·`ProjectSettings.asset` 변경은 범위 밖입니다.
- 범위: `Assets/Scripts/*.cs` 20개(하위 폴더 제외)를 모두 끝까지 읽었습니다. 맥락 확인용으로 `Online/OnlineStageRules.cs`·`Online/InGameNetwork.cs`, 관련 EditMode·PlayMode 테스트, `Assets/Scenes/InGameScene.unity`의 직렬화 값, `Docs/DECISION.md` D-012~D-027, 일부 git 이력을 읽었습니다.
- 온라인 분기(역할 검사, 호스트·게스트 경로, 네트워크 적용 메서드)는 다른 리뷰어가 맡았습니다. 이 문서는 온라인 분기가 코어 구조를 어떻게 모양 짓는지만 다루고, 그런 곳은 본문에 따로 표시했습니다.
- 읽기 전용 리뷰입니다. 저장소 파일은 바꾸지 않았습니다.

## 1. 현재 구조

코어는 MonoBehaviour 7개(+ScriptableObject 1개)와 순수 C# 파일 12개로 되어 있습니다. 무게는 세 MonoBehaviour에 몰려 있습니다. `CoopController`는 두 플레이어 Transform, 키 입력, 레일 판정(`CoopInputTimeline` → `CoopLanes` → `LaneMovement`), 출발 시각 기준 전진 위치를 맡고, 그 결과로 사실상 '스테이지 시계'(`ClockNow`·`AttemptStartTime`·`ForwardSpeed`·`StartZ`·`TravelledDistance`)까지 겸합니다. 스포너는 이 컴포넌트를 `stageClock`으로, 카메라는 `forwardSource`로 참조합니다. `ObstacleSpawner`는 시도마다 패턴을 계획하고(고정: `ObstaclePatternResolver`, 무작위: `StagePatternPlanner`) 설정 오류를 로그로 남기며, 사이클을 시각에 맞춰 만들고 지나간 장애물을 지우고, 클리어 판단용 진행 상태를 공개 멤버 다섯 개로 흘립니다. `StageController`는 `StageRun`(상태 전이)·`KillDeathRecord`(사망·암살)·`StageProgress`(진행 바)를 들고 있습니다. 그리고 스포너 상태로 클리어 지점을 계산하고, 재시도·온라인 시도 시작·게임 오버·클리어·연결 끊김 때 coop·카메라·스포너를 멈추거나 되돌리며, 상단 UI와 R/Esc 입력까지 처리합니다. `CoopPlayerVisuals`와 `QuarterViewCameraController`는 LateUpdate에서 coop 상태를 읽어 그리기만 합니다. `PlayerHitbox`·`Obstacle`은 충돌 이벤트와 표식입니다.

런타임 흐름(로컬)은 다음과 같습니다.

1. Awake: `CoopController`가 플레이어 X에서 시작 레일을 역산해 `CoopLanes`·`CoopInputTimeline`을 만들고 출발 시각을 지금으로 둡니다. `StageController`가 `StageRun`·`KillDeathRecord`를 만들고 OnEnable에서 `Stepped`·`HitObstacle`을 구독합니다.
2. Start: `ObstacleSpawner`가 첫 시도를 스스로 계획해 시작합니다(무작위 시드). 이렇게 첫 시도는 세 컴포넌트가 각자 시작합니다.
3. 매 프레임(세 MonoBehaviour의 Update 순서는 정해져 있지 않습니다): coop가 키 입력 → 타임라인 → 레일 판정 → X 정렬, Z = 출발부터 거리 → `Stepped` → `KillDeathRecord.RecordStep` 순서로 처리합니다. 스포너가 생성 시각이 된 사이클을 만들고 지나간 장애물을 지웁니다. `StageController`가 스포너의 공개 플래그로 클리어 지점을 정해 `StageRun`을 진행하고 진행 바를 갱신하며, `Clearing`이면 마지막 장애물이 지워질 때 `CompleteClear` → `EndRun`을 부릅니다.
4. 물리 콜백: `PlayerHitbox` → `StageController.OnHitObstacle` → `RecordDeath`·`ReportCollision` → `EndRun`(coop `enabled = false`, 스포너 정지, 메시지).
5. LateUpdate: 라벨·합체 Material, 카메라 Z = 시작 Z + `TravelledDistance`.
6. 재시도: `StageController.Retry`가 run·record·progress·coop·카메라·스포너·UI를 차례로 되돌립니다. 온라인에서는 같은 일을 `BeginOnlineAttempt`가 따로 합니다.

온라인이 코어를 모양 짓는 방식(온라인 리뷰어 영역과 겹침): 역할(`OnlineRole`)이 전략 타입이 아니라 일반 클래스 안의 모드 플래그로 들어와 `CoopController` 15줄·`StageController` 10줄에 `role ==` 분기가 있고, `StageController`의 공개 진입점마다 `!enabled || connectionLost || returnToRoomRequested || role …` 가드가 붙습니다. 이 문서의 F2·F7은 이 모양이 코어 상태 모델에 남긴 흔적만 다룹니다.

## 2. 측정

| 파일 | 줄 | 종류 |
|---|---:|---|
| StageController.cs | 437 | MonoBehaviour |
| CoopController.cs | 391 | MonoBehaviour |
| ObstacleSpawner.cs | 384 | MonoBehaviour |
| CoopLanes.cs (+`CoopInput`, `CoopStepResult`) | 250 | 순수 |
| StagePatternPlanner.cs | 156 | 순수 |
| CoopInputTimeline.cs (+`TimedCoopStep`) | 149 | 순수 |
| KillDeathRecord.cs (+`KillDeathSnapshot`) | 141 | 순수 |
| StageRun.cs (+`StageState`) | 115 | 순수 |
| CoopPlayerVisuals.cs | 76 | MonoBehaviour |
| ObstacleCycle.cs | 70 | 순수 |
| QuarterViewCameraController.cs | 62 | MonoBehaviour |
| ObstaclePatternResolver.cs | 61 | 순수 |
| StageScreenRules.cs | 57 | 순수 |
| LaneMovement.cs | 56 | 순수 |
| StageProgress.cs | 40 | 순수 |
| StageClearTiming.cs | 23 | 순수 |
| PlayerHitbox.cs | 17 | MonoBehaviour |
| ObstaclePattern.cs | 13 | ScriptableObject |
| ObstacleDespawn.cs | 13 | 순수 |
| Obstacle.cs | 8 | MonoBehaviour |
| 합계 | 2,519 | MonoBehaviour·SO 1,388줄(55%), 순수 1,131줄(45%) |

1k줄을 넘는 파일은 없습니다. 문제는 크기가 아니라 개념이 놓인 자리입니다. 측정에 쓴 명령과 결과는 다음과 같습니다(Git Bash, 저장소 루트).

```sh
wc -l Assets/Scripts/*.cs | sort -n                                    # 위 표
grep -c 'role [!=]= OnlineRole' Assets/Scripts/StageController.cs       # 10
grep -c 'role [!=]= OnlineRole' Assets/Scripts/CoopController.cs        # 15
grep -n 'UpdateMessage()\|UpdateRecordTexts()\|UpdateProgressFill()' Assets/Scripts/StageController.cs \
  | grep -v 'private void' | wc -l                                       # 16 (UI 갱신 호출 지점, F5)
grep -n 'lanes == null\|lanes != null' Assets/Scripts/CoopController.cs | wc -l   # 12 (설정 오류 null 보초, F2)
grep -n 'coopController.enabled' Assets/Scripts/StageController.cs      # 213, 302, 405 (외부에서 enabled 쓰기, F2)
grep -c 'FIELD_FLAGS\|SetStageField(\|SetSpawnerField(\|SetField(' \
  Assets/Tests/PlayMode/{StageController,ObstacleSpawner,CoopController,CoopPlayerVisuals}Tests.cs   # 53, 26, 17, 20
grep -rn 'OnHitObstacle' Assets/Tests | wc -l                            # 11 (private 메서드를 이름으로 호출)
# 씬 직렬화 값: InGameScene.unity에서 스크립트 GUID로 블록을 뽑아 확인
#   CoopController  centerLaneX 0, laneSpacing 4 / ObstacleSpawner centerLaneX 0, laneSpacing 4, stageClock = CoopController
#   QuarterViewCameraController movementMode 1(ConstantSpeed), target = Player1 / StageController cameraController 연결됨
```

**횡단 위험(모든 제안에 적용).** PlayMode 테스트 네 파일에 코어 MonoBehaviour의 private 멤버를 이름 문자열로 다루는 리플렉션 줄이 116줄 있습니다(위 grep, 상수 선언·헬퍼 정의 포함). 특히 `StageController.OnHitObstacle`을 리플렉션으로 11번 호출하고 `CoopController.lanes`·`ReceiveLocalInput`, `ObstacleSpawner.spawnedObstacles`를 읽습니다. private 이름을 바꾸거나 옮기면 컴파일은 되지만 PlayMode 실행에서 `NullReferenceException`으로 깨집니다. 아래 제안의 재검증 범위에 PlayMode 전체 스위트를 넣은 이유입니다. 장기적으로는 `internal` + `InternalsVisibleTo("ThreeRailCoop.Tests.PlayMode")`로 테스트 접점을 컴파일 타임에 묶는 `chore`를 권합니다(코어 코드 발견은 아니어서 번호를 붙이지 않았습니다).

**작은 순수 클래스 평가.** 프롬프트가 물은 '작은 클래스가 제값을 하는가'에 대한 답입니다.

| 타입 | 판정 | 이유 |
|---|---|---|
| `StageClearTiming` (23줄) | 흡수 (F1) | 한 줄 술어 2개뿐이고, 문서 주석이 말하는 '클리어 판정 지점을 아는 시점과 화면 표시 시점을 정하는' 일은 실제로 `StageController`가 합니다. |
| `StageProgress` (40줄) | 유지, 일부 이동 (F1) | 진행 바 값은 응집돼 있습니다. `EstimateLastObstacleZ`는 스폰 위치 예측이라 남의 식입니다. |
| `StagePatternPlanner` (156줄) | 유지, 일부 이동 (F1, F3) | `GetClearDistance`는 두 모드 공통 클리어 식인데 무작위 플래너에 있습니다. 빈 사이클 삽입 규칙은 반대로 MonoBehaviour에 있습니다. |
| `ObstaclePatternResolver` (61줄) | 유지, 확장 (F3) | 잘못된 이유와 첫 잘못된 사이클을 함께 돌려주면 스포너의 재검사가 사라집니다. |
| `ObstacleCycle` (70줄) | 유지, 일부 이동 (F4) | 사이클 정수 해석은 응집돼 있습니다. 레일→월드 X 변환과 레일 상수 사본은 남의 개념입니다. |
| `ObstacleDespawn` (13줄) | 유지 가능 | `>=` 경계를 테스트 5개로 고정합니다. 파일 하나 값으로는 작지만 해가 없습니다. |
| `StageRun` (115줄) | 유지, API 단순화 선택 (F1) | 상태 기계는 제값을 합니다. 거리 누적 API는 호출부와 맞지 않습니다. |
| `StageScreenRules`, `KillDeathRecord`, `CoopLanes`, `CoopInputTimeline`, `LaneMovement` | 유지 | 응집도가 높고 EditMode 테스트가 촘촘합니다. 발견은 없습니다. |

## 3. 발견 (우선순위 순)

### F1. 클리어 지점(D-017) 규칙이 다섯 파일에 흩어졌고, 실제 분기는 MonoBehaviour에 남았습니다

**위치와 근거.** 클리어 지점 하나의 개념이 아홉 조각으로 나뉘어 있습니다. (1) `StageController.GetTargetDistance`(StageController.cs:324-332)가 D-017 분기 전체를 가집니다: 스포너 없음·비활성이면 Inspector 거리, 마지막 장애물 사이클을 생성했으면 마지막 Z + 여유, 장애물 없이 생성을 마쳤으면 Inspector 거리, 그 밖에는 +∞입니다. (2) `GetEstimatedClearDistance`(365-370)는 `obstacleSpawner`를 null 검사 없이 역참조합니다. 이것이 안전한 이유는 다른 메서드의 암묵적 불변식, 곧 `GetTargetDistance`가 +∞를 돌려주는 경우가 '스포너가 있고 활성'일 때뿐이라는 사실입니다. (3) `TryShowClear`(338-345)는 같은 '스포너 있음·활성' 조건을 다시 쓰고 `HasSpawnedLastObstacle`·`HasDespawnedLastObstacle`을 조합합니다. (4) '+∞면 예상값을 쓴다'는 식이 `Update`(140)와 `UpdateGuestProgress`(316)에 복사돼 있습니다. (5) `ObstacleSpawner`는 판단 재료를 공개 멤버 다섯 개로 흘립니다: `HasFinishedSpawning`(71), `LastObstacleZ`(74, 이름과 달리 '지금까지 마지막으로 장애물을 만든 Z'), `HasSpawnedLastObstacle`(77), `HasDespawnedLastObstacle`(80-81), `EstimateLastObstacleZ`(87-96). 그중 `EstimateLastObstacleZ`는 92행에서 `HasSpawnedLastObstacle`을 인라인으로 다시 계산합니다. 상태 필드 `latestCycleIndex`(64)는 `BeginAttempt`(187, 194)와 `SpawnDueCycles`(211, 213)에서만 쓰이고, 언제나 `nextCycleIndex - 1`과 같은 중복 상태입니다. (6) `StageClearTiming.cs`는 한 줄 술어 두 개입니다. (7) 스폰 위치 예측식이 진행 바 클래스에 `StageProgress.EstimateLastObstacleZ`(StageProgress.cs:36-39)로, (8) 두 모드 공통 클리어 거리 식이 무작위 모드 플래너에 `StagePatternPlanner.GetClearDistance`(StagePatternPlanner.cs:106-109)로 들어가 있습니다. (9) `StageRun`은 거리를 누적하는 API(`Advance(delta)`, `SetTargetDistance`)를 갖지만, 호출부는 S-302 첫 구현(`86a84e4`)부터 매 프레임 `run.Advance(coopController.TravelledDistance - run.Distance)`(137)로 절대값을 흉내 내고 목표 거리를 매 프레임 덮어씁니다(134). `StageRun.TargetDistance` 게터는 제품 코드와 테스트 어디에서도 읽지 않습니다.

**문제.** AGENTS.md는 규칙 로직을 순수 C#에 두고 EditMode로 고정하라고 합니다. 그런데 여기서는 한 줄짜리 계산만 순수 클래스로 빠졌고, '어느 경우에 어느 값을 쓰는가'라는 실제 규칙(D-017 분기, 클리어 화면 보류 조건)은 `StageController`의 private 메서드 세 개에 남았습니다. 그 분기는 PlayMode(`StageControllerTests`의 `RandomMode_*`·`FixedMode_*`·`Clearing_*`)로만 확인됩니다. 순수 클래스가 규칙을 담는 것이 아니라 규칙의 부품을 담는 '구색용 추출'입니다. 그 결과 D-017 하나를 이해하려면 다섯 파일을 오가야 하고, 스포너는 내부 상태를 판단 조각으로 쪼개 노출해야 하며, 메서드 사이 암묵적 불변식(2)이 생겼습니다. `StageClearTiming`의 문서 주석은 '클리어 판정 지점을 아는 시점과 클리어 화면을 띄우는 시점을 정한다'고 말하지만, 정하는 곳은 `StageController`입니다.

**제안(목표 형태).** 생성 진행 상태를 한 순수 타입으로 모으고, D-017 규칙을 그 타입을 입력으로 받는 순수 함수 하나로 만듭니다. `StageController`는 결과 세 값만 씁니다.

```csharp
// 순수 C#. ObstacleSpawner가 시도마다 계획한 사이클로 새로 만든다 (EditMode 대상).
public sealed class ObstacleSchedule
{
    public ObstacleSchedule(IReadOnlyList<int> cycles);   // FinalObstacleCycle = 마지막 0 아닌 사이클 (현 188행)
    public IReadOnlyList<int> Cycles { get; }
    public int NextCycleIndex { get; private set; }        // latestCycleIndex 삭제 (= NextCycleIndex - 1)
    public bool IsComplete => NextCycleIndex >= Cycles.Count;                         // 현 HasFinishedSpawning
    public bool HasSpawnedFinalObstacle => FinalObstacleCycle >= 0 && NextCycleIndex > FinalObstacleCycle; // StageClearTiming 흡수
    public float? LatestObstacleZ { get; private set; }    // 현 LastObstacleZ, 뜻에 맞는 이름
    public void MarkSpawned(float z, bool hadObstacle);    // 현 SpawnDueCycles 210-213행
    public float? EstimateFinalObstacleZ(float cycleIntervalSeconds, float forwardSpeed); // 현 87-96행 + StageProgress 36-39행
}

// 순수 C#. D-017 클리어 지점 규칙. StageController 324-345·365-370행과 140·316행의 식을 대체한다.
public readonly struct ClearPoint
{
    public readonly float JudgeDistance;    // StageRun이 Clearing으로 바뀌는 거리, 아직 모르면 +∞
    public readonly float ProgressDistance; // 진행 바 분모, 모르면 예상값, 그것도 없으면 +∞
    public readonly bool HoldsClearScreen;  // 마지막 장애물 사이클이 남아 클리어 화면을 미루는지

    public static ClearPoint WithoutSpawner(float fallbackDistance);                  // 스포너 없음·비활성
    public static ClearPoint From(ObstacleSchedule scheduleOrNull, int remainingObstacles, float startZ,
        float margin, float fallbackDistance, float cycleIntervalSeconds, float forwardSpeed);
    // scheduleOrNull == null: 스포너 Start 전(+∞, 지금과 같음). 설정 오류는 스포너가 빈 일정을 만들어 즉시 fallback.
}

// StageController.Update의 진행 블록 (호스트·로컬). 게스트도 같은 ClearPoint를 쓴다.
ClearPoint clear = CurrentClearPoint();   // 스포너 없음·비활성 판단은 이 한 곳
run.SetTargetDistance(clear.JudgeDistance);
run.Advance(coopController.TravelledDistance - run.Distance);
progress.Update(run.Distance, clear.ProgressDistance);
```

삭제되는 것: `StageClearTiming.cs` 전체, `StageProgress.EstimateLastObstacleZ`, `StagePatternPlanner.GetClearDistance`, `StageController`의 `GetTargetDistance`·`GetEstimatedClearDistance`·`TryShowClear` 본문(호출부는 `clear.HoldsClearScreen` 확인으로 바뀜), 140·316행 중복 식, `ObstacleSpawner`의 상태 필드 `nextCycleIndex`·`latestCycleIndex`·`latestCycleZ`·`lastObstacleCycleIndex`(schedule 안으로). 테스트 변경을 줄이려면 스포너의 기존 공개 멤버(`HasFinishedSpawning`, `LastObstacleZ`, `HasDespawnedLastObstacle`, `EstimateLastObstacleZ`)는 schedule에 위임하는 한 줄 속성으로 남깁니다. 선택 사항으로 `StageRun.SetTargetDistance` + `Advance(delta)`를 `AdvanceTo(float distance, float clearDistance)` 하나로 바꾸면 거리 미러링이 사라집니다. 다만 `a + (b - a)`는 float에서 `b`와 1ulp 다를 수 있어, 클리어 경계와 정확히 같은 거리에서 판정 프레임이 바뀔 이론적 가능성이 있습니다. 이 프로젝트가 float 경계를 의도적으로 관리한다는 점을 생각해, 이 선택은 별도 결정으로 두고 기본안에서는 `Advance(delta)`를 유지합니다.

**동작 보존 근거.** 식과 분기를 옮기기만 합니다. 현재 경우 분류와 대응은 다음과 같습니다. 스포너 없음·비활성 → `WithoutSpawner`(지금 326행). 설정 오류(프리팹·기준 없음, 103행에서 `HasFinishedSpawning = true`) → 빈 일정이라 `IsComplete`가 참이고 최종 장애물이 없어 fallback(지금 331행과 같습니다). 스포너가 활성인데 아직 Start 전(PlayMode에서 `SetActive` 직후 프레임) → schedule이 null이라 +∞(지금은 `canSpawn`이 거짓이고 `lastObstacleCycleIndex = -1`, `HasFinishedSpawning = false`라 +∞). 이 세 번째 경우를 fallback과 합치면 진행 바 분모가 한 프레임 동안 바뀌므로 반드시 구분해야 합니다. `HoldsClearScreen = schedule != null && HasSpawnedFinalObstacle && remainingObstacles > 0`은 현재 `waitsForLastObstacle`(340-341)과 같습니다(`HasDespawnedLastObstacle`이 `HasSpawned && count == 0`이므로). `latestCycleIndex`를 `NextCycleIndex - 1`로 바꿔도 같은 값입니다.

**이득.** D-017 분기 전체가 EditMode로 고정되고, D-017을 읽으려면 파일 하나만 보면 됩니다. 파일 1개와 남의 자리에 놓인 정적 메서드 2개가 사라지고, `ObstacleSpawner`의 공개 판단 조각 5개가 `Schedule` 하나로 줄며, 메서드 사이 암묵적 null 불변식이 없어집니다. F8(스포너 시계)·종합 방향의 출발점이기도 합니다.

**위험과 재검증.** 직렬화 필드 변경이 없어 씬·프리팹 영향은 없습니다. 테스트 이전: `StageClearTimingTests` 6개, `StageProgressTests.EstimateLastObstacleZ_*` 1개, `StagePatternPlannerTests.GetClearDistance_*` 1개를 새 타입으로 옮기고, `ClearPoint` 경우별 EditMode 테스트를 추가합니다. PlayMode는 위 위임 속성을 남기면 수정이 필요 없습니다. EditMode·PlayMode 전체를 실행합니다. 온라인 전용 코드는 건드리지 않지만 호스트의 `Clearing` 판정과 게스트 진행 바가 같은 코드를 쓰므로, 별도 2PC 회차는 필요 없고 다음 마일스톤 2PC 회차의 `clear` 시나리오에 포함하면 됩니다. 로컬 수동 플레이 한 판으로 클리어 화면 시점을 눈으로 확인합니다.

**확신도.** 높음.

### F2. 시도 시작·정지 순서가 두 벌이고, 시도 수명주기를 소유한 곳이 없습니다

**위치와 근거.** 한 시도를 시작하는 일은 같은 순서의 단계(기록 초기화 여부 계산 → run 초기화 → `record.StartNextAttempt` → `progress.Reset` → coop 초기화·시작 → 카메라 초기화 → 스포너 재시작 → UI 갱신 세 번)입니다. 그런데 이 순서가 `StageController.Retry`의 로컬 경로(StageController.cs:204-218)와 `BeginOnlineAttempt`(231-248)에 두 번 쓰여 있습니다. 아래 계층도 같은 이중 구조입니다. `CoopController`는 `ResetToStart`(196-210)와 `BeginAttempt`(213-220)를 둡니다. `ResetToStart`의 208행은 로컬이면 지금, 온라인이면 null로 출발 시각을 정하지만, 유일한 온라인 호출자 `BeginAttempt`가 바로 218행에서 덮어씁니다. 208행의 역할 분기는 로컬 재시도만을 위해 존재합니다. `ObstacleSpawner`도 `Restart()`(150-153)와 `Restart(int, PatternOrder?)`(159-171) 두 진입점을 둡니다. 첫 시도는 또 다른 경로로, `CoopController.Awake`(165)·`ObstacleSpawner.Start`(115)·`StageRun` 생성자(Playing 초기값)가 각자 시작합니다. 그래서 온라인에서는 스포너가 Start에서 무작위 시드로 곧 버려질 계획을 한 번 세웁니다. 멈추는 쪽도 같습니다. `StageController`가 coop의 Unity `enabled`를 직접 쓰는 곳이 세 군데(213, 302, 405)이고, 같은 일을 `CoopController` 자신도 `BeginAttempt`(219)·`StopAt`(225)에서 합니다. `OnPeerDisconnected`의 else 갈래(301-304)와 `EndRun`(402-409)은 'coop 끄기 + 스포너 정지 + 메시지'라는 같은 묶음입니다.

**문제.** 시도별 상태를 하나 추가하는 사람(예: S-704 해금 기록, 새 HUD 요소)은 두 경로를 모두 고쳐야 합니다. 이미 갈라진 흔적도 있습니다. 로컬 `Retry`는 설정 오류로 꺼진 CoopController도 213행에서 다시 켜지만, 온라인 `BeginAttempt`는 215행에서 `lanes`가 null이면 켜지 않고 돌아갑니다(지금은 Update 282행이 막아 무해합니다). `enabled`가 '설정 정상'과 '시도 진행 중'이라는 두 뜻을 겸하고 바깥에서도 쓰이므로, `CoopController`는 공개 멤버마다 `lanes == null` 보초를 12곳(95-282행) 두게 됐습니다. `GameOver || Cleared` 검사도 `StageRun.Restart`(100), `Retry`(200), `BeginOnlineAttempt`(234), `StageScreenRules.Decide`(34)에 네 번 쓰여 있습니다.

**제안(목표 형태).** 시도 시작을 `StageController.StartAttempt` 한 곳으로 모으고, coop의 실행 상태는 coop만 쓰게 합니다.

```csharp
// StageController
public void Retry()
{
    if (!enabled || connectionLost || returnToRoomRequested || role == OnlineRole.Guest) return;
    if (run.State != StageState.GameOver && run.State != StageState.Cleared) return;

    if (role == OnlineRole.Host) { if (network != null) network.RequestNextAttempt(); return; }
    StartAttempt(coopController.ClockNow, seed: null, order: null);
}

public void BeginOnlineAttempt(double startTime, int seed, ObstacleSpawner.PatternOrder order)
{
    if (!enabled || connectionLost) return;
    if ((onlineAttemptCount > 0 || run.State != StageState.Playing)
        && run.State != StageState.GameOver && run.State != StageState.Cleared)
        Debug.LogWarning($"스테이지가 끝나기 전에 다음 시도를 받았습니다 (상태 {run.State}).", this);   // 현 조건 그대로
    onlineAttemptCount++;
    StartAttempt(startTime, seed, order);
}

// 시도 시작의 유일한 경로. 시도마다 되돌릴 상태는 여기에만 추가한다.
private void StartAttempt(double startTime, int? seed, ObstacleSpawner.PatternOrder? order)
{
    record.StartNextAttempt(resetCounts: run.State == StageState.Cleared);
    run.Reset();
    progress.Reset();
    coopController.BeginAttempt(startTime);                               // 위치·판정 초기화 + 출발 시각 + 켜기
    if (obstacleSpawner != null) obstacleSpawner.Restart(seed, order);    // seed null이면 새 무작위 시드
    RefreshHud();                                                         // F5. 카메라 초기화는 F6에서 삭제
}

// OnPeerDisconnected의 멈춤도 EndRun 하나로
if (OnlineStageRules.ClearsOnDisconnect(run.State)) CompleteClear(null); else EndRun(null);

// CoopController: enabled는 이 컴포넌트만 쓴다
public void BeginAttempt(double startTime);   // ResetToStart는 private, 208행 역할 분기 삭제
public void Stop();                           // StageController 302·405행의 coopController.enabled = false 대체
public void StopAt(double time);              // 기존
```

`StageRun.Restart`는 제품 코드에서 쓰이지 않게 되므로 테스트와 함께 지우거나 남깁니다. 첫 시도까지 `StartAttempt`로 모으는 것(coop Awake·spawner Start의 자가 시작 제거)은 더 깔끔합니다. 하지만 Awake와 Start가 다른 프레임에 불릴 수 있는 PlayMode 테스트에서 출발 시각이 한 프레임 밀릴 수 있어, 이번 제안에서는 제외하고 종합 방향에 남깁니다.

**동작 보존 근거.** (a) 로컬: `ResetToStart(); enabled = true;`와 `BeginAttempt(ClockNow)`는 같은 프레임에서 출발 시각·`PositionTime`·위치·타임라인·레일이 같습니다(로컬 `ClockNow`는 `Time.time`). 다른 점은 설정 오류 coop가 꺼진 채 남는 것뿐인데, 지금도 Update 282행에서 바로 돌아가므로 관찰되는 차이가 없습니다(가정). (b) 온라인 첫 시도에서 지금은 `onlineAttemptCount == 0 && State == Playing`이면 `run.Reset`·`record.StartNextAttempt`를 건너뜁니다. 이때 두 호출은 항등입니다. 출발 시각이 null인 동안 호스트 Update는 131행에서 run을 진행하지 않아 Distance가 0입니다. coop Update가 285행에서 멈춰 `Stepped`가 없으니 `splitter`가 비어 있습니다. Playing에서 사망이 기록되면 같은 호출 안에서 `ReportCollision`이 GameOver로 바꾸므로, Playing이면 `diedThisAttempt`·`killAwardedTo`도 비어 있습니다. 게스트의 `record.Apply` 값은 `StartNextAttempt(false)`가 건드리지 않습니다. (c) 경고 조건은 현재 식을 그대로 옮깁니다. (d) 'coop를 먼저 되돌린 뒤 스포너를 다시 시작'하는 순서(211행 주석)를 지킵니다. (e) `OnPeerDisconnected`의 새 형태는 기존 else 갈래 + 306행과 같은 호출 순서입니다(`EndRun`이 `UpdateMessage`를 포함하고 `CompleteClear`는 `EndRun`을 부릅니다). (f) `Restart(null, null)`은 `NewRandomSeed()`를 같은 횟수로 부릅니다.

**이득.** `StageController`에서 15줄 남짓한 중복과 coop `enabled` 직접 쓰기 3곳이 사라지고, `CoopController`의 공개 `ResetToStart`와 208행 역할 분기가 사라지며, 시도별 상태를 추가할 곳이 한 곳이 됩니다. 두 경로가 갈라지는 종류의 버그를 구조로 막습니다.

**위험과 재검증.** 직렬화 필드 변경이 없어 씬·프리팹 영향은 없습니다. `CoopControllerTests.ResetToStart_DropsInputsNotYetJudged`(135행)와 `CoopPlayerVisualsTests`(132행)가 공개 `ResetToStart`를 부르므로, `BeginAttempt(Time.time)`로 바꾸거나 `ResetToStart`를 공개로 남깁니다. `StageControllerTests`의 재시도·온라인 시도 테스트(`Collision_GameOver_ThenRetryResetsToStart`, `Guest_FollowsHostStage_*`, `Host_ReportsGameOver*`, `FirstOnlineAttempt_*`, `Clear_KeepsRecord_*`, `ProgressBar_*`)가 안전망입니다. EditMode·PlayMode 전체를 실행합니다. `BeginOnlineAttempt`와 `OnPeerDisconnected`가 바뀌므로 프로젝트 규칙상 2PC가 필요합니다. 자동 테스트 `retry`·`record` 시나리오(시도 재시작, 기록 누적, 클리어 뒤 초기화)와 창 닫기 끊김 한 번으로 확인합니다.

**확신도.** 높음.

### F3. 패턴 계획 규칙이 ObstacleSpawner에 남아 있고, 로그를 위해 판정을 다시 합니다

**위치와 근거.** `ObstacleSpawner` 384줄 중 약 120줄이 시도 계획입니다. `BeginAttempt`(177-199)가 모드를 고르고 마지막 장애물 사이클을 정합니다(188). `ResolveFixedAttemptCycles`(260-279)는 `ObstaclePattern` 목록을 원시 사이클 목록으로 바꾼 뒤(262-266) `ObstaclePatternResolver.Resolve`의 결과를 해석해 대체 불가 자리를 건너뛰고 사이클을 펼칩니다(270-278). `PlanRandomAttemptCycles`(284-320)는 같은 변환(286-293)을 하고 `StagePatternPlanner.Create` 결과를 해석한 뒤, D-012의 '시작과 패턴 사이 빈 사이클' 삽입(315-319)을 MonoBehaviour 안에서 합니다. 로그를 쓰려고 이미 내린 판정을 다시 합니다. `StagePatternPlanner.Create`가 48행에서 '사용 불가'를 정했는데 `LogUnusablePoolPattern`(322-332)이 null·`IsValid`를 다시 검사해 이유를 고릅니다. `Resolve`가 41행에서 '잘못됨'을 정했는데 `LogPatternError`(334-344)가 null 여부로 이유를 다시 가릅니다. `FindInvalidCycle`(346-354)은 `ObstaclePatternResolver.IsValid`(14-24)의 순회를 반복해 어느 사이클이 걸렸는지 되찾습니다. 무작위 모드의 '나눌 난이도가 남지 않았다' 문구 선택(308)도 스포너가 계획 결과를 보고 정합니다.

**문제.** 빈 사이클 삽입, 고정 모드 건너뛰기·펼치기, 마지막 장애물 사이클 결정은 D-009·D-012·D-013의 규칙인데, MonoBehaviour에 있어 PlayMode(`Random_InsertsEmptyCyclesBeforeEachPattern_*`, `Spawner_NoReplacement_*` 등)로만 확인됩니다. 순수 플래너는 결정을 내리고도 '왜'를 버리고, 스포너는 그 '왜'를 복원하려고 같은 검증을 두 번 돕니다. 스포너가 '계획', '일정', '장애물 객체 관리' 세 일을 한 파일에서 하므로, F1의 일정 정리와 함께 보면 이 파일의 절반 이상이 순수 코드로 갈 수 있습니다.

**제안(목표 형태).** 새 계층을 만들기보다 기존 순수 클래스가 결과를 끝까지 책임지게 합니다.

```csharp
public enum PatternProblem { MissingReference, InvalidCycle, NoObstacle }

public readonly struct PatternIssue
{
    public readonly int Index;            // 고정: 패턴 목록 위치, 무작위: 후보 목록 위치
    public readonly PatternProblem Problem;
    public readonly int InvalidCycle;     // Problem == InvalidCycle일 때 처음 걸린 사이클 (FindInvalidCycle 대체)
    public readonly int Replacement;      // 고정 모드 대체 인덱스, 없으면 NO_REPLACEMENT
}

// ObstaclePatternResolver: 판정과 함께 이유와 펼친 사이클을 돌려준다.
public static int? FindInvalidCycle(IReadOnlyList<int> cycles);          // IsValid는 이것으로 구현
public static List<int> ResolveCycles(IReadOnlyList<IReadOnlyList<int>> patterns, Func<int, int> pick,
                                      List<PatternIssue> issues);        // 현 Resolve + 270-278행

// StagePatternPlanner.Plan에 Cycles와 UnusablePool 이유를 더한다.
public static Plan Create(int patternCount, shares, pool, int emptyCyclesBetweenPatterns, Func<int, int> pick);
//   plan.Cycles: 빈 사이클 삽입까지 끝난 목록 (현 315-319행), plan.UnusablePool: List<PatternIssue>
```

그러면 `ObstacleSpawner.BeginAttempt`는 '모드에 따라 둘 중 하나를 부르고, 문제 목록을 패턴 이름으로 포맷해 로그를 남기고, `new ObstacleSchedule(cycles)`를 만든다'로 줄어듭니다. 스포너에 남는 것은 `ObstaclePattern` → 원시 목록 변환(순수 코드가 UnityEngine 타입을 모르게 하려는 현재 원칙 유지)과 로그 포맷뿐입니다.

**동작 보존 근거.** 시드 결정성을 위해 `attemptRandom.Next` 호출 순서를 그대로 지켜야 합니다. 옮기는 코드가 같은 순서(Resolve는 잘못된 자리마다 인덱스 순으로 한 번, Planner는 난이도별 고르기 뒤 섞기)로 부르므로 이 순서는 유지됩니다. 로그 문구·순서·컨텍스트 객체(`pattern != null ? pattern : this`)는 스포너의 포맷 코드가 그대로 만듭니다. `LogAssert.Expect`가 등록 순서로 맞추는 경우를 대비해(테스트 프레임워크 버전에 따라 다르므로 확인하지 않았습니다) 로그 순서(무작위: 후보 오류 → 허용 난이도 없음 → 비율 합 → 빠진 난이도 → '장애물 없이 진행', 고정: 자리별 오류 → '장애물 없이 진행')도 그대로 유지해야 합니다. PlayMode 로그 정규식(`ObstacleSpawnerTests` 77·100·117·124·138-139·152·362-364·379-381행, `StageControllerTests` 484-486행)이 이를 지킵니다.

**이득.** D-012의 빈 사이클 규칙과 고정 모드 펼치기가 EditMode로 고정되고, 검증이 한 번만 돕니다. `ObstacleSpawner`는 F1과 합쳐 384줄에서 약 300줄로 줄어듭니다(구간별 추정: 공개 판단 멤버 −18, 계획 메서드 두 개 −30, 재검사·`FindInvalidCycle` −9, 상태 필드·일정 관리 −20 안팎). 남는 코드는 장애물 객체를 시각에 맞춰 만들고 지우는 일과 로그 포맷입니다(D-014의 `SpawnObstacle`·`DespawnObstacle` 풀링 전환 지점은 그대로).

**위험과 재검증.** 직렬화 필드 변경이 없어 씬·프리팹 영향은 없습니다. EditMode에 새 경우별 테스트를 추가하고 `StagePatternPlannerTests`·`ObstaclePatternResolverTests`를 확장합니다. PlayMode `ObstacleSpawnerTests` 전체가 로그·배치의 회귀 그물입니다. 두 PC가 같은 빌드를 돌리므로 PC 사이 결정성은 구조적으로 유지됩니다. 별도 2PC 회차는 필요 없고, 다음 마일스톤 2PC 회차에서 무작위 시드 시나리오(`merge-split` 4021, `retry` 402)를 돌리면 충분합니다.

**확신도.** 중간(진단은 높음, 로그 순서 보존 작업량 때문에 비용 대비 이득은 중간).

### F4. 레일 기하(레일 상수·레일→X 변환·중앙 X·간격)가 두 벌로 설정되고 지켜 주는 테스트가 없습니다

**위치와 근거.** 레일 번호 상수는 `CoopLanes.LEFT_LANE/CENTER_LANE/RIGHT_LANE`(CoopLanes.cs:10-12)과 `ObstacleCycle`의 private `MIN_LANE/MAX_LANE/CENTER_LANE`(ObstacleCycle.cs:8-10) 두 곳에 있습니다. 레일→월드 X 변환은 장애물 사이클 해석기인 `ObstacleCycle.GetLaneX`(57-63)에 있고, 플레이어 위치(`CoopController.SetLaneX`, 385-390)도 이것을 빌려 쓰며, 역변환은 `CoopController.LaneFromX`(355-361)에 따로 있습니다. 무엇보다 `centerLaneX`·`laneSpacing`이 `CoopController`(28-30행)와 `ObstacleSpawner`(38-39행)에 각각 직렬화됩니다. 씬에서는 둘 다 0·4로 우연히 같고, `InGameSceneSetupTests`는 컴포넌트 연결(71-73, 122-124, 153행)은 확인하지만 두 값이 같은지는 확인하지 않습니다.

**문제.** 한쪽 Inspector에서 간격만 바꾸면 장애물이 ±4에, 플레이어가 ±3에 서는 식으로 조용히 어긋나고, 테스트·로그 어디에서도 드러나지 않습니다. S-101 리뷰가 같은 이유로 '전진 속도 3곳 분산'을 지적했고, S-203 완료 기준에서 `CoopController.forwardSpeed` 한 곳으로 모은 전례가 있습니다(SPEC S-203). 레일 기하는 같은 처리를 받지 못했습니다. 레일 X라는 월드 개념이 장애물 사이클 파서에 들어가 있는 것도 자리가 틀렸습니다.

**제안(목표 형태).** 두 단계로 나눕니다. 1단계(지금, 비용 거의 0): `InGameSceneSetupTests`에 스포너와 coop의 `centerLaneX`·`laneSpacing`이 같다는 검사를 추가하고, 레일 상수와 변환을 한 순수 정적 클래스로 모읍니다.

```csharp
// 순수 C#: 레일 번호(1~3)와 월드 X의 유일한 정의
public static class RailLayout
{
    public const int LEFT = 1, CENTER = 2, RIGHT = 3;
    public static float LaneX(int lane, float centerLaneX, float laneSpacing);   // 현 ObstacleCycle.GetLaneX
    public static int LaneFromX(float x, float centerLaneX, float laneSpacing);  // 현 CoopController.LaneFromX (끝 레일로 Clamp)
}
// CoopLanes.LEFT_LANE 등은 RailLayout 값을 가리키는 const로 남겨 호출부(InGameMessage, 테스트 약 20곳) 변경을 피한다.
// ObstacleCycle의 MIN/MAX/CENTER(8-10행)는 RailLayout을 쓰고 GetLaneX는 지운다.
```

2단계(F8과 함께): 스포너가 레일 X를 `stageClock`(CoopController)에서 받아 자기 `centerLaneX`·`laneSpacing` 필드를 지웁니다. 스포너가 시계 없이 동작하는 경로(F8)가 남아 있는 동안은 2단계가 분기를 하나 더 만들 뿐이라 권하지 않습니다.

**동작 보존 근거.** 1단계는 같은 식을 옮기고 상수 값을 바꾸지 않습니다. 2단계는 씬 값이 같으므로(0·4) 위치가 바뀌지 않습니다.

**이득.** 조용한 어긋남을 테스트로 막고, 레일 개념의 사본이 하나로 줄어듭니다.

**위험과 재검증.** 1단계: 직렬화 변경이 없고, EditMode·PlayMode 전체를 실행하며, 2PC는 필요 없습니다. 2단계: 스포너의 두 직렬화 필드를 지우면 `InGameScene.unity`의 스포너 블록에 쓰이지 않는 키 두 개가 남습니다(Unity가 다음 저장 때 버리며, `FormerlySerializedAs`는 필요 없습니다). `ObstacleSpawnerTests` 452-453행의 리플렉션 설정을 고쳐야 합니다. 온라인에서도 장애물 X가 같은 값이므로 2PC는 마일스톤 회차로 충분합니다.

**확신도.** 높음.

### F5. 상단 UI 갱신이 16곳에 흩어져 상태 변경과 화면 갱신이 따로 놉니다

**위치와 근거.** `StageController`는 UI를 세 메서드로 그립니다: `UpdateMessage`(411-418), `UpdateRecordTexts`(420-424), `UpdateProgressFill`(431-436). 이들을 부르는 곳이 16곳입니다. `UpdateMessage`는 86·114·216·246·306·408행, `UpdateRecordTexts`는 87·217·247·281·391행, `UpdateProgressFill`은 88·141·218·248·317행입니다. 상태를 바꾸는 쪽이 '이 변경이 어느 화면 요소에 영향을 주는가'를 매번 기억해 맞는 조합을 불러야 합니다. `AttachNetwork`(114)가 Awake 전에 불릴 수 있어 `UpdateMessage`가 `run == null`을 검사하는(413) 것도 이 구조에서 나온 보초입니다. HUD 직렬화 필드 4개(`messageText`, `player1RecordText`, `player2RecordText`, `progressFill`)와 포맷 코드가 스테이지 흐름 코드와 한 클래스에 섞여 있습니다.

**문제.** 화면이 상태의 함수가 아니라 상태 변경의 부수 효과입니다. 지금은 빠진 갱신이 없지만(전수 확인), 새 상태(S-704 해금 표시, 대기 표시 등)를 더할 때마다 갱신 지점을 늘려야 하고, 하나를 빠뜨리면 다음 이벤트까지 화면이 낡습니다. 시도 시작 경로가 두 벌인 F2와 곱해져 갱신 지점이 늘었습니다.

**제안(목표 형태).** 화면을 상태에서 한 번에 그리는 `RenderHud()` 하나로 바꾸고 `LateUpdate`에서 부릅니다. 바뀐 경우에만 쓰도록 마지막으로 그린 값을 기억합니다(`KillDeathSnapshot`은 이미 `IEquatable`이라 그대로 씁니다).

```csharp
private string shownMessage; private KillDeathSnapshot? shownRecord; private float shownProgress = -1f;

private void LateUpdate() => RenderHud();   // 16개 호출 지점과 세 Update* 메서드를 대체

private void RenderHud()
{
    string message = StageScreenRules.Message(role, run.State, connectionLost);
    if (messageText != null && message != shownMessage) { ...SetActive/text...; shownMessage = message; }
    KillDeathSnapshot snapshot = record.Snapshot();
    if (!shownRecord.Equals(snapshot)) { ...두 텍스트...; shownRecord = snapshot; }   // 프레임마다 문자열 할당 없음
    if (progressFill != null && progress.Value != shownProgress) { ...anchorMax...; shownProgress = progress.Value; }
}
```

테스트 변경을 피하고 싶으면 더 작은 대안으로, 세 메서드를 `RefreshHud()` 하나로 합치고 상태를 바꾸는 공개 진입점 끝에서만 부르게 해도 됩니다(호출 지점 16 → 약 8). HUD를 별도 `StageHud` 컴포넌트로 떼는 것은 직렬화 참조 4개를 씬에서 다시 연결해야 해서(필드가 다른 컴포넌트로 가면 `FormerlySerializedAs`로 살릴 수 없습니다) 이번에는 권하지 않습니다.

**동작 보존 근거.** LateUpdate는 렌더링 전에 돌기 때문에 같은 프레임에 같은 화면이 나옵니다. 게임 오버가 물리 콜백(`OnTriggerEnter`)에서 정해져도 그 프레임 LateUpdate에서 그려집니다.

**이득.** 갱신 지점 16곳과 메서드 세 개가 사라지고, 새 HUD 상태가 '그리는 함수에 한 줄'로 끝납니다.

**위험과 재검증.** 직렬화 변경은 없습니다. LateUpdate 안은 PlayMode 테스트의 동기 단언을 깨뜨립니다. `StageControllerTests`는 API 호출 직후 텍스트를 바로 확인합니다(250-251, 274-275, 295, 319, 330, 337, 383-389, 445, 570, 580행). 이 단언 앞에 `yield return null`을 넣어야 하므로 테스트 수정량이 중간입니다. 작은 대안은 테스트 수정이 거의 없습니다. EditMode·PlayMode 전체를 실행하고, 로컬 수동 플레이 한 판으로 문구·기록·진행 바를 눈으로 확인합니다. 게스트 문구 경로가 같은 함수를 지나므로 2PC는 마일스톤 회차로 충분합니다.

**확신도.** 중간.

### F6. 카메라 초기화는 S-402 이후 아무 일도 하지 않는데 StageController가 카메라에 의존합니다

**위치와 근거.** `StageController`는 카메라 참조(StageController.cs:19)를 들고, 두 시도 시작 경로에서 `cameraController.ResetToStart()`를 부릅니다(214, 244). `QuarterViewCameraController.LateUpdate`(44-61)는 두 모드 모두 위치를 절대값으로 씁니다. `FollowTarget`은 `target.position + offset`이고, 씬이 쓰는 `ConstantSpeed`(movementMode 1)는 `startPosition.z + forwardSource.TravelledDistance`입니다. `ResetToStart`(33-36)가 바꾼 위치는 같은 프레임 LateUpdate가 덮어쓰고, `ConstantSpeed`는 x·y를 쓰지 않으므로 x·y는 처음부터 시작값입니다. 시도 시작은 모두 LateUpdate 전(R 키는 `StageController.Update`, 온라인 시작은 NGO EarlyUpdate 메시지 처리, 자동 테스트 재시도는 Update 뒤 재개되는 코루틴)에 일어납니다. 설령 그 뒤에 불려도 다음 렌더링 전에 LateUpdate가 다시 쓰므로 화면에 보이는 효과가 없습니다. git 이력이 이유를 보여 줍니다. S-302(`86a84e4`) 때 카메라는 `transform.position += Vector3.forward * (ForwardSpeed * Time.deltaTime)`으로 적분했기 때문에 재시도 때 되돌려야 했습니다. S-402(`c8a9b09`)에서 절대 거리 추적으로 바뀌면서 이 호출이 할 일이 없어졌는데 지워지지 않았습니다. 같은 파일의 `FollowTarget` 모드와 `target`·`offset` 필드는 출시 씬에서 쓰이지 않습니다(씬 movementMode 1). 기본값이 쓰이지 않는 `FollowTarget`이라 테스트가 `GetNestedType("MovementMode")` 리플렉션으로 `ConstantSpeed`를 넣어야 하고(CoopControllerTests 39-40행), 'ConstantSpeed'라는 이름도 지금 동작(전진 거리 추적)과 맞지 않습니다. S-101 리뷰가 '카메라 target 잔존'을 보고만 하고 넘어간 기록이 있습니다.

**문제.** 하는 일 없는 의존이 시도 시작 순서에 섞여 있어 읽는 사람은 '카메라를 되돌려야 하는 이유'를 찾게 됩니다. 이 의존은 F2의 중복 경로 두 곳에 같이 복사돼 있습니다.

**제안.** `StageController.cameraController` 필드와 두 호출, `QuarterViewCameraController.ResetToStart`를 지웁니다. 선택 사항으로 `FollowTarget` 모드, `movementMode`·`target`·`offset` 필드를 지워 카메라가 늘 `forwardSource`를 따라가게 합니다.

**동작 보존 근거.** 위에서 보인 대로, 지워지는 호출의 결과는 같은 프레임 LateUpdate가 항상 덮어씁니다. 모드 삭제는 출시 씬이 쓰는 모드만 남깁니다.

**이득.** `StageController`의 의존 하나와 직렬화 필드 하나, 카메라의 죽은 모드가 사라집니다.

**위험과 재검증.** `InGameScene.unity`의 StageController 블록에 `cameraController` 키가, 모드 삭제 시 카메라 블록에 `movementMode`·`target`·`offset` 키가 쓰이지 않는 채 남습니다(무해하며, 다음 저장 때 정리됩니다). 프리팹 영향은 없습니다. 모드를 지우면 `CoopControllerTests` 39-40행을 고칩니다. PlayMode 전체를 실행하고 로컬 재시도를 수동으로 한 번 확인합니다. 온라인 `BeginOnlineAttempt`의 한 줄이 빠지지만 효과가 없음을 보였으므로, 별도 2PC 회차는 필요 없고 마일스톤 회차에 포함합니다.

**확신도.** 높음.

### F7. CoopController의 레일 읽기 모델이 역할마다 두 원천을 오갑니다 (온라인 리뷰어 영역과 겹침)

**위치와 근거.** `IsMerged`(95), `Player1Lane`(98), `Player2Lane`(101), `TryGetSplitLanes`(107-124)가 모두 `role == OnlineRole.Guest ? hostLanes.X : lanes.X`로 갈립니다. 그리고 `LaneSnapshot` 필드가 두 개(`publishedLanes`, `hostLanes`, 63-65행)인데, 주석대로 역할에 따라 뜻이 다릅니다(호스트: 마지막으로 알린 값, 게스트: 받은 값). `LaneSnapshot`(Online/OnlineStageRules.cs:137-183)은 이미 화면이 필요로 하는 모든 것(두 레일, 합체, 같은 레일, 분리 시 갈 레일)을 담고 있습니다.

**문제.** 코어의 소비자(`CoopPlayerVisuals`, 자동 테스트 로그, `AlignPlayers`)는 '지금 보여 줄 레일 상태' 하나만 원하는데, 그 하나가 역할 분기 네 개로 흩어져 있습니다. 읽기 모델을 추가할 때마다(예: 합체 확인 중 여부 표시) 분기가 하나 더 생깁니다.

**제안(목표 형태).** 보여 줄 상태를 `LaneSnapshot shownLanes` 하나로 두고, 로컬·호스트는 판정 직후 `LaneSnapshot.From(lanes)`로, 게스트는 받은 값으로 채웁니다. 네 접근자는 `shownLanes`만 읽고, 호스트 알림은 판정 전후 비교로 바꿔 `publishedLanes`를 지웁니다.

```csharp
private LaneSnapshot shownLanes;    // Awake·ResetToStart: AtStart(시작 레일), 게스트 ApplyHostLanes: 받은 값
public bool IsMerged => shownLanes.Merged;
public int Player1Lane => shownLanes.Player1Lane;   // 시작하지 못했으면 default(0), 지금과 같음
// Update (로컬·호스트)
LaneSnapshot before = shownLanes;
IReadOnlyList<TimedCoopStep> steps = timeline.Advance((float)now, moveCooldownSeconds, mergeConfirmSeconds);
shownLanes = LaneSnapshot.From(lanes);
if (role == OnlineRole.Host && !shownLanes.Equals(before)) LanesJudged?.Invoke(steps.Count > 0 ? steps[^1].Time : now, shownLanes);
```

`LaneSnapshot`이 코어 읽기 모델이 되므로 `Online/` 밖(예: `CoopLanes.cs` 옆)으로 옮기는 것이 자연스럽습니다. 순수 struct라 파일을 옮겨도 직렬화 영향이 없습니다.

**동작 보존 근거.** 시작 상태에서 `LaneSnapshot.From(lanes)`는 `AtStart`와 같고(다른 레일이라 SameLane 거짓, 분리 레일 0), `TryGetSplitLanes`의 '다른 레일이면 현재 레일과 false'도 snapshot 분기와 같습니다. 판정 전후 비교는 `publishedLanes`와 같은 변화를 잡습니다(리셋 뒤 시작 상태는 알리지 않는다는 206행 주석도 유지). 차이는 로컬에서 Update 사이에 `lanes`를 직접 바꾸고 같은 프레임에 접근자를 읽는 경우뿐입니다. 그렇게 하는 곳은 리플렉션 테스트뿐이며, 확인한 테스트들은 다음 프레임 끝에서 읽거나 `lanes`를 직접 읽습니다.

**이득.** 역할 분기 네 개와 스냅샷 필드 하나가 사라지고, 화면·로그가 호스트·게스트·로컬 모두 같은 모델을 읽습니다.

**위험과 재검증.** 직렬화 변경은 없습니다. PlayMode `CoopControllerTests`(게스트·호스트 테스트 포함)·`CoopPlayerVisualsTests` 전체를 실행합니다. 게스트 표시와 호스트 알림 경로가 바뀌므로 2PC가 필요합니다(`merge-split`, `cross`). 온라인 리뷰어의 역할 분기 정리안과 한 번에 하는 편이 재검증 비용을 아낍니다.

**확신도.** 중간.

### F8. ObstacleSpawner의 두 시계 모드: 출시 씬이 쓰지 않는 모드를 PlayMode 클리어 테스트가 검증합니다

**위치와 근거.** 스포너는 시계가 연결됐을 때(출시 씬, `InGameSceneSetupTests` 153행이 연결을 확인)와 연결되지 않았을 때 생성 시각·위치를 다르게 정합니다. `TryGetAttemptClock`(227-239)은 시계가 없으면 프레임 시각과 `standaloneStartTime`(61, 195)을 씁니다. `GetCycleSpawnZ`(245-250)는 시계가 없으면 '생성하는 순간 기준 오브젝트 Z + 생성 거리', 있으면 '출발 Z + 사이클 시각까지 거리 + 생성 거리'를 씁니다. `Start`(108-112)는 `stageClock.Role == OnlineRole.Local && stageClock.AttemptStartTime == null`이라는 간접 신호로 CoopController의 Awake 실패를 추론해 시계를 버립니다. 그런데 `StageControllerTests.CreateSpawner`(725-748)는 `stageClock`을 연결하지 않습니다. 그래서 D-017 클리어 PlayMode 테스트(`RandomMode_ClearsJustAfterLastObstacle_*`, `FixedMode_*`, `Clearing_*`, `RandomMode_ProgressUsesEstimateBeforeLastObstacle`)는 출시 씬이 쓰지 않는 프레임 시각 경로로 장애물을 만듭니다.

**문제.** 같은 일을 하는 두 경로가 있고, 통합 테스트는 출시되지 않는 쪽을 확인합니다. 설정 오류 추론은 CoopController의 내부 실패를 역할·출발 시각 조합으로 읽어 내는 경계 누수입니다.

**제안.** 동작을 바꾸지 않는 것부터 합니다. (1) `StageControllerTests.CreateSpawner`에 `stageClock = coop`을 연결해 출시 구성으로 테스트합니다(테스트만 변경). (2) 추론을 명시 속성으로 바꿉니다: `CoopController.IsReady => lanes != null`을 두고 108행을 `stageClock.Role == OnlineRole.Local && !stageClock.IsReady`로 씁니다. 역할 조건을 빼면 온라인에서 CoopController가 실패했을 때 지금은 생성하지 않던 스포너가 프레임 시각으로 생성하기 시작하므로, 역할 조건은 남겨야 합니다. (3) 시계 없는 모드와 '시계 실패 시 프레임 시각' 대체 경로를 지우는 것은 설정 오류 때의 동작(S-402 리뷰에서 넣은 대체 동작, `StageClockFailedToStart_FallsBackToFrameClock` 테스트)을 바꾸므로 사용자 결정이 필요합니다. 지우면 `TryGetAttemptClock`·`GetCycleSpawnZ`의 분기와 `standaloneStartTime`이 사라지고 F4 2단계가 열립니다.

**동작 보존 근거.** (1)은 테스트 구성만 바꿉니다. (2)는 Awake가 성공했으면 로컬 출발 시각이 반드시 정해지므로(165행) 현재 조건과 같은 참거짓을 냅니다(Awake 전이면 둘 다 '준비 안 됨'). (3)은 보존이 아니므로 결정 사항으로 분리했습니다.

**이득.** (1)만으로도 D-017 통합 테스트가 출시 경로를 지키게 됩니다. (3)까지 가면 스포너의 모드 하나가 통째로 사라집니다.

**위험과 재검증.** (1): `ObstacleSpawnerTests`의 시계 없는 테스트는 그대로 두고 `StageControllerTests`만 바꿉니다. 분석상 기대값은 같지만(예: `RandomMode_ProgressUsesEstimateBeforeLastObstacle`의 예상 클리어 2 + 5 + 1) 실제 통과는 실행해 확인해야 합니다. (2): PlayMode `StageClockFailedToStart_*`. (3): `ObstacleSpawnerTests`의 시계 없는 테스트 대부분(기준 오브젝트를 손으로 옮기는 `DespawnsPassedObstaclesOnly` 등)을 CoopController 시계로 다시 써야 하고, 설정 오류 동작이 바뀌므로 DECISION 기록 대상입니다. 어느 단계도 직렬화 필드를 지우지 않으면 씬 영향은 없습니다.

**확신도.** 중간((1)·(2)는 높음, (3)은 결정 필요).

## 4. 종합 방향 (선택, 장기)

F1~F3을 차례로 하면 코어는 자연스럽게 다음 모양에 가까워집니다. 순수 C# `StageSession`이 `StageRun`·`KillDeathRecord`·`StageProgress`·`CoopInputTimeline`/`CoopLanes`·`ObstacleSchedule`·`ClearPoint`를 소유하고, `StartAttempt(startTime, plan)`·`Tick(now, travelled, remainingObstacles)`·`ReportHit(time, player)`로 움직이며, 결과(판정 단계, 생성할 사이클, 상태 변화)를 이벤트로 냅니다. MonoBehaviour에는 키 입력 수집(`CoopController`), 장애물 객체 생성·삭제(`ObstacleSpawner`), 씬 연결·HUD·네트워크 이벤트 중계(`StageController`)만 남습니다. 지금은 스테이지 루프의 상당 부분이 PlayMode로만 검증되는데, 이렇게 되면 시도 한 판 전체를 EditMode에서 시간을 넣어 돌려 볼 수 있습니다. 덤으로, 세 MonoBehaviour의 Update 순서가 정해져 있지 않아 `StageController`가 같은 프레임 위치를 볼지 이전 프레임 위치를 볼지 정해지지 않는 문제(현재는 클리어 테스트가 `ForwardSpeed × maximumDeltaTime` 허용 오차로 감쌉니다)도 '세션이 한 번에 틱한다'로 사라집니다. 다만 이 마지막 부분은 판정 시점이 최대 한 프레임 바뀔 수 있어 동작 보존이 아닙니다. 그래서 한다면 사용자 결정과 2PC 전체 회귀(`merge-split`·`cross`·`clear`·`retry`·`record`·`return-room`)가 필요합니다. 이번 리뷰의 권고는 F1~F3까지이고, 그 너머는 방향 제시입니다.

## 5. 검토했지만 발견으로 올리지 않은 후보

- 호스트 전용 이벤트 가드(`StageController` 145·358·392·398행, `CoopController` 309행)는 `InGameNetwork`가 호스트일 때만 구독하므로(InGameNetwork.cs:131-136) 구독 조건과 중복입니다. 하지만 `Local_DoesNotReportRecord_IgnoresHostRecord` 테스트가 '로컬은 이벤트를 내지 않는다'를 계약으로 고정하고 있고, 온라인 리뷰어 영역이라 올리지 않았습니다.
- `connectionLost`·`returnToRoomRequested` 가드 체인(120, 162, 181-182, 196, 227, 256, 278, 381행)은 세션 단계 enum으로 모을 수 있지만, 온라인(D-024·D-027) 흐름이라 온라인 리뷰어에게 넘깁니다. 참고로 164행 `Decide`에 넘기는 `connectionLost`는 120행 조기 반환 때문에 늘 거짓이지만, `RequestReturnToRoom`(182)에서는 의미가 있어 중복은 아닙니다.
- `ObstacleSpawner.PatternOrder`·`DifficultyShare`가 MonoBehaviour 안에 중첩됐는데, `PatternOrder`는 네트워크 메시지·자동 테스트 파서가 씁니다. 최상위 enum으로 빼도 직렬화(정수 저장)는 안전하지만 온라인 코덱을 건드려 비용 대비 이득이 낮습니다.
- 플레이어 번호 표현이 섞여 있습니다(`CoopInput.Player`·`KillDeathRecord`·`Array.IndexOf(playerHitboxes)`의 0/1, `CoopLanes`·`CoopStepResult`·`LaneSnapshot`·`KillDeathSnapshot`의 이름 붙은 필드, `CoopController.PLAYER1/PLAYER2` 상수). 2인 고정이라 타입을 세워도 이득이 작습니다.
- `KillDeathRecord.AssassinationWindowSeconds`를 생성자로 받고도 사망마다 다시 넣습니다(StageController.cs:388). Inspector 실시간 조정용이고 주석으로 의도가 적혀 있어 사소합니다.
- `StageController.Awake`의 `run`·`record` 생성이 `coopController` null 검사보다 앞서고 `UpdateMessage`가 `run == null`을 검사하는 것은, `AttachNetwork`가 Awake 전에 불릴 수 있다는 의도된 설계의 결과입니다(F5의 RenderHud로 가면 자연히 정리됩니다).
- `ObstacleDespawn`의 별도 파일, `CoopLanes.Step`과 `CoopInputTimeline.Receive`의 플레이어 번호 이중 검증은 각각 이유가 주석·테스트로 적혀 있어 올리지 않았습니다.

## 6. 의심 버그

확정 버그는 찾지 못했습니다. 버그처럼 보였지만 아닌 것으로 확인한 지점을 남깁니다. `GetEstimatedClearDistance`의 null 역참조(367행)는 호출 조건상 일어나지 않습니다(F1에서 구조로 없앱니다). 로컬 `Retry`가 설정 오류 coop를 다시 켜는 것(213행)은 Update 282행이 막아 무해합니다(F2에서 없앱니다). 온라인 첫 시도의 초기화 생략(231행)은 그 시점의 상태가 이미 초기값이라 항등입니다. Update 순서 미정에 따른 한 프레임 지연은 테스트 허용 오차와 D-017 규칙 안에 있습니다.
