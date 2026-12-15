# 그래프 모딩: 세팅 목적과 파지 형태 판정 (설계안)

작성: 2026-12-15. 상태: 설계 확정, 구현 전. 사용자 결정은 맨 끝의 "결정 사항"에 기록했다.

## 목표

조립된 그래프 총기(`CompGraphModularWeapon`)를 보고 두 가지를 자동으로 판정한다.

1. **세팅 목적(Role)**: 이 조합이 무엇을 하려는 총인지 판정한다. 명사수 모드(`CompProperties_SharpshooterWeapon`)의 사격 방식(저격·더블탭·지향사격 등)을 이 목적에 따라 자동으로 정한다.
2. **파지 형태(Grip style)**: 보조손이 총을 어떻게 잡는지 판정한다. Show Me Your Hands 같은 손 표시 모드에 보조손 위치를 주고, 파지별 능력치를 조정하는 데 쓴다.

두 판정 모두 **부품 데이터와 레일 위 실제 위치**에서 계산한다. 그 결과는 부품을 바꿀 때마다 다시 계산되는 파생값이며, 저장하지 않는다.

## 현재 상태 (조사 결과)

- 명사수 모드: `Source/Helodrace/GreatWar/CompSharpshooterWeapon.cs`
  - 모드는 Def에 고정된 대체 verb(`altVerbIndex`)로 구현되어 있다. 라벨 키로 종류를 구분한다(`HD_SharpshooterMode_DoubleTap`, `_Fanning`, `_PistolRange` 등).
  - CE에서는 `ExternallyOwned`가 켜지고, CE 모듈이 같은 verb의 값을 인스턴스마다 바꿔 끼운다.
  - **그래프 총기에는 이 comp가 없다.**
- 그래프 총기의 전투 값: `GraphWeaponCombatPatches.cs`가 `Verb.BurstShotCount`와 `TicksBetweenBurstShots`를 인스턴스별로 덮어쓴다. `GraphWeaponStats`는 워밍업·쿨다운·사거리·거리별 명중 계수를 이미 인스턴스마다 계산한다. 따라서 사격 방식도 verb를 새로 만들지 않고 이 계수에 얹으면 된다.
- 조준기: `GraphWeaponStats.Sight()`가 광학/배율기/아이언 조합을 이미 판정한다. `ModularSightKind`를 재사용한다.
- 레일: 레일 기반 장착을 이번에 넣었다. 부품마다 레일 칸 범위(`CurrentTrackRange`)와 몸체 범위(`CurrentBodyRange`)가 있다. 따라서 손잡이·조명·패널의 **실제 위치**를 판정에 쓸 수 있다.
- 손잡이 데이터: TDVG 하나뿐이다. 성능은 `PART_STATS`(`build_defs.py`)의 부품 고정 능력치로만 들어간다.

## 판정 규칙 초안

### 파지 형태

위에서부터 먼저 맞는 형태를 택한다. 9가지다.

| 형태 | 판정 조건 | 보조손 위치 |
|---|---|---|
| 양각대 파지 | 양각대(또는 양각대 겸용 손잡이)가 달려 있고, 명사수 모드의 정지 준비가 끝났다. 정지 사격 중에만 적용되고 평소에는 아래 판정으로 돌아간다. | 개머리판 아래(후방 지지점) |
| 탄창 파지 | 손 영역이 손 폭보다 짧거나 레일이 드러나 있는데, 하부 리시버에 잡을 탄창 삽입구 점이 없다. | 탄창의 파지점 |
| 맥웰 그립 | 손 영역이 손 폭보다 짧다. 또는 손 영역의 레일이 패널 없이 드러나 있다. 숏 모딩, 패널 없는 레일. | 하부 리시버의 탄창 삽입구 점 |
| 변종 C클램프 (VFG 핸드스톱) | 수직 손잡이가 손 영역 **앞쪽 끝** N칸 안에 있고, 그 뒤에 손 폭 이상의 덮인 구간이 있다. | 손잡이 바로 뒤, 총열덮개 상단 |
| 핸드스톱 파지 | 핸드스톱 부품이 있고, 그 뒤에 손 폭 이상의 덮인 구간이 있다. | 핸드스톱 바로 뒤, 총열덮개 하단 |
| 앵글 그립 | 앵글 손잡이가 있다. | 앵글 손잡이의 경사면, 엄지는 총열덮개 위 |
| VFG | 수직 손잡이가 있고 위 조건이 아니다. | 손잡이의 파지점 |
| C클램프 | 손잡이·핸드스톱이 없고, 손 영역 앞쪽이 패널이나 매끈한 총열덮개로 덮여 있다. 조명·레이저가 없어도 C클램프다. 스위치가 엄지 범위 안에 있으면 "엄지 조작" 보너스가 더 붙는다. | 총열덮개 앞쪽 상단, 엄지는 스위치(있으면) 위 |
| 일반 파지 | 그 밖의 경우. 손 영역이 짧아 C클램프로 뻗을 수 없는 총열덮개를 아래에서 감아쥔다. A2 총열덮개처럼 손 영역 앞쪽이 덮여 있어도 C클램프 판정 길이에 못 미치면 여기다. | 손 영역 중앙 하단 |

- **손 영역**: 총열덮개마다 보조손이 놓일 수 있는 캔버스 x 구간이다. 앞쪽은 핸드스톱 립·가스블록·총구 위치로 막힌다. 패널이 손 아래 레일을 덮었는지는 레일 칸 범위로 계산한다.
- **C클램프 길이**: 손 영역 뒤끝에서 C클램프 손 위치까지 필요한 최소 길이다. 손 폭에 팔 뻗는 거리를 더한다. 이 길이보다 짧으면 일반 파지가 된다.
- **엄지 범위**: 손 영역 앞끝 기준 몇 칸이다. 조명·레이저의 스위치 점(새 데이터)이 이 안에 있는지 본다. C클램프 판정 조건이 아니라 보너스 조건이다.
- 양각대 파지는 "평소 파지"를 대체하지 않는다. 평소 파지와 정지 사격 파지를 둘 다 판정해 둔다. 능력치는 정지 사격 중에만 양각대 파지 값을 쓴다.

### 세팅 목적

점수 방식으로 판정한다. 각 목적 Def가 조건별 가중치를 가지고, 가장 높은 점수의 목적을 기본으로 택한다. 판정 근거 상위 2~3개를 UI에 표시한다.

**후보 선택**: 1위와의 점수 차가 기준(`GraphWeaponRoleDef` 공통 설정 `choiceMargin`, 초안은 1위 점수의 15%) 이내인 목적들은 **후보**가 된다. 후보가 둘 이상이면 플레이어가 모딩 창에서 고를 수 있다. 선택은 총기에 저장한다(`roleChoice`). 부품을 바꿔 선택한 목적이 후보에서 빠지면 선택을 지우고 자동 판정으로 돌아가며, 그 사실을 메시지로 알린다.

| 목적 | 주요 근거 | 명사수 모드 사격 방식 |
|---|---|---|
| 지정사수(DMR) | 총열 16인치 이상, 배율 광학(Scope·LPVO·배율기), 반자동 위주, 정밀 총열 | **저격**: 정지 준비 시간, 사거리·장거리 명중 상승, 쿨다운 증가 |
| 범용 카빈 | 10~16인치, 도트·홀로·아이언, VFG·일반 파지 | **더블탭**: 2연사, 빠른 후속탄, 근거리 명중 소폭 감소 |
| 근접전(CQB) | 10인치 이하, 단축 개머리, 맥웰·C클램프, 비배율 광학, 소음기 | **지향사격**: 워밍업 크게 감소, 사거리 감소, 근거리 명중 유지 |
| 분대지원(IAR) | 중총열, 자동, 대용량 탄창, 양각대·양각대 파지 | **제압 점사**: 연사 길이 증가, 정확도 감소, AI 방어 태그. 양각대가 있으면 정지 준비 후 정확도 감소폭을 줄인다. |

## 단계별 구현

### Step 1. 데이터 모델과 판정 코어 (게임 효과 없음)

**목적**: 판정에 필요한 부품 데이터를 넣는다. 조립 상태에서 목적과 파지를 계산하는 순수 로직을 만든다.

**세부 구현**
- `GraphWeaponDefs.cs`
  - `GraphWeaponPartDef`에 다음을 추가한다.
    - `GraphSpan supportHand`: 총열덮개의 손 영역 x 구간
    - `GraphPoint magwellGrip`: 하부 리시버
    - `gripKind`: 손잡이 부품. `Vertical`, `Angled`, `Handstop`, `Bipod`(양각대 겸용 손잡이와 양각대)
    - `GraphPoint magazineGrip`: 탄창(탄창 파지용)
    - `GraphPoint stockSupport`: 개머리판(양각대 파지용)
    - `GraphPoint thumbSwitch`: 조명·레이저
  - 새 Def 두 가지를 둔다.
    - `GraphGripStyleDef`: 판정 순서, 보조손 위치 규칙, 능력치 프로필, 정지 사격 전용 여부
    - `GraphWeaponRoleDef`: 조건·가중치, 사격 방식 프로필 참조
- 새 파일 `GraphWeaponRole.cs`: `GraphWeaponAssembly`를 입력으로 받는다. 결과는 `GraphGripResult { style, stationaryStyle, supportHandPoint, thumbSwitch, reasons }`와 `GraphRoleResult { role, candidates, scores, reasons }`다. `candidates`는 1위와의 점수 차가 `choiceMargin` 이내인 목적들이다. 레일 칸 범위는 기존 `CurrentTrackRange`·`CurrentBodyRange`를 쓴다.
- `CompGraphModularWeapon`: 부품이나 칸이 바뀔 때 `Performance`와 함께 판정을 다시 계산하고 캐시한다. 플레이어가 고른 목적 `roleChoice`(Def 참조)는 저장한다. 판정 결과 자체는 저장하지 않는다. 다시 계산했을 때 `roleChoice`가 후보에 없으면 지운다.
- `build_defs.py`
  - AR15 총열덮개 전부에 `supportHand`를 넣는다. 그림 기준으로, 앞쪽은 핸드스톱 립과 가스블록을 피해 잡는다.
  - 하부 리시버에 `magwellGrip`, 탄창에 `magazineGrip`, 개머리판에 `stockSupport`, TDVG에 `gripKind`, 조명·레이저에 `thumbSwitch`를 넣는다.
  - 앵글 손잡이·핸드스톱·양각대 부품은 아직 없다. 판정 코드는 넣되, 해당 부품을 추가할 때 데이터만 채우면 되게 한다. 검사는 테스트 전용 가짜 부품 Def로 한다.
  - M14는 WIP라서 같은 필드만 맞춘다.
- 가드레일: Waylith·`System.Numerics`만 쓴다. 판정은 할당 없는 반복문으로 구현하고, 부품 변경 시에만 계산한다(매 틱 계산 금지).

**완료 기준**: `Source/Tests/ModularGraph/Checks.cs`에 아래 확인을 추가해 통과시킨다. 이어서 `dotnet build`와 실게임 검사를 통과하고 커밋한다.
- 기본 프리셋별 판정: M4A1·M16 계열 일반 파지, MK18 VFG, M27 VFG
- TDVG를 하부 레일 맨 앞으로 옮기면 변종 C클램프
- MK18에서 TDVG를 빼고 패널을 두르면 C클램프. 상부 앞에 M600을 더하면 C클램프에 엄지 조작 표시
- 패널을 빼거나 9mm 5인치와 EML4 조합이면 맥웰
- 탄창 삽입구 점이 없는 하부 리시버에서 같은 조건이면 탄창 파지
- 가짜 앵글·핸드스톱·양각대 부품으로 앵글 그립, 핸드스톱 파지, 양각대 파지(정지 준비 후에만)
- 목적 후보: 점수 차가 작은 조합에서 후보가 둘 이상, 큰 조합에서는 하나
- 목적 판정: M16A4에 TA31 계열 광학이면 DMR, MK18은 CQB 또는 카빈

#### Step 1 결과 (2026-12-15)

**변경 내용**
- `GraphWeaponDefs.cs`
  - 부품 필드를 추가했다: `supportHand`·`supportHandHeight`(손 영역 x 구간과 상하 y), `handSurface`(`Smooth`/`Picatinny`), `railCover`, `gripKind`(`Vertical`/`Angled`/`Handstop`/`Bipod`), `gripPoint`, `magwellGrip`, `magazineGrip`, `stockSupport`, `thumbSwitch`.
  - 설정 오류 검사를 넣었다.
- 새 `GraphWeaponSetupDefs.cs`
  - 파지 형태 `GraphGripStyleDef`(규칙, 순서, 정지 사격 여부)를 추가했다.
  - 세팅 목적 `GraphWeaponRoleDef`와 그 점수 항목 `GraphRoleFactor`를 추가했다. 측정형 항목은 경사형과 구간형을 지원한다.
  - 조준선 분류는 `Iron`/`RedDot`/`Magnified`/`DotMagnifier`다. 도트와 배율기 조합은 배율 광학과 따로 센다.
- 새 `GraphWeaponSetup.cs`
  - `EvaluateGrip`: 레일 칸 범위로 패널 덮임을 계산한다. 아래쪽은 언제나 보고, C클램프일 때는 측면도 본다. 결과는 평소 파지, 정지 사격 파지, 보조손 위치, 엄지 스위치, 맨 레일 여부다.
  - `EvaluateRole`: 목적별 점수를 매기고, 1위의 15% 이내를 후보로 묶고, 점수 근거를 정렬한다.
  - 기준값: 손 폭 240px, 손바닥 120px, C클램프에 필요한 길이 360px, 앞쪽 손잡이 판정 96px, 엄지 범위 96px.
- `CompGraphModularWeapon`: `Grip`·`RoleScores`를 캐시한다. `Role`은 선택한 후보가 있으면 그것, 없으면 1위다. `SetRoleChoice`와 `DropStaleRoleChoice`를 추가했다. 선택은 `graphRoleChoice`로 저장하고, 부품 변경·칸 이동·불러오기 때 다시 확인한다.
- `build_defs.py`: `SETUP` 표에 AR15 총열덮개 9종, TDVG, 하부 리시버 5종, 탄창 8종, 개머리판 6종, 조명·레이저 5종의 값을 넣었다. 레일 패널은 이름으로 `railCover`를 붙인다. `GraphParts_AR15.xml`을 다시 생성했다.
- 새 `Defs/ModernWar/ModularGraph/GraphSetup.xml`: 파지 9종과 목적 4종. 한국어 DefInjected를 두 클래스 폴더에 추가했다.

**검증**
- `dotnet build`: 오류·경고 0.
- 실게임 1.7 `Source/Tests/ModularGraph/Start-Checks.ps1`(`.codex-staging/setup-02`): 새 판정 검사 15개 모두 통과.
- 기본 판정 결과:

  | 프리셋 | 파지 | 목적 |
  |---|---|---|
  | M4A1 | 일반 | 카빈 |
  | M16A1·A2·A3 | 일반 | 지정사수/카빈 후보 |
  | M16A4 | 일반, 맨 레일 | 지정사수/카빈 후보 |
  | MK18 | VFG | 카빈 |
  | M27 | 일반, 맨 레일 | 카빈 |

- 조합별 확인:
  - 패널 앞에 TDVG를 두면 변종 C클램프다.
  - MK18의 손잡이를 빼면 맨 레일 일반 파지다. 레일 앞쪽에 패널을 두르면 C클램프가 되고, 상부 앞쪽 M600이 엄지 범위에 들어온다.
  - 9mm 5인치와 EML4 조합은 맥웰이고, 탄창 삽입구 점이 없으면 탄창 파지다.
  - 손잡이 종류를 시험용으로 바꿔 보면 핸드스톱, 앵글, 양각대(정지 사격 때만) 파지가 각각 나온다.
  - M16A2를 카빈으로 선택한 뒤 TA11 조준경을 달면 지정사수로 바뀌고 선택이 지워진다.
  - M4A1에 60발 탄창을 달면 분대지원이다.
- 기존 실패 18건(M27·M14 그림, 번역, 소음기 dB, 연구 잠금 타일 등)은 이번 작업 전부터 있던 것이다. 끝부분의 RIS 타일 검사는 이번에도 연구 잠금 때문에 멈춘다.

**남은 과제**
- M14(작업 중) 부품에는 손 영역 값을 아직 넣지 않았다. 지금은 M14가 맥웰로 판정된다.
- 보조손 위치(특히 탄창·개머리판 점)는 그림 위에 표시해서 Step 2에서 맞춘다.
- 커밋하지 않았다. 같은 파일들에 이전 미커밋 작업이 섞여 있다.

### Step 2. 모딩 창 표시

**목적**: 플레이어가 지금 세팅의 목적과 파지를 보고, 이유를 이해할 수 있게 한다.

**세부 구현**
- 능력치 패널(`Dialog_GraphModularWeapon.Panels.cs`)에 "세팅 목적", "파지" 두 줄을 넣는다. 툴팁에는 판정 근거와 명사수 모드 사격 방식을 보여 준다. 양각대가 있으면 정지 사격 파지도 함께 표시한다.
- 후보가 둘 이상이면 "세팅 목적" 줄이 선택 메뉴가 된다. 각 후보에 점수와 사격 방식을 보여 주고, "자동"을 고르면 선택을 지운다. 선택이 후보에서 빠질 때는 메시지로 알린다.
- 캔버스에 보조손 위치 마커를 표시한다. `.Position.cs` 오버레이에 둔다.
- 카탈로그 타일에 "장착 시 파지가 C클램프 → VFG로 바뀜" 같은 변화 미리보기를 넣는다.
- 텍스트는 영어 Keyed가 원문이고 한국어 Keyed를 같이 추가한다(`Docs/TextReviewRules.md`).

**완료 기준**: 창 스크린샷 검사(기존 `Shot(...)`)에서 표시를 확인한다. 부품을 교체하면 즉시 갱신되는지 검사한다. 후보 선택이 저장·불러오기 후에도 남는지, 후보에서 빠지면 자동으로 돌아가는지 검사한다. 실게임 검사 통과 후 커밋한다.

#### Step 2 결과 (2026-12-16)

- 새 파일 `Dialog_GraphModularWeapon.Setup.cs`. 능력치 패널의 사격 방식 줄 아래에 "세팅" 묶음을 둔다.
  - 세팅 목적 줄: 후보가 둘 이상이면 "선택 (n)" 버튼이 FloatMenu를 연다. 메뉴는 "자동"과 각 후보(점수, 사격 방식)다. 툴팁은 판정 근거 상위 3개(`GraphWeaponSetup.Describe`)와 전체 점수다.
  - 사격 방식 줄: 툴팁은 `GraphFireModeDef` 설명과 수치(`HDG_FireMode_Numbers`)다.
  - 파지 줄: 엄지 조작·맨 레일 표시를 붙인다. 클릭하면 캔버스에 보조손 마커를 켜고 끈다. 마우스를 올리면 마커가 강조된다. 양각대 파지가 있으면 정지 사격 파지 줄을 따로 둔다.
  - 카탈로그 타일에 마우스를 올리면 장착 후 판정을 미리 계산해 "→ 새 값"으로 보여 준다.
- 보조손 마커(`DrawSupportHandOverlay`): 16분할 고리. 평소 파지는 녹색, 양각대 파지는 주황이다.
- 카탈로그 타일(부착·헐거움·떨어짐·제거) 툴팁에 파지·목적 변화 문구(`HDG_Setup_GripChange`, `HDG_Setup_RoleChange`)를 붙였다.
- 고른 후보가 부품 교체로 후보에서 빠지면 자동으로 돌아가고 메시지(`HDG_RoleChoiceDropped`)를 띄운다. 불러오기 때는 메시지 없이 지운다.
- 텍스트: 영어·한국어 Keyed `HDG_Setup_*`, `HDG_RoleReason_*`, `HDG_RoleChoiceDropped`, `HDG_FireMode_Numbers`.
- 검사 추가(`Checks.cs`): 드럼 탄창 타일의 분대지원 변화 문구, `PreviewRole`, 보조손 마커 스크린샷(`window-setup-hand.png`), M16A2 창의 후보 선택과 스크린샷(`window-setup-role.png`), 저장·불러오기 후 선택 유지(`graphCheckRole`).
- 검증(실게임, `.codex-staging/setup-10`, 실패를 기록만 하는 soft-check 실행): 565 PASS / 30 SOFTFAIL. Step 2–6에서 추가한 검사는 모두 통과했다. 스크린샷 `window-setup-hand.png`, `window-setup-role.png`. 부품 교체로 선택이 빠질 때의 메시지가 실제로 뜨는 것도 화면에서 확인했다("M16A2 no longer suits the general carbine role and goes back to designated marksman").
- 남은 30개는 이번 작업 전부터 있던 실패다. 프레임 공장 그림 2, 프레임·부품 번역 11, 소음기 dB·초음속 파열음·트리 개조 기본음 3, M27 두 부모 1, 무기 작업대 4, 개조 창 카탈로그 9. 작업대 4개는 무작위 맵의 경로 문제로 실행마다 결과가 달라진다(setup-02~08 통과, 09·10 실패, 제품 코드는 같음). 개조 창 카탈로그 9개(소총 총열 헐거움, RIS II 충돌, 개머리판 단계, 탄약 9종, 제거 타일·되돌리기 4개, 왼쪽 도킹)는 레일 작업 뒤 RIS II 타일 검사가 예외로 끝나 그동안 실행되지 않던 구간이다. 이번 작업과 무관하며 레일 작업 쪽에서 확인해야 한다.
- 기존 검사 수정: RIS II 타일 검사의 `.First(`를 `FirstOrDefault`+null 확인으로 바꿨다. 레일 작업 이후 그 타일이 없을 때 검사 전체가 예외로 끝나던 문제다.

### Step 3. 파지별 능력치

**목적**: 손잡이 부품의 고정 능력치를 파지 형태의 능력치로 옮긴다. 같은 손잡이라도 쓰는 방식에 따라 성능이 달라진다.

**세부 구현**
- `GraphGripStyleDef.stats`를 `GraphWeaponStats`의 `Converted` 집계에 더한다.
- 방향 초안(수치는 `ModularWeapon_StatDirection.md` 기준으로 조정):

  | 파지 | 반동 제어 | 총구 들림 | 조준 안정 | 조준 속도 | 비고 |
  |---|---|---|---|---|---|
  | 양각대 | +++ | ++ | +++ | −− | 정지 사격 중에만 |
  | 탄창 | − | − | − | ++ | 급탄 불량 확률 증가, 재장전 느림 |
  | 맥웰 | − | − | − | ++ | |
  | 변종 C클램프 | ++ (후방 견인) | + | + | − | |
  | 핸드스톱 | + (후방 견인) | + | + | 0 | |
  | 앵글 | + | + | 0 | + | 손목이 덜 꺾여 전환이 빠름 |
  | VFG | + | 0 | + | 0 | |
  | C클램프 | + | ++ | 0 | + | 엄지 조작이 붙으면 조명·레이저 즉시 조작 보너스 추가 |
  | 일반 | 0 | 0 | 0 | 0 | 기준 |

- TDVG의 `PART_STATS`에서 파지와 겹치는 항목을 빼서 이중 반영을 막는다. 질량·모멘트 같은 물리값은 남긴다.

**완료 기준**: `Source/Tests/ModularWeaponBalance`의 `GraphPartStatTests`·`StatDirectionTests` 기준값을 갱신한다. 실게임에서 파지 형태별 능력치 차이를 검사한 뒤 커밋한다.

#### Step 3 결과 (2026-12-16)

- `GraphGripStyleDef`에 `stats`, `thumbSwitchStats`, `cycleChanceFactor`(급탄 신뢰도 계수)를 넣었다.
- `GraphWeaponStats.Evaluate(..., GraphGripResult grip, bool stationary)`가 파지 능력치를 질량 없는 `ModularStatPart`로 더한다. 엄지 조작이면 `thumbSwitchStats`도 더한다. 정지 사격 능력치는 양각대 파지로 따로 계산한다(`CompGraphModularWeapon.StationaryStats`).
- `GraphWeaponPerformance`: 파지의 `cycleChanceFactor`가 1 미만이면 신뢰도 내역에 "파지" 항목을 더한다. 현재는 탄창 파지 0.996이다.
- 수치(`GraphSetup.xml`, 반동 충격 / 총구 들림 / 조준 안정 / 조준 속도):

  | 파지 | 값 | 비고 |
  |---|---|---|
  | 양각대 | −1.2 / −1 / +8 / −3 | 정지 사격 중에만 |
  | 탄창 | +0.3 / +0.4 / −3 / +2 | 급탄 신뢰도 ×0.996 |
  | 맥웰 | +0.2 / +0.3 / −2 / +2 | |
  | 변종 C클램프 | −0.6 / −0.4 / +3 / −1 | |
  | 핸드스톱 | −0.4 / −0.3 / +2 / 0 | |
  | 앵글 | −0.3 / −0.3 / +1 / +1.5 | |
  | VFG | −0.3 / −0.2 / +3 / +0.5 | |
  | C클램프 | −0.3 / −0.6 / +1 / +1.5 | 엄지 조작이면 조준 속도 +1 |
  | 일반 | 0 | 기준 |

- TDVG `PART_STATS`는 질량 위치(`massPositionMeters=0.2`)만 남겼다(`build_defs.py`). `GraphParts_AR15.xml`을 다시 생성했다.
- 검사 추가: 파지 순서(`Held(...)` 비교), 엄지 조작의 C클램프 보너스, TDVG의 핸들링 스탯 없음과 MK18=VFG 파지 값 일치, 탄창 파지 신뢰도 항목.
- 검증: 실게임 검사 통과(setup-10). 파지 순서: 탄창 < 맥웰 < 일반 < VFG ≤ 변종 C클램프 < 양각대. `ModularWeaponBalance`의 `GraphPartStatTests` 중 "A foregrip steadies the hold"는 TDVG 부품 스탯을 보던 검사라, 부품 XML에 질량 위치만 남았는지 보는 검사로 바꿨다(파지 효과는 실게임 검사가 본다). 빌드는 되지만 실행하지 못했다. 이 테스트 프로그램은 시작할 때 Def 패치를 모두 적용하는데, 진행 중인 M14 변경(`ModularWeapons_M14_Development.xml` 삭제) 때문에 `HD_Gun_M14_Weapon` 패치 대상이 없어 멈춘다. 실게임 로그의 같은 패치 오류도 이 때문이다.
- 참고: 탄창 파지 검사에 쓰는 9mm 짧은 조립은 노리쇠와 총열 구경이 달라 사격 불가(급탄 확률 0)다. 검사는 파지 항목이 붙는지만 보므로 결과에는 영향이 없다.
- 미구현: 탄창 파지의 재장전 지연. 재장전 시간은 개인화기 재장전 경로가 따로 정해서 이번 단계에 넣지 않았다.

### Step 4. 명사수 모드 자동 지정 (바닐라)

**목적**: 그래프 총기에 명사수 모드를 주고, 사격 방식을 세팅 목적에 따라 자동으로 정한다.

**세부 구현**
- 그래프 총기 ThingDef에 `CompProperties_SharpshooterWeapon`을 붙인다. 대체 verb 없이 인스턴스 소유 방식으로 쓴다. `ExternallyOwned`와 같은 경로를 바닐라에서도 쓸 수 있게 일반화한다.
- 새 `GraphFireModeDef`(사격 방식 프로필)를 둔다. 필드는 라벨 키, 연사 수, 연사 간격, 워밍업·쿨다운·사거리·거리별 명중 계수, 정지 준비 틱, AI 태그다. 저격·더블탭·지향사격·제압 점사를 정의한다. 목적은 플레이어가 고른 후보가 있으면 그것, 없으면 1위다.
- 정지 준비가 끝나면 파지를 양각대 파지로 바꾼다(양각대가 있을 때). 움직여서 준비가 풀리면 평소 파지로 돌아간다.
- 모드가 켜져 있으면 `GraphWeaponCombatPatches`의 기존 postfix와 `GraphWeaponStats` 계수에 프로필을 곱한다. 명중 계수는 ShotReport 경로를 쓴다.
- 부품을 바꿔 목적이 달라지면 라벨과 프로필을 즉시 바꾼다. 모드가 켜진 채로 바뀌면 켜진 상태는 유지하고 연사 중 교체는 막는다. 이는 기존 쿨다운 잠금 규칙과 같다.
- 모드 해금 조건(`HD_Gene_Sharpshooter`)은 기존 규칙을 그대로 쓴다.

**완료 기준**: 실게임 검사에서 확인할 것:
- 목적별 프로필이 실제 verb 값(연사 수, 간격, 워밍업)에 반영된다.
- DMR 세팅에서 정지 준비가 동작한다.
- 부품을 교체하면 모드 라벨이 바뀐다.
- 저장·불러오기 후에도 같은 판정과 선택이 남는다.
- 제압 점사에서 양각대 유무에 따라 정지 후 정확도가 달라진다.

검사 통과 후 커밋한다.

#### Step 4 결과 (2026-12-16)

- `CompSharpshooterWeapon`(`GreatWar/CompSharpshooterWeapon.cs`)에 `ISharpshooterModeSource`를 두었다. 같은 Thing의 comp가 이것을 구현하면 대체 verb 없이 그 comp가 모드를 정한다. 정할 수 있는 것은 준비 틱, 워밍업·사거리·쿨다운 배율, 명중 배율, AI 방어 태그, 라벨·설명이다. 스탯 후행 패치는 쿨다운에 더해 워밍업·사거리 배율도 다룬다. 기존 대체 verb 무기의 동작은 같다.
- `CompGraphModularWeapon`이 `ISharpshooterModeSource`를 구현한다. 목적은 고른 후보가 있으면 그것, 없으면 1위다. 목적의 `fireMode`가 사격 방식이다.
- 새 `GraphFireModeDef`. 4종:

  | 목적 | 사격 방식 | 값 |
  |---|---|---|
  | DMR | 저격 | 1발, 워밍업 ×1.15, 쿨다운 ×1.3, 사거리 ×1.15, 명중 ×1.25, 정지 준비 120틱, 방어 AI |
  | 카빈 | 더블탭 | 2발, 간격 ×0.8, 쿨다운 ×0.9, 명중 ×0.9 |
  | 근접전 | 지향사격 | 워밍업 ×0.45, 사거리 ×0.7, 명중 ×0.95 |
  | 분대지원 | 제압 점사 | 연사 ×1.6(최소 5발), 명중 ×0.7. 양각대가 있으면 정지 준비 60틱, 명중 ×0.9, 방어 AI |

- 양각대 파지가 있으면 준비가 끝난 상태(`Braced`)에서 `ActiveGrip`이 양각대 파지가 된다. 쿨다운·명중 배율에 평소 파지와 양각대 파지 능력치의 비율을 곱한다.
- `GraphWeaponCombatPatches`의 연사 수·간격 후행 패치가 모드가 유효할 때 `ModeBurstShots`·`ModeBurstInterval`을 쓴다.
- Def: AR-15 7정의 index 1 대체 `Verb_Shoot`을 지웠다(명사수 comp는 `HD_M16FamilyBase`에서 그대로 상속). `HDG_M14GraphBase`에 명사수 comp를 붙였다.
- 검사 추가(모드 사수 `modeShooter`): MK18 더블탭, 같은 총을 짧게 다시 조립했을 때의 지향사격 전환, M16A2+A4 상부+TA51+TA11 저격(정지 준비 125틱 전후), MK18+드럼 제압 점사, 임시 양각대 파지(준비 60틱, `Braced`, `ActiveGrip`=양각대).
- 검증: 실게임 검사 통과(setup-10). 저격 검사는 처음에 정지 준비 직후 값을 읽어 실행마다 결과가 달랐다. 준비가 끝날 때까지 기다리도록 고쳤다.
- 미구현: 연사 중 목적 교체 잠금. 지금은 다음 연사부터 새 값을 쓴다. 양각대 부품이 아직 없어 양각대 경로는 임시 gripKind로만 검사한다.

### Step 5. Combat Extended 연동

**목적**: CE 환경에서도 같은 사격 방식이 쓰이게 한다.

**세부 구현**: `HelodraceCombatExtended`의 `CompProperties_SharpshooterCE` 경로에서, 그래프 총기는 `GraphFireModeDef`를 CE 사격 모드와 값으로 바꿔 쓴다. `Docs/CombatExtended_Integration.md` §15의 모드 그룹표에 그래프 총기 항목을 추가한다.

**완료 기준**: CE 런타임 검사로 목적별 CE 모드 전환을 확인한 뒤 커밋한다.

#### Step 5 결과 (2026-12-16)

CE 모듈(`Helodrace-CombatExtended`)에서 그래프 총기는 CE 사격 모드를 따로 만들지 않는다. Main의 같은 모드 comp를 쓰고, CE가 자체 스탯으로 읽는 값만 보탠다.

- `Patches/CombatExtended_HelodGraphAR15.xml`: `HDG_AR15GraphBase`에 Main 명사수 comp를 다시 넣었다. 패밀리 기반의 comp는 여전히 뺀다.
- `CESharpshooter.cs`: CE 명사수 comp를 붙이는 대상에서 그래프 총기를 뺐다. 준비 틱은 `PreparationTicks`(그래프 사격 방식 값)를 쓴다.
- 새 `CEGraphFireMode.cs`
  - `StatPart_GraphFireModeCE`: 모드가 유효하고 하부총열을 쓰지 않을 때만 동작한다. CE `BurstShotCount`를 `GraphFireModeDef.BurstShots`로 바꾸고, `ShotSpread`·`SwayFactor`를 명중 배율로 나눈다. 시작할 때 코드로 세 스탯에 붙인다.
  - 워밍업·사거리·쿨다운은 CE도 바닐라 스탯을 읽으므로 Main 후행 패치가 그대로 적용된다.
  - 모드 전환, 부품 교체, 준비 상태 변화 때 스탯 캐시와 verb의 연사 캐시(`cachedBurstShotCount`, `cachedTicksBetweenBurstShots`)를 지운다.
  - CE 제압 상태에서는 준비를 처음으로 되돌린다. CE 소유 모드와 같은 규칙이다.
- Keyed `HD_GraphFireModeCE_Burst`(영어·한국어).
- 검증: CE 모듈 빌드에서 새 코드 오류는 0이다. 단, 기존 `CEMortarSupport.cs` 오류 2개(`Projectile_WhitePhosphorusRocket` 없음, `ApplyAftermath` 인수 수)로 전체 빌드는 실패한다. 이번 작업과 무관한 Main 쪽 변경과 어긋난 것으로 보이며 손대지 않았다. CE 런타임 검사 하네스가 없어 실게임 확인도 하지 못했다.
- 알려진 한계: CE 단발 모드에서는 연사 수가 1이라 더블탭·제압 점사의 연사 수가 적용되지 않는다. 명중·간격 등 나머지 값은 적용된다.

### Step 6. 손 표시 모드 호환 (Show Me Your Hands 등)

**목적**: 손 표시 모드가 그래프 총기의 보조손을 판정된 위치에 그리게 한다.

**세부 구현**
- 별도 호환 어셈블리를 둔다. 모드가 없으면 로드하지 않는다. CE 모듈과 같은 선택적 모듈 방식이다.
- 대상 모드가 무기의 손 위치를 조회하는 지점을 실제 1.7 버전 어셈블리에서 확인한다. 그 지점에 인스턴스별 보조손 위치(캔버스 → 무기 그래픽 좌표 변환)를 돌려주는 패치를 둔다. 해당 모드의 API·필드명은 아직 확인하지 않았으므로 구현 전에 조사가 먼저다.
- 주손(피스톨 그립) 위치도 같은 방식으로 하부 리시버의 그립 점에서 준다.
- `Docs/1.7 native 경계 목록.md`에 외부 모드 계약 경계를 기록한다.

**완료 기준**: 해당 모드를 켠 런타임에서 파지 형태별 보조손 위치 스크린샷을 확인한다. 모드를 끈 상태에서도 오류가 0인지 확인한 뒤 커밋한다.

#### Step 6 결과 (2026-12-16)

- 조사: Show Me Your Hands(`Mlie.ShowMeYourHands`, 워크숍 2475965842, 1.7 지원)가 설치돼 있다. 1.7 어셈블리 메타데이터를 읽어 확인한 손 위치 경로는 다음과 같다. 폰마다 붙는 `HandDrawer : ThingComp`가 `DrawHandsOnWeapon(Pawn)`에서 무기 def의 `WhandCompProps.MainHand/SecHand`(XML, `UnityEngine.Vector3`)를 자기 private 필드 `MainHand`·`OffHand`에 복사한 뒤, `DrawHandsOnWeapon(Thing mainHandWeapon, float aimAngle, Pawn, Thing offHandWeapon, bool idle, bool aiming)`에서 그린다. 좌표는 무기 그림 중심 기준 칸 단위이고 x가 총구 방향, z가 위, y가 층이다.
- Main: `CompGraphModularWeapon.TryGetHands(out firing, out support)`. 주손은 피스톨 그립 부품 레이어 범위의 가로 중앙, 위에서 1/3 지점이다(`FiringHand`). 보조손은 현재 파지의 손 위치(`ActiveSupportHand`)다. 캔버스 점은 `GraphWeaponWorldRenderer.CanvasToLocal`로 그림 중심 기준 칸 좌표로 바꾼다.
- 호환 어셈블리 `Source/HelodraceHands`(→ `Compat/ShowMeYourHands/Assemblies/HelodraceHands.dll`). `LoadFolders.xml`의 `IfModActive="Mlie.ShowMeYourHands"`로만 불러온다. 6인자 `DrawHandsOnWeapon` 전행 패치가 그래프 총기이면 두 필드를 덮어쓴다. 주손은 총 위(y +0.1), 보조손은 총 아래(y −0.1)다. 파지가 없으면 보조손은 0이 되고, SMYH는 이를 "보조손 없음"으로 본다.
- 경계: `Docs/1.7 native 경계 목록.md` "Show Me Your Hands 손 위치"에 기록했다.
- 검사: `Start-Checks.ps1`에 `-ExtraModRoots`를 더했다. SMYH가 켜져 있으면 들고 있는 소총에서 그려진 두 손 좌표가 `TryGetHands`와 같은지 확인하고 `map-held-hands.png`를 찍는다. 꺼져 있으면 이 검사를 건너뛴다.
- 추가 조사: SMYH는 이번 프레임에 바닐라 조준 그리기를 본 무기에만 손을 그린다(`PawnRenderer_DrawEquipmentAiming.WasWeaponDrawn`, 위치는 `weaponLocations`). 그래프 소총은 자체 렌더러가 바닐라 그리기를 대신하므로 SMYH가 보지 못한다. 호환 모듈이 `GraphWeaponWorldRenderer.DrawAiming` 후행 패치에서 직접 알린다(`TrySaveWeaponLocation`, `RecordWeaponDraw`). 또 SMYH는 손 오프셋에 무기 그림 크기(`getWeaponDrawSize`)를 곱하므로, 칸 좌표를 그 크기로 나눠 넘긴다.
- 검증(실게임, SMYH 켬, `commit-04`): SMYH가 일반 그리기 경로에서 그 프레임에 손을 그렸고, 그린 두 필드가 `TryGetHands` 값과 같다(주손 −0.176, −0.015 / 보조손 0.038, 0.033 칸). 그리기 예외 0.
- 원인과 수정: 일반 그리기 경로에서 손이 안 보이던 것은 보고 패치의 정적 초기화가 실패했기 때문이다. SMYH `TrySaveWeaponLocation`은 bool을 돌려주는데 delegate를 void로 만들어, 폰을 그릴 때마다 `TypeInitializationException`이 났다. `Func<..., bool>`로 고쳤다. 커밋 전용 작업 트리 실행(`commit-03`)에서 SMYH가 그 프레임에 손을 그렸고(`LastDrawn`=현재 틱), 그리기 예외는 0이며, 스크린샷 `map-held-hands.png`에서 동쪽·서쪽(반전) 소총 모두 손잡이와 보조손 위치에 손이 그려졌다.
- 실행 방법: `Start-Checks.ps1 -RuntimeRoot <dir> -ExtraModRoots 'C:\Program Files (x86)\Steam\steamapps\workshop\content\294100\2475965842'`.
- 남은 확인: 연사 중 반동으로 총이 움직일 때 손이 따라가는지. SMYH는 반동 전 그리기 위치를 쓴다.

#### 커밋 기록 (2026-12-16)

- Step 1–6은 레일 기반 장착, 프리플로팅 규칙, 조준경·손잡이 중복 차단, M14 그래프 전환과 파일이 겹쳐 그래프 작업 전체를 한 커밋으로 묶었다. 경제·냉전·통신 등 무관한 진행 중 변경과 빌드된 `Assemblies/Helodrace.dll`은 넣지 않았다.
- 그 상태만 담은 별도 작업 트리에서 빌드하고 실게임 검사를 돌렸다(`commit-04`, SMYH 켬): 569 PASS / 26 SOFTFAIL. 남은 실패는 Step 2 결과에 적은 기존 항목이다(이 실행에서는 작업대 4개가 통과).
- 같은 검증에서 `ModularWeapon_Placement_20261018.xml`에 남아 있던 옛 트리 M14 부품 대상 패치 7개를 지웠다(대상 Def가 M14 그래프 전환으로 삭제되어 시작할 때마다 오류).
- 후속(2026-12-16): `Source/Tests/ModularWeaponBalance`를 M14 그래프 전환에 맞췄다. 옛 EBR 부품·MK14 프리셋 배치 검사와 이전 기준값의 트리 M14 항목을 지웠다. 7.62x51 탄약 검사는 그래프 M14 프레임의 탄약 목록으로 장전 가능 여부를 보고, 탄약 간 비교는 M249 트리 조립체에서 한다(듀플렉스 정밀도 차이는 절대값 0.25 대신 MATCH의 70% 미만). 그래프 프레임만 쓰는 탄(.458 SOCOM, 예광탄 등 12종)은 트리 질량 검사에서 뺐다. 프리셋·조절 개머리·소염기 개수 기준을 남은 트리 부품 수(7·3·7)로 낮췄다. 결과: 4530개 검사 통과.

## 범위 밖 (추후)

- 트리 개조 무기(`ModularWeapons_*`)에 같은 판정을 적용하는 일. 데이터 구조가 달라서 별도 설계가 필요하다.
- 앵글 손잡이, 독립 핸드스톱, 양각대·그립포드 같은 새 부품의 그림과 데이터. 판정 코드는 Step 1에서 넣으므로 부품을 추가할 때 `gripKind`와 점 데이터만 채우면 된다.

## 결정 사항 (2026-12-15)

1. 세팅 목적에 **분대지원(IAR, 제압 점사)을 넣는다**.
2. 1위와 점수 차가 작은 후보가 있으면 **플레이어가 후보 중에서 고를 수 있다**. 그 밖에는 자동 판정이다.
3. 파지는 **9가지**로 구분한다. 일반 파지 외에 양각대·탄창·핸드스톱·앵글 파지를 추가했다. 맥웰, 변종 C클램프, VFG, C클램프는 그대로다.
4. **조명·레이저가 없어도 C클램프로 판정한다**. 엄지 범위에 스위치가 있으면 엄지 조작 보너스만 추가한다.

## 남은 확인 사항

- `choiceMargin`(초안 15%)과 C클램프 길이, 엄지 범위 칸 수는 Step 1 검사에서 기본 프리셋 결과를 보며 맞춘다.
- 탄창 파지의 급탄 불량 증가는 현재 그래프 총기 고장(stoppage) 계산에 어떻게 넣을지 Step 3에서 정한다.

## 부록. 손잡이·조준기 레일 통합 장착 (2026-12-16)

### 목적

운반 손잡이, 조준기(EXPS3·Vudu·TA51 마운트), 배율기(G33)를 고정 소켓이 아닌 레일 클램프 부품으로 바꿔, 총열덮개 위쪽 레일에 조준기를 다는 세팅을 가능하게 한다.

### 구현

- `GraphPartLink.otherRails`: 기본 `type` 레일 외에 물릴 수 있는 레일 소켓 목록. `RailIndex`가 0(기본)·1+(추가)·-1(불가)을 돌려준다. 나사(`screws`) 없이 `otherRails`만 있으면 설정 오류.
- `GraphWeaponPartDef.SharesRail`: `rail_` 슬롯 부품(손잡이·조명·레일 패널)만 defName으로 키를 잡아 여러 개 달 수 있다. 조준기·배율기·운반 손잡이는 레일에 물리지만 슬롯당 하나로 남는다.
- 해법기 `Solve`는 저장된 레일만 쓰는 엄격 단계 뒤 아무 레일이나 쓰는 완화 단계를 돈다. 고른 레일은 `<노드키>@rail` 키로 `graphPartSteps`에 저장한다(기본 레일이면 저장하지 않음). 배율기는 빈 칸을 뒤쪽부터 찾는다.
- 충돌: 클램프는 같은 레일끼리만, 몸체는 같은 면(`receiver_top`과 `hg_top`은 둘 다 `top`)의 모든 레일끼리 겹침을 검사한다.
- 배율기 규칙: 앞쪽에 반사식·홀로그램 조준기가 없는 배율기는 단독 장착이 거부되고(`HDG_Conflict_MagnifierNoSight`), 조준기를 떼면 함께 빠진다. 배율기 보정·`DotMagnifier` 역할은 배율기가 조준기 뒤에 있을 때만 셈한다.
- UI: 위치 막대에 레일 전환 버튼(`HDG_Position_RailSwitch`)이 생기고, 메뉴에서 옮길 레일을 고른다. 자리가 없는 레일은 `HDG_Position_RailNoRoom`으로 비활성 표시한다.
- 정의(`build_defs.py` → `GraphParts_AR15.xml`): M4A1·M4A1 .458·M16A4 상부 리시버의 고정 조준기 소켓을 `RECEIVER_RAIL`(앞 1070,135 / 뒤 830,135, 24px 칸)로 교체했다. EXPS3·G33은 `picatinny_handguard_top`도 받는다. Vudu와 TA51은 눈 거리 때문에 리시버 전용이다.

### 결정

- 운반 손잡이는 M4 리시버 레일 4..16칸을 모두 차지한다. 손잡이를 단 채로 조준기를 달면 조준기가 총열덮개 상부 레일로 간다.
- 조준기·배율기·운반 손잡이는 총기당 하나다(슬롯 키 유지).

### 검증

- 빌드 오류 0개. `ModularWeaponBalance` 4530개 검사 통과.
- 게임 내 검사(`rail-13`): PASS 577 / SOFTFAIL 27. 기준 실행(`setup-10`)과 비교해 새 실패는 타이밍 검사 "Frames generate lazily"뿐이며, 이 검사는 이전 실행(setup-05·06·09)에서도 들쭉날쭉 실패했다. 나머지 실패는 기존 것이다.
- 새 검사: M16A4에서 운반 손잡이를 유지한 채 EXPS3·G33이 `hg_top`에 장착, 저장 후 레일 유지, `RailChoices`·`TrySetPartRail`로 리시버↔총열덮개 이동, Vudu 리시버 장착, TA51 리시버 장착 시 EXPS3·G33이 총열덮개로 이동, 배율기 단독 장착 거부.
- 창 스크린샷 `window-optic-handguard.png`: 총열덮개 상부 레일의 EXPS3·G33과 레일 전환 버튼 확인. 처음엔 촬영 직후 2프레임 만에 창을 닫아 창이 빠진 화면이 찍혔다. 촬영 뒤 20프레임을 기다리게 고쳤다.

## 부록. 레일 부품 전 레일 호환과 레일 지도 (2026-12-16)

### 목적

레일 부품을 그 부품이 물릴 수 있는 모든 레일로 옮길 수 있게 한다. 레일 조작을 한 화면에서 보고 끌어 옮길 수 있게 바꾼다.

### 구현

- **레일별 판(`railVariantOf`)**: 같은 장치를 레일마다 다르게 그린 정의를 한 묶음으로 엮는다. `GraphWeaponPartDef.RailGroup`이 묶음을 자기 판부터 돌려준다. 묶음은 다음과 같다.
  - M600: 측면 / 상부 / 하부
  - AN/PEQ-15: 상부 / 측면 / 하부 (하부 판 신규)
  - 11-rib, 6-rib 레일 패널: 측면 / 상부 / 하부
- **하부 AN/PEQ-15**: `HDG_AR15_Laser_ANPEQ15_Bottom`. 그림은 `extract_parts.py --mirrored-only`가 상부 그림을 상하 반전해 만든다(`UNDER_RAIL`). 영어 원문과 한국어 번역을 함께 넣었다.
- **설정 오류 검사**: 판끼리 계열이 다르거나, 판의 판을 가리키거나, 레일 클램프가 없으면 설정 오류로 잡는다.
- **RM33 마운트**: M14 RM33 로우 마운트가 `otherRails`로 EBR 섀시 총열덮개 상부 레일도 받는다. M14 생성기는 나사 정보가 없어 오래된 상태라 XML을 직접 고쳤다.
- **이동 API (`CompGraphModularWeapon`)**: 기존 `RailChoices`/`TrySetPartRail`을 다음으로 바꿨다.
  - `RailOptions(key)`: 링크의 레일 번호와 다른 판을 함께 모아 면 순서(상부·측면·하부), 뒤→앞으로 돌려준다. 이미 다른 자리에 달린 판은 뺀다.
  - `PlanRailMove(key, option, step?)`: 시험 해법으로 그 레일에 실제로 앉는지 확인한다.
  - `TryMoveToRail(key, option, step?)`: 같은 정의면 단계와 레일 번호만 바꾸고, 다른 판이면 부품 목록에서 정의를 바꿔 넣는다. 저장 키는 새 판의 이름으로 옮긴다.
- **레일 지도 (`GraphRailMap`)**: 소총의 레일을 면(top/side/bottom)별 행으로 묶고, 캔버스 x를 따라 늘어놓는다. 그래서 리시버 레일이 총열덮개 상부 레일 뒤에 실제처럼 놓인다. 각 부품은 클램프 칸(진하게)과 몸체 범위(옅게)로 표시한다.
- **창 UI (`Dialog_GraphModularWeapon.Position.cs`)**:
  - 표시 조건: 레일, 레일 부품, 레일 부품용 칸(조준기·배율기·운반 손잡이)을 고르면 미리보기 아래에 레일 지도가 뜬다. 툴바의 "레일 지도" 토글로 항상 띄울 수 있다.
  - 블록 클릭: 그 부품을 고른다. 마우스를 올리면 소총 위 부품이 강조된다.
  - 드래그: 레일을 따라 끌면 칸 이동, 다른 면의 레일에 놓으면 그 레일로 옮긴다. 끄는 동안 놓일 자리를 초록(자리 있음)·빨강(자리 없음) 그림자로 보여준다.
  - 빈 구간 클릭: 그 레일에 달 파츠 카탈로그를 연다(총열덮개는 레일 칸, 리시버는 조준기 칸).
  - 아래 줄: 고른 부품 이름·레일·칸, ◄ ►, 기본 위치, 레일 전환 메뉴. 방향키 이동은 그대로다.
  - 개머리판 튜브는 기존 칸 막대를 그대로 쓴다.

### 결정

- 수직 손잡이(TDVG)는 하부 레일 그림만 있어 하부 전용으로 남긴다. Vudu·TA51은 눈 거리 때문에 리시버 전용이다.
- 기존 판 이름(`_Top`, `_Side`, `_Bottom`)과 라벨은 유지한다. 창에는 레일 이름이 따로 보인다.

### 검증

- 빌드 오류 0개. `ModularWeaponBalance` 4530개 검사 통과.
- 게임 내 검사(`railui-02`): PASS 588 / SOFTFAIL 27. 실패 목록은 직전 기준(`rail-13`)과 같다.
- 새 검사:
  - 레일 묶음 4개 이상, 각 묶음의 레일 종류가 서로 다름
  - M600이 상부·측면·하부를 모두 제시
  - 하부로 옮기면 하부 판으로 바뀌어 손잡이 옆에 앉음
  - 정해 준 칸으로 상부 레일에 옮기면 그 칸을 저장
  - 이미 단 판은 다시 제시하지 않음
  - 레일 지도의 면 순서와 리시버 레일이 상부 레일 뒤에 있는지, 모든 레일 부품이 지도에 있는지
  - M14 RM33의 총열덮개 이동
  - 창에서 레일 지도가 뜨는지, 창에서 옮긴 뒤 되돌리기
- 스크린샷: `window-rail-map.png`.
- 드래그 자체는 자동 검사로 흉내 내지 않았다. 드래그와 같은 이동 경로(`MovePartToRail`)는 검사했다.

## 부록: M14 EBR 상부 레일 고정 체결, Show Me Your Hands 손 색·크기·층·장전 손 (2026-12-16)

### M14 EBR 상부 레일
- 섀시의 총열덮개 상부 레일(`picatinny_handguard_top`, 트랙 `hg_top`)을 이빨 전체(x 1306–1961) 28칸으로 늘렸다. 전에는 캔틸레버 상부 레일을 단 상태 기준으로 앞쪽 18칸만 있었다.
- 캔틸레버 상부 레일(`HDG_M14_EBR_TopRail`)은 전용 소켓(`m14_ebr_top_rail_front`, 삭제) 대신 그 레일의 뒤쪽에 나사 두 개로 체결되고, 동시에 리시버 스트리퍼 클립 도브테일(`m14_stripper_clip`)에 앉는다. 차지하는 칸은 1..9다.
- 새 링크 필드 `GraphPartLink.fixedStep`: 레일 체결 부품이 기본 칸에만 앉고 옮길 수 없게 한다(`GraphLinkState.StepBounds`). 나사가 없는 링크에 쓰면 설정 오류다.
- 캔틸레버 레일이 없으면 조준기를 섀시 상부 레일에 직접 달 수 있다.
- `ArtSource/M14Vector/build_defs.py`도 같은 구조로 맞췄다. 다만 이 생성기는 나사 체결 이전 것이라, 나사·클램프·`fixedStep`은 XML에서 직접 관리한다.

### Show Me Your Hands
- **손 색**: 헬로드는 칠해진 피부 텍스처가 물들지 않도록 피부색을 흰색으로 고정한다. 그래서 SMYH가 손을 흰색으로 그렸다. 피부 유전자 확장 `HelodSkinExtension`에 `handColor`를 더했다. 값은 각 피부 텍스처에서 뽑은 톤이다(보통 0.976/0.812/0.753, 주근깨, 태닝, 흑단). `HelodSkin.Tone(pawn)`이 유전자 톤을 돌려주고, 유전자가 없으면 보통 피부, 구울이면 회색이다. `HelodHandColorPatch`는 장갑이 없는 헬로드의 흰 손을 이 톤으로 바꾼다. 장갑·의수 색은 그대로 둔다.
- **층**: SMYH는 알린 위치 높이 ±0.0001에 손을 그린다. 그래프 소총은 부품을 층마다 0.0006씩 위로 쌓으므로 손이 총 밑에 깔렸다. 알리는 높이에 최상단 부품 높이(`TopAltitude`)를 더해, 손이 총 위에 그려진다.
- **크기**: 헬로드 손은 무엇을 들든 SMYH 크기의 0.6배다(`HelodHandSizePatch`, `GetMeshFromPawn` 후행). 손등이 바깥으로 다 보이게 핸드가드를 감싸는 파지만 보조손을 조금 더 키운다. 키우는 배율은 파지 정의의 새 필드 `GraphGripStyleDef.handScale`(기본 1)이고, C 클램프와 전방 손잡이 C 클램프는 1.2다. SMYH 손 그림은 텍스처의 가운데 1/4만 보이므로, 0.6배 손의 보이는 지름은 0.12칸(캔버스 약 307px)이다. 핸드가드 높이는 61~166px이라 이미 덮는다. 그래서 C 클램프는 최소한(1.2배)으로만 키운다. SMYH는 두 손에 같은 메시를 넘기므로, private `HandDrawer.drawOffHand(Mesh mesh, …)` 전행 패치(`GraphRifleSupportHandSizePatch`)가 보조손에만 큰 메시를 넘긴다.
- **장전 손**: 렌더러가 이번 프레임의 클립 표본을 comp에 기록한다(`RecordAnimSample`, `DrawnAnimSample`). `TryGetHands`는 클립이 재생 중이면 다음과 같이 손을 정한다.
  - 클립이 움직이는 손(`hand:left`=보조손, `hand:right`=주손)은 클립 위치를 따른다. 위치는 클립이 기울이고 올린 총 기준으로 변환한다(`GraphWeaponAnimPose.HandCanvas`).
  - 클립이 보조손을 숨긴 동안(탄창 주머니에 간 순간)은 보조손을 그리지 않는다.
  - 클립이 움직이지 않는 손은 총과 함께 움직인다(`WeaponCanvas`).

### 검증
- 빌드 오류 0개(Main, HelodraceHands). `ModularWeaponBalance` 4530개 검사 통과.
- 게임 내 검사(SMYH 켬, `hands-06`): PASS 595 / SOFTFAIL 28. 실패 목록은 직전 기준과 같고, 하나만 새로 늘었다. 손 메시 크기 검사가 0.4칸 기준이었는데 실제 너비가 0.480칸(투명 여백 포함)이었다. 기준을 0.5칸으로 고쳤고, 고친 뒤 다시 실행하지는 않았다.
- 새 검사:
  - 섀시 상부 레일 28칸, 상부 레일이 뒤쪽에 고정되고 리시버에도 앉음
  - 상부 레일 없이 조준기를 섀시 레일에 직접 체결
  - 헬로드 두 명(보통·주근깨)의 손 색이 유전자 톤과 같음
  - 알린 높이가 최상단 부품 높이(0.0111)와 같음
  - M4A1 전술 재장전 클립 중 보조손이 클립을 따르고, 숨김 중에는 빠지며, 주손이 총과 함께 올라감
- 시험 폰을 헬로드 정착민(`HD_WW_HelodColonist`)으로 바꿨다.
- 스크린샷 `map-held-hands.png`(2.2배 확대): 동쪽·서쪽 소총 모두 피부색 손이 총 위, 손잡이와 보조손 자리에 그려진다.
- 손 크기 조정 후(`hands-08`, SMYH 켬): PASS 596 / SOFTFAIL 27. 실패 목록은 기준과 같다. 헬로드 손 메시는 0.480칸(SMYH 0.800의 0.6배)이고, C 클램프 계열 `handScale`은 1.2다. `map-held-hands-cclamp.png`에서 C 클램프 MK18의 보조손이 조금 커져 핸드가드 높이를 덮는다.
