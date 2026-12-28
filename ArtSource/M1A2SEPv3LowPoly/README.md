# M1A2 SEPv3 저폴리 모델과 스프라이트

`ArtSource/M1A2SEPv3`를 대신할 새 아트다. 옛 폴더는 그대로 둔다. 아직 아스날에 넣지 않았다.

## 참고 자료

모양·비율·장비 배치만 재서 `parts.py`에 손으로 다시 만들었다. 원본 메시와 텍스처는 결과물에 없다.

- 주 자료: `.texture/ref/m1a2-sep-v3-abrams-all-armor-broken-arrow/source/M1A2_SEPv3_Lineup.zip` (실제 미터 단위, 차체 7.91 m). 여섯 구성이 차체와 포탑을 공유한다: 기본, TUSK I, TUSK II, Trophy, TUSK I + Trophy, TUSK II + Trophy.
- 보조 자료: `ext/m1a2/m1a2_sep3_0.obj`는 부품 목록만 확인했고 치수는 쓰지 않았다.
- 파손 모양은 지어낸 것이며 실물 사진과 대조하지 않았다.

## 현재 상태

기본형만 있다. 추가 장갑(키트)과 잔해(전소, 탄약 폭발)는 사용자가 기본형과 키트 범위를 정한 뒤에 만든다.

| 항목 | 값 |
|---|---|
| 기본형 | 146부품, 삼각형 14,434개 |
| 파손 부품 | 24개, `model/m1a2_damage.glb` |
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

## 다시 만들기

```powershell
& 'C:\Program Files\Blender Foundation\Blender 5.1\blender.exe' -b --factory-startup -P build_model.py
& 'C:\Program Files\Blender Foundation\Blender 5.1\blender.exe' -b --factory-startup -P verify.py
pwsh sprites.ps1
python sprite_compare.py sprite/preview_compare.png
```

## 검사한 것

- 모든 부품이 닫혀 있고 뒤집힌 면이 없다. GLB를 다시 열어 이름, 부모, 피벗을 확인했다.
- 포탑을 5도씩 한 바퀴 돌려도 차체와 닿지 않는다. 정상·파손 부품을 모두 넣고 검사했다. 수평 포신과 엔진덱 사이 여유는 5 mm 이상 10 mm 미만이다.
- `citv`와 `crows`는 한 바퀴, 포신은 +20도에서 -10도까지(포탑 정면) 새로 닿는 곳이 없다.
- 레이어를 순서대로 겹친 그림과 한 번에 렌더한 그림을 부품 번호로 비교했다. 차체 네 방향과 포탑, 정상·파손·혼합 상태에서 최대 0.11 % 차이이고 허용치는 0.2 %다.
- 미리보기 `sprite/preview*.png`를 눈으로 확인했고, M2A4와 게임에 있는 M8·M1A2를 같은 칸당 픽셀로 비교했다.

## 남은 점과 하지 않은 검사

- 장전수 M240을 그 자리에서 한 바퀴 돌리면 135-285도에서 받침이 해치 부속과 전차장 큐폴라에, 305도에서 총이 CROWS 탄통에 닿는다. 장전수 해치도 M240이 정면을 볼 때 20-50도 구간에서 총을 스친다. 완전히 열린 상태는 닿지 않는다.
- 게임 안 확인, 도색(위장 패턴) 적용, 아스날 연결은 하지 않았다.
- 새 M8 저폴리 그림이 아직 없어 비교에는 현재 게임의 M8을 썼다.
