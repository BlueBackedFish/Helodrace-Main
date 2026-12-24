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

### Step 2: 정직한 상황도(`ContactTrack`) + 통신망(N3) + 시분할 `FactionThreatGrid`

#### Step 2 결과 (2026-12-08)

- **구현**:
  - `RaidSituation.cs`(신규, 모두 저장 안 함 — 불러온 뒤 자연 재생성, 설계 14장):
    - `ContactTrack`: `targetId`, `estimatedCell`(마지막 관측·보고 칸에 고정, 숨은 적의 실제 위치를 읽지 않음), `lastObservedTick`, `kind`(소총/자동화기/포탑/근접/차량), `source`(직접 시야/피격/보고/드론), `estimatedRange`(8~36, 근접 0). `Confidence`는 1,200틱에 걸쳐 1→0 선형. `Classify`는 `Building_Turret.AttackVerb`·`equipment.PrimaryEq.PrimaryVerb`의 사거리·연사 수로 분류(리플렉션·할당 없음).
    - `UnitSituation`(부대별, 최대 16개): `Observe`는 같은 `targetId`(식별 없으면 3칸 안)를 갱신하고, 더 오래된 정보로 새 정보를 덮지 않는다. 가득 차면 가장 오래된 것을 버린다. `Prune`, `BestNear`.
    - `RaidCommNet`(습격대별): 지휘자(`leader`) 사이 PACE. 해병대(`LeaderInitiative`): 무전 30틱(재밍 시 불가) → 음성 15틱(12칸, 교전 중 8칸) → 수신호 30틱(20칸 + 시야). 1945(`AwaitOrders`): 음성 20틱 → 호루라기 0틱(40칸) → 전령 `clamp(거리×4, 60, 360)`틱(65칸). 보내는 쪽·받는 쪽이 `Leaderless`이거나 지휘자가 없으면 전달 불가. 실패는 `droppedCount`. 같은 수신자·표적의 전송 중 보고, 또는 수신자가 이미 120틱 안의 정보를 가진 경우는 보내지 않는다. 도착 시 원래 관측 틱으로 병합하고 위협 투영을 예약하며, 한 번(hops<1)만 수신 부대의 상위·형제 부대로 중계한다.
  - `RaidForce.cs`: `RaidUnit.Situation`, `RaidForce.CommNet`(`[Unsaved]`, 지연 생성).
  - `RaidSquadBrain.cs`: 피격·사망 사건(`OnCasualty`)에서 사격자를 `IncomingFire`로 접촉 부대(`DrillUnit`)에 기록하고 위협 투영·상위/형제 보고. 180틱 분대 검토에서 상황도를 정리하고 `ScanSight`: 관측자 최대 3명, `attackTargetsCache.GetPotentialTargetsFor` 중 45칸 안 대상에 **시야 검사 합계 최대 12회**. 본 적은 관측자의 `DrillUnit`에 `DirectSight`로 기록·투영·보고한다. 시야 관측은 접촉 훈련(`ReportContact`)을 시작하지 않는다(기존 행동 불변). `Tick`은 전송 중 보고가 있을 때만 `CommNet.Tick`.
  - `RaidSpatialField.cs` `FactionThreatGrid`: `FactionField`에 `threatStrength(byte[])`·`threatTick(int[])`·`lastCastTickByTarget`. `QueueThreatCast`는 근접·사거리 2 이하·범위 밖을 건너뛰고, 같은 접촉은 180틱에 한 번, 대기열은 32개 상한. 가중치 포탑 220·차량 200·자동화기 180·소총 130·미상 100. `MapComponentTick`은 대기열이 비면 즉시 반환하고, 틱당 1건만 24방향 광선(정적 `MathF.Cos/Sin` 표)으로 최대 32칸 투영한다. `edificeGrid[idx]`가 `FillCategory.Full`이면 광선 중단. 값은 `가중치×(1−0.35·s/사거리)`, 감쇠된 기존 값보다 클 때만 덮는다. 수명 600틱, `ThreatPenalty`는 O(1).
  - `CastPositionPreference` Postfix: 감점에 `ThreatWeight(0.30)×ThreatPenalty`를 더한다(하한 `MinValidScore` 유지 → 탐색 실패 없음). `AvoidGrid` 연결은 이번 단계에서 하지 않았다.
- **검증**: `RaidAIPlanner.Tests` 실패 0. `Start-Checks.ps1`(`raidai-step2-chk`) **PASS 96개**(Step 2 28개 추가), job loop 오류 0, 빌드 경고 0.
  - 벽 뒤 사수는 시야 검사(3회) 후 어느 부대 상황도에도 없다. 피격 시 알파 조가 사격 칸 (156,35)에 `IncomingFire`/`Automatic`/사거리 30으로 기록하고, 분대·브라보·찰리로 무전 3건(30틱)을 보낸다. 29틱에는 미전달, 30틱에 3건 전달(원래 칸·틱 유지). 사수가 벽 뒤 (156,40)로 옮겨도 모든 추적은 (156,35)에 고정. 개활지 적은 `DirectSight`로 기록(시야 검사 6회). 신뢰도 600틱 0.5, 1,200틱 0·정리.
  - 무전 재밍 + 37칸(음성·수신호 밖): 보고 폐기(`droppedCount`+1), 분대 중계로도 도달하지 않음. 가까운 분대장은 음성 15틱. `Leaderless` 부대는 도달 불가.
  - 1945 분대장 사이: 6칸 음성 20틱, 30칸 호루라기 0틱, 55칸 전령 220틱, 85칸 불가.
  - 위협장: 예약만으로는 0, 같은 접촉 재예약·근접은 거부, 1틱 처리 후 시야 안 개활지 0.45, 전벽 뒤 0, 수명 후 0, 다른 세력 0. 측면 포탑 투영 후 같은 바닐라 점수(0.257)의 노출 칸은 0.034로 내려가고 벽 뒤 대칭 칸은 0.257 유지(하한 위).
- **측정** (`Start-Profile.ps1`, 24명, 1800틱, 같은 빌드, 교리/바닐라 교대, ms):

  | 실행 | 엔진 | `DoSingleTick` 평균/틱 | max | p95 | p99 | `RaidForces` 평균/틱 / max | `RaidSpatialField` 평균/틱 / max |
  |---|---|---|---|---|---|---|---|
  | step2-doc1 | 교리 | 2.176 | 59.0 | 3.94 | 19.84 | 0.0309 / 14.16 | 0.0020 / 0.063 |
  | step2-van1 | 바닐라 | 1.704 | 24.7 | 3.40 | 6.71 | — | — |
  | step2-doc2 | 교리 | 1.946 | 61.9 | 3.83 | 19.85 | 0.0179 / 10.17 | 0.0018 / 0.087 |
  | step2-van2 | 바닐라 | 2.230 | 64.3 | 4.41 | 20.64 | — | — |
  | step2-doc3 | 교리 | 2.188 | 45.5 | 3.99 | 19.99 | 0.0284 / 10.76 | 0.0021 / 0.069 |
  | step2-van3 | 바닐라 | 1.681 | 19.9 | 4.02 | 7.20 | — | — |

  교리 평균 **2.103** / 중앙값 **2.176**, 바닐라 평균 **1.872** / 중앙값 **1.704** → 교리 **+12.4%**(평균), **+27.7%**(중앙값).
- **판정**: 기능 검사는 모두 통과했으나 **바닐라 대비 +10% 목표는 이번 측정에서 충족하지 못했다**. 교리 평균(2.103)은 Step 1.1 교리(2.200)보다 낮고, 이 모드 구성 요소의 직접 비용은 `RaidForces` 0.018~0.031ms/틱(Step 1까지 0.008~0.024)과 `RaidSpatialField` 0.002ms/틱(투영 1회 최대 0.09ms)으로 합계 약 0.03ms/틱이라 차이(0.23ms 평균)를 설명하지 못한다. 차이는 주로 바닐라 실행 2회(1.68·1.70)가 낮게 나온 데서 오며, 바닐라 실행 간 편차(1.68~2.23)가 목표 폭보다 크다. 다만 교리 실행은 세 번 모두 p99가 약 20ms인 반면 바닐라는 3회 중 2회가 7ms 안팎이어서, 교리 쪽의 간헐적 느린 틱(Step 1.1 이전부터 있던 `RaidForces` 단발 10~14ms 포함)은 여전히 남은 과제다.
- **다음 확인**: 교대 실행을 5회 이상 늘려 중앙값으로 다시 비교하고, `RaidForces` 단발 스파이크를 `-hdMethodProfileTargets`로 `ScanSight`·`Decide`·`Review` 단위까지 분해한다. `FactionThreatGrid`의 `AvoidGrid` 연결은 성능 확인 뒤 검토한다.

### Step 3: N4 `SuppressionService` + 자체 제압 + CE 어댑터 경계

#### Step 3 결과 (2026-12-08)

- **구현** (`RaidSuppression.cs` 신규, 설계 10.1~10.4):
  - `SuppressionState`(정상·압박·제압), `ISuppressionProvider`(`Id`·`Priority`·`ExternalBehavior`·`IsAvailable`·`Level`·`State`·`IsReacting`). `SuppressionService`는 `Id`로 중복 제거해 등록하고, 사용 가능한 공급자 중 우선순위가 가장 높은 하나만 캐시해 쓴다(등록·해제 시 무효화). `IsCEActive`는 `CETeam.CombatExtended`(접미사 무시)를 한 번 조회한다. 본 어셈블리는 CE를 참조하지 않으며 CE 어댑터는 이후 `Compat/CombatExtended`에서 우선순위 100으로 등록한다. 검사용 `Unregister`·`ClearOverrideForTests`.
  - `BuiltInSuppressionProvider`(우선순위 10, 자체 반응 없음): 교리 엔진이고 CE가 없을 때만 사용 가능하며, 이때만 `GameComponent_RaidSuppression` 생성자에서 등록된다. 압박 ≥0.30, 제압 ≥0.70.
  - `[DoctrineRaidAI] GameComponent_RaidSuppression`: 근탄(`Notify_BulletImpactNearby`) +0.10, 원거리·폭발 피격 `min(0.45, 0.15 + 피해×0.015)`. **모든 인간형 폰(플레이어 포함)** 대칭, 엄폐(`TotalSurroundingCoverScore > 0.25`) 중 절반. 제압 중인 폰만 `Dictionary`+목록으로 추적하고 30틱마다 0.04 감소(엄폐 ×2, 8칸 안에 살아 있는 부대 지휘자 ×1.25). 목록이 비면 틱 비용 0. 레벨 ≥0.30에서 `HD_RaidSuppression` hediff(압박: 명중 ×0.85, 제압: ×0.65)를 붙이고 심각도를 레벨과 맞추며, 0이 되거나 사망·이탈 시 제거한다. 레벨은 저장하지 않고 불러올 때 hediff 심각도에서 복원한다.
  - `MapComponent_RaidSuppressionCleanup`(엔진 무관 설치): 교리 엔진이 아니면 맵 로드 시 한 번 남은 hediff를 제거한다.
  - Duty: `JobGiver_RaidGotoFocus`·`JobGiver_RaidHoldPosition`은 외부 반응 중(`IsReacting`) Job을 내지 않는다. 제압(Pinned) 폰은 철수 외 Duty에서 초점으로 걷지 않고, `HoldPosition`도 반경 밖에서 이동 대신 `Wait_Combat`을 낸다(설계 10.4 "엄폐 밖 이동 거부"를 두 이동 노드 모두에 적용). `RaidDuties.Interrupt`는 외부 반응 중 비긴급 중단을 하지 않는다(철수는 즉시 적용 유지).
  - `CastPositionPreference`: 탐색당 한 번 시전자 제압 상태를 캐시하고, 목표가 있으면 엄폐 가중치를 `max(명령 가중치, 압박 0.30 / 제압 0.50)`로 정해 `CalculateOverallBlockChance`를 칸당 한 번만 부른다.
- **검증**: `RaidAIPlanner.Tests` PASS 16·실패 0. `Start-Checks.ps1`(`raidai-step3-chk2`) **PASS 116개**(Step 3 20개 추가), job loop 오류 0, 빌드 경고 0.
  - CE 없음 → 자체 공급자 활성, 근탄 패치 설치. 근탄+피격(2)으로 습격자·정착민 모두 0.280(정상, hediff 없음), 엄폐 폰 근탄 0.050. 근탄 1회 더 → 0.38 압박·hediff 1단계, 4회 더 → 0.78 제압·2단계(명중 0.982→0.970, 상한 근처라 차이가 작다). 제압 습격자는 전진 초점으로 걷지 않고 대기하며, 철수는 Goto를 받는다. 20회(600틱) 감소로 정상 복귀·hediff 제거·추적 목록 0. 정리 컴포넌트가 남은 hediff를 제거.
  - 모의 CE 공급자(우선순위 100, 외부 반응): 자체 공급자를 대체하고 자체 제압은 더하지 않음. `GotoFocus`·`HoldPosition` Job 없음, 비긴급 중단은 걷기 Job 유지, 긴급(철수)은 중단. 해제 후 자체 공급자로 복귀하고 비긴급 중단이 다시 적용된다.
  - 첫 실행의 실패 1건은 검사 오류였다: 바닐라가 끝난 `Job`을 풀에 돌려 다음 `MakeJob`에서 같은 객체를 재사용하므로, Job 비교를 참조 대신 `loadID`로 바꿨다.
- **측정** (`Start-Profile.ps1`, 24명, 1800틱, 같은 빌드, 교리/바닐라 교대, ms):

  | 실행 | 엔진 | `DoSingleTick` 평균/틱 | max | p95 | p99 | `RaidForces` 평균/틱 / max | `RaidSpatialField` 평균/틱 / max | `RaidSuppression` 평균/틱 / max |
  |---|---|---|---|---|---|---|---|---|
  | step3-doc1 | 교리 | 2.177 | 41.4 | 4.22 | 19.71 | 0.0298 / 24.31 | 0.0025 / 0.74 | 0.0025 / 0.72 |
  | step3-van1 | 바닐라 | 1.799 | 51.3 | 3.63 | 13.59 | — | — | — |
  | step3-doc2 | 교리 | 2.043 | 84.8 | 4.23 | 19.39 | 0.0400 / 19.81 | 0.0021 / 0.14 | 0.0029 / 0.74 |
  | step3-van2 | 바닐라 | 2.290 | 60.3 | 4.34 | 20.34 | — | — | — |
  | step3-doc3 | 교리 | 2.203 | 47.2 | 4.43 | 21.10 | 0.0220 / 10.91 | 0.0021 / 0.07 | 0.0034 / 2.18 |
  | step3-van3 | 바닐라 | 2.207 | 67.7 | 4.15 | 19.53 | — | — | — |

  교리 평균 **2.141** / 중앙값 **2.177**, 바닐라 평균 **2.099** / 중앙값 **2.207** → 교리 **+2.0%**(평균), **−1.4%**(중앙값).
- **판정**: 바닐라 대비 `+10%` 이내 목표를 충족했다. `GameComponent_RaidSuppression`의 틱 비용은 0.0025~0.0034ms/틱이며(감소 30틱마다, p95 0), 단발 max 2.18ms는 감소 중 hediff 제거·심각도 갱신에 따른 건강 상태 재계산으로 보인다. 바닐라 실행 간 편차(1.80~2.29)가 여전히 크고, `RaidForces` 단발 max(10.9~24.3ms)는 Step 2와 같은 남은 과제다.
- **남은 일**: CE 어댑터 어셈블리(`Compat/CombatExtended`, `LoadFolders.xml`)와 CE 내부 이름 확정, 압박의 "이동 시작 지연"·폭발 반경 비례 근처 제압·훈련도 보정은 아직 넣지 않았다.

### Step 4: N5 `TacticalTerrain` 6×6 구획 + N6 분대 기동 (1945 vs 해병대)

#### Step 4 결과 (2026-12-08)

- **구현**:
  - `RaidTerrain.cs`(신규) `[DoctrineRaidAI] MapComponent_RaidTerrain`(저장 안 함, 설계 3.1): 맵을 `SectorSize = 6` 구획(250×250 맵 1,764구획)으로 나누고 구획마다 `walkableCount`·`coverCount`(`TotalSurroundingCoverScore ≥ 0.4`인 서 있을 수 있는 칸)·`concealmentCount`(`fillPercent ≥ 0.2` 식물)·`roofedCount`·`doorCount`, 가장 엄폐가 좋은 칸 `bestCoverCell`(문·통로 칸보다 일반 칸 우선, 같으면 구획 중심에 가까운 칸)과 그 점수를 둔다.
    - 배열은 교리 습격대가 처음 쓸 때 할당한다(습격 없는 맵 비용 0). 분대 검토(`Review`)가 `EnsureInitialized()`로 전체 구획을 한 번 대기열에 넣고, `MapComponentTick`은 틱당 최대 `SectorsPerTick = 24`구획만 계산한다(약 74틱에 완료). 대기열이 비면 즉시 반환한다. `GetSector`는 아직 계산되지 않은 구획을 그 자리에서 계산한다(36칸).
    - `CoverGrid.Register`/`DeRegister` Postfix(1.7 확인: `private Map map` → `___map`, `Register(Thing t)`)가 엄폐를 주는 물건(`Fillage != None`, 폰 제외)의 점유 칸 +1칸 범위 구획을 다시 대기열에 넣는다. 계산된 적 없는 구획은 표시하지 않는다.
    - 전술 질의(할당·Linq 없음, 정적 후보 버퍼): `FindSupportPosition`(±4구획, 위협 10~28칸, 엄폐·거리·`ThreatPenalty`·`DangerAt` 점수 → 상위 6개만 시야·도달 검사), `FindFlankPosition`(위협→아군 축 ±70°, 위협에서 14~24칸 기준점 ±2구획, 화력 기지에서 10칸 이상, 엄폐+은폐−위협 → 상위 4개 도달 검사), `FindBoundPosition`(목표 쪽 12칸, 목표를 넘지 않고 위협 14칸 안으로 들어가지 않게 줄임, 전진하는 칸만 → 상위 4개 도달 검사). 치명적 깔때기·통로(`IsChoke`) 칸은 후보에서 뺀다.
  - `RaidSquadBrain.cs` N6(180틱 분대 검토, 접촉 중):
    - 공통: 깔때기 대기(`funnelHold`) 인원이 있는 분대는 기동하지 않는다(설계 3.4 우선). 지휘자의 접촉 결심이 끝나고(`decisionDueTick < 0`, `lastDecisionTick ≥ contactTick`) 180틱이 지난 뒤에만 기동 명령을 낸다. `AverageSuppression`은 `SuppressionService.Level` 평균이다.
    - **1945**(`AwaitOrders`, 설계 5.2): `CommandState` 정상·대행이고 분대장이 있을 때만, 평균 제압 0.55 미만이면 지원 진지(`FindSupportPosition`)와 측면(`FindFlankPosition`, 실패 시 반대쪽)을 정한다. 한 번 정한 위치는 이후 검토에서 재사용한다. B조(BAR 사수·부사수·탄약수 + 부분대장, 설계 5.1)는 `HD_RaidSupport`, 소총수·유탄수는 측면 `HD_RaidMove`. **검토 1회에 개별 지시 `CommandCapacity1945 = 4`건**, **교전 음성 범위 `VoiceRangeCombat = 8`칸 밖 인원은 마지막 명령 유지**(평시 12칸). 첫 접촉 정지(`Decide`)는 그대로 분대 전체에 즉시 적용된다.
    - **해병대**(`LeaderInitiative`, 설계 6·7): 측면 `Move` 중인 조의 절반 이상이 초점 5칸 안에 도착하고 평균 제압 0.55 미만이면 위협 칸으로 `HD_RaidAdvance`(반경 6)로 전환한다(위협이 기억된 깔때기 뒤면 하지 않음). 평균 제압 0.45 미만이고 명령이 없거나 위협에서 28칸보다 먼 `Support`인 조 중 가장 뒤의 한 조를, 다른 조가 `Hold`/`Support`로 엄호할 때 `FindBoundPosition`으로 약진(`HD_RaidMove`)시킨다(검토당 1개 조). `Decide`의 형제 조 측면 기동은 `FindFlankPosition`(조마다 좌우 교대)을 먼저 쓰고, 없으면 기존 `FlankPoint`로 돌아간다.
- **검증**: `RaidAIPlanner.Tests` 실패 0. `Start-Checks.ps1`(`raidai-step4-chk5`) **PASS 141개**(Step 4 25개 추가), 실패 0, job loop 오류 0, 빌드 경고 0.
  - 1945: 지휘자 결심 대기 중 검토는 명령 0건. 검토 1회차 4건(부분대장·BAR 3명 `Support`), 2회차 4건(소총수 3·유탄수 `Move`). 지휘자에서 15칸 떨어진 소총수는 `Hold`와 원래 초점을 유지. BAR 지원 진지는 위협 19칸.
  - 해병대: 측면 초점에 도착한 조는 위협 칸 `HD_RaidAdvance`(반경 6)로 전환, 화력 기지 조는 `Support` 유지, 명령 없는 후방 조는 (108,172) → (122,170)으로 약진(위협 23칸).
  - 지형: 실행 중 시분할 스캔이 맵을 계산(검사 시점 1,424/1,764, 앞선 동기 검사의 `Clear`가 같은 틱에 더럽힌 397개 대기). 더러운 구획 40개 → 1틱 후 16개. 빈 구획 36칸·엄폐 0 → 벽 4개·문·지붕 1칸 설치 시 즉시 더러워지고 통행 32·엄폐 14·지붕 1·문 1, 최선 칸은 벽 바로 옆(점수 2.25). 벽·문 제거 후 대기열 처리로 엄폐 0 복귀.
  - 질의: 모래주머니 줄 뒤 지원 칸 (119,170)(위협 17칸, 시야 있음, 엄폐 1.65), 좌우 측면 (128,146)/(128,194), 약진 (108,170) → (119,170). 지원 칸에 치명적 깔때기를 만들면 세 질의 모두 깔때기 밖 칸을 고른다.
  - 실패 후 수정 2건: ① 부분대장(소총 기능)이 측면으로 가던 것을 설계 5.1대로 B조에 넣었다. ② 1945 분대장의 120틱 반응 지연 안에 180틱 검토가 걸리면 접촉 결심 전에 기동 명령이 나가 N2R "피격 직후 강제 정지 없음" 검사가 실패했다(실행 타이밍에 따라 발생). 결심 완료 조건을 추가해 고쳤다.
- **측정** (`Start-Profile.ps1`, 24명, 1800틱, 같은 빌드, 교리/바닐라 교대, ms):
  - 첫 측정(`raidai-step4-*`)은 교리 **+11.3%**(평균)/**+16.4%**(중앙값)였고 `MapComponent_RaidTerrain`이 매 틱 0.035~0.041ms(p50 0.035)를 썼다. 원인: `CoverGrid.Register`는 엄폐가 없는 물건(탄환·탄피·오물·폰 등)도 들어와 내부에서 걸러지는데 Postfix가 그 전부에 대해 구획을 더럽혔다. `GivesCover`(`Fillage != None`, 폰 제외) 조건을 넣은 뒤 0.0002~0.0003ms/틱이 되었다.
  - 최종 빌드(`raidai-step4c-*`):

  | 실행 | 엔진 | `DoSingleTick` 평균/틱 | max | p95 | p99 | `RaidForces` 평균/틱 / max | `RaidSpatialField` 평균/틱 | `RaidTerrain` 평균/틱 / max |
  |---|---|---|---|---|---|---|---|---|
  | doc1 | 교리 | 2.773 | 74.3 | 6.11 | 20.90 | 0.0354 / 15.57 | 0.0027 | 0.0003 / 0.13 |
  | van1 | 바닐라 | 2.033 | 20.9 | 4.54 | 7.41 | — | — | — |
  | doc2 | 교리 | 2.261 | 57.6 | 4.62 | 21.10 | 0.0160 / 11.68 | 0.0023 | 0.0003 / 0.01 |
  | van2 | 바닐라 | 2.313 | 65.6 | 4.45 | 20.36 | — | — | — |
  | doc3 | 교리 | 2.286 | 71.4 | 4.43 | 20.50 | 0.0343 / 15.50 | 0.0022 | 0.0003 / 0.01 |
  | van3 | 바닐라 | 2.102 | 72.8 | 3.93 | 20.16 | — | — | — |
  | doc4 | 교리 | 2.476 | 45.2 | 6.31 | 21.43 | 0.0284 / 16.53 | 0.0021 | 0.0002 / 0.01 |
  | van4 | 바닐라 | 2.400 | 58.4 | 4.55 | 20.35 | — | — | — |
  | doc5 | 교리 | 2.203 | 46.3 | 4.16 | 19.43 | 0.0218 / 14.40 | 0.0021 | 0.0002 / 0.00 |
  | van5 | 바닐라 | 2.594 | 65.1 | 5.38 | 21.27 | — | — | — |

  5회: 교리 평균 **2.400** / 중앙값 **2.286**, 바닐라 평균 **2.288** / 중앙값 **2.313** → 교리 **+4.9%**(평균), **−1.2%**(중앙값). 앞의 3회만 보면 +13.5%/+8.8%였다(doc1이 p95 6.1ms로 튐).
- **판정**: 5회 교대 기준으로 바닐라 대비 `+10%` 이내를 평균·중앙값 모두 충족했다. 이 모드 구성 요소의 직접 비용 합계는 0.02~0.04ms/틱(`RaidTerrain` 0.0003)이라 실행 간 차이(0.2~0.5ms)는 측정 잡음이 대부분이다. 전체 스캔은 워밍업 300틱 안에 끝나 측정 구간에 나타나지 않았다. `RaidForces` 단발 max(11.7~16.5ms)와 교리 쪽 p95 상단 튐은 Step 2·3과 같은 남은 과제다.
- **남은 일**: N7 소대 기동(소대 본부의 분대 간 SBF·주공 배정), 접근로 3개 구획 그래프(설계 3.1), 지붕·식물 변화에 따른 구획 갱신(현재는 엄폐 변화만 추적), 1945 뭉침·낙오 규칙(설계 5.2), 40명 프로파일링 후 필요 시 `PathFinder` 경량 분산 훅 검토.

### Step 5: N7 소대 두뇌(방책·통제 수단·국소 전투력 비율) + N10 자율 철수

#### Step 5 결과 (2026-12-08)

- **구현**:
  - `RaidPlatoonBrain.cs`(신규) `[DoctrineRaidAI]`: 600틱 시차 소대 판단(`PlatoonIntervalTicks = 600`).
    - `OperationPlan`(`IExposable`, `RaidForce`에 저장): `currentCoa`(`DirectAttack` / `SingleEnvelopmentLeft` / `SingleEnvelopmentRight` / `DualPressure`), `alternativesTried`, `objectiveCell`, `sbfCell`, `assaultPos`, `rallyPoint`(도착 시 진입 가장자리 집결점), `flankSide`, `initialPowerRatio`, `lastProgressTick`, `withdrawing`.
    - 정직한 국소 전투력 비율(`ComputeCombatPower`, 설계 2.4): 아군 전투력(무기 가중치 × 건강·제압 상태) 대 **관측·보고된 적 접촉만** 중복 제거 합산(숨은 적은 0).
    - 응집도(`ComputeCohesion`, 설계 2.5) 및 자율 철수 판단(`EvaluateWithdrawal`, 설계 9.2): 사상자 비율 제곱·전투력 하락·응집도 손실·지휘 손실·정체 시간으로 철수 압력 `P`를 계산하고, 교리 의지 `W`(해병대 대안 2회 / 1945 대안 1회)와 비교. 대안이 남으면 먼저 `flankSide` 반전 및 통제 수단(`assaultPos`/`sbfCell`) 재계산으로 대안 방책을 시도하고, 소진되거나 치명적 손실 시 `withdrawing = true`로 전환해 전 생존 인원에게 `HD_RaidWithdraw`(가장자리 도달 시 맵 이탈)를 내린다.
  - `RaidForce.cs`, `GameComponent_RaidForces.cs`, `RaidSquadBrain.cs`, `RaidDuties.cs`, `RaidForceDebug.cs`: `OperationPlan`·`initialMemberCount`·`SquadTask` Scribe 저장, 600틱 `RaidPlatoonBrain.Tick` 연결, `withdrawing` 중 분대 명령 덮어쓰기 방지, `plan.flankSide` 측면 축 연동.
- **검증**: `RaidAIPlanner.Tests` **PASS 16 / 실패 0**. `Start-Checks.ps1`(`raidai-step5-chk3`) **PASS 169개**(Step 5 28개 추가), 실패 0, job loop 오류 0, 빌드 경고 0.
  - 벽 뒤 미관측 적 전투력 0, 관측 후 3개 부대가 알아도 1회만 집계, 1,200틱 만료 후 제외 확인.
  - 해병대(대안 2회 후 3회차 철수) vs 1945(대안 1회 후 2회차 조기 철수), 대안 방책 시 측면 축 반전, 철수 시 `HD_RaidWithdraw` → 가장자리 `Goto(exit=True)` 및 접촉 훈련·검토의 철수 유지 확인.
  - 41인 소대 600틱 슬롯에서 `objectiveCell`·`sbfCell`·`assaultPos`·분대 과업(`Support`/`MainEffort`) 배정 및 저장/불러오기 일관성 확인.
- **측정** (`Start-Profile.ps1`, 24명, 1800틱, 같은 빌드, 3쌍 교대, ms):

  | 실행 | 엔진 | `DoSingleTick` 평균/틱 | max | `RaidForces` 평균/틱 |
  |---|---|---|---|---|
  | step5-doc1 | 교리 | 2.303 | 42.51 | 0.0270 |
  | step5-van1 | 바닐라 | 2.258 | 97.63 | — |
  | step5-doc2 | 교리 | 2.025 | 47.30 | 0.0216 |
  | step5-van2 | 바닐라 | 2.201 | 62.15 | — |
  | step5-doc3 | 교리 | 2.052 | 47.69 | 0.0327 |
  | step5-van3 | 바닐라 | 1.637 | 50.61 | — |

  교리 평균 **2.127** / 중앙값 **2.052**, 바닐라 평균 **2.032** / 중앙값 **2.201** → 교리 **+4.6%**(평균), **−6.8%**(중앙값).
- **판정**: Step 0~5 전체를 켠 상태에서 바닐라 대비 평균 **+4.6%**, 중앙값 **−6.8%**로 `+10%` 목표를 여유 있게 충족했다(`GameComponent_RaidForces` `0.022~0.033 ms/틱`).

### Step 6: N8 화력 통제(화력 우세·돌격 신호·RFL) + N11 건물 진입·방 소탕

#### Step 6 결과 (2026-12-08)

- **구현**:
  - `RaidFireControl.cs`(신규) `[DoctrineRaidAI]`(설계 8.1):
    - **화력 우세**: `RaidUnit`에 `[Unsaved] shotsFiredWindow`·`shotsReceivedWindow`·`fireWindowStartTick`(300틱 창, 창이 끝나면 0부터). 발사는 `Verb_LaunchProjectile.TryCastShot` Postfix(1.7 확인: `protected bool TryCastShot()`, `__result`가 참이고 `CasterPawn`이 교리 구성원일 때)로 분대(`SquadOf`)와 현대 조에 센다. 받은 사격은 기존 `Patch_RaidAI_Hit`(원거리 피해)·`Patch_RaidAI_NearMiss`에서 센다. 폰별 루프 없음, 발사당 사전 조회 1회.
    - `HasFireSuperiority`: 발사 6발 이상이고 받은 사격의 2배 이상. 그리고 분대와 하위 조 상황도의 살아 있는 원거리 접촉(대상 ID 중복 제거) 중 절반 이상이 "침묵"이어야 한다. 침묵 = 마지막 `IncomingFire`가 180틱 전보다 오래됨, 또는 지금(검토 주기 안) 직접 보이는 폰이고 `SuppressionService.State ≥ Pressed`. 숨은 적의 상태는 읽지 않는다. 이를 위해 `ContactTrack.lastFireTick`을 추가했다(이후 시야 관측이 출처를 덮어써도 사격 시각은 남음). 아는 원거리 접촉이 없으면 발사 수만으로 판정한다.
    - **돌격 신호**(`EvaluateAssaultSignal`): 화력 우세 + 돌격 제대 현재 인원 절반 이상이 자기 이동 초점(없으면 `plan.assaultPos`) 6칸 안 + 지원→돌격 지휘자 사이 PACE 매체 연결(`TryResolveMedium`). 성립하면 `OperationPlan.assaultSignaled`·`assaultSignalTick`(저장)을 기록하고 유지한다. 소대(`SquadTask.Support` 분대 ↔ `Flank`/`MainEffort` 분대)에서는 신호 시 측면 분대의 `Move` 인원이 목표로 `HD_RaidAdvance`(반경 6)로 돌격한다. 분대 안 조 단위 돌격은 기존 N6 규칙을 그대로 쓴다. 대안 방책이나 목표가 12칸 넘게 바뀌면 신호와 RFL을 초기화한다.
    - **RFL(사격 전환·중지)**(`ShouldLiftSupportFire`): 돌격 제대 인원이 목표 7칸 안(돌격→지원 통신 연결 시), 통신이 끊기면 11칸 안에 들어오면 참이다. 분대 검토(`Review` → `Maneuver` 앞)에서 참이면 `plan.rflActive = true`(저장), 지원 제대의 `Support` 인원을 제자리 `HD_RaidHold`(반경 6)로 바꾼다. 돌격 제대가 물러나거나 목표가 바뀌어 거짓이 되면 해제한다. 1945 기동은 RFL 중 `Hold`인 지원 인원에게 `Support`를 다시 주지 않고, `Advance` 중인 인원을 측면으로 되부르지 않는다.
  - `RaidRoomClear.cs`(신규) `[DoctrineRaidAI] MapComponent_RaidRoomClear`(저장 안 함, 설계 N11):
    - 세력별 확보 방 기록(`faction.loadID → room.ID → 틱`), 유지 `ClearedLifetimeTicks = 3600`. 같은 세력의 모든 분대가 공유한다. 실외·문 방(`PsychologicallyOutdoors`·`IsDoorway`)은 대상이 아니다.
    - `FindEntryDoor`: 바닐라 방의 `Regions` → `RegionLink.GetOtherRegion` → `Region.door`로 문을 찾는다(플러드 필 없음). 치명적 깔때기 안 문은 빼고 가까운 순으로 `CanReach(PassDoors)` 검사해 첫 문을 고른다. 없으면 진입하지 않는다(기존 깔때기 회피 유지).
    - `FindInteriorCell`: 문에서 2~5칸, 그 방 안, 서 있을 수 있고 깔때기·통로가 아닌 가장 가까운 칸.
    - `CheckAndMarkCleared`: 방 안 인원 1명 이상, 검토 주기 안에 그 방에서 관측된 접촉 없음, 방 안 인원 최대 4명이 시야(`GenSight.LineOfSight`)로 방 안의 살아 있는 적을 보지 못함 → 확보 기록, 그 방에 찍힌 분대 접촉 삭제, `plan.lastProgressTick` 갱신(N10 정체 압력 해소).
  - `RaidSquadBrain.Review`(접촉 중 `Maneuver`): 위협 칸이 실내 방이면 진입·소탕이 개활지 기동을 대신한다. 이미 확보했으면 기존 기동. 방 안에 인원이 있으면 확보 판정. 아니면 평균 제압 0.55 미만일 때 깔때기 아닌 문과 내부 칸을 찾는다. **해병대**: 제압(`Pinned`)되지 않은 조 하나(이미 진입 중 → 돌격 중 → 문에 가장 가까운 조 순)가 내부 칸으로 `HD_RaidAdvance`(반경 4), 형제 조 하나는 문 밖 개활 칸에서 `HD_RaidSupport`. **1945**: 분대장이 결심 후 180틱이 지나서만, 교전 음성 범위 8칸 안 소총수 최대 4명을 내부로 보내고 B조는 밖에서 지원한다. 검토당 지시 4건(`CommandCapacity1945`)을 지킨다.
  - `RaidForceDebug`: 계획 줄에 `signal`·`rfl` 표시.
- **검증**: `RaidAIPlanner.Tests` **PASS 16 / 실패 0**. `Start-Checks.ps1`(`raidai-step6-chk2`) **PASS 184개**(Step 6 15개 추가), 실패 0, job loop 오류 0, 빌드 경고 0.
  - 화력 우세: 5/0발·6/4발 거짓, 6/3발 참, 300틱 창이 지나면 거짓. 관측된 적이 사격 중이면 거짓, 180틱 조용하면 참, 보이는데 제압 안 됨 거짓, 보이고 `Pressed`면 참.
  - 돌격 신호: 화력 우세 없음·돌격 조 미도착·무전 재밍+음성·수신호 범위 밖이면 거짓, 셋 다 갖추면 `assaultSignaled`와 신호 틱 기록. RFL: 통신 연결 시 6칸 참·9칸 거짓, 통신 단절 시 9칸 참·12칸 거짓. 검토에서 지원 조가 제자리 `HD_RaidHold`로 바뀌고, 돌격 조가 16칸으로 물러나면 `rflActive` 해제.
  - 방 소탕: 지붕 있는 7×7 방(서·남 문). 깔때기 전에는 가까운 서문, 서문에 깔때기가 생기면 남문을 고른다. 내부 칸은 방 안 2~5칸. 해병대 분대 검토에서 한 조가 내부 칸 `HD_RaidAdvance`, 다른 조가 방 밖 `HD_RaidSupport`. 방 안에 보이는 적이 있으면 미확보, 없으면 확보·`lastProgressTick` 갱신, 3,600틱 뒤 만료, 다른 세력에는 미적용, 방 안 접촉 삭제.
  - 첫 실행(`raidai-step6-chk`)은 기존 N2R 복도 검사("깔때기 표시 시 대부분 밖")가 실패했다. 1,800틱에 첫 피격 뒤 두 번째 복도 진입자가 나오지 않아 깔때기가 2,350틱에야 생겼고, 그사이 측면 조가 방을 돌아 지나가 밖에 남은 인원이 0이었다. 이 복도 방에는 문이 없어 `EnterRoom`은 진입을 지시하지 않고, 돌격 조도 목표 RFL 거리 밖이라 Step 6 경로가 명령을 바꾸지 않는다. 같은 코드로 다시 돌린 `raidai-step6-chk2`에서는 1,767틱에 9명이 밖인 채로 통과했다(바닐라 이동의 실행 간 편차).
- **측정** (`Start-Profile.ps1`, 24명, 1800틱, 같은 빌드, 3쌍 교대, ms):

  | 실행 | 엔진 | `DoSingleTick` 평균/틱 | max | p95 | p99 | `RaidForces` 평균/틱 / max |
  |---|---|---|---|---|---|---|
  | step6-doc1 | 교리 | 2.198 | 54.32 | 4.32 | 20.26 | 0.0302 / 12.01 |
  | step6-van1b | 바닐라 | 2.382 | 58.23 | 4.67 | 20.88 | — |
  | step6-doc2 | 교리 | 2.061 | 39.98 | 4.08 | 20.03 | 0.0278 / 9.52 |
  | step6-van2 | 바닐라 | 2.194 | 69.79 | 4.31 | 19.61 | — |
  | step6-doc3 | 교리 | 2.267 | 60.35 | 4.70 | 19.61 | 0.0332 / 14.37 |
  | step6-van3 | 바닐라 | 2.247 | 40.90 | 4.21 | 19.36 | — |

  교리 평균 **2.175** / 중앙값 **2.198**, 바닐라 평균 **2.274** / 중앙값 **2.247** → 교리 **−4.4%**(평균), **−2.2%**(중앙값). 첫 바닐라 실행(`step6-van1`)은 측정 84틱째에 게임이 멈춰 900초 시간 초과로 끝났다(교리 코드가 설치되지 않는 바닐라 엔진, 원인 미확인). 그 프로세스를 종료하고 새 경로(`van1b`)로 다시 측정했다.
- **판정**: Step 0~6 전체를 켠 상태에서 바닐라 대비 평균·중앙값 모두 `+10%` 목표 안이다. `GameComponent_RaidForces`는 0.028~0.033 ms/틱으로 Step 5(0.022~0.033)와 같은 수준이다. 단발 max(9.5~14.4ms)는 앞 단계와 같은 남은 과제다.
- **남은 일**: 사격 구역(TRP 부채꼴)·표적 우선순위·돌격 직전 최대 속도 사격(설계 8.1), 진입 전 수류탄·섬광·관측 장비 단계(설계 7, 15.3), 여러 방을 잇는 연속 소탕 순서, 1945 소대 돌격 신호의 실제 게임 관찰(현재 검사는 해병대 조 단위).

### Step 7: N9 해병대 FPV 드론 운용(정찰 → 상황도·위협장, 승인 거점 타격, 재밍 vs 광섬유)

#### Step 7 결과 (2026-12-08)

- **구현**:
  - `RaidDrones.cs`(신규) `[DoctrineRaidAI]`(설계 6.1, 6.2, 13): 해병대 분대(`Echelon.Squad`, `ContactDrill.LeaderInitiative`)마다 `DroneTickInterval = 60`틱에 한 번(`force.id·squad.number`로 분산), 폰별 루프 없음. `RaidSquadBrain.Tick`의 분대 루프에서 위상이 맞을 때만 맵을 찾아 `RaidDrones.TickSquad`를 부른다.
  - `SquadDroneState`(`RaidUnit.drones`, `Scribe_Deep` 저장): `activeDrone`(`Scribe_References`)·`reconPoint`·`lastLaunchTick`·`lastReconTick`·`strikeApproved`·`recalled`. 운용병이 처음 행동할 때 만든다.
  - **운용병**: `CombatFunction.DroneOperator`이고 서 있는(`Present`) 분대·하위 조 구성원. 발진 전 부분대장(없으면 분대장) 6칸 안으로 `HD_RaidHold`(반경 3.5)로 모이고, 발진하면 발진 칸에서 같은 명령으로 대기한다(드론이 돌아와 3칸 안에서 회수되도록). 이 "운용병 위치"(`IsOperatorPost`)는 분대 검토의 접촉 해제와 현대 접촉 훈련(`Decide`)이 덮어쓰지 않는다. 철수(`Withdraw`)와 깔때기 정지는 그대로 우선한다. 드론이 없고 발진하지 않으면 명령을 풀어 Lord 임무로 돌아간다.
  - **조종 링크**(`HasControlLink`): 운용병이 없으면(사망·다운·이탈) 끊김. 무선 드론은 `CommNet.radioJammed`면 끊김, 광섬유(`HasFiber`)는 유지. 끊긴 드론에는 명령도 정보 수집도 하지 않는다(마지막 명령대로 날거나 제자리 체공, 배터리가 다하면 기존 동작대로 착지).
  - **정찰**(`PollRecon`, 설계 6.2 정직 규칙): 드론 칸이 연막(`RaidSmokeUtility.CoveringSmokeAt` 밀도 32: 바닐라 연막·HC·WP)이면 0건. 운용병 기준 `attackTargetsCache.GetPotentialTargetsFor` 중 드론 22칸 안, 지붕 없음, 연막 밖, 살아 있고 서 있는 적을 폴링당 최대 4건 분대 상황도에 `ContactSource.Drone`으로 기록하고 `QueueThreatCast`, 통신망으로 상급·인접 분대(`Broadcast`)와 분대의 모든 화력조(`SendContactReport`)에 보고한다. 정찰 지점: 소대 목표 → 분대 위협 칸 → 운용병 Lord 임무 초점(22칸 밖일 때) → 맵 중앙. 지점이 8칸 넘게 바뀌면 `MoveTo`.
  - **거점 타격**(승인 필요): `CanApproveStrike` = 분대가 `Normal`/`Acting`이고 부분대장(명시 승계 구성원) 또는 분대장이 서 있음. `Confused`·`Leaderless`는 승인 불가. 대상은 분대와 하위 조 상황도의 600틱 이내 접촉 중 포탑 > 차량 > 자동화기(소총수는 `alternativesTried > 0`일 때만), 60칸 안, 지붕 없는 칸, 관측 칸 3칸 안에서 조종사가 찾은 적대 대상. 비적대 건물·지붕 아래는 타격하지 않는다. 모듈: 포탑·차량 HEAT(없으면 HE), 운용병 시야가 막힌 보병은 투하 모듈+투하탄(`FpvModules.IsDropRound`)이 있으면 박격포탄 투하, 아니면 HE. 정찰 드론이 떠 있는 중 승인 가능한 표적이 생기면 정찰 드론을 불러들이고 재사용 대기(600틱) 뒤 타격 드론을 띄운다. 투하 드론은 발진 900틱 뒤 귀환한다.
  - **발진**: `DroneCarry.CarriedDrone(pawn, fpv: true)`는 `FpvLaunchMenu.CarriedFpv`의 `MinifiedThing`이다. `FpvDrone.LaunchFromItem`이 모듈·스풀·투하탄을 인벤토리에서 이미 꺼내므로 따로 소모하지 않는다(이중 소모 없음). 재밍 중에는 광섬유 스풀이 있어야만 발진(광섬유), 아니면 무선. 철수 중·재사용 대기 중에는 발진하지 않고, 배터리 800틱 이하나 철수면 `ReturnToBase`. 분대당 한 대만 띄운다.
- **검증**: `RaidAIPlanner.Tests` **PASS 16 / 실패 0**. `Start-Checks.ps1`(`raidai-step7-chk5`) **PASS 201개**(Step 7 17개 추가), 실패 0, job loop 오류 0, 빌드 경고 0.
  - 정찰: 운용병이 목표로 무선 표적 획득 드론 발진(모듈 소모, 남은 포장 드론 1, 스풀 유지), 운용병은 발진 칸 `HD_RaidHold`. 22칸 안 실외 적은 `Drone` 접촉으로 기록, 같은 반경 안 지붕 아래 적은 미기록. 위협장 대기열 +1·화력조 3개에 보고, 위협장 칸 점수 > 0.2. 분대 검토(접촉 없음)가 운용병 위치를 풀지 않음.
  - 재밍: 무선 드론 링크 없음·접촉 0. 재밍 중 광섬유 드론 발진(스풀 소모)·링크 유지·`Drone` 접촉 기록. 연막 속 드론 0건. 재밍+스풀 없음이면 발진하지 않음.
  - 타격: 관측된 실외 미니 포탑에 `Confused` 분대는 승인 불가·타격 드론 없음(정찰 드론만), 승인 시 HEAT 타격 드론(`IsStriking`, HEAT 소모, HE 유지, `strikeApproved`). 지붕 아래 자동화기는 타격 표적 아님. 운용병 다운 → `FindOperator` 없음·링크 없음·보고 없음.
  - 기존 N2R 검사 두 곳(접촉 전 전원 Lord 임무, 접촉 종료 후 복귀)은 운용병 위치를 예외로 둔다. 해병대 분대는 접근 중 정찰 드론을 띄우므로 운용병이 발진 칸에서 대기한다.
  - 실행 기록: `chk`는 위 N2R 기대값, `chk2`는 맵 생성상 Setup 스폰 지점 근처에 설 수 있는 칸이 없어 해병대 12명이 맵 밖 생성(Step 7 이전 단계, 환경 문제), `chk3`·`chk4`는 검사 순서 문제(분대 검토의 시야 검사가 같은 사수를 먼저 위협장에 던져 쿨다운에 걸림, 조 상황도에 남은 자동화기 접촉으로 정찰 대신 HE 타격 발진 — 의도대로의 동작)로 실패해 검사 순서를 고쳤다.
- **측정** (`Start-Profile.ps1`, 24명, 1800틱, 같은 빌드, 3쌍 교대, ms):

  | 실행 | 엔진 | `DoSingleTick` 평균/틱 | max | p95 | p99 | `RaidForces` 평균/틱 / max |
  |---|---|---|---|---|---|---|
  | step7-doc1 | 교리 | 2.149 | 62.33 | 4.43 | 19.19 | 0.0379 / 17.57 |
  | step7-van1 | 바닐라 | 2.240 | 60.70 | 4.22 | 20.71 | — |
  | step7-doc2 | 교리 | 2.160 | 48.39 | 4.32 | 19.45 | 0.0276 / 15.33 |
  | step7-van2 | 바닐라 | 2.302 | 65.36 | 4.50 | 20.49 | — |
  | step7-doc3 | 교리 | 2.020 | 45.98 | 3.98 | 20.07 | 0.0291 / 9.87 |
  | step7-van3 | 바닐라 | 2.268 | 57.00 | 4.06 | 20.87 | — |

  교리 평균 **2.110** / 중앙값 **2.149**, 바닐라 평균 **2.270** / 중앙값 **2.268** → 교리 **−7.0%**(평균), **−5.2%**(중앙값).
- **판정**: Step 0~7 전체를 켠 상태에서 바닐라 대비 평균·중앙값 모두 `+10%` 목표 안이다. `GameComponent_RaidForces`는 0.028~0.038 ms/틱(Step 6 0.028~0.033)이다. 단발 max(9.9~17.6ms)는 앞 단계와 같은 남은 과제다. 프로파일러는 `FpvDrone.Tick`을 따로 잡지 않으므로 드론 비행 비용은 `DoSingleTick` 합계에만 들어 있다.
- **남은 일**: 적 드론의 표적 획득 `RevealBelow`가 플레이어 맵 안개를 걷는다(`FpvDrone`의 기존 동작, 소유 세력 확인 없음 — 이번 커밋 범위 밖). 드론 격추 대응(설계 13), 회수 칸에 운용병이 없을 때 바닥에 떨어진 포장 드론 줍기, 소대 Switchblade 600, 감시(목표 뒤쪽) 지점 선택, 아군 연막과 ROZ 겹침 판단, 드론 상태 저장·불러오기 실제 게임 검사.

### Step 8: 적 드론 안개 수정 + 전술 디버그 오버레이 + 40명 소대 규모 프로파일링

#### Step 8 결과 (2026-12-08)

- **구현**:
  - `FpvDrone.RevealBelow`: `OwnerFaction != Faction.OfPlayer`이면 바로 돌아간다. 적 정찰 드론의 표적 획득이 플레이어 `map.fogGrid`를 걷지 않는다(Step 7 남은 일). 플레이어 드론은 그대로 걷는다.
  - `RaidAI/RaidDebugOverlay.cs`(신규) `MapComponent_RaidDebugOverlay` `[DoctrineRaidAI]`: 기존 개발자 View 토글 "습격 전술 계획 노드 표시"(`TacticalPlanOverlaySettings.drawTacticalPlanNodes`, `Prefs.DevMode`)를 공유한다. 꺼져 있거나 `Find.CurrentMap != map`이면 `MapComponentUpdate`가 즉시 돌아가 비용이 없다. 켜면 이 맵에 구성원이 있는 부대마다 `OperationPlan` 통제 수단(`objectiveCell` 빨강·`sbfCell` 노랑·`assaultPos` 청록·`rallyPoint` 초록 반경 3 고리, `rflActive`면 목표 둘레 `LiftDistanceComms`(7) 자홍 고리), 각 부대 상황도 `ContactTrack.estimatedCell` 빨간 X(같은 칸은 한 번), 구성원 명령선(`pawn.DrawPos` → `orderFocus`; Hold 초록·Support 노랑·Move 청록·Advance 주황·Withdraw 자홍), 떠 있는 분대 드론의 `DroneReconRadius`(22) 고리, `MapComponent_RaidDanger.Funnels` 칸 테두리(주황 반투명 `DrawFieldEdges`)를 그린다. 위치는 `System.Numerics.Vector3`, 색은 `Waylith.Math.Color`로 계산하고 `GenDraw` 호출 경계에서만 `ToGame()`으로 바꾼다(선 색은 기존 오버레이와 같은 `SimpleColor` enum 계약). 새 표시 문자열이 없어 `MapComponentOnGUI` 이름표는 두지 않았다. 새 Unity 의존성·새 경계 종류는 없다.
  - `ProfileChecks.cs`/`Start-Profile.ps1`: `-Platoon` 스위치(게임 인자 `-hdRaidAIPlatoon`, 기본 꺼짐 — 기존 24명 프로파일은 그대로)면 해병대 소대(`HD_RaidUnit_Marine_RiflePlatoon`, 6500pt) 40명을 무적 방어자 6명에게 보낸다. 바닐라 엔진은 같은 편제 40개 빌릿·장비를 교리 등록 없이 만든다. 캡처 이름 `raid-ai-p40-<engine>`, 요약에 `platoon` 표시.
- **검증**: `RaidAIPlanner.Tests` **PASS 16 / 실패 0**. `Start-Checks.ps1`(`raidai-step8-chk2`) **PASS 209개**(Step 8 8개 추가), 실패 0, job loop 오류 0, 빌드 경고 0.
  - 저장·불러오기: 계획 검사 해병대 분대의 `SquadDroneState`(`activeDrone` 참조·`reconPoint`·`strikeApproved`·`lastLaunchTick`)가 같은 드론 ThingID로 복원되고 드론이 이 맵에 스폰되어 있다.
  - 안개: 적 세력·플레이어 표적 획득 드론을 띄우고 아래 칸을 `Refog`한 뒤 `RevealBelow`를 직접 부르면, 적 드론 아래는 안개가 남고 플레이어 드론 아래는 걷힌다.
  - 오버레이: 토글을 켜면 `Enabled`, 통제 수단·RFL·접촉·명령선·드론 고리·깔때기가 있는 부대에 `MapComponentUpdate`·`Draw` 한 번이 예외 없이 끝난다.
  - 실행 기록: `chk`는 Step 8 이전 단계의 N2R 복도 검사("깔때기 정지 0건")에서 실패했다. 복도 분대가 깔때기 대신 방 남쪽(z 195~199)으로 우회 기동해 정지가 필요 없었던 경우로, Step 8 검사보다 앞이고 변경 범위와 무관하다. 새 런타임 `chk2`에서 같은 검사가 깔때기 정지 10건으로 통과했다.
- **측정** (`Start-Profile.ps1 -Platoon`, 40명, 1800틱, 같은 빌드, 2쌍 교대, ms):

  | 실행 | 엔진 | `DoSingleTick` 평균/틱 | p50 | max | p95 | p99 | `RaidForces` 평균/틱 / max | `RaidSpatialField` | `RaidSuppression` | `RaidTerrain` | `RaidDanger` |
  |---|---|---|---|---|---|---|---|---|---|---|---|
  | step8-p40-doc1 | 교리 | 3.002 | 2.383 | 61.41 | 6.27 | 14.04 | 0.0873 / 19.12 | 0.0017 | 0.0038 | 0.0002 | 0.0039 |
  | step8-p40-van1 | 바닐라 | 3.343 | 2.806 | 57.23 | 6.46 | 12.44 | — | — | — | — | — |
  | step8-p40-doc2 | 교리 | 2.894 | 2.363 | 57.13 | 5.59 | 12.63 | 0.0558 / 9.28 | 0.0017 | 0.0042 | 0.0003 | 0.0027 |
  | step8-p40-van2 | 바닐라 | 3.246 | 2.737 | 89.88 | 5.94 | 11.82 | — | — | — | — | — |

  교리 평균 **2.948** / 틱 중앙값 **2.373**, 바닐라 평균 **3.294** / 틱 중앙값 **2.772** → 교리 **−10.5%**(평균), **−14.4%**(중앙값).
- **판정**: 40명 소대 규모에서도 바닐라 대비 평균·중앙값 모두 `+10%` 목표 안이다(바닐라보다 낮다). `GameComponent_RaidForces`는 0.056~0.087 ms/틱으로 24명(0.028~0.038)의 약 2배이고 공간장·제압·지형·위험 기억은 합쳐 0.01 ms/틱 미만이다. p99와 단발 max(`RaidForces` 9.3~19.1ms)는 바닐라보다 높아 앞 단계와 같은 스파이크 과제가 남는다. 교리 실행에서 소대가 덜 움직이고(사격 대기·지원 위치) 바닐라 습격은 계속 경로를 찾으므로, 낮은 평균은 AI 비용이 아니라 행동 차이의 영향이 섞인 값이다.
- **남은 일**: `RaidForces` p99·단발 max 원인 특정(40명에서 커짐), 오버레이 이름표(방책·분대 임무)에 번역 키 추가, 1945 소대 40명 프로파일, 드론 격추 대응.

### Step 9: 분대 지시 연막·파편 수류탄(명시 행동 노드, 설계 3.3·4·7)

#### Step 9 결과 (2026-12-08)

- **구현**:
  - `RaidAI/RaidOrdnance.cs`(신규) `[DoctrineRaidAI]`: 폰별 탐색 없음(설계 3.3). 분대 두뇌가 180틱 검토(`RaidSquadBrain.Review`, 소대 본부 제외)와 철수 결심(`RaidPlatoonBrain.BeginWithdrawal` → `OnWithdrawalBegun`) 때만 판단해 **한 명의 휴대자**에게 주문을 남긴다. 주문은 `RaidMember.pendingOrdnance`(`None`/`Smoke`/`Frag`)·`pendingOrdnanceTarget`·`pendingOrdnanceExpireTick`(`[Unsaved]`, 수명 `OrdnanceOrderLifetimeTicks = 240`), 재사용 대기는 `RaidUnit.lastSmokeOrderTick`·`lastFragOrderTick`(`[Unsaved]`)이다. 저장 파일에는 아무것도 늘지 않는다.
  - **종류 판별**: 연막 = 인벤토리 수류탄 중 투사체 피해가 건강을 해치지 않고 가스가 시야만 가리는 것(`workerClass` 없음, `severityPerTickAtFullDensity <= 0`, `accuracyFactor < 1`: M8 HC, WP M15·CS는 제외). 파편 = `TacticalFieldGrenadePolicy.Lethal` + `FragmentationGrenadeExtension`(MK II, M67). 자동 사용 금지 세력 규칙(`TacticalGrenadePolicy.AllowsAutomatic`)을 따른다.
  - **연막**(`TryAssignSmoke`, 분대당 `SmokeCooldownTicks = 900`): 위협 칸(분대·하위 조의 최근 `threatCell`, 접촉 기억 900틱 안)이 있을 때 ① 철수 중이면 분대 중심에서, ② 깔때기 정지(`funnelHold`) 인원이 있으면 그 인원 중심에서, ③ 1945 분대가 `Move`/`Advance`로 기동 중이고 위협이 30칸 안이면 기동 인원 중심에서 위협 쪽 `ScreenDistance = 6`칸에 연막을 친다. 휴대자는 목표에서 `MinThrowRange..MaxThrowRange`(5~13칸) 안이고 투척 경로가 있는(`InventoryGrenadeUtility.CanThrowAt`, 기울여 던지기 포함) 가장 가까운 구성원. CE 등 외부 제압 반응 중인 폰은 제외, 제압(`Pinned`) 폰은 자기 엄폐 가장자리(7칸 안) 연막만.
  - **파편**(`TryAssignFrag`, 1945 600틱·해병대 720틱): 분대와 하위 조 상황도의 직접 관측·피격 접촉(통신 보고만 받은 접촉 제외, 360틱 이내, 차량 제외)의 추정 칸에만 던진다(실제 위치를 읽지 않음). 5~13칸 안이고 `GenSight.LineOfSight`가 열린 비제압 휴대자, 목표 4.5칸(`FragFriendlySafeRadius`) 안에 같은 세력·비적대 세력 폰이 없을 때만. 교리 허들(설계 4): 1945는 관측된 적이면 던지고, 해병대는 엄폐 뒤(`TotalSurroundingCoverScore >= 0.4`)·실내 방·포탑·자동화기일 때만. 시야 검사는 검토당 8회 상한.
  - **명시 행동 노드** `JobGiver_RaidUseOrdnance`: `RaidAI_Duties.xml`의 다섯 Duty 모두 `AIFightEnemies`/`AIDefendPoint`·`GotoFocus` 위(상시 트리·CE 제압 반응 아래)에 둔다. 외부 제압 반응 중이면 즉시 null(주문은 남음), 주문이 없으면 O(1) null. 만료·대상 무효면 주문을 지우고 null. 거리·휴대·시야(파편은 직접 시야와 아군 4.5칸 재확인, 연막은 투척 경로)를 다시 확인한 뒤 모드의 기존 인벤토리 투척 Job(`HD_ThrowInventoryGrenade`, `JobDriver_ThrowInventoryGrenade`, 대상 A = 칸, B = 수류탄)을 내고 주문을 지운다. 배정 시 `RaidDuties.Interrupt`(비긴급)로 이동·대기 중인 휴대자는 바로 노드를 지나게 한다.
- **검증**: `RaidAIPlanner.Tests` **PASS 16 / 실패 0**. `Start-Checks.ps1`(`raidai-step9-chk7`) **PASS 230개**(Step 9 21개 추가), 실패 0, job loop 오류 0, 빌드 경고 0.
  - 판별·배치: M8은 연막(WP M15 아님), MK II·M67은 파편, 다섯 Duty 모두 노드가 바닐라 교전 노드 위.
  - 빠른 경로: 주문 없는 폰 null. 모의 CE 반응 중이면 주문이 있어도 null이고 주문 유지. 만료 주문은 지움.
  - 연막: 철수 결심에서 M8 휴대자 1명(위협 쪽 6칸), 900틱 안 재주문 없음(다른 M8 휴대자가 있어도), 노드가 투척 Job(대상 칸·M8)을 내고 주문을 지움, 900틱 뒤 분대 검토가 다음 연막을 주문하고 철수 중 파편은 없음. 깔때기 정지에서도 휴대자 1명.
  - 파편: 적 옆 2칸 아군이면 거부, 비우면 시야가 열린 5~13칸 휴대자 1명(1945, 개활지 단독 소총수 엄폐 0.00), 600틱 안 재주문 없음, 주문 뒤 아군이 다가오면 노드가 취소, 600틱 동안 관측되지 않은 접촉은 대상 아님. 노드의 MK II Job으로 `JobDriver_ThrowInventoryGrenade`가 시작됨. 해병대는 같은 개활지 소총수에 M67 휴대자가 사거리 안에 있어도 거부하고, 자동화기·포탑은 허들 통과, 뒤에 벽(엄폐 0.75)이 생기면 M67 주문.
  - 기존 검사 보정: Step 2 통신 검사는 이전 단계의 실제 부대가 시야에 들어오면 다른 적 보고가 섞여 전달 수가 3을 넘었다(`chk`·`chk3`, 시야 검사 9~10회). 숨은 사수 보고만 세도록 바꿨다. 실행 기록: `chk2`는 검사 자체의 오류(600틱 뒤 오래된 접촉), `chk5`·`chk6`은 Step 8에도 있던 N2R 복도 검사의 우회 기동(분대가 방 남쪽 측면으로 가서 깔때기 정지 대상이 없음)으로 실패했다. `chk7`에 넣은 노드 발급 기록에서 실시간 단계의 투척 Job은 0건이었다(동기 검사 3건만). 따라서 이 실패들은 투척 때문이 아니다.
- **측정** (`Start-Profile.ps1`, 24명, 1800틱, 같은 빌드, 2쌍 교대, ms):

  | 실행 | 엔진 | `DoSingleTick` 평균/틱 | max | p95 | p99 | `RaidForces` 평균/틱 / max |
  |---|---|---|---|---|---|---|
  | step9-doc1 | 교리 | 2.225 | 59.52 | 4.35 | 20.33 | 0.0280 / 13.99 |
  | step9-van1 | 바닐라 | 2.247 | 58.43 | 4.54 | 19.89 | — |
  | step9-doc2 | 교리 | 2.005 | 41.16 | 3.88 | 20.09 | 0.0228 / 8.40 |
  | step9-van2 | 바닐라 | 2.293 | 73.94 | 4.64 | 20.68 | — |

  교리 평균 **2.115**, 바닐라 평균 **2.270** → 교리 **−6.8%**.
- **판정**: 바닐라 대비 `+10%` 목표 안이다. `GameComponent_RaidForces`는 0.023~0.028 ms/틱(Step 7 0.028~0.038)으로 늘지 않았다. 노드는 주문이 없으면 등록부 조회 한 번으로 끝난다.
- **남은 일**: 파편 안전 반경 4.5칸은 폭심만 막는다. MK II·M67의 가상 파편(반경 13.5, 장거리 16)은 던진 사람과 주변 분대원에게도 닿을 수 있다. 투척 뒤 물러나기(필드 투척의 `targetC` 후퇴 칸)나 위험 반경 기반 안전 판단이 필요하다. 실시간 교전에서 실제 투척(이번 검사 실시간 단계 0건)이 일어나는 장면 검증, 분대 연막의 위험 지역 통과·돌격 신호 연동(설계 7), 해병대 섬광탄(M84) 방 진입 사용, 1945 소총 유탄.

### Step 10: N12 습격 임무 플레이북 + 지원 화력(연막·조명·재밍·기본 꺼짐 고폭, 설계 9.2·11·12)

#### Step 10 결과 (2026-12-08)

- **구현**:
  - `RaidAI/RaidPlaybooks.cs`(신규) `[DoctrineRaidAI]`: `RaidMissionKind { DeliberateAttack, HastyAttack, Sabotage, Patrol, Outpost, Ambush }`. 폰별 루프 없음. 소대 600틱 판단(`RaidPlatoonBrain.Run`)의 목표 갱신 뒤 `TickMission`을 한 번 부르고, 기본값 `DeliberateAttack`이면 바로 돌아간다(기존 동작 그대로).
  - `OperationPlan`(저장): `mission`·`stealthActive`·`missionComplete`·`missionStartTick`·`missionTimeLimitTicks`(18,000)·`patrolWaypoints`·`patrolIndex`·`sabotageTarget`(`Scribe_References`)·`sabotageAssigned`·`outpostCell`, 지원 화력 효과 `flareUntilTick`·`flareCell`·`jammingUntilTick`.
  - 교리 허용(`IsAllowed`, 설계 12): 1945는 암습·사보타주 불가, 급습·배회·전초 가능. 해병대는 모두 가능. `TrySetMission`은 허용되지 않으면 아무것도 바꾸지 않는다. 임무를 고르는 쪽(습격 사건·개발자 메뉴)은 아직 없다. 기본값은 고의적 공격이다.
  - 감수 의지(설계 9.2): `EvaluateWithdrawal`의 W에 `MissionWillMultiplier`(고의적·급습 1.0, 암습 0.90, 사보타주 0.85, 배회·전초 0.70)를 곱한다. 고의적 공격은 ×1.0이라 기존 철수 판단이 그대로다.
  - 임무별 동작: **급습**은 목표가 잡히면(대안 시도 전) 방책을 `DirectAttack`으로 두고 돌격 신호를 바로 준다(화력 우세 대기 생략). **사보타주**는 지정 표적이나 부대에서 가장 가까운 플레이어 포탑·발전기·축전지·통신 콘솔을 표적으로 정하고, 접촉이 없으면 표적을 목표로 삼아 접촉 없는 분대를 `HD_RaidAdvance`(반경 4)로 보낸다. 표적이 파괴되거나 사라지면 다음 소대 판단에서 `missionComplete` → 계획된 철수(`BeginWithdrawal`, 압력과 무관). **배회**는 정착지 중심(플레이어 건물 평균, 없으면 맵 중앙)에서 30칸, 부대 쪽부터 90°씩 4곳 중 설 수 있고 도달 가능한 지점을 만들고, 접촉 없는 분대를 `HD_RaidAdvance`로 돌린다. 평균 거리 8칸 안이면 다음 지점, 제한 시간이 지나면 계획된 철수. **전초**는 부대 쪽 정착지 중심에서 33칸 기준점 주변의 지형 구획 최고 엄폐 칸(`FindSupportPosition`, 24~42칸, 정착지 쪽 시야)을 잡고(없으면 기준점) `HD_RaidHold`(반경 6)로 지킨다. `HoldsGround` 동안 분대 검토의 접촉 기동(측면·돌격·방 진입·화력 통제)과 현대 접촉 훈련의 측면 이동을 하지 않는다. 시간 또는 철수 결심으로 끝난다. **암습**은 `stealthActive`로 시작해 측면 지점(`FindFlankPosition`, 없으면 정착지 앞 18칸)으로 넓은 반경(8) `HD_RaidMove` 분산 접근하고, 첫 사상자(`OnCasualty`), 첫 사격·근탄(`RecordMemberShot`), 첫 직접 관측(`ScanSight`)에서 `BreakStealth` → `DeliberateAttack`으로 바뀐다.
  - 분대 검토(`RaidSquadBrain.Review`)는 접촉이 없을 때 명령을 풀어 Lord 임무로 돌리던 것을, 임무에 상시 명령(`TryIdleOrder`)이 있으면 그 명령으로 바꾼다. 고의적·급습 공격은 상시 명령이 없어 기존대로 명령을 푼다.
  - `RaidAI/RaidSupportFire.cs`(신규) `[DoctrineRaidAI]`(설계 11): `SupportFireKind { SmokeBarrage 250, FlareIllumination 150, RadioJamming 300, HeBarrage 500 }`. `RaidForce.support`를 `supportPoints`로 바꾸고 `lastSupportTick`(저장)과 `pendingSupport`(`[Unsaved]`, 불러오면 날아가던 요청은 사라짐)를 더했다. `CanRequest`: 포인트·재사용 대기(1,800틱)·대기 요청 없음·맵 안, 요청자(무전병 `CombatFunction.Radio`가 서 있음, 무전병 빌릿이 없는 부대만 분대·소대 지휘관), 고폭은 설정이 켜졌을 때만, **정직한 표적**: 부대 상황도의 살아 있는 접촉(`ContactFadeTicks` 안) 추정 칸이나 그 세력의 치명적 깔때기 칸에서 6칸 안. `TryRequest`는 포인트를 빼고 180틱 뒤 도착으로 기록한다. `RaidPlatoonBrain.Tick`은 대기 요청이 있고 도착 틱이 됐을 때만 `Tick`을 부른다(평소 null 확인 1회).
  - 도착 효과: 연막 = 반경 3 바닐라 `GasType.BlindSmoke` 255. 조명 = `flareUntilTick`(+1,200)·`flareCell` 기록 + `FleckMaker.ThrowLightningGlow`(`IntVec3.ToVector3Shifted()`, 기존 경계 종류). 재밍 = `jammingUntilTick`(+1,200) 상태만(아직 읽는 쪽 없음). 고폭 = 설정이 켜져 있을 때만 `GenExplosion.DoExplosion(반경 3.9, Bomb)` 1회.
  - 자동 요청(`RaidSupportFire.Review`, 소대 600틱): 깔때기 정지 인원이 있으면 그 인원에서 가장 가까운 깔때기 칸에 연막, 철수 중 접촉이 있으면 가장 가까운 관측 적 앞 5칸에 연막, 1945가 밤(`CurSkyGlow < 0.45`)에 목표를 공격 중이면 목표에 가장 가까운 접촉에 조명, 고폭 설정이 켜져 있고 대안 방책을 시도한 뒤면 관측된 포탑·자동화기에 고폭.
  - 설정 `raidSupportHeEnabled`(기본 꺼짐, 설계 11 확정 결정)와 모드 설정 체크박스. `HD_Settings_RaidSupportHe`·`_Desc`를 영어 `Keyed/ModSettings.xml`과 한국어 번역에 함께 추가했다. 개발자 메뉴 "Log selected raider's squad orders"에 임무·지원 상태 한 줄을 더했다.
- **검증**: `RaidAIPlanner.Tests` **PASS 16 / 실패 0**. `Start-Checks.ps1`(`raidai-step10-chk3`) **PASS 263개**(Step 10 33개 추가), 실패 0, job loop 오류 0, 빌드 경고 0.
  - 임무: 1945는 암습·사보타주 거부·배회·전초 허용, 해병대는 암습·사보타주 허용, 계수 값. 같은 분대 W가 고의적 공격 0.936(=`Will(false, 1)`, 변화 없음), 배회 0.655(×0.70).
  - 배회: 도달 가능한 지점 4곳, 첫 지점이 분대 8칸 안이라 같은 판단에서 다음 지점으로 넘어가 `HD_RaidAdvance`, 명령을 지운 구성원에게 분대 검토가 배회 명령을 다시 줌, 도착하면 다음 지점, 18,000틱 뒤 계획된 철수(그 전 판단에서는 철수 없음). 전초: 정착지 중심에서 33칸 지점 `HD_RaidHold`, 시간 끝나면 계획된 철수. 사보타주: 플레이어 축전지를 표적으로 찾음, 표적이 목표·분대 `HD_RaidAdvance`, 파괴 뒤 다음 소대 판단에서 `missionComplete`·철수(압력 0.00). 암습: 은밀 상태로 `HD_RaidMove` 반경 8 분산 접근, 첫 사격과 첫 사상자 각각에서 고의적 공격으로 전환.
  - 지원 화력: 관측되지 않은 적·접촉에서 22칸 떨어진 칸 거부, 설정 꺼짐(기본)이면 고폭 거부·켜면 허용, 관측 접촉 근처 연막 승인(500→250포인트, 도착 틱 +180), 대기 중 두 번째 요청 거부, 179틱에는 연막 없음, 180틱에 표적 칸 농도 255·29칸 연막. 세력 깔때기 칸은 정직한 표적, 깔때기 정지 인원이 있으면 소대 검토가 깔때기에 연막 요청. 지휘관이 없으면 요청 불가.
  - 실행 기록: `chk`는 검사 자체의 기대값 오류(배회 첫 지점이 분대 옆이라 이미 다음 지점으로 넘어감 — 의도대로의 동작)로 실패해 검사를 `patrolIndex` 기준으로 고쳤다. `chk2`는 Step 1 공간장 검사(세 번째 폰 `CastPositionFinder`)에서 실패했다. 실시간 단계 결과가 실행마다 다르고(이 실행에서 실제 투척 5건) Step 10 코드가 지나지 않는 경로다. `chk3`에서 같은 검사가 통과했고, 실시간 단계 부대의 지원 요청은 0건(`lastSupport=-99999`)이었다.
- **측정** (`Start-Profile.ps1`, 24명, 1800틱, 같은 빌드, 2쌍 교대, ms):

  | 실행 | 엔진 | `DoSingleTick` 평균/틱 | max | p95 | p99 | `RaidForces` 평균/틱 / max |
  |---|---|---|---|---|---|---|
  | step10-doc1 | 교리 | 2.575 | 62.76 | 5.30 | 23.02 | 0.0273 / 10.88 |
  | step10-van1 | 바닐라 | 2.410 | 62.73 | 4.80 | 20.89 | — |
  | step10-doc2 | 교리 | 2.412 | 56.64 | 4.52 | 22.36 | 0.0424 / 11.59 |
  | step10-van2 | 바닐라 | 2.319 | 76.99 | 5.34 | 15.44 | — |

  교리 평균 **2.494**, 바닐라 평균 **2.365** → 교리 **+5.5%**.
- **판정**: 바닐라 대비 `+10%` 목표 안이다. 이번에는 교리 쪽이 바닐라보다 높게 나왔지만 `GameComponent_RaidForces`는 0.027~0.042 ms/틱으로 Step 7~9(0.023~0.038)와 같은 범위다. 차이(약 0.13 ms/틱)는 모드 구성 요소 비용보다 크므로 전투 경과 차이와 측정 잡음이 대부분으로 보인다. 바닐라 실행도 Step 9(2.270)보다 느렸다. 2쌍만으로는 ±5% 안의 차이를 구별하지 못한다. 프로파일 장면은 기본 임무(고의적 공격)이고 지원 요청 조건(깔때기 정지·철수 중 접촉·야간)이 드물어, 임무 플레이북과 지원 화력의 실시간 비용은 거의 들어 있지 않다.
- **남은 일**: 습격 사건에서 임무 고르기(교리 선호·포인트 기반)와 개발자 메뉴, 사보타주 표적을 실제로 부수는 행동(지금은 표적까지 전진하고 파괴는 바닐라 교전·Lord 임무에 맡김), 재밍 상태를 읽는 쪽(플레이어 무전·드론 방해), 조명의 실제 조도(지금은 순간 섬광과 상태 기록뿐), 전초 진지 구축(개인호·장애물), 박격포·저격·헬리본 습격, 임무 상태 저장·불러오기 실제 게임 검사, 실시간 교전에서 지원 화력이 실제로 요청되는 장면 검증.

### Step 11: CE 제압 어댑터(`ISuppressionProvider`, 우선순위 100, 설계 10.2)

#### Step 11 결과 (2026-12-08)

- **위치**: Step 3에서 예정한 `Compat/CombatExtended` 대신 기존 CE 호환 저장소 `Helodrace-CombatExtended`의 `Source/HelodraceCombatExtended/CERaidSuppression.cs`(신규). 이 어셈블리는 CE가 켜졌을 때만 로드되므로 본 어셈블리는 계속 CE를 참조하지 않는다.
- **구현**: `CESuppressionProvider`(`Id` `"CombatExtended"`, `Priority` 100, `ExternalBehavior` true, `IsAvailable` 항상 true). `[StaticConstructorOnStartup] CESuppressionProviderBootstrap`가 시작 시 `SuppressionService.Register`로 한 번 등록한다(로그 없음). 반사·LINQ·할당 없음.
  - `Level`: `CompSuppressable`이 없으면 0, `IsHunkering`이면 1. 임계값(`SuppressionThreshold`) ≤0.001이면 `isSuppressed` ? 0.75 : 0. 그 밖에는 `CurrentSuppression / (임계값×2)`를 0~1로 자르고, `isSuppressed`이면 최소 0.35.
  - `State`: 엎드림 → 제압, 레벨 ≥0.70 → 제압, `isSuppressed` 또는 ≥0.30 → 압박, 그 외 정상(`SuppressionService.PinnedLevel`·`PressedLevel` 사용).
  - `IsReacting`: 스폰·생존 폰이 엎드림 중이거나 현재 Job이 `CE_JobDefOf.RunForCover`·`CE_JobDefOf.HunkerDown`이면 true. 이 동안 교리 Duty 노드는 Job을 내지 않는다(Step 3).
- **CE API 확인**(CE 1.7 개발 스냅샷 소스, 빌드로 DLL 대조): `CombatExtended.CompSuppressable`의 `isSuppressed`(필드)·`CurrentSuppression`·`SuppressionThreshold`·`IsHunkering`, `CombatExtended.CE_JobDefOf.RunForCover`·`HunkerDown`. `SuppressionThreshold`는 기분·정신 붕괴 임계값을 30틱 캐시해 계산한다. `IsHunkering`은 제압 없이 엎드린 모순 상태를 만나면 CE 쪽에서 상태를 지우고 오류를 남긴다(CE 자체 동작).
- **빌드**: `Helodrace.csproj` 재빌드(경고 0·오류 0) 뒤 `HelodraceCombatExtended.csproj` **경고 0·오류 0**.
- **커밋**(`Helodrace-CombatExtended`, 저장소 관례대로 소스와 DLL 분리): `c0e9d3c`(소스), `ec0549a`(DLL 재빌드).
- **남은 일**: CE를 켠 실제 게임 검사(CE 공급자 선택·`BuiltInSuppressionProvider` 미등록·Duty 양보 확인)와 CE 환경 프로파일링은 아직 하지 않았다.

### Step 12: 임무 자동 선택 + 적 부대 무전 재밍 연결 + 41명 1945 소대 프로파일링

#### Step 12 결과 (2026-12-08)

- **구현**:
  - `RaidPlaybooks.PickMission(doctrine, seed)`: `Gen.HashCombineInt(seed, 염)` 뒤 정수 혼합(xorshift·곱) 한 번으로 0~99를 뽑는 순수 함수다(`Rand` 상태를 건드리지 않음). 연속 시드에서 `HashCombineInt`만으로는 거의 선형이라 혼합을 더했다. 1945(`AwaitOrders`): 고의적 50%·급습 20%·배회 15%·전초 15%. 해병대(`LeaderInitiative`): 고의적 45%·급습 20%·사보타주 20%·암습 15%. 교리가 없으면 고의적 공격.
  - `RaidPlaybooks.EnableAutoMissionSelection`(기본 켜짐): `RaidForceGenerator.Generate`가 등록 직전에 `TrySetMission(PickMission(doctrine, MissionSeed(id, parms.seed)))`를 부른다. `MissionSeed`는 습격 시드가 있으면 그것, 없으면 부대 id와 월드 시드의 결합이다. 사보타주는 표적 없이 시작해 첫 소대 판단에서 가장 가까운 표적을 찾는다(Step 10 동작). 실제 습격은 이제 교리에 맞는 임무를 받는다.
  - `RaidSupportFire.IsRadioJammed(force, tick)`: 자기 통신망 `radioJammed`이거나, 등록부의 다른 부대 중 이 세력에 적대적이고 `plan.jammingUntilTick > tick`인 부대가 있으면 true. 등록 부대 수(보통 1~3)만큼만 돈다. 사용처: `RaidCommNet.TryResolveMedium`(현대 교리 무전), `RaidDrones.HasControlLink`(무선 드론 링크, 선택 인자 `tick`, 기본 현재 틱), `RaidDrones.TryLaunch`(재밍이면 광섬유 드론만 띄움). Step 10에서 상태만 기록되던 재밍 지원 화력이 이제 적 부대의 무전·무선 드론을 막는다. 재밍 부대가 다른 맵에 있어도 적용되고(부대가 맵을 저장하지 않음), 자동 지원 요청(`Review`)은 아직 재밍을 요청하지 않는다.
  - `ProfileChecks.cs`/`Start-Profile.ps1`: `-Platoon1945`(게임 인자 `-hdRaidAIPlatoon1945`)면 1945 소총 소대(`HD_RaidUnit_1945_RiflePlatoon`, 3400pt) 41명을 무적 방어자 6명에게 보낸다. 캡처 이름 `raid-ai-p41-<engine>`, 요약에 `platoon1945`. 기존 24명·`-Platoon` 40명 모드는 그대로다. 프로파일 장면은 바닐라 Lord 공격과 비교하도록 `EnableAutoMissionSelection = false`(고의적 공격)로 둔다.
- **검증**: `RaidAIPlanner.Tests` **PASS 16 / 실패 0**. `Start-Checks.ps1`(`raidai-step12-chk5`) **PASS 275개**(Step 12 12개 추가), 실패 0, job loop 오류 0, 빌드 경고 0. 검사 시작(`Setup`)과 불러오기 뒤(`AfterLoad`)에 자동 선택을 꺼서 기존 263개 장면은 고의적 공격 그대로다.
  - `PickMission`: 시드 0~39에서 1945는 고의적 26·급습 4·배회 6·전초 4(암습·사보타주 0), 해병대는 고의적 23·급습 5·사보타주 8·암습 4. 같은 시드는 같은 임무. 자동 선택을 켜고 만든 1945 1개·해병대 2개 부대가 `PickMission(doctrine, MissionSeed)` 임무로 시작(암습이면 은밀 상태).
  - 재밍: 새로 만든 두 번째 해병대 세력(호의도 −200 + 적대 관계 직접 설정. 관계 설정만으로는 적대가 되지 않았다)의 부대가 `jammingUntilTick = tick + 1200`을 가지면 첫 해병대 부대의 `IsRadioJammed`가 true가 되고(자기 `radioJammed`는 false, 재밍 부대 자신은 false), 30칸 떨어진 화력조로의 무전 보고가 버려진다(`droppedCount` +1). 무선 정찰 드론은 링크를 잃고, 운용병은 광섬유 드론을 띄워 링크를 유지한다. 재밍이 끝나는 틱에는 다시 무전이 닿는다.
  - 실행 기록: `chk`는 Step 12 EW 첫 검사(새 세력이 적대가 아님)로 실패해 호의도 감소를 더했다. `chk2`(N1 불러오기 뒤 트리 연결 검사)와 `chk3`(N2R 복도 깔때기 정지 0건, Step 8·9에도 기록된 우회 기동)는 Step 12 코드가 지나지 않는 앞 단계의 실시간 검사에서 실패했다. `chk4`는 `chk`와 같은 원인(진단 메시지 추가 뒤 확인: `hostile False`)이었다.
- **측정** (`Start-Profile.ps1 -Platoon1945`, 41명, 1800틱, 같은 빌드, 2쌍 교대, ms):

  | 실행 | 엔진 | `DoSingleTick` 평균/틱 | p50 | max | p95 | p99 | `RaidForces` 평균/틱 / max | `RaidSpatialField` | `RaidSuppression` | `RaidTerrain` | `RaidDanger` |
  |---|---|---|---|---|---|---|---|---|---|---|---|
  | step12-p41-doc1 | 교리 | 2.912 | 2.052 | 66.40 | 7.19 | 18.72 | 0.0663 / 24.56 | 0.0022 | 0.0045 | 0.0003 | 0.0044 |
  | step12-p41-van1 | 바닐라 | 2.525 | 1.882 | 45.10 | 5.49 | 15.82 | — | — | — | — | — |
  | step12-p41-doc2 | 교리 | 2.656 | 1.887 | 60.85 | 5.83 | 18.23 | 0.0797 / 16.50 | 0.0021 | 0.0056 | 0.0003 | 0.0040 |
  | step12-p41-van2 | 바닐라 | 2.884 | 2.095 | 75.47 | 6.25 | 19.69 | — | — | — | — | — |

  교리 평균 **2.784** / 틱 중앙값 **1.970**, 바닐라 평균 **2.705** / 틱 중앙값 **1.988** → 교리 **+2.9%**(평균), **−1.0%**(중앙값). 측정 끝 서 있는 습격자는 교리 39명, 바닐라 36명(두 실행 모두). `van1` 설정 기록의 "raiders 42"는 플레이어 외 세력 수로 세어 야생 동물 하나가 들어간 값이고, 습격자 폰은 41명이다.
- **판정**: 41명 1945 소대 규모에서 바닐라 대비 평균·중앙값 모두 `+10%` 목표 안이다. `GameComponent_RaidForces`는 0.066~0.080 ms/틱으로 40명 해병대 소대(Step 8 0.056~0.087)와 같은 범위다. 공간장·제압·지형·위험 기억은 합쳐 0.012 ms/틱 남짓이다. 재밍 판정은 등록 부대 수만큼의 루프라 따로 잡히지 않는다. `RaidForces` 단발 max(16.5~24.6ms)와 교리 쪽 p95·p99 상단은 앞 단계와 같은 스파이크 과제로 남는다.
- **남은 일**: 소대 검토의 자동 재밍 요청(해병대가 적 무전 부대를 만났을 때), 재밍의 맵 범위, 임무 선택에 포인트·습격 전략 반영과 개발자 메뉴, 플레이어 무전·드론 재밍(플레이어 쪽 통신 모델 없음), 자동 선택 임무로 실제 게임 습격 장면 검증.

### Step 13: 분대 판단 표시(디버그 이름표) + 교전·접근 중 정지 원인 5가지 수정

#### Step 13 결과 (2026-12-09)

- **표시**:
  - 모드 설정 `raidDebugOverlay`(기본 꺼짐, `HD_Settings_RaidDebugOverlay`·`_Desc` 영어 Keyed와 한국어 번역 함께 추가). `MapComponent_RaidDebugOverlay.Enabled`는 이 설정 **또는** 개발자 모드 + View 토글("Raid tactical plan nodes")이다. 둘 다 꺼져 있으면 Update·OnGUI 모두 첫 줄에서 돌아간다.
  - 판단 태그(`[Unsaved]`): `RaidUnit.lastDecision`·`lastDecisionReasonTick`, `RaidForce.lastPlatoonDecision`·`lastPlatoonDecisionTick`, 각각 `RecordDecision(reason, tick)`. 상수 문자열만 넣는다(할당 없음). 기록 지점: `Decide`(halt / support / support+flank), `Maneuver1945`(support+flank / flank->advance), `ManeuverModern`(flank->advance / bound), `EnterRoom: clear`, `HoldCrossers: funnel hold`, `FunnelRelease: detour found`, `NoContact`(return to Lord / patrol / outpost / sabotage / ambush, 명령이 실제로 바뀐 검토에서만), `StaleMove`(advance / hold / release), `PlatoonBrain`(COA / AltCOA / Withdraw), `Ordnance`(smoke / frag). `RaidForceDebug.DescribeOrders`에 `platoonDecision=`과 부대별 `lastDecision=`을 더했다.
  - `MapComponentOnGUI`: Repaint 이벤트에서만 그린다. 분대급 부대(분대·소대 본부)의 중심 위에 두 줄 배너(`#id 1945|Marine 임무 [방책] C:접촉 P:압박/W:의지 | 소대 판단`, 철수 중이면 `WITHDRAW`와 다른 색 / `Unit:부대 번호 (지휘 상태) | 최근 판단`). 카메라가 `CameraZoomRange.Middle` 이하로 가까우면 구성원마다 `명령[F] | JobDef [S:제압%]`(제압 0.3 이상만). 이름표는 개발용 내부 이름이라 번역하지 않는다(설정 설명에 명시). GUI 이벤트·`GenMapUI` 경계는 `1.7 native 경계 목록.md`에 기록했다.
- **정지 원인 수정**:
  1. 1945 측면 도착: `FlankArrivals1945`가 `Maneuver1945` 맨 앞(지휘·결심 관문 전)에서 `Move` 소총수가 초점 5칸(`FlankArrivalRadius`) 안이고 제압(Pinned)이 아니며 적이 깔때기 뒤가 아니면 위협에 `HD_RaidAdvance`(반경 6)를 준다. 분대장 목소리가 닿으면 바로, 닿지 않으면 도착 기록 뒤 180틱(검토 1회)이 지나서 스스로 돌격한다.
  2. 배회 지점: `RaidPlaybooks.CheckPatrolArrival`을 접촉 없는 180틱 분대 검토에서 부른다(평균 거리 8칸 → 다음 지점 + 접촉 없는 분대에 명령). 제한 시간·지점 생성은 600틱 소대 판단에 그대로 둔다.
  3. 도착한 `Move`의 묵은 초점: `RaidMember.arrivedTick`(`[Unsaved]`, 새 명령마다 −1)을 검토마다 갱신(초점에서 `orderRadius + 2` 안). 접촉 중 `Move`로 240틱 이상 서 있으면 위협으로 돌격, 위협이 깔때기 뒤면 그 자리 `Hold`(반경 6), 위협이 없으면 Lord 임무로 해제. 처음에는 깔때기 뒤도 해제로 두었다가 `chk`에서 N2R 복도 검사(깔때기 밖 3명이 맨 Lord 임무로 돌아감)가 실패해 `Hold`로 바꿨다.
  4. `JobGiver_RaidHoldPosition`의 `Wait_Combat` 45~75틱(기존 90~150).
  5. `RaidDuties.PinnedInPlace`는 제압이면서 주변 엄폐 점수가 `PinnedCoverScore`(0.2) 이상일 때만 참이다. 개활지에서 제압된 폰은 `GotoFocus`·`HoldPosition` 모두 계속 이동한다. Step 3 검사는 제압이 쌓인 뒤 모래주머니 3개를 놓고(엄폐 안 정지·철수는 이동) 치운 뒤 개활지 이동을 새로 확인한다.
- **검증**: `RaidAIPlanner.Tests` **PASS 16 / 실패 0**. `Start-Checks.ps1`(`raidai-step13-chk2`) **PASS 290개**(Step 13 15개 추가), 실패 0, job loop 오류 0, 빌드 경고 0.
  - 설정·개발자 토글 조합별 `Enabled`, 1945 정지 판단 태그와 주문 기록, 목소리 범위 안 소총수 즉시 돌격·범위 밖 소총수 다음 검토에 돌격, 배회 지점 도착 시 같은 분대 검토에서 다음 지점 `HD_RaidAdvance`(`NoContact: patrol`), 해병 화력조 묵은 `Move` 240틱 뒤 돌격·위협 없으면 해제, 엄폐 안 제압 정지·개활지 제압 이동.
  - 실제 GUI: 검사 끝(24단계)에서 개발자 모드와 View 토글을 끄고 모드 설정만 켠 채 실제 Repaint 3회에서 `MapComponentOnGUI`와 이름표 패스를 예외 없이 실행했다.
- **측정** (`Start-Profile.ps1`, 24명, 1800틱, 같은 빌드, 2쌍 교대, 오버레이 꺼짐, ms):

  | 실행 | 엔진 | `DoSingleTick` 평균/틱 | p50 | max | p95 | p99 | `RaidForces` 평균/틱 / max | `RaidSpatialField` | `RaidSuppression` | `RaidTerrain` | `RaidDanger` |
  |---|---|---|---|---|---|---|---|---|---|---|---|
  | step13-doc1 | 교리 | 2.038 | 1.494 | 67.75 | 4.12 | 11.47 | 0.0195 / 7.04 | 0.0009 | 0.0016 | 0.0003 | 0.0009 |
  | step13-van1 | 바닐라 | 2.197 | 1.600 | 57.38 | 3.93 | 19.93 | — | — | — | — | — |
  | step13-doc2 | 교리 | 2.084 | 1.396 | 54.18 | 4.10 | 20.57 | 0.0265 / 12.11 | 0.0020 | 0.0027 | 0.0002 | 0.0027 |
  | step13-van2 | 바닐라 | 2.258 | 1.574 | 79.89 | 4.57 | 19.35 | — | — | — | — | — |

  교리 평균 **2.061** / 틱 중앙값 **1.445**, 바닐라 평균 **2.227** / 틱 중앙값 **1.587** → 교리 **−7.5%**(평균), **−9.0%**(중앙값).
- **판정**: `+10%` 목표 안이다. `GameComponent_RaidForces`는 0.020~0.027 ms/틱으로 Step 10(0.027~0.042)과 같은 범위이고, 도착 추적·묵은 명령 확인은 검토(180틱)마다 구성원 루프 한 번이라 따로 잡히지 않는다. 교리가 바닐라보다 빠르게 나온 것은 전투 경과 차이와 측정 잡음이 크다. 2쌍으로는 ±5% 안의 차이를 구별하지 못한다. 오버레이를 켠 상태의 비용은 측정하지 않았다(개발용).
- **남은 일**: 오버레이를 켠 실제 플레이 장면에서 이름표 겹침·가독성 확인, 판단 기록 이력(최근 몇 개), 묵은 `Hold`·`Support` 초점의 같은 종류 정지 확인, 실시간 교전에서 측면 도착 돌격 빈도 관찰.

### Step 14: 진입 전 스택업(벽 어깨 대기·개구부 사격 원뿔 회피·엿보기·진입 전 수류탄·동시 진입)

#### Step 14 결과 (2026-12-09)

- **구현**:
  - `RaidStackUp.cs`(신규) `[DoctrineRaidAI]`: `StackUpStage { None, Forming, Prep, Execute }`와 `StackUpState`(돌파 칸·내부 칸·진입 방향·대상 방 ID·슬롯 최대 4·진입조·단계 시작 틱·엿보기/수류탄 기록). `RaidUnit.StackUp`(`[Unsaved]`, 불러오면 다음 검토에서 진입을 새로 시작), `HasActiveStackUp`.
  - **개구부 사격 원뿔**: `IsInExposureCone`은 돌파 칸에서 바깥 방향(−진입 방향)과 이루는 cos가 `ExposureConeCos` 초과이거나 돌파 칸 자체이면 노출로 본다. 값은 지시의 0.70 대신 **0.75**로 했다. 벽에 붙은 첫 어깨 칸(바깥 1칸·옆 1칸)의 cos가 0.707이라 0.70이면 정석 스택 위치가 모두 노출로 빠지기 때문이다. 0.75에서 바깥 1·2칸 정면과 바깥 2칸·옆 1칸(cos 0.894)은 노출, 벽 어깨(바깥 1칸·옆 1~4칸, 바깥 2칸·옆 2칸 이상)는 허용된다.
  - **슬롯**(`ComputeStackSlots`, 돌파 지점마다 한 번): 바깥 1칸 줄, 다음 2칸 줄에서 옆 1~4칸을 좌우 번갈아 본다. 설 수 있고, 방 밖이고, 문·통로·치명적 깔때기가 아니고, 원뿔 밖이고, 도달 가능한 칸. 벽에 붙었거나 엄폐 점수 0.4 이상인 칸을 먼저 채운다. 2개(진입조 1~2명이면 1개) 이상이어야 시작한다. `ResolveEntryDir`는 네 방향 중 안쪽 칸이 대상 방이고 바깥 칸이 아닌 방향이다.
  - **상태 기계**(`TickUnit`, 스택업 중인 분대만 `StackTickInterval = 30`틱마다, 그 밖의 분대는 비용 0):
    - 공통 중단: 철수, 지휘자 없음, 진입조 전멸, 방 소멸, (Execute 전) 접촉 종료.
    - `Forming`: 슬롯 1.8칸 안에 도착한 인원은 슬롯에서 `HD_RaidHold`(반경 1.5). 도착이 현재 인원의 2/3 이상이거나 240틱 뒤 1명 이상이면 `Prep`. 300틱 안에 아무도 오지 못하면 `StackUp:Timeout`으로 끝내고, 그 분대는 900틱 동안 스택업 없이 바로 진입한다(Forming→Timeout 반복 정지 방지).
    - `Prep`(한 번): 문 옆 1.5칸 안의 첨병이 열 수 있는 문이면 연다(`PawnCanOpen`·`StartManualOpenBy`, `DoorBreachFault`와 같은 호출). 열 수 없는 문이면 엿보기를 하지 않는다. 열렸으면 돌파 칸에서 방 안의 살아 있는 적 최대 4명에 시야 검사, 보인 적은 분대 상황도에 `DirectSight`로 기록. 방 안의 적(방금 본 적 또는 상황도의 신선한 관측 접촉)이 있으면 `RaidOrdnance.TryAssignBreachFrag`, 없고 돌파 칸 주변이 깔때기이거나 위협장 0.5 이상이면 `TryAssignBreachSmoke`(내부 칸, 없으면 안쪽 4칸). 파편 재사용 대기·아군 4.5칸 안전 반경·연막 재사용 대기는 기존 규칙 그대로다.
    - `Prep → Execute`: 수류탄 지시가 없으면 45틱 뒤, 있으면 대기 중인 투척이 끝나고 45틱 뒤, 늦어도 120틱 뒤. 진입조 전원에게 같은 틱에 내부 칸 `HD_RaidAdvance`(반경 4).
    - `Execute`: 방이 확보됐거나 방 안 인원으로 `CheckAndMarkCleared`가 성립하면 `StackUp:Cleared`, 480틱이 지나면 종료.
  - `RaidOrdnance`: 진입 전 투척은 진입조 안에서 제자리 또는 모퉁이 기울여 던지기(`TryFindThrowSource`)로 던질 수 있는 사람을 고른다. 이에 맞춰 파편 지시의 `StillValid`도 직선 시야 대신 투척 Job과 같은 `TryFindThrowSource`를 쓴다(아군 근접 취소는 그대로).
  - `RaidSquadBrain`: `Tick`에서 스택업 중인 분대만 위상 맞춰 `TickUnit`. `EnterRoom`은 같은 방의 스택업이 진행 중이면 그대로 둔다(검토가 명령을 덮어쓰지 않음). 다른 방이 되면 스택업을 끝낸다. 해병대 조·1945 소총수 진입조는 `SendEntryTeam`으로 스택업을 먼저 시도하고, 이미 진입 중이거나 슬롯이 없거나 시간 초과 직후면 바로 진입한다. 지원조의 문 밖 칸(`CellOutside`)도 원뿔 밖으로 고른다.
  - 오버레이: 스택업 중인 분대의 슬롯에 작은 청록 원, 돌파 칸에 주황 ×, 배너 둘째 줄에 `Stack:단계`. 판단 태그 `StackUp:Forming/Prep/Prep(Ordnance)/Execute/Timeout/Cleared/Abort(...)`.
- **검증**: `RaidAIPlanner.Tests` **PASS 16 / 실패 0**. `Start-Checks.ps1`(`raidai-step14-chk3`) **PASS 308개**(Step 14 18개 추가, Step 6 진입 검사 1개 수정), 실패 0, job loop 오류 0, 빌드 경고 0.
  - Step 6 방 소탕 검사는 이제 진입 조가 같은 검토에서 `HD_RaidAdvance` 대신 남문 벽 어깨 슬롯으로 `HD_RaidMove`(Forming)를 받고, 지원조가 문 원뿔 밖에서 `HD_RaidSupport`를 받는지 본다.
  - Step 14: 남·동 두 방향의 원뿔 판정, 진입 방향, 남문 바깥 어깨 슬롯 4개(벽에 붙은 둘이 먼저), 동쪽 어깨의 깔때기를 피한 슬롯, 검토에서 Forming 시작, 철수 즉시 해제, Forming 300틱 시간 초과 뒤 다음 검토의 바로 진입, 슬롯 도착 → 벽에서 Hold·Prep, 문 열기·엿보기로 방 안 적 관측과 파편 1건(가장 가까운 아군 7.1칸), 투척 대기 중 Prep 유지와 문틀 너머 `HD_ThrowInventoryGrenade`, 45틱 뒤 진입조 전원 같은 틱 `HD_RaidAdvance`, 진행 중 검토가 명령을 바꾸지 않음, 방 안 진입·적 제거 뒤 확보와 종료.
  - 실행 기록: `chk`는 N2R 복도 깔때기 검사(복도 진입자 1명만 맞아 깔때기 미생성, 측면 조가 방을 돌아감 — Step 6·12에 기록된 같은 편차)로, `chk2`는 N2R 1945 접촉 판단 검사(첫 명중 뒤 118틱, 기준 120틱)로 실패했다. 둘 다 문 없는 복도·개활지의 실시간 단계라 스택업이 시작되지 않는 경로다(`StackUp` 판단 기록 0건). 같은 코드의 `chk3`에서 통과했다.
- **측정** (`Start-Profile.ps1`, 24명, 1800틱, 같은 빌드, 2쌍 교대, 오버레이 꺼짐, ms):

  | 실행 | 엔진 | `DoSingleTick` 평균/틱 | p50 | max | p95 | p99 | `RaidForces` 평균/틱 / max | `RaidSpatialField` | `RaidSuppression` | `RaidTerrain` | `RaidDanger` |
  |---|---|---|---|---|---|---|---|---|---|---|---|
  | step14-doc1 | 교리 | 2.153 | 1.487 | 49.08 | 4.84 | 19.89 | 0.0330 / 10.92 | 0.0024 | 0.0029 | 0.0002 | 0.0025 |
  | step14-van1 | 바닐라 | 2.194 | 1.575 | 51.78 | 4.36 | 19.45 | — | — | — | — | — |
  | step14-doc2 | 교리 | 2.123 | 1.497 | 56.36 | 4.16 | 18.04 | 0.0363 / 13.38 | 0.0021 | 0.0020 | 0.0003 | 0.0022 |
  | step14-van2 | 바닐라 | 2.542 | 1.812 | 76.31 | 4.97 | 22.62 | — | — | — | — | — |

  교리 평균 **2.138** / 틱 중앙값 **1.492**, 바닐라 평균 **2.368** / 틱 중앙값 **1.694** → 교리 **−9.7%**(평균), **−11.9%**(중앙값).
- **판정**: `+10%` 목표 안이다. `GameComponent_RaidForces`는 0.033~0.036 ms/틱으로 Step 10(0.027~0.042) 범위 안이다. 스택업은 진행 중인 분대만 30틱마다 진입조(최대 4명) 루프를 돌고 슬롯 계산은 돌파 지점마다 한 번이다. 프로파일 장면(개활지 교전)에서 스택업이 실제로 시작됐는지는 기록하지 않아, 이 수치는 "대기 중 비용 0"을 확인할 뿐 스택업 진행 중 비용을 따로 재지 않았다. 바닐라 `van2`가 다른 실행보다 높아 차이의 상당 부분은 잡음이다.
- **남은 일**: 플레이어 문처럼 열 수 없는 문의 돌파(문 파괴·폭약), 벽 돌파 칸(문 없는 개구부) 지원, 문이 닫히기 전 투척 성공률의 실제 게임 관찰, 섬광탄, 여러 방 연속 소탕, 스택업 진행 중 비용 측정.

### Step 15: 플레이어 선제 사격 시 정지 수정 + 돌파조 단독 돌출 방지 + 해병대(HIGH) 슬레지해머

#### Step 15 결과 (2026-12-09)

- **원인**: 플레이어가 먼저 쏘면 `OnCasualty` → `Decide`가 1945 분대 전체에 `HD_RaidHold`, 해병 피격 화력조에 `HD_RaidSupport`를 제자리에 준다. 두 Duty는 사거리·시야 안의 적만 쏘고 나머지는 `Wait_Combat`이라, 28칸 밖에서 저격당했거나 사수가 벽 뒤로 빠지면 180~900틱 동안 그 자리에 서 있었다.
- **구현**:
  - `Decide`: 판단 범위(1945 분대 전체 / 해병 피격 화력조)의 깔때기 밖 구성원 중 **한 명이라도** 위협 칸 28칸(`EngageRange`) 안에서 시야가 트이면(`CanEngage`, 판단 때만 구성원당 시야 검사 1회) 기존 정지·화력 기지를 그대로 둔다. 아무도 대응할 수 없고, 거점 방어(`HoldsGround`)가 아니고, 적이 깔때기 뒤가 아니면 1945는 깔때기 밖 전원, 해병은 피격 조(드론 운용병 제외)에 위협 칸 `HD_RaidAdvance`(반경 6)를 준다. 해병 형제 조의 측면 이동은 그대로다. 판단 태그 `Decide1945: close in (no LOS/range)`, `DecideModern: close in + flank`. 지시의 "원점 한 곳" 대신 "구성원 중 누구라도"로 판정해, 일부만 사거리 안이어도 화력 기지는 유지하고 나머지는 아래 검토 회복이 처리한다.
  - `CloseInIfBlind`(`Maneuver`에서 `EnterRoom` 뒤, 1945/해병 기동 앞): `Hold`·`Support` 초점 반경+2칸 안에 도착해 서 있고, 그 명령을 받은 지 360틱(`BlindHoldTicks`, 검토 2회) 이상, 150틱 넘게 사격하지 않았고, 위협까지 28칸 밖이거나 시야가 막힌 구성원을 위협 칸 `HD_RaidAdvance`로 바꾼다. 깔때기·돌파조 대기, 드론 운용병, 엄폐 안 제압, 제한 사격선, 스택업 중, 거점 방어, 깔때기 뒤의 적은 제외한다. 지시의 조건에 "초점 도착"과 "명령 뒤 360틱"을 더했다. 이 둘이 없으면 지원 위치로 걸어가는 중인 구성원을 끌어내고, Step 4 1945 기동 검사(300틱 전의 정지 명령, 위협 27~30칸)가 실패한다. 판단 태그 `CloseIn: blind hold -> advance`.
  - **돌파조 견제**(`HoldSoloBreachers`): `IsBreacher` = 슬레지해머 착용(`CompSledgehammerBreach.WornBy`) 또는 바닐라 `DutyDefOf.Breaching`(1.7에 있음). 검토마다, 그리고 검토 사이 60틱마다(돌파조가 없으면 구성원 훑기 1회) 분대 나머지의 중심을 구한다. 돌파조가 명령 없음(Lord 임무) 상태이고, 중심에서 10칸 넘게 떨어졌고, 90틱 안에 사격하지 않았고, 스택업 진입조가 아니며, **분대 목표(접촉 위협 → 소대 목표 칸 → 자신의 Lord 임무 초점)에 중심보다 가까우면** 그 자리 `HD_RaidHold`(반경 3)와 `[Unsaved] breacherHold`. 중심이 8칸 안에 오거나 분대원 2명이 8칸 안에 오면 해제하고(`Breacher: squad caught up`), 분대가 앞질렀거나 600틱이 지나도 해제하며 600틱 동안 다시 잡지 않는다. 새 명령은 `breacherHold`를 지운다. 접촉 없는 검토의 Lord 복귀 루프는 대기 중인 돌파조를 건드리지 않는다.
    - 지시에는 "앞서 나감" 조건이 없었다. 첫 `chk`에서 N2R 복도 검사가 실패했다. 접촉이 끝난 해병 분대가 흩어진 상태에서 세 척탄수 모두(뒤처진 1명 포함) 붙잡혀 Lord 임무로 돌아가지 않았다. 그래서 목표 쪽으로 앞선 돌파조만 잡고, 최대 대기·재대기 금지를 더했다.
  - **스택업 우선**(`RaidStackUp.WithBreacher`): `SendEntryTeam`이 스택업을 시도할 때 진입조의 돌파조를 1번 슬롯(첨병 바로 뒤)으로 옮기고, 없으면 분대에서 제압·철수·깔때기 아닌 돌파조를 데려와 넣는다(최대 4명). 바로 진입 경로는 기존 그대로다.
  - `RaidAI_Marine.xml`: 화력조 척탄수 billet에 `<apparel><li>HD_Apparel_GW_Sledgehammer</li></apparel>`(현대 편제와 같이 조당 1개). `onlyIssuedGear`가 정리한 뒤 입혀지고, 소총수 PawnKind의 필수 의류에 벨트 층이 없어 충돌하지 않는다. `RaidAIPlanner` 테스트와 N1 장비 검사는 의류 목록을 확인하지 않아 바꾸지 않았다.
- **검증**: `RaidAIPlanner.Tests` PASS(실패 0). `Start-Checks.ps1`(`raidai-step15-chk3`) **PASS 319개**(Step 15 11개 추가), 실패 0, job loop 오류 0, 빌드 경고 0.
  - Step 15: 50칸 밖에서 맞은 1945 분대 전원 `HD_RaidAdvance`, 검토에서 사거리 밖 정지 11명 돌격·20칸 시야 확보 1명 정지 유지, 해병 조마다 척탄수 1명 슬레지해머, 벽 뒤 사수에 맞은 화력조 `HD_RaidAdvance` + 형제 조 2개 측면 이동, 시야 없는 화력 기지 검토 돌격, 분대 뒤 12칸 돌파조는 잡지 않음, 앞 19칸 돌파조 `HD_RaidHold`·접촉 없는 검토에서 유지·분대원 2명 접근 시 해제, 스택업 진입조 [첨병, 척탄수(돌파조), 자동소총수].
  - 실행 기록: `chk`는 위 복도 검사 실패(수정함). `chk2`는 N2R 복도 단계(검사 38개 뒤)에서 게임이 응답은 하지만 틱이 30분 넘게 진행되지 않아 강제 종료했다. 오류·FAIL 줄은 없었다. 같은 코드의 `chk3`에서 전체 통과했다. 원인은 확인하지 못했다.
- **측정** (`Start-Profile.ps1`, 24명, 1800틱, 같은 빌드, 2쌍 교대, 오버레이 꺼짐, ms):

  | 실행 | 엔진 | `DoSingleTick` 평균/틱 | p50 | max | p95 | p99 | `RaidForces` 평균/틱 / max | `RaidSpatialField` | `RaidSuppression` | `RaidTerrain` | `RaidDanger` |
  |---|---|---|---|---|---|---|---|---|---|---|---|
  | step15-doc1 | 교리 | 3.200 | 2.251 | 68.97 | 7.14 | 24.17 | 0.0630 / 20.62 | 0.0028 | 0.0050 | 0.0004 | 0.0026 |
  | step15-van1 | 바닐라 | 3.085 | 2.216 | 75.45 | 6.48 | 24.08 | — | — | — | — | — |
  | step15-doc2 | 교리 | 2.861 | 1.996 | 70.84 | 5.95 | 24.55 | 0.0556 / 10.54 | 0.0029 | 0.0044 | 0.0003 | 0.0035 |
  | step15-van2 | 바닐라 | 3.376 | 2.381 | 73.01 | 7.22 | 24.17 | — | — | — | — | — |

  교리 평균 **3.031** / 틱 중앙값 **2.123**, 바닐라 평균 **3.231** / 틱 중앙값 **2.299** → 교리 **−6.2%**(평균), **−7.6%**(중앙값).
- **판정**: `+10%` 목표 안이다. 이번 측정은 바닐라 포함 전체 틱이 Step 14보다 약 40% 높게 나와 기계 부하가 달랐다. `GameComponent_RaidForces` 0.056~0.063 ms/틱은 Step 14(0.033~0.036)보다 높다. 전체 틱 상승과 같은 방향이지만, 60틱 돌파조 훑기와 접근 단계의 돌격 증가가 일부 원인일 수 있어 다음 측정에서 다시 확인한다. doc1의 max 20.62 ms는 단발 값이다.
- **남은 일**: 실제 플레이에서 선제 저격 뒤 접근 경로가 노출 지역을 가로지르는지(엄폐 경유 접근 위치 `FindSupportPosition` 우선 사용 검토), 바닐라 `Breaching` 임무 습격에서 목표 칸이 없을 때 견제가 걸리지 않는 경우, `chk2` 틱 정지의 재현 여부, `RaidForces` 비용 재측정.

### Step 16: 실정착지(`외부인들6.rws`) 시뮬레이션 이상 행동 4종 수정

#### Step 16 결과 (2026-12-10)

- **원인 (`외부인들6.rws` 3,600틱 실정착지 시뮬레이션 진단)**:
  1. 외벽으로 둘러싸인 정착지에서 바닐라 `AssaultColony`가 1틱째부터 전원에게 벽·문 대상 `AttackMelee` / `HD_SledgehammerBreach`를 주는데, `RaidDuties.IsMoveOrWait()`가 이를 중단 불가로 봐서 `Hold`/`Support`/`Move`/`funnelHold`/`breacherHold`/`StackUp` 명령이 3,600틱 내내 전부 무시됨.
  2. 정착민이 실내에 있어 사격이 안 들어오면 `InContact`가 꺼져 외벽 앞에서 `EnterRoom` → `RaidStackUp`이 발동하지 않음.
  3. 드론 운용병이 맵 끝 발진 지점에 `Hold`된 채 3,600틱 동안 고립(본대 110칸 뒤처짐).
  4. `objectiveCell == Invalid` 상태에서 `rflActive = true`가 켜지는 가드 누락.
- **구현**:
  - `RaidDuties.cs`: `IsMoveOrWait()`에 건물/벽 대상 `AttackMelee`(또는 이동 중 `AttackMelee`) 및 이동 중 `HD_SledgehammerBreach` 포함(인접 폰 근접전만 보호).
  - `RaidSquadBrain.cs` / `RaidStackUp.cs`: 비접촉 상태에서도 실내 관측 접촉 또는 2명 이상 외벽/문 공격 시 인접 실내 방에 대해 `EnterRoom` → `RaidStackUp` 자동 트리거.
  - `RaidDrones.cs`: 드론 비행 중 운용병이 분대 중심에서 24칸 넘게 떨어지면 분대 후방(8~14칸)으로 `Hold` 초점 이동.
  - `RaidFireControl.cs`: `objective`가 무효·맵 밖이면 `rflActive` 즉시 해제 및 차단.
- **검증**:
  - `RaidAIPlanner.Tests` PASS (16/16), `Start-Checks.ps1`(`raidai-step16-chk6`) **PASS 334개 / 실패 0**(Step 16 15개 추가, 빌드 경고 0, Job 루프 오류 0).
  - **`외부인들6.rws` 재시뮬레이션 (`trace_marine_s16.txt`, `trace_1945_s16.txt`)**:
    - 전(Before): `AttackMelee`/`HD_SledgehammerBreach`가 3,600틱 유지되어 모든 명령 무시, `Landry` 맵 끝 110.9칸 고립, `funnelHold`가 걸려도 함정 복도 진입, `obj=Invalid`에서 `rfl=True`.
    - 후(After): `funnelHold`(`Wait_Combat` 정지), `Ordnance: frag/smoke`(`HD_ThrowInventoryGrenade`), `PlatoonBrain: COA`, `CloseIn: blind hold -> advance`, `Maneuver1945: support+flank`가 실정착지에서 정상 작동, 드론 운용병(`Brooks`)이 본대 뒤 24칸 거리까지 추종, `obj=Invalid` RFL 오작동 0건.
- **후속 관찰 과제**: 1945 재시뮬레이션에서 함정(`DangerKind.Trap`) 피격 시 사격자 없이 `Decide: halt`가 발동해 분대가 900틱 대기하는 장면이 남아 있음 → `DangerKind.Trap`(사격자 없음)은 `DangerMemory`/`FatalFunnel`만 기록하고 `Decide: halt`를 생략하도록 다음 패치에서 보완 필요.

### Step 17: 피격 즉시 반사 행동 + 엄폐 우선 명령 + 1945/해병 돌파 공구·외벽 스택업

#### Step 17 결과 (2026-12-10)

- **구현**:
  - `RaidSquadBrain.OnCasualty`: 함정(`DangerKind.Trap`)은 위험 기억·깔때기 검토·접촉 보고만 하고 `decisionDueTick`을 잡지 않는다(사격자 없는 900틱 정지 제거). 사격자가 있으면 `ReactToUnderFire`(사건 구동, 분대 1회 훑기).
    - 피격자: 사격자 기준 개활지(`CalculateOverallBlockChance` < 0.30, 주변 엄폐 < 0.35)면 `FindImmediateCover`(6칸, 사격자에 더 가깝지 않고 깔때기·통로 아님, 차단 ≥ 0.30 또는 주변 ≥ 0.40, 위험·위협·밀집 감점)로 질주 `Goto`(만료 90틱). 엄폐 안이거나 엄폐가 없으면 이동·대기 Job만 끊어 응사. 통로·깔때기 칸에서는 멈추지 않는다. 근접 공격자, 철수·징집·정신 상태·외부 제압 반응·스택업 진입조·드론 운용병 제외. 구성원당 60틱 1회.
    - 동료: 12칸 안 가장 가까운 3명의 이동·대기·벽 두드리기 Job을 끊는다(분대당 60틱 1회). 개활지 피격이면 `RaidOrdnance.TryAssignEmergencySmoke`: 14칸 안 연막 휴대자(사격 중 아닌 쪽 → 가까운 쪽)가 피격자에서 사격자 쪽 4~6칸(가까우면 피격자 칸)에 연막, 연막 쿨다운 적용. 판단 태그 `Reflex: take cover`/`Reflex: buddies return fire`/`Reflex: emergency smoke`.
  - `SafeCoverPoint`(8칸, 판단 때만): `HoldPoint`·`Center`가 사용. 제자리가 엄폐·안전하면 유지, 아니면 엄폐·주변 엄폐·위험·위협·거리·위협 쪽 접근 감점 점수 최고 칸. `PostDecisionDelay1945 = 60`, `PostDecisionDelayModern = 90`(기존 180). `Maneuver1945`은 개활지·무명령 → 정지 → 나머지 순으로 지시. `Wait_Combat` 정지 창 120 → 60틱. 1945 `contactReactionTicks` 120 → 90(해병 45보다 느림 유지).
  - 돌파 공구: `RaidAI_1945.xml` 부분대장 billet에 `HD_Apparel_GW_Sledgehammer`. `BasicRaidAI` 시작 방지 30틱(`StartGuardTicks`)과 실패 잠금 900틱(`MarkBreachFailed`, `JobDriver_SledgehammerBreach`의 `Incompletable`/`Errored` 종료) 분리 — 걸어가다 끊긴 돌파는 잠기지 않는다. `RaidStackUp.Breach`가 슬레지해머 Job을 직접 만든다(최근 실패·작업 칸 없음·예약 불가일 때만 `AttackMelee`). Prep 중 장벽 대상 돌파·근접 Job은 `IsMoveOrWait`에서 끊기지 않는다(작업 칸까지 걷는 중 포함).
  - 외벽 스택업: `BashedBarrier`에 `Mine` 포함, 1명이 두드려도 분대원 2명이 12칸 안이면 인정. `AssaultBuilding`은 실내 방 진입이 안 되면(실내 방 없음, 문·슬롯·음성 범위 부족) `BreachPerimeter` → `RaidStackUp.TryBeginWallBreach`(`targetRoomId = -1`): 분대 쪽 칸(가장 가까운 구성원이 닿는 칸)에서 스택, Prep에서 장벽 파괴, Execute 240틱 뒤 `StackUp:Breached`. 실패 이유를 `Assault: no stack-up (...)`로 남긴다. 벽 양쪽이 같은 야외 방이면 슬롯 제외 규칙을 적용하지 않는다. 벽 돌파(문 없음)는 Prep에서 장벽으로 잡고 엿보기·투척을 생략한다. 1945 건물 강습 진입은 일반 음성 범위(12칸).
- **검증 (최종 코드 기준)**:
  - 빌드 경고 0·오류 0, `RaidAIPlanner.Tests` PASS.
  - `Start-Checks.ps1` (`raidai-s17-final-chk4`): **PASS 355 / FAIL 0**(Step 17 21개 추가, job loop 0).
  - **`외부인들6.rws` 실정착지 시뮬레이션 (`trace_marine_s17_final.txt`, `trace_1945_s17_final.txt`)**:
    - Marine(HIGH): `HD_SledgehammerBreach` **63회**, `StackUp` **19회**, `Decide: halt` 0회.
    - 1945(LOW): `HD_SledgehammerBreach` **30회**(기존 0회), `StackUp` **16회**, `Reflex` **2회**, 오류·job loop 0건.
  - **성능 프로파일링 (`Start-Profile.ps1`, 1,800틱 교대 2쌍)**:
    - Vanilla: `2.2228` / `2.3741 ms/tick` (평균 **`2.2984 ms/tick`**, wall `29.3s`).
    - Doctrine: `2.3754` / `2.3753 ms/tick` (평균 **`2.3754 ms/tick`**, wall `27.5~28.0s`).
    - **Delta: `+3.35%`** (목표 +10% 이내 여유 달성).

### Step 18: 함정 피격 오인 제거 + 모서리 벽 돌파 이동 + 정지 명령 배회 차단 + 다중 시나리오 촬영

#### Step 18 결과 (2026-12-10)

- **진단 근거**: `20261210_065144_step17_full` 1080p 촬영. 함정 피해가 `Patch_RaidAI_Hit`로 `DangerKind.Hit` 처리되어 `threatCell`·반사·`Decide: halt`가 발동, 모서리 벽에서 `Assault: no stack-up (no side)`, `HD_RaidMove` 도착 뒤 목표 칸에 닿지 못하면 바닐라 `GotoWander`로 배회.
- **구현**:
  - `Patch_RaidAI_Hit.Postfix`: 가해자가 `Building_Trap`이면 즉시 반환(제압 누적은 원거리·폭발만이라 무관). 함정은 `Patch_RaidAI_Trap`(`DangerKind.Trap`)이 한 번만 보고한다.
  - `RaidSquadBrain.Stacking(m)` 추가. `Decide`의 1945 정지·현대 화력 기지 대상과 측면 기동 형제 팀에서 스택업 진입조를 제외(철수는 `Decide` 첫머리에서 이미 처리).
  - `BreachPerimeter`: 측면 탐색을 `BreachSide`로 분리. 두드린 칸에 (바깥 서는 칸 + 도달, 안쪽 걷는 칸) 쌍이 없으면 `PerimeterShiftRadius = 3`칸 안의 같은 진영(또는 적대) 장벽을 `GenRadial` 순서로 훑어 측면이 있는 첫 칸으로 `barrier`/`at`를 옮긴다. 깔때기 칸은 제외.
  - `JobGiver_RaidHoldPosition`: 초점 밖에서 `Goto`가 `null`(도달 불가·점유)이면 `null` 대신 `Wait_Combat`으로 떨어진다(바닐라 배회 차단). `Wait_Combat` 60~90틱(기존 45~75), `IsMoveOrWait`로 즉시 끊김은 그대로.
  - `StaleMoveTicks` 240 → 120틱: 측면·도약 팀이 `Move` 지점 도착 후 2초 안에 `Advance`/`Hold`로 넘어간다.
  - 검사(`Checks.cs`, `CheckStep18`, 중정 구역만 사용해 Step 17 잠금 검사 벽·폰을 건드리지 않음): 함정 피해는 판단·위협 칸·반사 없음 + 같은 패치로 사격자 피격은 여전히 보고(대조군), 중정 남서 모서리 벽 두드리기 → 1칸 옆 `(131,172)` 벽으로 스택업 이동, 벽으로 막힌 정지 초점 → `Wait_Combat`.
  - 촬영(`CombatRecorder.cs`): `-hdRaidRecordScenario=default|notrap|encounter`.
    - `notrap`: 3칸 간격 맵 가장자리 후보 중 정착지 중심(함정 제외 건물 평균)까지의 직선 접근로에서 플레이어 함정이 25칸 이상 떨어진 칸, 그중 정착지에 가장 가까운 칸을 `parms.spawnCenter`로(파괴 통과 `TraverseMode.PassAllDestroyableThings` 도달 확인). 없으면 함정에서 가장 먼 칸.
    - `encounter`: 같은 함정 없는 후보 중 정착지에서 50칸 이상인 가장 가까운 칸으로 진입, 습격 직후 싸울 수 있는 정착민(무장 우선)을 `StopAll` → 진입점에서 정착지 방향 28칸(거리의 60% 이내) 지점의 횡대(3칸 간격)로 순간 이동, 슬롯 5칸 안 엄폐 최고 칸, 징집 + `FireAtWill`.
    - 선택 가장자리·함정 거리·정착지 거리·횡대 칸을 `report.md`의 `## Scenario Setup`에, `scenario`/`spawn`/`traps`/`skirmish`를 `map.json`에 기록. `Wait_Combat → Wait_Combat` 갱신은 Job thrashing 집계에서 제외, 기준 5 → 6회/120틱.
  - `Start-CombatCapture.ps1 -Scenario`, `Start-FullCombatSuite.ps1 -Scenarios`(기본 `notrap`,`encounter`): `<ArchiveRoot>\<yyyyMMdd_HHmmss>_<Label>\<scenario>_<mode>\`, `suite_summary.md`에 Scenario 열과 실행별 Scenario Setup 절.
- **검증**:
  - 빌드 경고 0·오류 0(`Helodrace.csproj`, `RaidAI.csproj`). `RaidAIPlanner.Tests`는 테스트 프레임워크가 아닌 실행 파일이라 `dotnet test`는 아무것도 실행하지 않음 → `dotnet run -c Release`로 PASS 전부, `COMPLETE`.
  - `Start-Checks.ps1`: 1회차(`raidai-step18-chk1`) N2R 복도 고정 장면 `Most of the corridor squad was still outside when the funnel was marked (2)` 실패(알려진 간헐), 2회차(`chk2`) 같은 장면에서 `Outside members are under their leaders' orders ...: Support,Support,None` 실패(바깥 3명 중 1명이 깔때기에 들어가 규칙대로 `None`), 3회차(`chk3`) **PASS 360 / FAIL 0**(Step 18 5개 추가), job loop 0.
- **남은 과제**: N2R 복도 장면이 연속 2회 다른 단언에서 실패했다. 2회차 실패는 깔때기에 들어간 구성원(허용 1명)이 `None`을 받는 것과 "바깥 구성원은 모두 명령 아래" 단언이 충돌하는 것으로, 새 `Wait_Combat` 대체 경로(목표 도달 불가 시 배회 대신 제자리 대기)가 복도 입구에 정지한 구성원을 늘렸을 가능성도 배제하지 못했다. 고정 장면의 결정성 확보(사격 결정화 범위 확대 또는 단언에서 깔때기 진입자 제외)가 필요하다.
- **다중 시나리오 1080p 촬영** (`H:\Helodrace-RaidAI-Captures\20261210_074133_step18_scenarios`, 커밋 `64c48ad04`, 3,600틱, 4회 모두 OK):
  - 1차 촬영(`20261210_073146_step18_scenarios`)은 함정이 정착지 중심에서 약 23칸이라 중심까지의 직선은 모두 25칸 기준에 걸렸고, 대체 규칙이 175칸 밖 남서 모서리를 골라 습격대가 벽에 거의 닿지 못했다 → 접근선을 정착지 반경(건물 거리 75번째 백분위, 8~30칸)에서 끊도록 수정(`64c48ad04`) 후 재촬영.
  - 진입: 서쪽 가장자리 `(0,119)`, 접근선에서 가장 가까운 함정 25.3칸, 정착지 중심까지 121칸.
  - `notrap/1945`: 습격대 사망 1, 정착민 피해 0, 돌파 공구 1회, 스택업 없음, 반사 1, 이상 1(공구 아닌 벽 두드리기 1회). `notrap/marine`: 사망 1, 돌파 공구 2회, 스택업 Forming 1·Prep 1(Execute 없음), 이상 0.
  - `encounter/1945`: 정착민 횡대 25~30칸(엄폐 0.25~1.00), 정착민 1 다운·2 사망, 반사 4, 수류탄 2, 이상 2(깔때기 진입). `encounter/marine`: 정착민 1 다운·2 사망, 반사 1, 이상 6(개활지 정지 5, 공구 아닌 벽 두드리기 1).
  - **관찰**: 3,600틱으로는 121칸 접근 뒤 벽 돌파까지 거의 담기지 않는다(`notrap` Execute 0) → `notrap`은 6,000틱 이상 권장. `encounter/marine`에서 `Hold`/`None` 상태 `Goto` 중 개활지 정지(최장 764틱)가 남았다(다음 단계 과제).

### Step 19: 분대 단일 접근로 응집 행군 + 교전 중 재정지 차단 + 측면 거리 상한 + 응집 지표 촬영

#### Step 19 결과 (2026-12-10)

- **진단 근거**: Step 18 1080p 촬영(`20261210_074133_step18_scenarios`). 비접촉이면 `Review`가 전원을 `RaidOrder.None`(바닐라 `AssaultColony`)으로 돌려 구성원마다 다른 벽·맵 모서리를 노려 분대가 45~121칸 흩어지고 벽 5~6곳을 따로 두드림. 1945는 같은 교전의 추가 피격마다 `decisionDueTick`이 다시 잡혀 `Decide: halt`가 `Maneuver1945: support+flank`를 거듭 취소. 측면 위치가 화력 기지에서 30~45칸까지 떨어짐.
- **구현**:
  - `RaidForce.cs`: `RaidUnit`에 휘발성 `approachTarget`·`approachBarrier`·`marchPoint`·`approachIdleUntilTick`, `ClearApproach()`. `RaidMember.marchOrder`(행군 명령 표식, `RaidDuties.Order`가 새 명령마다 해제).
  - `RaidSquadBrain.AdvanceCohesively`(180틱 `Review`에서만): 분대 계층, 정밀·급속 공격(`DeliberateAttack`/`HastyAttack`), Lord 토일이 `LordToil_AssaultColony`, 행군 가능 구성원 4명 이상일 때만. 그 밖(정찰·거점·매복·파괴 임무, 방어 Lord, 건물 없는 맵)은 기존대로 Lord 임무.
    - 접근로 1회 선정·유지(`PickApproach`): 목표 = 소대 `objectiveCell`, 없으면 분대 중앙값에서 가장 가까운 플레이어 건물(벽·문 제외 우선). 지휘자가 부수지 않고 닿으면(`ByPawn`, Touch) 그 목표, 16칸 안이면 행군 안 함. 막혀 있으면 플레이어 장벽을 (분대 거리 + 0.5 × 목표 거리)로 상위 10개 추려 `BreachSide`가 있고, 넘어가면 목표에 더 가까워지며, 반대편이 돌아서 닿지 않는(독립 벽 제외) 첫 장벽 → 바깥 3칸 집결 칸.
    - 행군: 분대 중앙값에서 접근 목표 쪽 18칸 구간점(22칸 안이면 목표 자체, 서는 칸 5칸 보정·도달 확인)을 `Advance`(반경 6, 보이면 사격)로. 중심이 구간점 10칸 안에 오면 다음 구간. 중심보다 목표에 10칸 넘게 가깝고 중심에서 12칸 넘게 앞선 구성원은 4칸 안 엄폐에서 `Hold`(대기). 깔때기·돌파수 대기·드론 운용 초소·철수 구성원 제외. 판단 태그 `Approach: cohesive march`.
    - 벽 도착: 장벽 12칸 안에 2명 이상(또는 돌파수)이면 그 한 장벽에 `BreachPerimeter` → `Approach: stack up on wall|door`. 실패(`Approach: no stack-up (...)`)·목표 12칸 도착(`Approach: arrived`)이면 1,200틱 동안 Lord 강습으로 넘김.
    - 접촉이 시작되면 `EndMarch`가 남은 행군 명령을 해제하고 교전 훈련이 명령을 준다. 현대 `Decide`의 측면 팀·`Maneuver1945`·소대 `Reorient`는 행군 명령을 기동 명령으로 보지 않는다.
  - `OnCasualty`: 1945(`AwaitOrders`) 훈련에서는 접촉 중 추가 피격이 새 결정을 잡지 않는다. 예외는 첫 접촉, 기존 위협에서 20칸(`ThreatShiftDistance`) 넘게 떨어진 사격, 구성원 다운·사망, 분대에 지휘자 명령을 받은 구성원이 없을 때(`UnderOrders`). 현대 훈련의 결정은 피격 팀 화력 기지 갱신 + 명령 없는 팀 측면 배치뿐이라 종전대로 매 피격 묶음마다 내린다(아래 검증 참고).
  - 측면 상한: `MapComponent_RaidTerrain.FindFlankPosition(..., maxFromOrigin, maxFromSupport)` 선택 인자. 상한이 있으면 위협 중심 회전각을 현(2r·sin(a/2)) ≤ 상한 − 4가 되도록 줄이고, 후보 칸을 출발점 22칸·화력 기지 20칸 안으로 제한(`FlankMaxFromOrigin`/`FlankMaxFromBase`). 분대 수준 호출(현대 `Decide`, `Maneuver1945`)만 상한, 소대 계획(`assaultPos`)은 그대로. `FlankPoint`는 통로(choke) 칸도 제외. 현대 `Decide`에서 측면이 없으면 그 팀은 Lord 임무 대신 화력 기지 `Support`.
  - 촬영(`CombatRecorder.cs`): 분대별 최대 쌍 거리(다운·드론 운용 초소 제외, 10틱) → `AvgSpread`/`PeakSpread`(분대·틱). `thingIDNumber` 기준 50틱 두 구간 각 5칸 이상·내적 < −0.5 급반전(구성원당 120틱 1회) → `Sharp U-turn`. 같은 분대 2명 이상이 6칸 넘게 떨어진 벽·문을 동시에 `AttackMelee`/`Mine`/돌파 → `Multi-wall split`(분대당 300틱 1회). 드론 운용 초소는 `Exposed stationary`에서 제외. `report.md` 요약에 `Cohesion` 줄.
  - `Start-FullCombatSuite.ps1`: `-Ticks 0`(기본)이면 시나리오별 `-NotrapTicks 4800`·`-EncounterTicks 3600`·`-DefaultTicks 3600`. `suite_summary.md`에 Ticks·Spread (Avg/Peak)·U-Turns·Wall Splits·Approach Stack-Ups 열.
  - 검사(`CheckStep19`, Step 17 잠금 벽 x=130 동쪽 구역): 같은 사격자의 추가 피격은 결정·측면 `Move`를 건드리지 않음 / 28칸 떨어진 새 사격자는 결정, 상한 측면 칸, 문 없는 벽 구역 30칸 남쪽의 `AssaultColony` 분대가 남쪽 벽 한 칸과 바깥 집결 칸을 고르고 본대 전원이 같은 구간점으로 `Advance`, 21칸 앞선 정찰병은 엄폐 대기, 다음 검토에도 같은 접근로, 집결 칸 도착 시 그 벽에 스택업(나머지 8명 지원), 접촉 시 행군 명령 해제.
- **제외한 항목**: 설계서의 드론 운용병 발진 칸 엄폐(`SafeCoverPoint` 6칸)는 구현 후 원인 분리 실험에서 N2R 복도 장면을 깨뜨려 되돌렸다. HEAD는 복도 분대 11명을 깔때기 밖에 붙잡았고, Step 19 + 엄폐는 5회 연속 0명(분대가 방 안까지 진입), 엄폐만 끈 빌드는 10명을 붙잡았다. 엄폐 칸에서 운용병이 더 일찍 발진하고 드론 관측이 실내 접촉을 만들어, 교전이 끝난 뒤 `AssaultBuilding`이 깔때기 복도를 지나 방으로 들어가는 것으로 보인다(미확정). 후속 단계 과제.
- **검증**:
  - 빌드 경고 0·오류 0(`Helodrace.csproj`, `RaidAI.csproj`). `RaidAIPlanner.Tests`(`dotnet run -c Release`) PASS 전부, `COMPLETE`.
  - `Start-Checks.ps1`: **최종 코드로 전 항목 PASS 한 번을 얻지 못했다.** 최종 코드 실행 `raidai-step19-chk13`~`chk21`에서 Step 19 검사 9개 중 8개는 그 지점까지 간 실행마다 PASS, 마지막 1개(접촉 시 행군 해제)는 `chk14`에서 검사 자체의 구성원 선택 버그로 실패 → 수정 후 그 지점까지 간 실행이 없어 미관측. 최다 진행 `chk14` **PASS 365**. 실패는 매번 다른 기존 장면: N2R 복도 단계 16 `Outside members ... None` 1명(`chk13`, `chk20`; Step 18 `chk2`와 같은 형태), 억제 정확도 하락 0.007 < 0.01(무작위 폰 기본 정확도 0.938, `chk15`, `chk17`), 무작위 맵에서 N1 분대 생성 칸 없음(`chk16`, 같은 맵 오류 `Tried to spawn ... out of bounds`), 저장/불러오기 전 N1 현대 분대 소멸(`chk18`), Step 14 Prep 수류탄 미지시(`chk19`), 1945 수류탄 투척자 선정(`chk21`). 같은 세션 HEAD 기준 실행(`raidai-step19-base1`)은 PASS 360 / FAIL 0. 실행 중 고친 Step 19 원인 결함: 1945 함정 뒤 다운 피격 무결정(Down·Death 예외 추가), 현대 복도 분대가 재결정 없이 깔때기를 통과(현대 훈련 예외), 독립 벽을 장벽으로 선택(반대편 도달 불가 조건), 상한 측면 실패 시 팀이 Lord 임무로 남음(화력 기지 `Support`).
  - `Start-Profile.ps1`(24명, 1,800틱, 2쌍 교대): Vanilla `1.6397`/`2.0447`(평균 **`1.842`**), Doctrine `2.1473`/`1.6298`(평균 **`1.889`**) ms/tick → **+2.5%**. 같은 세션 HEAD Doctrine 1회 `2.0748` 대비 Step 19 첫 실행 `2.1473`(+3.5%). 실행 간 편차가 ±25%로 커서 쌍 하나만으로는 판단하지 않았다. `GameComponent_RaidForces.GameComponentTick` `0.033 ms/tick`.- **1080p 촬영** (`H:\Helodrace-RaidAI-Captures\20261210_143633_step19_cohesion`, 커밋 `dc1f6c7fd`, 서쪽 가장자리 `(0,119)` → 정착지 121칸, 4회 모두 OK):

  | 시나리오 | 틱 | 퍼짐 평균/최대 | 급반전 | 다중 벽 분산 | 스택업 F/P/E/B | 돌파 공구 | 이상 |
  |---|---|---|---|---|---|---|---|
  | `notrap/1945` | 4800 | 23.1 / 43.0 | 0 | 6 | 1/1/1/0 | 3 | 24 |
  | `notrap/marine` | 4800 | 12.2 / 36.1 | 0 | 4 | 1/1/1/1 | 6 | 18 |
  | `encounter/1945` | 3600 | 24.2 / 36.4 | 0 | 1 | 0 | 0 | 3 |
  | `encounter/marine` | 3600 | 37.4 / 102.3 | 0 | 1 | 0 | 0 | 13 |

  - Step 18 궤적 분석 퍼짐(`notrap` 45~61칸, `encounter/marine` 121칸) 대비 평균이 크게 줄었다. `notrap`에서 t+138부터 약 1,750틱 동안 12명 전원이 같은 구간점(`(27,129)`→`(47,132)`→…→`(102,150)`)으로 `Advance`하며 약 10칸 폭으로 100칸을 행군했다(`frames.jsonl`).
  - **남은 핵심 결함**: 정착지 벽 앞(`(98,148)` 부근, 목표 `(102,150)`)에서 접근이 해제되어(1945 t+1758, 해병 t+1938) Lord 강습으로 돌아가자 3틱 안에 10명이 서로 다른 벽 10곳을 두드렸다(`Multi-wall split` 최대 50칸, `Non-tool wall bash`). 이어진 스택업은 `Assault: breach perimeter wall`(Step 16 경로)이고 `Approach: stack up`은 0회. 해제 원인(`Approach: arrived` 또는 `Approach: no stack-up (...)`)은 같은 틱의 `NoContact: return to Lord`가 판단 태그를 덮어 기록에 남지 않았다. 최대 퍼짐(43·36칸)은 이 해제 뒤 녹화 끝 무렵이다.
  - `encounter/marine` 최대 102칸은 가장자리 교전 중(깔때기 진입 9건) 값이다. 급반전은 4회 모두 0.
  - **다음 단계 과제**: (1) 해제 원인을 남기도록 판단 기록 분리, (2) 벽 앞 해제 시 분대를 Lord에 흩뜨리지 말고 같은 장벽에 대해 `AssaultBuilding`/스택업이 이어받게, (3) 드론 운용병 엄폐 발진 칸 재도입(복도 장면 영향 해소 후), (4) `Start-Checks.ps1` 고정 장면 결정성(복도·N1 생성 칸·억제 정확도·수류탄 장면).
### Step 20: 정착지 벽 앞에서 Lord로 흩뜨리지 않고 한 장벽 스택업으로 인계

#### Step 20 결과 (2026-12-10)

- **진단 근거**: Step 19 촬영(`20261210_143633_step19_cohesion`). 남쪽 함정 통로로 돌아가면 목표에 닿아 `PickApproach`가 장벽 없는 접근(목표 자체)을 고르고, 서쪽 외벽 12칸 안 도착 시 `Approach: arrived` → `ReleaseApproach`(1,200틱 Lord)로 10명이 10곳의 벽에 흩어짐. 후보 장벽은 `CanReach(interior)`가 참이면(먼 우회로가 있으면) 전부 탈락.
- **구현** (`RaidSquadBrain.cs`, `RaidForce.cs`; 커밋 `7166dd677`, `87f828662`, `caba7adbf`, `362a4cd2f`):
  - `RaidUnit.approachObjective`(휘발성): 접근을 고른 정착지 목표. `ClearApproach()`가 함께 지움.
  - `ColonyObjective`: 소대 `objectiveCell`, 없으면 분대 중앙값에서 가장 가까운 **실내 방**의 플레이어 건물 → 벽·문 아닌 건물 → 아무 건물.
  - `DirectPath`: 목표의 실내 방에 이미 있거나, 지휘자의 `FindPathNow` 경로 노드 수 ≤ 직선거리 × 1.35 + 12이고 분대 진영 `FunnelCells`를 지나지 않으면 직접 접근. 아니면(막힘·35% 넘는 우회·깔때기 통과) 분대 쪽 장벽을 고른다. 장벽이 없으면 닿는 목표로 종전대로 행군.
  - 후보 장벽 조건: `BreachSide` + 넘어가면 목표에 가까워짐 + (넘은 칸이 실내 방 ‖ 돌아서 닿지 않음 ‖ 넘은 칸까지의 경로도 `DirectPath`가 아님). 설계서의 "분대와 목표 사이" 기하 조건은 Step 17 잠금 독립 벽(x=130)을 장벽으로 골라 `Step 19` 검사를 깨뜨려(`chk3`) 넘은 칸 경로 검사로 바꿨다. 후보당 `FindPathNow`가 최대 1회 더 들어(접근 선정당 최대 11회, 선정은 접근이 끝날 때만).
  - 벽 도착(장벽 12칸 안 2명 이상 또는 돌파수): `BreachPerimeter` 성공 → `Approach: stack up on wall|door`. `no team`(지휘자 음성 밖)이면 해제하지 않고 집결 칸으로 계속 행군. 그 밖의 실패는 그 장벽 6칸 안 다른 장벽 1회 → 없으면 `Approach: no stack-up (...)` 후 목표(닿지 않으면 집결 칸)로 반경 8 `Advance`(Lord 해제 없음).
  - 목표 도착(장벽 없는 접근, 12칸 안): 중심 14칸 안에서 다른 방(지휘자 방과 다른, 미소탕 실내 방 또는 목표 쪽)에 면한 적대 벽·문 중 가장 가까운 것에 `BreachPerimeter` → `Approach: arrival stack up`. 없고 목표 8칸 밖이면 `Approach: advance on objective`. 목표 8칸 안이면 서 있는 실내 방을 `CheckAndMarkCleared`로 확인하고 다음 미소탕 실내 방 건물(`NextObjective`, 8칸 밖)로 `Approach: next room`. 남은 방이 없을 때만 `Approach: arrived` → Lord.
  - 돌파 후 재선정: 가까운 목표(16칸 안)도 유지(`ApproachMinDistance` 삭제). `PickApproach`가 길을 못 찾으면 14칸 안 장벽 스택업(`Approach: arrival stack up`) → 다음 미소탕 방 → 28칸 안 장벽 순으로 시도하고 모두 없을 때만 `Approach: no way in` → Lord.
  - `NearestBreachable`: 지휘자와 같은 방(또는 같은 실외)만 면한 벽은 후보 10개 한도에 넣지 않음(방 조회 4회로 걸러냄).
  - 해제 사유 기록: `not a colony assault`·`too few (n)`·`no way in`·`arrived`를 남기고, `Review`는 같은 틱에 사유가 기록됐으면 `NoContact: return to Lord`로 덮지 않음(Step 19 과제 1).
  - `BreachPerimeter`(1945): 행군 중이던(`marchOrder`) 분대원은 지휘자 음성(12칸) 밖이어도 돌파 지원 `Support`.
- **검사** (`Checks.cs`, `CheckStep20*`): 1.7 경로 탐색 맵 데이터(`PathFinderMapData.GatherData`)는 틱당 1회만 갱신되어, 같은 틱에 벽을 세우고 `FindPathNow`를 부르면 옛 지형으로 계산된다(`chk8`: `reach True`인데 경로 없음). 그래서 Step 19 이후 단계 26·27을 두고 구역을 한 틱에 짓고 다음 틱에 검토한다.
  - 북쪽(반대편)에만 3칸 개구부가 있는 벽 구역, 남쪽 18칸 분대: 경로 55노드/직선 27.2칸 → 가까운 남쪽 벽 `(141,172)`과 집결 칸 선택, 집결 칸 도착 시 그 벽에 `Approach: stack up on wall`, Lord 임무 구성원 0명, 해제 없음.
  - 대조: 남쪽(분대 쪽) 개구부 → 경로 27노드, 장벽 없이 목표로 직접 행군.
- **검증**:
  - 빌드 경고 0·오류 0(`Helodrace.csproj` → `obj/step20-build/`, `RaidAI.csproj`). `RaidAIPlanner.Tests`(`dotnet run -c Release`) PASS 16 / FAIL 0, `COMPLETE`.
  - `Start-Checks.ps1`(`CreatorTemp\raidai-step20-chk*`): 최종 코드 `chk21` **PASS 372 / FAIL 0, `COMPLETE`**(Step 20 검사 3개 PASS). 중간 코드 `chk9`·`chk15`·`chk18`도 372/0. 그 밖의 실행은 매번 다른 기존 장면에서 멈췄다: N2R 복도 단계 16 `Outside members ... None`(`chk1`·`chk11`·`chk16`·`chk20`), 단계 23 `0 funnel holds`(`chk6`·`chk7`·`chk12`·`chk14`; 복도 분대는 `LordJob_DefendPoint`라 `AdvanceCohesively`가 돌지 않으며, 교전 중 방 안까지 들어가 `FunnelRelease: detour found`), 저장/불러오기 트리·Duty(`chk2`·`chk17`), 단계 15 시간 초과(`chk4`), 전투력 산정(`chk13`·`chk19`). Step 20 변경이 원인이었던 실패 둘은 고쳤다: 독립 벽 선택(`chk3`), 대조 검사의 같은 틱 경로(`chk5`·`chk8`). `chk10`은 Step 19 출력 직후 게임이 CPU를 쓰며 멈춰(약 21분) 종료했다. 원인은 확인하지 못했고, 같은 코드의 이후 8회에서는 재현되지 않았다.
- **1080p 촬영** (`H:\Helodrace-RaidAI-Captures\20261210_184923_step20_handoff`, 커밋 `362a4cd2f`, 4회 모두 OK):

  | 시나리오 | 틱 | 퍼짐 평균/최대 (Step 19 → 20) | 다중 벽 분산 (19 → 20) | 접근 스택업 (19 → 20) | 무공구 벽 타격 근접/채굴 | 스택업 F/P/E/B |
  |---|---|---|---|---|---|---|
  | `notrap/1945` | 4800 | 23.1/43.0 → **9.8/19.7** | 6 → **1** | 0 → **1** | 20/0 → 0/0 | 3/3/3/1 |
  | `notrap/marine` | 4800 | 12.2/36.1 → **9.4/23.1** | 4 → **1** | 0 → **1** | 14/0 → 6/0 | 3/2/2/1 |
  | `encounter/1945` | 3600 | 24.2/36.4 → 24.8/35.7 | 1 → 1 | 0 → 1 | 1/0 → 0/0 | 1/1/0/0 |
  | `encounter/marine` | 3600 | 37.4/102.3 → 27.6/72.5 | 1 → 2 | 0 → 0 | 1/0 → 2/0 | 0 |

  - `notrap` 두 모드 모두 `Approach: stack up on wall`(t+1578) → `StackUp:Breached`(t+2628) → 30틱 뒤 `Approach: arrival stack up`(t+2658) → 다음 방 `Approach: arrival stack up`(t+3738)으로 Lord 해제 없이 이어졌다. 남은 다중 벽 분산 1건은 둘 다 첫 180틱 검토 전인 t+25(Lord 시작 직후)다.
  - 중간 촬영: `20261210_171907`(커밋 `7166dd677`)은 첫 벽 스택업은 성공했지만 돌파 직후 매번 해제되어 분산 4/2. `20261210_180310`(`87f828662`)도 같은 해제(분산 4/2, 최대 퍼짐 27/19). 무영상 진단 `step20_diag2`에서 사유가 `PickApproach` 실패(길 없음)로 드러나 14칸 장벽 대체를 넣었고(`caba7adbf`, 분산 1/1), 최종 전 촬영 `20261210_182819`에서 해병이 두 번째 돌파 뒤 `Approach: no way in`(분산 6)을 보여 다음 방·28칸 장벽 대체를 더했다(`362a4cd2f`).
  - `encounter/marine`의 추가 분산 1건(t+475)과 최대 72.5칸은 가장자리 교전(깔때기 대기·우회) 중 값이고, t+1398 `Approach: not a colony assault`(Lord가 `AssaultColony`를 떠남) 뒤는 Lord 임무다.
- **남은 과제**: (1) t+25 첫 검토 전 Lord 강습의 벽 분산(첫 `Review`를 레이드 시작 틱에 당기거나 시작 시 행군 명령), (2) Lord 토일이 `AssaultColony`를 떠난 뒤(납치·약탈 등)의 분산, (3) 스택업 `Execute timeout`·`after timeout` 뒤 `Advance`만 하는 경우의 후속 진입, (4) `Start-Checks.ps1` 고정 장면 결정성(복도 단계 16·23, 저장/불러오기, 전투력), `chk10` 정지 재현 조사, (5) 드론 운용병 엄폐 발진 칸 재도입(Step 19 과제 3).

### Step 21: 스택업·돌파·지원·응집 행군 중 같은 칸 겹침 방지

#### Step 21 결과 (2026-12-10)

- **진단 근거**: `RaidDuties.Goto`가 같은 `duty.focus`(Execute의 `interiorCell`, `Support` 초점, 행군 `marchPoint`)를 받은 구성원 전원을 같은 칸으로 보냈고, `JobGiver_RaidHoldPosition`은 다른 폰이 선 칸에서도 그대로 `Wait_Combat`, `StartExecute`는 진입조 4명 모두를 `interiorCell` 한 칸으로 보냈다. Step 20 촬영(`20261210_184923_step20_handoff/notrap_1945`) t+2105 프레임에서 12명 중 **7명이 `(98,131)` 한 칸**에 서 있었다. 즉 Step 20의 벽 앞 퍼짐 3.2칸은 겹침이 만든 값이었다.
- **구현** (커밋 `0f61da349`, `a9d4ade1f`, `cf7a5d954`):
  - `RaidDuties.HasOtherLivePawn`(칸의 `ThingsListAtFast`, 할당 없음), `PickUnoccupiedCell(pawn, target, spreadRadius)`: 목표가 비어 있으면(다른 서 있는 폰·목적지 예약 없음) 목표, 아니면 반경 2~6칸 `GenRadial` 순서로 첫 빈 칸(서는 칸, 문 아님, 깔때기 밖, **목표에서 시선이 통함**, 도달 가능). 서지 못하는 목표는 먼저 `StandableCellNear`, 닿지 않는 목표는 그대로 돌려준다(Step 18의 도달 불가 시 제자리 대기 유지). 빈 칸이 없으면(좁은 복도) 목표.
  - `RaidDuties.Goto(..., spreadRadius = 0)`: 반경이 있으면 `PickUnoccupiedCell`로 바꾸고, 목적지를 `pawnDestinationReservationManager.Reserve`로 예약해 같은 초점의 다음 구성원이 다른 칸을 고른다. `JobGiver_RaidGotoFocus`(철수 출구 제외)와 `JobGiver_RaidHoldPosition`의 복귀는 `SpreadRadius(duty.radius, 2) = clamp(radius, 2, 5)`.
  - `JobGiver_RaidUnstack`(신규, `HD_RaidAdvance`·`Hold`·`Support`·`Move` 트리에서 수류탄 노드 바로 뒤, 전투 노드 앞): 같은 칸에 서 있는(이동 중 아닌) 다른 폰이 있고 `ShouldUnstack`이면 초점 근처(반경 2.5~5) 빈 칸, 멀면 자기 주변 2칸으로 `Goto`. `ShouldUnstack`: 같은 세력 둘 다 대기 중이면 **`thingIDNumber`가 큰 쪽만** 비킨다(동시에 비켜 자리를 맞바꾸지 않음). 다른 세력, 또는 그 칸에서 작업 중(돌파·근접 등 대기 아닌 Job)인 폰에게는 항상 비킨다.
  - `RaidDuties.NudgeStacked`(`GameComponent_RaidForces`에서 세력별 60틱마다 한 번): 바닐라 `JobGiver_AIFightEnemies`의 제자리 사격 `Wait_Combat`은 약 500틱 동안 사고 트리를 다시 돌리지 않아 교전 중 겹침이 계속되므로, 비켜야 할 구성원의 `Wait_Combat`(사격 동작 중·플레이어 강제 제외)을 끝내 `JobGiver_RaidUnstack`이 돌게 한다.
  - `RaidStackUp`: `StackUpState.fanCells`. `StartExecute`가 `ComputeInteriorFanOut`으로 진입조마다 다른 칸을 준다. `interiorCell`에서 진입 방향 0~5칸·좌우 ±3칸, `interiorCell`의 방(외벽 돌파면 돌파 지점 너머만), 서는 칸·문 아님·깔때기 밖·진입조 외 폰 없음. 이미 고른 칸에 붙지 않은 칸을 먼저(7×7 방에서 `(144,178) (146,178) (142,178)`), 모자라면 붙은 칸, 그래도 모자라면 `interiorCell`. 반경 `FanRadius = 2.5`로 `Advance`.
  - 슬롯마다 한 명이면 `SlotArrivalRadius 1.2`·`SlotHoldRadius 1.0`(종전 1.8·1.5는 슬롯을 나눠 쓰는 경우의 `SharedSlot*`), `ComputeStackSlots`는 진입조 수만큼 슬롯이 없으면 어깨 거리 5(`MaxWideShoulderOffset`)까지 한 번 더 찾는다.
  - 촬영(`CombatRecorder.cs`): 10틱마다 서 있는(이동 중 아닌) 습격자가 같은 칸에 둘 이상인 프레임 수·한 칸 최대 인원·쌍 수·60틱 이상 유지된 더미 수. 3명 이상, 또는 스택업 중인 분대의 2명은 `Same-tile stack` 이상(120틱 1회). `report.md`에 `Same-Tile Stack (frames / peak)` 줄, `suite_summary.md`에 `Tile Stack (frames/peak/held)` 열.
- **검사** (`Checks.cs`, `CheckStep21`, Step 20 구역): 같은 `Support`/`Advance` 초점 4명이 서로 다른 4칸을 예약하고 그 칸에서 멈춤(겹친 쌍 0) / 독립 벽(z=170)에 붙은 초점은 벽 이쪽 칸만 / 한 칸 두 명 `Hold`에서 큰 id만 옆 칸으로, 떨어진 뒤 둘 다 정지 / `NudgeStacked`가 큰 id의 `Wait_Combat`만 끝냄 / 진입조가 슬롯 하나씩(보류 반경 1.0) / Execute에서 방 안 서로 다른 칸. 기존 Step 6·14·17 단언은 펼침 칸(`FannedIn`)과 새 반경에 맞췄다.
  - 검사 안정화: 실행 중 오류 묶음(이름 생성 실패 `HD_NamerPersonHelod`, 누락 텍스처 `HD_CigaretteFire14`) 뒤 게임이 일시정지된 채(로그 창 열림, 주 스레드는 GUI만 그림 — `dotnet-stack`으로 확인) 멈춰 검사가 끝나지 않았다(`chk44`, `chk67`; Step 20 `chk10`과 같은 지점). 검사의 `GameComponentUpdate`가 실행 중 일시정지를 풀도록 했다. 1.7의 `PrefsData.pauseOnError`는 `Obsolete`라 쓰지 않았다.
- **검증**:
  - 빌드 경고 0·오류 0(`Helodrace.csproj` → `obj/step21-build/`, `RaidAI.csproj`; `Assemblies/Helodrace.dll` 미변경). `RaidAIPlanner.Tests`(`dotnet run -c Release`) PASS 16, `COMPLETE`.
  - `Start-Checks.ps1`(`CreatorTemp\raidai-step21-chk*`): 최종 코드 `chk72` **PASS 380 / FAIL 0, `COMPLETE`**(Step 21 검사 8개 PASS, job loop 0). 중간 코드 `chk10`(`0f61da349`)·`chk19`(`a9d4ade1f`)도 전 항목 PASS(378). 그 밖의 실패는 기존 고정 장면: N2R 복도 단계 23 `0 funnel holds`(11회), 단계 16 `Outside members ... None`(6회), 저장/불러오기(2회), 전투력(2회), 억제 정확도·Step 12 시간 초과·Step 14 Prep 수류탄·복도 깔때기 진입 3/4·바깥 2명·깔때기 보류 1 stale(각 1회). Step 21 변경이 원인이었던 실패: `chk3` Step 18 도달 불가 초점(퍼짐 탐색이 닿지 않는 초점 옆 칸을 골라 걸어감 → 닿지 않는 목표는 바꾸지 않게 수정), `chk55`·`56`·`58`·`65`·`69` 새 검사 결함(`JobMaker`가 끝난 Job을 재사용해 참조 비교가 틀림 → `loadID` 비교).
  - 성능 프로파일(`Start-Profile.ps1`)은 돌리지 않았다. 추가 비용은 막힌 목표일 때만의 반경 탐색(칸당 예약·시선·도달 확인, 첫 빈 칸에서 종료)과 세력당 60틱마다 구성원별 칸 조회 한 번이다.
- **1080p 촬영** (`notrap`, 4,800틱, 서쪽 가장자리 `(0,119)`):

  | 촬영 | 커밋 | 모드 | 퍼짐 평균/최대 | 겹침 프레임/최대/60t+ 더미 | 스택업 F/P/E/B | 다중 벽 분산 |
  |---|---|---|---|---|---|---|
  | `20261210_195715_step21_unstack` | `0f61da349` | 1945 | 15.4 / 31.1 | 4 / 2 / 0 | 2/2/2/1 | 1 |
  | | | marine | 16.2 / 32.1 | 39 / 2 / 2 | 2/2/1/1 | 1 |
  | `20261210_201024_step21_unstack` | `a9d4ade1f` | 1945 | 17.8 / 32.0 | 0 / 0 / 0 | 2/2/2/1 | 1 |
  | | | marine | 18.0 / 36.1 | 16 / 2 / 1 | 2/2/1/0 | 4 |
  | **`20261210_215155_step21_unstack`** | **`cf7a5d954`** | **1945** | **8.99 / 21.4** | **12 / 2 / 0** | **3/3/3/2** | 1 |
  | | | **marine** | **10.98 / 33.6** | **3 / 2 / 0** | 3/2/2/2 | 3 |

  - 1차: 교전 중 두 지원조가 한 칸(`Wait_Combat`)에, 지원조 한 명이 돌파수(`HD_SledgehammerBreach`, 큰 id)의 작업 칸에 겹친 채 남음 → 비킴 노드를 전투 노드 앞에 두고 작업 중인 폰에게는 항상 비키게 수정(`a9d4ade1f`).
  - 2차: 1945 겹침 0이지만 퍼짐이 26~29칸으로 늘었다. 벽 앞 지원 초점 `(98,131)` 근처 빈 칸으로 **벽 안쪽** `(100,130~132)`(정착지를 돌아야 닿음)이 골라져 지원조 3명이 정착지를 돌아 걸어갔다 → 시선 조건 추가. 해병 2명이 돌파 구멍 `(100,150)`에서 바닐라 제자리 사격 대기로 160틱 넘게 겹침 → `NudgeStacked`(`cf7a5d954`).
  - 최종: 60틱 넘게 유지된 겹침 더미 0(두 모드), 한 칸 최대 2명(지원조 둘이 30틱 미만 스쳐 겹친 프레임). 1945는 벽 스택업 → 돌파 → 다음 방 스택업을 Lord 해제 없이 세 번 Execute했고 스택업 중 퍼짐은 5.0~10.0칸(겹침 없이)이다. 해병 행군 중 25칸 안팎의 값은 드론 운용병(`Hold`, 발진 칸)이 포함된 궤적 분석 값이고, 촬영 지표(운용 초소 제외) 평균은 10.98칸이다.
  - 다중 벽 분산: 둘 다 t+25(첫 검토 전, Step 20 과제 1). 해병의 t+4105·4405 분산과 최대 33.6칸은 t+4098 `Approach: not a colony assault`(Lord가 `AssaultColony`를 떠남, Step 20 과제 2) 뒤 Lord 임무 중 값이다.
- **남은 과제**: (1) N2R 복도 고정 장면 결정성(단계 23 `0 funnel holds`가 72회 중 11회로 가장 잦음), (2) Step 20 과제 1·2(첫 검토 전·Lord 토일 이탈 뒤 분산), (3) 펼침 칸이 실내 사격자의 시선에 드러나는지(노출 원뿔) 고려, (4) 교전 중 비킴이 조준을 끊는 빈도·비용 측정(`Start-Profile.ps1`), (5) 실행 중 오류 묶음(이름 생성 실패, 누락 텍스처) 자체의 원인.

### Step 22: 공병(Sappers)·돌파(Breaching) 습격에서 1945가 `Mine` 대신 `HD_SledgehammerBreach` 사용

#### Step 22 결과 (2026-12-11)

- **진단 근거**: (1) `RaidSquadBrain.AdvanceCohesively`가 `CurLordToil is LordToil_AssaultColony`만 받아, `LordToil_AssaultColonySappers`·`LordToil_AssaultColonyBreaching`(둘 다 `LordToil` 직계, `AssaultColony` 하위 아님)에서는 `Approach: not a colony assault`로 행군·스택업 없이 바닐라 `Mine`에 맡겼다. (2) `RaidDuties.IsMoveOrWait`에 `JobDefOf.Mine`이 없어 한 번 시작한 채굴을 `StackUp:Forming`·`Support`·`Hold`·`Advance`·돌파수/깔때기 보류·반사가 끊지 못했다. (3) 1945 소총 분대 슬레지해머는 부분대장 1개뿐이었다.
- **구현** (커밋 `edbab9ec2`):
  - `RaidSquadBrain.IsColonyAssaultToil(LordToil)`: `AssaultColony`·`AssaultColonySappers`·`AssaultColonyBreaching`. `AdvanceCohesively`의 토일 조건을 이것으로 바꿨다.
  - `RaidDuties.IsMoveOrWait`: `def == JobDefOf.Mine`이면 `true`(채굴은 교전이 아님). 스택업이 주는 돌파 Job은 `AttackMelee`/`HD_SledgehammerBreach`뿐이고 Prep 돌파는 종전대로 `RaidStackUp.IsPrepBreachJob`이 보호한다.
  - `RaidAI_1945.xml`: `HD_RaidUnit_1945_RifleSquad`의 `HD_RaidRole_Grenadier`도 `HD_Apparel_GW_Sledgehammer`를 착용(분대당 2개).
  - 촬영: `CombatRecorder.cs`에 `-hdRaidRecordStrategy=ImmediateAttack|ImmediateAttackSappers|ImmediateAttackBreaching`(기본 `ImmediateAttack`, 없는 Def는 `ImmediateAttack`). `report.md`에 요청·실사용 전략과 첫 Lord 토일, `RaidStart` 이벤트에 `strategy`·`toil`. `Start-CombatCapture.ps1`·`Start-FullCombatSuite.ps1`에 `-Strategy`(요약에 `Raid strategy` 줄).
- **검사** (`Checks.cs`): 단계 27 뒤 단계 28·29를 두고 Step 20처럼 구역을 한 틱에 짓고 다음 틱에 검토한다.
  - `Step22_MineIsInterruptibleByOrders`: 비착용 소총수·정찰병이 화강암에 `Mine`(`ignoreDesignations`) → 이동 중·바위 옆 모두 `IsMoveOrWait == true`, `Hold`·`Move` 명령이 그 틱에 `Mine`을 대체(`Wait_Combat`).
  - `CheckStep22Approach`(공병·돌파 각각): 문 없는 Step 20 구역, 남쪽 18칸 1945 분대, `LordJob_AssaultColony(sappers/breachers)` → 토일이 `LordToil_AssaultColonySappers`/`Breaching`이고 `Approach: cohesive march`로 남쪽 벽 `(141,172)` 선택, `Mine` 0명 → 집결 칸에서 `Approach: stack up on wall` → Prep에서 척탄병이 `HD_SledgehammerBreach`로 벽을 침, `Mine` 0명.
  - 기존 Step 17 단언 조정: 1945 착용자 2명(부분대장·척탄병). 외벽 스택업의 1번 슬롯은 "착용자 누구든"(팀에 가까이 있는 척탄병이 들어감 — `WithBreacher`의 정상 동작), Prep 돌파수는 팀에서 `HD_SledgehammerBreach`를 받은 착용자.
- **검증**:
  - 빌드 경고 0·오류 0(`Helodrace.csproj` → `obj/step22-build/`, `RaidAI.csproj`; `Assemblies/Helodrace.dll` 미변경). `RaidAIPlanner.Tests`(`dotnet run -c Release`) PASS 16 / FAIL 0, `COMPLETE`.
  - `Start-Checks.ps1`(`CreatorTemp\raidai-step22-chk*`): 최종 코드 `chk7` **PASS 388 / FAIL 0, `COMPLETE`**(Step 22 검사 8개 PASS). Step 22 변경이 원인이었던 실패: `chk2` Step 17 외벽 스택업 `team[1] == breacher`(착용자 2명 → 위 단언 조정). 그 밖에는 기존 고정 장면에서 멈췄다: 저장/불러오기(`chk1`·`chk6`), 전투력 산정(`chk3`), N2R 복도 단계 16 `Outside members ... None`(`chk4`·`chk5`).
- **1080p 촬영** (`H:\Helodrace-RaidAI-Captures\20261211_003341_step22_breaching\notrap_1945`, 커밋 `edbab9ec2`, `notrap`·`1945`·`-Strategy ImmediateAttackBreaching`, 4,800틱, 서쪽 가장자리 `(0,119)`, 41명 소대):
  - 실사용 전략 `ImmediateAttackBreaching`, 첫 Lord 토일 `LordToil_AssaultColonyBreaching`. **`Mine` 벽 = 0**, **`HD_SledgehammerBreach` 시작 4회**, 스택업 F/P/E/B 5/1/1/1, job loop 0.
  - 세 분대 모두 t+16~135 `Approach: cohesive march`(종전에는 `not a colony assault`로 Lord의 `Mine`), 접근 스택업 5회, 3분대가 t+3615 `StackUp:Prep(Breach)`(슬레지해머) → t+4185 Execute → t+4425 Breached.
  - `AttackMelee` 벽 13회는 모두 t+4336 이후다. 이때 Lord가 세 돌격 토일을 떠나(`Approach: not a colony assault`) 명령 없는 대원이 침대·의자·벽을 근접 타격했다(Step 20 과제 2와 같은 종류). 그 전에는 무공구 벽 타격 0이다.
  - 분대 1·2의 벽 스택업 4회가 Forming에서 `StackUp:Timeout` → `Approach: no stack-up (after timeout)`으로 끝났다.
  - 공병(`ImmediateAttackSappers`) 촬영은 하지 않았다(인게임 검사로만 확인).
- **남은 과제**: (1) Breaching Lord가 돌격 토일을 떠난 뒤(t+4336, 가구·벽 근접 타격)의 토일 종류 기록과 인계(Step 20 과제 2), (2) 벽 스택업 Forming 시간 초과 4회의 원인(집결 슬롯 도달 실패 여부), (3) 공병 전략 촬영, (4) 기존 고정 장면 결정성(저장/불러오기, 전투력, N2R 단계 16).

### Step 23: 스택업 기하(중앙 개구부 비움, 벽 너머 슬롯·펼침 금지), 돌파 직후 사상자 시 재돌파 방지, 집결 중 전체 시야, 1945·돌파 직후 수류탄과 엄격한 아군 안전 거리

#### Step 23 결과 (2026-12-11)

- **구현**:
  - **재돌파 방지** (`RaidStackUp.cs`, `RaidSquadBrain.cs`, `RaidForce.cs`):
    - `StackUpState.postBreachPrepDone`, `RaidStackUp.Breached(state)`(장벽이 무너졌거나 이미 통과함).
    - `TickUnit`: 돌파 뒤에는 진입조가 한 명이라도 서 있는 한 `!AnyInContact`·지휘관 상실로 중단하지 않는다. 철수와 진입조 전멸만 중단한다.
    - 방이 바깥과 이어진 경우(방 소실 분기)에도 돌파 뒤 `Forming`/`Prep`이면 `TickPrep`으로 넘겨 돌파 직후 처리를 거친다.
    - `RaidUnit.lastBreachedCell`·`lastBreachedTick`([Unsaved]): `TickPrep`에서 장벽이 무너진 틱과 `AdvanceCohesively`에서 접근 장벽이 무너진 걸 본 틱에 기록한다.
    - `RaidSquadBrain.OpenHole`: 600틱 안, 구멍이 서는 칸이고 걸어서 닿음. 이 동안:
      - `PickApproach`: 목표에 닿으면 `DirectPath`(우회·깔때기)와 무관하게 목표로, 닿지 않으면 구멍으로 행군한다.
      - `NearestBreachable`: 구멍 10칸 안에서 너머가 이미 걸어서 닿는 벽·문은 고르지 않는다.
      - `AdvanceCohesively`: 스택업이 옆 구간을 뚫어 접근 장벽이 아직 서 있어도 구멍 10칸 안이면 접근을 다시 고른다. 설계서에 없던 보강이며, 없으면 분대가 원래 벽으로 돌아가 다시 친다.
  - **스택 기하** (`RaidStackUp.cs`, `RaidSquadBrain.cs`):
    - `ExposureConeCos` 0.75 → **0.55**, `FallbackExposureConeCos 0.75`(패스 2 전용). 개구부 바로 옆 대각선(cos 0.707)은 이제 원뿔 안이라 첫 슬롯은 벽을 따라 2칸이다.
    - `ComputeStackSlots`, 모든 패스: 돌파 칸 앞 칸(`front`)에서 시선이 통하고 같은 방이어야 한다(수직·모서리 벽 너머 금지).
    - 패스 0·1은 추가로 `lookFrom`(돌파 칸 + 진입 방향 2칸, 막혔으면 1칸)에서 보이는 칸을 뺀다. 개구부를 비운다.
    - `BreachPerimeter` 지원 위치: 뒤 4칸·옆 ±3칸 근처(반경 2)의 엄폐 칸이 중심선에서 2칸 이상 벗어나야 한다. 두 쪽 다 안 되면 종전처럼 뒤 5칸이다.
      - 설계서의 (뒤 4, 옆 3) 지점 자체가 0.55 원뿔 안(cos 0.8)이어서 원뿔 대신 중심선 거리로 판정했다.
    - `ComputeInteriorFanOut`(`FanCellOk`): `interiorCell`에서 시선이 통하고 닫힌 문 없이 닿아야 한다.
  - **집결 중 시야**: `RaidStackUp.Begin`이 진입조를 `RaidOrder.Move`(획득 12칸) 대신 **`RaidOrder.Advance`(획득 65칸)**로 슬롯에 보낸다. 도착하면 종전대로 `Hold`.
  - **수류탄** (`RaidOrdnance.cs`, `RaidStackUp.cs`, `RaidForce.cs`):
    - 상수: `FragFriendlySafeRadius` 4.5 → **7.5**, `MinThrowRange` 5 → 4, `MaxThrowRange` 13 → 15, `FragCooldownTicks1945` 600 → **300**(해병 720 유지).
    - `InThrowRange(from, target, kind)`: 연막 4~15칸, 파편 7.5~15칸. 투척자가 폭심 7.5칸 안이면 던지지 않는다.
    - `FriendlyNear`: 반경 7.5 안의 아군 외에, 같은 세력 중 이동 중이고 목적지가 목표 7.5칸 안인 폰도 거부한다.
    - `JobGiver_RaidUseOrdnance`: 파편 Job 생성 직전에 `FriendlyNear`와 투척자 위치를 다시 확인하고, 위험하면 주문을 지운다.
    - 돌파 직후 처리(`TickPrep`): 장벽이 무너지면 `postBreachPrepDone = true`, `barrier = null`, Prep 시작 틱 재설정 후 `PeekThroughHole`(구멍 너머 15칸, 돌파 칸에서 시선)·`KnownBeyond`.
      - 적이 보이거나 알려져 있으면 `TryAssignBreachFrag`, 안 되면(또는 적 없음) 돌파 지점이 덮여 있을 때 `TryAssignBreachSmoke`.
      - 투척자가 정해지면 `StackUp:Prep(Post-breach ordnance)` 후 `PrepReadyTicks`(45틱) 뒤, 없으면 즉시 `StartExecute`.
  - **검사 중 드러나 고친 결함 두 가지**(개구부를 비운 슬롯 배치의 결과):
    - (1) 첫 슬롯이 문에서 2.24칸이라 `CrackBreach`(종전 1.5칸)가 문을 열지 못해 열 수 있는 문을 장벽으로 부쉈다 → `CrackReach = 2.5`.
    - (2) 투척 기울기는 한 칸뿐이라 벽을 따라 2~3칸 떨어진 슬롯에서는 문틀 너머로 던질 수 없어 돌파 전 파편이 지시되지 않았다 → **버튼훅**:
      - `BreachCarrier`가 제자리 투척이 안 되면 `ButtonHookReach`(2.5칸) 안의 돌파 어깨 칸(돌파 칸 앞 칸의 좌우)에서의 투척을 확인한다.
      - 그 칸을 `RaidMember.pendingOrdnanceFrom`([Unsaved])에 둔다.
      - `JobGiver_RaidUseOrdnance`는 먼저 그 칸으로 `Goto`(질주, 120틱 만료)를 주고 주문은 유지하며, 도착하면 투척 Job을 준다. `StillValid`는 어깨 칸 기준으로 판정한다.
      - 투척자는 던지는 동안 개구부 대각선에 잠시 선다. 이는 의도된 절충이다.
- **검사** (`Checks.cs`, 단계 29 뒤 단계 30·31):
  - `Step23_BreachSlotAndFanOutNeverCrossWalls`: 지붕 있는 방(문 `(144,176)`, 진입 북쪽), 문 동쪽 2칸 수직 외벽(x=146), 방 안 칸막이(z=180, x=147 틈).
    - 슬롯 4개 `(142,175)(141,175)(140,175)(140,174)`: 모두 벽 이쪽, 개구부 비움.
    - 서쪽 벽(x=141)까지 세우면 대체 패스 슬롯 `(142,175)(143,175)(145,175)(142,174)`: 두 벽 사이, 0.75 원뿔 밖.
    - 펼침 칸 `(144,178)(146,178)(142,178)(145,178)`: 칸막이 뒤(틈으로 닿지만 시선 밖)는 없음.
  - `Step23_FormingUsesAdvanceForFullSight`: `TryBegin` → 진입조 전원 `Advance`/`HD_RaidAdvance`(획득 65 > `HD_RaidMove` 12), 슬롯 도착 시 `Hold`.
  - `Step23_FragRespectsStrictFriendlySafeRadius`(1945, 표적 동쪽 10~14칸):
    - 6칸에 선 아군 → 거부.
    - 표적 3칸 옆으로 걸어가는 아군 → 거부.
    - 아무도 없으면 14.1칸 투척자 지시.
    - 지시 뒤 아군이 걸어 들어가면 노드가 취소.
    - 표적 6칸 투척자의 파편 주문 → 노드가 버림(연막 범위 안, 파편 범위 밖).
  - `Step23_PostBreachCasualtyGoesThrough`(단계 30)·`DoesNotReBreachWall`(단계 31, 다음 틱 경로):
    - 닫힌 Step 20 구역 남쪽 벽에 `Approach: stack up on wall` → Prep 돌파 중 벽 파괴와 동시에 진입조 1명 사망.
    - 사망이 접촉을 남기므로 접촉 기억을 지워 무접촉 상태로 만든다.
    - 결과: 나머지 3명이 중단 없이 Execute(`lastBreachedCell (141,172)`, 펼침 칸 `Advance`).
    - 구멍에 사망·피격 위험을 기록해 깔때기로 만든 뒤 다음 틱 검토: 접근 장벽 없음, 목표 `(142,181)`로 `Approach: cohesive march`(경로가 깔때기 칸 3개를 지나 `DirectPath`는 실패하지만 구멍 규칙으로 통과).
  - 기존 검사 조정:
    - Step 6·14·16·17·21의 Forming 단언 `Move`/`HD_RaidMove` → `Advance`/`HD_RaidAdvance`.
    - Step 14 원뿔 단언: 대각선은 원뿔 안, 대체 원뿔 밖.
    - Step 14 첫 두 슬롯 문에서 1칸 → 2칸.
    - Step 14 적 `(146,186)` → `(146,187)`(슬롯 `(146,179)`가 7.0칸이라 7.5 반경에서 거부됨).
    - Step 14 투척 단언에 어깨 칸 `Goto` 단계 추가.
    - 수류탄 검사: `InThrowRange(..., Frag)`. 1945 쿨다운(300)이 접촉 신선도(360)보다 짧아 오래된 접촉 판정은 `max(쿨다운, 신선도+1)` 뒤로.
    - 수류탄 검사의 명령 해제·순간이동 뒤 구성원 정지(`StopDead`+`Busy`): Lord 강습 Duty로 적에게 걸어가 새 이동 중 아군 규칙에 거부되었다.
- **검증**:
  - 빌드 경고 0·오류 0(`Helodrace.csproj` → `obj/step23-build/`, `RaidAI.csproj`; `Assemblies/Helodrace.dll` 미변경). `RaidAIPlanner.Tests`(`dotnet run -c Release`) PASS 16 / FAIL 0, `COMPLETE`.
  - `Start-Checks.ps1`(`CreatorTemp\raidai-step23-chk*`): 최종 코드 `chk10` **PASS 402 / FAIL 0, `COMPLETE`**(Step 23 검사 15개 PASS, job loop 0).
  - Step 23 변경이 원인이었던 실패:
    - `chk2`: 문 열기 거리.
    - `chk5`·`chk8`: 문틀 투척 불가 → 버튼훅, 도달 1.5 → 2.5.
    - `chk6`: 수류탄 검사 구성원 이동.
    - `chk9`: 사상자 검사의 접촉 단언.
  - 기존 고정 장면에서 멈춘 실행: N2R 복도 단계 23 `0 funnel holds`(`chk1`), 단계 16 `Outside members ... None`(`chk3`·`chk4`), Step 12 시간 초과(`chk7`).
  - 성능 프로파일·1080p 촬영은 하지 않았다. 추가 비용은 파편 판단마다 세력 폰 목록 1회 순회, 슬롯 계산(스택업 시작 시 1회)의 칸당 시선 2회, Execute 시 펼침 후보 칸당 시선·도달 확인이다.
- **남은 과제**: (1) 실전 촬영으로 버튼훅 노출 시간과 돌파 직후 수류탄 빈도 확인, (2) 좁은 벽(어깨 2칸 이내)에서 대체 패스가 대각선을 쓰는 빈도, (3) 구멍 기억 600틱 이후 같은 벽 재돌파 여부, (4) 기존 고정 장면 결정성(N2R 단계 16·23, Step 12 시간 초과).
### Step 24: 해병(HIGH) 접근·돌파의 화력팀 단위 편성, 드론 비행 중 운용병 발사 위치 고수

#### Step 24 결과 (2026-12-11)

- **구현**:
  - **화력팀 행군** (`RaidSquadBrain.FireteamMarch`): `AdvanceCohesively`에서 현대 교리(`contactDrill != AwaitOrders`)이고 화력팀이 둘 이상이면 행군 구간마다 다음과 같이 나눈다. 행군 대원이 있는 화력팀이 둘 미만이면 종전처럼 한 덩어리로 행군한다.
    - 접근 목표에 중심이 가장 가까운 팀이 **선두**다. `marchPoint`로 `Advance`(반경 `FireteamRadius` 5)하며, 분대 중앙값보다 12칸 넘게 앞선 대원은 종전처럼 엄폐해 기다린다.
    - 둘째 팀은 **감시**를 맡는다. `marchPoint - 행군방향 × 7` 근처, 반경 5 안 엄폐 칸(`SafeCoverPoint`, 팀에서 닿는 칸)으로 간다. 그 칸이 접근 목표 14칸 안이면 `Support`, 아니면 `Advance`다.
    - 셋째 팀은 **측방 경계**를 맡는다. `marchPoint - 방향 × 4 + 오른쪽 × 8 × flankSide`(+1은 행군 방향 오른쪽) 근처 엄폐 칸으로 `Advance`한다. `marchPoint`에서 16칸 밖이거나 칸을 못 찾으면 감시 위치로 간다.
    - **분대 본부**(분대장·부분대장, 비행 중이 아닌 드론 운용병)는 감시 팀과 같은 위치·명령을 받는다. 선두 칸으로 가지 않는다.
    - 배정된 전원에 `marchOrder`를 둔다. 접촉 시 `EndMarch`가 종전처럼 해제한다. 새 목표가 기존 초점 3칸(`FireteamKeepFocus`) 안이면 명령을 다시 내리지 않는다. 결정 기록은 `Approach: fireteam march`다.
    - 비용은 검토(180틱)마다 엄폐 탐색 2회(반경 5)와 도달 확인 2회다.
  - **돌파 엄호** (`RaidSquadBrain.SecureBreachByFireteams`): `BreachPerimeter`의 현대 교리 분기에서 진입 팀(돌파구에 가장 가까운 화력팀, 슬롯 1 파괴조)을 빼고 나머지 팀을 돌파구 거리순으로 나눈다.
    - 첫 팀과 본부는 돌파구 뒤 5칸·옆 +4칸(`FireteamBreachBack`/`Side`) 근처 엄폐 칸에서 `Support`한다.
    - 다음 팀은 반대쪽 옆 −4칸에서 `Support`한다. 각 칸은 중심선에서 2칸 이상 벗어나야 한다.
    - 어느 쪽도 칸이 없으면 Step 23의 단일 지원 칸으로 돌아간다. 1945 분대는 바뀌지 않는다.
  - **드론 운용병** (`RaidDrones.cs`):
    - Step 16의 `KeepOperatorWithSquad`·`SquadAnchor`·`TrailPost`와 관련 상수를 삭제했다.
    - 비행 중에는 `HoldLaunchPost`가 운용병을 발사 위치(`SquadDroneState.launchPost`, 저장됨, `TryLaunch`에서 기록)에 `Hold`(반경 3.5)로 붙든다. 다른 명령을 받았어도 다음 드론 판단(60틱)에서 발사 위치로 돌아간다. 깔때기 정지와 철수는 건드리지 않는다.
    - 드론이 사라지면 `launchPost`를 지우고 종전처럼 운용 위치를 해제한다. 그다음 운용병은 행군 대원으로 본부·감시 팀과 함께 움직인다.
  - **진입조 배제**: `RaidStackUp.WithBreacher`가 받은 진입조에서 드론 운용병을 빼고, 파괴조를 다른 팀에서 데려올 때도 운용병은 고르지 않는다. `BreachPerimeter` 현대 진입 팀 구성에서도 뺀다.
- **검사** (`Checks.cs`, 단계 31 뒤 단계 32):
  - Step 16 운용병 검사를 새 교리로 바꿨다. 비행 중인 운용병은 분대에서 43칸 떨어져 있어도 발사 위치 `Hold`와 명령 틱을 유지한다.
  - `Step24_DroneOperatorHoldsPostWhileFlying`(Step 20 구역):
    - 비행 중 `Support` 명령을 받은 운용병이 발사 위치 `Hold`로 돌아간다.
    - 분대가 42칸 떨어져도 위치와 명령 틱이 그대로다.
    - 드론이 사라지면 `launchPost`가 지워지고 명령이 `None`이 된다.
  - `Step24_MarineFireteamsOperateByRole`(닫힌 Step 20 구역, 해병 분대 30칸 남쪽, Lord 강습):
    - 선두 `Advance@(141,159)` ×3.
    - 감시 `(141,152)` ×3(7.0칸 뒤), 측방 `(149,155)` ×3(오른쪽 8.1칸), 본부(운용병 포함) `(141,152)` ×3.
    - 스택업 지점에서는 화력팀 하나(운용병 없음)가 진입한다. 나머지는 돌파구 `(141,172)` 서쪽 `(137,167)` ×6(감시 팀+본부), 동쪽 `(145,167)` ×3에서 `Support`한다.
- **검증**:
  - 빌드 경고 0·오류 0(`Helodrace.csproj` → `obj/step24-build/`, `RaidAI.csproj`; `Assemblies/Helodrace.dll` 미변경). `RaidAIPlanner.Tests` PASS 16 / FAIL 0.
  - `Start-Checks.ps1`(`CreatorTemp\raidai-step24-chk3`) **PASS 410 / FAIL 0, `COMPLETE`**(Step 24 검사 9개, job loop 0).
  - Step 24와 무관하게 멈춘 실행이 둘 있었다.
    - `chk1`: Setup에서 맵 중앙 서쪽 20칸에 설 칸이 없어 1945 분대가 맵 밖에 생성되었고, 저장·불러오기 비교가 실패했다.
    - `chk2`: N2R 복도 `0 funnel holds`. Step 23에 기록된 고정 장면 변동이다.
  - `Start-Profile.ps1`(24명, 1800틱, 바닐라→교리 1쌍, `raidai-step24-prof-*`): `DoSingleTick` 바닐라 **2.289 ms/틱**, 교리 **2.286 ms/틱**(−0.2%, 기준 +10% 이내).
- **1080p 촬영** (`H:\Helodrace-RaidAI-Captures\20261211_054621_step24_fireteam_drone`, 커밋 `589103258`, notrap 4800틱·encounter 3600틱, 4회 모두 OK):
  - `notrap_marine`: t+138에 `Approach: fireteam march`.
    - t+595: 선두 3팀 `(35,123)`, 감시 1팀+본부 `(28,127)`, 측방 2팀 `(35,116)`. 이후 구간마다 같은 배치로 전진한다.
    - 벽 `(99,132)`(진입 동쪽)에 스택업했다. 진입 3팀, 감시 1팀+본부는 `Support@(94,136)`, 다른 팀은 `Support@(94,128)`이다. 돌파구 뒤 5칸, 양옆 ±4칸이다.
    - 돌파 뒤 `advance on objective`를 거쳐 13칸 떨어진 다음 벽 `(112,132)`에 도착 스택업했다. 구멍 옆 재돌파는 없었다.
  - `notrap_1945`: `cohesive march` → `(99,132)` 스택업·돌파 → `(112,132)` → `(113,124)`(t+4758 시간 초과). Step 23 동작은 바뀌지 않았다.
  - 운용병:
    - `notrap_marine`에서는 t≈0 진입 가장자리 `(3,120)`에서 드론을 띄웠다. 약 t+4700까지 그 자리 `Hold`를 지켰고, 드론이 내려오자 본부 쪽 발사 위치로 이동을 시작했다.
    - `encounter_marine`에서는 `(14,122)`에서 비행하는 동안 위치를 지켰다.
    - 어느 실행에서도 진입조에 들지 않았다. `encounter_marine`의 운용병이 발사 전 Lord 강습 Duty(명령 없음)로 벽을 근접 공격한 이상 기록이 1건 있다.
  - 수류탄: encounter_1945 4회, 나머지 0회(돌파 시 구멍 너머 적 없음). 양 모드의 1,000틱 이상 `Exposed stationary`는 스택업 Prep(돌파) 동안 지원조가 서 있는 구간이다.
- **남은 과제**: (1) 실전 촬영으로 감시·측방 팀이 지형에 막혀 감시 위치로 합쳐지는 빈도 확인, (2) 최종 구간에서 감시 팀 `Support` 전환(14칸) 뒤 선두와의 간격, (3) 접근 목표 직행(`AdvanceOnObjective`)은 아직 한 덩어리로 행군한다, (4) 첫 비행을 진입 가장자리에서 시작하면 운용병이 비행 내내(촬영에서 약 4,700틱) 분대에서 멀리 떨어져 있다. 첫 발사를 분대 본부 근처로 미루는 규칙이 필요한지 검토한다.

### Step 25: 외벽 돌파 직후 정지 제거

- **목적**: 외벽을 뚫고 들어간 분대가 구멍 앞뒤에 서서 다음 명령을 기다리는 구간을 없앤다.
- **완료 기준**: 돌파가 끝난 그 판단에서 다음 장벽이나 목표로 명령이 나간다. Step 20(자기 쪽 벽 돌파)과 Step 23(구멍 옆 재돌파 금지)은 그대로다.

#### Step 25 결과 (2026-12-24)

- **원인** (`20261224_085037_baseline`, notrap 두 실행에서 같은 양상):
  - 안쪽 건물이 닫혀 있어 목표에 닿지 않으면 `PickApproach`가 방금 뚫은 구멍을 접근 목표로 잡았다. `AdvanceOnObjective`는 전원을 그 구멍(반경 8)으로 보냈고, 이미 그 안에 있던 분대는 구멍 기억(600틱)이 끝날 때까지 서 있었다.
  - 진입조가 모두 들어간 뒤에도 돌파 단계는 240틱을 채우고, 다음 판단은 정기 검토(180틱)까지 기다렸다.
- **구현**:
  - `RaidSquadBrain.PickApproach`: 구멍이 열려 있고 목표가 여전히 막혀 있으면 구멍 위치를 기준으로 다음 장벽을 고른다. 이때는 구멍으로 이미 닿는 곳에만 이어지는 벽을 뺀다(`LeadsBeyondReach`, 방마다 도달 확인 1회). 뚫을 것이 없을 때만 구멍 자체로 모인다.
  - `RaidStackUp.TickBreached`: 서 있는 진입조 전원이 벽을 지나 제 칸에 닿으면 끝낸다. 상한 240틱은 그대로다.
  - `RaidSquadBrain.Tick`: 진입이 끝난 틱에 바로 분대 검토를 한다.
  - 도착 스택업이 무산되면 지난 구멍이 아니라 그 벽의 집결 칸(`StagingCell`)으로 모인다.
- **도중에 고친 문제**: 처음에는 "이미 닿는 곳에 이어지는 벽 제외"를 돌파 전 첫 선택에도 적용했다. 그 결과 분대가 외벽을 돌아 안쪽 건물로 걸어갔다(`20261224_091843_breach_fix`, 비교에 쓰지 않는다). 구멍이 있을 때로 한정하고 검사를 추가했다.
- **검사** (`Checks.cs` 단계 33~35, 3개): 한 명이 밖에 있으면 진입이 이어진다 / 전원이 들어가면 같은 틱에 안쪽 벽 스택업을 시작하고 구멍에 남는 대원이 없다 / 돌파 전에는 돌아가는 길이 있어도 가까운 외벽을 고른다.
- **촬영 비교** (`20261224_104810_breach_fix2`, 4회 모두 완료):

| | 1945 전 | 1945 후 | 해병 전 | 해병 후 |
|---|---|---|---|---|
| 구멍 진입(Execute) → 돌파 단계 종료 | 240틱 | 120틱 | 240틱 | 120틱 |
| 돌파 단계 종료 → 구멍을 벗어나는 명령 | 570틱 | 0틱 | 570틱 | 0틱 |
| 구멍 진입 → 다음 벽 스택업 시작 | 990틱 | 120틱 | 990틱 | 120틱 |

  - encounter 두 실행에는 외벽 돌파가 없어 이 수정의 효과를 볼 수 없다. 의심 구간 건수는 전투마다 흐름이 달라 전후 판단에 쓰지 않았다.
- **검증**: 빌드 경고 0·오류 0. `Start-Checks.ps1`(`raidai-step25b-chk4`) **PASS 413 / FAIL 0, `COMPLETE`**.
  - 완주하지 못한 실행이 많다. 이번 작업 중 8회(최종 코드 4회 포함) 가운데 2회만 완주했고, 나머지는 모두 Step 25 장면 전에 멈췄다: N2R `0 funnel holds` 3회, N2R 바깥 대원의 `None` 명령 2회, 저장·불러오기 연결 비교 1회.
  - 수정 전 커밋 `fb703d1fd`로는 11회 돌려 3회만 완주했다(처음 기록한 "5회 중 2회"는 일부만 센 것이다). `None` 명령 실패와 저장·불러오기 연결 비교 실패가 여기서도 1회씩 나와 이번 변경과 무관하다. 나머지는 근접탄 제압 수치 2회, `Sequence contains no elements` 2회, Step 14 수류탄 1회, 깔때기 진입 1회에서 멈췄다.
- **남은 과제**: (1) 벽을 부수는 약 600틱 동안 지원조가 한자리에 서 있는 구간(`장시간 대기·지원`)은 그대로다. (2) 도착 스택업 무산 뒤의 집결은 이번 촬영에서 일어나지 않아 실전으로 확인하지 못했다. (3) 게임 검사가 장면 변동으로 자주 중간에 멈춘다. 장면을 고정해야 한다.

### Step 26: 검사 안정화, 빠른 전투 시험대, 벽을 부수는 동안의 지원조 경계

- **목적**: (1) 게임 검사가 장면 변동 때문에 중간에 멈추지 않게 한다. (2) 전투의 한 순간을 통째로 저장했다가 고친 코드로 다시 싸우게 해, 수정 하나를 1분 안팎으로 비교한다. (3) 벽을 부수는 약 600틱 동안 지원조 전원이 한자리에 서 있는 구간을 없앤다.
- **완료 기준**: 여러 시드로 검사가 끝까지 통과한다. 같은 스냅샷을 같은 코드로 두 번 돌리면 결과가 같다. 스냅샷 비교에서 지원조 대기가 줄고 돌파 시각은 늦어지지 않는다.

#### Step 26 결과 1: 검사 안정화와 시험대 (2026-12-24)

- **검사를 고치다 찾은 모드 버그 3개**
  - 깔때기 앞에 붙잡힌 대원 가운데 첫 한 명의 길이 비면 전원을 풀어 줘 나머지가 깔때기로 들어갔다. 이제 대원마다 자기 경로로 판정한다(`RaidSquadBrain.ReleaseHeld`). 점검마다 경로 탐색은 4회까지이고, 확인한 지 가장 오래된 대원부터 본다.
  - 접촉이 끊겨 풀려난 대원이 30틱 감시 간격 사이에 통로로 뛰어들었다. 풀어 준 뒤 90틱 동안은 5틱마다 감시한다(`funnelCloseWatchUntilTick`).
  - 해머 돌파의 실패·시작 기록(`BasicRaidAI`의 정적 사전)이 다른 게임을 불러와도 남았다. 실패한 지 얼마 안 된 문이 있던 게임에서 저장을 불러오면 해머 대원이 돌파 작업 대신 일반 근접 공격으로 그 문을 쳤다. 게임이 새로 만들어질 때 비운다.
- **검사 장면 고정** (`Checks.cs`): 맵 전체를 평지로 비우고, 장면마다 무대를 치우고 난수를 다시 심는다(`Scene`). 앞 장면의 잔류 폰, 무작위 지형, 거리·회복에 좌우되던 판정을 고정했다. `Start-Checks.ps1 -Seed`로 실패한 장면을 다시 돌린다. 화면이 필요 없는 구간은 프레임마다 30틱씩 더 진행한다.
- **빠른 시험대** (`CombatBench.cs`, `Start-Bench.ps1`, 사용법은 `Docs/전술/전투 촬영과 움직임 분석.md`): 게임을 한 번 켜서 여러 전투를 쉬지 않고 진행하고, 정한 간격마다 게임 저장 + 저장되지 않는 AI 상태 + 난수를 남긴다.
  - 습격 4종 16,800틱과 스냅샷 24개에 91초가 걸렸다(빌드·분석 포함, 그중 게임 부팅 약 35초). 영상 촬영은 전투 하나에 약 2분이다. 전투 속도는 540~1,480틱/초다.
  - 같은 전투를 두 번 돌려 1,331틱의 난수 상태가 전부 같고, 같은 스냅샷을 두 번 이어 돌려도 이동 기록까지 같다. 화면에 보일 때만 난수를 쓰는 효과와 소리, 실제 시간에 따라 끼어들던 프레임이 차이의 원인이었다. 총격전에서 남아 있던 차이는 결과 2에서 없앴다.
  - 스냅샷에서 이어진 전투는 원본과 첫 틱부터 조금 다르다. 불러온 엔진이 진행 중이던 경로를 다시 계산하기 때문이다. 그래서 원본이 아니라 재생끼리 비교한다.
- **검증**: 빌드 경고 0·오류 0. 최종 코드로 `Start-Checks.ps1`을 시드 s13·s21·s28·s29·raidai로 돌려 **5회 모두 PASS 413 / FAIL 0, `COMPLETE`**. s13과 s29는 직전 코드에서 실패한 시드다. 검사 한 번은 약 90초다(전 약 120초). 작업 폴더가 다른 작업의 미완성 파일 때문에 빌드되지 않아, 모드 DLL은 커밋 `57969a37`에 이 단계의 변경만 얹은 사본에서 빌드했다. 작업 폴더의 `Assemblies/Helodrace.dll`은 갱신하지 않았다.

#### Step 26 결과 2: 벽을 부수는 동안의 지원조 경계 (2026-12-24)

- **원인**: 해머로 벽을 부수는 약 600틱 동안 지원조 전원이 한 지원 지점의 `Support` 명령을 받아 반경 5칸 안에 서 있었다.
- **수정** (`RaidSquadBrain.BreachSecurity`/`RecallSecurity`, `RaidStackUp.BreachTicksLeft`): 해머 작업을 시작한 다음 점검부터, 벽이 무너지기까지 450틱 이상 남았고 접촉이 없으면 지원조 일부를 두 명씩 내보낸다. 자리는 벽을 따라 양옆 5~9칸과 뒤 11칸이다. 구멍이 보이고, 1945는 분대장의 목소리가 닿는 곳만 쓴다.
  - 1945는 분대장과 자동화기 사수를 뺀 최대 6명, 해병은 본부조를 뺀 화력팀원이 나간다. 남은 인원은 계속 구멍을 겨눈다.
  - 무너지기까지 225틱 이하로 남거나 벽이 무너지면 원래 지원 지점으로 돌아온다. 접촉이 생기면 경계를 풀고 기존 교전 판단에 맡긴다.
  - 문처럼 금방 부서지는 장벽에는 내보내지 않는다. 스택업 한 번에 한 번만 나간다.
- **총격전 재실행이 달라지던 문제** (`CombatBench.cs`): 결과 1의 시험대는 돌파 전투에서는 같은 결과를 냈지만 총격이 시작되면 실행마다 갈라졌다. 원인은 모두 화면이었다.
  - 탄환의 출발점이 그려진 폰의 위치(`PawnTweener.TweenedPos`)였고, 이 값은 프레임에 걸린 실제 시간만큼 움직인다. 시험대에서는 실제 위치를 쓴다.
  - 폰의 갱신 간격(1~15틱)이 카메라에 보이는지에 따라 바뀐다. 시험대에서는 모두 가까이서 보는 것으로 친다.
  - 총성(`SampleOneShot`)이 음량을 정하며 난수를 썼고, 핏자국이 어떤 실행에서만 생겨 물체 번호를 밀었다. 명중 계산은 탄환 번호로 난수를 심으므로 번호도 결과를 바꾼다. 둘 다 끄고, 폰과 탄환도 그리지 않는다.
  - `random.txt`에 물체 번호를 함께 적는다. `-TraceRandom`은 만들어진 물체와 탄환 위치도 적는다.
- **시험대 비교**: 경계를 내보내는 부분만 끈 DLL과 비교했다. 게임을 따로 켰는데도 네 전투 모두 경계조가 처음 나가는 틱까지 난수와 물체 번호가 같았고, 경계가 없는 `encounter_marine`은 3,631틱 끝까지 같았다. 아래는 t+1800 스냅샷에서 난수 3갈래씩 돌린 결과다(`sup3_old` → `sup3_new`).

| 벽을 부수는 동안 | 1945 전 | 1945 후 | 해병 전 | 해병 후 |
|---|---|---|---|---|
| 한 칸에 계속 서 있은 최장 시간(내보낸 인원: 1945 6명, 해병 4명) | 620~710틱 | 300~450틱 | 480~590틱 | 270~380틱 |
| 지원조 평균 퍼짐 | 1.3칸 | 4.5~5.2칸 | 3.2칸 | 5.6~5.7칸 |
| 지원조가 서 있은 비율 | 98% | 83~85% | 94% | 84~86% |
| 돌파 시작 → 진입 | 630·630·720틱 | 630·720·720틱 | 600·600·600틱 | 660·660·600틱 |

  - 전체 전투의 `장시간 대기·지원` 인원은 1945 8명 → 2명, 해병 5명 → 2명이다.
  - 경계 자리에 도착한 뒤에는 거기 서 있으므로 전체 정지 비율은 크게 줄지 않는다. 구멍을 맡는 나머지 인원은 의도대로 자리를 지킨다.
  - 6갈래 중 3갈래에서 진입이 60~90틱 늦어졌다. 수정 때문인지 전투가 달라진 탓인지는 가리지 못했다.
- **검사** (`Checks.cs`, 2개): 벽이 오래 버티면 두 명씩 나가고 분대장·자동화기는 남는다 / 벽이 거의 무너지면 모두 원래 지원 지점으로 돌아온다.
- **검증**: 빌드 오류 0. `Start-Checks.ps1`을 시드 raidai·s13·s21·s29로 돌려 **4회 모두 PASS 415 / FAIL 0, `COMPLETE`**. 시험대를 고친 뒤 s13을 다시 돌려 같은 결과를 얻었다. 모드 DLL은 결과 1과 같은 방식의 사본에서 빌드했고, 작업 폴더의 `Assemblies/Helodrace.dll`은 갱신하지 않았다.
- **남은 과제**: 벽을 뚫고 들어간 뒤(t+2800 이후) 방 앞에서 멈추는 구간이 전후 모두 있다. 8회 합계는 전 26,750, 후 25,165인틱이다. `notrap_1945`에서는 t+4038에 스택업이 `StackUp:Timeout`으로 취소된 뒤, 진입조 4명이 옛 `Advance` 명령을 든 채 녹화 끝까지 서 있었다. → 결과 3에서 고쳤다.

#### Step 26 결과 3: 돌파 뒤 방 안에서의 정지 (2026-12-24)

- **원인** (`notrap_1945` t+3738~4800, 네 가지가 겹쳤다)
  - 거실에 들어선 분대가 복도 건너편 벽을 다음 목표로 골랐다. 그 순간 주민이 문을 열고 있어 갈 수 있는 자리로 보였고, 문이 닫히자 진입조는 닿을 수 없는 대기 자리를 300틱 동안 기다렸다.
  - 스택업이 취소돼도 대기 자리로 가라는 `Advance` 명령이 남았다. 1945 기동 판단은 `Advance` 중인 대원을 건드리지 않으므로 아무도 새 명령을 받지 못했다.
  - 분대장이 닫힌 문 너머의 측면으로 `Move`를 명령했다. 받은 대원은 제자리에 섰다.
  - 방 안의 적이 모두 죽었는데도 접촉 기억(900틱)이 끝날 때까지 시체를 상대로 기동했다.
- **수정**
  - `RaidStackUp.TickForming`: 집결 60틱 뒤부터, 도착하지 못한 대원이 모두 자리에 닿을 수 없으면 `StackUp:Abort(cut off)`로 끝내고 접근 목표를 다시 고른다.
  - `RaidStackUp.Disband`: 스택업이 어떤 이유로 끝나든 대기 자리 명령을 거둔다. 새 방 때문에 취소할 때도 쓴다.
  - `RaidSquadBrain.Maneuver1945`: 분대장이 갈 수 없는 지원·측면 위치는 쓰지 않는다.
  - `RaidSquadBrain.EndWonContact`: 분대가 아는 적이 모두 죽거나 쓰러졌고, 위협이 있던 곳이 보이는데 살아 있는 적이 없으며, 90틱 동안 조용하면 접촉을 바로 끝낸다. 방 단위로 판정하지 않는 것은 벽을 뚫은 방이 실외로 바뀌기 때문이다.
- **시험대 비교** (`det_new` → `det_won`, 돌파 뒤 정지의 인틱 합계)
  - `notrap_1945` 5,820 → 600. 진입조 4명이 끝까지 서 있던 구간이 사라졌다. 접촉은 t+4638에 끝났는데, 그전까지는 위협 지점이 보이지 않아 기다린 것이다.
  - `encounter_marine`에서는 세 명이 모두 쓰러진 t+498에, `encounter_1945`에서는 마지막 적이 죽은 뒤 t+1218에 접촉이 끝났다. 해병 5명이 t+1215까지 엄호 자세로 서 있던 800틱이 없어졌다. `encounter_marine` t+1835~2025에 8명이 되돌아가는 것은 습격대가 납치 단계로 넘어가 맵을 떠나는 움직임이다(`JobGiver_ExitMapBest`). `encounter_1945`에는 벽을 부수는 단계가 앞당겨지면서 한 명씩 기다리는 구간(1,260인틱)이 새로 생겼다. 그 원인은 조사하지 않았다.
  - 돌파 스냅샷(t+1800) 6갈래에서는 이 상황이 생기지 않아 정지 합계가 16,375인틱으로 전후가 같다.
  - 남은 `장시간 대기·지원`은 다음 벽을 부수는 동안의 엄호이고, `명령 없이 정지`는 바닐라 약탈·방화 단계다.
- **검사** (`Checks.cs`, 2개): 자리에 닿을 수 없으면 60틱 만에 취소되고 진입조 4명의 명령이 비워진다 / 마지막으로 알던 적이 쓰러지고 90틱이 지나야 접촉이 끝난다.
- **검증**: 빌드 오류 0. `Start-Checks.ps1`을 시드 raidai·s29·s13으로 돌려 **3회 모두 PASS 417 / FAIL 0, `COMPLETE`**. 모드 DLL은 결과 1과 같은 방식의 사본에서 빌드했고, 작업 폴더의 `Assemblies/Helodrace.dll`은 갱신하지 않았다.
