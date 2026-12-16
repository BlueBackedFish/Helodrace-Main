# 구형 그래프 총기 애니메이션 제작 가이드 (웹 AI용)

- 작성일: 2026-12-16
- 대상: 모딩 불가 구형 그래프 총기(`legacy_anim.py`로 변환된 총, 본체 파츠 + 탄창 파츠 둘).
- 현재 클립은 템플릿으로 만든 **임시 동작**이다. 이 문서·총기별 좌표표·그림을 웹 AI(ChatGPT, Claude.ai, Gemini 등)에 주고 새 클립 XML을 받아 교체한다.

## 1. 넘겨줄 자료

총 하나마다 다음 세 가지를 웹 AI에 첨부한다.

1. 이 문서(형식과 규칙).
2. `Docs/LegacyGunAnimation/<Family>.md`: 그 총의 좌표표(캔버스 크기, 총열선, 점, 파츠 상자·축·이동량, 장전 탄 그림, 지금 클립, 필요한 클립).
3. `Docs/LegacyGunAnimation/<Family>.png`: 같은 좌표를 그린 그림(100 px 격자, 빨간 상자 = 움직이는 파츠, 빨간 + = 회전축, 초록 점 = 이름 붙은 점, 파란 선 = 총열선).

참고 예시로 지금 클립 파일(`Defs/.../Animations/GraphAnims_<Family>.xml`)을 함께 주면 형식을 더 잘 따른다.

좌표표와 그림은 아트·스펙이 바뀌면 다시 만든다.
```
python -I ArtSource/LegacyGraph/legacy_anim.py brief <Family>
```

## 2. 필요한 클립 목록

| 총 (Family) | 작동 | 필요한 클립 |
|---|---|---|
| KragJorgensen (Graylock M1892) | 볼트, 측면 장전 덮개 | Cycle, Reload(한 발씩 5발) |
| SprMThree (Graylock M1903) | 볼트, 클립 장전 | Cycle, Reload(5발 클립 한 번) |
| M1903A4 (Graylock M1903A4) | 볼트, 조준경(클립 불가) | Cycle, Reload(한 발씩 5발) |
| WinMNinetyFive (Frontier Arms M1895) | 레버 | Cycle, Reload |
| Henry (Henry rifle) | 레버, 총열 아래 관형 탄창 | Cycle, Reload(한 발씩) |
| M1897 (Frontier Arms M1897) | 펌프 | Cycle, Reload(한 발씩) |
| WinM1887 (Frontier Arms M1887) | 레버 산탄총 | Cycle, Reload(한 발씩) |
| SprMOne (Graylock M1861) | 전장식 단발 | Reload(탄약 종이 찢기 → 총구 장전 → 꽂을대 → 뇌관) |
| SprMThreeHigh (Graylock M1873) | 후장식 단발(트랩도어) | Reload(공이치기 반 젖힘 → 블록 열기 → 탄피 배출 → 장전 → 닫기 → 젖힘) |
| M1903Pedersen | 반자동(블로우백), 위로 꽂는 탄창 | ReloadTactical, ReloadEmpty |
| M1A1Carbine, M2Carbine | 가스 작동 | ReloadTactical, ReloadEmpty |
| M1918A2HAR, M1919A6LMG, M60E3 | 가스 작동 | ReloadTactical, ReloadEmpty |
| 모든 총(선택) | | Draft(징집 때 한 번), Idle(가끔) |

아직 그래프로 옮기지 않은 총(리볼버 Colt SAA·Colt Army 1860·S&W Model 3, M8 신호탄총, M79, Glock)은 그래프 권총·발사기 역할이 생긴 뒤에 클립을 만든다.

## 3. 좌표계

- 단위는 총 캔버스의 픽셀이다. 1 cm = 24.04592 px. 좌표표의 "Canvas" 크기가 전체다.
- x는 오른쪽(총구 쪽)이 +, y는 **아래가 +**. 개머리판 끝은 x 100 근처, 총구는 좌표표의 `muzzle`.
- `rot`은 도 단위, **화면에서 시계 방향이 +**. 그래서 `weapon` `rot` -8은 총구를 8도 들어 올린다.
- 손(`hand:left`, `hand:right`)과 장전 탄(`hand:round`)의 x, y는 캔버스 절대 좌표이고, 총(`weapon`)을 움직이면 함께 따라간다.
- `weapon`의 x, y는 제자리에서의 이동량(px)이고 회전축은 기본으로 총 가운데다. 트랙에 `<pivot>x,y</pivot>`를 주면 그 점을 축으로 돈다.

## 4. 클립 XML 형식

```xml
<Helodrace.ModernWar.ModularGraph.GraphWeaponAnimDef>
  <defName>HDGA_<Family>_Reload</defName>      <!-- 지금 클립의 defName을 그대로 쓴다 -->
  <label>Graylock M1892 loading</label>
  <family><Family></family>
  <kind>Reload</kind>                          <!-- Reload | Cycle | Draft | Idle | ClearStoppage -->
  <variant>Tactical</variant>                  <!-- 탄창 총의 Reload만: Tactical | Empty -->
  <length>1</length>
  <tracks>
    <li><target>hand:right</target><channel>x</channel>
      <keys><li>0 808.8 EaseInOut</li><li>0.2 1164.9</li><li>1 808.8</li></keys></li>
    <li><target>pose</target><channel>carrier</channel>
      <keys><li>0 0</li><li>0.3 1 EaseOut</li><li>0.8 1 EaseIn</li><li>0.9 0</li></keys></li>
  </tracks>
  <events>
    <li><t>0.35</t><name>Eject</name></li>
  </events>
</Helodrace.ModernWar.ModularGraph.GraphWeaponAnimDef>
```

- 키는 `시간 값 [보간]`. 보간은 그 키에서 다음 키까지의 모양: `Linear`(기본), `EaseIn`, `EaseOut`, `EaseInOut`, `Step`(다음 키까지 값 유지).
- 시간은 클립 `length`와 같은 단위다. 키는 시간 순서로 쓴다. 첫 키 이전·마지막 키 이후는 그 키 값을 유지한다.
- 시간 규칙:
  - **수동 총의 Reload와 Cycle**: `length` 1, 키는 0~1(장전 전체·발사 간격 전체에 대한 비율). 게임이 장전 진행률·발사 간격에 맞춰 늘린다.
  - **탄창 총의 Reload**: 초 단위(Tactical 약 2.6, Empty 약 3.1). 게임이 실제 장전 시간에 맞춰 늘린다.
  - **Draft, Idle**: 실제 초.

## 5. 대상과 채널

| target | channel | 값 |
|---|---|---|
| `weapon` | x, y, rot | 총 전체 이동(px)·회전(도) |
| `hand:left`, `hand:right` | x, y, rot, visible | 손 위치(캔버스 좌표), visible 0/1 |
| `hand:round` | x, y, rot, visible | 손에 든 장전 탄 하나. visible 1인 동안만 그린다. rot 0은 탄두가 앞(+x), -90은 탄두가 위. 장전 중인 탄종 그림이 자동으로 고른다 |
| `pose` | carrier | 0~1, 노리쇠(BoltCarrier 파츠)를 이동량(`travel`)만큼 뒤로 |
| `pose` | lift | 0~1, 볼트 손잡이(BoltHandle)를 축 둘레로 `swing`도만큼 들어 올림. 그 뒤 carrier를 따라 후퇴 |
| `pose` | lever | 0~1, 레버·펌프·후장 블록(Lever)을 축 둘레로 `swing`도만큼 |
| `pose` | trigger | 방아쇠 회전(도, 0~12 정도) |
| `pose` | hammer | 0 젖힘 ~ 38 떨어짐(도) |
| `slot:magazine` | x, y, rot, visible | 탄창(또는 붙박이 탄창 부품, M1861은 꽂을대) 이동 |
| `spare:magazine` | x, y, rot, visible | 새 탄창 사본(탄창 교환 중 손에 든 것). visible 1인 동안만 |

어떤 파츠가 어떤 채널로 움직이는지, 축 좌표와 이동량은 총별 좌표표의 "Parts" 표에 있다. 좌표표에 없는 파츠·채널은 쓰지 않는다.

## 6. 이벤트

`<events>`에 `<li><t>시간</t><name>이름</name></li>`. `Sound`는 `<value>SoundDef</value>`를 함께 준다.

| 이름 | 쓰는 곳 |
|---|---|
| `Eject` | 수동 총의 Cycle(필수 하나), M1873 Reload: 탄피가 `ejection_port`에서 튀어나오는 순간 |
| `MagOut`, `MagDrop` | 탄창 빼기, 떨어뜨리기 |
| `MagIn` | 새 탄창 꽂힘(이후 가득 찬 탄창으로 그림) |
| `BoltRelease`, `RoundChambered` | Empty 장전에서 노리쇠 놓기, 약실 장전 |
| `Sound` | 효과음 |

## 7. 동작 규칙

- 시작과 끝은 **쉬는 자세**: 오른손 `firing_hand`, 왼손 `support_hand`, 모든 `pose` 0, `weapon` 0. 반복 재생·연사 중에 튀지 않도록 첫 키와 마지막 키를 같게 둔다. 예외: 공이치기가 있는 단발 총(M1861, M1873)과 레버 총의 Reload·Cycle은 쏜 뒤라 hammer 38(떨어짐)에서 시작해 0(젖힘)으로 끝난다.
- 작동 부품을 움직일 때는 오른손이 `handle`(또는 `action_hand`)에 먼저 가 있어야 하고, 부품과 같이 움직인다. 볼트는 lift → carrier 1 → carrier 0 → lift 0 순서.
- 한 발씩 장전: 손이 `load` 근처 아래에서 탄을 들고(`hand:round` visible 1) `load`로 밀어 넣고, 들어가는 순간 visible 0. 탄창 수(`capacity`)만큼 반복한다. 클립 장전 총(M1903)은 한 번에 밀어 넣는다.
- 총구 장전(M1861): 총을 세우듯 `weapon` rot을 크게(-50~-60) 하고, 탄을 총구(`muzzle`)로 넣은 뒤 꽂을대(`slot:magazine`)를 x로 빼서 넣었다 뺀다.
- 총 기울기는 장전 중 `weapon` rot -5~-12, y -5~-15 정도. 화면 밖으로 크게 휘두르지 않는다.
- 파츠가 총 몸체와 떨어져 구멍이 보이지 않게, 좌표표의 이동량·스윙을 넘지 않는다(0~1 채널은 1 이하).
- 아무 키도 없는 채널은 쉬는 값으로 남는다. 쓰지 않는 트랙은 넣지 않는다.

## 8. 웹 AI 요청문 예시

```
첨부한 가이드(LegacyGunAnimation_AIGuide.md), 좌표표(KragJorgensen.md), 좌표 그림(KragJorgensen.png),
지금 클립 XML을 보고 Graylock M1892의 Cycle과 Reload 클립을 새로 만들어 줘.
- 형식은 가이드 4장, 대상·채널은 5장, 이벤트는 6장, 동작 규칙은 7장을 지켜.
- defName·family·kind는 지금 클립과 같게 하고, 좌표는 좌표표 값만 써.
- Cycle: 볼트 들기 → 뒤로 → Eject → 앞으로 → 내리기, 오른손이 손잡이를 따라감.
- Reload: 총을 조금 기울이고, 오른손이 탄을 하나씩 load로 5번 밀어 넣음(hand:round 표시).
- 결과는 <Defs>로 감싼 XML 파일 하나로만 줘. 설명 없이.
```

## 9. 받은 결과 적용·검수

1. 결과를 `Defs/<시대>/ModularGraph/Animations/GraphAnims_<Family>.xml`에 덮어쓴다. 파일 머리 주석의 "Placeholder motion" 문구를 지우면 `legacy_anim.py defs`를 다시 돌려도 그 파일은 덮어쓰지 않는다.
2. 한국어 라벨은 `Languages/Korean (한국어)/DefInjected/Helodrace.ModernWar.ModularGraph.GraphWeaponAnimDef/GraphAnims_<Family>.xml`에 있다. defName을 바꾸지 않았으면 그대로 쓴다.
3. 편집기로 미리 보고 고친다: `python Tools/GraphAnimEditor/server.py --port 8765` (`Docs/ModularWeapon_GraphAnimEditor.md`). 개발자 모드 게임은 핫 리로드로 바로 반영된다.
4. 게임 검사(`Source/Tests/ModularGraph/Start-Checks.ps1`)가 클립 구성(Cycle의 Eject, Reload의 `hand:round`, 단발 총의 Cycle 없음)을 확인한다.
