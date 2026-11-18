# 무법자 패거리 상단 피습

2026-11-18. 상단 피습(`Ambush`) 사건에서 일반 해적 무리를 일정 확률로 서부극 차림의 헤로드 무법자 4~5명으로 바꾼다. 무법자는 새 팩션이 아니라 기존 LOW 팩션(`HD_HelodCivilLowFaction`, 헤로드 상업 연합) 소속이며, LOW와의 관계를 바꾸지 않고 폰 단위로만 플레이어와 싸운다.

## 연결 지점

| 지점 | 내용 |
| --- | --- |
| `IncidentWorker_Ambush_EnemyFaction.GeneratePawns` 후처리 | 바닐라가 고른 팩션이 `HD_OutlawGang.factions`(기본 `Pirate`)이고 플레이어에게 적대적이며 위협 점수가 `pointsRange`(200~1200) 안일 때 `chance`(22%)로 굴린다. 맞으면 원래 폰을 `PawnDiscardDecideMode.Discard`로 버리고 무법자를 `gangFaction`(LOW) 소속으로 만든 뒤 `parms.faction`을 LOW로 바꾼다. 바닐라 `DoExecute`가 이 팩션으로 `LordJob_AssaultColony`와 편지를 만든다. |
| `IncidentWorker_Ambush.GetLetterLabel`, `IncidentWorker_Ambush_EnemyFaction.GetLetterText` | 무법자 폰이면 '무법자 패거리' 제목과 본문으로 바꾼다. 본문에 우호도 규칙을 적는다. |

퀘스트 장소 매복(`SignalAction_Ambush`), 정착지 습격, 해적 캠프, 짐승 매복, 물건 요구(`CaravanDemand`)는 건드리지 않는다. LOW 팩션이 없거나 패배했으면 바꾸지 않는다. LOW 우호도는 판정에 쓰지 않는다.

## 적대와 우호도

'싸우는 무법자' = 무법자 PawnKind, 플레이어 소속·포로·노예가 아님, 도주 중이 아님. 도주는 `PanicFlee` 정신 상태 또는 Lord의 현재 단계가 `LordToil_PanicFlee`·`LordToil_ExitMap`(파생 포함)인 경우다.

- `GenHostility.HostileTo(Thing, Thing)`: 싸우는 무법자와 플레이어 소속 대상은 서로 적대.
- `GenHostility.HostileTo(Thing, Faction)`: 싸우는 무법자는 플레이어 팩션에 적대. 반대 방향(플레이어 폰 → LOW 팩션)은 바꾸지 않아 일반 LOW 폰은 플레이어를 노리지 않는다.
- `AttackTargetsCache.GetPotentialTargetsFor`: 표적 캐시는 탐색자 팩션 단위라 LOW가 적대가 아니면 무법자가 플레이어 폰을 찾지 못한다. LOW가 비적대일 때 무법자 탐색 결과에 적대 판정을 통과한 플레이어 소속 표적을 더한다. 모드 분대 AI도 이 메서드를 쓴다.
- 이름 색: `PawnNameColorUtility.PawnNameColorOf`는 팩션 관계(`FactionUtility.HostileTo`)를 보므로 일반 LOW 폰과 같은 색이다. 따로 패치하지 않는다.
- `Faction.Notify_MemberTookDamage`: 플레이어가 싸우는 무법자를 다치게 하면 처리를 건너뛴다(공격 우호도 감소, `factionHostileOnHarmByPlayer` 없음).
- `Pawn.Kill`·`Faction.Notify_MemberCaptured`: 죽기 직전(Lord·정신 상태가 남아 있을 때) 싸우는 무법자였거나, 붙잡힐 때 도주 중이 아니었으면 그 처리 동안 LOW↔플레이어 우호도 감소(`Faction.TryAffectGoodwillWith`)를 막는다. 사망 시 이념·지도자 처리 등 나머지는 바닐라 그대로다.
- 도주 중인 무법자는 적대가 풀린다. 이때 공격하면 바닐라대로 우호도가 깎인다.
- `WorldPawns.PassToWorld`: 살아서 월드로 나간 무법자는 소속 팩션의 `basicMemberKind`로 바뀐다. 월드 폰 재사용으로 다른 LOW 무리에 적대 폰이 섞이지 않게 한다.

## 폰 구성 (`Defs/WildWest/OutlawGang_WildWest.xml`)

| PawnKind | 전투력 | 무기 태그 | 의상 |
| --- | --- | --- | --- |
| `HD_OutlawBoss` (1명, 항상) | 100 | `HD_WildWestRevolver` | 검은 카우보이 모자, 칼라 셔츠, 바지, 검은 가죽 더스터. 품질 Good, 은 40~120 |
| `HD_OutlawGunman` | 70 | `HD_WildWestRevolver` | 카우보이 모자, 칼라 셔츠, 바지, 더스터 |
| `HD_OutlawRifleman` | 75 | `HD_WildWestLeverActionRifle` | 카우보이 모자, 칼라 셔츠, 바지, 가죽 조끼 |

리볼버는 SAA·M1860·Model 3, 레버액션 소총은 Henry·M1895다. 레버액션 산탄총 태그는 1897 펌프 산탄총도 갖고 있어 쓰지 않았다. 종족은 헤로드(`HD_HelodBasePawnKind` 상속), 폭력 가능 필수, 사격 6~12(두목 10~15). 세력·이념의 의상 재료·색상 제한은 무시한다.

## 검증

실제 1.7 검사: `Source/Tests/OutlawGang/Start-Checks.ps1 -RuntimeRoot .codex-staging/OutlawGang/<run>`. `run-08`: **149 PASS, COMPLETE**.

- LOW 우호도를 80(비적대)으로 두고 확률 1로 바닐라 `GeneratePawns`를 호출: 바닐라가 `Pirate`를 고른 4회 모두 LOW 소속 무법자 4~5명, 두목 1명, 장비·의상, `parms.faction` LOW, 편지 제목·본문 교체. 다른 팩션(무작위로 고른 바닐라 적 팩션)은 그대로. 점수 3000과 확률 0은 10회씩 바닐라 무리.
- 월드로 보낸 무법자는 `HD_WW_HelodSettler`로 바뀜.
- 홈 맵에 무법자를 `LordJob_AssaultColony`(LOW)로 스폰: 무법자↔정착민 상호 적대, 일반 LOW 폰과 LOW 팩션은 비적대, 이름 색이 일반 LOW 폰과 같음, 양쪽 표적 탐색이 서로를 찾고 정착민은 일반 LOW 폰을 표적으로 삼지 않음.
- 정착민이 쏘기·죽이기, `Notify_MemberCaptured` 호출 뒤 우호도 80 유지. `PanicFlee` 상태 무법자는 적대가 풀리고 쏘면 80→74. 일반 LOW 폰을 쏘면 여전히 감소.
- 900틱 진행 뒤 남은 무법자가 스스로 정착민을 표적으로 잡음(`Wait_Combat`, `Goto`). 이후에도 LOW는 비적대.

확인하지 않음: 실제 캐러밴이 월드에서 이동하다 사건을 맞아 캐러밴 전투 맵이 생성되는 전체 흐름, 실제로 포획 작업을 수행하는 경로(검사는 `Notify_MemberCaptured`를 직접 호출), 전투 균형, 외형 스크린샷.
