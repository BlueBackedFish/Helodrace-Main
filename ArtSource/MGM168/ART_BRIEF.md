# 아트 작업 기록 — MGM-168 ATACMS Block IVA (M57 / M57A1) (모델 + 투사체 스프라이트)

2026-12-11 사용자 요청. 내려받을 수 있는 3D 원본이 없어서 공개 제원과 인터넷 사진을 보고 `ArtSource/MLRSMunitions/make_models.py`로 형상을 만들었다. 칠하기·렌더는 AIM-120C·재블린과 같은 공용 도구 `ArtSource/MissileSprite`로 했다(원통 단색, 날개 밝게, 4배 안티앨리어싱).

근거, 판단, 확인하지 못한 값: `ArtSource/MLRSMunitions/README.md`. 팔레트와 형상: `style.json`, `source.json`(둘 다 `make_models.py`가 쓴다).

결과: `output/*.blend`, `output/HD_<접두사>_proj_<프리셋>.png`, `output/iso_<프리셋>.png`, `output/model_validation.json`. 게임 내 확인 없음, Textures·Def 연결 없음.

```powershell
python ArtSource/MLRSMunitions/make_models.py
& 'C:/Program Files/Blender Foundation/Blender 5.1/blender.exe' -b --python-exit-code 1 --python ArtSource/MissileSprite/build.py -- C:/Users/human/Documents/GitHub/Helodrace-Main/ArtSource/MGM168
python ArtSource/MissileSprite/sprite.py ArtSource/MGM168
```
