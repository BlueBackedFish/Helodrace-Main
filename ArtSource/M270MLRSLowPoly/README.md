# M270 MLRS 로우폴리 (M2A4 차체 개조 + M142 HIMARS 발사대)

2026-12-28 사용자 요청: "MLRS 모델 레퍼런스로 잡고 만들어 보자. 대신 이건 기존 브래들리 잘라서 조정하는 방식으로 차체 만들고 하이마스 발사관 가져오는 방식으로 일관성 유지하자".

차체는 `../M2A4LowPoly`의 브래들리를 스크립트로 잘라 M993으로 고쳤고, 로켓 포드와 발사대 부품은 `../M142HIMARSLowPoly`에서 가져왔다. 두 폴더의 파일은 수정하지 않았다.
게임 차량은 Helodrace-LobosArsenal의 `HDA_M270MLRS`(`Defs/Vehicles/M270.xml`, `Docs/M270/README.md`)이고, 그림은 `package_game.py`가 옮긴다.

![브래들리, HIMARS, M270](model/preview_family.png)

- 규격: `../LowPolyPipeline/spec.json`과 같은 1 m = 0.875 unit, 1 unit = 16 px, 보간 없음.
- 축(Blender): 앞 +Y, 오른쪽 +X, 위 +Z. 원점은 차체 가운데 지면.
- 17,364 삼각형(포드 없음 15,204). 이 가운데 브래들리에서 온 것이 11,660, HIMARS에서 온 것이 3,580, 새로 만든 것이 2,124다.

## 출처와 라이선스

이 모델이나 여기서 만든 그림을 배포할 때는 아래 바탕 모델의 제작자, 링크, 라이선스, 개조했다는 사실을 함께 적는다.

| 자료 | 쓴 방식 |
|---|---|
| **바탕**: "Low poly M3a3 Bradley", 제작자 **S1Priv**, [Sketchfab](https://sketchfab.com/3d-models/low-poly-m3a3-bradley-013cf36644314d1787fa55997729a08f), **CC Attribution(CC BY)** | `../M2A4LowPoly/model/m2a4_tan.glb`를 거쳐 하부 차체·바퀴·궤도를 잘라 옮기고 고쳤다. 입력 파일의 sha256은 `model/report.json`에 있다 |
| **레퍼런스**: "M270 MLRS 3D Model", 제작자 **ALI1388**, [Sketchfab](https://sketchfab.com/3d-models/none-589d5bbc6c1346a88fbd78145eb82750), **CC Attribution(CC BY 4.0)** | 비율·배치·윤곽만 봤다. 꼭짓점·면·텍스처는 복사하지 않았고 저장소에도 넣지 않았다 |

- 레퍼런스 파일: `m270-mlrs-3d-model.zip` 안의 rar 안에 `777.obj` 하나(491 MB, 4,377,357 삼각형, 재질 파일 없음).
- 단위가 적혀 있지 않다. 공개 제원에 맞춰 폭 10.12, 길이 9.53, 높이 9.4 원본 단위 = 1 m로 축마다 따로 읽었다. 길이를 기준으로 하면 실물보다 폭이 약 6% 넓다.
- 형식(M270 / A1 / A2)은 파일에 적혀 있지 않다. 창에 루버가 달려 있고 지붕에 GPS 돔이 없다는 것까지만 확인했다.

## 어디서 온 부품인가

| 출처 | 부품 |
|---|---|
| 브래들리 | 하부 차체(폭을 좁히고 앞뒤를 자름), 앞 흙받이, 견인 고리와 받침, 최종 감속기, 로드휠, 구동륜, 지지 롤러, 궤도 마디 |
| HIMARS | 로켓 포드 2개(형상 그대로), 승강 잭, 회전판과 받침틀, 재장전 붐의 부재, 문손잡이, 전조등·방향지시등·후미등, 견인 핀, 안테나, 미러 |
| 새로 만듦 | 발사대 갑판과 앞뒤 보, 승무원 캡, 창 루버, 엔진 상자·라디에이터·흡기 그릴, 현가 암과 완충기, 포드 2개가 들어가는 발사함 껍데기, 해치 난간 |

- 바퀴는 늘이지 않았다. 브래들리의 로드휠 한 쌍을 복사해 여섯 자리에 놓았고, 유동륜에도 같은 것을 썼다. 바탕의 유동륜은 톱니가 있어 M270과 다르다.
- 궤도는 마디 하나를 같은 크기로 한쪽에 62번 이어 붙였다. 마디 길이는 모두 22.2~22.3 cm다.

## 치수

| | 공개 제원 | 이 모델 |
|---|---|---|
| 길이 | 6.97 m | 7.14 m(견인 고리·핀 포함) |
| 폭 | 2.97 m | 2.97 m 차체, 3.08 m(미러 포함) |
| 접은 높이 | 2.59 m | 2.59 m 발사함, 2.71 m(해치 난간 포함) |
| 궤도 접지 길이 | 4.33 m | 로드휠 앞뒤 축 간격 4.33 m |
| 궤도 중심 간격 | 2.40 m | 2.40 m |
| 궤도 폭 | 0.53 m | 0.571 m |
| 포드 길이 × 폭 | 4.01 × 1.05 m | 3.97 × 0.99 m |

- 제원 출처: [AFV Database](https://www.afvdatabase.com/usa/mlrs.html), [Wikipedia](https://en.wikipedia.org/wiki/M270_Multiple_Launch_Rocket_System), [Weaponsystems.net](https://old.weaponsystems.net/weaponsystem/DD05%20-%20MLRS.html), [FAS](https://man.fas.org/dod-101/sys/land/m270.htm).
- 자료마다 다른 값도 있다. 길이는 록히드마틴 M270A2 자료가 7.0 m, 영국 육군 페이지가 6.85 m다.
- 궤도 폭은 바탕 브래들리의 마디를 그대로 써서 실물보다 4 cm 넓다. 바탕 모델은 궤도 바깥 폭이 실물보다 약 10% 넓어서 궤도를 안쪽으로 옮겼다.
- 포드는 HIMARS와 같은 모양을 유지하려고 크기를 바꾸지 않았다. 레퍼런스의 발사관이 이보다 짧아서 발사함은 레퍼런스보다 9 cm 길다.

## 빌드

저장소 최상위 폴더에서 실행한다.

```powershell
$b = "C:\Program Files\Blender Foundation\Blender 5.1\blender.exe"; $d = "ArtSource/M270MLRSLowPoly"
& $b -b --factory-startup -P $d/build_model.py
& $b -b --factory-startup -P $d/check_model.py -- $d/model $d/model/preview_moving.png
& $b -b --factory-startup -P $d/preview.py -- $d/model $d/model/preview.png
& $b -b --factory-startup -P $d/preview_family.py -- $d/model/preview_family.png
& $b -b --factory-startup -P $d/sprite_render.py -- $d/model/m270.glb .temp/m270_layers
python $d/sprite_compose.py .temp/m270_layers
```

| 파일 | 내용 |
|---|---|
| `bradley.py` | 브래들리 GLB를 읽어 자르고, 바퀴와 궤도 마디를 떼어 온다 |
| `himars.py` | HIMARS의 `parts.py`를 불러와 부품을 그대로 가져온다 |
| `parts.py` | 형상과 노드(`NODES`). 치수는 m |
| `style.py`, `pose.py`, `geom.py` | HIMARS와 같은 팔레트와 채색 규칙, 발사대와 잭의 자세, 모델링 도구 |
| `check_model.py` | GLB를 다시 열어 메시, 움직이는 부분, 간섭을 검사 |
| `preview.py`, `preview_family.py` | 자세별 미리보기, 세 차량 비교 |
| `sprite_view.py`, `sprite_render.py`, `sprite_compose.py` | 게임 그림의 시점, 층별 렌더, 윤곽선과 포드 층 분리 |
| `package_game.py` | 그림을 896px로 잘라 Lobos Arsenal `Textures/Vehicles/M270/`에 쓰고, Def에 넣을 크기와 회전축을 찍는다(배율은 `../VehiclePipeline/cell_scale.py`) |
| `model/` | `m270.glb`, `m270_empty.glb`(포드 없음), `.obj` / `.blend` / `.png`, `report.json`, `clearance.json`, 미리보기 |
| `sprite/` | 게임 그림 1024px, `layers.json`, 미리보기 |

HIMARS나 M2A4 폴더의 모델을 고친 뒤 다시 빌드하면 이 모델도 함께 바뀐다.

## 움직이는 부분

| 노드 | 부모 | 움직임 |
|---|---|---|
| `launcher_yaw` | 차체 | 발사대 선회(Z) |
| `launcher_pitch` | `launcher_yaw` | 고각(X), 0~60° |
| `jack_l/r`, `jack_rod_l/r` | `launcher_yaw` / `jack` | 승강 잭. 각도와 길이는 `pose.jack()` |
| `pod_l`, `pod_r` | `launcher_pitch` | 로켓 포드. 한쪽만 뗄 수 있다 |
| `hoist_l`, `hoist_r` | `launcher_pitch` | 재장전 붐. +Y로 미끄러진다 |
| `wheel_1~6`, `roller_1~4`, `sprocket`, `idler` (`_l/_r`) | 차체 | X. 1이 앞쪽 |
| `door_l/r`, `hatch` | 차체 | 문(Z, 앞쪽 경첩), 지붕 해치(X) |

### 선회와 고각의 간섭

발사대는 일부 자세에서 엔진 상자, 캡, 갑판에 닿는다. 3° 간격 고각과 5° 간격 선회로 검사한 값이며 좌우가 같다. 전체 표는 `model/clearance.json`에 있다.

| 선회각 | 닿지 않는 고각 |
|---|---|
| 정면(0~5°), 옆(55~125°), 정후방(175~180°) | 0~60° |
| 10° | 6~60° |
| 15~50° | 12~60° |
| 130~170° | 0°부터 42~57°까지. 140~155°가 가장 낮은 42° |
| 어느 방향이든 | **12~42°** |

- 접은 채로 곧장 돌리면 발사함 앞 모서리가 엔진 상자를 지나간다. 12° 이상 들고 돌린 뒤 내려야 한다.
- 레퍼런스의 치수를 단순한 상자로 놓고 계산해도 거의 같은 자리에서 닿는다(선회 15~45°에서 고각 9° 이하, 135~165°에서 42~48° 이상). 그래서 형상을 억지로 줄이지 않았다. 실차에 이런 제한이 있는지는 확인하지 못했다.

## 채색

- 차체와 발사대 모두 HIMARS의 FDE 팔레트 하나를 쓴다. 이어진 면은 한 색, 경계는 깨끗한 선, 유리는 `#33424a`, 야한 노란 표식과 부대 마크 없음.
- 브래들리에서 온 부품도 같은 팔레트로 다시 칠했다. 그래서 M2A4의 탄색보다 조금 어둡고 붉다.
- `../AGENTS.md`의 높이 채색·접촉 경계선·곡면 보간과 `ART_BRIEF.md` 절차는 HIMARS·M2A4 로우폴리와 마찬가지로 쓰지 않았다.

## 게임 그림

- HIMARS와 캔버스(1024px, 8칸, 100.5 px/m), 시점(64°, `*_top`은 바로 위), 윤곽선(256px에서 2px)이 같다. M2A4 그림은 약 113 px/m라 같은 축척으로 놓으려면 약 7.1칸 크기로 그려야 한다.
- 층 순서: `hull_<방향>` → `launcher_empty_<방향>` → `pod_l`, `pod_r`. 모두 같은 위치·크기로 겹친다. 동서 방향에서는 먼 쪽 포드를 먼저 그린다(`layers.json`의 `pod_order`).
- 포드 층은 발사함에 가려지는 부분을 잘라 낸 그림이다. 한쪽 층만 빼면 그쪽만 빈 발사대가 된다. 두 쪽 다 있는 `launcher_<방향>`도 따로 있다.
- 고각 45°는 이름에 `_raised`가 붙는다(`launcher_empty_raised_east`, `pod_l_raised_east`). HIMARS의 `launcher_raised_empty_east`와 순서가 다르다.
- 접은 상태를 동서에서 보면 발사함이 포드를 거의 다 가려서 포드 유무가 잘 보이지 않는다. 북·남쪽과 고각 상태에서는 구분된다.
- `launcher_top`·`launcher_empty_top`·`pod_l_top`·`pod_r_top`은 회전축이 캔버스 가운데다. 떼어 놓은 포드 그림은 HIMARS의 `pod_top`을 쓴다.
- 게임에서 1px보다 가는 안테나, 해치 난간, 미러 받침대는 그림에서 뺐다. 모델에는 있다.
- 탄약 그림은 만들지 않았다. `../MLRSMunitions`, `../M31A1GMLRS`를 쓴다.

## 검증 (2026-12-28)

- `check_model.py`: 두 GLB 모두 열린 모서리·뒤집힌 부품·넓이 0인 면 없음, 재질 1개. 궤도 네 덩어리(732~756)를 빼면 부품당 400 삼각형 이하.
- 포드 두 개가 HIMARS 포드와 같은 형상이다. 잭은 고각 0~60°에서 양쪽 고정점에 붙어 있고, 바퀴는 원형이며 제 축에서 돈다. 발사함은 회전 받침과 잭에 닿지 않는다.
- 두 번 빌드한 GLB·OBJ·텍스처·`report.json`이 바이트까지 같다. `.blend`는 저장할 때마다 바이트가 달라진다. 층별 렌더도 두 번 찍어 픽셀이 같았다.
- 빈 발사대에 포드 층 두 개를 겹치면 통째로 찍은 그림과 같다(가장 다른 시점에서 1024×1024 가운데 21픽셀).
- 레퍼런스와 윤곽 일치도(IoU, 접힌 자세, 안테나 제외):

| | 옆 | 위 | 앞 |
|---|---|---|---|
| 전체 | 0.901 | 0.991 | 0.951 |
| 차체 | 0.876 | 0.993 | 0.926 |
| 발사대 | 0.915 | 0.960 | 0.829 |

- 옆모습 차이는 바퀴 사이로 보이는 차체 바닥 높이, 궤도 앞뒤의 처진 모양, 궤도 안쪽 돌기, 엔진 상자 뒤의 작은 장비에서 난다. 발사대 앞모습은 레퍼런스가 발사관 사이까지 막혀 있고 회전 받침이 더 두꺼워서 낮다.
- 게임 안 표시는 Lobos Arsenal의 `M270GameSmoke.cs`로 확인한다. Blockbench에서는 열어 보지 않았다.

## 단순화·차이

- 볼트, 호스, 갑판 위 작은 장비, 캡 안의 계기는 뺐다. 문 안에는 어두운 공간과 좌석만 있다.
- 바탕 브래들리에 있던 결함은 옮기지 않았다. 차체의 열린 모서리 14개와 궤도 마디의 겹친 안쪽 벽은 다시 막았고, 스커트에 가려 있던 궤도 뒤쪽의 끊긴 부분은 새로 이었다. 바퀴를 파고드는 궤도 안쪽 돌기는 뺐다.
- 바탕의 현가장치 통은 차체 바닥 아래로 드러나서 새 현가 암으로 바꿨다.
