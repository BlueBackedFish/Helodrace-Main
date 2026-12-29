# Oshkosh M-ATV 미군 사양 로우폴리 (새로 모델링)

`../BearCatG3LowPoly`와 같은 방식의 M-ATV. 2026-12-28 사용자 요청: 받아 둔 모델을 레퍼런스로만 쓰고 **미군 사양으로 조정**한다.
이 저장소의 `Textures/`와 Def, C#은 건드리지 않았다. 게임 연결은 Lobos Arsenal에 있다.

- 기준 형식: **M1240A1, OGPK 유인 포탑**. 미 육군이 남긴 차량의 정비 기준(하부 방호 키트 포함)이고 사진 자료가 가장 많다. 2026-12-29에 M153 CROWS를 단 M1277의 지붕(`crows`)을 더했다.
- 레퍼런스: `Downloads/oshkosh-m-atv.zip`의 `matv.fbx`. 치수만 읽어 `parts.py`에 새로 적었다. 꼭짓점·면·텍스처는 복사하지 않았다.
- 배율: 원본은 축거 4.207 m로 실차보다 크다. 폭 ×0.90, 길이와 높이 ×0.934로 맞춰 축거 3.93 m가 되게 했다.
- 규격: 1 m = 0.875 unit, 1 unit = 16 px, 보간 없음. 축(Blender)은 앞 +Y, 우현 +X, 위 +Z, 원점은 두 차축 사이 지면이다.

## 미군 사양 조사

신뢰도: 상 = 공식 자료나 여러 사진이 일치, 중 = 사진 한두 장이나 2차 자료, 하 = 추정.

| 구분 | 항목 | 처리 | 근거 | 신뢰도 |
|---|---|---|---|---|
| 유지 | 차체, 문 4개(뒷문은 뒤쪽 경첩), 앞유리, 그릴, 옆 발판, 짐칸 틀, 흙받이 | 레퍼런스대로 | [문을 연 사진][mrap], [옆면][basin] | 상 |
| 유지 | 지붕 모서리 작업등, 앞유리 밑 카메라, 좌현 뒤 상자 | 레퍼런스대로 | [2018년 훈련][tr], [뒷면][range] | 중 |
| 변경 | 외국군 포탑 | OGPK(방탄판·방탄유리 벽, 좌우로 갈라진 총 방패) | [미 육군 기사][ogpk], [검문소][check], [위에서 본 모습][circle] | 상 |
| 변경 | 전체 크기 | 축거 3.93 m | [제원표][spec], [Wikipedia][wiki] | 중 |
| 변경 | 우현 뒤 상자 | 재머 안테나 기둥 | [검문소][check], [옆면][basin] | 중 |
| 변경 | 바퀴 휠 | 검정 | [2018년 훈련][tr], [뒷면][range] | 중 |
| 제거 | 앞 견인봉, 묶어 내린 긴 안테나, 뒤 사다리 선반 | 뺌 | 위 미군 사진들에서 보이지 않음 | 중 |
| 제거 | 외국 번호판·사자 표식, 기관총 | 뺌. 총은 기존 그림을 쓴다 | - | 상 |
| 추가 | 차체 뒤 예비 바퀴 | `spare` | [검문소][check], [포트 어윈][irwin]. 없는 차도 있음([뒷면][range]) | 중 |
| 추가 | 보닛 앞 모서리의 볼록 거울 | 긴 팔 거울 2개 | [검문소][check], [포트 어윈][irwin] | 상 |
| 추가 | 우현 앞 평판 재머 안테나 | `radios` | [검문소][check], 명칭은 [모형 포럼][kit] | 중 |
| 추가 | OGPK 머리 위 덮개 | 선택 부속 `cover` | [별도 개량품 설명][cover], [실물][rail] | 상 |

형식 이름은 [Wikipedia][wiki]와 [WarWheels][ww]를 대조했다. 하부 방호 키트는 [미 육군 기사][uik]에 나온다.

### 미확인

- 하부 방호 키트(UIK)의 겉모양은 확인하지 못해 형상에 넣지 않았다. A1과 기본형의 겉모습 차이도 확인하지 못했다.
- OGPK의 정확한 치수와 뒤판 모양, 포탑 축 위치(y -0.38 m), 예비 바퀴의 좌우 치우침(0.15 m)은 사진에서 어림했다.
- 보닛이 앞으로 넘어가는 구조는 걸쇠가 뒤쪽에 있는 데서 미루어 판단했다.
- OGPK 옆 창은 사진마다 2개나 3개다. 2개로 만들었다.
- 제원은 자료마다 다르다. 길이 6.05~6.27 m, 높이 2.59~2.7 m이고, 축거를 3.40 m로 적은 자료도 있으나 다른 치수와 맞지 않아 쓰지 않았다.
- 배포 제한 문구가 붙은 정비 교범이 검색에 나왔지만 근거로 쓰지 않았다.

[wiki]: https://en.wikipedia.org/wiki/Oshkosh_M-ATV
[ww]: https://warwheels.net/M-ATVindex.html
[spec]: https://militaryvehiclesdata.com/specsheets/land-vehicles/wheeled-armored/4-wheel-armored-vehicles/oshkosh-m-atv-family/oshkosh-m-atv-base-sxb-specsheet/
[ogpk]: https://www.army.mil/article/50173
[uik]: https://www.army.mil/article/73516
[cover]: https://www.defensemedianetwork.com/stories/afghanistan-combat-drives-army-turret-modification
[kit]: https://forums.kitmaker.net/t/m-atv-questions/55154
[check]: https://commons.wikimedia.org/wiki/File:M-ATV_at_checkpoint.jpg
[basin]: https://commons.wikimedia.org/wiki/File:MATV_in_basin.JPG
[tr]: https://commons.wikimedia.org/wiki/File:U.S._and_Turkish_Soldiers_training_181010-A-UQ901-019.jpg
[range]: https://commons.wikimedia.org/wiki/File:Range_Day.jpg
[circle]: https://commons.wikimedia.org/wiki/File:Circle_the_humvees,_afghanistan.jpg
[irwin]: https://commons.wikimedia.org/wiki/File:Fort_Irwin_National_Training_Center_-_M-ATV_-_1.jpg
[mrap]: https://commons.wikimedia.org/wiki/File:MRAP_140509-A-UK001-008.jpg
[rail]: https://commons.wikimedia.org/wiki/File:General_surveys_retrograde_operations_at_Afghan_rail_port_131014-A-WQ129-009.jpg
[mix]: https://commons.wikimedia.org/wiki/File:Stryker_Security_(6604346).jpg

## 빌드

```powershell
$b = "C:\Program Files\Blender Foundation\Blender 5.1\blender.exe"
& $b -b --factory-startup -P ArtSource/MATVLowPoly/build_model.py
& $b -b --factory-startup -P ArtSource/MATVLowPoly/verify_model.py
& $b -b --factory-startup -P ArtSource/MATVLowPoly/sprite_render.py -- .temp/matv_layers tan
python ArtSource/MATVLowPoly/sprite_compose.py .temp/matv_layers
python ArtSource/MATVLowPoly/compare_sheet.py ArtSource/MATVLowPoly/sprite ArtSource/MATVLowPoly/sprite
```

`sprite_render.py`는 색(`tan`, `olive`, `mixed`)마다 한 번씩 돌린다. `parts.py`가 형상과 피벗, `style.py`가 색이고 나머지 파일의 역할은 BearCat과 같다.

## 변형과 부속

| 변형 | 재머 `radios` | 무전 안테나 `whips` | 예비 바퀴 `spare` | 머리 위 덮개 `cover` | 삼각형 |
|---|---|---|---|---|---|
| `ogpk` | O | O | O | | 5,806 |
| `cover` | O | O | O | O | 5,870 |
| `slick` | | | | | 5,190 |
| `crows` | O | O | O | | 5,502 |

`crows`는 유인 포탑을 빼고 링을 덮개로 막은 M1277 지붕이다. CROWS 자체는 모델에 없고 빈 노드 `crows_mount`만 있다.

## 움직이는 부분

- 문 `door_front_l/r`(앞쪽 경첩), `door_back_l/r`(뒤쪽 경첩)은 Z축. 안에 실내가 있다. 보닛 `hood`는 X축이고 앞으로 넘어간다.
- 포탑 `turret`은 Z축 (0, -0.38, 2.60) m. 그 아래 `gun`은 빈 총 거치점 (0, 0.18, 2.98) m이다.
- 조향 `steer_l/r`(Z)이 앞바퀴 `wheel_front_l/r`(X)을 싣는다. 뒷바퀴는 `wheel_back_l/r`(X).
- CROWS 축 `crows_mount`는 (0, 0.10, 2.70) m로, 포탑 링 중심보다 0.48 m 앞이다. 축거 3.93 m를 자로 써서 [포트 어윈 2](https://commons.wikimedia.org/wiki/File:Fort_Irwin_National_Training_Center_-_M-ATV_-_2.jpg)와 [3](https://commons.wikimedia.org/wiki/File:Fort_Irwin_National_Training_Center_-_M-ATV_-_3.jpg)에서 재면 y 0.03~0.11 m, [앞 사진](https://commons.wikimedia.org/wiki/File:M153_CROWS_mounted_on_a_U.S._Army_M-ATV.jpg)에 카메라를 맞추면 0.15 m(오차 약 0.2 m)다. 덮개와 해치의 폭은 사진에 보이지 않아 어림했다.

## 채색

- 이어진 면은 한 색, 유리는 `#33424a`. 실존 부대 표식·번호판·상표는 없다.
- `tan`(기본)은 MH-60M DAP과 같은 따뜻한 FDE, `olive`는 BearCat의 올리브, `mixed`는 올리브 차체에 FDE 보닛이다. `mixed`는 [실제 사진][mix]에 있는 조합이다. **2026-12-28 사용자가 `tan`(따뜻한 FDE)으로 정했다.** 게임에 연결할 때는 `_tan_` 그림을 쓴다. `olive`와 `mixed`는 고르지 않은 시안이며 비교용으로 남겨 두었다.

## 게임 그림

- 지평선 위 64°, 1 m = 0.785칸, 1024px = 8칸(`drawSize` 8). 윤곽선은 차체 10px, 포탑 6px다.
- `HD_MATV_hull_full|slick_<색>_<방향>` 위에 `HD_MATV_turret_open|cover_<색>_<방향>`을 같은 캔버스로 겹친다. `_top`은 자유 회전용이다.
- 가는 무전 안테나와 그 받침은 게임 크기에서 점으로 남아 그림에서 뺐다. 모델에는 있다.

캔버스 중심에서 오른쪽/위로 잰 px:

| | 동 | 서 | 북 | 남 | top |
|---|---|---|---|---|---|
| 포탑 축 | -43.2, 59.5 | 43.2, 59.5 | 0, 20.6 | 0, 98.3 | 0, -43.2 |
| 총 거치점 | 13.1, 76.2 | -13.1, 76.2 | 0, 88.0 | 0, 64.5 | 0, 13.1 |

게임에는 Lobos Arsenal의 `HDA_MATV`로 들어간다(`Helodrace-LobosArsenal/Docs/MATV/README.md`). `package_game.py`가 `tan` 그림을 옮기고, `gun_art.py`가 기존 M2HB 그림을 총 거치점에 얹는다.

### 지붕 무기 (2026-12-29)

- Mk 19와 M240B는 험비(`../HMMWVLowPoly`)의 총을 `roof_gun.py`가 `../JLTVLowPoly/gun.py`를 거쳐 불러와 `gun` 거치점에 얹는다. 세 트럭의 총이 같다. 그림은 `turret_mk19`, `turret_m240`이고, 총구는 포탑 축에서 1.015 m와 1.10 m 앞이다.
- M-ATV 포탑은 앞이 좁아 험비의 탄통 자리로는 탄통이 왼쪽 방패와 벽을 뚫는다. 그래서 Mk 19 탄통은 총과 나란하게 돌려 방패 안쪽에, M240B 탄통은 6 cm 안쪽에 두었다.
- `gun_check.py`로 확인: 고각 -10~20도와 포탑 30도 간격 전 방향에서 거치대 말고는 닿는 곳이 없다. 30도에서는 두 탄통이 벽에, Mk 19 받침판과 M240B 개머리판이 링 안쪽에 닿는다. 게임 그림은 고각을 쓰지 않는다.
- CROWS는 험비의 `m1151_turret_crows` 그림을 그대로 `hull_crows` 위에 겹친다. 기본 M2HB 그림은 바뀌지 않았다.
- `compare_guns.py`가 네 가지 무기의 비교 그림 `sprite/preview_guns.png`를 만든다.
- `package_game.py`가 새 포탑, `crows_*` 차체, `Icons/`까지 내보내고 Def에 넣을 값을 찍는다. projectileOffset은 m2 1.215, mk19 0.757, m240 0.821, crows 0.806이다. 2026-12-29 Arsenal에 넣었다(`Docs/MATV/README.md`의 업그레이드).

## 검증 (2026-12-28)

- 열린 모서리, 뒤집힌 면, 넓이 0인 면 없음. 가장 무거운 부품은 `cab` 302 삼각형.
- GLB 9개를 다시 열어 삼각형 수, 재질 1개, 변형별 부속, 피벗 13개의 위치와 회전을 확인했다.
- 두 번 빌드해 `.blend`를 뺀 결과가 바이트까지 같음을 확인했다.
- 그림 54장이 모두 1024px 투명 PNG이고 가장자리에 닿지 않는다. 한 칸 48px와 24px로 줄여 눈으로 확인했다.
- 크기를 맞춘 레퍼런스와 윤곽 일치도(IoU): 전체는 옆 0.824, 앞 0.812, 위 0.932. 포탑·견인봉·뒤 선반과 추가한 미군 장비를 뺀 차체는 옆 0.931, 앞 0.910, 위 0.962다. 전체 값이 낮은 것은 주로 포탑 교체, 안테나, 예비 바퀴 때문이다. 차체에 남은 차이는 옆거울 팔의 방향, 앞유리 앞의 가는 줄, 하부 현가장치 단순화다.
- 게임 안에서는 확인하지 않았다. Blockbench에서 여는 것도 확인하지 않았다.
