# 구형 총기 그래프 이관 계획: M1 Hartwell(개런드)·P320

- 작성일: 2026-12-16
- 상태: 설계안, 결정 사항 확정(2026-12-16). 아직 구현하지 않았다.
- 규칙: [`ModularWeapon_LegacyConversion_Rules.md`](ModularWeapon_LegacyConversion_Rules.md) (이하 "규칙 §N").
- 목적: 구형 일반 총기 하나(M1 Hartwell)와 구형 트리 모듈 총기 하나(P320)를 기존 그림 + 작은 수치 조정으로 그래프 시스템에 옮겨, 두 유형의 이관 절차를 검증하고 이후 다른 구형 총기에 그대로 쓸 수 있게 한다.

## 현재 상태 (조사 결과)

### M1 Hartwell (`HD_Gun_M1Garand_Weapon`) — 구형 일반 총기

| 항목 | 내용 |
|---|---|
| Def | `Defs/GreatWar/Items/Weapons_GreatWar.xml` 1521행. `Graphic_Single`, `drawSize 1.25`, 2 verb(단발 + 2발 더블탭 대체 verb), `CompProperties_SharpshooterWeapon`(더블탭) |
| 그림 | `Textures/Weapons/GreatWar/HD_m1garand.png` 1280×1280, 알파 경계 x 105–1177, y 539–740(1072×201 px). **검은 외곽선이 구워져 있다.** 원본 `Documents/GitHub/.texture/HD_m1garand.kra`(벡터 레이어 6개 + 래스터 `Layer 2`, 참고 사진 숨김) |
| 배율 | 전장 110.7 cm 기준 9.68 px/cm → **k ≈ 2.48**(그래프 전장 약 2660 px, M14 캔버스 2860과 비슷) |
| 참조 | `Recipes_Helod.xml`(제작·조립 레시피, M1D 개조 재료), `ProductionContracts.xml`, `Scenarios_Helod.xml`, `Patches/PersonalMagazines.xml`(8발, 장전 2초), `Patches/ProceduralGunfire.xml`(.30-06 M2 Ball, 24인치, 600 RPM), PawnKind weaponTags `HD_GreatWarM1Garand` 등 |
| 파생 | M1D(`HD_Gun_M1D_Weapon`, `HD_m1d.png`)는 별도 그림·Def. 이번 이관 범위 밖(Step 5에서 선택 사항으로 다룸) |

### P320 (`HD_Gun_P320_Weapon`) — 구형 트리 모듈 총기

| 항목 | 내용 |
|---|---|
| Def | `ModularWeapons_P320_Development.xml`, `ModularWeapons_P320Variants.xml`, `ModularWeapons_PistolAccessories.xml`, 프리셋 3종(`P320_FullSize`, `P320_RaiderKit`, `P320_RaiderKitSuppressed`), `Patches/ModularWeapon_Balance.xml`, `Patches/PistolSharpshooterBalance.xml`, `WeaponWorkbench_ModernWar.xml` |
| 그림 | 512×512 공통 캔버스, `assemblyScale 0.5`. 본그림과 `_Outline` 분리(외곽선 구워짐 없음). 원본 `.texture/모듈무기/p320/p320.kra`(벡터·클리핑 그룹 다수) |
| 배율 | 손잡이 모듈 뒤끝–총구 184 px, 실측 전장 20.3 cm 기준 9.06 px/cm → **k ≈ 2.65**. 단, 구형 RMR은 31 px/45 mm(6.9 px/cm)로 본체와 24% 어긋난다(규칙 §2-3에 해당) |
| 파츠(28) | FCU(본체), 손잡이 모듈 P320/M17, Flux Raider 섀시(검정·탄색, UP/DOWN 2층), 슬라이드 P320/M17(UP/DOWN 2층), 총열 4.7인치 일반/나사, 평방아쇠, 가늠자·가늠쇠, DPP 판, T2·RMR 낮은 마운트, PointSight T2, Lumicon RMR, DBAL-PL, X300, TLR-7 X, 나사 보호캡, Helvetic SRD9, Flux 개머리판, 탄창 17/21/30, 앞 예비 탄창 17/21/30(`CompProperties_AmmoPouch`), 9x19 M882 탄 |
| 움직임 | `Slide`(-0.143 이동), `TiltingBarrel`(4°, 피벗 총구), `Trigger`(-13°) |

### 그래프 시스템에 없는 것

- 권총 동작: `GraphPartMotion`에 슬라이드 전용 값은 없지만 슬라이드는 `BoltCarrier`(frame `carrierTravel`)로 표현할 수 있다. **틸팅 총열은 없다.**
- 권총 파지·세팅: `GraphSetup.xml`의 파지 9종·역할 4종은 모두 소총용이다. 한손/두손 권총 파지와 권총 역할이 없다.
- 고정 탄창 + en-bloc 클립: 그래프 탄창은 분리형 전제다. M14의 `m14_stripper_clip` 소켓은 레일 고정용이다.
- 파츠에 붙은 예비 탄창 주머니(`CompProperties_AmmoPouch`)의 그래프 대응.

## 단계별 구현

### Step 1. 공용 이관 도구

**목적**: 두 총기가 함께 쓸 자르기·배율·외곽선 제거 도구를 만들어 규칙 §2~§4를 코드로 고정한다.

**세부 구현**
- `ArtSource/LegacyGraph/legacy_tools.py`(새 파일):
  - `measure_scale(png, span_px, real_cm)` → `k`; 결과를 manifest `reference`에 기록.
  - `strip_baked_outline(img, px)`: 알파 경계에서 검은 외곽선(명도 임계) 두께만큼 침식.
  - `cut(img, polygon_or_rect)`, `fill_exposed(img, mask, travel_px)`: 인접 색 최소 보수.
  - `upscale(img, k)`: 프리멀티플라이 LANCZOS, 알파 8 미만 제거.
  - `recolor(img, palette)`, `splice_length(img, cut_x0, cut_x1, new_len)`(규칙 §6-B).
  - `old_tree_to_canvas(pos, canvas=512, assembly_scale=0.5, k)`: 구형 transform → 그래프 px.
  - `write_manifest(...)`: `canvas_px`, `scale_px_per_cm=24.04592`, `picatinny_pitch_px=24`, 파츠별 `file/x/y/w/h/legacyUpscale/method/notes`.
- `ArtSource/M14Vector/build_defs.py`의 `L`/`S`/`P`와 XML 출력부를 `ArtSource/LegacyGraph/graph_defs_common.py`로 옮기고 M14 스크립트가 그것을 import하게 바꾼다. **M14 재생성 결과가 바이트 단위로 같아야 한다.**
- `verify_graph.py`가 Family 인자를 받아 M14·새 Family에도 돌아가는지 확인(필요하면 인자만 추가).

**완료 기준**
- M14 `build_defs.py` 재실행 후 `GraphParts_M14.xml` diff 없음.
- `legacy_tools.py` 단위 확인 스크립트(`ArtSource/LegacyGraph/selftest.py`): 배율 계산, 외곽선 제거 후 경계 명도, 확대 후 알파 경계 위치 오차 ≤1 px.
- 커밋: "Legacy graph conversion tools: scale, outline strip, cut, upscale, shared graph Def writer".

### Step 2. M1 Hartwell 그림 이관 (일반 총기 → 파츠)

**목적**: 한 장짜리 `HD_m1garand.png`를 그래프 파츠 그림으로 나눈다.

**세부 구현**
- 먼저 `.kra`의 벡터 레이어 6개가 어느 부분인지 렌더해 확인한다. 어떤 파츠의 벡터가 온전하면 그 파츠만 벡터 재렌더(규칙 §2-6), 나머지는 `Layer 2` 래스터(또는 게임 PNG)를 쓴다. 확인 결과를 manifest `notes`에 적는다.
- `ArtSource/M1RifleLegacy/extract_legacy.py`: 외곽선 제거 → 아래 파츠로 자르기 → k≈2.48 확대 → `Textures/Weapons/ModularGraph/M1Rifle/`.

| 파츠(slot) | 자르는 부분 | 움직임 | 드러나는 면 보수 |
|---|---|---|---|
| `receiver` (루트) | 총몸, 가늠자 | — | 노리쇠 후퇴 구간 |
| `bolt` | 배출구에 보이는 노리쇠 | `BoltCarrier` | — |
| `op_rod` | 작동봉과 손잡이 | `BoltCarrier` | 작동봉 아래 목재 덮개 면, 후퇴 거리만큼 |
| `trigger_group` | 방아쇠울·뭉치 | — | — |
| `trigger` | 방아쇠 | `Trigger` | — |
| `barrel` | 앞쪽에 보이는 총열 | — | — |
| `gas_system` | 가스 실린더·가늠쇠 | — | — |
| `stock` | 개머리판(개머리판판 포함) | — | 총몸·방아쇠 뭉치 아래 면 |
| `handguard` | 위·아래 목재 총열덮개 | — | 총열 면 |
| `magazine` | en-bloc 클립(보이는 경우) + 탄 | — | Step 3 참고 |
| `sling_swivels` | 멜빵 고리 | `SlingSwivel` | — |

- 그림에 없는 것(장전된 탄, 클립 단독, 피벗)은 Step 3에서 규칙 §6 C/D로 만든다. 이 Step은 기존 픽셀만 쓴다.

**완료 기준**
- 모든 파츠를 원래 위치에 겹쳐 합성한 이미지가 외곽선 제거한 원본 확대본과 알파 IoU ≥ 0.99, 색 차이(평균 ΔRGB) ≤ 2.
- 작동봉을 후퇴 거리만큼 옮긴 합성 이미지에 구멍(투명 픽셀) 없음.
- 커밋: "M1 Hartwell art cut into graph parts from the legacy texture (k=2.48, baked outline stripped)".

### Step 3. M1 Hartwell 그래프 Def와 탄 공급

**목적**: M1 Hartwell을 그래프 총기로 바꾸고, 구형 일반 총기 Def와 패치를 정리한다.

**세부 구현**
- `ArtSource/M1RifleLegacy/build_defs.py` → `Defs/ModernWar/ModularGraph/GraphParts_M1Rifle.xml`(Family `M1Rifle`). 그래프 Def 폴더는 시대와 관계없이 `ModernWar/ModularGraph`에 모은다(로드 폴더 변경 없음).
- `GraphWeapons_M1Rifle.xml`: defName `HD_Gun_M1Garand_Weapon` 유지, `Graphic_GraphModularWeapon`, 아이템 이미지는 기본 조립 합성. 구형 Def(`Weapons_GreatWar.xml` 1521행 블록)는 제거.
  - 수치 보존(규칙 §5): Mass 4.31, Accuracy 0.55/0.72/0.86/0.78, Cooldown 1.4, 사거리 34.9, 제작비 Steel 90 + 기계부품 7, 설비 Turning 2/Milling 1, `recipeMaker IsNull`(조립 레시피 유지), 근접 도구.
  - 더블탭: 구형 대체 verb 대신 그래프 역할 기반 사격 방식(`HDG_FireMode_DoubleTap`)으로 옮긴다. 기본 조립의 역할이 더블탭을 주도록 frame에 역할 고정 또는 세팅 규칙 추가를 확인한다.
  - `Patches/ProceduralGunfire.xml`의 M1 항목 → frame `cartridge`(HDG_Cartridge_3006_M2Ball), 총열 `barrelLengthInches 24`, `roundsPerMinute 600`. 패치 항목 삭제.
  - `Patches/PersonalMagazines.xml` M1 항목: 그래프 탄창 용량(8)과 장전 시간으로 대체되는지 확인 후 삭제. 대체가 안 되는 값(장전 2초, 연사 간격)은 frame 필드로 옮기거나 남은 과제로 기록.
- **고정 탄창·en-bloc 클립(새 코드 최소)**: 탄창 슬롯을 `required`·비분리 파츠로 두고(`HDG_M1Rifle_Magazine_EnBloc8`), 장전 애니메이션은 클립째 위에서 넣는 동작으로 `GraphAnims_M1Rifle.xml`에 작성한다. 마지막 탄 발사 시 노리쇠 후퇴 고정은 `GraphWeaponBoltHold`를 그대로 쓰고, 클립 배출 연출(위로 튀는 클립 + 금속음)은 `GraphCasingFlight`를 클립 그림으로 한 번 재생하는 방식으로 넣는다. 일반화 이름: 파츠 필드 `ejectsClipOnEmpty`.
- 그림 보완(규칙 §6): 탄창 속 .30-06 탄 배열(D, `magazine_stack.py` 2열 엇갈림), 클립 단독 그림(C, SVG), 약실 탄(기존 .30-06 탄 그림 회전, M14와 같은 `sourceRect` 방식).
- 손·파지: 소총 파지 그대로(목재 총열덮개 = 기존 `HDG_Grip_Underhand` 계열). Show Me Your Hands 손 위치(`gripPoint`, `supportHand`)를 그림에서 잰다.
- 텍스트: 구형 label `M1 Hartwell`·설명문을 frame/총기 Def로 옮기고, 파츠 label/description 영어 + `Languages/Korean (한국어)/DefInjected/GraphWeaponPartDef/GraphParts_M1Rifle.xml`·`ThingDef/GraphWeapons_M1Rifle.xml`.
- 레시피·시나리오·생산 계약·M1D 개조 레시피 참조가 그대로 유효한지 확인(defName 유지).

**완료 기준**
- 빌드, `verify_graph.py`(기본 조립 + 1슬롯 교체), 1.7 게임 검사에 `M1Rifle` 검사 추가(Def·텍스처·번역·창 스크린샷 `window-m1-factory`·`window-m1-firing`·`window-m1-empty-clip`, 맵 `map-m1-held`, 저장/불러오기). 기존 실패 수 유지.
- 구형 값 대조표(질량·명중·쿨다운·사거리·연사)를 결과 기록에 첨부, 5% 초과 차이 0.
- `grep "HD_m1garand"` 참조 0 → `Textures/Weapons/GreatWar/HD_m1garand.png` 삭제(M1D 그림은 유지).
- 커밋: "M1 Hartwell moves to the graph system: legacy art parts, en-bloc clip feed, double tap from its role".

### Step 4. 그래프 권총 지원 (코드)

**목적**: P320 이관에 필요한 권총 동작·파지를 그래프 코드에 일반 기능으로 넣는다. 그림·P320 Def는 아직 만들지 않는다.

**세부 구현**
- `GraphPartMotion.TiltingBarrel`: 운반체(슬라이드) 이동의 앞 구간 `tiltTravel` 동안 레이어가 함께 뒤로 가다가 `pivot` 중심으로 `tiltAngle`만큼 기운다. 필드는 `GraphPartLayer`(`tiltAngle`, `tiltTravel`)에 추가. `GraphWeaponAnimator`, `GraphWeaponWorldRenderer`, 모딩 창 미리보기, 외곽선 캐시 키에 반영.
- 슬라이드는 `BoltCarrier` 모션 + frame `carrierTravel`을 그대로 쓴다(새 모션 추가 안 함). 마지막 탄 후 슬라이드 멈춤은 `GraphWeaponBoltHold`.
- `GraphSetup.xml`: 권총 파지 `HDG_Grip_PistolTwoHand`(지지손이 손잡이를 감쌈), `HDG_Grip_PistolOneHand`(지지손 없음, 앞손잡이·레이저 버튼 없을 때 AI 근접 상황용은 범위 밖), 역할 `HDG_Role_Sidearm`(개머리판 없음, 총열 6인치 미만) / 섀시+개머리판이면 기존 `HDG_Role_CloseQuarters`. 파지 판정 규칙은 `GraphWeaponSetup`에 "손잡이 모듈에 `gripKind=None`·개머리판 없음 → 권총 파지"로 추가.
- 맵 렌더링 크기: 권총은 그래프 배율로 약 0.19셀이다. 들고 있을 때 위치(`GraphAimPose`)가 소총 기준이면 권총용 손 위치 보정을 frame 필드(`heldOffset`)로 둔다.
- Show Me Your Hands 호환(`Compat/ShowMeYourHands`): 두손 파지 손 위치 계산이 권총 손잡이 한 점(`gripPoint`)만으로 동작하는지 확인.
- 기존 AR-15·M14 동작이 바뀌지 않아야 한다(새 필드 기본값 = 기존 동작).

**완료 기준**
- 빌드, 기존 그래프 검사 통과 수 유지, 새 단위 검사: 틸팅 각도(이동 0, tiltTravel/2, 끝), 권총 파지 판정 3사례.
- 커밋: "Graph weapons learn pistol actions: tilting barrel, slide hold-open, pistol grips and the sidearm role".

### Step 5. P320 그림 이관 (트리 모듈 → 그래프 파츠)

**목적**: 구형 P320 세트 그림을 그래프 파츠 그림으로 옮긴다(방식 A, 규칙 §6).

**세부 구현**
- `ArtSource/P320Legacy/extract_legacy.py`: 원본 `.texture/모듈무기/p320/*.png`(게임 폴더 사본과 같은지 해시로 먼저 확인)에서 본그림만 읽어 k≈2.65 확대 → `Textures/Weapons/ModularGraph/P320/`. 512 캔버스 위치를 유지한 채 알파 경계로 잘라 manifest에 기록.
- 2층 그림(UP/DOWN)은 한 파츠의 두 레이어로 옮긴다: 슬라이드 UP(손잡이 모듈 위)·DOWN(총열 아래), Flux 섀시 DOWN(본체 아래)·UP(슬라이드 위).
- 레이어 순서는 구형 `graphicLayer`를 그대로 순서값으로 옮긴다(FCU -2, 총열 0, 손잡이 모듈 2, 슬라이드 3/-1, 조준기 4…).
- 이관 대상: 방식 A 파츠 전부. **제외**: Lumicon RMR(본체와 배율 24% 어긋남 → Step 7에서 그래프 RMR 재사용, 방식 R), `_Outline` 파일 전부.
- 소켓 좌표는 `old_tree_to_canvas`로 구형 transform에서 변환하고, 그림에서 잰 값과 2 px 넘게 차이 나면 그림 값을 쓰고 주석으로 남긴다.

**완료 기준**
- 기본 조립(FullSize) 합성이 구형 트리 렌더 확대본과 알파 IoU ≥ 0.98.
- 모든 파츠 `k`가 manifest에 기록되고 3.0 이하.
- 커밋: "P320 legacy part art moved onto the graph canvas (k=2.65)".

### Step 6. P320 그래프 Def

**목적**: P320을 그래프 총기로 바꾸고 구형 트리 Def·프리셋·패치를 정리한다.

**세부 구현**
- `ArtSource/P320Legacy/build_defs.py` → `GraphParts_P320.xml`. 슬롯·소켓 호환표:

| 소켓 | 주는 파츠 | 받는 파츠 |
|---|---|---|
| `p320_grip_module` | FCU(루트) | 손잡이 모듈 P320/M17, Flux 섀시(검정·탄색) |
| `p320_slide` / `p320_barrel` / `p320_trigger` / `p320_magwell` | FCU | 슬라이드, 총열, 방아쇠, 탄창 |
| `p320_rear_sight` / `p320_front_sight` / `p320_optic_plate` | 슬라이드 | 가늠자, 가늠쇠, DPP 판 |
| `p320_muzzle_9mm` | 나사 총열 | 나사 보호캡, SRD9 |
| `flux_stock` (레일형, 이동 가능) | Flux 섀시 | Flux 개머리판 |
| `picatinny_*` (24 px 간격, `railTrack`) | 손잡이 모듈 아래 레일, Flux 위·아래 레일 | 라이트·레이저·T2 마운트 |
| `flux_front_magazine` | Flux 섀시 | 앞 예비 탄창 |

  - 움직임: 슬라이드 레이어 `BoltCarrier`, 총열 `TiltingBarrel`(4°, 피벗 총구), 방아쇠 `Trigger`(-13°). frame `carrierTravel`은 구형 `animationTravel (-0.143,0,0)`을 `old_tree_to_canvas`로 변환한 값을 쓰되, 실총 슬라이드 후퇴 거리(그래프 배율로 약 24 px/cm)와 대조해 20% 넘게 다르면 실측 쪽을 쓰고 기록한다.
  - 수치 보존: Mass 0.95, Accuracy 0.82/0.76/0.5/0.25, Cooldown 0.35, 사거리 22, 500 RPM, 제작비 Steel 24 + 기계부품 3, 연구 `HelodHighAutomaticRifle`, 설비 Turning 3/Milling 3, 파츠별 `internalStats`·`statFactors`. `Patches/ModularWeapon_Balance.xml`·`PistolSharpshooterBalance.xml`의 P320 항목은 파츠/frame 값으로 옮긴 뒤 삭제.
  - 탄: 9x19 M882를 frame `ammunition`·`defaultAmmo`로. `cartridge`는 기존 `HDG_Cartridge_9x19_M882` 재사용.
  - 앞 예비 탄창: 그래프에 탄약 주머니 대응이 없으므로 이 Step에서는 **외형 파츠**(장착 시 질량만)로 옮기고, `CompProperties_AmmoPouch` 기능 연결은 남은 과제로 기록한다(새 기능은 별도 요청 후).
- `GraphWeapons_P320.xml`: defName `HD_Gun_P320_Weapon` 유지, 기본 조립 = FullSize. Raider·Raider 소음 조립은 구형 프리셋 대신 그래프 기본 조립 목록(또는 PawnKind 생성용 조립 Def가 그래프에 있으면 그것)으로 옮긴다.
- 삭제: `ModularWeapons_P320_Development.xml`, `ModularWeapons_P320Variants.xml`, `ModularWeapons_PistolAccessories.xml`의 P320 전용 항목, `ModularPresets/P320_*.xml`, 구형 P320 텍스처(`Textures/Weapons/Modular/...P320*`, Flux, SRD9, 권총 부속 — 다른 구형 총기가 쓰지 않는 것만), `ModularWeaponDebugActions.cs`의 P320 항목, 테스트(`StageK/PistolChecks.cs`, `AmmoPouch`, `ModularWeaponBalance`)의 구형 P320 검사는 그래프 검사로 바꾸거나 삭제.
- 텍스트: 구형 label/description을 파츠로 옮기고 한국어 DefInjected를 새 파일로 이동. 가상 이름 유지.

**완료 기준**
- 빌드, `verify_graph.py`, 1.7 게임 검사 `P320` 추가(창 `window-p320-factory`·`window-p320-raider`·`window-p320-firing`·`window-p320-slide-lock`, 맵 `map-p320-held`, 저장/불러오기), 기존 실패 수 유지.
- 구형 대비 값 대조표(기본·Raider·Raider 소음 세 조립), 5% 초과 차이 0.
- `grep -r "HD_ModularPart_.*P320\|FluxRaider\|HD_WeaponPreset_ModularP320"` 결과 0.
- 커밋: "P320 moves to the graph system; tree P320 parts, presets and balance patches removed".

### Step 7. P320 보완·추가 파츠

**목적**: 이관 후 비어 있거나 그래프에서 새로 필요한 파츠를 규칙 §6의 방식으로 만든다. 이관(Step 5·6)과 분리한다.

**세부 구현 — 보완(그래프에서 필요하지만 구형에 없던 것)**

| 파츠 | 방식 | 만드는 법 |
|---|---|---|
| 반사식 조준경 RMR | R | M14의 `HDG_M14_Optic_RMR`를 공용으로 바꾸고(`shared` 또는 `rmr_footprint` 소켓 타입 공통화), P320 DPP 판·RMR 낮은 마운트가 같은 발자국 소켓을 주게 한다. 구형 Lumicon RMR 그림은 쓰지 않는다 |
| 피카티니 라이트·레이저 | R + A | X300·TLR-7 X·DBAL-PL을 그래프 공용 레일 파츠(`shared=true`, 나사 `screws`·`clamp` 지정)로 만들어 AR-15·M14 레일에도 달리게 한다. 반대로 AR-15의 M600·AN/PEQ-15는 길이 때문에 권총 레일(`railSpanMax`)에서 걸러진다 |
| 탄창 속 9 mm 탄 배열 | D | `magazine_stack.py`로 2열 엇갈림, 17/21/30발 길이별 |
| 측면 9 mm 탄·탄피 | R/D | AR-15 9 mm 계열 탄피·탄 그림 재사용, 없으면 `make_fired_case.py` |
| 복좌 스프링·가이드 봉 | C | 슬라이드 아래로 보이는 부분만 SVG로 새로 그림. `Spring` 모션으로 슬라이드 후퇴 시 압축 |
| 슬라이드 멈치 | C | 작은 SVG 레버. `GraphWeaponBoltHold`가 걸릴 때 올라가는 레이어 |

**세부 구현 — 추가(새 구성)**

| 파츠 | 방식 | 만드는 법 |
|---|---|---|
| M18 계열(탄색 컴팩트 슬라이드·총열 3.9인치, 탄색 손잡이 모듈 컴팩트) | B | 4.7인치 슬라이드·총열을 `splice_length`로 0.8인치(≈49 px) 줄인다. 절단 구간은 톱니 홈과 배출구 사이의 무늬 없는 구간, 앞뒤 끝과 가늠쇠 홈은 보존. 탄색은 M17 팔레트로 `recolor`. 손잡이 모듈은 아래 끝(탄창 받는 부분)을 줄이는 같은 방식 |
| 21·30발 탄창 탄색/검정 | B | 기존 탄창 `recolor` |
| 탄창 연장 바닥판(+2) | B | 17발 탄창 바닥판을 `cut`해 아래로 늘인 변형 |
| 보정기(컴펜세이터) | C | 나사 총열용 짧은 보정기 SVG. `muzzleDevice`를 AR-15 총구 장치와 같은 형식으로 설정(화염·총성 절차 생성) |
| 섀시 키트 탄색 개머리판 | B | Flux 개머리판 `recolor` |

- 추가 파츠의 이름은 실명 대신 기존 방식의 가상 이름을 붙이고, 수치는 같은 계열 기존 파츠에서 질량·길이 차이만큼만 조정한다(새 밸런스 축을 만들지 않는다). 값 근거를 결과 기록에 표로 남긴다.
- 각 파츠는 manifest `method`(R/A/B/C/D) 기록, 소켓 호환표에 한 줄 추가, `verify_graph.py` 1슬롯 교체 통과.

**완료 기준**
- 빌드, 그래프 검사(추가 파츠 장착 창 스크린샷 `window-p320-compact`, `window-p320-rail-light`), 공용화한 RMR·레일 파츠로 AR-15·M14 기존 검사 결과 변화 없음.
- 커밋은 묶음별로 나눈다: ① 공용 RMR·레일 파츠, ② 탄 배열·스프링·멈치, ③ 컴팩트·색 변형·연장·보정기.

### Step 8 (선택). M1D와 다른 구형 총기 목록

**목적**: 이관 절차를 다음 총기로 넓히기 위한 목록과 우선순위를 정한다. 구현은 사용자 결정 후.

- M1D: M1 Hartwell 그래프 위에 조준경 마운트·조준경·소염기 파츠로 만든다(`HD_m1d.png`에서 해당 부분만 방식 B로 추출). `HD_Gun_M1D_Weapon` defName 유지, 기본 조립만 다른 frame 또는 같은 frame의 조립 변형.
- 후보 조사표: 구형 일반 총기(그림 1장)와 트리 모듈 총기 전체에 대해 그림 크기·외곽선 구워짐·`k`·움직이는 파츠 수·필요한 새 모션을 표로 만들어 이관 비용 순으로 정렬한다.

## 결정 사항 (2026-12-16)

1. **확대 상한 3.0배, 흐림 허용**: 규칙 §2-5대로 `k ≤ 3.0`이면 이관한다. 모딩 창을 확대했을 때 흐린 것은 받아들이고, 확대한 파츠는 manifest `legacyUpscale`로 재작업 목록에 남긴다. 결과 기록의 시각 검수는 흐림을 실패로 보지 않는다.
2. **클립 배출 연출은 Step 3에 포함**: `ejectsClipOnEmpty`와 클립 그림(방식 C), 클립 배출 창 스크린샷(`window-m1-empty-clip`)이 Step 3 완료 기준에 들어간다.
3. **P320 앞 예비 탄창은 외형만 먼저**: Step 6에서는 질량만 있는 외형 파츠로 옮긴다. `CompProperties_AmmoPouch` 기능을 그래프 파츠에 연결하는 일은 이 계획 밖의 별도 작업으로 하고, Step 6 결과 기록의 남은 과제에 적는다.
4. **권총 레일 부속은 공용화**: X300·TLR-7 X·DBAL-PL을 Step 7에서 `shared=true` 피카티니 레일 파츠로 만들어 AR-15·M14 레일에도 달리게 한다. 긴 소총 부속(M600·AN/PEQ-15)은 `railSpanMax`로 권총 레일에서 걸러진다. 공용화 뒤 AR-15·M14 기존 검사 결과가 바뀌지 않아야 한다(Step 7 완료 기준).
