# M3A3 Bradley BUSK III + Iron Fist — 두 모델 합치기

새로 모델링하지 않고 두 모델을 합쳤다. 바탕은 `ArtSource/M3A3Bradley`와 같은 War Thunder M3A3 OBJ다. 여기에 Broken Arrow M3 라인업(`.texture/ref/m3a2-m3a3-cfv-all-versions-broken-arrow/source/M3_CFV_Lineup.zip`)에서 잘라낸 킷만 붙였다.

| 새 그룹 | 가져온 곳 | 레이어 |
|---|---|---|
| `kit_busk_hull` | #7 Iron Fist `Brat2` 1번째(차체 BRAT 타일, 높인 전조등) | 차체 |
| `kit_busk_turret` | #7 Iron Fist `Brat2` 2번째(차장 관측장비 보호 링) | 포탑 |
| `kit_ironfist` | #7 Iron Fist `APS`(발사기·센서) | 포탑 |
| `kit_busk3_box` | #6 BUSK III `Box`(포탑 수납함·안테나 마스트) | 포탑 |

위장망 면(`US_M3BradleyNetCamo*` 재질)은 BUSK 장비가 아니므로 뺐다.

## 사용자 결정 (2026-11-14)

- 바탕은 WT M3A3로 하고 킷만 이식한다. M3A3의 높이 채색과 세부 예외를 그대로 재사용한다.
- 7번(BUSK III + Iron Fist)을 쓰고, 7번에 없는 6번의 포탑 수납함을 더한다.
- WT 전조등은 제거한다. 킷의 높인 전조등이 그 역할을 한다.
- WT 스커트와 측면 덧대는 유지한다. 라인업 BUSK 모델도 타일 밑에 스커트가 있다(`analysis/skirt_compare.png`).
- WT 채찍 안테나를 복구해 어두운 회색으로 칠한다. 6번 수납함의 마스트도 유지한다.

## 정렬 (`kit_alignment.json`, `align/`)

1. 라인업 #7 차체를 WT `@root`에 맞췄다. PCA로 방향을 잡고, 유사 변환 ICP(점의 70%만 사용)를 적용했다.
2. 바퀴 부분만으로 다시 맞췄다(배율 1.011, 바퀴 중앙값 오차 3.6 cm).
3. 랜드마크로 보정했다. 두 모델의 비율이 달라서, 바퀴에 맞추면 라인업 차체가 15 cm 앞, 10 cm 위, 4 cm 넓게 놓인다. 그래서 옆벽 기준 X 배율(0.975), 앞·뒤 평균 Y, 지붕 Z를 맞췄다.
4. 포탑 킷은 라인업 #7 포탑을 WT `bone_turret`에 따로 맞췄다(방향·배율·이동, 중앙값 6 cm).

`align/*.py`는 정렬에 쓴 기록용 스크립트다. 라인업 OBJ를 압축 해제한 경로를 받는다. 결과 행렬은 `kit_alignment.json`에 고정했다.

## 재생성

저장소 루트에서 실행한다. 합친 OBJ는 원본 두 자산의 파생물이라 저장소 밖(`.texture/derived/`)에 쓴다.

```powershell
python ArtSource/M3A3BradleyBUSK/merge_kit.py
python ArtSource/M3A3BradleyBUSK/configure_vehicle.py
python ArtSource/VehiclePipeline/pipeline.py build ArtSource/M3A3BradleyBUSK/vehicle.json
python ArtSource/VehiclePipeline/outline_review.py ArtSource/M3A3BradleyBUSK/vehicle.json
```

`merge_kit.py`가 출력한 SHA256이 바뀌면 `vehicle.json`의 `sources.obj.sha256`도 갱신한다. WT 면은 맨 앞에 그대로 복사되므로 M3A3의 seed 면 번호는 유효하다.

## 킷 채색 (2026-11-14 사용자 결정, `kit_parts.py` 분류 → `configure_vehicle.py` `KIT_COLOURS`)

| 분류 | 처리 |
|---|---|
| BRAT 타일 | 한 색 236(차체 장갑보다 한 단계 위), 벽 160. 게임에서 타일이 하나씩 터지므로 타일마다 면 방향 0.88배로 줄여 틈을 벌림(`shell_shrink`) |
| 장착 레일·띠 | 128(틈 사이로 보이는 어두운 바탕) |
| 킷 전조등 | M3A3 전조등 규칙(본체 한 단계 밝게, 렌즈는 광학창 192), 좌우 각각 파괴 레이어 |
| 포탑 BUSK 링 | TAN 높이 규칙, 유리창 32 |
| Iron Fist | 발사기 88(어두운 회색), 센서·받침은 TAN |
| 6번 수납함 | 바구니는 WT 바구니와 겹쳐 제외, 안테나 마스트 88 |

분류 확인 이미지: `analysis/kit_categories.png`. 전후 비교: `analysis/kit_colours_compare.png`.

## 게임용 레이어 구성 (2026-11-14 사용자 결정)

합친 모델 하나에서 모든 변형을 만든다. 기본 차체·포탑 레이어에는 킷 부품을 넣지 않고, 킷 부품은 전부 오버레이로 따로 렌더한다. 게임에서는 장착한 업그레이드에 따라 오버레이를 골라 그린다(`configure_vehicle.py` 상단 설명).

| 레이어 | 내용 | 쓰는 변형 |
|---|---|---|
| `leftHeadlight`, `rightHeadlight` | WT 전조등 | 기본형(BUSK 장착 시 숨김) |
| `skirts` (14 세그먼트) | WT 스커트 판(판 + 손잡이) | 항상. BUSK 세팅 1에서는 비반응 모듈 |
| `bratUpper` (66 세그먼트) | BRAT 위 두 줄 + 정면 | BUSK 세팅 1·2, 반응장갑 |
| `bratLower` (30 세그먼트) | BRAT 맨 아래 줄 | BUSK 세팅 2 |
| `buskHullKit`, `buskLeftHeadlight`, `buskRightHeadlight` | 레일·부속, 높인 전조등 | BUSK |
| `buskTurretKit` | 차장 보호 링, 6번 수납함 마스트 | BUSK |
| `ironFist`, `ironFistFront`, `ironFistRear` | 감지기·받침, 앞·뒤 발사기(VF 부품) | Iron Fist(따로 장착하는 업그레이드) |

- 세그먼트 레이어는 조각마다 혼자 렌더한다. 그래서 이웃 조각이 사라져도 옆면이 남는다.
- 방향·크기마다 `<view>__<key>_atlas.png`와 `.json`이 나온다.
- 타일 틈은 모델 그대로 둔다(축소 취소).

## 열린 상태 (`states/`, 저장소 제외)

`python ArtSource/VehiclePipeline/render_states.py ArtSource/M3A3BradleyBUSK/vehicle.json roof_open=ROOF_HATCH ramp_open=REAR_RAMP all_open=ROOF_HATCH,REAR_RAMP,TOW_DEPLOY`

| 리그 | 피벗 | 각도 | 근거 |
|---|---|---|---|
| `ROOF_HATCH`(후방 화물 해치) | (0, 2.5, 2.048), X | −100° | 예전 TextureExport 값 |
| `REAR_RAMP`(램프 + 인원 문) | (0, 2.64, 0.578), X | −100° | 예전 ReferenceFit 값 |
| `TOW_DEPLOY` | (0.818, −0.076, 2.727), Y | −90° | TOWDeploy 값. 고정 받침은 그대로 둠 |

- 전개된 TOW 발사기(`roll_05`)는 `posed_contrast`로 높낮이를 구분한다. 전개 자세에서 가장 높은 수평면은 한 단계 밝게, 경사면은 그대로, 나머지 면은 한 단계 어둡게 칠한다. 닫힌 상태에는 영향이 없다.

- 카메라 배율은 모든 상태에서 하나다. 각 차체 방향은 모든 상태를 합친 투영 범위의 중심에 맞춘다(`hull_view_targets`).
- 현재 배율은 1024px에 8.82 m다(예전 8.7 m).
- 확인 이미지: `analysis/states_and_layers.png`.

## 상태

- 킷 세부 채색 적용(위 표).
- 남은 것:
  - 포탑 링·수납함과 WT 부품의 간섭 검수
  - 게임 내 확인

## 게임 반영 (2026-11-14)

- 게임 차량 이름은 M2A4다(보병 6명). 원본 모델 폴더 이름(`M3A3Bradley*`)은 원본 WT M3A3 OBJ를 가리키므로 그대로 둔다.

- `python ArtSource/VehicleRuntime/package_bradley_kits.py --mod-root ../Helodrace-LobosArsenal`로 Arsenal의 `Textures/Vehicles/M2A4/Kits`, `M2A4Art.xml`, 모듈 목록을 다시 만든다.
- 다음으로 `Tools/Configure-BradleyComponents.py`를 실행한다.
- 업그레이드는 `BUSK1`·`BUSK2`(서로 배타)와 `IRONFIST`다.
- 게임 내 검사: `Tools/Run-Game17Checks.ps1 -Case BradleyKits`(pwsh)로 32개 통과. 화면은 `analysis/ingame_variants.png`.
