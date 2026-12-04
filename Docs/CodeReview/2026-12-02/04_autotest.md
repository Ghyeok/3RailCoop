# 04 자동 테스트 모드(S-801)와 게임 코드 접점 — 상세 리뷰

범위: `Assets/Scripts/AutoTest/*.cs` 6개, `Assets/Editor/AutoTestBuildCopy.cs`, 루트 `AutoTest/*.json` 7개, 그리고 자동 테스트가 쓰거나 자동 테스트 때문에 생긴 게임 코드 멤버입니다. 기준은 main `aced6ee`입니다. 읽기 전용 검토이며 레포 파일은 바꾸지 않았습니다.

## 1. 지금의 구조

- **소유 관계.** `AutoTestArgs`(실행 인자 해석과 개발 빌드 게이트), `AutoTestScenario`(JSON 검증, 역할·시도별 입력 분리), `AutoTestPeerFinder`(친구 이름 매칭), `AutoTestStepTimer`(단계 마감 계산), `AutoTestLog.cs`(줄 봉투 `[AUTOTEST] 종류 내용` + `AutoTestLogComparer`)는 순수 C#이고 EditMode 테스트가 있습니다. 나머지 전부는 `AutoTestRunner`(619줄 MonoBehaviour)에 있습니다: 부트스트랩, 단계 진행, Steam·로비 조작, 인게임 입력 재생, STATE 기록, 실패 처리. `AutoTestBuildCopy`는 개발 빌드에만 JSON을 exe 옆으로 복사합니다.
- **실행 흐름.** `Bootstrap`(AfterSceneLoad, `AutoTestRunner.cs:62-75`)이 `Debug.isDebugBuild`로 인자를 해석해, 켜지면 DontDestroyOnLoad 오브젝트를 만듭니다. `Start`(109-122)가 START 줄을 남기고 시나리오를 읽은 뒤 `RunHost`/`RunGuest`로 갑니다.
  - 호스트: steam → peer → create → (SendInvite) guest → STATE lobby → 판마다 [room] → ready → (패턴 지정, StartGame) start(NGO 로드 완료) → `RunInGame`(시도마다 attempt n → play n, 1초 뒤 Retry) → 판이 남았으면 1초 뒤 `RequestReturnToRoom` → DONE PASS → 3초 뒤 Quit.
  - 게스트: steam → peer → find-lobby → (JoinLobby) join → STATE lobby → 판마다 [room] → ready → start(활성 씬 이름) → `RunInGame` → DONE PASS.
- **병행 경로.** `sceneLoaded(InGameScene)`(87-107)이 STATE ingame 줄을 남기고 `InGameNetwork` 이벤트 5개를 구독해 STATE attempt/lanes/stage/record 줄을 남깁니다. `Disconnected` → `inGameFailure`, `OnLobbyFailed` → `lobbyFailure`, `logMessageReceived(Exception)` → `pendingException`(Update에서 FAIL)로 래치합니다.
- **판정.** 모든 대기 단계는 `Wait(step, timeout, predicate)`(467-493)가 매 프레임 폴링합니다. "이벤트는 래치하고 단계는 폴링한다"는 기본 형태는 테스트 드라이버에 맞고 유지할 가치가 있습니다. 문제는 그 위에 쌓인 진행 구조, 실패 판정 순서, 로그 계약의 위치, 몇몇 접점입니다(아래 F1~F7).
- **질문별 짧은 답.**
  - god class인가? 그렇습니다. 5개 관심사와 인스턴스 필드 17개가 한 파일에 있고, PR마다 커졌습니다(369 → 502 → 511 → 619줄).
  - 폴링과 이벤트 사용이 일관되는가? 기본 형태는 일관됩니다. 다만 "인게임에 들어갔나/로비로 돌아왔나"를 네 가지 방식으로 묻습니다(F5).
  - 테스트 전용 접점이 프로덕션에 새는가? 대부분은 기존 진입점을 그대로 씁니다(좋습니다). 새는 곳은 `InGameNetwork`의 정적 우편함(F4), 소비자가 하나뿐인 관측 이벤트 4개(유지 가능), `HOST_STEAM_ID_KEY` 공개(F6), `KillDeathSnapshot.ToString`(F3)입니다.
  - 개발 빌드 게이트가 한 곳에 있고 일관되는가? 그렇습니다. 경계는 관례로만 지켜집니다(F7).
  - 시나리오 모델은 비례하는가? 비례합니다. clear 경로가 JSON 세 파일에 복사돼 있지만 include 기능은 과합니다(5장).

## 2. 측정

### 2.1 줄 수 (`wc -l`)

| 파일 | 줄 |
|------|----|
| `Assets/Scripts/AutoTest/AutoTestRunner.cs` | 619 (Assets/Scripts에서 `SteamLobby.cs` 875 다음으로 큼) |
| `Assets/Scripts/AutoTest/AutoTestScenario.cs` | 260 |
| `Assets/Scripts/AutoTest/AutoTestArgs.cs` | 149 |
| `Assets/Scripts/AutoTest/AutoTestLog.cs` | 107 (`AutoTestLog` + `AutoTestComparison` + `AutoTestLogComparer`) |
| `Assets/Scripts/AutoTest/AutoTestPeerFinder.cs` | 51 |
| `Assets/Scripts/AutoTest/AutoTestStepTimer.cs` | 29 |
| AutoTest 합계 | 1,215 (Assets/Scripts 6,926줄의 약 17.5%) |
| `Assets/Editor/AutoTestBuildCopy.cs` | 31 |
| `AutoTest/*.json` 7개 | 112 |

### 2.2 PR별 증가 (`git show <commit>:…AutoTestRunner.cs`)

| 커밋 | PR | Runner 줄 | Scenario 줄 | `if (finished) yield break;` 수 |
|------|----|-----------|-------------|-------------------------------|
| 07f47d2 | S-801 #38 | 369 | 160 | 12 |
| c8a9b09 | S-402 #40 | 502 | 217 | 15 |
| a1a0d65 | S-601 #42 | 511 | 246 | 15 |
| d666421 | S-702 #44 | 619 | 260 | 21 |

- Runner 인스턴스 필드는 17개입니다(42-58).
- `Finish(` 호출은 11곳, STATE 줄을 만드는 보간은 8곳(100, 271, 348, 431, 437, 443, 448, 580)입니다.
- 가드 위치: 149 153 157 165 169 181 190 196 219 222 228 236 240 243 246 269 310 346 380 395 400.

### 2.3 게임 코드 접점 목록

| 멤버 | 위치 | 자동 테스트 밖 사용처 | 평가 |
|------|------|----------------------|------|
| `SteamLobby.CreateLobby`·`StartGame`·`IsInLobby`·`OnLobbyFailed` | SteamLobby.cs | UI | 기존 진입점이라 양호 |
| `SteamLobby.JoinLobby` (S-801에서 public) | SteamLobby.cs:542-545 | 초대 수락 539 | 같은 참가 경로라 양호 |
| `SteamLobby.SendInvite` | SteamLobby.cs:807-810 | 초대 팝업 332 | 양호 |
| `SteamLobby.CurrentLobbyId` | SteamLobby.cs:56-59 | 없음(Runner 575·580) | STATE lobby id에 필요해 유지 |
| `SteamLobby.HOST_STEAM_ID_KEY` (public const) | SteamLobby.cs:79-80 | 내부 419·478 | 규약 누수 → F6 |
| `SteamBootstrap.IsSteamInitialized` | SteamBootstrap.cs:16 | 다수 | 양호 |
| `LobbyPlayer.isReady`·`ToggleReady` | LobbyPlayer.cs:14, 51 | UI 148 | 양호 |
| `UI_LobbyCanvas.IsWaitingRoomOpen` | UI_LobbyCanvas.cs:26-27 | InGameSceneFlow 106, PlayMode LobbyCanvasTests 63 | 양호. 주석 "(S-702 자동 테스트)"는 단일 용도처럼 읽힘(nit) |
| `InGameSceneFlow.IN_GAME_SCENE` | InGameSceneFlow.cs:15 | 다수 | 양호 |
| `InGameNetwork.SetPatternOverrideForNextInGame` + 정적 `next*` | InGameNetwork.cs:43-45, 121-125, 164-172 | 없음 | 테스트 전용 전역 상태 → F4 |
| `InGameNetwork.AttemptStarted`·`LanesSynced`·`StageSynced`·`RecordSynced` | InGameNetwork.cs:79-89, 호출 231·240·246·252·320·325·330·334 | 없음(소비자는 Runner 하나) | 관측 훅으로 유지 가능. 통합안은 5장 |
| `InGameNetwork.Disconnected`·`Role`·`Attempt` | InGameNetwork.cs:47, 50, 92 | InGameSceneFlow | 양호 |
| `CoopController.Player1Lane`·`Player2Lane` | CoopController.cs:97-101 | 내부 AlignPlayers 381-382 | 양호 |
| `CoopController.ClockNow`·`AttemptStartTime`·`IsMerged`·`SubmitOwnInput` | CoopController.cs:86, 89, 95, 236 | 키보드 경로 328, StageController, ObstacleSpawner 236, PlayMode | 기존 입력 경로를 재사용하는 좋은 접점 |
| `StageController.State`·`Retry`·`RequestReturnToRoom` | StageController.cs:55, 194, 179 | 키 입력 164-172 | R·Esc와 같은 경로라 양호 |
| `OnlineStageRules.SeedFor(seedOverride)` | OnlineStageRules.cs:86 | InGameNetwork 224 | 작아서 유지 |
| `ObstacleSpawner.Restart(seed, order?)` | ObstacleSpawner.cs:159 | 온라인 동기화(게스트가 호스트 순서를 따름) | 주석은 '자동 테스트 지정'이지만 실제로는 동기화에도 필요해 양호 |
| `KillDeathSnapshot.ToString()` | KillDeathRecord.cs:140 | 없음(Runner 448만, S-601에서 추가) | 계약 형식이 게임 타입에 걸림 → F3 |

- 게임 코드에서 AutoTest 타입을 참조하는 곳은 0건입니다(`grep AutoTestRole|AutoTestScenario|AutoTestRunner|AutoTestLog Assets/Scripts`).
- `AutoTestRunner`는 씬·프리팹에 직렬화돼 있지 않습니다(GUID `6d27c1b5…` grep 0건). `AddComponent`로만 만들어지므로 옮기거나 나눠도 직렬화 위험이 없습니다.

### 2.4 개발 빌드 게이트

| 구분 | 위치 | 조건 |
|------|------|------|
| 런타임 | `AutoTestRunner.cs:65` | `AutoTestArgs.Parse(…, Debug.isDebugBuild)` |
| 빌드 | `AutoTestBuildCopy.cs:19` | `BuildOptions.Development` |

- 두 조건은 같은 빌드 옵션에서 나옵니다.
- `#if DEVELOPMENT_BUILD`는 레포 전체에 없습니다.
- AutoTest 코드는 출시 빌드에도 컴파일돼 들어갑니다(ThreeRailCoop.asmdef에 defineConstraints가 없습니다).

### 2.5 사용한 명령

- `wc -l Assets/Scripts/AutoTest/*.cs Assets/Editor/AutoTestBuildCopy.cs AutoTest/*.json`
- `find Assets/Scripts -name "*.cs" | xargs wc -l | sort -n`
- `for c in 07f47d2 c8a9b09 a1a0d65 d666421; do git show $c:Assets/Scripts/AutoTest/AutoTestRunner.cs | wc -l; … | grep -c 'if (finished) yield break;'; done`
- `grep -rnwE "AttemptStarted|LanesSynced|StageSynced|RecordSynced|Disconnected|SetPatternOverrideForNextInGame|…|ToggleReady" Assets/Scripts --include=*.cs | grep -v AutoTest/`
- 같은 식으로 `Assets/Tests`에도 grep했습니다(테스트 사용처 확인).
- `grep -rn "DEVELOPMENT_BUILD\|isDebugBuild\|UNITY_EDITOR" Assets/Scripts Assets/Editor`
- `grep -rn "SpawnedObjectsList\|GetLocalPlayerObject\|FindFirstObjectByType\|GetFriendCount" Assets/Scripts`
- `grep -rl <AutoTestRunner GUID> Assets --include=*.unity --include=*.prefab --include=*.asset`
- `awk`로 `LobbyScene.unity`의 `lobbyViewObjects` 네 항목 이름을 확인했습니다: Main Camera, Directional Light, Global Volume, LobbyCanvas.
- `git log -S"public override string ToString() => \$\"p1=" -- Assets/Scripts/KillDeathRecord.cs` → a1a0d65(S-601)
- `git show 07f47d2:… | grep -n "Start가\|ingame scene"`로 F5의 화석 주석 출처를 확인했습니다.

## 3. 발견 (우선순위 순)

### F1. 단계 진행이 역할별 코루틴 세 개와 `finished` 가드 21개에 흩어져 있습니다. 하나의 단계 목록으로 펼칩니다 (우선순위 높음, 확신도 높음)

**위치.**
- `AutoTestRunner.cs`의 `RunHost` 146-214, `RunGuest` 216-250, `RunInGame` 355-405, 그리고 `PrepareSteamAndPeer` 306-316, `Ready` 335-349, `WaitForRoom` 257-272.
- `if (finished) yield break;` 21곳(2.2의 위치 목록).

**근거.** `RunHost`와 `RunGuest`는 같은 뼈대를 따로 씁니다: `PrepareSteamAndPeer` → 로비 진입 두 단계 → `LogLobbyState` → `for round { round>1이면 WaitForRoom → Ready → 시작 → RunInGame }` → `Finish(true)`. 두 역할이 실제로 다른 곳은 세 군데뿐입니다. 로비 진입 두 단계, 시작 단계, 그리고 호스트만 하는 판 사이 복귀(193-210)입니다. 그런데도 뼈대 전체가 두 번 쓰여 있습니다.

판 루프(160, 231)와 시도 루프(374)는 세 메서드에 나뉘어 있고, 모든 `yield return` 뒤에 가드가 붙습니다. 가드 수는 12 → 15 → 15 → 21로 PR마다 늘었습니다. 가드는 장식이 아닙니다. 하나라도 빠지면 DONE 뒤에 게임 조작이 계속 실행됩니다. 예를 들어 169의 가드가 없으면 ready 시간 초과로 FAIL을 낸 뒤에도 172·178이 패턴을 지정하고 `StartGame`을 부릅니다. 단계마다 손으로 지켜야 하는 정확성 조건이라는 뜻입니다.

필드 공유도 문제입니다. 단계 코루틴과 씬 로드 콜백이 시점 약속만으로 필드를 나눠 씁니다. `stage`는 `RunInGame` 361에서 대입되고 `RunHost` 205에서 쓰입니다. `inGameNetwork`는 `OnSceneLoaded` 104에서 대입되고 `RunInGame` 362·368·379에서 쓰입니다.

**문제.** `Docs/TwoPC_AutoTest.md` 5장 표에 적힌 단계 순서가 코드 어디에도 한 번에 보이지 않습니다. 판·시도·역할 축이 늘 때마다(S-601의 시도별 입력, S-702의 rounds) 세 메서드를 함께 고치고 가드를 더해야 합니다. 스킬 기준으로는 "가지를 지우는 대신 퍼뜨리는" 성장입니다.

**제안.** 코루틴과 `Wait(step, timeout, predicate)` 조합은 이미 이 일에 맞는 작은 DSL이므로 유지합니다. 바꿀 것은 단계 순서를 표현하는 방식뿐입니다. 순서를 한 목록으로 펼치고, 각 단계 메서드에 규칙을 둡니다: 단계는 "동작 다음 Wait 하나" 또는 "Wait 하나"만 갖습니다. 지금 Wait 뒤에 붙어 있는 동작(`SendInvite`, `LogLobbyState`, `Retry`, `RequestReturnToRoom`)은 다음 단계로 뗍니다. 그러면 가드는 실행 루프 한 곳에만 남습니다.

```csharp
private IEnumerator Start()
{
    // START 줄, 시나리오 읽기, STEP scenario 줄은 지금과 같다.
    foreach (Func<IEnumerator> step in Plan())
    {
        yield return step();
        if (finished) yield break;          // 남는 유일한 가드
    }
    Finish(true, null);
}

/// 역할·판·시도로 펼친 단계 목록. STEP 순서는 Docs/TwoPC_AutoTest.md 5장 표와 같다.
private IEnumerable<Func<IEnumerator>> Plan()
{
    bool host = args.Role == AutoTestRole.Host;
    yield return WaitSteam;                       // STEP steam, 끝나면 OnLobbyFailed 구독(지금 312)
    yield return WaitPeer;                        // STEP peer
    if (host) { yield return CreateLobby; yield return InviteAndWaitGuest; }    // STEP create, STEP guest
    else      { yield return FindPeerLobby; yield return JoinPeerLobby; }       // STEP find-lobby, STEP join
    yield return Act(LogLobbyState);              // STATE lobby (Wait 없음)
    for (int round = 1; round <= scenario.Rounds; round++)
    {
        int ended = round - 1;
        if (round > 1) yield return () => WaitForRoom(ended);
        yield return Ready;                       // ToggleReady → STEP ready → STATE ready
        if (host) yield return HostStartGame; else yield return GuestWaitInGame;   // STEP start
        yield return CheckInGame;                 // ingame no-controller / offline
        for (int attempt = 1; attempt <= scenario.Attempts; attempt++)
        {
            int n = attempt;
            yield return () => WaitAttemptStart(n);   // STEP attempt n, 출발 시각을 필드에 둔다
            yield return () => Play(n);               // STEP play n
            if (host && n < scenario.Attempts) { yield return RetryDelay; yield return Act(stage.Retry); }
        }
        if (host && round < scenario.Rounds) { yield return RetryDelay; yield return Act(RequestReturnToRoomOrFail); }
    }
}
```

- `Act(Action)`은 동작만 하고 바로 끝나는 IEnumerator입니다.
- `RetryDelay`는 F2를 적용하면 게이트를 거치는 `Delay(RETRY_DELAY_SECONDS)`가 됩니다. F2 전이라면 `() => new WaitForSecondsRealtime(…)`로 둡니다. `CustomYieldInstruction`이 IEnumerator를 구현하므로 그대로 쓸 수 있습니다.
- `HostStartGame`의 플래그 두 개(`sceneLoadCompleted`, `sceneLoadTimedOutClients`)는 `bool? loadTimedOutClients` 하나로 합칩니다(null = 아직 안 끝남).
- 지워지는 것: `RunHost`·`RunGuest`·`RunInGame` 뼈대(약 155줄), 가드 20개, 필드 1개.
- 변형: `Plan()`이 클로저 대신 데이터 `(Kind, Round, Attempt)` 목록을 돌려주게 하면 단계 순서를 EditMode로 고정할 수 있습니다. 대가는 디스패처 switch 하나입니다. 단계 순서 회귀가 2PC 비용으로 반복될 때만 택합니다.

**동작 보존 근거.**
- 단계는 지금의 Wait 하나와 1:1로 대응합니다. 단계 안의 "동작 → STEP 줄" 순서도 그대로입니다: CreateLobby → STEP create, SendInvite → STEP guest, JoinLobby → STEP join, ToggleReady → STEP ready, StartGame → STEP start.
- 실행은 지금과 같은 중첩 IEnumerator 코루틴입니다(지금 Start → RunHost → RunInGame → Wait, 제안 Start → 단계 → Wait). 중첩 코루틴이 끝나면 부모가 같은 프레임에 이어지므로 단계 사이 프레임 경계는 같습니다.
- STATE 줄은 이벤트 처리기와 `LogLobbyState`·`Ready`·`WaitForRoom`이 지금처럼 남기므로 순서와 내용이 같습니다.
- "DONE 뒤 게임 조작 없음"은 루프 가드와 "Wait 뒤 동작은 다음 단계" 규칙이 보장합니다.

**이득.**
- 가드가 21개에서 1개로 줄어듭니다. 판·시도 뼈대는 한 벌만 남습니다.
- STEP 순서를 문서 표와 한 화면에서 대조할 수 있습니다.
- 약 40~50줄이 줄어듭니다(추정).
- 새 축(예: 판마다 다른 시나리오)은 `Plan` 한 곳만 고칩니다.

**위험과 재검증 범위.**
- 단계 경계를 재배치하므로 2PC 회귀가 필요합니다: `return-room` 1회(호스트 재시도·복귀·2판, S-702 결과의 STATE 82줄 일치가 기준)와 `connect` 1회(최소 경로). 양쪽 DONE PASS와 STATE 줄 수가 같은지 확인합니다.
- EditMode·PlayMode는 영향이 없습니다(전체 스위트 회귀만).
- F2를 먼저 적용하면 지연 단계가 게이트를 그대로 쓰므로 단계 안 가드가 0이 됩니다.

**확신도.** 높음.

### F2. 실패 판정 순서가 호출 위치마다 다릅니다. `AutoTestStepTimer`를 실패 게이트로 바꾸고 S-802를 그 순서로 해결합니다 (우선순위 높음, 확신도 높음)

**위치.**
- `AutoTestRunner.cs`: `Wait` 467-493(471의 `while (!finished && !done())`가 473-489의 실패 확인보다 먼저입니다), 재시도·복귀 지연 399·195(`WaitForSecondsRealtime`, 실패를 보지 않음), 호스트 전용 특례 198-203, `LogReturnAfterDisconnect` 291-304(마감을 따로 계산), 예외 처리 124-129.
- `AutoTestStepTimer.cs`와 `AutoTestStepTimerTests.cs` 전체.
- 관련 미결 항목: S-802(`Docs/SPEC.md` 533-540).

**근거.** 실패 원천은 세 가지입니다: 로비 실패(`lobbyFailure`, 583-586), 인게임 끊김(`inGameFailure`, 451-454), 처리하지 못한 예외(`pendingException`, 140-144). 이것들을 판정하는 위치와 순서가 곳마다 다릅니다.

- `Wait`는 매 프레임 `done()`을 먼저 봅니다. 참이면 실패를 보지 않고 성공으로 끝납니다.
- 지연 두 곳은 실패를 전혀 보지 않습니다.
- 그래서 S-702는 "복귀 전 1초 지연 중 끊김 → `RequestReturnToRoom` 거절 → `return-room refused`로 잘못 끝남"을 막으려고 198-203에 특례 if를 넣었습니다.
- 재시도 지연(399)은 같은 경쟁을 다르게 처리합니다. 다음 `Wait("attempt n+1")`에 맡기므로, 그 STEP 줄을 먼저 찍은 뒤에야 끊김 경로로 갑니다.
- 같은 구조 때문에 S-802가 남았습니다. 클리어 확정(Clearing) 중 끊기면 `StageController.OnPeerDisconnected`가 즉시 Cleared로 만듭니다. 그래서 play 단계의 `done()`이 먼저 참이 되고, 마지막 시도라면 DONE PASS로 끝납니다.
- `InGameNetwork.HandleDisconnect`(352-360)는 `stageController.OnPeerDisconnected()`와 `Disconnected?.Invoke()`를 같은 호출 안에서 차례로 부릅니다. 따라서 다음 폴링 때는 `done()`과 `inGameFailure`가 둘 다 참입니다. 판정 순서만 바꾸면 S-802가 풀립니다.

추출된 순수 클래스도 엉뚱한 부분을 맡고 있습니다. S-801 규칙(순수 C# + EditMode 테스트)에 맞추려고 뽑아낸 `AutoTestStepTimer`는 `deadline = now + timeout; now >= deadline`만 하는 얇은 래퍼입니다. `Step` 속성은 Runner가 읽지 않고 테스트만 읽습니다(StepTimer.cs:12, 테스트 6개). 정작 사고가 난 규칙인 "중단·완료·시간 초과의 우선순위"는 MonoBehaviour 안에 테스트 없이 남아 있습니다. `LogReturnAfterDisconnect`는 그 타이머조차 쓰지 않고 마감을 직접 계산합니다(293-295).

**문제.** 새 단계나 지연을 넣을 때마다 "여기서 끊김을 먼저 봐야 하나?"를 사람이 판단해 if를 넣어야 합니다. 198-203이 첫 사례이고, S-802를 같은 식으로 고치면 두 번째가 됩니다. 스킬 기준의 "관련 없는 흐름에 덧붙는 임시 분기"이고, 얇은 추상화가 실제 규칙을 비켜 간 경우입니다.

**제안.** 판정을 게이트 하나로 모으고 순서를 "중단 > 완료 > 시간 초과"로 고정합니다. 게이트는 StepTimer를 1:1로 대체하므로 타입 수는 늘지 않습니다.

```csharp
public enum AutoTestStepVerdict { Waiting, Done, Aborted, TimedOut }

/// 단계 하나의 판정. 로비 실패·상대 끊김이 이미 있으면 완료 조건이 함께 참이어도 중단이다 (S-802).
public sealed class AutoTestStepGate            // AutoTestStepTimer 대체
{
    private double deadline;
    public void Begin(double now, double timeoutSeconds) => deadline = now + timeoutSeconds;   // 지연은 +∞
    public AutoTestStepVerdict Check(double now, bool aborted, Func<bool> done) =>
        aborted ? AutoTestStepVerdict.Aborted
        : done() ? AutoTestStepVerdict.Done
        : now >= deadline ? AutoTestStepVerdict.TimedOut
        : AutoTestStepVerdict.Waiting;
}

// AutoTestRunner
private bool Aborted => lobbyFailure.HasValue || inGameFailure != null;

private IEnumerator Wait(string step, double timeout, Func<bool> done, Func<string> timeoutReason = null)
{
    if (finished) yield break;
    if (step != null) Log(AutoTestLog.STEP, step);          // null = 조용한 단계(지연)
    gate.Begin(Now, timeout);
    while (!finished)
    {
        switch (gate.Check(Now, Aborted, done))
        {
            case AutoTestStepVerdict.Done: yield break;
            case AutoTestStepVerdict.Aborted: yield return FinishAbort(); yield break;   // 로비 실패 먼저, 그다음 끊김(지금 473-483 순서)
            case AutoTestStepVerdict.TimedOut: Finish(false, timeoutReason?.Invoke() ?? $"timeout {step}"); yield break;
        }
        yield return null;
    }
}

private IEnumerator Delay(double seconds)
{
    double until = Now + seconds;
    return Wait(null, double.PositiveInfinity, () => Now >= until);
}
```

- 198-203을 삭제합니다. 195·399는 `Delay`로 바꿉니다.
- `AutoTestStepTimer.cs`와 그 테스트는 `AutoTestStepGate.cs`와 테스트로 바꿉니다. 마감 테스트 6개는 옮기고, 우선순위 테스트 3개를 더합니다. 그중 `Aborted_WinsOverDone`이 S-802 회귀 테스트가 됩니다.
- `LogReturnAfterDisconnect`는 중단 처리기 자체라서 게이트 밖에 둡니다. 거기서 시간 초과는 FAIL이 아니라 `screen=timeout`입니다.

**동작 보존 근거.**
- 실패가 없는 정상 실행에서는 `Check`가 지금의 `!done()` 판정과 같은 결과(Done, Waiting, TimedOut)를 냅니다. STEP·STATE·DONE 줄이 같습니다.
- 지연은 `WaitForSecondsRealtime`과 같은 실시간 시계(`realtimeSinceStartup`)로 1초를 재고, STEP 줄을 남기지 않습니다.
- 달라지는 경우는 실패가 완료와 같은 프레임에 겹치거나 지연 중에 생길 때뿐입니다:
  1. S-802 상황은 DONE PASS 대신 `STEP returned …`와 `DONE FAIL disconnected`(종료하지 않음)로 끝납니다. S-802 완료 기준 초안과 정확히 같습니다.
  2. 재시도 지연 중 끊김은 `STEP attempt n+1` 줄 없이 끊김 경로로 갑니다. STEP 줄은 비교 대상이 아닙니다.
  3. 완료와 같은 프레임에 난 로비 실패는 그 단계에서 `FAIL lobby`로 끝납니다(지금은 다음 단계에서).
- (1)을 빼면 STATE 비교 결과와 DONE 사유는 같습니다.

**이득.**
- 198-203 특례가 사라지고, S-802를 새 if 없이 해결합니다.
- 얇은 래퍼가 실제 규칙을 가진 클래스로 바뀝니다. S-802 항목의 "테스트: 착수 전에 정함"에 EditMode 테스트 자리가 생깁니다.
- 앞으로 단계가 늘어도 끊김 처리를 단계마다 판단할 필요가 없습니다.

**위험과 재검증 범위.**
- EditMode: 게이트 테스트(옮긴 6개 + 새 3개).
- 2PC: 정상 `return-room` 1회(지연 경로 포함, STATE 82줄, DONE PASS)와 S-802의 [수동] 절차(Clearing 중 창 닫기).
- 이 변경은 SPEC 절차상 S-802 항목 범위로 진행해야 합니다. 지금 `후보`이므로 완료 기준 승인이 먼저입니다.

**확신도.** 높음. 구조 판단과, `HandleDisconnect`의 동기 호출 순서에 근거한 S-802 해결 주장 모두 높습니다.

### F3. 두 PC 비교 계약(STATE·DONE 줄)의 형식이 한 곳에 없고, 쓰는 쪽 테스트가 없습니다 (우선순위 높음, 확신도 높음)

**위치.**
- STATE 본문 8곳(`AutoTestRunner.cs`): 100-101 ingame, 271 room, 348 ready, 431 attempt, 436-438 lanes, 443 stage, 448 record, 580 lobby.
- 종류 문자열: 67 `"WARN"`, 111 `"START"`, 120·303·470 `"STEP"`, 603 `"DONE"`·`"PASS"`·`"FAIL"`.
- 읽는 쪽: `AutoTestLog.cs` 46-47(`STATE_PREFIX`, `DONE_PREFIX`), 100, 105(`DONE_PREFIX + " PASS"`).
- 게임 코드에 걸친 형식: `KillDeathRecord.cs:140` `KillDeathSnapshot.ToString()`. S-601에서 추가됐고, 사용처는 Runner 448 하나뿐입니다.

**근거.**
- `AutoTestLog.cs`의 머리말은 "자동 테스트 로그 한 줄의 형식"을 맡는다고 합니다. 실제로는 봉투(`[AUTOTEST] 종류 내용`)와 `STATE` 상수만 갖고 있습니다.
- 계약의 본문은 619줄 MonoBehaviour 안 문자열 보간 8곳에 흩어져 있습니다. 두 PC가 같아야 하는 값의 순서·이름·소수점 자리(`"0.000"` Invariant), bool·enum 소문자화(`ToString().ToLowerInvariant()`, STATE 줄에서 4곳·파일 전체 6곳)가 모두 거기 있습니다.
- DONE은 쓰는 쪽(603)과 읽는 쪽(47, 105)이 같은 리터럴을 각자 갖습니다.
- `AutoTestLogComparerTests`는 손으로 쓴 문자열로 비교기만 시험합니다. 쓰는 쪽 형식을 고정하는 테스트는 하나도 없습니다(grep 확인).
- record 줄은 게임 타입의 ToString에 기댑니다. 디버깅 편의로 그 ToString을 고치면 계약이 바뀝니다.

**문제.**
- 비교기는 같은 빌드의 두 로그를 비교하므로 STATE 형식이 바뀌어도 비교는 통과합니다. 대신 `Docs/TwoPC_AutoTest.md` 5장 표와 SPEC 결과 필드의 기대 줄(`n=1 p1=0/1 p2=1/0` 등)이 조용히 틀어집니다. 사람과 두 Claude 세션은 그 문서를 기준으로 로그를 판독합니다.
- DONE 리터럴은 한쪽만 바뀌면 비교기가 `BothPassed=false`를 냅니다. 이것은 비싼 2PC 실행에서야 드러납니다.

**제안.** 계약을 `AutoTestLog.cs` 한 파일로 모으고 EditMode 테스트로 고정합니다.

```csharp
public static class AutoTestLog
{
    public const string PREFIX = "[AUTOTEST] ";
    public const string START = "START", STEP = "STEP", STATE = "STATE", DONE = "DONE", WARN = "WARN", PASS = "PASS";
    public static string Line(string kind, string detail) { /* 지금과 같음 */ }
    public static string DoneDetail(bool passed, string reason) => passed ? PASS : $"FAIL {reason}";
}

/// 두 PC가 같은 순서·내용으로 남겨야 하는 STATE 본문. Docs/TwoPC_AutoTest.md 5장 표가 이 형식의 문서다.
public static class AutoTestStateLine
{
    public static string Lobby(ulong lobbyId, int members);
    public static string Ready(int count);
    public static string InGame(string scene, int p1Lane, int p2Lane, bool merged);
    public static string Attempt(int n, int seed, ObstacleSpawner.PatternOrder order);
    public static string Lanes(int n, string t, LaneSnapshot lanes);
    public static string Stage(int n, StageSyncKind kind, string t);
    public static string Record(int n, KillDeathSnapshot r);   // 필드에서 직접 만든다 → ToString 의존 제거
    public static string Room(int n, int members);
    public static string Seconds(double? start, double time);    // 지금 RelativeTime 456-461: "0.000" Invariant, 없으면 "?"
}
```

- 비교기는 `AutoTestLog.DONE`과 `PASS`를 씁니다. Runner의 8곳은 한 줄 호출이 됩니다.
- `KillDeathSnapshot.ToString`은 사용처가 사라지므로 지웁니다. 코어 리뷰어 영역의 파일이지만, 이 변경이 만든 고아입니다.
- 테스트:
  - 문서 5장 표의 예시 줄을 그대로 기대값으로 쓰는 형식 테스트 8개.
  - `AutoTestLog.Line(DONE, DoneDetail(true, null))`을 비교기가 PASS로 읽는지 확인하는 왕복 테스트 1개.
- 인게임 이벤트 처리기(407-461)를 별도 recorder 클래스로 빼는 것은 권하지 않습니다. 형식이 빠지면 처리기는 한 줄짜리가 됩니다. 분리하면 "끊김 → Runner 실패 통지" 콜백 배선이 새로 생겨 개념 수가 줄지 않습니다.

**동작 보존 근거.**
- 같은 보간식을 그대로 옮기므로 출력 문자열이 바이트 단위로 같습니다. 형식 테스트가 그것을 고정합니다.
- int 보간이 현재 문화권을 따르는 점(음수 시드)도 그대로 둡니다. Invariant로 바꿀지는 별도 결정입니다.

**이득.**
- 계약에 단일 소유자가 생깁니다. 문서 표와 코드의 대조가 테스트로 자동화됩니다.
- DONE의 쓰는 쪽·읽는 쪽 불일치가 원천 차단됩니다. 게임 타입 ToString 의존도 사라집니다.
- Runner가 15줄 안팎 줄어듭니다.

**위험과 재검증 범위.** 순수 함수 이동이라 EditMode만으로 충분합니다(새 형식 테스트 + 기존 비교기 테스트). 형식 테스트가 바이트 동일성을 보장하므로 2PC 확인은 다음 2PC 항목 때 함께 해도 됩니다.

**확신도.** 높음.

### F4. `InGameNetwork`의 정적 "다음 인게임" 우편함은 자동 테스트 전용 전역 상태입니다. 인스턴스 호출로 바꿉니다 (우선순위 중간, 확신도 높음)

**위치.**
- `InGameNetwork.cs`: 43-45(정적 `nextPatternOrderOverride`·`nextSeedOverride`와 주석), 121-125(Awake에서 꺼내고 비움), 164-172(`SetPatternOverrideForNextInGame`).
- 호출: `AutoTestRunner.cs` 171-172.

**근거.**
- 게임 코드에서 자동 테스트만을 위해 존재하는 유일한 "상태"입니다. 다른 접점은 기존 진입점을 재사용하거나 읽기 전용 관측입니다.
- 정적 가변 필드가 씬 경계를 넘어 값을 들고 있습니다. "바로 다음 인게임 한 번에만 쓴다"는 규칙은 Awake의 비우기 코드(124-125)가 지킵니다.
- 이렇게 만든 이유는 주석 43의 "첫 시도가 게스트 준비 직후에 시작돼도 빠지지 않게"입니다. 그런데 Runner는 이미 같은 시점 보장에 기대고 있습니다. sceneLoaded가 인게임 씬 Awake 직후, Start·Update 전에 온다는 보장이며, Runner는 거기서 STATE 이벤트를 구독합니다(83-107의 주석과 구현). 이 보장이 깨지면 attempt 1의 STATE 줄이 이미 빠집니다.
- 첫 시도는 호스트가 게스트의 `ClockReady` 메시지를 받아야 시작합니다(276-279). 게스트가 씬을 로드하고 핑 표본을 모은 뒤에야 오는 메시지라, 아무리 빨라도 다음 프레임 이후입니다.

**문제.** 프로덕션 네트워크 클래스에 테스트용 전역 상태와 그 수명 관리 코드가 들어가 있습니다. 값을 넣는 쪽(Runner 172, StartGame 전)과 꺼내는 쪽(Awake)이 시간상 떨어져 있어, 읽는 사람이 둘을 이어 붙여야 합니다.

**제안.**

```csharp
// InGameNetwork: 정적 필드 2개, Awake 121-125, 정적 메서드 164-172 삭제
/// 호스트: 이번 인게임의 패턴 순서와 첫 시도 시드를 지정한다(자동 테스트, S-402). 첫 시도 전에만 받는다.
public void OverridePatterns(ObstacleSpawner.PatternOrder? order, int? seed)
{
    if (role != OnlineRole.Host || Attempt > 0) return;
    patternOrderOverride = order;
    seedOverride = seed;
}

// AutoTestRunner.OnSceneLoaded: inGameNetwork를 찾은 직후
if (args.Role == AutoTestRole.Host) inGameNetwork.OverridePatterns(scenario.PatternOrder, scenario.Seed);
// RunHost 171-172 삭제
```

**동작 보존 근거.**
- 값을 넣는 시점이 "씬 로드 전"에서 "Awake 직후의 sceneLoaded"로 바뀝니다. 소비 시점(`BeginNextAttempt` 222-226)은 `ClockReady`를 받은 뒤이므로, 두 경우 모두 첫 시도보다 먼저입니다.
- 이 시점 보장은 Runner가 이미 의존하는 것과 같아서 새 가정이 아닙니다.
- 판마다 새 `InGameNetwork`가 생기고 Runner의 `OnSceneLoaded`도 판마다 불리므로 rounds>1도 같습니다.
- 시드와 순서 값이 같으므로 STATE attempt 줄이 같습니다.

**이득.**
- 게임 코드에서 정적 가변 상태가 사라집니다.
- 테스트 전용 경로가 "호스트 인스턴스에 한 번 거는 호출" 하나로 줄어 바로 읽힙니다.
- `Attempt > 0` 가드로 진행 중 변경도 막힙니다.

**위험과 재검증 범위.**
- EditMode: `OnlineStageRules.SeedFor` 테스트 그대로(변경 없음).
- PlayMode: 없음.
- 2PC: 시드를 지정한 `retry` 1회(`STATE attempt n=1 seed=402 order=random`, `n=2 seed=403`)와 rounds가 2인 `return-room` 1회. F1·F5와 같은 2PC 실행으로 묶을 수 있습니다.

**확신도.** 높음.

### F5. "인게임에 있나 / 로비 화면으로 돌아왔나"를 네 가지 방식으로 묻고, 같은 객체를 여러 번 찾습니다 (우선순위 중간, 확신도 중간)

**위치.**
- 인게임 판정 방식 네 가지:
  - 89: sceneLoaded 콜백에서 씬 이름 비교.
  - 242: 게스트 start에서 `SceneManager.GetActiveScene().name`.
  - 266·297: `SceneManager.GetSceneByName(...).isLoaded`.
  - 174-186·588-595: 호스트 start에서 NGO `OnLoadEventCompleted`.
- 객체 찾기:
  - 97·360: `CoopController`(판마다 두 번).
  - 104: `InGameNetwork`. 361: `StageController`.
  - 276·297: `UI_LobbyCanvas`(대기 조건 안에서 매 프레임).
  - 524: `SteamLobby`(캐시합니다).
- 화석: 357-358의 "씬의 Start가 레일을 정한 뒤에 읽는다"와 `yield return null`. S-801(07f47d2)에서 STATE ingame 줄을 이 자리에서 남기던 시절의 흔적입니다. S-402(c8a9b09)에서 그 줄이 `OnSceneLoaded`로 옮겨지면서 "레일은 Awake에서 정해진다"(96)는 반대 내용의 주석이 생겼습니다.
- 게임 쪽 원본: `InGameSceneFlow.cs` 38(`IsInGame`), 121-130(씬 루트에서 stage·network를 한 번 찾음), 72(`SetActiveScene`), 103-107(대기방/메뉴 판정과 로그).

**근거.**
- 게스트 start 단계는 `InGameSceneFlow`가 `OnSceneLoaded`에서 인게임 씬을 활성 씬으로 바꾸는 부수 효과(72)에 기댑니다. NGO는 클라이언트의 활성 씬을 바꾸지 않습니다. 그래서 `InGameSceneFlow`에서 그 줄을 지우면 게스트 자동 테스트만 `timeout start`로 실패하고, 그 실패는 2PC에서만 보입니다.
- 로비 복귀 판정(266, 297)의 `!isLoaded` 조건은 사실상 중복입니다. LobbyCanvas는 인게임 동안 꺼져 있고(`LobbyScene.unity` 2634-2638의 lobbyViewObjects에 LobbyCanvas가 들어 있습니다), 비활성 오브젝트에는 `FindFirstObjectByType`이 이미 null을 돌려줍니다.
- 인게임 참조가 두 곳에서 두 번 풀립니다. 이벤트 쪽 `OnSceneLoaded`는 coop을 지역 변수로, network를 필드로 찾습니다. 단계 쪽 `RunInGame`은 coop을 지역 변수로 다시 찾고 stage를 필드로 찾습니다. 그 결과 두 수명 주기가 필드를 시점 약속으로 공유합니다.

**문제.**
- 하나의 개념(인게임 씬의 수명)에 근거가 넷입니다. 바꿀 때 어느 것이 진짜 근거인지 추적해야 하고, 숨은 의존(활성 씬)도 있습니다.
- 짚어 둘 점: "이벤트는 래치, 단계는 Wait로 폴링"이라는 사용 방식 자체는 일관되고 좋습니다. 어긋난 것은 이 판정 근거들뿐입니다. 모든 것을 이벤트로 바꾸자는 제안이 아닙니다.

**제안.** Runner가 인게임 씬의 수명을 자기 sceneLoaded·sceneUnloaded 콜백으로 한 번만 추적하고, 참조도 그때 한 번에 해결합니다.

```csharp
private Scene inGameScene;
private CoopController coop;          // 지역 변수 두 곳 → 필드 하나
private StageController stage;
private InGameNetwork inGameNetwork;
private UI_LobbyCanvas lobbyCanvas;   // Awake에서 한 번: FindFirstObjectByType<UI_LobbyCanvas>(FindObjectsInactive.Include)

private bool InGame => inGameScene.IsValid() && inGameScene.isLoaded;      // 지금의 GetSceneByName(..).isLoaded와 같은 의미
private bool LobbyViewBack => !InGame && lobbyCanvas != null && lobbyCanvas.isActiveAndEnabled;

// OnSceneLoaded(scene): 이름 확인 → inGameScene = scene → 루트에서 coop·stage·network 해결
//   (InGameSceneFlow.AttachInGame 125-130과 같은 방식) → STATE ingame → 구독 → (F4) 호스트 OverridePatterns
// OnSceneUnloaded(scene): scene == inGameScene이면 구독 해제, 참조 비움
```

- 게스트 start: `() => InGame`.
- room: `ownReadyCleared && LobbyViewBack && lobbyCanvas.IsWaitingRoomOpen && 인원 조건`.
- returned: `LobbyViewBack`이 될 때까지 기다린 뒤 `IsWaitingRoomOpen ? "room" : "menu"`. 시간 초과면 `"timeout"`.
- `RunInGame`의 `yield return null`과 357 주석, 360-361의 찾기를 지웁니다.
- 호스트 start는 `clientsTimedOut` 정보가 필요하므로 NGO 이벤트를 유지합니다. 두 플래그는 F1에서 말한 `bool?` 하나로 합칩니다.

**동작 보존 근거.**
- `InGame`의 isLoaded 기반 정의는 지금 266·297의 의미와 같습니다.
- 게스트 start: 지금은 같은 sceneLoaded 콜백의 부수 효과(활성 씬)를 다음 폴링에서 읽습니다. 제안은 같은 콜백 안에서 세운 값을 읽습니다. 따라서 같은 프레임에 참이 됩니다.
- 캔버스는 LobbyScene에 계속 남아 있으므로 한 번 찾은 참조가 유효합니다. "켜졌는가"를 `isActiveAndEnabled`로 보는 것은 지금의 "Find 결과가 null이 아님"과 같습니다.
- 남기는 줄(`STEP returned screen=…`, `STATE room …`)의 내용은 같습니다.
- `yield return null`을 지우면 attempt 대기가 한 프레임 일찍 시작합니다. 첫 시도는 게스트 시계 준비(수백 ms 이상) 뒤에 오므로 출력에 영향이 없습니다.

**이득.**
- 숨은 의존(활성 씬)이 사라집니다.
- 판정 근거가 4개에서 2개로 줄어듭니다(씬 수명 하나 + 호스트 전용 NGO 로드 완료).
- 매 프레임 Find 호출이 사라집니다.
- "씬 로드가 참조를 소유하고 단계는 읽기만 한다"로 소유가 정리됩니다. 화석 주석도 사라집니다.

**위험과 재검증 범위.**
- 2PC: `return-room` 1회(room 단계, 2판째 게스트 start)와 끊김 확인 1회(창 닫기, 양쪽 `STEP returned screen=room|menu`).
- EditMode·PlayMode: 회귀만.
- F1·F4와 같은 2PC 실행으로 묶을 수 있습니다.

**확신도.** 중간. 판정 근거가 넷이라는 사실과 숨은 의존은 확인된 사실입니다(높음). 구조 판단이 중간입니다.

### F6. 게스트의 "참가해도 되는 로비" 판정이 `SteamLobby`의 로비 데이터 규약을 밖에서 다시 구현합니다 (우선순위 낮음, 확신도 중간)

**위치.**
- `AutoTestRunner.cs`:
  - 532-551 `TryFindPeerLobby`: `GetLobbyData(lobby, SteamLobby.HOST_STEAM_ID_KEY)`가 비어 있지 않으면 참가합니다.
  - 572-576 `LobbyMemberCount`: `SteamMatchmaking.GetNumLobbyMembers(steamLobby.CurrentLobbyId)`를 직접 부릅니다.
- `SteamLobby.cs`:
  - 79-80: S-801에서 public이 된 키 상수.
  - 419: 호스트가 키를 씁니다.
  - 478-483: 게스트가 입장할 때 키를 읽고, 없으면 실패합니다.
  - 56-59: `CurrentLobbyId`. 바깥 사용처는 Runner 575·580뿐입니다.

**근거.** "HostSteamId 로비 데이터가 보이면 참가해도 된다"는 `SteamLobby`의 내부 규약입니다. 쓰는 곳(419)과 강제하는 곳(478)이 모두 `SteamLobby` 안에 있습니다. 그런데 판정은 Runner에 복제돼 있고, 그 때문에 키 상수가 public이 됐습니다. 멤버 수도 `SteamLobby`가 아니라 Runner가 `SteamLobby`의 상태로 Steam API를 직접 부릅니다.

**문제.** `SteamLobby`가 로비 준비 표시 방식을 바꾸면(키 추가, 값 형식 검사 등) 컴파일 오류 없이 게스트 자동 테스트만 너무 일찍 참가해 `LobbyJoinFailed`로 끝납니다. 그 실패는 2PC에서만 드러납니다.

**제안.**
- `SteamLobby`에 두 멤버를 둡니다: `public static bool HasHostData(CSteamID lobbyId)`, `public int MemberCount => IsInLobby ? SteamMatchmaking.GetNumLobbyMembers(currentLobbyId) : 0;`.
- `HOST_STEAM_ID_KEY`는 private으로 되돌립니다.
- Runner는 `RequestLobbyData` 재요청 간격(544-548)만 맡습니다.
- `CurrentLobbyId`는 STATE lobby 줄의 id에 필요하므로 유지합니다.
- `SteamLobby`는 Steam/UI 리뷰어 영역입니다. 여기서는 자동 테스트 접점이 만든 모양만 다룹니다.

**동작 보존 근거.** 같은 Steam 호출을 같은 순서로 합니다. 판정 결과와 STATE lobby 줄(id, members)이 같습니다.

**이득.** 규약을 쓰는 곳·강제하는 곳·판정하는 곳이 모두 `SteamLobby` 한 파일에 모이고, public 상수가 하나 줄어듭니다. 이득은 작습니다.

**위험과 재검증 범위.** 2PC `connect` 1회(게스트 find-lobby·join). 다른 변경과 묶어 한 번에 확인할 수 있습니다.

**확신도.** 중간.

### F7. 자동 테스트 코드가 게임 어셈블리 안에 있어 의존 방향이 관례로만 지켜집니다 (우선순위 낮음, 확신도 중간)

**위치.**
- `Assets/Scripts/ThreeRailCoop.asmdef`: AutoTest 폴더를 포함하고 defineConstraints가 없습니다.
- `AutoTestRunner.cs:62-75`: 유일한 런타임 게이트 `Debug.isDebugBuild`.
- `Assets/Editor/AutoTestBuildCopy.cs:19`: 빌드 게이트 `BuildOptions.Development`.

**근거.**
- 게이트 자체는 일관됩니다. 런타임은 `Bootstrap` 한 곳에서 `Debug.isDebugBuild`를 `AutoTestArgs.Parse`에 넘기고(65), 빌드 쪽은 개발 빌드 옵션일 때만 시나리오를 복사합니다. 두 조건은 같은 빌드 옵션에서 나옵니다.
- 다만 AutoTest 6개 파일(1,215줄)은 출시 빌드에도 컴파일돼 들어갑니다.
- 게임 코드가 AutoTest 타입을 참조하지 않는다는 성질(지금 0건)은 컴파일러가 아니라 관례가 지킵니다.

**문제.** 접점은 S-402·S-601·S-702에서 각각 늘었습니다. 이 추세라면 언젠가 게임 코드가 `AutoTestRole` 같은 타입에 기대는 역방향 의존이 생길 수 있는데, 막을 장치가 없습니다.

**제안.**
- `Assets/Scripts/AutoTest/ThreeRailCoop.AutoTest.asmdef`를 둡니다. references: `ThreeRailCoop`, `Unity.Netcode.Runtime`, `com.rlabrecque.steamworks.net`. EditMode 테스트 asmdef에 이 참조를 추가합니다.
- defineConstraints(`DEVELOPMENT_BUILD || UNITY_EDITOR`)로 출시 빌드에서 아예 빼는 것은 선택입니다. 그러면 "출시 빌드는 인자가 있어도 경고만 남긴다"(TwoPC_AutoTest.md 3장, S-801 완료 기준 1)는 동작이 사라지므로 사용자 결정이 필요합니다. 기본으로는 경계만 두는 쪽을 권합니다.

**동작 보존 근거.**
- 어셈블리 경계만 바뀝니다. `AutoTestRunner`는 씬·프리팹에 직렬화돼 있지 않습니다(GUID grep 0건).
- `RuntimeInitializeOnLoadMethod`는 어느 런타임 어셈블리에서나 동작합니다.
- 비교기는 에디터 도메인에 로드되므로 `unity command script eval`에서 보일 것으로 봅니다. 다만 `script eval`의 참조 범위는 확인하지 않았습니다. 적용할 때 비교기 명령을 1회 실행해 확인합니다.

**이득.** 역방향 의존을 컴파일 오류로 막습니다. 출시 빌드 제외는 선택 사항입니다.

**위험과 재검증 범위.**
- EditMode·PlayMode 전체 스위트(어셈블리 참조가 바뀝니다).
- 개발 빌드 1회와 2PC `connect` 1회로 Bootstrap이 켜지는지 확인합니다.
- 비교기 `script eval` 1회.

**확신도.** 중간.

## 4. 사소한 지적 (nit)

- **AutoTestScenario의 테스트 전용 API.**
  - `InputsFor(AutoTestRole)`(80-84)과 `Inputs`(71)는 프로덕션 사용처가 없고 테스트만 씁니다. `PlayerOf`(74-77)는 public이지만 내부에서만 씁니다.
  - 재생 테스트(`AutoTestScenarioPlaybackTests.cs:234`)가 시도 필터 규칙(`Attempt == null || Attempt == attempt`)을 다시 구현합니다.
  - 제안: 두 플레이어를 다 주는 `InputsForAttempt(int)` 하나를 두고, Runner(플레이어 필터 추가)와 테스트가 같은 규칙을 쓰게 합니다.
- **JSON 중복.** clear 경로(입력 18개)가 세 파일에 그대로 들어 있습니다(입력 단위로 대조했습니다):
  - `clear.json`: 전체.
  - `record.json`: 공통 6개 + 시도 3의 12개.
  - `return-room.json`: 공통 6개 + 시도 2의 12개.
  - "15.6초 1P 분리"도 record·return-room의 시도 1에 반복됩니다.
  - include 기능은 권하지 않습니다(5장). 대신 세 복사본이 같다고 단언하는 EditMode 테스트 한 개로 의도를 고정합니다: clear 입력 == record 시도 3 == return-room 시도 2.
- **`UI_LobbyCanvas.cs:26` 주석.** "(S-702 자동 테스트)"라고 적혀 있지만 `InGameSceneFlow.cs:106`과 PlayMode 테스트도 씁니다. 단일 용도로 오해하게 합니다.
- **`InGameNetwork` 이벤트 주석.** 이벤트 4개(79-89)의 소비자는 Runner 하나인데, 주석으로 그걸 밝힌 것은 `AttemptStarted`(79)뿐입니다.
- **`PLAYER_COUNT = 2`(Runner 25).** `SteamLobby.MIN/MAX_PLAYER`(private), `KillDeathRecord.PLAYER_COUNT`와 같은 사실의 세 번째 사본입니다.
- **`attemptStartTimes` Dictionary(58).** 게스트는 다른 시도의 lanes·stage를 버리고(`InGameNetwork.cs` 323, 328), 호스트는 현재 시도만 보냅니다. (시도, 출발 시각) 한 쌍이면 충분합니다.
- **문서 불일치.** `TwoPC_AutoTest.md` 5장 `room` 행은 "두 플레이어 준비가 꺼질 때까지 대기"라고 적었습니다. 코드(253-255, 263)는 의도적으로 자기 준비만 봅니다. 같은 표의 `STATE room` 행 설명은 코드와 맞습니다.
- **LobbyPlayer 스캔 3중복(참고, Steam/UI 리뷰어 영역).** Runner 553-570, `InGameSceneFlow.cs` 232-238, `UI_LobbyCanvas.cs` 79-83·143-147이 모두 `SpawnedObjectsList`나 `GetLocalPlayerObject()`를 직접 훑습니다. `LobbyPlayer`에 정적 목록과 `Local`이 있으면 셋이 같은 것을 쓸 수 있습니다.

## 5. 검토했으나 제안하지 않은 것

- **Runner 전체를 순수 C# 상태 기계(관측 → 명령)로 바꾸기.** 관측 항목이 15개 안팎입니다(Steam 로그인, 피어, 로비, IsServer, 인원 두 종류, 준비, 씬, 캔버스, 시도 번호, 출발 시각, 스테이지 상태, 시계 등). 이를 매 프레임 MonoBehaviour가 채워야 합니다. 테스트 도구로는 과합니다. 코루틴과 `Wait(predicate)` 조합이 이미 맞는 DSL이고, 문제는 F1·F2가 다루는 진행 구조와 판정 순서입니다.
- **시나리오 include나 이름 붙은 경로 재사용.** 복사본은 세 벌이고, `AutoTestScenarioPlaybackTests`가 파일마다 고정 스테이지와 대조하므로 어긋나면 EditMode에서 잡힙니다. JsonUtility 위에 파일 간 해석을 얹는 비용이 이득보다 큽니다. 4장의 동일성 테스트로 충분합니다.
- **JsonUtility 센티널을 Newtonsoft의 nullable로 바꾸기.** 센티널은 `NO_SEED`, `NO_ATTEMPT`, NaN time입니다. 문서화돼 있고 테스트돼 있습니다. Newtonsoft는 `packages-lock.json`에 간접 의존성으로만 있어서, 직접 쓰려면 의존성 추가가 필요합니다.
- **`InGameNetwork` 관측 이벤트 4개를 `Synced(InGameMessage)` 하나로 합치기.** 호출 위치는 8곳에서 2곳(호스트의 `SendToGuests`, 게스트의 수락 지점)으로 줄어듭니다. 대신 관측 페이로드가 전송 구조체에 묶입니다. 또 호스트 쪽을 `SendToGuests` 안에서 올리면 `AttemptStarted`가 `stageController.BeginOnlineAttempt`보다 먼저 불리는 순서 변화가 생깁니다. 이득에 비해 STATE 전체를 다시 확인하는 2PC 비용이 커서 보류합니다.
- **인게임 이벤트 처리기를 recorder 클래스로 분리.** F3에 적은 이유로 보류합니다.
- **AutoTestArgs(149줄) 축소.** 인자 셋에 비해 무겁습니다. 하지만 검사 규칙 하나하나가 S-801 완료 기준 1과 테스트에 대응하므로 유지합니다.

## 6. 버그 의심 (선택)

- 새로 확정할 버그는 없습니다. 알려진 S-802는 F2의 판정 순서 변경으로 흡수됩니다(근거는 F2).
- 낮은 확신의 관찰이 하나 있습니다. 끊김 경로의 `LogReturnAfterDisconnect`(291-304)는 `finished`를 보지 않습니다. 화면 복귀를 기다리는 최대 15초 사이에 예외가 나면 이런 순서가 됩니다:
  1. Update가 먼저 `DONE FAIL exception`을 남기고 3초 뒤 종료를 예약합니다.
  2. 그 뒤 `STEP returned …` 줄이 DONE 다음에 찍힙니다.
  3. 문서와 달리 게임이 종료됩니다.
- 결과 자체(예외는 실패)는 합리적이고 STEP 줄은 비교 대상이 아니므로 버그로 분류하지 않습니다. F2를 적용할 때 이 루프에도 `finished` 확인을 넣으면 정리됩니다.
