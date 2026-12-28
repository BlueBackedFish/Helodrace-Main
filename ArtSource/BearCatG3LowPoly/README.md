# Lenco BearCat G3 로우폴리 (새로 모델링)

`../MH60MLowPoly`와 같은 방식의 BearCat G3 장갑차. 2026-12-28 사용자 요청: 원본을 줄여서 고치지 않고 **레퍼런스로만 보고 새로 만든다**.
게임에는 Lobos Arsenal의 탑승 차량 `HDA_BearCat`로 들어간다. 설명은 `Helodrace-LobosArsenal/Docs/BearCatG3/README.md`에 있다.

- 레퍼런스: `Downloads/lenco-bearcat-g3`의 `LencoBearG3.fbx`. 단면과 정투영 렌더에서 치수를 읽어 `parts.py`에 직접 적었다. 원본의 꼭짓점·면·텍스처는 복사하지 않았다.
- 단위: FBX는 길이 6.47 m(발판 포함), 축거 3.27 m, 높이 2.70 m다. 공개 제원(축거 약 3.33 m, 길이 6.1~6.6 m, 높이 2.7~2.8 m)과 맞아서 배율을 고치지 않았다.
- 규격: `../LowPolyPipeline/spec.json`과 같은 1 m = 0.875 unit, 1 unit = 16 px, 보간 없음. 차량당 24,000·부품당 400 삼각형 한도 안이다.
- 축(Blender): 앞 +Y, 우현 +X, 위 +Z. 원점은 지면이다.

## 빌드

```powershell
& "C:\Program Files\Blender Foundation\Blender 5.1\blender.exe" -b --factory-startup -P ArtSource/BearCatG3LowPoly/build_model.py
& "C:\Program Files\Blender Foundation\Blender 5.1\blender.exe" -b --factory-startup -P ArtSource/BearCatG3LowPoly/verify_model.py
& "C:\Program Files\Blender Foundation\Blender 5.1\blender.exe" -b --factory-startup -P ArtSource/BearCatG3LowPoly/sprite_render.py -- .temp/bearcat_layers black
python ArtSource/BearCatG3LowPoly/sprite_compose.py .temp/bearcat_layers
python ArtSource/BearCatG3LowPoly/compare_sheet.py ArtSource/BearCatG3LowPoly/sprite ArtSource/BearCatG3LowPoly/sprite
python ArtSource/BearCatG3LowPoly/package_game.py
```

`sprite_render.py`는 색(`black`, `tan`, `olive`)마다 한 번씩 돌린다. 경광등 층은 `tan`에서 나온다. 세 개를 동시에 돌려도 된다. `compare_sheet.py`는 세 색의 그림이 다 있어야 한다.

| 파일 | 내용 |
|---|---|
| `parts.py` | 형상과 피벗. 치수는 m |
| `geom.py` | 모델링 도구. `../MH60MLowPoly/geom.py`에 면 단위로 껍데기를 짜는 `Soup`(창·문 구멍, 모서리 맞춤, 면 방향 정리)을 더했다 |
| `style.py` | 세 가지 색과 채색 규칙 |
| `sprite_view.py`, `sprite_render.py`, `sprite_compose.py` | 게임 그림의 시점·배율, 렌더, 윤곽선과 축소 |
| `verify_model.py`, `compare_reference.py` | GLB 재검사, 레퍼런스와 윤곽 비교 |
| `preview.py`, `compare_sheet.py` | 비스듬히 본 3D 렌더, 비교판 |
| `package_game.py` | 그림을 잘라 Lobos Arsenal 텍스처로 옮기고 Def에 넣을 크기와 위치를 찍는다 |
| `model/` | `bearcat_g3_<변형>_<색>.glb` 9개, `.obj` / `.blend`, 색마다 256px 텍스처, `report.json`, `preview.png` |
| `sprite/` | 1024px 투명 PNG 60개와 `preview_schemes.png`(색 비교), `preview_compare.png`(게임 그림과 비교) |

## 변형과 부속

레퍼런스에 실제로 달린 부속만 떼었다 붙인다. `.blend`에서는 컬렉션으로 켜고 끈다.

| 변형 | 경광등 `lights` | 탐조등 `spots` | 발판 `steps` | 파성추 연장봉 `poles` | 앞 파성추 결합판 `ram` | 삼각형 |
|---|---|---|---|---|---|---|
| `police` | O | O | O | O | O | 5,728 |
| `field` | | O | O | O | O | 5,288 |
| `slick` | | | | | | 4,696 |

제조사 상표, 번호판, 실존 기관의 표식은 넣지 않았다.

## 움직이는 부분

피벗은 `parts.py`의 `PIVOT`에 있다.

- 문: `door_front_l/r`, `door_side_l/r`, `door_back_l/r`(Z). 옆문은 앞쪽, 뒷문은 바깥쪽 경첩이다. 문 뒤에 실내(바닥·벽·긴 의자·앞좌석)가 있다.
- 지붕: `turret`(해치 링, Z)과 그 아래 `hatch`(뚜껑, X, 앞쪽 경첩).
- 바퀴: `wheel_front_l/r`, `wheel_back_l/r`(X). 탐조등: `spot_front_l/r`, `spot_back_l/r`(Z).

## 채색

- `../MH60MLowPoly`의 2026-12-28 사용자 결정을 따른다. 이어진 면은 한 색(띠 단위), 유리는 `#33424a`, 야한 노란 표식 없음. `../AGENTS.md`의 높이 채색·부품 둘레 경계선 규칙과 부딪치는 곳은 이 최근 결정을 따랐다.
- 옆면에 붙은 총안 덮개·창틀·경첩은 윗변을 밝게 칠하지 않는다(`style.FLUSH`). 위에서 보면 짧은 토막선으로 남기 때문이다.
- `tan`은 MH-60M DAP과 같은 따뜻한 FDE, `black`은 푸른 기가 도는 검정, `olive`는 올리브다. 형상·UV·명도 단계는 같고 팔레트만 다르다. **2026-12-28 사용자가 `black`(검정)으로 정했다.** 게임에 연결할 때는 `_black_` 그림을 쓴다. `.obj`와 `.blend`도 검정이 기본이다(`style.DEFAULT`). `tan`과 `olive`는 고르지 않은 시안이며 비교용으로 남겨 두었다.

## 게임 그림

- 시점은 지평선 위 64°(`../VEHICLE_ART_STYLE.md`의 차체 시점, 수송형 MH-60M과 같음)다. 동·서·남·북을 모두 따로 렌더했다. 연장봉과 연료 주입구가 좌현에만 있어 뒤집어 쓰지 않는다.
- 배율은 MH-60M과 같은 1 m = 0.785칸이다. 1024px가 8칸이므로 `drawSize` 8로 그리면 헬기와 크기가 맞는다.
- `HD_BearCatG3_<변형>_<색>_<방향>`: 차체. `HD_BearCatG3_turret_<색>_<방향>`: 해치 링. 같은 캔버스에 그대로 겹친다. `..._turret_<색>_top`은 바로 위에서 본 그림으로, 링을 자유롭게 돌릴 때 쓴다.
- `HD_BearCatG3_turret_m240_black_<방향>`: 게임에서 쓰는 무장 링. 링을 반 바퀴 돌려 열린 뚜껑을 사수 뒤에 두고, `../HMMWVLowPoly`의 M240B를 앞쪽에 얹었다. `black`을 렌더할 때만 나온다.
- `HD_BearCatG3_lights_<방향>`: 경광등 렌즈만 있는 층. 색이 공통이라 `tan`을 렌더할 때만 나온다. 점멸 효과를 얹을 때 쓴다. 차체 그림에도 꺼진 렌즈가 그려져 있다.
- 링 회전축은 캔버스 중심에서 오른쪽/위로 동 (-60.3, 52.0), 서 (60.3, 52.0), 북 (0, -2.2), 남 (0, 106.2) px다. `top` 그림의 축은 (0, -60.3) px다.
- 윤곽선은 1024px에서 차체 10px, 링 6px다.

## 검증 (2026-12-28)

- 열린 모서리, 뒤집힌 면, 넓이 0인 면 없음. 가장 무거운 부품은 `cab` 398 삼각형.
- GLB 9개를 Blender에서 다시 열어 삼각형 수, 재질 1개, 변형별 부속, 피벗 16개의 위치와 회전을 확인했다.
- 두 번 빌드해 GLB·OBJ·PNG·`report.json`이 바이트까지 같음을 확인했다. `.blend`는 저장할 때마다 내부 값이 달라진다.
- 레퍼런스와 윤곽 일치도(IoU): 옆 0.974, 앞 0.963, 위 0.987. 발판과 지붕 장비를 뺀 차체는 옆 0.958, 앞 0.971, 위 0.967.
- 게임 안에서 여섯 방향과 사격 화면을 확인했다(`Helodrace-LobosArsenal/Docs/BearCatG3/README.md`). Blockbench에서 여는 것은 확인하지 않았다.

## 단순화·차이

- 와이퍼, 앞유리 옆과 보닛의 가는 손잡이, 볼트, 그릴 철망, 문 발걸이는 뺐다. 게임 크기에서 1px보다 가늘거나 토막선이 된다.
- 하부의 스프링·구동축·배기관은 상자와 원통으로 줄였다.
- 앞문 창의 아래쪽 꺾인 모서리는 직선으로 폈다.
