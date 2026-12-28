# Koi AI 최종 구현 계획

## 1. Z 키 길게 눌러 아이템 버리기

- `PlayerControls.inputactions`의 플레이어 Action Map에 Z 키 전용 Hold 액션을 추가한다. Hold가 완료될 때 한 번만 버리며, 키를 놓았다가 다시 눌러야 다음 버리기가 동작한다. 짧게 누르거나 선택 슬롯이 비어 있으면 처리하지 않는다.
- 버릴 대상은 현재 선택해 들고 있는 아이템 한 개로 한다. `InventorySystem`의 선택 슬롯과 `PlayerController.CurrentWeaponController` 연결을 확인해 대상 아이템을 찾고, Hold 완료 시에도 같은 아이템을 들고 있는지 확인한다.
- 해당 아이템의 `ItemProp`을 플레이어 앞의 안전한 위치로 던진다. `ItemPropDropper`의 생성 및 점프 연출을 검토하고, 착지 후 기존 줍기 흐름으로 다시 획득할 수 있게 한다.
- RM #33에서 `Main Camera`에 `ItemProp` 레이어를 포함하고, 각 `ItemData`의 월드 메시와 머티리얼을 드랍에 적용한다. `ItemProp`끼리의 충돌만 레이어 설정에서 제외한다. 드랍 착지 레이는 다른 아이템, 캐릭터, 발사체를 제외하고 환경 표면을 찾는다.
- 유효한 배치 위치와 월드 아이템 생성을 확인한 뒤 기존 인벤토리 제거 경로로 슬롯, 장착 상태, HUD를 갱신한다. 생성에 실패하면 인벤토리를 유지한다. 팝업이나 씬 전환으로 입력이 해제될 때 진행 중인 Hold도 취소한다.
- 검증은 짧게 누르기, 길게 누르기, 계속 누르고 있기, 빈 슬롯, Hold 중 슬롯 이동, 벽 앞에서 버리기, 떨어진 아이템 다시 줍기 순으로 진행한다.

## 2. 사람형 적 한 종류 추가

- `InGameScene`의 `--Enemies` 아래 `Enemy_Bodyguard`와 `Enemy_Spiro` 인스턴스에서 프리팹 연결과 씬 오버라이드를 비교한다. `AIBrain`, `AIBrainData`, `AISystem` 흐름을 따라 탐지, 이동, 공격, 복귀, 피격 및 사망을 확인한다.
- 사람형 `Enemy_Bodyguard`를 기반으로 새 프리팹 또는 Variant를 만들어 `--Enemies` 아래에 배치한다. 기존 AI 기능과 전이 조건을 재사용하고, 새 적의 모델·Animator 연결 및 필요한 스탯을 새 에셋이나 Variant에서 설정한다.
- Play Mode에서 플레이어 감지, 추적, 공격, 감지 범위 이탈 후 복귀, 피격과 사망을 확인한다. 기존 Bodyguard와 Spiro에도 변경 영향이 없는지 확인한다.

## 3. 2스테이지 탐지와 산소 발생기·배관 휠

- V 키의 `Player.UseChip`은 `ChipController`를 통해 `DetectMaskRendererFeature`의 탐지 효과를 구동한다. 현재 마스크는 `Detectable` 레이어를 대상으로 하므로, 렌더 필터에 플레이어가 현재 있는 스테이지 조건도 적용한다. 구역 진입이나 계단 통과로 실제 층을 갱신하고, 최초 진입·이동·씬 재진입에도 올바른 스테이지가 적용되게 한다. `StairsController`의 퀘스트 완료와 계단 열림은 층 이동 판정과 구분한다.
- 스테이지마다 탐지 대상을 에디터에서 지정하고, 현재 스테이지의 `Detectable` 대상만 V 탐지 마스크에 포함한다. 가까이 접근할 때 표시되는 기존 상호작용 아웃라인과 입력 흐름을 유지한다.
- 2층 `Map/_Level/Prefab_Room_Small_01/Wall_Console_01_Large`를 산소 발생기 제어 컴퓨터로 사용한다. Unity Editor에서 해당 인스턴스의 위치와 상호작용 지점을 확인하고, 기존 `PlayerInteractor`와 `IPlayerInteractable` 패턴에 맞춰 트리거, 표시 대상 Renderer, 산소 발생기 제어 참조를 연결한다.
- 2스테이지에서 V로 컴퓨터를 찾고, 컴퓨터와 상호작용해 산소 발생기를 끈 뒤 배관 휠을 돌리는 순서로 진행한다. 컴퓨터는 전원 상태를, 휠은 조작 가능 여부와 회전·완료 상태를 표시한다. 두 조작의 완료 조건을 퀘스트 흐름에 연결해 반복 입력으로 진행도가 중복 반영되지 않게 한다.
- Play Mode에서 다른 층 탐지 대상이 표시 범위에서 빠지는지, 층 이동 후 탐지 대상이 바뀌는지, 컴퓨터 전원 차단과 휠 회전이 순서대로 완료되는지 확인한다. 휠 선조작, 반복 조작, 씬 재진입도 확인한다.

## 4. 보스 한 종류 추가

- 1·2스테이지의 클리어 안내는 계단으로 연결한다. 3스테이지 적 처치 후 Roi 구출(B), 구출 후 탈출 안내를 표시한다. 구출을 마치고 조작 캐릭터가 서쪽 출구 또는 Control Room 연결 문에 접근하면 각 문의 `Door_Left_01`과 `Door_Right_01`이 반대 방향으로 1.6초 동안 열린다. 문과 스테이지 계단의 NavMesh 장애물은 각 개방 애니메이션 완료 시 해제한다.
- `InGameScene`의 보스 진입 트리거는 `Prefab_Corridor_Large_03` 바닥 모서리 (-208.97, 7.75, -27.65) 안쪽의 (-200, 9.05, -16)에 둔다. 서쪽 출구가 열린 후 살아 있는 조작 캐릭터의 물리적 진입 이벤트에서 5초 Timeline을 한 번 재생한다. 카메라는 해당 캐릭터의 캡슐 상단보다 2m 높고 복도 진행 방향 기준 최소 7m 뒤에서 시작한다. 키가 큰 캐릭터는 캡슐 높이의 1.1배만큼 뒤로 물러난다. `FinalBossEncounter`가 카메라 위치와 회전을, Timeline이 보스 공개를 구동한다. 첫 인트로는 진입 직전 Koi와 Roi의 월드 위치와 회전을 유지한다. 종료 후 조작과 동료 AI를 복구하고 보스 체력 UI를 표시한다. 전멸 후 재도전 때는 두 캐릭터를 전투 체크포인트에 배치한 뒤 인트로를 시작한다.
- Medium(Koi)과 Large(Roi) NavMesh에는 문 개방 통로, 전개된 두 스테이지 계단과 Control Room 연결·하단 계단의 실제 경사 콜라이더를 반영한다. 재베이크 시 해당 문 패널·계단 렌더 소스를 제외하고, 전개 자세의 스테이지 계단 BoxCollider 두 개 및 Control Room 경사 BoxCollider 두 개를 소스로 사용한다. 동료는 조작 캐릭터까지 NavMesh 경로 거리가 6m를 넘으면 추적을 시작해 4m 이내에서 멈춘다. Rigidbody 동료에는 물리 중력과 선형 감쇠 상한 0.5를 적용해 달리면서 계단을 내려갈 수 있게 한다. 조작권을 넘길 때 기존 물리 설정과 캐릭터 중력 제어를 복구한다.
- 보스 체력은 1200에서 시작한다. 1페이즈는 사격 → 순간이동 → 검 공격, 50% 이하에서 예고가 있는 충격파와 무기 강화를 한 번 실행한다. 2페이즈는 검 연격 후 후퇴 사격, 검 투사체 후 예측 공격, 짧은 사격 후 순간이동 기습, 잔상 순간이동 후 마무리 베기를 순환한다. 공격은 범위·예고·회복 시간을 Inspector에서 조정하며 피해 데이터와 판정은 `WeaponData`/`ProjectileData` 및 `Health`를 사용한다.
- 동료는 적을 감지한 상태에서도 복귀 거리를 우선 판단한다. 리더까지 완전한 NavMesh 경로를 구할 수 있으면 경로 길이로 판단하고, 경로를 구할 수 없는 동안에는 수평 거리로 추종을 시도한다. 포위 목표는 리더 기준 수평 4m 이내다. 동료는 실제 이동 후보까지의 완전한 경로와 그 위치에서 장착 무기로 맞힐 수 있는지를 확인한다. 적 발밑에 경로가 없어도 리더 주변 후보에서 교전할 수 있다. 현재 위치나 허용된 후보에서 공격할 수 있으면 리더의 공유 타겟을 우선한다. 공유 표적이 현재 위치와 허용된 이동 후보 모두에서 공격 불가능하면, 피격 시 기존 공격자 후보 평가를 허용한다. 리더가 새로 공유한 표적을 동료가 공격할 수 없으면 동료는 기존 피격 잠금을 유지한다. 현재 피격 잠금 대상이 살아 있고 교전 가능하면 교전 불가능한 공격자가 그 잠금을 덮어쓰거나 시야 상실 타이머를 초기화하지 않는다. 교전 가능한 공격자는 기존 규칙대로 잠금을 교체할 수 있다. 동료의 피격 시 타겟·방어·상태는 즉시 갱신하고, 잠금 대상의 시야 상실 시간은 정규 AI 업데이트에서 렌더 프레임당 한 번 누적한다. 시야 회복이나 잠금 갱신으로 타이머가 초기화되면 다음 프레임부터 다시 누적한다. 포위 경로가 끊기거나 리더 주변 6m를 벗어나면 제자리에서 공격 가능 여부를 판단한다. 동료 Cannon은 발사할 포탄의 레이어와 콜라이더 쌍을 적용해 고정 물리 스텝에서 첫 폭발 트리거를 예측한다. 트리거 콜백의 폭발 중심에서 피해 범위와 보스 전투 상태·발사자·공격 원점의 승인 조건을 확인한 뒤 탄과 쿨다운을 소모한다.
- 보스 연사 중 동료 방어는 충전 시점부터 손 소켓과 조준에 맞춰 갱신되는 궤적을 사용한다. 발사 시 궤적을 확정하고 투사체가 비행하는 구간까지 판정하며, 공격이 중단되면 남은 경고를 지운다.
- 충격파, 예측 타격, 투사체 연사와 낫 공격은 실제 피해 범위와 공격 시점에 맞춰 동료의 가드 또는 회피를 시작한다. 투사체 연사는 다음 물리 틱에 적용할 조향으로 몸통 이동을 예측하고, 이후 경로 방향 속도와 NavMesh 가감속으로 남은 경로를 검사한다. 남은 비행이 0.35초 이내이면 첫 틱부터 기존 수평 속력을 첫 구간 방향으로 돌릴 수 있다. 예측 변위만큼 캡슐 시작점을 매 틱 옮겨 충돌을 검사한다. 이후 NavMesh 조향도 적용 직전에 충돌, 활성 위협, 남은 경로를 다시 검사한다. 조향이 차단되거나 안전한 후보가 없으면 수평 속도와 기존 경로를 지운다. 회피가 유효한 동안 다음 물리 틱에서 후보를 다시 검사한다. 같은 렌더 프레임에서 이어지는 틱도 적용하며, 안전한 경로를 설치하면 그 틱에 검증된 첫 조향을 적용한다. 물리 틱 전에 현재 렌더 델타를 읽는다. 같은 렌더 프레임의 연속 물리 틱은 마지막 발사체 위치에서 시작하는 동일한 탄 구간을 적용 전 몸통 자세와 예상 이동 범위에 대조한다. 남은 조향 명령 수는 매 틱 검증하고, 이후 프레임의 탄 구간은 시간 범위로 추정한다. 충돌 스윕, 조향 검증 또는 경로 위협으로 차단된 목표에는 거절 사유, 위협, 차단 당시 위치를 기록한다. 같은 물리 틱에서는 좌표가 같은 후보에만 검증 결과를 재사용한다. 다른 후보는 자체 경로와 활성 위협을 검사한다. 이후 틱에 해당 목표를 다시 검토할 때는 정지 상태에서도 현재 탄 구간과 공격 시점, 첫 조향과 충돌 스윕, 남은 경로에 겹친 활성 위협을 검사한다. 차단 사유가 남으면 제외를 유지하고 경로가 안전해지면 그 목표의 제외를 해제한다. 완전 경로를 계산할 수 없으면 해당 목표의 기존 거절 기록을 미확정 상태로 유지한다. 거절한 위협이 종료되거나 차단 위치에서 벗어나면 해당 기록은 만료된다. 도착 전에는 수평 정지 허용 범위를 실제 탄 반경과 함께 검사하고, 도착 후에는 실제 몸통 위치를 검사한다. 경로와 정지 위치가 안전하면 기존 경로를 유지한다. 네이티브 회피 경로가 끊기면 수평 조향을 중단하고, 마지막 목표까지 완전한 경로를 다시 검증한 뒤 적용한다. 검증한 완전 경로의 `SetPath` 성공 시에만 이동 목표를 확정한다. 마지막 위협이 취소되거나 종료되면 방어를 해제한다. 교전 대상에 묶인 방어는 대상 변경·사망 및 조작권 전환 때 종료하며, 보스 재도전은 이전 공격의 방어 상태를 초기화한다.
- 첫 진입의 공유 인벤토리, 보유 아이템 수량, 캐릭터별 장비 선택 및 장전·예비 탄약을 저장한다. 조작 캐릭터만 사망하면 생존자에게 제어를 전달하고 Tab에서 사망한 대상은 선택할 수 없다. 인트로 도중이면 5초 연출이 끝날 때 생존자에게 제어를 전달한다. 전원 사망 시 `GameOverWindow.SetCustomDeathHandler`가 인벤토리와 Koi/Roi의 최대 체력을 복원하고 보스 HP를 초기화한 뒤 같은 전투 Timeline을 다시 재생한다.
- 보스 처치는 `FinalBossEncounter.BossDefeated`와 직렬화된 완료 이벤트로 후속 흐름에 연결한다. 엔딩 크레딧은 RM #20에서 연결한다.

## 5. 일시정지 화면과 설정 화면

### 스크립트 분석 및 입력

- 수정 전에 `InputService`, `PlayerControls.inputactions`, `PopUpManager`, 인게임 팝업, `LobbyPresenter`, `LoadingScreenPresenter`, `AsyncSceneChanger`, 오디오·저장 코드를 다시 검토한다. Action Map, 팝업 스택, 시간 제어, 씬 전환의 소유자와 수정 대상 파일을 확정한다.
- 인게임 UI에 `PopUpWindow_Canvas` 기반 일시정지 화면을 추가하고 `PopUpManager.ChangePopUpState`에 연결한다. 화면 버튼은 **설정**, **게임 메뉴로 돌아가기**, **닫기** 세 개로 구성한다.
- 인게임에서 일시정지 화면을 열 때는 Esc 전용 Pause 액션을 사용한다. C가 연결된 `Global.Cancel`의 기존 닫기 동작을 유지하며, Esc 한 번으로 다른 팝업이 닫히면서 일시정지 화면까지 열리는 중복 처리를 막는다. 설정을 열면 팝업 스택에서 설정이 먼저 닫히고 일시정지 화면으로 돌아오게 한다.
- 일시정지 중에는 게임 진행과 플레이어 입력을 멈추고 UI 입력과 페이드는 unscaled time에서도 동작하게 한다. 설정을 여닫는 동안 일시정지 상태를 유지하고, 게임 재개 및 메뉴 복귀 시 이전 시간 배율과 필요한 입력 상태를 복구한다.

### 설정 서비스와 UI

- `SettingService`를 설정 데이터 및 적용의 공통 진입점으로 만든다. `DontDestroyOnLoad`로 유지하고 씬을 오갈 때 중복 인스턴스를 방지한다. 설정 데이터와 적용 로직을 서비스에 두고 씬의 UI 참조는 각 화면에서 관리한다.
- 별도의 설정 UI 클래스에서 탭, 과목별 표시, 입력 이벤트를 관리한다. 메뉴는 enum의 `Graphic`, `Sound`, `Info` 세 값으로 구성한다. 인게임 일시정지 화면과 로비 설정 화면이 같은 `SettingService`를 사용하게 한다.
- `Graphic`과 `Sound`의 조정 항목, `Info`의 표시 항목은 기존 그래픽·오디오·저장 구조를 확인한 뒤 확정한다. 앱 재실행 후에도 설정을 저장할지 여부와 저장 경로는 구현 착수 시 확인한다.

### 게임 메뉴로 돌아가기

- **게임 메뉴로 돌아가기**를 누르면 `InGameScene → LoadingScreenScene → LobbyScene` 순서로 전환한다. 로딩 화면의 Timeline과 진행 UI가 동작하도록 `SceneReference` 및 `AsyncSceneChanger` 흐름을 재사용한다.
- 현재 `LoadingScreenPresenter`는 직렬화 참조로 `InGameScene`을 읽는다. 메뉴 복귀 요청에는 `LobbyScene`을 목적지로 한 번만 전달해 로딩 화면이 소비하도록 설계한다. 기존 `LobbyScene → LoadingScreenScene → InGameScene` 진입 경로도 검증한다.
- 씬 전환 중에는 버튼 중복 실행을 차단하고, 인게임 UI와 입력 상태를 정리한다. 로비 진입 후 로비 Action Map과 설정 서비스 재사용을 확인한다.
- Play Mode에서 Esc로 열기, C 입력으로 열리지 않는지 확인, 설정 열기·닫기, 닫기 버튼으로 게임 재개, 메뉴 복귀 시 로딩 화면 표시, 로비에서 설정 값 유지, 재입장 후 Esc 및 플레이어 입력 정상 동작을 확인한다.

## 6. 3스테이지 Roi 구출 연출, 말풍선, 적 전투 전환 및 캐릭터 전환

### 현재 씬·에셋 상태 분석

- **3스테이지 배치**: `InGameScene`에 `Friend/Roi`, `--Enemies/Enemy_Human_02`, `--Enemies/Enemy_Human_03`, `CM/CM_DollySpline_Storyboard`(CinemachineSplineDolly), `CM/SplineContainer`가 배치되어 있다.
- **Roi 상태**: 씬의 `Roi` 및 `Assets/ImportedPacks/cyber-girl/Roi.prefab`에 `Animator` 컴포넌트가 아직 붙어 있지 않다. `Assets/ImportedPacks/cyber-girl/AC_Roi.controller`는 `A_Roi_Laying`(0.67s, `loop=True`, `speed=0.5`) → `hasExitTime=True, exitTime=1.50` → `A_Roi_Laying_Seizure`(5.00s, `loop=False`) 두 상태만 연결되어 있다. 추가로 `A_Roi_Idle`, `A_Roi_Running`, `A_Roi_Jump`, `A_Roi_Hit`, `A_Roi_Dying`, `A_Roi_Pistol_AimingIdle`, `A_Roi_Rifle_*`, `A_Roi_Sword_*` 등 플레이어블용 클립 18종이 존재한다.
- **Enemy_Human_02 / 03 상태**:
  - `Enemy_Human_02`: `Skin_GunPistol`이 제거되어 있고 `AIWeaponAim`의 `_weapon`, `_weaponPivot`, `_firePoint`가 모두 `null`이라 `Awake()`에서 초기화 에러 로그를 남기고 비활성화된다. `AC_Enemy_Human_02.controller`에는 `A_Human_02_Idle`(13.90s, `loop=False`)만 있고 `A_Human_02_Reaction`(5.70s, `loop=False`)과 전투 상태가 빠져 있다.
  - `Enemy_Human_03`: `mixamorig:RightHand` 아래에 `Skin_GunPistol`이 아직 남아 있으며 `AIWeaponAim`에도 연결되어 있다. `AC_Enemy_Human_03.controller`에는 `A_Human_03_Idle`(12.17s, `loop=False`)만 있고 `A_Human_03_Reaction`(4.90s, `loop=False`)과 전투 상태가 빠져 있다.
  - 공용 전투 컨트롤러인 `AC_Enemy_Human_01.controller`는 `NavigationController`가 제어하는 `Idle_Anim`(Bool), `Run_Anim`(Bool), `CurrentXMove`(Float), `CurrentZMove`(Float) 4개 파라미터와 `Idle`, `Patrol`, `Chase` 상태로 구성되어 있다.

### Enemy_Human_02 / 03 무기 처리 방침

- **권장 방식(선배치 후 비활성화)**: 런타임에 총기를 새로 생성(`Instantiate`)하고 `AIWeaponAim` 직렬화 필드를 동적으로 꽂는 대신, 에디터에서 `Enemy_Human_02`에도 `Enemy_Human_01`/`03`과 동일하게 `Skin_GunPistol`과 `FirePoint`를 미리 배치·연결해 둔다. (`Enemy_Human_03`의 기존 `Skin_GunPistol` 연결은 유지한다.)
- **연출 중 비활성화 → 연출 종료 후 활성화**:
  - 고문 연출 시작 전(초기 상태)에는 `Enemy_Human_02`와 `Enemy_Human_03`의 `AIBrain`, `AIWeaponAim`, 총기 오브젝트(`Skin_GunPistol`)를 비활성화해 맨손 상태로 `Idle`/`Reaction` 연출만 수행하게 한다. 이 방식은 `AIWeaponAim.Awake()`의 직렬화 참조 누락 에러를 방지하고, 런타임 리플렉션이나 동적 바인딩 없이 안정적으로 전환할 수 있다.
  - 연출이 끝나고 전투로 전환되는 시점(또는 Animation Event/전투 진입 콜백)에 `Skin_GunPistol.SetActive(true)`와 함께 `AIBrain.enabled = true`, `AIWeaponAim.enabled = true`를 켜서 즉시 `Enemy_Human_01`과 동일한 전투 AI로 합류시킨다.

### Animator 작업 계획

1. **Roi (`AC_Roi.controller` 및 씬 `Roi` 연결)**
   - 씬의 `Roi` 오브젝트(및 `Roi.prefab`)에 `Animator` 컴포넌트를 추가하고 `Roi_T-PoseAvatar`와 `AC_Roi.controller`를 연결한다.
   - 고문 연출 구간에서 수동 `ExitTime=1.50`에만 의존하지 않고 `PlaySeizure`(Trigger) 파라미터를 추가한다. `A_Roi_Laying`은 루프 대기하고, 연출 컨트롤러가 `Human_02`/`Human_03`의 `Reaction` 중간 또는 종료 시점에 `PlaySeizure`를 발동해 `A_Roi_Laying_Seizure`(5.00s)로 정확히 동기화한다.
   - 구출 후 플레이어블 전환을 대비해 `A_Roi_Running` 등 이동/전투 클립의 `Loop Time` 설정을 점검하고, 기존 `PlayerController`의 Animator 파라미터 구조와 맞춘 전투/이동 레이어 또는 전용 플레이어블 상태를 정리한다.
2. **Enemy_Human_02 / 03 (`AC_Enemy_Human_02`, `AC_Enemy_Human_03`)**
   - 파라미터 추가: 연출용 `PlayReaction`(Trigger), `EndCutscene`(Bool 또는 Trigger) + 전투용 `Idle_Anim`(Bool), `Run_Anim`(Bool), `CurrentXMove`(Float), `CurrentZMove`(Float).
   - 상태 구성:
     - `Cutscene_Idle` (`A_Human_02_Idle` / `A_Human_03_Idle`, 연출 대기 중 끊기지 않도록 필요 시 `Loop Time` 확인)
     - `Cutscene_Idle` → (`PlayReaction` Trigger) → `Cutscene_Reaction` (`A_Human_02_Reaction` 5.70s / `A_Human_03_Reaction` 4.90s)
     - `Cutscene_Reaction` → (`EndCutscene` 또는 연출 종료 시 전이) → `Combat_Idle` (`rifle aiming idle`)
     - `Combat_Idle` ↔ `Patrol` ↔ `Chase` 서브머신(또는 상태)을 `AC_Enemy_Human_01.controller`와 동일한 파라미터·BlendTree 구조(`Assets/ImportedPacks/Human/PublicHumanAndHuman_01/Rifle/`의 Rifle 클립)로 연결해 `NavigationController`가 그대로 구동할 수 있게 한다.

### 연출씬 자동 사각형 말풍선 대화 시스템

- **UI 구조**: 마우스 클릭으로 넘기는 대화창 대신, 기존 `UIFollowToObject` / `UIManager.ViewPortToAnchoredPoint` 및 `CanvasGroup` + DOTween 페이드 패턴을 재사용한 `CutsceneSpeechBubbleUI`(사각형 배경 `Image` + `TMP_Text` + `CanvasGroup`)를 제작한다.
- **자동 연출 흐름(`Stage3TortureCutsceneController`)**:
  - 대사 목록(`CutsceneDialogueLine`: 화자 타입/앵커 `Transform`, 대사 내용, 시작 오프셋 또는 선행 대기 시간, 표시 지속 시간)을 Inspector에서 직렬화 데이터로 관리한다.
  - `UniTask` 기반 시퀀스로 다음을 순서대로 자동 실행한다(오브젝트 파괴/씬 전환 시 `CancellationToken`으로 정리):
    1. `CM_DollySpline_Storyboard` 활성화 및 스플라인 카메라 이동 시작, `Human_02`/`03`은 `Cutscene_Idle`, `Roi`는 `A_Roi_Laying` 유지.
    2. `Human_02`, `Human_03`의 대사 말풍선을 순서대로 자동 Fade-In → 유지 → Fade-Out.
    3. 지정 시간 경과 후 `Human_02`, `Human_03`에 `PlayReaction` 트리거 발동 및 반응 대사 출력.
    4. `Reaction` 진행 중간~종료 타이밍에 `Roi`의 `PlaySeizure` 트리거 발동 및 `Roi` 발작 대사/비명 말풍선 출력.
    5. 연출 종료 시 모든 말풍선 숨김, `CM_DollySpline_Storyboard` 비활성화 및 플레이어 카메라 복귀, `Enemy_Human_02`/`03` 무기 오브젝트와 `AIBrain`/`AIWeaponAim` 활성화 및 `EndCutscene` 전이.

### Roi 구출 및 Tab 키 길게 눌러 캐릭터 전환·동료 AI

- **입력**: `PlayerControls.inputactions`의 `Player` Action Map에 `Tab` 키 Hold 액션(예: `SwitchCharacter`)을 추가한다. 1번(Z 키 버리기)과 동일한 Hold 패턴을 사용해 짧게 누름은 무시하고 Hold 완료 시 1회 전환한다.
- **해금 조건 및 구출 흐름**:
  - **근처 적 처치(퀘스트 연동)**: 별도 반경 탐색 대신 기존 퀘스트 시스템(`QuestData`의 ID 기반 처치 목표, 예: "Roi 근처 적 모두 죽이기" — `Enemy_Human_02` 1명 + `Enemy_Human_03` 1명)을 사용해 두 적의 처치 완료 여부를 판별한다. 해당 퀘스트(또는 처치 목표)가 완료되기 전에는 `Roi`를 구출할 수 없다.
  - **상호작용 구출(`B` 키)**: 퀘스트 처치 조건이 완료된 뒤, 모니터·산소 차단기와 동일한 `PlayerInteractor` / `BaseInteractable` 상호작용(`B` 키)으로 `Roi`를 구출한다. 구출 시 `Roi`가 기상(`Rescue` 트리거)해 아군 동료 AI로 합류하며 캐릭터 전환이 해금된다. 해금 전에는 `Tab` 입력이 동작하지 않는다.
- **플레이어 ↔ 동료 AI NPC 역할 스왑(Koi / Roi 공존)**:
  - 단순히 외형만 바꾸는 것이 아니라 **Koi와 Roi 두 캐릭터가 모두 필드에 존재**하며, 플레이어가 직접 조종하지 않는 나머지 한 캐릭터는 **동료 AI NPC**로 동작해 플레이어를 따라다니고 적과 함께 교전한다.
  - 기존 `AIBrain`, `NavigationController`, `AIWeaponAim`, `NavMeshAgent`, `Health`, `EntityIdentity` 구조를 재사용해 각 캐릭터가 **플레이어 제어 모드**와 **동료 AI 모드**를 전환할 수 있도록 구성한다.
  - **플레이어 제어 측**: `PlayerController`, 입력 구독, Cinemachine 카메라 `Follow`/`LookAt` 타겟, HUD(체력·무기·스킬 UI) 바인딩을 활성화하고, `AIBrain`·`NavMeshAgent`·`AIWeaponAim`은 비활성화한다.
  - **동료 AI 측**: `PlayerController`·입력 구독을 비활성화하고 `AIBrain`·`NavMeshAgent`·`AIWeaponAim`을 활성화한다. 동료 AI는 아군(`Friend`/`Player` 태그·레이어)을 공격하지 않도록 타겟 필터를 분리해 적(`Enemy`)만 탐지·공격하게 한다.
  - **동료 AI 행동 흐름**: 플레이어가 공유한 적을 우선하며, 현재 위치나 도달 가능한 NavMesh 위치에서 교전할 수 있는 타깃이 있으면 추종 중에도 즉시 추격·공격한다. 공격 위치와 경로는 리더 추종 반경과 독립적이다. 교전할 타깃이 없으면 리더까지의 경로 거리가 6m를 넘을 때 복귀를 시작하고 4m 안에서 종료한다.
  - **전환 시 동기화**: `Tab` Hold 완료 시 현재 조종 캐릭터와 동료 AI 캐릭터의 역할을 서로 맞바꾸며, 카메라 타겟·HUD(체력/장비 표시)·`PlayerInteractor` 기준점·Animator 상태를 새 조종 캐릭터 기준으로 갱신한다. 전환 중 사망 상태인 캐릭터로는 전환할 수 없도록 가드한다.

### 세부 작업 순서 (단계별 구현·검증)

의존성이 꼬이지 않도록 아래 4단계로 나누어 한 단계씩 구현하고 검증한다.

1. **1단계 — 에셋·프리팹·Animator 기반 세팅**: `Roi`에 `Animator`와 `Roi_T-PoseAvatar`·`AC_Roi`를 연결하고, `Enemy_Human_02`에 `Skin_GunPistol`·`FirePoint`·`AIWeaponAim` 참조를 채워 초기화 에러를 없앤다. `AC_Enemy_Human_02`/`03`에 연출 파라미터(`PlayReaction`, `EndCutscene`)와 공용 전투 상태(`Idle`, `Patrol`, `Chase`)를 구성하고, `AC_Roi`의 `PlaySeizure` 및 이동 클립 Loop 설정을 점검한다. (검증: Play Mode 시작 시 콘솔 에러 없음, Animator 상태 전이 확인)
2. **2단계 — 고문 연출, 자동 말풍선, 적 전투 전환**: `CutsceneSpeechBubbleUI`와 `Stage3TortureCutsceneController`를 구현해 스플라인 카메라(`CM_DollySpline_Storyboard`), `Human_02`/`03` `Reaction`, `Roi` `Seizure`, 자동 말풍선 Fade-In/Out을 동기화한다. 연출 종료 시 `Skin_GunPistol`·`AIBrain`·`AIWeaponAim`을 켜고 전투 상태로 전이시킨다. (검증: 연출 시작 → 말풍선 → 전투 전환까지 Play Mode 확인)
3. **3단계 — Roi 구출 합류 및 동료 AI NPC**: ID 기반 처치 퀘스트("Roi 근처 적 모두 죽이기": `Enemy_Human_02` 1명, `Enemy_Human_03` 1명) 완료 후에만 `BaseInteractable` 상호작용(`B` 키)으로 `Roi`를 구출할 수 있게 한다. 구출 시 `Roi`가 기상해 아군 동료 AI로 합류하며, 적 전용 타겟 필터와 플레이어 추종(`CompanionFollow`)을 붙여 `Roi`가 Koi를 따라다니며 적을 공격하는지 단독 검증한다. (검증: 처치 전 구출 불가, 처치 퀘스트 완료 후 `B` 키 구출 → `Tab` 전환 없이 Roi 동료 AI 추종·교전 확인)
4. **4단계 — Tab Hold 캐릭터 전환 (Koi ↔ Roi 역할 스왑)**: `PlayerControls.inputactions`에 `Tab` Hold 액션을 추가하고, 두 캐릭터 간의 조종권(`PlayerController`/입력/카메라/HUD)과 동료 AI(`AIBrain`/`NavMeshAgent`/`AIWeaponAim`) 역할을 맞바꾸는 스왑 로직을 연결한다. (검증: 구출 전 `Tab` 차단, 구출 후 Koi ↔ Roi 반복 전환 및 남은 캐릭터 동료 AI 동작 확인)

## 구현 및 검증 순서

1. 인벤토리, 적 AI, 스테이지 구역, 팝업, 로딩 흐름, 3스테이지 연출·캐릭터 전환 구조를 확인하고 변경할 스크립트와 에셋 참조를 확정한다.
2. 아이템 버리기, 사람형 적, 2스테이지 상호작용, 보스, 일시정지·설정, 3스테이지 Roi 연출(말풍선·Animator·무기 전환·Tab 캐릭터 전환) 순으로 구현하고, 각 작업마다 Unity 컴파일 및 Console을 확인한다.
3. Play Mode에서 개별 기능을 확인한 뒤 2스테이지 진행, 3스테이지 구출 연출→전투 전환→Tab 캐릭터 전환, 로비 복귀·재입장을 이어서 테스트한다. 적, 상호작용, 말풍선·연출, 화면 전환 등 시각 확인이 필요한 결과를 캡처한다.

### RM #20/#21 항법 컴퓨터 및 엔딩 통합 (항목 30)

- **Unity 참조 확인** — RM20 작업트리의 `InGameScene`을 Edit Mode에서 읽었다. 아래 좌표는 월드 좌표이며 인스턴스 ID는 에디터 세션에 종속된다.

  | 역할 | 오브젝트 경로 | 월드 위치와 회전 |
  | --- | --- | --- |
  | 목적지 선택 컴퓨터 `ref:-108138:` | `Geometry/Map/_Level/Prefab_Control_Room/Wall_Console_01_Large` | 위치 `(53.83471, -10.24988, -70.85188)`, Euler `(0, 270, 0)` |
  | 탈출 Timeline 시작 바닥 `ref:-105464:` | `Geometry/Map/_Level/Prefab_Control_Room/Floor_Squared_01_6x6` | 피벗 `(32.23468, -10.24988, -49.25189)`, Euler `(0, 0, 0)`, 바닥 메시 중심 `(21.43468, -10.24988, -38.45190)` |
  | 크레딧 배경 위치 | `Ending_OutsideSpacePoint/CM_Ending_Outside` | 위치 `(75, -3, -60.1)`, Euler `(0, 90, 0)` |

- **씬 연결** — `Wall_Console_01_Large`의 `ShipNavigationComputer`에 기존 `ShipNavigationController`를 직렬화 참조로 연결했다. 자식 `ShipNavigationHotspot`의 트리거 Collider, `Detectable` 레이어, `PlayerInteractable` 태그를 기존 `PlayerInteractor`가 감지한다. `Ending_Sequence`는 지정 바닥의 Collider 중심에 두고, `CM_Ending_Timeline` 자식 Transform의 높이 1.7을 두어 Timeline의 루트 모션과 카메라 높이를 분리했다.
- **전면 창 통과와 크레딧** — `Camera Rig Move`는 10초 동안 로컬 +Z로 48m 전진한다. 월드 +X를 따라 렌즈가 `Porthole_01_Long/Glass`의 두 면(X 63.599m, 63.831m)을 통과하고 X 69.435m에 도달한다. Timeline은 이 선외 위치를 유지한 채 `Ending_OutsideSpacePoint`로 블렌드한다. 선외 카메라가 활성 카메라가 되고 블렌드가 끝난 뒤 1.5초가 지나면 크레딧 자동 스크롤을 시작한다.
- **한글 및 취소 입력** — 항법 창의 동적 텍스트와 크레딧에는 한글·라틴 글리프를 갖춘 기존 `TerrarumSansBitmap SDF_TMP_Static_GlobalKR`를 연결했다. 항법 창이 최상단에 있고 카운트다운 중이면 `Esc`가 기존 팝업 취소 흐름을 호출한다.
- **게임오버 우선순위** — 코르비스 확정 후 항법 창이 닫힐 때 전멸·퀘스트 실패 상태를 다시 확인한다. 정식 게임오버 흐름이 선외 전환이나 크레딧을 포함한 엔딩 도중 시작하면 엔딩을 취소하고 Timeline·카메라·크레딧을 정리한다. HUD를 복원하고 입력 및 시간 제어는 게임오버에 맡긴다. 로비 로딩을 시작한 뒤에는 `AsyncSceneChanger`가 전환을 완료하며, 실패로 인게임에 돌아오면 게임오버를 다시 확인하고 로비 전환 재시도 여부를 결정한다.
- **Play Mode 합격 조건** — 1·2스테이지에서 실제 상호작용으로 항법 창을 열어 버튼 호버와 현재 목적지 표시를 본다. 기본 목적지인 지구를 선택하면 탈출이 시작되지 않는다. 코르비스에서 5초 카운트다운을 시작해 ESC 또는 다른 목적지로 취소하고, 창을 닫아 플레이어 입력이 복구되는지 확인한다. 다시 코르비스를 선택해 확정하면 플레이어 입력이 잠기고 카메라가 지정 바닥에서 의도한 경로로 이동해야 한다. 별도의 선외 카메라로 전환한 뒤 배경 패널 없이 중앙 크레딧이 자동으로 스크롤하고, 종료 후 입력으로 `LoadingScreenScene`을 거쳐 `LobbyScene`으로 진입해야 한다. Console 및 화면 증거를 남기고 Unity를 Edit Mode로 돌린다.

## 7. 최신 확정 변경사항 및 v1.0 추가 과제 (2026-12-12)

- **도입부 스토리 정리 완료**: `Story_Chapter_01` 연결 및 `StoryGraph` 도입부 흐름(`Story_Chapter_01 → 02 → 03`) 정리를 완료했다.
- **전투 공식 및 속성 상성 기획 제외**: 무기 데미지·최종 피해 공식 및 4속성 상성(화염/빙결/번개/독)은 기획 범위에서 제외하고, 기존 `WeaponData`/`ProjectileData` 직접 데미지 체계를 유지한다.
- **v1.0 체력 회복 아이템(`생명수`) 구현 과제 (RM #6 상세 계획)**:
  - **프로젝트 폴더/파일 명명 규칙 (현행 코드·에셋 기준)**:
    - 스크립트 (`Assets/_KoiAI_Project/Assets/Scripts/Item/<아이템종류>/`): `<ItemName>Data.cs`, `<ItemName>Item.cs` (예: `Key/CrateKeyData.cs`, `Paper/PaperData.cs` → `HealPotion/HealPotionData.cs`, `HealPotion/HealPotionItem.cs`, 네임스페이스 `KoiAI.Item`).
    - 프리팹 (`Assets/_KoiAI_Project/Assets/Prefab/Item/<아이템종류>/`): `<ItemName>Item.prefab` (예: `Paper/SecurityGuideItem.prefab` → `HealPotion/HealPotionItem.prefab`).
    - ScriptableObject (`Assets/_KoiAI_Project/Assets/ScriptableObject/Item/<아이템종류>/`): `<ItemName>Data[_<번호/수량>].asset` (예: `Projectile/Player_BulletData_5.asset`, `CrateKey/CrateKeyData.asset` → `HealPotion/HealPotionData_01.asset`, `_02.asset`, `_03.asset`).
    - UI 아이콘 텍스처 (`Assets/_KoiAI_Project/Assets/UI_Texture/`): `T_Item_<이름>.png` (`TextureImporterType.Default`, `alphaIsTransparency=true`, 예: `T_Item_Bullet.png` → `T_Item_HealPotion.png`).
    - 월드 드랍 아이템 머티리얼 (`Assets/_KoiAI_Project/Assets/Shader_Material/ItemProp/`): `M_<이름>_Floating_Item.mat` (`Shader Graphs/SG_Floating`, 예: `M_FireCannonBall_Floating_Item.mat` → `M_HealPotion_Floating_Item.mat`).
    - 오디오 데이터/클립: `ScriptableObject/AudioData/Item/AD_*.asset`, `AudioSource/AudioClips/Item/AC_*.mp3`.
  - **기획/코드 근거 기반 스펙 확정 (제외 범위: RM #7~#11, 4속성 상성, 무기 데미지 공식)**:
    - **회복량·수량**: `기획/KoiAI_아이템 시스템 테이블.xlsx`(`Item_ID 20003~20005`) 및 `기획/KoiAI_게임 시스템 기획 요약.docx` 근거로 1회 회복량 `15` (`PlayerHealthData.MaxHealth = 100` 상한 클램프), 기본 획득 수량 `3` / `5` / `7` (`HealPotionData_01`~`_03`), 최대 스택 `30` (`_maxStackCount = 30`).
    - **드랍 연동 (고정 상자 + 적 랜덤 드랍)**:
      - 1스테이지 시작 상자 `InGameScene/Geometry/Map/_Props/Crate_01` (`pos=(-101.18, -28.25, -11.68)`, `SecurityGuideData` 보유)의 `_dropItems`에 `HealPotionData_01` (수량 3)을 100% 고정 드랍으로 연동한다.
      - `ItemPropDropper.cs`의 랜덤 드랍을 Fisher-Yates 부분 셔플 기반 균등 비복원 무작위 추출(유효 후보 필터링 및 `_minDropItemPropCount` ~ `_maxDropItemPropCount` 범위 적용)로 수정하고, 적 프리팹 5종(`Enemy_Spiro`, `Enemy_Bodyguard`, `Enemy_Human_01`에 `HealPotionData_01`, 3층 `Enemy_Human_02`/`03`에 `HealPotionData_02`) 모두 `_useRandomItemProp = true`로 연동한다(기존 리스트 엔트리 풀 방식 유지: Spiro 1~3/8개 약 25%, Bodyguard 1~3/5개 약 40%, Human_01~03 1~2/4개 약 37.5%).
    - **입력**: 기존 `PlayerControls.inputactions` 및 기획서(`F 키로 생명수 사용`)를 그대로 유지한다 (`Q/E` 보조 슬롯 선택, `F` 사용, `T` 상자 획득, `Z` 홀드 버리기).
  - **구현 항목**:
    1. `Health.cs`: 회복 시 `0 ~ MaxHealth` 클램프, 사망(`IsDead`) 상태 회복 차단 가드, 피해(`amount < 0`)일 때만 `_lastInstigator` 갱신(회복 시 기존 공격자 보존), 실제 회복 발생 시 `OnHealed` 이벤트 발행, `ChangeDelayHealth` 수명 안전(`AddTo(this)` 및 `instigator` 전달).
    2. `Slot.cs` / `ItemProp.cs` / `ItemPropDropper.cs`: `Slot.ClearSlot(true)`에서 `_item = null` 즉시 초기화 및 `ItemUI` GameObject 파괴 정리(F 연타 중복 사용 방지), `ItemPickUpEvent`/`ItemProp`/`ItemPropDropper`에 런타임 수량(`runtimeItemCount`) 전달 지원(Z 버리기 후 재획득 시 잔여 스택 수량 보존·복제 방지).
    3. `HealPotionData.cs` / `HealPotionItem.cs` (`ResourceBase` 상속): `_healAmount = 15f`, `_maxStackCount = 30`, `_healEffectPrefab`(`FX_HealPotion_Use.prefab`, `MedicalEffect1.prefab` 기반 누락 스크립트 제거), 선택적 `_useAudioData` 직렬화. `PlayerEquipment.ActivePlayer` 기준 `Health` 회복, 풀피(`CurrentHealth >= MaxHealth`)·사망·소진 상태 차단, 사용 시 1 차감 및 슬롯 수량 갱신, 0 도달 시 즉시 슬롯 제거(`RemoveItemInSlot`).
    4. `PlayerEquipment.cs` / `HealthBar.cs` / `HealthBarManager.cs`: `ActivePlayer` 공개 프로퍼티 제공, `SetActiveCharacter` 시 `HealthBarManager.RebindPlayerHealthBar` → `HealthBar.Rebind`로 HUD 체력바를 현재 `ActivePlayer`(`Koi`/`Roi`)에 동적 재바인딩, `PickUpItem`에서 `HealPotionData` 획득 시 기존 `HealPotionItem` 슬롯에 최대 스택 30까지 병합(초과분은 빈 슬롯 생성, 공간 부족 시 남은 수량 처리/획득 차단), `TryDropSelectedItem`에서 `HealPotionItem`의 현재 잔여 스택 수량(`CurrentCount`)을 런타임 수량으로 드랍, `OnUseItem`에서 `ActivePlayer` 기준으로 `HealPotionItem` 사용.
    5. **UI / 연출**: `T_Item_HealPotion.png` 아이콘(`DropTableItem` 및 `InventorySystem` `Resource_Slots` 표시), `M_HealPotion_Floating_Item.mat` + 캡슐 메시(월드 드랍 표시), `FX_HealPotion_Use.prefab`의 작고 부드러운 녹색 안개가 캐릭터 주위에서 위로 퍼진 뒤 사라짐, `HealthImageMaterialBar`의 `OnHealed` DOTween 회복 하이라이트 연출(캐릭터 전환 시 `ActivePlayer` 체력바에 연동). `PlayerEquipment`는 선택한 아이템의 `TryUseItem` 결과가 실패이면 공통 슬롯 좌우 흔들림을 재생한다. 사용이 거절된 아이템은 소모하지 않는다.
    6. **중복 무기 사용**: 기존 무기와 동일한 무기를 사용하면 탄약 슬롯 생성 성공 뒤에만 중복 무기를 소모한다. 인벤토리에 빈 슬롯이 없거나 Z-drop 후 재습득해 기본 탄약 생성이 억제(`SuppressDefaultAmmoCreationEnabled`)된 중복 무기이면 공통 슬롯 좌우 흔들림을 재생하고 중복 무기와 탄약 수량을 유지한다.
- **1~3스테이지 사망·퀘스트 실패 재도전 및 `QuestView` 버그 수정 완료 (RM-17)**:
  - **씬 전환 중단 복구** — 일시정지·로비에서 전환을 시작한 컴포넌트가 비활성화되면 확정 전 전환을 즉시 무효화한다. 일시정지 메뉴는 로딩 씬과 로비 씬의 빌드 등록 여부를 전환 전에 검사한다. 복귀 실패 시 전멸·퀘스트 실패 상태를 다시 확인해 해당 조건이면 알림을 재발행하지 않고 게임오버 창을 표시하고, 아니면 일시정지 창과 버튼, Global 입력을 복구한다. 로딩 화면은 다시 활성화될 때 기존 전환 정리를 기다린 뒤 진입 신호를 다시 받지 않아도 목적지 로드를 재개한다. 게임오버 창이 파괴되어 전환이 취소되면 원래 씬에서 다른 팝업이 없을 때 Player 입력과 생존 중 중지했던 캐릭터 제어를 함께 복구한다.
  - **사망 판정 및 자동 전환**: Roi 구출 전에는 Koi 사망 시 즉시 게임오버, 구출 완료 후에는 Koi·Roi 둘 다 사망해야 게임오버(`CharacterSwitchController.OnAllPlayersDead`). 한쪽만 사망하면 사망 캐릭터의 조작·AI·충돌만 비활성화(Koi `GameObject`와 공유 `PlayerEquipment` 유지, 동료 사망 시 슬롯 잠금 해제 및 조준 취소)하고, 현재 조종 캐릭터 사망 시 생존 캐릭터로 자동 전환하며 `HealthBarManager.RebindPlayerHealthBar`로 HUD 체력바(`HealthImageMaterialBar`, 체력 0 파괴 방지)를 재바인딩한다. 단, 생존 중 퀘스트 실패로 게임오버 제어가 이미 정지된 대기 구간에서는 사망 캐릭터만 `ApplyDeadState()` 처리하고 생존자 자동 전환·조작 재활성화·카메라 전환을 차단한다.
  - **`QuestView` 세부 목표 잔존 버그 수정 및 생존 중 퀘스트 실패 연동**: `QuestObjectiveController` 계열에 `UnsubscribeEvents()`를 추가하고 `QuestSystem.FailOuestObjective()`/`FailCurrentQuest()`에서 중복 실패를 가드한 채 `_inProgressObjectives`와 `_completedObjectives` 모두 이벤트 해제 및 풀 반환 후 `QuestView.FailView()`로 실패 상태를 즉시 표시하고 `QuestEvents.OnQuestFailed`를 발행한다. 플레이어가 생존한 상태에서 제한 시간 초과 등으로 퀘스트가 실패해도 순환·중복 호출을 차단한 채 열린 팝업·입력·생존 캐릭터 제어를 정리하고 퀘스트 실패 전용 부제목(`"퀘스트 목표 달성에 실패했습니다"`)으로 `GameOverWindow`를 오픈한다.
  - **게임오버 팝업 & 재시작 컷신 스킵**: `PopUpWindow_Canvas` 기반 `GameOverWindow`(0.8초 언스케일 딜레이, `PopUpManager.CloseAllPopUps()` 동기 정리, `C`/`Esc` 차단, 보스전 재시작 확장용 `SetCustomDeathHandler` 훅)를 추가하고, `다시 시작` 시 `LoadingScreenNavigation` 1회성 `skipStartCutScene` 플래그로 `GameManager.SkipStartCutScene()`을 실행하며, 컷신 연동 일회성 `FadeInOutColor`(`HealthBar`/`HealthBar_Outline`)를 즉시 완료해 재시작 직후 HUD 체력바가 바로 표시되도록 한다. 또한 `DetectMaskRendererFeature.UnregisterStageZone()`에서 씬 언로드 시 탐지 캐시를 초기화한다. (`KoiAI/Setup GameOver Popup (InGameScene)` 에디터 툴로 `Canvas_Base`에 배치)

### RM #12 동료 교전 거리와 사망 연출

- Roi는 `SwordData.AttackRange` 안에서 검 공격 자세로 접근한다. Koi는 기존 탐지 거리와 총기 사거리 또는 Cannon 포탄의 속도·수명으로 계산한 거리 안에서 사격 간격을 확보한다. 정면에서 공격할 수 없으면 표적 주변 여러 각도와 거리의 후보를 탐색한다. Koi는 두 사격 간격을 우선하고, 모두 실패해 현재 위치에서도 공격할 수 없을 때 더 가까운 후보를 검사한다. 이동 후보는 실제 사격·탄도 판정, 보스 위험 구역 검사와 완전한 NavMesh 경로 검사를 통과해야 한다. 활성 보스 회피는 추적에서 복귀로 전환되는 동안 경로와 이동 제어를 유지한다.
- 최종 보스는 공중 또는 순간이동 중 피격으로 사망해도 전투 위치에 대응하는 바닥에서 `Death` 상태를 한 번 재생한다. 사망 동작의 스킨 메시와 바닥 접점을 맞춘다. 재생이 끝났을 때 Koi와 Roi 중 한 명만 사망 상태면 해당 캐릭터만 보스 파티 시작 위치에서 최대 체력으로 부활하고 동료 AI로 복귀한다. 이후 기존 처치 이벤트와 스테이지 완료 흐름을 순서대로 실행한다.
- 보스 치명타와 파티 전멸이 같은 프레임에 발생하면 발생 순서와 관계없이 전멸을 우선하며 보스 체크포인트에서 재도전한다. 전멸 시 승리 이벤트와 동료 부활을 실행하지 않는다.
- Roi는 `Dying` 자세에서 스킨 메시의 바닥 접점을 맞춘다. Koi는 기존 몸체와 머리 파츠로 분리 연출을 재생하고, 보스전 재시도 시 원래 자세를 복원한다.
