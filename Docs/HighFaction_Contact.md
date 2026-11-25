# HIGH 세력 접촉 (베세니카 주)

2026-11-25. 정착지가 냉전기 산업 수준에 이르면 베세니카 주(`HD_HelodCivilHighFaction`)의 무장하지 않은 MQ-1이 정착지 상공을 선회하고, 이어서 세 갈래의 소개 경로 중 하나로 베세니카와 접촉하는 퀘스트라인이 시작된다.

- 코드: `Source/Helodrace/ColdWar/HighContact.cs`(`GameComponent_HighContact`, `ChoiceLetter_HighContactIntroduction`), `Source/Helodrace/ModernWar/HighContactFlyover.cs`(`HighContactFlyover`)
- 정의: `Defs/ColdWar/HighContact.xml`(`HD_MQ1_HighFlyover`, `HD_HighContactIntroductionLetter`)
- 텍스트: `Languages/English/Keyed/HighContact.xml`, `Languages/Korean (한국어)/Keyed/HighContact.xml`, `Languages/Korean (한국어)/DefInjected/ThingDef/HighContact.xml`

## 1. 발동 조건 (게임 컴포넌트, 3일마다)

`GameComponent_HighContact`가 **3 게임일(180,000틱)마다 한 번** 플레이어 본거지 맵을 차례로 검사한다. 한 맵이 아래를 모두 동시에 만족하면 그 맵으로 MQ-1을 보낸다.

| 조건 | 기준 |
| --- | --- |
| 연구 | `HelodIndustrialAutomation`(쉬지 않는 공장, 머시닝 센터 해금)와 `HelodColdWarTech`(더 나은 삶, 냉전기 기술) 완료 |
| 머시닝 센터 | `HD_MachiningCenter`가 맵에 있음(플레이어 소유 건물) |
| 무전기 | `HD_Radio`가 맵에 있음 |
| 발전 용량 | 플레이어 발전기(`CompPowerPlant`)의 **정격 출력** 합계가 10,000 W 초과. 켜짐·꺼짐·현재 출력과 무관하다. 정격 출력은 기계식 발전기(`CompMechanicalGenerator`)는 `정격 기계 입력 × 최고 효율`, 그 밖에는 `-basePowerConsumption`(바닐라 태양광·풍력은 최대 출력)이다. |

MQ-1이 나타나면 단계가 `Contacted`로 바뀌어 저장되며, 발동 조건은 **다시 검사하지 않는다**. 베세니카 세력이 월드에 없으면 MQ-1을 보내지 않고 같은 주기로 계속 기다린다.

## 2. MQ-1 비행

`HD_MQ1_HighFlyover`(`HighContactFlyover : FixedWingUav`)는 기존 MQ-1과 같은 비행 성능(`PredatorUav.PredatorProfile`), 크기 11.5, 그림자, 선회 반경 40칸을 쓰고 미사일이 없는 `HD_MQ1_Hellfire0` 그림을 그린다. 임의의 맵 가장자리 밖에서 들어와 맵 중앙을 **3,000틱(1.2시간)** 선회한 뒤, 맵 중앙에서 멀어지는 방향으로 곧게 날아 가장자리 밖에서 사라진다. 명령을 받지 않고 안개도 걷지 않는다. 도착 때 편지(정체불명의 항공기)가, 떠날 때 메시지가 나온다. 편지에는 세 소개 조건이 나오며, 로열티가 없으면 제국 조건 줄은 빠진다.

## 3. 세 갈래 소개 (하루마다)

MQ-1이 온 뒤 **하루마다** 세 조건을 검사한다. 하나 이상 성립하면 선택 편지 한 통(`HD_HighContactIntroductionLetter`)을 보내고, 성립한 갈래마다 선택지를 하나씩 둔다. 편지가 남아 있는 동안은 다시 보내지 않는다. "나중에"를 고르면 5일 뒤에 다시 검사한다. 고를 때 조건이 이미 깨졌으면 선택지가 막힌다.

| 갈래 | 조건 | 중개 세력 |
| --- | --- | --- |
| 상업조합 (`Mercantile`) | 헤로드 상업조합(`HD_HelodCivilLowFaction`, LOW) 우호도 50 이상 | 상업조합 |
| 제국 (`Empire`) | 제국과 동맹(`FactionRelationKind.Ally`). 로열티가 없으면 성립하지 않는다(`ModsConfig.RoyaltyActive`, `FactionManager.OfEmpire`). 정의 쪽 로열티 의존은 없다. | 제국 |
| 외지인 연합 (`Union`) | 바닐라 `OutlanderCivil`(외지인 연합) 세력 중 하나와 동맹 | 그 연합 |

(c)의 "현지인 조합"은 사용자 확인(2026-11-25)에 따라 바닐라 외지인 연합(`OutlanderCivil`) 동맹(우호도 75 이상)이다(`GameComponent_HighContact.UnionFactionDefName`). 상업조합은 (a)만 담당한다.

## 4. 갈래 진행 (세 갈래 공통 구조, 중개자·문구만 다름)

1. **소개**: 고른 갈래의 소개 편지. 베세니카가 적대였다면 중립·우호도 0으로 되돌리고, 우호도 +15.
2. **첫 발주**: 기존 군수품 발주 퀘스트 `HD_Quest_MunitionsContract`(`Docs/Production_Contracts.md`)를 하루마다 만들어 보려고 시도한다. 그 퀘스트의 생성 조건(캐러밴으로 닿는 30타일 안의 베세니카 정착지, 진행 중인 교역 요청 없음, 지금 만들 수 있는 군수품)을 못 맞추면 메시지를 한 번 띄우고 계속 시도한다. 만들어지면 편지로 알린다.
3. **결과**: 발주 퀘스트가 성공하면 우호도 +20과 접촉 완료 편지로 퀘스트라인이 끝난다(`Completed`). 실패·만료·무효로 끝나면 15일 뒤 새 발주를 시도한다.

수치는 `GameComponent_HighContact`의 상수(`TriggerIntervalTicks`, `BranchIntervalTicks`, `NotNowDelayTicks`, `OrderRetryTicks`, `IntroductionGoodwill`, `CompletionGoodwill`, `MercantileGoodwill`, `RequiredGeneratorWatts`)와 `HighContactFlyover.LoiterTicks`로 조정한다.

## 5. 디버그

개발자 모드 `Helodrace/HIGH contact`: `Log contact state`(현재 맵의 각 조건과 단계 로그), `Send MQ-1 flyover now`(조건 무시하고 비행 시작), `Run next check now`(다음 틱에 현재 단계 검사).

## 6. 검증

- `dotnet build Source/Helodrace/Helodrace.csproj -c Debug`: 경고·오류 0.
- XML 파싱, 영어·한국어 Keyed 키 26개 일치, 서식 인자·줄바꿈 수 일치, 코드에서 쓰는 키 누락·미사용 키 없음.

**게임에서 확인하지 않음**: 실제 1.7에서 Def 로드(특히 `CustomChoiceLetterBase` 상속 편지 정의), MQ-1의 진입·선회·이탈 비행과 그림, 발동 조건 판정(정격 출력 합계), 선택 편지 UI와 선택지 동작, 군수품 발주 강제 생성·성공·실패 후 재발주, 저장·불러오기 중 단계·발주 퀘스트 참조 보존, 로열티 없이 실행.
