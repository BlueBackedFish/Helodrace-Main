# HMMWV M998A1 로우폴리와 업그레이드 (새로 모델링)

`../BearCatG3LowPoly`와 같은 방식의 험비. 2026-12-28 사용자 요청("험비를 만들자"). 원본을 줄이지 않고 **레퍼런스로만 보고 새로 만들었다**.
아직 게임에 연결하지 않았다. `Textures/`와 Def, C#은 건드리지 않았다.

- 레퍼런스: `Downloads/hmmwv-m998a1-soft-top.zip`의 FBX(천 덮개를 씌운 4인승 M998A1). 단면과 정투영 렌더에서 치수를 읽어 `parts.py`에 직접 적었다. 원본의 꼭짓점·면·텍스처는 복사하지 않았다. 일련번호와 표식은 옮기지 않았다.
- 업그레이드 레퍼런스(2026-12-28): `Downloads/m1097-avenger-usa.zip`(어벤저)과 `Downloads/hmmwv-m998-humvee-photo-scan.zip`(4도어 하드캡 사진 스캔). 둘 다 축거를 3.30 m로 맞춰 치수만 읽었다. 스캔은 지붕과 적재함 안쪽이 비어 있거나 뭉개져 있어 지붕은 평평하게, 적재함은 열린 것으로 정했다.
- 단위: FBX는 길이가 0.025라서 축거를 공개 제원 3.30 m(130 in)에 맞춰 192.8배로 키웠다. 그러면 차체 폭이 2.21 m로 제원(약 2.16~2.18 m)과 맞는다. 덮개까지 높이는 1.92 m로 제원(약 1.83 m)보다 5% 높고, 길이는 앞 보호대와 뒤 견인 고리를 넣어 4.82 m다(제원의 차체 길이는 약 4.57 m). 따로 고치지 않고 레퍼런스 비율을 따랐다.
- 규격: `../LowPolyPipeline/spec.json`과 같은 1 m = 0.875 unit, 1 unit = 16 px, 보간 없음. 차량당 24,000·부품당 400 삼각형 한도 안이다.
- 축(Blender): 앞 +Y, 우현 +X, 위 +Z. 원점은 지면이다.

## 빌드

```powershell
& "C:\Program Files\Blender Foundation\Blender 5.1\blender.exe" -b --factory-startup -P ArtSource/HMMWVLowPoly/build_model.py
& "C:\Program Files\Blender Foundation\Blender 5.1\blender.exe" -b --factory-startup -P ArtSource/HMMWVLowPoly/verify_model.py
& "C:\Program Files\Blender Foundation\Blender 5.1\blender.exe" -b --factory-startup -P ArtSource/HMMWVLowPoly/sprite_render.py -- .temp/hmmwv_layers tan
python ArtSource/HMMWVLowPoly/sprite_compose.py .temp/hmmwv_layers
python ArtSource/HMMWVLowPoly/compare_sheet.py ArtSource/HMMWVLowPoly/sprite ArtSource/HMMWVLowPoly/sprite
```

`sprite_render.py`는 색(`tan`, `olive`, `mixed`)마다 한 번씩 돌린다. 업그레이드 변형은 정해진 색인 `tan`만 만든다. 세 개를 동시에 돌려도 된다. `compare_sheet.py`는 세 색의 그림이 다 있어야 한다.

| 파일 | 내용 |
|---|---|
| `parts.py` | 형상과 피벗. 치수는 m |
| `geom.py` | 모델링 도구. `../BearCatG3LowPoly/geom.py`와 같다 |
| `style.py` | 세 가지 색과 채색 규칙 |
| `sprite_view.py`, `sprite_render.py`, `sprite_compose.py` | 게임 그림의 시점·배율, 렌더, 윤곽선과 축소 |
| `verify_model.py`, `compare_reference.py` | GLB 재검사, 레퍼런스와 윤곽 비교 |
| `preview.py`, `compare_sheet.py` | 비스듬히 본 3D 렌더, 비교판 |
| `model/` | `hmmwv_<변형>_<색>.glb` 8개, `.obj` / `.blend`, 색마다 256px 텍스처, `report.json`, `preview.png`, `preview_upgrades.png` |
| `sprite/` | 1024px 투명 PNG 37개와 `preview_schemes.png`(색 비교), `preview_upgrades.png`(업그레이드 비교), `preview_compare.png`(다른 기체와 크기 비교) |

## 변형과 부속

| 변형 | 내용 | 삼각형 |
|---|---|---|
| `soft` | 천 덮개와 천 문짝 네 개 | 6,696 |
| `open` | 덮개·지지대·문을 뗀 모습. 좌석 네 개, 운전대, 무전기, 적재함이 보인다 | 5,248 |

| `crew` | 업그레이드: 4도어 하드캡. 철제 문과 지붕, 뒷벽, 열린 적재함 | 5,820 |
| `avenger` | 업그레이드: 2도어 하드캡에 어벤저 방공포탑과 뒤쪽 전원 장치 | 6,692 |

레퍼런스에 있는 것만 만들었고 장갑형은 없다.

## 업그레이드 구조

차대·보닛·바퀴·앞좌석은 모든 변형이 함께 쓰고, 아래 부속(`.blend`의 컬렉션)만 갈아 끼운다. 목록은 `build_model.py`의 `VARIANTS`와 `report.json`의 `kits_by_variant`에 있다. 업그레이드 하나를 게임의 업그레이드 노드 하나로 쓸 수 있게 나눈 것이다. 두 업그레이드는 캡이 달라 함께 달 수 없다.

| 부속 | 내용 | `soft` | `open` | `crew` | `avenger` |
|---|---|---|---|---|---|
| `top`, `doors` | 천 덮개와 지지대, 천 문짝 | O | | | |
| `guard` | 앞 보호대 | O | O | O | O |
| `rear_seats` | 뒷좌석 | O | O | O | |
| `rigid_doors` | 철제 앞문 | | | O | O |
| `crew` | 철제 뒷문, 긴 지붕, 창 있는 뒷벽 | | | O | |
| `short_cab` | 짧은 지붕과 뒷벽, 뒷문 자리를 막는 옆판과 바닥 | | | | O |
| `avenger` | 받침, 회전포탑, 스팅어 4연장 발사기 2개, .50 기관총, 적외선 조준기, 전원 장치 | | | | O |

## 움직이는 부분

피벗은 `parts.py`의 `PIVOT`에 있다.

- 문: `door_front_l/r`, `door_back_l/r`(Z, 앞쪽 경첩). 우현은 +, 좌현은 - 방향으로 돌리면 바깥으로 열린다.
- 바퀴: `wheel_front_l/r`, `wheel_back_l/r`(X). 앞바퀴는 `steer_l/r`(Z) 아래에 있어 조향과 회전이 따로 된다.
- `hood`(X, 앞쪽 아래 경첩): 그릴과 전조등이 함께 넘어간다. 앞 보호대가 바로 앞에 있어 약 10°부터 닿으므로 크게 열 때는 `guard`를 끈다. 어벤저는 전원 장치가 뒷문을 막아 `tailgate`를 열 수 없다. `tailgate`(X, 아래 경첩), `steering_wheel`(위치만 맞춘 노드이며 축은 기울이지 않았다).
- 어벤저: `turret`(Z, 받침 링 중심), 그 아래 `launcher`(X, 발사기·기관총·적외선 조준기가 함께 오르내린다). `launcher` 축 위치는 레퍼런스에 표시가 없어 발사기 가운데로 정했다.
- 포탑과 캡의 간격이 레퍼런스에서도 좁아 3D로 돌리면 겹친다. 탄통은 좌현으로 30°부터 85°까지, 포탑 뒤쪽 장비는 좌우 약 115° 너머에서 캡에 들어간다. 게임 그림은 포탑을 위에 겹쳐 그리므로 영향이 없다.

## 채색

- `../MH60MLowPoly`의 2026-12-28 사용자 결정을 따른다. 이어진 면은 한 색(띠 단위), 유리는 `#33424a`, 야한 노란 표식 없음. `../AGENTS.md`의 높이 채색·부품 둘레 경계선 규칙과 부딪치는 곳은 이 최근 결정을 따랐다.
- 천(덮개와 문)은 차체와 다른 색표(`canvas`)를 쓴다. 천의 물결 주름은 형상에만 있고 색은 한 톤이며, 지지대 자리만 옆에서 옆까지 이어지는 밝은 띠다.
- `tan`은 MH-60M DAP과 같은 따뜻한 FDE에 조금 탁한 천, `olive`는 BearCat 시안과 같은 올리브, `mixed`는 FDE 차체에 올리브 천이다. 형상·UV·명도 단계는 같고 색표만 다르다. **2026-12-28 사용자가 `tan`(따뜻한 FDE)으로 정했다.** 게임에 연결할 때는 `_tan_` 그림을 쓴다. `.obj`와 `.blend`도 `tan`이 기본이다(`style.DEFAULT`). `olive`와 `mixed`는 고르지 않은 시안이며 비교용으로 남겨 두었다.
- 보닛의 인양 고리와 문 경첩은 바탕과 같은 색이다. 위에서 보면 짧은 토막선이 되기 때문이다.

## 게임 그림

- 시점(지평선 위 64°), 배율(1 m = 0.785칸, 1024px가 8칸이므로 `drawSize` 8), 윤곽선(1024px에서 10px)은 BearCat과 같다. 동·서·남·북을 모두 따로 렌더했다. 흡기구는 우현에, 운전대와 등화관제등은 좌현에만 있어 뒤집어 쓰지 않는다.
- `HD_HMMWV_<변형>_<색>_<방향>.png`: 차량 전체가 한 장이다. `avenger`만 포탑을 뺀 차체이고, 포탑은 `HD_HMMWV_avenger_turret_tan_<방향>.png`를 같은 캔버스에 겹친다(윤곽선 6px, 바로 위에서 본 `top` 포함). 포탑 축은 캔버스 중심에서 오른쪽/위로 동 (-100.5, 15.9), 서 (100.5, 15.9), 북 (0, -74.5), 남 (0, 106.2), `top` (0, -100.5) px다.
- 안테나 채는 윤곽선보다 가늘어 그림에서 뺐고 모델에는 있다. 캔버스 중심은 차량 원점 위 0.95 m다.

## 검증 (2026-12-28)

- 열린 모서리, 뒤집힌 면, 넓이 0인 면 없음. 가장 무거운 부품은 `top_cab` 284 삼각형.
- GLB 8개를 Blender에서 다시 열어 삼각형 수, 재질 1개, 변형마다 정해진 부속만 있음, 피벗 15개의 위치와 회전을 확인했다.
- 업그레이드를 넣은 뒤에도 기존 `soft`·`open` 그림 24개는 픽셀까지 그대로다.
- 두 번 빌드해 GLB·OBJ·PNG·`report.json`이 바이트까지 같음을 확인했다. `.blend`는 저장할 때마다 내부 값이 달라진다.
- 레퍼런스와 윤곽 일치도(IoU): 옆 0.978, 앞 0.978, 위 0.986. 거울·앞 보호대·하부를 뺀 차체는 옆 0.973, 앞 0.992, 위 0.992.
- 업그레이드 윤곽 일치도: 어벤저 포탑만 옆 0.975, 앞 0.963, 위 0.980. 어벤저 차량 전체는 옆 0.914, 앞 0.890, 위 0.947이다. 레퍼런스의 적재함 턱이 6.5 cm 높고 거울과 앞 보호대 위치가 다르기 때문이며, 차대는 이 폴더의 것을 유지하고 포탑을 그만큼 내렸다. 사진 스캔은 옆 0.840, 앞 0.842, 위 0.949이며 하부가 뭉개지고 지붕이 없어 참고값이다.
- 게임 크기(한 칸 48px, 24px)로 줄여 눈으로 확인했다. 게임 안에서는 확인하지 않았다. Blockbench에서 여는 것도 확인하지 않았다.

## 단순화·차이

- 와이퍼, 앞 보호대의 가는 세로대, 보닛 고정쇠, 연료통, 볼트는 뺐다. 게임 크기에서 1px보다 가늘거나 토막선이 된다.
- 보닛 흡기 그릴의 날 9개는 6개로 줄여 게임 크기에서도 줄무늬로 보이게 했다.
- 어벤저 포탑의 조종석 안쪽은 만들지 않고 유리로 막았다. 뒤쪽 장비는 상자 여섯 개로 줄였다.
- 하부의 서스펜션·구동축·배기관은 상자와 원통으로 줄였다.
