# 호치키스 M1914 11mm 기구 사격형

11×59mmR(11mm Gras/Vickers)을 쓰는 대기구용 호치키스를 1916년식 삼각대에 올린 모델이다. 2026-12-23 제작. 아직 `Textures/`·`Defs/`에는 연결하지 않았다.

## 8mm형과 다른 점

- 굵은 방열 고리 5개가 없고, 가늘고 매끈한 총열이다.
- 노리쇠 덮개·권총 손잡이·뒤쪽 황동 부품·가스통·가늠자 받침에 경량화 구멍이 뚫려 있다.
- 모든 부품이 8mm형보다 크다. 수백 정만 생산됐다.

근거: [mitrailleuse.fr 호치키스 항목](http://www.mitrailleuse.fr/France/Hotchkiss/Hotchkiss.htm)의 "Hotchkiss d'aviation en 11mm" 설명과 오른쪽 측면 사진.

## WOG 모델을 쓰지 않은 이유

WOG `hotchkiss`는 양각대와 어깨 개머리판이 달린 1909년식 경기관총이고, `hotchkiss_revolving_cannon`은 회전식 포다. M1914와 총몸·총열·거치 방식이 달라 본체에 쓸 수 없다. 같은 계열인 급탄 클립의 치수만 쟀다(폭 65.2mm, 두께 12.5mm, 30발 간격 13.0mm). WOG 메시는 들어 있지 않다.

## 치수 근거 (`dimensions.json`)

| 항목 | 값 | 근거 | 확실성 |
|---|---|---|---|
| 측면 윤곽 | 사진 좌표 | 11mm 실물 사진(1500px). 사진에서 처진 총열은 기울기 0.0232만큼 폈다 | 실측 |
| 축척 | 0.985mm/px, 전장 1.454m | 8mm형(1.31m) 사진과 권총 손잡이 크기, 급탄구 폭 대 탄 길이 비를 비교 | **추정**. 비교 부품에 따라 약 1.29~1.46m. 11mm형 전장을 적은 자료는 못 찾았다 |
| 폭, 장전 손잡이 위치 | 8mm형의 약 1.11배 | 같은 사이트의 M1914 평면도 | **추정**. 11mm형 평면·왼쪽 자료가 없다 |
| 탄 | 전체 75.7, 탄피 59.2, 림 16.7mm | [IWM 30027115](https://www.iwm.org.uk/collections/item/object/30027115) | 자료 |
| 클립 | 24발, 간격 17.5mm, 폭 62mm | 발수는 8mm형 클립, 폭은 WOG 비율, 간격은 림 지름 | **추정** |
| 삼각대 측면 | 1.6mm/px | [1916년식 삼각대 사진](http://www.mitrailleuse.fr/France/Affuts/Affuts.htm) | 윤곽 실측, 축척 추정 |
| 앞다리 벌림 | 한쪽 360mm | 비스듬한 사진 | **추정** |

11mm형을 1916년식 삼각대에 올린 사진은 찾지 못했다. 8mm형의 표준 삼각대라서 골랐다. 사진·도판은 저장소에 넣지 않았다.

## 만들기

```
blender -b --factory-startup --python-exit-code 3 -P ArtSource/HotchkissM1914_11mm/build.py
python3 -P ArtSource/HotchkissM1914_11mm/package.py
```

- `build.py`: 형상, `output/model.blend`, `output/model.glb`, `output/raw/` 렌더. 레이어는 `gun`(총), `yoke`(총과 함께 도는 포크·고저 장치), `mount`(고정 다리)다.
- `package.py`: `output/Runtime/`의 게임용 1024px 그림 3장과 M2HB·M1917 동일 축척 비교(`output/preview.png`).
- 색은 `paint.json`. 금속·황동·FDE 삼각대 색은 `../HeavyMachineGuns`를 따른다.
- 게임에 연결할 때 쓸 크기(`gun_draw_tiles`, `mount_draw_tiles`)와 총구 위치는 `output/manifest.json`에 있다. 총 그림은 M1917처럼 +X를 향한다.

## 검사 (2026-12-23)

- 사진과 측면 외곽선 IoU 0.944(전시 받침판 구간 일부 제외). 방아쇠울 안쪽을 채워 비교해 실제 차이보다 낮게 나온다.
- 209개 부품, 40,544 삼각형, 열린 모서리 0.
- 게임 안에서는 확인하지 않았다.
