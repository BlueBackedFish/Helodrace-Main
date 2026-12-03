# HIGH 연결 퀘스트라인 텍스트·설정 수정안 (1안)

[HIGH_퀘스트라인_수정지시_20261203.md](HIGH_퀘스트라인_수정지시_20261203.md)에 대한 1안이다. 게임 파일은 고치지 않았고, 이 문서만 새로 썼다. 현행 텍스트는 [HIGH_연결_퀘스트라인_텍스트_목록.md](HIGH_연결_퀘스트라인_텍스트_목록.md) 기준이다. 서식 인자(`{0}`, `[이름]`)와 줄바꿈 기호는 현행과 같게 유지했다. 바꾸지 않는 키는 쓰지 않았다.

## 1. 요약

1. 공통 라인의 정착지는 항공기가 **누구의 것인지 모른다.** 도착 편지·시작 퀘스트·경로 설명·1단계 퀘스트는 관찰 가능한 사실(긴 날개, 사람 없음, 무응답, 같은 자리를 도는 선회)과 "누구의 것인지 물어보자"까지만 쓴다. 소속(베세니카)은 경로별 정보 획득 단계에서 처음 나온다: LOW 2단계 편지, 제국 1단계 편지, 외지인 연합 1단계 편지.
2. 기종명(MQ-1·프레데터·헬파이어)과 무장 단서(레일)는 모든 키에서 제거한다. 정체가 밝혀진 뒤에는 "무장하지 않은 정찰 무인기"까지만 쓴다. 냉전기 라인은 별도 편지 키에서 캐러밴 경험으로 **베세니카의 정찰기라는 국적만** 알아본다.
3. 제국 루트의 상대는 장군·장교단이 아니라 **제국 정보부 연락관 한 사람**이다. 1단계에서 연락관이 공식 경로 밖에서 정보를 흘리고, 2단계에서 같은 연락관이 선물을 받고 공개 거래 도시 위치를 알려 준다.
4. LOW 3단계 문장은 "발주 물량을 채워 오는 정착지라면 만나 준다"로 고치고, 같은 내용을 되풀이하던 정보원 편지 끝 문장은 "연락하려면 발주부터 채워야 한다"로 바꿔 겹치지 않게 했다.
5. 키 분리는 편지 하나(`HD_HighContact_FlyoverText` → 공통/냉전기)뿐이다. 나머지는 기존 키의 문구 수정이다. 미결 사항 6건.

### 용어 기준 (D: 용어 일관성)

| 시점 | 한국어 | English | 쓰이는 곳 |
| --- | --- | --- | --- |
| 정체 확인 전 | 항공기, (물건 이름은) 무인 항공기 | aircraft, unmanned aircraft | 도착 편지, 시작 퀘스트, 경로 설명, 각 경로 1단계 설명, 물건 label |
| 정체 확인 직후 서술 | 무장하지 않은 정찰 무인기 | unarmed reconnaissance drone | LOW 2단계 편지, 제국 1단계 편지 |
| 이후·냉전기 짧은 문장 | 정찰기 | reconnaissance aircraft | 불청객 설명, 냉전기 도착 편지 |

"드론"은 한국어에서 쓰지 않는다(제국 편지의 "정찰 드론" → "정찰 무인기"). 기종명·무장명은 어느 칸에도 없다.

## 2. 정체 공개 흐름표 (A8)

굵게 표시한 칸이 그 경로에서 정체가 **처음 밝혀지는** 텍스트다. 경로는 서로 배타적이지 않고 각자 자기 단계에서 밝히므로, 한 경로에서 밝혀진 뒤에도 다른 경로의 확인 전 텍스트는 그대로 유지한다(미결 2).

### 공통 라인

| 구분 | 확인 전 (국가를 전제하지 않음) | 확인 시점 | 확인 후 |
| --- | --- | --- | --- |
| 공통 | 도착 편지 `FlyoverText`, 물건 `HD_MQ1_HighFlyover`, 떠남 메시지, 시작 퀘스트 `Common`, `LineRoutes`, 세 경로 `description` | — | — |
| LOW | 1단계 아는 사람?(`KnowSomeone`), 질문 전달 편지(`AskedText`), 2단계 설명(`PriceOfInformation`, "어디서 왔는지 안다는 정보원") | **2단계 정보원 편지 `InformationText`**: 소속·용도·거래 회사 | 3단계 연료 시장 이후 전부 `[highFaction_name]` 사용 |
| 제국 | 1단계 목격 보고 설명(`Sightings`) | **1단계 편지 `SightingsText`**: 연락관이 소속·용도·베세니카의 성격·공개 거래 도시 존재를 알려 줌 | 2단계 비공식 거래 이후 |
| 외지인 연합 | 1단계 접촉 설명(`Contact`) | **1단계 편지 `ContactText`**: 평의회가 소속과 "큰 도시 몇 개뿐인 국가"임을 알려 줌 | 2단계 공동 투자 이후 |

점검 결과: 현행에서는 도착 편지·시작 퀘스트·`Union`/`Empire` 경로 설명이 이미 국가를 전제해 있어 S1을 위반했다(A2·A4·A6). 위 수정으로 확인 전 칸은 모두 국가·기종·무장을 쓰지 않는다. 확인 후 칸에서 `[highFaction_name]`을 쓰는 퀘스트는 모두 해당 경로의 확인 편지 뒤에만 나온다(LOW 3~5단계, 제국 2~4단계, 연합 2~5단계). 한 가지 예외 후보는 연합 2단계 `JointVenture`의 "Since we asked about the state"이며, 1단계 편지 뒤라 문제없다.

### 냉전기 라인 (불청객)

| 구분 | 텍스트 | 정체 |
| --- | --- | --- |
| 도착 편지 | 신규 키 `HD_HighContact_FlyoverTextColdWar` | 캐러밴 경험으로 **베세니카의 정찰기라는 국적만** 알아봄. 기종 모름 |
| 시작 퀘스트 | `HD_Quest_HighContact_ColdWar` | 위와 같은 지식 위에서 서술 (수정 없음) |
| 경로 | `shortLineDescription` 3종 | "그 국가" 전제, 그대로 맞음 (수정 없음) |
| 단계 | LOW 1-C 이후, 제국 3단계(원정) 이후, 연합 2-C 이후 | 확인 단계 없음 |

## 3. 수정 항목

항목 번호는 지시서 2절의 번호다.

### A. 공통 라인: 정체 사전 노출 제거

#### A1. `HD_MQ1_HighFlyover` (ThingDef)

**label**
- 현행 EN: unarmed MQ-1 Predator
- 현행 KO: 무장하지 않은 MQ-1 프레데터
- 수정 EN: unmanned aircraft
- 수정 KO: 무인 항공기
- 이유: A1·S2·S3. 기종명·무장 상태 제거. 공통·냉전기 두 라인 모두에서 보이는 사실만 쓴다. "정체불명"은 냉전기 라인(국적을 아는 쪽)과 어긋나므로 뺐다(미결 4).

**description**
- 현행 EN: A long-winged reconnaissance aircraft with no one aboard. Its Hellfire rails are empty.
- 현행 KO: 사람이 타지 않는 긴 날개의 정찰 항공기입니다. 헬파이어 레일이 비어 있습니다.
- 수정 EN: A long-winged aircraft with no one aboard. It answers no calls.
- 수정 KO: 사람이 타지 않은 긴 날개의 항공기입니다. 호출에 응답하지 않습니다.
- 이유: A1·S3. "정찰"도 용도를 전제하므로 뺐고(정체 확인 전), 무장 언급 제거. 이 기체가 정찰용임은 확인 편지에서 밝힌다.

#### A2. 도착 편지

**`HD_HighContact_FlyoverText`** → 공통 라인용으로 수정
- 현행 EN: A long-winged aircraft with no one aboard is circling over the colony. Its missile rails are empty. Our radio picks up nothing on the open frequencies.<br><br>It belongs to {0}. The machine shops, radio traffic and power lines here have caught the attention of a state that rarely looks past its own frontier.
- 현행 KO: 사람이 타지 않은 긴 날개의 항공기가 정착지 상공을 선회하고 있습니다. 미사일 레일은 비어 있습니다. 무전기로는 공개 주파수에서 아무것도 잡히지 않습니다.<br><br>{0}의 항공기입니다. 변방 너머를 좀처럼 돌아보지 않던 국가가 이곳의 기계 공장과 무선 통신, 송전선에 눈길을 주었습니다.
- 수정 EN: A long-winged aircraft with no one aboard is circling over the colony. Calls on the open frequencies go unanswered, and it keeps to the same circle without leaving.\n\nNo one here knows whose it is.
- 수정 KO: 사람이 타지 않은 긴 날개의 항공기가 정착지 상공을 선회하고 있습니다. 공개 주파수로 호출해도 응답이 없고, 같은 원을 그리며 떠나지 않습니다.\n\n누구의 것인지 아는 사람은 이곳에 없습니다.
- 이유: A2·S1·S3. `{0}` 인자가 사라진다. 서술자가 정착지가 알 수 없는 상대의 동기(기계 공장·무선·송전선)를 설명하던 문장과 레일 문장을 제거했다. 편지 본문은 "몇 시간째" 같은 아직 일어나지 않은 시간 표현을 피했다.

**`HD_HighContact_FlyoverTextColdWar`** (신규 키, 냉전기 라인용)
- 수정 EN: A long-winged aircraft with no one aboard is circling over the colony. Calls on the open frequencies go unanswered.\n\nYears on the caravan roads were enough to tell whose it is: a reconnaissance aircraft of {0}.
- 수정 KO: 사람이 타지 않은 긴 날개의 항공기가 정착지 상공을 선회하고 있습니다. 공개 주파수로 호출해도 응답이 없습니다.\n\n캐러밴으로 길을 오간 세월이 있어 누구의 것인지는 알아볼 수 있습니다. {0}의 정찰기입니다.
- 이유: A2·S4. 국적과 정찰기라는 일반 용도만 알아본다. 기종은 모른다. `{0}`에는 기존처럼 세력 이름을 넘긴다. 키 분리는 4절.

#### A3. 편지 라벨·메시지

**`HD_HighContact_FlyoverLabel`**
- 현행 EN: Unidentified aircraft / 현행 KO: 정체불명의 항공기
- 수정 EN: Aircraft over the colony / 수정 KO: 정착지 상공의 항공기
- 이유: A3·S4. 같은 라벨을 쓰는 냉전기 라인은 도착 편지에서 정체를 알아보므로 "정체불명"이 본문과 충돌한다. 두 라인에 맞는 중립 표현으로 통일했다(미결 4).

**`HD_HighContact_FlyoverLeaving`**
- 현행 EN: The unidentified aircraft is turning away from the colony. / 현행 KO: 정체불명의 항공기가 정착지에서 기수를 돌립니다.
- 수정 EN: The aircraft is turning away from the colony. / 수정 KO: 항공기가 정착지에서 기수를 돌립니다.
- 이유: A3. 위와 같음.

`HD_HighContact_FlyoverInspect`("Circling the colony. It answers no calls.")는 그대로 맞다.

#### A4. `HD_Quest_HighContact_Common` 설명

- 현행 EN: For three hours an aircraft with no one aboard circled over the colony, then flew off without answering a single call. Its markings belong to [highFaction_name], a state that rarely looks past its own frontier.\n\nNo one here knows how to reach it. Those we trade with or stand beside may know more.
- 현행 KO: 사람이 타지 않은 항공기가 세 시간 동안 정착지 상공을 선회하다가 호출에 한 번도 응답하지 않고 떠났습니다. 기체의 표식은 변방 너머를 좀처럼 돌아보지 않는 국가, [highFaction_name]의 것입니다.\n\n이곳의 누구도 그 국가에 닿는 방법을 모릅니다. 우리와 거래하거나 손잡은 이들이라면 더 알지도 모릅니다.
- 수정 EN: For three hours an aircraft with no one aboard circled over the colony, then flew off without answering a single call. Nothing here tells us whose it was.\n\nThose we trade with or stand beside may know. We should ask them.
- 수정 KO: 사람이 타지 않은 항공기가 세 시간 동안 정착지 상공을 선회하다가 호출에 한 번도 응답하지 않고 떠났습니다. 이곳에서는 누구의 것인지 알 길이 없습니다.\n\n우리와 거래하거나 손잡은 이들이라면 알지도 모릅니다. 그들에게 물어봐야 합니다.
- 이유: A4·S1. `[highFaction_name]`과 "표식"(정체 노출·무장 정보처럼 확인 못 한 사실) 제거. "그 국가에 닿는 방법"이라는 국가 전제를 "누구의 것인지"로 바꿔 흐름을 "물어서 정체부터 알아낸다"로 잡았다.

#### A5. `HD_HighContact_LineRoutes`

- 현행 EN: Ways to reach the state: / 현행 KO: 그 국가에 닿는 길:
- 수정 EN: Ways forward: / 수정 KO: 나아갈 길:
- 이유: A5. 공통 라인 시작 퀘스트와 냉전기 시작 퀘스트가 공용하는 머리말이라 국가를 전제하지 않는 표현으로 바꿨다. 라인별 키 분리도 가능하나 코드 변경이 늘어 중립 문구로 해결했다(미결 5).

#### A6. 경로 정의 `description` (공통 라인에서 보임)

**`HD_HighContactRoute_Low.description`**
- 현행 EN: The traders of the Mercantile Association travel every road in the region. One of them may know who flies such aircraft, or know someone who does.
- 현행 KO: 상업조합의 상인들은 이 지역의 모든 길을 오갑니다. 그중 누군가는 그런 항공기를 띄우는 자들을 알거나, 아는 사람을 알고 있을지 모릅니다.
- 수정 EN: The traders of the Mercantile Association travel every road in the region. One of them may know whose aircraft this was, or know someone who does.
- 수정 KO: 상업조합의 상인들은 이 지역의 모든 길을 오갑니다. 그중 누군가는 그 항공기가 누구의 것인지 알거나, 아는 사람을 알고 있을지 모릅니다.
- 이유: A6·S1. "띄우는 자들"은 운용 주체가 있다는 전제라 "누구의 것인지"로 바꿨다(1단계 `KnowSomeone`과 같은 표현).

**`HD_HighContactRoute_Empire.description`** (B1 겸)
- 현행 EN: The Empire keeps watch over the skies of its rivals. Its officers may know whose aircraft this was and what it came to look at.
- 현행 KO: 제국은 경쟁자들의 하늘을 늘 지켜봅니다. 제국의 장교라면 그 항공기가 누구의 것이고 무엇을 살피러 왔는지 알지도 모릅니다.
- 수정 EN: The Empire's intelligence service watches the skies along its borders, and one of its liaisons can be reached by radio. The liaison may know whose aircraft this was.
- 수정 KO: 제국 정보부는 국경 일대의 하늘을 지켜보며, 그 연락관 한 사람과는 무전으로 닿을 수 있습니다. 연락관이라면 그 항공기가 누구의 것인지 알지도 모릅니다.
- 이유: A6·B1·S5. "경쟁자들의 하늘"은 항공기가 경쟁 세력 것임을 암시하고, "무엇을 살피러 왔는지"는 용도를 전제한다. "장교(Its officers)"는 S5와 충돌해 정보부 연락관 한 사람으로 바꿨다. "국경 일대"는 1단계 퀘스트의 현행 표현을 따랐다.

**`HD_HighContactRoute_Union.description`**
- 현행 EN: The outlander union deals with many peoples, and its members hear things on the trade roads. Its council may know more about the state that flies these aircraft.
- 현행 KO: 외지인 연합은 여러 세력과 교류하고, 그 구성원들은 교역로에서 이런저런 소식을 듣습니다. 연합 의회라면 이런 항공기를 띄우는 국가에 대해 더 알지도 모릅니다.
- 수정 EN: The outlander union deals with many peoples, and its members hear things on the trade roads. Its council may know whose aircraft this was.
- 수정 KO: 외지인 연합은 여러 세력과 교류하고, 그 구성원들은 교역로에서 이런저런 소식을 듣습니다. 연합 평의회라면 그 항공기가 누구의 것인지 알지도 모릅니다.
- 이유: A6·S1. 국가 전제 제거. "연합 의회"는 다른 키의 "평의회"와 표기를 맞췄다.

`shortLineDescription` 3종은 냉전기 라인(S4: 국적을 아는 상태) 범위 안에서 맞아 수정하지 않는다.

#### A7. 각 경로 1단계 (정체 확인 전/자리)

**`HD_Quest_HighContactLow_KnowSomeone`** (LOW 1단계 설명)
- 현행 EN: …Over the radio, ask whether any of them knows who flies aircraft like the one that circled the colony, or knows someone who would.
- 현행 KO: …무전으로 정착지 상공을 선회한 것과 같은 항공기를 누가 띄우는지 아는 사람이 있는지, 아니면 알 만한 사람을 아는지 물어봅니다.
- 수정 EN: The traders of [lowFaction_name] cross every road in the region and hear most of what passes along them. Over the radio, ask whether any of them knows whose aircraft it was that circled the colony, or knows someone who would.
- 수정 KO: [lowFaction_name]의 상인들은 이 지역의 모든 길을 오가며, 그 길에서 오가는 이야기도 대부분 듣습니다. 무전으로 정착지 상공을 선회한 항공기가 누구의 것인지 아는 사람이 있는지, 아니면 알 만한 사람을 아는지 물어봅니다.
- 이유: A7·D·S1. "같은 항공기를 띄우는 자"를 "누구의 것인지"로. 앞 문장은 현행 그대로다.

**`HD_Quest_HighContactEmpire_Sightings`** (제국 1단계 설명, B2)
- 현행 EN: [empireFaction_name] keeps watch over the skies along its borders, and an ally may ask what its officers have seen. Over the radio, report the aircraft that circled the colony and ask whose it was.
- 현행 KO: [empireFaction_name]은(는) 국경 너머의 하늘을 늘 지켜보고 있으며, 동맹이라면 그 장교들이 무엇을 보았는지 물어볼 수 있습니다. 무전으로 정착지 상공을 선회한 항공기를 보고하고 누구의 것인지 묻습니다.
- 수정 EN: The intelligence service of [empireFaction_name] keeps watch over the skies along its borders, and as allies we can reach one of its liaisons by radio. Report the aircraft that circled the colony and ask whose it was. Do not expect an official answer: whatever the liaison tells us will come from the liaison alone.
- 수정 KO: [empireFaction_name] 정보부는 국경 일대의 하늘을 늘 지켜보고 있으며, 동맹인 우리는 그 연락관 한 사람과 무전으로 닿을 수 있습니다. 무전으로 정착지 상공을 선회한 항공기를 보고하고 누구의 것인지 묻습니다. 공식 답변은 기대할 수 없습니다. 연락관이 개인 선에서 흘려 주는 것이 전부입니다.
- 이유: B2·S5. "장교들이 본 것을 물어볼 수 있다"를 "연락관에게 무전으로 보고한다 + 공식 답변이 아니라 연락관 개인이 흘리는 구조"로 바꿨다. "국경 너머"는 제국 관할 밖이라 어색해 "국경 일대"로 고쳤다.

**`HD_Quest_HighContactUnion_Contact`** (연합 1단계 설명)
- 현행 EN: …Over the radio, ask our allies about the aircraft that circled the colony, and let them know that we would like to reach the people who sent it.
- 현행 KO: …무전으로 동맹에게 정착지 상공을 선회한 항공기에 대해 묻고, 그 항공기를 보낸 이들과 닿고 싶다는 뜻을 전합니다.
- 수정 EN: The members of [unionFaction_name] trade with towns far beyond our region, and their council hears what the caravans bring back. Over the radio, ask our allies whose aircraft it was that circled the colony, and if it belongs to someone worth reaching, say that we would like to reach them.
- 수정 KO: [unionFaction_name]의 구성원들은 이 지역 너머 먼 마을들과도 교역하며, 그 평의회는 캐러밴이 가져오는 소식을 듣습니다. 무전으로 동맹에게 정착지 상공을 선회한 항공기가 누구의 것인지 묻고, 닿을 만한 상대라면 닿고 싶다는 뜻도 전합니다.
- 이유: A7·S1. "항공기를 보낸 이들"은 보낸 주체가 있다는 전제다. 1단계에서 연결 의사를 전하는 설계(편지 `ContactText`의 "연결하고 싶다는 뜻을 적어 두었다")는 유지한다.

**`HD_HighContactLow_InformationText`** (LOW 2단계 정보원 편지 = 정체 첫 공개, C2 겸)
- 현행 EN: The informant took the money and talked.\n\nThe aircraft belongs to {0}. The state flies such unarmed reconnaissance aircraft over settlements that have begun to build industry, to see who is worth dealing with. It rarely makes the first move itself.\n\nOnly one company trades with {0}: {1}. It sells the state oil and fuel, and its buyer will hear out anyone who fills an order.
- 현행 KO: 정보원은 돈을 받고 입을 열었습니다.\n\n그 항공기는 {0}의 것입니다. 그 국가는 산업을 일으키기 시작한 정착지 위로 무장하지 않은 정찰기를 보내 거래할 만한 상대인지 살펴봅니다. 먼저 손을 내미는 일은 드뭅니다.\n\n{0}과(와) 거래하는 회사는 {1} 하나뿐입니다. 그 회사는 국가에 석유와 연료를 팔며, 그 구매 담당자는 발주를 채워 주는 사람이라면 누구든 이야기를 들어 줍니다.
- 수정 EN: The informant took the money and talked.\n\nThe aircraft belongs to {0}. It is an unarmed reconnaissance drone. The state flies such drones over settlements that have begun to build industry, to see who is worth dealing with. It rarely makes the first move itself.\n\nOnly one company trades with {0}: {1}. It sells the state oil and fuel. To reach its buyer, a colony has to fill an order first.
- 수정 KO: 정보원은 돈을 받고 입을 열었습니다.\n\n그 항공기는 {0}의 것입니다. 무장하지 않은 정찰 무인기로, 그 국가는 산업을 일으키기 시작한 정착지 위로 이런 무인기를 보내 거래할 만한 상대인지 살펴봅니다. 먼저 손을 내미는 일은 드뭅니다.\n\n{0}과(와) 거래하는 회사는 {1} 하나뿐입니다. 그 회사는 국가에 석유와 연료를 팔며, 그 구매 담당자에게 닿으려면 발주부터 채워야 합니다.
- 이유: A7·C2·S2. "정찰기" 한 단어를 제국 편지와 같은 "무장하지 않은 정찰 무인기"로 통일(기종명 없는 일반 서술). 끝 문장은 C1과 같은 내용을 되풀이하지 않도록 "문을 여는 쪽" 표현 대신 "닿으려면 발주부터"로 바꿨다. 정보 내용(소속·용도·회사·구매 담당자·발주)은 모두 보존.

### B. 제국 루트: 정보부 연락관

B1은 A6(`Empire.description`), B2는 A7(`Sightings`)에 있다. 용어: 연락관은 "제국 정보부 연락관"을 처음 언급할 때만 소속을 붙이고 이후는 "연락관"으로 쓴다. 이름 있는 폰은 만들지 않는다.

**B3. `HD_HighContactEmpire_SightingsLabel`**
- 현행 EN: What the Empire saw / 현행 KO: 제국이 본 것
- 수정 EN: What the liaison let slip / 수정 KO: 연락관이 흘린 말
- 이유: B3·S5. 제국 전체가 본 것이 아니라 연락관이 개인적으로 알려 준 것이 핵심이다.

**B3. `HD_HighContactEmpire_SightingsText`**
- 현행 EN: The officers of {1} knew the aircraft at once.\n\nIt belongs to {0}, a Helod state and an enemy of the Empire. The aircraft is an unarmed reconnaissance drone. The state flies them over settlements that have begun to build industry, to see who is worth dealing with.\n\n{0} is a centralized state that keeps to a few vast cities, each walled and heavily guarded. It deals with outsiders only through its public trade cities, and the Empire knows where one of them lies.
- 현행 KO: {1}의 장교들은 그 항공기를 곧바로 알아보았습니다.\n\n그것은 헤로드 국가이자 제국의 적인 {0}의 것입니다. 무장하지 않은 정찰 드론으로, …
- 수정 EN: The liaison of {1}'s intelligence service heard our report through. Officially there is nothing to say, so the liaison told us what they knew in private.\n\nThe aircraft belongs to {0}, a Helod state and an enemy of the Empire. It is an unarmed reconnaissance drone. The state flies such drones over settlements that have begun to build industry, to see who is worth dealing with.\n\n{0} is a centralized state that keeps to a few vast cities, each walled and heavily guarded. It deals with outsiders only through its public trade cities, and the Empire knows where one of them lies.
- 수정 KO: {1} 정보부의 연락관은 우리 보고를 끝까지 들었습니다. 공식적으로는 할 말이 없다면서, 아는 것을 개인 선에서 알려 주었습니다.\n\n그 항공기는 헤로드 국가이자 제국의 적인 {0}의 것입니다. 무장하지 않은 정찰 무인기로, 그 국가는 산업을 일으키기 시작한 정착지 상공에 이런 무인기를 띄워 거래할 만한 상대인지 살핍니다.\n\n{0}은(는) 소수의 거대한 도시에 모여 사는 중앙집권 국가이며, 도시마다 성벽을 두르고 삼엄하게 지킵니다. 외부인과는 공개 거래 도시를 통해서만 상대하는데, 제국은 그중 한 곳의 위치를 알고 있습니다.
- 이유: B3·S2·S5. 첫 문단을 "장교들이 곧바로 알아봄"에서 연락관 개인 정보 제공으로 바꾸고, "정찰 드론"을 "정찰 무인기"로 통일. 둘째·셋째 문단의 정보(소속·적대·용도·베세니카의 성격·공개 거래 도시의 존재)는 그대로다. 이름은 만들지 않았다.

**B4. `HD_Quest_HighContactEmpire_OffTheRecord`**
- 현행 EN: An officer of [empireFaction_name] knows where [highFaction_name] keeps a public trade city, one of the few places where the state receives outsiders. What the Empire knows about its enemy is not given away, but the officer will say it off the record for a gift worth [payment] silver.\n\nThe gift may be silver or gold, … (이하 동일)
- 현행 KO: [empireFaction_name]의 한 장교가 [highFaction_name]의 공개 거래 도시, 곧 그 국가가 외부인을 받아들이는 몇 안 되는 곳의 위치를 알고 있습니다. 제국이 적에 대해 아는 것은 공짜로 내주지 않지만, 은 [payment] 상당의 선물을 받으면 장교가 비공식적으로 알려 주겠다고 합니다.\n\n(이하 동일)
- 수정 EN: The same liaison of [empireFaction_name] knows where [highFaction_name] keeps a public trade city, one of the few places where the state receives outsiders. What the Empire knows about its enemy is not given away, but the liaison will pass it on off the record for a gift worth [payment] silver.\n\n(이하 현행 그대로)
- 수정 KO: 앞서 우리에게 말해 준 [empireFaction_name] 정보부의 연락관은 [highFaction_name]의 공개 거래 도시, 곧 그 국가가 외부인을 받아들이는 몇 안 되는 곳의 위치를 알고 있습니다. 제국이 적에 대해 아는 것은 공짜로 내주지 않지만, 은 [payment] 상당의 선물을 받으면 연락관이 비공식적으로 알려 주겠다고 합니다.\n\n(이하 현행 그대로)
- 이유: B4·S5. "An officer"를 같은 연락관으로 연결(1단계에서 흘려 준 사람이 2단계도 담당). 선물 대가 구도는 유지. "정보부"는 1단계에서 처음 설명했으므로 여기서는 이어 쓴다.

**B4. `HD_HighContactEmpire_LocationText`**
- 현행 EN: The officer of {1} took the gift and marked a public trade city of {0} on our map. Officially, the conversation never took place.
- 현행 KO: {1}의 장교는 선물을 받고 {0}의 공개 거래 도시 한 곳을 우리 지도에 표시해 주었습니다. 공식적으로 이 대화는 없었던 일입니다.
- 수정 EN: The liaison of {1} took the gift and marked a public trade city of {0} on our map. Officially, the conversation never took place.
- 수정 KO: {1} 연락관은 선물을 받고 {0}의 공개 거래 도시 한 곳을 우리 지도에 표시해 주었습니다. 공식적으로 이 대화는 없었던 일입니다.
- 이유: B4·S5. 호칭만 교체. 3 문장 구조는 유지.

`HD_HighContactEmpire_Paid`("Handed over … for {2}"), `HD_HighContactRoute_Empire_Entry`/`Step_*`(B5)는 변경 없음.

### C. LOW 루트 문장

**C1. `HD_Quest_HighContactLow_FuelMarket`** (첫 단락만 수정, 이하 현행 그대로)
- 현행 EN: [company] is the only company that trades with [highFaction_name]. Its buyer has no time for strangers, but a colony that fills an order earns a hearing.
- 현행 KO: [highFaction_name]과(와) 거래하는 회사는 [company] 하나뿐입니다. 그 구매 담당자는 낯선 이에게 시간을 내주지 않지만, 발주를 채워 준 정착지의 이야기는 들어 줍니다.
- 수정 EN: (변경 없음) [company] is the only company that trades with [highFaction_name]. Its buyer has no time for strangers, but a colony that fills an order earns a hearing.
- 수정 KO: [highFaction_name]과(와) 거래하는 회사는 [company] 하나뿐입니다. 그 구매 담당자는 낯선 이에게 시간을 내주지 않지만, 발주 물량을 채워 오는 정착지라면 만나 줍니다.
- 이유: C1·S6. "정착지의 이야기를 들어 준다"는 한국어에서 이야기가 목적어가 되어 어색하고, "채워 준"도 시제·방향이 어긋난다. "채워 오는 정착지라면 만나 준다"로 자연스럽게 고쳤다. 영어 "earns a hearing"은 자연스러워 그대로 둔다. 이 퀘스트는 확인 편지 뒤에 나오므로 `[highFaction_name]` 사용은 문제없다.

**C2.** `HD_HighContactLow_InformationText` 끝 문장은 A7 항목에 포함해 수정했다. C1과 같은 말을 되풀이하지 않고, "발주부터 채워야 구매 담당자에게 닿는다"는 정보만 남긴다.

### D. 추가 점검

| 대상 | 판정 | 수정안 |
| --- | --- | --- |
| `HD_Quest_HighContactUnion_Investor` (냉전기 2-C) "The aircraft that circled our caravan" | 어긋남. 비행체가 선회한 곳은 캐러밴이 아니라 정착지(A2). | 아래 참조 |
| `HD_Quest_HighContact_ColdWar` (불청객) | S4와 맞음. "정찰기"와 국적만 말하고 기종을 모른다. | 수정 없음 |
| LOW 1단계(`KnowSomeone`)·2단계(`PriceOfInformation`) | 1단계는 A7로 수정. 2단계 "where the aircraft came from"은 국가를 전제하지 않아 맞음. `AskedText`("a certain informant keeps track of such aircraft")도 맞음. | 수정 없음 |
| 용어("드론/무인기/정찰기/항공기/비행체") | 제국 편지의 "정찰 드론"이 유일한 이탈. "비행체"는 퀘스트 이름 "미확인 비행체"에만 쓰이고 본문은 "항공기". | 용어 기준표 적용. 퀘스트 이름은 유지 |
| 그 밖 TextReviewRules | `FlyoverText`의 서술자 해설(정착지가 알 수 없는 동기)은 설정 불일치(C항목 아님, G·설정 불일치). 현실 고유명사 잔존: 기종명 2건(A1). 홍보식 문체 없음. 영어/한국어 의미 불일치: 현행 KO 1건은 C1. | 위 항목에 반영 |

**`HD_Quest_HighContactUnion_Investor`**
- 현행 EN: The aircraft that circled our caravan belongs to [highFaction_name], a state of a few great cities that the members of [unionFaction_name] know only from the outside. …
- 현행 KO: 우리 캐러밴 상공을 선회한 항공기는 [highFaction_name]의 것입니다. 소수의 거대한 도시로 이루어진 이 국가를 [unionFaction_name]의 구성원들은 바깥에서만 압니다. …
- 수정 EN: The aircraft that circled the colony belongs to [highFaction_name], a state of a few great cities that the members of [unionFaction_name] know only from the outside. … (이하 현행 그대로)
- 수정 KO: 정착지 상공을 선회한 항공기는 [highFaction_name]의 것입니다. 소수의 거대한 도시로 이루어진 이 국가를 [unionFaction_name]의 구성원들은 바깥에서만 압니다. … (이하 현행 그대로)
- 이유: D·A2. 선회 대상은 정착지다. 냉전기 라인은 국적을 알아본 상태라 `[highFaction_name]` 사용은 맞다.

### 수정하지 않은 키 (확인 결과 유지)

`HD_HighContactRoute_*` 의 `label`·`shortLine*`, `RouteLocked/Active/...`, 모든 단계 이름, `Entry` 문구, LOW 3~5단계 편지·설명(`FuelDone`, `Rescued`, `Died`, `Sealed`, `Connected`, `MissingPerson`, `BusinessAsUsual`), 제국 3·4단계, 연합 2~5단계(`Venture`, `Wiretap`, `RelayNetwork`, `TradePartnership` 및 편지), `HD_SettlementFireSupport_*`. 확인 후 단계이며 기종·무장·연락관 설정과 충돌하지 않는다. `ContactText`("The council had heard of the aircraft. It belongs to {1}…")는 연합 1단계의 정체 첫 공개 자리로 S1과 일치해 그대로 둔다.

## 4. 코드 변경 필요

1. **도착 편지 키 분리** — `Source/Helodrace/ColdWar/HighContact.cs:205-206` (`SendFlyover`)
   - 현재: `"HD_HighContact_FlyoverText".Translate(high.Name)`를 두 라인이 공유하고 `ReceiveLetter(..., uav, high)`로 세력을 연결한다.
   - 변경: `HighContactLineUtility.IsShortLine(HighContactLineUtility.LineOf(Find.Scenario))`로 분기한다. 냉전기 라인은 `"HD_HighContact_FlyoverTextColdWar".Translate(high.Name)`과 기존처럼 `high`를 넘기고, 공통 라인은 `"HD_HighContact_FlyoverText".Translate()`(인자 없음)와 **`relatedFaction`을 `null`로** 넘긴다. 세력을 연결하면 편지 창에 세력 아이콘과 이름이 표시되어 정체를 미리 보여 주기 때문이다.
2. **신규 Keyed 키** — `Languages/English/Keyed/HighContact.xml`에 `HD_HighContact_FlyoverTextColdWar`(위 EN), `Languages/Korean (한국어)/Keyed/HighContact.xml`에 같은 키(위 KO). `HD_HighContact_FlyoverText`는 인자 `{0}`을 제거한다.
3. **정체 노출 점검(코드 확인, 수정은 필요 시)** — `Source/Helodrace/ModernWar/HighContactFlyover.cs`의 `SendOver`가 비행체에 세력을 부여하는지 확인한다. 공통 라인에서 검사 창에 세력명이 뜨면 S1이 깨진다. 부여하지 않으면 변경 없음.
4. 그 밖의 항목(물건 label/description, 퀘스트·경로 텍스트, 편지 문구)은 XML·Keyed 문구 교체뿐이며 코드 변경이 없다. 한국어는 `Languages/Korean (한국어)/DefInjected/ThingDef·QuestScriptDef·Helodrace.HighContactRouteDef/HighContact*.xml`과 `Keyed/HighContact*.xml`에서 바꾼다.

## 5. 미결 사항

1. **연락관 호칭.** 선택지: (a) "정보부의 연락관"(첫 언급)·"연락관"(이후), (b) "정보 연락관"으로 전체 통일. 추천 (a). EN은 "intelligence service" / "liaison"으로 대응한다. 이름 있는 폰은 만들지 않았다.
2. **정체 공개 범위.** 지금은 경로마다 자기 단계에서 밝히고, 다른 경로의 확인 전 텍스트는 그대로 남는다(예: LOW에서 이미 소속을 알아낸 뒤에도 제국 1단계 설명은 "누구의 것인지 묻는다"). 선택지: (a) 경로별 공개 유지, (b) 한 번 밝혀지면 전역 플래그로 이후 다른 경로 텍스트도 바꿈. 추천 (a). 텍스트 키가 늘지 않고, 같은 정보를 여러 경로로 교차 확인하는 이야기로 읽힌다.
3. **"무장하지 않은" 표기.** 확인 편지의 "무장하지 않은 정찰 무인기"는 S2가 허용하는 일반 서술로 남겼다. S3(무장 단서 제거)를 엄격히 읽으면 "정찰 무인기"만 남길 수 있다. 추천: 유지. 베세니카가 위협이 아니라 거래 상대를 살피는 쪽이라는 설정의 핵심 정보다.
4. **냉전기 라인의 물건·편지 라벨 공유.** 물건 label은 "무인 항공기", 편지 라벨은 "정착지 상공의 항공기"로 두 라인이 공유한다. 선택지: (a) 공유(추천), (b) 편지 라벨도 냉전기용 키로 분리해 "{0}의 정찰기"로 표기. (b)는 키·코드가 1개 늘고 이득이 작다.
5. **`LineRoutes` 머리말.** 공용 중립 문구("나아갈 길")로 했다. 선택지: 공통 "누구의 것인지 알아낼 길", 냉전기 "그 국가에 닿는 길"로 키 분리. 추천: 중립 단일 키(코드 변경 없음).
6. **베세니카 소속 인식의 이야기상 근거.** 냉전기 도착 편지는 "캐러밴으로 길을 오간 세월"로 국적을 알아본다고 썼다. 설정 문서에는 이 근거가 없어 새 설정을 만들지 않으려 지금 문구를 최소로 잡았다. 문구가 과하다고 보면 "알아봅니다"만 남길 수 있다.
