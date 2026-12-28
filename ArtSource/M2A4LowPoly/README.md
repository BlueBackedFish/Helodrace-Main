# M2A4 브래들리 로우폴리 (M3A3 모델 개조)

2026-12-28 사용자 요청: "m3a3는 기준으로 쓴 모델에 파츠 추가해서 m2a4형식으로 전환해줘".
로우폴리 M3A3(Blockbench)를 스크립트로 불러와 **부품을 빼고 더해** M2A4로 바꾼다. 새로 모델링하지 않았고 바탕 모델 파일은 수정하지 않는다.

기본형과 풀 장착형이 있다. 색은 **따뜻한 탄색**이다(2026-12-28 사용자 결정). 바탕 모델 색 시안은 뺐고, 필요하면 `--colour base`로 다시 만들 수 있다.

![비교](model/preview.png)

## 바탕 모델과 라이선스

- "Low poly M3a3 Bradley", 제작자 **S1Priv**, 2024-08-21 공개, 23,522 삼각형: https://sketchfab.com/3d-models/low-poly-m3a3-bradley-013cf36644314d1787fa55997729a08f
- 라이선스는 Sketchfab API에서 **CC Attribution(CC BY)** 으로 확인했다. 상업적 사용과 개조가 가능하지만 **제작자를 표시해야 한다.** 이 모델이나 여기서 만든 그림을 배포할 때 제작자, 링크, 라이선스, 개조했다는 사실을 함께 적는다.
- 입력 파일은 `~/Downloads/low-poly-m3a3-bradley/source/model.gltf`이고 저장소에는 넣지 않았다. 빌드할 때 sha256을 확인해 다른 파일이면 멈춘다.
- 브로큰 애로우 M3 라인업(`m3a2-m3a3-cfv-all-versions-broken-arrow`)은 BRAT, 후미등 보호대, 뒤쪽 안테나, TOW 발사기의 위치와 치수를 재는 데만 썼다. 부품은 `parts.py`에서 새로 만들었고 꼭짓점·면·텍스처는 복사하지 않았다.
- WARNO의 M2A4 GLB(`ArtSource/M2A4Bradley`가 쓰는 자료)는 부품 배치와 크기를 눈으로 비교하는 데만 썼다. 꼭짓점·면·텍스처는 복사하지 않았고, 비교 렌더도 저장소에 넣지 않았다.

## 빌드와 검사

이 폴더에서 실행한다.

```powershell
& "C:\Program Files\Blender Foundation\Blender 5.1\blender.exe" -b --factory-startup -P build_model.py
```
```powershell
& "C:\Program Files\Blender Foundation\Blender 5.1\blender.exe" -b --factory-startup -P verify.py -- m2a4_tan_full
```
```powershell
python compare.py <작업 폴더>
```
```powershell
pwsh sprites.ps1 -Temp <작업 폴더>
```
```powershell
pwsh wrecks.ps1 -Temp <작업 폴더>
```
```powershell
& "C:\Program Files\Blender Foundation\Blender 5.1\blender.exe" -b --factory-startup -P verify_wreck.py -- m2a4_tan_full_blown
```

`build_model.py`는 `-- --source <model.gltf> --out <폴더> --colour <tan|base>`를 받는다. 기본은 탄색이고, 바탕 색은 `--out`을 다른 폴더로 준다(`report.json`을 덮어쓰지 않게). `verify.py`에는 `model/`의 GLB 이름을 준다. `sprite/preview.png`는 `sprites.ps1`을 돌린 뒤 `python sprite_sheet.py <작업 폴더>`로 만든다.

| 파일 | 내용 |
|---|---|
| `parts.py` | 새 부품의 형상, 뺄 바탕 노드(`REMOVE`), 탈착 장비(`KITS`) |
| `style.py` | 팔레트와 채색 규칙 |
| `geom.py` | 모델링 도구(`../MH60MLowPoly/geom.py`를 복사해 `ring`을 더함) |
| `build_model.py` | 바탕을 불러와 개조하고 `model/`에 저장 |
| `verify.py` | 저장한 GLB를 다시 열어 검사 |
| `compare.py` | `model/preview.png`: M3A3 → M2A4 → 풀 장착 |
| `sprite_render.py`, `sprite_compose.py`, `sprites.ps1`, `sprite_sheet.py` | 림월드용 4방향 그림 |
| `verify_layers.py` | 나눈 그림을 그리는 순서대로 합치면 통째로 찍은 그림과 같은지 검사. `sprites.ps1`이 함께 돌린다 |
| `game.ps1`, `game_export.py` | 게임용 조각 그림을 렌더해 `Helodrace-LobosArsenal`의 M2A4에 바로 쓴다. 아래 "게임 연결" 참고 |
| `parts_wreck.py`, `build_wreck.py`, `verify_wreck.py` | 전손 모델: 더할 형상과 뺄 부품, 만들기, 검사. `build_model.py`의 결과로 만든다 |
| `wreck_render.py`, `wreck_compose.py`, `wrecks.ps1` | 전손 모델 빌드와 림월드용 그림을 한 번에 |
| `model/m2a4_tan.glb`, `m2a4_tan_full.glb` | 기본형, 풀 장착형 |
| `model/m2a4_tan[_full]_burnt.glb`, `…_blown.glb`, `…_wreck.json` | 전손 모델: 전소, 유폭. JSON은 삼각형 수와 포탑 자리 |
| `model/m2a4_tan_damage.glb` | 파손 부품만 모은 파일. 차량과 같은 좌표라 그대로 겹쳐 놓고 온전한 부품을 숨기면 된다 |
| `model/m2a4_tan_brat_turret.glb` | 포탑 반응장갑 `BRAT_T_01`~`15`. 아이언 피스트 대신 붙는 것이라 풀 장착형과 따로 둔다 |
| `model/m2a4_tan.blend`, `.png`, `report.json` | 편집용 파일, 텍스처, 삼각형 수·피벗·뺀 노드 |

| | 삼각형 |
|---|---|
| 바탕 M3A3 | 23,522 |
| 남긴 바탕 + 새 부품 = 기본형 | 20,580 + 1,768 = 22,348 |
| 풀 장착형 | 25,540 |

## 부품 목록과 근거

### 뺀 것

| 바탕 부품 | 이유 |
|---|---|
| 잠망경 4개가 박힌 지붕 해치 | M3(기병 정찰형)의 해치다. M2는 해치에 잠망경이 없고 뒤쪽에 따로 있다 [1][6] |
| 렌즈 하나짜리 조종수 카메라 | 3렌즈 카메라로 교체 [1] |
| 앞뒤의 가는 견인 고리 | 보강된 견인부로 교체 [1] |
| 후미등을 덮는 상자 2개 | 판을 꺾은 보호대로 교체. 후미등은 바탕 것을 그대로 쓴다 |
| TOW 발사기 상자, 발사관, 앞 덮개, 받침 | 윗면부터 길게 비스듬히 깎인 모양이 브로큰 애로우와 달라 새로 만듦(2026-12-28 사용자 요청) |
| 차 옆에 놓인 미사일·발사관 | 차량 부품이 아님 |

### 더한 것: 기본형 (항상 있음)

| 노드 | 내용 | 근거 |
|---|---|---|
| `roof_hatch_frame`, `roof_hatch`, `rear_periscope_1~3` | M2의 각진 병력실 해치와 그 뒤의 잠망경 3개 | [1][6], WARNO 배치 |
| `rear_doorway` | 램프를 내렸을 때 보이는 어두운 출입구. 안쪽은 만들지 않았다 | 바탕 모델은 램프 뒤가 막혀 있음 |
| `driver_camera_3lens`, `driver_camera_roof` | 조종수 앞의 3렌즈 카메라 | [1] |
| `hull_sensor_box` | 차체 앞 오른쪽의 검은 창이 달린 넓은 상자 | [1] 사진. 용도는 확인하지 못함 |
| `tow_box`, `tow_box_fittings`, `tow_tube_*`, `tow_bracket`, `tow_door*` | TOW 발사기. 윗면은 앞뒤로 폭이 일정하고, 바깥 옆면 가운데만 둥글게 튀어나온다. 돌출부는 상자와 한 면이고 앞뒤 경사가 S자 곡선으로 이어진다(2026-12-28 사용자 요청). 이 부품만 부드러운 음영을 쓴다. 앞 덮개, 문 경첩, 걸쇠 상자, 손잡이 포함 | 브로큰 애로우 라인업 8번에서 잰 비율 |
| `tow_saddle`, `tow_arm_front/rear` | 포탑에 고정된 받침과, 발사기 회전축을 앞뒤에서 잡는 팔 | 위와 같음 |
| `tow_bracket_*`, `tow_shackle_*` | 두꺼운 견인 받침과 큰 고리, 앞뒤 좌우 | [1] |
| `rear_shoulder_plate_l/r` | 후미등 옆의 골이 진 장갑판 | [1] |
| `tail_light_guard_l/r`, `tail_light_guard_r_wing` | 판을 꺾어 후미등을 감싼 보호대. 왼쪽이 더 높고, 오른쪽은 바깥으로 판이 이어진다 | 브로큰 애로우 라인업 8번의 `A4` 묶음, 사용자 결정(2026-12-28). 후미등 받침이 바뀐 것은 [1]에도 있으나 실차 사진으로 모양을 대조하지는 못함 |
| `rear_antenna_base`, `rear_antenna_whip` | 왼쪽 보호대 위의 안테나 | 위와 같음. 용도는 확인하지 못함 |

### 더한 것: 풀 장착형 (떼었다 붙였다 할 수 있음)

| 노드 | 붙는 곳 | 내용 | 근거 |
|---|---|---|---|
| `kit_brat` | 차체 | BRAT 반응장갑. 아래 "BRAT 배치" 참고 | 브로큰 애로우 M3A3, 사용자 지정 |
| `kit_turret_blocks` | 포탑 | 주포 양옆의 상자 | [4] 사진 |
| `kit_iron_fist` | 포탑 | 아이언 피스트 능동방호: 발사기 2기(오른쪽 앞, 왼쪽 뒤), 감지기 4개 | [3][4] |
| `kit_cooling_unit` | 차체 | 오른쪽 뒤 어깨의 승무원 냉방장치 상자 2개 | [4]. 정확한 모양은 확인하지 못함 |

#### BRAT 배치

2026-12-28 사용자 지적: WARNO의 BRAT 위치는 비고증이므로 브로큰 애로우 M3A3에서 가져온다. 라인업 8번(`8_M3A3_engine`)을 썼다. M2A4용 묶음(`A4`: 3렌즈 카메라, 센서 상자, 견인부, 후미등 보호대)이 들어 있는 버전이고, BRAT는 같은 버전의 `Brat2` 묶음이다.

- 맞춤: 배율 0.8757, 앞뒤로 +0.912, 높이 -0.077. 이 값에서 바퀴, 측벽, 차체 앞뒤 끝이 바탕 모델과 겹친다. 바탕 모델의 앞 경사판이 0.11 낮아서, 전면 타일은 경사판에서 뜬 높이를 기준으로 옮겼다.
- 측면: 한 칸 0.288씩 15열, 스커트 아래 끝까지 3단이 한 평면으로 이어진다. 왼쪽은 조종수 해치 옆 5열에 윗단이 없고 경사 타일로 이어진다. 스커트 단의 앞뒤 끝은 가로살이다.
- 측면 끝: 앞은 차체로 좁아지는 쐐기와 앞코를 따라가는 판(오른쪽이 더 높다), 뒤는 뾰족한 마감.
- 전면: 경사판 전체 폭에 3단이고 맨 윗단은 더 눕는다. 왼쪽 3열, 오른쪽 5열로 나뉘고 오른쪽 바깥 열은 2단이다.
- 전조등은 타일 위로 올렸다(`brat_headlight_*`). 바탕의 전조등은 타일 안에 묻혀 보이지 않으므로 BRAT를 떼면 그대로 다시 나온다.
- **타일은 한 장이 노드 하나다**(2026-12-28 사용자 요청). 이름은 게임의 모듈 id(`Helodrace-LobosArsenal`의 `Defs/Vehicles/M2A4.xml`)와 같다. `parts.py`의 `TILES`가 목록이다.

| 노드 | 장수 | 자리와 번호 순서 |
|---|---|---|
| `BRAT_F_01`~`26` | 26 | 앞 경사판. 01~09는 맨 아랫단, 10~18은 가운뎃단, 19~26은 윗단 |
| `BRAT_L_01`~`27`, `BRAT_R_01`~`30` | 57 | 옆면 위 두 단. 앞에서 뒤로, 같은 열은 윗단이 먼저 |
| `BRAT_LL_01`~`15`, `BRAT_RL_01`~`15` | 30 | 스커트 앞의 맨 아랫단. 앞에서 뒤로 |

- 옆면 앞뒤 끝의 쐐기와 가로살은 게임처럼 끝 모듈에 붙였다. 앞 쐐기는 `BRAT_L_01`/`BRAT_R_01`, 뒤 마감은 `BRAT_L_27`/`BRAT_R_30`, 가로살은 아랫단의 `01`과 `15`다.
- 타일이 빠지면 뒤의 어두운 받침판이 보인다. 받침판은 `brat_side_rail_*`, `brat_glacis_rail_*`, `brat_skirt_rail_*`이고 장착된 동안 남는다.
- **전조등 주변 타일이 터지면 그 전조등도 함께 부서진다**(2026-12-28 사용자 결정). 전조등이 딛고 선 네 장씩이다. 왼쪽은 `BRAT_F_02`, `09`, `17`, `18`, 오른쪽은 `BRAT_F_01`, `03`, `10`, `15`이고 한 장만 터져도 부서진다. 반대로 전조등만 부서지면 타일은 남는다. 표는 `parts.py`의 `BREAKS`이고, `layers.json`의 `breaks`와 `modules.json`의 `breaks`로 나간다. 합성 미리보기와 전손 모델도 이 표를 따른다. 게임에서는 왼쪽이 `leftHeadlight`, 오른쪽이 `rightHeadlight` 부품이다.
- 게임의 포탑 모듈 `BRAT_T_01`~`15`는 `m2a4_tan_brat_turret.glb`에 따로 있다(`parts.py`의 `brat_turret`). 아이언 피스트와 함께 쓰지 않아서 풀 장착형에는 없다. 01과 03은 포 양옆의 블록, 02와 04는 왼쪽 앞 경사면, 05~08은 오른쪽 앞 경사면, 09~15는 오른쪽 옆면이다. 비활성 스커트 판 `SKIRT_L/R_01`~`07`은 형상을 더하지 않고, 스커트 그림을 판 이음매에서 일곱 조각으로 나눈다.
- 뺀 것: `Brat2`에 함께 든 전차장 보호판(BRAT가 아님), 타일 윗변의 작은 고정쇠(이 해상도에서 잡티가 됨).

아이언 피스트와 냉방장치는 정확히는 **M2A4E1**의 장비다. 풀 장착형은 여기에 BRAT까지 더한 구성이며, 실제 차량이 이 셋을 동시에 달았는지는 확인하지 못했다.

### 확인하지 못했거나 일부러 뺀 것

- 궤도와 현가장치: M2A4는 새 궤도(T161)와 보강된 현가장치를 쓴다 [1][5]. 이 해상도(1 unit = 16 px)에서는 구분되지 않고 차고 변화의 수치도 찾지 못해 바탕 그대로 두었다.
- 하부 장갑, 급조폭발물 방해 안테나, 포탑 뒤 바구니 배치의 변화는 언급은 있지만 모양을 확정할 수 없어 넣지 않았다.
- WARNO 모델의 앞쪽 가드 레일과 전차장 보호틀은 M2A4 / M2A4E1 사진에서 보이지 않아 넣지 않았다.
- 감지기의 정확한 위치는 공개된 공식 도면이 없어 사진으로 맞췄다.
- [4]의 M2A4 사진(BRAT + 포탑 상자)은 기사 설명을 믿은 것이다. 이전 형식일 가능성을 배제하지 못했다.
- 차체 비율은 바탕 모델 그대로다. 청사진과 비교하지 않았다.

### 출처

1. Kitmaker, M2/M3 Bradley Reference (#3 M3 해치, #185 M2A4 변경점, #258 후면·포탑 뒤): https://forums.kitmaker.net/t/m2-m3-bradley-reference/1597
2. Kitmaker, M2A4 Bradley being tested: https://forums.kitmaker.net/t/m2a4-bradley-being-tested/1444
3. Kitmaker, M2A4E1 Bradley w/ Iron Fist: https://forums.kitmaker.net/t/m2a4e1-bradley-w-iron-fist-active-protection-system/40036
4. TWZ, M2A4E1 (미 육군 사진 포함): https://www.twz.com/land/this-is-the-armys-new-m2a4e1-bradley-that-features-iron-fist-protection
5. DOT&E FY2017, Bradley ECP: https://www.dote.osd.mil/Portals/97/pub/reports/FY2017/army/2017bradley.pdf
6. FineScale, M2와 M3의 차이: https://forum.finescale.com/t/difference-between-m2-bradley-ifv-and-m3-cfv/96321

1~3과 6은 모형 제작자 포럼이다. 공식 문서가 아니며, 거기 실린 실차 사진과 설명을 근거로 삼았다.

## 규격과 피벗

- 바탕과 같은 1 unit = 16 px, 보간 없음. 재질은 하나, 텍스처는 2048px.
- 축(Blender): 앞 +Y, 오른쪽 +X, 위 +Z. 차체 중심선은 x = -0.3125다(바탕 모델이 원점에서 치우쳐 있음).

| 노드 | 피벗 | |
|---|---|---|
| `turret` | -0.285, -0.034, 1.522 | 바탕 그대로. 포탑 장비도 이 아래에 있어 함께 돈다 |
| `gun` | -0.219, 1.142, 1.994 | 바탕 그대로. 포신은 뒤로 밀려 반동을 표현한다 |
| `tow_launcher` | -1.051, 0.488, 2.258 | 바탕 그대로. 접힘 0°, 펼침은 Blender Y축 90°(바탕 애니메이션과 같음). 문(`tow_doors`)도 이 아래로 옮겨 함께 올라간다 |
| `civ` | 0.689, -0.75, 2.26 | 새로 만듦. 전차장 독립 조준경이 받침 위에서 돈다 |
| `ifl_launcher_r` / `_l` | 0.3875, 1.33, 1.97 / -0.7325, -1.03, 2.26 | 아이언 피스트 발사기. 원판(`_turntable`)은 고정이고 그 위가 돈다 |
| `ramp` | -0.3125, -1.79, 0.38 | 새로 만듦. 바탕의 문 뼈대는 원점에 있어 경첩 위치에 빈 노드를 두고 묶었다. 열림은 X축 90° |
| `roof_hatch_hinge` | -0.3125, -1.905, 1.655 | 새로 만듦. 병력실 지붕 해치. 열림은 X축 100° |

TOW 발사기는 브로큰 애로우의 경첩 축을 이 모델의 `tow_launcher` 축에 맞춰 옮겼다. 그래서 포탑에 붙는 자리는 바탕 모델과 같고, 브로큰 애로우보다 0.27 뒤에 있다.

오른쪽 발사기는 옆의 포탑 상자에 걸리지 않고 한 바퀴 돌도록 받침을 0.14 높였다. 지붕 해치는 포탑 뒤 바구니에 걸리지 않게 앞쪽을 0.06 줄였다.

## 기능 부품과 파손 모델

게임의 부품 피해(`Helodrace-LobosArsenal`의 M2A4 부품 키)에 맞춰 온전한 부품을 나누고, 파손 부품을 같은 자리에 갈아끼운다(2026-12-28 사용자 요청). 궤도, 스커트, 현가장치, 엔진룸, 포탑 장비, 램프와 해치, 전조등, 연막탄 발사기를 했다. `parts.py`의 `DAMAGE`가 "파손 부품 → 온전한 부품" 표다.

| 게임 부품 키 | 온전한 노드 | 파손 노드 | 삼각형 |
|---|---|---|---|
| `leftTrackFront` | `track_left_front` | `track_left_front_broken` | 1,052 |
| `leftTrackRear` | `track_left_rear` | `track_left_rear_broken` | 1,116 |
| `rightTrackFront` | `track_right_front` | `track_right_front_broken` | 1,084 |
| `rightTrackRear` | `track_right_rear` | `track_right_rear_broken` | 1,180 |
| `m242` | `gun_barrel` | `gun_broken` | 204 |
| `towLauncher` | `tow_launcher` 전체 | `tow_broken` | 908 |
| `gunnerSight` | `gunner_sight`, `base_130`, `base_135` | `gunner_sight_broken` | 352 |
| `ironFistFront` | `ifl_launcher_r_yoke`, `_tubes` | `ifl_launcher_r_broken` | 272 |
| `ironFistRear` | `ifl_launcher_l_yoke`, `_tubes` | `ifl_launcher_l_broken` | 272 |
| `leftSkirtFront` | `skirt_left_front_1`~`3`, 풀 장착형은 `brat_skirt_rail_l_front`, `BRAT_LL_01`~`08`도 | `skirt_left_front_broken` | 120 |
| `leftSkirtRear` | `skirt_left_rear_1`~`3`, 풀 장착형은 `brat_skirt_rail_l_rear`, `BRAT_LL_09`~`15`도 | `skirt_left_rear_broken` | 128 |
| `rightSkirtFront` | `skirt_right_front_1`~`3`, 풀 장착형은 `brat_skirt_rail_r_front`, `BRAT_RL_01`~`08`도 | `skirt_right_front_broken` | 144 |
| `rightSkirtRear` | `skirt_right_rear_1`~`3`, 풀 장착형은 `brat_skirt_rail_r_rear`, `BRAT_RL_09`~`15`도 | `skirt_right_rear_broken` | 108 |
| `leftSuspension` | `wheel_left_3`~`5`, `wheel_inner_…`, `arm_…` | `suspension_left_front_broken`, `suspension_left_rear_broken` (함께 쓴다) | 456 + 856 |
| `rightSuspension` | `wheel_right_3`~`5`, `wheel_inner_…`, `arm_…` | `suspension_right_front_broken`, `suspension_right_rear_broken` (함께 쓴다) | 456 + 856 |
| `engine`, `transmission`, `cooling` | `engine_deck`, `exhaust_cover` | `engine_deck_broken` (셋이 함께 쓴다) | 736 |
| `rearRamp` | `ramp` 전체 | `ramp_broken` | 336 |
| `cargoHatch` | `roof_hatch` | `roof_hatch_broken` | 180 |
| `driverHatch` | `driver_hatch`, `base_68`, `base_69`, `base_72`, `base_73` | `driver_hatch_broken` | 336 |
| `leftHeadlight`, `rightHeadlight` | 왼쪽 `base_209`, `base_211`~`214`, 오른쪽 `base_210`, `base_215`~`218` | `headlight_left_broken`, `headlight_right_broken` | 244씩 |
| 같은 키, 풀 장착형 | `brat_headlight_l`, `brat_headlight_lamp_l` (오른쪽은 `_r`) | `brat_headlight_left_broken`, `brat_headlight_right_broken` | 260씩 |
| `smokeLaunchers` | `base_78`~`87` (양쪽 받침과 관 8개) | `smoke_launchers_broken` (양쪽 함께) | 500 |

- 온전한 궤도는 바탕 모델의 면을 그대로 두고 y = 0.83에서 앞뒤로 나누기만 했다. 네 군데를 어떤 조합으로 바꿔도 이어진다.
- 파손 궤도는 마디를 이어 새로 만들었다. 앞쪽은 구동륜에서, 뒤쪽은 유동륜에서 벗겨져 아랫단이 차체 밖으로 펼쳐지고, 윗단은 보기륜 위로 내려앉는다. 좌우의 휘는 정도가 다르다. 실차 사진과 대조하지는 않았다.
- 기관포: 포신이 옆으로 꺾이고 끝이 터져 절반만 남는다. 포방패는 그대로다. 회전축은 `gun`과 같다.
- TOW 발사기: 지붕과 바깥 옆면이 뚫려 속과 끊긴 발사관이 보인다. 뒤쪽 경첩이 뜯겨 뒤가 바깥으로 벌어졌다. **접힘과 펼침 상태 모두 이 하나로 바꾼다.** 펼친 채 부서지면 내려앉은 것으로 본다.
- 포수 조준경: 앞 왼쪽이 뚫리고 지붕이 젖혀졌다. 받침(`base_128`)과 뒤의 관 세 개는 남는다.
- 아이언 피스트: 받침 원판만 남고 머리가 부서졌다. 부서질 때의 방향 그대로 둔다.
- 포탑 장비 파손 모양은 상상으로 만들었고 실차 사진과 대조하지 않았다. 그을음(`soot`), 찢긴 철판(`burnt`)은 단색이다.
- 스커트: 경첩 쪽 띠만 찢긴 채 남고, 판 한 장이 매달려 바깥으로 벌어진다. 네 장 모두 모양이 다르다. 온전한 쪽은 바탕의 판 여섯 장을 y = 0.66에서 앞뒤 세 장씩 묶었고, 풀 장착형의 맨 아래 타일 줄도 같은 자리에서 나눴다. **풀 장착형에서 스커트가 부서지면 그 앞의 맨 아랫단 모듈도 함께 사라진다**(앞쪽 8장, 뒤쪽 7장. `layers.json`의 `removes`).
- 현가장치: 가운데 보기륜 세 개(앞에서 3~5번째)가 망가진다. 하나는 바깥으로 꺾이고, 하나는 기울고, 하나는 빠져서 궤도 옆에 누워 있다. 스커트가 바퀴를 거의 가리므로 위에서도 보이게 밖으로 뺐다.
- 보기륜 이름은 앞에서부터 `wheel_<쪽>_1`~`6`이다. 떨어진 바퀴에만 고무 테두리를 검게 칠했다. 온전한 바퀴는 바탕 모델의 색 그대로다.
- 구동륜과 유동륜은 파손되어도 그대로 남는다.
- 엔진룸: 그릴이 안쪽에서 터져 구멍이 나고, 뜯긴 그릴 판이 구멍 위에 걸쳐 있다. 오른쪽 배기구 덮개는 들렸고 둘레가 그을렸다. 구멍 안에는 엔진과 냉각 팬이 단순한 덩어리로 보인다.
- 온전한 `engine_deck`은 바탕 차체 메시 안에 있던 덮개 상자들을 면 그대로 떼어 낸 것이다. 바탕에 뒷면이 없던 상자라 떼어 놓으면 지붕과 만나는 뒤쪽 한 면이 열려 있다. 끼워 두면 보이지 않는다.
- 엔진룸 앞의 센서 상자와 조종수 카메라는 그대로 남는다. 앞 경사판의 변속기 점검판도 바꾸지 않았다. 풀 장착형에서는 반응장갑에 덮여 보이지 않는다.
- 램프: 경첩 하나가 빠져 비스듬히 반쯤 내려앉았다. 위쪽 모서리가 찢겼고 출입문은 날아가 검은 구멍만 남았다. **닫힘과 열림 상태 모두 이 하나로 바꾼다.**
- 병력실 지붕 해치: 뚜껑이 찢겨 왼쪽 절반만 구멍 위에 걸쳐 있다. 이것도 닫힘과 열림 모두 대신한다.
- 조종수 해치: 뚜껑이 팔 하나에서 빠져 옆으로 밀렸고, 앞쪽 잠망경 두 칸이 깨졌다.
- 전조등: 보호대가 찌그러지고 전구가 깨졌다. 풀 장착형은 타일 위로 올린 `brat_headlight_…_broken`만 쓴다. 타일 밑의 기본 전조등은 건드리지 않는다.
- 연막탄 발사기: 받침이 비틀렸고 관이 터지거나 꺾였다. 게임 부품 키가 하나라 양쪽을 한 번에 바꾼다.
- 바탕 모델 이름 때문에 좌우가 뒤바뀌어 있던 궤도 노드 이름을 고쳤다. 이제 왼쪽은 차량 기준 왼쪽(-X)이다.

## 전손 모델

차량을 통째로 갈아끼우는 모델이다(2026-12-28 사용자 요청). 기본형과 풀 장착형에 두 상태씩 있다. 노드는 `wreck_hull`과 `wreck_turret` 둘이고, 움직이는 부품은 없다.

| 상태 | 쓰는 때 | 모양 | 삼각형(기본 / 풀) |
|---|---|---|---|
| `burnt` 전소 | 유폭 없이 파괴됨 | 제자리에서 탔다. 해치 3개와 지붕 해치, 뒤 램프가 열렸고 포탑이 살짝 주저앉았다. TOW 발사기와 포수 조준경은 파손 모델을 쓴다 | 22,770 / 26,046 |
| `blown` 유폭 | 게임의 `AmmoReactionStage.Detonated` | 포탑 자리의 지붕이 터져 속이 드러나고, 포탑은 돌아간 채 차체 뒤쪽에 얹혔다. 왼쪽 앞 궤도가 끊겼고 램프, 스커트 2장, 지붕 해치가 땅에 흩어졌다. 포탑 장비는 모두 파손 모델이다 | 22,437 / 25,517 |

- 색은 완성된 텍스처의 톤마다 짝을 정해 바꿨다. 다 탄 곳(`BURNT`)과 그을리기만 한 곳(`SCORCHED`: 앞 경사판, 스커트, 반응장갑, 등화류)으로 나누고, 면 하나는 그대로 한 색이다.
- 풀 장착형은 반응장갑 일부가 떨어져 나갔고 그 때문에 전조등 둘도 부서졌다. 유폭은 왼쪽이 크게 비었다. 규칙은 `parts_wreck.py`의 `LOST`에 있다.
- 차체 지붕의 평평한 판(z 1.63)을 구멍 뚫린 판으로 바꿨다. 나머지 차체 면은 바탕 그대로다.
- 땅의 그을음은 넣지 않았다. 게임의 바닥 얼룩으로 처리하는 쪽이 낫다.
- 파손 모양은 상상으로 만들었고 실차 사진과 대조하지 않았다.

그림은 `sprite/tan/wreck/`에 있다. 화면 크기와 중심이 온전한 차량과 같아서 그대로 바꿔 끼운다.

- `m2a4[_full]_<상태>_<방향>.png`: 차체. **궤도와 흩어진 조각이 들어 있어 궤도 그림을 따로 그리지 않는다.**
- `…_turret.png`, `…_turret_outline.png`: 포탑. 장비까지 한 장이다. 그림 가운데가 회전축이고 윤곽을 먼저 그린다.
- `wrecks.json`: 방향별 포탑 자리(`turret_pivot_pixels`)와 그릴 각도(`turret_rest_degrees`, 반시계). 전소는 부서질 때의 포탑 각도를 그대로 써도 된다. 유폭은 -128°가 모델에서 얹힌 각도다.
- `preview_…_wreck.png`: 윗줄 전소, 아랫줄 유폭.

## 채색

- 이어진 면을 한 묶음으로 보고 묶음의 평균 방향으로 한 톤을 고른 뒤 부품 역할로 한두 단계 조정한다. 곡면을 폴리곤마다 다르게 칠하지 않는다. 짧은 패널선 토막과 노란 표식은 없고 유리는 `#33424a`다.
- `ArtSource/AGENTS.md`의 차량 규칙(RimThunder 기준, `VehiclePipeline`, 높이 채색, `ART_BRIEF.md`)은 따르지 않았다. 이 모델은 그 공정이 아니라 `MH60MLowPoly`와 같은 로우폴리 방식이고, 2026-12-28의 로우폴리 채색 결정을 따른다. 부품 자료와 근거는 이 문서가 대신한다.

## 림월드용 그림

`sprite/tan/`에 1024px, 투명 배경, 검은 윤곽선(1024px에서 8px, 256px에서 2px)으로 들어 있다.

차체 (방향마다 따로 렌더, 64° 시점. 좌우가 다른 차량이라 뒤집어 쓰지 않는다)

- `m2a4[_full]_<방향>.png`: 맨 차체. **부서지거나 열리거나 떨어지는 것은 들어 있지 않다.** 아래 그림을 얹어 쓴다. 풀 장착형에는 타일 뒤의 받침판이 들어 있다.

차체 위에 얹는 그림. 반응장갑만 빼고 모두 차체와 같은 1024px 캔버스라 같은 자리에 겹치면 된다.

- `tracks/m2a4[_full]_track_<left|right>_<front|rear>[_broken][_suspension]_<방향>.png`: 궤도 반쪽과 그 안의 보기륜. `_broken`은 궤도가 끊긴 모양, `_suspension`은 그쪽 현가장치가 부서진 모양이고 둘 다 붙을 수 있다. 현가장치가 부서지면 그쪽 앞뒤 그림을 모두 바꾼다.
- `skirts/m2a4[_full]_skirt_<left|right>_<front|rear>[_broken]_<방향>.png`: 스커트.
- `engine/m2a4[_full]_engine[_broken]_<방향>.png`: 엔진 덮개와 배기구 덮개.
- `fittings/m2a4[_full]_<부품>[_open|_broken]_<방향>.png`: `ramp`, `roof_hatch`(닫힘, 열림, 파손), `driver_hatch`, `headlight_left`, `headlight_right`, 풀 장착형의 `brat_headlight_left`, `brat_headlight_right`(온전, 파손).
- `brat/<방향>/<모듈 id>.png`: 반응장갑 한 장. 게임의 `Kits` 그림처럼 그 타일만 잘라 냈다. 놓을 자리는 `brat/modules.json`에 있다. 모듈마다 차체 위 자리(`centre`: +X 오른쪽, +Y 앞, +Z 위, 단위는 모델 unit), 면의 방향(`normal`), 방향별 `x`, `y`, `width`, `height`가 있다. `x`, `y`는 게임 목록과 같이 **왼쪽 아래에서 잰** 왼쪽 아래 모서리다. `normal`의 축도 게임과 같다.

그리는 법

- **윤곽을 모두 먼저 그리고, 그 위에 맨 차체 채움, 그 위에 나머지 채움을 `layers.json`의 `order.<방향>` 순서로 그린다. 포탑은 맨 위다.** 순서는 뒤에서 앞으로이며 반응장갑 모듈까지 한 목록에 들어 있다. 기본형에는 없는 이름을 건너뛴다.
- 윤곽은 `…_outline.png`다. 타일에는 윤곽 파일이 없다. 다른 윤곽과 똑같이 채움을 사방 8px 넓힌 검은색이고, 게임이 남은 모듈로 윤곽을 다시 계산한다.
- 차체에 가려 보이지 않는 부분은 이미 지워져 있다. 완전히 가려지는 방향은 파일이 없고, 그때는 그리지 않는다.
- 부서지거나 떨어진 것 뒤에 있던 부분도 그려져 있어 어떤 조합으로 빼도 구멍이 나지 않는다. 단, 올린 전조등의 발치 몇 픽셀은 타일 틈에 가려진 채로 그렸다. 온전한 전조등은 밑의 타일이 모두 있을 때만 나오므로 문제가 없다.

미리보기: `preview_…_tracks`(왼쪽 앞, 오른쪽 뒤, 네 군데 궤도), `_skirts`(스커트, 현가장치, 둘 다, 궤도까지), `_engine`, `_fittings`(램프, 해치, 전조등을 한꺼번에), `_brat`(타일 일부가 빠진 모습, 모두 빠진 모습). 엔진과 해치가 보이게 포탑을 돌려 놓은 것이 있다.

포탑 (바로 위에서 본 북향 그림. 게임에서 돌려 쓴다)

| `sprite/tan/parts/` | 움직임 |
|---|---|
| `m2a4_turret`, `m2a4_full_turret` | 포탑 몸통. 아래 부품은 빠져 있다 |
| `gun` | 포신. 뒤로 밀면 반동 |
| `tow_stowed`, `tow_deployed` | TOW 발사기를 접은 상태와 펼친 상태. 둘 중 하나만 쓴다 |
| `gunner_sight` | 포수 조준경. 움직이지 않지만 파손되면 바꿔야 해서 나눴다 |
| `civ` | 전차장 조준경. 따로 돈다 |
| `ifl_launcher_r`, `ifl_launcher_l` | 아이언 피스트 앞, 뒤 발사기. 따로 돈다. 풀 장착형에만 쓴다 |
| `smoke_launchers` | 양쪽 연막탄 발사기. 포탑 밑에 가려지는 부분은 지워져 있다 |
| `gun_broken`, `tow_broken`, `gunner_sight_broken`, `smoke_launchers_broken`, `ifl_launcher_r_broken`, `ifl_launcher_l_broken` | 파손 모양. 같은 이름의 온전한 그림 대신 같은 자리에 그린다 |

- 부품마다 채움(`이름.png`)과 검은 윤곽(`이름_outline.png`)이 있다. **윤곽을 모두 먼저 그리고 그 위에 채움을 그린다.** 그래야 부품이 돌아가도 이음새에 검은 선이 끼지 않는다. 채움 순서는 `gun` → 포탑 → `smoke_launchers` → `gunner_sight` → TOW → 발사기 → `civ`.
- 부품 그림의 한가운데가 회전축이다. `layers.json`의 `offset_pixels`는 포탑 축에서 그 회전축까지의 거리(북향, 오른쪽·아래가 +), `rest_degrees`는 평소 각도(북쪽에서 반시계), `canvas`는 그림 크기다. 배율은 모두 1024px = 7.9 unit.
- `layers.json`의 `turret_pivot_pixels`: 방향별로 포탑 축이 놓일 차체 그림의 픽셀 위치.
- `m2a4[_full]_turret_<방향>.png`: 위 부품을 평소 자세로 합친 포탑. 나누어 쓰지 않을 때 쓴다.
- `preview_…_moved.png`: 발사기, 조준경, TOW, 포신, 해치, 램프를 모두 움직인 미리보기.
- `preview_…_turret_damage.png`: 포탑 장비를 하나씩, 그리고 한꺼번에 부순 미리보기.
- 가는 채찍 안테나는 게임 크기에서 1px이 안 되고 윤곽선만 부풀려서 그림에서 뺀다. 뒤쪽 안테나는 받침만 보인다.
- 나누는 방식은 `Helodrace-LobosArsenal`의 기존 M2A4 레이어를 참고했다. 전차장·포수 해치는 닫힌 채로 두었고, 조종수 해치도 여는 상태 없이 온전과 파손뿐이다. 셋 다 경첩 축이 없다.

## 게임 연결

`Helodrace-LobosArsenal`의 M2A4(`HDA_M2A4Bradley`)가 이 그림을 쓴다. 모델이나 채색을 바꾸면 다시 빌드한 뒤 돌린다.

```powershell
pwsh game.ps1
```

`sprite_render.py --game`으로 기본형과 풀 장착형을 상태별로 렌더하고, `game_export.py`가 조각 그림, 잔해, 메뉴 그림, `M2A4Art.xml`을 쓰고 두 Def의 그리기 크기와 위치를 고친다. 앞의 `sprite/` 그림은 쓰지 않는다. 조각이 나오는 조건과 장갑 판정과의 차이는 그 저장소의 `Docs/M2A4/LOWPOLY-ART-20261228.md`에 있다. 옛 생성기 `../VehicleRuntime/package_bradley_kits.py`를 돌리면 이 그림을 덮어쓴다.

## 검사 결과 (2026-12-28)

- 다시 빌드해도 GLB, 텍스처가 바이트까지 같다.
- GLB를 다시 열어 확인: 피벗 위치, 재질 하나, 탈착 장비는 풀 장착형에만 있음, 새 부품에 열린 모서리나 뒤집힌 면 없음, 포탑을 90° 돌리면 포탑 부품만 따라옴.
- 포탑을 15°씩 한 바퀴 돌려 차체와 닿는 곳이 없음을 확인했다. 처음에는 포탑 연막탄 발사기가 새 지붕 해치에 닿아서 해치를 낮췄다.
- 움직이는 부품을 하나씩 전체 범위로 움직여 다른 부품과 새로 닿는지 확인했다. 발사기 2기와 조준경은 15°씩 한 바퀴, TOW 발사기와 지붕 해치는 끝까지 걸리는 곳이 없다. **온전한 램프는 45°부터 뒤쪽 견인 고리(`tow_shackle_rear_*`, 바탕의 `base_242`)와 겹친다.** 고리가 램프 위에 얹힌 것처럼 보여 그대로 두었다.
- 파손 궤도: 열린 모서리와 뒤집힌 면이 없고 땅 아래로 내려가지 않는다. 온전한 궤도를 레이어로 합친 그림은 나누기 전 그림과 같다(이미지당 최대 6픽셀 차이).
- 스커트와 현가장치: 파손 부품에 열린 모서리와 뒤집힌 면이 없고 땅 아래로 내려가지 않는다. 궤도, 스커트, 현가장치, 엔진룸, 포탑 장비의 파손 부품을 한꺼번에 써도 서로 닿지 않는다. 온전한 스커트와 바퀴를 레이어로 합친 그림은 나누기 전 그림과 같다(이미지당 최대 42픽셀 차이).
- 엔진 덮개를 레이어로 합친 온전한 그림은 떼어 내기 전 그림과 같다(이미지당 최대 23픽셀 차이).
- 파손된 엔진룸: 열린 모서리와 뒤집힌 면이 없다. 포탑을 5도씩 한 바퀴 돌려도 온전하거나 부서진 포탑 장비와 닿지 않는다. 포신을 숙이면 들린 배기구 덮개에 8도에서 닿는다. 온전한 차량도 센서 상자에 9도에서 닿는다.
- 램프, 해치, 전조등, 연막탄 발사기의 파손 모델: 열린 모서리와 뒤집힌 면이 없다. 포탑을 5도씩 한 바퀴 돌려도 램프와 해치, 전조등이 온전하거나 부서진 포탑 장비와 닿지 않고, 부서진 발사기도 차체에 닿지 않는다.
- 나눈 그림을 `order`대로 합친 것과 통째로 찍은 것을 부품 번호로 비교했다(`verify_layers.py`: 온전한 차, 많이 부서지고 타일 1/3이 빠진 차, 스커트가 모두 부서진 차. 네 방향, 2048px). 기본형은 한 픽셀도 다르지 않고, 풀 장착형은 차량 면적의 0.2% 안에서 다르다. 남은 차이는 서로 맞물린 뒤끝 타일 한 쌍과 타일에 박힌 전조등 발치다.
- 파손된 포탑 장비: 열린 모서리와 뒤집힌 면이 없다. 포탑을 한 바퀴 돌려도 차체에 닿지 않고, 부서진 아이언 피스트를 어느 방향으로 돌려도 옆 부품에 걸리지 않는다.
- `parts/`의 파일만으로 `layers.json`대로 조립하면 합친 포탑 그림과 픽셀까지 같다. 윤곽이 그림 밖으로 잘린 것도 없다.
- 전손 모델 4개: 더한 부품에 열린 모서리 없음, 땅 아래로 내려간 부품 없음, 램프·지붕 해치·떨어진 반응장갑 말고는 제자리, 유폭 포탑은 차체 지붕에 닿아 있고 포탑 몸체 중심이 지붕 안쪽에 있음, 그림 밖으로 잘린 것 없음. 다시 빌드해도 GLB와 JSON이 바이트까지 같다.
- 게임 안 확인: `Helodrace-LobosArsenal`의 `Tools/Run-Game17Checks.ps1 -Case BradleyKits`. 결과는 아스널의 문서에 적었다.
- 하지 않은 것: Blockbench에서 열어 보기.
