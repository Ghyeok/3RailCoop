# 02 온라인 동기화와 인게임·대기방 씬 흐름: 구조 감사 (상세)

기준: main `aced6ee`, 읽기 전용 검토. 범위는 `Assets/Scripts/Online/*.cs` 전체, `StageController`·`CoopController`·`ObstacleSpawner`의 온라인 부분, `SteamLobby.StartGame`과 `LobbyPlayer.ClearReadyOnServer` 중 이 파일들과 맞닿는 부분입니다. 테스트는 의도한 계약을 확인하는 용도로만 읽었습니다. 동작(와이어 형식, 호출 순서, 타이밍, D-xxx 규칙)을 바꾸는 제안은 하지 않습니다.

## 1. 지금 구조

- 시작: 호스트 UI 버튼이 `SteamLobby.StartGame`(SteamLobby.cs:286-300)을 부릅니다. 이 메서드는 준비를 확인한 뒤 NGO `SceneManager.LoadScene("InGameScene", Additive)`를 호출하고, 씬 이름 상수는 `InGameSceneFlow.IN_GAME_SCENE`(InGameSceneFlow.cs:15)에서 가져옵니다.
- 두 PC에서 인게임 씬이 뜨면 `InGameNetwork.Awake`(InGameNetwork.cs:102-145)가 NGO 상태로 역할(Local/Host/Guest)을 정합니다. 이어서 `CoopController.AttachNetwork`·`StageController.AttachNetwork`(this, role)로 두 컴포넌트를 온라인으로 바꾸고, 호스트이면 두 컴포넌트의 `*Judged` 이벤트를 구독합니다. 이름 있는 메시지 `3RailCoop.InGame` 핸들러와 NGO 끊김 콜백도 이때 등록합니다. 이 메서드들은 다른 컴포넌트의 Awake보다 먼저 불려도 되도록 만들어져 있습니다.
- 같은 활성화 단계의 `sceneLoaded`에서 LobbyScene의 `InGameSceneFlow.OnSceneLoaded`(65-89)가 로비 화면을 끄고, 인게임 씬을 활성 씬으로 바꿉니다. 그다음 루트를 뒤져 `StageController`·`InGameNetwork`를 찾아 구독하고, 로드 중 끊김을 확인합니다.
- 시계: 게스트는 0.5초마다 핑을 보내 `HostClockEstimator`로 호스트 시각을 추정하고, 표본 3개가 모이면 `ClockReady`를 보냅니다. 공통 시간은 `InGameNetwork.Now`입니다. 호스트는 `Time.unscaledTimeAsDouble`을, 게스트는 추정값을 쓰고, 이 값을 프레임 단위로 캐시합니다. `CoopController.ClockNow`가 이 값을 다시 노출하고, `ObstacleSpawner`는 `CoopController`를 `stageClock`으로 씁니다.
- 시도: 호스트는 `ClockReady`를 받거나 R 재시도(`StageController.Retry` → `InGameNetwork.RequestNextAttempt`)를 받으면 `BeginNextAttempt`(220-235)를 실행합니다. 이 메서드는 시도 번호를 올리고, 출발 시각(지금+1초)·시드·패턴을 정해 `StartAttempt`를 보낸 뒤, 자기 `StageController.BeginOnlineAttempt`를 부르고 기록을 보냅니다. 게스트는 받은 `StartAttempt`로 같은 `BeginOnlineAttempt`를 부릅니다.
- 진행: 호스트는 자기 입력(`CoopController.SubmitOwnInput`)과 게스트 `Input` 메시지(`ReceiveGuestInput`)를 `CoopInputTimeline`으로 판정합니다. 결과는 레일 변경을 `LanesJudged→Lanes`로, 충돌·클리어를 `StageJudged→Stage`로, 사망·암살을 `RecordJudged→Record`로 보냅니다. 게스트는 자기 입력을 `SendGuestInput`으로 보내고, 받은 값을 `ApplyHostLanes`·`ApplyHostStage`·`ApplyHostRecord`로 따릅니다.
- 복귀: 호스트가 Esc를 누르면 `StageController.ReturnToRoomRequested`가 나갑니다. `InGameSceneFlow`가 다음 Update에서 `ClearReady`와 NGO `UnloadScene`을 실행하고, 실패하면 1초 뒤 다시 시도합니다(200-224). NGO `OnUnload`에서나 직접 내릴 때 인게임 루트를 먼저 끕니다(165-173).
- 끊김: NGO 콜백 → `InGameNetwork.HandleDisconnect`(352-360) → `StageController.OnPeerDisconnected`(그 자리에서 멈춤) + `Disconnected` 이벤트 순서입니다. `InGameSceneFlow`가 3초 뒤 씬을 내리고, `sceneUnloaded`에서 로비 화면을 되살린 뒤 원인 팝업을 띄웁니다.
- 순수 규칙: `OnlineStageRules`(enum 3개, `LaneSnapshot`, 한 줄 정적 함수 11개), `LobbyReturnRules`(정적 함수 5개), `HostClockEstimator`, `InGameMessageCodec`.

## 2. 측정

| 파일 | 줄 |
|---|---|
| Online/InGameNetwork.cs | 392 |
| Online/InGameMessage.cs | 253 |
| Online/InGameSceneFlow.cs | 247 |
| Online/OnlineStageRules.cs | 183 |
| Online/HostClockEstimator.cs | 112 |
| Online/LobbyReturnRules.cs | 63 |
| StageController.cs | 437 (온라인 전용 메서드·필드 약 140줄) |
| CoopController.cs | 391 (온라인 전용 메서드·필드 약 115줄) |
| ObstacleSpawner.cs | 384 |
| Steam/SteamLobby.cs | 875 |

- 1000줄을 넘는 파일은 없습니다. 온라인 전용 줄 수는 `AttachNetwork`·`BeginOnlineAttempt`·`ApplyHost*`·`OnPeerDisconnected`·`UpdateGuestProgress`·`RequestReturnToRoom`, CoopController의 `BeginAttempt`·`StopAt`·`SubmitOwnInput`·`ReceiveGuestInput`·`ApplyHostLanes`·`ReadOwnKeyboard`·`PublishLanesIfChanged`와 관련 필드를 손으로 센 근사치입니다.
- 역할 비교 분기(`role ==/!= OnlineRole.x`)는 StageController 10, CoopController 15, ObstacleSpawner 1개로 핵심 클래스에 모두 26개입니다. InGameNetwork에는 10개가 더 있습니다. 그 밖에 StageController는 역할을 `StageScreenRules`에 3번 넘깁니다(164, 182, 415).
- StageController에서 `connectionLost` 조건을 쓰는 곳은 12곳입니다.
- 핵심 클래스가 `InGameNetwork`를 역참조하는 곳은 3곳입니다: `CoopController`의 `network.Now`(86)와 `network.SendGuestInput`(244), `StageController`의 `network.RequestNextAttempt`(200).
- 테스트에서 `AttachNetwork(null, …)`를 부르는 곳은 18곳입니다(CoopControllerTests 4, InGameSceneFlowTests 4, StageControllerTests 10). 실제 실행에서 InGameNetwork는 늘 `this`를 넘깁니다(InGameNetwork.cs:129-130).
- 리플렉션으로 InGameNetwork의 private 멤버를 건드리는 테스트는 `role` 필드와 `HandleDisconnect` 메서드 두 곳입니다(InGameSceneFlowTests.cs:105, 107).
- InGameNetwork의 관찰용 이벤트 4개(`AttemptStarted`·`LanesSynced`·`StageSynced`·`RecordSynced`)는 구독자가 `AutoTestRunner` 하나뿐입니다(AutoTestRunner.cs:409-424).
- 씬 참조: InGameNetwork 직렬화 필드는 InGameScene.unity:300-305(`coopController`·`stageController`·`obstacleSpawner`)에, InGameSceneFlow는 LobbyScene.unity:2630-2638(`lobbyCanvas`·`lobbyViewObjects`)에 있습니다. SteamLobby와 InGameSceneFlow는 같은 GameObject(fileID 1465492671)에 있습니다. UnityEvent `StartGame`은 LobbyScene.unity:2251-2253에서 SteamLobby를 대상으로 묶여 있습니다. ObstacleSpawner의 `stageClock` 연결은 InGameScene.unity:845에 있습니다.

사용한 명령:
```
wc -l Assets/Scripts/Online/*.cs Assets/Scripts/*.cs Assets/Scripts/Steam/*.cs
grep -cE "(role|Role) (==|!=) OnlineRole\." Assets/Scripts/{StageController,CoopController,ObstacleSpawner}.cs Assets/Scripts/Online/InGameNetwork.cs
grep -n "connectionLost" Assets/Scripts/StageController.cs
grep -c "AttachNetwork(null" Assets/Tests/PlayMode/*.cs
grep -rn "AttemptStarted\|LanesSynced\|StageSynced\|RecordSynced\|LanesJudged\|StageJudged\|RecordJudged" Assets --include=*.cs
grep -rn "GetField(\"\|GetMethod(\"" Assets/Tests
for f in InGameNetwork InGameSceneFlow CoopController StageController ObstacleSpawner SteamLobby; do guid=...; grep -l "$guid" Assets/Scenes/*.unity Assets/Prefabs -r; done
grep -n "m_MethodName" Assets/Scenes/*.unity Assets/Prefabs -r
```

## 3. 발견 (우선순위 순)

### F1. 시도 상태가 세 객체에 나뉘어 있고, 온라인 프로토콜 규칙이 MonoBehaviour 안에 갇혀 있습니다 (우선순위 높음, 확신도: 진단 높음 / 제안 형태 중간)

**위치.**
- InGameNetwork.cs:27, 37-41, 49-56(상태 필드, `Attempt`·`AttemptStartTime`), 174-180(`RequestNextAttempt`), 213-235(경고·`BeginNextAttempt`), 269-337(메시지 처리), 352-360(`HandleDisconnect`).
- StageController.cs:47-49, 225-249, 276-283(`onlineAttemptCount`, `ApplyHostRecord`의 시도 확인).
- CoopController.cs:61, 212-220(`attemptStartTime`).
- OnlineStageRules.cs:44-54, 83-95.

**근거.**
- 시도 번호를 두 곳이 따로 셉니다. `InGameNetwork.Attempt`(222, 316)와 `StageController.onlineAttemptCount`(240)이며, 둘이 같다는 불변식은 주석(StageController.cs:47-48)으로만 지켜집니다.
- 출발 시각도 두 곳에 있습니다. `InGameNetwork.AttemptStartTime`(223, 317)은 공개 속성이지만 쓰이는 곳은 로그(301)와 이벤트 인자(231, 320)뿐입니다. 실제 전진·장애물·입력 판정은 `CoopController.attemptStartTime`(218)을 씁니다.
- "지금 시도의 메시지인가"를 두 층에서 확인합니다. Lanes·Stage는 InGameNetwork가 `message.Attempt != Attempt`로 거르고(323, 328), Record는 `StageController.ApplyHostRecord`가 자기 카운터와 비교합니다(278).
- 시도 시작 처리가 호스트(222-231)와 게스트(316-320)에 거의 같은 모양으로 두 번 적혀 있습니다. 순서는 시도 값 설정 → 같은 문구의 로그 → `stageController.BeginOnlineAttempt` → `AttemptStarted`입니다.
- 시도 시작은 세 객체를 차례로 갱신하고, 각 단계에 따로 조기 반환이 있습니다. InGameNetwork가 먼저 `Attempt++`를 하고 `StartAttempt`를 보냅니다(222-228). 그다음 `StageController.BeginOnlineAttempt`는 `!enabled || connectionLost`이면(227), `CoopController.BeginAttempt`는 `lanes == null`이면(215) 아무것도 하지 않습니다. 지금은 설정 오류나 끊김 뒤에만 이 단계들이 엇갈리지만, 구조상 "시도 N 시작"이 일부 객체에만 적용된 상태가 생길 수 있습니다.
- D-024가 정한 프로토콜 규칙 다섯 가지가 MonoBehaviour 필드(`guestReady` 37, `warnedGuestNotReady` 39, `disconnected` 27)와 분기로만 있습니다.
  - 게스트 준비 알림을 받으면 첫 시도를 시작합니다.
  - 준비 전에는 재시도를 받지 않습니다.
  - 끊긴 뒤에는 재시도를 받지 않습니다.
  - 지난 시도의 메시지는 버립니다.
  - 끊김은 한 번만 처리합니다.

  순수 클래스로 빠진 것은 산술 한 줄짜리뿐입니다(`StartTimeFrom` = now+1, `SeedFor`, `ShouldWarnGuestNotReady`). 위 상태 전이를 확인하는 EditMode 테스트는 없습니다. PlayMode 테스트는 private 필드와 메서드를 리플렉션으로 건드려야 했고(InGameSceneFlowTests.cs:105, 107), 나머지는 2PC 자동 테스트로만 확인됩니다.
- 관찰용 이벤트 4개(80-89)는 구독자가 AutoTestRunner 하나입니다. 호스트 중계 핸들러 3개(237-253)는 모두 "`SendToGuests(메시지)` 한 줄 + `XSynced?.Invoke(같은 값)` 한 줄"입니다.

**문제.** AGENTS.md의 "규칙 로직은 순수 C#과 EditMode 테스트" 원칙은 형식상 지켜졌지만 실제로는 비켜 갔습니다. 테스트할 수 있게 뺀 것은 산술 조각이고, 버그가 날 자리인 상태 전이는 2PC로만 검증됩니다. 다음 온라인 항목(S-707 인게임 중 새 참가 차단, D-024 전송 여유 조정)을 진행할 때마다 이 엉킨 상태를 다시 이해해야 하고, 검증 비용도 매번 2PC입니다. 시도 번호가 두 군데 있고 확인 위치가 일관되지 않아, 언젠가 한쪽만 고치는 실수가 생기기 쉬운 모양입니다.

**제안(목표 형태).** 순수 클래스 `InGameSession`(Online/InGameSession.cs)이 한 판의 시도·준비·끊김 상태를 가집니다.

```csharp
public sealed class InGameSession
{
    public const double START_DELAY_SECONDS = 1.0;          // OnlineStageRules에서 옮김
    public const double GUEST_READY_WARNING_SECONDS = 10.0;

    public InGameSession(OnlineRole role, double now, int? seedOverride, ObstacleSpawner.PatternOrder? orderOverride);
    public OnlineRole Role { get; }
    public int Attempt { get; private set; }
    public double AttemptStartTime { get; private set; }
    public bool IsDisconnected { get; private set; }

    // 호스트
    public bool OnGuestClockReady();                 // guestReady = true; 첫 시도를 지금 시작해야 하면(Attempt == 0) true
    public bool CanStartNextAttempt { get; }         // Host && guestReady && !IsDisconnected
    public InGameMessage StartNextAttempt(double now, ObstacleSpawner.PatternOrder sceneOrder, Func<int> randomSeed);
    public bool ConsumeGuestNotReadyWarning(double now); // 한 번만 true
    // 게스트
    public void ApplyStart(in InGameMessage start);  // Attempt·AttemptStartTime
    // 공통
    public bool IsCurrent(in InGameMessage message) => message.Attempt == Attempt;
    public bool MarkDisconnected();                  // 처음일 때만 true
}
```

InGameNetwork에는 NGO 어댑터(핸들러 등록·해제, `Send*`, NGO 콜백), Unity 시계(`Now`, 핑 타이머, `HostClockEstimator`), 컨트롤러 호출만 남습니다. 메시지 처리는 다음과 같은 모양이 됩니다.

```csharp
case InGameMessageType.StartAttempt: session.ApplyStart(message); StartAttempt(message); break; // 호스트도 같은 StartAttempt(in msg) 사용
case InGameMessageType.Lanes:
case InGameMessageType.Stage:
case InGameMessageType.Record:
    if (!session.IsCurrent(message)) return;    // 세 군데 확인을 하나로
    ApplyFromHost(message); Synced?.Invoke(message); break;
```

관찰용 이벤트 4개는 `event Action<InGameMessage> Synced` 하나로 합칩니다. 부르는 지점은 지금과 같게 둡니다(호스트는 전송 직후·로컬 적용 뒤, 게스트는 적용 뒤). AutoTestRunner는 핸들러 하나에서 `message.Type`으로 나눠 지금과 같은 STATE 문구를 씁니다.

없어지는 것:
- InGameNetwork: `guestReady`·`waitingSince`·`warnedGuestNotReady`·`disconnected`·`patternOrderOverride`·`seedOverride` 필드, 공개 `AttemptStartTime`, 시도 시작 중복 코드, 중계 핸들러 세 개의 이벤트 호출.
- StageController: `onlineAttemptCount`는 첫 시도 경고 판단용 `bool`로 줄고, `ApplyHostRecord`의 `attempt` 인자가 빠집니다.
- OnlineStageRules: `StartTimeFrom`·`SeedFor`·`ShouldWarnGuestNotReady`와 상수 두 개.

자동 테스트의 정적 지정(`SetPatternOverrideForNextInGame`, 43-45·122-125·164-172)은 Awake에서 세션 생성자로 넘기기만 하고 그대로 둡니다.

**동작 보존 근거.**
- 메시지 형식, 전송 방식(핑·퐁 Unreliable, 나머지 ReliableSequenced), 호출 순서는 바뀌지 않습니다. 호스트는 지금처럼 `StartAttempt` 전송 → 로컬 `BeginOnlineAttempt` → 시도 이벤트 → 기록 전송 순서를 지킵니다.
- `AutoTestLogComparer`는 STATE 줄을 순서대로 비교하므로(AutoTestLog.cs:41-76) 이벤트를 부르는 지점은 옮기지 않습니다.
- Record 확인을 StageController에서 InGameNetwork로 옮겨도 결과가 같습니다. 게스트의 `onlineAttemptCount`는 `BeginOnlineAttempt`가 조기 반환하지 않는 한 `Attempt`와 같습니다. 조기 반환 조건(`!enabled`, `connectionLost`)에서는 `ApplyHostRecord`도 어차피 false를 돌려줍니다(StageController.cs:227, 278).
- 첫 시도 전 시도 번호 0인 기록은 지금도 0==0으로 받아들여지고, 이후에도 같습니다.
- `Now` 계산과 프레임 캐시(63-77)는 건드리지 않습니다. 호스트가 ServerTime 대신 실시간을 쓰는 이유(EarlyUpdate/PreUpdate)도 그대로 유지됩니다.
- `AttachNetwork`를 컨트롤러 Awake보다 먼저 부르는 순서도 그대로입니다.

**이득.**
- 프로토콜 규칙을 EditMode로 확인할 수 있습니다: 준비 전 재시도 무시, `ClockReady`가 두 번 와도 첫 시도는 한 번, 끊긴 뒤 재시도 무시, 지난 시도 메시지 버림, 끊김 한 번만 처리.
- 시도 번호의 주인이 하나가 되고, 일부만 적용된 시도 시작이 "세션이 정하고 컨트롤러가 따른다"는 한 방향으로 정리됩니다.
- 리플렉션 테스트를 없앨 수 있습니다.
- 이후 온라인 항목은 2PC를 돌리기 전에 EditMode로 먼저 걸러집니다.

**위험과 재검증 범위.**
- InGameNetwork를 크게 고치므로 2PC 자동 테스트 전 시나리오(`merge-split`·`cross`·`clear`·`retry`·`record`)의 STATE 일치와, 수동 끊김·Esc 복귀 1회가 필요합니다.
- EditMode: `InGameSessionTests`를 새로 만들고 `OnlineStageRulesTests` 일부를 옮깁니다.
- PlayMode: `StageControllerTests`(`ApplyHostRecord` 시그니처 변경), `InGameSceneFlowTests`(리플렉션 대상 변경)를 고칩니다. `InGameSceneFlowTests.Disconnect_*`는 Local로 꺼진 InGameNetwork에 리플렉션으로 역할을 넣고 `HandleDisconnect`를 부릅니다. 세션을 Host·Guest일 때만 만들면 이 테스트가 null로 깨지므로, 세션을 역할과 상관없이 늘 만들거나 테스트용 진입점을 명시적으로 둡니다.
- AutoTestRunner(다른 리뷰어 소유)의 구독 코드가 바뀝니다.
- 씬: InGameScene.unity:300-305의 직렬화 필드는 그대로입니다. 새 파일은 MonoBehaviour가 아니므로 GUID 문제가 없습니다.
- 다음 온라인 SPEC(예: S-707)이나 F2와 같은 브랜치, 같은 2PC 회차에 묶기를 권합니다. 이것만을 위해 2PC를 돌릴 가치는 없습니다.

### F2. 역할 분기 26개가 핵심 MonoBehaviour에 흩어져 있습니다. 모드 추상화 대신 분기가 생긴 축 자체를 없앱니다 (우선순위 높음, 확신도: 진단 높음 / (a) 높음 / (b)(c) 중간-높음 / (d) 중간)

**위치.**
- CoopController.cs:86, 95, 98, 101, 116, 165, 189, 208, 238, 242, 262, 273, 293, 297, 309
- StageController.cs:122, 145, 196, 198, 256, 278, 358, 381, 392, 398
- ObstacleSpawner.cs:108
- 역참조: CoopController.cs:60, 86, 244 / StageController.cs:45, 200
- 시도 시작 중복: StageController.cs:204-218과 229-248

**근거.** 분기를 축별로 나누면 다음과 같습니다.
- **표시 레일의 출처.** 게스트는 `hostLanes`를, 나머지는 `CoopLanes`를 봅니다(95, 98, 101, 116-121, 4개). 같은 개념을 위한 필드도 둘입니다(`hostLanes`·`publishedLanes`, 64-65).
- **판정 결과 알림(호스트만).** CoopController 309, StageController 145·358·392·398로 모두 5개입니다. 이 이벤트들을 구독하는 곳은 InGameNetwork뿐이고, InGameNetwork는 호스트일 때만 구독합니다(InGameNetwork.cs:131-136). 같은 조건을 보내는 쪽과 받는 쪽이 두 번 겁니다.
- **네트워크 역참조.** 나가는 경로가 이벤트 3개(`LanesJudged`·`StageJudged`·`RecordJudged`)와 직접 호출 2개(`SendGuestInput`·`RequestNextAttempt`)로 섞여 있습니다. 그 결과 `ClockNow`에 `network == null` 대체 분기(86)가 생겼습니다. 실제 실행에서 InGameNetwork는 늘 `this`를 넘기므로(129-130) 이 분기는 테스트의 `AttachNetwork(null, Host)` 18곳 전용입니다.
- **시계 진단.** ObstacleSpawner가 `OnlineRole`을 아는 이유는 한 곳(108)뿐입니다. "로컬인데 출발 시각이 없으면 CoopController의 Awake가 실패한 것"이라는 진단입니다.
- **실제 정책 차이.** 출발 대기(165·189·208), 입력 모델(238·293), 판정 주체(242·297·122·381), 재시도(196-198), Apply 진입 가드(256·262·273·278)는 역할에 따라 실제로 동작이 다릅니다.
- **시도 시작 중복.** 로컬 `Retry`(204-218)와 온라인 `BeginOnlineAttempt`(229-248)가 같은 순서로 같은 일을 합니다: 기록 다음 시도, 진행 바 초기화, CoopController 재설정, 카메라 초기화, 스포너 재시작, UI 3종 갱신. UI 3종 갱신 묶음은 Awake(86-88)까지 세 번 반복됩니다.
- **두 시계가 한 인자로.** 게스트의 `ApplyHostStage(GameOver)`(261)는 공통 시간을 `StageRun.ReportCollision`에 넘깁니다. 이 인자는 "물리 단계 시각"으로 문서화되어 있습니다(StageRun.cs:75-77). 게스트에서는 상태 전환에만 쓰여 해는 없지만, 같은 인자에 두 시계가 섞입니다.

**모드·드라이버 추상화는 권하지 않습니다.** 세 역할은 축별로 서로 엇갈립니다. 호스트는 판정과 알림에서는 로컬과 같고, 시계·출발 대기·자기 입력에서는 게스트와 같습니다. `LocalMode`/`HostMode`/`GuestMode` 전략으로 묶으면 공유 동작을 복제하거나 축별 조합을 다시 만들어야 해서, 타입 수가 지우는 분기 수보다 많아집니다. 또 `AttachNetwork`가 컨트롤러 Awake보다 먼저 불릴 수 있어(CoopController.cs:164-165, 189), 전략 객체를 언제 바꿔 끼울지도 Awake 순서 위험에 걸립니다. 같은 복잡도를 다른 모양으로 옮길 뿐입니다. 대신 분기를 만든 축 자체를 없애는 네 가지를 제안합니다.

**(a) 표시 레일을 스냅샷 하나로.** `private LaneSnapshot shownLanes;` 하나만 둡니다. Awake와 `ResetToStart`에서 `LaneSnapshot.From(lanes)`로 맞춥니다. 호스트·로컬 Update에서는 `timeline.Advance` 직후에 `From(lanes)`로 갱신하고, 이전 값과 다르면 `LanesJudged`를 부릅니다. 게스트는 `ApplyHostLanes`에서 받은 값을 넣습니다. `IsMerged`·`Player1Lane`·`Player2Lane`·`TryGetSplitLanes`는 `shownLanes`만 읽습니다. 이렇게 하면 분기 4개와 필드 하나(`hostLanes`·`publishedLanes` 중 하나)가 사라집니다.

동작 보존 근거:
- `CoopLanes`가 바뀌는 곳은 `timeline.Advance` 안의 `lanes.Step`(CoopInputTimeline.cs:94, 102)과 `ResetToStart`(CoopController.cs:203)뿐입니다. 그 두 지점 직후에 스냅샷을 맞추면 언제 읽어도 지금처럼 직접 읽은 값과 같습니다.
- `LaneSnapshot.From`은 `TryGetSplitLanes` 결과를 그대로 담습니다. 게스트용 `TryGetSplitLanes`(116-121)와 `CoopLanes.TryGetSplitLanes`(CoopLanes.cs:101-112)는 같은 출력을 냅니다(같은 레일이 아니면 현재 레일).
- `AtStart(p1, p2)`와 새 `CoopLanes`의 `From`은 같은 값입니다.
- 순서는 스냅샷 갱신 → `AlignPlayers` → `Stepped` → (바뀌었으면) `LanesJudged`로 지금(305-309)과 같습니다.
- 테스트가 리플렉션으로 `CoopLanes.Step`을 직접 부르는 경우(CoopPlayerVisualsTests.cs:223-228)도 문제없습니다. `CoopPlayerVisuals`는 `LateUpdate`에서 읽고(CoopPlayerVisuals.cs:51-63), 그 전에 `CoopController.Update`가 스냅샷을 갱신합니다.

**(b) 알림 조건은 받는 쪽 한 곳에서만.** `LanesJudged`·`StageJudged`·`RecordJudged`를 역할과 상관없이 부르고, InGameNetwork의 중계 핸들러(237-253) 맨 앞에 `if (disconnected) return;`을 둡니다. `if (role == Host)` 5개와 `CompleteClear`의 `!connectionLost`(358)가 사라집니다.

동작 보존 근거:
- 게스트는 판정 경로에 들어가지 않습니다(122-126, 381, 297-301). 게스트에서 유일하게 닿는 곳은 `ApplyHostStage(Cleared)` → `CompleteClear`인데, 게스트의 InGameNetwork는 구독하지 않습니다.
- 로컬에서는 InGameNetwork가 Awake에서 꺼지므로(106-110) 구독자가 없습니다.
- 끊긴 뒤: `HandleDisconnect`가 `disconnected`를 먼저 세우고(356) `stage.OnPeerDisconnected`를 부릅니다(358). 그 안의 `CompleteClear`가 내는 Cleared는 새 가드에서 걸러지므로 STATE 줄이 늘지 않습니다.
- 로드 중 끊김 경로(InGameSceneFlow.cs:87)는 상태가 Playing이라 `CompleteClear`에 닿지 않습니다.
- 단, "로컬은 기록을 보내지 않는다"를 컨트롤러 이벤트로 확인하는 테스트(StageControllerTests.cs:431-446)는 의미가 바뀌므로 InGameNetwork 수준의 단언으로 고쳐야 합니다.

**(c) 역참조를 없애 의존을 한 방향으로.**
- CoopController는 공통 시계 하나만 받습니다: `AttachNetwork(OnlineRole role, Func<double> commonClock)`. 필드 초기값을 `() => Time.time`으로 두면 로컬과 테스트(null 대신 시계를 주지 않음)는 지금과 같습니다.
- 게스트 입력은 `event Action<double, int, bool> OwnInputSubmitted`로 냅니다.
- StageController의 호스트 재시도는 `event Action RetryRequested`로 냅니다.
- InGameNetwork는 지금 `LanesJudged`를 구독하는 것처럼 Awake에서 두 이벤트를 구독합니다.

두 컨트롤러의 `InGameNetwork network` 필드, null 확인 3곳(86, 244, 200), `ClockNow`의 역할 분기가 사라집니다. 핵심 클래스는 Online 쪽 클래스를 몰라도 되고, 의존은 Online → 핵심 한 방향이 됩니다. 단, `OnlineRole`·`LaneSnapshot`·`StageSyncKind` 같은 값 타입은 계속 공유합니다.

동작 보존 근거: C# 이벤트는 동기 호출이라 순서와 프레임이 같습니다. 시계 위임은 `InGameNetwork.Now`를 그대로 가리키므로 EarlyUpdate/PreUpdate 위험과 관계없습니다. 필드 초기값은 Awake 전에 있으므로 `AttachNetwork`를 먼저 부르는 순서도 그대로 안전합니다.

**(d) 시도 시작을 한 메서드로.** StageController에 다음 메서드를 둡니다.

```csharp
private void StartAttempt(double startTime, bool resetRecord, int seed, ObstacleSpawner.PatternOrder? order)
{
    record.StartNextAttempt(resetRecord);
    progress.Reset();
    coopController.BeginAttempt(startTime);
    if (cameraController != null) cameraController.ResetToStart();
    if (obstacleSpawner != null) obstacleSpawner.Restart(seed, order);
    RefreshUi(); // UpdateMessage + UpdateRecordTexts + UpdateProgressFill (Awake와 공용)
}
```

로컬 `Retry`는 `run.Restart()` 뒤 `StartAttempt(coopController.ClockNow, resetRecord, ObstacleSpawner.NewRandomSeed(), null)`을 부릅니다(`NewRandomSeed`를 public static으로). 온라인은 진입 확인과 경고 뒤 `StartAttempt(startTime, resetRecord, seed, order)`를 부릅니다.

동작 보존 근거:
- 로컬에서 `BeginAttempt(ClockNow)`는 `ResetToStart`(로컬 분기가 `attemptStartTime = ClockNow`) + `enabled = true`와 값이 같습니다. 같은 프레임의 `Time.time`이기 때문입니다. 다른 점은 CoopController 설정 오류(`lanes == null`)일 때의 `enabled` 플래그 하나인데, 그 경우 Update는 바로 반환합니다(282).
- 온라인 첫 시도에 `record.StartNextAttempt(false)`가 한 번 더 불려도 새 기록에서는 바뀌는 것이 없습니다(KillDeathRecord.cs:94-106). 다만 "끝나기 전에 다음 시도" 경고(234-235)는 첫 시도를 구분해야 하므로 bool 하나는 남습니다.
- 무작위 시드 호출 순서도 같습니다. 지금 `spawner.Restart()` 안에서 부르던 `Random.Range`를 한 번 먼저 부를 뿐이고, 그 사이에 다른 `Random` 호출은 없습니다.
- 이렇게 하면 S-704 해금이나 새 HUD처럼 시도마다 되돌릴 것이 늘어도 한 곳만 고치면 됩니다.

덧붙여 ObstacleSpawner.cs:108은 CoopController에 이름 있는 속성(예: `HasStartFailed`)을 두면 스포너가 `OnlineRole`을 몰라도 됩니다.

**결과 예상.**
- 역할 분기가 26개에서 15개로 줄어듭니다: CoopController 15 → 9, StageController 10 → 6, ObstacleSpawner 1 → 0.
- 남는 분기는 출발 대기, 입력 모델, 판정 주체, 재시도, Apply 가드입니다. 이들은 실제로 동작이 다른 정책이고, 모두 메서드 진입부에 모입니다.

**이득.** 핵심 클래스에서 온라인 개념이 줄고, 남은 분기는 "이 역할은 이 경로를 쓰지 않는다"는 진입 검사만 남습니다. 테스트 전용 null 경로가 사라집니다.

**위험과 재검증 범위.**
- (a)(b)(d)는 호스트의 레일 알림, 스테이지 이벤트, 시도 시작을 건드리고, (c)는 게스트 입력과 호스트 재시도 경로를 바꿉니다. 2PC 자동 테스트 전 시나리오의 STATE 일치 확인이 필요합니다.
- EditMode·PlayMode 전체 스위트를 돌리고, 테스트 수정은 `AttachNetwork` 호출 18곳과 로컬 기록 이벤트 단언 하나입니다.
- 씬·프리팹: 직렬화 필드 이름은 바뀌지 않습니다. `hostLanes`·`publishedLanes`·`network`·`onlineAttemptCount`는 모두 직렬화되지 않는 private 필드입니다. 바뀌는 메서드는 UnityEvent 바인딩 대상이 아닙니다(씬의 `m_MethodName` 목록은 `StartGame`·`InviteFriends`·`CreateLobby`·UI 핸들러뿐입니다).
- (d)의 로컬 경로는 다른 리뷰어(로컬 구조)의 결론과 맞춥니다.
- F1과 같은 브랜치에 묶기를 권합니다.

### F3. 게스트 입력 분류가 CoopInputTimeline의 float 경계 계산을 복제합니다 (우선순위 중간, 확신도 높음)

**위치.** OnlineStageRules.cs:120-130, CoopController.cs:257-268, CoopInputTimeline.cs:33-56. 관련: CoopController.cs:249와 OnlineStageRules.cs:109-112, InGameMessage.cs:77과 CoopController.cs:265.

**근거.** `CoopInputTimeline.Receive`는 bool만 돌려줍니다. 그래서 `ClassifyGuestInput`이 제때·늦음을 `(float)(pressedTime + transmissionMarginSeconds)`와 `arrivalTime > dueTime`으로 다시 계산합니다. 이 식은 CoopInputTimeline.cs:44-46과 똑같습니다. 주석(OnlineStageRules.cs:121-122)이 "경계는 Receive와 같게"라고 적어 두 식을 맞추는 일을 사람에게 맡깁니다. 프로젝트가 의도한 동작이라고 밝힌 float 경계가 두 곳에 있는 셈입니다. 비슷한 중복이 두 가지 더 있습니다.
- 누른 시각을 도착 시각으로 자르는 규칙이 호스트 자기 입력에서는 인라인 `Math.Min`(249)으로, 게스트 입력에서는 `ClampPressedTime`(260)으로 따로 적혀 있습니다.
- `Math.Sign(move)`를 메시지 생성(InGameMessage.cs:77)과 수신(CoopController.cs:265)에서 두 번 합니다.

**제안.** `Receive`가 판정 결과를 돌려주게 합니다: `public InputArrival Receive(...)`, `enum InputArrival { OnTime, Late, Dropped }`. 이미 있는 분기에서 값을 반환하면 됩니다. `ReceiveGuestInput`은 이 결과를 `GuestInputOutcome`으로 옮기기만 합니다(또는 `GuestInputOutcome`을 `InputArrival?`로 바꾸고 null을 Ignored로 봅니다). `ClassifyGuestInput`은 지웁니다. 호스트 자기 입력도 `ClampPressedTime`을 씁니다.

**동작 보존 근거.** 같은 float 식을 한 번만 계산하고 그 결과를 돌려주므로 분류가 비트 단위로 같습니다. `Receive`의 다른 호출부(CoopController.cs:249, 334)는 반환값을 쓰지 않습니다. `GuestInputOutcome`은 로그(InGameNetwork.cs:301)에만 쓰입니다.

**이득.** 의도된 float 경계가 한 곳에만 있게 됩니다. `CoopInputTimelineTests`의 `IsTrue/IsFalse` 단언 4곳(299, 312, 325, 371)이 "제때·늦음·버림"을 직접 확인하는 더 강한 단언이 됩니다.

**위험과 재검증 범위.** EditMode(`CoopInputTimelineTests`, `OnlineStageRulesTests.GuestInput_GoesThroughTimeline_WithHostMargin` 이동)와 PlayMode(CoopControllerTests.cs:194-225)로 충분합니다. 결과는 로그에만 쓰이므로 2PC는 필요 없습니다. D-024가 요구한 늦은 반영·폐기 로그 문구도 그대로입니다. `CoopInputTimeline`은 로컬 리뷰어 영역이지만 바뀌는 것은 반환 타입 하나입니다. 씬 영향은 없습니다.

### F4. OnlineStageRules.cs는 이름과 내용이 맞지 않는 잡동사니 파일입니다 (우선순위 중간-낮음, 확신도: 진단 높음 / 목적지 중간)

**위치.** OnlineStageRules.cs 전체(183줄).

**근거.** 한 파일에 enum 3개(`OnlineRole` 4-13, `StageSyncKind` 16-21, `GuestInputOutcome` 24-37), 구조체 `LaneSnapshot`(137-183), 정적 함수 11개가 있습니다. 함수를 쓰는 곳도 넷으로 갈립니다.
- InGameNetwork: `StartTimeFrom` 223, `SeedFor` 224, `ShouldWarnGuestNotReady` 213
- CoopController: `AcceptsInput` 239·262, `DistanceAt` 135, `ClampPressedTime` 260, `ExtraDelay` 261, `ClassifyGuestInput` 267
- ObstacleSpawner: `CycleSpawnTime` 207, `CycleSpawnZ` 249
- StageController: `ClearsOnDisconnect` 296

클래스 주석부터 "로컬도 같은 계산을 쓴다"(40)고 적혀 있습니다. `DistanceAt`·`CycleSpawnTime`·`CycleSpawnZ`·`AcceptsInput`은 로컬 플레이의 전진·장애물 규칙이기도 합니다. `ClearsOnDisconnect`(101-104)는 `state == StageState.Clearing`, `StartTimeFrom`(51-54)은 `now + 1` 한 줄이고, 둘 다 호출부가 하나뿐인 이름 붙인 래퍼입니다. `LaneSnapshot`은 레일 값인데(CoopController·코덱·AutoTestRunner가 씀) 이 파일에 있습니다. `OnlineRole`은 `StageScreenRules`·`LobbyReturnRules`·AutoTestRunner를 포함해 8개 파일이 씁니다.

**문제.** "레일 스냅샷 정의"나 "장애물 생성 위치 공식"을 찾는 사람은 이 파일을 떠올릴 수 없습니다. AGENTS.md 규칙을 맞추느라 호출부마다 한 줄 함수를 떼어 모아 둔 결과여서, 묶는 기준이 '순수하다' 하나뿐입니다.

**제안(대상 형태).** 다음처럼 나누면 OnlineStageRules.cs 파일 자체가 사라집니다.
- `LaneSnapshot` → LaneSnapshot.cs. `OnlineRole` → OnlineRole.cs. `StageSyncKind` → InGameMessage.cs(와이어 enum이므로 메시지 옆).
- `StartTimeFrom`·`SeedFor`·`ShouldWarnGuestNotReady`·상수 두 개 → F1의 `InGameSession`.
- `ClampPressedTime`·`ExtraDelay`·`GuestInputOutcome` → 게스트 입력 규칙으로 CoopInputTimeline 옆에 둡니다. `ClassifyGuestInput`은 F3에서 사라집니다.
- `DistanceAt`·`CycleSpawnTime`·`CycleSpawnZ`·`AcceptsInput` → 스테이지 시계 규칙(이름 예: `StageTiming`). 로컬 구조 리뷰어의 시계 정리와 맞춥니다.
- `ClearsOnDisconnect` → `StageController.OnPeerDisconnected`에 D-024 주석과 함께 인라인합니다.

**동작 보존 근거.** 타입과 정적 함수의 파일 이동, 이름 변경뿐입니다. 모두 MonoBehaviour·ScriptableObject가 아니고 `[Serializable]`도 아니므로 GUID나 직렬화에 영향이 없습니다. `StageSyncKind`의 바이트 값(1~3)은 와이어 형식이므로 그대로 둡니다.

**이득.** 개념별로 찾을 수 있는 파일 구조가 되고, 호출부가 하나뿐인 래퍼 두 개가 사라집니다.

**위험과 재검증 범위.** 컴파일과 EditMode·PlayMode 전체 스위트로 충분하고, 2PC는 필요 없습니다. `OnlineStageRulesTests`를 나눠야 합니다. F1·F3과 같이 하면 파일 이동이 한 번에 끝납니다.

### F5. 대기방 복귀 상태가 MonoBehaviour 필드 5개에 흩어져 있고, 인게임 진입과 퇴장의 소유가 둘로 나뉘어 있습니다 (우선순위 낮음, 확신도 중간)

**위치.** InGameSceneFlow.cs:18, 30-35, 53-63, 113-119, 186-194, 200-224, 232-238 / LobbyReturnRules.cs:14-23, 30-43, 59-62 / SteamLobby.cs:286-300, 787-804.

**근거.**
- 복귀 상태 `returnRequested`·`disconnectedAt`·`disconnectedRole`·`retryAt`·`returning`(31-35)을 `ResetReturnState`(113-119)로 손으로 초기화합니다. `LobbyReturnRules`에는 상태 없는 판단(`IsReturnDue`, `DisconnectNotice`)만 빠져 있습니다. 1초 뒤 다시 내리기(18, 59-62), 끊김을 한 번만 기록하기(188), 복귀 중 로그 생략(192)에는 테스트가 없습니다.
- `IsDisconnectReturnDue`(14-17)는 `IsReturnDue` 안에서만 쓰이는 래퍼입니다. `ShowsWaitingRoom`(59-62)은 UI_LobbyCanvas.cs:99 전용이어서, 로비 UI 규칙이 복귀 규칙 파일에 들어가 있습니다.
- 진입(준비 확인 + NGO `LoadScene`)은 SteamLobby가, 퇴장(준비 해제 + NGO `UnloadScene`)은 InGameSceneFlow가 맡습니다. 씬 이름 상수는 InGameSceneFlow(15)에 있고 SteamLobby(292)와 AutoTestRunner(24)가 가져다 씁니다.
- 같은 플레이어 집합을 두 방식으로 셉니다. "모두 준비됐나"는 `ConnectedClientsList`의 `PlayerObject`로 세고(SteamLobby.cs:789-801), "모두 준비 해제"는 `SpawnedObjectsList`를 훑어 `LobbyPlayer`를 찾습니다(InGameSceneFlow.cs:234-237).

**제안.**
(1) 순수 클래스 `LobbyReturnState`를 둡니다.

```csharp
public sealed class LobbyReturnState
{
    public void RequestReturn();
    public bool MarkDisconnected(OnlineRole role, double now); // 처음일 때만 true
    public bool ShouldBeginReturn(double now);                 // !returning && (요청 || 끊김+3초) && 재시도 시각 지남
    public void OnReturnStarted();
    public void OnReturnFailed(double now);                    // now + 1초 뒤 다시
    public bool IsDisconnected { get; }
    public LobbyFailure? NoticeOnUnload(bool hostStillRunning);
}
```

InGameSceneFlow는 씬이 뜨고 내려갈 때 `returnState = new LobbyReturnState()`로 초기화합니다. `ResetReturnState`는 지우고, Update 본문은 4줄로 줄어듭니다. `LobbyReturnRules`에는 `IsPeerGoneOnLoad`만 남고, `ShowsWaitingRoom`은 UI 쪽 규칙으로 옮깁니다.

(2) 선택: InGameSceneFlow에 `public bool TryLoadInGame()`(NGO `LoadScene`과 결과 로그)을 두고, `SteamLobby.StartGame`은 준비 확인 뒤 이 메서드에 맡깁니다. UnityEvent 바인딩(LobbyScene.unity:2251-2253, 대상 `SteamLobby.StartGame`)과 AutoTestRunner 호출(AutoTestRunner.cs:178)은 그대로 둡니다. 준비 집합 순회는 `LobbyPlayer`의 정적 도우미 하나로 맞춥니다.

**동작 보존 근거.** 판단식, 상수(3초, 1초), 호출 순서를 그대로 옮깁니다. NGO 호출(`UnloadScene`/`UnloadSceneAsync`, `OnUnload` 구독, `FreezeInGame` 순서)은 바뀌지 않으므로 "인게임 루트를 먼저 끈다", "isLoaded는 바로 false, sceneUnloaded는 나중"이라는 위험과 관계없습니다.

**이득.** 재시도 간격, 중복 끊김 처리, 팝업 선택이 EditMode 테스트 범위로 들어옵니다. 필드 5개가 1개로 줄고, 875줄짜리 SteamLobby(다른 리뷰어 소유)에서 인게임 씬 지식이 빠집니다. 이득이 크지 않아 우선순위를 낮게 둡니다.

**위험과 재검증 범위.** PlayMode `InGameSceneFlowTests` 3개를 돌리고 `LobbyReturnRulesTests`를 옮깁니다. NGO 호출이 그대로여서 2PC가 꼭 필요하지는 않지만, F1·F2의 2PC 회차에 S-702 수동 절차(Esc 복귀, 끊김 3초)를 같이 돌리기를 권합니다. 씬: InGameSceneFlow 직렬화 필드(LobbyScene.unity:2633-2638)는 그대로입니다. (2)를 하면 SteamLobby가 같은 GameObject의 InGameSceneFlow를 `GetComponent`로 얻으면 되므로 씬 수정은 필요 없습니다.

### F6. "끊김"을 세 플래그가 따로 들고 있고, LobbyScene 흐름이 인게임 스테이지를 직접 멈춥니다 (우선순위 낮음, 확신도 중간-낮음)

**위치.** InGameNetwork.cs:27, 352-360 / StageController.cs:50, 289-307 / InGameSceneFlow.cs:32-33, 77-89, 181-194.

**근거.**
- "상대가 없다"는 사실을 세 플래그가 따로 들고 있습니다: `InGameNetwork.disconnected`, `StageController.connectionLost`, `InGameSceneFlow.disconnectedAt`.
- `StageController.OnPeerDisconnected`는 `InGameNetwork.HandleDisconnect`(358)와 `InGameSceneFlow.OnSceneLoaded`(87) 두 곳에서 불립니다. 뒤의 경우는 LobbyScene 쪽 흐름이 인게임 컴포넌트를 직접 멈추는 계층 누수입니다.
- 로드 중 끊김 가운데 호스트 경우(NGO는 실행 중, 접속자 1명)에는 `connectionLost`와 `disconnectedAt`은 서지만 `InGameNetwork.disconnected`는 false로 남습니다. 그 InGameNetwork는 `ClockReady`를 계속 기다리고 10초 경고 조건을 계속 확인합니다. 3초 뒤 씬이 내려가므로 실제로 드러나지는 않습니다.

**제안.** InGameNetwork에 `public void ReportPeerGoneOnLoad()`를 두고 한 번만 처리하는 `HandleDisconnect`를 공개합니다(F1을 하면 `session.MarkDisconnected`가 주인). `InGameSceneFlow.OnSceneLoaded`는 상대가 없으면 이 메서드를 부릅니다. 흐름은 이미 `AttachInGame`에서 `Disconnected`를 구독했으므로(133) 이벤트를 거쳐 `MarkDisconnected`로 이어집니다. 흐름의 `stage.OnPeerDisconnected()` 호출과 `network != null ? network.Role : Local` 분기가 사라집니다. 다만 `network.IsDisconnected`가 이미 true인 경우의 `MarkDisconnected`는 남겨야 합니다(이벤트가 다시 오지 않기 때문입니다).

**동작 보존 근거.**
- `HandleDisconnect`는 이미 한 번만 처리합니다(354). 호출 순서(스테이지 멈춤 → `Disconnected` → `MarkDisconnected`)는 지금 흐름 코드(87 → 88)와 같습니다.
- NGO가 멈춰 InGameNetwork가 Local로 꺼진 경우에도 `HandleDisconnect`는 일반 메서드라 부를 수 있습니다. 역할이 Local이므로 팝업 선택(`DisconnectNotice(Local)`)도 같습니다.
- 달라지는 것은 비STATE 로그 `[NET] 상대와 연결이 끊겼습니다` 한 줄이 늘어나는 것뿐입니다.

**이득.** 끊김의 주인이 하나가 되고 계층 누수 하나가 사라집니다. 이득은 작습니다.

**위험과 재검증 범위.** 로드 중 끊김은 2PC로 재현하기 어렵습니다. PlayMode 테스트도 NetworkManager 없이 돌아 이 경로를 타지 않습니다(InGameSceneFlow.cs:79-80). 그래서 단독으로는 권하지 않고, F1과 함께 할 때만 권합니다.

## 4. 검토했지만 제안하지 않는 것

- **모드·드라이버 추상화.** F2에서 설명했듯 축이 역할과 엇갈려, 복잡도를 줄이지 못하고 옮기기만 합니다. 축을 없애는 (a)~(d)가 낫습니다.
- **InGameMessage와 코덱.** 메시지는 8종입니다. 필드 11개짜리 읽기 전용 구조체를 private 생성자와 팩토리로만 만들고, 코덱의 Write/TryRead가 대칭이며 검증도 하고, EditMode 테스트가 191줄 있습니다. 규모에 맞습니다.
  - 대안 중 RPC·NetworkVariable은 인게임 씬에 NetworkObject가 있어야 하는데, 이는 금지된 구조입니다(InGameSceneSetupTests가 강제). 그래서 이름 있는 메시지가 맞는 선택입니다.
  - 종류별 구조체로 나누면 타입 8개와 디스패치 계층이 늘 뿐 단순해지지 않습니다. 와이어 형식도 고정이므로 코덱은 그대로 두는 것이 맞습니다.
  - 작은 지적 하나: `PatternOrder`의 와이어 값(InGameMessage.cs:127, 196-198)이 MonoBehaviour 안 enum의 선언 순서(ObstacleSpawner.cs:15-22, 암묵적 0/1)에 기대고 있습니다. 이 값은 InGameScene YAML에도 정수로 저장됩니다. `Fixed = 0, Random = 1`처럼 명시하면 두 계약이 고정되고 동작은 바뀌지 않습니다.
- **HostClockEstimator와 `Now`.** 순수 클래스이고 테스트가 있습니다. `HostTimeAt`이 읽을 때마다 상태를 바꾸므로 InGameNetwork의 프레임 캐시(63-77)가 꼭 필요하고, 실제로 그렇게 되어 있습니다. 이대로 좋습니다.
- **InGameNetwork를 여러 MonoBehaviour로 나누기.** 392줄이므로 크기 문제가 아닙니다. 컴포넌트를 늘리면 Awake 순서 문제만 늘어납니다. 맞는 분해는 F1처럼 상태를 순수 클래스로 빼는 것입니다.
- **자동 테스트 정적 지정(`SetPatternOverrideForNextInGame`, InGameNetwork.cs:43-45, 122-125, 164-172).** 운영 코드 안의 테스트 이음새입니다. AutoTestRunner의 `sceneLoaded`(Awake 뒤, NGO 메시지 처리 전)에서 인스턴스에 넣는 방법도 있지만, 이득에 비해 2PC 비용이 커서 그대로 두기를 권합니다.
- **`CoopController.transmissionMarginSeconds`.** 브리프의 "지금 쓰이지 않는다"는 설명과 달리, 이 값은 S-402부터 호스트 경로에서 쓰입니다(CoopController.cs:250, 261, 266-267). 테스트에서만 쓰이는 것은 공개 getter `TransmissionMarginSeconds`·`LateInputLimitSeconds`(76, 79)입니다(CoopControllerValidationTests.cs:49-50, AutoTestScenarioPlaybackTests.cs:339-340). 로컬 컨트롤러에 온라인 조정값을 두는 배치는 D-022의 사용자 결정이고 툴팁에도 적혀 있으므로 구조 문제로 삼지 않습니다. 최종값 조정(D-024)은 Inspector 값만 바꾸면 됩니다.
- **InGameSceneFlow의 컴포넌트 찾기(121-142).** Additive 씬의 루트를 `GetComponentInChildren`으로 훑는 방식입니다. 정적 등록소 같은 대안은 전역 상태를 늘리므로 지금 방식이 낫습니다.

## 5. 권장 순서

1. F3과 F4(타입·파일 이동)를 먼저 합니다. EditMode·PlayMode만으로 끝나고 2PC가 필요 없습니다.
2. F1 + F2 (+F6)를 chore 브랜치 하나로 묶습니다. 다음 온라인 SPEC(S-707 등) 직전이나 그 항목과 함께 2PC 전 시나리오를 한 번 돌립니다.
3. F5는 선택입니다. F5를 하면 2PC 회차에 S-702 수동 절차를 함께 돌립니다.

## 6. 의심 버그

**로드 중 NGO가 멈추면, 멈춘 `Connection lost` 화면에서 장애물이 계속 생깁니다 (확신도 중간, 영향: 화면만).**

위치: InGameSceneFlow.cs:77-89, StageController.cs:300-304, ObstacleSpawner.cs:98-116, 177-198, 227-238.

근거:
1. Unity는 `sceneLoaded`를 씬 오브젝트의 Awake·OnEnable 뒤, Start 전에 부릅니다.
2. 인게임 씬을 불러오는 동안 NGO가 멈추면 `InGameNetwork.DetectRole`이 Local을 돌려줍니다(97). 그래서 CoopController는 로컬처럼 Awake에서 출발 시각을 잡습니다(165).
3. 이어서 `sceneLoaded`에서 흐름이 `stage.OnPeerDisconnected()`를 부르고, 이 메서드가 `obstacleSpawner.StopSpawning()`으로 `spawning = false`를 만듭니다(StageController.cs:303).
4. 그 뒤에 `ObstacleSpawner.Start`가 돌면서 `BeginAttempt`가 `spawning = true`로 되돌리고 바로 `SpawnDueCycles`를 부릅니다(ObstacleSpawner.cs:115, 197-198).
5. `TryGetAttemptClock`은 로컬 시계와 이미 잡힌 출발 시각으로 true를 돌려줍니다(229-238). 그래서 3초 동안 사이클 간격마다 장애물이 생깁니다.

판정에는 영향이 없습니다. 충돌은 `connectionLost`로 무시되고(StageController.cs:381) 플레이어는 멈춰 있습니다. 화면에서만 D-024의 "그 자리에서 … 장애물 생성을 멈춘다"와 어긋납니다. 같은 경로라도 호스트 경우(NGO 실행 중, 접속자 1명)는 출발 시각이 없어 장애물을 만들지 않으므로 해당하지 않습니다. `InGameSceneFlowTests`는 NetworkManager 없이 돌아 79-80에서 반환하므로 이 경로를 확인하지 않습니다.

수정 방향(SPEC 항목 제안 대상): 스포너가 Start 전에 받은 멈춤을 존중하게 합니다. 예를 들어 `StopSpawning`이 Start 전에 불렸으면 `canSpawn`만 세우고 `spawning`은 세우지 않습니다. 또는 흐름의 로드 중 끊김 처리를 Start 뒤로 미룹니다.
