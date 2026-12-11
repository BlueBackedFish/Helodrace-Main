# 집속탄과 백린탄 메커니즘

2026-12-11 사용자 요청(아트 세션의 하위 세션): MLRS·ATACMS 집속탄두를 구현하고(불발률 2%, 불발탄은 지도에 남아 위험 요소가 됨), 백린탄을 연막 위주에서 직격·흩어진 연소·연막을 갖춘 현실적인 효과로 재작업한다. 모든 수치는 게임 값이다[game].

## 1. 집속탄

### 구조

| 부분 | 위치 | 하는 일 |
|---|---|---|
| `ClusterWarheadModel` | `Source/Helodrace/Ballistics/Core/ClusterWarheadModel.cs` | 대표 자탄 계획(반경·피해), 불발 수, 산포 지점. 게임 타입 없는 순수 계산이라 단위 시험(`Source/Tests/ClusterWarhead`)으로 검증한다. |
| `ClusterWarheadExtension` | `Source/Helodrace/ColdWar/ClusterMunitions.cs` | 탄두 정의: 실제 자탄 수, 대표 자탄 수, 패턴 반경, 자탄 하나의 반경·피해, 불발률, 불발탄 Def, 개방 거리, 모터 꺼진 스프라이트. |
| `Projectile_ClusterMunition` | 같은 파일 | 운반체. 바닐라 곡사(`flyOverhead`) 궤적으로 날아가 조준점 `dispenseDistance`칸 앞에서 열리고 대표 자탄을 쏜다. 비행 앞 20%는 모터 켜진 스프라이트, 그 뒤는 `_off`. |
| `Projectile_Submunition` | 같은 파일 | 대표 자탄. 개방 지점에서 자기 칸으로 떨어져 계획된 반경·피해로 터지고, 맡은 불발탄을 주변에 남긴다. |
| `Building_UnexplodedOrdnance` | `Source/Helodrace/ColdWar/UnexplodedOrdnance.cs` | 불발탄. 세력 없는 `Building_Trap`. |

기존 구조와의 관계: `Projectile_GuidedMissile`(재블린·TOW)의 비행 모델은 발사 지점부터 탐색기로 유도하는 대전차 미사일용이라 쓰지 않았다. ATACMS·GMLRS는 지도 밖에서 날아와 위에서 떨어지므로 81 mm·155 mm 포탄과 같은 바닐라 곡사 투사체(`flyOverhead`)를 운반체로 쓴다. 폭발은 CAS 폭탄과 같은 `GenExplosion.DoExplosion`이다. 기존 지뢰·폭발물 Thing은 없어서(`Building_TrapExplosive`를 쓰는 Def가 없음) 바닐라 `Building_Trap`의 밟기 판정(접촉 폰 목록·`SpringChance`)을 상속해 재사용했다.

### 대표 자탄 계획 (실제 자탄 수를 만들지 않는 이유와 방법)

ATACMS 한 발에 M74 950개를 Thing으로 만들면 950개의 투사체·폭발이 한꺼번에 생기고, 폭발마다 칸 단위 피해 전파가 몇 틱씩 돈다. 그래서 수십 개의 대표 자탄만 날리고, 대표 하나가 주변 자탄들의 효과를 맡는다.

- 패턴 반경 F 안에 실제 자탄 N개가 고르게 떨어지면, 한 지점을 덮는 자탄 수는 약 λ = N·r_b²/F² (r_b: 자탄 하나의 유효 반경).
- 대표 R개는 패턴을 최대 `overlapCap`(1.6)배만 덮도록 반경을 정한다: r = max(r_b, F·√(min(λ, 1.6)/R)).
- 남는 중첩은 피해로 옮긴다: 피해 = 자탄 피해 × λ/(R·r²/F²), 단 자탄 `maxDamageMultiplier`(3, M30은 2.5)개 분을 넘지 않는다. 실제 파편은 사람을 여러 번 다치게 하지 한 번에 지우지 않기 때문이다.
- 폭발은 `explosionDamageFalloff`로 가장자리에서 약해진다.

| 탄 | 실제 자탄 | 대표 | 패턴 반경 | 자탄 반경·피해 | 대표 반경 | 대표 피해 | λ |
|---|---|---|---|---|---|---|---|
| MGM-140A (ATACMS Block I) | M74 950 | 64 | 16칸 | 1.2 / 16 | 2.53 | 48 (상한 3배) | 5.3 |
| MGM-140B (Block IA) | M74 300 (자료마다 275~300, 300 채택) | 32 | 11칸 | 1.2 / 16 | 2.46 | 36 | 3.6 |
| M30 GMLRS DPICM | M85 404 | 28 | 9칸 | 1.0 / 20 | 2.15 | 50 (상한 2.5배) | 5.0 |

- M74 APAM은 강철 파편과 지르코늄 소이 고리를 가진 대인·대물 자탄이라 `Bomb` 피해에 관통 0.15, 폭발 화재 확률 0.08을 준다. M85 DPICM은 아래로 성형작약, 옆으로 파편이라 관통 0.6을 준다.
- MGM-140B는 패턴이 작고 자탄이 적다(Block IA는 GPS를 더하고 사거리를 늘리면서 자탄을 줄였다).
- M30의 실제 자탄은 M101이라는 자료도 있다. 기존 아트(`ArtSource/MLRSMunitions/README.md`)가 M85를 M26A1·M30 자탄으로 그렸으므로 M85 스프라이트를 쓰고, 운반체는 같은 GMLRS 기체인 M31A1 스프라이트를 쓴다.
- 단일 탄두 MGM-168·M31A1은 집속탄이 아니라 이번 범위에 넣지 않았다. XM135(이원화학)도 범위 밖이다. M26A1(ER-MLRS, M85 518발)은 전용 스프라이트가 없어 만들지 않았다.

성능: 가장 큰 MGM-140A가 투사체 64개·폭발 64개를 약 3초에 걸쳐 만든다(개방 거리 14칸, 자탄 속도 14 → 0.14칸/틱이라 착탄이 0~2초에 흩어진다). 155 mm 포격 몇 발 수준이고 실제 게임 검사에서 오류나 정지 없이 끝났다. 시간 측정 프로파일은 하지 않았다.

### 불발률 2%와 불발탄

- 불발은 대표가 아니라 **실제 자탄마다** 2%로 굴린다(`ClusterWarheadModel.CountDuds`). 평균 MGM-140A 19개, MGM-140B 6개, M30 8개가 남는다. 불발탄은 대표 자탄에 무작위로 나뉘어, 그 대표가 터진 곳 주변의 설 수 있고 건물이 없는 칸에 놓인다. 대표의 피해는 불발분(2%)만큼 줄이지 않았다(차이가 작다).
- 불발탄 Def: `HD_M74_Unexploded`, `HD_M85_Unexploded`(ThingDef 이름은 숫자로 끝날 수 없다). 그래픽은 자탄 스프라이트를 0.55 크기로 쓴다.
- **위험 요소** (`UnexplodedOrdnanceExtension`):
  - 밟기: 모르는 폰은 50%(몸 크기 0.3~1 비율, 작은 동물은 덜), 표시된 것을 아는 정착민은 2%.
  - 피해: 폭발 피해 60%, 화염·화상 30%, 그 밖의 피해(총탄 등) 20%로 다음 틱에 터진다. 그래서 징집한 정착민이 멀리서 쏴서 터뜨릴 수도 있다.
  - 불: 같은 칸 불 25%, 옆 칸 불 4% (120틱마다).
  - 작업: 바로 옆에서 서서 일하는 폰(이동·대기·누움 제외)이 있으면 120틱마다 2% (표시된 것을 아는 정착민은 해당 없음).
  - 막 떨어진 불발탄은 180틱 동안 피해를 받지 않는다. 자기를 떨어뜨린 대표 자탄의 폭발(여러 틱에 걸쳐 퍼짐)에 바로 터지지 않게 하기 위해서다.
  - 터지면 M74 반경 2.0·피해 22, M85 반경 1.8·피해 26·관통 0.6.
- **처리** (불발탄을 선택하면 명령 3개):
  - 표시(`HD_MarkUXO`, 직접 그린 경고 삼각형): 정착민이 경로를 피하고(경로 비용 800, 위험 표시) 밟아도 2%.
  - 해체(`HD_DisposeUXO`, 바닐라 해체 아이콘): 건설 작업. 1500틱(건설 속도로 나눔) 뒤 건설 기술 0에서 8%, 20에서 0.5%로 실수해 터진다. 성공하면 사라진다.
  - 현장 폭파(`HD_DetonateUXO`, 직접 그린 폭발 아이콘): 건설 작업. 360틱 동안 장약을 설치하고 12칸 이상 떨어진 가장 가까운 칸으로 물러나 장약이 터질 때까지(900틱) 기다린다.
  - 해체·폭파 지정도 표시로 간주한다. 아이콘 원본: `ArtSource/UXOIcons/make_icons.py`.

### 그래픽

- `Textures/Weapons/ColdWar/Projectiles/ATACMS/HD_MGM140A_proj(_off)`, `HD_MGM140B_proj(_off)`, `GMLRS/HD_M31A1_proj(_off)`: 각 `ArtSource/<폴더>/output/HD_<prefix>_proj_fde(_off).png` 복사.
- `Submunitions/HD_M74_proj`, `HD_M85_proj`: `ArtSource/M74APAM`, `M85DPICM`의 `_fde` 복사.
- drawSize: 몸통 1 m당 1.4 → ATACMS 3.98 m 5.57, GMLRS 3.96 m 5.54. 자탄 캔버스(128 px, 약 958 px/m = 0.134 m)를 같은 축척으로 그리면 0.10이 되어 기본 확대에서 몇 픽셀밖에 안 보이므로 약 3배(0.3)로 키웠다. 불발탄은 0.55로 더 키웠다(바닥에 놓인 것을 찾을 수 있어야 한다).

### 발사 경로

HIMARS·M270은 아직 없다. 디버그 동작(Helodrace 탭) `Fire MGM-140A ATACMS (cluster)`, `Fire MGM-140B ATACMS (cluster)`, `Fire M30 GMLRS (cluster)`는 클릭한 칸을 조준해 지도 반대편 가장자리에서 발사한다(`Projectile_ClusterMunition.LaunchFromMapEdge`). 런처를 붙이려면 다음이 필요하다.

- 탄약 아이템 Def(`projectileWhenLoaded`)와 제작법, 연구.
- 발사대: 지도 밖 화력 지원(CAS·박격포 지원처럼 무전 요청 → `LaunchFromMapEdge`) 또는 지도 위 HIMARS 건물/차량(포탑 Verb로 `flyOverhead` 발사). 사거리 수십~수백 km라 현실적으로는 지도 밖 지원이 맞다.
- 사격 통제: 조준 오차(CEP), 요청 지연, 재장전(포드 6발 / ATACMS 1발).
- 단일 탄두 MGM-168·M31A1 Def(일반 `Projectile_Explosive` 곡사탄이면 된다).

## 2. 백린탄 재작업

### 전과 후

| | 전 | 후 |
|---|---|---|
| 착탄 | 반경 안 칸마다 확률로 바닥 불(`Projectile_WhitePhosphorusRocket`, `WhitePhosphorusRocketExtension`) | 작열제 폭발 + 불붙은 백린 조각(펠트 웨지) 투사체를 사방으로 던짐 |
| 사람 | 연막 안에서 확률로 불이 붙음 | 조각이 날아가다 사람을 맞히면 화상 5 + 몸에 달라붙은 백린 헤디프 + 30% 확률로 옷에 불 |
| 바닥 | 바닥 불 | 떨어진 자리에서 25~55초 타는 조각: 흰 연기 보충, 불꽃·잔불, 칸 안 가연물 점화, 밟고 선 폰 화상 |
| 연막 | `HD_WhitePhosphorusSmokeGrid` + 가스 작업자가 가연물 점화·잔불 | 같은 가스(명중 계수 0.35), 작업자 없음. 점화·잔불은 조각이 맡는다 |

- 실제 백린탄은 작열제가 백린을 적신 펠트 웨지를 흩뿌리고, 웨지는 땅에서 타며 짙은 흰 연기(오산화인)를 낸다. 연막 자체가 불을 붙이는 것은 아니라서 가스의 점화 기능을 없앴다.
- `WhitePhosphorusBurstExtension`(조각 수·안쪽/바깥 반경)은 `Projectile_Explosive.Explode`와 `CompExplosive.Detonate` 앞에서 터진다. 그래서 투사체 착탄과 M15 수류탄 아이템의 유폭(불에 탐) 모두 조각을 뿌린다. 조각은 대부분 안쪽 반경과 바깥 반경 사이 고리에 떨어지고(`ClusterWarheadModel.RingPoint`), 벽이 있으면 벽면에 멈춘다(`GrenadeExplosionEffectUtility.BlockingEdificeOnLine`).

| 탄 | 조각 | 고리 | 작열제 폭발 | 연막 반경 |
|---|---|---|---|---|
| M15 수류탄 | 12 | 1~5.5 | Bomb 8, 반경 1.2 (전: 화염 22, 반경 3) | 3.0 |
| M57 81 mm | 18 | 1.5~6.5 | 기존 유지 | 4.8 |
| M10 WP 로켓 | 16 | 1.5~6 | 기존 유지 | 3.6 |
| M110 155 mm | 30 | 2~9 | 기존 유지 | 8.0 |

- 조각 투사체 `HD_WhitePhosphorusFragment`: 속도 22, 화상 5, 비행 중 흰 연기 꼬리. 곡사가 아니라 지나는 길의 사람을 맞힐 수 있다.
- 바닥 조각 `HD_WhitePhosphorusBurningFragment`: 바닐라 불 그래픽을 흰빛으로 작게(0.42), 빛 반경 1.6. 60틱마다 연기 0.22(시간이 지나며 약해짐), 칸 안 가연물 점화 12%, 바닥 불 4%, 선 폰 화상 2와 15% 확률로 달라붙음. 물로 꺼지지 않는다.
- 헤디프 `HD_WhitePhosphorusBurn`(타는 백린): 심각도는 몸에 남은 백린 양. 조각 하나 0.6, 1이 약 30초 탄다. 90틱마다 화상 1~2.5(심각도 비례), 통증 +0.15. 치료하면 긁어내고 덮어서 바로 없어진다(치료 우선순위 2).
- 정리한 것: `Projectile_WhitePhosphorusRocket`, `WhitePhosphorusRocketExtension`, `HelodGasWorker_WhitePhosphorus`(가연물 점화·잔불 생성) 삭제. 불꽃 생성 함수는 `WhitePhosphorusEmbers.SpawnDriftingFleck`으로 옮겼다(동작 동일, `EngineMigration/NativeParticleChecks`의 반사 참조도 고침). 연막 가스 설명에서 "불을 붙일 수 있다"를 지웠다(영어·한국어).
- 고친 결함: 백린 잔불 플렉 `HD_WhitePhosphorusEmber`가 담배 리팩터링(`343db47eb`)에서 지워진 `Items/Cigarette/OnHand/HD_CigaretteFire14`를 가리켜 생성될 때마다 텍스처 오류가 났다. 같은 그림을 `Textures/Effects/WhitePhosphorus/HD_WhitePhosphorusEmber.png`로 되살려 연결했다.

## 3. 검증 (2026-12-11)

- 빌드: `Helodrace.csproj` 경고 0·오류 0 (`obj/cluster-build/`, `Assemblies/Helodrace.dll`은 건드리지 않음).
- 단위 시험 `Source/Tests/ClusterWarhead`(`dotnet run -c Release`): PASS 14, `COMPLETE`. 계획 수치, 상한 아래 피해 보존, 2% 불발 평균(950발에 19.1), 원판 균일 산포, 백린 고리 낙하.
- 실제 RimWorld 1.7 검사 `Source/Tests/ClusterMunitions/Start-Checks.ps1`(`CreatorTemp\cluster-chk4`): **PASS 29 / FAIL 0, `COMPLETE`**, 검사 중 오류 로그 0, 새 Def 설정 오류 0.
  - M30을 지도 가장자리에서 쏘면 착탄 전에 열려 대표 28개를 모두 던지고, 모두 떨어져 터지며, 패턴 안 6명 중 4~5명이 다쳤다. 이 시험만 불발률 5%로 올렸을 때 불발 M85 22개(기대 약 20)가 패턴 안에 남았다.
  - MGM-140A는 대표 64개를 던지고 모두 터졌다.
  - 불발탄: 표시 전 밟기 50%·경로 비용 0, 기즈모로 표시하면 2%·경로 비용 800·위험, 폭발 피해 2회에 터짐, 막 떨어진 것은 폭발 10회에도 버팀, 건설 20 정착민의 해체 작업 성공, 현장 폭파에서 장약 설치 → 12.0칸 엄폐 중에 폭파, 모르는 정착민이 6번 가로질러 5번 터짐.
  - 백린: 조각이 사람을 맞히면 화상 + 헤디프, 400틱 뒤 심각도 감소·화상 증가, 치료하면 제거. M57 착탄 조각 18개, 120틱 뒤 바닥 조각 18개와 중심 연막 농도 91%, 조각은 중심이 아닌 고리에 떨어짐, 1분 안에 다 탐. M15 유폭도 조각 12개.
  - 첫 실행에서 찾아 고친 것: 불발탄 Def 이름이 숫자로 끝나는 설정 오류, 현장 폭파 뒤 정착민이 대피 지점에서 돌아다녀 9.4칸에서 폭파를 맞은 것(장약이 터질 때까지 대피 지점에서 기다리게 함), 위의 잔불 텍스처.
- `EngineMigration` 시험 프로젝트는 이 작업과 무관한 기존 오류 2개(`NativeCasChecks.cs`의 `HelodCasStrike.NextImpactCell` 인수 불일치)로 빌드되지 않는다. 고친 `NativeParticleChecks.cs` 줄 자체는 오류가 없다.
- 하지 않은 것: 화면 촬영·눈으로 본 확인(검사는 창 없이 돌았다), 시간 측정 프로파일, 경로 탐색기가 `Building_Trap`의 인터페이스 구현을 거치는지 확인(표시한 불발탄의 경로 비용은 `IPathFindCostProvider`를 다시 구현해 돌려주며, 시험은 인터페이스 호출로 800을 확인했지만 실제로 정착민이 돌아가는 경로는 보지 않았다).

## 4. 남은 과제

1. 발사 수단: HIMARS/M270 지도 밖 화력 지원 또는 건물, 탄약 아이템·제작·연구(위 "발사 경로").
2. MGM-168·M31A1 단일 탄두 Def, M26A1 스프라이트와 Def.
3. 불발탄 발견: 지금은 떨어지자마자 보인다. 실제로는 찾기 어려우므로 은폐·탐지(금속 탐지기, 수색 작업)를 둘지 검토.
4. 백린 조각을 맞은 폰이 물에 들어가거나 구르면 일시적으로 꺼지는 처리, 연막 흡입 피해(오산화인 자극)는 넣지 않았다.
5. 게임 화면에서 운반체 개방·자탄 낙하·백린 웨지 연기 꼬리의 모습 확인과 크기 조정.
