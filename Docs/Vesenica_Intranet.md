# 베세니카 인트라넷과 회사 (2026-11-26 구현)

HIGH 접촉 경로(LOW·제국·외지인 연합) 중 하나를 끝내면 켜지는 인트라넷 접근 플래그(`GameComponent_HighContact.IntranetAccess`, [HighFaction_Contact.md](HighFaction_Contact.md)의 "인트라넷 접근")가 여는 장치와 베세니카 회사 셋이다. 설계는 HighFaction_Contact.md의 LOW 루트 "세부 결정"(5단계 인트라넷, 인트라넷 회사, 베세니카 전진기지 회사, 회사 이름·업무)을 따른다.

- 코드: `Source/Helodrace/WildWest/CommunicationTerminal.cs`(인트라넷 모드, 두 번째 공급 세력), `TelegraphTable.cs`(연락처 그룹, 뱅가드 전진기지 창구), `TelegraphTable_Vesenica.cs`(그리드코어·포워드 다이나믹스 업무 창), `TelegraphCompanies.cs`(회사 목록), `Source/Helodrace/ColdWar/VesenicaCompanies.cs`(`VesenicaCompanyTermsDef`, `GameComponent_VesenicaCompanies`, 배송), `GridCorePowerPort.cs`(`CompPowerPlantGridCore`)
- 정의: `Defs/ColdWar/VesenicaIntranet.xml`(`HD_IntranetTerminal`, `HD_GridCorePowerPort`, 수치 정의 `HD_VesenicaCompanyTerms`)
- 텍스트: `Languages/*/Keyed/VesenicaIntranet.xml`, `VesenicaCompanies.xml`, 회사 이름·업무는 `TelegraphCompanies.xml`, 운용 정보는 `ContentUsage.xml`, 한국어 Def 이름·설명은 `DefInjected/ThingDef/VesenicaIntranet.xml`

**(기본값)** 표시는 사용자가 정하지 않아 임의로 넣은 값이다. 회사 수치는 모두 `HD_VesenicaCompanyTerms`(포트 출력만 `HD_GridCorePowerPort`의 전력 부품)에서 바꾼다. 가격 단위는 스탈러(`HD_Money`, 1 스탈러 = 은 5)다.

## 1. 인트라넷 단말기 `HD_IntranetTerminal`

컴퓨터로 쓰는 무전기다. 전용 UI는 나중에 연결하고, 지금은 무전기와 같은 회사 연락처·업무 창(`Dialog_TelegraphTable`)을 연다.

| 항목 | 값 |
| --- | --- |
| 연구 | `HelodColdWarTech` **(기본값)** |
| 건설 | 강철 60, 기본 전기 부품 8, 전자 부품 4, 작업량 3,500, 건설 기술 5, 기술 탭 **(기본값)** |
| 전력 | 150 W, 비 맞으면 합선 **(기본값)** |
| 크기·그림 | 2×1, CROWS 컴퓨터와 같은 책상 그림(`Buildings/ComputerDesk/HD_ComputerDesk`) |

- `CompProperties_TelegraphTable`의 `intranet` 값으로 구분한다. 무전기처럼 일차전지·개통 없이 전력으로 쓴다(`IsWireless`도 참).
- 연결 실패 사유: 전력 없음 → 인트라넷 계정 없음(플래그 꺼짐) → 베세니카 세력 없음.
- 연락처에는 베세니카 그룹만 나온다. LOW 회사는 나오지 않는다.
- 지원 무전 기즈모(`SupportRadioMenu`)도 무전기처럼 붙어, 연결된 베세니카 전진기지의 지원을 요청할 수 있다.

### 무전기

인트라넷 접근이 열리면 무전기(`HD_Radio`)의 연락처에도 LOW 그룹 아래에 베세니카 그룹이 생긴다(세 회사 모두 무전망이 남아 있음). LOW 세력이 없어도 베세니카가 있으면 무전기가 연결된다. 전신기(유선)는 LOW 망이라 베세니카 회사가 나오지 않는다.

- `CompTelegraphTable.HighProvider`: 무전기·인트라넷이고 플래그가 켜졌을 때 베세니카. `Serves(faction)`은 LOW 공급 세력 또는 `HighProvider`이면 참이다. `TransmissionFailure`와 지원 무전의 `Reaches`가 이것을 쓴다.
- 연락처 행의 세력은 회사로 정한다(`TelegraphCompanies.IsVesenica`). 열린 업무 창의 회사가 베세니카 회사면 계약·전진기지 목록·크레딧 계산의 세력도 베세니카다.

## 2. 뱅가드 원정 그룹 / Vanguard Expeditionary Group

베세니카 전진기지 계약 창구. LOW의 파이오니어 해외용역회사와 같은 전진기지 계약서·계약 목록 화면을 쓰고, 공급 세력만 베세니카다.

- 공급 세력 defName에 `High`가 있으므로 기존 규칙대로 CAS는 A-10C 1대(`CasSupport.AircraftForFaction`), 헬기 QRF·MEDEVAC 계약이 허용된다(`HelicopterSupport.ProviderAllows`). 그 밖의 전진기지 종류·비용·크레딧·서비스 규칙은 파이오니어와 같다([ForwardBase_Contract_System.md](ForwardBase_Contract_System.md)).
- 계약서·기록의 회사명은 공급 세력으로 고른다(`TelegraphCompanies.ForwardBaseCompany(defName)`). 뱅가드 계약서에는 파이오니어 로고를 그리지 않는다(전용 로고 없음). 기지 체납 기록의 회사명도 같은 규칙이다.
- 거리 계산은 가장 가까운 베세니카 정착지 기준이다. 베세니카 정착지가 적어 대부분 상한(60타일)으로 계산될 수 있다.

## 3. 그리드코어 에너지 / GridCore Energy

계약하면 전력 포트를 보내 주고, 설치한 포트가 전력원으로 작동한다. 정착지 전체에 계약은 하나다.

| 항목 | 값 |
| --- | --- |
| 포트 출력 | 5,000 W **(기본값)** (`HD_GridCorePowerPort`의 `basePowerConsumption` -5000) |
| 계약금 | 150 스탈러, 첫 포트 포함 **(기본값)** |
| 추가 포트 | 150 스탈러, 계약당 최대 4개 **(기본값)** |
| 종량제 | 1 kWh당 0.15 스탈러 **(기본값)**. 5,000 W를 일주일 내내 쓰면 840 kWh, 126 스탈러 |
| 주간 사용량 제한제 | 주 60 스탈러, 주 500 kWh까지 **(기본값)**. 한도에 닿으면 다음 청구까지 포트 정지 |
| 청구 주기 | 7일(420,000틱) **(기본값)** |
| 포트 배송 | 계약·주문 후 12시간(30,000틱) 뒤 회사의 CQ-10B 스노우구스가 단말기가 있는 맵의 교역 투하 지점 근처에 착륙해 내려놓는다 **(기본값)** |

- 포트는 건설 메뉴에 없다. 포장된 상태(`MinifiedThing`)로 도착하므로 정착민이 설치한다. 1×2, 전력 전달, 켜고 끄기 가능. 그림은 바닐라 배터리 그림을 임시로 쓴다.
- 공급 조건: 계약 있음, 미납 없음, 베세니카가 있고 적대하지 않음, 제한제라면 그 주 한도가 남음. 조건이 깨지면 출력이 0이 되고 정보 창에 사유가 나온다.
- 계량: 포트가 켜져 있고 출력이 있는 동안 250틱마다 출력 × 시간을 더한다. **전력망이 실제로 쓰는 양이 아니라 포트 출력 전체를 계량한다.** 필요 없을 때는 끄도록 운용 정보에 적었다.
- 청구: 주기가 끝나면 그 주 요금(종량제는 사용량 × 요율 올림, 제한제는 정액)을 본거지 맵들의 스탈러에서 자동 징수한다(전진기지 정기 요금과 같은 방식). 징수하지 못하면 미납액을 쌓고 공급을 중단한다. 업무 창의 "미납 납부"로 운영자가 내면 재개된다. 중단 중인 주에는 요금이 붙지 않는다. 체납 기록·우호도 감소는 없다 **(기본값)**.
- 요금제 변경·해지는 다음 청구 때 적용된다. 해지해도 마지막 주 요금은 청구된다. 청구 시점에 베세니카가 없거나 적대이면 계약이 끝난다.
- 계약금·포트 값·요금은 베세니카에 대한 유료 서비스 결제로 금융 우호도에 반영된다(`RecordServicePayment`).

## 4. 포워드 다이나믹스 / Forward Dynamics

비전투 보급품을 주문하면 정착지 맵으로 공중 투하한다.

| 품목 (기본값) | defName | 묶음 |
| --- | --- | --- |
| 생존 식량 팩 | `MealSurvivalPack` | 10 |
| 파카 | `Apparel_Parka` | 1 |
| SAPI 방탄판 세트 | `HD_ArmorPlate_SAPI` | 1 |
| ESAPI 방탄판 세트 | `HD_ArmorPlate_ESAPI` | 1 |
| 천 | `Cloth` | 50 |
| 산업 의약품 | `MedicineIndustrial` | 5 |

| 항목 | 값 |
| --- | --- |
| 묶음 가격 | 시장가(기본 재료) × 묶음 수량 × 1.3 ÷ 5, 올림 **(기본값)** |
| 주문 한도 | 품목당 10묶음 **(기본값)**, 한 번에 주문 하나 |
| 배송비 | 20 + 가장 가까운 베세니카 정착지까지 타일 × 0.5, 올림 (기본 20은 2026-11-26 사용자 확정) |
| 범위 | 가장 가까운 베세니카 정착지에서 200타일 안의 정착지 맵(본거지 또는 정착민이 있는 맵) **(기본값)** |
| 배송 | 주문 1일(60,000틱) 뒤 회사의 CQ-10B 스노우구스가 배송지 맵의 교역 투하 지점 근처에 착륙해 내려놓는다 **(기본값)** |

- 물품 값과 배송비는 주문할 때 운영자가 스탈러로 낸다(`MapComponent_TelegraphNetwork.TryPay`, 단말기 맵에서 닿을 수 있는 스탈러).
- 배송지 버튼은 범위 안의 맵과 거리·배송비를 보여 준다. 기본 선택은 단말기가 있는 맵이다. 캐러밴·월드 지도 위치에는 보내지 않는다.

**스노우구스 배송** (2026-11-26 사용자 지시: 항공 투하 대신 대부분 스노우구스): `SnowGooseFlight.TrySendCompanyDelivery`(`Source/Helodrace/ModernWar/SnowGooseCargo.cs`). 가장 가까운 베세니카 정착지 쪽 맵 가장자리에서 들어와, 교역 투하 지점에서 20칸 안의 열린 2×3 자리(지붕·건물 없음)에 착륙하고, 화물을 내려놓은 뒤 다시 이륙해 들어온 쪽으로 맵을 떠나 사라진다. 주차 건물이 남지 않고 월드를 건너가지 않는다. 착륙할 자리가 없을 때만 예전처럼 낙하산 투하(`AirResupply.Send`)로 보내고 그렇다고 알린다.
- 품질이 있는 물품(파카)은 보통 품질, 재료는 기본 재료로 만든다.
- 도착 시점에 배송지 맵이 없어졌으면 아무 본거지 맵으로, 본거지도 없으면 배송을 취소한다(환불 없음).

## 5. 저장

`GameComponent_VesenicaCompanies`가 그리드코어 계약 상태(요금제, 다음 요금제, 주기 시작, 사용량, 미납, 중단, 받은 포트 수)와 배송 목록(`VesenicaDelivery`: 맵 id, 도착 틱, 포트 수, 품목)을 저장한다.

## 6. 디버그

개발자 모드 `Helodrace/HIGH contact`의 `Grant intranet access`로 플래그를 켠다. `Helodrace/Vesenica companies`:

| 동작 | 내용 |
| --- | --- |
| `Log company state` | 인트라넷, 그리드코어 계약 상태, 배송 수 |
| `GridCore: drop a power port here` | 누른 칸에 포트를 투하 |
| `GridCore: sign pay-as-you-go (free)` / `sign weekly cap (free)` | 돈·포트 없이 계약 |
| `GridCore: bill the week now` | 즉시 청구 |
| `Forward Dynamics: deliver one lot of each item here` | 현재 맵에 품목마다 한 묶음 투하 |
| `Deliver pending orders now` | 배송 중인 포트·주문을 바로 투하 |

## 7. 검증

- `dotnet build Source/Helodrace/Helodrace.csproj -c Debug`: 경고·오류 0.
- XML 파싱, 영어·한국어 Keyed 키 일치(`VesenicaIntranet.xml`, `VesenicaCompanies.xml`, `TelegraphCompanies.xml`, `Radio.xml`, `ContentUsage.xml`), 서식 인자 일치, 코드에서 쓰는 키 누락·미사용 키 없음.
- `Communications.Tests`(회사 이름·업무 번역 검사 포함) 154개, `TelegraphNetwork.Tests` 321개 통과.

**게임에서 확인하지 않음**: 1.7에서 새 정의 로드(`VesenicaCompanyTermsDef`, 품목 교차 참조, 포트 `CompPowerPlantGridCore`), 단말기 건설·전력·연결 상태 문구, 인트라넷·무전기 연락처의 베세니카 그룹 표시와 선택 상태, 뱅가드 계약서(회사명·로고 없음·거리·크레딧) 작성과 체결, 베세니카 전진기지 건설과 A-10C·헬기 지원 요청, 지원 무전 기즈모, 그리드코어 계약·결제·투하·설치·출력·계량·청구·중단·납부·요금제 변경, 포워드 다이나믹스 화면 배치(행 높이, 스크롤)·가격·배송지 선택·결제·투하, 저장·불러오기 후 상태 유지, 디버그 동작.
