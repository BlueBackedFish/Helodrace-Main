# M142 HIMARS 로우폴리 (새로 모델링)

`../MH60MLowPoly`와 같은 방식으로 만든 M142 HIMARS. 레퍼런스를 줄여서 고친 것이 아니라 **레퍼런스로만 보고 새로 만들었다**(2026-12-28 사용자 요청).
게임에는 Lobos Arsenal의 `HDA_M142HIMARS`로 들어가 있다(`Helodrace-LobosArsenal/Docs/M142/README.md`). 그림을 바꾸면 `package_game.py`로 옮긴다.

- 레퍼런스: `Downloads/mlrs-m142-himars/source/MLRS M142 HIMARS.obj`(2,182,635 삼각형). 치수를 읽어 `parts.py`에 직접 적었다. 원본의 꼭짓점·면·텍스처는 복사하지 않았다.
- 레퍼런스에는 단위가 없다. 차폭 약 2.4 m, 로켓 포드 길이 약 4 m에 맞춰 3.43 원본 단위 = 1 m로 읽었다. 이렇게 읽은 전체 길이는 약 7.8 m다.
- 레퍼런스의 발사대는 왼쪽으로 28.5° 돌고 15.1° 들린 자세이며 가로대가 세로대와 약 3° 어긋나게 눌려 있다. 이를 풀어 정면·수평 자세의 치수로 바꿔 썼다.
- 규격: `../LowPolyPipeline/spec.json`과 같은 1 m = 0.875 unit, 1 unit = 16 px, 보간 없음.
- 축(Blender): 앞 +Y, 오른쪽 +X, 위 +Z. 원점은 차체 가운데 지면.

## 빌드

```powershell
$b = "C:\Program Files\Blender Foundation\Blender 5.1\blender.exe"; $d = "ArtSource/M142HIMARSLowPoly"
& $b -b --factory-startup -P $d/build_model.py
& $b -b --factory-startup -P $d/check_model.py -- $d/model $d/model/preview_moving.png
& $b -b --factory-startup -P $d/preview.py -- $d/model $d/model/preview.png
& $b -b --factory-startup -P $d/sprite_render.py -- $d/model/himars.glb .temp/himars_layers
python $d/sprite_compose.py .temp/himars_layers
```

| 파일 | 내용 |
|---|---|
| `parts.py` | 형상과 노드(`NODES`). 치수는 m |
| `style.py` | 팔레트와 채색 규칙. 색 시안은 환경 변수 `HIMARS_SCHEME`(`fde` 기본, `sand`, `fde_olive_pod`) |
| `geom.py` | 모델링 도구(MH-60M 것을 복사) |
| `pose.py` | 발사대 선회·고각과 그에 맞는 승강 잭 자세 |
| `check_model.py` | GLB를 다시 열어 메시와 움직이는 부분을 검사 |
| `sprite_view.py`, `sprite_render.py`, `sprite_compose.py` | 게임 그림의 시점, 층별 렌더, 윤곽선 |
| `package_game.py` | 그림을 Lobos Arsenal 텍스처로 옮기고 `drawSize`, `renderProperties`를 찍는다 |
| `preview_schemes.py` | 색 시안과 게임에 있는 헬기 그림 비교 이미지 |
| `model/` | `himars.glb`(포드 있음, 8,600 삼각형), `himars_empty.glb`(포드 없음, 7,520), `.obj` / `.blend` / `.png`, `report.json`, 미리보기 |
| `sprite/` | 게임 그림 1024px, `layers.json`(회전축의 픽셀 위치), 미리보기 |

## 움직이는 부분

| 노드 | 부모 | 움직임 |
|---|---|---|
| `launcher_yaw` | 차체 | 발사대 선회(Z) |
| `launcher_pitch` | `launcher_yaw` | 고각(X). 축은 발사대 뒤쪽 아래. 0~60° 확인 |
| `jack_l/r`, `jack_rod_l/r` | `launcher_yaw` / `jack` | 승강 잭. 고각에 따른 각도와 길이는 `pose.jack()` |
| `pod` | `launcher_pitch` | 로켓 포드 전체. 떼면 빈 발사대가 된다 |
| `hoist` | `launcher_pitch` | 재장전 붐. +Y로 미끄러진다 |
| `wheel_1~3_l/r` | 차체 | X. 1이 앞바퀴 |
| `door_l/r`, `hatch` | 차체 | 문(Z, 앞쪽 경첩), 지붕 해치(X). 문 안에는 어두운 공간과 좌석만 있다 |

## 채색

- MH-60M의 최근 결정을 따른다: 이어진 면은 한 색, 경계는 깨끗한 선, 유리는 `#33424a`, 야한 노란 표식 없음. 그래서 `../AGENTS.md`의 높이 채색·접촉 경계선·곡면 보간은 쓰지 않았다.
- 톤은 띠 단위 평균 방향으로 윗면·경사면·옆면·아랫면 네 단계 중 하나를 고르고 부품 역할로 한두 단계 더하거나 뺀다. 발사함은 차체보다 한 단계 밝고 포드는 발사함보다 어둡다.
- 발사함 점검문과 운전석 문은 선으로 그리지 않고 면 전체를 한 단계 다른 톤으로 칠했다. 얇은 판의 모서리도 같은 톤이다. 모서리만 다른 톤이면 끊긴 점선처럼 보인다.
- 색은 MH-60M DAP와 같은 FDE로 확정했다(2026-12-28 사용자 결정). `sprite/preview_schemes.png`는 고를 때 본 시안 비교다.

## 게임 그림

- 캔버스 1024px, 지도에서 8칸, 100.5 px/m. MH-60M(16칸, 50.25 px/m)과 같은 축척이다.
- 네 방향은 지평선 위 64° 시점, `*_top`은 바로 위 시점이다(`../VEHICLE_ART_STYLE.md` §6). 윤곽선은 256px에서 2px. 두 헬기 그림의 테두리는 이보다 두껍다.
- 층은 `hull_<방향>` 위에 `launcher_<방향>`을 같은 위치·크기로 겹친다. 층마다 자기 윤곽선이 있다.
- 발사대: `launcher`(접힘, 포드 있음), `launcher_empty`(포드 없음), `launcher_raised`·`launcher_raised_empty`(고각 45°).
- `launcher_top`·`launcher_empty_top`은 회전축이 캔버스 가운데라 그대로 돌려 쓸 수 있다. `pod_top`은 포드만 따로 그린 것이다.
- 좌우가 달라(연료통·배터리·흡기관·GPS) 동쪽과 서쪽을 따로 렌더했다.
- 게임에서 1px보다 가는 안테나, 와이퍼, 문 옆 손잡이는 그림에서 뺐다. 모델에는 있다.
- 탄약 그림은 만들지 않았다. 이미 있는 `../MLRSMunitions`, `../M31A1GMLRS`, `../MGM140A` 등을 쓴다.

## 검증 (2026-12-28)

- `check_model.py`: 두 GLB 모두 열린 모서리·뒤집힌 부품·넓이 0인 면 없음, 부품당 400 삼각형 이하, 재질 1개. 선회 3방향과 고각 0~60°에서 잭이 양쪽 고정점에 붙어 있고, 포드·붐·문·해치·바퀴가 맞는 방향으로 움직인다.
- 두 번 빌드한 GLB와 텍스처가 바이트까지 같다.
- 레퍼런스와 윤곽 일치도(IoU, 접힌 자세, 안테나 제외):

| | 옆 | 위 | 앞 |
|---|---|---|---|
| 전체 | 0.953 | 0.975 | 0.951 |
| 차체 | 0.945 | 0.927 | 0.935 |
| 발사대 | 0.975 | 0.955 | 0.912 |

- 발사대 앞모습이 낮은 것은 레퍼런스의 발사대가 차체 중심에서 약 2 cm 치우쳐 있어서다. 이 모델은 가운데에 맞췄다.
- 확인하지 않은 것: Blockbench에서 열기.

## 단순화·차이

- 볼트, 리벳, 호스, 경첩, 미러 유리, 견인 고리 세부, 구동계 세부는 뺐거나 상자로 줄였다. 타이어 무늬는 없다.
- 레퍼런스의 승강 잭 윗끝은 포드 자리를 뚫고 들어간다. 여기서는 포드와 발사함 사이의 틈에 붙였다.
