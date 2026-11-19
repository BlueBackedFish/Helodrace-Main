# 아트 작업 기록 — AGM-114 헬파이어 (모델 + 투사체 스프라이트)

## 1. 기준: 기존 미사일 텍스처

기존 공중 투사체 `Textures/Effects/CAS/Bombs/`(매버릭, AGR-20A, 하이드라 70, GBU-31/54)는 모델을 따라 그린 평면 벡터다(사용자 설명 2026-11-19). 스크립트는 남아 있지 않아 이미지에서 규칙을 쟀다.

| 항목 | 기존 스프라이트 | 헬파이어 |
|---|---|---|
| 캔버스·방향 | 512×512, 위에서 본 직교, 기수 위 | 같음 |
| 몸체 위치 | 매버릭: 기수 y 16, 꼬리(불꽃 시작) y 286 | 같음 (1.63 m → 165.6 px/m) |
| 외곽선 | 검정 3px, 둥근 모서리, 불꽃에는 없음 | 같음 (원판 팽창) |
| 불꽃 | 매버릭·AGR-20A·하이드라 공통 도장(y 286–508, x 236–275, 빨강/주황/노랑/흰색) | 매버릭 불꽃 픽셀 그대로 |
| 몸체 색 | 군용 도장은 FDE 갈색, 가운데가 밝고 옆이 어두운 세로 띠 (2026-11-19 FDE 보정 후 `#867159` `#7c6852` `#73624d` `#6a5a48`) | 같은 4단, 위에서 본 면 방향(법선 z)으로 나눔 |
| 안티앨리어싱 | 가장자리만 부드러움 | 정확 색으로 4배 렌더 → 외곽선 4배에서 키움 → 평균으로 줄임 (2026-11-19 사용자 요청: 날개 안티앨리어싱) |

## 2. 원본 모델

- 다운로드 `agm-114-hellfire-kr-missile.zip`(SHA256 `4018e515…db04`) → `.texture/ref/agm-114-hellfire-kr/`(저장소 밖).
- GLB 하나, 5,470면, 길이 1.63 m(실기와 같음), 기수 +Y. 부품: 몸체, X자 카나드 4개, 뒷날개, 탐색기, 유리 돔, 고정 부속. 텍스처는 검은 몸체에 노란 탄두·모터 띠.

## 3. 모델 (`style.json`, 공용 `ArtSource/MissileSprite/build.py`)

- 부품 3개로 합침: Body(몸체·고정 부속·피벗), Fins(카나드·뒷날개), Seeker(탐색기·돔). 같은 머티리얼 안 평면 병합 5° 후 1,342 / 92 / 439면.
- **노란 띠**: 텍스처 띠가 긴 외피 면 안에 그려져 있어, 외피 삼각형마다 40단 무게중심 격자로 노란 지점을 찾고 밀집된 구간(가장 진한 구간의 20% 이상)만 남겨 몸체를 둘레 방향 평면으로 잘랐다. 띠 3개: y −0.374~−0.339, −0.109~−0.065, 0.311~0.369 m. 경고 문구·작은 표식은 빠진다.
- **원통 단색·날개 밝게** (2026-11-19 사용자 요청, AIM-9X·AIM-120C와 같게): 몸체는 위에서 본 방향 단계 없이 `body_1` 한 색, Fins 부품(뒷날개·카나드)은 `fin` 역할로 몸체보다 밝게(fde `#9a8468`, black `#5a5b5c`). 비교: `ArtSource/MissileSprite/review_hellfire_single.png`.
- **머티리얼** `AGM114 <역할>`: `body_1..4`(위에서 본 면 방향 단계), `band`, `metal`(원본 HF_metal), `dark`(HF_dark), `dome`(HF_glass).
- **색 프리셋** (`style.json` `palettes`):
  - `fde` (기본, 2026-11-19 사용자 요청): 미사일 FDE. 처음 쓴 매버릭 몸체 4단이 너무 어두워 `ArtSource/MissileFDE`와 같은 비율로 밝혔다(`#867159` `#7c6852` `#73624d` `#6a5a48`), 띠 `#c9a227`
  - `black`: 원본 텍스처처럼 검은 몸체(같은 명도 간격으로 어둡게)

## 4. 스프라이트 (공용 `ArtSource/MissileSprite/sprite.py`)

`output/render_<프리셋>.png`(위 렌더) + 외곽선 + 매버릭 불꽃 → `output/HD_AGM114_proj_<프리셋>.png`. 비교: `output/review_sprite.png`(왼쪽부터 매버릭, AGR-20A, 하이드라 70, 헬파이어 fde, 헬파이어 black. 기존 세 미사일도 같은 날 FDE를 밝혔다).

## 5. 재생성

```powershell
& 'C:/Program Files/Blender Foundation/Blender 5.1/blender.exe' -b --python-exit-code 1 --python ArtSource/MissileSprite/build.py -- C:/Users/human/Documents/GitHub/Helodrace-Main/ArtSource/AGM114Hellfire
python ArtSource/MissileSprite/sprite.py ArtSource/AGM114Hellfire
```

2026-11-19: 빌드·스프라이트 스크립트를 `ArtSource/MissileSprite`로 옮겨 공용으로 만들었다. 옮긴 뒤 스프라이트는 픽셀 단위로 같다(등각 미리보기만 화면 크기가 길이 기준으로 바뀜).

## 6. 남은 것

- 게임에 넣지 않았다: `Textures/`로 복사하거나 Def를 연결하지 않았다. 게임 내 확인 없음.
- 기존 스프라이트의 손으로 넣은 세부(매버릭 안쪽 세로선·점)는 모델에 근거가 없어 따라 하지 않았다.
