# MH-60M 로우폴리 (새로 모델링)

`low-poly-m3a3-bradley`(Blockbench)와 같은 문법의 MH-60M 블랙호크. 2026-12-28 사용자 요청: 원본을 줄여서 고치는 방식이 아니라 **레퍼런스로만 보고 새로 만든다**.
색은 모드의 기존 스프라이트(`../MH60M`)에 맞춘 FDE다. 스프라이트 자체는 건드리지 않았다.

- 레퍼런스: `.texture/ref/mh-60m-dap-all-loadouts-broken-arrow`의 무장 없는 기본형(`1_MH_60M_clean`). 단면과 정투영 렌더에서 치수를 읽어 `parts.py`에 직접 적었다. 원본의 꼭짓점·면·텍스처는 복사하지 않았다.
- 규격: `../LowPolyPipeline/spec.json`과 같은 1 m = 0.875 unit, 1 unit = 16 px, 보간 없음, 부품마다 한 톤 + 1px 패널선.
- 축(Blender): 앞 +Y, 우현 +X, 위 +Z. 원점은 주로터 축 아래 지면.

## 빌드

```powershell
& "C:\Program Files\Blender Foundation\Blender 5.1\blender.exe" -b --factory-startup -P ArtSource/MH60MLowPoly/build_model.py
```

| 파일 | 내용 |
|---|---|
| `parts.py` | 형상. 동체는 고리 19개짜리 케이지(`RINGS`), 나머지는 상자·회전체·로프트. 치수는 m |
| `arms.py` | 무장과 배치(`WEAPONS`, `LOADOUTS`) |
| `style.py` | 팔레트와 픽셀 채색 규칙(패널선, 점검창, 유리) |
| `geom.py` | 모델링 도구 |
| `sprite_render.py`, `sprite_compose.py` | 게임 시점 층 렌더, 헬파이어 배치표와 미리보기 |
| `sprite/` | 헬파이어 배치 결과(아래) |
| `model/` | `mh60m.glb`(날개·프로브 있음, 무장 없음), `mh60m_slick.glb`(날개·프로브 없음), `mh60m_<배치>.glb`, `.obj` / `.blend` / `.png`(512px), `report.json`, `preview.png`, `preview_loadouts.png`, `preview_game_view.png` |

출력 파일이 잠겨 실패하면 명령 끝에 `-- <다른 폴더>`를 붙여 빌드한 뒤 복사한다.

## 채색 (2026-12-28 사용자 요청: 림월드에 어울리는 FDE)

- 기준은 게임에 있는 `HD_MH60M_*` 그림에서 읽은 색이다. 페인트 `#877665`(윗면) `#7f6f60` `#796a5c` `#716356`(벽) `#685c50`, 로터 `#3b3b3b`와 노란 표식 `#a98718`, 유리 `#1c1c1c`, 회색 패널·수직꼬리날개 앞전 `#5e5e5e`/`#6d6d6d`.
- 면 방향으로 단계를 고르고(`FACING`: 위를 볼수록 밝다) 부품 역할로 한두 단계 더하거나 뺀다(`ROLE`). 패널선은 두 단계 어둡다. 유리 반사 줄무늬는 뺐다.
- 무장도 같은 FDE다. DAGR 로켓은 이미 있는 AGR-20A처럼 FDE 몸통에 어두운 앞부분으로 칠했다.
- `preview_game_view.png`: 왼쪽 위가 기존 게임 그림, 나머지가 이 모델을 같은 시점(64°)·배율·윤곽선(13px)으로 렌더한 slick, 무장 없음, cannon.

## 날개·급유 프로브 없는 변형

`mh60m_slick.glb`(7,634 삼각형). 날개·파일런·투하기·날개끝 등과 급유 프로브를 빼고 무장 장착 노드(`hp_*`)도 뺐다. 문의 미니건은 남긴다.
`.blend`에서는 `wings`, `probe` 컬렉션으로 따로 켜고 끌 수 있다.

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

- `sprite/hellfire_layout.json`: 레일 12개의 위치(`draw_offset`, 칸 단위, 기체 그림 중심 기준, 동쪽을 볼 때), 각도, 그리는 순서, 발사 순서 제안. 기체가 기울면 위치와 각도를 같이 돌린다.
- 그리는 순서(아래→위): 남은 미사일의 외곽선 → `HD_MH60M_Hellfire_Bottom` → 남은 미사일 → `HD_MH60M_Hellfire_Body` → 로터.
- 미사일 크기는 투사체 def의 `drawSize`(2.28)를 그대로 쓴다. 헬기 축척으로 1.58 m라 실물(1.63 m)에 가깝고, 발사 순간 크기가 바뀌지 않는다.
- `HD_AGM114_RailOutline.png`: 미사일 한 발 몫의 굵은 검은 테두리. 미사일과 함께 사라져야 해서 기체 외곽선과 나눴다. 새 미사일 그림이 아니라 기존 텍스처의 윤곽을 넓힌 것이다.
- 위에서 보면 실제로는 레일이 미사일 절반을 가리지만, 게임 크기에서 읽히도록 미사일을 레일 위에 그린다.
- 아직 `Textures/`와 C#에는 넣지 않았다. 게임의 블랙호크에는 무장 기능이 없다.

```powershell
& "C:\Program Files\Blender Foundation\Blender 5.1\blender.exe" -b --factory-startup -P ArtSource/MH60MLowPoly/sprite_render.py -- ArtSource/MH60MLowPoly/model/mh60m_hellfire.glb .temp/mh60m_layers
python ArtSource/MH60MLowPoly/sprite_compose.py .temp/mh60m_layers
```

## 움직이는 부분

`main_rotor`(Z), `tail_rotor`(로컬 X, 20° 기운 축), `door_l`/`door_r`(-Y로 미닫이), `stabilator`(X), `wheel_l`/`wheel_r`/`wheel_tail`(X), `flir`, `gun_l`/`gun_r`.
문 뒤에는 객실(바닥·벽·좌석)이 있다. 조종석은 내부가 없고 유리가 불투명하다.

## 검증 (2026-12-28)

- 삼각형 8,114 (참조 브래들리 23,522, 레퍼런스 75,850). 열린 모서리·뒤집힌 면·넓이 0인 면 없음.
- 레퍼런스와 윤곽 일치도(IoU): 옆 0.954, 위 0.955, 앞 0.950, 로터·꼬리를 뺀 동체 옆 0.964.
- 무장만 떼어 잰 윤곽 일치도(옆/앞/위): M230 0.84/0.77/0.81, M261+M260 0.89/0.88/0.95, DAGR 0.80/0.87/0.93, M299+ATAS 0.87/0.87/0.87. 작은 부품이라 몇 cm 차이도 크게 잡힌다.
- GLB를 Blender에서 다시 열어 계층, 문 열림, 두 로터 회전을 렌더로 확인했다.
- FDE 채색 뒤 GLB 6개를 다시 열어 삼각형 수, 재질 1개, slick에 날개·프로브·`hp_*`가 없음을 확인했다. 형상은 바뀌지 않았다.
- 헬파이어 배치: 레퍼런스 6번 배치의 헬파이어 12발과 중심 위치 차이가 1024px 그림에서 가로 1.5px, 세로 0.3px 이내. 한 발씩 빼면 그 미사일 둘레만 바뀌고, 다 빼면 빈 발사대 그림과 같다.
- Blockbench에서 여는 것과 게임 안 표시는 확인하지 않았다.

## 단순화·차이

- 유압 호스, 케이블 커터 일부, 하부 갈고리, 파일런 고정쇠는 뺐다. 수평안정판의 구멍 4개는 픽셀로 그렸다.
- 레퍼런스에서 한쪽만 유리인 기수 아래 창은 양쪽에 넣었다.
- 로켓포드와 ATAS 관은 비어 있거나 막힌 모습이다. 히드라 탄두는 넣지 않았다.
