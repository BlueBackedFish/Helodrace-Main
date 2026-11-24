# 실험적 그래프 모딩 (AR-15 리텍)

- 작성일: 2026-11-24
- 상태: 1차 구현. 개발 모드 아이템 생성으로 꺼내는 별도 실험 총기에서만 동작한다.
- 기존 트리 모딩(`CompModularWeaponNode`, `Dialog_ModularWeapon`)과 기존 `Textures/Weapons/Modular` 텍스처는 바꾸지 않았다.

## 범위

| 요청 | 이번 반영 | 남은 일 |
|---|---|---|
| AR-15 리텍 (M4A1, M16A1, M16A2, M16A3) | `ar15.svg` 그룹에서 파츠 53개 레이어를 잘라 냈고, 네 총기를 새 Def로 만들었다. M16A3는 M16A2 외형에 자동 방아쇠 뭉치를 쓴다. | M16A4, MK18 Mod1: SVG에 그룹이 없거나(`mk18(inprogress)`) 미완성이라 제외했다. |
| 외곽선을 게임에서 직접 그리기 | 모딩 창: `_Outline` 파일 없이 각 레이어의 알파를 8방향으로 밀어 검게 그린 뒤 본체를 덮는다. 맵(바닥·장착): 장착 파츠 조합마다 실루엣 텍스처 하나를 게임에서 만들어(아래 '맵 렌더링') 파츠 레이어 밑에 깐다. 두 경우 모두 완성 총기의 바깥 윤곽만 보인다. | 아이템 아이콘(`uiIcon`)은 외곽선 없는 합성 이미지 한 장이다. |
| 2부모 그래프 구조 | 파츠는 부모 연결(`parents`)을 여러 개 가질 수 있고 모두 연결돼야 장착된다. 기본 조립에서 노리쇠 운반체 뭉치(상부 총몸 + 버퍼 튜브), 가스 튜브(총열 가스 구멍 + 상부 총몸), 총열덮개(델타 링 + 앞 캡)가 부모 둘을 가진다. | M14 EBR 상부 레일(핸드가드 + 가늠자 포트) 같은 다른 계열은 이 구조로 추가하면 된다. |
| 특수 상황 신뢰성 검토 | 아래 '신뢰성 모델'로 구현하고 창에 표시한다. | 실제 전투(격발 불량·연사속도)에는 아직 반영하지 않는다. |
| 모딩 화면·인게임 격발·작동 애니메이션 | 장착 시 부모 반대쪽에서 미끄러져 들어오고, 제거 시 빠져나가며 사라진다. 격발 버튼은 방아쇠 회전, 공이치기 낙하·재장전, 노리쇠 후퇴·전진, 탄피 배출, 총구 화염을 재생한다. 장전 손잡이 버튼은 노리쇠를 손으로 당기고 놓는다. 느리게 보기와 파츠 연결선 표시를 켤 수 있다. | 탄창 교체 동작, 장전 손잡이 별도 레이어. 맵에서는 노리쇠·방아쇠·공이치기, 탄피 배출, 절차적 화염·연기를 재생한다(아래). |

## 에셋 파이프라인

원본: `Documents/GitHub/.texture/모듈무기/ar15/ar15.svg` (저장소 밖). 총기별 최상위 그룹(`m4a1`, `m16a1`, `m16a2`) 아래에 파츠별 그룹이 조립 위치로 놓여 있다. 모든 변형은 페이지 밖의 같은 위치에 겹쳐 있어 `AREA` 고정 영역(문서 px `-1350:800:-110:1160`)으로 내보낸다.

1. `ArtSource/AR15Vector/extract_parts.py <svg>`: 그룹마다 해당 그룹만 남긴 SVG를 Inkscape로 2px/단위(2480×720 캔버스) 렌더 → 알파 경계로 잘라 `Textures/Weapons/ModularGraph/AR15/`에 저장 → 잘린 위치를 `manifest.json`에 기록한다. 방아쇠 뭉치의 `hammer`, `trigger m16`과 `handguard/barrel cap`의 두 캡은 따로 내보낸다. 다른 변형에서 같은 그림이 위치만 옮겨진 그룹(`SKIP`)은 내보내지 않고 게임에서 부모 소켓을 따라 옮긴다. 아이템 이미지 세 장도 함께 만든다.
2. `build_defs.py`: 파츠 표(슬롯, 레이어, 소켓, 부모 연결, 수치)와 manifest로 `Defs/ModernWar/ModularGraph/GraphParts_AR15.xml`을 생성한다. XML을 직접 고치지 않는다.
3. `verify_graph.py <출력 폴더>`: C# 해석기와 같은 규칙으로 기본 조립과 모든 1슬롯 교체를 판정하고, 게임과 같은 8방향 외곽선으로 검수 이미지를 만든다.

좌표는 모두 2480×720 원본 캔버스 픽셀이다. 레이어 그리기 순서는 SVG의 M4A1 그룹 순서를 따른다.

## 그래프 모델

- `GraphWeaponPartDef`: `slot`(슬롯당 1개), `layers`(텍스처·위치·순서·`motion`·`pivot`), `sockets`(자식에게 주는 연결점: `type`, `point`, `capacity`), `parents`(필요한 연결).
- `GraphPartLink`: `type`이 맞는 소켓이 있어야 한다. `looseTypes`는 끼울 수는 있지만 설계와 다른 소켓이며 `loosePenalty`만큼 신뢰성이 준다. `positions=true`인 연결 하나가 위치를 정한다: `이동량 = 부모 소켓의 현재 위치 - anchor`. 나머지 연결은 구조적 지지만 한다.
- `GraphWeaponAssembly.Solve`: 부모가 없는 파츠부터, 모든 연결이 이미 지지된 파츠의 빈 소켓을 찾을 때까지 반복한다. 한쪽 부모만 있는 파츠, 소켓이 찬 파츠, 순환은 지지되지 않는다.
- 교체(`Install`)는 같은 슬롯 파츠를 빼고 새 파츠를 같은 순서에 넣은 뒤 다시 푼다. 부모를 잃은 파츠는 함께 빠진다(예: 버퍼 튜브 제거 → 개머리판과 노리쇠 운반체 뭉치가 빠짐). 창은 후보마다 장착 가능/헐거움/함께 빠지는 파츠 수/필요한 연결을 미리 보여 준다.
- 위치 이동 예: 20인치 총열은 가스 블록 소켓이 +327px, 총구 소켓이 +349px 앞에 있어 같은 가늠쇠 가스 블록과 A2 소염기를 앞으로 옮긴다.

| 소켓 쌍 | 의미 |
|---|---|
| `ar15_barrel_m4ramp` / `ar15_barrel_rifle` | 상부 총몸의 총열 결합부. 14.5인치 총열은 M4 급탄 경사로가 필요하고 소총형 상부에는 헐겁게(-4%) 맞는다. 20인치 총열은 반대로 -1%. |
| `ar15_gas_port_carbine` / `_rifle` | 총열의 가스 구멍 길이. 가스 튜브 길이가 맞아야 한다. |
| `ar15_hg_cap_carbine` / `_rifle` | 총열덮개 앞 캡 위치. 총열덮개 길이가 맞아야 한다. |
| `ar15_stock_carbine` / `_rifle` | 버퍼 튜브 종류에 맞는 개머리판. |

## 맵 렌더링

- 바닥: `Graphic_GraphModularWeapon.Print`가 섹션 메시에 실루엣 1장과 파츠 레이어를 찍는다. 파츠를 바꾸면 `CompGraphModularWeapon.SetParts`가 `DirtyMapMesh`로 다시 찍게 한다. 바닥 무작위 회전(`onGroundRandomRotateAngle`)은 그대로 따른다.
- 장착: `Patch_DrawEquipmentAiming_GraphModularWeapon`이 그래프 총기만 가로채 같은 구성을 실시간으로 그린다. 조준각·서쪽 좌우 반전·`equippedAngleOffset`·반동(`ModularWeaponRecoilUtility.Resolve`)은 기존 모듈러 총기와 같은 규칙이다. 기존 패치와 렌더러는 바꾸지 않았다.
- 격발: `Patch_Verb_GraphModularWeaponShot`(`Verb_LaunchProjectile.TryCastShot` 성공 후)이 `CompGraphModularWeapon.NotifyShot`을 부른다. 장착 상태에서 노리쇠 운반체·방아쇠·공이치기가 RPM 기반 한 주기 동안 움직이고, 아래의 절차적 총구 화염·연기와 탄피가 맵에 나온다. 바닐라 총구 섬광은 총기 Def의 `muzzleFlashScale` 0으로 끈다.
- 효과 위치: 장착 총기를 그릴 때 기록한 자세(위치·각도·좌우 반전)로 총구와 배출구를 월드 좌표로 바꾼다. 30프레임 넘게 그려지지 않은(화면 밖) 총기는 폰 위치와 표적 방향으로 자세를 계산한다.
- 탄피: 배출구에서 총기 오른쪽(측면도의 위쪽)·약간 앞쪽으로 튀어 미끄러지다 멈추고 2.4초 뒤 사라진다. 크기는 실제 45mm 탄피 비율이다. 기존 탄피 텍스처를 읽기만 한다.
- 크기: 원본 캔버스 1px = 0.4/1024칸이다. 기존 무기 이미지(1024px = 1칸)와 같은 축척이다.
- 외곽선(`GraphWeaponOutline`): 장착 파츠 레이어의 알파를 맵 해상도(캔버스의 0.4배)로 읽어 합친 뒤, 3-4 chamfer 거리 변환으로 16px(기존 `_Outline` 두께, 1024px 기준) 바깥까지 키운 검은 실루엣을 만든다. 파츠 조합별로 한 번 만들고 캐시한다. 휴지 자세 기준이라 노리쇠가 움직여도 윤곽은 그대로다(움직이는 부품은 총몸 안쪽이다).
- 그리기 수: 총기 하나에 실루엣 1 + 레이어 약 18장. 레이어마다 8방향 사본을 그리는 방식(약 160회)은 폰이 많을 때 부담이 커 쓰지 않았다.
- 게임 리소스 경계: 게임 텍스처는 CPU에서 읽을 수 없어 `RenderTexture`·`Graphics.Blit`·`ReadPixels`로 알파를 읽고, 만든 실루엣은 `Texture2D`·`MaterialPool`로 등록한다. 기존 `ModularWeaponTextureData`와 같은 종류의 4단계(리소스) 경계다. 배치·회전·거리 변환 계산은 `System.Numerics`·`Waylith.Math`다. 화염·연기 생성도 `Waylith.Math.Color32` 배열로 계산하고 `Texture2D.SetPixels32` 직전에만 게임 색상으로 바꾼다. 효과 시계는 `Waylith.Time`이다.

## 총구 화염·연기 (절차적 생성)

미리 그린 이미지를 쓰지 않는다. `GraphMuzzleFx`가 총기 설정에서 프레임 시퀀스를 계산해 만든다.

- 입력(`GraphMuzzleSettings.From`): 총열 길이(`barrelLengthInches`), 총구 장치(`muzzleDevice`: 소염률, 전방 원뿔 퍼짐각, 포트 분사 방향·세기, 배플 여부), 가스 조절, 총기의 탄약 에너지(`muzzleEnergy`).
  - 화염 세기 = (20/총열 인치)^1.3 × 에너지 × (1 - 0.15·(가스 조절-1)) × (1 - 소염률). 짧은 총열일수록 미연소 장약이 많아 커지고, 가스를 더 열면 총구 압력이 조금 준다.
  - 2차 화구(fireball)는 세기 0.8을 넘는 소염되지 않은 화염에서만 생긴다. 연기 양은 총열 길이와 에너지로 정하고, 배플형 장치는 연기를 늘린다.
- 화염 프레임(160×80, 6프레임): 총구에서 앞쪽으로 퍼지는 가스 원뿔, 장치 슬롯을 따라 나오는 포트 분사(A2: 위쪽만, 아래 막힘 / A1: 위아래), 맨 총구 앞의 충격 다이아몬드, 뒤 프레임에서 부푸는 2차 화구를 밀도 필드로 합친다. 4옥타브 값 노이즈로 난류를 넣고 밀도를 온도 색(암적색→주황→노랑→흰 중심)으로 바꿔 가산 발광(`MoteGlow`)으로 그린다.
- 연기 프레임(112×112, 14프레임): 노이즈로 깎인 여러 덩어리가 앞·위로 흘러가며 커지고 옅어진다(반투명, 맵 조명을 받는다).
- 변형 3종을 만들어 발사마다 무작위로 고른다. 설정 조합마다 캐시하고, 각 프레임은 처음 그려질 때 만든다. 실제 1.7에서 프레임 하나 최대 약 16ms, 한 설정 전체(60프레임) 약 0.44초라 첫 발에 몰아서 만들지 않는다.
- 맵 재생: `MapComponent_GraphWeaponEffects`가 게임 시간(일시정지 시 멈춤, 배속 반영)으로 화염 0.09초, 연기 1.4초를 재생한다. 모딩 창은 같은 프레임을 느리게 보기 배율로 재생하고 오른쪽 패널에 화염·연기 세기를 표시한다.
- 실제 1.7 값: 14.5인치 맨 총구 1.52(화구 있음), 14.5인치 A2(M4A1) 0.58, 같은 총에 가스 160% 0.53, 20인치 맨 총구 1.00, 20인치 A1 0.50, 20인치 A2(M16A2) 0.38.

## 총성 (절차적 합성)

녹음 파일을 쓰지 않는다. `GraphGunshotSynth`가 총기 설정에서 48kHz 모노 PCM을 계산하고, `GraphGunshotAudio`가 게임의 원샷 사운드 경로(`SampleOneShot.TryMakeAndPlay`, 음량 설정·거리 감쇠·동시 재생 제한)로 재생한다. 바닐라 `soundCast`/`soundCastTail`은 그래프 총기 Def에서 뺐다.

- 입력(`GraphGunshotSettings.From`): 총열 길이, 탄약(`GraphCartridge`: 구경 mm, 상대 에너지, 초음속 여부), 총구 장치(`blastGainDb`, `baffled`=소음기, `brake`=제퇴기), 가스 균형(0이면 수동), 연사속도.
  - 탄약은 총기(`GraphWeaponFrameDef.cartridge`)의 기본값을 쓰고, `cartridge`를 가진 파츠가 장착되면 그 값으로 바뀐다. 대구경/소구경 컨버전은 해당 총열·상부·키트 파츠에 `cartridge`를 넣으면 된다. 단총신은 총열 길이, 소음기·제퇴기는 총구 장치 필드로 대응한다. 화염 생성도 같은 탄약 에너지를 읽는다.
- 합성 요소:
  - 탄도 파열음: 초음속 탄의 짧은 N파. 소음기로 없어지지 않고, 아음속 탄에는 없다.
  - 총구 폭풍: Friedlander 압력 펄스, 감쇠하는 광대역 잡음(구경이 클수록 대역이 낮다), 짧은 저음 충격. 압력 = 에너지 × (20/총열 인치)^0.45 × 장치 dB 보정.
  - 소음기: 폭풍을 가두고(펄스 약화, 1.5kHz 이하로 둔화) 배플을 빠져나가는 가스 쉿 소리를 더한다.
  - 작동음: 노리쇠 운반체가 버퍼에 닿는 둔한 소리와 노리쇠 폐쇄음. 시점은 연사속도, 세기는 가스 균형을 따른다. 후퇴 부족이면 폐쇄음이 약하고 수동이면 작동음이 없다. 충격음은 넓은 대역의 짧은 잡음 버스트로 만든다. 처음에는 고정 주파수 감쇠 사인파(모드)와 버퍼 스프링 음으로 만들었는데, 초반에 종소리처럼 울려 2026-11-24에 바꿨다. 검사는 사격 후 20~105ms 스펙트럼에서 주변 대역보다 튀는 순음 비율(tonality)이 8 미만인지 본다(이전 최대 70.3, 현재 3.3 이하, 작동음 없는 수동 총기 2.8).
  - 환경: 저역 통과된 메아리 두 번과 실외 잔향 꼬리.
  - 마지막에 부드러운 포화(tanh)로 클리핑 없이 크기 차이를 유지한다.
- 캐시: 설정을 양자화한 키마다 변형 4개를 첫 사용 때 합성해 `AudioClip`으로 둔다(1개 약 5~11ms). 총기는 파츠나 가스 조절이 바뀔 때만 설정을 다시 읽으므로, 변화가 없으면 캐시된 총성을 그대로 쓴다. 소리가 같은 교체(A2↔A1 소염기)는 같은 캐시를 공유한다.
- 모딩 창의 격발 시험도 같은 총성을 화면 기준(`OnCamera`)으로 재생한다.
- 게임 계약 경계: `SampleOneShot.TryMakeAndPlay`가 `UnityEngine.AudioClip`을 요구하므로 합성한 float 배열을 `AudioClip.Create`/`SetData`로 넘기는 한 곳에서만 변환한다. 합성 계산은 .NET 타입만 쓴다. 엔진의 `Waylith.Audio.AudioBackend`로 직접 재생할 수도 있지만, 그러면 게임 음량 설정과 지도 거리 감쇠를 따로 구현해야 해서 쓰지 않았다.
- 실제 1.7 측정(첫 50ms RMS): M4A1 14.5인치 A2 -18.8dB, M16A2 -20.1dB, 10.5인치 맨 총구 -17.3dB, 14.5인치 제퇴기 -15.5dB, 14.5인치 소음기 -31.4dB(초음속 파열음과 작동음은 남는다), .300 BLK 아음속 소음기 -40.3dB(파열음 없음), 12.7mm 컨버전 -12.0dB(스펙트럼 중심 약 5.3kHz, 5.56mm는 약 7.5kHz), .22 LR 컨버전 -40.7dB. 클립 하나 합성 6~12ms.

## 신뢰성 모델 (검토 결과)

창에 표시하는 실험 모델이다. 한 번의 작동이 끝까지 이뤄질 확률을 곱으로 구한다.

`작동 성공률 = 총기 기본값(0.998) × 헐거운 결합 계수들 × 파츠 품질 × 가스 균형 계수`

- **가스 균형** = 총열 `gasDrive` × 가스 조절(50~160%) ÷ 버퍼 튜브 `bufferMass`. 카빈 총열 1.15, 소총 총열 1.0, 카빈 버퍼 0.92, 소총 버퍼 1.0이라 공장 M4A1은 1.25, M16은 1.00이다.
  - 0.9 미만(후퇴 부족): `1 - min(0.95, 0.35·((0.9-b)/0.25)²)`. 60% 조절의 M16A2는 약 2발마다 급탄 불량이 난다.
  - 1.3 초과(가스 과다): `1 - min(0.6, 0.04·((b-1.3)/0.3)²)`. 연사속도도 함께 오른다.
  - 연사속도 = 총기 RPM × √(현재 균형 / 공장 균형), 0.6~1.4배.
- **헐거운 결합**: 설계와 다른 소켓에 끼운 연결마다 `1 - loosePenalty`. 현재 예는 급탄 경사로가 다른 총열과 상부 총몸 조합이다.
- **필수 파츠**(하부·상부 총몸, 방아쇠 뭉치, 노리쇠 운반체 뭉치, 총열)가 없으면 격발할 수 없다. 가스 튜브나 가스 블록이 없으면 한 발마다 장전 손잡이를 당기는 수동 연발총이 된다.
- 창의 격발 시험은 매 작동마다 이 확률로 굴려, 실패하면 노리쇠가 중간에 멈추고 '급탄 불량'을 띄운다. 장전 손잡이로 해소하면 끼인 탄피가 나온다.

검토 의견:

1. 가스 균형 하나로 극단적 가스 조절과 총열·버퍼 조합을 함께 설명할 수 있어 첫 모델로 충분하다. 실제 전투에 연결할 때는 기존 `ModularWeaponMalfunctions`의 고장 처리 경로를 공유하는 쪽이 적합하다. 이번 작업에서는 기존 코드를 건드리지 않기 위해 연결하지 않았다.
2. 가스 과다는 실제로 즉시 고장보다 마모·부품 파손으로 나타난다. 다음 단계에서 발사 수 누적 마모(노리쇠 돌기, 추출기 스프링)를 추가하면 과다 쪽 계수를 낮출 수 있다.
3. 헐거운 결합은 지금 총열 결합부 하나뿐이다. 다른 후보: 카빈 버퍼에 소총 길이 가스(후퇴 부족), 저상형 가스 블록과 일체형 가늠쇠 혼용, 탄창 계열 차이.
4. 수치(0.998, 계수, 구간)는 시험값이다. 밸런스 확정 전에 기존 `ModularWeapon_Balance.md` 기준과 대조해야 한다.

## 코드와 데이터 위치

| 위치 | 내용 |
|---|---|
| `Source/Helodrace/ModernWar/ModularGraph/GraphWeaponDefs.cs` | 파츠·총기 Def, 소켓·연결·레이어 |
| `GraphWeaponAssembly.cs` | 그래프 해석, 교체·제거와 연쇄 제거 |
| `GraphWeaponPerformance.cs` | 가스·신뢰성 계산 |
| `GraphWeaponAnimator.cs` | 실시간 격발·장전·탄피·화염 상태 |
| `Dialog_GraphModularWeapon.cs` | 모딩 창, 외곽선 그리기, 장착 애니메이션 |
| `CompGraphModularWeapon.cs` | 총기별 파츠 목록·가스 조절 저장, 명령 버튼, 발사 자세 |
| `GraphWeaponWorldRenderer.cs` | 바닥·장착 렌더링, 장착 그리기 패치 |
| `GraphWeaponOutline.cs` | 파츠 조합별 외곽선 실루엣 생성·캐시 |
| `GraphMuzzleFx.cs` | 총구 설정, 화염·연기 프레임 절차적 생성·캐시 |
| `GraphWeaponWorldEffects.cs` | 맵 화염·연기·탄피 재생, 발사 감지 패치 |
| `GraphGunshotSynth.cs` | 탄약·총성 설정, 총성 절차적 합성 |
| `GraphGunshotAudio.cs` | 총성 캐시와 게임 원샷 재생 |
| `Defs/ModernWar/ModularGraph/` | 생성된 파츠 Def, 총기 4종과 기본 조립 |
| `Source/Tests/ModularGraph/` | 실제 1.7 게임 검사(Def·텍스처·그래프·가스·번역·창 스크린샷·저장/불러오기) |

모든 계산은 `System.Numerics`·`Waylith.Math`·`Waylith.Time`을 쓴다. Unity/Verse 타입은 `Window` override, `Widgets`·`GUI` 호출, `ContentFinder<Texture2D>`, `UI.RotateAroundPivot`, `Event.current`의 게임 계약 경계에서만 `ToGame()/ToNative()`로 변환한다. 클릭 판정은 기존 `ModularWeaponTextureData` 알파 캐시를 읽기만 한다.

## 검증

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Source/Tests/ModularGraph/Start-Checks.ps1 -RuntimeRoot .codex-staging/modulargraph-<날짜>
powershell -NoProfile -ExecutionPolicy Bypass -File Source/Tests/Wait-Game17Host.ps1 -RuntimeRoot .codex-staging/modulargraph-<날짜> -TimeoutSeconds 300
```

결과는 `<RuntimeRoot>/Evidence/checks.txt`, 생성 프레임 검수표(`muzzle-frames.png`: 설정 6종의 화염 6프레임과 연기 프레임), 총성 WAV(`gunshot-*.wav`: 현재 총기와 단총신·제퇴기·소음기·컨버전 등 10종)와 스펙트로그램(`gunshot-spectrograms.png`), 맵 스크린샷 4장(`map-ground-and-held`, `map-held-closeup`, `map-firing-flash`, `map-firing-smoke`)과 창 스크린샷 3장(`window-factory`, `window-firing`, `window-swapped`)이다. 게임 카메라는 최대 확대에서 총기가 약 50px로 보인다.
