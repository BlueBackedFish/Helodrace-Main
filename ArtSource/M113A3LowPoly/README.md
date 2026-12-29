# M113A3 로우폴리 (새로 모델링)

`../MH60MLowPoly`와 같은 문법의 M113A3 장갑차. 2026-12-28 사용자 요청: 레퍼런스로만 보고 새로 만들고, 림월드에 어울리게 칠해 방향별 그림까지 낸다.
색은 A안(`fde`)으로 확정했다(2026-12-28 사용자 결정). 게임에서는 Lobos Arsenal의 탑승 차량 `HDA_M113A3_APC`로 쓴다(`Helodrace-LobosArsenal/Docs/M113A3/README.md`).

- 레퍼런스: `m113a3-gulf-war-war-thunder`(사용자 제공, 저장소 밖). 정투영 렌더와 단면에서 치수를 읽어 `parts.py`에 직접 적었다. 원본의 꼭짓점·면·텍스처는 복사하지 않았다.
- 규격: `../LowPolyPipeline/spec.json`과 같은 1 m = 0.875 unit, 1 unit = 16 px, 보간 없음.
- 축(Blender): 앞 +Y, 우현 +X, 위 +Z. 원점은 차체 중앙 지면.

## 빌드

저장소 루트에서 실행한다.

```powershell
$b = "C:\Program Files\Blender Foundation\Blender 5.1\blender.exe"; $d = "ArtSource/M113A3LowPoly"
& $b -b --factory-startup -P $d/build_model.py
& $b -b --factory-startup -P $d/sprite_render.py -- $d/model/m113a3.glb .temp/m113a3_layers
python $d/sprite_compose.py .temp/m113a3_layers
python $d/sprite_preview.py $d/sprite/preview_game.png "M113A3=$d/sprite"
& $b -b --factory-startup -P $d/check_model.py -- mesh
& $b -b --factory-startup -P $d/check_model.py -- outline <레퍼런스 M113A3.obj> <임시 폴더>
```

| 파일 | 내용 |
|---|---|
| `parts.py` | 형상과 피벗(`NODE`). 치수는 m |
| `style.py` | 팔레트(`SCHEMES`)와 채색 규칙 |
| `geom.py` | 모델링 도구. MH-60M 것을 복사해 구멍 뚫린 판(`plate`), 회전 고리, 굽은 관을 더했다 |
| `build_model.py` | `-- <출력 폴더> <색 이름>`으로 다른 색을 만든다 |
| `check_model.py`, `preview.py` | GLB를 다시 여는 검증, 네 방향 미리보기(`노드=각도`로 부품을 움직임) |
| `sprite_view.py`, `sprite_render.py`, `sprite_compose.py`, `sprite_preview.py` | 시점·배율, 층별 렌더, 윤곽선, 게임 그림과의 비교 |
| `package_game.py` | 그림을 Lobos Arsenal `Textures/Vehicles/M113A3/`로 옮기고 포탑 회전축·총구 값을 찍는다 |
| `model/` | `m113a3.glb`(M2 있음), `m113a3_no_m2.glb`(M2 없음), `.obj` / `.blend` / `.png`(128px), `report.json`, `check_mesh.json`, `check_outline.json`, `preview.png`, `preview_moving.png` |
| `sprite/` | 게임용 층 그림, `raw/`는 윤곽선 없는 같은 층, `preview_game.png`, `preview_colours.png`(색 시안) |

## 움직이는 부분

| 노드 | 움직임 |
|---|---|
| `cupola` | 차장 큐폴라 선회(Z) |
| `cupola_hatch`, `driver_hatch`, `cargo_hatch` | 해치 여닫기(X, 음수가 열림) |
| `m2_pintle` / `m2_gun` | M2 거치대 선회(Z) / 고각(X, 양수가 위) |
| `ramp` / `ramp_door` | 뒤 램프(X, 양수가 열림) / 램프 안의 출입문(Z, 램프의 기울기를 따름) |
| `trim_vane` | 앞 파도막이판(X, 음수가 펼침) |
| `wheel_l/r_1~5`, `sprocket_l/r`, `idler_l/r` | 바퀴·기동륜·유도륜 회전(X). 궤도는 고정이다 |

램프와 해치 안에는 바닥·벽·긴 의자·운전석·엔진실 격벽이 있다.
M2는 `.blend`의 `m2` 컬렉션이고 노드 두 개를 통째로 떼면 된다. 큐폴라의 V자 받침대(`m2_bracket`)는 M2가 없어도 남긴다.

## 레퍼런스와 다르게 한 것

- 레퍼런스에는 다른 차량의 텍스처가 섞여 있다. 외부 연료탱크(SIDAM 25), 궤도(M163), 내부(M113A1 TOW)는 이름만 다르고 M113 계열 공통 형상이라 모양을 참고했다. TOW·대공포 같은 다른 차량의 무장은 모델에 없었다.
- 레퍼런스는 기관총이 큐폴라 왼쪽 앞(45.7°)에 있다. 게임에서 큐폴라 축을 중심으로 돌리기 좋도록 해치 정면에 오게 큐폴라를 돌려 두었다. `cupola` +45.7°, `m2_pintle` −45.7°면 레퍼런스 자세다.
- 안테나 4개 중 2개(좌현 중앙, 우현 뒤)만 남겼다. 실차의 안테나 수를 확인한 것은 아니고 단순화다.
- 작은 결속 고리, 볼트, 총열 교환 손잡이, 케이블 일부는 뺐다.

## 채색

- MH-60M의 2026-12-28 사용자 결정을 따른다. 이어진 면은 한 색이고, 톤은 지붕·경사면·벽·아랫면 네 단계로만 정한다. 겹친 부품은 한 단계씩 밝거나 어둡다. 둥근 봉은 둘레 전체가 한 색이다. 옆면에 패널선을 그리지 않는다. 유리는 `#33424a`, 노란 표식은 없다.
- `../AGENTS.md`의 `VehiclePipeline` 규칙 가운데 높이 채색과 곡면 명도 보간은 위 결정과 부딪쳐 쓰지 않았다. 별도 `ART_BRIEF.md` 대신 이 README에 적는다.
- 색: `fde`(A, MH-60M DAP와 같은 색)로 확정했다. 고르지 않은 시안은 `sand`(B, 더 밝은 사막색), `coyote`(C, 지상 화기에 가까운 어두운 FDE).

## 게임용 그림

- `HD_M113A3_<Hull|Cupola|M2>_<north|east|south|west>.png`: 1024px, 지평선 위 64°(기존 차량 차체와 같은 시점). 세 층이 같은 캔버스라 겹치기만 하면 된다. 순서는 Hull → Cupola → M2이고, M2 층을 빼면 M2 없는 변형이다.
- 배기구·운전석·공구가 좌우 비대칭이라 동쪽과 서쪽을 따로 렌더했다. 뒤집어 쓰지 않는다.
- `HD_M113A3_<Cupola|M2>_top.png`: 바로 위에서 본 그림이고 캔버스 중심이 큐폴라 축이다. 게임에서 큐폴라를 임의 각도로 돌릴 때 쓴다.
- 배율은 150 px/m다. Lobos Arsenal에서는 1칸 = 1.04 m(`../VehiclePipeline/cell_scale.py`)에 맞춰 drawSize 6.5719칸으로 쓴다. MH-60M과 같은 세계 배율이면 5.36칸이다. 이때 큐폴라 축(높이 2.0 m)의 픽셀 위치는 north (512, 401), east (558, 443), south (512, 485), west (466, 443)이다.
- 윤곽선은 차체 8px(256px에서 2px), 큐폴라와 M2는 5px(기존 기관총의 0.026칸)이다. 층마다 먼저 두른 뒤 겹친다. MH-60M의 윤곽선(16칸 캔버스에서 13px)은 이보다 훨씬 굵다.
- 화면에서 1px 안팎인 안테나 선과 안테나 보호대는 그림에서 뺐다. 모델에는 있다.

## 이미 있는 M2 그림

- `Textures/Buildings/Security/HeavyMachineGunsFDE/HD_M2HB_{Barrel,Body,Tripod,UI}.png`: 거치형 M2HB. 바로 위에서 본 그림뿐이며 원본은 `../HeavyMachineGuns`다.
- `Textures/Buildings/Security/CROWSII/HD_CROWSII_M2*.png`: CROWS II의 M2. 동서남북과 위에서 본 층이 있지만 원격 무장대에 붙은 모양이다.
- 둘 다 M113의 큐폴라 거치대 모양이 아니고 64° 네 방향이 없어 새로 만들었다. 기존 M2HB는 약 1.29칸/m라 이 차량의 배율(0.785칸/m)보다 약 1.65배 크다. `_top` 자리에 기존 그림을 쓰려면 그만큼 줄여야 한다. 탄통 색은 기존 M2처럼 FDE로 맞췄다.

## 검증 (2026-12-28)

- 삼각형 12,596(M2 없음 12,132), 부품당 최대 400. 한도는 24,000과 400이다.
- GLB 두 개를 다시 열어 열린 모서리 0, 뒤집힌 껍질 0, 재질 1개, `no_m2`에 M2 노드가 없음을 확인했다.
- 노드 23개를 하나씩 30° 돌려 해당 부품만 제 축을 중심으로 움직이는 것을 좌표로 확인했다(`check_mesh.json`). 펼친 모습은 `preview_moving.png`다.
- 레퍼런스와 윤곽 일치도(IoU, 안테나 선 제외, 큐폴라를 레퍼런스 자세로 돌림): 옆 0.956, 위 0.991, 앞 0.970.
- 두 번 빌드해 GLB·OBJ·텍스처·`report.json`·게임용 그림이 바이트까지 같았다. `.blend`는 매번 달라진다.
- 게임 그림과 96·32·16 px/칸으로 나란히 비교했다(`preview_game.png`).
- 하지 않은 것: 게임 안 확인, Blockbench에서 열기.
