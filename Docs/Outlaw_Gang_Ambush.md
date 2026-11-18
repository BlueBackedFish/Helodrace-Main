# 무법자 패거리 매복 대체

2026-11-18. 월드 퀘스트·이벤트에 나오는 일반 해적 무리를 일정 확률로 서부극 차림의 헤로드 무법자 4~5명으로 바꾼다. 퀘스트 구조와 바닐라 생성 경로는 그대로 두고, 바닐라가 무리를 만든 직후에 결과만 바꾼다.

## 대상과 연결 지점

| 경로 | 바닐라 지점 | 쓰이는 곳 |
| --- | --- | --- |
| 퀘스트 장소 매복 | `SignalAction_Ambush.GenerateAmbushPawns` (`ambushType == Normal`) | `AmbushHidden`·`AmbushEdge` 장소 부품: 아이템 은닉처, 추락 난민, 광물 덩어리, 퀘스트 방어 위협 |
| 캐러밴 매복 | `IncidentWorker_Ambush_EnemyFaction.GeneratePawns` | `Ambush` 사건 |

- 원래 무리의 팩션이 `HD_OutlawGang.factions`(기본 `Pirate`)에 있고, 플레이어에게 적대적이고, 원래 위협 점수가 `pointsRange`(200~1200) 안일 때만 `chance`(22%)로 굴린다.
- 바뀌면 원래 폰은 생성만 된 상태로 `PawnDiscardDecideMode.Discard` 처리하고(바닐라 매복이 자리를 못 찾은 폰에 쓰는 방식), 무법자를 같은 팩션·같은 타일로 만든다. 로드(습격 행동)·적대 관계·호감도는 원래 팩션 그대로다.
- 장소 매복은 원래 맵 팩션이 적대가 아니면 바닐라가 무작위 적 팩션을 고르므로, 판정은 실제로 생성된 첫 인간형 폰의 팩션으로 한다.
- 짐승(`Manhunters`)·기계(`Mechanoids`) 매복, 정착지 습격, 다른 팩션은 건드리지 않는다.
- 해적 캠프(`BanditCamp`, `GenStep_Outpost`)는 수십 명과 포탑을 가진 전초기지라 4~5명 무리로 바꾸지 않았다. 무법자 은신처는 별도 장소로 설계해야 한다.

## 폰 구성 (`Defs/WildWest/OutlawGang_WildWest.xml`)

| PawnKind | 전투력 | 무기 태그 | 의상 |
| --- | --- | --- | --- |
| `HD_OutlawBoss` (1명, 항상) | 100 | `HD_WildWestRevolver` | 검은 카우보이 모자, 칼라 셔츠, 바지, 검은 가죽 더스터. 품질 Good, 은 40~120 |
| `HD_OutlawGunman` | 70 | `HD_WildWestRevolver` | 카우보이 모자, 칼라 셔츠, 바지, 더스터 |
| `HD_OutlawRifleman` | 75 | `HD_WildWestLeverActionRifle` | 카우보이 모자, 칼라 셔츠, 바지, 가죽 조끼 |

리볼버는 SAA·M1860·Model 3, 레버액션 소총은 Henry·M1895다. 레버액션 산탄총 태그는 1897 펌프 산탄총도 갖고 있어 쓰지 않았다. 종족은 헤로드(`HD_HelodBasePawnKind` 상속), 폭력 가능 필수, 사격 6~12(두목 10~15). 세력·이념의 의상 재료·색상 제한은 무시한다.

## 편지

- 장소 매복: `HD_OutlawGang_LetterLabel`/`HD_OutlawGang_SiteLetterText`로 위협(소) 편지를 따로 보낸다. 바닐라가 기존 맵 매복 편지를 함께 보내는 경우 편지가 두 장이 된다.
- 캐러밴 매복: `IncidentWorker_Ambush.GetLetterLabel`·`IncidentWorker_Ambush_EnemyFaction.GetLetterText` 결과를 무법자 폰일 때만 바꾼다.

## 검증

실제 1.7 검사: `Source/Tests/OutlawGang/Start-Checks.ps1 -RuntimeRoot .codex-staging/OutlawGang/<run>`. `run-06`: **165 PASS, COMPLETE**. 확률을 1·0으로 바꿔 바닐라 생성 경로를 그대로 호출했다.

- 캐러밴 매복(`GeneratePawns` 실제 호출): 바닐라가 `Pirate`를 고른 4회 모두 무법자 4~5명, 두목 정확히 1명, 전원 헤로드·같은 해적 팩션, 총잡이·두목은 리볼버(SAA·M1860·Model 3), 소총수는 M1895/Henry, 모자·셔츠·바지·더스터(소총수는 가죽 조끼) 착용. 편지 제목·본문 교체 확인.
- 바닐라가 고른 다른 팩션(PirateYttakin, PirateWaster, OutlanderRoughPig, TribeRoughNeanderthal, TribeSavageImpid)은 그대로였다. 점수 3000(범위 밖)은 10회 모두 바닐라 무리(21~39명), 확률 0은 10회 모두 바닐라.
- 장소 매복(`SignalAction_Ambush`를 맵에 놓고 `DoAction` 호출): 해적이 걸리면 무법자 5명이 실제로 스폰되고 '무법자 패거리' 편지가 온다. 다른 팩션은 그대로.
- 초기 run-02~05 실패는 검사 쪽 문제였다(퀵테스트 세계에 해적 팩션이 없음, 바닐라가 `parms.faction`을 무작위로 다시 고름).

확인하지 않음: 실제 퀘스트(아이템 은닉처 등)를 수락해 장소에 도착하는 전체 흐름, 전투 균형, 외형 스크린샷, 바닐라 기존 맵 매복 편지와의 중복 여부.
