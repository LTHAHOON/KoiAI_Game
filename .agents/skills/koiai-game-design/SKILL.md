---
name: koiai-game-design
description: >-
  Koi AI 프로젝트의 확정 기획서(세계관, 1~3스테이지 및 보스전 루프, 사망/재도전 규칙,
  전투·강화 규칙, 아이템 테이블)와 최종 결과보고서(아키텍처, 구현 현황, 최적화,
  추후 확장 과제) 레퍼런스. 게임 기획, 밸런스, 스테이지 흐름, 사망/리스폰, 보스전,
  문서 작성 작업 시 참조한다.
---

# Koi AI 기획 및 구현 현황 레퍼런스

## 1. 게임 개요 및 장르

- **제목**: Koi AI (`Koi` 사랑 + `AI` 감정을 가진 로봇)
- **장르**: 스테이지형 3D SF 액션 로그라이트 TPS (싱글, PC, 핵심 타겟 10~20대)
- **배경/스토리**: 인간에게 재점령된 자원 행성 코르비스(Corvis). 로봇 주인공 **Koi (PRV-W350)**가 불법 암거래로 납치된 동료 **Roi (PRV-H200)**를 구하기 위해 3개 층 우주선에 잠입해 미션을 수행하고 Roi를 구출한 뒤 최종 보스를 처치한다.
- **유사 게임 참고**: 아크러너, 리스크 오브 레인 2, 크랩 챔피언스 (조합형 성장과 빠른 템포는 살리고, 비주얼 노벨 도입부 + 영상 튜토리얼 + 조작 가이드로 진입장벽 완화).

## 2. 스테이지 루프 및 사망/재도전 규칙 (최신 확정)

- **도입부 스토리 (`StoryScene`)**: `Story_Chapter_01` 연결 및 `StoryGraph` 도입부 흐름 정리 완료 (`Story_Chapter_01 → 02 → 03` 순차 재생).
- **1스테이지 (몰래 강해지기)**: 상자에서 보안 가이드 문서(비밀번호) 탐색 → 모니터 해킹 미니게임으로 탐지 칩(V) 해금 → 1층 적 11기 처치 → 2층 계단 개방.
- **2스테이지 (산소 따위 내겐 중요하지않아)**: 2층 상자에서 산소 발생기 접근 코드 탐색 → 전원 차단 및 배관 핸드휠(Space 홀드) 잠금 → 2층 적 9기 처치 → 3층 계단 개방.
- **3스테이지 (로봇도 감정이 있어!)**: 스플라인 카메라·자동 말풍선 컷신 → `Enemy_Human_02`/`03` 처치 → Roi 구출(B) → `Tab` 전환 및 동료 AI 합류 → 서쪽 문 접근 시 활성 상태의 좌우 문짝이 반대 방향으로 이동 → 보스 진입 구역.
- **최종 보스전 (RM #12)**: 서쪽 출구 개방 후 살아 있는 조작 캐릭터가 `InGameScene` 복도의 진입 구역에 물리적으로 들어오면 5초 Timeline이 한 번 시작된다. 카메라는 캐릭터 캡슐 상단보다 2m 높고 복도 진행 방향 기준 최소 7m 뒤에서 보스 쪽으로 이동한다. 첫 인트로 종료 후 생존자를 전투 위치로 옮겨 1200 HP 보스와 교전한다. 1페이즈에서 사격·순간이동·검 공격을 순서대로 사용하고, 체력 50% 이하에서 예고 충격파와 무기 강화를 한 번 실행한 뒤 2페이즈 패턴을 순환한다. 처치 시 `FinalBossEncounter.BossDefeated`를 발행한다.
- **동료 이동 (RM #12)**: Roi 구출 후 서쪽 출구와 Control Room 연결 문은 조작 캐릭터가 접근하면 열린다. 두 문과 두 스테이지 계단은 개방 애니메이션 완료 시 동료 경로를 연다. Koi와 Roi는 문과 계단의 NavMesh 경로를 따라 이동한다.
- **동료 교전 (RM #12)**: 조작 캐릭터와 6m보다 멀어지면 4m 이내로 복귀하는 동안 추종을 우선한다. 완전한 NavMesh 경로가 있는 적과 교전하며, 포위 위치와 경로를 조작 캐릭터 주변 추종 범위 안으로 제한한다.
- **사망 및 재도전 규칙** (기존 "3장의 패널티 카드 선택" 기획은 **제외**):
  - **1~3스테이지 사망 및 퀘스트 실패 (구현 완료 — RM-17)**: Roi 구출 전에는 Koi 사망 시, 구출 후에는 Koi·Roi 모두 사망 시(`CharacterSwitchController.OnAllPlayersDead`) 현재 퀘스트를 실패 처리(`QuestSystem.FailCurrentQuest()`, 완료·진행 세부 목표 UI 전부 풀 반환)하고 0.8초 뒤 `GameOverWindow` 팝업을 표시한다. 플레이어가 생존한 상태에서 제한 시간 초과 등으로 퀘스트가 실패(`QuestEvents.OnQuestFailed`)해도 순환·중복 호출을 차단한 채 플레이어 제어·열린 팝업·입력을 정리하고 퀘스트 실패 전용 부제목으로 `GameOverWindow`를 표시한다. 한쪽만 사망하면 생존 캐릭터로 자동 전환하고 HUD 체력바를 재바인딩한다. `다시 시작` 선택 시 `LoadingScreenScene → InGameScene` 1스테이지부터 오프닝 컷신과 컷신 연동 HUD 체력바 페이드를 스킵·즉시 완료해 재시작하며, `게임 메뉴로 돌아가기` 선택 시 `LobbyScene`으로 복귀한다.
  - **전환 중단 복구 (RM-17)** — 로딩 화면은 재활성화 시 목적지 로드를 재개한다. 일시정지 메뉴는 로딩 씬과 로비 씬의 빌드 등록 여부를 전환 전에 검사한다. 복귀 실패 시 전멸 상태를 다시 확인해 전멸했으면 알림을 재발행하지 않고 게임오버 창을 표시하고, 생존자가 있으면 일시정지 창과 버튼, Global 입력을 복구한다. 게임오버 전환이 취소되고 창까지 파괴된 경우 원래 씬에 다른 팝업이 없으면 Player 입력을 복구한다.
  - **최종 보스전 사망 (RM #12)**: 조작 캐릭터 사망 시 생존자에게 자동 전환하며 사망자는 Tab으로 선택할 수 없다. 인트로 중 사망했으면 연출 종료 후 생존자에게 조작을 넘긴다. 전원 사망 시 `GameOverWindow.SetCustomDeathHandler`가 첫 진입의 Koi/Roi 아이템 스냅샷과 두 캐릭터 및 보스의 최대 체력을 복원하고 같은 씬의 보스 등장 Timeline부터 재시작한다.
- **아이템 획득 구조**: 맵 내 상자는 랜덤 배치가 아닌 **고정 배치**이며, **적이 사망할 때 드랍하는 아이템이 랜덤**이다 (`ItemPropDropper` Fisher-Yates 부분 셔플 기반 랜덤 드랍 수정 완료).

## 3. 전투·강화 규칙 및 데이터 테이블

- **전투 피해 규칙**: 무기 데미지·최종 피해 공식 및 4속성 상성(화염/빙결/번개/독)은 기획에서 제외하며, 기존 `WeaponData`/`ProjectileData` 직접 데미지 체계를 유지한다.
- **강화 비용**:
  - 1회 강화: `무기 레벨 * (강화석 2 + 링크 코어 5)`
- **데이터 테이블** (`기획/KoiAI_아이템 시스템 테이블.xlsx`):
  - 무기 아이템 테이블: 28행 (`Item_ID` `10000`~, `Sword` 등)
  - 자원 아이템 테이블: 26행 (`Item_ID` `20000`~; 상자 키, 생명수, 탄약, 슬롯 확장팩, 강화석, 링크 코어 등)
    - `생명수` (`Item_ID` `20003~20005`, 회복량 15, 수량 3/5/7, 최대 스택 30): RM #6/#9에서 `HealPotionData`/`HealPotionItem`, `Health` 회복 상한·사망 가드·`_lastInstigator` 보호, `ActivePlayer` 기준 `F` 키 사용 및 스택 처리, 1스테이지 `Crate_01` 고정 드랍, `ItemPropDropper` Fisher-Yates 랜덤 드랍 개편 및 적 프리팹 5종 연동, 회복 VFX/HUD 연출을 구현 완료했다.
    - RM #6 후속 연출은 캐릭터 주위에 작게 올라오는 녹색 안개를 사용한다. 인벤토리에서 아이템 사용이 거절되면 해당 슬롯이 좌우로 흔들리며 수량을 유지한다.
    - 중복 무기 사용으로 탄약을 받는 경우 탄약이 인벤토리에 추가된 뒤 중복 무기를 소모한다. 빈 슬롯이 없거나 Z-drop 후 재습득해 기본 탄약 생성이 억제된 중복 무기이면 사용을 거절하고 공통 슬롯 좌우 흔들림과 함께 무기와 탄약 수량을 유지한다.
    - `속성 결정체` (`Item_ID` `20013~20016`): 엑셀 테이블에 행이 존재하나 4속성 시스템 제외에 따라 게임플레이 범위에서 제외되었다.

## 4. 구현 현황 및 아키텍처 요약 (`Report/KoiAI_결과보고서.pdf` 기준)

- **씬 흐름**: `LobbyScene` → `LoadingScreenScene` → `StoryScene` → `InGameScene`.
- **핵심 모듈**:
  - AI: `AISystem` 중앙 루프 + `AIBrain` Feature 조합 + 어그로 공유 + `SetCompanionMode` 동료 AI 전환 (`CharacterSwitchController` 연동).
  - 엔티티/퀘스트: `EntityData`(GUID 영속화) + `EntityIdentity` + `GameplayEvents` + `QuestSystem`.
  - UI: UI Toolkit MVP(`VisualModel`/`VisualView`/`VisualViewInfo`/`VisualPresenter`) + `PopUpManager` 하이브리드 스택(`PopUpWindow_UID`/`PopUpWindow_Canvas`).
  - 스토리: Unity GraphToolkit (`Story.GraphToolkit.Editor.Assembly` / `Story.GraphToolkit.RuntimeAssembly` 분리), `Story_Chapter_01` 연결 및 `StoryGraph` 도입부 흐름 정리 완료 (`Story_Chapter_01 → 02 → 03`).
  - 씬 전환: `CinemachineStoryboard` + Unity Timeline + Signal + `AsyncSceneChanger`.
  - 최적화: URP GRD(Forward+) + `LightCullingSystem` + Fog 보완 → Draw Calls `3,420 → 910`(-73.4%), FPS `109.7 → 180.9`(+64.9%), GPU Frametime `3.2ms → 1.6ms`(-50%).
  - 아이템: `HealPotionData`/`HealPotionItem`은 `Health`의 회복 상한과 사망 가드를 적용하고, `ActivePlayer` 기준으로 생명수 사용과 슬롯 수량을 처리한다. `Crate_01` 고정 드랍과 `ItemPropDropper`의 Fisher-Yates 랜덤 드랍을 적 프리팹 5종에 연동했다(RM #6/#9).
- **미해결 및 추후 과제**:
  - 외부/서브에셋 기인 Missing Script 경고 1건 (런타임 영향 없음).
  - Windows 스탠드얼론 최종 패키징 및 저사양/타 플랫폼 테스트 미수행.
  - **엔딩 크레딧 연결 (RM #20)**: `FinalBossEncounter`의 완료 이벤트를 크레딧 흐름에 연결한다.
