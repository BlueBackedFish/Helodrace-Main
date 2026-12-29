# HIGH 세력 연결 퀘스트라인 텍스트 목록

베세니카(HIGH) 접촉 라인의 표시 텍스트를 한곳에 모은 목록이다. `Languages/*/Keyed/HighContact*.xml`, `Languages/Korean (한국어)/DefInjected/*/HighContact*.xml`, `Defs/ColdWar/HighContact*.xml`에서 뽑았다(2026-12-03). 설계·진행 조건은 [HighFaction_Contact.md](HighFaction_Contact.md)를 본다.

- 퀘스트·정의 텍스트: 영어 원문은 Def 필드, 한국어는 DefInjected.
- 편지·메시지·UI 문구: Keyed 키 하나에 영어/한국어를 나란히 둔다.
- `[이름]` 형태는 게임이 채우는 규칙 변수다.

## 공통 (시작 퀘스트·경로 선택)

### 정의 텍스트 · Helodrace.HighContactRouteDef

**`HD_HighContactRoute_Low`**

- `label`
  - EN: through the Mercantile Association
  - KO: 상업조합을 통해
- `description`
  - EN: The traders of the Mercantile Association travel every road in the region. One of them may know who flies such aircraft, or know someone who does.
  - KO: 상업조합의 상인들은 이 지역의 모든 길을 오갑니다. 그중 누군가는 그런 항공기를 띄우는 자들을 알거나, 아는 사람을 알고 있을지 모릅니다.
- `shortLineDescription`
  - EN: For years our caravan did its business with the state through an Association clerk. We can still reach that clerk directly.
  - KO: 우리 캐러밴은 오랫동안 상업조합 직원 한 사람을 통해 그 국가와 거래했습니다. 지금도 그 직원에게 바로 연락할 수 있습니다.

**`HD_HighContactRoute_Empire`**

- `label`
  - EN: through the Empire
  - KO: 제국을 통해
- `shortLineLabel`
  - EN: through the public trade city
  - KO: 공개 거래 도시를 통해
- `description`
  - EN: The Empire keeps watch over the skies of its rivals. Its officers may know whose aircraft this was and what it came to look at.
  - KO: 제국은 경쟁자들의 하늘을 늘 지켜봅니다. 제국의 장교라면 그 항공기가 누구의 것이고 무엇을 살피러 왔는지 알지도 모릅니다.
- `shortLineDescription`
  - EN: Our caravan knows where the state's public trade city lies. Getting there in person is a long road.
  - KO: 우리 캐러밴은 그 국가의 공개 거래 도시가 어디 있는지 압니다. 직접 찾아가려면 먼 길입니다.

**`HD_HighContactRoute_Union`**

- `label`
  - EN: through the outlander union
  - KO: 외지인 연합을 통해
- `description`
  - EN: The outlander union deals with many peoples, and its members hear things on the trade roads. Its council may know more about the state that flies these aircraft.
  - KO: 외지인 연합은 여러 세력과 교류하고, 그 구성원들은 교역로에서 이런저런 소식을 듣습니다. 연합 의회라면 이런 항공기를 띄우는 국가에 대해 더 알지도 모릅니다.
- `shortLineDescription`
  - EN: Members of the outlander union are pooling goods to open trade with the state, and they want partners who already know its ways.
  - KO: 외지인 연합의 일부 구성원이 그 국가와 교역을 트려고 물자를 모으고 있습니다. 그들은 그 국가의 사정을 이미 아는 동업자를 찾습니다.

### 정의 텍스트 · QuestScriptDef

**`HD_Quest_HighContact_Common`**

- `questNameRules.rulesStrings`
  - EN: questName->Unidentified Aircraft
  - KO: questName->미확인 비행체
- `questDescriptionRules.rulesStrings`
  - EN: questDescription->For three hours an aircraft with no one aboard circled over the colony, then flew off without answering a single call. Its markings belong to [highFaction_name], a state that rarely looks past its own frontier.
    
    No one here knows how to reach it. Those we trade with or stand beside may know more.
  - KO: questDescription->사람이 타지 않은 항공기가 세 시간 동안 정착지 상공을 선회하다가 호출에 한 번도 응답하지 않고 떠났습니다. 기체의 표식은 변방 너머를 좀처럼 돌아보지 않는 국가, [highFaction_name]의 것입니다.
    
    이곳의 누구도 그 국가에 닿는 방법을 모릅니다. 우리와 거래하거나 손잡은 이들이라면 더 알지도 모릅니다.

**`HD_Quest_HighContact_ColdWar`**

- `questNameRules.rulesStrings`
  - EN: questName->Uninvited Guest
  - KO: questName->불청객
- `questDescriptionRules.rulesStrings`
  - EN: questDescription->A reconnaissance aircraft of [highFaction_name] circled over the colony for three hours and left without a word. Our years on the caravan roads taught us that the state does not send its eyes anywhere without a reason.
    
    We already know people who can carry a message to it.
  - KO: questDescription->[highFaction_name]의 정찰기가 세 시간 동안 정착지 상공을 선회하다가 아무 말 없이 떠났습니다. 캐러밴으로 길을 오간 세월 동안 배운 것이 있다면, 그 국가는 이유 없이 눈을 보내지 않는다는 것입니다.
    
    그쪽에 말을 전해 줄 사람은 이미 알고 있습니다.

### 정의 텍스트 · ThingDef

**`HD_MQ1_HighFlyover`**

- `label`
  - EN: unarmed MQ-1 Predator
  - KO: 무장하지 않은 MQ-1 프레데터
- `description`
  - EN: A long-winged reconnaissance aircraft with no one aboard. Its Hellfire rails are empty.
  - KO: 사람이 타지 않는 긴 날개의 정찰 항공기입니다. 헬파이어 레일이 비어 있습니다.

### Keyed (편지·메시지·UI)

| 키 | English | 한국어 |
| --- | --- | --- |
| `HD_HighContact_FlyoverLabel` | Unidentified aircraft | 정체불명의 항공기 |
| `HD_HighContact_FlyoverText` | A long-winged aircraft with no one aboard is circling over the colony. Its missile rails are empty. Our radio picks up nothing on the open frequencies.<br><br>It belongs to {0}. The machine shops, radio traffic and power lines here have caught the attention of a state that rarely looks past its own frontier. | 사람이 타지 않은 긴 날개의 항공기가 정착지 상공을 선회하고 있습니다. 미사일 레일은 비어 있습니다. 무전기로는 공개 주파수에서 아무것도 잡히지 않습니다.<br><br>{0}의 항공기입니다. 변방 너머를 좀처럼 돌아보지 않던 국가가 이곳의 기계 공장과 무선 통신, 송전선에 눈길을 주었습니다. |
| `HD_HighContact_FlyoverLeaving` | The unidentified aircraft is turning away from the colony. | 정체불명의 항공기가 정착지에서 기수를 돌립니다. |
| `HD_HighContact_FlyoverInspect` | Circling the colony. It answers no calls. | 정착지 상공을 선회 중. 호출에 응답하지 않습니다. |
| `HD_HighContact_LineRoutes` | Ways to reach the state: | 그 국가에 닿는 길: |
| `HD_HighContact_RouteLocked` | - {0}: not open yet. {1} | - {0}: 아직 열리지 않음. {1} |
| `HD_HighContact_RouteActive` | - {0}: {1} | - {0}: {1} |
| `HD_HighContact_RouteCompleted` | - {0}: done | - {0}: 완료 |
| `HD_HighContact_RouteSealed` | - {0}: closed for good | - {0}: 영구히 닫힘 |
| `HD_HighContact_LineIntranet` | The colony is connected to the state intranet. | 정착지가 국가 인트라넷에 연결되어 있습니다. |
| `HD_HighContact_RouteOpenedLabel` | Contact route: {0} | 접촉 경로: {0} |
| `HD_HighContact_RouteOpenedText` | {0}<br><br>First step: {1} | {0}<br><br>첫 단계: {1} |
| `HD_HighContact_IntranetGranted` | The colony is now connected to the {0} intranet. | 정착지가 {0} 인트라넷에 연결되었습니다. |
| `HD_HighContact_DebugPickLine` | HIGH contact line to start | 시작할 HIGH 접촉 라인 |
| `HD_HighContact_DebugPickRoute` | HIGH contact route to open | 열 HIGH 접촉 경로 |
| `HD_SettlementFireSupport_Label` | Incoming artillery | 포격 접근 |
| `HD_SettlementFireSupport_Text` | The defenders of this {0} settlement have called in its guns from beyond the horizon. Rounds of {1} are about to fall where our people are gathered.\n\nThe guns will not fire close to their own people or buildings. Spread out, or close in on the defenders. | {0} 정착지의 수비대가 지평선 너머의 포대에 지원을 요청했습니다. 곧 우리 사람들이 모여 있는 곳에 {1}이(가) 떨어집니다.\n\n포대는 자기 편 사람이나 건물 가까이에는 쏘지 않습니다. 흩어지거나 수비대에 바짝 붙으십시오. |
| `HD_SettlementFireSupport_Message` | {0} artillery is firing on our people again. | {0} 포병이 다시 우리 사람들에게 포격합니다. |

## LOW 루트 — 상업조합

### 정의 텍스트 · QuestScriptDef

**`HD_Quest_HighContactLow_KnowSomeone`**

- `questNameRules.rulesStrings`
  - EN: questName->Know Someone?
  - KO: questName->아는 사람?
- `questDescriptionRules.rulesStrings`
  - EN: questDescription->The traders of [lowFaction_name] cross every road in the region and hear most of what passes along them. Over the radio, ask whether any of them knows who flies aircraft like the one that circled the colony, or knows someone who would.
  - KO: questDescription->[lowFaction_name]의 상인들은 이 지역의 모든 길을 오가며, 그 길에서 오가는 이야기도 대부분 듣습니다. 무전으로 정착지 상공을 선회한 것과 같은 항공기를 누가 띄우는지 아는 사람이 있는지, 아니면 알 만한 사람을 아는지 물어봅니다.

**`HD_Quest_HighContactLow_OldContacts`**

- `questNameRules.rulesStrings`
  - EN: questName->Old Contacts
  - KO: questName->오래된 거래처
- `questDescriptionRules.rulesStrings`
  - EN: questDescription->For years our caravan settled its accounts with [highFaction_name] through a clerk of [lowFaction_name] who handled the state's trade. The clerk's call sign is still in our logbook. Call it over the radio and ask why the state is watching us.
  - KO: questDescription->우리 캐러밴은 수년 동안 [highFaction_name]과(와)의 거래를 그 국가의 교역을 맡은 [lowFaction_name] 담당자를 통해 정산해 왔습니다. 담당자의 호출 부호는 아직 업무 일지에 남아 있습니다. 무전으로 불러 그 국가가 왜 우리를 지켜보는지 물어봅니다.

**`HD_Quest_HighContactLow_PriceOfInformation`**

- `questNameRules.rulesStrings`
  - EN: questName->Price of Information
  - KO: questName->정보의 대가
- `questDescriptionRules.rulesStrings`
  - EN: questDescription->A trader of [lowFaction_name] has put us in touch with an informant who claims to know where the aircraft came from. The informant will not come to the colony and talks only over the radio, once [payment] Sthaler in banknotes have been paid.
  - KO: questDescription->[lowFaction_name]의 한 상인이 그 항공기가 어디서 왔는지 안다는 정보원과 연결해 주었습니다. 정보원은 정착지에 오지 않고 무전으로만 이야기하며, 스탈러 지폐 [payment]을 받은 뒤에야 입을 엽니다.

**`HD_Quest_HighContactLow_FuelMarket`**

- `questNameRules.rulesStrings`
  - EN: questName->Fuel Market
  - KO: questName->연료 시장
- `questDescriptionRules.rulesStrings`
  - EN: questDescription->[company] is the only company that trades with [highFaction_name]. Its buyer has no time for strangers, but a colony that fills an order earns a hearing.
    
    The company is short of refined fuel for its contract with the state. The buyer wants the following, delivered together by caravan to [settlementLabel] of [lowFaction_name] within [deadlineDays] days of accepting:
    [fuelList]
    
    The trip takes about [travelTime].
    
    Payment on delivery: [reward] silver.
    Deposit: [deposit] Sthaler in banknotes, taken on acceptance from a home map and returned on delivery.
    If the order is late, the deposit is lost and goodwill with [lowFaction_name] falls by [goodwillLoss].
  - KO: questDescription->[highFaction_name]과(와) 거래하는 회사는 [company] 하나뿐입니다. 그 구매 담당자는 낯선 이에게 시간을 내주지 않지만, 발주를 채워 준 정착지의 이야기는 들어 줍니다.
    
    회사는 국가와 맺은 계약에 쓸 정제 연료가 모자랍니다. 구매 담당자는 수락 후 [deadlineDays]일 안에 아래 물품을 한 캐러밴에 함께 실어 [lowFaction_name]의 [settlementLabel]에 납품하기를 원합니다.
    [fuelList]
    
    이동에는 약 [travelTime]이 걸립니다.
    
    납품 시 지급: 은 [reward].
    보증금: 스탈러 지폐 [deposit]. 수락할 때 본거지 맵에서 가져가고 납품하면 돌려줍니다.
    기한을 넘기면 보증금을 잃고 [lowFaction_name] 우호도가 [goodwillLoss] 떨어집니다.

**`HD_Quest_HighContactLow_MissingPerson`**

- `questNameRules.rulesStrings`
  - EN: questName->Missing Person
  - KO: questName->실종자
- `questDescriptionRules.rulesStrings`
  - EN: questDescription->[contact_nameFull], who handles the trade of [highFaction_name], was taken on the road by outlaws. [contact_nameDef] is locked in a cell at their hideout, under guard.
    
    Send a team to the hideout, open the cell and free [contact_nameDef]. Once free, [contact_nameDef] follows your orders until clear of the hideout and then goes home alone.
    
    If the team leaves without [contact_nameDef] or the outlaws move on, try again later. If [contact_nameDef] dies, the contact is lost for a long time. If our own people kill [contact_nameDef], no one in [highFaction_name] will deal with us this way again.
  - KO: questDescription->[highFaction_name]과(와)의 교역을 맡은 [contact_nameFull]이(가) 길에서 무법자들에게 붙잡혔습니다. [contact_nameDef]은(는) 그들의 은신처 감방에 갇혀 감시를 받고 있습니다.
    
    은신처로 구출팀을 보내 감방을 열고 [contact_nameDef]을(를) 풀어 주십시오. 풀려난 [contact_nameDef]은(는) 은신처를 벗어날 때까지 지시를 따르고, 그 뒤에는 혼자 집으로 돌아갑니다.
    
    [contact_nameDef]을(를) 데려오지 못한 채 구출팀이 떠나거나 무법자들이 자리를 옮기면 나중에 다시 시도해야 합니다. [contact_nameDef]이(가) 죽으면 오랫동안 연줄이 끊깁니다. 우리 손으로 [contact_nameDef]을(를) 죽이면 [highFaction_name]의 누구도 다시는 이 길로 우리와 거래하지 않습니다.

**`HD_Quest_HighContactLow_BusinessAsUsual`**

- `questNameRules.rulesStrings`
  - EN: questName->Business as Usual
  - KO: questName->거래 개시
- `questDescriptionRules.rulesStrings`
  - EN: questDescription->The clerk who handles the trade of [highFaction_name] is back at work and has offered to connect the colony to the state's intranet, the network its companies use in place of the radio. The connection fee is [payment] Sthaler in banknotes, paid over the radio.
  - KO: questDescription->[highFaction_name]과(와)의 교역을 맡은 담당자가 업무에 복귀해, 정착지를 그 국가의 인트라넷에 연결해 주겠다고 제안했습니다. 인트라넷은 그 국가의 회사들이 무전 대신 쓰는 통신망입니다. 연결비는 스탈러 지폐 [payment]이며 무전으로 지불합니다.

### 정의 텍스트 · SitePartDef

**`HD_HighContactLow_Hideout`**

- `label`
  - KO: 무법자 은신처
- `description`
  - KO: 감방에 포로 한 명이 갇혀 있는 무법자 은신처.

### 정의 텍스트 · JobDef

**`HD_HighContactLow_FreeContact`**

- `reportString`
  - EN: freeing TargetA.
  - KO: TargetA을(를) 풀어주는 중.

### Keyed (편지·메시지·UI)

| 키 | English | 한국어 |
| --- | --- | --- |
| `HD_HighContactRoute_Low_Entry` | Needs goodwill of {1} or more with {0}. | {0} 우호도 {1} 이상이 필요합니다. |
| `HD_HighContactRoute_Low_Step_1` | Know Someone? | 아는 사람? |
| `HD_HighContactRoute_Low_Step_2` | Price of Information | 정보의 대가 |
| `HD_HighContactRoute_Low_Step_3` | Fuel Market | 연료 시장 |
| `HD_HighContactRoute_Low_Step_4` | Missing Person | 실종자 |
| `HD_HighContactRoute_Low_Step_5` | Business as Usual | 거래 개시 |
| `HD_HighContactRoute_Low_Step_1C` | Old Contacts | 오래된 거래처 |
| `HD_HighContactRoute_Low_Step_2C` | Missing Person | 실종자 |
| `HD_HighContactRoute_Low_Step_3C` | Resumption | 재개 |
| `HD_HighContactLow_DebugPickStep` | LOW route step | LOW 루트 단계 |
| `HD_HighContactLow_TheContact` | the contact | 담당자 |
| `HD_HighContactLow_NeedRadio` | Needs a powered radio on a home map. | 본거지 맵에 전원이 들어온 무전기가 필요합니다. |
| `HD_HighContactLow_NeedMoney` | Needs {0} Sthaler in banknotes stored on the home map with the radio. | 무전기가 있는 본거지 맵에 스탈러 지폐 {0}이 보관되어 있어야 합니다. |
| `HD_HighContactLow_Paid` | Paid {0} Sthaler over the radio for {1}. | {1}: 무전으로 {0} 스탈러를 지불했습니다. |
| `HD_HighContactLow_FuelFailed` | The fuel order fell through. The buyer will take another order in {0}. | 연료 발주가 무산되었습니다. 구매 담당자는 {0} 뒤에 다시 발주를 받습니다. |
| `HD_HighContactLow_FuelLine` | {0} x{1} | {0} {1}개 |
| `HD_HighContactLow_FuelShort` | The buyer at {0} will not take the order until all of it is there. Still missing: {1}. | {0}의 구매 담당자는 물품이 모두 갖춰지기 전에는 받지 않습니다. 부족한 물품: {1}. |
| `HD_HighContactLow_FreeContact` | Free {0} | {0} 풀어주기 |
| `HD_HighContactLow_Freed` | {1} has opened the cell. {0} will follow your orders until clear of this place. | {1}이(가) 감방 문을 열었습니다. {0}은(는) 이곳을 벗어날 때까지 지시를 따릅니다. |
| `HD_HighContactLow_AskedLabel` | Question passed on | 질문 전달 |
| `HD_HighContactLow_AskedText` | {0} has passed our question along the trade roads. A trader answered that a certain informant keeps track of such aircraft, and promised to put us in touch within a few days. | {0}이(가) 우리 질문을 교역로에 돌렸습니다. 한 상인이 그런 항공기를 꿰고 있는 정보원을 안다며, 며칠 안에 연결해 주겠다고 약속했습니다. |
| `HD_HighContactLow_OldContactsLabel` | Clerk missing | 담당자 실종 |
| `HD_HighContactLow_OldContactsText` | The old call sign answered, but not with the clerk's voice. The office of {1} says the clerk who handles the trade of {0} set out on the road weeks ago and never arrived. The last word puts the clerk in outlaw hands. | 옛 호출 부호에서 응답이 왔지만 담당자의 목소리가 아니었습니다. {1} 사무소에 따르면 {0}과(와)의 거래를 맡은 담당자는 몇 주 전 길을 떠난 뒤 도착하지 않았습니다. 마지막 소식으로는 무법자들에게 붙잡혔다고 합니다. |
| `HD_HighContactLow_InformationLabel` | What the informant said | 정보원의 이야기 |
| `HD_HighContactLow_InformationText` | The informant took the money and talked.\n\nThe aircraft belongs to {0}. The state flies such unarmed reconnaissance aircraft over settlements that have begun to build industry, to see who is worth dealing with. It rarely makes the first move itself.\n\nOnly one company trades with {0}: {1}. It sells the state oil and fuel, and its buyer will hear out anyone who fills an order. | 정보원은 돈을 받고 입을 열었습니다.\n\n그 항공기는 {0}의 것입니다. 그 국가는 산업을 일으키기 시작한 정착지 위로 무장하지 않은 정찰기를 보내 거래할 만한 상대인지 살펴봅니다. 먼저 손을 내미는 일은 드뭅니다.\n\n{0}과(와) 거래하는 회사는 {1} 하나뿐입니다. 그 회사는 국가에 석유와 연료를 팔며, 그 구매 담당자는 발주를 채워 주는 사람이라면 누구든 이야기를 들어 줍니다. |
| `HD_HighContactLow_FuelDoneLabel` | The contact is missing | 담당자 부재 |
| `HD_HighContactLow_FuelDoneText` | The buyer of {1} accepted the fuel and agreed to pass our name on. But the clerk who handles the trade of {0} has not been heard from in weeks. Word on the road is that outlaws took the clerk. | {1}의 구매 담당자가 연료를 받고 우리 이름을 전해 주기로 했습니다. 하지만 {0}과(와)의 거래를 맡은 담당자가 몇 주째 연락이 끊겼습니다. 길에서 도는 소문으로는 무법자들이 담당자를 붙잡아 갔다고 합니다. |
| `HD_HighContactLow_RescuedLabel` | Contact rescued | 담당자 구출 |
| `HD_HighContactLow_RescuedText` | {0} has made it away from the hideout and gone home. Before leaving, {0} promised to connect the colony with {1} as soon as the clerk's office is open again. | {0}이(가) 은신처를 무사히 벗어나 집으로 돌아갔습니다. 떠나기 전, 사무소가 다시 열리는 대로 정착지를 {1}과(와) 연결해 주겠다고 약속했습니다. |
| `HD_HighContactLow_RescueFailedLabel` | Rescue failed | 구출 실패 |
| `HD_HighContactLow_RescueFailedText` | {0} is still in outlaw hands. The trail will turn up again in {1}. | {0}은(는) 아직 무법자들 손에 있습니다. {1} 뒤에 다시 행방이 드러날 것입니다. |
| `HD_HighContactLow_DiedLabel` | Contact dead | 담당자 사망 |
| `HD_HighContactLow_DiedText` | {0} is dead. It will take {1} before the trade office names someone new who will talk to us. | {0}이(가) 죽었습니다. 거래 사무소가 우리와 이야기할 새 담당자를 정하기까지 {1}이 걸릴 것입니다. |
| `HD_HighContactLow_SealedLabel` | Contact killed by the colony | 정착지가 담당자를 죽임 |
| `HD_HighContactLow_SealedText` | {0} was killed by our own people. No one in {1} will deal with us through the Association again. | {0}이(가) 우리 손에 죽었습니다. 이제 {1}의 누구도 상업조합을 통해 우리와 거래하지 않을 것입니다. |
| `HD_HighContactLow_ConnectedLabel` | Business as usual | 거래 개시 |
| `HD_HighContactLow_ConnectedText` | The fee has been paid through {1}, and the colony is connected to the intranet of {0}. | {1}을(를) 통해 연결비를 치렀고, 정착지가 {0}의 인트라넷에 연결되었습니다. |

## 제국 루트 / 공개 거래 도시

### 정의 텍스트 · QuestScriptDef

**`HD_Quest_HighContactEmpire_Sightings`**

- `questNameRules.rulesStrings`
  - EN: questName->Sightings
  - KO: questName->목격 보고
- `questDescriptionRules.rulesStrings`
  - EN: questDescription->[empireFaction_name] keeps watch over the skies along its borders, and an ally may ask what its officers have seen. Over the radio, report the aircraft that circled the colony and ask whose it was.
  - KO: questDescription->[empireFaction_name]은(는) 국경 너머의 하늘을 늘 지켜보고 있으며, 동맹이라면 그 장교들이 무엇을 보았는지 물어볼 수 있습니다. 무전으로 정착지 상공을 선회한 항공기를 보고하고 누구의 것인지 묻습니다.

**`HD_Quest_HighContactEmpire_OffTheRecord`**

- `questNameRules.rulesStrings`
  - EN: questName->Off the Record
  - KO: questName->비공식 거래
- `questDescriptionRules.rulesStrings`
  - EN: questDescription->An officer of [empireFaction_name] knows where [highFaction_name] keeps a public trade city, one of the few places where the state receives outsiders. What the Empire knows about its enemy is not given away, but the officer will say it off the record for a gift worth [payment] silver.
    
    The gift may be silver or gold, stored on the home map with the radio. Each gold counts as [goldValue] silver; silver is taken first.
  - KO: questDescription->[empireFaction_name]의 한 장교가 [highFaction_name]의 공개 거래 도시, 곧 그 국가가 외부인을 받아들이는 몇 안 되는 곳의 위치를 알고 있습니다. 제국이 적에 대해 아는 것은 공짜로 내주지 않지만, 은 [payment] 상당의 선물을 받으면 장교가 비공식적으로 알려 주겠다고 합니다.
    
    선물은 무전기가 있는 본거지 맵에 보관된 은 또는 금으로 냅니다. 금 1개는 은 [goldValue]로 치며, 은부터 가져갑니다.

**`HD_Quest_HighContactEmpire_Expedition`**

- `questNameRules.rulesStrings`
  - EN: questName->Expedition
  - KO: questName->원정
- `questDescriptionRules.rulesStrings`
  - EN: questDescription->[cityLabel] is a public trade city of [highFaction_name], about [cityDistance] tiles from the colony. Its gates are open to visitors who come in peace. The state answers no calls from strangers, so someone has to go there in person.
    
    Send a caravan to [cityLabel]. The journey takes about [travelTime]. The city will not receive a caravan while [highFaction_name] is hostile to us.
  - KO: questDescription->[cityLabel]은(는) [highFaction_name]의 공개 거래 도시로, 정착지에서 약 [cityDistance]타일 떨어져 있습니다. 평화롭게 찾아오는 방문자에게는 성문이 열려 있습니다. 그 국가는 낯선 이의 연락에 답하지 않으므로 누군가 직접 찾아가야 합니다.
    
    캐러밴을 [cityLabel]에 보내십시오. 이동에는 약 [travelTime]이 걸립니다. [highFaction_name]이(가) 우리와 적대하는 동안에는 도시가 캐러밴을 받아들이지 않습니다.

**`HD_Quest_HighContactEmpire_BorderControl`**

- `questNameRules.rulesStrings`
  - EN: questName->Border Control
  - KO: questName->입국 심사
- `questDescriptionRules.rulesStrings`
  - EN: questDescription->The border office of [cityLabel] does not take a stranger's word. Before it will vouch for the colony, it wants a consignment that went missing on the frontier: the cargo of a logistics warehouse of [highFaction_name], abandoned on the road between our colony and the city when its staff withdrew.
    
    Recover the cargo from the warehouse and bring it to [cityLabel] by caravan:
    [cargoList]
    
    The warehouse holds a little more than that. Whatever is left over is ours to keep. The office takes the cargo when the caravan reaches the city, while [highFaction_name] is not hostile to us.
  - KO: questDescription->[cityLabel] 출입국 사무소는 낯선 이의 말을 그대로 믿지 않습니다. 정착지의 신원을 보증하기 전에, 변경에서 행방이 끊긴 화물을 찾아오라고 합니다. 직원들이 철수하면서 우리 정착지와 그 도시 사이의 길목에 버려 두고 간 [highFaction_name] 물류창고의 화물입니다.
    
    창고에서 화물을 회수해 캐러밴으로 [cityLabel]까지 가져가십시오:
    [cargoList]
    
    창고에는 이보다 조금 더 많은 물건이 있습니다. 남는 물건은 우리가 가져도 됩니다. 사무소는 [highFaction_name]이(가) 우리와 적대하지 않는 동안 캐러밴이 도시에 도착하면 화물을 인수합니다.

### 정의 텍스트 · SitePartDef

**`HD_HighContactEmpire_Warehouse`**

- `label`
  - KO: 버려진 물류창고
- `description`
  - KO: 화물이 아직 안에 남아 있는 버려진 물류창고.

### Keyed (편지·메시지·UI)

| 키 | English | 한국어 |
| --- | --- | --- |
| `HD_HighContactRoute_Empire_Entry` | Needs an alliance with the Empire. | 제국과 동맹이어야 합니다. |
| `HD_HighContactRoute_Empire_Step_1` | Sightings | 목격 보고 |
| `HD_HighContactRoute_Empire_Step_2` | Off the Record | 비공식 거래 |
| `HD_HighContactRoute_Empire_Step_3` | Expedition | 원정 |
| `HD_HighContactRoute_Empire_Step_4` | Border Control | 입국 심사 |
| `HD_HighContactRoute_Empire_Step_5` | Trust | 신뢰 |
| `HD_HighContactEmpire_DebugPickStep` | Empire route step | 제국 루트 단계 |
| `HD_HighContactEmpire_NeedRadio` | Needs a powered radio on a home map. | 본거지 맵에 전원이 들어온 무전기가 있어야 합니다. |
| `HD_HighContactEmpire_NeedValue` | Needs silver or gold worth {0} silver stored on the home map with the radio. | 무전기가 있는 본거지 맵에 은 {0} 상당의 은 또는 금이 보관되어 있어야 합니다. |
| `HD_HighContactEmpire_Paid` | Handed over {0} silver and {1} gold for {2}. | {2}의 대가로 은 {0}개와 금 {1}개를 건넸습니다. |
| `HD_HighContactEmpire_CargoLine` | {0} x{1} | {0} x{1} |
| `HD_HighContactEmpire_CityHostile` | {0} will not receive our caravan while {1} is hostile to us. | {1}이(가) 우리와 적대하는 동안 {0}은(는) 우리 캐러밴을 받아들이지 않습니다. |
| `HD_HighContactEmpire_CargoShort` | The border office of {0} will not take the consignment until all of it is there. Still missing: {1}. | {0} 출입국 사무소는 화물이 모두 갖춰지기 전에는 받지 않습니다. 부족한 화물: {1}. |
| `HD_HighContactEmpire_CityLost` | The public trade city of {0} is gone. Another way into the state has to be found. | {0}의 공개 거래 도시가 사라졌습니다. 그 국가로 들어갈 다른 길을 찾아야 합니다. |
| `HD_HighContactEmpire_SightingsLabel` | What the Empire saw | 제국이 본 것 |
| `HD_HighContactEmpire_SightingsText` | The officers of {1} knew the aircraft at once.\n\nIt belongs to {0}, a Helod state and an enemy of the Empire. The aircraft is an unarmed reconnaissance drone. The state flies them over settlements that have begun to build industry, to see who is worth dealing with.\n\n{0} is a centralized state that keeps to a few vast cities, each walled and heavily guarded. It deals with outsiders only through its public trade cities, and the Empire knows where one of them lies. | {1}의 장교들은 그 항공기를 곧바로 알아보았습니다.\n\n그것은 헤로드 국가이자 제국의 적인 {0}의 것입니다. 무장하지 않은 정찰 드론으로, 그 국가는 산업을 일으키기 시작한 정착지 상공에 이런 드론을 띄워 거래할 만한 상대인지 살핍니다.\n\n{0}은(는) 소수의 거대한 도시에 모여 사는 중앙집권 국가이며, 도시마다 성벽을 두르고 삼엄하게 지킵니다. 외부인과는 공개 거래 도시를 통해서만 상대하는데, 제국은 그중 한 곳의 위치를 알고 있습니다. |
| `HD_HighContactEmpire_LocationLabel` | Trade city located | 거래 도시 위치 확인 |
| `HD_HighContactEmpire_LocationText` | The officer of {1} took the gift and marked a public trade city of {0} on our map. Officially, the conversation never took place. | {1}의 장교는 선물을 받고 {0}의 공개 거래 도시 한 곳을 우리 지도에 표시해 주었습니다. 공식적으로 이 대화는 없었던 일입니다. |
| `HD_HighContactEmpire_ArrivedLabel` | Arrived at the trade city | 거래 도시 도착 |
| `HD_HighContactEmpire_ArrivedText` | Our caravan has reached {0}. The guards let it through the outer gate, but the border office of {1} will not vouch for strangers until they have done it a service. It has a job for us. | 우리 캐러밴이 {0}에 도착했습니다. 경비병은 바깥 성문을 열어 주었지만, {1}의 출입국 사무소는 자신들에게 도움을 준 적 없는 외부인의 신원을 보증하지 않습니다. 사무소가 우리에게 맡길 일이 있다고 합니다. |
| `HD_HighContactEmpire_TrustLabel` | Trust | 신뢰 |
| `HD_HighContactEmpire_TrustText` | The border office of {0} has taken the consignment and entered the colony in its registers. The colony is now connected to the intranet of {1}. | {0} 출입국 사무소가 화물을 인수하고 정착지를 명부에 올렸습니다. 이제 정착지가 {1}의 인트라넷에 연결되었습니다. |

## 외지인 연합 루트

### 정의 텍스트 · QuestScriptDef

**`HD_Quest_HighContactUnion_Contact`**

- `questNameRules.rulesStrings`
  - EN: questName->Contact
  - KO: questName->접촉
- `questDescriptionRules.rulesStrings`
  - EN: questDescription->The members of [unionFaction_name] trade with towns far beyond our region, and their council hears what the caravans bring back. Over the radio, ask our allies about the aircraft that circled the colony, and let them know that we would like to reach the people who sent it.
  - KO: questDescription->[unionFaction_name]의 구성원들은 이 지역 너머 먼 마을들과도 교역하며, 그 평의회는 캐러밴이 가져오는 소식을 듣습니다. 무전으로 동맹에게 정착지 상공을 선회한 항공기에 대해 묻고, 그 항공기를 보낸 이들과 닿고 싶다는 뜻을 전합니다.

**`HD_Quest_HighContactUnion_JointVenture`**

- `questNameRules.rulesStrings`
  - EN: questName->Joint Venture
  - KO: questName->공동 투자
- `questDescriptionRules.rulesStrings`
  - EN: questDescription->Some members of [unionFaction_name] are pooling their goods to open trade with [highFaction_name]. Each partner puts in what it can, and the venture shares out what the trade earns. Since we asked about the state, they offer us a place among the partners for goods worth [investment] silver.
    
    They accept these goods, stored on the home map with the radio, and take them in this order until the value is reached:
    [goodsList]
  - KO: questDescription->[unionFaction_name]의 일부 구성원이 [highFaction_name]와(과)의 교역을 열기 위해 물품을 모으고 있습니다. 출자자마다 낼 수 있는 만큼 내고, 교역으로 번 것을 나눠 갖는 방식입니다. 우리가 그 국가에 대해 물었던 터라, 그들은 은 [investment] 상당의 물품을 내면 우리를 출자자로 받아 주겠다고 합니다.
    
    무전기가 있는 본거지 맵에 보관된 다음 물품을 받으며, 금액이 찰 때까지 이 순서대로 가져갑니다.
    [goodsList]

**`HD_Quest_HighContactUnion_Investor`**

- `questNameRules.rulesStrings`
  - EN: questName->Investor
  - KO: questName->투자자
- `questDescriptionRules.rulesStrings`
  - EN: questDescription->The aircraft that circled our caravan belongs to [highFaction_name], a state of a few great cities that the members of [unionFaction_name] know only from the outside. Some of those members are pooling their goods to open trade with it, and they want a partner who already knows the state's ways. They offer us a place among the partners for goods worth [investment] silver.
    
    They accept these goods, stored on the home map with the radio, and take them in this order until the value is reached:
    [goodsList]
  - KO: questDescription->우리 캐러밴 상공을 선회한 항공기는 [highFaction_name]의 것입니다. 소수의 거대한 도시로 이루어진 이 국가를 [unionFaction_name]의 구성원들은 바깥에서만 압니다. 그 구성원 일부가 이 국가와의 교역을 열기 위해 물품을 모으고 있으며, 이 국가의 사정을 이미 아는 출자자를 원합니다. 그들은 은 [investment] 상당의 물품을 내면 우리를 출자자로 받아 주겠다고 합니다.
    
    무전기가 있는 본거지 맵에 보관된 다음 물품을 받으며, 금액이 찰 때까지 이 순서대로 가져갑니다.
    [goodsList]

**`HD_Quest_HighContactUnion_Wiretap`**

- `questNameRules.rulesStrings`
  - EN: questName->Wiretap
  - KO: questName->도청
- `questDescriptionRules.rulesStrings`
  - EN: questDescription->[highFaction_name] does not answer strangers who call on bands it does not use. To learn which bands carry its trade, the venture wants to listen to one of the state's radio stations. [unionFaction_name] has sent us a set of [kitLabel] by drop pod and marked a station near the colony.
    
    Take the [kitLabel] to the station by caravan. The colonist who carries it can fit it anywhere within [zoneMargin] cells of the station's outer wall, outside the wall as well as in the yard, close enough to pick up the station's traffic. Then leave the map. The station must not learn that anyone was there: if its guards or the cameras of its CROWS II stations notice our people, or if any fighting breaks out, whether our people attack or come under fire, the attempt fails. Darkness, cover and standing still help.
  - KO: questDescription->[highFaction_name]은(는) 자신들이 쓰지 않는 대역으로 연락해 오는 낯선 이에게 응답하지 않습니다. 출자자들은 그 국가의 교역이 어느 대역으로 오가는지 알아내기 위해 전파소 한 곳을 엿듣고자 합니다. [unionFaction_name]이(가) 투하 캡슐로 [kitLabel]을(를) 보냈고, 정착지 근처의 전파소 한 곳을 표시해 두었습니다.
    
    [kitLabel]을(를) 캐러밴으로 전파소까지 가져가십시오. 그것을 지닌 정착민은 전파소 외벽에서 [zoneMargin]칸 안이라면 마당 안이든 외벽 바깥이든 어디에나 장비를 설치할 수 있습니다. 그 정도 거리면 전파소의 통신을 잡을 수 있습니다. 설치한 뒤 맵을 벗어나십시오. 전파소는 누군가 다녀갔다는 사실을 몰라야 합니다. 경비병이나 CROWS II 진지의 카메라가 우리 사람들을 알아채거나, 우리가 공격하든 공격받든 교전이 벌어지면 실패합니다. 어둠과 엄폐, 움직이지 않고 있는 것이 도움이 됩니다.

**`HD_Quest_HighContactUnion_RelayNetwork`**

- `questNameRules.rulesStrings`
  - EN: questName->Relay Network
  - KO: questName->중계망
- `questDescriptionRules.rulesStrings`
  - EN: questDescription->Our radios cannot reach [highFaction_name] on its trade band from this far away. [unionFaction_name] has given us [relayCount] relays for that band and marked [relayCount] points on the road between the colony and [settlementLabel].
    
    Send a caravan to each point. A relay is installed when the caravan stops there.
  - KO: questDescription->이렇게 멀리서는 우리 무전기가 [highFaction_name]의 교역 대역에 닿지 않습니다. [unionFaction_name]이(가) 그 대역의 중계기 [relayCount]개를 맡기고, 정착지와 [settlementLabel] 사이의 길목에 지점 [relayCount]곳을 표시해 두었습니다.
    
    지점마다 캐러밴을 보내십시오. 캐러밴이 그 지점에 멈추면 중계기가 설치됩니다.

**`HD_Quest_HighContactUnion_TradePartnership`**

- `questNameRules.rulesStrings`
  - EN: questName->Trade Partnership
  - KO: questName->교역 협력
- `questDescriptionRules.rulesStrings`
  - EN: questDescription->[unionFaction_name] is on the radio. The venture's first trade with [highFaction_name] has gone through over the new relays, and the state now accepts the partners as trading contacts. Answer the call to take part in the joint trade.
    
    Our share comes back as [returnValue] silver, the [investedValue] silver we put in and a fifth more, and the colony is connected to the state's intranet at no charge.
  - KO: questDescription->[unionFaction_name]에서 무전이 왔습니다. 새 중계기를 거쳐 출자자들의 첫 교역이 [highFaction_name]와(과) 성사되었고, 그 국가는 이제 출자자들을 교역 상대로 받아들입니다. 무전에 응답해 공동 교역에 참여하십시오.
    
    우리 몫으로 은 [returnValue]이(가) 돌아옵니다. 출자한 은 [investedValue]에 그 5분의 1을 더한 액수입니다. 정착지는 그 국가의 인트라넷에 무료로 연결됩니다.

### 정의 텍스트 · SitePartDef

**`HD_HighContactUnion_Station`**

- `label`
  - KO: 전파소
- `description`
  - KO: 경비병과 CROWS II 진지가 지키는, 성벽을 두른 그 국가의 전파소.

### 정의 텍스트 · JobDef

**`HD_HighContactUnion_InstallAnalyzer`**

- `reportString`
  - EN: installing analysis equipment.
  - KO: 분석 장비를 설치하는 중.

### 정의 텍스트 · ThingDef

**`HD_HighContactUnion_AnalysisKit`**

- `label`
  - EN: signal analysis equipment
  - KO: 신호 분석 장비
- `description`
  - EN: A sealed case of receivers, recorders and frequency counters packed by the outlander union's technicians, with a folding antenna. Set up close to a radio station, it records which bands the station uses and what passes over them.
  - KO: 외지인 연합의 기술자들이 꾸린 밀봉된 상자로, 수신기와 녹음기, 주파수 계수기, 접이식 안테나가 들어 있다. 전파소 가까이에 세워 두면 그 전파소가 쓰는 대역과 그 대역으로 오가는 내용을 기록한다.

**`HD_HighContactUnion_SignalConsole`**

- `label`
  - EN: signal console
  - KO: 신호 콘솔
- `description`
  - EN: A radio station's signal console: the receivers, switchboards and logging gear through which the station's traffic passes.
  - KO: 전파소의 신호 콘솔. 전파소의 통신이 모두 이 수신기와 교환대, 기록 장치를 거친다.

### 정의 텍스트 · WorldObjectDef

**`HD_HighContactUnion_RelayPoint`**

- `label`
  - EN: relay point
  - KO: 중계 지점
- `description`
  - EN: A point on the road marked by the outlander union, where a relay for the state's trade band should stand.
  - KO: 외지인 연합이 표시해 둔 길목의 한 지점. 그 국가의 교역 대역을 잇는 중계기가 이곳에 서야 한다.

### Keyed (편지·메시지·UI)

| 키 | English | 한국어 |
| --- | --- | --- |
| `HD_HighContactRoute_Union_Entry` | Needs an alliance with an outlander union. | 외지인 연합과 동맹이어야 합니다. |
| `HD_HighContactRoute_Union_Step_1` | Contact | 접촉 |
| `HD_HighContactRoute_Union_Step_2` | Joint Venture | 공동 투자 |
| `HD_HighContactRoute_Union_Step_3` | Wiretap | 도청 |
| `HD_HighContactRoute_Union_Step_4` | Relay Network | 중계망 |
| `HD_HighContactRoute_Union_Step_5` | Trade Partnership | 교역 협력 |
| `HD_HighContactRoute_Union_Step_2C` | Investor | 투자자 |
| `HD_HighContactUnion_DebugPickStep` | Outlander union route step | 외지인 연합 루트 단계 |
| `HD_HighContactUnion_NeedRadio` | Needs a powered radio on a home map. | 본거지 맵에 전원이 들어온 무전기가 있어야 합니다. |
| `HD_HighContactUnion_NeedGoods` | Needs accepted goods worth {0} silver stored on the home map with the radio. | 무전기가 있는 본거지 맵에 은 {0} 상당의 출자 물품이 보관되어 있어야 합니다. |
| `HD_HighContactUnion_GoodsLine` | {0} ({1} silver each) | {0} (개당 은 {1}) |
| `HD_HighContactUnion_GoodsTaken` | {0} x{1} | {0} x{1} |
| `HD_HighContactUnion_Invested` | Invested goods worth {0} silver for {2}: {1}. | {2}에 은 {0} 상당의 물품을 출자했습니다: {1}. |
| `HD_HighContactUnion_ContactLabel` | Cities of the state | 그 국가의 도시들 |
| `HD_HighContactUnion_ContactText` | The council of {0} had heard of the aircraft. It belongs to {1}, a state its traders know only from the outside.\n\nWhat the traders find strange about {1} is how few settlements it has, and how large they are: each one is a walled city bigger than any town in the region, and travelers seldom see the land between them.\n\nThe council has noted that we would like to reach the state, and will let us know if a way opens. | {0}의 평의회는 그 항공기에 대해 들은 적이 있었습니다. 그것은 {1}의 것으로, 연합의 상인들도 바깥에서만 아는 국가입니다.\n\n상인들이 {1}에 대해 특이하게 여기는 점은 정착지가 아주 적은 대신 하나하나가 무척 크다는 것입니다. 정착지마다 이 지역의 어느 마을보다도 큰 성벽 도시이며, 도시와 도시 사이의 땅은 여행자의 눈에 잘 띄지 않습니다.\n\n평의회는 우리가 그 국가와 닿고 싶어 한다는 뜻을 적어 두었고, 길이 열리면 알려 주겠다고 합니다. |
| `HD_HighContactUnion_VentureLabel` | A share in the venture | 공동 투자 참여 |
| `HD_HighContactUnion_VentureText` | Our goods, worth {2} silver, have joined the stock of the joint venture of {0}.\n\nThe partners still do not know how to make {1} answer them. The state talks among its cities by radio, but on bands that nobody outside knows. The venture wants to listen in on one of its radio stations first. | 은 {2} 상당의 우리 물품이 {0} 공동 투자의 밑천에 들어갔습니다.\n\n출자자들은 아직 {1}이(가) 자신들에게 응답하게 할 방법을 모릅니다. 그 국가는 도시끼리 무전으로 연락하지만, 바깥에서는 아무도 모르는 대역을 씁니다. 출자자들은 먼저 그 국가의 전파소 한 곳을 엿듣고자 합니다. |
| `HD_HighContactUnion_InvestorLabel` | A share in the venture | 공동 투자 참여 |
| `HD_HighContactUnion_InvestorText` | Our goods, worth {2} silver, have joined the stock of the joint venture of {0}.\n\nWe told the partners what our caravan has long known: the trade of {1} runs on the amateur bands. They no longer need to listen in on the state's stations, only to carry its trade band far enough to reach it. | 은 {2} 상당의 우리 물품이 {0} 공동 투자의 밑천에 들어갔습니다.\n\n우리는 캐러밴이 오래전부터 알던 사실을 출자자들에게 알려 주었습니다. {1}의 교역은 아마추어 무선 대역으로 오갑니다. 이제 그 국가의 전파소를 엿들을 필요는 없고, 그 대역을 거기까지 닿도록 이어 주기만 하면 됩니다. |
| `HD_HighContactUnion_KitArrivedLabel` | Analysis equipment | 분석 장비 |
| `HD_HighContactUnion_KitArrivedText` | {1} has sent the {0} for the wiretap. Take it to the marked radio station by caravan. | {1}이(가) 도청에 쓸 {0}을(를) 보냈습니다. 캐러밴으로 표시된 전파소까지 가져가십시오. |
| `HD_HighContactUnion_ZoneLabel` | Install zone | 설치 구역 |
| `HD_HighContactUnion_ZoneText` | Within {1} cells of the station's outer wall, the {0} can pick up the station's traffic. Right-click any cell in the marked zone, outside the wall or in the yard, with the colonist carrying it to set it up, then leave the map before anyone notices or any fighting starts. | 전파소 외벽에서 {1}칸 안이면 {0}이(가) 전파소의 통신을 잡을 수 있습니다. 표시한 구역 안, 외벽 바깥이든 마당 안이든 원하는 칸을 장비를 가진 정착민으로 우클릭해 설치한 뒤, 누구에게도 들키거나 교전하기 전에 맵을 벗어나십시오. |
| `HD_HighContactUnion_InstallKit` | Install analysis equipment here | 여기에 분석 장비 설치 |
| `HD_HighContactUnion_InstallNeedsKit` | must carry the analysis equipment | 분석 장비를 지니고 있어야 함 |
| `HD_HighContactUnion_KitInstalled` | {0} has installed the analysis equipment. Leave the map unseen. | {0}이(가) 분석 장비를 설치했습니다. 들키지 않고 맵을 벗어나십시오. |
| `HD_HighContactUnion_AlertLabel` | Wiretap in progress | 도청 진행 중 |
| `HD_HighContactUnion_StatusInstalled` | Equipment installed: leave the map unseen. | 장비 설치 완료: 들키지 않고 맵을 벗어나십시오. |
| `HD_HighContactUnion_StatusNotInstalled` | Equipment not installed yet. | 장비를 아직 설치하지 않았습니다. |
| `HD_HighContactUnion_StatusDetection` | Detection: {0}/100 | 발각도: {0}/100 |
| `HD_HighContactUnion_FailLabel` | Failed: {0} | 실패: {0} |
| `HD_HighContactUnion_FailDetected` | The station noticed our people. | 전파소가 우리 사람들을 알아챘습니다. |
| `HD_HighContactUnion_FailFired` | Our people attacked someone at the station. | 우리 사람들이 전파소에서 누군가를 공격했습니다. |
| `HD_HighContactUnion_FailAttacked` | Our people came under fire at the station, and fighting broke out. | 전파소에서 우리 사람들이 공격을 받아 교전이 벌어졌습니다. |
| `HD_HighContactUnion_FailAbandoned` | Our people left the station without installing the equipment. | 우리 사람들이 장비를 설치하지 못한 채 전파소를 떠났습니다. |
| `HD_HighContactUnion_FailKitLost` | The analysis equipment was lost. | 분석 장비를 잃었습니다. |
| `HD_HighContactUnion_FailHostile` | The guards of {0} are coming after our people. | {0}의 경비병들이 우리 사람들을 쫓아옵니다. |
| `HD_HighContactUnion_FailNeutral` | The guards of {0} order our people to leave. | {0}의 경비병들이 우리 사람들에게 떠나라고 명령합니다. |
| `HD_HighContactUnion_FailRetry` | The outlander union will send new equipment and mark another station in 5 days. | 외지인 연합이 5일 뒤 새 장비를 보내고 다른 전파소를 알려 줄 것입니다. |
| `HD_HighContactUnion_WiretapDoneLabel` | The trade band | 교역 대역 |
| `HD_HighContactUnion_WiretapDoneText` | The technicians of {0} have gone through the recordings. The trade of {1} runs on the amateur bands, the same ones our own radios use.\n\nThe state's stations are too far away for our sets to reach. The venture will need relays on the road to carry the band. | {0}의 기술자들이 녹음을 모두 살펴보았습니다. {1}의 교역은 아마추어 무선 대역, 곧 우리 무전기가 쓰는 바로 그 대역으로 오갑니다.\n\n그 국가의 전파소는 우리 무전기가 닿기에는 너무 멉니다. 출자자들은 그 대역을 이어 줄 중계기를 길목에 세워야 합니다. |
| `HD_HighContactUnion_RelayInstalled` | {0} has installed a relay ({1}/{2}). | {0}이(가) 중계기를 설치했습니다 ({1}/{2}). |
| `HD_HighContactUnion_RelayProgress` | Relays installed: {0}/{1} | 설치한 중계기: {0}/{1} |
| `HD_HighContactUnion_RelaysDoneLabel` | The relay network | 중계망 |
| `HD_HighContactUnion_RelaysDoneText` | All the relays stand. The partners of {0} are trying to reach {1} over them, and will call us when the state answers. | 중계기가 모두 섰습니다. {0}의 출자자들이 중계기를 거쳐 {1}에 연락을 시도하고 있으며, 그 국가가 응답하면 우리에게 연락할 것입니다. |
| `HD_HighContactUnion_PartnershipLabel` | Trade partnership | 교역 협력 |
| `HD_HighContactUnion_PartnershipText` | The joint trade of {0} with {1} has begun, and we are among its partners.\n\nOur share has arrived by drop pod: {3} silver for the {2} silver we invested. The colony is now connected to the state's intranet, free of charge. | {0}와(과) {1}의 공동 교역이 시작되었고, 우리도 그 출자자입니다.\n\n우리 몫이 투하 캡슐로 도착했습니다. 출자한 은 {2}에 대해 은 {3}입니다. 이제 정착지는 그 국가의 인트라넷에 무료로 연결되었습니다. |
