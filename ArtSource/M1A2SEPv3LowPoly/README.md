# M1A2 SEPv3 저폴리 모델과 스프라이트

`ArtSource/M1A2SEPv3`를 대신할 새 아트다. 옛 폴더는 그대로 둔다. 아직 아스날에 넣지 않았다. 넣을 때 렌더러가 지원해야 할 것은 `RENDERER_NEEDS.md`에 있다.

## 참고 자료

모양·비율·장비 배치만 재서 `parts.py`에 손으로 다시 만들었다. 원본 메시와 텍스처는 결과물에 없다.

- 주 자료: `.texture/ref/m1a2-sep-v3-abrams-all-armor-broken-arrow/source/M1A2_SEPv3_Lineup.zip` (실제 미터 단위, 차체 7.91 m). 여섯 구성이 차체와 포탑을 공유한다: 기본, TUSK I, TUSK II, Trophy, TUSK I + Trophy, TUSK II + Trophy.
- 보조 자료: `ext/m1a2/m1a2_sep3_0.obj`는 부품 목록만 확인했고 치수는 쓰지 않았다.
- 파손 모양은 지어낸 것이며 실물 사진과 대조하지 않았다.

## 현재 상태

기본형(맨 SEPv3)과 떼었다 붙이는 키트 세 묶음이 있다. 구성은 2026-12-29에 사용자가 정했다: 기본형은 그대로, 키트는 TUSK I, TUSK II, 트로피 모두.

| 항목 | 값 |
|---|---|
| 기본형 | 146부품, 삼각형 14,434개 |
| 파손 부품 | 27개, `model/m1a2_damage.glb` |
| 키트 부품 | 134개, `model/m1a2_kit_tusk1.glb`, `m1a2_kit_tusk2.glb`, `m1a2_kit_trophy.glb` |
| 잔해 | 전소 `model/m1a2_burnt.glb`, 유폭 `model/m1a2_blown.glb`. 키트를 뺀 삼각형 15,112개와 16,008개 |
| 좌표 | 미터, +X 오른쪽, +Y 앞, +Z 위, 지면 0 |
| 배율 | 117.6 px/m. 차체 1024 px = 6.5칸 = 8.71 m로 M2A4와 같다. 포탑은 포신 때문에 같은 배율의 1536 px |
| 시점 | 차체는 64도에서 본 네 방향, 포탑은 바로 위 |

## 움직이는 부품

`turret`이 차체에, `gun`·`citv`·`loader_mg`·`crows`·`commander_hatch`·`loader_hatch`가 포탑에, `driver_hatch`가 차체에 달린 독립 노드다. 피벗은 `parts.py`의 `PIVOT`, 해치가 열리는 축과 각도는 `SWING`에 있다. 조종수 해치는 먼저 6 cm 들린 뒤 옆으로 돈다.

## 부품 교체표

| 그림 | 게임 부품 | 상태 |
|---|---|---|
| `track_<left/right>_<front/rear>` | `leftTrackFront` 등 4개 | 정상, `_broken`, `_suspension`, `_broken_suspension` |
| 위 그림에 포함 | `leftSuspension`, `rightSuspension` | 궤도 그림의 `_suspension` 변형 |
| `skirt_<left/right>_<front/rear>` | 현재 게임에 없음 | 정상, `_broken` |
| `engine_deck` | `engineDeck` | 정상, `_broken` |
| `driver_hatch` | `driverHatch` | 정상, `_open`, `_broken` |
| `headlight_<left/right>` | `leftHeadlight`, `rightHeadlight` | 정상, `_broken` |
| `gunner_sight` | `gunnerSight` | 정상, `_broken` |
| `citv` | `commanderSight` | 정상, `_broken` |
| `smoke_launchers` | `smokeLaunchers` | 정상, `_broken` |
| `gun` | `m256` | 정상, `_broken` |
| `loader_mg` | `loaderM240` | 정상, `_broken` |
| `crows` | `crows` | 정상, `_broken` |
| `blowout_panels` | `ammo120` | 정상, `_broken` |
| `commander_hatch`, `loader_hatch` | 현재 게임에 없음 | 정상, `_open` |

그리는 순서: 모든 `_outline` → `hull` → `sprite/layers.json`의 `hull_order.<방향>` → 포탑도 같은 방식으로 `turret_order`. 그 방향에서 완전히 가려지는 부품은 파일이 없으니 건너뛴다. `citv`·`loader_mg`·`crows` 그림은 자기 회전축이 그림 가운데이고 위치는 `parts.<이름>.offset_pixels`에 있다. 안테나 채는 1 px보다 가늘어 그림에서 뺐다.

## 키트

형상은 `parts_kits.py`에 있다. 어떤 구성에 어떤 그림이 들어가는지는 `sprite/layers.json`의 `kits`에 있다.

| 묶음 | 그림 | 내용 |
|---|---|---|
| TUSK I | `arat1_<left/right>_01`~`15` | 스커트 앞의 납작한 반응장갑. 한 장이 노드 하나, 01이 맨 앞 |
| | `arat_rail_<left/right>_<front/rear>` | 타일을 거는 가로대와 앞뒤 끝 쐐기 |
| | `commander_shield`, `loader_shield`, `loader_mg_shield` | 두 해치 둘레의 방패. 마지막 것은 M240과 함께 돈다 |
| | `gun_m2` | 주포 위 M2. 정상, `_broken` |
| | (그림 없음) `belly_armour` | 하부 장갑. 이 시점에서는 보이지 않아 모델에만 있다 |
| TUSK II (TUSK I에 더함) | `arat2_<left/right>_<upper/lower>_01`~`15` | 휜 반응장갑 두 줄. 01~08이 앞 스커트, 09~15가 뒤 스커트에 걸린다 |
| | `arat2_end_<left/right>_<front/rear>` | 앞뒤 마감 |
| | `arat_t_<left/right>_1`~`7`, `arat_t_frame_<left/right>` | 포탑 옆 타일과 받침 |
| | `jammer` | 뒤 바구니 마스트 위의 원통 안테나 |
| 트로피 | `trophy_<left/right>` | 포탑 양옆 능동방어 장치. 정상, `_broken`. 달면 포탑 옆 타일은 뺀다 |

- 그림은 `sprite/kits/<방향 또는 top>/`에 잘라 두었고 놓을 자리(캔버스 왼쪽 위 기준)는 `layers.json`의 `kit_places`에 있다. 순서는 `hull_order`, `turret_order`에 함께 들어 있다.
- 타일이 터지면 그 그림과 윤곽선을 빼면 된다. 뒤의 가로대와 스커트가 드러난다.
- 스커트가 부서지면 거기 걸린 타일도 함께 없어진다. 표는 `layers.json`의 `removes`다.
- 뺀 것: 주포 위 M2로 가는 전선(이 크기에서 잡티가 됨), 타일 윗변의 고정쇠.

## 잔해

형상과 없어지는 부품 목록은 `parts_wreck.py`에 있다. 모양은 지어낸 것이며 실물 사진과 대조하지 않았다.

| 상태 | 내용 |
|---|---|
| `burnt` 전소 | 제자리에서 다 탔다. 해치가 열려 있고 블로아웃 패널로 탄약이 빠져나갔다. 앞쪽과 스커트는 그을리기만 했다 |
| `blown` 유폭 | 차체 안쪽이 터져 포탑 링 둘레가 찢어지고, 포탑이 엔진덱 위에 옆으로 얹혔다. 주포가 부러지고 궤도, 바퀴, 스커트 일부가 떨어졌다 |

- 그림은 `sprite/wreck/`에 있다. 차체 `<상태>_hull_<none/tusk1/tusk2>_<방향>.png`는 윤곽선까지 한 장이고 온전한 차체와 캔버스와 자리가 같다. 포탑 `<상태>_turret_<구성>.png`와 `_outline.png`는 그림 가운데를 축으로 돌려 그린다.
- 달고 있던 키트에 맞는 그림의 짝은 `wrecks.json`의 `worn`, 포탑 자리와 각도는 `wrecks`에 있다. 각도는 반시계 방향이고 차체 방향에 더한다. 그리는 순서는 차체, 포탑 윤곽선, 포탑이다.
- 반응장갑은 전소에서 일부, 유폭에서 더 많이 빠진다. 빠지는 타일은 고정이라 맞은 타일과 다를 수 있다.

## 다시 만들기

```powershell
& 'C:\Program Files\Blender Foundation\Blender 5.1\blender.exe' -b --factory-startup -P build_model.py
& 'C:\Program Files\Blender Foundation\Blender 5.1\blender.exe' -b --factory-startup -P verify.py
pwsh sprites.ps1
python sprite_compare.py sprite/preview_compare.png
pwsh wrecks.ps1
```

`sprites.ps1`은 `-Views`와 `-Share base|kits`로, `wrecks.ps1`은 `-State burnt|blown`으로 바뀐 것만 다시 렌더한다. 이때 `-Temp`에 전에 쓴 폴더를 준다.

## 게임에 넣기

```powershell
python game_export.py C:/Users/human/Documents/GitHub/Helodrace-LobosArsenal
```

`sprite/`의 그림을 아스날의 `Textures/Vehicles/M1A2SEPv3`와 `Defs/Vehicles/M1A2SEPv3Art.xml`로 옮긴다. 그 텍스처 폴더에 있던 다른 그림은 지운다. `--tiles`를 붙이면 아무것도 쓰지 않고 반응장갑 타일, 구획, 무기의 자리만 찍는다. 축이나 포구가 바뀌면 이 값으로 `M1A2SEPv3.xml`을 맞춘다. 게임 쪽 설명은 아스날의 `Docs/VehicleVisuals.md`에 있다.

## 검사한 것

- 모든 부품이 닫혀 있고 뒤집힌 면이 없다. GLB를 다시 열어 이름, 부모, 피벗을 확인했다.
- 포탑을 5도씩 한 바퀴 돌려도 차체와 닿지 않는다. 정상·파손 부품과 키트를 모두 넣고 검사했다. 수평 포신과 엔진덱 사이 여유는 5 mm 이상 10 mm 미만이다.
- `citv`와 `crows`는 한 바퀴, 포신은 +20도에서 -10도까지(포탑 정면) 새로 닿는 곳이 없다.
- 레이어를 순서대로 겹친 그림과 한 번에 렌더한 그림을 부품 번호로 비교했다. 차체 네 방향과 포탑, 정상·파손·혼합, 키트 다섯 구성, 타일이 빠진 상태에서 최대 0.13 % 차이이고 허용치는 0.2 %다.
- 잔해 GLB를 다시 열어 모든 부품이 닫혀 있는지, 지면 아래로 내려간 부품이 없는지, 옮기지 않은 부품이 제자리인지 확인했다. 전소 포탑은 차체와 닿지 않고, 유폭 포탑은 차체 위에 얹혀 있으며 무게중심에 가까운 포탑 몸체의 가운데가 차체 위에 있다.
- 미리보기 `sprite/preview*.png`를 눈으로 확인했고, M2A4와 `../M8AGSLowPoly`의 M8, 게임에 있는 M1A2를 같은 칸당 픽셀로 비교했다.

## 남은 점과 하지 않은 검사

- 장전수 M240과 CROWS는 제자리에서 다 돌지 못한다. 시계 방향을 +로 하면 M240이 닿지 않는 정면 구간은 방패가 없을 때 -130 ~ +50도, TUSK에서 -50 ~ +20도다. CROWS는 방패가 없으면 한 바퀴, TUSK에서 -110 ~ +110도다. 닿는 곳은 `RENDERER_NEEDS.md`에 있다. 게임에서는 사격 범위를 제한하지 않는다(2026-12-29 사용자 결정).
- 장전수 해치는 M240이 정면을 볼 때 20-50도 구간에서 총을 스친다. 완전히 열린 상태는 닿지 않는다.
- 도색(위장 패턴)은 적용하지 않았다.
