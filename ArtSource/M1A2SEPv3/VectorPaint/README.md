# M1A2 SEPv3 — VectorTrace 채색 시험본 (2026-11-19)

사용자 요청: VectorTrace(MH-60 손 트레이싱에서 잰 투영 채색 규칙)로 M1A2 SEPv3를 칠하고, 예외 부품은 기존 규칙을 따른다. 승인된 `../output`은 그대로 두고 이 폴더에 따로 만든다. 승인 전 시험본이다.

```powershell
python ArtSource/M1A2SEPv3/VectorPaint/make_variant.py
python ArtSource/VehiclePipeline/pipeline.py build ArtSource/M1A2SEPv3/VectorPaint/vehicle.json
```

`make_variant.py`가 `../vehicle.json`(부품·예외·리그·CROWS 그대로)과 `../style.json`을 복사하고 style에 `vector_paint`를 더한다. `vehicle.json`·`style.json`은 생성물이다.

## 규칙 (`VehiclePipeline/blender_build.py` `vector_values`, `VectorTrace/rules.py` 공용)

도장 부품(역할 paint·hatch·equipment)만 대상이다. 2차 요청(같은 날)으로 차체(`hull`)와 포탑(`turret`·`barrel`·`loader_mg`)을 따로 칠한다(`vector_paint.groups`): 그룹마다 지붕 높이·면 묶음 이웃·하늘 가림을 따로 계산한다.

1. **면 묶음**: 한 부품 안에서 꺾임 15° 미만으로 이어진 면을 묶는다. 0.0237 m²(VectorTrace 1024 캔버스 60 px², 50.3 px/m) 미만 묶음은 같은 부품에서 가장 긴 변을 공유하는 이웃에 합친다. 122,580면 → 4,215묶음.
2. **지붕 높이**: 그룹 안에서 위를 향하고(법선 z > 0.9) 하늘이 보이는 면의 면적 가중 80% 높이. 결과 차체 1.744 m, 포탑 2.476 m. (1차: 차량 전체 2.44 m라 차체 데크가 지붕의 0.7배로 어두웠다.)
3. **TAN 단계**: 묶음 높이(면적 가중 중앙값)/지붕 비율 → `tone_by_roof` 계단, 맞닿은 묶음 쪽으로 당기기(harmonise 0.5, 8회, 공유 변 길이 가중, 부품 사이도 이어짐), 위·아래보다 모두 밝거나 어두운 띠 없애기, 손 트레이싱 TAN 19색에 맞춤. 면 방향은 쓰지 않는다(손 트레이싱 측정: 방향 상관 0.12).
4. **표시 명도**: 2차 요청(명도를 넓게)으로 손 트레이싱 TAN 19색의 명도(약 93–131)를 `value_range` 112–240에 선형으로 펼친다. 순서·단계는 같고 간격만 약 3.4배다. 지붕 단계는 194. 결과 차체 119–213, 포탑 143–219(1차: ×216/118.9로 174–230). 색조는 기존 `tint`와 `paint_rgb`를 쓴다.

텍스처가 없어 VectorTrace의 알베도 분류(유리·회색 데칼)는 쓰지 않는다. 그 역할은 아래 예외 부품이 한다.

## 기존 규칙을 유지한 예외 부품

- 비도색 역할: 고무(바퀴, 매끈한 보간 포함) 40, 궤도 40, 금속 72, 광학 32, 홈 48.
- 하이라이트 예외(`accent`, 인양·고정 고리, 등화 하우징, 연막탄 발사기): 240/측면 192. 바탕이 VectorTrace로 밝아져 일부(2차 12개)는 바탕 최고값보다 한 단계(24) 미만 밝다. 빌드는 실패시키지 않고 `report.json`의 `vector_paint.accent_gap_warnings`에 남긴다.
- 그릴 무늬(`grille`) 11개, CROWS(기존 자산 재도색).
- 2차 요청으로 선을 넣지 않는다: 부품 경계선(`boundary_lines.enabled: false`)을 끄고, 검은 윤곽선 검수(`outline_review.py`)를 돌리지 않는다. 게임 패키징(`package_game.py`)은 윤곽선을 굽으므로 이 시험본에는 쓰지 않았다.
- 접촉 그래프 검사는 높이 채색처럼 쓰지 않는다(밝기가 높이와 이웃 묶음으로 정해진다).

주포(`g0035`, 기존 매끈한 원통 보간)와 작은 도장 장식 2개의 매끈한 보간은 도장면이라 VectorTrace 단색 묶음으로 바뀌었다.

## 검수

- `compare.png`: 왼쪽 기존, 오른쪽 이 시험본(1024 EAST 합성, 앞·뒤 등각, 선 없음).
- 손 트레이싱 정답이 없는 차량이라 점수 없이 눈으로만 비교했다. 게임 패키징(`package_game.py`)과 게임 안 확인은 하지 않았다.

눈에 띄는 차이: 차체 측면(143)·하부(119)와 데크(176–190), 포탑 지붕(190)과 해치·큐폴라(213–219)는 갈린다. 면 방향을 쓰지 않고 이웃 맞춤(harmonise 0.5)이 맞닿은 묶음을 같은 단계로 당겨서, 포탑 정면 경사판·측면은 여전히 지붕과 같은 단계가 많다. 같은 높이대의 맞닿은 판을 더 가르려면 이웃 맞춤을 약하게 하거나 손 트레이싱의 `min_contrast`(맞닿은 판 다른 TAN)를 켜는 것이 다음 후보다.

빌더 회귀: HEAD와 현재 `blender_build.py`로 기존 `../vehicle.json`을 따로 빌드해 184개 부품의 명도 보고가 모두 같음을 확인했다(`vector_paint` 없는 스타일은 결과가 같다).
