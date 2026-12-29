# MH-60M 로우폴리 (새로 모델링)

`low-poly-m3a3-bradley`(Blockbench)와 같은 문법의 MH-60M 블랙호크. 2026-12-28 사용자 요청: 원본을 줄여서 고치는 방식이 아니라 **레퍼런스로만 보고 새로 만든다**.
도색은 따뜻한 FDE와 검정 두 가지다. 무장형(DAP)과 수송형의 게임 그림을 모두 이 모델에서 만든다. 예전 수송형 그림의 작업 폴더(`../MH60M`)는 건드리지 않았고, 시점 설정(`style.json`)만 읽는다.

- 레퍼런스: `.texture/ref/mh-60m-dap-all-loadouts-broken-arrow`의 무장 없는 기본형(`1_MH_60M_clean`). 단면과 정투영 렌더에서 치수를 읽어 `parts.py`에 직접 적었다. 원본의 꼭짓점·면·텍스처는 복사하지 않았다.
- 규격: `../LowPolyPipeline/spec.json`과 같은 1 m = 0.875 unit, 1 unit = 16 px, 보간 없음, 부품마다 한 톤 + 1px 패널선.
- 축(Blender): 앞 +Y, 우현 +X, 위 +Z. 원점은 주로터 축 아래 지면.

## 빌드

```powershell
& "C:\Program Files\Blender Foundation\Blender 5.1\blender.exe" -b --factory-startup -P ArtSource/MH60MLowPoly/build_model.py
$env:MH60M_PAINT = 'black'   # 검정 도색: model/black/에 GLB와 텍스처만 쓴다
& "C:\Program Files\Blender Foundation\Blender 5.1\blender.exe" -b --factory-startup -P ArtSource/MH60MLowPoly/build_model.py
Remove-Item Env:MH60M_PAINT
```

| 파일 | 내용 |
|---|---|
| `parts.py` | 형상. 동체는 고리 19개짜리 케이지(`RINGS`), 나머지는 상자·회전체·로프트. 치수는 m |
| `arms.py` | 무장과 배치(`WEAPONS`, `LOADOUTS`) |
| `style.py` | 팔레트와 픽셀 채색 규칙(패널선, 점검창, 유리) |
| `geom.py` | 모델링 도구 |
| `sprite_render.py`, `sprite_compose.py`, `sprite_view.py` | 위와 양 옆에서 본 렌더, 근접항공지원용 게임 텍스처와 레일 위치표. 시점은 `sprite_view.py` |
| `transport_render.py`, `transport_compose.py` | 수송형 게임 텍스처(우현 64° 시점). 객실 문은 따로 나온다 |
| `outline.py` | 검은 윤곽선과 축소. 스프라이트 스크립트가 함께 쓴다 |
| `sprite/preview_dap*.png`, `sprite/preview_transport.png` | 게임 그림 미리보기. DAP은 남은 발수별로 위에서 본 것과 동·서쪽 측면(`_black`은 검정), 수송형은 문을 닫은 것과 연 것 |
| `model/` | `mh60m.glb`(날개·프로브 있음, 무장 없음), `mh60m_slick.glb`(날개·프로브 없음), `mh60m_transport.glb`(수송형), `mh60m_<배치>.glb`, `.obj` / `.blend` / `.png`(512px), `report.json`, `preview.png`, `preview_loadouts.png`, `preview_game_view.png`. 검정 도색은 `black/`에 같은 이름의 GLB |

출력 파일이 잠겨 실패하면 명령 끝에 `-- <다른 폴더>`를 붙여 빌드한 뒤 복사한다.

## 채색 (2026-12-28 사용자 요청: 림월드에 어울리는 FDE)

- 2026-12-28 사용자 결정: 곡면을 폴리곤마다 다른 톤으로 칠하지 않는다. **이어진 면은 한 색**으로 칠한다. 참조 브래들리는 임시 그림이라 채색 기준으로 삼지 않고, 게임의 A-10C·P-47·수송형 MH-60M처럼 넓은 단색 면과 깨끗한 경계를 따른다.
- 톤은 면이 아니라 띠 단위로 정한다. 로프트의 한쪽 옆을 따라 기수에서 꼬리까지 이어지는 면들이 한 띠(`geom.M.S`)이고, 띠 전체의 평균 방향으로 윗면·경사면·옆면·아랫면 네 단계 중 하나를 고른다. 날개와 수평안정판 윗면은 각각 한 톤이고, 수평안정판은 위에 겹친 수직꼬리날개가 드러나도록 한 단계 어둡다.
- 그 위에 부품 역할(`ROLE`)과 겹침(`RAISED` 한 단계 밝게, `LOW` 한 단계 어둡게)만 더한다. 페인트는 어두울수록 채도가 낮은 10단계(`tones`)다.
- 동체 옆면에는 패널선과 점검창을 그리지 않는다. 기어박스 덮개와 엔진 덱의 옆면 표시도 위에서 보이는 경사면에서는 뺀다. 끊긴 토막으로 남기 때문이다.
- 2026-12-29 사용자 결정: 전체 톤이 황갈색(tan)에 가까워 **살짝 어두운 FDE**로 낮췄다. 색표는 `tones((1, .84, .62), 52, 198)`이고 전에는 `tones((1, .862, .668), 58, 222)`였다. AH-64E(`../AH64ELowPoly`)와 같은 값을 쓰므로 한쪽을 바꾸면 다른 쪽도 맞춘다. 단계 번호와 검정 도색은 그대로다. FDE 지상 차량은 예전 값이라 헬기보다 조금 밝다. `model/preview.png`와 `model/preview_loadouts.png`는 형상 참고용이라 예전 색 그대로다.
- 2026-12-28 사용자 결정: 기수의 레이더 덮개는 검은 윤곽선에 묻히지 않게 중간 회색(`dark:5`)이다.
- 2026-12-28 사용자 결정: 검정 도색은 두 농도 가운데 **짙은 쪽**(명도 22~92)이다. 단계와 규칙은 FDE와 같고 색표만 바꾼다(`style.py`의 `BLACK`). 유리는 도색에 묻히지 않게 조금 밝은 `#3f535e`, 객실 안은 문을 열었을 때 구멍으로 보이게 더 어둡다.
- 유리는 윤곽선과 구분되는 청회색 `#33424a`다. 주로터의 노란 표식은 없앴다.
- 2026-12-28 사용자 결정: 날개·발사대·미사일을 색으로 구분한다. **날개 윗면은 동체보다 밝게**(`WING`, 페인트 8단계), **파일런과 M299·M310 발사대·레일은 어둡게**(`PYLON`, `LAUNCHER`) 칠해, 날개 뒤에서는 미사일만 황갈색으로 보이고 쏜 자리가 비어 보인다. 날개와 동체 사이에 경계선은 넣지 않는다(비교한 뒤 뺀 안).
- 발사대를 뺀 무장은 같은 FDE다. DAGR 로켓은 이미 있는 AGR-20A처럼 FDE 몸통에 어두운 앞부분으로 칠했다.
- `preview_game_view.png`: 왼쪽 위가 예전 수송형 게임 그림, 나머지가 이 모델을 같은 시점(64°)·배율·윤곽선(13px)으로 렌더한 slick, 무장 없음, cannon.

## 날개·급유 프로브 없는 변형

`mh60m_slick.glb`(7,634 삼각형). 날개·파일런·투하기·날개끝 등과 급유 프로브를 빼고 무장 장착 노드(`hp_*`)도 뺐다. 문의 미니건은 남긴다.
`.blend`에서는 `wings`, `probe` 컬렉션으로 따로 켜고 끌 수 있다.

## 수송형

2026-12-28 사용자 요청: `mh60m_transport.glb`(7,462 삼각형). 무장 날개와 급유 프로브에 더해 **기수의 관측장비**(레이더와 덮개, FLIR)를 떼고, 그 자리를 둥근 기수(`nose_cap`)로 막았다. 문의 미니건과 호이스트는 남긴다. DAP처럼 FDE와 검정이 있다.

```powershell
& "C:\Program Files\Blender Foundation\Blender 5.1\blender.exe" -b --factory-startup -P ArtSource/MH60MLowPoly/transport_render.py -- ArtSource/MH60MLowPoly/model/mh60m_transport.glb .temp/mh60m_layers_transport
& "C:\Program Files\Blender Foundation\Blender 5.1\blender.exe" -b --factory-startup -P ArtSource/MH60MLowPoly/transport_render.py -- ArtSource/MH60MLowPoly/model/black/mh60m_transport.glb .temp/mh60m_layers_transport_black
python ArtSource/MH60MLowPoly/transport_compose.py .temp/mh60m_layers_transport .temp/mh60m_layers_transport_black
```

- 출력은 `Textures/Effects/Aircraft/MH60M/HD_MH60M_*.png`이고, 손으로 그렸던 예전 그림을 대신한다. 캔버스·시점·회전축은 예전과 같다. `Base`(기체), `DoorFront`·`DoorOutline`(우현 객실 문과 그 테두리), `1Fly~4Fly`(주회전익과 꼬리 회전익이 함께 든 프레임. DAP 텍스처를 쓰므로 `sprite_compose.py`를 먼저 돌린다), `UI`. 검정은 `Black/`에 도색이 바뀌는 것만 있다.
- 문 그림은 **열린 자리**에 그려져 있다. 닫을 때는 게임 코드가 기수 쪽으로 1.42칸(16칸 크기 기준, 1.81 m) 옮긴다.

## 무장

2026-12-28 사용자 요청: 이미 그려진 무장은 빼고 **없는 것만** 만들어 단다.

- 이미 있음(만들지 않음): AGM-114 헬파이어, 히드라 70 로켓탄, AGR-20A, FIM-92 스팅어 미사일.
- 새로 만듦: M230 기관포, M261(19연장)·M260(7연장) 로켓포드, DAGR 로켓과 4발 발사관, M299(4레일)·M310(2레일) 발사대, ATAS 발사기.

| 파일 | 안쪽 | 바깥쪽 | 삼각형 |
|---|---|---|---|
| `mh60m_hellfire.glb` | M299 (빈 레일) | M310 (빈 레일) | 9,282 |
| `mh60m_cannon.glb` | M230 | M260 | 10,274 |
| `mh60m_rockets.glb` | M261 | M260 | 10,850 |
| `mh60m_dagr.glb` | M299 + DAGR 4통 | M310 + DAGR 2통 | 13,314 |
| `mh60m_atas.glb` | M299 (빈 레일) | ATAS | 10,154 |

무장은 `hp_inner_l/r`, `hp_outer_l/r` 노드 아래에 있다. `.blend`에는 전부 들어 있고 무장별 컬렉션을 켜고 끄면 된다(기본 표시: cannon).
M299·M310 레일에는 헬파이어를 달 자리로 빈 노드 `hellfire_mount_1~6_l/r`(기수 방향 +Y)를 두었다.
cannon 배치의 바깥쪽 M260은 레퍼런스에 없는 조합이다(레퍼런스는 M230만 단다).

## 헬파이어: 게임 텍스처를 따로 올린다

2026-12-28 사용자 결정: 헬파이어는 모델로 만들지 않고 **게임에 있는 `HD_AGM114K/L_proj_off` 텍스처를 레일 위치에 한 발씩 그린다.** 쏜 미사일은 그리지 않으면 되므로 발사 뒤 빈 레일이 그대로 표현된다.

- 2026-12-28 사용자 결정: MH-60M DAP은 근접항공지원 기체로 넣고, 레일이 미사일을 가려도 된다.
- 2026-12-28 사용자 결정: 동쪽·서쪽으로 날 때는 측면 그림을, 나머지 방향에서는 바로 위에서 본 그림을 쓴다. 측면 그림은 진행 방향만큼 기울여 그리며, 정동·정서에서 30°를 넘으면 상승·강하하는 것처럼 보여 위에서 본 그림으로 바꾼다. 측면 시점은 지평선 위 45°(`SIDE_ELEVATION`)다. 수송형 그림처럼 옆면과 윗면이 함께 보이는 각도다.
- 급유 프로브와 꼬리 회전익이 우현에만 있어 동쪽(우현)과 서쪽(좌현) 그림을 따로 렌더한다. 뒤집어 쓰지 않는다.
- 출력은 `Textures/Effects/CAS/MH60M/HD_MH60M_DAP_*.png`: `Outline`(기체 테두리), `Body`(기체와 레일), `MissileOutline`(미사일 한 발 몫의 테두리. 미사일과 함께 사라져야 해서 나눴다), `Rotor1~4`(회전익), `TailRotor1~4`(꼬리 회전익), `UI`(메뉴용 완성 그림). 측면은 `EastOutline`·`EastBody`·`EastNear`와 `WestOutline`·`WestBody`·`WestNear`다. `Near`는 카메라 쪽 날개와 발사대로, 그쪽 미사일 위에 그린다.
- 꼬리 회전익(2026-12-28 사용자 결정)은 기체 그림에 박힌 원판 대신 흐린 날개 4장을 게임에서 돌린다. 둥근 그림 한 벌을 시점마다 납작하게 줄여 쓰며, 크기와 위치는 스크립트가 출력하는 `tail rotor` 줄을 `CasGunshipVisual.cs`에 넣는다. 우현에 있으므로 서쪽 그림에서는 기체 뒤에, 나머지에서는 기체 위에 그린다.
- 스크립트가 출력하는 레일 위치표는 `Source/Helodrace/WildWest/CasGunshipVisual.cs`의 `Rails`에 넣는다. 그리는 순서는 미사일 테두리 → `Outline` → 미사일 → `Body` → 회전익이고, 측면은 미사일 테두리 → `Outline` → 먼 쪽 미사일 → `Body` → 가까운 쪽 미사일 → `Near` → 회전익이다.
- 미사일 크기는 투사체 def의 `drawSize`(2.28)를 그대로 쓴다. 헬기 축척으로 1.58 m라 실물(1.63 m)에 가깝고, 비행 중 배율 1.15를 곱하면 발사 직후 미사일 크기와 같다.
- 안쪽 M299의 아래 미사일은 위 미사일에 가려 위 미사일을 쏜 뒤에 보인다. 바깥쪽부터 쏜다.
- 문 미니건은 DAP처럼 전방 고정으로 돌려 렌더한다. 1px보다 가는 HF 안테나 선과 꼬리 붐 손잡이는 테두리만 부풀리고, 기어박스 위 십자 안테나는 얼룩처럼 보여서 뺀다.
- 회전익은 `HD_MH60M_DAP_Rotor1~4`다. 2026-12-28 사용자 결정: 수송형 그림을 고쳐 쓰지 않고 `sprite_compose.py`가 이 모델의 날개 평면과 허브로 새로 그리며, **십자 허브는 날개처럼 흐리게** 번지게 한다(`SMEAR` 22°). 이전 그림은 날개 뿌리가 계단처럼 꺾이고 허브가 회전축에서 벗어나 있었다. 노란 띠는 없고, 색과 농도는 수송형 그림에서 쟀다. 게임 코드의 크기·위치 값을 그대로 쓰도록 수송형과 같은 64° 캔버스에 그린다. 위에서 본 기체에는 세로로 늘려 원으로 되돌리고, 측면에는 45° 시점에 맞게 납작하게 줄인다.

```powershell
& "C:\Program Files\Blender Foundation\Blender 5.1\blender.exe" -b --factory-startup -P ArtSource/MH60MLowPoly/sprite_render.py -- ArtSource/MH60MLowPoly/model/mh60m_hellfire.glb .temp/mh60m_layers
python ArtSource/MH60MLowPoly/sprite_compose.py .temp/mh60m_layers
```

검정 도색은 `model/black/mh60m_hellfire.glb`를 `.temp/mh60m_layers_black`에 렌더한 뒤 `sprite_compose.py .temp/mh60m_layers_black --black`으로 만든다. `Black/`에 `Body`·`Near`·`UI`만 쓰고, 테두리·회전익·레일은 FDE와 함께 쓴다.

## 움직이는 부분

`main_rotor`(Z), `tail_rotor`(로컬 X, 20° 기운 축), `door_l`/`door_r`(-Y로 미닫이), `stabilator`(X), `wheel_l`/`wheel_r`/`wheel_tail`(X), `flir`, `gun_l`/`gun_r`.
문 뒤에는 객실(바닥·벽·좌석)이 있다. 조종석은 내부가 없고 유리가 불투명하다.

## 검증 (2026-12-28)

- 삼각형 8,114 (참조 브래들리 23,522, 레퍼런스 75,850). 열린 모서리·뒤집힌 면·넓이 0인 면 없음.
- 레퍼런스와 윤곽 일치도(IoU): 옆 0.954, 위 0.955, 앞 0.950, 로터·꼬리를 뺀 동체 옆 0.964.
- 무장만 떼어 잰 윤곽 일치도(옆/앞/위): M230 0.84/0.77/0.81, M261+M260 0.89/0.88/0.95, DAGR 0.80/0.87/0.93, M299+ATAS 0.87/0.87/0.87. 작은 부품이라 몇 cm 차이도 크게 잡힌다.
- GLB를 Blender에서 다시 열어 계층, 문 열림, 두 로터 회전을 렌더로 확인했다.
- FDE 채색 뒤 GLB 6개를 다시 열어 삼각형 수, 재질 1개, slick에 날개·프로브·`hp_*`가 없음을 확인했다. 형상은 바뀌지 않았다.
- 헬파이어 장착점: 레퍼런스 6번 배치의 헬파이어 12발과 중심 위치가 1.5px(1024px 그림) 안에서 맞는다.
- 채색을 바꾼 뒤에도 삼각형 수와 레일 위치표는 그대로다.
- 날개·발사대 색을 바꾼 뒤(2026-12-28) OBJ 형상, 윤곽선 텍스처, 모든 게임 텍스처의 투명도, 레일 위치표가 바뀌지 않았음을 비교로 확인했다. 색만 바뀌어 게임 안에서는 다시 확인하지 않았다.
- 근접항공지원 그림은 RimWorld 1.7에서 `Source/Tests/CasGunship`으로 비행·발사·선회 화면을 확인했다.
- Blockbench에서 여는 것은 확인하지 않았다.

## 단순화·차이

- 유압 호스, 케이블 커터 일부, 하부 갈고리, 파일런 고정쇠는 뺐다. 수평안정판의 구멍 4개는 픽셀로 그렸다.
- 레퍼런스에서 한쪽만 유리인 기수 아래 창은 양쪽에 넣었다.
- 로켓포드와 ATAS 관은 비어 있거나 막힌 모습이다. 히드라 탄두는 넣지 않았다.
