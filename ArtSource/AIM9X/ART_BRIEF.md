# 아트 작업 기록 — AIM-9X 사이드와인더 (모델 + 투사체 스프라이트)

2026-11-19 사용자 요청. 공용 도구 `ArtSource/MissileSprite`(README 참고)로 헬파이어와 같은 방식으로 만들었다.

## 원본

- us-weapon-pack (inner source/us_weapon_pack.rar, extracted with 7-Zip): one FBX with eight US weapons; only us_aim-9x and its glass are used. Base colour textures/us_aim-9x_tx.png
- 다운로드 `us-weapon-pack.zip` → `.texture/ref/`(저장소 밖). 모델 SHA256 `b3e25190…`
- 결과 길이 3.0105 m, 최대 폭(날개 포함) 0.4355 m, 기수 방향 자동 판정 `+`

## 칠하기

- 부품·면 수: Missile 1299 → 486면, Seeker 126 → 65면
- 띠: band y 0.4137~0.4432
  - `band`: Yellow warhead stripe: on this model the texture stripe lines up with two edge loops 2.9 cm apart (y 0.414 / 0.443), so hits merge across 3.5 cm into one band
  - No motor band: the texture brown hits fall on single edge loops and on the tail end ring (y -1.50), not on a band
- `dark` 텍스처 역할: near-black texture (openings, seeker surround)
- `metal` 텍스처 역할: dark fittings only; the mid-grey guidance section and strakes (texture lum ~90) stay airframe paint (2026-11-19 review)
- 날개(앞날개·꼬리날개)는 `fin` 역할: 축에서 몸통보다 먼 면이나 옆을 향한 면. 회색 `#cdd1d4`, fde `#9a8468`: 몸통보다 밝게 (2026-11-19 사용자 요청: 날개와 몸통 구분, X자 날개라 밝게)
- 나머지 원통 면은 한 색 `body_1` (2026-11-19 사용자 요청: 원통 옆이 어두워지는 방향별 단계를 끔).

## 색

- `grey` (기본, 2026-11-19 사용자 결정): 실기 밝은 회색 `#b4b8bb` `#a8acaf` `#9c9fa2` `#909396`, 노랑 띠 `#c9a227`, 모터 띠 `#7a4f2a`
- `fde`: 미사일 FDE(헬파이어와 같은 `#867159` `#7c6852` `#73624d` `#6a5a48`)
- 스프라이트는 4배 렌더 후 평균으로 줄여 날개·외곽선을 안티앨리어싱한다(2026-11-19 사용자 요청)

결과: `output/aim9x.blend`, `output/HD_AIM9X_proj_<프리셋>.png`, `output/iso_<프리셋>.png`. 게임 내 확인 없음, Textures·Def 연결 없음.

```powershell
& 'C:/Program Files/Blender Foundation/Blender 5.1/blender.exe' -b --python-exit-code 1 --python ArtSource/MissileSprite/build.py -- C:/Users/human/Documents/GitHub/Helodrace-Main/ArtSource/AIM9X
python ArtSource/MissileSprite/sprite.py ArtSource/AIM9X
```
