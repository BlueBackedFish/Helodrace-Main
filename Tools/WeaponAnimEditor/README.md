# 무기 애니메이션 에디터 (WeaponAnimEditor)

장전, 기능고장(jam) 대처, 유휴(idle) 애니메이션을 키프레임으로 만들고 미리보는 도구. 기존 `ResearchTreeEditor.py`·`ThingDefEditor.py`와 같이 Python + tkinter(`ToolUi.py` 테마)로 만들었다. 저장소의 기존 파일은 수정하지 않았다.

실행: `RunWeaponAnimEditor.bat [파일.hdanim.json]` (또는 `python WeaponAnimEditor.py`). Pillow가 있으면 부품 텍스처를 그리고, 없으면 색 사각형으로 그린다.
테스트: `python test_core.py`. 샘플 재생성: `python make_sample.py` (`samples/pistol_demo.hdanim.json`).

## 조사 결과: 런타임이 지금 기대하는 것

- **키프레임 애니메이션 데이터는 아직 없다.** 두 시스템 모두 곡선이 C# 코드 상수다.
  - 그래프 모딩(`Source/Helodrace/ModernWar/ModularGraph/GraphWeaponAnimator.cs`): AR-15 발사 주기를 시간 비율 상수(`GasDelay`, `UnlockEnd`, `BufferBottom`…)와 함수(`CarrierAt`, `HandleAt`, `HammerFall`)로 계산한다. 정지 상태 `GraphStoppage`(FailureToFeed, ManualCycle, Empty), 장전 손잡이 `Charge`, 탄종 탭 연출은 창 코드(`Dialog_GraphModularWeapon`)에 있다. 데이터(`GraphWeaponDefs.cs`)는 파츠 레이어(`offset`, `size`, `pivot`, `rotation`, `layer`), 소켓, 슬롯 확인 자세(`GraphInspectPose`)까지만 정의한다.
  - 트리 모딩(`ModularWeapons/ModularWeaponRendering.cs`): 파츠가 `animatedPart`(Bolt/Trigger/Slide/Hammer/TiltingBarrel/GripSafety)와 `animationTravel`·`animationPivot`·`animationAngle`을 가진다. 코드가 주는 스칼라 `amount`(0~1)에 대해 `위치 += travel*amount`, `각도 = angle*amount`(피벗 기준 회전)를 적용한다. 즉 파츠당 한 개의 0→1 곡선뿐이고 장전·고장 동작은 없다. 탄창 장전 연출은 `ReloadMagazineOffset`.
- 규약: 회전은 화면 시계 방향이 양수(`GraphPartLayer.rotation`), 위치는 텍스처 px(`assemblyScale` 등으로 환산), 문서(`Docs/ModularWeapon_GraphPartAnimations.md`, `ModularWeapon_Pistol_Animation.md`)의 부품·피벗 개념을 그대로 따른다.
- 따라서 이 툴이 새 데이터 포맷을 정의하고, **런타임 로더(C#)는 아직 없다**(이 세션 범위 밖). 아래 "런타임 계약"이 로더가 지켜야 할 내용이다.

## 구조

| 파일 | 역할 |
|---|---|
| `weapon_anim_core.py` | GUI 없는 데이터 모델: 로드/저장, 키 보간, 부모-자식 변환, 검증, XML 내보내기 |
| `WeaponAnimEditor.py` | tkinter 에디터: 부품 트리, 미리보기(드래그 포즈), 타임라인(키·이벤트), 속성 패널 |
| `samples/pistol_demo.hdanim.json` | 색 사각형 권총의 전술 장전, 빈 탄창 장전, 탭-랙(급탄불량 해소), 유휴 흔들림 |

## 포맷 `.hdanim.json` (정본, `format: "helodrace.weaponanim"`, `version: 1`)

```
weapon: { name, frameDef, pixelsPerCell }
parts[]: { id, label, parent, texture, offset[x,y], size[w,h], pivot[x,y], layer, color }
clips[]: { id, kind, length, loop, [variant|stoppage|weight], tracks[], events[] }
tracks[]: { part, channel: x|y|rot|alpha, keys[]: { t, v, ease } }
events[]: { t, name, [value] }
```

- 좌표는 텍스처 px, +x 오른쪽, +y 아래, `rot`은 도(시계 방향 +). `parts`의 `offset`은 부모 부품 이미지 공간 기준의 휴지 위치, `pivot`은 부품 이미지 안의 회전 중심. 트랙 값 `x,y,rot`는 휴지 포즈에 더하는 **변화량**이고 `alpha`는 절대값(부모 값과 곱해진다). 자식은 부모의 이동·회전·투명도를 따라간다.
- `ease`(`linear`, `ease_in`, `ease_out`, `ease_in_out`, `step`)는 그 키에서 **다음 키까지** 구간의 모양이다. 키 이전·이후는 값을 유지한다.
- `kind`: `reload`(`variant`: tactical/empty/magazine/single_round), `clear_jam`(`stoppage`: fail_to_feed/fail_to_eject/double_feed/dud_round/manual_cycle/any — `GraphStoppage`와 대응), `idle`(`weight`, 보통 `loop`), `fire`, `draw`.
- 이벤트 이름(런타임이 이해해야 하는 것): `sound`(value=SoundDef), `eject_casing`, `mag_out`, `mag_in`, `round_remove`, `round_chambered`, `ammo_refill`(이 순간 탄창이 가득 참), `stoppage_clear`(이 순간 고장이 해소됨), `hammer_cock`, `flash`. 검증기는 `reload`에 `ammo_refill`·`mag_in`, `clear_jam`에 `stoppage_clear`가 없으면 경고한다.

### XML 내보내기 (제안 스키마)

`Export XML`은 `Helodrace.WeaponAnimDef` 형태의 Def를 쓴다. 이 클래스는 아직 존재하지 않는다. RimWorld/`Vector3` 관례에 맞춰 `y`를 `z = -y`로 바꾸고(오프셋·피벗·`y` 채널은 `z` 채널), 회전 부호는 그대로다. 로더를 만들 때 이 형태를 받거나 JSON을 직접 읽도록 정하면 된다.

### 런타임 계약(로더가 지킬 것)

1. 정지 상태 전이는 클립이 아니라 이벤트로 한다: `reload`는 `ammo_refill` 시점에 탄을 채우고, `clear_jam`은 `stoppage_clear` 시점에 고장을 푼다. 클립을 중간에 끊으면 이벤트가 안 일어난 상태로 남는다.
2. 클립 선택: 재장전은 `kind`+`variant`(탄창이 비었으면 `empty`), 고장 대처는 `stoppage`가 일치하는 클립(없으면 `any`), 유휴는 `weight` 가중 무작위.
3. `loop` 클립은 첫 값과 끝 값이 같아야 한다(검증기가 경고).
4. 재생 시간은 클립 초(`length`) 기준이며 게임 속도·`animationSpeed` 배율은 로더가 곱한다.

## 조작

- 미리보기: 드래그=부품 이동, Shift+드래그=피벗 기준 회전, 휠=확대, 우클릭/가운데 드래그=이동. **Auto-key**가 켜져 있으면 재생 헤드 시각에 키가 생긴다(트랙의 첫 키가 0초가 아니면 0초 키를 자동으로 넣는다). 꺼져 있으면 휴지 위치(`offset`)를 고친다.
- 타임라인: 클릭/드래그=이동, 다이아몬드 드래그=키 시간 변경, `Delete`=삭제, 방향키=1프레임(1/30초), `Space`=재생, `K`=선택 부품 전 채널 키, `Ctrl+Z/Y`=되돌리기, `Ctrl+S`=저장.
- 이벤트 탭: 재생 헤드 시각에 이벤트를 추가하고, 재생 중 지나가면 미리보기에 이름이 뜬다.
- `Validate`는 부품·트랙·이벤트 오류와 경고를 보여 준다. 오류가 있으면 XML 내보내기를 막는다.

## 한계와 다음 단계

- 첫 버전은 부품 텍스처를 `texture` 상대 경로(PNG)로만 읽고, 게임 `texPath`와의 매핑은 하지 않는다.
- 보간은 키별 이징만 있다(베지어·곡선 편집 없음). 탄피·섬광 같은 이펙트는 이벤트 이름 표시만 하고 그리지 않는다.
- C# 로더/재생기와 기존 `GraphWeaponAnimator`·`animatedPart`와의 접점(예: `animatedPart` 슬라이드를 `Slide` 클립 트랙에서 자동 생성)은 후속 작업이다.
