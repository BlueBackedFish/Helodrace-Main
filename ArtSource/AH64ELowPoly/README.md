# AH-64E 로우폴리 (새로 모델링)

`../MH60MLowPoly`와 같은 축척·축·도색 문법의 AH-64E 아파치. 2026-12-29 제작. 원본을 줄이는 방식이 아니라 **레퍼런스로만 보고 새로 만들었다**.
지금은 모델과 기본 그림까지다. 역할(근접항공지원/직접 조종), 파손·추락 그림, 게임 연결은 정하지 않았고 게임의 `Textures`·`Defs`·`Source`에는 아무것도 넣지 않았다.

- 레퍼런스: `ah-64e-apache-guardian.zip`의 `Apache.fbx`. 단면과 정투영 렌더에서 치수를 읽어 `parts.py`에 적었다. 원본의 꼭짓점·면·텍스처·표식은 복사하지 않았다.
- 레퍼런스는 **좌우가 뒤집혀 있고**(글자가 거꾸로이고 꼬리 회전익이 우현에 있음) 0.7° 돌아가 있었다. 바로잡은 뒤 쟀으므로 꼬리 회전익은 좌현이다.
- 레퍼런스에는 롱보우 레이더가 없다. 공개된 치수를 찾지 못해 **덮개 크기(지름 약 1.44 m, 높이 약 0.61 m)는 추정값**이다.
- 규격: 1 m = 0.875 unit, 1 unit = 16 px, 보간 없음. 축(Blender): 앞 +Y, 우현 +X, 위 +Z. 원점은 주로터 축 아래 지면.

## 빌드

저장소 루트에서 실행한다.

```powershell
& "C:\Program Files\Blender Foundation\Blender 5.1\blender.exe" -b --factory-startup -P ArtSource/AH64ELowPoly/build_model.py
& "C:\Program Files\Blender Foundation\Blender 5.1\blender.exe" -b --factory-startup -P ArtSource/AH64ELowPoly/check_motion.py
& "C:\Program Files\Blender Foundation\Blender 5.1\blender.exe" -b --factory-startup -P ArtSource/AH64ELowPoly/sprite_render.py -- ArtSource/AH64ELowPoly/model/ah64e_hellfire.glb .temp/ah64e_layers_hellfire
python ArtSource/AH64ELowPoly/sprite_compose.py .temp/ah64e_layers_hellfire Hellfire
& "C:\Program Files\Blender Foundation\Blender 5.1\blender.exe" -b --factory-startup -P ArtSource/AH64ELowPoly/sprite_render.py -- ArtSource/AH64ELowPoly/model/ah64e_mixed.glb .temp/ah64e_layers_mixed
python ArtSource/AH64ELowPoly/sprite_compose.py .temp/ah64e_layers_mixed Mixed
python ArtSource/AH64ELowPoly/compare.py
```

`check_motion.py`(`-- rotor|tail|gun|sensors`)와 `sprite_render.py`(끝에 `top|east|west|parts`)는 나눠서 동시에 돌릴 수 있다.

| 파일 | 내용 |
|---|---|
| `parts.py` | 기체 형상, 피벗(`PIVOT`), 계층(`PARENT`), 장착대 위치(`STATION`). 치수는 m |
| `arms.py` | 무장과 배치(`WEAPONS`, `LOADOUTS`), 헬파이어 자리(`MOUNTS`) |
| `style.py` | 팔레트와 채색 규칙 |
| `build_model.py` | GLB·OBJ·BLEND·텍스처·`report.json`. 열린 모서리·뒤집힌 면·넓이 0인 면을 검사한다 |
| `check_motion.py` | 움직이는 노드를 범위 끝까지 돌려 기체·무장과 닿는지 검사한다 |
| `sprite_view.py`, `sprite_render.py`, `sprite_compose.py` | 시점, 레이어 렌더, 그림 합성과 레일 위치표 |
| `compare.py` | 게임의 MH-60M DAP 그림과 같은 배율로 나란히 놓은 그림 |
| `geom.py` | 모델링 도구. `../MH60MLowPoly`의 사본 그대로 |
| `outline.py` | 윤곽선과 축소. 같은 폴더의 사본이며 `grow`만 채워진 영역에서 계산하게 바꿨다(결과 동일) |

## 삼각형

| 파일 | 안쪽 | 바깥쪽 | 날개끝 | 삼각형 |
|---|---|---|---|---|
| `ah64e_no_radar.glb` | - | - | - | 5,794 |
| `ah64e.glb` | - | - | - | 6,058 |
| `ah64e_hellfire.glb` | M299 (빈 레일) | M299 (빈 레일) | - | 7,594 |
| `ah64e_mixed.glb` | M299 (빈 레일) | M261 | - | 8,674 |
| `ah64e_rockets.glb` | M261 | M261 | - | 9,754 |
| `ah64e_escort.glb` | M299 (빈 레일) | M261 | ATAS | 9,938 |
| `ah64e_dagr.glb` | M299 + DAGR | M261 | - | 11,362 |

`no_radar`만 레이더가 없다. MH-60M DAP은 무장에 따라 9,282~13,314이다. 텍스처는 256px 한 장, 재질 한 개다.

## 노드와 부품

피벗은 m 단위이고 전체 값은 `model/report.json`의 `pivots_m`에 있다.

| 노드 | 피벗 (x, y, z) | 움직임 | 부품 |
|---|---|---|---|
| `fuselage` | 0, 0, 0 | 고정 | 동체(`hull`, `spine`), 좌우 장비실(`bay_l/r`, 왼쪽이 더 높음), 엔진(`nacelle`, `engine_cowl`, `suppressor`, `engine_scoop`), 날개와 파일런, 수직꼬리날개, 착륙장치 다리, 경보·플레어 장비 |
| `main_rotor` | 0, 0, 3.80 | Z | 날개 4장, 허브, 댐퍼, 스와시플레이트 |
| `radar` | 0, 0, 4.18 | 붙이고 뗌 | `radar_dome`, `radar_neck` |
| `tail_rotor` | -0.74, -8.77, 3.60 | X | 65°로 엇갈린 날개 2쌍 |
| `stabilator` | 0, -8.55, 1.85 | X | `stabilator_wing` |
| `tads` | 0, 4.53, 1.50 | Z | 기수 조준장비 |
| `pnvs` | 0, 4.36, 1.90 | Z | 기수 위 야간 관측장비 |
| `gun` → `gun_pitch` | 0, 2.45, 1.08 → 0, 2.45, 0.64 | Z → X | 받침·급탄로 → 30 mm 기관포 |
| `wheel_l/r`, `wheel_tail` | ±1.00, 1.15, 0.31 / 0, -9.06, 0.72 | X | 바퀴 |
| `hp_inner_l/r`, `hp_outer_l/r`, `hp_tip_l/r` | ±1.55 / ±2.30 / ±2.70 | 무장 교체 | 아래에 무장이 달린다. M299에는 빈 노드 `hellfire_mount_1~8_l/r`(안쪽 1~4, 바깥쪽 5~8)이 있다 |

## 무장

- 게임에 이미 있는 헬파이어, 히드라 70, AGR-20A, 스팅어 미사일은 만들지 않았다. M299, M261, DAGR, ATAS는 `../MH60MLowPoly/arms.py`의 형상을 그대로 가져왔다.
- MH-60M의 M310, M260, 고정식 M230은 쓰지 않는다. 기관포는 기수 아래 포탑으로 따로 있다.
- 헬파이어는 게임의 `HD_AGM114K_proj_off`를 레일 위치에 한 발씩 올린다. 쏜 미사일을 그리지 않으면 빈 레일이 드러난다. `Hellfire` 16발, `Mixed` 8발이고 바깥쪽부터 쏜다.

## 채색

- MH-60M의 사용자 결정을 따른다: 이어진 면은 한 색, 날개 윗면은 동체보다 밝게, 파일런·발사대는 어둡게, 유리는 `#33424a`, 옆면 패널선 없음. 부대 표식과 로고는 없다.
- 2026-12-29 사용자 결정: 탄색에 가깝던 도색을 **살짝 어두운 FDE**로 바꿨다. `tones((1, .84, .62), 52, 198)`이고 MH-60M과 항상 같은 값을 쓴다(정하는 곳은 `../MH60MLowPoly/style.py`). 면마다 고르는 단계와 다른 색표는 그대로다.
- 등줄기(`spine`)는 엔진 덮개보다 한 단계 밝고, 수평안정판은 한 단계 어둡다.
- 레이더와 기관포의 윤곽선은 5px로, 기체 바깥 윤곽선(13px)보다 가늘다. 같은 굵기로 두르면 위에서 과녁처럼 보인다.

## 그림 (`sprite/`)

위와 양 옆(지평선 위 45°). 1024px = 16칸, 50.25 px/m로 게임의 MH-60M DAP과 같다.

- `HD_AH64E_<배치>_`: `Outline`, `Body`, 측면은 `East`·`West`를 붙이고 가까운 쪽 무장 `NearInner`·`NearOuter`가 더 있다. `UI`는 메뉴용 완성 그림이다.
- 배치와 상관없이 함께 쓰는 것: `HD_AH64E_{,East,West}Radar`, `Gun`, `MissileOutline`, `Rotor1~4`, `TailRotor1~4`.
- 그리는 순서(위): 미사일 테두리 → `Outline` → `Gun` → 미사일 → `Body` → 꼬리 회전익 → 주로터 → `Radar`.
- 그리는 순서(측면): 미사일 테두리 → `Outline` → 먼 쪽 미사일 → (동) 꼬리 회전익 → `Body` → (서) 꼬리 회전익 → 안쪽 미사일 → `NearInner` → 바깥쪽 미사일 → `NearOuter` → 주로터 → `Radar`.
- `rails_<배치>.json`: 레일·회전익·기관포의 위치와 크기(칸 단위), 발사 순서.
- 미리보기: `preview_<배치>_top.png`, `preview_<배치>_side.png`(남은 발수별), `preview_beside_mh60m.png`(왼쪽 MH-60M DAP, 오른쪽 아파치). 3D 모습은 `model/preview.png`(위 hellfire, 아래 mixed. 빌드가 다시 만들지 않는다).
- 기관포는 동체 아래에 있어 정면을 향하면 위와 옆 어디서도 거의 보이지 않는다. 옆으로 돌리면 위에서 본 그림에서 포신 끝만 나온다. 측면용으로 도는 기관포 그림은 없다.

## 검증 (2026-12-29)

- 모든 배치에서 열린 모서리·뒤집힌 면·넓이 0인 면·겹친 이름 없음.
- 레퍼런스와 윤곽 일치도(IoU, 로터·마스트·선 안테나 제외): 옆 0.939, 위 0.955, 앞 0.893.
- 움직임: 주로터와 꼬리 회전익 한 바퀴, TADS ±120°, PNVS ±90°, 기관포 좌우 90°와 +11°~-60°를 모든 무장과 헬파이어를 단 상태로 돌려 기체·무장과 닿지 않음. 주로터 원과 꼬리 회전익 원의 간격은 0.036 m다. 각도 범위는 검사에 쓴 값이다.
- 예외: 휘는 급탄로(`gun_chute`)와 기관포 사이, PNVS와 그것이 얹힌 받침(`sensor_shelf`) 사이의 접촉은 검사에서 뺐다. 급탄로는 포를 내리면 포미와 겹친다.
- 레이어를 겹친 그림이 한 번에 렌더한 그림과 모든 픽셀에서 일치함(채널 차이 2 이하, `Hellfire`·`Mixed`의 위·동·서). 어긋나면 `sprite_compose.py`가 멈춘다.
- GLB를 다시 읽어 노드 계층과 삼각형 수를 확인하고, 렌더와 미리보기를 눈으로 확인했다.
- 색을 바꾼 뒤 모든 GLB의 노드·삼각형, `report.json`, 레일 위치표, 모든 그림의 투명도가 그대로이고, 면마다 뽑은 표본이 옛 단계에서 같은 번호의 새 단계로만 바뀌었음을 비교로 확인했다. 발사대 위 미사일은 확대해 보아 전과 같이 구분된다.

**확인하지 않은 것**: 게임 안에서의 모습, Blockbench에서 열기, 수평안정판과 바퀴의 회전. `rockets`·`dagr`·`escort`는 모델만 있고 그림은 만들지 않았다. `ART_BRIEF.md`는 MH-60M과 같이 이 문서로 대신한다.

## 단순화·차이

- 주로터 축은 수직이다(레퍼런스는 조금 기울어 있음).
- 조종석 내부는 없고 유리는 불투명하다. 유리창은 큰 판으로 합쳤다.
- 선 안테나와 대기 자료 막대는 1px보다 가늘어 그림에서 뺐다. 모델에는 있다.
- 로켓포드와 ATAS 관은 비어 있거나 막힌 모습이고 탄두는 없다.
