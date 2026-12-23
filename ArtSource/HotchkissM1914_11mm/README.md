# 호치키스 M1914 11mm 기구 사격형

11×59mmR(11mm Gras/Vickers)을 쓰는 대기구용 호치키스를 1916년식 삼각대에 올린 모델이다. 2026-12-23 제작. 게임에는 `HD_Building_M1914Hotchkiss`(거치 기관총)로 들어가 있다.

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
- `package.py`: `output/Runtime/`의 게임용 그림(총 아래층·위층, 삼각대, 아이콘, 남은 탄 수별 보탄판 25장, 탄약 아이템 3장), 보탄판 이동 검수 그림(`output/feed_preview.png`),  M2HB·M1917 동일 축척 비교(`output/preview.png`).
- 색은 `paint.json`. 금속·황동·FDE 삼각대 색은 `../HeavyMachineGuns`를 따른다.
- 게임 정의가 쓰는 크기(`gun_draw_tiles`, `mount_draw_tiles`)와 총구 위치는 `output/manifest.json`에 있다. 그림은 모두 북쪽(+Y)을 향한다.

## 검사 (2026-12-23)

- 사진과 측면 외곽선 IoU 0.944(전시 받침판 구간 일부 제외). 방아쇠울 안쪽을 채워 비교해 실제 차이보다 낮게 나온다.
- 209개 부품, 40,544 삼각형, 열린 모서리 0.
- 게임 안 확인은 아래 "게임 연결"에 적었다.

## 게임 연결 (2026-12-23)

- 건물 `Defs/GreatWar/Buildings/Defense_M1914Hotchkiss.xml`, 총·탄 `Defs/GreatWar/Items/Weapons_M1914Hotchkiss.xml`. 탄약 아이템 `Defs/GreatWar/Items/Ammunition_11x59R.xml`.
- 총과 탄약은 만들거나 살 수 없고 사건 `HD_M1914HotchkissShipment`(`Defs/GreatWar/Incidents_M1914Hotchkiss.xml`)로만 들어온다. 20일째부터, 최소 20일 간격이다. 첫 화물은 총 1정과 탄약 480~720발, 총을 가진 동안에는 탄약만 온다.
- 보탄판은 `CompFeedStripTurret`이 총 아래층과 위층 사이에 그린다. 한 발마다 한 칸 움직이고, 24발을 쏘면 빈 판이 오른쪽으로 빠지고 새 판이 왼쪽에서 들어온다.
- `output/Runtime/`의 총·삼각대·아이콘은 `Textures/Buildings/Security/HeavyMachineGunsFDE/`에, `Strip/`은 그 아래 `M1914HotchkissStrip/`에, `HD_11x59R_Strip_*`는 `Textures/Weapons/GreatWar/Ammo/11x59mmR/Strips/`에 그대로 복사해 쓴다. 다시 만들면 복사하고 `drawSize`, `strip*` 값, `muzzleDistance`를 `manifest.json`에 맞춘다.
- 탄·탄피 그림은 `../Ammo11mm`, 편집 창의 보탄판 그림은 `../MixedAmmoUI`에서 만든다.
- 수치 근거: 소이탄 17.5g·610m/s와 보통탄 25g·440m/s는 자료값이다. 무게 48.4kg과 총열 31인치는 8mm형 수치다. 피해·관통·사거리·점화 확률은 게임용으로 정한 값이다.
- 실제 1.7 게임 검사 `Start-Checks.ps1 -MixedAmmo -Visible`(79 PASS): 화물 사건 2회, 탄약 아이템 장전, 탄 순서, 보탄판 이동과 교체를 확인하고 편집 창과 보탄판 다섯 장면을 찍어 눈으로 확인했다.
- `-FixedRelocation`: 포장·운반·재설치와 무게 확인 통과(전체 268 PASS). 총성·화염 설정도 게임에서 생성을 확인했다.
- CE 호환 정의는 Helodrace-CombatExtended에 있다. CE를 켠 게임에서는 실행하지 않았다.
