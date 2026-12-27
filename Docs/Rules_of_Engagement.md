# 교전수칙(ROE)과 손해 평가

작전 맵에 교전수칙을 켜면 플레이어 쪽의 발사·폭발·피해를 기록하고, 끝날 때 등급과 금액이 담긴 손해 평가서를 만든다. 돈이나 우호도는 깎지 않는다. 퀘스트가 결과 객체를 읽어 직접 처리한다.

코드는 `Source/Helodrace/Foundation/Roe/`, 정의는 `Defs/Foundation/RulesOfEngagement.xml`·`RoeWeaponCategories.xml`, 검사는 `Source/Tests/RulesOfEngagement`(`dotnet run`)에 있다.

## API (`Helodrace.Foundation.Roe.RulesOfEngagement`)

| 호출 | 하는 일 |
|---|---|
| `TryBegin(map, rules, label, operationId, announce)` | 작전 시작. 이미 켜진 맵이면 false |
| `End(map, showReport)` | 작전을 끝내고 `RoeReport` 반환. 기본으로 보고서 창을 연다 |
| `Cancel(map)` | 보고서 없이 해제 |
| `IsActive(map)`, `OperationOn(map)`, `AssessNow(map)` | 현재 상태와 중간 평가 |
| `Reports`, `ReportFor(operationId)`, `ShowReport(report)` | 끝난 보고서(최근 40건 저장) |
| `ViolationRecorded`, `OperationEnded` | 위반·종료 이벤트. 정적 이벤트이므로 구독은 시작할 때 한 번만 한다 |
| `RegisterPersonStatus(pawn => 상태 또는 null)` | 항복자·인질 같은 신분을 외부에서 판정. 시작할 때 한 번 등록 |
| `RegisterResponsible(thing => 책임자 또는 null)` | 무인기·장치를 조종한 폰으로 연결 |
| `Attribute(책임자, 표적)` | `using`으로 감싼 동안 생긴, 가해자 없는 피해와 폭발의 책임자를 지정 |
| `ReportViolation(...)` | 다른 시스템이 본 위반을 직접 기록 |

`RoeReport.assessment`에는 `grade`(Clean~Critical), `TotalCost`(사상자·재산·위반 금액), `rewardFactor`(권장 보상 비율), `goodwillChange`(권장 우호도 변화)가 있다. 뒤의 둘은 제안값이다. 요율·점수·등급 기준은 Def의 `tariff`로 바꾼다.

작전을 끝내지 않은 채 맵이 사라지면 그 시점까지의 기록으로 보고서를 만든다.

## 판정

- **사선**: 직접 사격의 총구와 표적 사이에 아군·민간인·전투력을 잃은 사람이 있으면 위반이다. 사수에게서 5칸 이내는 게임의 아군 오사 규칙과 같이 제외한다. 실제로 맞으면 같은 기록이 오사로 바뀐다.
- **화력**: 폭발 반경, 곡사 여부, 지원 화력 여부로 단계를 정한다. 일정 시간 안의 폭발물 수와 위협이 아닌 대상 공격도 본다.
- **금지 화기**: 무기 종류 Def, 무기, 발사체, 피해 종류로 판정한다. 자탄·파편·도탄은 원래 발사에 포함한다.
- **중복 방지**: 같은 사람의 같은 종류 위반은 180틱 안에서 하나로 묶고, 한 폭발이 여러 명을 해쳐도 한 건이다. 900틱 넘게 이어진 사격은 새 위반으로 센다.
- **신분**: 외부 판정 → 죄수 → 공격적 정신 상태 → 세력 관계 → 쓰러짐·비무장 순서로 본다. 방금 쓰러진 적을 맞힌 탄은 120틱 동안 위반이 아니다.
- **사망 책임**: 출혈처럼 가해자가 없는 사망은 피해를 더 많이 준 쪽에 돌린다. 적이 낸 피해는 보고서에 따로 적고 청구하지 않는다.
- **재산**: `MarketValueIgnoreHp`에 잃은 내구도 비율을 곱한다. 적 소유 재산은 기본 요율이 0이다.

## 책임 추적 범위

| 화력 | 책임자 |
|---|---|
| 소총·투척물·유인 포탑 | 쏜 폰 |
| 무인 포탑·함정 | 그 장치 |
| 박격포·HIMARS·CAS 지원 | 요청한 폰 |
| FPV 무인기와 투하탄, Switchblade | 조종한 폰 |
| 저격 지원 | 요청한 폰. 기록이 없으면 "저격 지원" |
| MQ-1 헬파이어 | 기체 |

## 감지하지 못하는 경우

- 요청한 폰이 기록되지 않은 지원 화력. 발사자가 null이면 적의 화력과 구분할 수 없어 제외한다.
- 가스 노출과 땅에 남은 백린·불발탄의 피해. 가해자가 기록되지 않는다. 사용 자체는 발사 때 감지한다.
- 붕괴한 지붕, 연쇄 폭발한 건물·연료, 파괴 폭약이 직접 없앤 벽.
- 게임의 `Projectile`을 쓰지 않는 Combat Extended 탄환의 사선·화력·금지 화기 판정. 실제 피해는 잡힌다.
- 폭발이 진행되는 몇 틱 사이에 저장하면, 가해자 없는 폭발의 나머지 피해는 책임자를 잃는다.
- 동물·기계의 사상. 사람만 센다.
