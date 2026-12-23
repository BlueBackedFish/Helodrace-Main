# 복합탄띠·복합탄창과 개인화기 재장전

2026-12-02. 구현 기록.

## 1. 포탑 복합탄띠

플레이어가 포탑 탄띠의 탄 순서를 직접 정한다(예: HEI-T / HEI / HEI / HEI / API). 순서는 반복된다.

| 포탑 | 화기 Def | 급탄 모양(`style`) | 탄종 |
|---|---|---|---|
| M2HB | `HD_Gun_M2HB_TurretGun` | `AmmoCan` .50 탄통 + M9 링크 탄띠 | M2 Ball, M8 API, M20 API-T |
| M1917 | `HD_Gun_M1917HMG_TurretGun` | `ClothBelt` .30 탄통 + 천 탄띠 | M1 Ball, M2 Ball, M2 AP, M1 Tracer |
| M1914 11mm | `HD_Gun_M1914Hotchkiss_TurretGun` | `FeedStrip` 금속 보탄판 | 11x59mmR 보통탄, 소이탄 |
| M167 VADS | `HD_Gun_M167VADS_TurretGun` | `CannonBelt` M14A2 링크 20mm 탄띠 + 탄통 | M56 HEI, M242 HEI-T, M53 API |
| CROWS II (M2HB) | `HD_Gun_CrowsII` | `RemoteBox` 탄약 상자 + 사격 통제 화면 | .50 3종 |
| CROWS II (M240B) | `HD_Gun_CrowsII_M240B` | `RemoteBox` | 7.62x51 탄약 부품 7종 |
| CROWS II (M249) | `HD_Gun_CrowsII_M249Weapon` | `RemoteBox` | 5.56x45 탄약 부품 6종 |

- 데이터: 화기 Def의 `Helodrace.MixedBeltExtension`(`rounds`, `ammunitionParts`, `defaultSequence`, `maxSlots`, `style`). `ammunitionParts`는 트리 모딩 탄약 부품(`HD_Ammunition_*`)의 투사체·표기·낱발 텍스처·연구를 그대로 쓴다. 기본 순서에 든 탄은 연구 없이 쓸 수 있다.
- 상태: 포탑 건물의 `CompMixedBelt`가 장착 화기별 순서(CROWS는 화기를 바꿔 단다)와 탄띠 위치를 저장한다. 위치는 버스트와 저장을 넘어 이어진다. 새 순서를 넣으면 1번 칸부터 시작한다.
- 발사: `Verb_ShootMixedMagazine`(CROWS는 상속한 `Verb_Crows`)가 `CompMixedBelt.CurrentProjectile`을 쏜다. 컴포넌트가 없으면 기본 순서를 버스트마다 처음부터 쏜다.
- 탄약 소모: 포탑 연료(철, M167은 20mm 혼합탄, M1914 11mm는 11x59mmR 탄약)를 1발당 1 소모한다. 탄종별 탄약 아이템은 없다.
- 낱발 텍스처: .50은 `HD_Bullet_12799*`(`ArtSource/Ammo127` 생성기, M107과 같은 그림), 5.56·7.62는 `HD_Bullet_*`. 20mm 3종과 .30-06 4종은 이번에 `ArtSource/Ammo20`, `ArtSource/Ammo3006` 생성기로 만들었다. `texFill`은 캔버스 높이 중 탄이 차지하는 비율(.50 0.61, 20mm 0.66, .30-06 0.72, 부품 탄 0.5)로, 칸 높이에 탄을 맞추는 데 쓴다.
- .30-06 M2 AP·M1 Tracer 투사체: `Defs/GreatWar/Items/Ammunition_3006_Variants.xml`.

## 2. 편집 창

`Dialog_MixedAmmunition`. 왼쪽에 탄종 목록(텍스처, 표기, 이름, 피해·관통, 연구 잠금), 오른쪽에 급탄 모양별 그림과 칸. 탄을 고르고 칸을 누르면 들어간다. 마지막 칸 뒤에 흐리게 그린 탄 2발이 반복을 보여 준다. 다음에 나갈 칸 번호는 초록색이다. 칸 수 ±, 모두 채우기, 기본 순서, 취소, 장전.

위에서 내려다본 그림이다. 왼쪽이 총 쪽이고 1번 칸이 다음에 들어갈 탄이다. 순서는 오른쪽으로 이어져 흐린 탄 2발을 지나 열린 탄통 벽을 넘고, 탄통 안에서 1열로 계속된다(탄통 그늘로 어둡게). 링크·슬리브·천 주머니는 탄피 위에, 링크 연결판·M14A2 클립은 탄 사이 아래에 그린다. 링크·주머니 그림은 칸 폭에 늘리지 않고 제 폭(탄 길이의 절반)으로 그린다. 탄 간격은 탄 길이 대비 링크 0.25, 천 0.27, M14A2 0.29로 탄피 폭에 링크·주머니를 더한 정도다. 이름표는 간격에 따라 1~3줄로 엇갈린다. 탄 크기는 패널 높이와, 탄띠와 탄통이 나눠 쓰는 너비에 맞춘다. 창 크기는 최대 1240x800이다.

| 모양 | 그림 |
|---|---|
| `AmmoCan` | M9 링크(이중·단일 고리 띠, 아래 연결판), .50 탄통 |
| `ClothBelt` | 단색 천 탄띠, 탄을 감싼 주머니만 한 단계 밝게, 황동 시작 탭, .30 탄통 |
| `FeedStrip` | 평평한 금속 보탄판과 탄피를 잡는 갈고리 네 개, 탄통 없음. 탄 간격 0.25, 최소 12발을 그리고 흐린 탄으로 반복을 보인다 |
| `CannonBelt` | M14A2 링크(목 고리, 창이 난 몸통 슬리브, H형 구멍 스프링 클립), 20mm 탄통 |
| `RemoteBox` | 녹색 사격 통제 화면, M13/M27 링크, 스테이션 탄통 |
| `BoxMagazine` | 복열 탄창, 탄이 엇갈려 누워 있고 1번이 급탄구 |
| `PistolMagazine` | 단열 탄창 |
| `BeltBox` | 링크 탄띠, 경기관총 탄띠 상자 |

탄통은 모두 FDE(Flat Dark Earth)이고 위에서 본 열린 탄통(테두리, 비어 있는 어두운 안쪽)과 경첩 너머로 펼친 뚜껑(패널 끝에서 일부만)으로 그린다. 높이는 모두 같아 안쪽이 탄 길이의 1.06배이고, 너비만 다르다(경기관총 < .30 < .50 < CROWS < 20mm). 천 탄띠는 띠(단색, 탄통 안은 어둡게)와 탄마다 한 단계 밝은 주머니로 나눠 그린다.

탄 그림은 편집 창 전용 사본을 쓴다(`ArtSource/MixedAmmoUI/make_rounds.py`, `Textures/UI/MixedAmmo/Rounds/`). 원본마다 캔버스 배율·세로 중심(7.62는 위로 치우침)·외곽선이 달라서, 알파 경계로 잘라 256x256 캔버스 가운데에 240px 높이로 세운다(`MixedRoundOption.EditorFill`). 외곽선이 없는 탄(.50 새 생성기 그림, .30-06, 7.62, 5.56, 권총탄)은 최종 크기에서 탄 폭의 약 1/8 두께의 검은 외곽선을 더한다. 사본이 없는 탄은 원래 텍스처와 `texFill`로 그린다. 그 밖의 그림은 `ArtSource/MixedAmmoUI/make_ui.py`가 만든다(`Textures/UI/MixedAmmo/`).

배치 계산은 `Waylith.Math.Rect`/`System.Numerics.Vector2`이고, `Widgets`·`GUI`·`Text`·`UI.RotateAroundPivot`·`ContentFinder<Texture2D>`·`Command.icon` 호출에서만 게임 타입으로 바꾼다(기존 UI 경계와 같다).

## 3. 개인화기 복합탄창

탄종이 여러 개 있는 모듈 화기에서 탄창 순서를 정한다. 장전한 구경의 탄만 고를 수 있다.

- 산탄총에는 없다. 관형 탄창에 탄을 섞어 배열하는 대신 보조탄 하나를 골라 약실에 직접 넣는다(4-1절).
- 그래프 모딩(AR15 계열): 프레임의 `ammunition` 목록. 투명 탄창 창(PMAG)에 보이는 탄도 순서대로 그린다(`GraphMagazineStackUtility.AddLayers` 위치별 텍스처 오버로드).
- 트리 모딩(M249, M14, MP5 등): 장착한 탄약 부품과 같은 `ammunitionCaliber`의 탄약 부품.
- 상태: `CompPersonalMagazine`(시작 시 개인화기 Def에 주입). 소집된 정착민에게 "탄창 구성" 명령이 생긴다. 탄종이 하나뿐인 화기에는 나오지 않는다.

## 4. 개인화기 재장전(실험적)

모드 설정 "실험적 기능 → 개인화기 재장전"으로 켠다(기본 꺼짐, 재시작 불필요).

- 장탄수: 고정 화기는 `Patches/PersonalMagazines.xml`의 `PersonalMagazineExtension`(`capacity`, `reloadSeconds`), 실제 장탄수와 장전 방식에 맞춘 값. 모듈 화기는 장착한 탄창 부품(그래프 `capacity`, 트리 `magazineCapacity`).
- 조작감 재조정(`PersonalReloadBalance.cs`): 기존 쿨다운 값은 재장전을 어느 정도 포함한 수치였으므로, 재장전을 켠 동안에는 쿨다운을 볼트·레버·펌프·해머 조작 시간으로 줄이고 조준 시간(웜업)이 속도감을 맡는다.
  - 고정 화기: `PersonalMagazineExtension`의 `cycleSeconds`(조작 시간), `altCycleSeconds`(명사수 모드), `warmupFactor`(웜업 배율). 값은 화기별로 `Patches/PersonalMagazines.xml`에 있다. `cycleSeconds`를 비우면 원래 쿨다운을 쓴다.
  - 명사수 모드: 패닝·더블탭은 CE 패치처럼 후딜을 거의 두지 않는다(0.1~0.2초). 볼트·레버 스냅샷은 조작 시간만 남긴다.
  - 모듈 화기(트리): 기계적 발사 간격 하한은 그대로 두고 반동 회복 쿨다운 ×0.5, 웜업 ×1.2. 그래프 화기는 전투 스탯이 없어 해당하지 않는다.
  - 웜업 배율은 `웜업 + 0.5 × (기존 쿨다운 − 조작 시간 − 발사당 재장전 분담)`으로 잡고 0.05 단위로 반올림했다. 재장전 비중이 큰 리볼버·머스킷·신호총은 웜업을 낮춰(×0.8) 재장전 자체가 대가가 되게 했다.
- 탄약 아이템은 쓰지 않는다. 재장전은 시간만 든다. 작업(Job)이 아니라 무기의 타이머(`CompPersonalMagazine.StartReload`, `TickReload`(장비 트래커 틱에서 호출))라서 사수는 이동·다른 행동을 계속하고, 그동안 그 무기만 쏠 수 없다. 사수 머리 위에 진행 막대가 뜬다. 사수가 쓰러지거나 무기를 바꾸면 취소된다.
- 단발장전: `loadOneAtATime`인 화기(Krag-Jørgensen, M1897, M1903A4, 콜트 SAA·1860, 헨리, M1887)는 `reloadSeconds ÷ 장탄수`마다 한 발씩 채운다. 플레이어가 명령한 재장전은 장전을 시작한 뒤 새로 내린 공격 명령(`AttackStatic`)으로 이미 들어간 탄을 쏘면 중단된다. 자동 사격이나 하던 공격은 장전을 끊지 않는다. 탄이 비어 자동으로 시작한 재장전과 AI의 재장전은 가득 찰 때까지 이어진다. 모듈 화기는 해당 없음.
- 빈 탄창이면 버스트가 끝나고(`Verb.Available`), 새 버스트는 시작하지 않으며(`Verb.TryStartCastOn`) 사수가 재장전한다. AI 습격자도 같다. 막대는 `MapComponent_PersonalReload`가 그린다.
- 제외: M79, M47, Javelin, M9A1(자체 장전 체계), 화염방사기, LANCE.
- 복합탄창은 재장전을 켜면 탄창마다 1번 칸부터, 끄면 계속 이어서 반복한다. 재장전을 켠 상태에서 새 순서를 넣으면 재장전한다.

### 약실탄

`CompPersonalMagazine.Rounds`는 약실과 탄창을 합친 수다. 탄창 수는 `RoundsInMagazine`, 최대는 `MaxRounds`다.

- 약실에 탄이 있는 채로 재장전하면 그 탄이 남아 장탄수 +1이 된다. 다 쏜 뒤 재장전하면 새 탄창의 첫 발이 약실로 가서 장탄수만큼만 남는다.
- 약실에 남은 탄은 원래 탄종으로 먼저 나가고, 그다음 새 탄창의 1번 칸부터 나간다.
- 약실탄이 없는 화기(`SeparateChamber`가 거짓): 리볼버, 단발, 오픈볼트, 고정 탄창(클립), 트리 화기의 탄띠식. 그 밖의 예외는 `PersonalMagazineExtension`의 `<chamber>None</chamber>`로 적는다(M700, 네일건, M1887, M1918A2).
- 재장전 명령의 그림과 설명에는 탄창만 나온다. 약실은 무기 정보에 "탄창 n/m, 약실"로 나온다.

### 장전 시작과 취소

- 장전을 시작하면(보조탄 장전 포함) 그 무기의 조준(웜업)과 진행 중인 버스트를 끊는다(`InterruptFiring`). 총열하 유탄발사기 등 탄창을 쓰지 않는 공격의 조준은 그대로 둔다.
- 탄창·탄띠·엔블록 클립을 빼는 화기(`ReloadRemovesMagazine`)는 장전 시작 순간 탄창이 0발이 된다. 장전이 취소되면 약실탄만 남고, 약실탄이 없는 화기는 0발이 된다.
- 한 발씩 넣는 화기와 리볼버, 스트리퍼 클립으로 고정 탄창을 채우는 화기(`<clipLoaded>true</clipLoaded>`: M1903, M1941)는 남은 탄을 유지한다.
- 장전 동작 그림은 빼내는 탄창에 원래 잔탄(`RemovedMagazineRounds`)을 그린다.

### 4-1. 산탄총 보조탄

- 모딩 창의 "보조탄" 칸에서 고른다(`CompGraphModularWeapon.SecondaryAmmo`). 주 탄종과 같은 탄은 보조탄이 될 수 없다. 같은 구경의 탄이 여러 종류인 M870, M500, M1014에만 나온다.
- "보조탄 장전" 명령(`SecondaryCommand`, `StartSecondaryLoad`): 진행률 30%에서 약실의 탄을 빼내 버리고, 끝나면 보조탄 한 발이 약실에 들어간다. 관형 탄창의 탄은 그대로다. 빼낸 탄은 돌려받지 않는다.
- 다음 한 발이 보조탄이고, 그 뒤로는 탄창의 주 탄종이 이어진다. 보조탄이 약실에 든 채로 재장전하면 관형 탄창만 채운다.
- 재장전 설정을 꺼도 쓸 수 있다. AI는 쓰지 않는다. CE가 탄약을 관리하면 나오지 않는다.
- 클립은 `ChamberLoad` 종류다(`GraphAnims_ShotgunChamberLoad.xml`, `GraphAnims_M1014.xml`).

## 5. Combat Extended 호환 여지

- CE(`ceteam.combatextended`)가 켜져 있으면 `PersonalReload.ExternalAmmunitionOwner`가 참이 되어 재장전과 개인화기 복합탄창이 꺼진다. 설정 화면에는 CE가 탄약을 관리한다고 표시한다. CE verb(어셈블리 `CombatExtended`)는 탄창 추적에서 제외한다.
- 다른 통합은 `PersonalReload.ExternalAmmunitionOwners`에 함수를 더해 같은 방식으로 넘겨받을 수 있다.
- CE 어댑터는 `PersonalMagazineExtension.capacity/reloadSeconds`로 `CompAmmoUser` 장탄수·재장전 시간을 만들 수 있고, 포탑은 `MixedBeltExtension.Options`/`CompMixedBelt.SequenceFor(gunDef)`로 CE 탄약 순서를 만들 수 있다. 어댑터 쪽 연결은 아직 없다.

## 6. 검증

`Source/Tests/StageK/Start-Checks.ps1 -MixedAmmo`(실제 1.7 호스트, `MixedAmmoChecks.cs`). 2026-12-02 `.codex-staging/MixedAmmo/run-01`: **44 PASS, COMPLETE**. M2HB 기본·사용자 순서와 버스트 간 위치 유지, M167 HEI-T/HEI/HEI/HEI/API, M1917 예광·철갑 순서, CROWS 3종의 탄 목록·텍스처·연구, M1 Hartwell 8발 후 재장전 작업과 충전, 설정 끄기, M4A1 혼합 순서 발사와 투명 탄창 잔탄. 로그에 새 내용의 오류는 없다.

화면 검증: `-MixedAmmo -Visible`은 창 모드로 편집 창 7종(M2HB, M167, M1917, CROWS, M4A1, 탄띠 상자, 권총 탄창)과 소집 명령(재장전, 탄창 구성, 탄띠 구성)을 `Evidence/*.png`로 찍는다. 2026-12-02 `ui-01`에서 찾은 문제(제목 중복, 작은 탄, CROWS 이름 겹침, 드럼 번호·이름 없음과 1번 칸 위치, 명령 아이콘 크기, 탄창 밖으로 나온 탄두)를 고쳐 `ui-03`에서 **51 PASS, COMPLETE**로 다시 확인했다. 이어 위에서 내려다본 탄띠·FDE 탄통·M167 M14A2 탄띠로 바꾼 화면을 `ui-08`(51 PASS)에서, 탄 간격·외곽선·탄통 1열은 `ui-09`(51 PASS)에서 확인했다.

2026-12-23 약실탄과 산탄총 보조탄: `secondary4`에서 **129 PASS, COMPLETE**. 약실탄 +1과 남은 탄의 발사 순서, 약실탄이 없는 화기, M870·M500·M1014의 보조탄 선택·약실 비우기·장전·발사 순서·빈 총·재장전 설정 끄기·저장 왕복을 확인했다. `-Visible`로 돌린 `secondary5`에서 모딩 창의 보조탄 목록과 장전 동작 그림을 확인했다.

2026-12-23 장전 시작과 취소: `reload-cut1`(`-Visible`)에서 **158 PASS, COMPLETE**. 장전이 조준과 버스트를 끊는 것, 시작 즉시 빈 탄창, 취소 뒤 남는 탄(M4A1 약실 1발, M1·M3A1 0발, M1903·M1941·M870·콜트 SAA 유지), 새 공격 명령의 장전 중단 허용, 약실 칸이 빠진 명령 그림을 확인했다. 빼내는 탄창의 잔탄 그림은 화면으로 확인하지 않았다.

검증하지 않은 것: 마우스로 칸을 직접 누르는 조작, 복합탄창 순서의 저장·불러오기 왕복, 장기 교전에서 AI의 재장전 빈도.
