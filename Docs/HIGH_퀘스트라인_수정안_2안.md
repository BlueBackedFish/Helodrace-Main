# HIGH 퀘스트라인 수정안 — 2안 (2026-12-03)

[HIGH_퀘스트라인_수정지시_20261203.md](HIGH_퀘스트라인_수정지시_20261203.md)에 따른 2안이다. 현행 텍스트는 [HIGH_연결_퀘스트라인_텍스트_목록.md](HIGH_연결_퀘스트라인_텍스트_목록.md)에서 가져왔고, 게임 파일은 고치지 않았다. 바꾸지 않는 키는 적지 않는다(점검했으나 유지한 키는 각 절 끝에 한 줄로만 적는다).

## 1. 요약

- **공통 라인은 "누구의 것인지 모르는 무인 항공기"에서 시작한다.** 도착 편지·시작 퀘스트·검사 창·경로 설명에서 소속 국가, 서술자가 짐작한 동기, 무장 장착대 언급을 모두 뺀다. 관찰할 수 있는 것(긴 날개, 사람 없음, 세 시간 선회, 호출 무응답, 알아볼 수 없는 표식)만 남긴다.
- **정체는 경로별 정보 단계에서 처음 밝혀진다**(LOW 2단계 정보원, 제국 1단계 연락관, 연합 1단계 평의회). 밝혀진 뒤에도 기종명 없이 "무장하지 않은 정찰용 무인기(unarmed reconnaissance drone)"까지만 쓴다.
- **냉전기 라인은 국적만 알아본다.** 도착 편지 제목·본문을 냉전기용 키로 나누고(코드 변경 1건), 불청객 설명에 "캐러밴 길에서 본 적 있는 모양"이라는 근거를 넣는다. 검사 창 이름·떠남 메시지처럼 나눌 수 없는 곳은 두 라인 모두에 맞는 중립 표현으로 바꾼다.
- **제국 루트의 상대는 무전으로 닿는 제국 정보부 연락관 한 사람이다.** 1단계에서 "이 채널에서 한 말은 기록에 남지 않는다"는 전제로 개인적으로 알려 주고, 2단계도 같은 연락관이 선물을 받고 도시 위치를 알려 준다.
- **LOW 3단계**는 "발주를 채워 주면 우리 사정에 귀를 기울여 줄 것"으로 고치고, 정보원 편지 끝 문장은 같은 말을 반복하지 않도록 "그 국가에 말을 전할 수 있는 사람은 그 회사의 구매 담당자"로 역할을 바꾼다.

### 용어 기준 (D 점검 결과)

| 시점 | EN | KO |
| --- | --- | --- |
| 정체 확인 전(공통 라인) | aircraft, long-winged aircraft with no one aboard | 항공기, 사람이 타지 않은 긴 날개의 항공기 (퀘스트 제목만 "미확인 비행체" 유지) |
| 정체 확인 시점·이후 | unarmed reconnaissance drone (짧게 reconnaissance aircraft) | 무장하지 않은 정찰용 무인기 (짧게 정찰기) |
| 검사 창 이름(두 라인 공용) | unmanned aircraft | 무인 항공기 |

- 현행은 같은 대상을 "정찰 드론"(제국), "정찰기"(LOW·불청객), "정찰 항공기"(ThingDef)로 옮겨 KO가 갈린다. 정체 확인 문장은 "정찰용 무인기"로 통일한다.
- "연합 의회"(경로 설명)와 "평의회"(접촉 편지)가 섞여 있다. 퀘스트 설명·편지가 모두 "평의회"이므로 경로 설명을 "평의회"로 맞춘다.

## 2. 정체 공개 흐름표 (A8)

### 공통 라인

| 경로 | 정체 확인 전 (국가·기종 전제 금지) | 정체 확인 시점 | 확인 후 (국가명 사용 가능, 기종명 금지) |
| --- | --- | --- | --- |
| 공통 | `HD_MQ1_HighFlyover` label/description(검사 창), `HD_HighContact_FlyoverLabel`/`Text`(도착 편지), `FlyoverInspect`, `FlyoverLeaving`, `HD_Quest_HighContact_Common`(시작 퀘스트), `HD_HighContact_LineRoutes`(시작 퀘스트 경로 목록 머리말), 경로 정의 `description` 3개("접촉 경로" 편지) | — | — |
| LOW | 1단계 `KnowSomeone` 설명, `AskedLabel`/`AskedText` 편지, 2단계 `PriceOfInformation` 설명 | `HD_HighContactLow_InformationText`(정보원) | 3단계 `FuelMarket` ~ 5단계 |
| 제국 | 1단계 `Sightings` 설명 | `HD_HighContactEmpire_SightingsText`(연락관) | 2단계 `OffTheRecord` ~ 5단계 |
| 연합 | 1단계 `Contact` 설명 | `HD_HighContactUnion_ContactText`(평의회) | 2단계 `JointVenture` ~ 5단계 |

점검 결과:

| 텍스트 | 현행 | 판정 |
| --- | --- | --- |
| ThingDef label/description | "MQ-1 프레데터", "헬파이어 레일" | 위반(S2·S3). A1에서 수정. |
| 도착 편지 | "{0}의 항공기입니다", 동기 서술, "미사일 레일" | 위반(S1·S3). A2에서 수정·분리. |
| 시작 퀘스트 | "기체의 표식은 … [highFaction_name]의 것", "그 국가에 닿는 방법" | 위반(S1). A4에서 수정. |
| 경로 목록 머리말 | "그 국가에 닿는 길:" | 위반(S1). A5에서 수정. |
| LOW 경로 설명 | "그런 항공기를 띄우는 자들" | 적합. 유지. |
| 제국 경로 설명 | "경쟁자들의 하늘", "장교" | 위반(S1·S5). A6/B1에서 수정. |
| 연합 경로 설명 | "이런 항공기를 띄우는 국가" | 위반(S1). A6에서 수정. |
| LOW 1단계·질문 전달 편지 | "누가 띄우는지", "그런 항공기를 꿰고 있는 정보원" | 적합. 유지. |
| LOW 2단계 | "그 항공기가 어디서 왔는지 안다는 정보원" | 적합. 유지. |
| 제국 1단계 | 국가 전제는 없으나 "장교들" | S5 위반. B2에서 수정. |
| 연합 1단계 | "그 항공기를 보낸 이들과 닿고 싶다" | 적합. 유지. |
| 정체 확인 편지 3개 | 기종명 없음. 제국만 KO "정찰 드론" | 용어만 통일(A7). |

수정 후 흐름: 편지("정체불명의 항공기, 표식을 알아보는 사람이 없음") → 시작 퀘스트("누가 보냈는지 모름, 거래처·동맹에게 물어보자", 경로 목록 "접촉 경로:") → 경로별 "접촉 경로" 편지("누가 알지도 모르는가") → 정보 단계에서 국가·용도 공개 → 이후 단계에서 HIGH 접촉. 정보 수집 → 정체 확인 → 접촉 순서가 모든 경로에서 읽힌다.

### 냉전기(짧은) 라인

| 단계 | 텍스트 | 판정 |
| --- | --- | --- |
| 도착 | `FlyoverLabel`/`FlyoverText` 공용 | 공통 라인용으로 바뀌면 냉전기에 맞지 않음 → 냉전기 전용 키 분리(A2·A3) |
| 시작 | `HD_Quest_HighContact_ColdWar` | 국적만 앎. 알아본 근거를 보강(D2) |
| 경로 | `shortLineDescription`·`shortLineLabel` | 국가·공개 거래 도시를 아는 기존 설정. 기종명 없음. 유지 |
| LOW 1-C | `OldContacts` | 유지 |
| 연합 2-C | `Investor` | "우리 캐러밴 상공" 오류 수정(D1) |
| 제국 3단계~ | 공통과 같음 | 유지 |

현대 라인은 코드상 냉전기와 같게 동작하므로(`HighContactLineUtility.IsShortLine`) 냉전기용 키를 그대로 쓴다.

## 3. 수정 항목

### A. 공통 라인: 정체 사전 노출 제거

#### A1. `HD_MQ1_HighFlyover.label` (Defs/ColdWar/HighContact.xml · DefInjected/ThingDef/HighContact.xml)

- 현행 EN: unarmed MQ-1 Predator
- 현행 KO: 무장하지 않은 MQ-1 프레데터
- 수정 EN: unmanned aircraft
- 수정 KO: 무인 항공기
- 이유: S2(기종명 금지). 검사 창 이름은 라인별로 나눌 수 없으므로 두 라인 모두에 맞아야 한다. "정체불명"은 냉전기 라인과 맞지 않고, "정찰기"는 공통 라인에서 정체를 앞질러 말한다. 사람이 타지 않은 것은 보면 아는 사실이므로 "무인 항공기"로 둔다. "무장하지 않은"은 무장 여부를 따지는 시선 자체가 S3에 걸리므로 뺀다.

#### A1. `HD_MQ1_HighFlyover.description`

- 현행 EN: A long-winged reconnaissance aircraft with no one aboard. Its Hellfire rails are empty.
- 현행 KO: 사람이 타지 않는 긴 날개의 정찰 항공기입니다. 헬파이어 레일이 비어 있습니다.
- 수정 EN: A long-winged aircraft with no one aboard, circling slowly high overhead.
- 수정 KO: 사람이 타지 않은 긴 날개의 항공기. 높은 곳에서 느리게 원을 그리며 난다.
- 이유: S2·S3(헬파이어·레일 제거). "정찰"은 공통 라인에서 용도를 앞질러 말하므로 빼고 관찰 가능한 사실만 둔다. KO는 다른 ThingDef 설명(`HD_HighContactUnion_AnalysisKit` 등)의 해라체에 맞춘다.

#### A2. `HD_HighContact_FlyoverText` (공통 라인 전용으로 축소)

- 현행 EN: A long-winged aircraft with no one aboard is circling over the colony. Its missile rails are empty. Our radio picks up nothing on the open frequencies.<br><br>It belongs to {0}. The machine shops, radio traffic and power lines here have caught the attention of a state that rarely looks past its own frontier.
- 현행 KO: 사람이 타지 않은 긴 날개의 항공기가 정착지 상공을 선회하고 있습니다. 미사일 레일은 비어 있습니다. 무전기로는 공개 주파수에서 아무것도 잡히지 않습니다.<br><br>{0}의 항공기입니다. 변방 너머를 좀처럼 돌아보지 않던 국가가 이곳의 기계 공장과 무선 통신, 송전선에 눈길을 주었습니다.
- 수정 EN: A long-winged aircraft with no one aboard is circling over the colony. Our radio picks up nothing from it on the open frequencies, and it answers none of our calls.<br><br>No one here recognizes the markings on its wings.
- 수정 KO: 사람이 타지 않은 긴 날개의 항공기가 정착지 상공을 선회하고 있습니다. 무전기로는 공개 주파수에서 아무것도 잡히지 않고, 불러도 응답이 없습니다.<br><br>날개의 표식을 알아보는 사람이 이곳에는 없습니다.
- 이유: S1(소속 공개 제거, 정착지가 알 수 없는 동기 서술 제거), S3(미사일 레일 제거). `{0}`을 쓰지 않는다(코드 변경 1).

#### A2. 새 키 `HD_HighContact_FlyoverTextColdWar` (냉전기·현대 라인)

- 현행: 없음(공통과 같은 `HD_HighContact_FlyoverText` 사용)
- 수정 EN: A long-winged aircraft with no one aboard is circling over the colony. It answers none of our calls on the open frequencies.<br><br>We have seen that shape over the caravan roads before. It is a reconnaissance aircraft of {0}.
- 수정 KO: 사람이 타지 않은 긴 날개의 항공기가 정착지 상공을 선회하고 있습니다. 공개 주파수로 불러도 응답하지 않습니다.<br><br>캐러밴으로 길을 오가며 본 적 있는 모습입니다. {0}의 정찰기입니다.
- 이유: S4(캐러밴 경험으로 국적만 알아봄, 기종명 없음). 동기는 서술하지 않고 불청객 설명(D2)에 맡긴다.

#### A3. `HD_HighContact_FlyoverLabel` (공통 라인 전용, 문구 유지)

- 현행 EN/KO: Unidentified aircraft / 정체불명의 항공기 — **유지.** 공통 라인에는 그대로 맞는다.

#### A3. 새 키 `HD_HighContact_FlyoverLabelColdWar` (냉전기·현대 라인)

- 현행: 없음(공통과 같은 키 사용)
- 수정 EN: Familiar aircraft
- 수정 KO: 낯익은 항공기
- 이유: S4. 냉전기 라인에서 "정체불명"은 본문(알아봄)과 어긋난다. 국가명을 제목에 넣으면 길어지고 본문과 겹치므로 "낯익은"으로 알아봤다는 사실만 전한다. 퀘스트 이름 "불청객"과도 겹치지 않는다.

#### A3. `HD_HighContact_FlyoverLeaving`

- 현행 EN: The unidentified aircraft is turning away from the colony.
- 현행 KO: 정체불명의 항공기가 정착지에서 기수를 돌립니다.
- 수정 EN: The long-winged aircraft is turning away from the colony.
- 수정 KO: 긴 날개의 항공기가 정착지에서 기수를 돌립니다.
- 이유: 두 라인 공용 메시지. "정체불명"은 냉전기 라인과 맞지 않으므로 키를 나누지 않고 관찰 묘사로 중립화한다.

`HD_HighContact_FlyoverInspect`(정착지 상공을 선회 중. 호출에 응답하지 않습니다.)는 두 라인 모두에 맞아 유지한다.

#### A4. `HD_Quest_HighContact_Common.questDescriptionRules` (Defs/ColdWar/HighContact.xml · DefInjected/QuestScriptDef/HighContact.xml)

- 현행 EN: For three hours an aircraft with no one aboard circled over the colony, then flew off without answering a single call. Its markings belong to [highFaction_name], a state that rarely looks past its own frontier.<br>No one here knows how to reach it. Those we trade with or stand beside may know more.
- 현행 KO: 사람이 타지 않은 항공기가 세 시간 동안 정착지 상공을 선회하다가 호출에 한 번도 응답하지 않고 떠났습니다. 기체의 표식은 변방 너머를 좀처럼 돌아보지 않는 국가, [highFaction_name]의 것입니다.<br>이곳의 누구도 그 국가에 닿는 방법을 모릅니다. 우리와 거래하거나 손잡은 이들이라면 더 알지도 모릅니다.
- 수정 EN:
  ```
  questDescription->For three hours an aircraft with no one aboard circled over the colony, then flew off without answering a single call. No one here could tell whose markings it bore.

  Someone sent it to look at us, and we do not know who. Those we trade with or stand beside may have seen such aircraft before.
  ```
- 수정 KO:
  ```
  questDescription->사람이 타지 않은 항공기가 세 시간 동안 정착지 상공을 선회하다가 호출에 한 번도 응답하지 않고 떠났습니다. 기체의 표식이 누구의 것인지 알아보는 사람은 없었습니다.

  누군가 우리를 살펴보려고 그것을 보냈지만, 그게 누구인지는 모릅니다. 우리와 거래하거나 손잡은 이들이라면 그런 항공기를 본 적이 있을지도 모릅니다.
  ```
- 이유: S1. `[highFaction_name]`과 "국가" 전제를 없애고, 거래처·동맹에게 물어 정체부터 알아내는 흐름으로 바꾼다. "살펴보려고 보냈다"는 세 시간 선회라는 관찰에서 나오는 추론이며 동기(공장·송전선)는 말하지 않는다.

#### A5. `HD_HighContact_LineRoutes`

- 현행 EN: Ways to reach the state:
- 현행 KO: 그 국가에 닿는 길:
- 수정 EN: Contact routes:
- 수정 KO: 접촉 경로:
- 이유: S1. 두 라인 공용 머리말이므로 국가를 전제하지 않는 중립 표현. 경로가 열릴 때 오는 편지 제목 `HD_HighContact_RouteOpenedLabel`("접촉 경로: {0}")과 같은 말이라 일관되고, 키 분리가 필요 없다. (라인별 분리안은 미결 2.)

#### A6. `HD_HighContactRoute_Empire.description` → B1에서 다룬다.

#### A6. `HD_HighContactRoute_Union.description` (DefInjected/Helodrace.HighContactRouteDef/HighContact.xml)

- 현행 EN: The outlander union deals with many peoples, and its members hear things on the trade roads. Its council may know more about the state that flies these aircraft.
- 현행 KO: 외지인 연합은 여러 세력과 교류하고, 그 구성원들은 교역로에서 이런저런 소식을 듣습니다. 연합 의회라면 이런 항공기를 띄우는 국가에 대해 더 알지도 모릅니다.
- 수정 EN: The outlander union deals with many peoples, and its members hear things on the trade roads. Its council may have heard where such aircraft come from.
- 수정 KO: 외지인 연합은 여러 세력과 교류하고, 그 구성원들은 교역로에서 이런저런 소식을 듣습니다. 연합 평의회라면 이런 항공기가 어디서 오는지 들은 적이 있을지 모릅니다.
- 이유: S1(국가 전제 제거). KO "의회" → "평의회"(1단계 설명·접촉 편지와 통일, D4).

`HD_HighContactRoute_Low.description`은 "그런 항공기를 띄우는 자들"로 국가를 전제하지 않아 유지한다. `shortLineDescription`·`shortLineLabel` 세 개는 냉전기 라인이 이미 국가와 공개 거래 도시를 안다는 기존 설정 안에 있고 기종명이 없어 유지한다(S4 범위 안).

#### A7. `HD_HighContactEmpire_SightingsText` → B3에서 다룬다.

#### A7. `HD_HighContactUnion_ContactText`

- 현행 EN: The council of {0} had heard of the aircraft. It belongs to {1}, a state its traders know only from the outside.\n\nWhat the traders find strange about {1} is …(이하 동일)
- 현행 KO: {0}의 평의회는 그 항공기에 대해 들은 적이 있었습니다. 그것은 {1}의 것으로, 연합의 상인들도 바깥에서만 아는 국가입니다.\n\n상인들이 {1}에 대해 특이하게 여기는 점은 …(이하 동일)
- 수정 EN (첫 단락만 교체): The council of {0} had heard of such aircraft. They are unarmed reconnaissance drones of {1}, a state its traders know only from the outside.
- 수정 KO (첫 단락만 교체): {0}의 평의회는 그런 항공기에 대해 들은 적이 있었습니다. {1}의 무장하지 않은 정찰용 무인기로, {1}은(는) 연합의 상인들도 바깥에서만 아는 국가입니다.
- 이유: S1·S2. 정체 확인 시점이므로 국가와 함께 일반 서술("무장하지 않은 정찰용 무인기")까지 준다. 평의회가 이 특정 기체가 아니라 "그런 항공기"를 들어 알았다는 쪽이 자연스럽다. 나머지 두 단락(도시 특징, 뜻을 적어 둠)은 유지.

#### A7. `HD_HighContactLow_InformationText` → C2에서 함께 다룬다(정체 공개 부분은 유지, KO 용어만 통일).

`HD_Quest_HighContactLow_KnowSomeone`, `HD_HighContactLow_AskedText`, `HD_Quest_HighContactLow_PriceOfInformation`, `HD_Quest_HighContactUnion_Contact`는 국가를 전제하지 않아 유지한다(D3).

### B. 제국 루트: 정보부 연락관 (S5)

#### B1. `HD_HighContactRoute_Empire.description`

- 현행 EN: The Empire keeps watch over the skies of its rivals. Its officers may know whose aircraft this was and what it came to look at.
- 현행 KO: 제국은 경쟁자들의 하늘을 늘 지켜봅니다. 제국의 장교라면 그 항공기가 누구의 것이고 무엇을 살피러 왔는지 알지도 모릅니다.
- 수정 EN: The Empire's intelligence service watches the skies beyond its borders, and one of its liaison officers can be reached by radio. The service may already know whose aircraft this was.
- 수정 KO: 제국 정보부는 국경 너머의 하늘을 지켜보고 있으며, 그 연락관 한 사람과는 무전으로 닿을 수 있습니다. 정보부라면 그 항공기가 누구의 것인지 이미 알고 있을지도 모릅니다.
- 이유: S1("경쟁자들의 하늘"이 적대 세력의 것임을 암시 → 국경 너머로), S5(장교 → 정보부·연락관). "무엇을 살피러 왔는지"는 1단계 편지가 답하므로 여기서는 소속만 묻는다.

`label`(제국을 통해), `HD_HighContactRoute_Empire_Entry`(제국과 동맹이어야 합니다), 단계 이름 키는 유지(B5).

#### B2. `HD_Quest_HighContactEmpire_Sightings.questDescriptionRules`

- 현행 EN: [empireFaction_name] keeps watch over the skies along its borders, and an ally may ask what its officers have seen. Over the radio, report the aircraft that circled the colony and ask whose it was.
- 현행 KO: [empireFaction_name]은(는) 국경 너머의 하늘을 늘 지켜보고 있으며, 동맹이라면 그 장교들이 무엇을 보았는지 물어볼 수 있습니다. 무전으로 정착지 상공을 선회한 항공기를 보고하고 누구의 것인지 묻습니다.
- 수정 EN: The intelligence service of [empireFaction_name] keeps watch over the skies beyond its borders. Over the radio, report the aircraft that circled the colony to the service's liaison officer and ask whose it was. The service gives allies no official answers, but the officer may say more in private.
- 수정 KO: [empireFaction_name] 정보부는 국경 너머의 하늘을 지켜보고 있습니다. 무전으로 정보부 연락관에게 정착지 상공을 선회한 항공기를 보고하고 누구의 것인지 묻습니다. 정보부는 동맹에게도 공식적으로 답해 주지 않지만, 연락관 개인이라면 더 말해 줄지도 모릅니다.
- 이유: S5. 무전 보고를 연락관이 받고, 공식 답변이 아니라 개인이 흘려 주는 구조가 드러나게 한다.

#### B3. `HD_HighContactEmpire_SightingsLabel`

- 현행 EN: What the Empire saw
- 현행 KO: 제국이 본 것
- 수정 EN: What the liaison officer said
- 수정 KO: 연락관의 이야기
- 이유: S5. 제국이 공식적으로 알려 준 것이 아니다. LOW의 "정보원의 이야기"(`InformationLabel`)와 짝을 맞춘다.

#### B3. `HD_HighContactEmpire_SightingsText`

- 현행 EN: The officers of {1} knew the aircraft at once.\n\nIt belongs to {0}, a Helod state and an enemy of the Empire. The aircraft is an unarmed reconnaissance drone. The state flies them over settlements that have begun to build industry, to see who is worth dealing with.\n\n{0} is a centralized state that keeps to a few vast cities, each walled and heavily guarded. It deals with outsiders only through its public trade cities, and the Empire knows where one of them lies.
- 현행 KO: {1}의 장교들은 그 항공기를 곧바로 알아보았습니다.\n\n그것은 헤로드 국가이자 제국의 적인 {0}의 것입니다. 무장하지 않은 정찰 드론으로, 그 국가는 산업을 일으키기 시작한 정착지 상공에 이런 드론을 띄워 거래할 만한 상대인지 살핍니다.\n\n{0}은(는) 소수의 거대한 도시에 모여 사는 중앙집권 국가이며, 도시마다 성벽을 두르고 삼엄하게 지킵니다. 외부인과는 공개 거래 도시를 통해서만 상대하는데, 제국은 그중 한 곳의 위치를 알고 있습니다.
- 수정 EN: The liaison officer of {1} heard our report out, then said that nothing on this channel would go into the record.\n\nThe aircraft belongs to {0}, a Helod state and an enemy of the Empire. It is an unarmed reconnaissance drone. The state flies them over settlements that have begun to build industry, to see who is worth dealing with.\n\n{0} is a centralized state that keeps to a few vast cities, each walled and heavily guarded. It deals with outsiders only through its public trade cities, and the Empire knows where one of them lies.
- 수정 KO: {1}의 연락관은 우리 보고를 끝까지 듣더니, 이 채널에서 오간 말은 기록에 남지 않는다고 했습니다.\n\n그 항공기는 헤로드 국가이자 제국의 적인 {0}의 것입니다. 무장하지 않은 정찰용 무인기로, 그 국가는 산업을 일으키기 시작한 정착지 상공에 이런 무인기를 띄워 거래할 만한 상대인지 살핍니다.\n\n{0}은(는) 소수의 거대한 도시에 모여 사는 중앙집권 국가이며, 도시마다 성벽을 두르고 삼엄하게 지킵니다. 외부인과는 공개 거래 도시를 통해서만 상대하는데, 제국은 그중 한 곳의 위치를 알고 있습니다.
- 이유: S5(장교들 → 연락관, 비공식 발언임을 첫 문장에서 밝힘), S2(기종명 없음, 기존과 같음). 정보 내용(소속·용도·국가 성격·공개 거래 도시의 존재)은 그대로 보존. KO "정찰 드론" → "정찰용 무인기"(용어 통일).

#### B4. `HD_Quest_HighContactEmpire_OffTheRecord.questDescriptionRules` (첫 단락만)

- 현행 EN: An officer of [empireFaction_name] knows where [highFaction_name] keeps a public trade city, one of the few places where the state receives outsiders. What the Empire knows about its enemy is not given away, but the officer will say it off the record for a gift worth [payment] silver.
- 현행 KO: [empireFaction_name]의 한 장교가 [highFaction_name]의 공개 거래 도시, 곧 그 국가가 외부인을 받아들이는 몇 안 되는 곳의 위치를 알고 있습니다. 제국이 적에 대해 아는 것은 공짜로 내주지 않지만, 은 [payment] 상당의 선물을 받으면 장교가 비공식적으로 알려 주겠다고 합니다.
- 수정 EN: The same liaison officer of [empireFaction_name] knows where [highFaction_name] keeps a public trade city, one of the few places where the state receives outsiders. What the Empire knows about its enemy is not given away, but the officer will say it off the record for a gift worth [payment] silver.
- 수정 KO: 그 [empireFaction_name] 정보부 연락관은 [highFaction_name]의 공개 거래 도시, 곧 그 국가가 외부인을 받아들이는 몇 안 되는 곳의 위치도 알고 있습니다. 제국이 적에 대해 아는 것은 공짜로 내주지 않지만, 은 [payment] 상당의 선물을 받으면 연락관이 비공식적으로 알려 주겠다고 합니다.
- 이유: S5(같은 연락관). 선물 대가의 비공식 거래 구도는 유지. 둘째 단락(선물 수단·금 환산)은 운용 정보라 유지.

#### B4. `HD_HighContactEmpire_LocationText`

- 현행 EN: The officer of {1} took the gift and marked a public trade city of {0} on our map. Officially, the conversation never took place.
- 현행 KO: {1}의 장교는 선물을 받고 {0}의 공개 거래 도시 한 곳을 우리 지도에 표시해 주었습니다. 공식적으로 이 대화는 없었던 일입니다.
- 수정 EN: The liaison officer of {1} took the gift and marked a public trade city of {0} on our map. Officially, the conversation never took place.
- 수정 KO: {1}의 연락관은 선물을 받고 {0}의 공개 거래 도시 한 곳을 우리 지도에 표시해 주었습니다. 공식적으로 이 대화는 없었던 일입니다.
- 이유: S5.

`HD_HighContactEmpire_Paid`("{2}의 대가로 은 {0}개와 금 {1}개를 건넸습니다", `{2}`는 퀘스트 이름)는 상대를 지칭하지 않아 유지한다. 3~5단계와 `Expedition`·`BorderControl`·`ArrivedText`·`TrustText`도 장교를 언급하지 않아 유지(B5).

### C. LOW 루트 문장 (S6)

#### C1. `HD_Quest_HighContactLow_FuelMarket.questDescriptionRules` (첫 단락만)

- 현행 EN: [company] is the only company that trades with [highFaction_name]. Its buyer has no time for strangers, but a colony that fills an order earns a hearing.
- 현행 KO: [highFaction_name]과(와) 거래하는 회사는 [company] 하나뿐입니다. 그 구매 담당자는 낯선 이에게 시간을 내주지 않지만, 발주를 채워 준 정착지의 이야기는 들어 줍니다.
- 수정 EN: [company] is the only company that trades with [highFaction_name]. Its buyer has no time for strangers, but will hear us out once we have filled one of the company's orders.
- 수정 KO: [highFaction_name]과(와) 거래하는 회사는 [company] 하나뿐입니다. 그 구매 담당자는 낯선 이와는 말을 섞지 않지만, 회사의 발주를 한 번 채워 주면 우리 사정에 귀를 기울여 줄 것입니다.
- 이유: S6. "정착지의 이야기는 들어 줍니다"는 일반론처럼 읽혀 어색하다. 우리가 발주를 채우면 담당자가 우리 용건을 들어 준다는 조건·결과로 바꾼다. EN도 "a colony … earns a hearing"의 격언투를 같은 방향으로 맞춘다. 나머지 단락(발주 목록·기한·보증금)은 계약 정보라 유지.

#### C2. `HD_HighContactLow_InformationText`

- 현행 EN: The informant took the money and talked.\n\nThe aircraft belongs to {0}. The state flies such unarmed reconnaissance aircraft over settlements that have begun to build industry, to see who is worth dealing with. It rarely makes the first move itself.\n\nOnly one company trades with {0}: {1}. It sells the state oil and fuel, and its buyer will hear out anyone who fills an order.
- 현행 KO: 정보원은 돈을 받고 입을 열었습니다.\n\n그 항공기는 {0}의 것입니다. 그 국가는 산업을 일으키기 시작한 정착지 위로 무장하지 않은 정찰기를 보내 거래할 만한 상대인지 살펴봅니다. 먼저 손을 내미는 일은 드뭅니다.\n\n{0}과(와) 거래하는 회사는 {1} 하나뿐입니다. 그 회사는 국가에 석유와 연료를 팔며, 그 구매 담당자는 발주를 채워 주는 사람이라면 누구든 이야기를 들어 줍니다.
- 수정 EN: The informant took the money and talked.\n\nThe aircraft belongs to {0}. It is an unarmed reconnaissance drone; the state flies them over settlements that have begun to build industry, to see who is worth dealing with. It rarely makes the first move itself.\n\nOnly one company trades with {0}: {1}. It sells the state oil and fuel, and if anyone can carry a word from us to the state, it is that company's buyer.
- 수정 KO: 정보원은 돈을 받고 입을 열었습니다.\n\n그 항공기는 {0}의 것입니다. 무장하지 않은 정찰용 무인기로, 그 국가는 산업을 일으키기 시작한 정착지 위로 이런 무인기를 띄워 거래할 만한 상대인지 살펴봅니다. 먼저 손을 내미는 일은 드뭅니다.\n\n{0}과(와) 거래하는 회사는 {1} 하나뿐입니다. 그 회사는 국가에 석유와 연료를 팝니다. 우리 말을 그 국가에 전해 줄 사람이 있다면 그 회사의 구매 담당자일 것입니다.
- 이유: S6·C2. 끝 문장이 C1("발주를 채우면 들어 준다")을 미리 반복하지 않도록, 정보원은 "누구에게 가야 하는가"만 알려 주고 "어떻게 하면 들어 주는가"는 3단계 설명에 맡긴다. 이 구도는 3단계 완료 편지(`FuelDoneText`: 구매 담당자가 우리 이름을 전해 주기로 함)와도 이어진다. 정체 공개 문장은 S2에 맞춰 "무장하지 않은 정찰용 무인기"로 용어만 통일(A7).

### D. 추가 점검

#### D1. `HD_Quest_HighContactUnion_Investor.questDescriptionRules` (첫 단락만)

- 현행 EN: The aircraft that circled our caravan belongs to [highFaction_name], a state of a few great cities that the members of [unionFaction_name] know only from the outside. Some of those members are pooling …(이하 동일)
- 현행 KO: 우리 캐러밴 상공을 선회한 항공기는 [highFaction_name]의 것입니다. 소수의 거대한 도시로 이루어진 이 국가를 [unionFaction_name]의 구성원들은 바깥에서만 압니다. 그 구성원 일부가 …(이하 동일)
- 수정 EN: [highFaction_name], whose aircraft circled the colony, is a state of a few great cities that the members of [unionFaction_name] know only from the outside. Some of those members are pooling their goods to open trade with it, and they want a partner who already knows the state's ways. They offer us a place among the partners for goods worth [investment] silver.
- 수정 KO: 정착지 상공을 선회한 항공기의 주인, [highFaction_name]은(는) 소수의 거대한 도시로 이루어진 국가로, [unionFaction_name]의 구성원들은 이 국가를 바깥에서만 압니다. 그 구성원 일부가 이 국가와의 교역을 열기 위해 물품을 모으고 있으며, 이 국가의 사정을 이미 아는 출자자를 원합니다. 그들은 은 [investment] 상당의 물품을 내면 우리를 출자자로 받아 주겠다고 합니다.
- 이유: 내용 오류. 냉전기 라인에서도 비행체는 정착지 맵 상공을 선회했다(도착 편지·불청객 설명). 냉전기 라인은 소속을 이미 알므로 "~의 것입니다"라고 새로 밝히는 문장보다 이미 아는 사실로 두는 편이 맞다.

#### D2. `HD_Quest_HighContact_ColdWar.questDescriptionRules`

- 현행 EN: A reconnaissance aircraft of [highFaction_name] circled over the colony for three hours and left without a word. Our years on the caravan roads taught us that the state does not send its eyes anywhere without a reason.<br>We already know people who can carry a message to it.
- 현행 KO: [highFaction_name]의 정찰기가 세 시간 동안 정착지 상공을 선회하다가 아무 말 없이 떠났습니다. 캐러밴으로 길을 오간 세월 동안 배운 것이 있다면, 그 국가는 이유 없이 눈을 보내지 않는다는 것입니다.<br>그쪽에 말을 전해 줄 사람은 이미 알고 있습니다.
- 수정 EN:
  ```
  questDescription->For three hours a reconnaissance aircraft of [highFaction_name] circled over the colony, then left without a word. We knew it by its shape from our years on the caravan roads, and those years also taught us that the state does not send its eyes anywhere without a reason.

  We already know people who can carry a message to it.
  ```
- 수정 KO:
  ```
  questDescription->[highFaction_name]의 정찰기가 세 시간 동안 정착지 상공을 선회하다가 아무 말 없이 떠났습니다. 캐러밴으로 길을 오간 세월 덕에 생김새만 보고도 알아보았고, 그 세월 동안 배운 것이 있다면 그 국가는 이유 없이 눈을 보내지 않는다는 것입니다.

  그쪽에 말을 전해 줄 사람은 이미 알고 있습니다.
  ```
- 이유: S4. 현행도 기종명은 없어 위반은 아니나, 국적을 무엇으로 알아봤는지가 빠져 있다. 캐러밴 경험으로 모양을 알아봤다는 근거만 더한다(기종·무장 언급 없음). 경미한 수정이므로 원 세션이 생략해도 S4 위반은 아니다.

#### D3. LOW 1·2단계

`KnowSomeone`("그런 항공기를 누가 띄우는지 아는 사람"), `AskedText`("그런 항공기를 꿰고 있는 정보원"), `PriceOfInformation`("그 항공기가 어디서 왔는지 안다는 정보원")은 정체를 모르는 상태와 맞는다. 수정 없음.

#### D4. 용어 일관성

1절 "용어 기준" 표대로 정리했다. 해당 수정은 A1, A6(연합 KO 평의회), A7(연합), B3, C2에 반영돼 있다. 퀘스트 제목 "미확인 비행체"와 편지 제목 "정체불명의 항공기"는 제목끼리의 변주라 그대로 둔다.

#### D5. 그 밖의 TextReviewRules 점검

- 현실 고유명사: ThingDef의 "MQ-1 프레데터", "헬파이어"는 기종 공개 금지(S2)로 A1에서 제거. 이 라인의 다른 표시 텍스트에는 기종명이 없다. `HD_Quest_HighContactUnion_Wiretap`과 SitePart의 "CROWS II"는 베세니카 시설 장비이고 정체 확인 뒤의 단계라 이번 범위 밖으로 둔다.
- 메타 설명: 퀘스트 설명의 운용 정보(납품 조건, 발각 조건 등)는 계약서·상태 설명 예외에 해당해 유지.
- 반복: C1·C2의 "이야기를 들어 준다" 중복은 C에서 해소.

## 4. 코드 변경 필요

1. **도착 편지 라인 분리** — `Source/Helodrace/ColdWar/HighContact.cs:205-206` (`SendFlyover`)
   - 현재: `ReceiveLetter("HD_HighContact_FlyoverLabel".Translate(), "HD_HighContact_FlyoverText".Translate(high.Name), LetterDefOf.NeutralEvent, uav, high)`
   - 변경: 라인을 `HighContactLineUtility.LineOf(Find.Scenario)`로 구해 `HighContactLineUtility.IsShortLine(line)`이면 `HD_HighContact_FlyoverLabelColdWar` / `HD_HighContact_FlyoverTextColdWar`.Translate(high.Name)을, 아니면 `HD_HighContact_FlyoverLabel` / `HD_HighContact_FlyoverText`.Translate()(인자 없음)를 쓴다. 라인은 이 시점에 아직 `line` 필드에 저장되지 않으므로(`StartLine`에서 저장) 시나리오에서 직접 구한다.
   - 공통 라인에서는 `relatedFaction` 인자(`high`)도 `null`로 넘긴다. 편지 UI가 관련 세력을 어디에 드러내는지 1.7에서 확인하지 못했으므로, 정체를 앞질러 보여 줄 여지를 없애는 쪽이 안전하다(미결 3).
   - 새 키 2개를 `Languages/English/Keyed/HighContact.xml`과 `Languages/Korean (한국어)/Keyed/HighContact.xml`에 추가한다.
2. **검사 체크 갱신(선택)** — `Source/Tests/HighContact/Checks.cs:266`의 Keyed 한국어 검사 목록에 `HD_HighContact_FlyoverTextColdWar`를 넣으면 새 키 누락을 잡을 수 있다.
3. 그 밖의 항목은 기존 키·필드의 문구 교체만으로 끝난다. `HD_Quest_HighContact_Common`에서 `[highFaction_name]`을 빼도 슬레이트 값은 그대로 두어도 된다(쓰지 않을 뿐).

## 5. 미결 사항

1. **검사 창 이름(A1)** — 두 라인 공용이라 하나로 정해야 한다.
   - (가) "무인 항공기 / unmanned aircraft" — 두 라인 모두 사실. **추천.**
   - (나) "정체불명의 항공기 / unidentified aircraft" — 공통 라인 편지 제목과 같아 통일감은 있으나 냉전기 라인과 어긋난다.
   - (다) 라인별 이름 — `HighContactFlyover`에서 `LabelNoCount`를 재정의해야 해 코드가 늘어난다. 효과 대비 과하다.
2. **경로 목록 머리말(A5)** — (가) 공용 "접촉 경로:" **추천**(키 분리 없음, 편지 제목과 같은 말). (나) 공통 "알아볼 길:" / 냉전기 "그 국가에 닿는 길:"로 분리 — 공통 라인에서는 경로가 정체 확인 뒤 접촉까지 이어지므로 "알아볼 길"이 후반 단계와 어긋나고, `QuestPart_HighContactLine.DescriptionPart`(`HighContactRoute.cs:289`) 분기도 필요하다.
3. **도착 편지의 관련 세력 인자** — 4절 1번처럼 공통 라인에서 `null`을 넘길지. 편지 화면이 세력 이름·아이콘을 표시하지 않는다면 바꿀 필요가 없다. 적용 단계에서 1.7 게임으로 편지를 열어 확인하고 정하는 것을 추천.
4. **기체 그림의 빈 장착대** — 비행체가 미사일 없는 `HD_MQ1_Hellfire0` 그림을 쓴다(HighFaction_Contact.md 2절). 텍스트에서는 무장 언급을 모두 뺐지만, 그림에 빈 장착대가 보인다면 S3의 의도와 어긋날 수 있다. 텍스트 범위 밖이므로 그대로 둘지, 장착대 없는 그림을 따로 둘지 사용자 판단이 필요하다. 추천: 이번에는 그대로 두고 그림 작업 때 함께 본다.
5. **냉전기 도착 편지 제목(A3)** — "낯익은 항공기 / Familiar aircraft"를 추천. 대안은 "{0}의 정찰기 / Reconnaissance aircraft of {0}"(국가명이 제목에 바로 보임, 본문과 중복).
6. **불청객 보강(D2)** — 현행도 S4 위반은 아니므로 적용 여부는 선택. 냉전기 도착 편지(A2 새 키)에 이미 "본 적 있는 모습"이 들어가므로 두 곳 중 한 곳만 둘 수도 있다. 추천: 둘 다 둔다(편지는 즉시 반응, 퀘스트는 남는 기록).
