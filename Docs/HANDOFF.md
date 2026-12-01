# HANDOFF — 현재 상태

세션이나 컨텍스트가 초기화되어도 작업을 이어가기 위한 스냅샷이다. 매번 덮어쓰며, 이력은 SPEC 결과 필드와 git이 맡는다. 갱신 규칙은 `AGENTS.md`의 'HANDOFF 갱신'을 따른다.

**마지막 갱신:** 2026-12-01

## 1. 현재 목표와 최신 요청

- 목표: MVP 완료 (D-007) 뒤 로컬 플레이 다듬기 우선(D-011). Steam·2PC 항목은 환경이 준비되면 `낮음` 묶음으로 진행.
- MVP 체크리스트(SPEC): S-101(PR #9)·S-301(PR #10)·S-103(PR #11)·S-203(PR #12)·S-302(PR #13)·S-304(PR #14) 모두 완료. **MVP 완료 (2026-11-23).** 사용자 전체 플레이 8항목 통과.
- 우선순위(D-011, PR #17): 높음 S-502 → S-602(→ S-306 → S-603 추가), 보통 S-201 → S-202(D-018), 낮음 S-401 [수동] → S-403 → S-701 → S-402(S-501 합침, D-024) → S-601 → S-702 → S-703 → S-704. 상태 `수동 대기` 있음.
- 최신 요청: S-702 인게임과 대기방 사이 흐름, 연결 종료 처리(S-706 합침) 승인·병합(PR #44, 2026-12-01). 착수 전 완료 기준을 승인받고 D-027(호스트 R 유지 + Esc 대기방 복귀, 복귀 뒤 준비 해제, 끊김은 3초 뒤 자동 이동 + 팝업, S-706 합침)을 docs PR #43으로 병합했다. 리뷰 미수정 2건은 사용자 요청으로 S-707(인게임 중 새 참가 막기)·S-802(자동 테스트 마지막 시도 클리어 확정 중 끊김) `후보`로 추가했다. 이 PC(데스크톱, Steam `혁건`)가 호스트 A, 사용자 노트북(Steam `Konyaku`)이 게스트 B다. 다음은 `낮음` 묶음의 S-703(`후보`, 완료 기준 승인 필요).
- 사용자 질문(2026-12-01): B에서 Smart App Control(SAC)을 켜도 빌드를 자동 테스트할 방법. 지금 B는 SAC를 껐다(`VerifiedAndReputablePolicyState=0`). 답변 요지: SAC는 서명 없는 코드를 막으므로, 켠 채로 돌리려면 빌드의 exe·DLL 전부를 Microsoft 신뢰 루트 CA 인증서나 Microsoft Artifact Signing(구 Trusted Signing, 유료)으로 서명해야 한다(자체 서명 불가, 서명해도 평판 때문에 막혔다는 보고가 있음). 최신 Windows 11(24H2/25H2 누적 업데이트)은 재설치 없이 SAC를 다시 켤 수 있다고 보도되어, 테스트 동안만 끄는 방법도 있다. Steam으로 배포해도 SAC 검사는 피할 수 없다(SmartScreen 경고만 덜어 줌). 사용자 요청으로 새 섹션 M9 출시 준비에 S-901(출시 빌드 코드 서명과 SAC 실행 확인) `후보`를 추가했다. 개발 중에는 B의 SAC를 꺼 둔다.
- 사용자 선호: 모든 답을 한국어로 쓴다(2026-12-01 다시 요청).
- 2PC 자동 검증(S-801): 2PC [수동] 항목은 `Docs/TwoPC_AutoTest.md` 절차로 A·B 세션이 메시지(`BUILD`·`READY`·`RUN`·`STARTED`·`RESULT`)를 주고받으며 진행한다. A가 개발 빌드(`--options '["Development"]'`)를 만들면 `AutoTest/*.json`이 exe 옆에 복사된다. B 세션은 `ListAgents`에 `S-801 2PC 자동 테스트`(Remote Control)로 보이고, 답장은 받은 메시지의 `from`(bridge 주소)으로 보낸다. B 노트북에는 Drive 데스크톱이 없어 사용자가 Drive 웹에서 zip을 받는다. B에서 Windows 스마트 앱 컨트롤이 웹에서 받은 exe를 막아, 사용자 승인으로 B 세션이 빌드 폴더의 인터넷 표시(Zone.Identifier)를 지운 뒤 실행했다(S-402). S-702 r2부터는 인터넷 표시를 지워도 막혀 B 사용자가 SAC를 껐다. 호스트는 먼저 켜도 된다(게스트를 180초 기다림). 끊김 확인은 창 닫기(`CloseMainWindow`)로 하고, 캡처는 끊김 줄을 본 뒤 0.5~1초 뒤에 찍는다. 비교기는 A 에디터에서 `unity command script eval --code 'AutoTestLogComparer.CompareFiles(@"host", @"guest")'`. 실행 명령은 메시지로 정확히 보낸다.
- 2PC 수동 검증 방식(사용자와 합의): A는 AI가 빌드 실행(인자 포함)·`Player.log` 판정·PowerShell 화면 캡처(`System.Drawing` `CopyFromScreen`, 절반 크기로 저장)를 맡고, 사용자는 A 화면 클릭과 B 실행·수락·B 로그 확인을 맡는다. 잠깐 보이는 상태 줄은 1~2초 간격 캡처 루프를 백그라운드로 돌려 잡고, 대기 시간은 `Player.log`를 0.2초 간격으로 읽어 줄이 찍힌 시각으로 잰다(로그에 시각이 없다). 주의(S-702): 백그라운드 감시 명령이 시스템 메모리 부족으로 강제 종료된 적이 있어 포그라운드로 짧게 돌렸다. A 주 모니터에 다른 전체 화면 창이 있으면 `CopyFromScreen` 캡처가 검게 나온다(B 세션은 게임 창만 `PrintWindow`로 찍었다). PowerShell 5.1은 BOM 없는 .ps1의 한글 문자열을 깨뜨리므로 임시 스크립트에는 한글 리터럴을 쓰지 않는다. 빌드 폴더에는 `steam_appid.txt`(480)가 자동으로 들어가지 않으므로 프로젝트 루트의 것을 exe 옆에 복사한다. 빌드에는 UI 원격 조작 기능(Pipeline runtime)이 없다. 노트북에 넘길 멀티 테스트 빌드는 요청할 때마다 zip(README.md 포함, `_BurstDebugInformation_DoNotShip` 제외)으로 만들어 `G:\내 드라이브\CoopGameTest`(Google Drive 데스크톱 동기화 폴더)에 복사하고, 이전 빌드 zip은 지운다(Drive 휴지통). Drive 커넥터는 업로드 한도 10MB라 쓰지 않는다. 실행 인자는 대소문자를 구분하고, PowerShell에서는 `.\3RailCoop.exe`로 실행한다.
- 사용자가 정한 MVP 값: 이동 쿨타임 기본 0.2초(Inspector 조절), 재시도 키 R, 테스트 스테이지는 난이도 1 핵심 패턴 4개(12→12, 23→23, 1→3→1→3→13→2, 13→2→13→2→13→2, 사이에 빈 사이클, 약 30초). 목표 거리는 마지막 장애물 직후, 속도 5, 사이클 간격 1초.
- 유지되는 요청: 사용자의 명시적인 요청이 모든 규칙보다 우선한다.

## 2. 진행 중인 SPEC 항목

- 진행 중 항목 없음. `수동 대기` 항목 없음.
- 참고: Input System이 Game 뷰 포커스를 요구해, 에디터가 뒤에 있으면 `runtime simulate_key` 입력이 무시된다. Git Bash에서 `/Player1` 같은 hierarchy 경로는 `MSYS_NO_PATHCONV=1`로 전달한다.

## 3. 완료한 작업과 검증 결과

- PR #4~#6 (squash): 문서 체계 스캐폴드(D-001~D-006), S-000 테스트 기반, `com.unity.pipeline` 1.0.1, 미커밋 기존 작업 커밋, 관련 없는 파일 삭제. 세부는 SPEC 결과 필드와 PR 본문.
- PR #7·#8: SPEC 착수 순서 승인, MVP 재정의(D-007)와 MVP 체크리스트.
- PR #9: S-101 검증. 시작 레일 Player1 1번·Player2 3번.
- PR #10: S-301. 사이클 해석·검증을 순수 C# `ObstacleCycle`로 분리, 전 레일 차단 거부. EditMode 21/21, PlayMode 3/3.
- PR #11: S-103. 레일 위치·이동 쿨타임을 순수 C# `LaneMovement`로 분리, `PlayerController.moveCooldownSeconds` 기본 0.2초. EditMode 30/30, PlayMode 3/3. 조작감 [수동] 확인은 S-304에서.
- PR #12: S-203. 합체·분리 순수 C# `CoopLanes`(레일 1~3), 씬에 하나인 `CoopController`가 두 플레이어 입력·전진 속도·위치를 맡음(`PlayerController` 삭제). 카메라는 `forwardSource`로 같은 속도. EditMode 46/46, PlayMode 6/6. 가정: 합체 프레임 분리 입력·분리 프레임 이동 입력은 버림(O-09), 한 기기 Space는 두 플레이어 분리 입력.
- PR #13: S-302. 상태 전이 순수 C# `StageRun`, `StageController`(충돌 게임 오버, 실제 전진 거리로 클리어, R 재시도, uGUI+TMP 영문 메시지). 충돌은 플레이어 트리거·kinematic Rigidbody·`PlayerHitbox`와 프리팹 `Obstacle` 표시. 목표 거리 기본 100. EditMode 57/57, PlayMode 12/12.
- PR #14: S-304. 테스트 스테이지 D-008(난이도 1 핵심 패턴 4개 고정 순서, 사이 빈 사이클 3개, 28사이클, 속도 5, 간격 1초, 목표 거리 155), 임시 레일 z=-5~185, 패턴 에셋 유효성 EditMode 테스트. EditMode 63/63, PlayMode 12/12. S-303(설정 오류 시 빈 스테이지 진행 방지) `후보` 추가.
- PR #15: S-303. 사용자가 기준을 '스테이지 미시작'에서 '유효한 패턴으로 무작위 대체'로 변경(D-009). 순수 C# `ObstaclePatternResolver`, `ObstacleSpawner`가 시도마다 대체·오류 로그, 대체 불가·프리팹/전진 기준 누락 시 로그 후 장애물 없이 진행. EditMode 70/70, PlayMode 18/18.
- PR #16: D-010(Steam 미실행 시 Create Room에서 자동 실행·30초 대기·자동 진행, 로비 실패 영문 오류 팝업), S-403 `대기` 추가.
- PR #17: D-011 우선순위 3단계·`수동 대기` 상태(AGENTS.md 반영), S-501·S-601을 동기화만 남기고 로컬 부분 S-502·S-602(`후보`) 분리.
- PR #18: S-401 자동 부분. EditMode `LobbySceneSetupTests` 3개, 회귀 91/91(EditMode 73, PlayMode 18). 상태 `수동 대기`.
- PR #19: D-012(스테이지를 패턴 개수 N과 난이도별 비율로 무작위 구성, 고정 순서 모드 병행, 난이도 1·2 패턴 에셋), S-502 `대기`.
- PR #20: D-013(비율을 준 난이도에 유효한 패턴이 없으면 그 개수를 남은 난이도에 비율대로 재분배).
- PR #22: D-014(지나간 장애물 Destroy 정리, 생성·삭제를 한 곳으로 모아 풀링 전환 여지), O-10(풀링 전환 기준 미결), S-305 `대기` 추가.
- PR #23: S-305. 순수 C# `ObstacleDespawn.IsPassed`, `ObstacleSpawner.despawnDistanceBehind`(기본 6, 카메라가 플레이어보다 뒤에 있는 거리). `Update`가 생성 순서 목록 앞에서부터 지나간 장애물을 지움. 생성·삭제는 `SpawnObstacle`·`DespawnObstacle`만 거침(풀링 전환 지점). EditMode 128/128, PlayMode 30/30. 수동 통과.
- PR #25: S-602. 순수 C# `KillDeathRecord`(사망·암살, D-015·D-016)·`StageProgress`(진행 바), `CoopStepResult`, `StageRun.CountsAsDeath`(게임 오버 물리 단계 사망 판정), 상단 P1·P2 기록과 진행 바. 씬 패턴 순서는 사용자 요청으로 Random이 기본. EditMode 168/168, PlayMode 36/36. 수동 통과.
- PR #27: S-306. `StageRun.Clearing`(클리어 확정, 화면 표시 전)·`ShowClear()`, 순수 C# `StageClearTiming`(마지막 장애물 사이클 생성 여부·남은 장애물 0), `ObstacleSpawner.HasSpawnedLastObstacle`·`HasDespawnedLastObstacle`(`UsesAutoClearDistance` 삭제). 두 모드 모두 마지막 장애물 Z + `clearMarginAfterLastObstacle`에서 판정하고, 마지막 장애물 사이클이 지워지면 `CLEAR`를 띄운다. `targetDistance`는 설정 오류(스포너 없음·비활성·장애물 없음)일 때만 쓴다. EditMode 177/177, PlayMode 39/39. 수동 통과. 리뷰 pre_existing(비활성 스포너 재시도 시 이전 시도 인덱스 잔존)은 사용자가 SPEC에 추가하지 않기로 했다.
- PR #28: D-018(고정 틱 대신 타임라인 판정과 합체 확인 시간 w 0.1초, 로컬 L 0, 온라인 L 0.06초·늦은 입력 한도 0.1초, 쿨타임 반영 순간 검사, 같은 순간 충돌 먼저)·D-019(분리한 플레이어는 먼저 누른 한 명). Game_Design §3·§4·§9 틱 문구 수정, S-201·S-202 재작성 `대기`, S-102 삭제, S-402 메모. 문서만 변경.
- PR #29: S-201. `CoopLanes.Step(시각, 그 시각의 CoopInput 목록, 쿨타임, w)`가 같은 시각 입력을 모두 반영한 뒤 판정한다. 상대 레일에 들어가면 `mergeConfirmTime`(들어간 시각 + w, float 필드에 저장해 경계 정밀도 문제 방지)에 합체를 확정하고, 그 전에 상대가 떠나면 취소한다. 확인 중 분리는 무시하고, 확정 시각과 같은 시각 입력은 합체 뒤에 반영한다. 들어간 플레이어는 확인 중 이동 불가(D-020). 알 수 없는 플레이어 번호는 예외. `CoopController`: `mergeConfirmSeconds`(0.1), 키 입력에 프레임 시각을 붙여 매 프레임 `Step`, 이동 쿨타임 < w이면 `OnValidate` 경고. `KillDeathRecord`는 로직 그대로(같은 시각 두 분리 = 분리한 플레이어 없음). EditMode 211/211, PlayMode 41/41. 수동 5단계 통과. 보고만 한 리뷰 지적: 프레임 하나가 w보다 길면 떠나는 입력이 합체 뒤 시각이 된다(프레임 시각 기준).
- PR #30: D-021(분리 방향을 1P·2P 라벨과 합체 Material로 보여 준다, Game_Design §4 분리·§6·§9 수정), S-603 `대기`. 문서만 변경.
- PR #31: S-603. `CoopLanes.TryGetSplitLanes`(실제 분리와 같은 `GetSplitDestinations`), `CoopController.IsMerged`·`TryGetSplitLanes`, 새 `CoopPlayerVisuals`(씬 `PlayerVisuals`, LateUpdate에서 라벨 위치·카메라 방향·합체 확정 뒤 Material). 합체 Material은 URP Lit + 4×1 텍스처(`Assets/Materials/MergedPlayer1Left`·`MergedPlayer2Left`, 캡슐 UV u=0.5가 -X). 라벨은 TextMeshPro(Maplestory Bold SDF), 높이 1.6·벌림 0.5·크기 6. EditMode 223/223, PlayMode 48/48. 수동 5단계 통과. 주의: `[UnityTest]`에 `[TestCase]`를 쓰면 `ExpectedResult = null`이 필요하다.
- PR #33: S-401 수동 검증. 기본 8단계·시간 초과 3단계 통과(참가 시간 초과 첫 시도는 인자 대소문자 오류로 재시도). 발견한 기존 문제 중 빈 게스트 슬롯 기본 표시·친구 이름 로그는 S-701 메모에 넣었고, 메인 메뉴 `StatusText`의 `New Text`는 사용자 결정으로 메모에 넣지 않았다. 테스트 전 로그의 `로비를 나갑니다.` 직후 `입장 실패!`는 재현되지 않아 원인 미확인.
- PR #32: S-202. 순수 C# `CoopInputTimeline`: `Receive(입력, 누른 시각, 도착 시각, L, 한도)`가 판정 시각을 정하고(제때 = 누른 시각 + L, 한도 미만 늦음 = 도착 시각, 도착 ≥ `(float)(반영 예정 + 한도)`이면 버림), `Advance(now, 쿨타임, w)`가 판정 시각 순서·같은 시각 한 번에 `CoopLanes.Step`을 부르고 `TimedCoopStep`을 돌려준다. 이미 판정한 시각에 받은 입력은 남은 입력 중 가장 이른 판정 시각이나 now에 함께 판정한다. 알 수 없는 플레이어 번호·이미 판정한 시각보다 앞선 도착은 `Receive`에서 예외. `CoopController`: `transmissionMarginSeconds`(0.06, 아직 미사용)·`lateInputLimitSeconds`(0.1)와 읽기 속성, 로컬 입력은 `ReceiveLocalInput`(L 0), `ResetToStart`에서 `Clear()`. EditMode 256/256, PlayMode 50/50. 리뷰 1차 important 1·재리뷰 important 2·nit 반영. 주의: 판정 시각을 float로 맞추는 곳(`dueTime`, 한도 시각)이 경계를 정하므로 바꿀 때 경계 테스트를 함께 본다.
- PR #34: S-403 자동 부분(`수동 대기`). 순수 C# `SteamStartupWait`(Create Room 결정: CreateRoom/NotInstalled/LaunchSteam/WaitForSignIn, 실행 대기 30초·로그인 대기 5초 D-023, Ready가 시간 초과보다 우선)·`SteamInitRetry`(1초)·`LobbyMessages`(`LobbyFailure` 8종 영문 문구·대기 상태 문구). `SteamClientApp`은 HKCR `steam\Shell\Open\Command`의 실행 파일로 설치 확인(advapi32 P/Invoke, `Microsoft.Win32.Registry`는 에디터 전용)하고 `steam://open/main`으로 실행. `SteamBootstrap`: `DefaultExecutionOrder(-100)`(runInBackground 0이라 포커스 복귀 첫 프레임 판정 대비), `InitEx` 주기 재시도, `SteamInitialized` 이벤트, `TryInitializeNow()`(Create Room 직전). `SteamLobby`: `OnLobbyFailed`·`OnSteamWaitStarted/Ended`·`IsInLobby`, 연결 대기 중 `OnClientStopped`도 `HostConnectionTimeout` 팝업. `UI_LobbyCanvas`: `statusText`·`errorPopup`, OK는 로비 밖일 때만 방 만들기 화면으로. EditMode 291/291, PlayMode 50/50. D-023 기록, S-404 `후보` 추가.
- PR #35: S-701. `UI_PlayerSlot.Awake`가 슬롯을 비워 처음 연 방의 빈 게스트 슬롯 기본 글자 제거, 친구 초대 팝업의 친구 이름 로그 삭제, `UI_LobbyCanvas.startButton`을 대기방이 열릴 때 호스트일 때만 켬, 방 만들기 화면 `QuitButton`(`OnQuitClicked`, 빌드 `Application.Quit`·에디터 Play 정지), `LobbyPlayer` 낡은 TODO 삭제. EditMode 293/293, PlayMode 51/51. 리뷰 2회 important 0. 기존 문제는 S-705(시작 실패 로그 정리)·S-706(대기방 패널 재활성 시 슬롯 다시 채우기) `후보`. 수동 7단계 통과. 빈 슬롯의 빈 아바타 흰 사각형과 긴 이름 줄바꿈은 남아 있다(판정 대상 아님).
- PR #36: S-403 수동 10단계 통과(S-701과 같은 2PC 세션, S-701 브랜치 빌드). 시간 초과 확인용 임시 인자 코드(`-s403NotInstalled`·`-s403LaunchTimeout`·`-s403CreateTimeout`·`-s403JoinTimeout`·`-s403NgoTimeout`, 대소문자 무시·경고)는 Timeout 빌드에만 넣고 소스에서 되돌렸다. 실행 대기 3초는 약 2.95초로 측정.
- PR #38: S-801 2PC 자동 테스트 모드. 순수 C# `AutoTestArgs`·`AutoTestPeerFinder`·`AutoTestScenario`(호스트 Player1·게스트 Player2 분리)·`AutoTestStepTimer`·`AutoTestLogComparer`, `AutoTestRunner`(RuntimeInitializeOnLoad, 기존 `SteamLobby` 진입점 사용, 게스트는 친구 게임 정보 로비 + 호스트 Steam ID 로비 데이터 확인 뒤 참가, 처리하지 못한 예외도 `DONE FAIL`), `SteamLobby.JoinLobby`·`SendInvite`·`CurrentLobbyId`·`HOST_STEAM_ID_KEY` public, `CoopController.Player1Lane`·`Player2Lane`, `Assets/Editor/AutoTestBuildCopy`, `AutoTest/connect.json`, `Docs/TwoPC_AutoTest.md`(AGENTS.md 문서 체계에 추가). EditMode 346/346, PlayMode 51/51. 리뷰 2회 important 4 수정. 수동 1회차(사람 관찰)·2회차(세션 메시지만) 통과, 인자 없이 실행은 기존 화면. 시나리오 입력의 게임 연결은 S-402 몫. 실제 `DONE FAIL` 흐름과 Drive 파일 대안은 수동으로 돌려 보지 않았다.
- PR #39: D-024(S-402 온라인 인게임 동기화 방식), S-402 완료 기준 재작성 `대기`, S-501 S-402에 합침, D-018 부분 대체, Game_Design §3·§4·§6. 문서만 변경.
- PR #40: S-402(S-501 합침). 새 `Assets/Scripts/Online/`: `HostClockEstimator`(게스트 핑 시계, 최근 10개 최소 왕복, 표본 3개 준비), `OnlineStageRules`, `LaneSnapshot`, `InGameMessage`/`InGameMessageCodec`(NGO 이름 있는 메시지 `3RailCoop.InGame`, 핑·퐁 Unreliable, 나머지 ReliableSequenced), `InGameNetwork`(씬 오브젝트, Awake에서 역할 판정·전환, 호스트 공통 시간 = `Time.unscaledTimeAsDouble`, 게스트 = 핑 추정). `CoopController` 온라인 역할·공통 시간 전진(로컬은 `Time.time`)·`SubmitOwnInput`·`ReceiveGuestInput`·`ApplyHostLanes`·`StopAt`, `StageController` `BeginOnlineAttempt`·`ApplyHostStage`·`OnPeerDisconnected`·`CompleteClear`(클리어 확정 단일 경로, S-704 연결 지점), `ObstacleSpawner` 시드 RNG·`stageClock`(사이클 시각·Z를 공통 시간으로), 카메라는 전진 거리 추적, 자동 테스트 인게임 재생(`attempts`·`patternOrder`·`seed`)과 시나리오 4개. EditMode 424/424, PlayMode 62/62. 리뷰 important 4·nit 5 반영. 2PC 시나리오 4개 STATE 일치, 끊김은 창 닫기로 확인, 왕복 약 32ms, 게스트 입력 모두 제때. D-025(끊김 감지 Steam 기본 10초 유지). 주의: NGO는 메시지를 EarlyUpdate에서 처리하고 ServerTime을 PreUpdate에서 갱신하므로 호스트 시각에 ServerTime을 쓰지 않는다. 씬 오브젝트 Awake 순서는 정해져 있지 않아 `AttachNetwork`는 Awake 전에 불려도 되게 되어 있다.
- PR #41: D-026, S-601 완료 기준 재작성 `대기`. 문서만 변경.
- PR #42: S-601. `KillDeathRecord.Snapshot`·`Apply`·`KillDeathSnapshot`, 인게임 메시지 `Record`(시도 번호 + int 4개, 음수 거부). 호스트 `StageController.RecordJudged`(사망마다, 같은 충돌의 두 번째 사망은 게임 오버 알림 뒤), `InGameNetwork`가 시도 시작(AttemptStarted 뒤)과 사망마다 전송, 게스트 `ApplyHostRecord`(StageController의 온라인 시도 수와 같은 시도만). 자동 테스트: 입력 `attempt` 필드·`InputsFor(role, attempt)`, `STATE record`, STEP `inputs=`는 시도별 개수, 시나리오 `record`(고정, 4회: 1P 분리 암살 → 2P 분리 암살 → 클리어 유지 → 0부터 합체 동반 사망). EditMode 437/437, PlayMode 65/65. 리뷰 important 0·nit 4(3 반영, 시도 확인 위치는 미수정). 2PC 왕복 약 31~33ms, 게스트 입력 18개 모두 제때. 주의: 자동 재시도가 클리어 1초 뒤라 A 클리어 화면 캡처는 0.8초 대기 + 로그 읽기 간격이면 놓친다(더 짧게 잡는다).
- PR #43: D-027(호스트 R 유지 + Esc 대기방 복귀, 복귀 뒤 준비 해제, 인게임 끊김은 `Connection lost` 3초 뒤 호스트 대기방·게스트 메인 메뉴로 자동 이동 + 원인 팝업, S-706 합침, D-024 부분 대체), O-08 일부 결정, Game_Design §6, S-702 완료 기준 재작성 `대기`. 문서만 변경.
- PR #44: S-702(S-706 합침). 인게임 씬을 NGO Additive로 불러오고(`SteamLobby.StartGame`), LobbyScene `SteamLobby` 오브젝트의 새 `InGameSceneFlow`가 인게임 동안 카메라·조명·볼륨·LobbyCanvas만 끄고 활성 씬을 인게임으로 둔다. 순수 C# `StageScreenRules`(R·Esc·문구)·`LobbyReturnRules`(3초, 팝업 선택, 화면 선택, 불러오는 중 끊김). Esc → `LobbyPlayer.ClearReadyOnServer` → NGO `UnloadScene`, 끊김 → 3초 뒤 언로드(호스트 NGO, 게스트 로컬), 내리기 실패 1초 뒤 재시도, 내리기 시작할 때(NGO `OnUnload`·로컬 직전) 인게임 루트를 먼저 끈다. `UI_LobbyCanvas`가 켜질 때 로비 상태로 화면 선택·슬롯 다시 채움. 팝업 `OtherPlayerLeft`·`HostConnectionLost`·`ConnectionLost`(호스트 자기 네트워크 멈춤, 가정). 인게임 씬 Player1·Player2의 쓰지 않던 NetworkObject 제거. 자동 테스트 `rounds`·`return-room`·`STATE room n= members= ownReady=false`, 끊기면 `STEP returned screen=room|menu` 뒤 `DONE FAIL disconnected`로 끝나고 종료하지 않는다. EditMode 489/489, PlayMode 71/71. 리뷰 2회(1차 important 4·nit 3, 재리뷰 important 2·nit 1 반영). 2PC r3: `return-room` STATE 82줄 일치, 게스트 끊김 약 3.0초 → 대기방, 재참가 → 인게임, 호스트 끊김 약 3.1초 → 메인 메뉴·팝업, 팝업 OK 뒤 Create Room. 주의: NGO 서버는 씬을 먼저 내린 뒤 클라이언트에 언로드를 알리므로, 인게임 씬에 NetworkObject를 두면 게스트에서 그 오브젝트만 먼저 파괴된다(테스트 `Scene_HasNoInScenePlacedNetworkObjects`). 씬을 내리는 동안 오브젝트가 여러 프레임에 걸쳐 파괴되고, `UnloadSceneAsync` 직후 `isLoaded`는 바로 false가 되지만 `sceneUnloaded`는 다 내린 뒤 불린다.
- PR #21: S-502. 순수 C# `StagePatternPlanner`(최대 나머지 배분, D-013 2단계 재분배, 반복 허용 선택, 섞기), `ObstaclePattern.difficulty`, 패턴 에셋 15개(난이도 1×10, 2×5). `ObstacleSpawner.patternOrder` Fixed(씬 기본)/Random(후보 15개, N=6, 70/30 미리 입력), 패턴 앞마다 빈 사이클 3개. 무작위 모드 클리어 지점 = 마지막 장애물 Z − Player1 시작 Z + `StageController.clearMarginAfterLastObstacle`(2). EditMode 122/122, PlayMode 28/28. 수동 통과.
- 주의: Play 모드에서 TMP 텍스트가 렌더되면 `Assets/Maplestory Bold SDF.asset`(동적 아틀라스)이 바뀐다. 작업과 무관하면 커밋 전에 되돌린다.
- 주의: 이 환경의 `python3`는 Windows Store 별칭이라 아무 일도 하지 않는다. 문서 수정은 Edit 도구로 한다.
- 주의: `unity command test status`가 `COMMAND_FAILED`로 계속 실패할 수 있다. 실행 전에 `unity command console clear`로 Console을 비우고, `console get`의 `[TestResultCollector] Run finished` 두 줄(EditMode·PlayMode 순)로 합계를 확인한다. 실패한 테스트 이름은 한 모드만 실행한 뒤 TestResults.xml에서 찾는다.
- 테스트 실행 방법 (pipeline 1.0.1 기준): 에디터를 열어둔 상태에서 `unity command test run --mode all --async-tests true --project-path C:/Unity/3RailCoop`로 시작하고, `unity command test status`로 결과를 확인한다. 에디터가 닫혀 있거나 다른 경로(worktree)면 `unity test <경로> --mode EditMode|PlayMode`를 쓴다. Editor 명령은 `unity command <group> <name>` 형식이고 매개변수는 kebab-case다. `test status`는 새 실행이 시작되기 전에 조회하면 직전 결과를 돌려주므로, `running`을 확인한 뒤 결과를 읽는다. PlayMode 실행 중에는 Editor 연결이 잠시 끊길 수 있다. PlayMode 실행이 끝나도 `test status`가 `running`에 머물 수 있다. 이때는 Console의 `[TestResultCollector] Run finished` 로그와 `C:/Users/gulww/AppData/LocalLow/DefaultCompany/3RailCoop/TestResults.xml`로 결과를 확인하고 `test cancel`로 정리한다. 컴파일 오류가 있으면 실행이 시작되지 않고 `running`으로 남으므로 `console status`의 `compilationFailed`를 먼저 확인한다. `--mode all`이면 TestResults.xml에는 마지막 모드(PlayMode) 결과만 남으므로 합계는 `test status`로 확인한다. 실행 뒤 `Assets/InitTestScene*.unity`가 남으면 지운다.
- 주의 (병합): `gh pr merge` 뒤 PR 상태가 `MERGED`인지 확인한 다음에 브랜치를 지운다. 병합 전에 원격 브랜치를 지우면 PR이 닫힌다 (PR #9에서 발생, reflog로 복구).
- 주의: worktree를 지울 때 Unity Library 경로가 길어 `git worktree remove`가 실패하면 PowerShell `Remove-Item -LiteralPath '\?\<경로>' -Recurse -Force` 후 `git worktree prune`.
- 주의: Git Bash `sed -i`는 CRLF를 LF로 바꾼다. 레포 문서는 CRLF이므로 수정 후 줄바꿈을 확인한다.
- 주의: 사용자가 IDE를 열어 둔 채 작업하므로, IDE 버퍼의 이전 내용이 저장되어 AI 수정이 덮일 수 있다(2026-11-25 발생). 테스트 전 `git diff`로 파일 상태를 확인한다.

## 4. 다음 할 일

1. 다음은 `낮음` 묶음의 S-703(두 PC Steam 전체 흐름 검증, `[수동]`, `후보`)을 제안한다. 완료 기준을 승인받아 `대기`로 바꾼 뒤 착수한다. M1~M7의 `[수동]` 절차 재수행이 포함되어 범위가 크므로 자동 테스트 시나리오로 대신할 부분과 사람이 볼 부분을 착수 전에 정한다.
2. S-402 뒤로 미룬 것(D-024·D-025): 게스트 보완 연출(누르자마자 소리·표시)과 전송 여유·늦은 입력 한도 값은 2PC 플레이 테스트로 정한다(사용자가 시점을 정함). 끊김 감지 지연(정상 종료 대개 즉시, 강제 종료·단절은 Steam 기본 10초)은 유지하기로 했다.
3. 참고: 사용자는 네트워크 구현을 연출·콘텐츠·수치 조정보다 먼저 하는 데 동의했다(2026-11-30 대화). 순서는 SPEC 착수 순서(D-011)를 따른다. `후보` S-404(Steam 종료·재시작 뒤 복구)·S-705(시작 실패 로그)·S-707(인게임 중 새 참가 막기)·S-802(자동 테스트 마지막 시도 클리어 확정 중 끊김)는 완료 기준 승인과 착수 순서 위치가 필요하다.
4. S-403 리뷰에서 보고만 한 것: 초기화 실패 종류(버전 불일치, 관리자 권한 실행 등)를 구분한 팝업은 없다(원인은 로그에 남김). Steam 준비 확인이 1초 간격이라 30초 경계에서 최대 1초 늦게 볼 수 있다.
5. S-402에서 검증하지 못한 것: 강제 종료 때 10초 시간 초과 감지 자체(9초까지 관찰), 호스트 창 닫기 때 게스트 감지 6.5초 지연 원인, 프레임 0.36초 이상 멈춤 때 장애물 건너뛰기(위험 감수, 보이면 `후보`).
6. S-702에서 검증하지 못한 것: 2PC의 게임 오버 화면 Esc 복귀(PlayMode로만), 불러오는 중 끊김, 호스트 자기 네트워크 끊김 팝업(`The network connection was lost.`, 가정), 강제 종료 10초 감지, Esc 복귀 직후 두 슬롯 화면(로그로만), B 자기 아바타 `?`(원인 미확인).

## 5. 열린 질문과 필요한 사용자 응답

- DECISION 미결 사항: O-04·O-09는 D-018, O-05는 D-015·D-016·D-018·D-019로 정했다. O-01은 쿨타임 최종값만 남았다(기본 0.2초, 플레이 테스트로 정함). 합체 확인 시간 0.1초·전송 여유 0.06초·늦은 입력 한도 0.1초는 처음 값이며 S-402 뒤 2PC 플레이 테스트로 조정한다(D-024, S-402 측정: 왕복 약 32ms, 게스트 입력 모두 제때).
- **상기 의무 (D-020, 사용자 요청):** 이동 쿨타임을 합체 확인 시간보다 짧게 정하거나 바꾸는 논의가 나오면, 상대 레일에 들어간 플레이어가 쿨타임이 끝난 뒤 누른 이동도 확인 중에는 버려진다는 문제를 사용자에게 다시 알린다.
- 전제(D-018): 레일 이동 애니메이션은 보이는 모습에만 넣고 판정은 순간이동으로 둔다. 기획 문서에는 적지 않는다.
- CodeRabbit: 사용자가 GitHub에서 앱을 직접 제거했다 (2026-11-23). `.coderabbit.yaml`과 AGENTS.md의 CodeRabbit 문구는 남아 있으며, 정리 여부는 사용자 결정.
- 리뷰 제안: Steamworks.NET 필수 참조로 PC 외 플랫폼 빌드가 불가하다. 다른 플랫폼 지원 시 SPEC 항목 추가.

## 6. 작업 트리 상태와 임시 작업

- 현재 브랜치: `main` (S-702 PR #44 병합 후).
- 미커밋 변경: `ProjectSettings/ProjectSettings.asset`은 줄바꿈 차이로만 변경 표시된다(내용 diff 없음, 빌드로 생긴 `preloadedAssets`는 되돌렸다). `Assets/Maplestory Bold SDF.asset`은 테스트·Play 실행으로 바뀐 동적 아틀라스이고, AI의 되돌리기 명령은 권한 설정에 막혔다. 둘 다 커밋하지 않는다. 주의: 빌드에는 작업 트리의 이 폰트 에셋이 들어간다(S-402 빌드에서 문제 없었음).
- 주의: 씬 파일에 사용자 변경과 작업 변경이 섞이면, 사용자 줄만 main 값으로 바꾼 사본을 `git hash-object -w --path=<씬> <사본>`과 `git update-index --cacheinfo`로 stage해 작업 트리의 사용자 값을 보존한다.
- 주의: 빌드하면 `ProjectSettings/ProjectSettings.asset`의 `preloadedAssets`에 Input System 액션 에셋이 남는다. 작업과 무관하므로 되돌린다.
- 임시 작업: 없음. 임시 빌드 `Build/S-702`와 scratchpad의 캡처 스크립트·로그 사본은 병합 뒤 지웠다. Drive `CoopGameTest`의 `3RailCoop_S-702_Dev_2026-12-01_r2.zip`·`_r3.zip`(B는 `C:\Users\gulww\Downloads\3RailCoop_S-702_Dev_2026-12-01_r3\Dev`에 풀어 둠)은 다음 빌드를 올릴 때 지운다. AI의 Drive 파일 삭제 명령은 권한 설정에 막히므로 사용자에게 부탁한다.
- 주의: PowerShell 5.1의 `ZipFile.CreateFromDirectory`는 zip 항목 경로를 `\`로 만든다. B에 넘길 zip은 `ZipArchive`로 항목 이름을 `/`로 바꿔 만든다(S-601).
