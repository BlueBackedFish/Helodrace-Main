# 그래프 무기 애니메이션 편집기

- 작성일: 2026-12-02
- 상태: 게임 쪽 재생·핫 리로드, 웹 편집기, 예시(M4A1 장전) 구현. 게임 안 확인과 편집기 브라우저 미리보기는 아직 안 했다.

## 실행

```
python Tools/GraphAnimEditor/server.py --port 8765
```
`http://localhost:8765`를 연다(`.claude/launch.json`의 `graph-anim-editor`). 저장하면 `Defs/ModernWar/ModularGraph/Animations/*.xml`(저장소)와 설치본 `Steam/.../Mods/HelodRace-Main`에 같은 파일을 쓴다(`--mirror none`으로 끔).

## 형식 (`GraphWeaponAnimDef`)

- `kind`: Reload / ClearStoppage / Idle / ChamberLoad(보조탄을 약실에 직접 넣는 동작). `variant`(Any/Tactical/Empty), `stoppage`(GraphStoppage), `length`(초), `loop`, `weight`(유휴 클립, 또는 같은 변형 장전 클립 사이의 가중치), `family` 또는 `frames`.
- `tracks/li`: `target` + `channel` + `keys`(`시간 값 [보간]`, 보간은 그 키에서 다음 키까지: Linear/EaseIn/EaseOut/EaseInOut/Step) + 선택 `pivot`(x,y).
  - `weapon`, `slot:<슬롯>`: x, y(캔버스 px, 아래가 +), rot(화면 시계 방향 +), visible(0/1). 슬롯을 움직이면 그 슬롯이 위치를 정하는 부품도 같이 움직인다.
  - `pose`: carrier, handle(0~1, 노리쇠 이동량 비율), trigger(도), hammer(0 젖힘~38 떨어짐).
  - `spare:<슬롯>`: 설치 파츠의 두 번째 사본(예: 전술 재장전의 새 탄창). x, y, rot, visible. 조립 위치 기준이고 총 전체만 따른다. visible이 켜진 동안만 그린다(탄창은 가득 찬 모습). 편집기 대상 목록에 탄창 슬롯마다 "(예비)"로 나온다.
  - `hand:left`, `hand:right`: x, y(캔버스 절대 좌표), rot, visible. 게임에는 `handTexPath`가 있을 때만 그린다.
- `roundLayer`: 손에 든 탄(`round`)을 그리는 층. 비우면 기본 층이다.
- `events`: Sound(value=SoundDef), MagIn(이후 탄창을 가득 찬 모습으로 그림), BoltRelease(후퇴 고정 풀림), MagOut, MagDrop(탄창을 떨어뜨림), Refill, StoppageClear, EjectCasing, RoundChambered. 모두 `GraphWeaponAnimPlayer.EventFired`로도 알린다(탄피·떨어진 탄창 같은 월드 효과는 여기 구독하면 된다).

## 게임 쪽 연결

- `GraphWeaponAnimPlayer.Sample`이 장착 무기를 그릴 때(`GraphWeaponWorldRenderer.DrawAiming`) 클립을 고르고 진행한다.
  - 장전: Helodrace 개인 탄창(`CompPersonalMagazine.Reloading`, 진행률 따라감) 또는 CE `JobDriver_Reload`(타입 이름으로 판별, 대기 토일 길이에 맞춤).
  - 고장 대처: 게임에 아직 기능고장이 없어 `GraphWeaponAnimPlayer.Play(comp, GraphAnimKind.ClearStoppage, stoppage)`로만 시작.
  - 장전 변형: 노리쇠 후퇴 고정이거나 탄이 0이면 Empty, 아니면 Tactical(같은 변형끼리는 `weight`로 고름). `Docs/ModularWeapon_GraphPartAnimations.md`의 "탄 소진 시 노리쇠 후퇴 고정" 참고.
  - 유휴: 징집 상태로 `Wait_Combat` 중이고 조준·이동·정신 상태·쓰러짐·노리쇠 후퇴 고정이 아닐 때, 처음 10~25초 뒤, 이후 30~70초마다 가중 무작위.
- 부품이 제자리를 벗어나면 외곽선을 나눠 그린다: 클립이 건드리지 않는 파츠 하나, 움직이는 파츠·spare·장전 손잡이마다 하나(`GraphWeaponOutline.ForClip`).

## 핫 리로드

개발자 모드에서 `GameComponent_GraphWeaponAnimHotReload`가 0.5초마다 설치본 `Defs/ModernWar/ModularGraph/Animations`를 확인해 바뀐 파일을 다시 읽는다(`ParentName` 상속은 지원 안 함). 편집기의 "게임에서 재생"은 `%USERPROFILE%/AppData/LocalLow/Ludeon Studios/RimWorld by Ludeon Studios/Helodrace/GraphAnimLive.txt`에 요청을 쓰고, 게임은 선택한 폰(없으면 맵의 모든 해당 총)에서 실제 시간으로 반복 재생한다(일시정지 중에도 보임). 개발 메뉴 `Helodrace > Preview graph weapon animation...`/`Stop graph weapon animations`도 있다.

## 편집기 조작

뷰: 클릭=부품 선택, 드래그=x/y 키, Shift+드래그=회전 키(Alt 5도 단위), Ctrl+드래그=회전축, 휠=확대, 가운데/오른쪽 드래그=이동, F=맞춤. 타임라인: 키 클릭/드래그, 행 더블클릭=키 추가, Delete, ←/→, Space, K=선택 대상 전 채널 키, Ctrl+Z/Y/S. 자동 저장이 켜져 있으면 편집마다 저장된다. 편집기 미리보기는 탄창 속 탄은 그리지 않는다.

## 관통 검사

`python -I Tools/GraphAnimEditor/check_clips.py [--clip 이름] [--frame 이름] [--sheet out.png]`는 클립을 60 Hz로 돌려 움직인 파츠가 다른 파츠를 조립 상태보다 더 덮는지(벽을 뚫는지) 알파 마스크로 확인한다. 탄창은 축을 따라 우물에서 완전히 빠진 뒤(M4A1 30발 190 px)에만 기울이거나 옆으로 옮긴다. 편집기 문제 목록은 Empty 장전 클립에 BoltRelease가 없으면 알린다.

## 남은 일

- 게임 안 검증(M4A1 장전 클립 모양·타이밍 조정), 손 그림 텍스처.
- CE 애드온이 `GraphWeaponAnimPlayer.Play(comp, GraphAnimKind.Reload, seconds)`를 직접 부르면 타입 이름 판별이 필요 없다.
- 별도 tkinter 도구 `Tools/WeaponAnimEditor`(미추적, 이 작업이 만든 것 아님)는 손대지 않았다.
