# RAH-66 로우폴리 (새로 모델링)

`../MH60MLowPoly`와 같은 방식의 RAH-66 코만치. 2026-12-29 사용자 요청. 기본 모양과 스프라이트까지 만들었고, 파손·잔해와 게임 연결은 역할(근접항공지원인지 플레이어 탑승인지)을 사용자가 정한 뒤에 한다.

- 참고 모델: `Downloads/Dagor-Asset-Explorer-1.0/.../ext/RAH-66/rah_66_comanche_0.obj`(변환용 그물 227,011 꼭짓점). 단면과 정투영에서 치수를 읽어 `parts.py`에 적었다. 원본의 꼭짓점·면·텍스처는 넣지 않았다.
- 규격: 1 m = 0.875 unit. 축은 우현 +X, 기수 +Y, 위 +Z이고 원점은 주회전익 축이다. 높이 0은 참고 모델의 기준선(기수 옆 모서리 높이)이며 지면이 아니다.

## 참고 모델의 상태

| 항목 | 들어 있는 상태 | 이 모델 |
|---|---|---|
| 무장창 문 | **닫힘**. 문 안쪽에 레일 3줄과 받침, 앞뒤 갈고리형 경첩 | 같은 구조를 단순화. 문을 따로 열 수 있다 |
| 보조 날개(EFAMS) | **달려 있음**. 날개 끝 아래에 고정쇠 한 벌, 발사대는 없음 | 떼었다 붙일 수 있는 `efams` 묶음 |
| 바퀴 | **접힘**(주륜 문은 반쯤 감싼 상태) | 접힌 모습이라 만들지 않았다 |
| 로터 위 레이더 | 있음 | 떼어낼 수 있는 `radar` 묶음. 스프라이트에는 넣지 않았다 |

**추정**: 문이 열리는 각도(90°), 날개 밑 발사대가 4레일 M299라는 것(모양은 `../MH60MLowPoly/arms.py`, 위치는 참고 모델의 고정쇠), 문 안 미사일의 정확한 간격.

## 빌드

```powershell
& "C:\Program Files\Blender Foundation\Blender 5.1\blender.exe" -b --factory-startup -P ArtSource/RAH66LowPoly/build_model.py
& "C:\Program Files\Blender Foundation\Blender 5.1\blender.exe" -b --factory-startup -P ArtSource/RAH66LowPoly/sprite_render.py -- .temp/rah66_layers
python ArtSource/RAH66LowPoly/sprite_compose.py .temp/rah66_layers
& "C:\Program Files\Blender Foundation\Blender 5.1\blender.exe" -b --factory-startup -P ArtSource/RAH66LowPoly/check_model.py
& "C:\Program Files\Blender Foundation\Blender 5.1\blender.exe" -b --factory-startup -P ArtSource/RAH66LowPoly/preview_model.py
```

`sprite_render.py` 끝에 `top`, `east`, `west` 가운데 하나를 붙이면 그 방향만 렌더하므로 셋을 동시에 돌릴 수 있다.

| 파일 | 내용 |
|---|---|
| `parts.py` | 형상과 면별 색. 동체는 고리 11개(`HULL`), 무장창 구멍과 안쪽 공간이 실제로 뚫려 있다 |
| `style.py` | 팔레트. 값은 MH-60M과 같다 |
| `geom.py`, `outline.py` | MH-60M 것을 그대로 복사 |
| `check_model.py` | 움직이는 부품의 간섭 검사 |
| `sprite_view.py`, `sprite_render.py`, `sprite_compose.py` | 시점·그리는 순서, 렌더, 합성·레이어 검사·미리보기 |
| `model/` | `rah66.glb`(날개 없음), `rah66_efams.glb`(날개), `rah66_efams_radar.glb`, `.obj`, `.blend`, `report.json`, `preview.png` |
| `sprite/layers/`, `sprite/layers.json` | 게임용 레이어와 그리는 순서·미사일 위치·회전익 크기 |

## 부품

| 구성 | 삼각형 |
|---|---|
| 기본(날개 없음) | 2,940 |
| 날개와 발사대 | +616 |
| 로터 위 레이더 | +104 |

| 노드 | 움직임 | 걸리지 않는 범위 |
|---|---|---|
| `main_rotor` | Z축 | 한 바퀴 전체 |
| `fan` | 로컬 X축(좌현으로 11° 기움) | 한 바퀴 전체 |
| `sensor`(아래 큰 관측장비) | Z축 | 둥근 받침이 동체에 묻혀 있어 모든 각도에서 같은 자리에 겹친다 |
| `sight`(위 작은 관측장비) | Z축 | 좌우 135°. 150°부터 기수 윗면에 닿는다 |
| `gun_turret` > `gun` | Z축, X축 | 좌우 130°, 상향 5°부터 하향 45°. 상향 10°는 정면 20° 안에서 기수 밑판에 닿는다 |
| `door_r`, `door_l` | 로컬 Y축(우현 −, 좌현 +) | 날개 없이 120°, 날개에 미사일을 달면 105°. 그림은 90° |
| `efams_r`, `efams_l` | 떼고 붙임 | 고정 |

헬파이어 자리는 빈 노드 `hellfire_bay_1~3_l/r`(문과 함께 움직임)과 `hellfire_wing_1~4_l/r`이다. 모두 14발.

## 채색

- 꺾인 면마다 한 색이다. 아래 옆면, 위 옆면, 윗면이 한 단계 이상 다르고, 패널선은 없다.
- 회전익 덮개의 곡면은 둘레 전체가 한 색이다. 날개·수평꼬리날개·덮개 윗면은 동체보다 밝고, 발사대와 레일은 어둡다.
- 유리 `#33424a`. 위 관측장비는 MH-60M의 레이더 덮개처럼 중간 회색이다.
- 엔진 흡입구 홈의 앞쪽 끝은 옆에서 가느다란 토막선으로 보여서 둘레와 같은 색으로 칠했다.

## 스프라이트

- 배율·윤곽선·측면 시점은 MH-60M DAP과 같다(1024 px = 16칸, 1 m = 50.25 px, 윤곽선 13 px, 측면 45°). `sprite/beside_mh60m.png`에서 나란히 비교한다.
- 레이어: `Body`(문 닫힘), `BodyOpen`(측면에서 문을 연 동체), `DoorL/R`(연 문), `WingL/R`(날개와 발사대), `Hub`(회전익 위에 다시 그리는 중심부), 각 `...Outline`. 측면은 앞에 `East`/`West`가 붙는다. 테두리를 모두 먼저 그리고 `layers.json`의 `order`대로 채운다.
- 주회전익은 둥근 그림 4장(`Rotor1~4`, 10칸)이고 측면에서는 세로를 0.707로 줄인다. 덕트 회전익은 측면마다 보이는 부분만 잘라 `EastFan1~4`, `WestFan1~4`로 만들었다. 위에서는 덕트 안이 어둡게만 보인다.
- 미사일은 게임의 `HD_AGM114K_proj_off`를 그대로 쓴다. 쏘는 순서는 날개 8발, 그다음 무장창 6발이다.
- **무장창 미사일 6발은 연 문 아래에 매달려 있어 위와 측면 모두 문에 가린다.** 그래서 화면에서 줄어드는 것이 보이는 미사일은 날개의 8발이다.
- 1 px보다 가는 덕트 앞 보호대, 조종석 앞 바람 감지기, 꼬리 끝 안테나, 등화는 만들지 않았다.

## 확인한 것 (2026-12-29)

- 열린 모서리, 뒤집힌 면, 넓이 0인 면 없음(`report.json`의 `warnings`가 빈 목록).
- 간섭: 위 부품 표의 범위. 미사일은 지름 178 mm, 날개 폭 330 mm인 실물 크기로 넣었다. 경첩이 동체에, 날개 뿌리가 옆면에 묻힌 것은 의도한 겹침이다.
- 레이어를 합친 그림과 통째로 렌더한 그림: 3방향 × 날개 유무 × 문 개폐 12가지를 4096 px에서 비교해 다른 픽셀 0. 회전익·미사일을 뺀 비교다.
- 참고 모델과 윤곽 일치도(IoU, 주회전익·레이더·발사대 제외): 옆 0.955, 위 0.976, 앞 0.939.
- GLB 3개를 다시 열어 삼각형 수, 재질 1개, 노드 계층을 확인했다.
- 미리보기 6장을 직접 보고 확인했다.

## 하지 않은 것

- 게임 안 확인, 게임 텍스처 폴더로 내보내기, Def·코드 연결, 파손·추락 잔해, 검정 도색, 펼친 바퀴.
- 기관포는 정면을 향한 모습으로만 그렸다. 조준에 따라 도는 기관포 그림은 없다.
