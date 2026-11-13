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

## BRAT 타일 개별 파괴 (`bratTiles`, 세그먼트 레이어)

- 타일 셸 중 경계상자가 1 cm 넘게 서로 파고드는 것을 한 타일로 묶었다(`kit_parts.tiles`). 결과는 96개로 BRAT 구성과 같다.
- 타일마다 부품 하나(`g0111_brat_001`~`096`, 왼쪽·오른쪽·앞 순서)로 만들고, 전부를 파괴 레이어 `bratTiles`(`segments: true`) 하나에 넣었다.
- 빌드는 타일마다 **혼자** 렌더한다. 다른 타일은 숨기고 차체는 holdout으로 둔다. 그래서 이웃 타일이 사라져도 그 옆면이 남아 있다.
- 방향·크기마다 `<view>__bratTiles_atlas.png`와 `.json`을 만든다. json에는 타일 번호, 부품, 아틀라스 영역, 레이어 캔버스 위 좌상단 위치, 깊이가 들어간다.
- 게임에서는 차체 레이어 위에 살아 있는 타일만 **깊이가 큰 것(먼 것)부터** 그린다. 터진 타일은 그리지 않는다.
- 각 방향에서 차체에 완전히 가려진 타일은 그 방향 아틀라스에 없다(동쪽 81개).
- 확인 이미지: `analysis/brat_tiles_removed_check.png`(위: 전체, 아래: 4번째마다 제거).
- 게임 쪽 아틀라스 그리기 코드는 아직 없다.

## 상태

- 킷 세부 채색 적용(위 표).
- 남은 것:
  - 게임 쪽 `bratTiles` 아틀라스 그리기·파괴 처리 코드
  - 포탑 링·수납함과 WT 부품의 간섭 검수
  - 게임 내 확인
