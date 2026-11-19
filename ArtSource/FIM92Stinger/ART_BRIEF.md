# 아트 작업 기록 — FIM-92 스팅어 (모델 + 투사체 스프라이트)

2026-11-19 사용자 요청. 공용 도구 `ArtSource/MissileSprite`(README 참고)로 AIM-9X·AIM-120C와 같은 방식(원통 단색, 날개 밝게, 4배 안티앨리어싱)으로 만들었다.

## 원본

- FIM-92 Stinger missile FBX: FIM_92_MISSILE (306 faces) + FIM_92_MISSILE_SRB launch eject motor (126), 1.57 m with the motor; material lambert1 without a linked image (textures/lambert1_albedo.jpeg)
- 다운로드 `fim-92-missile.zip` → `.texture/ref/`(저장소 밖). 모델 SHA256 `660bc33a…`
- 결과 길이 1.4433 m, 최대 폭(날개 포함) 0.1983 m, 기수 `-` (The launch eject motor (removed) sits at +Y, so +Y is the tail; auto picked the blunt seeker end wrongly)
- The launch eject motor (FIM_92_MISSILE_SRB) drops off before flight; the projectile sprite is the flying missile

## 칠하기

- 면 수: Missile 306 → 268면
- 띠: band_motor y 0.3526~0.365
  - `band`: Yellow band (texture), cut in as a ring
  - `band_motor`: Brown band: on this model the texture stripe lines up with two edge loops 1.2 cm apart, so hits merge across 1.5 cm into one band
- `dark` 텍스처 역할: near-black texture (seeker window, nozzle)
- `light` 텍스처 역할: light grey nose / seeker dome cover
- 날개: fins: 0.045 m or more from the axis (body radius ~0.035 m) or facing sideways → `fin`(몸통보다 밝게)
- 나머지 원통 면은 한 색 `body_1`.

## 색

- `fde` (기본, 2026-11-19 사용자 결정): 미사일 FDE 몸통 `#867159`, 날개 `#9a8468`(헬파이어·TOW와 같은 계열)
- `olive`: 실기 올리브 드랩 몸통 `#6b6f3e`, 날개 `#7f8350`

결과: `output/fim92.blend`, `output/HD_FIM92_proj_<프리셋>.png`. 게임 내 확인 없음, Textures·Def 연결 없음.

```powershell
& 'C:/Program Files/Blender Foundation/Blender 5.1/blender.exe' -b --python-exit-code 1 --python ArtSource/MissileSprite/build.py -- C:/Users/human/Documents/GitHub/Helodrace-Main/ArtSource/FIM92Stinger
python ArtSource/MissileSprite/sprite.py ArtSource/FIM92Stinger
```
