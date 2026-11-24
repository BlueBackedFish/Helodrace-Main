# 무법자 패거리 상단 피습

2026-11-18. 상단 피습과 별개인 사건 `HD_OutlawCaravanAmbush`('무법자 매복')로 서부극 차림의 헤로드 무법자 4~5명이 플레이어 캐러밴을 습격한다. 바닐라 상단 피습(`Ambush`)은 건드리지 않아 해적 무리는 그대로 나온다. 무법자는 새 팩션이 아니라 기존 LOW 팩션(`HD_HelodCivilLowFaction`, 헤로드 상업 연합) 소속이며, LOW와의 관계를 바꾸지 않고 폰 단위로만 플레이어와 싸운다.

## 사건 (`Defs/WildWest/OutlawGang_WildWest.xml`)

- `IncidentDef HD_OutlawCaravanAmbush`: `ThreatBig`, 대상 `Caravan`·`Map_TempIncident`, `IncidentWorker_OutlawCaravanAmbush`(`IncidentWorker_Ambush` 파생). 발생 간격(`mtbDaysByBiome`)은 바닐라 상단 피습의 약 4.5배(온대림 90일, 사막 90일, 해빙 270일 등), 재발생 최소 3일.
- 발생 조건: 위협 점수가 `HD_OutlawGang.pointsRange`(200~1200) 안이고 LOW 팩션이 있고 패배하지 않았을 때. 무리가 4~5명으로 고정이라 점수가 높은 습격은 바닐라 사건에 맡긴다. LOW 우호도는 판정에 쓰지 않는다.
- `GeneratePawns`: 무법자를 LOW 소속으로 만들고 `parms.faction`을 LOW로 둔다. `CreateLordJob`은 LOW의 `LordJob_AssaultColony`. 편지 제목·본문은 사건 정의의 `letterLabel`·`letterText`(번역: `DefInjected/IncidentDef/OutlawGang_WildWest.xml`)다. 본문은 무리의 정체(LOW에서 내쳐진 헤로드 떠돌이)와 우호도 규칙(싸우는 동안은 무관, 도주 중 공격은 조금 감소)을 적는다. 2026-11-24 임시 문장을 교체했다.

퀘스트 장소 매복(`SignalAction_Ambush`), 정착지 습격, 해적 캠프, 짐승 매복, 물건 요구(`CaravanDemand`)는 건드리지 않는다.

## 적대와 우호도

'싸우는 무법자' = 무법자 PawnKind, 플레이어 소속·포로·노예가 아님, 도주 중이 아님. 도주는 `PanicFlee` 정신 상태 또는 Lord의 현재 단계가 `LordToil_PanicFlee`·`LordToil_ExitMap`(파생 포함)인 경우다.

- `GenHostility.HostileTo(Thing, Thing)`: 싸우는 무법자와 플레이어 소속 대상은 서로 적대.
- `GenHostility.HostileTo(Thing, Faction)`: 싸우는 무법자는 플레이어 팩션에 적대. 반대 방향(플레이어 폰 → LOW 팩션)은 바꾸지 않아 일반 LOW 폰은 플레이어를 노리지 않는다.
- `AttackTargetsCache.GetPotentialTargetsFor`: 표적 캐시는 탐색자 팩션 단위라 LOW가 적대가 아니면 무법자가 플레이어 폰을 찾지 못한다. LOW가 비적대일 때 무법자 탐색 결과에 적대 판정을 통과한 플레이어 소속 표적을 더한다. 모드 분대 AI도 이 메서드를 쓴다.
- 이름 색: `PawnNameColorUtility.PawnNameColorOf`의 팩션 관계 판정(`FactionUtility.HostileTo`) 한 곳을 트랜스파일러로 바꿔, 싸우는 무법자는 플레이어에게 적대 색으로 표시한다. 도주를 시작하면 일반 판정으로 돌아간다(공황 상태는 바닐라 정신 상태 색).
- `Faction.Notify_MemberTookDamage`: 플레이어가 싸우는 무법자를 다치게 하면 처리를 건너뛴다(공격 우호도 감소, `factionHostileOnHarmByPlayer` 없음).
- `Pawn.Kill`·`Faction.Notify_MemberCaptured`: 죽기 직전(Lord·정신 상태가 남아 있을 때) 싸우는 무법자였거나, 붙잡힐 때 도주 중이 아니었으면 그 처리 동안 LOW↔플레이어 우호도 감소(`Faction.TryAffectGoodwillWith`)를 막는다. 사망 시 이념·지도자 처리 등 나머지는 바닐라 그대로다.
- 도주 중인 무법자는 적대가 풀린다. 이때 쏘거나 죽이거나 붙잡으면 그 처리 동안의 LOW↔플레이어 우호도 감소를 `HD_OutlawGang.fleeingGoodwillFactor`(0.25)배로 줄인다(반올림, 최소 1). 바닐라 공격 −6이 −1이 된다.
- `WorldPawns.PassToWorld`: 살아서 월드로 나간 무법자는 소속 팩션의 `basicMemberKind`로 바뀐다. 월드 폰 재사용으로 다른 LOW 무리에 적대 폰이 섞이지 않게 한다.

## 폰 구성 (`Defs/WildWest/OutlawGang_WildWest.xml`)

| PawnKind | 전투력 | 무기 태그 | 의상 |
| --- | --- | --- | --- |
| `HD_OutlawBoss` (1명, 항상) | 100 | `HD_WildWestRevolver` | 검은 카우보이 모자, 칼라 셔츠, 바지, 검은 가죽 더스터. 품질 Good, 은 40~120 |
| `HD_OutlawGunman` | 70 | `HD_WildWestRevolver` | 카우보이 모자, 칼라 셔츠, 바지, 더스터 |
| `HD_OutlawRifleman` | 75 | `HD_WildWestLeverActionRifle` | 카우보이 모자, 칼라 셔츠, 바지, 가죽 조끼 |

리볼버는 SAA·M1860·Model 3, 레버액션 소총은 Henry·M1895다. 레버액션 산탄총 태그는 1897 펌프 산탄총도 갖고 있어 쓰지 않았다. 종족은 헤로드(`HD_HelodBasePawnKind` 상속), 폭력 가능 필수, 사격 6~12(두목 10~15). 세력·이념의 의상 재료·색상 제한은 무시한다.

## 검증

실제 1.7 검사: `Source/Tests/OutlawGang/Start-Checks.ps1 -RuntimeRoot .codex-staging/OutlawGang/<run>`. `split-04`: **120 PASS, COMPLETE**, 새 ERROR 없음.

- 바닐라 `Ambush`는 `IncidentWorker_Ambush_EnemyFaction` 그대로, `HD_OutlawCaravanAmbush`는 캐러밴 대상 별도 사건. `CanAmbush`는 500점 허용, 150·3000점 거부.
- LOW 우호도 80(비적대)에서 사건 `GeneratePawns` 4회: LOW 소속 무법자 4~5명, 두목 1명, 장비·의상, `parms.faction` LOW, 사건 정의 편지 본문.
- 월드로 보낸 무법자는 `HD_WW_HelodSettler`로 바뀜.
- 홈 맵에 무법자를 `LordJob_AssaultColony`(LOW)로 스폰: 무법자↔정착민 상호 적대, 일반 LOW 폰과 LOW 팩션은 비적대, 이름 색이 일반 LOW 폰과 같음, 양쪽 표적 탐색이 서로를 찾고 정착민은 일반 LOW 폰을 표적으로 삼지 않음.
- 정착민이 쏘기·죽이기, `Notify_MemberCaptured` 호출 뒤 우호도 80 유지. `PanicFlee` 상태 무법자는 적대가 풀리고 쏘면 80→74. 일반 LOW 폰을 쏘면 여전히 감소.
- 900틱 진행 뒤 남은 무법자가 스스로 정착민을 표적으로 잡음. 이후에도 LOW는 비적대.
- 같은 검사에서 헤로드 난민 사건 분리와 디버그 퀘스트 명령도 확인한다(`Update_Plan_20261117.md`의 난민·디버그 항목).

확인하지 않음: 실제 캐러밴이 월드에서 이동하다 사건을 맞아 캐러밴 전투 맵이 생성되는 전체 흐름(디버그 명령 'Fire outlaw caravan ambush'로 확인 가능), 실제로 포획 작업을 수행하는 경로, 전투 균형, 외형 스크린샷.

### 2026-11-24 갱신

`Source/Tests/OutlawGang/Start-Checks.ps1 -RuntimeRoot .codex-staging/OutlawGang/tweaks-02`: **COMPLETE, FAIL 없음**. 싸우는 무법자 이름 색이 일반 LOW 폰과 다름, 도주 중인 무법자는 이름 적대 판정이 풀림, 도주 중인 무법자 사격 시 우호도 −1(일반 LOW 폰 사격 −6). 확인하지 않음: 새 편지 문장의 화면 표시.
