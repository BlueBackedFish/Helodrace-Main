# HIGH 세력 접촉 (베세니카 주)

2026-11-25. 정착지가 냉전기 산업 수준에 이르면 베세니카 주(`HD_HelodCivilHighFaction`)의 무장하지 않은 MQ-1이 정착지 상공을 선회하고, 떠난 직후 시나리오 라인에 따른 시작 퀘스트가 나타난다. 시작 퀘스트는 세 접촉 경로(LOW·제국·외지인 연합)를 하나로 묶는다.

- 코드: `Source/Helodrace/ColdWar/HighContact.cs`(`GameComponent_HighContact`), `Source/Helodrace/ColdWar/HighContactRoute.cs`(라인·경로 프레임워크), `Source/Helodrace/ColdWar/HighContactRoute_Low.cs`·`_Empire.cs`·`_Union.cs`(경로별 클래스), `Source/Helodrace/ModernWar/HighContactFlyover.cs`(`HighContactFlyover`)
- 정의: `Defs/ColdWar/HighContact.xml`(`HD_MQ1_HighFlyover`, 시작 퀘스트 2개, 경로 정의 3개), `Defs/Scenarios/ScenarioParts_Helod.xml`(`HD_HighContactLine`)
- 텍스트: `Languages/*/Keyed/HighContact.xml`(공용), `Languages/*/Keyed/HighContact_Low.xml`·`_Empire.xml`·`_Union.xml`(경로별), `Languages/Korean (한국어)/DefInjected/`의 `ThingDef/HighContact.xml`, `QuestScriptDef/HighContact.xml`, `Helodrace.HighContactRouteDef/HighContact.xml`, `ScenPartDef/ScenarioParts_Helod.xml`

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

`HD_MQ1_HighFlyover`(`HighContactFlyover : FixedWingUav`)는 기존 MQ-1과 같은 비행 성능(`PredatorUav.PredatorProfile`), 크기 11.5, 그림자, 선회 반경 40칸을 쓰고 미사일이 없는 `HD_MQ1_Hellfire0` 그림을 그린다. 임의의 맵 가장자리 밖에서 들어와 맵 중앙을 **7,500틱(3시간)** 선회한 뒤, 맵 중앙에서 멀어지는 방향으로 곧게 날아 가장자리 밖에서 사라진다. 명령을 받지 않고 안개도 걷지 않는다. 도착 때 편지(정체불명의 항공기)가, 떠날 때 메시지가 나온다. 맵 밖으로 사라지는 순간 `GameComponent_HighContact.Notify_FlyoverLeft`가 시작 퀘스트를 낸다. MQ-1이 떠났다는 알림이 오지 않으면(맵을 버린 경우 등) 도착 후 `FlyoverFallbackTicks`(3시간 + 1일)가 지나면 시작 퀘스트를 낸다.

## 설계 확정분 (2026-11-25)

공용 프레임워크(시나리오 라인, 시작 퀘스트, 세 경로의 진입·저장, 인트라넷 플래그)는 3절에 구현했다. 세 경로의 단계(아래 "구현" 절)와 인트라넷 장치·회사([Vesenica_Intranet.md](Vesenica_Intranet.md))도 구현했다. 예전의 "선택 편지로 소개 한 갈래 고르기 → 군수품 첫 발주" 흐름은 삭제했다.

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
| 3 | 연료 시장 / Fuel Market | 정제 연료 발주를 완수한다. 베세니카와 거래하는 담당자가 지금 부재중이라는 소식을 얻는다. |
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
| 3단계 연료 발주 | 기존 생산 발주 퀘스트(`Production_Contracts.md`)와 같은 구조에 품목을 디젤(`HD_Diesel`)과 나프타(`HD_Naphtha`) 각각 은 750 가치로 한다(2026-11-27 변경, 이전에는 원유). 석유 회사는 기존 LOW 회사 콘티넨탈 석유회사(`TelegraphCompany.ContinentalPetroleum`). |
| 4단계 강도 | 무법자 갱(`HelodOutlawGangDef` 설정의 `gangFaction`, `Outlaw_Gang_Ambush.md`). |
| 4단계 현장 | 무법자 갱 현장의 감옥에 담당자가 갇혀 있다(바닐라 `PrisonerWillingToJoin` 현장 구조 참고). |
| 4단계 구출 실패 | 현장 만료, 또는 담당자를 구하지 못한 채 구출팀이 현장에서 철수. 5일 뒤 재시도. |
| 4단계 담당자 | 구출하면 플레이어가 조종할 수 있는 임시 폰이 된다. 맵을 벗어나면 바로 사라진다(정착민으로 남지 않음). 담당자 사망 = 실패, 1년 뒤 재시도. 플레이어가 직접 죽이면 LOW 루트 봉인. |
| 5단계 인트라넷 | 컴퓨터로 쓰는 무전기 비슷한 통신 수단. 전용 UI는 나중에 연결하고, 우선은 무전기 기능(회사 연락처·업무 창)을 그대로 쓴다. |
| 5단계 연결비 | 200 STL(스탈러 지폐). |
| 인트라넷 회사 | 베세니카 소속 회사 셋. 세 루트 공통으로 인트라넷에서 열린다. ① 베세니카 전진기지 회사(LOW의 파이오니어 해외용역회사와 별도) ② 전기 거래 회사(새로 추가) ③ 컴뱃 로지스틱스 / Combat Logistics(새로 추가). |
| 베세니카 전진기지 회사 | 기존 코드에 HIGH 공급자 전진기지 서비스가 이미 있다. 공급 세력의 defName에 `High`가 들어 있으면 CAS가 P-47 대신 A-10C 1대가 되고(`CasSupport.AircraftForFaction`/`IsHighProvider`), 헬기 QRF·MEDEVAC 계약이 허용된다(`HelicopterSupport.ProviderAllows`, `ForwardBase_Helicopter_Support.md`). 지금은 이 서비스를 계약할 베세니카 회사가 전신기·무전기 연락처에 없으므로, 이 회사가 그 진입점이 된다. |
| 회사 이름·업무 | 아래 표. 세 회사 모두 무전망이 남아 있어 인트라넷과 무전기 양쪽으로 연결된다. |

| 분류 | 영어 이름 | 한국어 이름 | 업무 |
| --- | --- | --- | --- |
| 전진기지 | Vanguard Expeditionary Group | 뱅가드 원정 그룹 | 베세니카 전진기지 계약. 기존 HIGH 공급자 전진기지 서비스(A-10C CAS, 헬기 QRF·MEDEVAC 등)를 연다. |
| 전기 거래 | GridCore Energy | 그리드코어 에너지 | 전력 포트를 준다. 설치한 포트가 전력원으로 작동한다. 계약에 따라 종량제 또는 주간 사용량 제한제로 공급한다. |
| 컴뱃 로지스틱스 | Forward Dynamics | 포워드 다이나믹스 | 비전투 보급품(보존 식량, 방한복, 방탄판, 천 등)을 대부분의 지역에 요청하면 보내 준다. |

미정이던 전력 포트의 출력·요금·주간 한도와 포워드 다이나믹스의 품목·가격·배송 방식·범위는 기본값으로 넣었다. 값과 구현은 [Vesenica_Intranet.md](Vesenica_Intranet.md)에 있고, 사용자가 정하면 `HD_VesenicaCompanyTerms`에서 바꾼다.

#### LOW 루트 구현 (2026-11-26)

- 코드: `Source/Helodrace/ColdWar/HighContactRoute_Low.cs`(단계 진행·편지·디버그), `HighContactLowQuests.cs`(무전 단계·연료 발주·캐러밴 납품), `HighContactSiteLayout.cs`(세 경로 공용 현장 배치), `HighContactLowRescue.cs`(실종자 현장·구출 감시·풀어주기 작업)
- 정의: `Defs/ColdWar/HighContact_Low.xml`(단계 퀘스트 6개, 현장 `HD_HighContactLow_Hideout`, GenStep, 작업 `HD_HighContactLow_FreeContact`)
- 텍스트: `Languages/*/Keyed/HighContact_Low.xml`, 한국어 `DefInjected/QuestScriptDef·SitePartDef·JobDef/HighContact_Low.xml`
- 공용 프레임워크 파일은 바꾸지 않았다.

경로는 단계마다 퀘스트 하나를 내고(`GiveStepQuest`), 그 퀘스트가 끝나면 결과에 따라 다음 단계로 가거나 기다린다. 단계 퀘스트는 무작위로 나오지 않는다(`rootSelectionWeight` 0, 경로의 슬레이트 플래그 `highContactLowAllowed`가 있어야 실행). 낼 수 없으면(조건 미충족) 1일 뒤 다시 시도한다.

| 단계 | 퀘스트 | 방식 | 성공 후 |
| --- | --- | --- | --- |
| 1 아는 사람? | `HD_Quest_HighContactLow_KnowSomeone` | 무전 단계, 지불 없음 | 편지(질문 전달), 3~5일 대기 → 2 |
| 1-C 오래된 거래처 | `HD_Quest_HighContactLow_OldContacts` | 무전 단계, 지불 없음 | 편지(담당자 실종) → 2-C |
| 2 정보의 대가 | `HD_Quest_HighContactLow_PriceOfInformation` | 무전 단계, 100 STL | 편지(MQ-1은 베세니카의 무장하지 않은 정찰기, 베세니카와 거래하는 회사는 콘티넨탈 석유회사뿐) → 3 |
| 3 연료 시장 | `HD_Quest_HighContactLow_FuelMarket` | 연료 발주 | 편지(담당자 부재, 무법자에게 잡혀감) → 4 |
| 4 / 2-C 실종자 | `HD_Quest_HighContactLow_MissingPerson` | 구출 현장 | 편지(담당자 귀환) → 5 / 3-C |
| 5 거래 개시 / 3-C 재개 | `HD_Quest_HighContactLow_BusinessAsUsual` | 무전 단계, 200 STL | `Complete(true)`, 인트라넷 접근, 편지 |

**무전 단계**: 수락이 곧 무전 연락이다. 수락하려면 본거지 맵에 전원이 들어온 `HD_Radio`(정착민 소유)가 있어야 하고, 지불액이 있으면 같은 맵의 창고·거주 구역에 스탈러 지폐가 그만큼 있어야 한다(생산 발주의 보증금과 같은 판정, 은으로 대신할 수 없음). 수락할 때 지폐를 가져가고 퀘스트는 바로 성공으로 끝난다. 제안 만료는 없다.

**연료 발주** (2026-11-27): 생산 발주와 같은 스탈러 보증금(`QuestPart_ProductionContractDeposit`)과 납품 시 은 지급 + 보증금 반환(`QuestPart_ProductionContractPayout`), 기한 초과·적대화 실패를 쓴다. 바닐라 교역 요청은 한 품목만 받으므로 납품은 `QuestPart_HighContactLowDelivery`가 본다. 플레이어 캐러밴이 발주처 정착지 타일에 있고 상업조합이 적대가 아니면 250틱마다 소지품을 확인해, 모든 품목이 수량만큼 있으면 자동으로 가져가고 성공한다. 모자라면 부족한 품목·수량을 캐러밴마다 한 번 메시지로 알린다. 발주처는 캐러밴이 닿고 진행 중인 연료 발주가 없는 상업조합 정착지 중 가장 가까운 곳이며 거리 제한이 없다(가장 가까운 정착지가 41타일인 월드에서 이 단계가 영영 나오지 않던 문제, 2026-11-26 게임 검사). 먼 곳이면 기한이 이동 시간보다 짧아지지 않도록 최대 40일 제한을 넘길 수 있다. 설명에는 콘티넨탈 석유회사의 구매 담당자로 나온다. 수치는 퀘스트 정의의 루트 노드 필드다(`items`의 각 줄은 품목과 은 가치).

| 항목 | 값 |
| --- | --- |
| 수량 | 디젤 은 750 가치(시장가 1.6 → 469), 나프타 은 750 가치(시장가 2 → 375). 가치 ÷ 시장가, 올림. 콜로니 재산과 무관 |
| 납품 보상 | 실제 수량의 시장가 합계 × 1.5, 은(약 2,250) |
| 보증금 | 시장가 합계 × 0.25 ÷ 스탈러 시장가, 올림, 최소 1 |
| 기한 | 4일 + 준비 6일 + 캐러밴 이동 일수, 10~40일 (수락 때부터) |
| 실패 | 보증금 몰수, 상업조합 우호도 −15, 5일 뒤 새 발주 |

**실종자 현장**: 본거지에서 3~10타일 떨어진 곳에 세력 없는 현장(`HD_HighContactLow_Hideout`, 무법자 은신처)이 생긴다. 현장 타일은 평지·작은 언덕만 고르고, 없으면 산악·통행 불가가 아닌 타일을 고른다(`HighContactSiteLayout.TryFindOpenSiteTile`).

은신처(2026-11-27 개편)는 29×23칸 터에 마당 십자(폭 3)를 사이에 두고 사분면마다 판자벽 건물 1채, 모두 4채다. 건물 크기는 7~11 × 6~9칸 무작위이고 마당 쪽으로 붙으며, 문 1개는 마당을 향한 두 벽 중 한쪽의 모서리가 아닌 곳에 난다. 용도(감옥·숙소·창고·작업장)는 사분면에 무작위로 배정한다. 바닥은 나무 판자, 지붕 있음, 횃불 1개씩. 감옥에는 침낭과 흙먼지, 숙소에는 침낭 3~5개, 창고에는 작은 선반 3~5개(60%에 목재·강철 10~30), 작업장에는 탁자와 의자가 있다. 마당 가운데 옆에 모닥불.

- 배치: 맵 중앙에서 가까운 순으로 터와 둘레 3칸에 물·바위·통행 불가 지형·두꺼운 지붕이 4% 이하이고 둘레에서 맵 가장자리로 갈 수 있는 곳을 고른다. 없으면 가장 덜 막힌 곳을 고른다. 고른 곳과 둘레 3칸은 물건·지붕(산 지붕 포함)을 걷고, 물·통행 불가 지형은 흙으로 바꾼다(`HighContactSiteLayout.FindSpot`·`Clear`, 외지인 연합 전파소와 공용).
- 건물은 모두 세력이 없다. 무법자 갱 세력은 상업조합이라, 예전에는 갱 소유 감방을 쏘면 상업조합 우호도가 떨어졌다.
- 감옥 문은 플레이어 세력 폰만 열 수 있다(`MapComponent_HighContactLowHideout`, `Building_Door.PawnCanOpen` 후처리). 갱이 감옥 안을 드나들지 않고, 풀려난 담당자는 플레이어 소속이라 나갈 수 있다.

담당자는 감옥 안에 있다. 베세니카 소속 `basicMemberKind`(`HD_WW_HelodUpperClass`) 폰으로, 무기·소지품 없이 무법자 갱 세력(`HD_OutlawGang.gangFaction`)의 포로다. 무법자 갱 9~11명(`OutlawGangReplacement.Generate`의 인원 지정판, GenStep `gangCount`. 매복 인원 `countRange`는 그대로)이 감옥과 그 둘레 1칸을 뺀 터 안, 마당 중심 14칸 안에 서고 마당 중심을 `LordJob_DefendPoint`(배회 10칸)로 지킨다. 무법자는 기존 규칙대로 폰 단위로만 플레이어와 적대한다. 현장은 12~28일 뒤 사라지고(맵이 생기면 멈춤), 맵은 바닐라처럼 6일 뒤 강제 철수한다.

- 풀어주기: 정착민으로 담당자를 우클릭하면 "풀어주기"가 나오고, 다가가 감방에서 풀어 준다(바닐라 "도움 제안"은 포로를 잡은 세력이 플레이어와 적대가 아니면 막히고 정착민으로 영구 합류시키므로 쓰지 않았다). 풀려난 담당자는 플레이어 소속이 되어 조종할 수 있다.
- 성공: 풀려난 담당자가 맵에 없게 되는 순간(캐러밴으로 떠남, 수송선 출발 등. 업혀 있거나 수송선에 실려 대기 중이면 아직 맵에 있음) 캐러밴·수송선에서 빠져 베세니카 소속으로 돌아가고 월드로 사라진다. 정착민으로 남지 않는다.
- 구출 실패(5일 뒤 재시도): 현장 만료, 풀어 주지 못한 채 플레이어 인간형 폰이 현장 맵에서 모두 사라짐(한 번이라도 도착한 뒤), 풀어 주지 못한 채 현장 맵이 닫힘.
- 담당자 사망: 죽인 쪽(`DamageInfo.Instigator`)이 플레이어 세력이면 LOW 루트 봉인, 그 밖이면 실패 후 1년(`GenDate.TicksPerYear`) 뒤 재시도. 출혈 등 가해자가 없는 사망은 일반 사망으로 본다.

디버그(`Helodrace/HIGH contact`): `LOW route: jump to step...`(잠긴 경로는 열고, 진행 중인 단계 퀘스트를 결과 없이 끝내고 고른 단계로 이동, 다음 검사에서 그 단계 퀘스트가 나온다. 바로 보려면 `Run next check now`), `LOW route: succeed current step`(현재 단계를 성공으로 처리, 실종자 단계는 구출 성공).

게임에서 확인하지 않음: 1.7에서 새 정의 로드, 단계 퀘스트 생성과 설명 규칙(`[lowFaction_name]`, `[contact_nameDef]` 등) 해석, 무전·스탈러 수락 판정과 차감, 연료 캐러밴 납품과 지급, 현장 생성(건물 4채·담당자·무법자 10명 배치, 산·물 회피, 세력 없는 현장 입장), 갱이 감옥 문을 열지 못하는지, 건물을 쏴도 우호도가 그대로인지, 무법자가 담당자를 공격하는지, 풀어주기 메뉴·작업, 맵 이탈 시 담당자 제거, 사망·봉인 판정, 실패 후 재시도 대기, 저장·불러오기 중 진행, 디버그 동작.

### 루트 사이의 관계

LOW·제국·외지인 연합 루트는 **배타적이지 않다**. 조건을 만족한 루트는 모두 동시에 진행할 수 있고, 한 루트를 고른다고 다른 루트가 닫히지 않는다. (예전의 "선택 편지에서 하나만 고르기"는 삭제했고, 경로마다 따로 열린다. 3절.)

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
| 4단계 배달 | 플레이어 본거지(메인 정착지) 근처의 버려진 물류창고(현장)에서 물품을 회수한 뒤, 멀리 있는 공개 거래 도시까지 캐러밴으로 가져간다. 양이 꽤 많다. |
| 제국 적대 | 해당 없음. 공통 라인은 제국 동맹이 시작 조건이다. |
| 로열티 없음 | 공통 라인에서는 제국 루트가 없다. 냉전기 라인은 제국이 필요 없으므로 로열티 없이도 제국 루트(3단계부터)가 있다. |

4단계 물품 (2026-11-27 변경): 약 150 kg. 샌드위치 패널을 빼고 그 질량(90 kg)만큼 전자 부품을 늘렸다(전자 부품 150개 추가). 질량 비율은 전자 부품 70%, 알루미늄 합금 30%. 화물 시장가는 약 6,500(전자 부품 32 × 175 + 알루미늄 합금 8 × 113)으로, 이전(약 1,460)보다 크게 높다. 물류창고에는 품목마다 약 5% 여유분을 둔다. 납품하고 남은 물건은 플레이어가 알아서 처리한다(회수하지 않음).

| 품목 | defName | 개당 질량 | 납품 수량 | 납품 질량 | 창고 수량 (+5%, 올림) |
| --- | --- | --- | --- | --- | --- |
| 전자 부품 | `HD_ElectronicComponent` | 0.6 kg | 175 | 105 kg | 184 |
| 알루미늄 합금 | `HD_AluminiumAlloy` | 0.4 kg | 113 | 45.2 kg | 119 |
| 합계 | | | | 150.2 kg | 약 158 kg |

#### 제국 루트 구현 (2026-11-26)

- 코드: `Source/Helodrace/ColdWar/HighContactRoute_Empire.cs`(단계 진행·공개 거래 도시 배치·편지·디버그), `HighContactEmpireQuests.cs`(무전 단계·은/금 지불, 원정·입국 심사 퀘스트, 도시 감시, 물류창고 GenStep)
- 정의: `Defs/ColdWar/HighContact_Empire.xml`(단계 퀘스트 4개, 현장 `HD_HighContactEmpire_Warehouse`와 GenStep)
- 텍스트: `Languages/*/Keyed/HighContact_Empire.xml`, 한국어 `DefInjected/QuestScriptDef·SitePartDef/HighContact_Empire.xml`
- 공용 프레임워크 파일과 LOW 루트 파일은 바꾸지 않았다. LOW의 공개 부품 중 무전기 판정(`QuestPart_HighContactLowRadio.HasPoweredRadio`)과 생산 발주의 화폐 판정·차감(`ContractMoney.Available/TryTake`)을 그대로 쓴다.

LOW 루트와 같은 방식이다. 단계마다 퀘스트 하나를 내고(`GiveStepQuest`), 끝나면 결과에 따라 다음 단계로 가거나 기다린다. 단계 퀘스트는 무작위로 나오지 않는다(`rootSelectionWeight` 0, 슬레이트 플래그 `highContactEmpireAllowed`가 있어야 실행). 낼 수 없으면 1일 뒤 다시 시도한다.

| 단계 | 퀘스트 | 방식 | 성공 후 |
| --- | --- | --- | --- |
| 1 목격 보고 | `HD_Quest_HighContactEmpire_Sightings` | 무전 단계, 지불 없음 | 편지(MQ-1은 제국의 적 베세니카의 무장하지 않은 정찰 드론, 베세니카는 소수의 거대한 성벽 도시로 이루어진 중앙집권 국가이며 공개 거래 도시로만 외부인을 상대함) → 바로 2 |
| 2 비공식 거래 | `HD_Quest_HighContactEmpire_OffTheRecord` | 무전 단계, 은 1000 상당 | 공개 거래 도시를 정하고 편지(위치 표시) → 3 |
| 3 원정 | `HD_Quest_HighContactEmpire_Expedition` | 자동 수락, 도시에 캐러밴 도착 | 편지(출입국 사무소가 맡길 일이 있음) → 4 |
| 4 입국 심사 | `HD_Quest_HighContactEmpire_BorderControl` | 자동 수락, 물류창고 현장 + 도시에 화물 납품 | 곧바로 5 |
| 5 신뢰 | 퀘스트 없음 | — | `Complete(true)`, 인트라넷 접근, 편지 |

냉전기(짧은) 라인은 3단계에서 열리고, 열리자마자 공개 거래 도시를 정해 원정 퀘스트를 낸다. 로열티가 없어도 된다(3단계부터는 제국을 참조하지 않는다). 이 라인은 제국을 거치지 않으므로 경로 이름이 "공개 거래 도시를 통해 / through the public trade city"다(`HighContactRouteDef.shortLineLabel`, 2026-11-27). 짧은 라인에서는 시작 퀘스트의 경로 목록과 경로 편지가 이 이름을 쓴다(`LabelCapFor(line)`). defName·코드 이름은 그대로 `Empire`다.

**무전 단계** (1·2): 수락이 곧 무전 연락이다. 본거지 맵에 전원이 들어온 `HD_Radio`(정착민 소유)가 있어야 한다. 2단계는 같은 맵의 창고·거주 구역에 은과 금(금은 시장가 `BaseMarketValue`, 기본 10으로 환산)이 합쳐 은 1000 상당 이상 있어야 하고, 공개 거래 도시를 놓을 수 있어야 한다(아래 배치 규칙). 수락할 때 **은부터** 가져가고, 모자란 만큼 금을 올림해 가져간다(기본값). 제안 만료는 없다.

**공개 거래 도시 배치** (기본값):

| 항목 | 기본값 |
| --- | --- |
| 기준 위치 | 플레이어 본거지(지표면, 가장 먼저 만든 본거지 맵) |
| 월드 맵 폭 | 본거지 층의 타일을 두 번 훑어(본거지에서 가장 먼 타일 → 그 타일에서 가장 먼 타일) 얻은 최대 거리. 생성된 지역(행성 범위)의 폭이다. |
| 목표 거리 | 폭 × 1/4, 최소 10타일. 목표의 0.8~1.25배 안에서 새 정착지를 둘 수 있고(`TileFinder.IsValidTileForNewSettlement`) 캐러밴으로 갈 수 있는 타일 하나를 무작위로 고른다. |
| 새 도시 | 그 타일에 베세니카 정착지를 새로 만든다(이름은 세력의 정착지 이름 규칙). 이후 일반 베세니카 정착지와 같다(방어·포격 지원 포함). |
| 대체 | 그런 타일이 없으면 캐러밴으로 갈 수 있는 기존 베세니카 정착지 중 거리가 목표에 가장 가까운 것 |
| 시점 | 2단계 성공 때(짧은 라인은 3단계가 열릴 때). 경로가 도시를 저장하고, 도시가 사라지거나 다른 세력 것이 되면 3·4단계 퀘스트가 실패하고 3단계로 돌아가 새 도시를 정한다. |

**도착·납품 판정** (`QuestPart_HighContactEmpireCity`, 250틱마다): 플레이어 캐러밴이 도시 타일에 있고 **베세니카가 플레이어와 적대가 아닐 때만** 인정한다. 적대 중에 캐러밴이 도시에 있으면 "받아들이지 않는다"는 메시지만 나오고(캐러밴마다 한 번), 공격으로 처리하지 않는다. 베세니카는 `naturalEnemy`·`permanentEnemy`가 false라 보통 중립으로 시작하며, 경로는 관계를 바꾸지 않는다(기본값). 원정은 도착만으로 성공이다. 입국 심사는 도착한 캐러밴의 소지품에 납품 수량이 모두 있으면 **자동으로** 가져가고 성공한다(확인 창 없음, 기본값). 모자라면 부족한 품목·수량을 메시지로 알린다. 수송선이 도시 타일에 내려 캐러밴이 되는 경우도 같다.

**물류창고 현장** (2026-11-27 개편): 세력 없는 현장(`HD_HighContactEmpire_Warehouse`)은 본거지에서 공개 거래 도시까지의 캐러밴 월드 경로 중 30~70% 구간(`pathFraction`, 양 끝 제외)의 타일에 생긴다. 통행할 수 있고 물이 아니며 다른 월드 오브젝트가 없는 타일 중 평지·작은 언덕을 먼저, 없으면 나머지에서 무작위로 고른다. 경로를 못 구하거나 놓을 곳이 없으면 예전처럼 본거지 2~6타일(`tileDistance`, 산악 회피)에 둔다. 캐러밴은 본거지 → 창고 → 도시로 이어 간다.

창고는 21×15칸 강철 벽 창고와 그 앞 하역장(콘크리트 6×4)이다. 바닥 콘크리트, 지붕 있음. 남쪽 벽 가운데 4칸은 문이 떨어져 나간 하역구이고, 동쪽 또는 서쪽 벽에 직원용 문이 있다. 모서리를 뺀 벽은 6% 확률로 무너져 잔해만 있다. 직원용 문 반대쪽 북쪽 모서리에 사무실(6×5, 문, 탁자·의자·작은 선반, 흩어진 서류)이 있다. 창고 안에는 동서로 선반(2×1) 줄이 3칸 간격으로 놓이고, 가운데 통로와 사무실 둘레는 비운다. 선반 10%는 무너져 강철 잔해와 파편이 있고, 남은 선반은 내구도 45~95%다. 화물(납품 수량 × 1.05 올림: 전자 부품 184, 알루미늄 합금 119)은 선반에 올리고, 몇 더미(최대 3)는 하역구 앞 바닥에 둔다. 남은 선반 칸의 35%(`fillerShare`)에는 천·목재·강철 5~20개가 있다. 배치는 LOW 은신처와 같은 공용 배치(`HighContactSiteLayout.FindSpot`·`Clear`, 둘레 3칸)라 산·물 속에 생기지 않는다. 경비·적은 없다. 현장은 만료되지 않으며, 납품은 창고 물건이 아니어도 수량만 맞으면 된다(플레이어가 직접 만든 물건도 인정). 남은 물건은 회수하지 않는다. 퀘스트가 끝날 때 맵이 생기지 않은 현장은 지운다.

디버그(`Helodrace/HIGH contact`): `Empire route: jump to step...`(잠긴 경로는 열고, 진행 중인 단계 퀘스트를 결과 없이 끝내고 고른 단계로 이동. 3·4단계는 다음 검사 때 도시가 없으면 정한다. 바로 보려면 `Run next check now`), `Empire route: succeed current step`(현재 단계를 성공으로 처리, 2단계는 도시를 정함), `Empire route: log public trade city`(도시 이름·타일·본거지에서의 거리, 없으면 배치 가능 여부).

게임에서 확인하지 않음: 1.7에서 새 정의 로드, 단계 퀘스트 생성과 설명 규칙(`[empireFaction_name]`, `[cityLabel]`, `[cargoList]` 등) 해석, 무전·은/금 수락 판정과 차감, 월드 폭 계산·도시 배치 결과(거리·위치·소요 시간, 큰 월드에서 걸리는 시간), 새 베세니카 정착지 생성과 이름, 캐러밴 도착 판정과 적대 시 메시지, 창고 현장 생성(벽·지붕·화물 배치, 입장), 자동 납품과 차감, 도시 소실 시 3단계 복귀, 인트라넷 연결, 저장·불러오기 중 진행, 로열티 없는 냉전기 라인, 디버그 동작.

### 외지인 연합 루트

공통 라인:

| 단계 | 이름 | 내용 |
| --- | --- | --- |
| 1 | 접촉 / Contact | 외지인 연합에 MQ-1에 대해 묻는다. 그 과정에서 베세니카에는 매우 큰 정착지(외지인이 보기에는 도시)가 소수 있다는 특이한 점을 듣는다. 베세니카와 연결하고 싶다는 뜻을 미리 전한다. |
| 2 | 공동 투자 / Joint Venture | 시간이 지난 뒤, 연합 구성원 일부가 베세니카와의 교역을 추진하고 있다는 소식을 듣는다. 사모펀드처럼 자원을 모으는 중이며, 플레이어가 바닐라 자원을 출자하면 공동 교역에 참여시켜 주겠다고 제안한다. |
| 3 | 도청 / Wiretap | 베세니카 전파소에 몰래 접근해 전파 분석 장비를 설치하고 빠져나온다. |
| 4 | 중계망 / Relay Network | 분석한 주파수 정보를 바탕으로 그 대역의 중계기를 약 3개 지점에 설치한다. |
| 5 | 교역 협력 / Trade Partnership | 외지인 연합의 연락을 받고 공동 교역에 참여한다. 베세니카와 거래 관계를 맺고 인트라넷에 가입한다. |

냉전기 라인: 2-C → 4 → 5단계로 진행한다. 2-C는 공통 1·2단계를 합친 단계로, 이름은 **투자자 / Investor**다. 헤로드는 베세니카의 상용 대역이 HAM 대역이라는 것을 이미 알고 있으므로 3단계(도청)를 건너뛰고 바로 4단계로 간다.

세부 결정 (2026-11-25 사용자 확인):

| 항목 | 결정 |
| --- | --- |
| 진입 조건 | 공통은 외지인 연합 동맹(우호도 75 이상). 냉전기는 조건 없이 시작 퀘스트(불청객) 직후 2-C(투자자)부터. |
| 1→2단계 대기 | 5~8일(무작위). |
| 2단계 출자 | 합계 은 1500 언저리 가치. 받는 자원: 부품(`ComponentIndustrial`), 강철(`Steel`), 은(`Silver`), 플라스틸(`Plasteel`), 뉴트로아민(`Neutroamine`), 화학연료(`Chemfuel`). |
| 3단계 전파소 | 기존 정찰 퀘스트(`HD_Recon_Covert`, `Source/Helodrace/Recon/ReconMission.cs`)의 발각도 판정을 쓰고, 현장은 새로 만든다. 새 형태의 베세니카 기지: 외벽으로 둘러싸고 정문에 차량 출입구를 두며, CROWS 몇 대와 그 컴퓨터(`HD_CrowsComputer`)가 지킨다. 연합이 준 분석 장비를 표시 지점에 설치하고 발각되지 않은 채 맵을 벗어나면 성공. 발각되면 실패, 5일 뒤 재시도. |
| 4단계 중계기 | 본거지와 베세니카 정착지 사이의 월드 맵 지점 3곳에 캐러밴으로 가져가 설치한다. 중계기는 나중에 다른 곳에도 쓸 수 있도록 아이템으로 만든다. 연합이 3개를 기본으로 주고, 잃어버려도 실패하지 않도록 플레이어도 제작할 수 있다. |

| 5단계 보상 | 2단계 출자금의 원금에 추가금을 더해 돌려받고, 인트라넷에 무료로 가입한다(LOW 루트의 연결비 없음). |
| 중계기 재료 | 전자 부품(`HD_ElectronicComponent`) + 알루미늄 합금(`HD_AluminiumAlloy`) + 탄소강(`HD_CarbonSteel`). 중계기 아이템과 제작법은 아직 만들지 않는다. |

5단계 추가금: 원금의 20%(출자금 × 1.2를 돌려받는다).

미정 (나중에 정함): 중계기 재료 수량·연구·작업대.

#### 외지인 연합 루트 구현 (2026-11-26)

- 코드: `Source/Helodrace/ColdWar/HighContactRoute_Union.cs`(단계 진행·출자금·상환·편지·디버그), `HighContactUnionQuests.cs`(무전 단계·출자, 중계망), `HighContactUnionWiretap.cs`(도청 퀘스트·감시, 전파소 GenStep, 장비 설치 작업, CROWS 조작병 AI)
- 정의: `Defs/ColdWar/HighContact_Union.xml`(단계 퀘스트 6개, 분석 장비 `HD_HighContactUnion_AnalysisKit`, 신호 콘솔 `HD_HighContactUnion_SignalConsole`, 현장 `HD_HighContactUnion_Station`과 GenStep, 작업 `HD_HighContactUnion_InstallAnalyzer`, 임무 `HD_HighContactUnion_OperateCrows`, 월드 표식 `HD_HighContactUnion_RelayPoint`)
- 텍스트: `Languages/*/Keyed/HighContact_Union.xml`, 한국어 `DefInjected/QuestScriptDef·ThingDef·SitePartDef·JobDef·WorldObjectDef/HighContact_Union.xml`
- 공용 프레임워크 파일과 LOW·제국 루트 파일은 바꾸지 않았다. LOW의 무전기 판정(`QuestPart_HighContactLowRadio.HasPoweredRadio`), 제국의 본거지 맵(`HighContactRoute_Empire.HomeMap`), 생산 발주의 물품 판정·차감·생성(`ContractMoney.Available/TryTake/Make`)을 그대로 쓴다.
- 바꾼 공용 파일 2곳(최소한):
  - `Source/Helodrace/Recon/ReconMission.cs`: 정찰 퀘스트의 발각도 계산(시야·청각·빛·엄폐·움직임·크기, 감쇠)과 적 경보를 공개 정적 클래스 `CovertDetection`으로 뺐다. 정찰 퀘스트는 같은 함수를 부르므로 동작이 같다. 도청이 같은 판정을 쓰기 위해서다.
  - `Source/Helodrace/ModernWar/CrowsWeaponMount.cs`: `Building_Crows.InstallWeaponNow(CrowsWeaponDef)`를 추가했다(장착 마무리 코드를 `FinishInstallation`으로 묶어 `AddMountingWork`와 공유). 기존 장착은 플레이어 소유 진지에서 자재·작업을 거쳐야만 끝나므로, 다른 세력의 맵 생성에서 화기가 달린 진지를 놓으려면 필요하다.

LOW·제국 루트와 같은 방식이다. 단계마다 퀘스트 하나를 내고(`GiveStepQuest`), 끝나면 결과에 따라 다음 단계로 가거나 기다린다. 단계 퀘스트는 무작위로 나오지 않는다(`rootSelectionWeight` 0, 슬레이트 플래그 `highContactUnionAllowed`가 있어야 실행). 낼 수 없으면 1일 뒤 다시 시도한다.

| 단계 | 퀘스트 | 방식 | 성공 후 |
| --- | --- | --- | --- |
| 1 접촉 | `HD_Quest_HighContactUnion_Contact` | 무전 단계, 지불 없음 | 편지(베세니카에는 매우 큰 성벽 도시가 소수 있음, 연결 의사를 전함), 5~8일 대기 → 2 |
| 2 공동 투자 | `HD_Quest_HighContactUnion_JointVenture` | 무전 단계, 물품 출자 은 1500 상당 | 편지(전파소 도청이 필요함) → 3 |
| 2-C 투자자 | `HD_Quest_HighContactUnion_Investor` | 무전 단계, 물품 출자 은 1500 상당 | 편지(헤로드는 교역 대역이 HAM 대역임을 앎) → 4 |
| 3 도청 | `HD_Quest_HighContactUnion_Wiretap` | 자동 수락, 분석 장비 투하 + 전파소 현장 | 편지(교역은 HAM 대역, 중계기가 필요함) → 4. 실패 시 5일 뒤 새 퀘스트 |
| 4 중계망 | `HD_Quest_HighContactUnion_RelayNetwork` | 자동 수락, 월드 지점 3곳에 캐러밴 | 편지(연합이 베세니카에 연락 시도), 1~3일 대기 → 5 |
| 5 교역 협력 | `HD_Quest_HighContactUnion_TradePartnership` | 무전 단계, 지불 없음 | 출자금 × 1.2 은을 투하 캡슐로 받음, `Complete(true)`(인트라넷, 연결비 없음), 편지 |

**연합 세력**: 동맹(우호도 75 이상)인 `OutlanderCivil` 세력을 먼저 고르고, 없으면 우호도가 가장 높은 외지인 연합을 고른다(짧은 라인은 동맹이 필요 없다). 한 번 고른 세력은 사라지지 않는 한 계속 쓴다. 열린 경로는 닫히지 않으므로 나중에 동맹이 깨져도 진행한다(기본값). 월드에 외지인 연합이 하나도 없으면 1일마다 다시 시도하며 멈춰 있다.

**무전 단계** (1·2·2-C·5): 수락이 곧 무전 연락이다. 본거지 맵에 전원이 들어온 `HD_Radio`(정착민 소유)가 있어야 한다. 제안 만료는 없다.

**출자** (2·2-C, 기본값): 무전기가 있는 본거지 맵의 창고·거주 구역에 받는 물품이 시장가(`BaseMarketValue`) 합계 은 1500 이상 있어야 수락할 수 있다. 수락할 때 퀘스트 정의의 `investmentGoods` 순서(강철, 화학연료, 플라스틸, 부품, 뉴트로아민, 은)로 금액이 찰 때까지 가져간다. 덩치 큰 원자재부터 가져가고 은은 마지막이다. 마지막 품목은 개 단위로 올림하므로 1500을 조금 넘을 수 있고, 실제로 가져간 가치 전부가 원금이 된다. 퀘스트 설명에 순서와 개당 가치가 나온다.

**도청** (2026-11-27 개편: 설치 구역, 교전 실패, 절차적 전파소, 배치):

| 항목 | 기본값 |
| --- | --- |
| 분석 장비 | 수락하면 본거지 교역 투하 지점에 투하 캡슐로 1개 온다(`HD_HighContactUnion_AnalysisKit`, 6 kg, 거래 불가). 퀘스트가 실패하거나 끝나면 설치하지 않은 장비는 사라진다. |
| 현장 | 본거지에서 4~12타일, 베세니카 소속 현장 `HD_HighContactUnion_Station`. 타일은 평지·작은 언덕만 고르고, 없으면 산악·통행 불가가 아닌 타일(`HighContactSiteLayout.TryFindOpenSiteTile`). 15~25일 뒤 사라지고(맵이 생기면 멈춤), 사라지면 실패. |
| 전파소 | 아래 "전파소 절차적 생성". |
| CROWS II | 4대, 외벽 안 골목에 네 모서리 또는 정문 쪽 두 모서리 + 양 옆벽 중간(무작위). 화기 M240B(`HD_CrowsWeapon_M240B`), 탄약 가득, 각자 통제실 컴퓨터에 연결. 처음에는 전파소 중앙을 향한다. |
| 경비 | 현대 소총수(`HD_MW_HelodRifleman`) 5~7명이 전파소 중앙을 지키고(`LordJob_DefendPoint`, 배회 10칸), 컴퓨터마다 1명씩 4명이 조작 임무(`HD_HighContactUnion_OperateCrows`)로 앉아 있다. 베세니카가 플레이어와 적대일 때만 실제로 쏜다. |
| 설치 | 설치 구역은 전파소 외벽과 그 바깥 8칸까지의 직사각형(`installZoneMargin`, 맵 안으로 자름)이다. 외벽 바깥과 마당 안 모두 된다. 장비를 소지품(또는 들고 있는 물건)으로 가진 정착민으로 구역 안의 칸을 우클릭 → "여기에 분석 장비 설치". 그 칸으로 가서 600틱(10초) 작업. 장비가 없으면 메뉴에 이유가 나오고, 설 수 없거나 갈 수 없는 칸이면 경로 없음. 신호 콘솔은 무전실의 장식으로 남는다. |
| 표시 | 플레이어가 맵에 처음 들어오면 편지가 전파소를 가리키며 설치 구역을 알린다. 장비를 설치하기 전까지 그 맵을 보고 있으면 구역 경계선이 그려진다(`MapComponent_HighContactUnionStation`). 경고(알림)에 설치 여부와 발각도가 나온다. 안개는 걷지 않는다. |

발각 판정은 정찰 퀘스트(`HD_Recon_Covert`)와 같다(`CovertDetection`, 60틱마다 검사, 4번에 1번 탐지 계산, 100이면 발각). 관찰자는 베세니카 폰(관계와 무관)과 플레이어에게 적대인 폰이고, 여기에 **CROWS II 카메라**가 더해진다. 카메라는 진지와 연결된 컴퓨터에 전원이 들어와 있을 때, 포탑이 향한 방향 기준 90° 부채꼴 안 30칸까지 사람처럼 보며(청각 없음), 조작병이 없어도 본다(기본값). 포탑이 유휴 회전하면 부채꼴도 함께 돈다. 발전기를 멈추면 카메라도 꺼진다.

| 결과 | 조건 |
| --- | --- |
| 성공 | 장비를 설치한 뒤 플레이어 인간형 폰(과 정착지 기계)이 모두 맵을 벗어남 |
| 실패, 5일 뒤 재시도 | 발각도 100, 교전(플레이어 폰이 누군가를 공격, 또는 플레이어 폰이 다침, 또는 다른 폰·포탑이 플레이어 쪽을 공격), 장비를 설치하지 않고 맵을 벗어남, 장비 소실, 현장 만료 |

발각·교전으로 실패하면 베세니카가 적대일 때 경비가 공격하러 오고(정찰 퀘스트의 적 경보), 적대가 아니면 떠나라는 명령만 받는다. 우호도는 바꾸지 않는다(기본값). 교전은 60틱마다 직전 검사 이후의 공격·피해 기록(`lastAttackTargetTick`, `lastHarmTick`, 포탑 `LastAttackTargetTick`)으로 판정한다.

**전파소 절차적 생성** (`GenStep_HighContactUnionStation`, 2026-11-27): 고정된 틀 안에서 크기·방향·건물 배치를 무작위로 정한다. 배치는 정문 벽을 기준으로 한 좌표(벽을 따라 u, 정문에서 안쪽으로 v)로 짓고, 고른 정문 방향에 맞춰 돌린다.

| 항목 | 내용 |
| --- | --- |
| 외벽 | 가로 31~37 × 세로 25~31칸(`widthRange`·`heightRange`), 강철 벽, 바닥 콘크리트. 배치는 맵 중앙에서 가까운 순으로 외벽과 둘레 4칸에 물·바위·통행 불가 지형·두꺼운 지붕이 4% 이하이고 맵 가장자리로 갈 수 있는 곳(`HighContactSiteLayout.FindSpot`). 없으면 가장 덜 막힌 곳. 고른 곳과 둘레 4칸은 물건·산 지붕을 걷고 물·통행 불가 지형을 흙으로 바꾼다. |
| 정문 | 바깥 3칸이 맵 가장자리로 이어지는 벽 중 무작위 한 면(없으면 남쪽). 5칸 폭 차량 출입구와 그 옆 문 1개. 정문에서 뒷줄 건물 앞까지 5칸 폭 포장 도로. |
| 안쪽 구획 | 외벽 한 칸 안쪽 전선 고리(빈 칸에만, 맨 마지막에 깖), 그 안쪽 2칸 골목(CROWS II), 그 안쪽부터 건물. 전력을 쓰는 물건은 방의 외벽 쪽에 둬서 전선 고리에서 6칸 안에 든다. |
| 뒷줄 | 뒷벽 골목 앞에 깊이 6~8칸. 통제실(폭 11, CROWS 컴퓨터 4대, 조작 위치는 마당 쪽)과 무전실(폭 9, 신호 콘솔, 탁자)을 무작위 순서·간격으로 둔다. 창고가 뽑혔고 폭이 남으면(외벽 폭 36 이상) 뒷줄에 창고도 둔다. 문은 마당 쪽 벽에 1개. |
| 옆 건물 | 도로 양옆, 정문 골목과 뒷줄 사이. 한쪽(무작위)은 발전실(폭 6, 화학연료 발전기 2대, 연료 가득), 다른 쪽은 선택 건물 하나. 문은 도로 쪽 벽. |
| 선택 건물 | 숙소(침대), 창고(작은 선반 6개 중 절반에 강철 15~40 또는 부품 1~4), 차고(폭 8, 문 없이 3칸 차량 출입구, 기름 얼룩) 중 1~2개를 뽑아 남는 자리(뒷줄 창고 자리, 옆 자리)에 넣는다. 자리가 없으면 뺀다. |
| 초소 | 모래주머니 L자 2~4개(`postCount`). 도로 양옆 3·5·7칸, 정문 쪽·가운데·뒷줄 앞 줄의 후보 중 건물·도로에서 떨어지고 서로 5칸 넘게 떨어진 곳. |
| 지붕·문 | 건물마다 지붕, 문은 세력 없음(경비와 플레이어 모두 연다). 조명 없음. |

배치 판정은 회전한 다칸 건물이 방 안에 다 들어가고(조작 칸 포함) 빈 땅에 서도록 지정 칸에서 2칸 안을 찾는다(`Fit`).

**중계망** (기본값): 본거지(`HomeMap`)에서 캐러밴으로 갈 수 있는 가장 가까운 베세니카 정착지까지 월드 경로를 구하고, 경로를 4등분하는 세 지점(양 끝 제외, 다른 월드 오브젝트가 없는 가장 가까운 경로 타일)에 표식 `HD_HighContactUnion_RelayPoint`를 둔다. 플레이어 캐러밴이 표식 타일에 멈춰 있으면(이동 중이 아님) 250틱 안에 중계기가 설치되고 표식이 사라진다. 세 곳을 모두 설치하면 성공한다. 기한·실패는 없다. 갈 수 있는 베세니카 정착지가 없으면 1일마다 다시 시도한다.

**중계기 아이템 연결 지점** (사용자 요청으로 아직 만들지 않음): 지금은 연합이 준 중계기 3개를 아이템이 아닌 퀘스트 상태로 다룬다(표식 3곳 = 중계기 3개). 제작 가능한 중계기 아이템(재료: 전자 부품 `HD_ElectronicComponent` + 알루미늄 합금 `HD_AluminiumAlloy` + 탄소강 `HD_CarbonSteel`, 수량·연구·작업대 미정)을 추가할 때는 다음 두 곳만 바꾼다.
1. `QuestPart_HighContactUnionRelays.TryInstall`(`HighContactUnionQuests.cs`): 캐러밴 소지품(`CaravanInventoryUtility.AllInventoryItems`)에서 중계기 1개를 꺼내 없애고, 없으면 설치하지 않고 메시지를 낸다.
2. `QuestNode_Root_HighContactUnionRelays.RunInt`: 연합이 주는 중계기 3개를 본거지에 투하 캡슐로 보낸다(도청의 분석 장비처럼 `quest.DropPods`, 단 퀘스트가 끝나도 남도록 `destroyItemsOnCleanup: false`). 잃어버리면 플레이어가 만든 중계기로 대신할 수 있다.

**교역 협력 상환**: 원금 × 1.2(올림)를 은으로 본거지 교역 투하 지점에 투하 캡슐로 보내고, 인트라넷을 연다(`Complete(true)`). 원금은 2·2-C 퀘스트에서 실제로 가져간 가치이며 경로에 저장된다. 디버그로 출자를 건너뛰면 원금을 1500으로 본다.

디버그(`Helodrace/HIGH contact`): `Union route: jump to step...`(잠긴 경로는 열고, 진행 중인 단계 퀘스트를 결과 없이 끝내고 고른 단계로 이동, 다음 검사에서 그 단계 퀘스트가 나온다. 바로 보려면 `Run next check now`), `Union route: succeed current step`(현재 단계를 성공으로 처리, 대기 포함), `Union route: log state`(경로 상태, 연합 세력, 원금·상환액, 중계 지점 계획).

정한 기본값 요약: 출자 물품 순서와 올림, 도청 현장 거리·기한·배치·경비 수·CROWS 화기·카메라 시야(30칸, 90°, 조작병 불필요)·설치 시간, 중립 베세니카에 발각되어도 우호도 변화 없음, 설치하지 않고 떠나면 실패, 중계 지점 위치 규칙(가장 가까운 베세니카 정착지까지 경로 4등분)과 정지 즉시 설치, 4→5단계 대기 1~3일, 동맹이 깨져도 계속 진행.

게임에서 확인하지 않음: 1.7에서 새 정의 로드(`DutyDef`, `WorldObjectDef`, 콘솔·장비 ThingDef), 단계 퀘스트 생성과 설명 규칙(`[unionFaction_name]`, `[goodsList]`, `[settlementLabel]` 등) 해석, 무전·출자 판정과 차감, 분석 장비 투하 편지, 전파소 생성(배치·전력 연결·발전기·CROWS 화기 장착과 컴퓨터 연결·포탑 방향·경비와 조작병 배치), 중립 세력 현장 입장, 조작병이 컴퓨터에 앉아 있는지, 적대 시 CROWS 사격, 카메라 부채꼴과 포탑 유휴 회전, 발각도 진행(난이도), 설치 메뉴·작업, 성공·실패 판정과 5일 재시도, 월드 경로 계산과 중계 지점 위치, 캐러밴 정지 시 설치, 상환 투하, 인트라넷 연결, 저장·불러오기 중 진행(조작병 임무 복원 포함), 디버그 동작. 정찰 퀘스트는 판정 코드를 옮기기만 했지만 게임에서 다시 확인하지 않았다.

## 베세니카 정착지 (2026-11-25 구현)

베세니카는 정착지 수가 적은 대신 하나하나가 크고 경비가 매우 삼엄한 도시다.

| 항목 | 기존 | 현재 | 위치 |
| --- | --- | --- | --- |
| 정착지 생성 가중치 | 1 | 0.3. 월드 생성 때 세력마다 첫 정착지 1개는 그대로 생기고, 추가 정착지 배분 몫만 약 1/3로 준다. | `HD_HelodCivilHighFaction.settlementGenerationWeight` |
| 기지 영역 | 34~38칸 정사각형 | 사방으로 12칸씩 넓혀 58~62칸(맵 안으로 자름) | `SettlementDefenseExtension.baseExpansion` |
| 방어 병력 포인트 | 1150~1600 | 5000~7000. 현재 정착지 병력은 현대 소총수(`HD_MW_HelodRifleman`, 155점)뿐이라 약 32~45명 | `pawnPoints`, 새 `Settlement` 폰 그룹 |
| 외곽 방어선 | 폭 2~4, 포탑·박격포 소수 | 폭 4, 미니 포탑 6~8, 유인 박격포 2~3 | `edgeDefenseWidth`, `edgeDefenseTurrets`, `edgeDefenseMortars` |

- 구현: `Source/Helodrace/Helod/SettlementDefense.cs`. `SymbolResolver_Settlement.Resolve`의 Harmony prefix가 세력 정의의 `SettlementDefenseExtension`을 읽어 위 값을 넣는다. 다른 쪽에서 이미 정한 값(`settlementPawnGroupPoints` 등)은 덮어쓰지 않는다.
- 베세니카에는 `Settlement` 폰 그룹이 없었다. 바닐라 정착지 생성은 이 그룹으로 방어 병력을 만들므로 현대 소총수 그룹을 새로 넣었다.
- 같은 심볼 해석기를 쓰는 베세니카 소속 퀘스트 현장도 같은 규모와 경비가 된다.
- 게임에서 확인하지 않음: 실제 월드 생성에서 베세니카 정착지 수, 기지 크기·병력 수·포탑 배치, 생성 시간과 공격 난이도.

### 베세니카 정착지 포격 지원

플레이어가 베세니카 정착지를 공격하면 정착지가 맵 밖의 155mm 포대에 포격을 요청한다(`Source/Helodrace/Helod/SettlementFireSupport.cs`, `MapComponent_SettlementFireSupport`). 수치는 `HD_HelodCivilHighFaction`의 `SettlementFireSupportExtension`에 있다.

| 항목 | 값 |
| --- | --- |
| 조건 | 맵이 베세니카 정착지이고 베세니카가 플레이어와 적대, 맵에 쓰러지지 않은 플레이어 폰(또는 플레이어 손님)이 있음. 250틱마다 검사. |
| 첫 요청 | 공격자를 처음 본 뒤 1,250틱(30초). 이후 2,500틱(1시간)마다 한 번. |
| 포탄 | M107 155mm 고폭탄(`HD_155mmShell_M107HE`). 요청 후 600틱 뒤 첫 탄, 3회 일제사격 × 2발, 사이 180틱, 산포 7칸. 기존 세력 포격(`MapComponent_HelodMortarSupport.QueueBarrage`)을 쓴다. |
| 탄 진입 방향 | 베세니카의 가장 가까운 다른 정착지(포대 위치) 쪽 맵 가장자리. 다른 정착지가 없으면 임의의 가장자리. |
| 목표 | 안전한 공격자 위치 중 반경 8칸 안의 공격자가 가장 많은 곳. |
| 안전거리 | 조준점 30칸 안에 베세니카 폰이나 베세니카와 적대하지 않는 세력의 폰(쓰러진 폰 포함, 야생 동물 제외)이 있으면 쏘지 않는다. 12칸 안에 베세니카 건물이 있어도 쏘지 않는다. 두꺼운 지붕 아래 공격자도 고르지 않는다. 조건을 만족하는 곳이 없으면 그 회차는 쏘지 않고 다음 주기를 기다린다. |
| 알림 | 맵에서 처음 쏠 때 위협 편지, 이후에는 메시지. |

- 안전거리는 요청 시점에만 검사한다. 탄이 떨어지기까지 약 10~30초 사이에 수비대가 조준점 쪽으로 움직이면 맞을 수 있다. 155mm 파편 반경(22칸, 일부 34칸)을 고려해 30칸으로 잡았다.
- 게임에서 확인하지 않음: 실제 공격 중 요청 주기·목표 선택·탄착, 수비대 피해 여부, 저장·불러오기 후 주기 유지.

## 3. 라인·시작 퀘스트·경로 (공용 프레임워크, 2026-11-25 구현)

### 시나리오 라인

숨은 시나리오 부품 `HD_HighContactLine`(`ScenPart_HighContactLine`, `canBePlayerAddedRemoved` false, `visible` false, 요약 없음)의 `line` 값으로 정한다. 부품이 없으면 공통 라인이다.

| 라인 | `HighContactLine` | 시나리오 | 시작 퀘스트 |
| --- | --- | --- | --- |
| 공통 | `Common` | 부품 없음(서부개척, 대전기, 바닐라, 그 밖) | `HD_Quest_HighContact_Common` 미확인 비행체 / Unidentified Aircraft |
| 냉전기 | `ColdWar` | `HD_Scenario_Caravan` | `HD_Quest_HighContact_ColdWar` 불청객 / Uninvited Guest |
| 현대 | `Modern` | 아직 없음 | 설계 전까지 냉전기와 같게 동작(같은 시작 퀘스트, 같은 진입 단계) |

라인은 시작 퀘스트가 나올 때 `GameComponent_HighContact.Line`에 저장되고 이후 바뀌지 않는다.

### 시작 퀘스트

실제 퀘스트(`QuestScriptDef`)라서 퀘스트 탭에 보인다. `rootSelectionWeight` 0, `isRootSpecial`, `autoAccept`이며, 루트 노드 `QuestNode_Root_HighContactLine`은 컴포넌트가 슬레이트에 넣는 허가 표시(`highContactLineAllowed`)가 있을 때만 실행된다(디버그 "Start Helodrace quest..." 목록에서는 실행 불가로 나온다). 퀘스트에는 `QuestPart_HighContactLine` 하나만 있고, 이 부품의 `DescriptionPart`가 설명 아래에 경로마다 한 줄씩 현재 상태를 보여 준다.

| 경로 상태 | 표시 |
| --- | --- |
| `Locked` | 아직 열리지 않음 + 경로의 공통 라인 진입 조건 |
| `Active` | 현재 단계 이름 |
| `Completed` | 완료 |
| `Sealed` | 영구히 닫힘 |

인트라넷이 연결되면 그 사실도 한 줄 나온다. 모든 경로가 `Completed` 또는 `Sealed`가 되면 시작 퀘스트가 성공으로 끝난다. 공통 라인에서 끝내 열리지 않는 경로가 있으면 퀘스트는 계속 열려 있다.

### 경로

`HighContactRouteDef`(정의 3개)가 경로 목록이다. 컴포넌트는 시작 퀘스트를 낼 때 정의마다 경로 객체(`routeClass`)를 하나 만들어 저장하고(`ExistsOn(line)`이 거짓이면 만들지 않음), **1시간마다** 모든 경로를 검사한다. 경로는 배타적이지 않다.

| 경로 | 정의 | 공통 라인 진입 | 공통 진입 단계 | 짧은 라인 진입 단계 |
| --- | --- | --- | --- | --- |
| LOW | `HD_HighContactRoute_Low` | 상업조합 우호도 50 이상 | `1` | `1C` |
| 제국 | `HD_HighContactRoute_Empire` | 로열티 + 제국 동맹. 로열티가 없으면 공통 라인에 경로 자체가 없다. | `1` | `3` |
| 외지인 연합 | `HD_HighContactRoute_Union` | 바닐라 `OutlanderCivil` 세력 하나와 동맹(우호도 75 이상) | `1` | `2C` |

짧은 라인(냉전기·현대)에서는 조건 없이 시작 퀘스트와 함께 세 경로가 모두 열린다. 경로가 열리면 "접촉 경로" 편지(경로 설명 + 첫 단계 이름)가 나온다. 짧은 라인에서는 정의의 `shortLineDescription`을 설명으로 쓴다. 한 번 열린 경로는 진입 조건이 나중에 깨져도 닫히지 않는다.

세 경로 모두 모든 단계를 구현했다(설계 확정분의 "LOW 루트 구현", "제국 루트 구현", "외지인 연합 루트 구현").

### 인트라넷 접근

`GameComponent_HighContact.GrantIntranet(HighContactRouteDef by)`가 저장되는 공용 플래그를 켠다(`IntranetAccess`, 처음 연 경로 `IntranetGrantedBy`, 시각 `IntranetTick`). 처음 한 번만 메시지가 나오고 이후 호출은 아무것도 하지 않는다. 컴퓨터의 인트라넷와 무전기가 이 플래그로 베세니카 회사 셋(뱅가드 원정 그룹, 그리드코어 에너지, 포워드 다이나믹스)을 연다. 자세한 내용은 [Vesenica_Intranet.md](Vesenica_Intranet.md).

## 4. 프레임워크 API (경로 구현 방법)

경로 하나는 자기 파일들만으로 구현한다.

1. **클래스**: `Source/Helodrace/ColdWar/HighContactRoute_<이름>.cs`의 `HighContactRoute` 하위 클래스(이미 있는 세 클래스에 이어 쓴다). 필수: `CommonEntryMet()`, `CommonEntryText()`, `EntryStep(line)`. 선택: `ExistsOn(line)`, `OnOpened()`, `RouteTick()`, `OnStepQuestEnded(quest, state)`, `StatusLine()`, `StepLabel`, `ExposeData()`(반드시 `base.ExposeData()` 먼저).
2. **진행**: `RouteTick()`이 경로가 `Active`이고 `Wait` 중이 아닐 때 1시간마다 불린다. 보호 메서드:
   - `GoToStep(id)`: 단계 이동(대기 해제). 단계 id는 짧은 문자열(`1`, `2C` 등).
   - `Wait(ticks)` / `Waiting`: 대기(예: LOW 1단계 3~5일, 실패 후 5일 재시도, 1년 재시도).
   - `GiveStepQuest(questDef, slate)`: 단계용 퀘스트를 내고 추적한다. 끝나면(성공·실패·만료·무효) 다음 검사 때 `OnStepQuestEnded`가 불린다. 한 번에 하나만 추적한다.
   - `Complete(grantIntranet)`: 경로 완료. 마지막 단계는 `true`로 인트라넷 접근을 연다.
   - `Seal()`: 경로 영구 봉인(예: LOW 담당자를 플레이어가 죽임).
   - `Contact`(컴포넌트), `Line`, `ShortLine`: 현재 라인 확인.
3. **정의**: `Defs/ColdWar/HighContact.xml`의 해당 `Helodrace.HighContactRouteDef`(`label`, `description`, `shortLineDescription`, `routeClass`, `order`). 새 경로를 추가하면 같은 형식으로 정의를 하나 더 둔다. 단계용 퀘스트·현장 정의는 경로별 새 파일(`Defs/ColdWar/HighContact_<이름>.xml`)에 둔다.
4. **텍스트**: `Languages/English/Keyed/HighContact_<이름>.xml`과 한국어 같은 파일. 단계 이름 키는 `{defName}_Step_{단계 id}`(예: `HD_HighContactRoute_Low_Step_1C`)이며 시작 퀘스트 목록과 경로 편지에 쓰인다. 진입 조건 문구는 `{defName}_Entry`. 문서의 모든 단계 이름은 이미 들어 있다.
5. **저장**: 경로 객체는 컴포넌트의 `highContactRoutes`에 통째로(`LookMode.Deep`) 저장된다. 하위 클래스의 필드는 자기 `ExposeData`에서 저장한다.
6. **다른 코드에서 찾기**: `GameComponent_HighContact.Instance.Route<HighContactRoute_Low>()` 또는 `Route(def)`. 무전기 연락처 등에서 경로 단계를 처리할 때 이 객체의 공개 메서드를 부른다.

## 5. 디버그

개발자 모드 `Helodrace/HIGH contact`:

| 동작 | 내용 |
| --- | --- |
| `Log contact state` | 현재 맵의 발동 조건, 단계, 라인, 시작 퀘스트, 인트라넷, 경로마다 상태·단계·대기·진입 조건 |
| `Send MQ-1 flyover now` | 조건 무시하고 비행 시작(대기 단계일 때만) |
| `Start line quest...` | 공통·냉전기·현대 중 고른 라인의 시작 퀘스트를 바로 낸다. 이미 있던 시작 퀘스트는 끝내고 경로를 모두 새로 만든다. |
| `Open route...` | 고른 경로를 조건 무시하고 진입 단계로 연다(이미 열린 경로는 처음부터 다시). 라인이 시작 전이면 시나리오 라인으로 먼저 시작한다. |
| `Grant intranet access` | 인트라넷 플래그를 켠다(경로 없음). |
| `Run next check now` | 다음 틱에 현재 단계를 검사하고 경로 대기를 모두 푼다. |

## 6. 검증

- `dotnet build Source/Helodrace/Helodrace.csproj -c Debug`: 경고·오류 0.
- XML 파싱(바뀐 Def·Keyed·DefInjected 14개), 영어·한국어 Keyed 키 40개 일치(공용 + 경로별 3파일), 서식 인자·줄바꿈 수 일치, 코드에서 쓰는 키 누락·미사용 키 없음. 예전 선택 편지·첫 발주 키와 `HD_HighContactIntroductionLetter`를 참조하는 곳 없음.

### 실제 1.7 게임 검사 (2026-11-26)

`Source/Tests/HighContact/Start-Checks.ps1 -RuntimeRoot .codex-staging/HighContact/<새 이름>` 후 `Source/Tests/Wait-Game17Host.ps1 -RuntimeRoot ... -TimeoutSeconds 900`. 한국어, quicktest 맵(공통 라인), 모든 DLC. `run-03`: **102 PASS, FAIL 0, COMPLETE**. 로그의 ERROR는 기존 Workshop 항목 1건뿐.

- 정의·번역: 새 ThingDef 5종, 퀘스트 18종, 경로 정의 3종, 회사 조건 정의 로드, 한국어 DefInjected 51/51 적용, 주요 Keyed 한국어.
- 발동 조건: 새 정착지는 불충족, 두 연구 + 머시닝 센터 + 무전기 + 꺼 둔 1000 W 발전기 11대(정격 11,000 W 집계)로 충족, 드문 검사가 MQ-1을 보내고 다시 검사하지 않음.
- MQ-1: 빈 레일 그림, 7,828틱 머문 뒤 이탈, 이탈 직후 공통 시작 퀘스트 "미확인 비행체"가 한국어 설명으로 생성, 로열티에서 경로 3개.
- 경로: 진입 조건 없으면 잠김. 상업조합 우호도 60 → LOW 1~5, 제국 동맹 → 제국 1~5, 외지인 연합 동맹 → 연합 1~5의 모든 단계 퀘스트가 생성되고 이름·설명이 한국어로 해석됨, 디버그 성공 처리로 각 경로 완료, 인트라넷 접근 부여, 세 경로가 끝나면 시작 퀘스트 성공.
- 냉전기 라인: "불청객" 시작 퀘스트, 조건 없이 LOW 1-C·제국 3·연합 2-C로 열림.
- 베세니카 정착지(적대): 250×250 맵에 수비대 37명(현대 소총수 36), 미니 포탑 7, 박격포 2. 수비대와 멀리 떨어진 공격자에게 155mm 포격 요청과 위협 편지, 수비대 옆 공격자에게는 포격 없음.
- 검사에서 고친 문제: LOW 3단계 원유 발주가 30타일 안 상업조합 정착지만 찾아, 가장 가까운 정착지가 41타일인 월드에서 영영 나오지 않았다. 거리 제한을 없앴다(위 "연료 발주").

2026-11-26 추가(`run-05`, **117 PASS, FAIL 0**): 현대 기술 연구(`HelodModernTech`)가 컴퓨터·FPV 드론·RQ-11을 열고, MQ-1·스노우구스는 지을 수 없으며, 컴퓨터에 인트라넷이 붙고 따로 있던 단말기는 없음. 포워드 다이나믹스 기본 배송비 20 STL. 천 50 주문을 회사 스노우구스가 싣고 와 1,202틱에 착륙·하역하고 2,840틱에 맵을 떠났으며 주차된 기체가 남지 않음. 포격 지원 검사의 공격자는 지붕 없는 칸에 둔다(`run-04`에서는 두꺼운 산 지붕 아래 칸을 골라, 설계대로 포격하지 않아 실패로 기록됐다). 하네스가 게임 종료 순간 "PID belongs to another process"를 냈지만 검사는 COMPLETE까지 끝났다.

이 검사가 다루지 않는 것: 단계 퀘스트의 실제 수락·지불·납품·현장 진행(디버그 성공으로 넘김), 캐러밴 이동, 구출·도청·중계 현장 플레이, 그리드코어·포워드 다이나믹스 업무 창과 배송, 컴퓨터의 인트라넷 사용, 저장·불러오기, 로열티 없이 실행, 냉전기 시나리오로 실제 시작.

**(프레임워크 작성 당시) 게임에서 확인하지 않음**: 실제 1.7에서 Def 로드(새 `HighContactRouteDef` 형식, `QuestScriptDef` 설정, 숨은 시나리오 부품), MQ-1의 진입·선회·이탈과 이탈 직후 시작 퀘스트 생성, 퀘스트 탭 표시(설명의 `[highFaction_name]`, 경로 목록 `DescriptionPart` 갱신), 경로 편지, 냉전기 시나리오에서 세 경로 즉시 열림, 공통 라인 진입 조건 판정, 저장·불러오기 후 라인·경로·인트라넷 보존, 로열티 없이 실행, 디버그 동작.
