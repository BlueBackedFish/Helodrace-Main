# M2A4 브래들리 로우폴리 (M3A3 모델 개조)

2026-12-28 사용자 요청: "m3a3는 기준으로 쓴 모델에 파츠 추가해서 m2a4형식으로 전환해줘".
로우폴리 M3A3(Blockbench)를 스크립트로 불러와 **부품을 빼고 더해** M2A4로 바꾼다. 새로 모델링하지 않았고 바탕 모델 파일은 수정하지 않는다.

기본형과 풀 장착형, 두 가지 색(바탕 모델 색 `base`, 따뜻한 탄색 `tan`)이 있다. **어느 색을 쓸지는 사용자가 아직 정하지 않았다.**

![비교](model/preview.png)

## 바탕 모델과 라이선스

- "Low poly M3a3 Bradley", 제작자 **S1Priv**, 2024-08-21 공개, 23,522 삼각형: https://sketchfab.com/3d-models/low-poly-m3a3-bradley-013cf36644314d1787fa55997729a08f
- 라이선스는 Sketchfab API에서 **CC Attribution(CC BY)** 으로 확인했다. 상업적 사용과 개조가 가능하지만 **제작자를 표시해야 한다.** 이 모델이나 여기서 만든 그림을 배포할 때 제작자, 링크, 라이선스, 개조했다는 사실을 함께 적는다.
- 입력 파일은 `~/Downloads/low-poly-m3a3-bradley/source/model.gltf`이고 저장소에는 넣지 않았다. 빌드할 때 sha256을 확인해 다른 파일이면 멈춘다.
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
pwsh sprites.ps1 -Colour tan -Temp <작업 폴더>
```

`build_model.py`는 `-- --source <model.gltf> --out <폴더>`를 받는다. `verify.py`에는 `model/`의 GLB 이름을 준다. `sprite/preview.png`는 두 색을 같은 `-Temp`로 뽑은 뒤 `python sprite_sheet.py <작업 폴더>`로 만든다.

| 파일 | 내용 |
|---|---|
| `parts.py` | 새 부품의 형상, 뺄 바탕 노드(`REMOVE`), 탈착 장비(`KITS`) |
| `style.py` | 두 색의 팔레트와 채색 규칙 |
| `geom.py` | 모델링 도구(`../MH60MLowPoly/geom.py`를 복사해 `ring`을 더함) |
| `build_model.py` | 바탕을 불러와 개조하고 `model/`에 저장 |
| `verify.py` | 저장한 GLB를 다시 열어 검사 |
| `compare.py` | `model/preview.png`: M3A3 → M2A4 → 풀 장착 |
| `sprite_render.py`, `sprite_compose.py`, `sprites.ps1`, `sprite_sheet.py` | 림월드용 4방향 그림 |
| `model/m2a4_<색>.glb`, `m2a4_<색>_full.glb` | 기본형, 풀 장착형 |
| `model/m2a4_<색>.blend`, `.png`, `report.json` | 편집용 파일, 텍스처, 삼각형 수·피벗·뺀 노드 |

| | 삼각형 |
|---|---|
| 바탕 M3A3 | 23,522 |
| 남긴 바탕 + 새 부품 = 기본형 | 21,548 + 748 = 22,296 |
| 풀 장착형 | 24,824 |

## 부품 목록과 근거

### 뺀 것

| 바탕 부품 | 이유 |
|---|---|
| 잠망경 4개가 박힌 지붕 해치 | M3(기병 정찰형)의 해치다. M2는 해치에 잠망경이 없고 뒤쪽에 따로 있다 [1][6] |
| 렌즈 하나짜리 조종수 카메라 | 3렌즈 카메라로 교체 [1] |
| 앞뒤의 가는 견인 고리 | 보강된 견인부로 교체 [1] |
| 차 옆에 놓인 미사일·발사관 | 차량 부품이 아님 |

### 더한 것: 기본형 (항상 있음)

| 노드 | 내용 | 근거 |
|---|---|---|
| `roof_hatch_frame`, `roof_hatch`, `rear_periscope_1~3` | M2의 각진 병력실 해치와 그 뒤의 잠망경 3개 | [1][6], WARNO 배치 |
| `driver_camera_3lens`, `driver_camera_roof` | 조종수 앞의 3렌즈 카메라 | [1] |
| `hull_sensor_box` | 차체 앞 오른쪽의 검은 창이 달린 넓은 상자 | [1] 사진. 용도는 확인하지 못함 |
| `tow_bracket_*`, `tow_shackle_*` | 두꺼운 견인 받침과 큰 고리, 앞뒤 좌우 | [1] |
| `rear_shoulder_plate_l/r` | 후미등 옆의 골이 진 장갑판 | [1] |

### 더한 것: 풀 장착형 (떼었다 붙였다 할 수 있음)

| 노드 | 붙는 곳 | 내용 | 근거 |
|---|---|---|---|
| `kit_brat` | 차체 | BRAT 반응장갑: 측면 2단, 스커트, 전면 경사판. 조종수 쪽이 낮아 좌우가 다르다 | [2][4] 사진, WARNO 배치 |
| `kit_turret_blocks` | 포탑 | 주포 양옆의 상자 | [4] 사진 |
| `kit_iron_fist` | 포탑 | 아이언 피스트 능동방호: 발사기 2기(오른쪽 앞, 왼쪽 뒤), 감지기 4개 | [3][4] |
| `kit_cooling_unit` | 차체 | 오른쪽 뒤 어깨의 승무원 냉방장치 상자 2개 | [4]. 정확한 모양은 확인하지 못함 |

아이언 피스트와 냉방장치는 정확히는 **M2A4E1**의 장비다. 풀 장착형은 여기에 BRAT까지 더한 구성이며, 실제 차량이 이 셋을 동시에 달았는지는 확인하지 못했다.

### 확인하지 못했거나 일부러 뺀 것

- 궤도와 현가장치: M2A4는 새 궤도(T161)와 보강된 현가장치를 쓴다 [1][5]. 이 해상도(1 unit = 16 px)에서는 구분되지 않고 차고 변화의 수치도 찾지 못해 바탕 그대로 두었다.
- 하부 장갑, 급조폭발물 방해 안테나, 포탑 뒤 바구니 배치, 후미등 받침의 변화는 언급은 있지만 모양을 확정할 수 없어 넣지 않았다.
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

- 바탕과 같은 1 unit = 16 px, 보간 없음. 재질은 하나, 텍스처는 바탕 색 512px, 탄색 2048px.
- 축(Blender): 앞 +Y, 오른쪽 +X, 위 +Z. 차체 중심선은 x = -0.3125다(바탕 모델이 원점에서 치우쳐 있음).

| 노드 | 피벗 | |
|---|---|---|
| `turret` | -0.285, -0.034, 1.522 | 바탕 그대로. 포탑 장비도 이 아래에 있어 함께 돈다 |
| `gun` | -0.219, 1.142, 1.994 | 바탕 그대로 |
| `tow_launcher` | -1.051, 0.488, 2.258 | 바탕 그대로 |
| `ramp` | -0.3125, -1.79, 0.38 | 새로 만듦. 바탕의 문 뼈대는 원점에 있어 경첩 위치에 빈 노드를 두고 묶었다 |
| `ifl_launcher_r` / `_l` | 0.3875, 1.33, 1.97 / -0.7325, -1.03, 2.26 | 발사기마다 따로 돈다 |

## 채색

- `base`: 바탕 텍스처를 그대로 쓰고, 새 부품은 바탕에서 뽑은 색으로 칠했다.
- `tan`: 이어진 면을 한 묶음으로 보고 묶음의 평균 방향으로 한 톤을 고른 뒤 부품 역할로 한두 단계 조정한다. 곡면을 폴리곤마다 다르게 칠하지 않는다. 짧은 패널선 토막과 노란 표식은 없고 유리는 `#33424a`다.
- `ArtSource/AGENTS.md`의 차량 규칙(RimThunder 기준, `VehiclePipeline`, 높이 채색, `ART_BRIEF.md`)은 따르지 않았다. 이 모델은 그 공정이 아니라 `MH60MLowPoly`와 같은 로우폴리 방식이고, 2026-12-28의 로우폴리 채색 결정을 따른다. 부품 자료와 근거는 이 문서가 대신한다.

## 림월드용 그림

`sprite/<색>/`에 1024px, 투명 배경, 검은 윤곽선(1024px에서 8px, 256px에서 2px)으로 들어 있다.

- `m2a4[_full]_<방향>.png`: 포탑을 뺀 차체. 64° 시점의 네 방향을 각각 렌더했다. 좌우가 다른 차량이라 뒤집어 쓰지 않는다.
- `m2a4[_full]_turret_<방향>.png`: 포탑. 바로 위에서 본 그림이고 회전축이 그림 한가운데다.
- `layers.json`: 방향별로 포탑 회전축이 놓일 차체 그림의 픽셀 위치. 1024px = 7.9 unit.
- `preview_m2a4[_full].png`, `sprite/preview.png`: 합친 미리보기.

게임 Def, C#, `Textures/`에는 아직 연결하지 않았다.

## 검사 결과 (2026-12-28)

- 다시 빌드해도 GLB 4개, 텍스처 2개, `report.json`이 바이트까지 같다.
- GLB 4개를 다시 열어 확인: 피벗 위치, 재질 하나, 탈착 장비는 풀 장착형에만 있음, 새 부품에 열린 모서리나 뒤집힌 면 없음, 포탑을 90° 돌리면 포탑 부품만 따라옴.
- 포탑을 15°씩 한 바퀴 돌려 차체와 닿는 곳이 없음을 확인했다. 처음에는 포탑 연막탄 발사기가 새 지붕 해치에 닿아서 해치를 낮췄다.
- 하지 않은 것: 게임 안 확인, Blockbench에서 열어 보기.
