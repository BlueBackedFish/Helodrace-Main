# 차량 아트 작업 기록 — RQ-11 Raven

MQ-1(`ArtSource/MQ1Predator`)과 같은 **VectorTrace 3D 경로**로 만들었다. 작업 설정은 `ArtSource/VectorTrace/jobs/rq11.json`, 역할 머티리얼·팔레트·미리보기는 VectorTrace 공용 도구(`role_materials.py`, `role_palette.py`, `role_previews.py`)를 쓴다.

## 1. 원본

- 다운로드 `rq-11-raven-uav-real-time-low-poly-asset.zip`(SHA256 `fc82009d…ee9c`) → `.texture/ref/rq-11-raven-uav/`(저장소 밖 참고 폴더).
- 실시간용 로우폴리 FBX 1개(28개 메시, 3,508면)와 머티리얼별 PBR 텍스처. FBX에는 이미지 연결이 없어 `prepare_blend.py`가 머티리얼 이름으로 `textures/RQ-11_UAV_Raven_Drone_<머티리얼>_Base*`를 붙인다.
- FBX 단위 cm(루트 배율 0.01), 기수 −Y, 위 +Z. VectorTrace/UH-60M 좌표와 방향이 같다.
- **비율 차이와 형상 수정** (2026-11-19 사용자 요청): 원본은 길이/폭 1.15인데 실기 RQ-11B는 약 0.66(폭 1.37 m, 길이 0.91 m)이다. 폭으로 배율을 맞추면(×6.27) 길이가 1.57 m가 되어, 길이 방향만 구간별로 줄였다(`style.json` `reshape`). 폭·높이는 그대로다.

  | 기준점(기수에서) | 원래 | 수정 |
  |---|---|---|
  | 주날개 앞전 | 0.324 m | 0.27 m |
  | 주날개 뒷전 | 0.581 m | 0.48 m (시위 0.26 → 0.21 m, 가로세로비 5.3 → 6.5) |
  | 꼬리날개 앞전 | 1.189 m | 0.68 m (꼬리 붐이 대부분 줄어듦, ×0.33) |
  | 꼬리 끝 | 1.568 m | 0.91 m (꼬리면 ×0.61) |

  카메라 볼과 프로펠러는 찌그러지지 않게 중심 위치만 옮겼다. 비교: `output/review_reshape.png`.

## 2. 부품·로우폴리 (`prepare_blend.py`, `style.json`)

| 오브젝트 | 원본 메시 | 면 |
|---|---|---|
| Airframe | 동체, 배, 수직꼬리, 수평꼬리, 기수 덮개 | 1,424 → 약 660 |
| Wings | 주날개 | 74 → 34 |
| Fittings | 꼬리 힌지·서보, 날개 볼트, 옆 통풍구 | 1,046 → 419 |
| Sensor | 기수 카메라 볼, 지지대, 렌즈 | 632 → 213 |
| Propeller | 허브, 날개 | 332 → 162 |

도장 텍스처 4개(DroneMainBody, WingPieces, Belly, HeadPiece)는 각각의 도장 최빈 밝기를 UH-60M 기준 36.5로 맞췄다(70.5 / 139.5 / 144.5 / 95.5).

## 3. 칠하기 (`jobs/rq11.json`)

- 카메라: 다른 항공기와 같은 앙각 54°, 우현이 카메라 쪽, 기수 동쪽. 게임 내 크기가 정해지지 않아 폭 1.37 m에 맞춰 잡았다(1024 기준 539 px/m, 중심은 수정한 0.91 m 길이의 가운데).
- 기본 규칙 그대로: 꺾임 15° / 텍스처 차 10 / 최소 묶음 60px², 지붕 높이(0.356 m) 대비 TAN, 이웃 맞춤, 데칼 9개 영역, 좌우 대칭(허용 오차를 기체 크기에 맞춰 4 mm), 같은 색 안 평면 병합 5°. 최종 1,608면.
- 장비 사다리: 
  - 센서 볼: MQ-1·MH-60M FLIR과 같은 회색 몸체 `#5e5e5e`/`#6d6d6d`, 렌즈 `#1c1c1c`
  - 프로펠러: `#3b3b3b`
  - 힌지·볼트: `#353535` / `#7f7f7f`

## 4. 색 (2026-11-19 사용자 결정: 채도 거의 없는 밝은 청회색)

기본 프리셋 `bluegrey`: 도장 단계(`paint_*`)마다 TAN 명도 +55, R −5 / B +6. 단계 사이 명도 차이는 VectorTrace 결과 그대로다. 고정 회색(데칼·센서·힌지·프로펠러)은 바꾸지 않았다. 다른 프리셋: `tan`(VectorTrace 그대로), `grey`, `debug`.

센서 볼과 힌지의 색이 VectorTrace 고정 회색과 같은 값이라 `decal_grey`, `decal_light`, `vent`, `light_grey` 머티리얼을 함께 쓴다.

## 5. 재생성

```powershell
$B='C:/Program Files/Blender Foundation/Blender 5.1/blender.exe'; $O='C:/Users/human/Documents/GitHub/Helodrace-Main/.temp/VectorTrace/rq11'; $J='ArtSource/VectorTrace/jobs/rq11.json'; $V='C:/Users/human/Documents/GitHub/Helodrace-Main/ArtSource/RQ11Raven'
& $B -b --python-exit-code 1 --python ArtSource/RQ11Raven/prepare_blend.py -- "$O/RQ11.blend"
& $B -b "$O/RQ11.blend" --python-exit-code 1 --python ArtSource/VectorTrace/render_passes.py -- $J "$O/passes" passes
python ArtSource/VectorTrace/decals.py $J "$O/passes" "$O/decals.json"
& $B -b "$O/RQ11.blend" --python-exit-code 1 --python ArtSource/VectorTrace/paint_model.py -- $J "$O/paint" "$O/decals.json"
& $B -b "$O/paint/painted.blend" --python-exit-code 1 --python ArtSource/VectorTrace/role_materials.py -- $V
& $B -b ArtSource/RQ11Raven/output/rq11.blend --python-exit-code 1 --python ArtSource/VectorTrace/role_previews.py -- $V
# 색만 바꾸기
& $B -b ArtSource/RQ11Raven/output/rq11.blend --python ArtSource/VectorTrace/role_palette.py -- $V tan
```

결과: `output/rq11.blend`(피벗 `CTRL_propeller`·`CTRL_sensor`), `output/model_validation.json`, `output/sheet_<프리셋>.png`(54° 동 / 상면 / 앞 등각 / 뒤 등각).

## 6. 남은 것

- 손 트레이싱 정답이 없어 눈으로만 확인했다. 게임 스프라이트 크기·방향, 외곽선, 프로펠러 회전 프레임은 정하지 않았다. 게임 내 확인은 하지 않았다.

## 7. 게임 스프라이트 (2026-11-19)

- 위에서 본 그림(기수 위)으로 정했다. 게임에서 기수 방향으로 돌려 그리므로 방향별 그림이 필요 없다.
- `ArtSource/VectorTrace/top_sprite_render.py` → `top_sprite_publish.py`, 설정 `game_sprites.json`. 기본 팔레트 `bluegrey`, 건물 고정 밀도 170.6667px/칸, 12px 윤곽선, 여백 12px 이상, 물리 크기 1.3545 m/칸(게임 MH-60M 그림과 같음).
- 결과 `output/game_review.png`, 기록 `output/game_validation.json`, 게임 텍스처 `Textures/Weapons/ModernWar/Drones/`.
- 게임 내 표시는 확인하지 않았다. 프로펠러 회전 표현은 없다.
