# 차량 아트 작업 기록 — MQ-1 Predator

채색은 최신 **VectorTrace 3D 경로**(`ArtSource/VectorTrace/README.md`, `paint_model.py`)를 그대로 쓴다. 작업 설정은 `ArtSource/VectorTrace/jobs/mq1.json`이다. MH-60M 부품을 UH-60M에 붙일 때와 같은 흐름이다: 로우폴리(`mod_mesh.lowpoly`) → 텍스처 밝기 맞춤 → 분석 패스 → 데칼 → 칠하기.

## 1. 원본

- 다운로드 `mq-1-predator-uav.zip` → `.texture/ref/mq-1-predator-uav/`(저장소 밖 참고 폴더). 안쪽 `source/MQ-1 Predator.zip`(SHA256 `667f885a…a39a`) → `source/extracted/`.
- War Thunder 추출본. OBJ 110,207면, m 단위, 위 +Y, 기수 +Z, 왼날개 +X, 폭 14.66 m. 그룹 이름이 `vehicle#<부품>`이라 직접 읽는다(공통 `read_obj`는 `#`을 주석으로 자름).
- 착륙장치는 접힌 상태(동체 안). 날개 아래 M299 레일 + 헬파이어.
- UV의 V가 [−1, 0]에 저장돼 있고 일부 면은 U가 1을 넘는다. 샘플링(mod 1)은 그대로 맞지만 데칼 절단은 [0, 1] 안의 면만 자르므로, `prepare_blend.py`가 면마다 정수 타일만큼 옮긴다(타일에 걸친 면 13개는 절단 제외).

## 2. 좌표·부품·로우폴리 (`prepare_blend.py`)

좌표는 VectorTrace/UH-60M 기준: 기수 −Y, 우현 −X, 위 +Z, z = 0은 기체 최저점(역V 꼬리 끝). 원본 → (x, −z, y).

| 오브젝트 | 원본 그룹 | 원본 면 → 로우폴리 |
|---|---|---|
| Airframe | fuse, tail(후방 동체), elevator(역V 꼬리) | 28,986 → 약 2,000 |
| Wings | wing, flap, aileron (용접 2 mm: 0.5 mm에서는 날개·플랩 이음이 벌어져 아랫면이 회색 선으로 보였다) | 9,042 → 1,052 |
| Pylons | pylon (무장 파일런) | 804 → 127 |
| Sensor turret | optic1_* | 7,483 → 291 |
| Propeller | prop01 | 3,868 → 168 |
| Gear | gear_*, wheel_* (접힌 상태) | 57,854 → 621 |
| Weapon hellfire_left / right | m272_single_19 / 20 | 1,085 → 164 각 |

로우폴리 설정은 `style.json` `vt_parts`(용접 0.5 mm, collapse 목표 면 수, 평면 병합 5°, 작은 열린 절단면 막기).

도장 텍스처(동체, 파일런)는 면적 가중 도장 최빈값이 UH-60M 도장 밝기 36.5가 되게 줄였다(MQ-1 회색 도장 163.5 → ×0.223). VectorTrace의 유리·회색 데칼·TAN 판정이 이 밝기를 기준으로 한다.

## 3. 칠하기 (`jobs/mq1.json`)

- 카메라: UH-60M 작업과 같은 앙각 54°, 50.3 px/m(1024 기준), 우현이 카메라 쪽, 기수 동쪽.
- 기본 규칙 그대로: 꺾임 15° / 텍스처 차 10 / 최소 묶음 60px² 면 묶음, 지붕 높이 대비 TAN 계단, 이웃 맞춤, 데칼 절단(108개 영역, 1,450 삼각형), 좌우 대칭(우현 기준, 1,198면 맞춤), 같은 색 안 평면 병합 5°.
- 지붕 높이 1.679 m(위 향한 면의 80% 분위). 결과: 날개 `#7f6f60`, 동체 윗면 `#827262`, 꼬리 `#716356` 등.
- 장비는 `object_colours` 사다리(이유는 job에 기록):
  - 센서 볼: MH-60M 기수 FLIR과 같은 회색 몸체 `#5e5e5e`/`#6d6d6d`, 창 `#1c1c1c`
  - 프로펠러: 허브와 날개 전체를 어두운 회색 `#3b3b3b` 한 색 (2026-11-19 사용자 요청, 이전에는 날개가 TAN). RQ-11 프로펠러와 같은 색
  - 착륙장치: `#7f7f7f`/`#353535`(접혀 있어 비행 중에는 안 보임)
  - 헬파이어(무장 포드): 어두운 회색 `#303030`/`#3a3a3a`/`#484848` (레일 / 몸체 / 시커·날개, 2026-11-19 사용자 요청, 이전 올리브). VectorTrace 고정 회색과 겹치지 않는 값이라 머티리얼을 따로 가진다
  - 파일런(`Pylons`): 어두운 회색 `#4f4f4f` (2026-11-19 사용자 요청)
- **날개 어둡게** (2026-11-19 사용자 요청): `object_tone_offset` {Wings: −10}. 높이 규칙으로 정한 TAN에서 표시 명도 10을 빼 가장 가까운 TAN으로 맞춘다. 날개 113 `#7f6f60` → 103 `#736558`, 동체 윗면 116 `#827262`은 그대로.
- **지붕 높이 고정**: `roof_m` 1.679. 날개·파일런을 따로 떼자 80% 분위 지붕이 1.275 m로 내려가 동체 전체가 밝아졌다. 요청은 날개만 바꾸는 것이라 하나로 된 기체에서 잰 값으로 고정했다.
- 헬파이어는 `layers.hellfire`로 `paint.png`에서 빼고 `layer_hellfire.png`로 따로 렌더한다(MH-60M 무장과 같음).

## 4. 머티리얼과 색

`paint_model.py`의 색 이름 머티리얼(`PAINT #827262`)을 VectorTrace 공용 `role_materials.py`가 역할 이름 `MQ1 <역할>`로 바꾼다(설정 `vt_vehicle.json`).

| 역할 | 뜻 |
|---|---|
| `paint_02`…`paint_17` | 기체 도장. VectorTrace TAN 19단 중 몇 번째인지(어두움 → 밝음). 프리셋은 이 묶음만 바꾼다 |
| `glass`, `decal_grey`, `vent`, `grille`, `light_grey`, `grey_NN` | VectorTrace 고정 회색(데칼·유리). 센서 볼·착륙장치 색도 같은 값이라 같은 머티리얼을 공유한다 |
| `propeller`, `hellfire_1..3`, `pylons` | 장비 사다리 색 |

**기본 색 = `bluegrey`** (2026-11-19 사용자 결정: 채도 거의 없는 밝은 청회색). 도장 단계마다 TAN 명도 +55, R −5 / B +6. 날개 `#a3a9ae`, 동체 윗면 `#a6acb1`. 단계 사이 명도 차이(날개가 한 단계 어두움)는 그대로다. 다른 프리셋: `tan`(VectorTrace가 칠한 그대로), `grey`, `debug`.

## 5. 재생성

```powershell
$B='C:/Program Files/Blender Foundation/Blender 5.1/blender.exe'; $O='C:/Users/human/Documents/GitHub/Helodrace-Main/.temp/VectorTrace/mq1'; $J='ArtSource/VectorTrace/jobs/mq1.json'; $V='C:/Users/human/Documents/GitHub/Helodrace-Main/ArtSource/MQ1Predator'
& $B -b --python-exit-code 1 --python ArtSource/MQ1Predator/prepare_blend.py -- "$O/MQ1.blend"
& $B -b "$O/MQ1.blend" --python-exit-code 1 --python ArtSource/VectorTrace/render_passes.py -- $J "$O/passes" passes
python ArtSource/VectorTrace/decals.py $J "$O/passes" "$O/decals.json"
& $B -b "$O/MQ1.blend" --python-exit-code 1 --python ArtSource/VectorTrace/paint_model.py -- $J "$O/paint" "$O/decals.json"
& $B -b "$O/paint/painted.blend" --python-exit-code 1 --python ArtSource/VectorTrace/role_materials.py -- $V
& $B -b ArtSource/MQ1Predator/output/mq1.blend --python-exit-code 1 --python ArtSource/VectorTrace/role_previews.py -- $V
# 색만 바꾸기
& $B -b ArtSource/MQ1Predator/output/mq1.blend --python ArtSource/VectorTrace/role_palette.py -- $V tan
```

결과: `output/mq1.blend`(10,994면, 피벗 `CTRL_propeller`·`CTRL_sensor_turret`), `output/model_validation.json`, `output/sheet_<프리셋>.png`(54° 동 / 상면 / 앞 등각 / 뒤 등각). `paint.png`·`layer_hellfire.png`는 `.temp/VectorTrace/mq1/paint/`.

## 6. 남은 것

- 손 트레이싱 정답이 없어 점수 없이 눈으로만 확인했다. 데칼은 대부분 배·날개 아래쪽이라 위에서는 거의 안 보인다.
- 게임 스프라이트 방향(4방향 여부), 외곽선, 프로펠러 회전 프레임은 아직 정하지 않았다. 게임 내 확인은 하지 않았다.

## 7. 게임 스프라이트 (2026-11-19)

- 위에서 본 그림(기수 위)으로 정했다. 게임에서 기수 방향으로 돌려 그리므로 방향별 그림이 필요 없다.
- `ArtSource/VectorTrace/top_sprite_render.py` → `top_sprite_publish.py`, 설정 `game_sprites.json`. 기본 팔레트 `bluegrey`, 건물 고정 밀도 170.6667px/칸, 12px 윤곽선, 여백 12px 이상, 물리 크기 1.3545 m/칸(게임 MH-60M 그림과 같음).
- 결과 `output/game_review.png`, 기록 `output/game_validation.json`, 게임 텍스처 `Textures/Weapons/ModernWar/Drones/`.
- 게임 내 표시는 확인하지 않았다. 프로펠러 회전 표현은 없다.

## 8. MQ-1C 하드포인트 4개 (2026-12-03)

- 요청: MQ-1을 MQ-1C(그레이 이글) 형태로, 간단하게 무장 포드 2개를 더 단다. 동체·날개 형상은 프레데터 원본 그대로 두고 하드포인트만 늘렸다(원본에 MQ-1C 모델 없음, 차종 차이 기록: 실제 MQ-1C는 날개폭 17 m, 기수 모양·엔진이 다르다).
- `add_mq1c_stations.py`: `output/mq1.blend`의 칠해진 안쪽 파일런·헬파이어를 복사해 바깥쪽 한 쌍을 만든다. 같은 역할 머티리얼을 쓰므로 다시 칠하지 않는다. 안쪽 파일런 중심 |x| 1.75 m → 바깥쪽 3.15 m(+1.40 m, 에일러론 시작 |x| 약 4 m 안쪽). 그 위치에서 앞전이 0.15 m 뒤, 날개 아랫면이 0.025 m 위라서(`MQ1 Wings` 실측) 같은 만큼 옮겼다. 결과 `output/mq1c.blend`.
- 게임 스프라이트는 `mq1c.blend`로 렌더한다(`game_sprites.json`). 변형 `HD_MQ1_Hellfire0..4`, 발사 순서 바깥 왼쪽 → 바깥 오른쪽 → 안쪽 왼쪽 → 안쪽 오른쪽. 모델 경계가 바뀌지 않아 캔버스 중심·크기는 이전과 같다.

```powershell
$B='C:/Program Files/Blender Foundation/Blender 5.1/blender.exe'; $V='C:/Users/human/Documents/GitHub/Helodrace-Main/ArtSource/MQ1Predator'
& $B -b "$V/output/mq1.blend" --python-exit-code 1 --python ArtSource/MQ1Predator/add_mq1c_stations.py
& $B -b "$V/output/mq1c.blend" --python-exit-code 1 --python ArtSource/VectorTrace/top_sprite_render.py -- $V
python ArtSource/VectorTrace/top_sprite_publish.py $V
```

- `top_sprite_render.py`에 상대 경로를 주면 Blender가 `C:/ArtSource/...`에 저장한다. 차량 폴더는 절대 경로로 준다.
- 검수: `output/game_review.png`(4발 → 0발)를 실제 크기로 눈으로 확인. 게임 안 표시는 확인하지 않았다. HIGH 세력 무장 없는 MQ-1(`HD_MQ1_HighFlyover`)도 같은 `HD_MQ1_Hellfire0`을 쓰므로 빈 파일런 4개로 보인다.
