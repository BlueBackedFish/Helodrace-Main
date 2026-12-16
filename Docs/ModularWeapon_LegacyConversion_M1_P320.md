# 구형 총기 그래프 이관 계획: M1 Hartwell(개런드)·P320

- 작성일: 2026-12-16 (같은 날 개정: SVG 전환, 직교투영 보정, 치수·이음매 정합, M1 작동부 분리)
- 상태: 설계안, 결정 사항 확정. 아직 구현하지 않았다.
- 규칙: [`ModularWeapon_LegacyConversion_Rules.md`](ModularWeapon_LegacyConversion_Rules.md) (이하 "규칙 §N").
- 목적: 구형 일반 총기 하나(M1 Hartwell)와 구형 트리 모듈 총기 하나(P320)를 구형 그림을 바탕으로 한 SVG 원본으로 다시 만들어 그래프 시스템에 옮긴다. 원근 오류와 치수 불일치를 고치고, 장전·격발 애니메이션에 필요한 작동부를 분리한다. 이 두 총기로 일반 총기·모듈 총기 이관 절차를 검증해 다른 구형 총기에 그대로 쓴다.

## 현재 상태 (조사 결과)

### M1 Hartwell (`HD_Gun_M1Garand_Weapon`) — 구형 일반 총기

| 항목 | 내용 |
|---|---|
| Def | `Defs/GreatWar/Items/Weapons_GreatWar.xml` 1521행. `Graphic_Single`, `drawSize 1.25`, 2 verb(단발 + 2발 더블탭 대체 verb), `CompProperties_SharpshooterWeapon`(더블탭) |
| 그림 | `Textures/Weapons/GreatWar/HD_m1garand.png` 1280×1280, 알파 경계 x 105–1177, y 539–740(1072×201 px). 검은 외곽선이 구워져 있다. 사진을 따라 그려 원근 흔적(둥근 총구 끝 등)이 있고, 작동부가 바탕에 붙어 있다 |
| 원본 | `Documents/GitHub/.texture/HD_m1garand.kra`: 벡터 레이어 6개(각 수 KB, 일부 형상만) + 래스터 `Layer 2` + 숨긴 참고 사진 `2105_M1_Garand_rifle_USA_1932_00.jpg`. 참고 사진은 `ref_photo`로 쓴다(원근 있음, 치수표 우선) |
| 배치 배율 | 전장 110.7 cm 기준 9.68 px/cm → 참고 레이어 k ≈ 2.48(그래프 전장 약 2660 px, M14 캔버스 2860과 비슷) |
| 참조 | `Recipes_Helod.xml`(제작·조립 레시피, M1D 개조 재료), `ProductionContracts.xml`, `Scenarios_Helod.xml`, `Patches/PersonalMagazines.xml`(8발, 장전 2초, 연사 0.3/0.2초), `Patches/ProceduralGunfire.xml`(.30-06 M2 Ball, 24인치, 600 RPM), PawnKind weaponTags `HD_GreatWarM1Garand` 등 |
| 파생 | M1D(`HD_Gun_M1D_Weapon`, `HD_m1d.png`)는 별도 그림·Def. 이번 범위 밖(Step 8) |

### P320 (`HD_Gun_P320_Weapon`) — 구형 트리 모듈 총기

| 항목 | 내용 |
|---|---|
| Def | `ModularWeapons_P320_Development.xml`, `ModularWeapons_P320Variants.xml`, `ModularWeapons_PistolAccessories.xml`, 프리셋 3종(`P320_FullSize`, `P320_RaiderKit`, `P320_RaiderKitSuppressed`), `Patches/ModularWeapon_Balance.xml`, `Patches/PistolSharpshooterBalance.xml`, `WeaponWorkbench_ModernWar.xml` |
| 그림 | 512×512 공통 캔버스, `assemblyScale 0.5`. 본그림과 `_Outline` 분리. 512 기준으로 대략 그려 파츠 사이 빈틈·어긋난 직선이 있고 원근 흔적이 있다 |
| 원본 | `.texture/모듈무기/p320/p320.kra`(벡터·클리핑 그룹 다수, 참고 이미지 `1911.png` 숨김) |
| 배치 배율 | 손잡이 모듈 뒤끝–총구 184 px, 실측 전장 20.3 cm 기준 9.06 px/cm → k ≈ 2.65. 구형 RMR은 31 px/45 mm(6.9 px/cm)로 본체와 24% 어긋난다 |
| 파츠(28) | FCU(본체), 손잡이 모듈 P320/M17, Flux Raider 섀시(검정·탄색, UP/DOWN 2층), 슬라이드 P320/M17(UP/DOWN 2층), 총열 4.7인치 일반/나사, 평방아쇠, 가늠자·가늠쇠, DPP 판, T2·RMR 낮은 마운트, PointSight T2, Lumicon RMR, DBAL-PL, X300, TLR-7 X, 나사 보호캡, Helvetic SRD9, Flux 개머리판, 탄창 17/21/30, 앞 예비 탄창 17/21/30(`CompProperties_AmmoPouch`), 9x19 M882 탄 |
| 움직임 | `Slide`(-0.143 이동), `TiltingBarrel`(4°, 피벗 총구), `Trigger`(-13°) |

### 그래프 시스템에 없는 것

- 권총 동작: 슬라이드는 `BoltCarrier`(frame `carrierTravel`)로 표현할 수 있지만 **틸팅 총열, 슬라이드 멈치 레버 회전은 없다.**
- 권총 파지·세팅: `GraphSetup.xml`의 파지 9종·역할 4종은 소총용이다.
- 고정 탄창 + en-bloc 클립 장전·배출.
- 파츠에 붙은 예비 탄창 주머니(`CompProperties_AmmoPouch`)의 그래프 대응.

## 단계별 구현

### Step 1. 공용 이관 도구

**목적**: 규칙 §3~§9를 도구로 고정한다(SVG 뼈대, 초안 추출, 렌더·자르기, 그림 검사, Def 생성 공용부).

**세부 구현**
- `ArtSource/LegacyGraph/` 새 폴더:
  - `svg_scaffold.py <Family>`: `ArtSource/<Family>Vector/dimensions.json` → `<family>.svg` 뼈대(캔버스, `datums`, k 배율 `ref_legacy`, `ref_photo` 자리, 파츠 그룹 이름). 기존 SVG는 `datums`·`ref_*`만 갱신.
  - `trace_regions.py`: 구형 PNG → 팔레트 양자화 → 색 영역 윤곽 다각형(numpy, 외부 추적기 없음) → `draft_*` 레이어. `palette.json`도 여기서 뽑는다.
  - `svg_extract.py`: `ArtSource/AR15Vector/extract_parts.py`의 Inkscape 그룹별 렌더·알파 자르기·manifest 기록을 공용 함수로 옮긴다. AR-15 스크립트는 이것을 부르게 바꾼다.
  - `check_art.py <Family>`: 규칙 §9 검사(이음매 틈, 직선 연속, 직교, 작동부 끝 자세 구멍, 구형 대비 IoU, 팔레트).
  - `graph_defs_common.py`: `ArtSource/M14Vector/build_defs.py`의 `L`/`S`/`P`·XML 출력부를 옮기고 M14 스크립트가 import하게 바꾼다.
- `verify_graph.py`가 Family 인자로 새 계열에도 돌아가게 한다.

**완료 기준**
- AR-15 추출·M14 build 재실행 결과가 바이트 단위로 같다(`GraphParts_AR15.xml`, `GraphParts_M14.xml`, AR-15 PNG·manifest diff 없음).
- `ArtSource/LegacyGraph/selftest.py`: 작은 시험 SVG(이음매 1 px 틈, 기운 원통, 끊긴 직선을 일부러 넣은 것)에서 `check_art.py`가 세 문제를 모두 잡고, 고친 SVG는 통과.
- 커밋: "Legacy graph conversion tools: SVG scaffold from dimensions, region draft tracer, shared extract and Def writer, art checks".

#### Step 1 결과 (2026-12-16)

**변경**
- `ArtSource/LegacyGraph/` 새 도구:
  - `dimensions.py`: `dimensions.json` 읽기, cm/mm/in/px → 캔버스 px, 다른 기준선에서 잰 기준선(`from`), 구형 그림 배치(k, 이동량). 파일 형식은 머리 주석에 정리.
  - `svg_scaffold.py`: 캔버스·`ref_legacy`(k 배율 구형 그림, 잠금·숨김)·`ref_photo`·`datums`(기준선)·`parts` 레이어와 파츠 그룹 생성. 기존 SVG는 `ref_legacy`·`datums`만 다시 만들고 손으로 그린 그룹은 건드리지 않는다(들여쓰기도 새 파일에만).
  - `trace_regions.py`: 구운 외곽선 벗기기(가장자리부터 N겹), 결정적 k-means 팔레트(`palette.json`), 픽셀 경계 따라 색 영역 윤곽 추적 + RDP 단순화 → `draft_*` 레이어(잠금·숨김, 렌더 제외). numpy만 쓴다.
  - `svg_extract.py`: SVG 요소 공용 함수와 Inkscape 호출(`inkscape_png`), 계열 SVG의 `g_` 그룹을 하나씩 렌더해 자르고 manifest(위치·크기·`method`·`notes`·`legacyScale`)를 쓰는 추출기. 다른 그룹 안에 든 `g_` 그룹은 따로 나가고 부모 그림에서 빠진다. `<defs>`는 남겨 `<use>` 반복 형상이 렌더된다.
  - `check_art.py`: 규칙 §9 검사(이음매 틈, 기준선 직선, 원통 평행·끝면 수직, 끝 자세 구멍, 구형 실루엣 IoU, 팔레트 밖 색). `--out`이면 틈·구멍을 빨갛게 칠한 검수 이미지를 쓴다.
  - `graph_defs_common.py`: M14 Def 작성기를 옮기고 레일 체결 필드(`screws`, `clamp`, `body`, `fixedStep`, `otherRails`)와 임시 원문 필드(`extraXml`)를 추가했다. 코드에서 없어진 `railSpanMin/Max`는 지원하지 않는다.
  - `selftest.py`: 아래 검증 참고.
- `ArtSource/M14Vector/build_defs.py`: 공용 작성기를 쓴다. XML에만 손으로 넣어 두었던 EBR 상부 레일·RM33 마운트의 `screws`·`clamp`·`fixedStep`·`otherRails`를 스크립트로 옮기고, 코드에 없는 `railSpanMin/Max`를 지웠다. 이제 스크립트만 다시 돌려도 커밋된 XML이 그대로 나온다.
- `ArtSource/AR15Vector/extract_parts.py`: 요소 함수·네임스페이스·Inkscape 호출·알파 자르기를 `svg_extract`에서 가져온다(인자 동일). `make_fired_case.py`가 쓰는 `xp.INK_NS`·`xp.INKSCAPE`는 그대로 노출된다.
- `ArtSource/AR15Vector/verify_graph.py`: `--family`(그 계열 frame만, 교체 후보는 같은 계열과 `shared` 파츠만). AR-15 시연 조립은 AR-15 frame이 있을 때만 만든다.
- 규칙 문서 §7·§9를 구현에 맞췄다(검사 대상은 `dimensions.json`에, `data-cylinder` 속성 대신 `cylinders` 목록). 계획서의 `railSpanMax` 언급을 클램프 발자국 판정으로 고쳤다.

**검증**
- M14: `python -I ArtSource/M14Vector/build_defs.py` 출력이 `HEAD`의 `GraphParts_M14.xml`과 바이트 단위로 같다(리팩터 전 스크립트는 레일 줄 차이로 같지 않았다).
- AR-15 추출: 같은 `ar15.svg`로 리팩터 전·후 추출기를 임시 폴더에 돌려 나온 PNG 99개가 모두 같다. 단, **리팩터 전부터** 현재 `.texture/모듈무기/ar15/ar15.svg`로는 추출이 끝까지 가지 않는다(`mirror_under_rail`이 찾는 `HDG_AR15_MK18_AnPeq15` 그림이 나오지 않음). 나온 PNG도 저장소의 AR-15 텍스처와 여럿 다르다(SVG가 그 사이 바뀐 것으로 보임). 이번 Step에서 고치지 않았다.
- `python -I ArtSource/AR15Vector/verify_graph.py <out> --family M14`: M14·MK14 EBR 기본 조립 지지 실패 0, 헐거운 결합 0.
- `python -I ArtSource/LegacyGraph/selftest.py`: 0 실패. 틀린 그림에서 이음매 1 px 틈, 2 px 어긋난 윗선, 기운 총열 위아래 선, 둥근 총구 끝, 노리쇠 아래 구멍을 모두 잡고, 고친 그림은 0건이다. 초안 레이어는 렌더에서 빠지고, 중첩된 노리쇠는 총몸 그림에서 빠진다. k 계산(M1 2.4832)도 확인한다.
- 실제 M1 구형 그림(1280 px)으로 초안 추출 시험: 2.4초, 12색, 12영역. 팔레트의 검은색 비율이 31%라 구운 외곽선·내부 선이 두껍다. 벗기는 폭은 Step 2에서 정한다.
- 이번 Step은 게임 데이터·코드를 바꾸지 않았다(M14 XML 동일). 빌드·게임 검사는 하지 않았다.

**남은 과제**
- AR-15 SVG와 저장소 텍스처가 어긋난 상태(`MK18_AnPeq15` 등). AR-15를 다시 추출하기 전에 별도로 맞춰야 한다.
- `trace_regions.py`는 numpy로만 추적하므로 곡선이 꺾은선 초안이다(계획대로 초안 전용).

### Step 2. M1 Hartwell SVG 원본

**목적**: 구형 그림을 바탕으로 직교 측면도, 실측 치수, 분리된 작동부를 갖춘 `ArtSource/M1RifleVector/m1rifle.svg`를 만든다.

**세부 구현**
1. `dimensions.json`: 전장 110.7 cm, 총열 24 in, 총열 외경 구간, 보어 축 높이, 총몸 길이·윗선, 가스 실린더 길이·지름, 총열덮개 앞뒤 끝, 개머리판 바닥선, 노리쇠·작동봉 후퇴량, 방아쇠 회전각, en-bloc 클립·.30-06 탄 치수. 출처를 적고 확인 못 한 값은 `"source": "legacy"`.
2. `svg_scaffold.py M1Rifle` → 뼈대, `trace_regions.py`로 `HD_m1garand.png` 색 영역 초안과 `palette.json`.
3. 직교 보정(규칙 §4): 총구·총열 끝·가스 실린더 앞마개 끝을 수직 직선으로, 총열·가스 실린더·작동봉 위아래 선을 평행으로, 총몸 윗선·보어 축을 전 구간 수평으로 고친다. 원근으로 짧아진 앞부분은 치수표 길이로 늘린다.
4. 기준선·공유 모서리(규칙 §5): `BORE_Y`, `RECEIVER_TOP_Y`, `STOCK_TOP_LINE`, `HANDGUARD_TOP_Y`, `RECEIVER_FACE_X`. 총몸–개머리판, 총몸–총열, 총열덮개–가스 실린더, 개머리판–총열덮개 경계를 공유 모서리로 정의.
5. 분리 파츠(규칙 §6). 오른쪽 면(작동봉 손잡이가 보이는 면)을 그린다.

| 파츠(slot / 그룹) | 방식 | 움직임 | 가려진 데까지 그릴 것 |
|---|---|---|---|
| `receiver` (루트, 가늠자 포함) | A | — | 노리쇠가 후퇴하면 드러나는 총몸 안쪽 면, 클립이 들어가는 탄창 입구 |
| `bolt` (노리쇠, 롤러 포함) | A+C | `BoltCarrier`(작동봉과 함께) | 앞쪽 노리쇠 머리(닫힌 상태에서 총몸에 가려진 부분) |
| `op_rod` (작동봉 + 손잡이) | A+C | `BoltCarrier`, 손 장전 시 `ChargingHandle`처럼 손잡이로 당김 | 총열덮개 아래로 들어가는 앞쪽 전체 길이(분해 보기용) |
| `op_rod_spring` (복좌 스프링 + 종동봉) | C/D | `Spring` | 보통 가려짐, 분해 보기·검사 자세용 |
| `follower` (송탄 받침) | C | 탄 수에 따라 위치(클립 탄 배열과 같이) | 빈 총몸에서 보이는 윗면 |
| `clip` (en-bloc 8발 클립) | C | 장전 시 위에서 들어감, 빈 클립은 위로 튐 | 클립 전체(장전 전 총 위에 있는 상태) |
| `clip_rounds` (탄 배열) | D(`magazine_stack.py`, 2열 엇갈림) | 발사마다 1발씩 줄어듦 | 8발 전체 |
| `chamber_round` | R(.30-06 탄 그림) | 약실에 있을 때만 | — |
| `trigger_group` (방아쇠울·뭉치, 안전장치 포함) | A | — | 총몸·개머리판에 가려진 뭉치 윗부분(검사 자세에서 빼내 보일 때) |
| `trigger` | A | `Trigger`(핀 피벗) | 뭉치 안 부분 |
| `hammer` | C | `Hammer` | 뭉치 안 전체(검사 자세용) |
| `safety` | A | 회전(선택: 정적) | — |
| `barrel` | A+C | — | 총열덮개·개머리판에 가려진 전체 길이 |
| `gas_system` (가스 실린더·가늠쇠·고정 나사) | A | — | — |
| `handguard_front` / `handguard_rear` (목재 총열덮개 둘) | A | — | 작동봉이 지나가는 홈 면 |
| `stock` (개머리판, 개머리 판 포함) | A | — | 총몸·방아쇠 뭉치 아래 홈, 작동봉 홈 |
| `sling_swivels` | A | `SlingSwivel` | — |

6. 렌더·검사: `svg_extract.py` → `Textures/Weapons/ModularGraph/M1Rifle/`, `check_art.py M1Rifle`(끝 자세: 노리쇠·작동봉 최대 후퇴, 손 장전 중간, 방아쇠 최대, 클립 들어가는 중간·배출 중간).
7. 아이템 이미지(조립 합성)는 build 단계에서 만든다(AR-15 `compose_icon.py`).

**완료 기준**
- 규칙 §11의 1·2(이 Step은 Def가 없으므로 그림 검사까지), 실측 대비 표(전장·총열·총몸 길이 ±1%).
- 구형 그림과 새 그림을 같은 배율로 나란히 놓은 비교 이미지, 모든 끝 자세 합성 이미지를 결과 기록에 첨부.
- 커밋: "M1 Hartwell SVG source: orthographic side view from the legacy art, measured datums, bolt, op rod, clip and trigger parts split".

#### Step 2 결과 (2026-12-16)

**변경**
- `ArtSource/M1RifleVector/dimensions.json`: 캔버스 2860×620, `BUTT_X` 100, `BORE_Y` 220. 전장 110.7 cm·총열 24 in는 공개 제원이다. 총몸 앞면·하부 멜빵고리띠·가스 실린더 위치, 총열덮개 윗선, 개머리판 윗선은 구형 그림에서 쟀다(`"source": "legacy"`). 노리쇠 후퇴량 9.4 cm, 클립 길이, 탄 간격은 추정값이다(.30-06 탄 길이 8.48 cm보다 길게 잡음). 끝 자세 5개(`bolt_back`, `charge_mid`, `trigger_pulled`, `clip_entering`, `clip_ejecting`)와 그리는 순서(`assemblies.default`)를 적었다. 구형 그림 배율 k는 외곽선을 뺀 몸체 폭 기준 2.557이다.
- `ArtSource/M1RifleVector/m1rifle.svg`: `svg_scaffold.py`로 뼈대를 만들고 `trace_regions.py`(외곽선 14 px 벗김, 10색)로 `draft_HD_m1garand` 초안을 넣었다. 파츠 그룹 19개(아래 표)와 `ref_legacy`·`datums`가 들어 있다.
- (WOG 재작성으로 대체되어 삭제됨) `ArtSource/M1RifleVector/draw_parts.py`: 파츠 첫 그림을 cm 좌표로 정의하고 정수 픽셀에 맞춰 SVG 그룹에 쓴다. 빈 그룹만 채우고, `--force`일 때만 다시 그린다. 앞으로 Inkscape에서 손보면 SVG가 원본이다. `palette.json`의 `colors`는 새 그림 색(목재는 구형 그림 색, 금속은 그래프 M14의 청회색), `legacy`는 구형 그림에서 뽑은 색이다.
  - 직교 보정: 총구, 가스 실린더 앞마개, 개머리판 끝을 수직으로, 총열(94.4 cm부터 총구까지 반지름 0.79 cm)과 가스 실린더 위아래 선을 평행하게 그렸다. 총열덮개 뒤쪽 윗선, 총몸 앞고리 윗선(`HANDGUARD_TOP_Y`), 개머리판 윗선(`STOCK_TOP_Y`)은 수평이다. 구형 그림은 뒤가 처지게 기울어 있었다(겹친 비교 이미지에서 보임).
  - 맞닿는 파츠는 위에 그리는 쪽을 기준선에 두고 아래쪽을 1 px 더 깔았다.
  - 오른쪽 면을 그렸다. 총몸은 가까운 벽(`receiver`)과 먼 벽(`receiver_inner`)으로 나눴다. 노리쇠는 가까운 벽 아래에 있어 닫혔을 때 노리쇠 길 위로 윗부분만 보이고, 후퇴하면 먼 벽이 드러난다. 클립과 탄은 두 벽 사이에 있어 장전 중에는 총몸 위와 노리쇠 길로만 보인다.
  - 계획 표에 없던 앞 멜빵고리(가스 실린더 아래)를 참고 사진과 구형 그림에 맞춰 `sling_swivels`에 넣었다.
- 텍스처: `svg_extract.py M1Rifle` → `Textures/Weapons/ModularGraph/M1Rifle/` PNG 19개 + `manifest.json`. 아직 어느 Def도 참조하지 않는다(Step 3).
- `check_art.py`:
  - 끝 자세 구멍 판정을 바꿨다. 새로 비친 영역이 원래 비치던 곳(바깥, 방아쇠울 안)과 이어지면 구멍이 아니다. 방아쇠를 당기면 방아쇠울 안이 비치는 것을 구멍으로 잘못 잡던 문제다.
  - 이음매 검사는 실루엣 모서리의 반쯤 덮인 픽셀 1~2개를 넘긴다(멜빵고리가 비스듬한 개머리판 밑선과 만나는 곳).
  - `edges`에 구간 `span`을 추가했다.
  - `--out`일 때 구형 그림 비교 이미지(`compare_legacy.png`)도 쓴다.
  - 규칙 문서 §9를 이에 맞췄다.
- `trace_regions.py`: numpy 2의 2차원 `cross` 경고를 없앴다(결과 같음).

| 파츠 그룹 | 방식 | 비고 |
|---|---|---|
| `receiver` / `receiver_inner` | A / C | 가까운 벽(가늠자·조절 손잡이·클립 걸쇠) / 노리쇠 길 안쪽 먼 벽 |
| `bolt` | A+C | 전체(롤러 포함), 가까운 벽 아래 |
| `op_rod` | A+C | 손잡이·뒤쪽 굽은 부분·가스 피스톤까지 전체 |
| `op_rod_spring` | C | 복좌 스프링·종동봉, 평소 가려짐 |
| `follower`, `clip`, `clip_rounds`, `chamber_round` | C, C, D, R | 탄 8발 2열 엇갈림(간격 0.58 cm), 약실 탄 |
| `trigger_group`, `trigger`, `hammer`, `safety` | A, A, C, A | 방아쇠 핀 피벗 (36.8, 5.0) cm |
| `barrel`, `gas_system` | A+C, A | 총열 전체 길이, 가스 실린더·가늠쇠·고정 나사·착검 돌기 |
| `handguard_rear`, `handguard_front` | A | 앞쪽에 하부 멜빵고리띠 포함 |
| `stock`, `sling_swivels` | A | 개머리판 바닥쇠 포함 / 멜빵고리 셋 |

**검증**
- `python -I ArtSource/LegacyGraph/check_art.py M1Rifle --out ArtSource/M1RifleVector/review`: 실패 0(이음매, 기준선 3개, 총열 원통·총구 끝면, 끝 자세 5개). 구형 실루엣 IoU 0.633(구형 그림의 두꺼운 외곽선과 기울기 때문에 낮음), 팔레트 밖 색 0.
- `python -I ArtSource/LegacyGraph/selftest.py`: 실패 0(판정 변경 뒤에도 결함 다섯 종류를 모두 잡음).
- 실측 대조(렌더한 알파 기준):

| 항목 | 기준 | 그림 | 차이 |
|---|---|---|---|
| 전장 | 110.7 cm | 110.70 cm | 0% |
| 총열 | 24 in | 24.02 in | +0.1% |
| 총몸 | 구형 그림 20.4 cm(실측값 없음) | 21.46 cm → 수정 후 20.34 cm(M14 총몸 형상) | 수정 후 -0.3% |

- 첨부(`ArtSource/M1RifleVector/review/`): `compare_legacy.png`(위: 같은 배율의 구형 그림, 가운데: 새 그림, 아래: 겹침), `assembly.png`, `pose_bolt_back.png`, `pose_charge_mid.png`, `pose_trigger_pulled.png`, `pose_clip_entering.png`, `pose_clip_ejecting.png`.
- Def가 없으므로 빌드·게임 검사는 하지 않았다.

**수정 (2026-12-16, 사용자 검토 반영)**
- 총열덮개 앞끝: 목재 끝과 가스 실린더 사이에 턱과 빈틈이 보였다(앞 띠가 총열덮개보다 낮고, 가스관이 띠보다 늦게 시작함). 가스 실린더 뒤 띠를 93.9–96.2 cm, 높이 -1.65–2.85 cm로 키워 총열덮개 끝을 감싸게 했다. 목재 끝 위치(94.4 cm)는 구형 그림·참고 사진과 같아서 그대로 두었다.
- 총몸: M14 총몸은 M1 총몸에서 나왔다. 그래서 그래프 M14 SVG의 총몸 가까운 벽, 가늠자(조절 손잡이·구멍판), 총몸 안쪽 벽(`receiver_back`), 노리쇠(롤러·추출기), 작동봉 손잡이와 팔을 M1에 옮겼다. 같은 배율이라 M14 약실(x 1259.1, 보어 y 143)을 M1 약실로 옮기는 평행이동 (37, 77)만 했다. 실탄 클립 안내판(M14 전용)은 빼고 그 자리를 막힌 브리지로 바꿨다. 커넥터와 조정간도 뺐다. 총몸 뒤끝 윗선은 열린 노리쇠가 튀어나오지 않게 높였다.
  - 그 결과 총몸 앞면 `RECEIVER_FACE_X`는 1339 px(51.53 cm)이다. 총몸 길이는 20.3 cm로, 구형 그림(20.4 cm)과 0.5% 차이가 난다. 총몸 앞고리 윗선(-1.6 cm)은 M14처럼 총열덮개 윗선(-2.0 cm)보다 낮아서, 총몸 앞고리 기준선 검사를 뺐다.
  - 작동봉은 M14 손잡이·팔 뒤에 M1의 긴 봉이 이어진다. 봉은 개머리판 홈으로 내려가 가스 피스톤까지 간다.
- 다시 검사: `check_art.py M1Rifle` 실패 0, 구형 실루엣 IoU 0.626. 끝 자세 이미지와 비교 이미지는 같은 폴더에서 새로 만들었다.

**WOG 3D 대조 (2026-12-16)**
- `~/Desktop/WOG-dump/assets/m1_garand.unity3d`를 `wog_extract.py`로 풀었다. 계층의 `receiver` 아래가 조립 상태이고, `_in`/`_out`/`_cut`은 분해·단면용 복사본이라 쓰지 않는다. 모델 전장은 110.6 cm, 총열은 60.5 cm다. 단위는 cm, 앞이 -x, 위가 +y, 오른쪽 면이 +z다.
- `wog_sheet.py M1Rifle`이 약실을 `CHAMBER_X, BORE_Y`에 맞춰 렌더한다. 부품 대응은 `ArtSource/M1RifleVector/wog_map.json`이다. 결과물(`wog_side.png`, `wog_vs_graph.png`, `parts_sheet.png`, `wog_trace.png`, `parts.json`)은 `.texture/모듈무기/m1rifle/wog/`에 있고, 렌더는 SVG의 `ref_wog` 레이어로 연결했다.
- 큰 차이(cm, 개머리판 뒤끝 기준 x / 보어 기준 y, 모델 → 현재 그림). 다음 그림 수정의 근거다.

| 파츠 | 모델 | 현재 그림 | 차이 |
|---|---|---|---|
| `handguard_rear` | x 56.5–75.4, y -1.9–0.7 | x 51.5–75.9, y -2.0–0.0 | 뒤쪽 총열덮개는 총몸 앞 5 cm 뒤에서 시작한다. 그 사이에는 총열과 작동봉이 보인다 |
| `op_rod` | x 47.5–103.9, y -1.1–2.6 | x 46.8–97.2, y -1.6–1.3 | 봉이 더 낮고 길며 가스 실린더 안까지 간다 |
| `op_rod_spring` | x 49.2–103.5, y 1.3–4.4 | x 53.6–92.0, y 0.2–1.0 | 총열 아래 개머리판 앞쪽 안에 있다 |
| `stock` | y 0.6–16.1 | y 0.0–14.4 | 개머리 끝(아래 모서리)이 1.7 cm 더 낮다. 손잡이 곡선이 다르다 |
| `receiver` | y -3.5–6.1 | y -3.5–2.6 | 아래쪽 탄창부가 깊다(대부분 개머리판에 가려짐). 뒤끝은 30.1 cm |
| `trigger_group` | x 30.8–47.0 | x 31.3–41.6 | 뭉치 앞부분이 탄창 아래까지 온다 |
| `trigger` / `safety` / `hammer` | x 33.0–35.7 / 35.8–39.3 / 34.5–40.8 | x 35.7–37.3 / 38.1–38.9 / 38.7–40.0 | 방아쇠는 2.7 cm 뒤에 있다. 안전장치·공이치기 크기와 위치가 다르다 |
| `follower` | y 0.8–4.3(팔 포함) | y 5.0–6.0 | 송탄 팔(`follower_arm`)이 비스듬히 있다 |
| `clip` | x 41.0–44.0 | x 41.0–46.2 | 클립 옆판이 3.0 cm로 더 짧다 |
| `gas_system` / `barrel` | 가스 실린더 끝 109.1, 총열 끝 110.2 | 둘 다 110.7 | 총구가 가스 실린더 앞으로 1.1 cm 나온다 |
| `bolt` | x 40.4–50.2 | x 41.3–50.1 | 노리쇠 길이 9.8 cm |

**WOG 모델로 다시 그림 (2026-12-16, 사용자 요청 "그림 고치기")**
- 파츠 19개를 모두 `wog_trace.py`로 WOG M1 Garand에서 직접 투영해 다시 그렸다(방식 W). 손으로 잡은 그림과 M14에서 옮긴 총몸, `draw_parts.py`는 지웠다. 총몸은 한 메시를 보어 평면 앞뒤로 나눠 `receiver`(가까운 쪽)와 `receiver_inner`(먼 쪽, 어두운 금속)로 만들었다. WOG의 `operating_rod_handle`이 작동봉 전체이고, `operating_rod`(가속기 포함)는 탄창 쪽 작동봉 멈치라서 `follower` 묶음에 넣었다.
- 색: 처음에는 면 방향(위 밝음·옆 중간·아래 어둠)으로 칠했다. 사용자가 M14 작업에서 정한 Z깊이 규칙과 다르다고 지적해 바로 다시 칠했다. 지금은 모델의 Z깊이를 재질마다 5단으로 나눠 가까울수록 밝게 칠한다. 금속 `#1a1e25`→`#454f5e`(깊이 -1.64~2.39 cm), 목재 `#5c3a29`→`#9a634b`(0.08~2.63 cm), 황동 탄피, 구리 탄두(탄 뒤끝에서 6.33 cm 앞부터), 클립이다. 총열, 작동봉 스프링, 탄, 가스 실린더와 앞마개 나사, 공이는 구간마다 단색이다. 3 px보다 가는 단계는 버린다. 총몸 먼 쪽 절반은 깊이 때문에 저절로 어둡다.
- 그리는 순서: 깊이 투표로 정하되, 작동봉은 개머리판 위, 뒤쪽 총열덮개 아래로 고정했다(`trace.order`). 작동봉은 개머리판 홈 안에 있어서 총몸과 총열덮개 사이, 그리고 총열덮개 아래로 보인다.
- 기준선: 총구 110.25 cm, 가스 실린더 94.32 cm, 하부 띠 75.8 cm, 총몸 앞면 51.53 cm를 모델에서 다시 쟀다. 약실(49.74 cm)은 그대로 두어 모델 개머리판 뒤끝이 `BUTT_X`보다 0.42 cm 뒤에 있다. 모델의 개머리판·총열덮개 윗선은 한 직선이 아니어서 기준선 모서리 검사(`edges`)와 `HANDGUARD_TOP_Y`·`STOCK_TOP_Y`·`OP_ROD_TOP_Y`를 뺐다. 총열 원통 검사는 보이는 구간(약실 앞 1345–1420 px, 총구 2724–2748 px)만 한다.
- 끝 자세 회전축은 WOG 오브젝트 원점이다. 방아쇠 940.6,330.4 px, 클립 1122.7,289.3 px. 공이치기 1061.3,324.9, 안전장치 988.5,307.5, 송탄 팔 1315.4,269.5는 `pivots_note`에 적어 Step 3에서 쓴다. `clip_ejecting`의 송탄기는 구멍 검사용으로 통째 1.5 cm만 올렸다. 실제 송탄 팔 회전은 Step 3에서 만든다.
- `allowGaps`: 총몸 두 쪽의 같은 외곽 홈, 안전장치·방아쇠울이 몸체와 만나는 4 px V자 홈은 모델 실루엣의 오목한 모서리라서 이음매 검사에서 뺐다.
- 검증: `check_art M1Rifle` 실패 0(구형 실루엣 IoU 0.620), `selftest` 실패 0. WOG 대조 시트 IoU는 0.89–0.99이고, 위치 차이는 모두 0.1 cm 미만이다. 예외는 총몸(0.82, 먼 쪽 절반을 `receiver_inner`로 나눔)과 작동봉 스프링(0.74, 가는 코일)이다.

**리시버 세부 분리, 부품별 채색 (2026-12-16, 사용자 요청)**
- 사용자 요청 두 가지를 반영했다. 리시버를 더 자세히 나누고, M14처럼 부품을 따로 그려 색을 칠한 뒤 합친다.
- `wog_trace.py`는 이제 모델 오브젝트를 하나씩 따로 투영하고 깊이 단계를 칠한다. 각 오브젝트는 파츠 그룹 안의 하위 그룹(이름 = 오브젝트 이름)이 되고, 깊이 투표 순서로 쌓인다.
- 리시버 분리: 리시버 메시는 8조각(몸체, 좌우 탄창벽, 좌우 작은 판 등)이다. 조각마다 중심 깊이로 가까운 쪽(`receiver`)과 먼 쪽(`receiver_inner`)에 통째로 보낸다. 보어 평면을 양쪽으로 0.3 cm 넘게 걸치는 몸체·가늠자 받침·덮개만 면 단위로 자른다. 그래서 왼쪽에 있는 클립 멈치·멈치 핀·스프링, 고저 손잡이·나사가 먼 쪽으로 옮겨졌다. 전에는 오른쪽 그림에 보이면 안 되는 이 부품들이 가까운 쪽에 그려졌다. 가까운 쪽에는 오른쪽 부품(방향 손잡이, 가늠자 너트·잠금)이 남는다.
- 깊이 단계를 6단으로 늘리고, 재질 깊이 범위를 0.5~99.9% 구간으로 넓혔다(금속 -2.13~2.79 cm). 방향 손잡이처럼 총몸보다 튀어나온 부품이 한 단계 밝게 보인다.
- 래스터는 픽셀 중심이 삼각형에서 반 픽셀 안이면 포함한다(삼각형 상자 안으로 제한, 깊이는 삼각형 안 값). 맞닿는 부품 사이 머리카락 틈을 막는다.
- `check_art.py`: 모서리 반 픽셀 예외를 파츠 쌍 전체가 아니라 붙어 있는 픽셀 덩어리마다 판정한다. 멜빵고리처럼 한 쌍이 여러 곳에서 만날 때 각 모서리를 따로 본다.
- 검증: `check_art M1Rifle` 실패 0, `selftest` 실패 0.

**리시버 Z 층 나누기 (2026-12-16, 사용자 요청 "op rod용 홈이 나올 때까지 나누고 특정 레이어만 살리기")**
- `wog_trace.py`에 `trace.slices`를 넣었다. 오브젝트를 앞쪽 끝부터 일정 두께의 Z 층으로 잘라(삼각형을 층 경계에서 자름) 층마다 하위 레이어(`receiver z a..b`)로 그리고, 파츠마다 `keep` 깊이 범위에 든 층만 남긴다.
- M1 리시버 메시는 0.4 cm 층 11개로 나눴다. 오른쪽 벽의 `z 1.3..1.7` 층에서 작동봉 레일 홈(끝이 둥근 긴 홈)이 드러난다.
  - 가까운 리시버: z 0.9 cm보다 앞쪽 층 3개
  - 먼 리시버: z -1.1 cm보다 뒤쪽 층 3개
  - 두 벽 사이 층 5개(윗면 모서리 선, 총몸 고리 안쪽)는 뺐다.
- 층 사이가 한 깊이 단계보다 가까워도 구분되도록, 잘라 낸 층은 층마다 한 색으로 칠한다. 가장 가까운 층이 그 깊이의 단계를 갖고, 뒤로 한 층마다 한 단계씩 어둡다. 그래서 홈 바닥이 둘레보다 한 단계 어둡게 보인다.
- `--slice-sheet <폴더>`: 잘라 낸 오브젝트의 모든 층을 타일로 그리고, 층마다 어느 파츠에 들어가는지(또는 빠지는지) 적는다. M1 시트는 `.texture/모듈무기/m1rifle/wog/slices_receiver.png`다(제3자 모델 렌더라 저장소 밖).
- 검증: `check_art M1Rifle` 실패 0, `selftest` 실패 0.

**개머리판 두 톤, 가늠자 원형 부품, 원 도형 (2026-12-16, 사용자 요청)**
- 개머리판: 구형 그림의 명암선을 따른다. 구형 그림은 개머리판 위쪽이 밝고(`#8d5843`) 아래쪽이 어둡다(`#6a4430`). 구형 그림의 열마다 경계선이 개머리판 높이의 어디쯤인지 비율을 재고, 새 개머리판에 같은 비율로 옮겨 직선으로 정리했다. 이 선은 개머리 뒤끝(88,465)에서 손잡이(553,362)·(665,373)를 지나 총몸 앞(1023,254)에서 윗선과 만난다. 선 위는 목재 4단, 아래는 1단이다(`trace.parts.g_m1rifle_stock.paint`). 개머리판 금속 부품과 총열덮개는 그대로 깊이 단계로 칠한다.
- 가늠자 원형 부품은 각각 한 색이다(`trace.flat_levels`). 방향 손잡이 원판이 가장 밝은 5단, 잠금쇠 4단, 가운데 너트와 스프링 3단이다. 총몸 벽 층은 4단을 넘지 않게 해서 손잡이 원판이 벽보다 밝게 보인다(`slices.receiver.top_level`).
- 원 도형: 윤곽이 원에서 0.35 px(또는 반지름의 6%) 안에 들고 한 바퀴를 다 도는 것만 원으로 바꾼다. 따로 선 원 13개는 `<circle>`, 면 안의 원 구멍 11개(총몸·방아쇠 뭉치·멜빵고리 구멍 등)는 경로 안의 원호다.
- 검증: `check_art M1Rifle` 실패 0, `selftest` 실패 0.

**총구 쪽 디테일 (2026-12-16, 사용자 요청)**
- WOG 모델에서는 총열이 가스 실린더 관 위로 드러나고, 가스 실린더는 뒤쪽 띠, 가늠쇠 받침 띠, 잠금쇠, 앞마개 나사로 나뉜다. 그림에서는 이것이 검은 덩어리 하나로 보였다.
- 원인은 두 가지였다.
  - 가스 실린더 메시가 총열 뒤를 감싸고 있어서 총열 위에 그려졌다. `trace.cut_behind`(`gas_system` ↔ `barrel`)로 총열보다 뒤에 있는 가스 실린더 픽셀을 잘라 냈다. 원통 단색 처리 전의 실제 깊이로 비교한다(`tone_depths`가 잘라 낸 뒤에 실행된다).
  - 총열과 관의 지름이 같아 깊이 단계가 같았다. `flat_levels`로 맞닿는 부품끼리 한 단계 이상 다르게 칠했다: 총열 4, 가스 실린더(띠 포함) 2, 잠금쇠 3, 앞마개 나사 2, 가늠쇠 3, 가늠쇠 볼트 4.
- 검증: `check_art M1Rifle` 실패 0, `selftest` 실패 0.

**앞쪽 목재와 위쪽 총열덮개 채색 (2026-12-16, 사용자 요청)**
- 구형 그림은 총몸 앞에서 명암 경계가 y 236(앞 총열덮개는 234)에서 수평이다. 경계 위 목재는 밝고, 아래 개머리판 앞부분(forend)은 어둡다. 뒤 총열덮개는 전체가 밝다.
- 그림은 깊이 단계를 따르고 있어서, 총열덮개 위쪽에 얇은 어두운 띠가 있었고 앞 총열덮개는 거의 한 색이었다.
- `paint`를 개머리판 다각형(x 1023 앞쪽은 y 236 아래만 어둡게)과 두 총열덮개(`rear_handguard`, `front_handguard`)에 같은 선으로 넣었다. 단계는 개머리판과 같이 밝은 쪽 4, 어두운 쪽 1이다.
- 검증: `check_art M1Rifle` 실패 0(구형 IoU 0.621), `selftest` 실패 0.

**뒤 총열덮개의 op rod 홈 (2026-12-16, 사용자 요청)**
- WOG 모델에서 op rod는 리시버 바로 앞, 뒤 총열덮개 오른쪽 아래의 홈 안을 지나며 총열덮개보다 앞에 있다. 그림은 그리는 순서가 총열덮개 > op rod여서 홈이 보이지 않았다.
- 그리는 순서를 op rod > 뒤 총열덮개로 바꿨다. `wog_trace.py`에는 `trace.groove`를 추가했다. op rod가 실제 깊이로 더 앞에 있는 총열덮개 픽셀을 홈 바닥(목재 단계 0)으로 칠한다. 그래서 op rod가 뒤로 가면 어두운 홈과 비스듬한 앞끝이 드러난다. op rod가 총열덮개 뒤에 있는 겹침은 0 px이다.
- M14도 같은 홈을 원본 SVG(`.texture/모듈무기/m14/m14.svg`)의 총열덮개에 `m14_hg_op_rod_channel`(#5e3221)로 넣었다. 홈은 op rod 아래 x 1300~1616, y 139.5부터 총열덮개 아래 선까지이고, op rod 앞끝처럼 둥글다.
- 검증: `check_art M1Rifle` 실패 0, `selftest` 실패 0. op rod를 뒤로 민 합성 그림으로 두 총 모두 확인했다.

**남은 과제**
- 그림 수준: 첫 그림은 평면 도형 위주이고, 구형 그림보다 세부가 적은 곳이 있다(총몸 옆면의 굴곡, 방아쇠울 뒤 걸쇠, 총열덮개 쇠테). Inkscape에서 손볼 때 `check_art.py`를 다시 돌린다.
- 추정값 확인: 노리쇠·작동봉 후퇴량, en-bloc 클립 크기, 탄 간격, 총몸 길이. 실측 자료를 찾으면 `dimensions.json`과 그림을 고친다.
- `clip_rounds`는 아직 한 장의 그림이다. Step 3에서 `magazine_stack.py`로 탄 수별 모양을 만든다.

### Step 3. M1 Hartwell 그래프 Def와 장전 애니메이션

**목적**: M1 Hartwell을 그래프 총기로 바꾸고, 격발·손 장전·클립 장전·클립 배출 애니메이션을 연결한다. 구형 일반 총기 Def와 패치를 정리한다.

**세부 구현**
- `ArtSource/M1RifleVector/build_defs.py` → `Defs/ModernWar/ModularGraph/GraphParts_M1Rifle.xml`(Family `M1Rifle`).
- `GraphWeapons_M1Rifle.xml`: defName `HD_Gun_M1Garand_Weapon` 유지, `Graphic_GraphModularWeapon`. 구형 Def(`Weapons_GreatWar.xml` 1521행 블록) 제거.
  - 수치 보존(규칙 §10): Mass 4.31, Accuracy 0.55/0.72/0.86/0.78, Cooldown 1.4, 사거리 34.9, 제작비 Steel 90 + 기계부품 7, 설비 Turning 2/Milling 1, `recipeMaker IsNull`(조립 레시피 유지), 근접 도구.
  - 더블탭: 구형 대체 verb 대신 그래프 역할 기반 사격 방식(`HDG_FireMode_DoubleTap`). 기본 조립이 더블탭 역할을 갖는지 확인하고 아니면 세팅 규칙을 추가.
  - `Patches/ProceduralGunfire.xml` M1 항목 → frame `cartridge`(`HDG_Cartridge_3006_M2Ball`), 총열 `barrelLengthInches 24`, `roundsPerMinute 600`. 패치 항목 삭제.
  - `Patches/PersonalMagazines.xml` M1 항목: 그래프 탄창 용량(8)·장전 시간으로 대체되는지 확인 후 삭제. 대체가 안 되는 값은 frame 필드로 옮기거나 남은 과제로 기록.
- **고정 탄창·en-bloc 클립**: 탄창 슬롯 `clip`을 `required`·비분리 파츠로 두고, 파츠 필드 `ejectsClipOnEmpty`(일반화 이름)를 추가한다. 마지막 탄 발사 → `GraphWeaponBoltHold`로 노리쇠·작동봉 후퇴 고정 → 빈 클립이 `GraphCasingFlight`로 위로 튐(클립 그림, 금속음).
- **애니메이션** `Animations/GraphAnims_M1Rifle.xml`(치수표의 이동량 사용):
  - 격발: 방아쇠 회전 → 공이치기 낙하 → 작동봉·노리쇠 후퇴·복귀, 탄피 배출, 클립 탄 1발 감소.
  - 손 장전: 작동봉 손잡이를 끝까지 당김 → 놓음.
  - 재장전(빈 상태에서): 노리쇠 후퇴 고정 상태 → 새 클립(8발)이 위에서 총몸 안으로 들어감 → 노리쇠 멈춤 풀림 → 작동봉·노리쇠 전진(약실 장전).
  - 클립 배출: 위 참고. 탄이 남은 클립을 손으로 빼는 동작은 범위 밖.
  - 모딩 창 검사 자세(`inspectPoses`): 방아쇠 뭉치 아래로 빼기, 작동봉 손잡이 당기기, 클립 보기. 분해 보기에서 숨은 파츠(스프링·종동봉·공이치기)가 보인다.
- 손·파지: 소총 파지 그대로. Show Me Your Hands 손 위치(`gripPoint`, `supportHand`)를 SVG에서 잰다. 장전 애니메이션 중 손(클립을 미는 엄지)은 Show Me Your Hands 장전 손 연출과 연결되는지 확인하고 안 되면 남은 과제로 기록.
- 텍스트: 구형 label `M1 Hartwell`·설명문을 총기 Def로 옮기고, 파츠 label/description 영어 + `Languages/Korean (한국어)/DefInjected/GraphWeaponPartDef/GraphParts_M1Rifle.xml`·`ThingDef/GraphWeapons_M1Rifle.xml`.
- 레시피·시나리오·생산 계약·M1D 개조 레시피 참조 확인(defName 유지).

**완료 기준**
- 규칙 §11 전부. 게임 검사 스크린샷: `window-m1-factory`, `window-m1-firing`, `window-m1-charge`, `window-m1-reload`(클립 들어가는 중), `window-m1-empty-clip`(배출), `window-m1-exploded`, 맵 `map-m1-held`, 저장/불러오기.
- 구형 값 대조표(질량·명중·쿨다운·사거리·연사), 5% 초과 차이 0.
- `HD_m1garand` 참조 0 → `Textures/Weapons/GreatWar/HD_m1garand.png` 삭제(M1D 그림은 유지).
- 커밋: "M1 Hartwell moves to the graph system: SVG parts, en-bloc clip reload and ejection, double tap from its role".

### Step 4. 그래프 권총 지원 (코드)

**목적**: P320에 필요한 권총 동작·파지를 그래프 코드에 일반 기능으로 넣는다. 그림·P320 Def는 아직 만들지 않는다.

**세부 구현**
- `GraphPartMotion.TiltingBarrel`: 운반체(슬라이드) 이동의 앞 구간 `tiltTravel` 동안 레이어가 함께 뒤로 가다가 `pivot` 중심으로 `tiltAngle`만큼 기운다. `GraphPartLayer`에 `tiltAngle`, `tiltTravel` 추가. `GraphWeaponAnimator`, `GraphWeaponWorldRenderer`, 모딩 창 미리보기, 외곽선 캐시 키에 반영.
- `GraphPartMotion.HoldLever`: 노리쇠(슬라이드) 후퇴 고정이 걸리면 `pivot` 중심으로 회전해 올라가는 레버(슬라이드 멈치). `GraphWeaponBoltHold` 상태를 읽는다. M1의 클립 래치 등 다른 총기에도 쓸 수 있게 이름을 일반화한다.
- 슬라이드는 `BoltCarrier` + frame `carrierTravel`, 마지막 탄 후 멈춤은 `GraphWeaponBoltHold`(새 모션 없음).
- `GraphSetup.xml`: 권총 파지 `HDG_Grip_PistolTwoHand`, `HDG_Grip_PistolOneHand`, 역할 `HDG_Role_Sidearm`(개머리판 없음, 총열 6인치 미만). 섀시+개머리판이면 기존 `HDG_Role_CloseQuarters`. 판정은 `GraphWeaponSetup`에 일반 규칙으로 추가.
- 맵 렌더링: 권총은 그래프 배율로 약 0.19셀이다. 들고 있을 때 위치가 소총 기준이면 frame 필드(`heldOffset`)로 보정.
- Show Me Your Hands: 두손 파지 손 위치가 권총 손잡이 한 점(`gripPoint`)으로 동작하는지 확인.
- 새 필드 기본값은 기존 동작과 같다(AR-15·M14·M1 변화 없음).

**완료 기준**
- 빌드, 기존 그래프 검사 통과 수 유지, 새 단위 검사: 틸팅 각도(이동 0, `tiltTravel`/2, 끝), 멈치 레버 각도(고정 전·후), 권총 파지 판정 3사례.
- 커밋: "Graph weapons learn pistol actions: tilting barrel, hold-open lever, pistol grips and the sidearm role".

### Step 5. P320 SVG 원본

**목적**: 구형 P320 세트를 바탕으로 `ArtSource/P320Vector/p320.svg`를 만든다. 512 기준 대략 그림에서 생긴 빈틈·어긋난 직선과 원근 흔적을 고치고, 작동부를 분리한다.

**세부 구현**
1. `dimensions.json`: 전장 20.3 cm, 슬라이드 길이·높이, 총열 4.7 in(3.9 in 변형은 Step 7), 보어 축 높이, 슬라이드 후퇴량, 총열 틸팅 각·피벗, 손잡이 모듈 각도, 탄창 길이(17/21/30), Flux 섀시·개머리판 치수, 피카티니 레일 슬롯 위치(24 px 간격), RMR·DPP 발자국, 9x19 탄 치수.
2. 뼈대·초안: `svg_scaffold.py P320`, `trace_regions.py`로 파츠별 구형 PNG 초안(512 캔버스 위치 그대로 k 배율로 겹침)과 `palette.json`.
3. 정합(규칙 §5): `BORE_Y`, `SLIDE_TOP_Y`, `SLIDE_REAR_X`, `FRAME_RAIL_Y`, `MAGWELL_AXIS`(기울기 포함). 슬라이드–손잡이 모듈 경계, 손잡이 모듈–탄창, 섀시–슬라이드, 섀시–개머리판 레일 경계를 공유 모서리로.
4. 직교 보정(규칙 §4): 총열 끝·나사 보호캡·SRD9·라이트 앞면을 수직 직선으로, 슬라이드 윗면·레일 윗면을 수평으로, 원통 부품 위아래 평행.
5. 분리 파츠:

| 파츠 | 방식 | 움직임 | 가려진 데까지 그릴 것 |
|---|---|---|---|
| `fcu` (루트, 격발 뭉치 금속 틀) | A | — | 손잡이 모듈에 가려진 부분(분해 보기) |
| `grip_module` P320/M17 | A | — | 슬라이드가 후퇴하면 드러나는 레일 윗면 |
| `chassis` Flux 검정·탄색 (UP/DOWN 하위 그룹) | A + B(팔레트) | — | 슬라이드 후퇴 구간 |
| `slide` P320/M17 (UP/DOWN 하위 그룹) | A + B(팔레트) | `BoltCarrier` | — |
| `barrel` 일반/나사 | A | `TiltingBarrel` | 슬라이드에 가려진 약실 덮개·하부 러그 전체(후퇴 시 배출구로 보임) |
| `recoil_spring` (스프링 + 가이드 봉) | C/D | `Spring` | 전체(슬라이드 아래로 일부 보임) |
| `slide_catch` (슬라이드 멈치) | C | `HoldLever` | — |
| `takedown_lever` | C | — | — |
| `trigger` | A | `Trigger` | 손잡이 모듈 안 부분 |
| `magazine` 17/21/30 + 탄 배열 | A + D | 재장전 시 빠짐·들어감 | 손잡이 모듈에 가려진 윗부분과 송탄 받침·탄 |
| 가늠자·가늠쇠, DPP 판, T2 마운트, PointSight T2 | A | — | — |
| X300·TLR-7 X·DBAL-PL | A | — | Step 7에서 공용화 |
| 나사 보호캡, SRD9, Flux 개머리판, 앞 예비 탄창 | A | 개머리판은 레일 위치 단계 이동 | — |
| Lumicon RMR | 제외 → R(그래프 RMR) | — | — |

6. 렌더·검사: `svg_extract.py` → `Textures/Weapons/ModularGraph/P320/`, `check_art.py P320`(끝 자세: 슬라이드 최대 후퇴·멈춤, 총열 최대 틸팅, 방아쇠 최대, 탄창 반쯤 빠짐).

**완료 기준**
- 규칙 §11의 1·2, 실측 대비 표(전장·슬라이드·총열 ±1%), 구형 대비 비교 이미지, 끝 자세 합성 이미지.
- 커밋: "P320 SVG source: orthographic redraw of the legacy set on measured datums, slide, tilting barrel, recoil spring and slide catch split".

### Step 6. P320 그래프 Def와 애니메이션

**목적**: P320을 그래프 총기로 바꾸고 격발·탄창 교체·슬라이드 멈춤 애니메이션을 연결한다. 구형 트리 Def·프리셋·패치를 정리한다.

**세부 구현**
- `ArtSource/P320Vector/build_defs.py` → `GraphParts_P320.xml`. 소켓 호환표:

| 소켓 | 주는 파츠 | 받는 파츠 |
|---|---|---|
| `p320_grip_module` | FCU(루트) | 손잡이 모듈 P320/M17, Flux 섀시(검정·탄색) |
| `p320_slide` / `p320_barrel` / `p320_trigger` / `p320_magwell` / `p320_recoil_spring` / `p320_slide_catch` | FCU | 슬라이드, 총열, 방아쇠, 탄창, 복좌 스프링, 슬라이드 멈치 |
| `p320_rear_sight` / `p320_front_sight` / `p320_optic_plate` | 슬라이드 | 가늠자, 가늠쇠, DPP 판 |
| `p320_muzzle_9mm` | 나사 총열 | 나사 보호캡, SRD9 |
| `flux_stock` (레일형, 이동 가능) | Flux 섀시 | Flux 개머리판 |
| `picatinny_*` (24 px, `railTrack`) | 손잡이 모듈 아래 레일, Flux 위·아래 레일 | 라이트·레이저·T2 마운트 |
| `flux_front_magazine` | Flux 섀시 | 앞 예비 탄창 |

  - 움직임 값은 `dimensions.json`에서: 슬라이드 `carrierTravel`, 총열 틸팅 각·피벗, 방아쇠 각, 멈치 레버 각. 구형 값(`-0.143`, 4°, -13°)은 비교만 하고 실측과 20% 넘게 다르면 실측을 쓰고 기록.
  - 수치 보존: Mass 0.95, Accuracy 0.82/0.76/0.5/0.25, Cooldown 0.35, 사거리 22, 500 RPM, 제작비 Steel 24 + 기계부품 3, 연구 `HelodHighAutomaticRifle`, 설비 Turning 3/Milling 3, 파츠별 `internalStats`·`statFactors`. `Patches/ModularWeapon_Balance.xml`·`PistolSharpshooterBalance.xml`의 P320 항목은 파츠/frame 값으로 옮긴 뒤 삭제.
  - 탄: 9x19 M882를 frame `ammunition`·`defaultAmmo`로, `cartridge`는 `HDG_Cartridge_9x19_M882`.
  - 앞 예비 탄창: 질량만 있는 외형 파츠(결정 3). 탄약 주머니 기능은 남은 과제.
- **애니메이션** `Animations/GraphAnims_P320.xml`: 격발(방아쇠 → 슬라이드 후퇴 + 총열 틸팅 → 복귀, 탄피 배출), 마지막 탄 후 슬라이드 멈춤(멈치 올라감), 탄창 교체(빈 탄창 빠짐 → 새 탄창 들어감 → 멈치 내림·슬라이드 전진), 손 장전(슬라이드 당김). 검사 자세: 슬라이드 당겨 약실 보기, 탄창 빼기.
- `GraphWeapons_P320.xml`: defName `HD_Gun_P320_Weapon` 유지, 기본 조립 = FullSize. Raider·Raider 소음 조립은 그래프의 조립 목록(PawnKind 생성에 쓰는 방식이 있으면 그것)으로 옮긴다.
- 삭제: `ModularWeapons_P320_Development.xml`, `ModularWeapons_P320Variants.xml`, `ModularWeapons_PistolAccessories.xml`의 P320 전용 항목, `ModularPresets/P320_*.xml`, 다른 구형 총기가 쓰지 않는 구형 P320·Flux·SRD9·권총 부속 텍스처, `ModularWeaponDebugActions.cs`의 P320 항목. 테스트(`StageK/PistolChecks.cs`, `AmmoPouch`, `ModularWeaponBalance`)의 구형 P320 검사는 그래프 검사로 바꾸거나 삭제.
- 텍스트: 구형 label/description을 파츠로 옮기고 한국어 DefInjected를 새 파일로 이동. 가상 이름 유지.

**완료 기준**
- 규칙 §11 전부. 게임 검사 스크린샷: `window-p320-factory`, `window-p320-raider`, `window-p320-firing`, `window-p320-slide-lock`, `window-p320-mag-change`, `window-p320-exploded`, 맵 `map-p320-held`, 저장/불러오기.
- 구형 대비 값 대조표(기본·Raider·Raider 소음 세 조립), 5% 초과 차이 0.
- `HD_ModularPart_.*P320`, `FluxRaider`, `HD_WeaponPreset_ModularP320` 참조 0.
- 커밋: "P320 moves to the graph system with slide, tilting barrel and magazine change animations; tree P320 parts, presets and patches removed".

### Step 7. P320 보완·추가 파츠

**목적**: 이관 후 필요한 파츠를 규칙 §8의 방식으로 만든다. 모든 그림은 `p320.svg` 안의 그룹이다.

**보완**

| 파츠 | 방식 | 만드는 법 |
|---|---|---|
| 반사식 조준경 RMR | R | M14의 `HDG_M14_Optic_RMR`를 공용으로 바꾸고(`shared` 또는 `rmr_footprint` 공통 소켓), DPP 판·RMR 낮은 마운트가 같은 발자국 소켓을 주게 한다 |
| 피카티니 라이트·레이저 | R + A | X300·TLR-7 X·DBAL-PL을 `shared=true` 레일 파츠(`screws`·`clamp`)로 바꿔 AR-15·M14 레일에도 달리게 한다(결정 4). 긴 소총 부속은 클램프 발자국(`clamp`)이 권총 레일 길이에 들어가지 않아 걸러진다 |
| 9 mm 탄·탄피 | R/D | 기존 9 mm 그림 재사용, 없으면 `make_fired_case.py` |

**추가**

| 파츠 | 방식 | 만드는 법 |
|---|---|---|
| M18 계열(탄색 3.9인치 슬라이드·총열, 탄색 컴팩트 손잡이 모듈) | B | SVG 그룹을 복제해 슬라이드·총열의 무늬 없는 구간(톱니 홈과 배출구 사이) x 범위 노드를 0.8 in(≈49 px)만큼 앞으로 당긴다. 앞뒤 끝·가늠쇠 홈은 보존. M17 팔레트로 치환. 손잡이 모듈은 아래 끝 구간을 같은 방식으로 줄인다 |
| 탄창 색 변형 | B | 팔레트 치환 |
| 탄창 연장 바닥판(+2) | B | 바닥판 하위 그룹의 아래 구간 노드 이동 |
| 보정기(컴펜세이터) | C | 나사 총열용 짧은 보정기. `muzzleDevice`를 AR-15 총구 장치와 같은 형식으로 설정 |
| Flux 탄색 개머리판 | B | 팔레트 치환 |

- 이름은 기존 방식의 가상 이름, 수치는 같은 계열 기존 파츠에서 질량·길이 차이만큼만 조정(새 밸런스 축 없음). 값 근거를 결과 기록에 표로.
- 각 파츠 manifest `method` 기록, 소켓 호환표 추가, `check_art.py`·`verify_graph.py` 통과.

**완료 기준**
- 빌드, 그래프 검사(`window-p320-compact`, `window-p320-rail-light`, `window-ar15-pistol-light`), 공용화로 AR-15·M14 기존 검사 결과 변화 없음.
- 커밋을 묶음별로 나눈다: ① 공용 RMR·레일 파츠, ② 컴팩트·색 변형·연장·보정기.

### Step 8 (선택). M1D와 다른 구형 총기 목록

- M1D: M1 Hartwell SVG에 조준경 마운트·조준경·소염기 그룹을 추가(방식 C, `HD_m1d.png`는 참고 레이어). `HD_Gun_M1D_Weapon` defName 유지, 기본 조립만 다른 frame 또는 같은 frame의 조립 변형.
- 후보 조사표: 구형 일반·트리 모듈 총기 전체의 그림 크기, 원본 `.kra` 유무, 원근 흔적 정도, 움직이는 파츠 수, 필요한 새 모션을 표로 만들어 이관 비용 순으로 정렬.

## 결정 사항 (2026-12-16)

1. ~~확대 상한 3.0배, 흐림 허용~~ → **SVG 전환으로 대체**(같은 날 사용자 지시): 수정·새 그림은 모두 SVG 원본에서 렌더한다. 구형 그림 확대(k)는 참고 레이어 배치에만 쓴다(규칙 §2-3, §3).
2. **클립 배출 연출은 Step 3에 포함.**
3. **P320 앞 예비 탄창은 외형만 먼저**: 탄약 주머니 기능 연결은 이 계획 밖의 별도 작업. Step 6 결과 기록의 남은 과제에 적는다.
4. **권총 레일 부속은 공용화**: Step 7. 공용화 뒤 AR-15·M14 기존 검사 결과가 바뀌지 않아야 한다.
5. **원근 오류·치수 불일치·직선 끊김을 이관 중에 고친다**(같은 날 사용자 지시): 규칙 §0·§4·§5, 검사는 `check_art.py`.
6. **M1 작동부 분리**(같은 날 사용자 지시): 노리쇠·작동봉·복좌 스프링·송탄 받침·클립·탄·방아쇠·공이치기를 분리해 장전 애니메이션을 연결한다(Step 2 표, Step 3 애니메이션).
7. SVG 원본 위치는 저장소 안 `ArtSource/<Family>Vector/`(AR-15 원본은 저장소 밖 `.texture`에 있지만, 이관 원본은 스크립트·치수표와 같이 관리하려고 저장소에 둔다). 다르게 원하면 Step 1 전에 바꾼다.
