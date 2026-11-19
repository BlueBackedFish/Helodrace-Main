# 아트 작업 기록 — FGM-148 재블린 (모델 + 투사체 스프라이트)

2026-11-19 사용자 요청. 공용 도구 `ArtSource/MissileSprite`(README 참고)로 AIM-9X·AIM-120C와 같은 방식(원통 단색, 날개 밝게, 4배 안티앨리어싱)으로 만들었다.

## 원본

- FGM-148 Javelin low-poly OBJ (Blender 4.3 export): body (1,360 faces, 4 flat-colour materials, no texture) + 8 mid wings + 4 tail fins, 1.14 m
- 다운로드 `fgm-148-javelin-missile-low-poly.zip` → `.texture/ref/`(저장소 밖). 모델 SHA256 `72dcf6c9…`
- 결과 길이 1.1364 m, 최대 폭(날개 포함) 0.4386 m, 기수 `-`

## 칠하기

- 면 수: Missile 1680 → 592면
- 재질 역할: No texture: the source flat colours give the roles (Material_1 near-black = body and fins, Material_2 tan = band, Material_3 black = seeker, Material_4 light grey = strips)
- 날개: mid wings and tail fins: 0.095 m or more from the axis (body radius ~0.081 m) or facing sideways → `fin`(몸통보다 밝게)
- 나머지 원통 면은 한 색 `body_1`.

## 불꽃 (2026-11-19 사용자 요청: 재블린에 맞는 추력 화염)

- 모델 꼬리에는 가운데 팔각 비행 모터 노즐 하나(약 0.056 m = 스프라이트 13px)와 그 둘레 날개 구동기 4개가 있다. 소프트 런치 뒤 비행 모터가 짧게 타므로 공통 불꽃(길이 222px, 폭 40px)보다 가늘고 짧은 불꽃을 따로 그린다: 노즐 13px → 최대 26px → 길이 170px에서 뾰족하게, 빨강·주황·노랑·흰 중심 4층(공통 불꽃 색).
- 설정 `style.json` `sprite.flame_shape`, 그리기 `ArtSource/MissileSprite/sprite.py`.

## 색

- `fde` (기본, 2026-11-19 사용자 결정): 미사일 FDE 몸통 `#867159`, 날개 `#9a8468`(헬파이어·TOW와 같은 계열)
- `olive`: 실기 올리브 드랩 몸통 `#6b6f3e`, 날개 `#7f8350`

결과: `output/fgm148.blend`, `output/HD_FGM148_proj_<프리셋>.png`. 게임 내 확인 없음, Textures·Def 연결 없음.

```powershell
& 'C:/Program Files/Blender Foundation/Blender 5.1/blender.exe' -b --python-exit-code 1 --python ArtSource/MissileSprite/build.py -- C:/Users/human/Documents/GitHub/Helodrace-Main/ArtSource/FGM148Javelin
python ArtSource/MissileSprite/sprite.py ArtSource/FGM148Javelin
```
