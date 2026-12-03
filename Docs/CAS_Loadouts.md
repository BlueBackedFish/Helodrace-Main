# CAS 편대·무장 구성

2026-12-03. 근접항공지원(`Source/Helodrace/WildWest/CasSupport.cs`)의 기체 종류, 편대 규모, 비행 1회의 탄약, 과금. 수치는 `HelodCasSupportUtility`의 `AmmoPerAircraft`·`Playtime`·`AircraftCountFor`·`BilledPerFlight`에 있다.

## 1. 요약

| 공급 기지 | 기체 | 편대 | 체공(칸) | 과금 | 무장(기체당) |
|---|---|---|---|---|---|
| 일반 전진기지 | P-47 | 2기 | 4 | 공격마다 CAS 1회 | 폭탄 4(공격당 2), 기총소사 2회 |
| HIGH 공급자 | A-10C | 2기 | 6 | 공격마다 CAS 1회 | Hydra 70 7, AGR-20A 7, AGM-65 2, GBU-31 1, GBU-54 1, GAU-8/A 4회 |
| HIGH 공급자(저가) | MQ-1C | **1기** | 12(24시간, 시간으로만 감소) | **비행 요청 때 CAS 1회** | AGM-114 4, 잔탄 1발에 1회 교대 |

- 비행 1회의 탄약 풀 = 기체당 × 기수(`AircraftCountFor`, MQ-1C는 1). 공격 한 번은 각 기체에서 무장 수만큼 빼고(`AmmoCost`), 2기 편대(P-47·A-10C)는 두 대가 차례로 들어간다(`FollowupEntryIntervalTicks`).
- HIGH 공급자는 세력 defName에 `High`가 들어간 기지다(`IsHighProvider`). A-10C와 MQ-1C를 둘 다 요청할 수 있다(`IsAircraftAllowed`). 지원 무전 메뉴(`SupportRadio.AddCasOptions`)는 허용 기체를 enum으로 돌기 때문에 MQ-1C 항목은 따로 UI 코드 없이 나온다.
- 체공 1칸은 공격 요청 1회, 2시간 경과, 유도 실패 3회마다 하나씩 줄어든다(기존 규칙).

## 2. A-10C 2기 편대 (이전: 1기)

이전에는 A-10C 1기가 Hydra 70 28발(포드 4개), AGR-20A 8, AGM-65 4, GBU-31 2, GBU-54 2를 한 대에 모두 싣고 있었다. 무장 종류마다 한 번에 다 실은 셈이라 실제 하드포인트 수를 넘는다. 2기 편대로 바꾸면서 기체당 적재는 실제 혼합 CAS 적재 수준으로 줄였다.

A-10C는 날개·동체 아래 하드포인트가 11개다. CAS 혼합 적재에서는 바깥쪽 두 곳에 표적 지시 포드와 전자전 포드를 달고, 동체 중앙(6번)은 비운다. 남은 무장 스테이션에 다음을 단다.

| 무장 | 수 | 장착 |
|---|---|---|
| LAU-131 + Hydra 70 | 7발 | 7발들이 포드 1개 |
| LAU-131 + AGR-20A(APKWS) | 7발 | 7발들이 포드 1개 |
| AGM-65 매버릭 | 2발 | LAU-117 단장 발사대, 3·9번 |
| GBU-31(2,000 lb JDAM) | 1발 | 안쪽 날개 중량 스테이션 |
| GBU-54(500 lb LJDAM) | 1발 | 날개 스테이션 |
| GAU-8/A | 기총소사 4회 | 기관포(하드포인트 아님) |

무장 스테이션 6개, 포드 2개로 11개 중 8개를 쓴다. 기체당 무장은 모두 이전 1기 적재 이하이고, 편대 전체 풀은 Hydra 70이 28 → 14로 줄고 AGR-20A는 8 → 14, 나머지는 같다.

- AGR-20A 발사 수 선택(`OpenAgr20LaunchCountMenu`)은 **기체당** 수다. 메뉴 최대값 = 남은 풀 ÷ 2.
- 유도 미사일(AGR-20A·매버릭·헬파이어)은 두 번째 기체가 첫 기체 다음 표적부터 노린다(`ReleaseOrdnance`의 `firstTargetIndex`). 레이저 유도는 그대로 레이저 점 표적.
- GAU-8/A 기총소사는 기체마다 90발 한 번(`A10CStrafeRoundCount`). 기관포 탄 1,150발 기준으로는 더 쏠 수 있지만 이전 체공·화력 균형을 유지해 기체당 4회로 두었다.

## 3. MQ-1C 1기 장시간 체공 (저가 옵션)

- MQ-1C 그레이 이글 **1기**가 온다(`AircraftCountFor` = 1). 날개 아래 하드포인트 4개에 AGM-114 헬파이어를 1발씩, 비행 풀 4발, 공격마다 1발.
- **체공 24시간**: 체공 12칸(`MQ1CPlaytime`) × 2시간(`PlaytimeDecayTicks`). 공격은 체공을 줄이지 않고(`TimeOnlyPlaytime`) 시간 경과와 유도 실패 3회로만 준다. 2시간마다의 감소 메시지는 띄우지 않고 체공이 끝날 때 `HD_CAS_StationEnded`만 띄운다.
- **교대**(`HasRelief`, `MapComponent_HelodCasSupport.TickRelief`): 잔탄이 1발(기수 이하)이 되면 무장을 채운 교대 기체 1기가 출발해 6시간(`MQ1CReliefDelayTicks`) 뒤 임무를 넘겨받고 탄약을 4발로 채운다. 비행당 1회. 체공 종료 전에 도착할 수 없으면 보내지 않는다. 교대 기체는 원래 종료 시각을 이어받는다. 대기 중에도 남은 1발은 쏠 수 있다.
- 탄약이 0이고 교대가 없거나 이미 썼으면, 진행 중 공격이 끝난 뒤 현장을 떠난다(`HD_CAS_Expended`). 그 뒤 새 비행을 요청할 수 있다.
- 지원 창 상태에 남은 체공 시간과 교대까지 남은 시간이 표시된다. 화면 오른쪽 아래 체공 표시에도 교대 시간이 붙는다. 비행 요청 툴팁은 `HD_CAS_Control_LoiterTooltipAircraft`.
- 급강하하지 않고 수평 비행에서 발사한다(`RequiresDive` false → `LevelAttack`).
- 탄두: AGM-114K 9 kg 성형작약. 반경 2.2, 피해 150, 관통 2.2(매버릭 57 kg 탄두 3.2/210/3.0보다 약함). 산포 1.2/0.5.
- **과금**: 비행을 요청할 때 CAS 1회(`TryRequestFlight`)를 쓰고, 이후 공격·자동 교전 후속 공격·교대는 회수를 쓰지 않는다. 고정가 계약에서는 사용 한도 1칸, 정산 계약에서는 `ServiceUseCost(CloseAirSupport)` 1회분.
- 그림: 기지 주기 MQ-1C와 같은 `Textures/Weapons/ModernWar/Drones/HD_MQ1_Hellfire4`(4발 장착), CAS 그리기 크기 7.0(A-10C와 같은 m/칸 축척). 미사일 그림: `HD_AGM114K_proj`.

## 4. 남은 것 / 확인하지 않은 것

- 게임 안에서 확인하지 않았다: 2기 A-10C의 연속 진입·기총소사, MQ-1C 수평 발사 궤적과 그림 크기, 편대 요청 시 과금 메시지.
- CAS 비행 속도는 기체 공통 상수(`AircraftAttackSpeed`)라 MQ-1C도 A-10C와 같은 속도로 진입한다. 실제 MQ-1C는 훨씬 느리다.
- 게임 안에서 확인하지 않았다: MQ-1C 1기 공격, 교대 출발·도착 메시지와 탄약 회복, 탄약 소진 후 이탈, 24시간 체공 종료.
