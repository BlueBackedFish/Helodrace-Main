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

`HD_MQ1_HighFlyover`(`HighContactFlyover : FixedWingUav`)는 기존 MQ-1과 같은 비행 성능(`PredatorUav.PredatorProfile`), 크기 11.5, 그림자, 선회 반경 40칸을 쓰고 미사일이 없는 `HD_MQ1_Hellfire0` 그림을 그린다. 임의의 맵 가장자리 밖에서 들어와 맵 중앙을 **7,500틱(3시간)** 선회한 뒤, 맵 중앙에서 멀어지는 방향으로 곧게 날아 가장자리 밖에서 사라진다. 명령을 받지 않고 안개도 걷지 않는다. 도착 때 편지(정체불명의 항공기)가, 떠날 때 메시지가 나온다. 편지에는 세 소개 조건이 나오며, 로열티가 없으면 제국 조건 줄은 빠진다.

## 설계 확정분 (2026-11-25, 구현 전)

아래 3·4절의 현재 구현(세 갈래 공통 구조: 소개 → 군수품 발주)은 이 설계로 교체한다.

### 시나리오별 라인

| 라인 | 시나리오 | 시작 퀘스트 |
| --- | --- | --- |
| 공통 | 서부개척(`HD_Scenario_WWTech`), 대전기(`HD_Scenario_GWTech`), 바닐라와 그 밖의 시나리오 | 미확인 비행체 / Unidentified Aircraft |
| 냉전기 (짧은 라인) | 헤로드 캐러밴(`HD_Scenario_Caravan`) | 불청객 / Uninvited Guest |
| 현대 (짧은 라인, 내용 미정) | 추후 추가될 현대 시나리오 | 미정 |

- 시작 퀘스트는 MQ-1이 **3시간** 선회하고 떠난 **직후** 나타나며, 이후 단계들을 하나로 묶는 퀘스트다.
- 시나리오 구분은 숨은 시나리오 부품으로 한다(부품 없음 = 공통).

### LOW 루트 (상업조합 우호도 50 이상)

공통 라인:

| 단계 | 이름 | 내용 |
| --- | --- | --- |
| 1 | 아는 사람? / Know Someone? | 상업조합에 MQ-1 같은 항공기를 아는지, 알 만한 사람과 연결해 줄 수 있는지 묻는다. 바로 완료되고, 다음 단계까지 기다려야 한다. |
| 2 | 정보의 대가 / Price of Information | 소개받은 정보원에게 정보료를 내고 항공기의 정체·용도·운용자(베세니카)를 알아낸다. 정보원은 베세니카와 거래하는 유일한 회사가 석유 회사라고 알려 준다. |
| 3 | 원유 시장 / Crude Market | 석유 발주를 완수한다. 베세니카와 거래하는 담당자가 지금 부재중이라는 소식을 얻는다. |
| 4 | 실종자 / Missing Person | 현지 강도에게 잡혀 감옥에 갇힌 담당자를 찾아 구출한다. 담당자가 죽으면 퀘스트 실패, 재시도 대기 1년. 구출에 실패하면 5일 뒤 재시도. 플레이어가 담당자를 직접 죽이면 LOW 루트 봉인. |
| 5 | 거래 개시 / Business as Usual | 약간의 돈을 내고 인트라넷과 무전망(무전망이 남아 있는 회사만)을 연결한다. |

냉전기 라인:

| 단계 | 이름 | 내용 |
| --- | --- | --- |
| 1-C | 오래된 거래처 / Old Contacts | 과거 거래 이력으로 담당자에게 바로 연락했다가 실종 사실을 확인한다. |
| 2-C | 실종자 / Missing Person | 공통 4단계와 같다. |
| 3-C | 재개 / Resumption | 공통 5단계(거래 개시)와 같다. |

세부 결정 (2026-11-25 사용자 확인):

| 항목 | 결정 |
| --- | --- |
| 진입 조건 | 공통 라인은 1단계 시작 시 상업조합 우호도 50 이상. 냉전기 라인은 우호도 조건 없이 시작 퀘스트 직후 바로 LOW 루트를 탈 수 있다. |
| 1단계 대기 | 질문 후 정보원 연결까지 3~5일(무작위). |
| 2단계 정보료 | 스탈러 지폐 약 100, 무전기로 지불(정보원은 정착지에 오지 않는다). |
| 3단계 석유 발주 | 기존 생산 발주 퀘스트(`Production_Contracts.md`)와 같은 구조에 품목만 원유(`HD_CrudeOil_Low`)로 바꾼다. 석유 회사는 기존 LOW 회사 콘티넨탈 석유회사(`TelegraphCompany.ContinentalPetroleum`). |
| 4단계 강도 | 무법자 갱(`HelodOutlawGangDef` 설정의 `gangFaction`, `Outlaw_Gang_Ambush.md`). |
| 4단계 현장 | 무법자 갱 현장의 감옥에 담당자가 갇혀 있다(바닐라 `PrisonerWillingToJoin` 현장 구조 참고). |
| 4단계 구출 실패 | 현장 만료, 또는 담당자를 구하지 못한 채 구출팀이 현장에서 철수. 5일 뒤 재시도. |
| 4단계 담당자 | 구출하면 플레이어가 조종할 수 있는 임시 폰이 된다. 맵을 벗어나면 바로 사라진다(정착민으로 남지 않음). 담당자 사망 = 실패, 1년 뒤 재시도. 플레이어가 직접 죽이면 LOW 루트 봉인. |
| 5단계 인트라넷 | 컴퓨터로 쓰는 무전기 비슷한 통신 수단. 전용 UI는 나중에 연결하고, 우선은 무전기 기능(회사 연락처·업무 창)을 그대로 쓴다. |
| 5단계 미정 | 연결할 베세니카 회사 목록, 그중 무전망이 남아 있는 회사, 연결비 금액. |

### 루트 사이의 관계

LOW·제국·외지인 연합 루트는 **배타적이지 않다**. 조건을 만족한 루트는 모두 동시에 진행할 수 있고, 한 루트를 고른다고 다른 루트가 닫히지 않는다. (현재 구현의 "선택 편지에서 하나만 고르기"는 이 원칙에 맞게 바꾼다.)

### 제국 루트

진입 조건: 공통 라인은 제국과 동맹(우호 관계)일 때 시작 퀘스트(미확인 비행체)에서 진행할 수 있다. 냉전기 라인은 제국 조건 없이 시작 퀘스트(불청객)가 나타나자마자 진행할 수 있다.

공통 라인:

| 단계 | 이름 | 내용 |
| --- | --- | --- |
| 1 | 목격 보고 / Sightings | 제국에 문의한다. 제국은 그 항공기가 자신들과 적대하는 HIGH 세력(베세니카)의 것이며 어떤 용도인지, 베세니카가 어떤 곳인지 바로 알려 준다. |
| 2 | 비공식 거래 / Off the Record | 제국 담당자에게 은 또는 금으로 일정 가치를 건네고 베세니카의 공개 거래 도시 위치를 얻는다. |
| 3 | 원정 / Expedition | 공개 거래 도시까지 장거리 이동 자체가 임무다. 거리는 월드 맵의 약 1/4. |
| 4 | 입국 심사 / Border Control | 배달 업무 1건. 양이 꽤 많다. |
| 5 | 신뢰 / Trust | 인트라넷 접근이 열린다. |

냉전기 라인: 3단계(원정)부터 바로 시작한다. 이후 4·5단계는 공통과 같다.

세부 결정 (2026-11-25 사용자 확인):

| 항목 | 결정 |
| --- | --- |
| 2단계 금액 | 은 1000 상당(은 또는 금, 금은 시장가로 환산). |
| 공개 거래 도시 | 플레이어 본거지에서 월드 맵 약 1/4 거리의 새 위치에 베세니카 정착지 1개를 새로 만든다. 그 거리에 놓을 곳이 없으면 적당한 거리의 기존 베세니카 정착지 1개를 쓴다. |
| 4단계 배달 | 공개 거래 도시 근처의 버려진 물류창고(현장)에서 물품을 회수한 뒤 공개 거래 도시로 가져간다. 양이 꽤 많다. |
| 제국 적대 | 해당 없음. 공통 라인은 제국 동맹이 시작 조건이다. |
| 로열티 없음 | 공통 라인에서는 제국 루트가 없다. 냉전기 라인은 제국이 필요 없으므로 로열티 없이도 제국 루트(3단계부터)가 있다. |

미정: 4단계 물품 종류·수량.

외지인 연합 루트는 아직 작성 전이다.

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
