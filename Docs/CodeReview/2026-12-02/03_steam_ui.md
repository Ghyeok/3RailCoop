# 03 Steam 로비와 UI: thermo-nuclear 유지보수성 감사 (상세)

대상: `Assets/Scripts/Steam/*.cs`, `Assets/Scripts/UI/*.cs` (main `aced6ee` 기준, 읽기 전용 검토)

## 1. 지금 구조 개요

- `SteamBootstrap`(DontDestroyOnLoad, `[DefaultExecutionOrder(-100)]`)이 Steam 초기화, 1초 재시도(`SteamInitRetry`), 매 프레임 `RunCallbacks`를 맡고, static `IsSteamInitialized`와 `SteamInitialized` 이벤트를 엽니다.
- `SteamLobby`(LobbyScene의 `SteamLobby` 오브젝트, `InGameSceneFlow`와 같은 오브젝트)가 로비 흐름 전체의 오케스트레이터입니다. Steam 콜백, 생성·참가 CallResult, 세 개의 시간 초과 코루틴, NGO 호스트·클라이언트 시작과 종료, 게임 시작, 친구 초대 팝업 열기, UI용 이벤트 다섯 개를 한 클래스(875줄)가 모두 가집니다.
- 호스트 흐름: Create Room 버튼 → `CreateLobby` → `SteamStartupWait.Decide`(순수 C#) → 필요하면 Steam 실행·로그인 대기를 `Update`에서 폴링 → `StartLobbyCreation`(CallResult와 20초 코루틴) → `OnLobbyCreated`(로비 데이터에 `HostSteamId` 기록, `StartHost`) → `OnLobbyReady`.
- 게스트 흐름: 초대 수락(`GameLobbyJoinRequested_t`) 또는 AutoTest → `JoinLobby`(CallResult와 20초 코루틴) → `OnLobbyJoinResult` → `OnLobbyEntered`(소유자·호스트 ID·Transport 확인, `StartClient`, 30초 NGO 연결 코루틴) → NGO `ClientConnected`에서 `OnLobbyReady`.
- 종료 흐름: Leave 버튼(`UI_LobbyCanvas.OnLeaveClicked` → `LeaveLobby`) 또는 NGO `OnClientStopped` → Steam 로비 떠나기, NGO `Shutdown`, `OnLobbyClosed`. 모든 실패는 `OnLobbyFailed(LobbyFailure)` → `UI_LobbyCanvas.ShowLobbyError` → `LobbyMessages`의 영문 문구.
- 게임 시작: Start 버튼 → `SteamLobby.StartGame` → 준비 확인 → NGO Additive로 `InGameScene`. 인게임 동안 LobbyScene의 캔버스만 꺼지고 `SteamLobby`는 계속 살아 있습니다(`InGameSceneFlow`, Online 리뷰어 영역).
- `LobbyPlayer`(NGO 플레이어 프리팹)는 `isReady`·`steamId` NetworkVariable과 static `OnLobbyPlayerSpawned`/`Despawned`를 가집니다.
- `UI_LobbyCanvas`가 `SteamLobby` 이벤트 다섯 개와 `LobbyPlayer` static 이벤트 두 개를 구독하고, 켜질 때 `RefreshPanels`(`LobbyReturnRules.ShowsWaitingRoom`)로 패널을 다시 고릅니다. 슬롯은 `UI_PlayerSlot`이 NetworkVariable과 Steam 아바타 콜백을 직접 구독합니다. 팝업은 `UIManager`(LobbyCanvas 자식, 싱글턴, 스택)가 엽니다.
- 버튼 바인딩은 두 방식이 섞여 있습니다. Create Room·Invite·Start는 `SteamLobby`에 직접 묶이고, Leave·Ready·Quit는 `UI_LobbyCanvas`를 거칩니다.
- 외부 사용: `InGameSceneFlow`가 `lobbyCanvas.ShowLobbyError`·`IsWaitingRoomOpen`을 직접 부릅니다. `AutoTestRunner`가 `CreateLobby`·`JoinLobby`·`SendInvite`·`StartGame`·`IsInLobby`·`CurrentLobbyId`·`HOST_STEAM_ID_KEY`·`OnLobbyFailed`를 씁니다.

한 줄 평가: S-403 이후 추가된 위성 클래스(`SteamStartupWait`, `SteamInitRetry`, `LobbyMessages`, `SteamClientApp`)는 작고 테스트되어 있어 건강합니다. 문제는 SPEC 이전 코드에서 자라난 `SteamLobby` 본체입니다. 그림자 상태, 생성·참가로 복제된 요청 상태기계, 화석이 된 분기가 쌓였고, 그 규칙에는 EditMode 테스트가 하나도 없습니다. UI 층에는 쓰이지 않거나 거의 쓰이지 않는 얇은 추상화(`UIBase`, `UIManager` 스택)가 있습니다. 다만 `SteamLobby`를 여러 MonoBehaviour나 partial class로 나누는 분해는 권하지 않습니다. 생성·참가·NGO 감시는 `currentLobbyId`, 사용 중 판정, `OnLobbyFailed`, NGO 콜백을 공유하므로, 나누면 개념이 줄지 않고 상호 참조만 늘어납니다. 이득이 나는 방향은 상태를 지우는 것(F1, F3), 요청 수명 규칙을 순수 C#으로 빼는 것(F2), UI 책임을 UI로 돌려보내는 것(F4~F6)입니다.

## 2. 측정

### 2.1 줄 수

| 파일 | 줄 | 비고 |
|---|---:|---|
| Steam/SteamLobby.cs | 875 | 프로젝트 최대 파일. 크기 이력 101 → 163 → 222 → 278 → 530 → 743(#5) → 859(S-403) → 872(S-801) → 875(S-702) |
| Steam/SteamStartupWait.cs | 106 | 순수 C#, EditMode 테스트 속성 15개 |
| Steam/SteamBootstrap.cs | 101 | |
| Steam/LobbyPlayer.cs | 83 | NetworkBehaviour |
| Steam/SteamClientApp.cs | 81 | static, advapi32 P/Invoke(의도된 구현) |
| Steam/LobbyMessages.cs | 79 | 순수 C#, EditMode 테스트 속성 17개 |
| Steam/SteamAvatarUtility.cs | 41 | |
| Steam/SteamInitRetry.cs | 27 | 순수 C#, EditMode 테스트 속성 4개 |
| UI/UI_LobbyCanvas.cs | 191 | |
| UI/UI_PlayerSlot.cs | 136 | |
| UI/UIManager.cs | 71 | |
| UI/UI_SteamFriendSlot.cs | 54 | |
| UI/UI_Popup_FriendInvite.cs | 46 | |
| UI/UI_Popup_Error.cs | 33 | |
| UI/UI_Popup.cs | 12 | |
| UI/UIBase.cs | 6 | 빈 클래스 |
| 합계 | 1942 | |

`SteamLobby.cs` 안의 수치: `OnLobbyFailed?.Invoke` 28곳, `LeaveLobby`/`SteamMatchmaking.LeaveLobby` 호출 22곳, `SteamBootstrap.IsSteamInitialized` 확인 15곳, `RegisterNetworkCallbacks` 호출 5곳, 코루틴 시간 초과 3개(런타임 코드 중 코루틴으로 시간 초과를 재는 곳은 이 파일뿐입니다. 나머지 `SteamStartupWait`, `SteamInitRetry`, `LobbyReturnRules`, `InGameSceneFlow`는 모두 `double now`와 마감 시각을 씁니다). `SteamLobby` 내부 로직을 직접 검사하는 EditMode·PlayMode 테스트는 없습니다(씬 배선 테스트 `LobbySceneSetupTests`와 패널 선택 `LobbyCanvasTests`만 있습니다).

### 2.2 SteamLobby.cs 책임 지도

| 책임 | 줄 범위 | 약 줄 수 |
|---|---|---:|
| 선언: UI 프리팹 필드(12), 상수(14-18), 시도 클래스 두 개(21-34), 상태 필드(36-46), 이벤트·속성(48-70), Steam 콜백 필드(75-77), `HOST_STEAM_ID_KEY`(80) | 10-80 | 71 |
| 수명주기: `Start` 콜백 등록 분기, `Update` Steam 준비 대기 폴링, `RegisterCallbacks`, `OnDestroy` 정리 | 82-149 | 68 |
| Create Room 진입과 Steam 준비 판정(`CreateLobby`) | 153-190 | 38 |
| 로비 생성 요청: `StartLobbyCreation` 192-238, `OnLobbyCreationResult` 340-372, `OnLobbyCreated` 374-442, `WaitForLobbyCreation` 770-781 | 흩어짐 | 161 |
| 로비 참가 요청: `OnLobbyEntered` 444-531, `OnLobbyJoinRequested` 533-540, `JoinLobby` 542-592, `OnLobbyJoinResult` 594-637, `WaitForLobbyJoin` 819-839 | 흩어짐 | 212 |
| NGO 연결 감시: `OnLobbyConnected` 639-693, `OnClientStopped` 695-710, `RegisterNetworkCallbacks` 749-768, `AddClientId` 841-847, `WaitForNgoConnection` 849-862, `CancelNgoConnectionTimeout` 864-871 | 흩어짐 | 120 |
| 로비 떠나기(같은 본문 두 벌) | 240-281 | 42 |
| Steam 서버 연결 변화 | 712-743 | 32 |
| 게임 시작(인게임 훅): `StartGame` 283-300, `CheckAllPlayerReady` 783-804 | 흩어짐 | 40 |
| 친구 초대(UI 팝업 열기 포함): `InviteFriends` 302-334, `SendInvite` 806-817 | 흩어짐 | 45 |

### 2.3 씬·프리팹 참조 지도 (제안의 위험 판단용)

- 스크립트 GUID 참조: `SteamLobby` → LobbyScene 1곳(`friendInvitePopup` 필드, LobbyScene.unity:2605, FriendInvitePopup.prefab의 `UI_Popup` fileID 4943901066891555717). `UI_LobbyCanvas` → LobbyScene 1곳(필드 374-384, `errorPopup`은 ErrorPopup.prefab의 `UI_Popup` fileID 6266859405893522459). `UIManager` → LobbyScene 1곳(LobbyCanvas 자식 GameObject `UIManager`, 1564-1612, `popupRoot` → `UI_PopupRoot` 1242765892). `UI_PlayerSlot` → LobbyScene 2곳·PlayerSlot.prefab. `UI_Popup` → ErrorPopup.prefab·FriendInvitePopup.prefab. `UI_Popup_Error` → ErrorPopup.prefab. `UI_Popup_FriendInvite` → FriendInvitePopup.prefab. `UI_SteamFriendSlot` → SteamFriendSlot.prefab. `LobbyPlayer` → LobbyPlayerNetwork.prefab. `SteamBootstrap` → LobbyScene. `UIBase`·`LobbyMessages`·`SteamStartupWait`·`SteamInitRetry`·`SteamClientApp`·`SteamAvatarUtility` → 참조 없음.
- 버튼 UnityEvent 바인딩(메서드 이름으로 묶임): LobbyScene.unity:732-733 `UI_LobbyCanvas.OnLeaveClicked`, 1191-1192 `UI_LobbyCanvas.OnReadyClicked`, 1451-1452 `UI_LobbyCanvas.OnQuitClicked`, 2252-2253 `SteamLobby.StartGame`, 2904-2905 `SteamLobby.InviteFriends`, 3174-3175 `SteamLobby.CreateLobby`. FriendInvitePopup.prefab:1021-1022 `UI_Popup.Close`. 이 가운데 `StartGame`(LobbySceneSetupTests.cs:125-126)과 `OnQuitClicked`(:139)는 테스트가 이름까지 고정합니다.
- InGameScene에는 이 범위의 컴포넌트가 없습니다. `InGameSceneSetupTests:131-135`가 NetworkManager·SteamBootstrap·SteamLobby·UIManager가 없음을 고정합니다. 따라서 `NetworkManager.Singleton`은 앱 수명 동안 바뀌지 않습니다(NGO 2.13.3 `NetworkManager.OnEnable`이 처음 한 번만 `SetSingleton`, NetworkManager.cs:1086-1096).

### 2.4 사용한 명령

```
wc -l Assets/Scripts/Steam/*.cs Assets/Scripts/UI/*.cs
grep -c "OnLobbyFailed?.Invoke" Assets/Scripts/Steam/SteamLobby.cs                    # 28
grep -n "IsSteamInitialized" Assets/Scripts/Steam/SteamLobby.cs                        # 15곳
grep -c "SteamMatchmaking.LeaveLobby\|LeaveLobby(" Assets/Scripts/Steam/SteamLobby.cs  # 22
grep -rn "StartCoroutine\|WaitForSecondsRealtime\|realtimeSinceStartupAsDouble" Assets/Scripts --include=*.cs | grep -v /AutoTest/
for c in $(git log --format=%h --follow -- Assets/Scripts/Steam/SteamLobby.cs); do git show $c:Assets/Scripts/Steam/SteamLobby.cs | wc -l; done
# 스크립트 GUID → 씬·프리팹 참조
for f in Assets/Scripts/Steam/*.cs Assets/Scripts/UI/*.cs; do g=$(grep -m1 guid $f.meta | awk '{print $2}'); grep -c "guid: $g" Assets/Scenes/*.unity Assets/Prefabs/**/*.prefab; done
grep -n "m_MethodName\|m_TargetAssemblyTypeName" Assets/Scenes/*.unity Assets/Prefabs/**/*.prefab
# NGO 2.13.3 소스 확인 (Library/PackageCache/com.unity.netcode.gameobjects@277a288a1cea)
#  - 게스트 IsConnectedClient=true(NetworkSceneManager.cs:2382) 다음에 ClientConnected 콜백(:2406)
#  - StartHost가 SetRole(true,true)로 IsServer를 동기 설정(NetworkManager.cs:1455)
#  - 클라이언트도 ConnectedClientIds를 유지(ClientConnectedMessage.cs:45)
```

## 3. 발견 (우선순위 순)

### F1. SteamLobby의 그림자 상태와 화석 분기를 지웁니다 (우선순위 높음, 확신도 높음)

**위치.** `SteamLobby.cs` 38, 258, 278, 654-692, 841-847(`connectedClientIds`); 243-261과 263-281(`LeaveLobby` 두 벌); 39-40, 37, 208, 215, 222, 226, 363, 380, 451-456, 559, 573-580, 610, 618-619, 722, 731-733, 778, 831-832(`isCreatingLobby`·`isJoiningLobby`·`requestedLobbyId`); 205, 413, 496, 556과 756-760(`RegisterNetworkCallbacks` 재호출과 교체 분기).

**근거.** 다섯 가지 코드가 다른 상태를 그대로 베끼거나, 이미 일어날 수 없는 경우를 처리합니다. 첫째, `connectedClientIds`는 쓰기만 하는 목록입니다. 추가(658, 664, 675), 제거(681, 683, 688), 비우기(258, 278)가 있지만 읽는 곳은 692의 디버그 로그 한 줄뿐입니다. 같은 정보는 NGO가 `NetworkManager.ConnectedClientsIds`로 이미 가지고 있습니다(클라이언트 쪽도 `ClientConnectedMessage.cs:45`에서 갱신합니다). 그래서 55줄짜리 `OnLobbyConnected`에서 동작에 영향을 주는 부분은 "게스트의 `ClientConnected`면 NGO 연결 감시를 멈추고 `OnLobbyReady`"(661-670) 하나입니다. 둘째, `LeaveLobby()`와 `LeaveLobby(CSteamID)`는 떠날 ID만 다르고 본문 19줄이 같습니다. `LeaveLobby()`는 정확히 `LeaveLobby(currentLobbyId)`입니다. 249의 `;;`는 복사의 흔적입니다. `LeaveLobby(CSteamID)`는 public이지만 외부 호출이 없습니다(grep 결과 AutoTestRunner·UI 모두 인자 없는 쪽만 씁니다). 셋째, `isCreatingLobby`는 관찰 가능한 모든 시점에 `activeCreationAttempt != null`과 같습니다. `isJoiningLobby`는 `activeJoinAttempt != null`과 같고, `requestedLobbyId`는 `activeJoinAttempt.lobbyId`와 같습니다. 세 플래그가 바뀌는 곳마다 짝이 되는 시도 필드도 같은 동기 블록 안에서 바뀝니다(222/235, 362-363, 721-722, 777-778, 574/589, 615→454, 730-732, 830-832). 넷째, `OnLobbyCreated`와 `OnLobbyEntered`는 원래 전역 `Callback<LobbyCreated_t>`·`Callback<LobbyEnter_t>`였습니다(`git show 14a77c5`의 45-47행). #5에서 CallResult로 바뀐 뒤 남은 코드가 화석이 되었습니다. 380의 `isCreatingLobby = false`는 363에서 이미 끝난 일입니다. 451-456의 조건 `isJoiningLobby && (lobby == requestedLobbyId || 실패)`는 유일한 호출 경로(636)에서 항상 참입니다. 636에 오려면 시간 초과가 아니고 `resultLobbyId == attempt.lobbyId == requestedLobbyId`여야 하기 때문입니다. 524의 `currentLobbyId.IsValid()`도 511에서 방금 설정한 값입니다. 다섯째, `RegisterNetworkCallbacks`는 `RegisterCallbacks`(125) 외에 네 곳에서 다시 불리고, NetworkManager가 바뀌면 옛 것을 해제하는 분기(756-760)도 있습니다. 그런데 이 구조에서는 NetworkManager가 바뀌지 않습니다(2.3 마지막 항목). 그리고 네 호출 지점은 모두 Steam이 초기화된 뒤에만 도달하므로 `RegisterCallbacks`가 이미 등록을 끝낸 상태입니다. `CreateLobby`의 `TryInitializeNow`(166)도 `SteamInitialized`를 동기로 발생시킵니다.

**문제.** 이 코드를 처음 읽는 사람은 `connectedClientIds`가 어떤 판정에 쓰이는지, `isJoiningLobby`와 `activeJoinAttempt`가 언제 어긋나는지, 451의 조건이 거짓일 때 무슨 일이 생기는지, NetworkManager가 언제 교체되는지를 따로따로 증명해야 합니다. 답은 모두 "쓰이지 않는다, 어긋나지 않는다, 거짓이 될 수 없다, 교체되지 않는다"입니다. 875줄 파일에서 읽는 사람이 붙잡아야 할 개념 수를 늘리는 대표적인 경우입니다. 예정된 S-404·S-707은 바로 이 필드들 옆을 고쳐야 하는데, 그때 짝이 되는 필드를 하나라도 빠뜨리면 상태가 어긋납니다.

**제안.** 상태를 지우는 것만 합니다. 공개 API와 씬은 바꾸지 않습니다.

```csharp
// 지움: connectedClientIds, AddClientId, isCreatingLobby, isJoiningLobby, requestedLobbyId
public void LeaveLobby() => LeaveLobby(currentLobbyId);   // 버튼·AutoTest·OnClientStopped·NGO 시간 초과가 쓰는 그대로
private void LeaveLobby(CSteamID lobbyId) { /* 기존 263-281 본문 그대로, connectedClientIds.Clear만 지움 */ }

private void OnLobbyConnected(NetworkManager manager, ConnectionEventData data)
{
    Debug.Log(/* 646-652 그대로 */);
    // 게스트의 NGO 연결이 완료되면 대기방을 연다.
    if (data.EventType == ConnectionEvent.ClientConnected && !manager.IsServer)
    {
        CancelNgoConnectionTimeout();
        OnLobbyReady?.Invoke();
    }
}
// 참여자 로그가 필요하면 manager.ConnectedClientsIds를 찍는다(NGO의 정본).

// 사용 중 판정: isCreatingLobby → activeCreationAttempt != null,
//               isJoiningLobby || ... → activeJoinAttempt != null || ...
// 610: (!isJoiningLobby || resultLobbyId != requestedLobbyId)
//   → (activeJoinAttempt == null || resultLobbyId != activeJoinAttempt.lobbyId)
// 451-456 → 지움(참가 상태는 615에서 이미 끝났다), 380 → 지움, 524 → if (!manager.IsConnectedClient)
// RegisterNetworkCallbacks: 205·413·496·556 호출 지움, 756-760 교체 분기 지움.
//   단 "이미 등록했으면 return"(753)은 남긴다. S-404에서 SteamInitialized가 다시 오면 RegisterCallbacks가 다시 불릴 수 있다.
```

**동작 보존 근거.** 위 근거에서 보였듯 각 삭제는 동치 치환이거나 도달할 수 없는 분기를 지우는 것입니다. 사라지는 것은 디버그 로그 `현재 NGO 참여자: …` 한 줄뿐이고(원하면 NGO 목록으로 유지), 2PC 비교기는 `STATE` 줄만 비교합니다(`Docs/TwoPC_AutoTest.md:54`). `LeaveLobby(CSteamID)`를 private으로 바꿔도 UnityEvent 바인딩은 없습니다(인자 있는 오버로드는 버튼에 묶여 있지 않습니다). 주의할 점이 하나 있습니다. NGO 등록을 `Start`로 옮기면서 NetworkManager가 없을 때 `LogError`를 남기면 `LobbyCanvasTests`(PlayMode, NetworkManager 없이 `SteamLobby`를 만든다)가 실패합니다. 그래서 등록 위치는 지금처럼 `RegisterCallbacks` 한 곳에 둡니다.

**이득.** 약 100줄이 줄고(875 → 약 770), 필드 다섯 개와 메서드 하나가 사라집니다. `OnLobbyConnected`가 한 화면에 들어옵니다. F2·F3의 전제 작업이기도 합니다.

**위험과 재검증 범위.** 씬·프리팹 변경은 없습니다. EditMode·PlayMode 전체 스위트를 실행합니다. 로비 경로 코드를 만지므로 2PC 자동 테스트 기본 시나리오(`return-room`)를 한 번 돌립니다. 단독 PR로 2PC 비용을 내기보다 F2·F3과 같은 PR로 묶거나, 이 파일을 어차피 2PC로 다시 검증해야 하는 S-404·S-707 착수 때 함께 하는 것이 낫습니다.

**확신도.** 높음.

### F2. 생성·참가·NGO 연결의 요청 수명을 복제된 상태기계와 코루틴에서 순수 C# 규칙 하나로 옮깁니다 (우선순위 높음, 확신도 중간)

**위치.** `SteamLobby.cs` 21-34(`LobbyCreationAttempt`·`LobbyJoinAttempt`), 41-44(active·목록 짝 두 벌), 19와 849-871(NGO 연결 코루틴), 232-237과 586-591(시작 블록 두 벌), 340-372와 594-637(결과 처리 두 벌), 716-737(Steam 끊김 처리 두 블록), 770-781과 824-839(시간 초과 코루틴 두 벌), 135-140(정리 두 벌), 208-220과 559-563(사용 중 판정 두 벌), 349-355와 606-613(늦은 응답 정리 판정 두 벌).

**근거.** 참가 시도 구조는 SPEC 이전 커밋(`daae76f`, 530줄)에서 생겼습니다. #5(`672d3e9`, 743줄)에서 생성 쪽에 같은 모양을 복사해 붙였습니다. 그래서 "Steam 비동기 요청 하나를 진행하고, 시간 초과나 Steam 끊김으로 포기한 요청의 늦은 응답이 오면 들어간 로비를 정리한다"는 하나의 개념이 클래스 두 개, 필드 네 개, 코루틴 두 개, 처리 블록 두 개로 복제되어 있습니다. 세 번째 대기인 NGO 연결 대기(30초)는 또 다른 모양(`Coroutine` 필드 하나와 `CancelNgoConnectionTimeout`)을 씁니다. 같은 클래스의 Steam 준비 대기만 S-403에서 순수 C#(`SteamStartupWait`, `Begin(now)`·`Evaluate(now)`)으로 만들어졌습니다. 결국 한 클래스에 시간 초과 메커니즘이 두 가지 섞여 있습니다. 이 파일 밖의 런타임 코드는 모두 `now` 기반 마감 패턴을 씁니다(2.1). 그리고 이 블록들에 담긴 규칙에는 EditMode 테스트가 하나도 없습니다. 생성 중 재클릭은 조용히 무시하지만, 그 밖의 사용 중에는 `LobbyCreateFailed`를 냅니다. 참가는 Steam 대기 중에도 막고, 팝업 없이 무시합니다. 늦게 온 응답의 로비는 현재 로비나 지금 참가 중인 로비가 아닐 때만 떠납니다. 같은 로비에 대한 실패 응답이면 이전 요청의 늦은 성공을 정리합니다(633). 이는 AGENTS.md의 "규칙 로직은 순수 C# 클래스로, EditMode 테스트 필수"에 정면으로 걸립니다. S-401은 이 시간 초과들을 확인하려고 임시 실행 인자를 넣은 별도 `Timeout` 빌드를 두 PC에서 돌려야 했습니다(SPEC.md S-401 [수동] 시간 초과 1~3단계).

**문제.** 생성과 참가 가운데 한쪽만 고치면 다른 쪽이 조용히 어긋나는 구조입니다. 예를 들어 Steam 끊김 처리에서 참가 쪽만 로비를 떠나는데(734-735), 생성 쪽이 떠나지 않아도 되는 이유(아직 로비 ID가 없음)는 코드 어디에도 적혀 있지 않습니다. 시간 초과·늦은 응답 규칙은 실제 Steam 없이 검증할 방법이 없어서, 수정할 때마다 2PC와 임시 빌드가 필요합니다.

**제안(목표 모양).** 요청은 한 번에 하나라는 사실을 그대로 모델로 삼습니다. 생성, 참가, 호스트 연결 대기는 서로 배타적인 단계입니다(사용 중 판정이 이미 그렇게 강제합니다). 그러므로 단일 슬롯과 티켓으로 표현합니다.

```csharp
// Assets/Scripts/Steam/LobbyRequest.cs (순수 C#, EditMode 테스트)
public enum LobbyRequestKind { None, Create, Join, ConnectToHost }

/// 한 번에 하나만 진행하는 로비 요청과 응답 대기 시간 (S-401, S-403).
/// 끝난 요청(시간 초과·Steam 끊김·성공·실패)의 늦은 응답은 IsCurrent(ticket)가 false라 정리 대상으로만 다룬다.
public sealed class LobbyRequest
{
    public const double CREATE_TIMEOUT_SECONDS = 20, JOIN_TIMEOUT_SECONDS = 20, CONNECT_TIMEOUT_SECONDS = 30;
    public LobbyRequestKind Kind { get; private set; }
    public ulong Lobby { get; private set; }               // Join: 요청한 로비, ConnectToHost: 들어간 로비
    public int Begin(LobbyRequestKind kind, ulong lobby, double now);   // 진행 중이면 InvalidOperationException
    public bool IsCurrent(int ticket);
    public void End();
    public bool TryExpire(double now, out LobbyRequestKind kind, out ulong lobby);  // 마감이 지났으면 끝내고 true
}

public static class LobbyRequestRules
{
    public enum CreateCheck { Free, AlreadyCreating, InUse }
    public static CreateCheck CheckCreate(LobbyRequestKind active, bool inLobby, bool netListening, bool netShuttingDown);
    public static bool CanJoin(bool steamWaiting, LobbyRequestKind active, bool inLobby, bool netListening, bool netShuttingDown);
    /// 끝난 요청의 늦은 응답이 들어간 로비를 떠날지. 지금 쓰는 로비나 지금 참가 요청 중인 로비면 떠나지 않는다.
    public static bool ShouldLeaveLateLobby(bool entered, ulong lateLobby, ulong currentLobby, LobbyRequestKind active, ulong activeLobby);
}
```

`SteamLobby` 쪽은 다음처럼 됩니다. CallResult는 `List<IDisposable> pendingCalls` 하나로 모아 `OnDestroy`에서 정리합니다(`CallResult<T>`는 `IDisposable`입니다). 콜백 클로저는 시도 객체 대신 `int ticket`을 잡습니다. `OnLobbyCreationResult(ticket, r, io)`는 `if (!request.IsCurrent(ticket)) { if (ShouldLeaveLateLobby(...)) LeaveSteamLobby(late); return; } request.End(); …`로 시작합니다. 시간 초과는 `Update`에서 `steamWait` 판정 다음에 `if (request.TryExpire(now, out kind, out lobby)) switch (kind) { Create → LobbyCreateTimeout; Join → 로비 떠나기 + LobbyJoinTimeout; ConnectToHost → (연결 안 됐으면) LeaveLobby + HostConnectionTimeout }`로 처리합니다. `OnSteamServersDisconnected`는 `Kind`가 Create·Join일 때만 `End`하고(Join이면 로비를 떠나고) `SteamOffline`을 냅니다. `OnClientStopped`의 `wasConnecting`은 `request.Kind == ConnectToHost`가 됩니다. 이렇게 하면 중첩 클래스 두 개, active·목록 짝 두 벌, 코루틴 세 개, `CancelNgoConnectionTimeout`, `StopCoroutine` 정리 다섯 곳, `timedOut` 플래그가 사라집니다. 사용 중 판정과 늦은 응답 판정은 테스트된 순수 함수 호출 한 줄이 됩니다. `SteamStartupWait`는 대기 조건(초기화와 로그인)이 달라 그대로 둡니다. 하나로 합치는 일반화는 하지 않습니다.

**동작 보존 근거.** 늦은 응답 분기는 지금도 사실상 "현재 요청이 아니면 정리"입니다. 생성 쪽에서 `activeCreationAttempt != attempt`인데 `timedOut`이 거짓인 경우(359)는 일어날 수 없습니다. 오래된 시도는 시간 초과(776)나 Steam 끊김(719)으로만 끝나고, 둘 다 `timedOut`을 켭니다. 참가 쪽(606, 615)도 마찬가지입니다. 생성과 참가의 늦은 응답 판정을 합치면 생성 쪽에 "지금 참가 중인 로비면 떠나지 않는다"는 조건이 더해지는데, 새로 만든 로비 ID가 참가 요청 중인 로비 ID와 같을 수는 없으므로 결과가 같습니다. 더 엄격히 하려면 생성 쪽 호출에서 `activeLobby`에 0을 넘기면 됩니다. 시간 측정은 `WaitForSecondsRealtime`과 `Time.realtimeSinceStartupAsDouble`이 같은 실시간 시계입니다. `SteamLobby` 오브젝트는 인게임 동안에도 꺼지지 않으므로(LobbySceneSetupTests.cs:163-168) `Update`와 코루틴의 실행 조건이 같습니다. 같은 프레임 안에서 순서가 Update 뒤에서 앞으로 바뀌는 것 말고는 차이가 없습니다. 공개 API(`CreateLobby`, `JoinLobby`, `SendInvite`, `IsInLobby`, `CurrentLobbyId`, 이벤트)와 버튼 바인딩은 그대로입니다.

**이득.** `SteamLobby`가 약 70줄 더 줄어듭니다(F1 뒤 약 770 → 약 700). 더 중요한 이득은 S-401·S-403에서 2PC와 임시 빌드로만 확인할 수 있던 시간 초과, 늦은 응답, 사용 중 판정이 EditMode 테스트로 고정된다는 점입니다. 이후 S-404(Steam 재시작 복구), S-707(인게임 중 참가 막기)가 손댈 경로가 "요청 슬롯의 상태 전이"라는 한 모델 위에 놓입니다.

**위험과 재검증 범위.** 씬·프리팹 변경은 없습니다. 새 EditMode 테스트(판정·마감·티켓·늦은 응답)를 만들고 EditMode·PlayMode 전체 스위트를 실행합니다. Steam 경로 전체를 다시 배선하므로 2PC 자동 테스트 `return-room` 1회와 S-401 [수동] 기본 흐름 6~8단계(나가기·재생성)가 필요합니다. 시간 초과 배선(어느 `kind`에 어느 실패를 내는지)은 순수 테스트로 덮을 수 없습니다. 그래서 S-401 시간 초과 1~3단계를 다시 할지, 임시 인자 없이 EditMode 판정 테스트와 코드 리뷰로 갈음할지는 사용자가 결정할 사항입니다. 15곳의 `IsSteamInitialized` 확인 가운데 Steam 콜백 안의 것(351, 397, 399, 610, 620, 633, 734)은 `RunCallbacks`가 초기화된 뒤에만 돌기 때문에 지금은 항상 참입니다. 하지만 S-404가 `IsSteamInitialized`의 뜻을 바꿀 예정이므로 이 리팩터링에서 지우지 않습니다. 가장 비용이 맞는 시점은 S-404나 S-707 착수 때입니다(어차피 이 파일을 2PC로 다시 검증합니다).

**확신도.** 중간. 구조의 이득은 분명합니다. 다만 늦은 응답 정리는 여러 차례 리뷰로 다듬어진 미묘한 코드여서, 옮기는 과정의 실수는 2PC에서만 드러날 수 있습니다.

### F3. 로비 생성·입장 실패 출구 아홉 개를 두 개의 정리 함수로 모읍니다 (우선순위 보통, 확신도 높음)

**위치.** `OnLobbyCreated` 382-435(실패 출구 여섯 개 가운데 로비를 떠나는 네 개), `OnLobbyEntered` 458-521(실패 출구 여섯 개 가운데 응답 실패를 뺀 다섯 개).

**근거.** 로비에 들어간 뒤 쓸 수 없게 된 경우의 정리가 세 가지 모양으로 손으로 쓰여 있습니다. 생성 쪽은 400(`if (IsSteamInitialized) SteamMatchmaking.LeaveLobby`), 408과 431(`SteamMatchmaking.LeaveLobby`), 422(public `LeaveLobby(createdLobbyId)`, 이 경로만 `OnLobbyClosed`를 내고 NGO 종료를 시도하고 `로비를 나갑니다.`를 남김)로 서로 다릅니다. 입장 쪽 다섯 곳(472, 482, 492, 502, 518)은 모두 `LeaveLobby(lobbyId)` + `OnLobbyFailed(LobbyJoinFailed)`인데, 로그 줄과 정리 줄의 순서가 섞여 있습니다. 그 결과 이 파일의 `OnLobbyFailed?.Invoke`가 28곳이 되었습니다.

**문제.** 422만 다른 정리 함수를 부르는 이유는 코드로도 주석으로도 설명되지 않습니다. 읽는 사람은 "생성 실패 때 `OnLobbyClosed`가 나가야 하나"를 스스로 판단해야 합니다. 새 검사를 하나 넣을 때마다 세 가지 모양 가운데 하나를 골라 복사하게 됩니다.

**제안.**

```csharp
/// 만든 로비를 쓰지 못할 때: 그 Steam 로비만 떠나고(NGO·화면은 건드리지 않는다) 실패를 알린다.
private void AbandonCreatedLobby(CSteamID lobby, LobbyFailure failure, string reason)
{
    if (SteamBootstrap.IsSteamInitialized) SteamMatchmaking.LeaveLobby(lobby);
    Debug.LogError(reason);
    OnLobbyFailed?.Invoke(failure);
}

/// 들어간 로비를 쓰지 못할 때: 로비를 떠나고(NGO 종료·대기방 닫기 포함) 참가 실패를 알린다.
private void AbandonJoinedLobby(CSteamID lobby, string reason)
{
    Debug.LogError(reason);
    LeaveLobby(lobby);
    OnLobbyFailed?.Invoke(LobbyFailure.LobbyJoinFailed);
}
```

`OnLobbyCreated`와 `OnLobbyEntered`는 `if (조건) { AbandonX(...); return; }` 한 줄 검사가 이어지는 직선 코드가 됩니다. 471의 소유자 변경은 Warning이므로 그 한 곳만 직접 두거나 로그 수준을 인자로 받습니다.

**동작 보존 근거.** 입장 쪽은 지금과 같은 호출을 같은 순서로 합니다. 생성 쪽에서는 422만 `LeaveLobby(id)`에서 `SteamMatchmaking.LeaveLobby`로 바뀝니다. 그 경로에서 `LeaveLobby(id)`가 추가로 하던 일을 확인하면 모두 효과가 없습니다. `currentLobbyId = Nil`은 437 전이라 이미 Nil입니다. NGO `Shutdown`은 406에서 실행 중이 아님을 확인했으므로 일어나지 않습니다. NGO 연결 감시는 호스트 경로라 없습니다. `OnLobbyClosed` → `ReturnToCreateRoomPanel`은 호스트가 아직 대기방에 들어가지 않아 이미 방 만들기 화면입니다. 남는 차이는 `로비를 나갑니다.` 로그 한 줄입니다.

**이득.** 약 25줄이 줄고 실패 출구의 의미가 둘로 이름 붙습니다. F1·F2와 같은 PR에서 하면 `SteamLobby`는 약 650~680줄이 됩니다.

**위험과 재검증 범위.** 씬 변경은 없습니다. EditMode·PlayMode 전체 스위트를 실행합니다. 실패 경로는 Steam 없이 재현하기 어려워 2PC 자동 테스트 정상 흐름으로 회귀만 확인합니다. F1·F2와 같은 2PC 실행 한 번으로 덮습니다.

**확신도.** 높음.

### F4. SteamLobby가 UI 팝업을 직접 엽니다: 초대 팝업을 UI로 돌려보냅니다 (우선순위 보통, 확신도 높음)

**위치.** `SteamLobby.cs` 12(`[SerializeField] UI_Popup friendInvitePopup`, LobbyScene.unity:2605), 328-333(`UIManager.Instance.OpenPopup` → `GetComponent<UI_Popup_FriendInvite>().Init(SendInvite)`).

**근거.** `SteamLobby`는 실패를 이벤트(`OnLobbyFailed`)로 내보내고, 오류 팝업은 `UI_LobbyCanvas`가 엽니다(119-130). 그런데 초대 경로에서만 `SteamLobby`가 UI 싱글턴과 팝업 프리팹, 팝업 컴포넌트 타입을 직접 압니다. `UIManager.Instance`를 쓰는 비 UI 클래스는 프로젝트 전체에서 `SteamLobby` 하나입니다.

**문제.** 같은 클래스 안에서 "UI에 알린다"와 "UI를 직접 만든다"가 섞여 있습니다. 그래서 `SteamLobby`가 Steam 로비와 NGO 오케스트레이터로 깔끔하게 남지 못하고, UI 층의 `UIManager`·`UI_Popup` 구조(F6)를 정리할 때도 `SteamLobby`를 함께 고쳐야 합니다. 이 의존 때문에 `SteamLobby`를 UI 없이 테스트하기도 어렵습니다.

**제안.** 이미 있는 이벤트 통로를 재사용합니다. 버튼 바인딩(LobbyScene.unity:2904-2905 `SteamLobby.InviteFriends`)은 그대로 둡니다.

```csharp
// SteamLobby
/// Steam 오버레이가 꺼져 있어 게임 안 친구 목록으로 초대해야 할 때. UI가 목록을 열고 SendInvite로 초대한다.
public event Action OnFriendPickerRequested;
public void InviteFriends()
{
    // 308-321 그대로
    if (isOverlayEnabled) SteamFriends.ActivateGameOverlayInviteDialog(currentLobbyId);
    else OnFriendPickerRequested?.Invoke();
}
// 지움: friendInvitePopup 필드, UIManager·UI_Popup·UI_Popup_FriendInvite 의존

// UI_LobbyCanvas
[Tooltip("Steam 오버레이가 꺼져 있을 때 여는 친구 초대 팝업 프리팹.")]
[SerializeField] private UI_Popup friendInvitePopup;
// OnEnable/OnDisable에서 OnFriendPickerRequested 구독·해제
private void OpenFriendPicker() =>
    UIManager.Instance.OpenPopup(friendInvitePopup).GetComponent<UI_Popup_FriendInvite>().Init(steamLobby.SendInvite);
```

**동작 보존 근거.** 같은 프레임에, 같은 프리팹, 같은 콜백(`SendInvite`)으로 팝업이 열립니다. 캔버스가 꺼진 동안(인게임)에는 이벤트를 놓치지만, Invite 버튼도 같은 캔버스 안에 있어 눌릴 수 없으므로 차이가 없습니다. `UIManager.Instance`가 null이면 지금은 330에서 NRE가 나는데, 같은 식을 옮기면 같은 동작입니다.

**이득.** `SteamLobby`가 UI 타입을 하나도 모르게 됩니다. 팝업을 여는 곳이 `UI_LobbyCanvas` 하나로 모여 F6의 `UIManager` 흡수가 가능해집니다.

**위험과 재검증 범위.** 씬 변경이 있습니다. `UI_LobbyCanvas`에 새 필드를 추가하고 FriendInvitePopup.prefab의 `UI_Popup`(fileID 4943901066891555717, guid fd27bf60…)을 지정합니다. `SteamLobby`의 `friendInvitePopup:` YAML 줄(2605)은 다음 저장 때 빠집니다(남아 있어도 무해). `LobbySceneSetupTests`에 `errorPopup` 검사(99-102)와 같은 모양으로 `friendInvitePopup`에 `UI_Popup_FriendInvite`가 있는지 검사를 더합니다. 수동 확인은 1PC Steam으로 충분합니다. S-701 [수동] 검증에서도 실제로 이 팝업 경로("초대 → 친구 팝업 목록")가 나왔습니다. 실제 초대 수락은 `SendInvite`가 바뀌지 않으므로 2PC가 필요 없습니다.

**확신도.** 높음.

### F5. 화면 상태를 정하는 경로가 둘입니다: 모든 로비 변화를 RefreshPanels 하나로 렌더링합니다 (우선순위 보통, 확신도 중간)

**위치.** `UI_LobbyCanvas.cs` 37-41(`OnLobbyReady` → `ActiveWaitingRoomPanel`, `OnLobbyClosed` → `ReturnToCreateRoomPanel`), 54와 95-103(`RefreshPanels`, `LobbyReturnRules.ShowsWaitingRoom`), 132-137(`OnErrorConfirmed`), 173-176과 183-186(슬롯 선택 삼항식 두 벌). `SteamLobby.cs` 48-49(이벤트 두 개).

**근거.** 처음에는 이벤트(push)만으로 패널을 바꿨습니다. S-702/S-706에서 캔버스가 인게임 동안 꺼져 이벤트를 놓치는 문제가 생기자, 켜질 때 상태에서 패널을 다시 계산하는 pull 경로(`RefreshPanels`)를 덧붙였습니다. 지금은 같은 결정(대기방이냐 방 만들기냐)이 세 곳에서 내려집니다. 이벤트 핸들러 두 개, 상태 함수 하나, 그리고 `OnErrorConfirmed`의 특수 규칙(`!IsInLobby`면 방 만들기)입니다. 그런데 `OnErrorConfirmed`의 본문은 도달 가능한 모든 상태에서 아무것도 바꾸지 않습니다. 대기방은 `IsInLobby`일 때만 열리고(호스트 437→441, 게스트 511→514→669), 로비를 떠나는 유일한 경로인 `LeaveLobby`가 항상 `OnLobbyClosed`를 내거나(켜져 있을 때) 켜질 때 `RefreshPanels`가 다시 계산합니다. 따라서 "캔버스가 켜져 있고 로비 밖이면 이미 방 만들기 화면"이 항상 성립합니다.

**문제.** 이벤트 쪽 핸들러가 상태와 무관하게 패널을 바꾸므로, 새 이벤트를 추가하거나 이벤트 순서가 바뀌면 화면이 상태와 어긋날 수 있습니다. S-706이 바로 그런 버그였고, 지금 구조는 그 버그를 고친 것이지 그런 버그가 생길 수 없게 만든 것이 아닙니다. AutoTest(`IsWaitingRoomOpen`)와 `InGameSceneFlow`(106)가 이 패널 상태를 판정 근거로 쓰므로, 화면이 상태와 맞는 것이 중요합니다.

**제안.** 패널은 상태의 함수 하나로 그리고, 이벤트는 "다시 그려라"는 신호로만 씁니다.

```csharp
// UI_LobbyCanvas
steamLobby.OnLobbyReady  += RefreshPanels;   // 또는 SteamLobby에서 두 이벤트를 LobbyStateChanged 하나로 합친다
steamLobby.OnLobbyClosed += RefreshPanels;
private void RefreshPanels()
{
    var manager = NetworkManager.Singleton;
    bool room = manager != null && LobbyReturnRules.ShowsWaitingRoom(steamLobby.IsInLobby, manager.IsServer, manager.IsConnectedClient);
    createRoomPanel.SetActive(!room);
    waitingRoomPanel.SetActive(room);
    if (!room) return;
    startButton.SetActive(manager.IsServer);
    foreach (var o in manager.SpawnManager.SpawnedObjectsList)
        if (o.TryGetComponent(out LobbyPlayer p)) SlotFor(p).Bind(p);
}
private UI_PlayerSlot SlotFor(LobbyPlayer p) => p.OwnerClientId == NetworkManager.ServerClientId ? playerSlotHost : playerSlotClient;
// ShowLobbyError: Init(message, RefreshPanels)  // OnErrorConfirmed 삭제
```

`ShowsWaitingRoom`은 이름과 달리 대기방 복귀 전용 규칙이 아니라 로비 화면 전체의 규칙입니다. Online 리뷰어 영역인 `LobbyReturnRules`에서 로비 쪽으로 옮길지는 그쪽 판단과 맞춥니다.

**동작 보존 근거.** NGO 2.13.3 소스로 확인했습니다. 게스트의 `ClientConnected` 콜백은 `IsConnectedClient = true`(NetworkSceneManager.cs:2382) 다음에 불립니다(:2406). 호스트는 `StartHost`가 `SetRole(true, true)`로 `IsServer`를 동기로 켭니다(NetworkManager.cs:1455). 따라서 `OnLobbyReady` 시점에 `ShowsWaitingRoom`은 항상 참이고, 지금의 `ActiveWaitingRoomPanel`과 같은 일을 합니다. `OnLobbyClosed`는 `currentLobbyId = Nil` 뒤에 나오므로 항상 방 만들기입니다. `OnErrorConfirmed`를 `RefreshPanels`로 바꾸면 대기방에서 확인을 누른 경우(호스트의 `OtherPlayerLeft`) 슬롯을 한 번 더 바인딩한다는 차이만 있습니다(같은 이름·아바타가 다시 그려집니다). 이것도 원치 않으면 확인 콜백을 null로 둘 수 있습니다(위 불변식에 따라 결과가 같습니다).

**이득.** 화면 결정이 한 곳에 모이고 핸들러 두 개와 특수 규칙 하나가 사라집니다. S-706 계열 버그가 구조적으로 생길 수 없습니다. `SteamLobby`의 이벤트 두 개를 하나로 합칠 수 있습니다(구독자는 캔버스뿐입니다. AutoTestRunner는 `OnLobbyFailed`만 씁니다).

**위험과 재검증 범위.** 씬 변경은 없습니다. PlayMode `LobbyCanvasTests`(방 만들기 쪽)와 전체 스위트를 실행합니다. 대기방 쪽은 Steam이 필요합니다. 2PC 자동 테스트가 양쪽 `IsWaitingRoomOpen`과 `STATE room`을 보므로 F1~F3과 같은 2PC 실행 한 번으로 덮습니다. 오류 팝업 확인 동작은 1PC로 확인합니다(Steam 없이 Create Room → 오류 팝업 → OK → 방 만들기 화면).

**확신도.** 중간. 동치 논증은 NGO 콜백 순서에 기대고 있습니다. 소스로 확인했지만 2PC 확인 전까지는 중간으로 둡니다.

### F6. 얇은 UI 추상화: 빈 UIBase, 거의 안 쓰이는 UIManager 스택 (우선순위 낮음, 확신도 높음)

**위치.** `UIBase.cs` 3-6, `UI_LobbyCanvas.cs` 6, `UI_Popup.cs` 3; `UIManager.cs` 7-11, 47-64; `UI_Popup_Error.cs` 28-32.

**근거.** `UIBase`는 필드도 메서드도 없는 MonoBehaviour입니다. 타입으로 쓰는 곳이 없고(`: UIBase` 두 곳 외 grep 0), GUID(eb3651d7…)를 참조하는 씬·프리팹도 없습니다. `UIManager`는 싱글턴, 팝업 루트, 스택을 가지는데, 여는 쪽은 둘(`SteamLobby.InviteFriends`, `UI_LobbyCanvas.ShowLobbyError`)이고 닫는 쪽은 `UI_Popup.Close` 하나입니다. `CloseAllPopups`(58-64)는 호출하는 곳이 없습니다. 스택이 주는 유일한 동작인 "맨 위가 아니면 닫지 않는다"(51)는 조용한 실패입니다. `UI_Popup_Error.Confirm`은 `Close()`가 무시되어도 `onConfirm`을 부르므로(30-31), 맨 위가 아닌 오류 팝업의 OK를 누르면 콜백은 돌지만 팝업은 남습니다. S-403 리뷰에서 "UI로 발생 불가"로 판단해 고치지 않은 경로입니다. 팝업 프리팹은 `UI_Popup`과 구체 컴포넌트를 형제로 붙이고, 호출하는 쪽이 `OpenPopup(prefab).GetComponent<구체>()`로 꺼냅니다(SteamLobby 331, UI_LobbyCanvas 129, UI_Popup_Error 30). 그래서 필드 타입(`UI_Popup`)이 실제 계약(구체 팝업)을 드러내지 못합니다.

**문제.** 기능이 하나도 없는 기반 클래스와 쓰이지 않는 스택 규칙이 "UI 프레임워크가 있다"는 인상을 주지만, 실제로 하는 일은 프리팹 하나를 루트 아래에 만들고 지우는 것입니다.

**제안.** 바로 할 일: `UIBase.cs`와 `.meta`를 지우고 `UI_LobbyCanvas`, `UI_Popup`을 `MonoBehaviour`에서 바로 상속하게 합니다. 쓰이지 않는 `CloseAllPopups`도 지웁니다. F4 뒤의 선택 사항: 팝업을 여는 곳이 캔버스 하나뿐이면 `UIManager`를 캔버스로 흡수합니다. 캔버스에 `[SerializeField] Transform popupRoot`(씬 `UI_PopupRoot`, 1242765892)와 `Instantiate`를 두고, `UI_Popup.Close`는 `Destroy(gameObject)`로 만듭니다. 이때 FriendInvitePopup.prefab:1021-1022의 `UI_Popup.Close` 바인딩은 메서드 이름이 그대로이므로 영향이 없습니다. 필드 타입을 구체 팝업(`UI_Popup_Error` 등)으로 바꾸는 것은 권하지 않습니다. 직렬화된 참조가 `UI_Popup` 컴포넌트를 가리키므로 타입이 바뀌면 참조가 끊겨 씬에서 다시 지정해야 합니다. O-08의 앞으로 만들 화면(캐릭터·챕터 선택, 결과 화면)이 팝업 관리자를 함께 쓸 계획이면 `UIManager`는 남기고 `UIBase` 삭제만 합니다.

**동작 보존 근거.** `UIBase`는 직렬화 필드가 없어 기반 클래스를 바꿔도 직렬화 데이터가 바뀌지 않습니다. `UIManager` 흡수는 스택 규칙이 도달 가능한 동작에 영향을 주지 않는다는 S-403 판단에 기댑니다.

**이득.** `UIBase` 삭제는 비용이 0입니다. `UIManager` 흡수는 전역 싱글턴 하나와 71줄을 지웁니다.

**위험과 재검증 범위.** `UIBase` 삭제: 컴파일과 EditMode·PlayMode 스위트만 확인합니다. `UIManager` 흡수: LobbyScene에서 `UIManager` GameObject(1564-1612)를 지우고 캔버스 필드를 추가하고, `InGameSceneSetupTests:135`의 `UIManager` 검사를 정리합니다. 1PC로 오류 팝업(Steam 없이 Create Room)과 친구 팝업이 뜨고 닫히는지 확인합니다. 2PC는 필요 없습니다.

**확신도.** 높음. 흡수 여부는 앞으로의 UI 계획에 달려 있습니다.

### F7. 준비 판정 규칙과 LobbyPlayer 조회가 MonoBehaviour 네 곳에 흩어져 있습니다 (우선순위 낮음, 확신도 중간)

**위치.** `SteamLobby.cs` 787-804(`CheckAllPlayerReady`: `ConnectedClientsList` → `PlayerObject` → `LobbyPlayer.isReady`, `MIN_PLAYER`), `UI_LobbyCanvas.cs` 79-83(`SpawnedObjectsList`에서 `LobbyPlayer` 찾기), 141-149(로컬 `LobbyPlayer` 찾기). 범위 밖이지만 같은 조회: `InGameSceneFlow.cs` 234-237, `AutoTestRunner.cs` 553-570.

**근거.** "인원이 차고 모두 준비했는가"는 게임 시작을 막는 규칙인데, `SteamLobby` 안의 private MonoBehaviour 코드이고 테스트가 없습니다. 이미 후보로 올라 있는 S-705(시작 실패를 호스트 아님·인원 부족·준비 안 됨으로 나눠 로그)는 정확히 이 판정을 사유별로 나눠야 합니다. 또 "지금 스폰된 LobbyPlayer들"과 "로컬 LobbyPlayer"를 구하는 코드가 네 파일에 따로 있습니다. `LobbyPlayer`가 이미 `OnNetworkSpawn`/`Despawn`에서 static 이벤트를 내는데도 그렇습니다.

**제안.** S-705를 진행할 때 함께 합니다. 순수 `LobbyStartRules.Check(bool isServer, int connectedCount, int readyCount) → { Ok, NotHost, NotEnoughPlayers, NotReady }`를 만들고 EditMode로 테스트합니다. `StartGame`은 이 결과로 로그 수준을 고르기만 합니다. 조회 중복은 `LobbyPlayer`에 static `Spawned` 목록(스폰 때 추가, 디스폰 때 제거)을 두어 정본 하나로 줄일 수 있습니다. 이 프로젝트는 Enter Play Mode에서 도메인을 다시 로드하므로(EditorSettings `m_EnterPlayModeOptions: 0`) static 목록이 Play 세션 사이에 남지 않습니다.

**동작 보존 근거.** `CheckAllPlayerReady`를 사유 enum으로 바꾸면 Ok 판정은 지금과 같습니다(인원 2 이상, 모든 연결 클라이언트에 준비된 `LobbyPlayer`). 레지스트리로 바꾸는 것은 완전한 동치가 아닙니다. 디스폰 대기 중인 플레이어나 플레이어 오브젝트가 아직 없는 연결 클라이언트에서 미세한 차이가 생길 수 있습니다. 그래서 `CheckAllPlayerReady`는 지금처럼 `ConnectedClientsList` 기준을 유지하고, 레지스트리는 UI·AutoTest 조회에만 쓰는 것이 안전합니다.

**이득.** S-705의 사유 구분이 테스트된 규칙이 됩니다. LobbyPlayer 조회 정본이 하나가 됩니다.

**위험과 재검증 범위.** `StartGame` 버튼 바인딩(LobbyScene.unity:2252-2253, LobbySceneSetupTests.cs:125-126)은 이름을 유지하면 영향이 없습니다. S-705 자체의 재검증 범위 안에서 처리됩니다(1PC 호스트 혼자 시작 시도 로그 확인, 2PC 정상 시작은 자동 테스트).

**확신도.** 중간.

### F8. Steam 아바타 표시가 슬롯 두 곳에 서로 다른 수명 규칙으로 복제되어 있습니다 (우선순위 낮음, 확신도 높음)

**위치.** `UI_PlayerSlot.cs` 15-17, 29-30, 36-39, 75-77, 87-91, 108-132; `UI_SteamFriendSlot.cs` 13-15, 19, 32-33, 38-48, 50-53.

**근거.** 두 슬롯이 각자 `Callback<AvatarImageLoaded_t>`를 만들고, `SteamAvatarUtility.GetSteamAvatar`로 텍스처를 만들어 `RawImage`에 넣고, 이전 텍스처를 지웁니다. 규칙은 서로 다릅니다. `UI_PlayerSlot`은 새 텍스처가 null이어도 이전 것을 지우고 비웁니다(110-112). `UI_SteamFriendSlot`은 null이면 이전 것을 유지하고(43), 파괴될 때 텍스처를 지우지 않습니다(50-53, 아래 의심 버그).

**제안.** 비 MonoBehaviour 도우미 `SteamAvatarImage`(생성자에 `RawImage`, `Show(CSteamID)`, `Clear()`, `Dispose()`가 텍스처와 콜백을 모두 정리)를 두고 두 슬롯이 하나씩 가집니다. 프리팹에 컴포넌트를 더하지 않으므로 프리팹 변경이 없습니다. 두 슬롯의 null 처리 차이는 지금 동작을 보존하려면 옵션으로 남겨야 합니다. 차이를 없애는 것은 동작 변경이므로 제안하지 않습니다.

**이득.** 텍스처 수명 규칙이 한 곳에 모이고 누수가 구조적으로 막힙니다. 줄 수 이득은 크지 않습니다(약 20줄).

**위험과 재검증 범위.** 프리팹 변경은 없습니다. 1PC Steam으로 대기방 슬롯과 친구 팝업의 아바타 표시를 확인합니다. 알려진 빈 아바타 흰 사각형 문제는 범위 밖이며 이 제안으로 바뀌지 않습니다.

**확신도.** 높음(중복 사실). 우선순위는 낮습니다.

## 4. 권장 순서

1. `UIBase`를 삭제합니다(F6 앞부분). 씬 영향은 없고, 스위트만 실행합니다.
2. 한 PR(또는 S-404/S-707 착수 PR)에 F1 → F3 → F2를 순서대로 넣습니다. 각 단계마다 EditMode·PlayMode를 실행하고, 마지막에 2PC 자동 테스트 `return-room` 1회와 S-401 기본 흐름 6~8단계를 실행합니다. F2의 시간 초과 수동 재확인 여부는 사용자가 정합니다.
3. F4 → F5(UI) 순서로 합니다. F4는 씬 필드 하나와 1PC 확인이고, F5는 2단계의 2PC 실행에 얹습니다.
4. F6의 `UIManager` 흡수와 F7·F8은 앞으로의 UI 계획(O-08)과 S-705 진행 때 결정합니다.

예상 결과: `SteamLobby.cs`는 875줄에서 약 600~650줄로 줄고, 순수 C# `LobbyRequest`/`LobbyRequestRules` 약 90줄과 EditMode 테스트가 추가됩니다. 공개 API(`CreateLobby`, `JoinLobby`, `LeaveLobby()`, `StartGame`, `InviteFriends`, `SendInvite`, `IsInLobby`, `CurrentLobbyId`, `HOST_STEAM_ID_KEY`, `OnLobbyFailed`)와 버튼 바인딩 이름은 유지됩니다.

검토했다가 뺀 후보:

- `SteamLobby`를 `SteamLobbyHost`/`SteamLobbyGuest`/`NgoSession` MonoBehaviour로 나누는 분해: 공유 상태 때문에 상호 참조만 늘어 뺐습니다.
- 버튼 바인딩을 모두 캔버스 경유로 통일: 씬 바인딩 세 개와 테스트 고정을 바꾸는 비용에 비해 이득이 작아 뺐습니다.
- `LobbyFailure`가 인게임 끊김 알림(`OtherPlayerLeft` 등, LobbyMessages.cs:17-24)까지 담는 이름 드리프트: 실해가 없어 뺐습니다.

## 5. 의심 버그 (증거 있는 것만)

- **친구 초대 팝업의 아바타 텍스처 누수.** `UI_SteamFriendSlot.Bind`(32)와 `ReloadAvatar`(42-47)가 `new Texture2D`로 만든 텍스처를 `loadedAvatar`에 두지만, `OnDestroy`(50-53)는 콜백만 정리하고 `Destroy(loadedAvatar)`를 하지 않습니다. 팝업을 닫으면(`UIManager.ClosePopup` → `Destroy(popup.gameObject)`) 슬롯은 사라지지만 친구 수만큼의 텍스처가 남습니다. LobbyScene은 내려가지 않고 인게임 씬도 Additive라 자동 `UnloadUnusedAssets`가 일어나지 않으므로, 오버레이가 꺼진 환경에서 Invite를 누를 때마다 누적됩니다. 같은 역할의 `UI_PlayerSlot`은 `UnBind`(75)에서 지웁니다. 심각도는 낮습니다(대형 아바타 184×184 RGBA 약 130KB × 친구 수 × 연 횟수). 수정은 `OnDestroy`에 `if (loadedAvatar != null) Destroy(loadedAvatar);` 한 줄입니다. SPEC 항목 추가를 제안합니다.
