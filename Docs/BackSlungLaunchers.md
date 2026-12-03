# 등에 메는 발사기 (2026-12-04)

사용자 지시: "그냥 미사일, 무반동포, 유탄발사기는 등장비로 옮기자. 대신 등장비로 껴져있는 장비는 하부유탄과 차이점 주게 사용할때 전개 속도 걸리게 바꾸자." 방식은 사용자 선택 "멜빵 전환식", CE 배낭과 함께 메는 것은 허용.

## 대상과 시간

| 무기 | defName | 전개(틱) | 메기(틱) |
| --- | --- | --- | --- |
| M79 | `HD_Gun_M79_Weapon` | 90 | 60 |
| M9A1 바주카 | `HD_Gun_M9A1_Weapon` | 150 | 90 |
| M47 드래곤 | `HD_Gun_M47_Dragon` | 240 | 150 |
| M98A2 CLU (재블린) | `HD_Gun_FGM148_Javelin` | 270 | 150 |

각 무기의 `comps`에 `Helodrace.CompProperties_BackSlung`(`deployTicks`, `stowTicks`)을 넣었다.

## 동작 (`Source/Helodrace/Core/BackSlungLauncher.cs`)

- 바닥의 발사기를 우클릭하면 "등에 메기"(`HD_BackSlungTake`)가 나오고, 바닐라 "장착" 항목은 숨긴다. 발사기는 정착민 소지품에 들어가 등에 멘 상태(`CompBackSlung.Slung`)가 된다. 한 명당 하나만 멜 수 있다.
- 등에 멘 동안 "전개" 기즈모(`HD_BackSlungReady`): 전개 시간 동안 멈춰 진행 막대를 채운 뒤 발사기를 손에 들고, 손에 있던 무기는 소지품으로 넣어 기억한다.
- 손에 든 동안 "등에 메기" 기즈모(`HD_BackSlungStow`): 메기 시간 뒤 발사기를 다시 등에 메고 기억한 무기를 손에 돌려준다.
- 발사기는 사용 중에는 그대로 장착 무기이므로 재장전·유선 유도·CE 패치·자세 등 기존 컴포넌트는 바뀌지 않는다.
- 등에 멘 발사기는 `PawnRenderUtility.DrawEquipmentAndApparelExtras` 후처리로 등 뒤에 비스듬히 그린다(0.85배).
- 하부 유탄발사기와의 차이: 하부 유탄은 즉시 쏘지만 등 장비는 전개 시간이 든다.
- CE 배낭과 함께 멜 수 있다(발사기에 `BackGearExtension`이 없다).

## AI (2026-12-04 사용자 지시 "Yes, convert AI")

- 생성: `PawnGenerator.GenerateGearFor` 후처리(`Patch_PawnGenerator_BackSlung`)가 손에 생성된 발사기를 등에 메게 하고, 발사기 컴포넌트의 `aiSidearms` 중 하나를 손에 쥐여 준다. 폰 종류 XML은 바꾸지 않았다(무기 태그로 발사기를 고르는 것은 그대로).

  | 발사기 | 손에 드는 무기 | `aiAnyTarget` |
  | --- | --- | --- |
  | M9A1 | M1A1 카빈 | 아니오 |
  | M47 드래곤 | M16A1 | 아니오 |
  | M98A2 CLU | M4A1 | 아니오 |
  | M79 | M16A1 | 예 |

- 전투: `JobGiver_AIFightEnemy.TryGiveJob` 후처리(`BackSlungAI.JobFor`). 플레이어 소속이 아닌 폰만 해당한다.
  - 현재 적 목표가 발사기 사거리 안, `aiMinDistance`(기본 6칸) 밖이고 건물·비생체(메카노이드·차량)이거나, 목표 4칸 안에 적이 3명 이상 모여 있으면 전개한다. `aiAnyTarget`이면 사거리 안의 아무 목표에나 전개한다.
  - 손에 든 동안 그럴 만한 목표가 10초(600틱) 없으면 다시 메고 원래 무기를 든다.
  - 15초(900틱) 동안 쏠 수 없으면(탄 없음) 다 쓴 것으로 보고(`AiSpent`, 저장됨) 다시 메고 더 전개하지 않는다.
- 분대 AI의 진지 사수(`HD_SquadHold`)는 바닐라 `JobGiver_AIDefendPoint`를 쓰므로 같은 후처리를 탄다. `JobGiver_SquadCloseThreat`(근접 위협 대응)는 거치지 않는다.

## 남은 것

- 등 그림의 위치·각도는 게임 화면에서 확인하지 않았다.
- AI가 받는 보조 무기에 탄약 아이템을 따로 주지 않는다(CE 사용 시 탄약 생성은 CE 쪽 로드아웃에 맡긴다).

## 검증

- `Source/Tests/HighContact/Checks.cs`의 `BackSlungLaunchers`: 네 무기의 컴포넌트, JobDef 로드, 메기·중복 거부·전개 시간·무기 교환·다시 메기.
- 같은 파일의 `BackSlungAi`: 생성된 바주카 사수가 M9A1을 등에, M1A1 카빈을 손에 들고 나오는지, 건물은 표적으로 삼고 혼자 있는 정착민은 삼지 않는지, 건물을 목표로 전개하고 목표가 사라지면 다시 메는지.
- `Source/Tests/IndustryStage3/BarrelChecks.cs`: 바주카 사수의 발사기가 소지품(등)에 있는지로 바꿈.
