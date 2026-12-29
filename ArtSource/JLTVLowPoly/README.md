# JLTV 미군 사양 로우폴리 (새로 모델링)

`../HMMWVLowPoly`, `../BearCatG3LowPoly`와 같은 방식의 JLTV. 기본형은 **M1278 중화기형(HGC) + O-GPK 방호 포탑**이다.
Lobos Arsenal에 `HDA_JLTV`로 들어가 있다(`Helodrace-LobosArsenal/Docs/JLTV/README.md`). 게임 텍스처는 `package_game.py`가 이 폴더의 `_tan_` 그림에서 만든다.

- 레퍼런스: `Downloads/jltv-with-rws-belgian-army.zip`의 FBX. 단면에서 치수만 읽어 `parts.py`에 새로 적었다. 꼭짓점·면·텍스처·표식은 복사하지 않았다.
- 레퍼런스는 길이 6.08 m, 차체 폭 2.62 m, 높이 2.63 m로 공개 제원(약 6.2 × 2.5 × 2.6 m)과 비슷해 크기를 고치지 않았다. 축거 3.79 m는 레퍼런스 값이며 공식 수치는 찾지 못했다.
- 규격은 `../LowPolyPipeline/spec.json`(1 m = 0.875 unit, 16 px/unit). 축은 앞 +Y, 우현 +X, 위 +Z, 원점은 지면.

## 벨기에형 → 미군형

M1278을 고른 이유: 레퍼런스와 같은 4도어 + 개방 적재함 차체이고, 미 육군이 O-GPK를 이 형식의 표준 포탑으로 정했다는 공식 기사가 있다 [1].

| 구분 | 부분 | 근거 | 확신 |
|---|---|---|---|
| 유지 | 4도어 차체, 문 배치, 적재함과 틀, 흡기구, 거울, 발판, 범퍼 | 미군 차량 사진 [5][6] | 높음 |
| 유지 | 좌현 뒤 적재 상자 | 미군 사진 [5][6]. 부대마다 다를 수 있음 | 중간 |
| 제거 | FN deFNder Light 원격포탑과 7.62 mm 기관총 | 벨기에 도입 사양 [4] | 높음 |
| 제거 | 제조사 로고, 국가·부대 표식, 경고문 | 작업 규칙 | - |
| 변경 | 지붕 원판 → 열린 포탑 링(`hgc`), CROWS 받침(`rws`), 둥근 해치(`gp`) | 형식별 무장 [1][3] | 중간 |
| 추가 | O-GPK 방호 포탑 | [1][2] | 있음은 높음, **치수는 사진 어림** |
| 추가 | 뒤쪽 예비 바퀴, 안테나 | 미군 사진 [5][6] | 중간. 위치는 부대마다 다름 |

출처(2026-12 확인):
1. https://www.army.mil/article/231862/anti_tank_missile_gunners_get_enhanced_protection_with_new_armored_turret
2. https://www.army.mil/article/290229/picatinny_made_reducible_height_gunner_protection_kit_thriving_with_marine_corps/ (해병대는 접이식 RHGPK 사용)
3. https://oshkoshdefense.com/vehicles/jltv/ , https://en.wikipedia.org/wiki/Joint_Light_Tactical_Vehicle (형식 구분, 제원, CROWS 장착 사진)
4. https://www.armyrecognition.com/archives/archives-land-defense/land-defense-2020/fn-herstal-to-deliver-135-defnder-light-rws-remote-weapon-station-to-belgian-army
5. Wikimedia Commons: "L-ATV 34"(O-GPK), "L-ATV 31/32/36/37", "JLTV Training at Fort McCoy 7326562", "M1278 JLTV Heavy Guns Carrier (JLTV-HGC)"
6. DVIDS 이미지 5140662, 5140659, 8183438

**미확인**
- O-GPK의 실제 치수. 사진으로 어림했다. 앞쪽 비스듬한 벽의 길이와 벽·방패를 잇는 옆판은 M2HB의 탄통이 들어가도록 정한 것이라 실물과 다를 수 있다.
- A0과 A1의 외형 차이. 자료를 찾지 못해 어느 쪽이라고 적지 않는다.
- 미 육군이 M1278에 CROWS를 실제로 배치한 규모. `rws`는 장착 사진에 근거한 선택형이다.
- 보닛이 앞으로 열리는지와 펜더가 함께 움직이는지. 험비 방식으로 가정했다.
- 미 국방부 시험평가 보고서(DOT&E)와 해병대 체계사령부 페이지는 열리지 않아 읽지 못했다.

## 빌드

```powershell
& "C:\Program Files\Blender Foundation\Blender 5.1\blender.exe" -b --factory-startup -P ArtSource/JLTVLowPoly/build_model.py
& "C:\Program Files\Blender Foundation\Blender 5.1\blender.exe" -b --factory-startup -P ArtSource/JLTVLowPoly/verify_model.py
& "C:\Program Files\Blender Foundation\Blender 5.1\blender.exe" -b --factory-startup -P ArtSource/JLTVLowPoly/sprite_render.py -- .temp/jltv_layers tan
python ArtSource/JLTVLowPoly/sprite_compose.py .temp/jltv_layers
python ArtSource/JLTVLowPoly/compare_sheet.py ArtSource/JLTVLowPoly/sprite ArtSource/JLTVLowPoly/sprite
python ArtSource/JLTVLowPoly/compare_guns.py
python ArtSource/JLTVLowPoly/package_game.py
```

`sprite_render.py`는 색(`tan`, `olive`, `mixed`)마다 돌린다.

## 변형과 움직이는 부분

| 변형 | 내용 | 삼각형 |
|---|---|---|
| `hgc` | O-GPK 포탑, 예비 바퀴, 안테나 | 6,396 |
| `rws` | CROWS 받침, 예비 바퀴, 안테나 | 5,844 |
| `gp` | 닫힌 둥근 해치, 안테나 | 5,548 |

- `turret`(Z), `hatch`(X), `hood`(X, 앞쪽 경첩), `wheel_*`(X). 앞바퀴는 `steer_l/r`(Z) 아래에 있다.
- 앞문은 앞쪽 경첩(우현 +, 좌현 −가 열림), 뒷문은 **뒤쪽** 경첩(우현 −, 좌현 +가 열림).
- 총과 CROWS는 새로 만들지 않았다. 빈 노드 `gun_mount`(O-GPK 총가, 포탑과 함께 돎)와 `crows_mount`만 있다. 위치는 `parts.py`의 `MOUNT`. 비교판의 CROWS는 기존 `HD_CROWSII_M2_*`를 겹친 것이다.
- 총가에 얹는 총은 `../HeavyMachineGuns/output/M2HB/model.blend`(삼각대 `Tripod_body_001_Low / mount` 제외, 배율 1.654/1.6365)이고 원점을 `gun_mount`에 맞춘다. `model/preview_gun.png`가 그 모습이다.
- Mk 19와 M240B(2026-12-29, 사용자 요청 "여러 기총이랑 CROWS 달수 있게하자")는 `../HMMWVLowPoly`의 M1151 GLB에서 총 부품만 불러온다(`gun.kit`). 형상은 험비와 같고 두 가지만 다르다.
  - Mk 19는 `gun_mount`보다 4.5 cm 뒤에 둔다. 총가가 험비보다 3 cm 앞이라 그대로 두면 탄통이 좌현 방패를 뚫는다.
  - 총의 금속색을 42/255 밝힌다. 험비는 포탑 바닥이 차체 색이지만 여기는 검은 구멍이라 어두운 총이 묻힌다. 차량 색은 그대로다.

## 게임 그림과 색

- 시점 64°, 1024px = 8칸, 윤곽선 차체 10px·포탑 6px. BearCat과 같다. 캔버스 중심은 차량 원점 위 1.3 m.
- `HD_JLTV_<변형>_<색>_<방향>.png`와 포탑 `HD_JLTV_turret_<색>_<방향>.png`(바로 위에서 본 `top` 포함). 포탑 축은 캔버스 중심에서 동 (−55.3, +58.2), 서 (+55.3, +58.2), 북 (0, +8.5), 남 (0, +107.8)px(오른쪽, 위).
- `HD_JLTV_turret_m2_tan_<방향>.png`는 총가에 기존 M2HB 모델을 얹은 포탑이다(`gun.py`가 불러온다). 게임은 이것을 쓴다. 고른 색인 `tan`만 저장소에 두었다. 총구는 회전축 앞 1.655 m다.
- `HD_JLTV_turret_mk19_tan_<방향>.png`, `HD_JLTV_turret_m240_tan_<방향>.png`는 같은 포탑에 다른 총을 얹은 것이다. 총구는 각각 1.065 m, 1.150 m 앞이다. `sprite/preview_guns.png`가 험비와 나란히 놓은 비교판이다.
- 안테나 채는 윤곽선보다 가늘어 그림에서 뺐고 모델에는 있다.
- `tan`(따뜻한 FDE, 기본), `olive`, `mixed`(FDE 차체 + 올리브 포탑. 해병대 M1278 사진에 있는 조합). **2026-12-28 사용자가 `tan`(따뜻한 FDE)으로 정했다.** 게임에 연결할 때는 `_tan_` 그림을 쓴다. `.obj`와 `.blend`도 `tan`이 기본이다. `olive`와 `mixed`는 고르지 않은 시안이며 비교용으로 남겨 두었다.

## 검증 (2026-12-28)

- 열린 모서리, 뒤집힌 면, 넓이 0인 면 없음. 가장 무거운 부품은 `cab` 264 삼각형.
- GLB 9개를 다시 열어 삼각형 수, 재질 1개, 피벗 13개의 위치와 회전을 확인했다. 문제 없음.
- 레퍼런스 윤곽 일치도(IoU, 원격포탑 제외): 미군용 부속을 뺀 차체는 옆 0.961, 앞 0.944, 위 0.961. 부속을 모두 켜면 옆 0.837, 앞 0.820, 위 0.928이며 포탑·예비 바퀴·안테나 때문이다.
- 남은 차이: 앞 범퍼 아래 견인부와 하부 보호판, 차체 뒤 아래 배관은 줄였다. 앞 범퍼 바깥 모서리는 레퍼런스보다 조금 안쪽이다.
- 게임 크기(한 칸 48px, 24px)로 줄여 눈으로 확인했다.
- M2HB를 `gun_mount`에 얹어 메시가 겹치는지 계산했다(`gun_check.py`). 고각 −10~45°(정면), 선회 30°마다 고각 −10·0·20°에서 총 본체는 방패·벽·차체·안테나와 겹치지 않는다. 탄통은 20°까지 겹치지 않고 **25°부터 좌현 방패에 닿는다**(그 사이는 재지 않았다). 총가와 총 받침이 맞닿는 것은 의도한 것이다.
  - 이 검사로 고친 것: 탄통이 좌현 앞벽과 창을 뚫어 양쪽 앞벽을 짧게 하고 그 창을 뺐다. 대신 바깥쪽에 옆판을 세웠다. 총 아래로 5 cm 비어 있던 총가를 높였다.
- 같은 검사에서 Mk 19는 10°까지 겹치지 않고 20°에서 탄통 받침이 좌현 방패에 닿는다. M240B는 25°까지 겹치지 않고 30°에서 개머리판이 링에 닿는다. 험비 모델의 여유와 비슷하다. 총을 더한 뒤에도 기존 그림과 게임 텍스처는 바이트까지 같다.
- 같은 소스로 세 번 빌드해 GLB 9개, OBJ·MTL, 색별 PNG, `report.json`이 바이트까지 같음을 확인했다. `.blend`는 저장할 때마다 내부 값이 달라진다.
- Lobos Arsenal에서 여섯 방향, 돌린 포탑, 다섯 가지 지붕(M2HB, Mk 19, M240B, CROWS, 해치)을 게임 화면으로 확인했다.
- 하지 않은 것: Blockbench에서 열기.

```powershell
& "C:\Program Files\Blender Foundation\Blender 5.1\blender.exe" -b --factory-startup -P ArtSource/JLTVLowPoly/gun_check.py -- .temp/jltv_gun tan m2   # m2, mk19, m240
```

저장소 파일을 덮어쓸 때 드물게 `OSError: [Errno 22]`가 난다(다른 프로그램이 파일을 읽는 중으로 보인다). 그 뒤 파일은 옛 상태로 남으므로 다시 실행한다.
