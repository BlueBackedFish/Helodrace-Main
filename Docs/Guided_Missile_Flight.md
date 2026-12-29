# 유도 미사일 비행 모델

2026-11-14. 설계 및 구현 기록. 대상은 헤로드 본체의 지상 유도 미사일(BGM-71A TOW, M222 Dragon)과 Lobos Arsenal의 TOW 2A, 그리고 같은 기체를 쓰는 이후 미사일이다. Combat Extended 쪽 미사일(`Projectile_TowCE`, `Projectile_M47DragonCE`)도 같은 기체 모델과 수치를 쓴다(§8). 모든 수치는 지도 단위(칸·틱)의 **[게임]** 값이다. 실제 성능을 재현하는 값이 아니다.

## 1. 바꾼 이유

- 이전 미사일은 지면 높이에서 일정 속도로 수평 이동했다. 빗나가면 수명이 끝나는 지점에서 공중 폭발하거나 정해진 목적지에서 바닥에 꽂혔다.
- 선회는 틱당 각도 상한 하나로만 제한했다. 속도·하중·지연과 무관하게 같은 각도로 꺾였다.
- 공격 방향은 항상 측면이었다. 위에서 내려꽂는 공격(다이브)과 표적 위를 지나며 아래로 쏘는 공격(오버플라이)을 표현할 수 없었다.

## 2. 구조

| 계층 | 파일 | 역할 |
|---|---|---|
| 기체·비행 (순수 수학) | `Ballistics/Core/MissileFlightModel.cs` | `MissileAirframe`, `MissileState`, `MissileFlightModel.Step/Impulse`, `MissileAttackGeometry` |
| 게임 투사체 | `Ballistics/Defs/GuidedMissile.cs` | `GuidedMissileExtension`(XML), `Projectile_GuidedMissile`(고도·충돌·신관·그리기) |
| 유도 방식 | `ColdWar/Projectile_Tow.cs`, `ColdWar/Projectile_M47Dragon.cs` | 조준점, 흔들림, 추적기 시야, 유선, 연막 |
| 유선 | `ColdWar/GuidanceWire.cs` | TOW·Dragon 공용 유선 경로·그리기·걸림 판정 |

`Projectile_GuidedMissile`는 그대로 쓰면 자체 탐색기로 의도 표적을 쫓는 발사 후 망각 미사일이 된다. 유선 유도 미사일은 조준점과 조향 방식만 덮어쓴다.

## 3. 기체 모델 [게임]

질점 비행이다. 좌표는 X 동쪽, Z 북쪽, Y는 지면 위 높이(칸)다.

- **추진**: 점화 지연 → 부스트(발사 속도에서 지속 속도까지) → 지속 연소. 연소가 끝나면 항력 `dv/dt = -k v²`로 감속한다.
- **조종면**: 유도가 요구하는 횡가속을 그대로 내지 않는다.
  - 상한은 `maxLoadG × 중력`이다.
  - 속도가 `controlSpeed`보다 낮으면 상한이 동압(속도²)에 비례해 줄어든다.
  - 실제 횡가속은 `autopilotLagTicks` 동안 1차 지연으로 따라간다.
  - 선회하면 유도항력(`inducedDrag × 횡가속² / 최대하중`)만큼 속도를 잃는다.
- **고도 유지**: 중력을 버티는 데도 같은 하중 예산을 쓴다. 느리고 급하게 꺾는 미사일은 가라앉는다.
- **명령 없음**: 유선이 끊겼거나, 추적기·탐색기 시야를 벗어났거나, 표적을 지나쳤거나, 유선이 다 풀린 경우다. 이때 조종면은 중립이고 중력만 경로를 휜다. 미사일은 관성으로 앞으로 날다가 포물선을 그리며 떨어진다. 지면에 닿으면 그 자리에서 터진다.
- **Dragon**: 조종면이 없다. `SteeringCommand`가 횡가속을 내지 않는다. 6틱마다 측면 추력기가 한 번 점화해 속도 방향을 제한된 각도(약 2.5° 또는 7°)만큼 돌린다. 이 점화는 그동안 중력에 잃은 양력도 함께 보충한다. 그래서 Dragon은 출렁이며 날고, 유선이 끊기면 점화가 멈춰 곧 가라앉는다.

## 4. 공격 프로파일 [게임]

`MissileAttackGeometry.DesiredDirection`이 원하는 진행 방향을 정한다. 그 방향으로 실제로 돌 수 있는지는 기체가 정한다.

| 프로파일 | 경로 | 표적 도달 |
|---|---|---|
| `Direct` | `cruiseHeight`로 순항하다 `terminalRange` 안에서 조준 높이로 내려간다 | 거의 수평. 측면에 맞는다 |
| `Dive` | `launchElevationDegrees`로 올라 `loftHeight`까지 상승한다. 표적이 `diveDegrees` 아래에 보일 때 급강하한다 | 내려꽂힌다. 차량 장갑에서 상면 공격(30° 이상)으로 판정된다 |
| `Overfly` | 표적 상단 + `overflyHeight`로 지나간다 | 하향 신관이 표적 위(`overflyFuzeRadius` 안)에서 작동해 탄두를 수직으로 쏜다 |

- **다이브 시작점**: 기체의 최소 선회 반경(`속도² / 최대 횡가속`)과 반응 거리(조종 지연 + 유도 반응의 절반 동안 나는 거리)를 함께 고려한다.
  - 빠르고 하중이 낮은 기체는 낮은 상승 고도에서 가파른 급강하를 만들지 못하고 얕게 들어온다.
  - 그러므로 탑어택 미사일은 느리고 선회력이 큰 기체(예: 지속 속도 0.5, `maxLoadG` 12, `loftHeight` 10)로 설정한다.
- **오버플라이 신관**: 유도 상태와 무관하게 작동한다. 표적 바로 위에서는 탐색기 시야각을 벗어나 유도가 풀리기 때문이다.
  - 작동하면 `FlightDescentDegrees`를 90°로 보고한다.
  - 직격과 차량 장갑 판정은 이 각도를 읽는다(`IProjectileFlightState`, `ProjectilePhysics.DescentDegrees`).

## 4.1 적용 무기 (2026-11-14)

| 무기 | 프로파일 | 유도 | 비고 |
|---|---|---|---|
| BGM-71A (M220) | Direct | TOW 유선 | |
| TOW 2A (M2A4, Lobos) | Direct | TOW 유선 | 탠덤 성형작약 |
| BGM-71F TOW 2B (M220·M2A4) | Overfly | TOW 유선 | 하향 탄두 두 발을 직격 하나로 처리. 차량 장갑에는 느린 무거운 제트로 근사한 [게임] 값 |
| M222 (M47 Dragon) | Direct | 측면 추력 펄스 | |
| FGM-148 (Javelin) | Dive | 자체 탐색기(발사 후 망각) | 사격 준비 시간 4.5초가 탐색기 고정 시간이다. 제작 불가. 상승 고도 15칸: 탑어택 최고 고도 150 m를 10 m당 1칸으로 환산(2026-12-01). 가까운 표적은 그 전에 급강하한다(`JavelinTopAttackScale`) |
| MGM-166D (HMMWV, Lobos) | Direct | 발사 차량 지령, 측면 추력기 연속 분사(`controlSpeed` 0) | 탄두 없이 긴 관통자로 맞는다. `ProjectilePhysics.TryKinetic`이 `Speed / PoweredSpeed`를 기준 탄속에 곱해 명중 속도로 쓴다 |

- M2A4 TOW 발사기는 범용 탄약(`genericAmmo`)을 쓰지 않는다. 장전한 탄의 `projectileWhenLoaded`가 발사할 미사일을 정한다.
- 제블린 발사기 그림(`HD_FGM148`, `HD_FGM148_CLU`)은 `.texture/FGM-148.svg`의 장착 자세 숨김 레이어(발사관 `g212`, 외곽선 `rect229`)를 켜고 끈 두 판을 같은 영역에서 내보내 +18° 돌려 만든다(`ArtSource/FGM148Javelin/compose_launcher.py`). 발사관을 떼어도 CLU 위치가 바뀌지 않는다.
- TOW 2A·2B 그림은 BGM-71A 벡터 원본(`.texture/HD_BGM71A.kra`, `HD_TOWMissile.kra`)을 고쳐 만들었다. 수정본은 `.texture/HD_BGM71F*.kra`, `HDA_TOW2A*.kra`다. TOW 2A 미사일은 프로브 자리를 내려고 본체를 82%로 줄였다. 이 수정본의 화염 페인트 레이어는 원본 크기 그대로라서, Krita에서 열면 화염 위치가 맞지 않는다. 게임 PNG는 화염도 함께 줄여서 만들었다.

## 5. 유도 방식

| 미사일 | 조준점 | 유도 상실 |
|---|---|---|
| TOW | 표적 위치 + 추적 속도 × 최대 30틱 선도. 사수 흔들림이 종말에서 줄어든다 | 유선 절단(나무·지붕 지지물), 발사기 상실, 연막(사수 시야), 추적기 시야(`maximumLaunchDeviationDegrees`) 이탈, 유선 소진(`guidanceTicks`) |
| Dragon | 거리에 따라 선도량이 커진다. 사수 사격 정확도에 따라 흔들림이 달라진다 | 유선 절단, 사수 이탈, 추적기 시야 이탈, 유선 소진 |
| 기본(탐색기) | 표적 위치 + 추적 속도 선도 | 표적이 `seekerFieldDegrees`를 벗어남 |

추가 동작:

- 표적이 미사일 뒤로 넘어가면 더 조향하지 않는다. 되돌아 꺾는 것은 어떤 조종면으로도 불가능하므로, 그 뒤로는 날다가 떨어진다.
- 연막으로 시야를 잃은 TOW는 20–40° 틀어진 뒤 명령 없이 떨어진다.
- 이전의 "발사 방향 원뿔 안으로 방향을 잘라내는" 규칙은 없앴다. 대신 추적기가 원뿔 밖의 미사일을 보지 못해 유도가 끊기는 규칙으로 바꿨다.

## 6. 충돌과 표시

- 한 틱 경로를 0.1칸 간격으로 표본화한다. 각 표본에서 다음 순서로 검사한다.
  1. 표적: 수평으로 `hitRadius` 안이거나 점유 칸 안이고, 높이가 표적 상단 이하
  2. 오버플라이 신관
  3. 장애물: 벽 높이 2.2, 부분 엄폐물은 `fillPercent × 1.5`, 나무 높이 3·확률 `fillPercent`
  4. 지면
- **표적 높이**: 기본은 def에서 추정한다. 서 있는 사람 약 0.9, 쓰러진 폰 0.35, 다칸 폰·차량 1.8이다. 통합 모드는 `Projectile_GuidedMissile.TargetHeightProviders`로 실제 높이를 줄 수 있다.
- `interceptCeiling`(기본 1.1)보다 높이 나는 미사일은 경로상의 폰이 가로막지 않는다. 바닐라 `CheckForFreeInterceptBetween`을 건너뛴다.
- **그리기**: 본체는 높이만큼 화면 위쪽으로 올려 그린다(바닐라 곡사체와 같은 관례). 지면 위치에는 그림자를 그린다. 회전은 화면상 이동 방향을 따른다.

## 7. 검증 (2026-11-14)

- `Source/Tests/BallisticsCore` `MissileFlightTests`: 무명령 낙하, 고도 유지, 하중 한계 선회율, 저속 조종력 감소, 선회 속도 손실, 조종 지연, Direct/Dive/Overfly 도달, 측면 추력 펄스. 전체 290,858 검사 통과.
- 실제 1.7 `Source/Tests/M47Dragon/Start-Checks.ps1 -Mode Trace`: 12개 시나리오 통과.
  - Dragon 실사격 정지·횡단·도주·접근·모래주머니·44칸·자동 사격: 명중 또는 지면·장애물 착탄
  - 유선 절단: 14칸 더 날아 지면에 착탄
  - 시험용 다이브: 고도 10, 51° 명중
  - 시험용 오버플라이: 표적 상단 위 통과, 90° 하향 명중
  - 시체 비피격, 생존 표적 25% 폭발 피해
- Lobos `Tools/Run-Game17Checks.ps1 -Case BradleyKits`: 56개 통과.
  - 차량 TOW 2A 명중, 연막 유도 상실
  - 시야를 잃은 TOW 5발이 모두 차량에서 7–13칸 떨어진 곳에 낙하
  - 이 검사는 차량 체력 감소 대신 착탄 지점으로 명중을 판정하도록 바꿨다. 적 차량 승무원의 25 mm 사격이 체력 감소에 섞이기 때문이다.
- 1.7 전환 패리티 검사 `native-tow`, `native-m47`(FrozenTow/FrozenM47 비교)은 비행 방식이 바뀌어 비교 대상이 없어졌으므로 제거했다.

## 8. Combat Extended (2026-11-14)

- `Helodrace-CombatExtended`의 `Projectile_WireGuidedCE`가 `Projectile_GuidedMissile`에 대응한다.
  - 같은 `GuidedMissileExtension` 기체·프로파일 수치로 `MissileFlightModel.Step`을 돌린다. 그 틱의 변위를 CE 속도로 넘긴다.
  - CE 궤적 작업자 `GuidedMissileTrajectoryWorkerCE`는 중력·항력을 더하지 않는다. 비행 시간도 끝나지 않게 매 틱 늘린다.
- 유도 계산은 바닐라와 같다: 조준점 선도, 흔들림, 추적기 시야, 표적 통과, 유선 소진, 연막 이탈 뒤 표류, Dragon 측면 추력 펄스. 유선은 `GuidanceWire`를 그대로 쓴다.
- CE가 맡는 것: 폰·엄폐물·벽·표적과의 3차원 충돌, 관통, 파편, 폭발.
  - 높이가 0이 되면 CE가 지면 착탄으로 처리한다. 유도를 잃은 미사일은 정해진 목적지가 아니라 떨어진 자리에서 터진다.
- 표적 높이는 CE의 `CollisionVertical`을 쓴다. 조준 높이는 그 범위의 55%다. CE 충돌 판정과 같은 높이를 노리기 위해서다.
- 발사 높이는 CE 사격 높이(`shotHeight`)다. 단 def의 `launchHeight`보다 낮게 잡지 않는다.
- CE는 남은 속도 비율로 관통력을 줄인다. 성형작약 관통은 미사일 속도와 무관하므로 매 틱 `initialSpeed`를 현재 속도로 맞춘다.
- 오버플라이 신관도 같은 규칙으로 작동하고, CE `Impact(표적)`로 직격한다.
- CE만 읽던 `TowProjectileExtension` 필드(`ignitionDelayTicks`, `thrustTicks`, `decelerationTicks`, `coastSpeedFactor`, `turnDegreesPerTick`)는 없앴다.
- 검증은 빌드까지다. 배포된 CE 16.7.4는 1.6 빌드다. 1.7 게임에서는 CE 어셈블리는 로드되지만 XML이 로드되지 않고 퀵테스트 맵 생성이 실패해, 실제 게임 추적은 하지 못했다.

## 공중 발사와 직선 부스트 (2026-11-20, AGM-114)

- `MissileFlightModel.Launch(airframe, 위치, 방향, 속도)`: 공중에서 쏜 미사일은 운반체 속도로 나가고(`MissileState.BoostFromSpeed`), 부스트는 그 속도에서 시작한다. 게임에서는 발사 전에 `Projectile_GuidedMissile.SetCarrierSpeed`를 부른다(MQ-1).
- `MissileAirframe.LinearBoost`(`GuidedMissileExtension.linearBoost`): 부스트 동안 모터가 항력까지 상쇄해 속도가 출발 속도에서 동력 속도까지 직선으로 오른다. 기본값은 꺼져 있어 TOW·드래곤은 바뀌지 않는다.
- `GuidedMissileExtension.motorOffTexPath`: 모터가 타지 않을 때(점화 전·연소 후) 쓰는 몸체 그림.
- 검사: `DroneFlightTests.AirLaunchedHellfireHits`. 속도가 연소 내내 오르고(100틱에 최대의 85% 미만), 연소 종료 때 최대의 95–102%가 되며, 그 뒤 줄어든다. 15–60칸, 기수 정면·50°·75°에서 모두 맞는다.

