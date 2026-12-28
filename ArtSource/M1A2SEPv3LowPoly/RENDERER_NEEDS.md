# M1A2 SEPv3가 공용 레이어 렌더러에 요구하는 것

2026-12-29 정리. 아스날에는 아직 아무것도 넣지 않았고, 넣는 작업은 사용자가 그림을 확정한 뒤에 한다. `../M8AGSLowPoly/sprite/layers.json`과 현재 `BradleyRenderer`, `BradleyArtDef`를 읽고 비교했다.

각도는 포탑 정면이 0도, 시계 방향이 +다. 거리는 칸(1.34 m)이고 (오른쪽, 앞) 순서다.

## 그림 묶음

| 묶음 | 캔버스 | 회전축 | 붙는 곳 |
|---|---|---|---|
| 차체, 네 방향 | 1024 px = 6.5칸 | - | 차체 |
| 포탑 (주포 포함) | 1536 px = 9.75칸 | 그림 가운데 | 차체의 `turret_pivot_pixels.<방향>` |
| `loader_mg` + `loader_mg_shield` | 1536 px | 그림 가운데 | 포탑 축에서 (-0.3612, -0.4582) |
| `crows` | 1536 px | 그림 가운데 | 포탑 축에서 (0.5485, 0.1642) |
| `citv` | 1536 px | 그림 가운데 | 포탑 축에서 (-0.5851, 0.1590). 무기가 아니므로 돌리지 않고 포탑에 고정해도 된다 |

- 포탑 그림은 북쪽을 보는 한 벌뿐이며 돌려서 그린다. 방향별 그림이 없다.
- 순서: 차체의 윤곽선과 채움을 그린 뒤, 포탑과 자식 포탑의 윤곽선을 모두 먼저 그리고 채움을 `turret_order` 순서로 그린다. 자식 포탑의 윤곽선이 포탑 채움 위에 나오면 안 된다.
- 윤곽선은 채움 알파를 1024 px 기준 8 px 넓힌 것이라 실행 중에 만들어도 같다. 이때 `_outline.png`는 필요 없다.
- `jammer`는 `turret_order`에서 `loader_mg`와 `crows` 사이에 있지만 두 무기가 닿는 거리 밖이라 포탑 묶음에 넣어도 된다.
- 주포 `gun`은 포탑보다 아래에 있고 혼자 반동한다. `gun_m2`는 반동하지 않는다.

포구 위치(자기 축 기준): 주포 (0, 4.0159), `gun_m2` (0, 2.6642, 포탑 축 기준), `loader_mg` (-0.0567, 0.8463), `crows` (0.0149, 0.9328).

## 자식 포탑이 도는 범위

3D 모델에서 5도씩 돌려 잰 것이다. `verify.py`가 `ARC` 줄로 출력한다. 앙각 0도만 쟀다.

| 무기 | 구성 | 닿지 않는 정면 구간 | 정면 구간 밖에서 닿는 곳 |
|---|---|---|---|
| `loader_mg` | 방패 없음 | -130 ~ +50 | 받침이 큐폴라(+75 ~ +135)와 해치 부속(+155 ~ -135), 총이 CROWS 탄통(+55) |
| `loader_mg` | TUSK I 또는 II | -50 ~ +20 | 총과 받침이 장전수 방패(-120 ~ -55, +25 ~ +80), 총에 달린 방패가 큐폴라(+70 ~ +145) |
| `crows` | 방패 없음 | 한 바퀴 | 없음 |
| `crows` | TUSK I 또는 II | -110 ~ +110 | 장전수 총 방패(-115), 전차장 방패(-150 ~ -140, +115 ~ +120, +165 ~ +175) |

- 사격 범위를 이대로 제한할지는 정하지 않았다. TUSK에서 M240이 70도만 쏘게 되므로 사용자가 정한다. 제한하지 않으면 그림에서 총이 방패 위로 겹쳐 지나간다.
- 제한한다면 범위는 포탑 정면 기준이고 키트에 따라 달라져야 한다. 포탑 Def에 고정값 하나로는 부족하다.

## 키트와 조건

필요한 조건은 키트의 AND와 NOT, 부품의 AND와 NOT이다. `BradleyArtLayer.requires`와 `component` 표기로 모두 쓸 수 있다. M8의 `kit`과 `instead_of_kit` 한 개씩으로는 부족하다.

| 레이어 | 키트 조건 | 부품 조건 |
|---|---|---|
| `arat1_*`, `arat_rail_*` | `tusk1` | 걸린 스커트가 멀쩡함 |
| `arat2_*`, `arat2_end_*` | `tusk2` | 걸린 스커트가 멀쩡함 |
| `arat_t_*`, `arat_t_frame_*` | `tusk2,!trophy` | |
| `jammer` | `tusk2` | |
| `commander_shield`, `loader_shield` | `tusk1` | |
| `loader_mg_shield` | `tusk1` | `loaderM240`이 부서져도 남는다 |
| `gun_m2`, `gun_m2_broken` | `tusk1` | 새 부품 `gunM2` |
| `trophy_<side>`, `_broken` | `trophy` | 새 부품 `trophyLeft`, `trophyRight` |

- TUSK II는 TUSK I 위에 단다. `tusk2`면 `tusk1`도 참이어야 한다. 트로피는 둘 중 어느 것과도 함께 달 수 있다.
- 타일은 104장이다: `arat1` 30, `arat2` 60, `arat_t` 14. 타일 하나가 레이어 하나, 모듈 하나이고 모듈 이름은 레이어 이름과 같게 쓴다. 잃은 타일은 64비트 부품 마스크에 넣을 수 없으니 지금 Bradley처럼 모듈 목록과 revision으로 관리한다.
- **스커트가 부서지면 거기 걸린 모듈도 함께 없어져야 한다.** 표는 `layers.json`의 `removes`다. 지금 `moduleLosses`는 모듈에서 부품으로 가는 반대 방향만 있다. 그림은 부품 조건으로 가릴 수 있지만 방호도 함께 사라져야 한다.

## 부품과 레이어

| 게임 부품 | 레이어 | 비고 |
|---|---|---|
| `leftTrackFront` 등 4개 + `leftSuspension`, `rightSuspension` | `track_<side>_<half>` | 두 부품의 네 조합이 그림 네 장이다. 예: `_broken_suspension`은 `!leftTrackFront,!leftSuspension`. 현가 하나가 앞뒤 그림 둘에 걸린다 |
| `engineDeck`, `driverHatch`, `leftHeadlight`, `rightHeadlight` | `engine_deck`, `driver_hatch`, `headlight_*` | |
| `gunnerSight`, `commanderSight`, `smokeLaunchers`, `ammo120` | `gunner_sight`, `citv`, `smoke_launchers`, `blowout_panels` | |
| `m256`, `loaderM240`, `crows` | `gun`, `loader_mg`, `crows` | |
| 새로 필요: `leftSkirtFront`, `leftSkirtRear`, `rightSkirtFront`, `rightSkirtRear` | `skirt_<side>_<half>` | M8과 같은 이름 규칙 |
| 새로 필요: `trophyLeft`, `trophyRight`, `gunM2` | 위 표 | 키트가 없으면 맞거나 부서지지 않아야 한다 |

- 해치 셋은 열린 상태가 있다: `driver_hatch`, `commander_hatch`, `loader_hatch`. 뒤의 둘은 파손 그림이 없고 서로 따로 열린다. 상태를 모든 조합의 목록으로 두면 불어나니 레이어 조건으로 두는 편이 낫다.
- 어떤 방향에서 완전히 가려지는 레이어는 파일이 없다. 없는 것은 오류가 아니다.

## 잔해

- 상태 둘(`burnt`, `blown`), 차체 그림 셋(`none`, `tusk1`, `tusk2`), 포탑 그림 다섯(`none`, `tusk1`, `tusk2`, `trophy`, `tusk1_trophy`). 부서질 때의 키트에서 차체와 포탑 그림을 따로 고른다. 짝은 `sprite/wreck/wrecks.json`의 `worn`이다.
- 차체 그림에는 윤곽선이 들어 있다. 포탑은 채움과 윤곽선이 따로이고 1536 px이다.
- 포탑 자리는 상태와 방향마다 다르다(`turret_pivot_pixels`). 유폭 포탑은 차체에서 시계 방향 108도로 고정이고(`turret_degrees`는 반시계라 -108), 전소 포탑은 부서질 때의 각도를 유지해도 된다.

## 파일 형식

지금 그림은 기본형이 전체 캔버스, 키트가 왼쪽 위 기준으로 잘린 그림이다. 렌더러 형식이 정해지면 거기 맞춰 잘라 내보내는 스크립트를 이 폴더에 만든다. 렌더러가 이쪽 형식에 맞출 필요는 없다.

## 커밋된 공용 렌더러와 맞춰 본 결과

2026-12-29 XM8 세션의 답을 옮긴 것이다. M1A2 그림으로 돌려 본 적은 없다. 코드는 `Helodrace-LobosArsenal`의 `Source.Vehicles/VehicleLayerArt.cs`, `VehicleKits.cs`(커밋 de70d9c, d344237, 83b38e6), 형식은 `Docs/VehicleVisuals.md`, 예시는 `Defs/Vehicles/M8Art.xml`이다.

| 요구 | 지원 | 연결할 때 할 일 |
|---|---|---|
| 자식 포탑 여럿 | 됨 | 묶음마다 `parent`, `turret`(`loaderMg`, `crows`), `axis`를 준다. `citv`와 `jammer`는 포탑 묶음에 넣는다 |
| 윤곽선을 모두 먼저 그리기 | 안 됨 | `VehicleLayerRenderer.Draw`가 묶음을 하나씩 끝내서 자식의 윤곽선이 포탑 위에 나온다. M8 모습이 바뀌지 않게 Def 설정으로 추가하고 M8 검사를 다시 돌린다 |
| 묶음별 캔버스 크기 | 됨 | `canvas` 1536, `direction` 없는 view 하나 |
| 키트 AND, NOT | 됨 | `when`에 `tusk2,!trophy`처럼 쓴다. `tusk1`은 `tusk2` 업그레이드의 선행 조건으로 둔다 |
| 타일 104장 | 됨 | 그리는 비용은 재지 않았다. M8은 41장이다 |
| 스커트와 함께 사라지는 타일 | 그림만 | 방호는 M1A2 전용 comp에서 타일 체력을 0으로 만든다. 가리기만 하면 스커트를 고칠 때 타일이 되살아난다 |
| 키트별 잔해 | 됨 | 상태마다 여섯 항목을 `tusk2,trophy`부터 조건 없는 것까지 차례로 둔다. `yaw`는 시계 방향이라 유폭 108, 전소는 비운다. 포탑 그림에 `_outline.png`를 합쳐 한 장으로 낸다 |
| 키트별 사격 범위 | 안 됨 | 조준 문제라 M1A2 코드에서 처리한다. 제한할지는 사용자가 정한다 |

- 타일은 M1A2 전용 comp가 `IVehicleReactiveArmor`와 `IVehicleLayerState`로 제공한다. 차량에서 첫 `IVehicleReactiveArmor`만 쓰이고 `ReactiveModule`도 하나라서, 고치지 않으면 `arat1`과 `arat2`의 성능을 다르게 줄 수 없다.
- 열린 해치는 같은 comp가 플래그를 주고 레이어의 `when`으로 고른다.
- `x`, `y`는 잘린 그림의 왼쪽 아래 모서리를 캔버스 왼쪽 아래부터 센 값이다. 이 폴더의 `kit_places`는 왼쪽 위 기준이라 바꿔야 한다.
- `trophyLeft`, `trophyRight`, `gunM2`를 차량 부품으로 두면 키트가 없어도 맞을 수 있다. 키트 모듈로 두면 달았을 때만 있지만 차량 부품은 아니다.
