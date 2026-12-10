# MLRS·ATACMS 탄약 모델 (MGM-140A, MGM-140B, MGM-168, M31A1, XM135, M74)

2026-12-11 사용자 요청: 암람(AIM-120C)·재블린(FGM-148)과 같은 작업 방식·스타일로 만들고, 참고 이미지는 인터넷에서 검색한다.

이전 미사일은 내려받은 3D 모델을 공용 도구 `ArtSource/MissileSprite`로 칠했다. 이번 여섯 종은 쓸 수 있는 원본 모델이 없어서, 아래 공개 제원과 사진을 보고 `make_models.py`로 형상을 만들었다(회전체 단면, 꼬리날개 평판, MLRS 랩어라운드 곡면 날개). 도색 구역마다 단색 재질 하나를 두는 OBJ를 쓰고, 재블린처럼 `material_roles`로 역할을 연결한다. 그 뒤 단계는 공용 도구와 같다(원통 단색, 날개 밝게, 4배 안티앨리어싱, 매버릭 불꽃).

```powershell
python ArtSource/MLRSMunitions/make_models.py
& 'C:/Program Files/Blender Foundation/Blender 5.1/blender.exe' -b --python-exit-code 1 --python ArtSource/MissileSprite/build.py -- C:/Users/human/Documents/GitHub/Helodrace-Main/ArtSource/<폴더>
python ArtSource/MissileSprite/sprite.py ArtSource/<폴더>
python ArtSource/MissileSprite/collect.py
```

`make_models.py`가 각 폴더의 `source/<prefix>.obj`·`.mtl`, `source.json`(SHA256), `style.json`을 함께 쓴다. 팔레트나 형상을 바꿀 때는 `style.json`을 직접 고치지 말고 이 스크립트를 고친 뒤 다시 실행한다. Python은 numpy·Pillow·scipy가 있는 3.11 이상을 쓴다(이 PC에서는 WindowsApps `python` 3.13. Python38에는 scipy가 없다).

OBJ 가져오기는 Y-up을 Blender Z-up으로 바꾸므로 `orient.axis`는 `Z`다. 깨끗한 절차 메시라서 `simplify_planar_deg`는 1이다. 스캔 원본에 쓰던 5°를 쓰면 ATACMS 오지브가 원뿔로 꺾였다.

## 폴더

| 폴더 | 접두사 | 길이 | 직경 / 스팬 | 기본 팔레트 | 다른 팔레트 |
|---|---|---|---|---|---|
| `MGM140A` | MGM140A | 3.98 m | 0.61 m / 날개 1.42 m | olive | white, sand |
| `MGM140B` | MGM140B | 3.98 m | 0.61 m / 1.42 m | olive | white, sand |
| `MGM168` | MGM168 | 3.98 m | 0.61 m / 1.42 m | white | olive, sand |
| `M31A1GMLRS` | M31A1 | 3.96 m | 0.227 m / 날개 0.49 m | std | olive |
| `XM135` | XM135 | 3.94 m | 0.227 m / 0.49 m | chem | olive |
| `M74APAM` | M74 | 지름 0.059 m | — | olive | brass |

## 근거와 판단

- **ATACMS 공통 형상**: 길이 3.98 m, 직경 0.61 m, 날개 스팬 1.4 m(CSIS Missile Threat, NTI 설계 제원표, weaponsystems.net). 긴 탄젠트 오지브 기수(1.30 m, 사진 비율), 꼬리 끝 X자 꼬리날개 4장(사다리꼴, 앞전 후퇴), 짧은 스커트와 노즐. 사진: Commons `Atacms_mlrs_01.jpg`(Block I 목업과 발사통), `ATACMS.png`(측면도, 날개 배치), `MGM-140 ATACMS WSMR.jpg`, `Rocket Science A Visit to White Sands Missile Park (50443578427).jpg`(시험탄 흑백 도색), `M57A1 Army Tactical Missile System missile.jpg`(발사 사진).
- **MGM-140A / MGM-140B 외형 차이**: 찾은 자료에서는 외형 차이를 확인하지 못했다. Block IA는 GPS 수신기를 더하고 자탄 수를 줄였지만(950 → 275~300발, 자료마다 다름) 기체 치수는 같게 나온다. 그래서 같은 형상·같은 기본 팔레트로 만들고 접두사만 나눴다. 차이를 확인하는 자료가 나오면 이 줄을 고친다.
- **MGM-168 (Block IVA, M57/M57A1)**: Block IA 기체에 WDU-18/B 500 lb 단일 탄두(designation-systems.net, GlobalSecurity). 기체는 위와 같다. 기본 팔레트는 M57A1 발사 사진의 흰색 계열 몸통과 노랑 띠다.
- **노랑 띠**: M57A1 사진에서 오지브 앞쪽(끝에서 약 0.6 m)에 노랑 고폭 띠가 보인다. 세 ATACMS 모두 같은 자리에 둔다.
- **sand 팔레트**: 최근 HIMARS 발사 사진(`HIMARS Support Operation Epic Fury (9564986).jpg`)의 모래빛 올리브 도색이다.
- **M31A1 GMLRS**: 길이 3.96 m, 직경 227 mm(Lockheed Martin 제품 카드, 미 육군 Weapon Systems 2012). 사진 `GMLRS_rounds.jpg`(생산 라인): 은색 원뿔 기수, 연회색 유도·탄두부, 노랑 띠, 노랑빛 올리브 모터. 기수 뒤 카나드 4장(designation-systems: 기수에 작은 조종 날개 4장)과 Lockheed 발사 사진의 카나드 윤곽을 따랐다. 꼬리날개는 MLRS 랩어라운드 4장(펼친 상태, 몸통 반경으로 휜 판). 카나드는 꼬리날개처럼 X자로 두었다(사진으로 + / X 구분 불가).
- **XM135**: Vought 이원화학탄두 MLRS 로켓. 1982년 개념 계약, 표준화·배치 안 됨(NDIA 2007 Fuze Conference Grilliot 발표, designation-systems.net). 실물 사진은 찾지 못했다. 기체는 M26과 같다고 보고 Lockheed MLRS 계열 도면(M26 / M26A1 / M28A1)의 오지브 기수·올리브 모터·랩어라운드 날개를 따랐다. 도색은 MIL-STD-709 화학탄 표식(회색 몸통, 진녹색 띠)을 탄두부에 적용한 판단이며 실기 확인값이 아니다. 띠 2개는 치사성 화학탄 표기 관례를 따른 선택이다.
- **M74 APAM**: 무게 0.59 kg, 지름 약 0.06 m(CSIS), TM 도면 지름 2.32 in(59 mm), 외피에 플루트 4개(TM 도면 'Flutes (4)'), 두 반구 이음매. 사진: CAT-UXO M74 외형·절개 사진, Defense Express 회수 탄. 위쪽 반구에 비틀린 플루트 4개, 적도 이음매 고리(어두운 `band`), 극에 작은 신관 받침(`metal`). 추진기가 없어서 불꽃을 넣지 않고(`sprite.flame: false`) 128 캔버스에 지름 60 px로 그린다.

## 참고 링크

- https://missilethreat.csis.org/missile/atacms/
- https://www.nti.org/media/pdfs/design_characteristics_us_ballistic_missiles.pdf
- https://designation-systems.net/dusrm/m-140.html, https://designation-systems.net/dusrm/m-168.html, https://designation-systems.net/dusrm/app4/mlrs.html
- https://www.globalsecurity.org/military/systems/munitions/mgm-168.htm
- https://www.lockheedmartin.com/en-us/products/guided-mlrs-unitary-rocket.html
- https://ndia.dtic.mil/wp-content/uploads/2007/fuze/SessionIIIA/grilliot1400.pdf
- https://commons.wikimedia.org/w/index.php?search=ATACMS&title=Special:MediaSearch&type=image
- https://commons.wikimedia.org/wiki/File:GMLRS_rounds.jpg
- Google 이미지 검색 "M74 APAM bomblet" (CAT-UXO, Defense Express, armedconflicts.com TM 도면)

## 결과와 검수

- `build.py` 통과: 길이 3.98 / 3.98 / 3.98 / 3.96 / 3.94 m, M74 0.063 m(돌기 포함). 비교판 `.texture/MissileSprites/sheet.png`에서 기존 5종과 같은 배치·외곽선·불꽃으로 나란히 확인했다.
- 게임 내 확인 없음, Textures 복사·Def 연결 없음(기존 미사일과 같음).
