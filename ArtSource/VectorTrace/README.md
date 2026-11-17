# VectorTrace — 3D 모델을 평면 벡터 스프라이트로 따라 그리기

기존 MH-60 텍스처(`.texture/HD_MH60M.kra`)를 만든 손 트레이싱을 **측정**하고, 같은 규칙으로 다른 3D 모델을 **자동으로** 같은 스타일로 만드는 공통 도구다. 정답 쌍은 UH-60M 로우폴리 모델(입력)과 손으로 그린 .kra 벡터(출력)다.

두 가지 경로가 있다. 사용자 결정(2026-11-17): 벡터화는 필수가 아니다. 3D 모델 자체를 에미션으로 칠하고 단순화하는 경로를 기본으로 쓴다.

- **3D 경로 (`paint_model.py`, 기본)**: 모델의 면 묶음마다 규칙대로 고정 에미션 색을 주고 렌더한다. 색이 모델에 붙어 있어 문·로터 같은 분리 레이어와 다른 프레임에서도 같은 색이 유지된다.
- **2D 경로 (`trace.py`)**: 렌더 패스를 화면 공간에서 잘라 평면 SVG/PNG로 만든다. 텍스처 안에만 있는 패널 선까지 딸 수 있어 경계 점수가 조금 높지만, 한 시점 이미지다.

## 흐름

```powershell
# 1. 카메라 맞춤 (정답 .kra가 있을 때만): 실루엣 렌더 → 닮음변환 탐색
& blender -b <model.blend> --python-exit-code 1 --python ArtSource/VectorTrace/render_passes.py -- <job.json> <abs out>/masks masks
python ArtSource/VectorTrace/fit_camera.py <job.json> <out>/masks
# 2. 분석 패스: 면 ID·법선·알베도(float), 원본 조명 렌더, 면 표
& blender -b <model.blend> --python-exit-code 1 --python ArtSource/VectorTrace/render_passes.py -- <job.json> <abs out>/passes passes
# 3. 손 트레이싱 측정 (정답이 있을 때)
python ArtSource/VectorTrace/measure.py <job.json> <out>/passes ArtSource/VectorTrace/analysis/<name>
# 4a. 3D 경로: 면 묶음 에미션 채색 → paint.png(AA) / paint_flat.png(채점용) / painted.blend
& blender -b <model.blend> --python-exit-code 1 --python ArtSource/VectorTrace/paint_model.py -- <job.json> <abs out>/paint
python ArtSource/VectorTrace/validate.py <job.json> - <out>/paint --image <out>/paint/paint_flat.png --display <out>/paint/paint.png
python ArtSource/VectorTrace/tune_paint.py <job.json> <out>/tune_paint      # 정답이 있을 때 매개변수 맞춤
# 4b. 2D 경로: 화면 공간 트레이싱 → trace.svg / trace.png
python ArtSource/VectorTrace/trace.py <job.json> <out>/passes <out>/trace
python ArtSource/VectorTrace/validate.py <job.json> <out>/passes <out>/trace [--tune]
```

Blender 경로는 절대 경로로 준다. 상대 경로는 Blender 작업 폴더 기준으로 풀린다. 중간 산출물은 저장소 `.temp/VectorTrace/`(무시 폴더)에 둔다.

| 파일 | 역할 |
|---|---|
| `kra_vectors.py` | .kra 모양 레이어(SVG) 읽기, 모양별 라벨 래스터화 |
| `render_passes.py` | Blender: 모디파이어 적용 사본으로 면 ID / 법선 / 알베도 / 조명 렌더, 실루엣 |
| `fit_camera.py` | 정답 실루엣에 맞는 앙각·배율·중심 |
| `measure.py` | 손 트레이싱의 경계·단순화·색·생략 측정 |
| `rules.py` | 측정한 색 규칙(두 경로 공용): 도장 알베도, 지붕 높이, 높이→TAN, 이웃 대비 |
| `paint_model.py` | 3D 경로: 면 묶음 → 에미션 색 → (선택) 평면 단순화 → 렌더 |
| `tune_paint.py` | 3D 경로 매개변수 격자 탐색 |
| `trace.py` | 2D 경로 |
| `validate.py` | 정답 대비 점수, 매개변수 격자 탐색 |
| `jobs/*.json` | 모델·카메라·정답·트레이싱 설정 |
| `analysis/<name>/` | 측정 결과(`measure.json`, `boundaries.png`) |

## 측정한 손 트레이싱 규칙 (UH-60M → HD_MH60M, 2026-11-17)

정답 카메라: 우현이 카메라 쪽, 기수 동쪽, 직교, **앙각 54°**, 1024 캔버스에 50.3 px/m(실루엣 IoU 0.978).

**경계 — 무엇을 선으로 땄나** (안쪽 경계, 1024 기준 1px 허용)
- 모델 꺾임(≥20°) 또는 텍스처 경계(알베도 명도 차 >16)에 놓인 선이 75%, 작가가 따로 넣은 선이 25%(객실 옆 루버 줄무늬, 작은 표식 사각형).
- 꺾임 각도별로 실제로 딴 비율: 45° 이상 70–80%, 20–45° 약 42%, 20° 미만 약 25%. 큰 꺾임은 거의 다 따고, 완만한 곡면 분할은 대부분 무시했다.
- 선 위치 오차 중앙값 0.5px, 90% 5px.

**단순화**
- 동체 레이어 85개 모양, 모양당 노드 중앙값 4(사각·타원 위주), 최대 20.
- 가장 작은 모양 2.5–8px²(어두운 점·표식). 손잡이·작은 표식·글자·리벳은 생략.

**색**
- 유리/검정: 알베도가 거의 0인 곳(중앙값 2).
- 회색 흡기·덮개 판과 검은 통풍구: 텍스처가 도장보다 **어두운** 곳(알베도 18–21, 도장 36). 밝은 금속 부품(착륙장치)은 연회색.
- TAN의 밝기를 가장 잘 설명하는 것은 **높이**(순위 상관 0.60). 면 방향(0.12)과 조명 렌더 밝기(0.08)는 거의 무관하다.
- 높이만으로 단조 계단을 맞추면 평균 오차 5.2 명도(기준 6.7). 지붕 높이(2.86 m) 대비 0.45 미만 ≈ 96–103, 0.45–0.65 ≈ 103, 0.65–0.82 ≈ 111, 0.82–1.0 ≈ 118, 지붕 위 ≈ 125–127.
- 맞닿은 패널은 같은 높이대여도 서로 다른 TAN을 써서 패널 경계를 보이게 했다(19가지 TAN 사용).

## 자동 규칙 (`rules.py`, 두 경로 공용)

1. **도장 알베도** = 카메라에 보이는 면적 가중 알베도 명도의 최빈값(UH-60M: 36.5).
2. **지붕 높이** = 보이는 위향 면(법선 z > 0.9) 높이의 면적 가중 80% 지점(UH-60M: 2.85 m). 큰 평판 하나(수평 안정판)에 끌리지 않게 최빈값 대신 분위수를 쓴다.
3. **분류**: 알베도 < `glass_below`(8) → 유리 `#1c1c1c`. 도장보다 `paint_tolerance` 넘게 어두우면 회색 판 `#5e5e5e`, `light_tolerance` 넘게 밝으면 연회색 `#7f7f7f`. 나머지는 TAN.
4. **TAN 밝기**: 높이/지붕 비율 → `tone_by_roof` 계단표(0.45 미만 96, 0.45–0.65 103, 0.65–0.82 111, 0.82–1.0 118, 1.0–1.045 119–125, 그 위 127). 손 트레이싱의 TAN 19색에 맞춘다.
5. **이웃 대비**: 맞닿은 TAN 묶음의 명도 차가 `min_contrast`(3) 미만이면 작은 쪽을 한 단계 옮긴다.

### 3D 경로 (`paint_model.py`)

- 면 묶음: 꺾임이 `crease_deg` 미만이고 알베도 차가 `texture_step` 이하인 이웃 면을 잇는다.
- `min_area_px`(1024 캔버스 px², 카메라 배율로 m²로 환산)보다 작은 묶음은 가장 긴 변을 공유하는 이웃에 합친다.
- 높이·알베도는 묶음의 면적 가중 중앙값. 도장·지붕 판단에는 보이는 면만 쓴다(면 중심에서 카메라 쪽으로 광선, 다른 원본 오브젝트는 숨김).
- `simplify_deg` > 0이면 같은 색 안에서 평면 병합(Decimate DISSOLVE, delimit MATERIAL). 형상 단순화가 색 경계를 바꾸지 않는다.

### 2D 경로 (`trace.py`)

- 픽셀을 꺾임 ≥ `crease_deg`, 알베도 차 > `texture_step`에서 자르고, `min_area_px`·`min_width_px` 미만 영역은 이웃에 합친다.
- 윤곽선 → Douglas-Peucker(`simplify_px`) → `trace.svg` + 같은 래스터라이저의 `trace.png`.

## 정답 대비 점수 (UH-60M → HD_MH60M, 1024 캔버스, 경계 허용 1px)

| 경로 | 설정 | 실루엣 IoU | 경계 정밀도 | 경계 재현율 | 경계 F1 | 명도 오차 | 색 분류 일치 |
|---|---|---|---|---|---|---|---|
| 3D (기본) | crease 15°, texture 10, area 60, 도장 허용 10, 평면 병합 5° | 0.978 | 0.63 | 0.60 | 0.61 | 10.7 | 0.84 |
| 2D | crease 20°, texture 8, area 30 | 0.969 | 0.71 | 0.79 | 0.75 | 10.5 | 0.85 |

3D 경로는 4,926면 → 745개 면 묶음, 평면 병합 5°로 3,453면(−30%)이 되며 렌더 차이는 0.04% 픽셀이다. 3D 경로의 경계 재현율이 낮은 이유는 텍스처 안에만 그려진 패널 선(면 하나 안의 경계)을 면 단위 색으로는 나눌 수 없기 때문이다. 3D 경로 매개변수 탐색 81회 중 경계 F1 최고(0.615)는 색 분류 일치가 0.80으로 떨어져, 일치 0.84를 유지하는 근접 설정을 골랐다(`jobs/uh60m.json`의 `paint_tuning`, `paint_choice`).

비교 이미지: `analysis/uh60m/review_3d_paint.png`, `review_2d_trace.png`. 측정 원자료: `analysis/uh60m/measure.json`, `boundaries.png`.

손 트레이싱과의 남은 차이: 작가가 직접 넣은 선(객실 옆 루버 줄무늬, 표식 사각형)은 모델·텍스처에 근거가 없어 재현되지 않는다(측정상 안쪽 경계의 25%).
