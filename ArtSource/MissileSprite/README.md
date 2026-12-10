# 미사일 모델·스프라이트 공용 도구

기존 공중 투사체(`Textures/Effects/CAS/Bombs`: 매버릭, AGR-20A, 하이드라 70 등, 모델을 따라 그린 평면 벡터)와 같은 모양으로 3D 미사일을 칠하고 투사체 스프라이트를 만든다. 헬파이어(`AGM114Hellfire`)에서 만든 방식을 공용으로 옮겼다(2026-11-19). 헬파이어는 옮긴 뒤에도 스프라이트가 픽셀 단위로 같다.

```powershell
& 'C:/Program Files/Blender Foundation/Blender 5.1/blender.exe' -b --python-exit-code 1 --python ArtSource/MissileSprite/build.py -- <절대경로 미사일 폴더>
python ArtSource/MissileSprite/sprite.py ArtSource/<미사일 폴더>
```

## 미사일 폴더

- `source.json`: `model`(glb / fbx / obj), `model_sha256`, `format`, `textures`(선택: 모델 파일이 연결하지 않은 재질 → 기본색 이미지).
- `style.json`:
  - `prefix`: 머티리얼·파일 이름(`<prefix> <역할>`, `HD_<prefix>_proj_<프리셋>.png`)
  - `keep_objects`: 쓸 원본 오브젝트(없으면 전부), `parts`: 합칠 오브젝트(`["*"]` = 남은 전부)
  - `orient`: 원본 축(`axis`)과 기수 방향(`nose`: `+` / `-` / `auto` = 단면이 작은 쪽), `roll_deg`. 결과는 축 +Y, 기수 +Y, 축이 원점
  - `material_roles`: 원본 머티리얼 → 역할(유리 → `dome` 등)
  - `texture_roles`: 면 텍스처 색(가운데 + 변 중점의 중앙값) 조건 → 역할. `min`/`max`(RGB), `min_r_minus_b`, `min_r_minus_g`, `min_lum`/`max_lum`, `max_chroma`
  - `band_rules`: 텍스처 띠(탄두 노랑, 모터 갈색)를 고리로 잘라 넣는다. 외피 삼각형마다 40단 무게중심 격자로 색 지점을 찾고, Y 방향으로 `merge_gap_m` 안에서 이어 붙인 뭉치 중 가장 진한 뭉치의 `min_cluster_fraction` 이상이고 `min_length_m` 이상인 것만 남겨 이등분 평면으로 자른다. 외피 = `materials`, 축에서 `skin_min_radius` 이상, `radial_normal_min`(있으면) 이상 바깥을 향한 면(날개 제외)
  - `facing_bands`: 나머지 면은 위에서 본 법선 z로 `body_1..4`(가운데 밝게). `single: true`면 전부 `body_1` 한 색(AIM-9X·AIM-120C, 2026-11-19 사용자 요청: 원통 단색). 비교: `review_single.png`(각 쌍 왼쪽 이전, 오른쪽 현재)
  - `fin_role`: 날개 면(축에서 `min_radius` 이상이거나 옆을 향한 면: 바깥 성분 `max_radial_normal` 이하, 축 성분 `max_axial_normal` 이하)을 따로 칠한다. AIM-9X·AIM-120C 날개 `#cdd1d4`(몸통 `#b4b8bb`보다 밝게, fde는 `#9a8468`), 2026-11-19 사용자 요청: 날개와 몸통 구분, X자 날개라 위에서 몸통과 겹치므로 밝게. 비교: `review_fins.png`
  - `sprite`: 512 캔버스, 기수 y 16, 꼬리 y 286, 외곽선 3px, 매버릭 불꽃(`flame_source`, `flame_x`). `supersample` 4: 정확한 색으로 4배 크기에 렌더하고 외곽선도 4배 크기에서 키운 뒤 4×4 평균으로 줄인다(날개 대각선·외곽선 안티앨리어싱, 2026-11-19 사용자 요청). 비교: `review_aa.png`(왼쪽 이전, 오른쪽 현재, 5배 확대)
  - `palettes`, `default_palette`: 역할 → 색. 헬파이어는 `fde`(`ArtSource/MissileFDE`로 고친 FDE 4단), AIM-9X·AIM-120C는 실기 밝은 회색 `grey`(2026-11-19 사용자 결정)

## 만든 미사일

| 폴더 | 원본 | 길이 | 띠 | 프리셋 |
|---|---|---|---|---|
| `AGM114Hellfire` | GLB (Sketchfab), 원통 단색·날개 밝게(2026-11-19) | 1.63 m | 노랑 3 | fde (기본), black |
| `AIM9X` | us-weapon-pack FBX의 `us_aim-9x` + 유리 | 3.01 m | 노랑 1 | grey (기본), fde |
| `AIM120C` | War Thunder AIM-120C-5 OBJ | 3.66 m | 노랑 1, 모터 갈색 2 | grey (기본), fde |
| `FIM92Stinger` | FBX (발사 사출 모터 `_SRB`는 비행 중 떨어져 뺌), 텍스처 연결 없음 → `source.json` `textures` | 1.44 m | 갈색 1 | fde (기본), olive |
| `FGM148Javelin` | 저폴리 OBJ, 텍스처 없음(재질 단색 4개 → `material_roles`) | 1.14 m | 재질 갈색 띠 | fde (기본), olive |
| `MGM140A`, `MGM140B` | 절차 OBJ(`MLRSMunitions/make_models.py`, 인터넷 제원·사진, 2026-12-11), 외형 차이 미확인으로 같은 형상. 기수 덮개 한 단계 어둡게(두 색), 테두리 0.93 px(길이 비례, 2026-12-11) | 3.98 m | 노랑 1 | fde (기본), olive, white, sand |
| `MGM168` | 같은 ATACMS 절차 OBJ | 3.98 m | 노랑 1 | fde (기본), white, olive, sand |
| `M31A1GMLRS` | 절차 OBJ: 은색 원뿔 기수, 카나드 4, 랩어라운드 꼬리날개 4, 테두리 0.94 px(길이 비례) | 3.96 m | 노랑 1 | fde (기본), std, olive |
| `XM135` | 절차 OBJ: M26 기체, 실물 사진 없음 → 화학탄 표식(회색, 녹색 띠 2), 테두리 0.95 px(길이 비례) | 3.94 m | 녹색 2 | fde (기본), chem, olive |
| `M74APAM` | 절차 OBJ: 59 mm 구형 자탄, 플루트 4, 이음매 | 0.059 m | 이음매 | fde (기본), olive, brass, 128 캔버스·불꽃 없음·테두리 2 px |
| `M85DPICM` | 절차 OBJ: M77 계열 원통 자탄, 신관, 리본 고리 | 0.114 m | — | fde (기본), olive, 128 캔버스·불꽃 없음·테두리 2 px |

엔진 꺼짐: `sprite.py`가 같은 미사일에서 불꽃만 뺀 `HD_<prefix>_proj_<프리셋>_off.png`도 만든다(2026-11-19 사용자 요청). `sprite.flame: false`(추진기 없는 자탄, M74)면 불꽃 없는 `HD_<prefix>_proj_<프리셋>.png` 하나만 만든다(2026-12-11).

모은 결과: `python ArtSource/MissileSprite/collect.py`가 `.texture/MissileSprites/`에 기본 프리셋 스프라이트 `HD_<prefix>_proj.png`(불꽃)·`HD_<prefix>_proj_off.png`(엔진 꺼짐), 모든 프리셋 `presets/`, 등각 미리보기 `preview/`, 비교판 `sheet.png`, `README.txt`를 모은다(2026-11-19 사용자 요청).

비교: `review_stinger_javelin.png`(왼쪽부터 매버릭, 헬파이어, AIM-9X, 스팅어 fde, 재블린 fde, 스팅어 olive, 재블린 olive), `review_aam.png`(왼쪽부터 매버릭, AGR-20A, 헬파이어, AIM-9X fde, AIM-120C fde, AIM-9X grey, AIM-120C grey). 게임에는 넣지 않았다(Textures 복사·Def 연결 없음).
