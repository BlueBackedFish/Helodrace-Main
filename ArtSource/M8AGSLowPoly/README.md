# M8 AGS(XM8) 로우폴리

2026-12-28 사용자 요청: "…ext에서 XM8도 재작업하자". 브래들리(`../M2A4LowPoly`)처럼 부품마다 온전한 그림과 파손 그림을 바꿔 끼울 수 있게 새로 만들었다.
예전 결과물 `../M8AGS`는 그대로 두었다. 2026-12-29에 아스널의 M8을 이 그림으로 바꾸었다(아래 게임 연결).

![장갑 단계](sprite/preview_levels.png)

## 참고 모델

- `~/Downloads/Dagor-Asset-Explorer-1.0/…/ext/xm8/xm_8_0.obj`(약 20만 면). 모양·비율·장비 배치를 읽는 데만 썼다. 치수를 도면으로 재서 `parts.py`에 손으로 다시 썼고, 원본의 꼭짓점·면·텍스처는 넣지 않았다. 원본도 저장소에 넣지 않았다.
- 윤곽 겹침(1 cm 격자, `compare_reference.py`): LEVEL 1은 옆 94%, 앞 95%, 위 99%. LEVEL 3은 옆 94%, 앞 95%, 위 98%. 차이는 뒤쪽 전화선, 궤도 패드, 뒤 적재함 두께, 아래에 적은 연막탄 위치다.
- 원본은 시제차 XM8이다. M8 제식 도면이나 실차 사진과는 대조하지 않았다.

## 삼각형

| | 부품 | 삼각형 |
|---|---|---|
| LEVEL 1 (기본 차체) | 116 | 17,580 |
| LEVEL 3 | 166 | 19,100 |
| 파손 부품 전체 | 27 | 11,732 |

궤도 마디가 LEVEL 1의 대부분을 차지한다. 색은 20가지고 텍스처는 작은 색표 한 장이다.

## 장갑 단계

**LEVEL 1과 LEVEL 3만 쓴다**(2026-12-29 사용자 결정). 두 단계는 같은 부품에서 조립되고, 추가 장갑은 판·블록 하나하나가 떼어낼 수 있는 모듈이다.

| 단계 | 내용 | 근거 |
|---|---|---|
| LEVEL 1 | 추가 장갑 없음. 낮은 전조등 | 원본에서 `xm_8_mod_2_3` 재질(추가 장갑)을 빼면 나온다 |
| LEVEL 3 | 앞 경사판 타일 9장, 앞코 판, 옆판, 스커트, 뒤쪽 철망, 포탑 볼·지붕 판, 포방패 판, 올라간 전조등, 차체 옆 블록 8개, 포탑 블록 11개 | 원본의 추가 장갑 전체 |

- 원본은 2단계와 3단계를 한 재질로 묶어 두어 둘을 나누는 선이 없다. 그래서 LEVEL 2는 만들지 않는다.
- LEVEL 3의 연막탄 발사기 위치는 추정이다. 원본에서는 오른쪽 것이 블록 안에 묻혀 있어 양쪽 모두 블록 위로 올렸다.

## 부품표

`M8.xml`의 부품 키마다 온전한 그림과 파손 그림이 있다.

| 게임 부품 키 | 그림 단위 | 상태 |
|---|---|---|
| `left/rightTrackFront/Rear`, `left/rightSuspension` | `gear_{left,right}_{front,rear}` | 온전, `_broken`(궤도), `_suspension`(현가장치), `_broken_suspension` |
| `engine`, `transmission`, `cooling` | `engine` (셋이 함께 쓴다) | 온전, 파손 |
| `left/rightHeadlight` | `headlight_*`, LEVEL 3은 `l3_headlight_*` | 온전, 파손 |
| `driverHatch` | `driver_hatch` | 온전, 파손 |
| `cargoHatch` | `loader_hatch` | 온전, 파손, 열림. 게임의 "cargo roof hatch"를 포탑 지붕의 장전장치 덮개로 본 것은 추정 |
| `gunnerSight` | `gunner_sight` | 온전, 파손. 모델은 오른쪽인데 `M8.xml`의 칸은 왼쪽이다. 연결할 때 확인할 것 |
| `m35` | `gun` | 온전, 파손. 반동으로 뒤로 밀려도 되게 통째로 그려 맨 아래에 둔다 |
| `m2hb`, `ammo50` | `m2hb`, `m2hb_ammo` | 온전, 파손 |
| `leftSkirtFront` 등 4개, `leftSmoke`, `rightSmoke` | `skirt_*_*`, `smoke_*`, LEVEL 3은 `l3_smoke_*` | 온전, 파손. 스커트는 LEVEL 3에만 있다. **이 키는 아직 `M8.xml`에 없다.** 요청에 있어 그림만 준비했다 |
| 없음 | `gunner_hatch`, `commander_hatch` | 닫힘, 열림 |

- 동축 M240(`m240`)은 포방패의 구멍만 보여서 따로 나누지 않았다. 차체 안쪽 부품(탄약, 연료, 자동장전장치, 승무원 자리 등)은 그림이 없다.
- 모듈: `l3_nose`, `l3_glacis_{left,right}_1~4`, `l3_glacis_middle`, `l3_screen_{left,right,rear}`, `l3_cheek_*`, `l3_roof_plate`, `l3_mantlet`, `l3_turret_screen`, `l3_hull_{left,right}_1~4`, `l3_turret_left_1~6`, `l3_turret_right_1~5`. 받침판(`l3_plates`, `l3_brackets`)은 LEVEL 3 동안 항상 남는다.
- `l3_glacis_*_2`를 잃으면 그 위의 전조등이, `l3_turret_left_2`/`right_2`를 잃으면 그 위의 연막탄 발사기가 함께 부서진다(`parts.py`의 `BREAKS`).
- 파손 모양은 지어낸 것이다. 실차 사진과 대조하지 않았다. 떨어진 보기륜은 궤도가 온전해도 바닥에 있다.

## 전손 모델

차량을 통째로 갈아끼우는 모델이다. 기본 형상을 사용자가 확정한 뒤 만들었고, 전손 모양도 사용자가 확정했다(2026-12-29). LEVEL 1과 LEVEL 3에 두 상태씩 있고, 규격과 색은 M2A4의 전손과 같다. GLB의 노드는 `wreck_hull`과 `wreck_turret` 둘이고 움직이는 부품은 없다.

| 상태 | 쓰는 때 | 모양 | 삼각형(LEVEL 1 / 3) |
|---|---|---|---|
| `burnt` 전소 | 유폭 없이 파괴됨 | 제자리에서 탔다. 포탑 해치 셋이 열려 속이 검고, 포탑이 살짝 주저앉아 포가 5° 처졌다. 엔진 데크, 조종수 해치, 조준경, 기관총, 왼쪽 전조등은 파손 모델을 쓴다 | 18,504 / 19,904 |
| `blown` 유폭 | 탄약 유폭 | 포탑 자리의 지붕이 터져 속이 드러나고, 포탑은 137° 돌아간 채 엔진 데크에 얹혔다. 자동장전장치 덮개가 날아갔고 포신이 휘어 터졌다. 왼쪽 앞 궤도와 보기륜이 빠졌고 해치와 판이 땅에 흩어졌다 | 18,548 / 19,764 |

- LEVEL 3은 추가 장갑 일부가 떨어져 나갔다. 전소는 6개, 유폭은 왼쪽 앞에 몰려 있다. 목록은 `parts_wreck.py`의 `LOST`다. 타일을 잃으면 그 위의 전조등·연막탄도 부서진다(`BREAKS`).
- 추가 장갑, 앞 경사판, 펜더, 차체 뒤 장비는 그을리기만 했고 나머지는 칠이 탔다.
- 땅의 그을음은 넣지 않았다. 게임의 바닥 얼룩으로 처리하는 쪽이 낫다.
- 모양은 지어낸 것이다. 실차 사진과 대조하지 않았다.

그림은 `sprite/wreck/`에 있다. 캔버스와 중심이 온전한 차량과 같아서 그대로 바꿔 끼운다. **온전한 차량의 레이어와 달리 외곽선이 들어 있다**(M2A4의 전손 그림과 같음).

- `m8_<level1|level3>_<상태>_<방향>.png`: 차체. 궤도와 흩어진 조각까지 한 장이다.
- `…_turret.png`, `…_turret_outline.png`: 포탑과 포. 1536 px이고 가운데가 회전축이다. 외곽선을 먼저 그린다.
- `wrecks.json`: 방향별 포탑 자리(`turret_pivot_pixels`)와 그릴 각도(`turret_rest_degrees`, 반시계). 전소는 부서질 때의 포탑 각도를 그대로 써도 된다. 유폭은 137°가 모델에서 얹힌 각도다.

위에서부터 LEVEL 1 전소, LEVEL 1 유폭, LEVEL 3 전소, LEVEL 3 유폭.

![전손](sprite/preview_wreck.png)

## 회전축

미터, 앞 +Y, 오른쪽 +X, 위 +Z, 원점은 차체 가운데 바닥. GLB는 1 m = 0.875 unit이고 축 노드 이름은 `<이름>_axis`다.

| 축 | 위치 | 얹힌 곳 |
|---|---|---|
| `turret` | 0, 0.019, 1.54 | 차체 |
| `gun` | 0, 1.30, 1.96 | 포탑 |
| `mg_ring` | 0.436, −0.635, 2.41 | 포탑. 기관총 팔이 전차장 큐폴라 둘레를 돈다 |
| `m2hb` | 0.436, 0.11, 2.90 | `mg_ring` |
| `driver_hatch` | 0, 1.385, 1.50 | 차체 |
| `loader_hatch`, `gunner_hatch`, `commander_hatch` | 0, 0.66, 2.41 / 0.615, 0.44, 2.41 / 0.436, −0.95, 2.55 | 포탑 |

## 그림

- 그림의 기준은 1칸 = 1.34 m, 차체 캔버스 1024 px = 6.5칸이다. 게임에서는 `../VehiclePipeline/cell_scale.py`만큼 키운다. 포탑·주포 캔버스는 포구가 길어 1536 px(9.75칸)이고 포탑 축이 가운데다. 기관총은 512 px이고 `mg_ring`이 가운데다.
- 차체는 64° 네 방향, 포탑과 기관총은 바로 위에서 찍어 게임이 돌린다.
- 파일은 채움만 있다. 외곽선은 게임이 만들고 미리보기에만 넣었다.
- `sprite/layers.json`에 그리는 순서(뒤에서 앞으로), 자리, 단계, 부품 조건, 모듈, 포탑 축 픽셀, 포구 위치가 있다. 조건 표기는 M2A4와 같다: 쉼표는 모두, `!`는 부서졌을 때, `+`는 여럿이 합쳐 하나.
- 안테나 채는 1 px보다 가늘어 그림에서 뺐다. 모델에는 있다.
- 색은 `../M2A4LowPoly/style.py`의 탄색 단계와 규칙을 그대로 쓴다. 이어진 면은 한 색이고, 유리는 `#33424a`다. 부대 표식과 로고는 없다. `../AGENTS.md`의 VehiclePipeline·높이 채색 절차는 M2A4와 마찬가지로 따르지 않았다(이후 사용자 결정이 우선).

![M2A4와 크기 비교](sprite/preview_next_to_m2a4.png)
![파손](sprite/preview_damage.png)

## 만들기와 검사

```powershell
python verify.py
```
```powershell
& "C:\Program Files\Blender Foundation\Blender 5.1\blender.exe" -b --factory-startup -P build_model.py
```
```powershell
& "C:\Program Files\Blender Foundation\Blender 5.1\blender.exe" -b --factory-startup -P verify_model.py
```
```powershell
& "C:\Program Files\Blender Foundation\Blender 5.1\blender.exe" -b --factory-startup -P verify_model.py -- --wrecks
```
```powershell
python sprite.py sprite
```
```powershell
python wreck_sprite.py sprite
```
```powershell
python verify_wreck.py
```
```powershell
python preview.py sprite ..\..\..\Helodrace-LobosArsenal\Textures\Vehicles\M2A4
```

| 파일 | 하는 일 |
|---|---|
| `parts.py`, `parts_damage.py` | 형상, 축, 단계, 파손 부품과 대신하는 부품 표 |
| `parts_wreck.py`, `wreck_sprite.py`, `verify_wreck.py` | 전손의 형상, 그림, 검사 |
| `geom.py`, `style.py`, `raster.py` | 모델링 도구, 색, 그리기 |
| `model/m8_level1.glb`, `m8_level3.glb`, `m8_damage.glb`, `m8_<단계>_<전손 상태>.glb`, `m8.blend`, `report.json` | 모델. 파손 GLB는 같은 좌표라 겹쳐 놓고 온전한 부품을 숨기면 된다 |

## 게임 연결 (2026-12-29)

```powershell
python game_export.py ..\..\..\Helodrace-LobosArsenal
```

`game_export.py`가 `Textures/Vehicles/M8`과 `Defs/Vehicles/M8Art.xml`을 만든다. `--modules`는 `M8.xml`에 넣을 장갑 구획 41개를 출력한다. 그리는 코드는 차량 이름을 모르는 공용 코드(`VehicleLayerArt.cs`)이고, 형식과 규칙은 아스널 `Docs/VehicleVisuals.md`에 있다.

- LEVEL 1이 기본 차체고 LEVEL 3은 차량 업그레이드다(사용자 결정). 구획이 부서지면 그 자리의 그림과 방호가 LEVEL 1로 돌아간다.
- 스커트는 차량 부품이 아니라 LEVEL 3의 구획이다. 뒤의 궤도 대신 맞는다.
- 연막탄 발사기 두 개를 차량 부품으로 더했다. 겉모습뿐이고 쏘는 기능은 없다.
- 포수 조준경은 모델을 따라 오른쪽으로 옮겼다.
- 열린 해치 그림은 넣지 않았다. 게임에 해치를 여는 동작이 없다.
- 강하 팔레트와 줄 고리는 아스널 `Defs/Vehicles/HeavyDropArt.xml`에서 0.17칸 위로 옮겨 새 차체의 가운데에 맞췄다. `ArtSource/HeavyAirdrop/package.py`를 다시 돌리면 옛 위치로 돌아간다.
- 게임 검사는 아스널 `Source.Vehicles.Tests/Run-ArmorGameChecks.ps1 -Case M8`이다.

## 확인한 것 (2026-12-28)

- 부품 197개에 열린 모서리, 뒤집힌 면, 넓이 0인 면이 없다.
- 포를 수평으로 두고 포탑을 0.5° 간격으로 한 바퀴 돌려도 차체에 걸리지 않는다. 추가 장갑과 파손 부품을 한꺼번에 얹은 상태에서 가장 좁은 틈은 0.8 cm(포탑과 부서진 조종수 해치)다.
- 포를 +20°로 올리면 한 바퀴 모두 비어 있다. −10°로 내리면 뒤쪽 135°~218° 구간에서 엔진 데크에 닿는다. 앞쪽 ±135°는 비어 있다. 게임 그림은 포의 고저각을 표현하지 않아 영향이 없다.
- 레이어를 순서대로 합친 그림과 한 번에 그린 그림이 같다. 단계 2개 × (온전, 모두 파손, 현가장치 파손+해치 열림, 모듈 일부 없음)을 방향마다 비교했다. LEVEL 1은 차체·포탑 모두 차이 0, 나머지는 가장 큰 차이가 면적의 0.05%다.
- 기관총 레이어도 같은 검사를 온전한 상태에서 했다.
- GLB를 Blender로 다시 열어 축 위치와 삼각형 수를 확인했고, Blender가 그린 다섯 방향의 색이 그림 도구와 픽셀 0.1% 안에서 같다.
- 전손 네 벌: 부품이 모두 닫혀 있다(지붕을 뜯어낸 차체 껍데기 두 개만 뜯어낸 자리가 열려 있고, 다섯 방향에서 비쳐 보이는 곳은 없다). 땅에 떨어진 조각은 땅에 놓였고, 온전한 차량의 색이 남지 않았다. 유폭된 포탑은 차체에 1.5 cm 물려 얹혔고 무게중심이 차체 위에 있다. 전소된 포탑은 주저앉은 만큼 차체와 겹친다. 링 안쪽에서 6.6 cm, 링 밖에서는 처진 포방패가 조종수 해치의 찢어진 덮개를 누르는 자리 등에서 4.8 cm까지이고, 모두 포탑 밑이라 그림에는 보이지 않는다. 그림은 캔버스에서 잘리지 않았고, GLB를 다시 열어 그린 다섯 방향이 그림 도구와 0.1% 안에서 같다.
- 전손을 넣으며 도구를 빠르게 고친 뒤에도 온전한 차량의 GLB는 바뀌지 않았다.
- 미리보기 6장과 실제 해상도 조각을 직접 보았고, 완성된 M2A4 게임 그림과 같은 축척으로 나란히 놓고 보았다.

## 확인하지 않은 것

- 실차 사진·도면과의 대조, 열린 해치의 각도.
- 기관총을 뒤로 돌리면 모델에서는 포탑 뒤 왼쪽의 센서 기둥과 높이가 겹친다. 위에서 본 그림에서는 기관총이 위로 지나간다.
