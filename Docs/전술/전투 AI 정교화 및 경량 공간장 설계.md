# 전투 AI 정교화 및 경량 공간장 설계

2026-12-08 작성. [습격 AI 신규 설계](습격%20AI%20신규%20설계.md)(N2R, "자율 판단 위의 전술")의 방향성을 유지하면서, **CAI 5000**의 핵심 강점(`O(1)` 공간 그리드 + 바닐라 `CastPositionFinder`/`PathFinder` 점수 주입)을 저비용·결정적 구조로 결합하기 위한 설계 및 단계별 실행 계획이다.

## 1. 참고 분석 요약 (CAI 5000 & 1.7 Performance Fix)

- **차용할 구조 (CAI 5000 `CombatAI.dll`)**
  - `SightGrid` / `AvoidanceTracker` 식 **사전 계산 공간장 → AI 판단 시점 `O(1)` 배열 조회**.
  - 바닐라 AI를 전면 대체하지 않고 `CastPositionFinder.CastPositionPreference`(사격 위치 점수)와 경로 비용(`AvoidGrid` / 필요 시 `PathFinder`)에 얇게 점수를 주입.
  - 매 틱 폰별 폴링 대신 **사건(피격·다운·폭발·접촉)과 시분할 버킷**으로만 갱신.
- **배제할 구조 (1.7 Performance Fix `CAI.StandalonePatch.dll` 교훈)**
  - **백그라운드 스레드 및 spin-wait 금지**: 1.7에서 Fog 워커 타이머 정지 + spin-wait로 일시정지 중에도 CPU 코어 98~99% 점유 문제 발생. 우리 모드는 **메인 스레드 결정적 시분할**만 사용해 결정성과 일시정지 0% CPU를 보장한다.
  - **핫패스 리플렉션·박싱 금지**: `CellIndices`/맵 크기는 `MapComponent` 초기화 시 캐시하고, 내부 메서드는 `AccessTools.MethodDelegate`로 1회 바인딩한다.
  - **Prepatcher 의존·`Thread.Abort` 금지**: 바닐라 1.7 + Harmony만으로 동작한다.
  - **전 맵 전지적 시야 스캔 금지**: 세력이 실제로 관측·보고받은 접촉만 공간장에 투영한다(정직한 상황도 원칙 유지).

## 2. 4계층 아키텍처

```text
[계층 4] 제대 지휘관 두뇌 (소대 600틱 / 분대 180틱 / 화력조 사건 기반)
         └─ 교리(1945 vs 해병대), 통신망(N3), 6×6 TacticalTerrain(N5), Duty 배정
              │ (Duty 종류·중심·반경·역할 가중치)
              ▼
[계층 3] 바닐라 개인 판단 + 얇은 훅 (폰당 상시 루프 0)
         ├─ CastPositionPreference Postfix : O(1) 위협·밀집·아군사선·역할 점수 가감
         ├─ AvoidGrid (+ 필요 시 PathFinder 비용) : 깔때기·알려진 사계·경로 분산
         └─ 최소 명시 행동 노드 : 수류탄/연막/드론/돌파 (CE 제압 노드보다 아래 배치)
              ▲ (O(1) 1D 배열 조회, 리플렉션·컬렉션 할당 0)
[계층 2] 경량 공간장 (메인 스레드 시분할, 세력별 정직한 정보만 반영)
         ├─ FactionThreatGrid (byte[]) : 관측·보고된 적/포탑 사계만 시분할 투영
         ├─ DangerMemory (기존 확장)   : 피격·다운·함정·치명적 깔때기
         └─ AntiClumpGrid (소형 배열)  : 아군 확정 사격 위치·이동 목적지·아군 사선
```

## 3. 사양(성능) 가드레일

- **평균 틱 비용**: 동일 인원(24명·40명) 바닐라 습격 대비 `DoSingleTick` **+10% 이내** (`Source/Tests/RaidAI/Start-Profile.ps1` + `AgentProfiler` 기준).
- **단발 최대 스파이크(max spike)**: 경로 탐색·지형 분석·위협 투영은 1틱당 작업 상한을 둔 시분할 큐로 처리해 단발 스파이크를 억제한다.
- **핫패스 규칙**: `CastPositionPreference` 내부에서는 `Linq`, `List`/`HashSet` 할당, 리플렉션을 금지하고 `int idx = c.z * mapSizeX + c.x` 형태의 1D 배열 조회만 수행한다.
- **API 규칙**: `AGENTS.md`의 Waylith API 기준과 `main` 단위 커밋 규칙을 따른다.

## 4. 단계별 실행 계획

### Step 0: N2R 단발성 스파이크(6.6~9.9ms) 원인 분석 및 상한 고정 (선행 작업)

- **배경**: N2R 프로파일링에서 `GameComponent_RaidForces` 평균은 `0.012~0.013 ms/틱`으로 매우 낮으나 단발 최대 호출이 `6.6~9.9 ms`로 관측됨([습격 AI 신규 설계.md](습격%20AI%20신규%20설계.md#L651)).
- **조사 대상**:
  1. `GameComponent_RaidForces.GameComponentTick` (`CommandIntervalTicks = 15`마다 `indexDirty = true`로 `RebuildIndex` 반복 여부 포함).
  2. `RaidSquadBrain.Tick` → `Decide` / `Review` / `FunnelWatch` 내부의 동기 `FindPath` 우회 탐색, `HoldPoint`/`FlankPoint` 탐색, `Linq` 할당.
  3. 첫 호출 JIT 워밍업과 실제 런타임 경로 탐색 스파이크의 분리 계측(워밍업 이후 최대 스파이크 확인).
- **완료 기준**:
  - 스파이크 원인을 수치로 특정해 문서에 기록.
  - 런타임 로직 원인(예: 같은 틱 다수 `Review`/`FindPath` 동시 실행)이 확인되면 틱 분산·예산 상한으로 완화하고 `Start-Profile.ps1` 재측정으로 개선 확인.
  - 기존 검사(`Start-Checks.ps1`, `RaidTacticalBindings`, `RaidAIPlanner.Tests`) 통과 후 커밋.

#### Step 0 결과 (2026-12-08)

- **추정 원인**:
  1. 주 스파이크: `RaidSquadBrain.Decide()`(1945 12인 분대·현대 사격조)와 `HoldCrossers()`가 `RaidDuties.Order()` → `Apply()` → `Interrupt()`로 10~12명의 `EndCurrentJob(InterruptForced)`를 같은 틱에 동기 호출한다. 기본 `startNewJob: true`라 `GameComponentTick()` 안에서 `CastPositionFinder`·`PathFinder`가 10~12회 연속 실행된다.
  2. 15틱 p95 부담: `CommandIntervalTicks`마다 정리된 폰이 없어도 `indexDirty = true`로 색인을 다시 만들고, `RaidForce.UpdateCommand`/`IsFinished`가 `AllMembers` Linq 반복자를 할당한다.
- **변경**:
  - `RaidDuties.Interrupt`: 철수(`Withdraw`)는 즉시 중단을 유지한다. 이동·대기 Job 중단은 틱당 `MaxImmediateInterruptsPerTick = 2`명만 즉시 `EndCurrentJob`하고, 나머지는 같은 틱에 `Wait_Combat`(만료 `1 + slot / 2`틱, `checkOverrideOnExpire`)으로 교체해 다음 틱부터 2명씩 새 Duty를 고른다. 같은 틱 이동·대기 취소(`Checks.cs` 퍼널 검사)는 그대로 성립한다.
  - `RaidForce.UpdateCommand`는 캐시된 `Units`를 `for`로 돌며 빈 자리가 생겼는지 `bool`로 돌려준다. `IsFinished`도 할당 없는 `for` 반복으로 바꿨다.
  - `GameComponent_RaidForces.GameComponentTick`은 폰이 정리되었거나 끝난 부대가 제거되었을 때만 `indexDirty`를 세운다.
- **측정** (`Start-Profile.ps1 -Engine doctrine`, 24명, 1800틱, ms):

  | 실행 | `DoSingleTick` 평균/틱 | `DoSingleTick` max | `RaidForces` 평균/틱 | p50 | p95 | p99 | max |
  |---|---|---|---|---|---|---|---|
  | 변경 전 d2 | 2.107 | 29.00 | 0.0119 | 0.0019 | 0.0240 | 0.0362 | 9.875 |
  | 변경 전 d3 | 2.191 | 37.80 | 0.0128 | 0.0018 | 0.0288 | 0.0584 | 6.585 |
  | 변경 후 step0-prof | 2.650 | 63.46 | 0.0130 | 0.0018 | 0.0162 | 0.0401 | 12.944 |
  | 변경 후 step0-prof2 | 2.475 | 64.12 | 0.0173 | 0.0018 | 0.0238 | 0.0556 | 8.824 |

- **판정**: 기존 검사는 통과했다(`Start-Checks.ps1` PASS 55개, job loop 오류 0, `RaidAIPlanner.Tests` 실패 0). 그러나 `RaidForces` 단발 max는 6.6~9.9ms에서 8.8~12.9ms로 **줄지 않았고**, p95·p99도 실행 간 편차 안에 있다. 같은 틱 일괄 Job 중단만으로는 스파이크가 설명되지 않으므로 원인은 아직 특정되지 않았다. `DoSingleTick` 평균·max 상승은 같은 작업 트리의 미커밋 `ModularGraph` 변경(`MapComponent_GraphWeaponEffects` 50ms대 호출 등)이 함께 빌드된 영향일 수 있어 RaidAI 변경과 분리되지 않았다.
- **다음 확인**: `-hdMethodProfileSpikes=true`의 느린 틱 상위 8개는 전체 틱 시간으로 고르므로 `RaidForces` 스파이크 틱을 잡지 못했다. `RaidSquadBrain.Decide`/`Review`/`FunnelWatch`/`HoldCrossers`와 `RaidDuties.Order`를 개별 계측 대상으로 추가하거나 `RaidForces` 자체 호출 시간 기준 추적으로 스파이크 틱 내부를 분해해야 한다.

### Step 1: `AntiClumpGrid` + `CastPositionPreference` O(1) 점수 주입

- **목적**: 폰별 상시 루프를 추가하지 않고, 바닐라 `CastPositionFinder`에 `O(1)` 공간장 점수를 주입해 야전·엄폐 교전의 **뭉침·아군 사선 겹침·개활지 정지**를 해결한다.
- **세부 구현**:
  1. **맵 컴포넌트 공간장 (`AntiClumpGrid` 또는 `MapComponent_RaidDanger` 확장)**:
     - 맵 1D `int[]` / `byte[]` 배열(`mapSizeX` 캐시)로 **세력별(또는 교리 습격대) 아군 자리 점유·아군 사선**을 타임스탬프와 함께 기록.
     - 갱신 시점: 매 틱 스캔 금지. ① `CastPositionFinder.TryFindCastPosition` Postfix에서 교리 습격대 폰이 사격 위치를 확정했을 때 ② `RaidDuties.Goto` 등으로 이동 목적지가 정해졌을 때만 반경 2~3칸 점유 + 아군→표적 사선(폭 ~1.6칸, 전후 아군 오사 방지)을 기록.
     - 감쇠: 별도 감쇠 루프 없이 조회 시 `currentTick - stampTick`으로 선형 감쇠(`O(1)`).
  2. **`CastPositionFinder.CastPositionPreference` Postfix (교리 습격대 전용)**:
     - `GameComponent_RaidForces.Instance?.MemberOf(pawn)`이 null이면 즉시 반환(바닐라·타 모드 폰 오버헤드 0).
     - `O(1)` 배열 조회만으로 점수 보정:
       - **치명적 깔때기**: 기존 validator 제외 유지.
       - **아군 밀집 페널티**: 다른 아군이 확정/점유한 반경 2~3칸 내 감점.
       - **아군 사선 페널티**: 다른 아군→표적 사선 폭 안 감점(빗나간 탄·오사 감소).
       - **Duty 역할 가중치**: `HD_RaidSupport`는 엄폐 가중 상향, `HD_RaidAdvance`/`HD_RaidMove`는 전진·측면각 보너스.
       - **위험 기억 연동**: `MapComponent_RaidDanger`의 최근 피격/함정 칸 감점(이미 깔때기가 아닌 일반 위험 칸에도 사격 위치 선호도 반영).
  3. **저장/정리**: `AntiClumpGrid`는 휘발성 캐시이므로 저장하지 않는다(불러온 뒤 자연 재생성).
- **완료 기준**:
  - `Start-Checks.ps1`에 Step 1 검증 추가(교리 분대 교전 시 자리 겹침/아군 사선 중복 감소, 비교리 폰 무영향, 오류 0).
  - `Start-Profile.ps1`로 24명 기준 바닐라 대비 평균 `+10%` 이내 및 스파이크 상한 유지 확인.
  - 완료 후 커밋.

#### Step 1 결과 (2026-12-08)

- **구현**:
  - `RaidSpatialField.cs`의 `MapComponent_RaidSpatialField`(`[DoctrineRaidAI]`, 저장 안 함): 맵 크기를 생성자에서 캐시하고, `RecordPosition`이 처음 호출된 세력에만 `faction.loadID` 키로 `FactionField`(`clumpTick`/`clumpStrength`/`clumpOwner`/`lineTick`/`lineOwner` 1D 배열)를 만든다.
    - 점유: `GenRadial.RadialPattern` 반경 3.1 안을 r=0 255, r≤1 180, r≤2 110, r≤3 60으로 찍는다. 다른 폰의 더 강한 미만료 점유(감쇠 후 비교)는 보존한다. 수명 480틱.
    - 사선: 자리→표적 `GenSight.PointsOnLineOfSight`에서 양 끝 1칸 이내를 빼고 최대 40칸, 주축의 수직 ±1칸까지 찍는다. 수명 360틱.
    - `ClumpPenalty`/`FireLinePenalty`: 배열 1회 조회 + 선형 감쇠(`0..1`). 자기 기록·범위 밖·만료는 0. 할당·Linq·리플렉션 없음.
    - 기록 시점: `TryFindCastPosition` 성공(사격 자리 + 표적 사선), `RaidDuties.Goto`의 도달 가능한 목적지(교리 습격대원만, 사선 없음).
  - `MapComponent_RaidDanger`: `Paint`가 avoid grid에 더하는 값을 `byte[] dangerGrid`에도 같이 쓴다(처음 칠할 것이 생길 때 할당, 칠할 때마다 `Array.Clear`). `DangerAt(IntVec3)`은 O(1) 조회다.
  - `TryFindCastPosition` 패치를 `Patch_RaidAI_CastPosition` 하나로 합쳤다(기존 `Patch_RaidAI_CastPositionFunnel` 제거). Prefix는 `active=false`로 시작해 `MemberOf`가 null이면 바로 반환하고, 깔때기 validator 감싸기를 유지한 뒤 정적 문맥을 채운다. Postfix는 확정 자리를 기록하고 Finalizer가 문맥 참조를 모두 비운다.
  - `CastPositionPreference` Postfix(`Patch_RaidAI_CastPositionPreference`): `active`가 아니면 즉시 반환. 밀집 `-3.5×`, 아군 사선 `-4.0×`, 위험 기억 `-3.0×DangerAt/255`, 표적이 있을 때 `Support` `+2.5×`·`Hold` `+1.5×` `CoverUtility.CalculateOverallBlockChance(c, 표적, map)`. 바닐라가 음수로 거부한 칸(불)은 손대지 않는다.
  - 1.7 시그니처 확인: `static bool TryFindCastPosition(CastPositionRequest newReq, out IntVec3 dest)`, `private static float CastPositionPreference(IntVec3 c)`, `CoverUtility.CalculateOverallBlockChance(LocalTargetInfo target, IntVec3 shooterLoc, Map map)`. 빌드 경고 0.
- **검증**: `RaidAIPlanner.Tests` 실패 0. `Start-Checks.ps1` PASS 68개(Step 1 13개 추가), job loop 오류 0. 같은 세력 교리 습격대원 A/B와 비교리 폰 C를 붙여 세우고 20칸 동쪽 표적에 대해 탐색했다. A는 (95,130)을 골라 B 기준 점유 1.00·자기 0이고, 사선 (99,130)과 그 옆 칸도 B에게만 감점된다. 수명이 지나면 0이 된다. B는 (93,133)으로 3.6칸 떨어져 점유·사선 밖을 골랐다. C는 (95,129)로 A 바로 옆을 그대로 골라 비교리 폰은 영향이 없다. 탐색 뒤 문맥은 비워지며, 새 피격 칸의 `DangerAt`은 26이다.
- **측정** (`Start-Profile.ps1`, 24명, 1800틱, 같은 작업 트리 빌드, ms). "Step 1 이전"은 RaidAI 파일만 HEAD로 되돌려 같은 트리에서 잰 값이다.

  | 실행 | 엔진 | `DoSingleTick` 평균/틱 | max | p95 | p99 | `RaidForces` 평균/틱 | `RaidForces` max |
  |---|---|---|---|---|---|---|---|
  | step1-doc | 교리 (Step 1) | 2.889 | 65.2 | 6.24 | 21.31 | 0.0121 | 9.93 |
  | step1-doc2 | 교리 (Step 1) | 2.608 | 62.4 | 5.81 | 20.60 | 0.0244 | 14.06 |
  | step1-doc3 | 교리 (Step 1) | 2.251 | 63.2 | 5.17 | 19.58 | 0.0093 | 4.59 |
  | step1-van | 바닐라 | 2.180 | 32.2 | 4.47 | 8.83 | — | — |
  | step1-van2 | 바닐라 | 2.315 | 50.2 | 5.02 | 20.85 | — | — |
  | step1-van3 | 바닐라 | 2.277 | 61.3 | 4.31 | 20.48 | — | — |
  | step1-base1 | 교리 (Step 1 이전) | 2.124 | 58.0 | 4.19 | 19.61 | 0.0080 | 4.67 |
  | step1-base2 | 교리 (Step 1 이전) | 2.082 | 59.7 | 3.92 | 20.40 | 0.0128 | 7.96 |

  평균: 교리 Step 1 **2.583**, 바닐라 **2.257**(교리 **+14.4%**), Step 1 이전 교리 2.103.

  `CastPositionFinder` 직접 계측(`-hdMethodProfileTargets`, coarse):

  | 실행 | `DoSingleTick` | `TryFindCastPosition` 호출 / ms/틱 / ms/호출 | `CastPositionPreference` 호출 / ms/틱 |
  |---|---|---|---|
  | Step 1 | 2.346 | 124 / 0.177 / 2.57 | 203,022 / 0.073 |
  | Step 1 이전 #1 | 2.109 | 66 / 0.081 / 2.21 | 107,701 / 0.030 |
  | Step 1 이전 #2 | 2.261 | 100 / 0.129 / 2.33 | 207,423 / 0.042 |

- **판정**: 기능 검사는 통과했으나 **바닐라 대비 +10% 목표는 평균 기준으로 확인되지 않았다**(+14.4%, 최선 실행 doc3은 +3.3%). 같은 빌드의 교리 실행 사이 편차가 2.25~2.89ms로 커서 차이 대부분이 잡음 범위다. 다만 Step 1 이전 교리(2.08~2.12)보다는 꾸준히 높다. 직접 계측 결과 탐색 1회 비용은 2.2~2.3ms에서 2.57ms로 약 +10~15%였고, 칸당 Postfix 부담은 0.0004~0.0005ms에서 0.0006ms로 작았다. 늘어난 부분은 주로 `TryFindCastPosition` 호출 수(66~100회 → 124회)로, 감점 때문에 탐색이 실패하거나 재탐색이 늘었을 가능성이 있다.
- **다음 확인**: `TryFindCastPosition` 실패율과 폰별 재탐색 간격을 계측한다. 감점 폭(밀집 3.5·사선 4.0은 바닐라 점수 0.3~1 범위를 넘어 사실상 배제)을 바닐라 점수 척도에 맞춰 낮추거나 배율로 바꾸는 방안을 검토한다. 실행을 5회 이상 반복해 중앙값으로 다시 비교한다.

#### Step 1.1 결과: 점수 척도·하한 보정 + 칸당 Dictionary 조회 제거 (2026-12-08)

- **원인**: 바닐라 `CastPositionPreference` 점수는 약 0.3~1.5이고 `CastPositionFinder`는 0.001 이하 칸을 버린다. Step 1 가중치(밀집 3.5·사선 4.0·위험 3.0)는 감점만으로 유효 칸을 0 아래로 밀어 탐색 실패와 재탐색(호출 66~100회 → 124회)을 늘렸다.
- **구현** (`RaidSpatialField.cs`):
  - 가중치를 바닐라 척도로 낮췄다: 밀집 `0.45`, 사선 `0.55`, 위험 `0.40`, `Support` 엄폐 `+0.35`, `Hold` 엄폐 `+0.20`. `MinValidScore = 0.01`.
  - Postfix는 `active`가 아니거나 바닐라 점수가 `<= 0.001`이면 즉시 반환한다. 밀집·사선·위험 감점을 합산해 `MathF.Max(MinValidScore, 점수 - 감점)`으로 적용한 뒤 엄폐 가산을 더한다. 감점이 유효 칸을 거부시키지 않으므로 우리 감점으로 인한 탐색 실패는 없고, 상대 순위는 유지된다.
  - `FactionField`를 `internal`로 열고 `FieldOf`/`FieldFor`를 추가했다. Prefix가 세력의 `FactionField`를 한 번 구해 `activeFactionField`에 두고, 칸당 `ClumpPenalty`/`FireLinePenalty`는 `FactionField` 오버로드로 배열만 읽는다(칸당 Dictionary 조회 0). `Faction` 오버로드는 검사용으로 유지. Finalizer가 비우고 `ContextCleared`가 확인한다.
- **검증**: `RaidAIPlanner.Tests` 실패 0. `Start-Checks.ps1` PASS 68개, job loop 오류 0(`raidai-step1_1-chk2`). 분산 검사: A (95,130), B (93,133) 3.6칸, 비교리 C (95,129) 1.0칸으로 Step 1과 같다. 첫 실행(`raidai-step1_1-chk`)은 "깔때기 경로 대원 정지" 검사 1개가 실패했다(정지 0회, 진입 0/12). 회랑 분대가 Lord의 `Defend`/배회에 머물러 깔때기로 향하지 않은 경우로 사격 자리 점수와 무관한 시나리오 변동으로 보이며, 재실행에서는 정지 9회로 통과했다.
- **측정** (`Start-Profile.ps1`, 24명, 1800틱, 같은 빌드, 교리/바닐라 교대 실행, ms):

  | 실행 | 엔진 | `DoSingleTick` 평균/틱 | max | p95 | p99 | `RaidForces` max |
  |---|---|---|---|---|---|---|
  | step1_1-doc1 | 교리 | 2.286 | 55.4 | 6.38 | 16.49 | 11.20 |
  | step1_1-doc2 | 교리 | 2.126 | 72.6 | 4.35 | 19.75 | 12.61 |
  | step1_1-doc3 | 교리 | 2.187 | 68.5 | 4.05 | 19.79 | 9.78 |
  | step1_1-van1 | 바닐라 | 1.981 | 29.6 | 4.19 | 13.37 | — |
  | step1_1-van2 | 바닐라 | 2.149 | 58.8 | 3.86 | 20.24 | — |
  | step1_1-van3 | 바닐라 | 2.021 | 57.8 | 3.55 | 20.28 | — |

  교리 평균 **2.200** / 중앙값 **2.187**, 바닐라 평균 **2.050** / 중앙값 **2.021** → 교리 **+7.3%**(평균), **+8.2%**(중앙값).
- **판정**: 바닐라 대비 `+10%` 이내 목표를 평균·중앙값 모두 충족했다(Step 1은 +14.4%). 교리 실행 간 편차도 2.13~2.29ms로 Step 1(2.25~2.89)보다 좁아졌다. 이번 측정은 `-hdMethodProfileTargets` 직접 계측을 하지 않아 `TryFindCastPosition` 호출 수 감소는 직접 확인하지 않았다. `DoSingleTick` max와 `RaidForces` 단발 max(9.8~12.6ms)는 여전히 바닐라보다 높아 스파이크 원인 특정은 남은 과제다.

### Step 2 이후 (후속 단계 요약)

- **Step 2 (N3 상황도·통신망 + `FactionThreatGrid`)**: 정직한 `ContactTrack`과 통신 지연을 구현하고, 관측·보고된 적/포탑만 시분할로 `FactionThreatGrid(byte[])`에 투영해 `CastPositionPreference`와 `AvoidGrid`에 연결.
- **Step 3 (N4 제압 + CE 어댑터)**: `SuppressionService` + CE 우선 통합(10.3).
- **Step 4 (N5 `TacticalTerrain` 6×6 구획 + N6~N7 분대·소대 기동)**: 구획 기반 접근로·SBF·측면 구역 선정, 1945 vs 해병대 기동 차별화. 40명 프로파일링 후 필요 시에만 `PathFinder` 경량 분산 훅 검토.
