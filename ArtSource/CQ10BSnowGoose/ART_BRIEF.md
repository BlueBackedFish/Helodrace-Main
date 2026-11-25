# 차량 아트 작업 기록 — MMIST CQ-10B SnowGoose ("Bravo")

## 자료와 목표

- 요청 형식: CQ-10B. 패러포일을 쓰는 CQ-10A와 달리 무동력 오토자이로 로터로 양력을 얻는 자력 이륙형이다.
- 원본 3D/청사진: **없음**. 2026-11-25 검색에서 공개 3D 모델·3면도를 찾지 못해 `build_model.py`로 직접 모델링했다(원본 면 없음).
- 참고 자료(저장소에 복사하지 않음):
  - MMIST CQ10B 제품 페이지(2017 아카이브): https://web.archive.org/web/20170719084527/http://www.mmist.ca/pg_ProductsSnowGooseAircraftCQ10B.php — CQ-10B 실물 사진 2장(정면 3/4). 마스트·로터 헤드·후방 지지대·프로펠러 가드 링·스키드 다리 배치의 근거.
  - Wikimedia Commons `MMIST CQ-10A Snow Goose '11' (26773697244).jpg` — CQ-10A 박물관 기체 측면 하부. 동체 단면, 측면 화물칸 문 3개(양쪽 6개), 스키드·완충기 배치의 근거.
  - Wikimedia Commons `CQ-10 SnowGoose.jpg` — HMMWV 위의 CQ-10A, 화물칸 구조.
  - Wikipedia / designation-systems.net: 길이 2.9 m, Rotax 914 추진식, 화물칸 6개.
- 좌표: 앞 −Y, 위 +Z, 왼쪽 +X, m, 지면 z = 0.
- 게임 drawSize / 출력 해상도: 미확인(이번 작업은 3D 모델까지).

## 치수

| 항목 | 값 | 근거 |
|---|---|---|
| 전장(기수~방향타 뒷전) | 2.97 m | 공개 2.9 m |
| 동체 길이 / 폭 / 높이 | 2.50 / 0.78 / 0.80 m | 사진 비율 추정 |
| 동체 하면 높이 | 0.62 m | B형 사진의 스키드 높이 추정 |
| 로터 허브 높이 | 2.40 m | 사진 비율(마스트 ≈ 동체 높이) 추정 |
| 로터 지름 | 7.6 m, 3엽 | 3엽은 사용자 확인(2026-11-25). 지름은 **추정**(공개 값 없음, 같은 무게급 오토자이로 기준) |
| 프로펠러 | 지름 1.16 m, 3엽 추진식 | 지름 **추정**, 사진에서 3엽 확인 |
| 가드 링 지름 | 1.32 m | 사진 비율 추정 |
| 스키드 간격 | 1.60 m | 정면 사진 비율 추정 |

## 부품(오브젝트)

| 오브젝트 | 내용 | 채색 | 피벗 |
|---|---|---|---|
| Fuselage | 동체 로프트, 측면 화물칸 문 6, 지붕 점검판 2, 방향타 | 도장(높이별 TAN) | 원점 |
| RotorMast | 유선형 마스트, 로터 베어링 하우징 | 도장(높이별 TAN) | 원점 |
| Fittings | 화물칸 레일·손잡이, 지붕 레일, 마스트 지지대, 냉각 흡입구, 배기관 | `#7f7f7f` / `#353535` | 원점 |
| Sensor | 기수 센서창, 등 2 | 유리 `#1c1c1c` | 원점 |
| Rotor | 허브, 3엽 블레이드 | 블레이드 `#3b3b3b`, 끝 표식 `#a98718`, 허브 `#747474` | 로터 허브 (0, 0.02, 2.40) — Z축 |
| PropGuard | 가드 링, 지지대 3, 방향타 힌지 기둥 | `#7f7f7f` | 원점 |
| Propeller | 스피너, 축, 3엽 블레이드 | `#3b3b3b` | 프로펠러 허브 (0, 1.34, 1.05) — Y축 |
| LandingGear | 스키드 2, 다리 4, 완충기, 보강대, 하부 가로대 | `#7f7f7f` / 완충기 `#353535` | 원점 |

## 채색 (2026-11-25 사용자 요청: 다른 모델과 어울리게)

MQ-1·RQ-11과 같은 VectorTrace 3D 경로(`ArtSource/VectorTrace/jobs/cq10b.json`)로 칠했다. 텍스처가 없어 데칼은 끄고, 고정색 장비는 모델에서 별도 오브젝트로 나눠 `object_colours` 사다리로 칠했다(모델 기본색 명도: 도장 209, 금속 218, 어두운 부품 80, 유리 49, 블레이드 89, 끝 표식 140).

- 도장: 높이/지붕 비율 → TAN 계단, 이웃 맞춤. 지붕 높이 1.42 m(동체 지붕)로 고정했다. 80% 분위 규칙이면 로터(2.4 m)가 지붕이 되어 동체 전체가 어두워진다. 도장 알베도도 209로 고정했다. 보이는 면적 최빈값이 검은 로터 블레이드(89.5)를 골라 동체가 연회색으로 분류됐다(`paint_model.py`에 `paint_albedo` 고정 키 추가).
- 장비 색은 UH-60M 손 트레이싱·MQ-1·RQ-11과 같은 값: 로터 블레이드·프로펠러 `#3b3b3b`, 블레이드 끝 표식 `#a98718`, 금속 지지대·스키드 `#7f7f7f`, 어두운 부품 `#353535`, 유리 `#1c1c1c`.
- 기본 프리셋 `bluegrey`(도장 단계 명도 +55, R −5 / B +6, MQ-1·RQ-11과 같은 설정). 다른 프리셋: `tan`, `grey`, `debug`(`palettes.json`).
- 실제 사진의 로터 블레이드는 밝은 회색이지만 다른 기체와 맞춰 어두운 회색으로 칠했다.
- 카메라: 앙각 54°, 우현이 카메라 쪽, 기수 동쪽. 게임 내 크기가 정해지지 않아 7.6 m 로터에 맞췄다(1024 기준 125 px/m).
- 결과: 1,702면, `output/sheet_bluegrey.png`(시점·상면·앞뒤 등각).

## 미확인·남은 일

- 로터·프로펠러 지름, 마스트 위치(기체 중앙으로 둠), 방향타 형태는 사진 각도만으로 정했다. 측면/상면 사진이 생기면 다시 맞춘다.
- B형 기수는 사진상 평평한 센서 면이라 A형의 둥근 기수와 다르게 만들었다.
- 게임 스프라이트(크기별 출력·로터 블러 레이어)·256/512 크기 검수·게임 내 확인은 미실시.

## 재생성

```powershell
$B='C:/Program Files/Blender Foundation/Blender 5.1/blender.exe'; $T='C:/Users/human/Documents/GitHub/Helodrace-Main/.temp/VectorTrace/cq10b'; $V='C:/Users/human/Documents/GitHub/Helodrace-Main/ArtSource/CQ10BSnowGoose'
& $B -b --python-exit-code 1 --python ArtSource/CQ10BSnowGoose/build_model.py
python ArtSource/CQ10BSnowGoose/sheet.py
& $B -b ArtSource/CQ10BSnowGoose/model/cq10b_source.blend --python-exit-code 1 --python ArtSource/VectorTrace/paint_model.py -- ArtSource/VectorTrace/jobs/cq10b.json "$T/paint"
& $B -b "$T/paint/painted.blend" --python-exit-code 1 --python ArtSource/VectorTrace/role_materials.py -- $V
& $B -b ArtSource/CQ10BSnowGoose/output/cq10b.blend --python-exit-code 1 --python ArtSource/VectorTrace/role_previews.py -- $V
```

- `model/`: 형상 원본(`cq10b_source.blend`, `.glb`, Workbench 형상 확인 `views/`, `review_sheet.png`).
- `output/`: 칠한 모델 `cq10b.blend`(역할 머티리얼, 로터·프로펠러 피벗 Empty), 프리셋별 미리보기·비교판, `model_validation.json`.

## 게임 스프라이트 (2026-11-25, 3방향)

- `render_directions.py`: 칠한 모델(`output/cq10b.blend`, `bluegrey`)을 MH-60M과 같은 앙각 54°, 1.3545 m/칸으로 동·북·남 세 방향 렌더한다(서쪽은 게임에서 동쪽 반전). 6.5칸 캔버스(1109px)의 중심은 모델 점 (0, 0.02, 2.0)이다. 방향마다 로터를 뺀 기체 한 장과, 로터만(기체는 홀드아웃) 허브 둘레로 1°씩 120°를 돌린 120장을 낸다.
  - 로터 회전축: `.blend`의 `CTRL_rotor` Empty는 `role_materials.py`가 로터 바운딩 박스 중심에 둔 것이라 3엽 로터에서는 허브(0, 0.02, 2.40)에서 벗어나 있다. 렌더 스크립트가 허브에 새 Empty를 만들어 돌린다(`.blend`는 저장하지 않음).
- `publish_directions.py`: 12px 외곽선, 도는 로터 4프레임(30° 간격, 25° 꼬리, MH-60M 손 그림에 맞춘 `rotor_blur.py` 값), 위에서 본 그림자 두 장(`game_sprites.json` + `VectorTrace/top_sprite_render.py`의 `output/game_raw`에서), 아이콘, 검수판 `output/directions_review.png`.
- 게임 동작은 `Docs/CQ10B_SnowGoose.md`.

```powershell
& $B -b ArtSource/CQ10BSnowGoose/output/cq10b.blend --python-exit-code 1 --python ArtSource/VectorTrace/top_sprite_render.py -- $V
& $B -b ArtSource/CQ10BSnowGoose/output/cq10b.blend --python-exit-code 1 --python ArtSource/CQ10BSnowGoose/render_directions.py
python ArtSource/CQ10BSnowGoose/publish_directions.py
```
