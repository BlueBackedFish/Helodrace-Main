# 구형 총기 → 그래프 시스템 이관 규칙

- 작성일: 2026-12-16
- 적용 대상: 단일 텍스처 일반 총기(`Graphic_Single`)와 구형 트리 모듈 총기(`CompModularWeaponNode`, `Textures/Weapons/Modular`)를 그래프 모딩(`GraphWeaponPartDef`, `GraphWeaponFrameDef`, `Textures/Weapons/ModularGraph`)으로 옮기는 작업.
- 목적: 새 벡터 원본을 다시 그리지 않고 **기존 그림을 잘라 내고 배율·위치 같은 작은 수치만 맞춰** 먼저 그래프 시스템으로 옮긴다. 고해상도 재작업은 이관이 끝난 뒤 별도 작업으로 한다.
- 첫 적용 계획: [`ModularWeapon_LegacyConversion_M1_P320.md`](ModularWeapon_LegacyConversion_M1_P320.md).
- 참고: 그래프 모델과 파이프라인은 [`ModularWeapon_GraphModding.md`](ModularWeapon_GraphModding.md), 세팅·파지·레일은 [`ModularWeapon_SetupRole_GripStyle.md`](ModularWeapon_SetupRole_GripStyle.md).

## 1. 기준 좌표와 배율

| 항목 | 기준 |
|---|---|
| 그래프 캔버스 배율 | **24.04592 px/cm** (M14 manifest의 `scale_px_per_cm`, AR-15 피카티니 24 px/슬롯과 같다). 맵 렌더링은 `GraphWeaponWorldRenderer.CellsPerPixel = 0.4/1024` 고정이므로 총기마다 배율을 바꾸지 않는다. |
| 피카티니 간격 | 24 px/슬롯(`picatinny_pitch_px`). 레일 소켓 `stepPixels`도 24. |
| 좌표 | 캔버스 왼쪽 위 원점, y 아래 방향, 정수 px. 총구가 오른쪽. |
| 구형 트리 좌표 | 1024 기준선에서 `x=(px-512)/1024`, `z=(512-px)/1024`. 512 캔버스 + `assemblyScale 0.5` 세트(P320 등)는 텍스처 px를 2배 해서 같은 식에 넣는다. 변환은 스크립트로만 하고 손으로 옮겨 적지 않는다. |

## 2. 배율 산정 (작은 수치 조정의 핵심)

1. 총기마다 **기준 실측 길이 하나**를 정한다(전장, 총열 길이, 슬라이드 길이 중 그림에서 끝점이 분명한 것). 값과 출처를 manifest의 `reference`에 적는다.
2. 구형 그림의 같은 구간 px를 알파 경계로 잰다 → `k = 24.04592 / (구형 px / 실측 cm)`.
3. 파츠별 그림 배율이 총기 본체와 **10% 넘게** 어긋나면(구형 세트는 파츠마다 그린 배율이 다른 경우가 있다) 파츠 자체 실측으로 따로 `k`를 잡지 않는다. 본체 `k`로 맞춰 결합 위치를 지키고, 어긋남을 manifest `notes`와 재작업 목록에 남긴다.
4. 확대는 이관 스크립트가 **PNG를 다시 샘플링해서 저장**한다(LANCZOS, 알파 프리멀티플라이 후 확대·복원). 레이어 `size`는 항상 저장된 텍스처 px와 같게 둔다(AR-15·M14와 같은 불변식: 외곽선 생성, 클릭 알파 캐시, 아이템 이미지 합성이 모두 이 전제를 쓴다).
5. `k`는 **3.0 이하**만 허용한다. 넘으면 그 파츠는 이관하지 않고 새로 그림(§6의 C 방식) 목록으로 보낸다. 확대한 파츠는 manifest에 `legacyUpscale: k`를 기록해 이후 재작업 대상을 찾을 수 있게 한다.
6. 원본 Krita(`Documents/GitHub/.texture/...kra`)에 그 파츠의 벡터 레이어가 온전히 있으면 확대 대신 벡터를 목표 배율로 다시 렌더한다. 벡터가 일부뿐이면 래스터 확대를 쓰고 섞지 않는다.

## 3. 그림 정리

- **구운 외곽선 제거**: 그래프는 `GraphWeaponOutline`이 외곽선을 절차적으로 만든다. 구형 일반 총기 PNG는 검은 외곽선이 그림에 구워져 있으므로(예: `HD_m1garand.png` 테두리 RGB 0,0,0) 알파 경계에서 외곽선 두께만큼 깎는다. 트리 모듈 파츠는 본그림과 `_Outline`이 분리돼 있으므로 본그림만 쓰고 `_Outline`은 옮기지 않는다.
- **파츠 자르기**: 한 장짜리 그림은 움직이거나 교체될 파츠 경계(총열·가스 계통·작동봉·노리쇠·방아쇠 뭉치·개머리판·탄창 등)에서 자른다. 자른 경계가 그림 윤곽과 만나지 않는 곳(덮여 있던 면)은 인접 색으로 채우는 **최소 보수**만 한다. 채우는 범위는 그 파츠가 움직이는 거리(예: 작동봉 후퇴 px)까지다. 새 디테일을 그려 넣지 않는다.
- **흰 가이드 선, 반투명 찌꺼기**: 알파 8 미만 픽셀은 지우고, 원본 가이드 선은 이관 단계에서 지운다(M14 대기 텍스처에서 남았던 문제를 반복하지 않는다).
- **원본 보존**: 이관 스크립트는 원본을 읽기만 한다. 출력은 `Textures/Weapons/ModularGraph/<Family>/`에만 쓴다. 구형 `Textures/Weapons/Modular/...`와 일반 총기 텍스처는 이관 Step이 끝나고 참조가 0이 된 것을 확인한 뒤 같은 커밋에서 지운다(하위 호환 불필요).

## 4. 파이프라인과 파일 위치

AR-15·M14와 같은 3단 구조를 따른다. **생성된 Def XML을 손으로 고치지 않는다.**

| 단계 | 파일 | 내용 |
|---|---|---|
| 자르기·배율 | `ArtSource/<Family>Legacy/extract_legacy.py` | 원본 PNG(또는 Krita 벡터) → 외곽선 제거 → 파츠 자르기 → `k` 확대 → `Textures/Weapons/ModularGraph/<Family>/` + `manifest.json`(px 위치·크기, `reference`, `legacyUpscale`, `notes`) |
| Def 생성 | `ArtSource/<Family>Legacy/build_defs.py` | 파츠 표(슬롯·레이어·소켓·부모·수치)와 manifest로 `Defs/ModernWar/ModularGraph/GraphParts_<Family>.xml` 생성. 형식은 `ArtSource/M14Vector/build_defs.py`의 `L`/`S`/`P` 헬퍼를 그대로 쓴다(필요하면 공용 모듈로 끌어올린다). |
| 검수 | `ArtSource/AR15Vector/verify_graph.py` 재사용 | 기본 조립·1슬롯 교체 판정, 8방향 외곽선 검수 이미지 |

- 소켓 좌표는 스크립트 상단 상수로 모으고, 구형 Def의 transform에서 변환한 값과 그림에서 잰 값을 주석으로 함께 남긴다.
- 총기 Def(`GraphWeapons_<Family>.xml`), 애니메이션(`Animations/GraphAnims_<Family>.xml`), 세팅(`GraphSetup.xml`)은 손으로 쓴다.
- 일반 총기(예: 단일 PNG)는 Family 폴더 이름을 `GreatWar` 등 시대 폴더가 아니라 총기 계열 이름으로 한다(`M1Rifle`, `P320`).

## 5. Def·게임 데이터 규칙

- **defName 유지**: 총기 ThingDef defName은 그대로 두고 내용만 그래프 Def로 바꾼다(M14가 `HD_Gun_M14_Weapon`을 유지한 방식). 레시피·시나리오·생산 계약·PawnKind weaponTags·`Patches/PersonalMagazines.xml`·`Patches/ProceduralGunfire.xml` 참조를 같은 작업에서 점검한다. 그래프 총기에 맞지 않게 된 패치(예: 일반 총기용 `ProceduralGunfireExtension`, `PersonalMagazineExtension`)는 그래프의 대응 필드로 옮기고 패치를 지운다.
- **파츠 defName**: `HDG_<Family>_<Slot>_<Variant>`. 구형 `HD_ModularPart_*` defName·프리셋(`Defs/ModernWar/ModularPresets/*`)·`ModularWeapon_Balance` 패치는 이관 완료 Step에서 지운다.
- **수치 보존**: 이관은 외형·구조 작업이다. 질량·명중·쿨다운·사거리·제작비·연구·설비 요구는 구형 값을 그대로 옮긴다. 그래프 계산(`GraphWeaponPerformance`, 파지 능력치)으로 기본 조립의 최종값이 바뀌면 구형 값과 대조표를 만들고, 차이가 5%를 넘는 항목은 frame `internalStats`로 맞추거나 기록한다. 밸런스 변경은 별도 요청 없이는 하지 않는다.
- **텍스트**: `Docs/TextReviewRules.md`를 따른다. 영어 label/description은 Def에, 한국어는 `Languages/Korean (한국어)/DefInjected/...GraphParts_<Family>.xml` 등에 같은 작업에서 추가한다. 구형 Def의 설명문은 버리지 말고 해당 파츠로 옮긴다. 가상화된 이름(`M1 Hartwell`, `Flux Raider`, `Helvetic SRD9`, `PointSight T2`, `Lumicon RMR` 등)을 실명으로 되돌리지 않는다.
- **코드**: 새 동작이 필요하면 `GraphPartMotion`·`GraphWeaponAnimator` 등 그래프 코드에 일반화해 추가한다(총기 이름으로 분기하지 않는다). 계산은 `System.Numerics`·`Waylith.Math`·`Waylith.Time`. Unity/Verse 타입은 기존 경계(`Window` override, `Widgets`/`GUI`, `ContentFinder<Texture2D>`)에서만.

## 6. 보완·추가 파츠를 만드는 방식

이관 중 빠진 파츠나 새로 넣을 파츠는 아래 순서로 가장 싼 방식부터 고른다. 파츠마다 어떤 방식을 썼는지 manifest `method`에 적는다.

| 방식 | 언제 | 방법 | 예 |
|---|---|---|---|
| **R. 그래프 공용 파츠 재사용** | 같은 실물(또는 같은 규격 레일 부속)이 이미 그래프에 있다 | 기존 파츠에 `shared` 또는 해당 Family 호환 소켓 타입을 추가. 새 그림 없음 | M14의 `HDG_M14_Optic_RMR`, AR-15의 9 mm 계열 부품, 피카티니 레일 라이트·레이저 |
| **A. 구형 그림 이관** | 구형 세트에 그 파츠가 있다 | §2~§3 그대로 | P320 슬라이드·총열·손잡이 모듈 |
| **B. 구형 그림 파생** | 같은 파츠의 길이·색·부분만 다르다 | 스크립트로 만든다: ① **재색**(명도 유지 색상 치환, `recolor(src, palette)`), ② **길이 변형**(디테일 없는 구간을 잘라 내거나 늘리는 가로 분할 이어붙이기, 끝 디테일·구멍은 보존), ③ **부분 추출**(한 그림에서 하위 파츠만 잘라 냄). 파생 규칙과 절단 px를 build 스크립트에 상수로 남긴다 | 탄색 슬라이드, 컴팩트 슬라이드·총열, 탄창 연장 |
| **C. 새로 그림** | 위 방식으로 안 되거나 `k > 3` | `ArtSource/<Family>Legacy/new/`에 **목표 배율(24.05 px/cm)의 SVG**로 그린다. 구형 그림과 같은 표현(평면 채색 + 한 단계 명암, 외곽선 없음)으로 맞추고, 실측 치수를 주석으로 남긴다. 렌더는 Inkscape로 해서 이관 결과와 같은 폴더·manifest에 합친다 | 복좌 스프링·가이드 봉, 슬라이드 멈치, 측면 9 mm 탄, en-bloc 클립 |
| **D. 절차적 생성** | 길이·개수만 다른 반복 형상 | 기존 생성기 재사용: `magazine_stack.py`(탄창 속 탄 배열), `draw_springs`(코일), `make_fired_case.py`(탄피) | 탄창 탄 배열, 스프링, 9 mm 탄피 |

- 추가 파츠도 실존 제품명은 기존 가상화 규칙대로 가상 이름을 붙이고, 설명문은 세계관 속 물건으로 쓴다.
- 새 파츠는 반드시 소켓 호환표(어느 파츠가 무엇을 받는지)에 한 줄을 추가하고 `verify_graph.py`의 1슬롯 교체 검사를 통과해야 한다.
- 추가 파츠는 이관 Step과 분리된 Step에서 만든다(이관 커밋에 새 그림을 섞지 않는다).

## 7. 검증과 완료 기준

각 Step은 아래를 통과해야 끝난다.

1. `python -I ArtSource/<Family>Legacy/extract_legacy.py` → `build_defs.py` 재실행 시 출력이 바뀌지 않는다(결정적).
2. `verify_graph.py`: 기본 조립, 모든 1슬롯 교체, 8방향 외곽선 검수 이미지.
3. 빌드 통과(`Assemblies/Helodrace.dll`).
4. 1.7 게임 검사: `Source/Tests/ModularGraph/Start-Checks.ps1`에 Family 검사(Def·텍스처·그래프·번역·창 스크린샷·저장/불러오기)를 추가해 통과. 기존 실패 수가 늘지 않는다.
5. 실제 크기 시각 검수: 맵 최대 확대(총기 약 50 px)와 모딩 창 1배·3배 스크린샷을 구형 그림과 나란히 비교해 결과 기록에 남긴다. 확대 흐림은 `legacyUpscale`에 기록된 파츠에 한해 허용한다.
6. 구형 참조 검사: `grep`으로 구형 defName·texPath 참조가 남지 않았는지(이관 완료 Step).
7. 설계서의 해당 Step 아래 `#### Step N 결과 (YYYY-MM-DD)` 기록 후 `main`에 커밋.

## 8. 하지 않는 것

- 이관 Step 안에서 밸런스 조정, 새 디테일 그리기, 구형 시스템 코드 수정.
- 생성된 `GraphParts_*.xml` 직접 편집.
- 배율을 레이어 `size`로만 키우고 텍스처는 작게 두는 방식(§2-4).
- 구형 Def와 그래프 Def를 같은 defName으로 동시에 두는 것, 구형 저장 호환 코드.
