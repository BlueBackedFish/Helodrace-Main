# Combat Extended 통합 계획

2026-12-01. 계획 문서. 대상은 Helodrace-Main(인간형·공통 탄도 코어)과 Helodrace-CombatExtended(CE 어댑터 모드)다.

**Helodrace-LobosArsenal(차량·공역)은 CE 호환 범위에서 보류한다(2026-12-01).** Lobos 계획이 밀려 있어서다. §1.6과 §6은 조사 기록과 나중 작업의 출발점으로만 남기고 이번 단계에는 넣지 않는다. 보류 기간에는 Lobos와 CE를 함께 켜는 조합을 지원하지 않는다(§1.6의 이중 판정 문제가 그대로 남는다).
관련 문서: `Ballistic_Protection_System.md`(통합 방어력·탄도 설계), `CombatExtended_SharpshooterPlan.md`(무기별 명사수 모드 의도표), `Explosive_Warhead_Delivery.md`, `Guided_Missile_Flight.md`, `Drone_Flight.md`.

기준 CE: `CombatExtended-Continued/CombatExtended` **Development 브랜치 4c8898b5f (2026-11-30), modVersion 17.0, RimWorld 1.7 전용.** `1.7-Test` 브랜치는 이미 Development에 모두 병합되어 있다. 아래의 CE 파일 경로는 `Source/CombatExtended/` 기준이다.

## 0. 결론 요약

`Ballistic_Protection_System.md` §1은 "CE 활성 시 헤로드 탄도 시스템 전체를 끈다"고 적었다. 이 계획은 그 방침을 바꾼다.

- **비행·명중·일반 의복 방어·사격 모드·탄약은 CE가 소유한다.**
- **헤로드가 정의한 방어물과 탄두의 물리 판정은 헤로드 코어가 계속 계산한다.** 대상은 복합 방탄판(`BallisticLayupExtension`), 헬멧 셸, 방향성 방패, 성형작약·폭풍·파편 탄두다(차량 장갑 셸·반응장갑은 Lobos 보류). CE는 진입값(투사체 인스턴스의 3차원 속도·질량·관통력·명중 부위)을 주고, 결과(잔여 관통력·굴절·둔상)를 돌려받는다.
- 연결은 CE가 이미 가진 확장점을 쓴다. 투사체는 `BaseTrajectoryWorker`, 방어는 `ArmorUtilityCE.TryPenetrateArmor` 레이어 루프, 모드 전환은 `CompUnderBarrel` 방식이다. CE 내부를 트랜스파일러로 고치는 일은 피한다.
- 미사일·드론·로켓·CAS 투사체는 모두 `ProjectileCE` 계열 + 헤로드 비행 모델 `TrajectoryWorker`로 날고, 착탄하면 공통 `CEWarheadResolver`에서 헤로드 탄두 판정을 거친다.
- 명사수 모드는 "verb 두 개 중 PrimaryVerb 바꿔치기"를 버린다. 대신 **CE `CompUnderBarrel`과 같은 방식으로 verb 속성과 사격 모드 속성을 인스턴스 단위로 교체**한다. 조사 결과 지금 방식은 CE에서 구조적으로 맞지 않는다(§7.1).

## 1. CE Development 분석

### 1.1 방어 판정 — `CombatExtended/ArmorUtilityCE.cs`

- 진입: `Harmony_DamageWorker_AddInjury`가 `GetAfterArmorDamage(dinfo, pawn, hitPart, out deflected, out reduced, out shieldAbsorbed)`를 부른다(주 피해, 2차 피해, 연쇄 부위에서 총 4곳).
- 순서: ① `Apparel_Shield`(`ShieldDefExtension.PartIsCoveredByShield(part, crouching)`) → ② 착용 의복을 바깥층부터(`PartialStat`으로 부위별 방어값) → ③ 자연 방어 + 부위 밀도(`BodyPartSharpArmor`) → ④ 부분 관통이면 둔상을 별도 `TakeDamage`로 적용.
- 레이어 1장 판정: `private static bool TryPenetrateArmor(DamageDef def, float armorAmount, ref float penAmount, ref float dmgAmount, Thing armor = null, float partDensity = 0)`.
  - **결정론적이다:** Sharp에서 `armorAmount > penAmount`이면 굴절한다. 난수가 없다(산포 코드는 주석 처리돼 있다).
  - 피해 감쇠: `dmg *= clamp01((pen − armor) / pen)`, `pen −= armor`.
  - 장비 내구도 손상도 이 안에서 처리한다(연질/경질 구분).
- 굴절: `GetDeflectDamageInfo` 이 Sharp를 Blunt로 바꾸고, 같은 레이어를 Blunt로 한 번 더 판정한다(`i++`).
- 방패는 **방향 판정이 없다.** 덮는 부위만 보고, 오른팔은 사격 중일 때만 노출된다.
- 이 메서드는 `DamageInfo`도 투사체도 받지 않는다. 그래서 헤로드가 쓰려면 바깥에서 문맥(투사체·부위·방향)을 쌓아 둬야 한다.

### 1.2 투사체 — `Projectiles/ProjectileCE.cs`, `Projectiles/BulletCE.cs`

- 인스턴스 상태: `Vector3 velocity`(y가 수직), `mass`, `radius`, `ballisticCoefficient`, `shotSpeed`, `initialSpeed`, `RemainingSpeedPct`, `ExactPosition`(높이 포함), `equipment`, `launcher`.
- `Props`(`ProjectilePropertiesCE`): `armorPenetrationSharp`(mm RHA), `armorPenetrationBlunt`, `mass`/`diameter`/`ballisticCoefficient`(범위), `speedGain`/`fuelTicks`(로켓 모터), `pelletCount`, `secondaryDamage`, `trajectoryWorker`(Type).
- `PenetrationAmount` = 기본 관통 × 무기 배율 × (Sharp: 잔여 속도비, Blunt: 잔여 에너지비). 속도비는 `BallisticsTrajectoryWorker`일 때만 1이 아니다.
- `DamageInfo`: `Weapon`에 **총이 아니라 투사체 Def**가 들어가고, `Angle`은 수평 방위(yaw)뿐이다. 3차원 착탄 방향은 인스턴스의 `velocity`에서만 얻는다.
- `BulletCE.Impact`: `CollisionVertical(hitThing).GetCollisionBodyHeight(ExactPosition.y)`로 부위 높이를 정하고 `hitThing.TakeDamage(dinfo)`를 부른다. 이 호출 안에서 §1.1 방어 판정이 일어난다. 그래서 **`BulletCE.Impact` 스코프에 투사체 인스턴스를 걸어 두면 방어 판정 시점에 3차원 속도를 꺼낼 수 있다.** Main의 `Patch_Bullet_BallisticImpactScope`와 같은 모양이다.

### 1.3 궤적 확장점 — `Projectiles/TrajectoryWorkers/`

- `BaseTrajectoryWorker`: `MoveForward`, `PredictPositions`, `NotifyTicked`, `GuidedProjectile`, `ShotAngle`/`ShotRotation`, `CanReachPos`.
- `BallisticsTrajectoryWorker`: 항력(`AffectedByDrag`: q·면적/BC/질량), 연료 연소 가속(`speedGain`, `fuelTicks`), 중력. 기존 헤로드 CE 어댑터의 `GuidedMissileTrajectoryWorkerCE`가 이것을 상속하고 있다.
- `HomingBulletTrajectoryWorker`: CE 자체 유도 탄 예제(`ReactiveAcceleration` override).
- `ProjectileCE_Explosive`, `_Explosive_RL`, `_HeightFuse`, `_Bursting`, `_BunkerBuster`가 기성 탄두 클래스다.

### 1.4 사격·모드 — `Verbs/Verb_LaunchProjectileCE.cs`, `Verbs/Verb_ShootCE.cs`, `Comps/CompFireModes.cs`

- `VerbPropertiesCE.useEquipmentStatValues`의 **기본값은 true**다. 이때 버스트 수(`BurstShotCount`), 반동(`Recoil`), 버스트 간격(`TicksBetweenBurstShots`), 장탄은 verb가 아니라 **무기 스탯**에서 읽는다. 따라서 verb 두 개에 다른 값을 써도 같은 무기 스탯으로 덮인다.
- 산포·조준: `ShiftVecReportFor`가 무기 스탯 `ShotSpread`, `SightsEfficiency`, `SwayFactor`와 사수 스탯 `AimingAccuracy`를 읽는다.
- `CompFireModes`:
  - 첫 접근 때 `PrimaryVerb`를 `verbInt`에 **캐시**한다.
  - 그 verb의 `burstShotCount`로 사용 가능한 모드(`AutoFire`/`BurstFire`/`SingleFire`, `AimedShot`/`SuppressFire`/`Snapshot`)를 정한다.
  - 점사 수는 **공유 Def Props**의 `aimedBurstShotCount`에서 읽는다.
- **`CompUnderBarrel`(`Comps/CompAmmosetSwitcher.cs`)이 CE 공식 모드 전환 구현이다.** 전환할 때 다음을 한다.
  - `PrimaryVerb.verbProps`, `CompFireModes.props`, `CompAmmo.props`를 **인스턴스 참조째 교체**한다.
  - 양쪽 사격·조준 모드를 캐시해 두었다가 복원한다.
  - `InitAvailableFireModes()`와 `cachedTicksBetweenBurstShots = null`을 다시 계산한다.
  - `oneAmmoHolder`이면 탄창을 공유하고, `usingUnderBarrel`이면 무기 스탯 버스트 수를 건너뛴다.

### 1.5 폭발·파편·요격

- `GenExplosionCE.DoExplosion`, `ExplosionCE`(높이 포함), `CompFragments`(`FragRoutine`이 실제 `ProjectileCE` 파편을 생성한다).
- `CompArmorDurability`에 폰·기계체용 `ERAComponent`(부위별 반응장갑, `APTreshold`, 파편)가 있다. 헤로드 반응장갑(차량)과는 별개지만 개념이 겹친다.
- CIWS: `CompCIWSTarget`(외부 모드용 추상 기반: `PredictedPositions`, `CanCollideWith`), `ProjectileCE_CIWS`, `Building_CIWS_CE`. 헤로드 미사일·드론이 CE 요격 대상이 될 수 있다.

### 1.6 차량 — `Source/VehiclesCompat/VehiclesCompat/VehicleArmorPatch.cs`

- `VehicleStatHandler.ApplyDamage`에 **Prefix를 걸어 원본을 건너뛰고**(`return false`) `ApplyDamageCE`로 대체한다. CE 설정 `patchArmorDamage`가 켜져 있을 때 동작한다.
- 착탄 방향은 `dinfo.Angle`(수평)으로 차체를 가로지르는 직선을 만든다. 외부/내부 구성품을 칸 단위로 관통하고, 굴절과 파편(`SpawnFragments`)을 처리한다. 장갑 판정은 자체 `DamageArmor`다.
- **Lobos와 충돌한다.** Lobos `VehicleArmorDamagePatch`는 같은 메서드에 High 우선순위 Prefix로 장갑 셸을 판정한 뒤, VF 원본이 부르는 `VehicleComponent.ReduceDamageFromArmor`(Lobos가 패치함)에 결과를 넘긴다. 그런데 CE가 원본을 건너뛰면 Lobos 결과는 쓰이지 않고 CE가 다시 판정한다. 이중 판정이거나 Lobos 판정이 무시된다.

### 1.7 배포·빌드

- 워크숍 최신 릴리스는 v1.6.7.4.0(2026-10-15)이며 1.6 전용이다. **1.7용 CE는 Development 스냅샷 zip**(README의 development snapshot 링크, CI가 병합마다 갱신)으로만 받을 수 있다. 저장소에는 빌드된 `CombatExtended.dll`이 없다.
- 위 API는 2026-10-15 이후 바뀌지 않았다. 11-21 커밋(`add core changes from vge patch`)이 `ProjectileCE`·CIWS를 조금 건드렸으나, 연결 지점의 시그니처는 그대로다.
- 헤로드 CE 어댑터의 `CombatExtendedPath`는 현재 워크숍 1.6 DLL을 가리킨다. Development 스냅샷 경로로 바꿔야 한다. CE는 Krafs.Publicizer로 비공개 멤버를 공개 처리해 빌드한다. 헤로드 어댑터에서 private `TryPenetrateArmor` 등을 패치하려면 `AccessTools`로 이름을 지정해 접근한다.

## 2. 현재 헤로드 CE 어댑터의 상태

| 파일 | 내용 | 판정 |
|---|---|---|
| `CEModularArmor.cs` | 모듈러 방어구 등급을 CE 스탯으로 고정 배율 환산(연질 ×10, 판 ×18, 둔상 ×55), Rot4 방향 | 새 탄도 시스템과 무관. **교체** |
| `CEGuidedMissiles.cs`, `CEGuidedMissileVerb.cs` | TOW·M47을 `BallisticsTrajectoryWorker` 파생 + 헤로드 미사일 기체로 비행 | 방향은 맞다. 유선 유도 전용이라 **일반화** |
| `CESwitchbladeDrone.cs`, `CEHybridSwitchbladeProjectile.cs` | Switchblade 전용 | FPV 없음 |
| `CECasSupport.cs` | A-10 탄 defName 연결 | Lobos 공역 미연결 |
| `CEExplosionAdapter.cs` | 바닐라 `Projectile_Explosive`·`Verb_Shoot` 경로 우회 | 탄두 물리 미반영 |
| `CombatExtended_HelodModularArmorAndShields.xml` | 헤로드 방패 2종을 `CombatExtended.Apparel_Shield`로 변환 | 유지. 방향 판정만 추가(§4) |
| `CombatExtended_HelodWeapons.xml` | 명사수 무기 일부, `CompCEDoubleTapWeapon` | 명사수 재설계로 다시 작성(§7) |
| `About/About.xml` | `supportedVersions` 1.5/1.6, 의존 packageId `ceteam.combatextended` | **1.7**로 고치고, CE packageId 대소문자(`CETeam.CombatExtended`)를 확인한다 |

커버리지 공백: Javelin, Hellfire, FPV 드론, M72 LAW, Hydra 대부분, 탄두 물리 확장 전부, 명사수 무기 약 27정 중 대부분. (Lobos 전체는 보류)

## 3. 소유권 경계

| 영역 | 소유 | 연결 |
|---|---|---|
| 탄도 비행·낙하·항력 | CE | `BallisticsTrajectoryWorker`. 헤로드 소총탄은 CE `mass`·`diameter`·`ballisticCoefficient`로 표현한다(§5) |
| 명중 판정·부위 높이 | CE | 헤로드 `HitLocation` 단계는 생략 |
| 착탄 3차원 방향 | CE → 헤로드 | `ProjectileCE.velocity`. `descentDegrees` 근사를 대체 |
| 일반 의복·타 모드 방어구 | CE | `TryPenetrateArmor` 기본 경로 |
| 헤로드 방탄판·헬멧·방패 | 헤로드 코어 | `TryPenetrateArmor` 가로채기(§4) |
| 차량 장갑·ERA·내부 손상 | (보류) | Lobos CE 호환 보류. 당분간 CE `VehiclesCompat` 기본 처리 |
| 폭발·파편 | CE 실행, 값은 헤로드 탄두에서 계산 | §5.1 |
| 성형작약·탠덤 | 헤로드 코어 | |
| 사격 모드·조준·탄약 | CE | 명사수 모드는 CE 방식으로 속성 교체(§7) |

**같은 판정을 두 번 하지 않는다.** CE가 켜져 있으면 다음을 게이트로 끄거나 작동하지 않음을 확인한다.
- Main의 바닐라 경계 패치: `Bullet.Impact`, `ArmorUtility.ApplyArmor`/`GetPostArmorDamage`, `BulletFragmentation`, `ShotReport` 보정. CE 투사체는 `Bullet`이 아니라서 대부분 호출되지 않는다.
- 공유 경로 패치: `DamageWorker_AddInjury.ApplyToPawn`(Main `ModularArmorCombatAndRendering.cs`), `StatExtension.GetStatValue`(명사수·모듈러 방어구). 이 둘은 CE에서도 불리므로 반드시 확인한다.

## 4. 브리지와 인간형 복합 방탄

### 4.1 문맥 수집 (`CEImpactScope`)

- `BulletCE.Impact` Prefix/Finalizer(그리고 탄두 클래스의 `Impact`): 현재 `ProjectileCE` 인스턴스를 스레드 정적 스택에 넣는다.
- `ArmorUtilityCE.GetAfterArmorDamage` Prefix/Finalizer: `(dinfo, pawn, hitPart)`와 현재 투사체로 `HumanoidBallisticImpact`의 CE판 문맥을 연다. 연쇄 부위 호출(4곳)마다 문맥이 갈리게 스택으로 둔다.
- 투사체가 없는 경우(근접, CE 파편 이외의 피해)는 문맥을 열지 않는다. 그러면 CE 기본 판정이 된다.

### 4.2 입력 변환: `ProjectileCE` → `PenetratorState`

| 탄종 | 헤로드 입력 | 출처 |
|---|---|---|
| 운동에너지(헤로드 물리 보유) | 질량, 착탄 속도, 탄심 등급, 구경 | 투사체 Def의 헤로드 `BulletBallisticsExtension`에서 질량·구경·탄심을 쓴다. 속도는 D7에 따라 CE 실시간 관통값에서 역산한다(D7을 헤로드 기준으로 바꾸면 기준 총구속도 × CE `RemainingSpeedPct`). CE가 비행을 소유하므로 헤로드 거리 감쇠는 쓰지 않는다. CE 기본(lerped) 궤적은 감속이 없고, `BallisticsTrajectoryWorker` 궤적이면 CE 항력만큼 느려진다. 방향은 `ExactPosition − LastPos`를 CE 미터 축척(가로 5, 높이 1.75)으로 환산한 3차원 벡터 |
| 성형작약 | `ShapedChargeExtension` | CE 투사체 Def에 패치로 붙인다. 단위가 CE `armorPenetrationSharp`와 같은 mm RHA다 |
| 확장 없는 CE 탄 | 기준 탄(8 g, 7.82 mm)의 속도를 CE `PenetrationAmount`(mm RHA)에서 역산. 탄심 등급은 CE 탄종(`ammoClass`)으로 정한다: Sabot→텅스텐, AP 계열→경강, 그 외→연질 | **[게임]** 등가. 트레이스 `ExternalRound`에 출처 표시 |

### 4.3 레이어 가로채기

- `ArmorUtilityCE.TryPenetrateArmor` Prefix(private, `AccessTools`로 지정): 문맥이 열려 있고 `armor`가 `BallisticLayupExtension`을 가진 의복·삽입판·헬멧이면 헤로드 `LayerInteraction`으로 판정한다. 그런 다음 `ref penAmount`, `ref dmgAmount`와 반환값(관통 여부)을 직접 정하고 원본을 건너뛴다.
  - 정지: false를 반환한다. CE가 `GetDeflectDamageInfo`로 Blunt 전환하고 같은 레이어를 한 번 더 부른다. 그 Blunt 재진입도 가로채서, 헤로드 둔상(`traumaTransfer`) 결과를 `dmgAmount`로 준다.
  - 관통: true를 반환한다. `penAmount` = 잔여 탄의 RHA 등가, `dmgAmount` = 헤로드 상처 예산 환산.
  - 판 내구도: 헤로드 `PlateWear`(앞/뒤 독립)에만 기록한다. CE의 장비 `TakeDamage`는 건너뛴다(원본을 건너뛰므로 자동으로 그렇게 된다).
- 판 캐리어: CE는 의복 단위로 루프를 돈다. 그래서 삽입판은 캐리어 레이어 1회 안에서 헤로드가 "삽입판 → 캐리어 연질층" 순서로 함께 처리한다. Main 바닐라 어댑터와 같은 규칙이다.
- 방향: CE 착탄 벡터(`velocity`)와 `CompBodyOrientation` 연속 몸통 방위를 쓴다. Rot4는 쓰지 않는다.
- 헬멧 셸: `ExactPosition.y`와 CE 부위 높이로 `HelmetShellCoverage`를 판정한다.
- **방패:** 이미 `Apparel_Shield`로 바뀌어 CE 방패 단계에서 같은 `TryPenetrateArmor(…, shield)`를 탄다. 가로채기에서 헤로드 방향 판정을 해서, 방패면 밖에서 온 탄이면 true + 감쇠 없음으로 통과시킨다. CE에는 없던 방향성이 이렇게 생긴다.
- **판정 성격 차이:** CE는 결정론적이고 헤로드는 `limitScatter` 산포가 있다. 헤로드 레이어에서만 산포를 유지하고 트레이스에 표시한다.
- CE 스탯 표시: 정보 창과 CE AI 위협 평가를 위해, 레이업의 대표 RHA 등가를 `ArmorRating_Sharp`로 노출한다(표시 전용). 기존 `CEModularArmor.cs`의 고정 배율은 삭제한다.

### 4.4 일관성 검사

CE 탄약 Def의 `armorPenetrationSharp`와 헤로드 코어로 계산한 총구 RHA 등가값을 로드 시 비교해 허용 오차를 넘으면 경고한다. 회귀 테스트(`Source/Tests/BallisticsCore`)에 변환 케이스를 추가한다. 저작 원본은 헤로드 확장값 하나다.

## 5. 탄두·미사일·로켓·드론·CAS

### 5.1 공통 착탄 `CEWarheadResolver`

1. 직격: `WarheadDeliveryExtension` 직격 피해를 §4(인간형)로 판정한다. 차량 직격은 Lobos 보류 동안 CE 기본 처리에 맡긴다.
2. 성형작약: 헤로드 `ShapedChargeModel`(탠덤 지연, ERA 상호작용).
3. 폭풍·파편: `GenExplosionCE.DoExplosion` + `CompFragments`(실제 `ProjectileCE` 파편)로 실행한다(D1: 대상 무관하게 CE 파편만). 반경·피해·파편 수·파편 속도는 `BlastWarheadExtension`(TNT 등가, 케이스 질량, Mott 계수)에서 **Def 로드 시 미리 계산해 CE 필드에 써 넣는다**. 저작값은 헤로드에만 둔다. 파편 수가 많은 탄두는 CE 파편 투사체 수가 성능에 미치는 영향을 3단계에서 계측한다.
4. `directTargetBlastShare` 규칙 유지.

`CEExplosionAdapter.cs`의 바닐라 우회 패치는 이 리졸버로 흡수한다.

### 5.2 유도 미사일

기존 `GuidedMissileTrajectoryWorkerCE`(`BallisticsTrajectoryWorker` 파생)를 기반으로 하고, 유선 전용 `Projectile_WireGuidedCE`를 `GuidedMissileCE` + 유도 전략으로 나눈다.

| 유도 | 무기 |
|---|---|
| 유선 SACLOS | TOW, M47 (기존 이전) |
| 발사 후 망각·상부 공격 로프트 | Javelin |
| 반능동 레이저 | Hellfire (`TargetAcquisition` 연동) |
| 기타 | LANCE LRA7, ZAPER X26 — Main 정의에 맞춰 분류 |

- 모터 연소 구간: CE `speedGain`/`fuelTicks`로 충분하면 그것을 쓰고, 헤로드 `MissileFlightModel`이 필요한 탄만 워커에서 덮는다.
- 상부 공격 로프트·강하 비행은 이번 범위에서 구현한다. 차량 상면 장갑 판정은 Lobos 보류에 따라 §6 재개 때 연결한다.
- 요격: 미사일 투사체에 CE CIWS 요격 대상 지정(`CIWSVersion` 또는 `CompCIWSTarget`)을 둔다. 할지 말지는 §8 D5.

### 5.3 로켓

M72 LAW, Hydra 등은 `ProjectileCE_Explosive_RL` 또는 `ProjectileCE_Explosive` + `speedGain`/`fuelTicks` + 헤로드 탄두 확장 + `CEWarheadResolver`로 처리한다.

### 5.4 드론

- Switchblade: 기존 CE 구현을 `DroneFlightModel` 기반 `TrajectoryWorker`로 정리한다.
- FPV: 비행은 `DroneFlightModel`, 종말 착탄은 `CEWarheadResolver`. `FpvModules` 탄두를 탄두 확장으로 매핑한다.
- CE 상호작용: 드론을 `CompCIWSTarget` 파생으로 등록하면 CE CIWS·대공이 요격할 수 있다(§8 D5). 접근 시 CE 제압(`CompSuppressable`) 여부도 정한다.

### 5.5 CAS·공역

- A-10 탄은 기존 `CECasSupport.cs` + `Ammo_HelodCasCE.xml`을 유지한다.
- (보류) Lobos 공역(`Airspace/Ground/Munitions.cs`, `Airspace/Weapons/Guns.cs`, `MissileModel.cs`)의 지상 인계. 재개 시 지상 맵 경계에 "지상 착탄 생성기" 인터페이스를 두고 Helodrace-CombatExtended가 CE 활성 시 `ProjectileCE` 생성기로 교체한다. Lobos 코드에는 CE 분기를 넣지 않는다.

## 6. 차량 (Lobos / VF) — 보류

**이번 범위에서 진행하지 않는다.** 아래는 재개할 때의 출발점으로 남긴 설계다.

§1.6의 충돌을 다음 순서로 푼다.

1. **헤로드 장갑 셸이 있는 차량만** CE `VehicleArmorPatch.ApplyDamageCE`(public static)를 건너뛰게 한다. 방법은 그 메서드에 Prefix를 걸어 return false 하고, Lobos 경로로 VF 원본 `ApplyDamage` 본문을 실행시키는 것이다. 구현 전에 Harmony에서 두 Prefix(CE의 `return false`, Lobos의 High)가 실제 어떤 순서·조건으로 실행되는지 인게임으로 계측한다.
2. Lobos `VehicleArmorDamagePatch`가 §4.1 스코프의 `ProjectileCE`에서 3차원 착탄 벡터·속도·탄두 확장을 읽게 한다. CE `dinfo.Angle`은 수평뿐이라 상부 공격 판정에 부족하다.
3. 헤로드 장갑이 없는 차량(타 모드 VF 차량)은 CE `ApplyDamageCE` 그대로 둔다.
4. 헤로드 장갑 차량의 내부 관통(구성품·승무원 손상)은 Lobos `VehicleInterior`가 맡는다. 폭발 파편은 D1에 따라 CE 파편으로 들어와 2단계 경로로 장갑 셸 판정을 받는다. 관통 후 차내 스폴은 Lobos 내부 모델과 CE `SpawnFragments` 중 하나만 쓰도록 6단계에서 정한다(이중 생성 금지).
5. 의존: Helodrace-CombatExtended는 Lobos와 CE `VehiclesCompat`을 선택적으로 참조한다(별도 어셈블리 또는 런타임 타입 조회).

## 7. 명사수 모드 CE 재설계

### 7.1 지금 방식이 CE에서 깨지는 지점

| 현재 | CE Development에서 |
|---|---|
| verb 0/1 두 개를 두고 `PrimaryVerb` Postfix로 1을 고름 | `CompFireModes`는 첫 접근 때 PrimaryVerb를 **캐시**한다. 모드를 바꿔도 다른 verb의 사격 모드 목록을 계속 쓴다. `CompAmmoUser`와 장전 Job도 PrimaryVerb·`GetPrimaryVerbPropsCE`를 기준으로 한다 |
| verb 1의 버스트·반동·간격을 다르게 씀 | `useEquipmentStatValues`가 기본 true라서 **무기 스탯이 verb 값을 덮는다** |
| `altAccuracyMultiplier`(바닐라 `ShotReport`) | CE는 `ShiftVecReport`(무기 `ShotSpread`·`SightsEfficiency`·`SwayFactor`)를 쓰므로 효과가 없다 |
| `ApplyCEFireModesBurstCount`가 반사로 `aimedBurstShotCount`를 덮어씀 | **공유 Def Props를 바꾸므로 같은 Def의 모든 총에 번진다.** 버그 |
| `CompCEDoubleTapWeapon`이 Main에 있음 | Main이 CE를 알면 안 된다 |

### 7.2 설계: `CompSharpshooterCE` (CE 모드 안에 둔다)

CE `CompUnderBarrel`의 전환 절차를 그대로 따른다.

- **verb는 하나만** 둔다. 모드 진입 시 `PrimaryVerb.verbProps`를 무기별 `sharpshooterVerbProps`(`VerbPropertiesCE`)로 바꾸고, `CompFireModes.props`를 `sharpshooterFireModes`(`CompProperties_FireModes`)로 바꾼다. 둘 다 **인스턴스 참조 교체**라 다른 총에 번지지 않는다. 해제 시 Def 원본(`MemberwiseClone`)으로 복원한다.
- 진입·해제마다 다음을 한다.
  - CE 사격·조준 모드를 양쪽에 따로 캐시하고 복원한다.
  - `InitAvailableFireModes()`를 다시 부른다.
  - `cachedTicksBetweenBurstShots = null`로 캐시를 비운다.
  - 스탯 캐시(`MagazineCapacity` 등)를 지운다.
- **명사수 verb는 `useEquipmentStatValues=false`**로 둔다. 버스트 수·간격·반동이 verb 값대로 적용된다.
- **산포·조준 차이:** CE 무기 스탯에 `StatPart_SharpshooterCE`를 붙인다. 모드가 켜진 무기 인스턴스에서만 무기별 계수(`ShotSpread`, `SightsEfficiency`, `SwayFactor`, `Recoil`)를 곱한다. `altAccuracyMultiplier`/`altCooldownMultiplier`는 CE 패치에서 1로 둔다.
- **탄약:** `CompAmmoUser`는 하나를 공유한다(`oneAmmoHolder`와 같은 의미). 패닝·더블탭은 남은 장탄에서 끊긴다. 산탄총은 CE `pelletCount`로 1발만 소비한다.
- **Main 쪽 정리:**
  - `CompSharpshooterWeapon`은 모드 on/off, 준비 시계, AI 태그, 라벨만 소유한다.
  - CE 모드가 구독할 수 있게 "모드 전환 이벤트"(또는 가상 훅)를 하나 연다.
  - CE가 켜져 있으면 `PrimaryVerb`·`ShotReport` 패치는 CE 모드가 꺼 둔다.
  - `ApplyCEFireModesBurstCount`와 `CompCEDoubleTapWeapon`은 Main에서 삭제한다. 하위 호환 불필요(AGENTS.md).
  - 더블탭은 `sharpshooterFireModes`의 `aimedBurstShotCount=2` 또는 명사수 verb 버스트 2로 표현한다.
- **준비 시계:** 이동 시 초기화(현행) + CE 제압(`CompSuppressable` 제압 중·엎드림)에서도 초기화한다. 준비가 끝나기 전에는 쏘지 않는다(현행 규칙).
- **표시:** CE 조준 툴팁(`ShiftVecReport` 읽기 출력)에 "명사수 모드 · 준비 n초" 줄을 Keyed(영어 원문 + 한국어)로 추가한다.
- **AI:** `aiModeTags`로 모드를 고른 뒤 `sharpshooterFireModes.aiAimMode`로 CE AI 조준 모드를 맞춘다.
- **XML 형태:** 기존 2-verb 구조 대신 `comps/li[@Class="HelodraceCombatExtended.CompProperties_SharpshooterCE"]`에 `sharpshooterVerbProps`, `sharpshooterFireModes`, `statFactors`를 둔다. `CombatExtended_SharpshooterPlan.md`의 "verb 1 = 명사수 verb, altVerbIndex=1" 규칙은 이 설계로 대체하고, 그 문서의 무기별 의도표는 그대로 쓴다.
- **무기 범위:** 의도표를 전 무기(약 27정)로 확장하고, 미결 항목(M1903 Graylock 스냅 vs 저격 등)을 그 표에서 정한다.

## 8. 결정 사항 (2026-12-01 확정)

| ID | 질문 | 결정 |
|---|---|---|
| D1 | 폭발 파편: CE 실물 파편(`CompFragments`) vs 헤로드 가상 파편(`VirtualFragments`)·`FragmentFieldModel` | ~~CE 파편만 쓴다.~~ **2026-12-02 수정(§26.4): 가상 파편장이 있는 헤로드 탄두는 가상 파편장(CE 단위로 전달), 그 밖(표적 파편 헤로드 탄두, CE 자체 탄)은 CE 파편.** (Lobos 재개 시: 차량에 맞은 CE 파편은 §6 경로로 판정) |
| D2 | 도탄: 헤로드 `Projectile_Ricochet`를 `ProjectileCE`로 이식 vs CE 굴절(Blunt 전환)만 | CE 굴절만. 헤로드 도탄각 판정은 굴절 여부에만 반영 |
| D3 | 명사수 모드 중 CE 사격 모드 버튼 | `sharpshooterFireModes`로 허용 모드만 남기고 버튼은 유지(언더배럴과 같은 UX) |
| D4 | 헤로드 레이어 판정의 산포를 CE의 결정론 판정과 섞을지 | 헤로드 레이어만 산포 유지 |
| D5 | 헤로드 미사일·드론을 CE CIWS 요격 대상으로 둘지 | 둔다 |
| D6 | CE 활성 시 탄도 디버그 표시 | 켬(`ImpactTrace` 기록) |
| D7 | 관통 밸런스 기준: CE `armorPenetrationSharp` vs 헤로드 물리(총구속도·질량·탄심) | **당분간 CE 값.** 헤로드 물리를 가진 탄도 질량·구경·탄심 등급만 헤로드 값을 쓰고, 속도는 CE의 실시간 관통값에서 역산한다. 나중에 헤로드 기준으로 바꾸려면 `CEBallisticScope.cs`의 `CERoundConverter.PenetrationFromCE`를 false로 바꾼다. 그러면 헤로드 총구속도 × CE `RemainingSpeedPct`로 날아간다. 로드 시 `CEPenetrationConsistency`가 두 값이 1.5배 넘게 다른 탄을 정보 메시지로 나열한다. 그 목록이 재조정 작업 목록이다(2026-12-01 기준 `HD_Bullet_12799M2Ball_Proj`: CE 28 mm, 헤로드 16.9 mm) |

## 9. 단계

각 단계는 회귀 테스트 + 인게임 체크리스트(`BallisticsInGameChecks`의 CE판)로 검증하고 단계별로 커밋한다.

| 단계 | 내용 | 완료 기준 |
|---|---|---|
| 0 | 기반: Development 스냅샷으로 `CombatExtendedPath` 변경, `About.xml` 1.7·packageId, CE 활성 게이트, Main 공유 패치 이중 적용 계측 | 빌드 통과, CE on/off에서 기존 동작 불변 |
| 1 | `CEImpactScope` + 입력 변환 + 일관성 검사 | 변환 회귀 테스트 |
| 2 | `TryPenetrateArmor` 가로채기: 판·헬멧·방패 방향 | `CEModularArmor.cs` 고정 배율 제거 |
| 3 | `CEWarheadResolver`, 로켓 | LAW·Hydra·유탄 |
| 4 | 유도 미사일 일반화 | TOW·M47 이전, Javelin·Hellfire |
| 5 | 드론 | Switchblade 정리, FPV |
| 6 | (보류) 차량 | Lobos 재개 시 |
| 7 | CAS | A-10 (Main `CasSupport`). Lobos 공역 무장은 보류 |
| 8 | 명사수 `CompSharpshooterCE` + 전 무기 패치 + Main 정리 | 27정 |

의존: 0 → 1 → 2·3 → 4·5 → 7. 6(차량)은 Lobos 재개 때까지 건너뛴다. **8은 0 이후 독립**이라 2~7과 병행할 수 있다.

## 10. 검증 목록

- CE off: 헤로드 기존 탄도·명사수 동작이 바뀌지 않는다(회귀 테스트 전부 통과).
- CE on: 한 피격이 헤로드와 CE에서 두 번 감쇠되지 않는다(트레이스 + CE 피해 보고).
- 같은 탄·같은 판에서 CE 경로와 바닐라 경로가 같은 근거값을 쓴다(난수 고정 비교).
- 방패: 정면탄은 막고 후방탄은 통과한다.
- 상부 공격 미사일이 로프트·강하 궤적을 따른다. (차량 상면 판정은 Lobos 재개 시 검증)
- 명사수:
  - 같은 Def 총 두 자루의 모드·점사 수가 서로 독립이다.
  - 모드 전환 후 CE 사격 모드 목록이 갱신되고 복원된다.
  - 장탄 소비(패닝 잔탄 제한, 산탄 1발), 재장전, 징집 자동 사격이 맞다.
  - 준비 시계가 이동·제압에서 초기화된다.

## 11. 0단계 기록 (2026-12-01)

### 11.1 CE 1.7 확보

- Steam 워크숍에 CE 팀 공식 1.7 빌드는 없다. 공식 항목(2890901044)은 v1.6.7.4.0, 1.6 전용이다. "Combat Extended 1.7 (Unofficial)"(3830357850), "Combat Extended - RimWorld"(3822862833)는 제3자가 올린 비공식 재포장본이다. 신뢰 경로가 아니므로 쓰지 않는다.
- 대신 CE README의 Development 스냅샷 `CombatExtended-latest.zip`을 쓴다. Development 병합 때마다 CI가 갱신하며, 받은 날짜 2026-12-01, 26,429,721바이트, modVersion 17.0, `supportedVersions` 1.7이다. 이를 `RimWorld\Mods\CombatExtended-Dev`에 설치했다(`ModPatches/VehicleFramework/Assemblies/VehiclesCompat.dll` 포함).
- 워크숍 CE(1.6)를 구독 중이면 packageId(`CETeam.CombatExtended`)가 겹친다. 모드 목록에서 Dev 쪽을 고르거나 워크숍 구독을 해제한다.

### 11.2 Helodrace-CombatExtended

- `CombatExtendedPath` 기본값을 `$(RimWorldPath)\Mods\CombatExtended-Dev`로 바꿨다. 스냅샷 DLL로 빌드했고 오류는 0이다. 기존 소스는 API 변경 없이 그대로 컴파일된다.
- `About.xml`: `supportedVersions` 1.7, 의존 packageId `CETeam.CombatExtended`, 다운로드 경로는 스냅샷으로 바꿨다.

### 11.3 Main 공유 패치의 CE 경로 동작 (정적 분석)

CE는 `DamageWorker_AddInjury.ApplyDamageToPart`를 트랜스파일해 `ArmorUtility.GetPostArmorDamage` 호출 블록을 `ArmorUtilityCE.GetAfterArmorDamage`로 바꾼다. CE 투사체는 `Bullet`이 아니다.

| Main 패치 | CE 경로에서 | 조치 |
|---|---|---|
| `Bullet.Impact` 스코프(`HumanoidBallisticImpact`) | 호출 안 됨 | 없음. 1단계에서 `BulletCE.Impact` 스코프를 따로 만든다 |
| `ArmorUtility.GetPostArmorDamage`/`ApplyArmor`(탄도 레이어, 모듈러 방어구, 파편화 진입) | 호출 안 됨 | 없음 |
| `DamageWorker_AddInjury.FinalizeAndAddInjury`(탄체 파편화) | 호출되지만 `BulletFragmentationImpact.Current`가 비어 있어 즉시 반환 | 없음 |
| `DamageWorker_AddInjury.ApplyToPawn`(모듈러 방어구 문맥 push) | 호출됨, 부작용 없음 | 2단계에서 `CEModularArmor.cs` 교체 시 함께 정리 |
| `StatExtension.GetStatValue`(모듈러 방어구 스탯 변환) | 호출됨. 폰 스탯만 바꾸고, CE 방어 판정은 의복 스탯(`PartialStat`)을 읽으므로 겹치지 않음 | 없음 |
| `StatExtension.GetStatValue`(명사수 `RangedWeapon_Cooldown` × `altCooldownMultiplier`) | **호출됨.** CE verb도 바닐라 쿨다운 계산을 쓰므로 CE 패치에서 1로 덮지 않은 무기는 배율이 그대로 적용됨 | 8단계에서 CE 활성 시 끔(§7.2) |
| `VerbTracker`/`CompEquippable.PrimaryVerb`(명사수 verb 교체) | 호출됨. §7.1의 `CompFireModes` 캐시 문제 | 8단계 |
| `ShotReport` 보정 | CE 사격은 `ShiftVecReport`를 써서 판정에 영향 없음 | 8단계에서 표시 정리 |

결론: 0단계 시점에 CE on 상태에서 방어 판정이 두 번 적용되는 경로는 없다. 남은 이중 적용은 명사수 쿨다운 배율 하나이며, 8단계에서 처리한다.

### 11.4 인게임 확인과 로드 오류 정리

- 2026-12-01 사용자 확인: 실행과 지도 생성 정상. 로드 오류는 Helodrace-CombatExtended 쪽만 정리했다(커밋 0d63d45).
  - 바뀐 Main def 이름 반영: M14, MP5 모듈러 총기, W48 핵포탄.
  - MP5 `statBases` 패치 위치를 부모 `HD_MP5FamilyBase`로 옮김.
  - CE 포탑으로 바뀌는 박격포·곡사포에서 `CompLongRangeFire` 제거. 이 comp는 `Building_TurretGun`을 요구한다.
  - CAS 파편 운반체에 그래픽을 넣고 이름을 `HD_CAS_CE_*_Carrier`로 바꿈.
- **AR-15 계열은 CE 모듈러 패치에서 뺐다.** M16A1–A4와 M4A1은 그래프 모듈러 방식으로 옮겨 가면서 M203A2 하부총열 verb가 붙었다. 기존 CE 패치처럼 verb 목록을 통째로 바꾸면 하부총열이 사라진다. CE `CompUnderBarrel`에 맞춘 별도 설계가 필요하다(후속 작업).
- 남긴 오류:
  - CE 자체 def의 `description has trailing whitespace`.
  - 이름이 숫자로 끝나는 def(`Ammo_HDM855A1`, `Bullet_HDM855A1`, Main `HD_Apparel_ANPRC163`, Lobos `HDA_C17`). Main 데이터가 이 이름을 참조하므로 저장소를 걸친 이름 변경이 필요하다.
  - Lobos `HDA_M8_M35`(보류 범위).

## 12. 1단계 기록 (2026-12-01)

- Main(6cbfaca0d)
  - `KineticBulletModel.EquivalentThickness`/`SpeedForThickness`를 추가했다. V50 관계의 역함수로 RHA 등가 관통을 계산한다. 회귀 테스트에 왕복 검사를 넣었고, BallisticsCore 테스트는 전부 통과했다.
  - `HumanoidBallisticImpact.BeginExternal`을 추가했다. Bullet 없이 월드 속도 벡터(방위 + 강하각)로 스코프를 연다. 외부 스코프는 바닐라 도탄 투사체를 만들지 않는다(D2).
  - `descentDegrees`를 몸 좌표 변환과 디버그 표시에 반영했다. 바닐라 탄은 0이라 동작이 바뀌지 않는다.
  - Main csproj에 `InternalsVisibleTo HelodraceCombatExtended`를 넣었다. Main 코드에는 CE 이름이 들어가지 않는다.
- Helodrace-CombatExtended(96e7f38, `CEBallisticScope.cs`)
  - `BulletCE.Impact`에서 투사체 스택에 넣는다.
  - `ArmorUtilityCE.GetAfterArmorDamage`에서, 같은 투사체의 Sharp 피해면 `BeginExternal`로 스코프를 열고 끝에서 `Finish`한다.
  - 변환은 §4.2(수정본)를 따른다.
  - 로드 시 일관성 검사가 헤로드 물리와 CE `armorPenetrationSharp`가 1.5배 넘게 다른 탄을 경고한다.
- 일관성 차이: `HD_Bullet_12799M2Ball_Proj`(12.7 mm M2 볼). CE 패치값은 28 mm RHA이고, 헤로드 물리(42.9 g, 887 m/s, 연강 탄심)는 16.9 mm RHA다. D7에 따라 CE 값을 쓰고, 경고 대신 정보 메시지로 남긴다.
- 1단계는 판정을 바꾸지 않는다. 스코프에 탄 정보만 실어 둔 상태이고, 레이어 판정은 2단계에서 연결한다. 트레이스는 레이어를 만난 피격만 기록하므로 아직 디버그 표시에 나오지 않는다.

## 13. 단계별 세션 진행 규칙 (2026-12-01)

단계마다 별도 세션에서 진행하고, 이 계획 세션이 순서와 통합을 맡는다.

- 순서: 1차 2단계(인간형 복합 방탄)와 8단계(명사수)를 병행 → 2단계가 끝나면 3단계(탄두·로켓) → 3단계가 끝나면 4단계(유도 미사일)와 5단계(드론)를 병행 → 7단계(CAS). 6단계(차량)는 Lobos 보류.
- 세션들은 같은 체크아웃(Helodrace-Main, Helodrace-CombatExtended)의 `main`에서 작업한다(AGENTS.md).
  - 각 세션은 자기 단계의 파일만 고치고, `git add`에 경로를 지정해 커밋한다.
  - 빌드 산출물(`Assemblies/*.dll`, `*.pdb`)은 커밋하지 않는다. 계획 세션이 묶음이 끝날 때마다 다시 빌드해 커밋한다.
  - 다른 세션이 고치는 중인 파일 때문에 빌드가 잠깐 깨질 수 있다. 그때는 자기 변경이 원인이 아님을 확인하고 다시 빌드한다.
- 작업 트리에 있는 사용자 파일(ArtSource, outputs, 흑요석 노트 등)은 건드리지 않는다.
- 각 세션은 끝날 때 이 문서에 자기 단계 기록 절(§14 이후, 단계 번호 순)을 추가한다.

## 14. 2단계 기록 (2026-12-01)

- Main(42ce3a27c)
  - 코어(`KineticBulletModel`, `BallisticGeometry`)에 순수 함수 세 개를 추가했다.
    - `LayupLimitVelocity`/`LayupEquivalentThickness`: 산포 없이 수직 입사로 레이업 전체를 관통하는 최저 속도(층마다 V50, Lambert-Jonas 잔속, 세라믹 침식·버섯화 반영)와, 그 한계와 같은 RHA 두께.
    - `BodyHitGeometry.SampleAtHeight`: 높이를 아는 착탄점. 그 높이의 수평 단면에서 탄이 오는 쪽 호에 균등하게 둔다. 그 높이가 탄이 오는 쪽에 없으면(급강하 탄이 턱 쪽을 맞는 경우) 기존 `Sample`로 돌아간다.
    - `ArrivesWithinFrontalArc`: 지지자 좌표 이동 방향이 정면 호 안에서 왔는지. 수직 낙하 탄은 방위가 없어 방패면을 만나지 않는다.
  - `HumanoidBallisticImpact`
    - 바닐라 어댑터의 "레이업 의복" 블록(헬멧 셸 덮개 판정, 금속면 도탄, 흡수 에너지 마모)을 `ResolveApparelLayup`으로 뽑아 바닐라와 CE가 같이 쓴다. 바닐라 동작은 그대로다.
    - `knownHeadHeight`: 값이 있으면 머리 착탄점을 `SampleAtHeight`로 정한다. 바닐라 탄은 NaN이라 동작이 바뀌지 않는다.
    - `ResolveInstalledParts(…, physicalPartsOnly)`: CE에서는 레이업 없는 부품(구형 판 정의, 무릎 보호대)을 건너뛴다. 바닐라 등급은 CE 단위가 없어서다.
  - `CompDirectionalBallisticShield.ResolveExternalHit`: 외부 방어 루프용 방패 판정이다. 몸통 연속 방위(`CompBodyOrientation`) 기준 `LocalTravel`로 정면 호를 판정한다(Rot4 아님). 정면이면 바닐라 경로와 같은 레이업·관측창·내구 규칙을 쓴다. 내구 계산은 `DurabilityFactor`로 묶었다.
- Helodrace-CombatExtended(7be99f2)
  - `CEBallisticScope.cs`
    - `GetAfterArmorDamage` 스코프가 `hitPart`를 넣는다. 머리면 `ExactPosition.y`를 CE Top 영역(`MiddleHeight`~`Max`)에 대응시켜 `knownHeadHeight`를 준다 **[게임]**.
    - `CEArmorLayers` + `TryPenetrateArmor` Prefix(`AccessTools`, Priority.First)를 추가했다. 1단계 스코프가 열렸고 `armor`가 이 폰의 헤로드 레이어(방패, 모듈러 캐리어, 레이업 의복)일 때만 원본을 건너뛰고 직접 정한다.
      - 정지: false. CE 원래 규칙대로 Sharp 값을 그대로 둔다. 바로 다음의 Blunt 재진입(의복은 같은 `armor`, 방패는 `armor` null)에 헤로드 둔상을 `dmgAmount`로 준다. 방패에서 둔상이 0이면 false(흡수), 아니면 true(CE가 팔에 적용)다.
      - 관통: true. `penAmount`는 잔여 탄의 `EquivalentThickness`(`HD_Armor_RHA`, mm), `dmgAmount`는 헤로드 상처 예산이다.
      - 캐리어는 "삽입판 → 캐리어 자체 레이업" 순서로 한 번에 처리한다. 자체 레이업이 없는 캐리어는 남은 탄으로 CE가 캐리어 자체 등급을 판정한다. 이때 표시용 판 등급은 `armorAmount`에서 뺀다.
      - 헤로드 레이어 앞의 CE 레이어(다른 모드 방어구)가 `penAmount`를 깎았으면, 헤로드 탄을 그 RHA 등가 속도로 늦춘 뒤 판정한다(`CESync` 트레이스).
      - CE 장비 내구도(`TryDamageArmor`)는 이 레이어들에 적용되지 않는다. 헤로드 `PlateWear`·균열 격자·관측창 균열·레이업 의복 흡수 에너지 마모·방패 내구 규칙이 대신 적용된다.
      - 트레이스(D6): CE 레이어도 `CEArmor`(방어값·관통값·피해), 둔상 재진입은 `CETrauma`로 남긴다. 헤로드 레이어를 하나라도 만난 피격은 `Finish`에서 디버그 표시와 `RecentTraces`에 기록된다.
  - `CEModularArmor.cs`
    - 고정 배율(연질 ×10, 판 ×18, 둔상 ×55)과 Rot4 방향, `PartialStat` Postfix, 문맥 스택을 삭제했다.
    - 대신 `StatPart_ModularLayupRhaCE`를 넣었다. 캐리어 `ArmorRating_Sharp`에 장착 부품 중 가장 강한 레이업의 RHA 등가를 더한다. 기준은 연질 8 g·7.82 mm 탄이다. 정보 창, 장비 탭, AI가 이 값을 본다.
    - 방패 바닐라 확률 판정 차단 패치는 유지했다.
    - Keyed: `HD_CE_ModularLayupRating`(영어·한국어).
- 표시 등급(연질 기준탄, mm RHA): SAPI 13.4, ESAPI 19.0, RAMPART4800 21.2, ShieldRF3 29.9, HelmetHG2 2.2, SoftHG2 1.8, VisorHG2 1.8, ShieldHG2 1.6, SoftHG1 1.3, HelmetM1 0.6.
- 회귀 테스트: `CombatExtendedBridgeTests`(레이업 한계, 단층 V50, 제곱합, RHA 자기 등가, 세라믹 면, 산포 없는 `ResolveLayup`와 일치, 높이 고정 착탄, 방패 정면 호)와 출고 데이터 등급 순서 검사를 추가했다. BallisticsCore 374,103개 검사 통과. Main·Helodrace-CombatExtended 빌드 오류 0. CE 스냅샷 DLL의 `TryPenetrateArmor`/`GetDeflectDamageInfo`/`GetAfterArmorDamage` 시그니처를 메타데이터로 확인했다.
- 인게임 미확인(다음 확인 목록):
  - 판 정지 시 둔상 피해, 관통 시 잔여 관통값이 CE 피해 보고와 맞는지.
  - 방패 정면탄 정지·후방탄 통과, 방패 둔상이 팔로 가는지.
  - 헬멧 머리 높이 대응과 얼굴 미덮개.
  - 정보 창의 캐리어 등급 표시. 스탯 캐시 때문에 판 교체 직후 표시가 늦을 수 있다.
  - 디버그 표시에 CE 피격이 나오는지.
- 남은 문제·결정 필요:
  - **결정(2026-12-01, §3 "같은 판정을 두 번 하지 않는다"):** CE의 루프 뒤 "부분 관통 둔상"(`dinfo.Amount > dmgAmount`이면 별도 Blunt `TakeDamage`)은 CE가 판정한 레이어와 자연 방어가 줄인 몫에만 준다. 헤로드 레이어가 줄인 몫(관통 시 상처 계수, 둔상 없음)은 뺀다. 구현: 스코프가 헤로드 레이어의 감쇠량(피해·mm RHA)을 쌓고, `GetDeflectDamageInfo(partialPen)` Prefix가 그 호출 동안만 잔여값에 더해 넘긴 뒤 Postfix에서 되돌린다(`KineticBulletModel.ExcludeRemovedShare`, 회귀 검사 포함). 트레이스 `CEPartialBlunt`. 헤로드 몫만 있으면 CE는 피해 0의 Blunt `TakeDamage`를 부른다(인게임 미확인).
  - 표시 등급은 헤로드 스코프 밖의 피격(근접 등)에서는 CE가 실제 방어값으로 쓴다. 방향 구분이 없다.
  - 헤로드 레이어가 막은 뒤 안쪽 레이어의 Blunt 판정은 CE 원본이 한다(바닐라 어댑터와 같은 규칙). 따라서 안쪽 헤로드 의복이 그 Blunt에 CE 내구 손상을 받을 수 있다.
  - Main `Patch_DamageWorker_AddInjury_ModularArmorContext`(§11.3)는 CE에서 부작용이 없어 그대로 두었다.

## 15. 8단계 기록 (2026-12-01)

명사수 모드를 CE `CompUnderBarrel` 방식으로 옮겼다(§7.2, D3).

### 15.1 Main 정리

- `CompSharpshooterWeapon.cs`에서 `CompCEDoubleTapWeapon`·`CompProperties_CEDoubleTapWeapon`과 `ApplyCEFireModesBurstCount`를 지웠다. 공유 Def Props를 바꾸던 버그가 함께 사라졌다. Main 코드에는 CE 이름이 남지 않는다.
- 중립 훅 두 개를 열었다.
  - `CompSharpshooterWeapon.ModeChanged`(정적 이벤트): 선택 전환, AI 해제, 장착·해제 때 발생한다. 여러 번 와도 되도록 받는 쪽이 상태를 다시 읽는다.
  - `CompProperties_SharpshooterWeapon.ExternallyOwned`: 외부 모드가 켜면 `AltVerb`가 null이 되고, `PrimaryVerb` 교체·`ShotReport` 보정·`RangedWeapon_Cooldown` 배율이 이 무기에서 빠진다. `HasAlternateMode`가 전환 가능 여부와 AI 모드 선택(`TacticalFieldModes`)의 기준이 된다.
- §11.3의 쿨다운 배율 이중 적용은 이 게이트로 끝났다. CE 패치의 `altCooldownMultiplier` 덮어쓰기도 모두 지웠다.

### 15.2 `CESharpshooter.cs` (Helodrace-CombatExtended)

- `CompProperties_SharpshooterCE`: `sharpshooterVerbProps`(`VerbPropertiesCE`), `sharpshooterFireModes`(`CompProperties_FireModes`), `statFactors`. 명사수 verb의 `useEquipmentStatValues`는 코드에서도 false로 고정한다. 설정 검사는 Main comp·`CompProperties_FireModes`·원거리 verb 1개를 요구한다.
- `CompSharpshooterCE`
  - Main의 `altModeActive && CanUseSharpshooterMode`를 따라간다. `ModeChanged`와 60틱 간격 확인(유전자 상실 등 이벤트 없는 변화)에서 `Sync()`한다.
  - 진입: `PrimaryVerb.verbProps`를 명사수 props의 **인스턴스 복제본**으로, `CompFireModes.props`를 `sharpshooterFireModes`로 바꾼다. 해제: Def의 원래 verb props와 fire mode props 참조로 되돌린다.
  - 떠나는 쪽의 사격·조준 모드를 캐시하고, 들어가는 쪽 캐시를 복원한다. 처음 들어가면 CE 새 총과 같이 `ResetModes()`(그쪽 `aiAimMode`)를 쓴다.
  - `InitAvailableFireModes()` 전에 `AvailableAimModes`를 비운다. CE 원본은 조준 모드를 비우지 않고 덧붙여 전환할 때마다 중복이 쌓인다.
  - `cachedBurstShotCount`·`cachedTicksBetweenBurstShots`를 비우고, `ShotSpread`·`SightsEfficiency`·`SwayFactor`·`Recoil`·`MagazineCapacity`·`BurstShotCount`·`TicksBetweenBurstShots` 스탯 캐시를 지운다.
  - 명사수 verb에 `recoilAmount`가 없으면 무기 `Recoil` 스탯 × `Recoil` 계수로 채운다. `useEquipmentStatValues=false` verb는 `Recoil` 스탯을 읽지 않기 때문이다. 지금 패치는 모두 `recoilAmount`를 직접 쓴다.
  - AI가 `aiModeTags`로 모드를 켜면(`aiModeOwned`) CE 조준 모드를 `sharpshooterFireModes.aiAimMode`로 맞춘다.
  - 저장: 교체 여부와 양쪽 캐시를 저장한다. 불러오면 CompFireModes가 저장한 현재 모드를 명사수 쪽 값으로 보고 교체를 다시 적용한다.
- `StatPart_SharpshooterCE`: `Patches/CombatExtended_HelodSharpshooter.xml`이 네 스탯의 `parts`에 붙인다. 교체 중인 무기에서만 `statFactors`를 곱하고 스탯 설명에 "명사수 모드: ×n%" 줄을 낸다.
- 탄약: `CompAmmoUser`는 하나를 그대로 쓴다. CE `Verb_ShootCE.TryCastShot`이 매 발 `TryPrepareShot()`을 확인하므로 패닝·더블탭 점사는 남은 장탄에서 끊긴다. 산탄총은 CE 탄약의 `pelletCount`로 1발만 소비한다. 별도 코드는 없다.
- 준비 시계: Main `TickEquipped` 후행 패치가 CE `CompSuppressable.isSuppressed`(엎드림 포함) 동안 시계를 계속 초기화한다. 이동 초기화는 Main 그대로다.
- 툴팁: `TooltipUtility.ShotCalculationTipString` 후행 패치(CE 뒤)가 `ShiftVecReport` 출력 아래에 "무기 모드: {현재 모드 라벨}" 줄을 붙인다. 준비 중이면 Main 라벨이 남은 초를 함께 보여 준다. Keyed `HD_SharpshooterCE_AimLine`·`HD_SharpshooterCE_StatFactor`(영어 원문 + 한국어).
- 시작 게이트(`LongEventHandler.ExecuteWhenFinished`, CE 무기 자동 패처 이후): `CompProperties_SharpshooterCE`가 있는 Def는 `ExternallyOwned=true`. CE 무기(`CompProperties_FireModes` 있음)인데 CE 모드가 없으면 Main comp를 Def에서 빼고 경고 한 줄로 나열한다. 바닐라 verb 그대로인 무기는 Main 방식을 계속 쓴다.

### 15.3 무기 패치

2-verb 구조를 모두 verb 1개 + `CompProperties_SharpshooterCE`로 바꿨다(`CombatExtended_HelodWeapons.xml` 18정, `CombatExtended_HelodConventionalWeapons.xml` 6정, 합 24정). 같은 성격의 무기는 같은 계수 묶음을 쓴다.

| 묶음 | 무기 | 명사수 사격 모드 | 계수 (산포·조준경·흔들림·반동) |
|---|---|---|---|
| 패닝 | Ironfang SAA, Ironfang M1860, W&M Model 3 | 6발 연사만(`noSingleShot`), AI 스냅샷 | 1.50·0.60·1.40·1.30 |
| 더블탭 | M1911, M1 Hartwell(Garand), Graylock M1903 Whitmore(Pedersen), M1A1 카빈 | 2발 연사만, AI 스냅샷 | 1.10·0.85·1.15·1.10 |
| 통제 2연사 | M1A1 Harrington, M3A1, M2 카빈 | 2발 연사만(자동 사격보다 정확), AI 스냅샷 | 0.90·1.00·0.90·0.85 |
| 스냅 | Henry, Graylock M1892(Krag), Graylock M1903, Glock 19 | 단발, 스냅샷 기본 | 1.10·0.75·1.25·1.00 |
| 스냅(강반동) | Frontier Arms M1895 | 단발, 스냅샷 기본 | 1.10·0.75·1.25·1.15 |
| 산탄 돌격 | Frontier Arms M1887, M1897 | 단발, 스냅샷 기본 | 1.30·0.75·1.20·1.00 |
| 정밀 조준 | Graylock M1861, Graylock M1873, M1D, M1903A4 | 단발, 조준 사격만(`noSnapshot`) | 0.85·1.25·0.70·1.00 |
| 거치 연사 | M1919A6, M1918A2 | 12·10발 연사만, AI 조준 사격 | 0.90·1.10·0.60·0.65 |
| 돌격 사격 | M60E3 | 7발 연사만, AI 스냅샷 | 1.10·0.85·1.30·1.20 |

- 새로 CE 변환: M60E3(`AmmoSet_762x51mmNATO`), M1A1·M2 카빈(`AmmoSet_30Carbine`), Glock 19(`AmmoSet_9x19mmPara`). CE 기본 탄약 세트를 쓰고, 일반 verb·스탯은 같은 계열 무기에 맞춰 잡았다.
- 일반 모드도 정리했다.
  - M1911·Garand·Pedersen: 예전 더블탭 꼼수(일반 verb 버스트 2 + `aimedBurstShotCount` 2)를 지우고 단발로 돌렸다.
  - Henry·M1887: 의미 없는 `aimedBurstShotCount` 2를 지웠다.
  - `aimedBurstShotCount`가 자동 버스트 수와 같아 CE가 점사 모드를 빼고 경고하던 무기를 고쳤다: M1919A6·Harrington·M3A1 6→3, M1918A2 4→2.
- 패닝 리볼버는 예전 CE 패치에서 연사 없이 쿨다운 배율 0.075로 흉내 냈다. 이제 Main과 같은 6발 점사(간격 6·7·6틱)다.

### 15.4 미결 항목 결정

- **Graylock M1903**: 스냅 사격으로 유지한다. 저격 역할은 조준경 달린 M1903A4가 이미 맡는다(정밀 조준 묶음). 의도표 문구대로 "빠르지만 덜 정확하고 짧은" 모드다.
- **M1919A6 거치**: XML 계수 + Main 준비 시계(120틱) + CE 제압 초기화로 충분하다. 별도 거치 comp는 만들지 않는다.
- **M1A1 카빈**: Main 값(정확도 배율 1.0, 2발 간격 12틱)대로 반자동 더블탭 묶음. M2 카빈은 선택 사격총이라 통제 2연사 묶음이다.
- **CE 변환 대상이 아닌 Main 명사수 무기**: LANCE LRA7(광선, 전용 시스템), M8 신호탄총(고각 탄이 별도 투사체), AR-15 계열(`HD_M16FamilyBase`, §11.4의 하부총열 후속 작업)은 바닐라 verb 그대로 Main 방식을 쓴다. CE 패치로 바닐라 verb가 바뀐 Main 권총 패치 대상(`Gun_Revolver`·`Gun_Autopistol`·`Gun_MachinePistol`·`Gun_Revolver_Unique`)은 시작 게이트가 명사수 모드를 끈다. P320은 CE 변환이 없어 Main 방식이다. 이 권총들의 CE 명사수 모드는 후속 작업이다.

### 15.5 빌드와 남은 확인

- Main, Helodrace-CombatExtended 모두 빌드 오류 0.
- Main `RaidTacticalBindings` 회귀 테스트: 기본 실행(저장소 루트에서) 통과, `--sharp-load` 통과(명사수 57개 검사). 외부 소유 게이트 검사 4개를 새로 넣었다: `AltVerb` null·주 verb 유지, `PrimaryVerb` 교체 없음, 쿨다운 배율 미적용, 전환마다 `ModeChanged` 발생.
- 인게임 확인(§10 명사수 항목):
  1. 같은 Def 총 두 자루(예: M1911 둘)를 각각 다른 모드로 두고, 점사 수·CE 사격 모드 버튼이 서로 독립인지.
  2. 모드를 켜고 끌 때 CE 사격·조준 모드 버튼이 허용 모드로 바뀌고 이전 선택이 돌아오는지. 저장·불러오기 후에도 같은지.
  3. 패닝: 남은 탄이 3발이면 3발에서 끊기고 재장전하는지. 산탄총은 한 번에 1발만 줄어드는지. 징집 자동 사격과 수동 사격 모두.
  4. M1D·M1903A4·M1919A6: 이동하거나 CE 제압(엎드림 포함)을 받으면 준비 시계가 처음부터 다시 시작하는지.
  5. 조준 툴팁에 "무기 모드" 줄이, 무기 스탯 설명에 "명사수 모드: ×n%" 줄이 나오는지.
  6. 방어형 AI(헤로드 습격대의 M1D 등)가 모드를 켤 때 조준 사격으로 바뀌는지.
  7. 로드 로그: `[Helodrace CE] Sharpshooter mode disabled ...` 경고에 바닐라 권총 4종만 나오는지, `CompProperties_SharpshooterCE` 설정 오류와 "burst fire shot count is same or higher" 경고가 이 무기들에서 사라졌는지.

## 16. 3단계 기록 (2026-12-01)

공통 탄두 리졸버와 로켓·유탄을 붙였다(§5.1, §5.3, D1·D2·D5·D6·D7).

### 16.1 Main(7cc66a7b6)

Main 코드에는 CE 이름이 들어가지 않는다.

- `BlastWarheadEstimator`(코어, `BlastWarheadEstimate.cs`): `BlastWarheadExtension`(TNT 등가, 케이스 질량, Mott μ)에서 명시 파편을 쓰는 폭발 체계의 값을 계산한다. 물리는 `BlastModel`(Kingery-Bulmash, Gurney, Mott)이고 게임값 대응은 모두 **[게임]**이다.
  - 반경: 입사 과압이 12 kPa로 떨어지는 거리 ÷ 칸 크기. CE 칸(5 m)에서 M67급(0.25 kg)은 1.5칸이다. CE 자체 세열 수류탄과 같다.
  - 피해: 112 × √(TNT kg). 0.25 kg은 56(CE 수류탄), 0.042 kg은 23(CE 40×46mm HE 22)이다.
  - 파편: Mott 개수의 8%를 명시 파편으로 낸다. 탄두당 상한은 120개(CE 155mm 탄의 파편 수)다. 질량 경계 7.7 g·32 g으로 소·중·대(CE `Fragment_Small/Medium/Large`)를 나눈다.
  - 속도: Gurney 초속 ÷ M67급 기준 속도, 0.5~1.5배로 제한한다(CE `fragSpeedFactor`).
- 인간형 성형작약 제트: `HumanoidBallisticImpact.jet`·`jetPotentialRhaM`을 추가했다. `ResolveLayup`이 제트를 받으면 `ResolveJet`으로 간다.
  - 레이업을 재료의 제트 RHA 등가(`massEfficiencyVsJet`, `ArmorLayupDef.JetLayers`)로 바꿔 `ShapedChargeModel.Resolve`에 넘긴다. 레이업마다 남은 잠재력을 소모한다(방패 → 판 → 레이업 의복 순).
  - 산포는 착탄 때 한 번만 뽑는다. 제트는 도탄하지 않는다. 마모된 판은 그 비율만큼 얇게 본다.
  - 관통이면 피해 × `ShapedChargeModel.DamageFactor`(0.5 + 0.5 × 잔여비)다. 정지면 바닐라 레이어와 같은 둔상 규칙을 따른다(개인 방호구에서는 거의 없다).
  - 판 마모는 소모한 RHA 1 m당 1e6 J로 계산한다 **[게임]**. 10 mm를 소모하면 소총탄 10 kJ와 같은 마모다.
  - 바닐라 경로는 `jet`이 null이라 동작이 바뀌지 않는다.
- D1 훅 `GrenadeExplosionEffectUtility.ExternalFragments`: 외부 체계가 이 폭발의 파편을 맡았다고 답하면 헤로드 표적 파편과 가상 파편(`VirtualFragmentField`)을 건너뛴다. 수류탄, FPV 탄두, 투하 포탄, 광염화 포탄이 모두 이 한 곳을 지난다.
- `Projectile_M651CS.ReleaseGas`(정적)를 떼어 냈다. CE 투사체도 같은 CS 방출기를 쓴다.
- 회귀 테스트 `CombatExtendedWarheadTests`:
  - 기준점: M67급 반경·피해·속도 배율, 40mm HE가 CE 값 근처인지.
  - 과압 역산, Hopkinson 스케일링(8배 장약 → 2배 반경), √ 피해.
  - Mott 개수와 명시 비율, 상한 120, 거친 케이스의 중·대 파편, Gurney 속도와 제한.
  - 개인 방탄판을 지나는 76 mm 제트: 판의 제트 RHA 등가만큼 소모, 피해 계수 0.95 초과, 연속 레이업 소모, 약한 제트 정지.
  - BallisticsCore 374,012개 검사 통과.

### 16.2 Helodrace-CombatExtended(20c6fbf)

- `CEWarheadResolver.Detonate(projectile, hitThing, detonate)`: 접촉 신관(`explosionDelay` 0)이면 직격을 먼저 치고 CE 착탄(`base.Impact`: 폭발·파편)을 부른다. 4·5단계는 자기 투사체 클래스의 `Impact`에서 이것을 부르면 된다.
  - 직격 값(D7): 투사체에 CE가 쓴 Sharp 피해(`damageAmountBase`, `armorPenetrationSharp`)가 있으면 그 값을 쓴다. 없으면 `WarheadDeliveryExtension` 피해와 `ShapedChargeExtension` RHA를 쓴다. 무기 관통 배율을 곱하고, 운동에너지 직격이면 잔여 속도비도 곱한다(CE `PenetrationAmount`와 같은 규칙).
  - `WarheadDelivery.Strike(hit, dinfo, share)`로 친다. 이때 `CEImpactScope`에 투사체를 넣어서 1·2단계 인간형 스코프가 열린다.
    - 스코프 변환은 `CERoundConverter.TryConvertStrike`가 한다. 운동에너지 직격은 그 RHA 등가의 기준탄으로, 제트는 방향만 넘기고 `jet`·잠재력을 설정한다.
    - `CEArmorLayers`에서 CE 레이어가 깎은 관통값 동기화(`SyncWithCE`)와 헤로드 레이어 뒤 잔여 관통값(`SetResidualPenetration`)은 제트면 잠재력 기준으로 계산한다.
  - 차량, 건물, 비인간형은 스코프를 열지 않으므로 CE 기본 처리다(Lobos 보류).
- 직격 대상 폭풍 몫: Main `WarheadDelivery.Bind`는 `Explosion.StartExplosion`에 걸려 있다. 그런데 CE 폭발은 `ExplosionCE.StartExplosionCE`를 쓴다. 그래서 그 Prefix에서 `Bind`를 부른다. 셀 피해는 바닐라 `AffectCell`을 그대로 타므로 Main의 몫 축소(`directTargetBlastShare`)와 시신 제외가 적용된다. 시작 전에 다른 CE 폭발에 병합된 폭발은 몫을 잃는다 **[게임]**.
- `CEWarheadValues`(로드 시, `ExecuteWhenFinished`):
  - 직격 값 표를 만든다.
  - `BlastWarheadExtension`이 있는데 CE 폭발 값(`CompProperties_ExplosiveCE`나 `explosionRadius`)이 없으면 파생 `CompProperties_ExplosiveCE`를 Def에 추가한다. 피해 정의는 투사체 피해 정의가 폭발형이면 그것, 아니면 Bomb이다. 투사체 `damageAmountBase`도 맞춘다(CE 위험도·탄약 카드용).
  - CE 파편 값이 없으면 파생 `CompProperties_Fragments`(소·중·대, `fragSpeedFactor`)를 추가한다.
  - CE 값이 있으면 그대로 둔다. 1.5배 넘게 다른 항목(직격 피해, 제트 RHA, 폭풍 반경·피해, 파편 수)은 `CEPenetrationConsistency`처럼 정보 메시지로 나열한다. 파생 목록과 파생 파편 합계도 정보 메시지로 낸다.
- D1 `CEFragmentBridge`: Main 훅을 잡아 헤로드 파편 폭발을 CE `Fragment_Small`로 낸다. 가상 파편 수는 물리 개수로 보고 8%만 쓰고, 표적 파편 수(이미 명시 개수)는 그대로 쓴다(상한 120). CE의 멀티플레이 경로처럼 동기 생성한다.
- 투사체 클래스: `ProjectileCE_HelodWarhead`(`ProjectileCE_Explosive` 파생), `ProjectileCE_HelodM651CS`.
  - CE Development 빌드는 `ProjectileCE_Explosive_RL`을 컴파일에서 뺐다(CE csproj `Compile Remove`). 비행 중 연소하는 로켓은 `ProjectileCE_HelodWarhead` + `speedGain`/`fuelTicks` + `BallisticsTrajectoryWorker` + `CompProperties_ProjectileFleck`(CE 로켓 궤적 표현)로 만든다.
- `CEBallisticScope.cs` 범위: CE 탄두 클래스(`ProjectileCE_Explosive` 등)에 별도 스코프 패치는 두지 않았다. 이 클래스들은 직격 피해 없이 폭발만 일으키고, 폭발 피해(Bomb)는 Sharp가 아니라 스코프 대상이 아니다. 직격은 리졸버가 스택에 넣고, CE 파편(`BulletCE`)은 1단계 패치가 이미 잡는다.
- `CEExplosionAdapter.cs` 정리(리졸버로 흡수):
  - 바닐라 `Projectile_Explosive.Impact`/`Explode` 우회 패치, 박격포용 `Verb_Shoot.TryCastShot` 분기, `Verb_LaunchProjectile.Projectile` 패치를 지웠다. 박격포·곡사포는 이미 CE 투사체와 `Verb_ShootMortarCE`(ZZArtillery 패치)라서 이 패치들이 탈 대상이 없었다. 쓰이지 않던 `SpecialAmmoUtility`도 지웠다.
  - 박격포 투사체의 `CEExplosionExtension` XML 5개를 지웠다. CE 폭발값은 ZZArtillery의 `ProjectilePropertiesCE`가 정하고, `CompProperties_Fragments`는 남겼다.
  - 남긴 것: LANCE 장탄 패치, `CEExplosionExtension` 클래스(5단계 Switchblade 하이브리드가 읽는다), 어셈블리 전체 `PatchAll`(어셈블리 명시로 바꿈).
- 무기·탄약
  - M79(`CombatExtended_HelodGrenadeLaunchers.xml`):
    - CE `Verb_ShootCE`, 1발 탄창(`AmmoSet_HD40x46mm`), CE 스탯(조준·산포·흔들림·부피)을 붙였다.
    - Main 인벤토리 장전기(`CompProperties_M79Launcher`)를 뺐다.
    - 헤로드 40×46mm 탄 7종은 `CombatExtended.AmmoDef`(ammoClass 지정)가 된다. 레시피와 그래픽은 그대로 쓴다.
    - CE 투사체는 새 Def `HD_40mm*_ProjCE`(`Defs/Ammo/Ammo_Helod40mmCE.xml`)다. Main 바닐라 투사체는 M203A2(AR-15, 범위 밖)와 FPV 투하 모듈이 그대로 쏘므로 건드리지 않았다. 제자리에서 바꾸면 바닐라 verb가 `ProjectileCE`를 `Projectile`로 캐스팅하다 깨진다.
  - 로드 시 파생값(CE 근거값과 비교):

| 탄 | 헤로드 탄두 | 파생 반경·피해 | 파생 파편 | CE 근거 |
|---|---|---|---|---|
| M381·M441 HE | 0.048 kg, 케이스 0.1 kg, μ 0.15 g | 0.84칸·25 | 소 27, 속도 ×0.65 | CE 40×46 HE: 1.0칸·22, 소 20 |
| XM1060 열압력 | 0.09 kg, 0.04 kg, 0.1 g | 1.04칸·34 (`HD_AntipersonnelBlast`) | 소 16, ×1.08 | 없음 |
| M433 HEDP | 0.06 kg, 0.08 kg, 0.15 g | 0.90칸·27 | 소 21, ×0.77 | 직격은 CE 40×46 HEDP 값(35, 63 mm, 제트) |
| M576 | 없음 | 없음 | 없음 | CE 벅샷 방식, 20알 |
| M651 CS | 없음 | 없음 | 없음 | 착탄 시 Main CS 방출기 |
| 스펀지 | 없음 | 없음 | 없음 | Main `HD_SpongeRoundImpact`, 둔상 관통 6 |

  - M6A3 HEAT: `BulletCE` → `ProjectileCE_HelodWarhead`. CE 자체 M6A3 값(직격 208·76 mm RHA, 폭풍 141·r1.5, 파편 44)을 그대로 쓴다(D7). 헤로드 탄두 확장 3종은 정보용이다(펜톨라이트 0.23 kg = TNT 0.29 kg, 몸체 0.5 kg, 공개 수치 4 in/100 mm RHA). 로드 로그에 폭풍 피해(141 대 60)와 파편 수(44 대 13)가 차이로 나온다. 모터는 발사관 안에서 연소가 끝나므로 `speedGain`을 쓰지 않는다.
  - 한국어 DefInjected: 새 투사체 7종 라벨, `AmmoSet_HD40x46mm` 라벨.
- 지시받은 대상 중 이번에 하지 않은 것:
  - **M72 LAW**: Main에 무기·탄 Def가 없다(현재 Defs와 이력 모두). 무기를 새로 만드는 일(그래픽, 설명, 연구, 레시피)은 이 단계 범위를 넘어 남겼다. CE 자체 `Bullet_M72LAW`는 있다.
  - **Hydra 70**: Main에서는 CAS 공격(`HelodCasAttackKind.Hydra70`, `CECasSupport`, `HD_CAS_CE_Hydra70_Carrier`)으로만 있다. 7단계(CAS) 범위다. 그때 낙하 탄약 착탄을 `CEWarheadValues` 파생값이나 리졸버로 옮길 수 있다.
  - Mk 19(CROWS II, `HD_40mmHV_Proj`): CROWS 무장 체계 자체가 CE 변환이 없어 남겼다.
  - M203A2: AR-15 하부총열 CE 설계(§11.4)를 기다린다. 그때 `AmmoSet_HD40x46mm`을 그대로 쓰면 된다.

### 16.3 검증

- 빌드: Main, Helodrace-CombatExtended 모두 오류 0, 경고 0. DLL은 커밋하지 않았다.
- xpath 검사:
  - 방법: Core·DLC 5종 + Main + CE + Helodrace-CE Defs를 한 문서로 합친 뒤 Main 패치, Helodrace-CE 패치를 로드 순서대로 실제로 적용하는 시뮬레이터를 썼다. FindMod는 CE만 켜진 것으로 본다.
  - 결과: 746개 연산 중 대상 없음 0. 없는 대상을 일부러 넣은 대조 시험에서는 실패를 잡았다.
  - 새 Def가 참조하는 Def(가스, 피해 정의, CE 파편·탄피·탄약 분류, `AmmoSet_LauncherGrenade`)도 모두 있다.
  - 스크립트는 세션 공유 노트 폴더의 `xpath_check.py`다.
- 인게임 확인 목록:
  1. 로드 로그: 오류가 없는지. `[Helodrace CE] Blast and fragment values derived ...`에 40mm 4종이 위 표 값으로 나오는지. `CE-authored warhead values ... differ` 목록에 M6A3(폭풍·파편)과 TOW·M222(차이가 있으면)만 나오는지.
  2. M79: 탄약 7종 장전·전환·재장전, CE 탄약 카드의 피해·반경 표시. M203A2를 단 AR-15와 FPV 투하가 예전처럼 동작하는지(Main 바닐라 투사체).
  3. M433 직격(헤로드 방탄복 착용 폰): 디버그 표시에 `warhead-jet:` 출처와 레이업별 `jet.layer.*` 소모가 나오는지. 판 마모가 크게 들어가는지.
  4. M6A3 직격: 맞은 폰이 살아 있으면 폭풍을 25%만 받는지, 죽으면 시신이 폭풍을 받지 않는지. 전투 기록에 직격이 남는지(아래 문제 참고).
  5. 헤로드 수류탄, FPV HE 모듈, 투하 포탄: 헤로드 파편 대신 CE 소형 파편이 나는지.
  6. 성능: 40mm 연속 사격과 M6A3 직격 때 프레임. 파생 파편은 발당 12~27개라 CE 자체 40mm(20개)와 비슷하다.
  7. 박격포·곡사포(애니메이션 포대 포함): 발사, 장전, 착탄 폭발, 파편이 이전과 같은지(지운 패치가 원래 타지 않던 것인지).
  8. M651 CS: 착탄 지점에 CS 방출기가 생기는지.
- 남은 문제:
  - `BulletCE`였던 M6A3 직격은 이제 리졸버가 `TakeDamage`로 직접 친다. 그래서 CE `BulletCE`의 전투 기록(`BattleLogEntry_RangedImpact`)이 남지 않을 수 있다.
  - Main 한국어 번역에서 `HD_40mmM381HE_Proj`·`HD_40mmM433HEDP_Proj`·`HD_40mmM651CS_Proj` 라벨이 "수류탄"이다(유탄이 맞다). Main 번역은 덮어쓰지 않고 기록만 한다. CE 쪽 새 라벨은 "유탄"으로 썼다.
  - TOW·M222(4단계 클래스)와 Switchblade(5단계)는 아직 리졸버를 부르지 않는다. 직격 값 표에는 이미 들어 있으므로 4·5단계에서 `Detonate`만 부르면 된다.

## 17. 4단계 기록 (2026-12-01)

유도 미사일을 일반화했다(§5.2, D1·D5·D7). 대상은 TOW·M47 이전, Javelin, Hellfire다.

### 17.1 Main

Main 코드에는 CE 이름이 들어가지 않는다.

- `PredatorUav.ExternalHellfireLaunch`(정적 위임): MQ-1이 레일의 투사체 Def를 쏘기 전에 부른다. 외부 체계가 그 Def를 자기 투사체로 쏘면 true를 돌려준다. 인자는 항공기, 투사체 Def, 발사 지점(지면 좌표), 표적, 항공기 속도(칸/틱)다. 없거나 false면 이전처럼 `Projectile_Hellfire`를 쏜다.

### 17.2 Helodrace-CombatExtended

- `CEGuidedMissiles.cs`: 유선 전용 `Projectile_WireGuidedCE`를 둘로 나눴다.
  - `GuidedMissileCE`(구체 클래스): 비행과 착탄을 맡는다.
    - 기존 `GuidedMissileTrajectoryWorkerCE` 위에서 헤로드 `MissileFlightModel`로 난다. 기체·프로파일·충돌 규칙은 그대로다.
    - 유도는 Main `Projectile_GuidedMissile`처럼 하위 클래스 훅(조준점, 흔들림, 유도장, 조향, 유도 전/후 처리)으로 갈아 끼운다. 기본값은 자체 탐색기다. 짐벌 판정(`seekerFieldDegrees`)은 높이를 포함하므로 급강하 중에도 표적을 본다.
    - 운반체 속도(`SetCarrierSpeed`)를 받는다. 모터가 꺼진 동안은 `motorOffTexPath` 그림을 쓴다.
    - `Impact`는 항상 `CEWarheadResolver.Detonate(this, hitThing, base.Impact)`다. 직격 다음에 CE 폭발과 파편이 온다. 리졸버는 고치지 않았고, 확장점도 필요 없었다.
  - `WireGuidedMissileCE`(추상): 유선 SACLOS를 맡는다. 유선 풀기·걸림·절단, 발사기 상실, 추적기 시야, 유선 그리기를 여기로 옮겼다.
  - `Projectile_TowCE`, `Projectile_M47DragonCE`: 기반 클래스 이름만 바꿨다. 동작은 바꾸지 않았다(연막 표류, 펄스 조향, 2026-11-14 무유도 낙하 포함). 저장 키도 그대로다. 달라진 점은 착탄이 리졸버를 거친다는 것 하나다. 그래서 이제 직격 피해가 들어간다. 전에는 CE `ProjectileCE.Impact`가 폭발만 냈다.
- 수직 속도와 착탄 방향
  - 매 틱 기체의 3차원 변위를 CE `velocity`로 넘긴다. CE가 그 선분에서 충돌점을 정한다.
  - 리졸버와 인간형 스코프는 `ExactPosition − LastPos`에서 방향을 읽는다. 그래서 다이브의 실제 강하각이 착탄까지 간다.
  - 오버플라이 신관은 `LastPos`를 충돌점 바로 위에 둔다. 그래서 탄두 방향이 수직이 된다(Main의 90°와 같다).
- `CEGuidedMissileSeekers.cs`(새 파일)
  - `Projectile_HellfireCE`: 유도 규칙은 Main `Projectile_Hellfire`와 같다.
    - AGM-114K(반능동 레이저): 레이저 점(`LaserDesignation`)에 쏘면 그 점을 탄다. 점이 꺼지거나 다른 표적으로 옮기면 유도를 잃는다. 다른 곳에 쏘면 발사 항공기의 레이저를 타고, 항공기가 없어지면 유도를 잃는다.
    - AGM-114L(레이더): 기본 탐색기를 쓰는 발사 후 망각 미사일이다.
    - 표적은 MQ-1이 정한다. 획득 장비(`TargetAcquisition` 스테이션)나 지상 레이저 지시가 그 표적을 준다.
  - `CEHellfireLaunch`: §17.1 위임을 채운다. 발사 높이는 Def의 `launchHeight`(6칸), 운반체 속도는 항공기 속도다.
  - D5 요격:
    - CE 대투사체 CIWS(`VerbCIWSProjectile`)는 `flyOverhead` 투사체만 고른다. 우리 미사일은 직사 충돌이 필요해서 `flyOverhead`를 켤 수 없다.
    - 그래서 `CompGuidedMissileCIWSTarget`(`CompCIWSTarget` 파생)를 단 Def도 `VerbProperties_CIWSProjectile.Interceptable`·`InitAllTargets`에 들어가게 했다(Harmony Postfix). 속도 상한(`maximumSpeed`)은 CE 규칙 그대로다.
    - 이 컴프는 다음을 맡는다.
      - 예측 위치: 기체 속도로 직선 예측
      - 피아: 발사자 기준
      - 명중: CIWS 탄 선분과 미사일 실제 3차원 위치 사이의 거리. 그려지는 위치는 높이만큼 올라가 있어 쓰지 않는다.
    - 맞으면 CE `CompCIWSImpactHandler_Projectile`로 터지지 않고 사라진다(CE의 포탄 처리와 같다).
    - XML의 `CompProperties_GuidedMissileCIWSTarget`는 일부러 `CompProperties_CIWSTarget`를 상속하지 않는다. CE의 그 `ConfigErrors` 조건이 반대로 되어 있어 파생 컴프마다 설정 오류가 나기 때문이다.
  - `CEUnloadedLauncherGraphic`: Main `UnloadedWeaponGraphicUtility.LoadedStateProviders`에 CE 탄창 상태를 등록했다. 그래서 탄창이 빈 M47·Javelin이 빈 발사기 그림(조준기·CLU만)을 보인다. 전에는 CE에서 이 제공자가 없어 늘 장전 그림이었다.
- 모터 연소(§5.2 지시 3): 네 미사일 모두 헤로드 기체 모델의 모터를 그대로 쓰고, CE `speedGain`/`fuelTicks`는 0이다.
  - CE 연소는 현재 속도 방향으로 가속만 더한다. 그런데 기체 모델은 매 틱 속도 자체를 정한다(부스트·지속·항력·하중 제한 선회·로프트). 둘을 겹칠 수 없다.
  - CE로 표현할 수 있는 부분이 없다. 비행 중 연소하는 비유도 로켓은 3단계 방식(`ProjectileCE_HelodWarhead` + `speedGain`)을 쓴다.
- 분류
  - LANCE LRA7: 발사 순간 비행을 해결하는 결합질량 사격(`Projectile_LanceLra7`)이다.
  - ZAPER X26: 전극 탐침(`Projectile_ZaperX26Probe`)이다.
  - 둘 다 미사일이 아니라서 그대로 두었다.
- XML(`Patches/CombatExtended_HelodOrdnance.xml`, `Defs/Ammo/Ammo_HelodMissilesCE.xml`)
  - TOW·M222: 요격 컴프 2종을 더했다.
  - Javelin(`HD_FGM148_Proj`)
    - 클래스는 `GuidedMissileCE`다. Main 기체값(Dive, 로프트 15칸, 다이브 60°, 탐색기 60°)을 그대로 쓴다.
    - 탄은 `AmmoDef`(RocketHEAT), `AmmoSet_HDFGM148`다.
    - 발사기: Main 발사관 장전기를 빼고 다음을 붙였다.
      - CE 1발 탄창(재장전 10초), `Verb_ShootGuidedMissileCE`
      - 준비 4.5초는 탐색기 고정 시간이다.
      - 사거리 9.9–79.9, 지점 사격 불가
  - Hellfire K·L
    - 클래스는 `Projectile_HellfireCE`다.
    - 미사일 품목은 `AmmoDef`(RocketHEAT, 유폭용 `detonateProjectile`)다. `AmmoSet_HDAGM114`는 탄약 카드 연결용이라 이 탄약을 쓰는 총은 없다. MQ-1 레일 장전은 그대로다.
  - 값(D7): CE 저작값이 없어서 CE TOW(286·430 mm·폭풍 279 r2·파편 62)를 기준으로 CE 척도로 정했다 **[게임]**.

| 탄 | 직격 | Sharp mm RHA | Blunt | 폭풍 | 파편 (대/소) | CE 속도 |
|---|---|---|---|---|---|---|
| FGM-148 | 340 | 750 | 95 | 300 · r2.2 | 30 / 40 | 50 |
| AGM-114K·L | 360 | 800 | 100 | 330 · r2.5 | 36 / 44 | 100 |

  - 위 값은 헤로드 `directDamageAmount`(140·220)와 1.5배 넘게 다르다. 그래서 로드 로그의 `CE-authored warhead values ... differ`에 나온다. 제트 RHA는 헤로드와 같다.
  - 한국어 DefInjected: `AmmoSet_HDFGM148`, `AmmoSet_HDAGM114` 라벨.

### 17.3 검증

- 빌드: Main, Helodrace-CombatExtended 모두 오류 0, 경고 0. DLL은 커밋하지 않았다.
- xpath 검사(`xpath_check.py`): 766개 연산 중 대상 없음 0. 새 Def와 참조(`RocketHEAT`, `Fragment_Large/Small`, `AmmoSet_84x246mmR`, 두 탄약 세트)도 모두 있다.
- 인게임 확인 목록:
  1. 로드 로그에 오류가 없는지. `CE-authored warhead values ... differ`에 FGM-148, AGM-114K·L 직격 차이가 나오는지.
  2. TOW·M47 회귀: 유선 유도, 연막 표류, 유선 걸림·절단 뒤 낙하, 표적 변경, 활성 미사일 중 사격 차단이 이전과 같은지. 직격하면 직격 피해와 폭발이 모두 들어가는지(디버그 `warhead-jet:` 출처).
  3. Javelin
     - 장전(1발), 빈 발사기에서 CLU 그림, 준비 4.5초가 맞는지
     - 먼 표적: 약 15칸까지 상승한 뒤 급강하해서 위에서 맞는지
     - 가까운 표적(10–20칸): 일찍 급강하하는지
     - 표적이 움직일 때 쫓아가는지
     - 착탄 방향: 디버그 표시의 진입 방향이 아래를 향하는지
  4. 지붕: 지붕 아래에서 쏘면 상승하다 천장에 맞는다. 지붕 아래 표적에는 지붕에서 터진다. 둘 다 CE 지붕 충돌 규칙이다(Main 미사일은 지붕을 무시한다). 이 동작을 받아들일지 확인한다.
  5. Hellfire(MQ-1)
     - 레일 장전과 발사
     - K: 지상 레이저 점을 따라가는지. 점을 끄거나 옮기면 유도를 잃고 떨어지는지. MQ-1 자체 레이저 표적에서 항공기를 잃으면 유도를 잃는지.
     - L: 발사 후 스스로 맞는지
     - 높이 6칸에서 출발해 강하하는지
     - 미사일이 MQ-1 자신에 맞지 않는지
  6. CIWS
     - CE CIWS(예: 대투사체 verb를 가진 포탑)가 적 TOW·M222·Javelin을 잡아 쏘고, 맞히면 미사일이 사라지는지
     - 아군 미사일은 쏘지 않는지
     - 목표 관리 창에 미사일 Def가 나오는지
     - Hellfire는 CE 기본 속도 상한(80칸/초)보다 빨라서 잡히지 않는 것이 정상이다.
  7. 탄약 유폭: Javelin 발사관과 Hellfire 품목이 불에 타면 터지는지.
- 남은 문제:
  - 높이 단위
    - 기체 모델의 높이는 칸이다. 이 값을 그대로 CE 높이(1칸 = 1.75 m, 가로 1칸 = 5 m)에 넣는다. TOW 때부터 이렇게 했다.
    - 그래서 1단계 스코프가 미터로 바꾼 방향은 다이브보다 얕다(60° 다이브는 약 31°).
    - 인간형 방어구 판정에는 영향이 작다. 차량 상면 판정을 연결할 때(§6, Lobos 재개) 이 환산을 정해야 한다.
  - BGM-71F TOW 2B(오버플라이)는 CE 탄약 세트에 없다. M220에서는 BGM-71A만 쏜다. 신관 방향은 위와 같이 준비해 두었다.
  - 요격된 미사일은 터지지 않고 사라진다(CE 포탄과 같다). 탄두가 터지게 하려면 `CompCIWSImpactHandler` 파생이 필요하다.

## 18. 5단계 기록 (2026-12-01)

드론을 붙였다(§5.4, D1·D5·D7). 대상은 Switchblade 600 정리와 FPV다.

### 18.1 Main

Main 코드에는 CE 이름이 들어가지 않는다.

- FPV 드론의 실행 시 형태: `HD_FPVDrone_Flying`(`FpvDrone`)는 폰도 투사체도 아닌 `ThingWithComps`다(Def 분류만 `Projectile`). 비행은 자체 `Tick`에서 `DroneFlightModel.Step`으로 한다. 그래서 CE 투사체로 바꾸지 않고, 착탄·요격·제압 세 지점에서만 CE와 만나게 했다.
- `FpvDrone.ExternalWarheadImpact`(정적 위임): 타격 탄두가 표적에 닿으면 부른다. 시점은 모듈의 파편 분출을 던지고 드론과 싣고 있던 지상 기체를 없앤 뒤다. 인자는 드론, 맵, 착탄 칸, 맞은 표적(없으면 null), 모듈이다. true를 돌려주면 Main의 직격과 폭발은 건너뛴다.
- 읽기 전용 속성
  - `Flight`: 평면 비행 상태
  - `OverMap`: 맵 위에 있는지
  - `AltitudeShare`: 그리기 고도 비율. 지상 0, 정지 비행 1이고, 타격 중에는 표적 6칸 안에서 내려간다.
  - `IsStriking`: 탄두 모듈을 단 채 타격 중인지
- 페이즈 3의 FPV 파편 훅(`GrenadeExplosionEffectUtility.ExternalFragments` → `CEFragmentBridge`)과 FPV 40 mm 투하(Main 바닐라 투사체)는 고치지 않았다. 둘 다 CE에서 로드에 문제가 없다(xpath 검사, §16.2).

### 18.2 Helodrace-CombatExtended

- `DroneTrajectoryWorkerCE`(`CEDrones.cs`, 기존 `PoweredDroneTrajectoryWorkerCE` 대체)
  - `IDroneFlightCE` 투사체는 CE `MoveForward` 안에서 `StepFlight`로 한 틱 난다. 비행 모델이 정한 변위가 그 틱의 CE `velocity`다. CE는 중력·항력·모터를 더하지 않고, 그 선분으로 3차원 충돌만 판정한다.
  - `initialSpeed`를 매 틱 현재 속도에 맞춘다. 그래서 탄두 관통력은 기체 속도로 줄지 않는다(4단계 미사일과 같다).
  - 예측(`PredictPositions`): 지금의 선회율·속도·상승률을 유지한 호다. 명령이 바뀌지 않으면 비행 모델이 그리는 경로와 같다.
- Switchblade 600(`CESwitchbladeDrone.cs`)
  - 평면 비행을 Main `DroneFlightModel`로 옮겼다. 선회율 완화, 고정익 선회원(`HeadingToward`), 접선 진입 선회(`LoiterHeading`, `EntrySign`)를 쓴다.
  - 단계별 조종값은 이전 CE 컨트롤러 값을 그대로 썼다 **[게임]**.
    - 선회 한계: 배회 2.15°/틱, 공격 선회 3.25°/틱, 급강하 1.65°/틱
    - 속도: 순항 0.34, 공격 0.56, 최저 0.16 칸/틱
    - 가감속: 0.012
    - 선회율 변화 0.6, 방위 이득 0.25
  - 높이는 평면 모델에 없어서 기존 상승·강하 제어기를 그대로 쓴다(순항 4.5, 상승 0.12, 강하 0.34).
  - 같은 점
    - 단계: 전개 → 상승 → 배회 → 표적 선회 → 급강하
    - 급강하 진입 조건: 방위 오차 3° 미만, 거리 6칸 이상
    - 종말 신관
    - 태블릿 명령(배회점, 표적 지정, 배회 복귀)
    - 발사 verb(`Verb_LaunchSwitchbladeCE`)
  - 달라진 점은 둘이다. 선회가 완화되어 부드럽다. 그리고 배회점 진입이 접선으로 들어간다(이전에는 반경 보정 접선이었다).
  - 착탄은 `CEWarheadResolver.Detonate`다.
    - 직격(Bullet 180, 150 mm RHA)이 먼저 들어가고, 다음에 CE 폭발(Bomb 120, r2.5)과 파편(대 10, 소 24)이 온다.
    - 전에는 `ProjectileCE.Impact`가 폭발만 냈고 직격 값은 쓰이지 않았다.
    - 값은 이전 CE 모듈이 정한 CE 척도 값이다(CE 자체 저작값 없음, D7).
  - `Projectile_Switchblade600CEHybrid`(쓰는 Def 없음)와 그것만 읽던 `CEExplosionExtension`을 지웠다. `CEExplosionAdapter.cs`에서는 그 클래스만 뺐다.
- FPV(`CEFpvDrones`)
  - 착탄 순서
    1. 모듈 탄두 Def를 착탄 칸에 만든다.
    2. 드론 방위로 30° 강하하며 1.5칸 진입선으로 날아온 것처럼 놓는다 **[게임]**. 리졸버와 인간형 스코프는 이 진입선(`LastPos → ExactPosition`)에서 방향을 읽는다.
    3. `CEWarheadResolver.Detonate`를 부른다.
  - 표적 높이는 CE `CollisionVertical` 중간 높이다.
  - 발사자: 품목으로 던진 드론은 조종자다. 지상 기체에서 띄운 드론은 Main처럼 소유자가 없다.
  - 모듈 대응(`Defs/Ammo/Ammo_HelodDronesCE.xml`, D7). FPV 탄두는 RPG-7 탄두이고, CE가 그 값을 저작했다.

| 모듈 | 탄두 | 헤로드 확장 | CE 값(CE 저작, 그대로) |
|---|---|---|---|
| HEAT | PG-7V(L)급 | `WarheadDeliveryExtension` 직격 160(Main 값), `ShapedChargeExtension` 500 mm RHA | `Bullet_RPG7Grenade_HEAT`: 직격 Bullet 304 · 500 mm · 둔상 44.956, 폭풍 Bomb 150 · r1.5 |
| HE | OG-7V급 | `BlastWarheadExtension` TNT 0.28 kg · 몸체 1.2 kg · μ 0.5 g **[게임]** | `Bullet_RPG7Grenade_Frag`: 폭풍 Bomb 58 · r1.5 |

  - 위 표에서 HEAT 직격은 CE 304, 헤로드 160으로 1.5배 넘게 다르다. 그래서 로드 로그의 `CE-authored warhead values ... differ`에 나온다. 제트는 둘 다 500 mm라 차이가 없다.
  - 파편은 CE 저작 수(HEAT 대 3·소 12, HE 소 80)를 쓰지 않는다. Main FPV 분출이 페이즈 3 다리를 지나 CE 소형 파편으로 나간다(HEAT 10, HE 32). 그 훅을 그대로 두라는 지시에 따랐다.
    - HE Def에는 빈 `CompProperties_Fragments`를 두었다. 그래서 폭풍 확장에서 파편을 파생하지 않는다(이중 파편 방지).
    - 로드 로그 차이 목록에는 HE 파편 "CE 0"과 폭풍 반경·피해 차이가 나올 수 있다. 의도된 결과다.
  - Main HE 모듈의 직격(40)은 CE OG-7V에 직격 값이 없어서 쓰지 않는다(D7).
- D5 요격
  - `CompDroneCIWSTarget`(`CompCIWSTarget` 파생)을 Switchblade와 FPV에 단다.
    - 공중 판정: CE 벽 높이(`CollisionVertical.WallCollisionHeight`, 2)보다 높이 나는 동안만 공중 표적이다. CE 투사체·폭발이 지붕 위와 지상을 가르는 그 높이를 쓴다.
    - Switchblade: 순항 4.5라 배회 중 표적이다. 급강하 끝에는 표적에서 빠진다.
    - FPV 높이는 `AltitudeShare` × 4 CE 높이 칸(약 7 m) **[게임]**이다. 정지 비행 중에는 표적이고, 타격 중에는 표적 약 3칸 안에서 빠진다.
    - 예측: 위 비행 모델 예측을 쓴다(150틱까지).
    - 명중: CE 낙하물 판정과 같다. CIWS 탄의 사격선이 드론의 실제 3차원 위치에 둔 상자(Switchblade 0.9칸, FPV 0.6칸)를 지나는지 본다.
    - 피아: FPV는 소유 진영, Switchblade는 발사자 기준이다.
  - 사격 verb: CE 기존 CIWS verb는 투사체(`VerbCIWSProjectile`, `ProjectileCE`만, `flyOverhead`만)와 낙하물(`VerbCIWSSkyfaller`)뿐이다. FPV는 둘 다에 들어갈 수 없다.
    - 그래서 CE가 외부 모드용으로 둔 `VerbCIWS_Comp<T>`로 `VerbCIWSDrone`을 만들었다.
    - 로드 때 CE CIWS verb를 가진 총 Def마다 이 verb를 하나 더한다(`CEDroneCIWSGuns`). 값은 그 총의 낙하물(대공) verb에서, 없으면 투사체 verb에서 복사한다. 투사체·사거리·준비·연사·소리가 같다.
    - CE 다중 verb 포탑이 표적 탐색 verb를 모두 시도하므로 따로 연결할 것이 없다. 사격 중지 버튼("사격 중지 - 드론")과 표적 관리 창도 CE 것과 같이 나온다.
    - CE `VerbCIWS_Comp.IsFriendlyTo`가 표적에게 자기 자신과의 피아를 묻는 문제가 있다. 그래서 그 verb에서 이 포탑과의 피아를 묻도록 고쳤다.
    - Switchblade는 `flyOverhead`가 아니라서 CE 투사체 CIWS에는 잡히지 않는다. 이 드론 verb로만 잡힌다. 4단계 미사일 패치(`CEGuidedMissileSeekers.cs`)는 건드리지 않았다.
  - 명중 처리(`CompCIWSImpactHandler_Drone`): 한 발에 떨어진다(CE 투사체 처리와 같다).
    - FPV는 기체·모듈과 함께 잃는다(`LoseAircraft`).
    - Switchblade는 터지지 않고 사라진다(4단계 미사일과 같다).
    - 연기·불꽃을 내고, 플레이어 드론이면 "격추" 메시지를 낸다.
- CE 제압(`CompSuppressable`) 결정
  - Switchblade: 따로 하지 않는다. `ProjectileCE`라서 CE 규칙대로 높이 3(`SuppressionRadius`) 이하로 급강하할 때 이미 경로 근처 폰을 제압한다.
  - FPV: 구현했다(`CompFpvSuppressionCE`, 비용이 작다).
    - 조건: 탄두 모듈을 단 채 타격 중이고, CE 높이 3 이하일 때만이다.
    - 범위: 탄두 CE 폭풍 반경 + 3 안의 적대 진영 폰
    - 양: 20틱마다 폭풍 피해 × 0.5 × 거리 제곱 감쇠 **[게임]**. CE `ApplySuppression`의 폭발물 공식과 같은 모양이다.
    - 정지 비행·관측·투하·무장 없음 드론은 제압하지 않는다.
- 패치(`Patches/CombatExtended_HelodDrones.xml`): lxml 분리 때 한 줄로 붙은 서식을 풀었다. 그리고 다음을 반영했다.
  - 궤적 워커 이름
  - `CEExplosionExtension` 제거
  - 요격 컴프 2종(Switchblade, FPV)
  - FPV 제압 컴프
- 텍스트: Keyed `HD_CE_HoldDroneFire`, `HD_CE_HoldDroneFireDesc`, `HD_CE_DroneShotDown`(영어, 한국어). DefInjected 새 탄두 2종 라벨(한국어).
- `CEWarheadResolver.cs`는 고치지 않았다. 확장점도 필요 없었다.

### 18.3 검증

- 빌드: Main, Helodrace-CombatExtended 모두 오류 0, 경고 0. DLL은 커밋하지 않았다.
- xpath 검사(`xpath_check.py`): 767개 연산 중 대상 없음 0. 새 Def와 참조(`HD_FPV_CE_HEAT_Warhead`, `HD_FPV_CE_HE_Warhead`, `HD_FPVDrone_Flying`, `Fragment_Large/Small`)도 모두 있다.
- 인게임 확인 목록:
  1. 로드 로그
     - 오류가 없는지
     - `[Helodrace CE] Drone CIWS verb added to:`에 CE CIWS·대공 포탑 총(예: `Gun_CIWSBlasterTurret`, `Gun_KPV`)이 나오는지
     - `CE-authored warhead values ... differ`에 FPV HEAT 직격과 HE 폭풍·파편 줄이 나오는지
  2. Switchblade
     - 발사, 전개, 순항 고도까지 상승, 배회점 선회가 이전과 같은지
     - 태블릿: 배회점 변경, 표적 지정 → 선회 → 급강하 → 명중, 배회 복귀
     - 명중하면 직격(디버그 표시 직격 기록)과 폭발·파편이 모두 들어가는지
     - 맵 가장자리 근처에서 배회할 때 맵 밖으로 나가 사라지지 않는지(아래 문제 참고)
  3. FPV(HEAT, HE)
     - 지상 기체 발사와 품목 투척 모두에서 표적에 닿으면 CE 폭발이 나는지
     - 파편: HEAT 약 10발, HE 약 32발. 바닐라 폭발이 같이 나지 않아야 한다(이중 폭발 없음).
     - HEAT 직격: 헤로드 방탄복 폰에서 `warhead-jet:` 출처와 `jet.layer.*` 소모가 나오는지
  4. FPV 회귀
     - 관측(안개 걷기), 40 mm 투하, 복귀·착륙, 원정이 이전과 같은지
  5. CIWS
     - CE CIWS 포탑이 적 Switchblade(배회 중)와 적 FPV(정지 비행 중)를 쏘고, 맞히면 떨어지는지
     - 급강하 끝이나 타격 직전의 낮은 드론은 쏘지 않는지
     - 아군 드론은 쏘지 않는지
     - "사격 중지 - 드론" 버튼과 표적 관리 창에 두 드론 Def가 나오는지
     - 격추된 플레이어 FPV가 기체·모듈과 함께 없어지고 메시지가 나오는지
  6. 제압: 적 HE FPV가 정착민 위로 내려올 때 CE 제압 표시가 올라가는지. 정지 비행 중에는 오르지 않는지.
- 남은 문제:
  - 맵 밖: CE `ProjectileCE.Tick`은 다음 위치가 맵 밖이면 투사체를 없앤다. 이전 CE Switchblade와 같다. Main Switchblade는 넓은 선회 중 맵 밖으로 나갔다 돌아온다. 가장자리 배회를 지원하려면 `KeepNearMap` 여유를 음수로 두거나 경계 회피를 넣어야 한다.
  - 높이 단위: 4단계와 같다. Switchblade 높이와 FPV 정지 비행 높이(4)는 CE 높이 칸(1.75 m)이다. 진입선 30°도 CE 높이 기준이다.
  - 격추된 Switchblade·FPV는 탄두가 터지지 않는다(4단계 미사일과 같다). 터지게 하려면 `OnDestroying`에서 리졸버를 부르면 된다.
  - CE 저작 FPV 파편 수(RPG-7 HE 소 80)와 Main 분출(32)의 차이는 그대로 두었다. Main 분출 훅을 계속 쓰라는 지시 때문이다. CE 값으로 바꾸려면 HE Def의 빈 파편 목록을 CE 값으로 채우고, Main 분출을 건너뛰게 위임 호출 위치를 앞당기면 된다.

## 19. 7단계 기록 (2026-12-01)

Main A-10·P-47 근접항공지원(`CasSupport.cs`, `HelodCasAttackKind`)을 CE 경로에 붙였다(§5.5, D1·D5·D7). Lobos 공역 무장은 보류 범위라 건드리지 않았다. Main 코드는 바꾸지 않았다. 기존 브리지(`HelodCasCombatBridge`의 발사·착탄 대리자)로 충분했다.

### 19.1 기총 소사 (`CECasSupport.cs`, `CombatExtended_HelodCas.xml`)

- 점검 결과 GAU-8 고폭탄 PGU-13/B가 문제였다. `ProjectileCE_Explosive` + Bomb 127 + 반경 1.15칸 + 소형 파편 3개였다. 그래서 직격이 없어 인간형 스코프(1·2단계, `BulletCE.Impact`)에 들어가지 않았고, 한 발마다 주변 칸 전체에 Bomb 127을 줬다.
- D7에 따라 CE 자체 30×173mm NATO 값으로 맞췄다. CE는 이 탄을 모두 `BulletCE`로 저작한다.
  - PGU-13/B HEI → CE AP-HE: `BulletCE`, Bullet 127, 35 mm RHA, `Bomb_Secondary` 69(맞은 대상만). 범위 폭발과 파편 3개는 뺐다.
  - PGU-14/B API → CE AP-I: 80, 70 mm RHA에 `Flame_Secondary` 50을 더했다.
  - M2 볼(P-47)은 그대로다(CE 28 mm).
  - 탄속은 Main 값(260·270)을 유지했다. CE 30×173mm는 181이다. 비행 시간과 소사 연출에만 영향을 준다.
- 세 탄 모두 `BulletCE`라서 맞으면 인간형 스코프가 열린다. 탄약 세트에 속하지 않아 관통체 등급은 `Soft` 기준탄이다. RHA 등가는 CE 값 그대로 보존된다.
- 발사: 높이 12(CE 수직 칸)에서 쏜다. 각도는 CE 탄도 워커의 해(`CanReachPos`/`ShotAngle`, 탄의 중력 반영)를 쓰고, 해가 없으면 직선이다. 방위는 `ShotRotation`이다. 기존 코드는 직선 각도만 써서 중력이 있는 탄이 조준점보다 짧게 떨어질 수 있었다.
- 호출자 없는 공격(스크립트 폭격 경로는 호출자 null): CE `Launch`가 발사자를 읽으므로 탄 자신을 발사자로 넣고 발사 뒤 null로 되돌린다. 기존에는 여기서 예외가 나면 Main 바닐라 대체 경로가 CE 탄을 `Projectile`로 캐스팅하다 깨졌다.

### 19.2 폭탄·로켓·미사일 착탄

- Main은 폭탄·Hydra·AGR-20A·Maverick·GBU를 투사체가 아닌 그리기 기록(`HelodCasFallingBomb`)으로 떨어뜨린다. 착탄 틱에 브리지가 `ImpactMunition`을 부른다. 공격 종류는 그대로 CAS 경로에 두었다. 4단계 유도 미사일 클래스는 쓰지 않았다.
- 착탄 틱에 종류별 탄두 Def(`HD_CAS_CE_<종류>_Warhead`, `ProjectileCE_HelodWarhead`)를 착탄 칸에 만든다.
  - 도착선: 탄의 비행 방위로, 종류별 강하각(폭탄·GBU 60°, Maverick 30°, Hydra·AGR-20A 20° **[게임]**)으로 높이 4에서 내려온다. `LastPos → ExactPosition`이 이 선이라서 직격 방향(`CERoundConverter.TravelDirection`)과 폭발 방향이 여기서 나온다.
  - 착탄점: 유도 표적이 있으면 그 위치(높이는 CE `CollisionVertical.MiddleHeight`), 없으면 칸 중앙 지면이다.
  - 그다음 `Impact(유도 표적 또는 null)` → `CEWarheadResolver.Detonate`다. AGR-20A·Maverick는 유도 표적을 직격하고, 이어서 CE 폭발과 파편(D1)이 난다. 직격 대상 폭풍 몫(`directTargetBlastShare` 0.25)도 3단계 규칙 그대로다.
  - 비행하지 않고 그 틱에 터진다. 유도 표적 직격이 CE 충돌 판정에 따라 빗나가지 않게 하려는 것이다.
- 값(D7): CE에는 항공 폭탄·로켓·미사일 저작값이 없다(Core·DLC·CE Defs, CE ModPatches 확인). 그래서 탄두 Def에 헤로드 탄두 확장을 저작하고 `CEWarheadValues`가 로드 시 폭풍·파편을 파생한다. 공개 수치 범위의 **[게임]** 추정이다.

| 종류 | 탄두 근거 | TNT·케이스·μ | 파생 반경·피해 | 파생 파편(소/중/대), 속도 | 직격 |
|---|---|---|---|---|---|
| 폭격(P-47) | AN-M64 500 lb | 118 kg·109 kg·4 g | 11.3칸·1217 | 90/23/7, ×0.88 | 없음 |
| Hydra 70 | M151 HE 파편 | 1.4·3.1·1 | 2.6·133 | 113/7/0, ×0.64 | 없음 |
| AGR-20A | M151(APKWS) | 1.4·3.1·1 | 2.6·133 | 113/7/0, ×0.64 | Bullet 95, 75 mm RHA |
| Maverick | WDU-20/B 성형작약 | 30·27·3 | 7.2·613 | 95/20/5, ×0.89 | Bullet 300, 성형작약 300 mm RHA(제트) |
| GBU-31 | Mk 84 JDAM | 450·490·5 | 17.7·2376 | 85/25/10, ×0.83 | 없음 |
| GBU-54 | Mk 82 LJDAM | 91·150·4 | 10.4·1068 | 90/23/7, ×0.72 | 없음 |

  - 직격 수치(AGR-20A 95/75 mm, Maverick 300/300 mm)는 기존 CE 모듈 값을 헤로드 확장으로 옮긴 것이다.
  - 폭풍 규모가 기존 손 저작값보다 훨씬 크다(GBU-31 7.5칸·360 → 17.7칸·2376). 그대로 둔 근거: CE 자체 포탄은 81mm(약 0.7 kg TNT, 2.5칸·156) → 155mm(약 6.6 kg, 5.5칸·546)에서 반경이 세제곱근, 피해가 제곱근으로 늘어난다. 이 비율로 450 kg을 외삽하면 약 23칸·4700이다. 추정기 값은 그보다 작다. 인게임에서 너무 세면 탄두 확장의 TNT 값이 아니라 추정기의 게임 상수 쪽에서 다룰 일이다.
  - 파생 explosive comp에 CAS 연출을 덧입힌다(`DressWarheads`): 화재 확률 0.08, 화면 흔들림 = 반경/5(0.35~1.8), 크레이터(반경 9칸 이상 `CraterLarge`, 5칸 이상 `CraterMedium`, 그 밖은 `Filth_BlastMark`). 파생보다 뒤에 실행되도록 `CEWarheadValues.DirectFor(null)`로 파생을 먼저 강제한다. `CEWarheadResolver.cs`는 고치지 않았다.
- 파편 수: 모두 3단계 상한 120 안이다. 기존 운반체의 100~180개(GBU)는 없어졌다. 상한을 넘는 예외는 없다. Hydra 한 발은 Mott 개수가 커서 상한(120)에 닿는다. 28발 일제 사격이면 수천 개라서 프레임 확인 항목에 넣었다.
- 정리(하위 호환 없음): 파편 운반체 `HD_CAS_CE_*_Carrier` 6종과 `ThrowFragments`, 손 저작 표 `MunitionStats`, `GenExplosionCE.DoExplosion` 직접 호출을 지웠다. 이제 리졸버와 CE 착탄이 그 일을 한다. 운반체를 참조하던 곳은 없었다(번역 포함).
- 탄두 Def가 없으면 오류를 한 번 남기고 Main 바닐라 폭발로 떨어진다.

### 19.3 D5 결정 (CAS)

CAS 탄은 CE CIWS 요격 대상으로 두지 않는다.
- 낙하 중인 폭탄·로켓·미사일은 Main의 그리기 기록이고, 맵에 Thing이 없다. CE 탄두는 터지는 틱에만 존재한다.
- 요격 대상으로 만들려면 Main 낙하 기록을 Thing(`CompCIWSTarget`)으로 바꿔야 한다. Main CAS 구조를 바꾸는 일이라 이번 범위 밖이다.
- 기총탄은 포탄이다. CE는 소총·기관포탄을 요격하지 않는다.

### 19.4 검증

- 빌드: Main, Helodrace-CombatExtended 모두 오류 0, 경고 0(4단계 작업 트리 포함). DLL은 커밋하지 않았다.
- xpath 검사(공유 노트의 `xpath_check.py`): 767개 연산 중 대상 없음 0. 새 탄두 6종과 참조 Def(`Bomb_Secondary`, `Flame_Secondary`, `CraterLarge`, `CraterMedium`, `Filth_BlastMark`)가 모두 있다.
- 표의 파생값은 `BlastWarheadEstimator.Estimate`를 Main 코어 소스로 직접 돌려 얻었다(칸 5 m).
- 인게임 확인 목록:
  1. 로드 로그: 오류가 없는지. `Blast and fragment values derived ...`에 `HD_CAS_CE_*_Warhead` 6종이 위 표 값으로 나오는지.
  2. A-10 소사: PGU-13/14가 CE 탄으로 날아 조준 띠에 떨어지는지(짧게 떨어지지 않는지). 헤로드 방탄복을 입은 폰에 맞으면 디버그 표시에 `ce-equivalent:HD_Projectile_PGU1*` 레이어 판정이 나오는지. PGU-13이 더는 범위 폭발을 내지 않는지. PGU-14 피격에 화염 2차 피해가 붙는지.
  3. P-47 소사(M2 볼)와 폭격: 호출자가 없는 폭격 경로에서도 예외 없이 터지는지.
  4. Hydra 70 일제 사격 28발: 프레임, 파편 수, 크레이터·화재.
  5. AGR-20A·Maverick: 유도 표적 폰이 직격을 받는지. Maverick 직격에 `warhead-jet:` 출처가 나오는지. 표적이 살아남으면 폭풍을 25%만 받는지, 죽으면 시신이 폭풍을 받지 않는지.
  6. GBU-31·GBU-54: 반경 17.7·10.4칸 폭발의 체감 밸런스와 프레임, `CraterLarge`, 화면 흔들림.
  7. 착탄 칸이 지붕 아래일 때: 지금은 지붕과 충돌하지 않고 칸에서 바로 터진다(비행하지 않으므로). 기존 동작과 같다.
- 남은 문제:
  - 3단계와 같다: 리졸버 직격은 `TakeDamage` 직접 호출이라 CE 전투 기록(`BattleLogEntry_RangedImpact`)이 남지 않을 수 있다.
  - PGU 탄 관통체 등급이 `Soft` 기준탄이다. 실제 PGU-14는 열화우라늄 관통자다. 탄약 세트에 넣거나 `BulletBallisticsExtension`을 붙이면 등급을 줄 수 있다(후속).
  - 폭풍 규모(GBU-31 17.7칸·2376)는 인게임 밸런스 확인이 필요하다(위 근거 참고).

## 20. 복합탄띠·개인화기 재장전과 CE (2026-12-02)

Main에 포탑 복합탄띠, 개인화기 복합탄창, 실험적 개인화기 재장전을 넣었다(`Mixed_Ammunition_And_Reload.md`). CE 쪽 연결은 아직 없고, Main은 다음 여지를 남겼다.

- CE가 켜져 있으면 `PersonalReload.ExternalAmmunitionOwner`가 참이다. 재장전·개인화기 복합탄창이 꺼지고 CE `CompAmmoUser`가 탄약을 소유한다(§3 "사격 모드·조준·탄약은 CE"). CE verb는 탄창 추적에서 빠진다.
- 어댑터 할 일 후보: `PersonalMagazineExtension.capacity/reloadSeconds`로 CE `magazineSize`·`reloadTime`을 채운다. 포탑 `MixedBeltExtension.Options`·`CompMixedBelt.SequenceFor(gunDef)`를 CE 탄약 세트의 순서 장전으로 옮길지 결정한다(CE 포탑은 `Building_TurretGunCE`로 바뀌므로 `Verb_ShootMixedMagazine`이 쓰이지 않는다).

## 21. 1차 인게임 검토 (2026-12-02)

사용자 1차 검토 결과다. 항목마다 담당 세션을 정했다(§13 규칙 그대로: 같은 체크아웃 `main`, 자기 파일만 경로 지정 커밋, DLL은 계획 세션이 묶음마다 빌드). 각 세션은 끝날 때 §22 이후에 기록 절을 추가한다.

### 21.1 판정

| 항목 | 결과 | 원인 추정(정적) | 담당 |
|---|---|---|---|
| 통합 미사일 시스템 | 작동 | | — |
| 유선유도 | 작동 | | — |
| 총열 리코일 | 작동 | | — |
| 명사수 모드 | 작동(1.6 호환판보다 개선) | | — |
| 절차적 총성·총구 화염 | 안 됨 | `GraphWeaponWorldEffects`가 `Verb_LaunchProjectile.TryCastShot`에 걸림. CE는 `Verb_LaunchProjectileCE`(별도 계층)라 안 탐 | B |
| 고정화기 사격각 제한 | 안 됨 | `TurretTraverseLimit` 패치 대상이 `Building_TurretGun`. CE 포탑은 `Building_TurretGunCE` | A |
| 파편화·EPR | 사실상 미구현 | §11.3: CE 경로에서 `BulletFragmentation` 진입 없음 | C |
| 복합 방탄 | 작동 추정, 수치 수정 필요 | | E |
| AR-15 PMAG 탄창 창 연동 | 안 됨 | AR-15는 CE 패치에서 빠져 있음(§11.4) | B |
| 복합탄창 | 1차 테스트 후 추가됨(미검증) | §20 | 다음 검토 |
| 탄종 분류 | 화학·스펀지·열압력 등 분류 없음 | | D |

### 21.2 개별 문제

| 항목 | 담당 |
|---|---|
| TOW 삼각대 사라짐, M2 텍스처 오류 | A |
| CROWS 이식 안 됨 | G(A 다음) |
| 신규 AR-15(그래프 모듈러) CE 연결 구멍 | B |
| 맨인블랙 속사 권총 쿨다운 감소 → CE에서는 리볼버류 장전 속도 감소로 | F |
| 다이브 미사일 지붕 충돌 시 비활성화 안 됨, Javelin 근거리 표적 조기 강하 안 함(선회 한계 추정), Hellfire Thing 사라짐 | M |
| 열압력탄 분류 없어 XM1060이 안 나옴 | D |

### 21.3 도입 검토

| 항목 | 담당 |
|---|---|
| 헤로드 파편화 체계 자체를 CE에 이식(D1 재검토) | C |
| 폭압 체계 도입(열압력 메커니즘 포함) | C |
| 표적획득 vs CE 장거리 포격 중 하나 살리기 | M(선택지 정리 → 사용자 결정) |
| 장전·기능고장 대처·유휴 애니메이션용 웹 기반 핫 리로드 편집기 | H |

### 21.4 세션

A 고정화기(Opus) · B 그래프 모듈러 화기 CE(Opus) · C 파편화·폭압 설계(Opus) · D 탄종 분류·XM1060(Sonnet) · E 복합 방탄 수치 감사(Sonnet) · F 맨인블랙(Sonnet) · M 미사일·표적획득(Opus) · H 애니메이션 편집기(Opus) · G CROWS(Opus, A 이후).

## 22. F 기록: 맨인블랙 총잡이 — CE에서 리볼버 장전 시간 감소 (2026-12-02)

총잡이 특성(`HD_FrontierSixgunTraining`, 맨인블랙 백스토리 고정)의 "속사 시 쿨다운 ×0.85"는 Main에서 `PersonalReload.Enabled`가 거짓일 때만 적용됐다. CE가 켜지면 `Enabled`가 항상 거짓이라 CE에서도 쿨다운 감소가 걸렸고, 실제 병목인 CE 재장전은 그대로였다.

**Main(CE 이름 없음)**: `Patch_StatExtension_GunslingerCooldown`과 `CompPersonalMagazine.FanningCooldownFactor`가 `PersonalReload.ExternalAmmunitionOwner`일 때도 물러난다. CE off 동작은 바뀌지 않는다(재장전 설정 off → ×0.85·패닝 ×0.5, on → 재장전 ×0.3). `RevolverReloadTraitExtension.ReloadTimeFactor(Pawn)`을 추가해 어댑터가 특성 값(0.3)을 읽게 했다.

**CE 어댑터**:
- `StatPart_RevolverReloadCE`(`CERevolverReload.cs`)를 CE `ReloadSpeed`(폰 스탯)에 등록(`Patches/CombatExtended_HelodRevolverReload.xml`). CE는 재장전 시작 시 `reloadTime × CE_RangedWeapon_ReloadFactor / pawn.ReloadSpeed`로 틱을 계산하므로, 주무기가 리볼버일 때 `ReloadSpeed × (1/0.3)`이면 재장전 시간이 정확히 ×0.3이다. 스탯 설명에 "총잡이(리볼버)" 줄이 표시된다.
- 리볼버류 판별: `PersonalMagazineExtension.revolver == true`(콜트 SAA, 콜트 아미 1860, S&W 모델 3) 또는 바닐라 `Gun_Revolver`·`Gun_Revolver_Unique`. 다른 모드의 리볼버를 넣으려면 `StatPart_RevolverReloadCE.RevolverDefNames`나 해당 정의의 `PersonalMagazineExtension.revolver`를 쓴다.
- 특성 설명: CE 활성 시 영어는 패치로, 한국어는 CE 어댑터의 `DefInjected/TraitDef`(Main 뒤에 로드되어 덮어씀)로 "재장전 시간 ×30%, 쿨다운 문구 없음"으로 교체. 새 Keyed 키는 `HD_RevolverReloadCE_StatFactor`(영/한).
- 패닝(권총 명사수 모드): CE에서는 `ExternallyOwned`라 Main의 패닝 쿨다운 경로를 원래 타지 않는다. 변경 없음. 권총 명사수 모드 사거리 +3은 그대로.

검증: Main·CE 어댑터 Release 빌드 경고/오류 0(DLL 미커밋). 인게임은 아직 안 봤다.

### 인게임 확인 목록
1. CE off, 재장전 설정 off: 맨인블랙 SAA 쿨다운 ×0.85 그대로, 특성 설명(원문) 변화 없음.
2. CE off, 재장전 설정 on: 리볼버 재장전 ×0.3 그대로.
3. CE on: 맨인블랙 폰 정보 → 총잡이 특성 설명이 재장전 문구(쿨다운 문구 없음), 한국어로도 확인.
4. CE on: SAA 장착 폰의 "재장전 속도" 스탯 설명에 "총잡이(리볼버)" 줄과 ×333%. 다른 총(소총)을 들면 줄 없음.
5. CE on: SAA 완전 소진 후 재장전 소요 시간이 일반 폰의 약 30%. S&W 모델 3, 바닐라 리볼버도 동일.
6. CE on: 일반 폰·권총 아닌 무기 재장전 시간 불변, 쿨다운 스탯에 0.85가 들어가지 않음.

## 23. D 기록: 탄종 분류와 XM1060 (2026-12-02)

§21의 D 항목이다. 헤로드 탄이 가리키는 CE `AmmoCategoryDef`(ammoClass)를 전부 훑어 없거나 어울리지 않는 분류를 고쳤다. 폭압 메커니즘은 C 담당이라 이름만 만들었다.

### 23.1 XM1060이 안 나온 원인

`CombatExtended_HelodGrenadeLaunchers.xml`이 XM1060에 `Thermobaric`을 줬는데, CE에는 그 이름의 분류가 없다(`RocketThermobaric`, `ThermobaricFuel`만 있다). 존재하지 않는 ammoClass 때문에 그 탄이 AmmoSet 목록에서 빠졌다. 같은 방식으로 `HD_GrenadeThermobaric`을 새로 만들어 연결했다.

### 23.2 새 분류 (`Defs/Ammo/AmmoCategories_HelodCE.xml`, 한국어는 `DefInjected/CombatExtended.AmmoCategoryDef/`)

| defName | 영어 label | 한국어 | 쓰는 탄 |
|---|---|---|---|
| `HD_GrenadeThermobaric` | thermobaric | 열압력 | 40mm XM1060 |
| `HD_WhitePhosphorus` | white phosphorus | 백린 | 81mm M57 WP, 155mm M110 WP, M10 WP 로켓 |
| `HD_ChokingAgent` | choking agent | 질식제 | 3인치 CG(포토클로로겐) |
| `HD_BlisterAgent` | blister agent | 수포제 | 81mm BA, 155mm M110 BA |
| `HD_SpongeImpact` | sponge impact | 스펀지 충격 | 40mm 스펀지 |
| `HD_Nuclear` | nuclear | 핵 | 155mm W48 |

라벨·짧은 라벨·설명을 영어(Def)와 한국어(DefInjected)로 같이 썼다. 모두 `advanced` 아님.

### 23.3 전체 검토표

CE 분류를 재사용한 것과 바꾼 것이다. 바꾸지 않은 항목은 맞는 분류라서 뺐다.

| 탄 | 전 | 후 | 이유 |
|---|---|---|---|
| 40mm XM1060 | `Thermobaric`(없음) | `HD_GrenadeThermobaric` | §23.1 |
| 40mm M651 CS | `Smoke` | `CNGas`(CE "tear gas") | CS는 최루제이지 연막이 아니다. 재사용 |
| 40mm 스펀지 | `Beanbag` | `HD_SpongeImpact` | 빈백은 산탄총용 비살상탄. 40mm 스펀지는 다른 탄 |
| 155mm M110 CN | `Toxic` | `CNGas` | CN은 최루제(Main `HD_CNGasGrid`) |
| 3인치 CG | `Toxic` | `HD_ChokingAgent` | 지연 질식제(Main `HD_PhotochlorogenGasGrid`) |
| 81mm BA, 155mm M110 BA | `Toxic` | `HD_BlisterAgent` | 지연 수포제, 방독면 무효(Main `HD_SweetGasGrid`) |
| 81mm WP, 155mm WP, M10 WP | `GrenadeIncendiary` | `HD_WhitePhosphorus` | 연막 + 소이. 소이로만 보이면 연막 성격이 사라진다 |
| 155mm W48 | `Antigrain`(반물질 탄두 설명) | `HD_Nuclear` | 설명이 맞지 않는다 |
| .44 캡앤볼, .58 미니에 | `FullMetalJacket` | `MusketBall`(CE "Ball") | 납탄이라 피갑탄이 아니다 |

바꾸지 않은 것: M381·M441·M43·M107·M1·37mm HE(`GrenadeHE`), M433(`GrenadeHEDP`), M576(`BuckShot`), 방탄 계열 AP·HP, X26(`Taser`), LANCE(`Charged`), TOW·Dragon·Javelin·Hellfire K/L·M6A3(`RocketHEAT`).

연막탄(HC)과 조명탄 탄약은 CE 쪽 탄 Def가 아직 없어 분류할 대상이 없다. 생기면 CE의 `Smoke`, `Flare`를 쓴다.

참고: `CEBallisticScope.ClassOf`가 ammoClass 이름으로 관통체 종류를 정한다. 이번에 바꾼 분류는 모두 연질(기본값)이라 동작이 변하지 않는다.

### 23.4 검증

- xpath: §16.3의 시뮬레이터(노트 폴더 `xpath_check.py`)로 801개 연산 중 이 변경과 관련된 실패 0. 실패 1건은 F 세션이 작업 중인 `CombatExtended_HelodRevolverReload.xml`(ReloadSpeed StatDef 대상)로 이 변경과 무관하다.
- Def 참조: 헤로드 CE Defs·Patches의 ammoClass 17종이 CE 분류 파일 + 새 파일에 모두 있다.
- 빌드는 코드 변경이 없어 하지 않았다.

### 23.5 인게임 확인 목록

1. 로드 로그에 `Could not resolve cross-reference ... AmmoCategoryDef`가 없는지.
2. M79 탄약 7종 모두 제작 목록·장전 선택에 나오는지. XM1060이 보이고 라벨이 "열압력"인지.
3. M651 CS 탄 카드가 "최루가스"(CE 라벨)로 나오는지.
4. 스펀지 탄 카드 분류가 "스펀지 충격"인지.
5. 박격포·곡사포 탄 목록: WP "백린", BA "수포제", CG "질식제", CN "최루가스", W48 "핵".
6. 새 분류 라벨이 한국어 번역으로 보이는지.

### 23.6 남은 문제

- Main 한국어 번역에서 40mm 탄 라벨이 "수류탄"인 문제는 §16.3 그대로다(Main 번역).
- CE 라벨 "tear gas"는 CE 원문이라 한국어는 CE 번역에 맡긴다.

## 24. A 기록: 고정화기 사격각 제한, TOW 삼각대, M2HB 텍스처 (2026-12-02)

§21의 A 항목이다.

### 24.1 사격각 제한 (Main)

CE 포탑은 `Building_TurretGun`이 아니라 `Building_Turret`를 바로 상속하는 별도 클래스다. 그래서 Main 패치 세 개(`IsValidTarget`, `OrderAttack`, `DrawExtraSelectionOverlays`)가 걸리지 않았다.

`TurretTop.TurretTopTick` 패치는 CE 포탑에서도 돈다. CE 포탑도 바닐라 `TurretTop`을 쓰기 때문이다. 하지만 `ClampTop`이 부모가 `Building_TurretGun`이 아니면 바로 빠져나가서 아무것도 하지 않았다.

Main에 CE 이름 없는 중립 훅을 열었다.

- `ITurretTargetReset`(`Core/AnimatedTurretUtility.cs`): 바닐라가 아닌 포탑 클래스가 현재·강제 표적을 해제하는 방법이다. 현재 표적을 먼저, 강제 표적을 나중에 해제한다.
- `TurretTraverseUtility`(`Core/TurretTraverseLimit.cs`)에 공용 판정을 꺼냈다. Main 패치도 같은 함수를 부른다.
  - `RejectsTarget(Thing, LocalTargetInfo)`: 자동 표적 거르기.
  - `AllowOrderAttack(Thing, LocalTargetInfo)`: 강제 공격 거부와 메시지.
  - `DrawSelectionArc(Thing)`: 선택 시 사격 범위 선.
  - `ResetTargets(Thing)`: 바닐라 포탑 또는 `ITurretTargetReset`.
- `ClampTop`은 부모를 `Building_Turret`로 받는다. 범위 밖 표적은 `ResetTargets`로 해제하고, 상단 각도는 전처럼 범위 끝에서 멈춘다.
- `CompTurretMount.TurnBy`: 거치 방향을 돌릴 때 포탑 상단도 같이 돌린다. 이제 `AnimatedTurretUtility.Top`으로 상단을 찾으므로 CE 포탑에서도 화기가 다리와 함께 돈다.
- `PlaceWorker_ShowExtendedTurretRadius`: 건설 미리보기의 사격 범위 선을 동사 종류와 상관없이 그린다.
  - 전에는 동사가 정확히 `Verb_Shoot`일 때만 그렸다.
  - 그래서 CE 동사(`Verb_ShootCE`, `Verb_ShootMortarCE`)와 Main M2HB(`Verb_ShootMixedMagazine`)에서는 미리보기 선이 없었다.
  - 사거리 원은 기존 조건 그대로 둔다.

### 24.2 사격각 제한 (Helodrace-CombatExtended)

- `CETurretTraverse.cs`(새 파일): `Building_TurretGunCE`에 Main과 같은 규칙을 단다.
  - `IsValidTarget`(private) postfix, 우선순위 Last.
  - `OrderAttack` prefix.
  - `DrawExtraSelectionOverlays` postfix.
- `Building_AnimatedTurretGunCE`가 `ITurretTargetReset`를 구현한다. CE `ResetCurrentTarget`를 먼저, `ResetForcedTarget`를 나중에 부른다.
- 헤로드 거치 화기 전부를 `Building_AnimatedTurretGunCE`로 바꿨다(`CombatExtended_HelodZAnimatedEmplacements.xml`).
  - M1917, M1916 37mm, 3인치 Hawkins, M1 81mm가 새로 들어왔다. 이전 파일들이 정한 `Building_TurretGunCE`를 Z 파일에서 다시 덮는다.
  - M2HB는 `ConventionalWeapons`에서도 같은 클래스로 맞췄다.
  - 이 클래스는 상단·총·표적을 Main에 노출만 하므로 동작은 `Building_TurretGunCE`와 같다.
- M1917·M2HB의 CE `CompProperties_FireArc`(span 30~150, 편차 120)를 뺐다.
  - CE 사격호는 건물 설치 방향 기준이다. 그래서 Main의 거치 방향 조정, 고정·자유 선회 전환과 어긋난다.
  - 두 제한이 겹치면 좁은 쪽만 남는다.
  - 사격 범위는 Main의 `TurretTraverseLimit`와 `CompTurretMount`가 맡는다.
  - CE 설정 "Arc of Fire"를 켠 사용자에게는 이 두 화기의 CE 사격호 버튼이 사라진다.

### 24.3 TOW 삼각대

- 원인: 4단계에서 `CompTowLauncherGraphic`을 CE용 `CompTowLauncherGraphicCE`로 바꿨는데, 새 클래스가 발사관 층만 그리고 삼각대(`baseTexPath` `HD_TOWBase`)를 그리지 않았다.
  - Main의 TOW 건물·포탑 무기 그래픽은 투명이다. 그래서 삼각대가 통째로 사라졌다.
- 수정: `CEGuidedMissiles.cs`의 `CompTowLauncherGraphicCE.PostDraw`가 Main과 같이 삼각대를 그린다.
  - 위치: 발사관 아래 0.002.
  - 방향: 설치 방향 + `rotationOffsetDegrees`.
  - 크기: `baseDrawSize`.
  - 이 파일은 4단계(M 세션) 소유다. 이 세 곳(필드, 그리기, 재질 속성)만 고쳤다.

### 24.4 M2HB 텍스처 오류

- 원인: `CombatExtended_HelodConventionalWeapons.xml`이 `HD_Gun_M2HB_TurretGun`의 `graphicData`를 `Buildings/Security/HD_M2HB_UI`로 바꿨다. 실제 파일은 `Buildings/Security/HeavyMachineGunsFDE/HD_M2HB_UI`다.
  - 그 결과 텍스처를 찾지 못했다는 오류가 떴다.
  - 경로가 맞았더라도 문제가 남는다. 몸체·총열은 `CompReciprocatingTurretBarrel`이 따로 그린다. 그래서 2.4칸짜리 UI 아이콘이 그 위에 한 번 더 그려졌을 것이다.
- 수정: 그래픽 교체를 지웠다(Main의 투명 그래픽 유지). 총 정의에는 `uiIconPath`(올바른 경로)만 더해, CE 탄약·장전 버튼의 아이콘으로 쓴다.
- Helodrace-CE 패치·Defs의 모든 텍스처 경로를 Main·Helodrace-CE·CE 텍스처와 대조했다. 남은 누락은 없다. Core 텍스처 `Things/Projectile/Bullet_Big`·`Bullet_Small`만 이 폴더 대조에 안 잡혔고, 바닐라에 있다.

### 24.5 검증

- 빌드: Main, Helodrace-CombatExtended 모두 오류 0, 경고 0. DLL은 커밋하지 않았다.
- xpath 검사(§16.3 스크립트):
  - 801개 연산 중 실패 1개. 이 작업 것이 아니다.
  - 실패: `CombatExtended_HelodRevolverReload.xml`(F 세션)의 `StatDef[defName="ReloadSpeed"]/parts`.
  - 패치를 적용한 뒤 화기 9종의 thingClass, FireArc 제거, TOW comp 클래스, M2HB 총 그래픽·아이콘을 확인했다.
- 인게임 확인 목록:
  1. 로드 로그: M2HB 텍스처 오류가 없는지, Harmony 패치 오류(`Building_TurretGunCE.IsValidTarget`)가 없는지.
  2. M2HB·M1917(선회 장치 고정): 범위 밖 적을 자동으로 노리지 않는지. 범위 밖 강제 공격이 `HD_TurretTargetOutsideTraverse` 메시지와 함께 거부되는지. 포탑 상단이 범위 끝에서 멈추는지. 표적이 범위 밖으로 나가면 사격을 멈추는지.
  3. M2HB·M1917 자유 선회 전환: 전환 중 90틱 사격 불가, 이후 360° 사격. CE 사격호 버튼이 없는지.
  4. 거치 방향 조정(M2HB, M1916, M2A2, M114, 박격포): 회전 중 사격 불가, 끝난 뒤 새 방향 기준으로 범위가 바뀌는지, 화기(포탑 상단)가 다리와 함께 도는지.
  5. 선택 시 주황색 범위 선, 건설 미리보기의 범위 선(CE 동사 화기 전부).
  6. M2A2·M114·박격포: 지도 안 곡사 사격은 범위 밖 지점을 고르면 거부되는지. 월드맵 포격은 범위 밖 방향이면 취소되는지. 범위 안 포격은 이전과 같은지.
  7. TOW: 삼각대가 설치 방향으로 보이고 발사관만 도는지, 장전 시 미사일 층이 보이는지.
  8. M2HB 그래픽: 삼각대 + 몸체·총열만 보이고 UI 아이콘이 겹쳐 그려지지 않는지. 장전 버튼 아이콘.
- 남은 문제:
  - 자유 선회 명중 계수(`freeTraverseAccuracyFactor` 0.9)는 Main `HitFactorFromShooter` 패치에 걸려 있어 CE 사격에는 적용되지 않는다. CE에서는 고정·자유 선회의 명중 차이가 없다. 필요하면 CE 쪽 `ShotSpread`나 조준 계수로 따로 연결해야 한다.
  - 월드맵 포격(`TryOrderAttackWorldTile`)은 `OrderAttack`을 거치지 않고 강제 표적을 직접 정한다. 그때 범위 밖 출구 지점은 `ClampTop`이 표적을 해제해 메시지 없이 취소된다(포탑 상단이 돌기 시작하는 다음 틱). 거부 메시지가 필요하면 CE 쪽에서 `TryOrderAttackWorldTile`에 prefix를 단다. 인게임 6번에서 확인한다.

### 24.6 CROWS를 CE 포탑으로 옮길 때 (G 세션 메모)

- `Building_Crows`는 Main의 `Building_TurretGun` 하위 클래스다. CE 쪽에는 `Building_TurretGunCE`를 상속하는 대응 클래스가 필요하다.
  - 원격 조종, 무장 교체, 탄약 상태처럼 Main 클래스에만 있는 동작은 중립 인터페이스로 빼야 CE 클래스가 쓸 수 있다.
  - 그 클래스는 `IAnimatedTurret`과 `ITurretTargetReset`도 구현한다.
- `CompCrowsGraphic`은 `parent is Building_Crows`와 `turret.Top`을 쓴다. `AnimatedTurretUtility.Top`, `CurrentTarget`, `GunCompEq`로 바꾸면 CE 포탑에서도 그려진다.
- 무장 교체(`HD_CrowsWeapon_*`의 `gunDef`)가 포탑 총을 갈아 끼운다. CE `Building_TurretGunCE.Gun`은 `gunInt` 하나를 쓰고 `CompAmmoUser`가 그 총에 붙는다. 교체할 때 장전 탄을 내리고 새 총의 `CompAmmoUser`·`CompFireModes`를 초기화해야 한다.
  - 총 정의 네 개(M2HB QCB, Mk 19, M240B, M249)에 CE 동사·탄약 세트 패치가 필요하다.
  - Mk 19는 40×53mm 고속 유탄이라 CE 탄약 세트가 따로 필요하다.
- `Verb_Crows`는 `Verb_Shoot` 계열이다. CE에서는 `Verb_ShootCE` 하위 동사로 다시 써야 한다.
  - `consumeFuelPerShot`, `CompCrowsAmmo`의 탄약 공급은 `CompAmmoUser`로 옮긴다.
  - `CompMixedBelt` 연동은 §20의 복합탄띠 CE 경로를 따른다.
- CROWS는 360° 선회라 사격각 제한은 걸리지 않는다. 그래도 `ITurretTargetReset`을 구현해 두면 Main 규칙(거치 전환 등)이 그대로 닿는다.
- 미리보기 `PlaceWorker_ShowExtendedTurretRadius`의 사거리 원은 아직 `Verb_Shoot`·`Verb_Spray`만 본다. CE 동사 화기의 사거리 원이 필요하면 이 조건을 넓힌다(Main 동작도 바뀌므로 따로 결정).
## 25. E 기록: CE 탄 × 헤로드 레이업 수치 감사 (2026-12-02)

감사 코드: `Source/Tests/BallisticsCore/CombatExtendedArmorAudit.cs`(출고 XML의 재료·레이업을 읽어 계산한다. `HD_CE_AUDIT_OUT=<파일>`을 주면 전체 표를 쓴다. 실행: `dotnet run --project Source/Tests/BallisticsCore -c Release -- .`). 전제는 브리지와 같다. 헤로드 물리가 없는 CE 탄은 8 g·7.82 mm 기준탄이 되고, 속도는 `SpeedForThickness`로 CE `armorPenetrationSharp`(mm RHA)에서 역산한다(클래스: AP→경강, Sabot→텅스텐, 그 외 연질). 수직 입사, 산포 없음. 셀 = `S`(정지)/`P`(관통) + V/V한계 + 남는 몸 피해(정지: CE 피해×정지층 `traumaTransfer`, 관통: 피해×√(E잔/E입)). 방탄판은 실게임 구성(판 + 캐리어 `SoftHG2`)으로 계산했다. 헤로드 물리 탄(헤로드 질량·구경·클래스, 실제 총구속도)을 같은 레이업에 맞댄 표는 "현실 기준"이다. 전체 표(판 단독, SoftHG1, ShieldHG2, 방패, 철제 헬멧 M1, 바이저 포함)는 테스트 출력에 있다. CE 자체 방어구 값은 복합 조끼(`CE_Apparel_CompositeVest`) 14 mm, 방어구 프리셋 조끼 8 mm, 프리셋 헬멧 8 mm다.

### 25.1 레이업 등급(수정 전, mm RHA, 8 g·7.82 mm 기준탄)

| 레이업 | 연질 | 경강 | 텅스텐 | 면밀도 kg/m² |
|---|---|---|---|---|
| SAPI 판 / +SoftHG2 | 13.4 / 25.4 | 8.0 / 10.1 | 8.1 / 9.3 | 23.7 / 29.4 |
| ESAPI 판 / +SoftHG2 | 19.0 / 31.0 | 11.1 / 13.2 | 11.0 / 12.2 | 32.1 / 37.9 |
| RAMPART4800 판 / +SoftHG2 | 21.2 / 33.2 | 11.9 / 14.0 | 11.2 / 12.4 | 32.8 / 38.5 |
| ShieldRF3 판 / +SoftHG2 | 29.9 / 42.0 | 17.0 / 19.1 | 16.3 / 17.5 | 47.7 / 53.5 |
| SoftHG1 / SoftHG2 / ShieldHG2 | 1.3 / 1.8 / 1.6 | 0.7 / 0.9 / 2.1 | 0.6 / 0.8 / 1.8 | 4.3 / 5.8 / 8.7 |
| HelmetM1 / HelmetHG2 / VisorHG2 | 0.6 / 2.2 / 1.8 | 0.7 / 1.1 / 1.8 | 0.8 / 0.9 / 1.8 | 8.6 / 7.2 / 12.0 |

정보 창 `ArmorRating_Sharp`는 첫 열(연질 기준)만 쓴다(SAPI 13.4, ESAPI 19.0, RAMPART 21.2, ShieldRF3 29.9, HelmetHG2 2.2, SoftHG2 1.8). 같은 mm라도 탄 클래스마다 달라진다. 세라믹 판은 경강·텅스텐 코어에 연질 대비 약 60 %다.

### 25.2 CE 탄(수정 전: CE 관통값 → 기준탄 변환) × 레이업

| CE round (pen mm, dmg) | SoftHG2 | HelmetHG2 | SAPI + SoftHG2 | ESAPI + SoftHG2 | RAMPART4800 + SoftHG2 | ShieldRF3 + SoftHG2 |
|---|---|---|---|---|---|---|
| 9x19 FMJ (4 mm, 11) | P 1.51 / 8.2 | P 1.35 / 7.4 | S 0.40 / 1.7 | S 0.36 / 1.1 | S 0.35 / 1.1 | S 0.31 / 1.1 |
| 9x19 AP (8 mm, 7) | P 2.97 / 6.6 | P 2.65 / 6.5 | S 0.89 / 1.1 | S 0.78 / 1.1 | S 0.76 / 1.1 | S 0.65 / 1.1 |
| .45 ACP FMJ (3.5 mm, 12) | P 1.41 / 8.5 | P 1.26 / 7.3 | S 0.37 / 1.2 | S 0.34 / 1.2 | S 0.32 / 1.2 | S 0.29 / 1.2 |
| 5.7x28 AP (10 mm, 6) | P 3.32 / 5.7 | P 2.97 / 5.6 | S 0.99 / 1.8 | S 0.87 / 0.9 | S 0.85 / 0.9 | S 0.72 / 0.9 |
| 5.56 FMJ (6 mm, 14) | P 1.85 / 11.8 | P 1.65 / 11.1 | S 0.49 / 2.1 | S 0.44 / 2.1 | S 0.42 / 2.1 | S 0.38 / 1.4 |
| 5.56 AP (12 mm, 9) | P 3.64 / 8.7 | P 3.25 / 8.6 | P 1.09 / 2.8 | S 0.95 / 2.7 | S 0.93 / 2.7 | S 0.79 / 1.4 |
| 7.62x39 FMJ (5.5 mm, 17) | P 1.77 / 14.0 | P 1.58 / 13.2 | S 0.47 / 2.6 | S 0.42 / 2.6 | S 0.41 / 2.6 | S 0.36 / 1.7 |
| 7.62x39 AP (11 mm, 10) | P 3.48 / 9.6 | P 3.11 / 9.5 | P 1.04 / 2.2 | S 0.91 / 1.5 | S 0.89 / 1.5 | S 0.76 / 1.5 |
| 7.62x51 FMJ (7 mm, 20) | P 2.00 / 17.3 | P 1.79 / 16.6 | S 0.52 / 3.0 | S 0.47 / 3.0 | S 0.46 / 3.0 | S 0.41 / 2.0 |
| 7.62x51 AP (14 mm, 12) | P 3.93 / 11.6 | P 3.51 / 11.5 | P 1.18 / 5.0 | P 1.03 / 2.2 | P 1.00 / 0.5 | S 0.86 / 1.8 |
| 7.62x51 Sabot (25 mm, 10) | P 5.76 / 9.8 | P 5.15 / 9.8 | P 1.64 / 6.7 | P 1.43 / 6.1 | P 1.42 / 6.0 | P 1.19 / 4.6 |
| .338 LM AP (22 mm, 16) | P 4.92 / 15.7 | P 4.40 / 15.6 | P 1.47 / 9.3 | P 1.29 / 8.0 | P 1.26 / 7.7 | P 1.07 / 4.6 |
| .50 BMG FMJ (14 mm, 42) | P 2.82 / 39.3 | P 2.52 / 38.6 | S 0.74 / 12.6 | S 0.67 / 6.3 | S 0.65 / 6.3 | S 0.58 / 6.3 |
| .50 BMG AP (28 mm, 26) | P 5.55 / 25.6 | P 4.97 / 25.5 | P 1.66 / 16.5 | P 1.46 / 15.0 | P 1.42 / 14.6 | P 1.21 / 11.6 |
| .50 BMG Sabot (49 mm, 22) | P 8.06 / 21.8 | P 7.21 / 21.8 | P 2.29 / 16.8 | P 2.00 / 16.2 | P 1.99 / 16.1 | P 1.67 / 15.0 |
| 12ga 00 buck (per pellet) (4 mm, 8) | P 1.51 / 6.0 | P 1.35 / 5.4 | S 0.40 / 1.2 | S 0.36 / 0.8 | S 0.35 / 0.8 | S 0.31 / 0.8 |
| 12ga slug (6 mm, 28) | P 1.85 / 23.5 | P 1.65 / 22.3 | S 0.49 / 4.2 | S 0.44 / 4.2 | S 0.42 / 4.2 | S 0.38 / 2.8 |

### 25.3 현실 탄(헤로드 물리, 실제 총구속도) × 같은 레이업(V/V한계만)

| Round | SoftHG2 | HelmetHG2 | SAPI + SoftHG2 | ESAPI + SoftHG2 | RAMPART4800 + SoftHG2 | ShieldRF3 + SoftHG2 |
|---|---|---|---|---|---|---|
| 9x19 FMJ @400 (NIJ II) | S 0.72 | S 0.64 | S 0.19 | S 0.17 | S 0.17 | S 0.15 |
| .357 Mag JSP @436 (NIJ II) | S 0.88 | S 0.78 | S 0.23 | S 0.21 | S 0.20 | S 0.18 |
| .44 Mag JHP @ 440 | S 0.91 | S 0.82 | S 0.24 | S 0.22 | S 0.21 | S 0.19 |
| 5.56 M193 @980 | P 1.86 | P 1.66 | S 0.49 | S 0.44 | S 0.43 | S 0.38 |
| 5.56 M855 @930 | P 3.06 | P 2.74 | S 0.90 | S 0.80 | S 0.77 | S 0.67 |
| 5.56 M855A1 @900 | P 3.39 | P 3.03 | P 1.02 | S 0.89 | S 0.86 | S 0.74 |
| 7.62 M80 @830 (NIJ III) | P 1.88 | P 1.68 | S 0.49 | S 0.45 | S 0.43 | S 0.38 |
| 7.62 M80A1 @850 | P 3.39 | P 3.03 | P 1.02 | S 0.89 | S 0.86 | S 0.74 |
| .30-06 M2 AP @880 (NIJ IV) | P 3.98 | P 3.56 | P 1.19 | P 1.04 | P 1.02 | S 0.87 |
| 7.62 M993 AP @930 | P 4.72 | P 4.22 | P 1.34 | P 1.17 | P 1.16 | S 0.98 |
| 12.7 M2 ball @887 | P 4.22 | P 3.78 | P 1.25 | P 1.10 | P 1.07 | S 0.92 |
| 12.7 M8 API @887 | P 4.69 | P 4.20 | P 1.41 | P 1.23 | P 1.20 | P 1.02 |


현실 탄의 RHA 등가(자기 질량·구경 / 기준탄으로 환산): 9 mm 0.9/1.2, .357 1.3/1.4, M193 6.0/7.2, M855 8.9/9.4, M855A1 10.4/11.1, M80 6.2/5.2, M80A1 10.4/9.9, M2 AP 14.4/10.6, M993 16.8/16.3, 12.7 M2 구형 16.9/8.6, 12.7 M8 API 20.0/10.8.

### 25.4 발견

| ID | 증상 | 근거 |
|---|---|---|
| E1 | **연질 패널·HG2 헬멧이 CE 권총·산탄 탄을 전혀 못 막는다.** CE 9×19 FMJ(4 mm)·.45 ACP(3.5)·00 벅(4)이 SoftHG2(1.8 mm)·HelmetHG2(2.2 mm)를 V/V한계 1.3~1.5로 관통하고 몸 피해 74~85 %가 남는다. 현실 기준은 정지(0.64~0.72, HG1·HG2 등급의 목적). | CE 권총 탄의 mm RHA는 물리값(9 mm 0.9, .357 1.3)의 약 3~4배다. CE의 연질 방어구(프리셋 8 mm, 복합 조끼 14 mm)는 그 척도로 짜여 있어, 헤로드 레이업의 물리 RHA와 척도가 다르다. 소총 FMJ는 물리값과 맞는다(5.56 CE 6 vs M193 6.0, 7.62 CE 7 vs M80 6.2). |
| E2 | **대구경이 기준탄으로 접히면서 약해진다.** CE .50 BMG FMJ(14 mm)는 SAPI·ESAPI·RAMPART 판에 정지(0.65~0.74)하지만 현실 M2 구형은 관통(V/V한계 1.07~1.25, RF3 방패만 정지). 12.7×108·20 mm도 같다. | 14 mm RHA를 8 g·7.82 mm 탄 1365 m/s로 바꾸면 운동에너지가 현실의 약 45 %, 단면밀도가 절반이다. RHA에서는 등가이지만 세라믹·섬유 레이업은 단면밀도·구경에 따라 다르게 반응한다. |
| E3 | **RF3급 판이 M2 AP(NIJ IV급)를 못 막는다.** ESAPI+SoftHG2는 M2 AP에 1.04, CE 7.62×51 AP(14 mm)에 1.03, RAMPART 1.02/1.00이라 산포(6 %) 때문에 절반쯤 관통한다. 판 단독이면 더 나쁘다(1.10~1.14). XML 주석은 둘 다 NIJ rf3(APM2 대응)다. ShieldRF3만 정지(0.87~0.92). SAPI는 M855A1에 1.02(경계)이고 5.56 AP·7.62×39 AP(CE 12·11 mm)에 1.04~1.09로 관통한다. | 보론 카바이드 경강·텅스텐 계수·침식 값. 6장 목표표(M855A1은 ESAPI에서 정지)는 지키고 있다. |
| E4 | **표시 등급이 AP 탄에는 낙관적이다.** SAPI는 13.4 mm로 표시되지만 경강 코어 기준은 8.0(60 %)이다. CE AI와 정보 창은 표시값이 5.56 AP(12)·7.62 AP(14)보다 크거나 비슷하면 "막는다"고 읽는다. 실제로는 SAPI가 5.56 AP(1.09)·7.62×39 AP(1.04)를 못 막는다. | `StatPart_ModularLayupRhaCE`가 연질 기준 등급만 낸다. |
| E5 | 표시용 CE 고정 방어값과 레이업이 따로 논다: IBTV 14.5 mm(레이업 SoftHG2는 1.8), 철제 M1 헬멧 1.8(레이업 0.6), DefenTech IIIA 방패 10(레이업 ShieldHG2 1.6), IronHide IV 25(레이업 RF3 29.9). 헤로드 스코프 안의 피격은 레이업이 판정하므로 영향은 스코프 밖 피격(근접 등)과 AI뿐이다. | IBTV는 14.5에 판 등급이 더해진다(14.5+13.4=27.9, 실제 SAPI+SoftHG2 25.4와 우연히 가깝다). |
| E6 | 정지 시 둔상은 CE 피해×`traumaTransfer`(세라믹 0.10, UHMWPE 0.15, 아라미드 0.30)다. 7.62 FMJ가 SAPI에서 3.0, .50 FMJ가 ESAPI에서 6.3으로 CE 피해에 비례하고 에너지와 무관하다. NIJ 후면 변형(44 mm)과 직접 비교할 단위가 없어 수정 제안은 없다. | `ResolveLayup`의 정지 분기. |
| E7 | 관통 시 CE AP는 피해가 낮아서(5.56 AP 9, 7.62 AP 12) 연질 패널 관통 후 FMJ(14·20)보다 몸 피해가 적게 남는다(5.56 AP 8.7 vs FMJ 11.8). CE 원래 성질이라 유지한다. | CE 탄 정의. |

### 25.5 수정 제안(결정은 25.6)

| 안 | 고치는 곳 | 내용 | 해결 | 부작용 |
|---|---|---|---|---|
| A (권장) | CE 탄 변환(`CERoundConverter`) | 헤로드 물리가 없는 CE 탄도 **운동에너지 기준**으로 변환한다. CE `armorPenetrationBlunt`는 KE/51.6 J와 같다(9 mm 9.66→498 J, 7.62×51 66.72→3443 J, .50 360→18.6 kJ로 검증). KE 등급으로 기준탄 질량·구경을 고르고(권총 8 g·9 mm, 중간탄 4 g·5.7 mm, 7.62 9.5 g·7.8 mm, 12.7 40 g·12.9 mm, 20 mm 100 g), 속도는 √(2·KE/m)로 정한다. CE `armorPenetrationSharp`는 코어 클래스(AP/Sabot) 선택과 일관성 점검(경고)에만 쓴다. D7을 이 탄들에 한해 "CE 기준 → 물리 기준"으로 바꾼다 | E1·E2 | 권총 AP 등은 물리값(9 mm AP 경강 약 1.5 mm)으로 낮아져 CE 방어구(프리셋 8 mm)와 섞어 입으면 척도가 어긋난다. 권총 AP가 연질 조끼를 뚫는 CE의 의도는 유지된다 |
| B | 변환 계수 | KE 1.3 kJ 이하 탄의 CE 관통값을 ×0.3으로 줄인다. 대구경은 그대로 | E1만 | .45 ACP가 철제 M1 헬멧(설계상 정지)을 뚫는다. E2 미해결 |
| C | 헤로드 레이업 값 | 연질 패널을 CE 권총 4 mm에 맞춰 두껍게(아라미드 약 11 mm) | E1 | 면밀도 5.8→15.8 kg/m²로 비현실적이고 소총 FMJ가 관통한다는 현실 기준이 깨진다. 비권장 |
| D (E3) | 헤로드 레이업 값 | 보론 카바이드·UHMWPE의 경강·텅스텐 계수를 올려 ESAPI·RAMPART(+SoftHG2)가 M2 AP에 V/V한계 0.92 이하, SAPI는 M855A1 0.95 이하·M2 AP 1.05 이상이 되게 한다. 두께는 건드리지 않는다 | E3 | ShieldRF3·6장 목표표는 유지, 판 무게는 그대로 |
| E (E4) | 표시값 | `ArmorRating_Sharp` 표시를 경강 기준 등급으로 바꾼다(D 이후 ESAPI 약 14, SAPI 약 9). "표시값 ≥ CE 탄 관통값이면 정지"가 AP 탄에서도 맞게 된다. 정보 창에 연질/경강/텅스텐 세 값을 모두 적는 안도 가능하다 | E4 | 연질 탄 대비 표시값이 약 40 % 낮아져 CE 방어구와의 비교(복합 조끼 14)가 달라진다 |

회귀 테스트: 결정 후 `CombatExtendedArmorAudit.Regression`에 확정 수치(각 판 × 대표 탄의 정지/관통, 등급 순서, 표시값)를 넣는다. 지금은 표만 출력한다.

### 25.6 결정과 반영 (사용자 결정 2026-12-02: A·D·E 승인)

| 결정 | 반영 | 변경 파일 |
|---|---|---|
| A. 운동에너지 기준 변환 | 헤로드 물리가 없는 발사체(CE 속도 ≥ 150 m/s, 블런트 관통값 있음)는 KE = 블런트 관통 × 51.6 J, 총구속도 = CE `speed` × 5 m/s(CE 셀 폭 5 m)로 놓고 질량 = 2·KE/v², 구경은 질량에서 정한다(600 m/s 미만은 9 mm급 권총탄 곡선, 이상은 5.7 mm급 소총탄 곡선). 속도는 CE 항력(`shotSpeed`)만큼 줄어든다. CE `armorPenetrationSharp`는 코어 클래스 선택(AP→경강, Sabot→텅스텐)과 CE 척도 환산에만 쓴다. 30 g 이상 연질 코어(12.7 mm급 구형)는 연강 코어로 본다(M33 구형 = 헤로드 M2 구형). 화살·투척(150 m/s 미만)과 데이터가 없는 탄은 이전 변환(CE 관통값 → 기준탄)을 유지한다. **CE 척도 환산:** 변환된 탄은 물리 RHA 등가와 CE mm가 달라서(9 mm FMJ: 물리 약 1 mm, CE 4 mm), 변환 시 `PenetrationScale`(물리 mm / CE mm)을 문맥에 두고, CE 레이어가 깎은 관통값을 헤로드 탄에 반영할 때(`SyncWithCE`)와 헤로드 레이어를 통과한 잔여 관통값을 CE에 돌려줄 때(`SetResidualPenetration`) 곱하거나 나눈다. 이전 변환 대비 D7은 이 탄들에 한해 "CE 관통값 기준 → 물리 기준"으로 바뀐다 | Helodrace-CombatExtended `CEBallisticScope.cs` |
| D. 레이업 계수 상향 | **적용 방식을 조정했다.** 공유 재료인 `HD_Armor_BoronCarbide`를 올리면 기존 6장 목표표(SAPI는 M855A1·M80A1·M2 AP에 관통, 출고 테스트 `KineticTests.ShippedData`)가 깨진다(SAPI와 ESAPI의 두께 비가 고정이라 SAPI의 M855A1 관통과 ESAPI의 M2 AP 정지를 한 계수로 동시에 만족할 수 없다). 그래서 재료 `HD_Armor_BoronCarbideEnhanced`(밀도·연질/연강/텅스텐 계수는 탄화붕소와 같고 경강 한계 계수 1750→2300, 경강 침식 0.37→0.43)를 새로 두고 ESAPI·RAMPART4800 레이업의 세라믹 면만 바꿨다(두께 그대로). SAPI·ShieldRF3는 그대로다. 결과: ESAPI+SoftHG2의 M2 AP V/V한계 1.04→0.89, RAMPART 1.02→0.88, SAPI는 M855A1 1.02 유지(표와 일치) | Main `ArmorMaterials.xml`, `ArmorLayups.xml`, 한국어 라벨 |
| E. 표시 등급 경강 기준 | `StatPart_ModularLayupRhaCE`/`ModularLayupRating`의 기준탄을 연질 → 경강 코어로 바꿨다(`DisplayClass`). 표시값: SAPI 8.0, ESAPI 15.7, RAMPART 16.3, ShieldRF3 17.0(판 단독), SoftHG2 0.9, SoftHG1 0.7, HelmetHG2 1.1. 표시값 ≥ CE AP 탄 관통값이면 판 + 연질 패널이 정지한다(회귀 테스트로 확인) | Helodrace-CombatExtended `CEModularArmor.cs` |

수정 후 CE 탄 × 레이업(같은 조건, 열은 대표 레이업):

| CE round (pen mm, dmg) | m/s, g, mm | SoftHG1 | SoftHG2 | HelmetM1 | HelmetHG2 | SAPI + SoftHG2 | ESAPI + SoftHG2 | RAMPART4800 + SoftHG2 | ShieldRF3 + SoftHG2 |
|---|---|---|---|---|---|---|---|---|---|
| 9x19 FMJ (4 mm, 11) | 415, 5.8, 8.1 | S 0.82 / 3.3 | S 0.71 / 3.3 | P 1.22 / 6.3 | S 0.63 / 3.3 | S 0.19 / 1.1 | S 0.17 / 1.1 | S 0.16 / 1.1 | S 0.14 / 1.1 |
| 9x19 AP (8 mm, 7) | 415, 5.8, 8.1 | P 1.53 / 5.3 | P 1.33 / 4.6 | P 1.50 / 5.2 | P 1.19 / 3.8 | S 0.40 / 0.7 | S 0.30 / 0.7 | S 0.29 / 0.7 | S 0.29 / 0.7 |
| .45 ACP FMJ (3.5 mm, 12) | 335, 10.0, 9.7 | S 0.72 / 3.6 | S 0.62 / 3.6 | P 1.08 / 4.5 | S 0.56 / 3.6 | S 0.16 / 1.2 | S 0.15 / 1.2 | S 0.14 / 1.2 | S 0.13 / 1.2 |
| .44 Mag FMJ (6 mm, 15) | 440, 12.4, 10.4 | S 0.98 / 4.5 | S 0.85 / 4.5 | P 1.47 / 11.0 | S 0.76 / 4.5 | S 0.22 / 1.5 | S 0.20 / 1.5 | S 0.20 / 1.5 | S 0.17 / 1.5 |
| 5.7x28 AP (10 mm, 6) | 645, 2.7, 5.0 | P 2.63 / 5.5 | P 2.28 / 5.4 | P 2.58 / 5.5 | P 2.04 / 5.2 | S 0.68 / 0.9 | S 0.51 / 0.6 | S 0.50 / 0.6 | S 0.50 / 0.6 |
| 4.6x30 AP (10 mm, 5) | 610, 2.7, 5.0 | P 2.48 / 4.6 | P 2.15 / 4.4 | P 2.43 / 4.6 | P 1.92 / 4.3 | S 0.64 / 0.8 | S 0.48 / 0.5 | S 0.48 / 0.5 | S 0.47 / 0.5 |
| 5.56 FMJ (6 mm, 14) | 840, 5.0, 6.1 | P 2.02 / 12.2 | P 1.75 / 11.5 | P 3.02 / 13.2 | P 1.56 / 10.8 | S 0.46 / 2.1 | S 0.42 / 2.1 | S 0.40 / 2.1 | S 0.36 / 1.4 |
| 5.56 AP (12 mm, 9) | 840, 5.0, 6.1 | P 3.79 / 8.7 | P 3.28 / 8.6 | P 3.71 / 8.7 | P 2.94 / 8.5 | S 0.98 / 2.7 | S 0.74 / 1.4 | S 0.73 / 1.4 | S 0.72 / 1.4 |
| 7.62x39 FMJ (5.5 mm, 17) | 695, 8.8, 7.4 | P 1.84 / 14.3 | P 1.59 / 13.2 | P 2.74 / 15.8 | P 1.42 / 12.1 | S 0.42 / 2.6 | S 0.38 / 1.7 | S 0.37 / 1.7 | S 0.33 / 1.7 |
| 7.62x39 AP (11 mm, 10) | 695, 8.8, 7.4 | P 3.45 / 9.6 | P 2.98 / 9.4 | P 3.38 / 9.6 | P 2.67 / 9.3 | S 0.89 / 3.0 | S 0.67 / 1.0 | S 0.66 / 1.0 | S 0.65 / 1.5 |
| 7.62x51 FMJ (7 mm, 20) | 780, 11.3, 8.1 | P 2.15 / 17.7 | P 1.86 / 16.9 | P 3.21 / 19.0 | P 1.66 / 16.0 | S 0.49 / 3.0 | S 0.44 / 3.0 | S 0.43 / 3.0 | S 0.38 / 2.0 |
| 7.62x51 AP (14 mm, 12) | 780, 11.3, 8.1 | P 4.03 / 11.6 | P 3.49 / 11.5 | P 3.95 / 11.6 | P 3.13 / 11.4 | P 1.05 / 2.8 | S 0.79 / 1.8 | S 0.77 / 1.8 | S 0.76 / 1.8 |
| 7.62x51 Sabot (25 mm, 10) | 1060, 7.9, 7.2 | P 6.66 / 9.9 | P 5.76 / 9.8 | P 5.62 / 9.8 | P 5.16 / 9.8 | P 1.64 / 6.7 | P 1.43 / 6.1 | P 1.42 / 6.0 | P 1.20 / 4.7 |
| .338 LM AP (22 mm, 16) | 830, 20.1, 9.8 | P 4.72 / 15.6 | P 4.09 / 15.5 | P 4.63 / 15.6 | P 3.66 / 15.4 | P 1.23 / 7.3 | S 0.92 / 2.4 | S 0.90 / 2.4 | S 0.89 / 2.4 |
| .50 BMG FMJ (14 mm, 42) | 815, 56.0, 13.7 | P 4.81 / 41.1 | P 4.16 / 40.8 | P 4.90 / 41.1 | P 3.72 / 40.5 | P 1.23 / 18.0 | P 1.08 / 11.9 | P 1.05 / 9.8 | S 0.91 / 6.3 |
| .50 BMG AP (28 mm, 26) | 815, 56.0, 13.7 | P 5.50 / 25.6 | P 4.77 / 25.4 | P 5.39 / 25.5 | P 4.26 / 25.3 | P 1.43 / 14.7 | P 1.07 / 7.0 | P 1.05 / 6.2 | P 1.04 / 5.6 |
| .50 BMG Sabot (49 mm, 22) | 1105, 39.1, 12.2 | P 9.06 / 21.9 | P 7.84 / 21.8 | P 7.65 / 21.8 | P 7.01 / 21.8 | P 2.23 / 16.7 | P 1.95 / 16.0 | P 1.93 / 16.0 | P 1.63 / 14.7 |
| 20x110 AP (28 mm, 41) | 785, 145.5, 18.9 | P 6.22 / 40.5 | P 5.38 / 40.3 | P 6.09 / 40.4 | P 4.81 / 40.1 | P 1.61 / 25.5 | P 1.21 / 17.4 | P 1.19 / 16.8 | P 1.17 / 17.0 |
| 12ga 00 buck (per pellet) (4 mm, 8) | 415, 2.7, 6.3 | S 0.72 / 2.4 | S 0.62 / 2.4 | P 1.07 / 2.9 | S 0.56 / 2.4 | S 0.16 / 0.8 | S 0.15 / 0.8 | S 0.14 / 0.8 | S 0.13 / 0.8 |
| 12ga slug (6 mm, 28) | 570, 27.1, 13.5 | P 1.45 / 20.3 | P 1.26 / 16.9 | P 2.17 / 24.8 | P 1.12 / 12.7 | S 0.33 / 2.8 | S 0.30 / 2.8 | S 0.29 / 2.8 | S 0.26 / 2.8 |

- E1 해결: SoftHG1·SoftHG2·HelmetHG2가 9×19 FMJ(0.63~0.82)·.45 ACP·00 벅을 정지시키고, 권총 AP(9×19 AP, 5.7×28 AP, 4.6×30 AP)와 소총 FMJ·산탄 슬러그는 관통한다(HG는 현실처럼 소총탄을 못 막는다). 철제 M1 헬멧은 .45 ACP(1.08)·9 mm·벅을 못 막는다(설계상 .45 ACP 244 m/s만 정지). 판+연질은 권총 AP·소총 FMJ·슬러그 전부 정지한다.
- E2 해결: .50 BMG FMJ가 SAPI·ESAPI·RAMPART+SoftHG2를 관통(1.23/1.08/1.05, 현실 M2 구형 1.25/1.07~1.10과 같은 판정)하고 RF3 방패만 정지한다. CE .50 AP·20 mm AP·Sabot은 모든 판을 관통한다.
- E3 해결: ESAPI·RAMPART+SoftHG2가 5.56 AP·7.62×39 AP·7.62×51 AP를 정지(0.74~0.79)하고 SAPI는 7.62×51 AP를 관통(1.05)한다. 5.56 AP는 SAPI에서 0.98(경계).
- 부작용 메모: 권총 AP는 연질 조끼를 뚫는 대신 판 위에서는 완전히 막힌다. 변환이 CE 속도에 기대므로 CE 탄 속도·블런트 값을 바꾸는 다른 모드가 있으면 결과가 따라간다. 헤로드 물리 탄(`BulletBallisticsExtension`을 단 탄)은 이전처럼 `PenetrationFromCE`(D7)를 따른다.
- 회귀 테스트: `CombatExtendedArmorAudit.Regression`(HG 패널·헬멧 정지/관통 표, 판 대 권총 AP·소총 FMJ·소총 AP, ESAPI/RAMPART margin ≤ 0.92, 변환 탄과 물리 탄이 경계 밖의 모든 레이업에서 같은 판정, 표시 등급이 AP 탄에 정직하고 순서가 맞음)과 `KineticTests.ShippedData`의 M2 AP 정지/관통 항목. BallisticsCore 374,324개 검사 통과. Helodrace-CombatExtended 빌드 오류 0.
- 인게임 미확인: 변환 탄이 물리 기준으로 바뀐 뒤 CE 일반 방어구(CE 복합 조끼 14 mm 등)와 섞어 입은 폰의 판정(CE 레이어는 CE mm로 계산하고 `PenetrationScale`로 환산한다). 정보 창 표시값이 경강 기준으로 낮아진 것. 화살·투척이 이전 경로(`ce-equivalent`)로 가는지.
- 남은 문제: E5(표시용 CE 고정 방어값 IBTV 14.5 등)와 E6(정지 둔상은 CE 피해에 비례)은 수정하지 않았다.

## 26. C 기록: 탄체 파편화·EPR, 폭발 파편·폭압 도입 검토 (2026-12-02)

§21의 C 항목이다. 1(탄체 파편화)은 구현했고, 2·3(도입 검토)은 선택지를 정리해 사용자 결정을 받는다(§26.4).

### 26.1 탄체 파편화·EPR을 CE 경로에 연결 (Helodrace-CombatExtended `CEBulletFragmentation.cs`)

원인(§11.3): Main의 상처 단계(`FinalizeAndAddInjury` Postfix)는 CE 피격에도 불린다. 하지만 `BulletFragmentationImpact.Current`를 여는 곳이 바닐라 `Projectile_FragmentingBullet.Impact`뿐이었다. 게다가 CE에서 헤로드 화기는 CE 투사체(CE 5.56 FMJ, `Bullet_HDM855A1` 등)를 쏜다. 이 투사체들에는 `BulletFragmentationExtension`이 없었다. 그래서 파편화와 EPR이 한 번도 일어나지 않았다.

- 출처 연결 `CEBulletFragmentationSource`(DefModExtension): CE 투사체가 어떤 헤로드 투사체의 파편화 값과 속도 반감 거리를 쓸지 가리킨다. 수치는 Main Def 한 곳에만 둔다. 패치는 `Patches/CombatExtended_HelodBulletFragmentation.xml`이다.

  | CE 투사체 | 헤로드 출처 | 비고 |
  |---|---|---|
  | `Bullet_HDM855A1` | `HD_Bullet_556M855A1_Proj` | EPR: 파편 1개(강철 관통자 분리) |
  | `Bullet_556x45mmNATO_FMJ` | `HD_Bullet_556M855_Proj` | CE 볼탄 = SS109/M855 |
  | `Bullet_556x45mmNATO_HP` | `HD_Bullet_556MK262_Proj` | 개방첨두 |
  | `Bullet_762x51mmNATO_HP` | `HD_Bullet_76251MK319_Proj` | 개방첨두. CE 7.62 볼(M80)은 헤로드처럼 파편화하지 않음 |

  CE 자체 FMJ·HP Def에 붙이므로 **같은 탄을 쓰는 CE 화기 전부가 같은 방식으로 파편화한다**. 탄의 성질로 보아 이렇게 정했다. 빼려면 이 패치 파일의 해당 연산만 지우면 된다.
- 범위 `Patch_BulletCE_FragmentationScope`: `BulletCE.Impact` 전체를 감싸 파편화 문맥을 연다. 그 안에 CE 방어 루프와 상처 단계가 모두 들어간다.
  - 진입 속도는 Main 규칙이다. CE 비행 거리(`origin` → `ExactPosition`, 칸)에 출처 Def의 `velocityHalfDistance`로 `RetainedVelocity`를 쓴다. CE off 바닐라 경로와 같은 거리 감쇠다. 모듈러 총열 속도 배율은 CE 경로에 없다(CE가 탄약 값을 소유).
- 방어구: Main은 바닐라 방어 등급 합(`penetratedArmor`)으로 파편화를 줄인다. CE 단위(mm RHA)에는 그 척도가 없다. 그래서 CE에서는 등급 합을 0으로 두고 **탄의 감속**으로만 줄인다.
  - 헤로드 레이어(판·헬멧·방패·레이업 의복): 바닐라 경로와 같은 `HumanoidBallisticImpact.ResolveLayup`이 잔속 비율로 `velocityFactor`를 깎는다(이미 있던 코드).
  - CE가 판정한 의복 레이어: `TryPenetrateArmor` 전후의 CE 관통값(mm RHA)을 기준탄(8 g, 7.82 mm, 연질) 속도로 바꿔 그 비율을 곱한다 **[게임]**. 헤로드가 판정한 레이어는 원본을 건너뛰므로(`__runOriginal` false) 여기서 다시 세지 않는다. 자연 방어는 Main과 같이 세지 않는다.
  - `GetAfterArmorDamage` 진입(같은 피해 정의일 때만)에서 맞은 부위와 진입 속도를 다시 맞춘다. 바닐라 `GetPostArmorDamage` 진입 패치의 CE판이다. CE의 부분 관통 둔상(Blunt 재귀)은 피해 정의가 달라 건드리지 않는다.
- 상처: Main `Patch_DamageWorker_BulletFragmentation`을 그대로 쓴다(부위 인접성, 피해 예산, `HD_BulletFragment`). 부위 조건 `dinfo.HitPart == armorPart` 때문에 CE 방패가 팔로 돌린 피격은 파편화하지 않는다.
- 요(yaw)는 Main에도 따로 모델이 없다. 파편화 상처가 요·파편화 상처를 함께 나타낸다.
- CE off: 어댑터가 로드되지 않으므로 바뀌는 것이 없다. Main 런타임 코드는 고치지 않았다.

### 26.2 검증

- 빌드: Helodrace-CombatExtended 오류 0, 경고 0. Main 런타임 소스는 바뀌지 않았다. DLL은 커밋하지 않았다.
- BallisticsCore 374,139개 검사 통과. `CombatExtendedBridgeTests.FragmentationSlowdown`을 추가했다(CE 레이어 감속 비율의 단조성·범위).
- BulletFragmentation 102개 검사 통과.
  - 이 테스트 프로젝트는 3e0c2e89d(레이어 방탄) 이후 컴파일되지 않고 있었다. 탄도 코어 타입(`PenetratorClass`, `PenetrationMechanism`, `ArmorMaterialDef`, `HumanoidBallisticImpact.WasResolved`)의 테스트 대역을 넣고, `SpatialMath.cs`·`GameGeometry.cs`를 링크해 고쳤다.
- xpath 시뮬레이터(§16.3 `xpath_check.py`): 815개 연산 중 이 절의 패치 실패 0. 남은 실패 1건은 F의 `CombatExtended_HelodRevolverReload.xml`(`ReloadSpeed`에 `parts` 노드 없음)이다.
- 인게임 확인 목록:
  1. M4/M16 계열(5.56 FMJ), M249(M855A1)로 맨몸 폰 사격: 주 상처 옆 부위에 `HD_BulletFragment` 상처가 나는지. M855A1은 파편 1개만.
  2. 헤로드 SAPI/ESAPI를 관통한 탄: 파편화가 줄거나 없어지는지. CE 방어구(다른 모드 조끼)를 관통한 탄도 줄어드는지.
  3. 원거리(5.56 기준 반감 45칸 근처 이상): 파편화가 거의 일어나지 않는지.
  4. 7.62 HP(M14 등), 5.56 HP: 파편화. 7.62 FMJ: 파편화 없음.
  5. 동물·기계: 동물은 파편화, 기계(비육체)는 없음.
  6. 방패 정면 피격 → 팔: 파편화 없음.
  7. 로그 오류 없음(Harmony `__runOriginal` 매개변수 결합 포함).

### 26.3 도입 검토 (결정 전)

#### 26.3.1 헤로드 폭발 파편 체계를 CE에 이식할지(D1 재검토)

현재(D1, §16.2 `CEFragmentBridge`): 헤로드 탄두의 파편은 CE `Fragment_Small` 투사체로 낸다. Mott 개수의 8%(가상 파편 수 기준) 또는 표적 파편 수를 쓰고, 상한은 120이다.

| | CE 실물 파편(현재) | 헤로드 가상 파편장 |
|---|---|---|
| 비용 | 파편마다 `ProjectileCE` Thing. 비행 틱마다 이동·충돌 검사·그리기. 파편 수에 비례 | 반경 안 표적 수에 비례. 모델 계산은 파편 400개 × 폰 20명에서 약 12 µs(`Virtual_Fragments.md` §4, 독립 측정). 그 위에 표적당 벽 광선 1개·`ShotReport` 1회, 명중마다 `TakeDamage` 1회 |
| 근거리 살상력 | 8%로 줄인 개수라 실측 기반 밀도보다 낮다. 예: M67 실측 1340개 → CE 107개. 5 m 선 사람 기대 명중은 약 3.8개 → 약 0.3개(비례 추정) | 실측 개수(M67 1340, FPV HE 400) 그대로. 5 m 3.8개 |
| 기하 | 실제 3D 비행: CE 높이, 엄폐, 벽, 날아가는 궤적 그림 | 해석 모델: 원기둥 표적, 가까운 표적의 가림, 완전한 벽만 차단. 부분 엄폐는 바닐라 `ShotReport` 확률. CE 높이 엄폐와 다르다 |
| 방어 판정 | CE 방어 루프 → 1·2단계 헤로드 레이어(파편이 `BulletCE`) | 명중마다 `TakeDamage`. CE 루프는 돌지만, 투사체가 없어 헤로드 레이어 스코프는 열리지 않는다(새 연결 필요) |
| 감속 | CE 투사체 감속 | 없음(Main도 없음) |
| 구현량 | 0 | 아래 선택지별 |

선택지:

- **A. 유지(D1 그대로).** 작업 없음. 성능·밀도 문제는 남는다. 파편 상한 120을 올리면 밀도는 오르지만 비용이 같은 비율로 는다.
- **B. 헤로드 탄두만 가상 파편장(권장).** `GrenadeExplosionEffectUtility.ExternalFragments` 훅에서 CE 파편 대신 Main `VirtualFragmentField.Burst`를 그대로 쓰게 한다. 각 명중은 CE 방어 루프로 들어가게 하고, 그때 `CEImpactScope`에 가상 파편 문맥을 넣어 헤로드 레이어도 판정하게 한다.
  - CE 단위 관통값: CE `Fragment_Small` 값(2 mm RHA)을 기준으로 하고, 파편 Def의 헤로드 값이 있으면 그것을 쓴다.
  - 맞은 높이: 앙각 표본에서 정한다.
  - CE 자체 탄(CE 수류탄·포탄)은 CE 파편 그대로 둔다.
  - 구현량: 어댑터 약 200~300줄. Main은 표적 높이 표본에 순수 함수 하나 정도.
  - 효과: 헤로드 수류탄·FPV·투하 포탄의 근거리 살상력이 CE off와 같아진다. 비용은 줄어든다.
  - 잃는 것: 그 탄두 파편의 CE식 높이 엄폐와 날아가는 궤적 그림.
- **C. CE 자체 탄까지 전부 가상 파편장.** `CompFragments`를 가로채 모든 폭발을 바꾼다. 포격이 많은 전투에서 비용 이득이 가장 크다. 하지만 CE 자체 밸런스(파편 수·관통)와 다른 CE 호환 모드 동작이 바뀐다. 구현량은 B + 약 150줄에 CE 파편 Def → 가상 사양 변환 표가 필요하다. 결정 범위가 넓어 권하지 않는다.

비용은 지금 실측이 없다. 어느 쪽이든 인게임 프레임 측정(같은 포격 장면, CE 파편 대 가상 파편)을 확인 목록에 넣는다.

#### 26.3.2 폭압(과압) 체계와 열압력 메커니즘

현재: CE `ExplosionCE`가 셀마다 피해를 준다(반경 안 감쇠, 폭발 높이). 헤로드는 `BlastWarheadEstimator`로 반경·피해만 파생한다(§16.1, 12 kPa 반경, 112 × √TNT kg). 폐쇄 공간은 어디에도 반영되지 않는다.

Main 코어에 이미 있는 것(`BlastModel`):
- Kingery-Bulmash 입사 과압
- 폐쇄 공간 준정적 압력 P = (γ−1)·E·W/V
- 환기 시정수 τ = V/(Cd·A·c)와 지속 하중 몫 1 − e^(−τ/50 ms)
- 벽 근처 반사 ×2
- 압력 → 인원 피해 `CrewBlastDamage`

지금은 차량 탄약 유폭에만 쓴다.

설계 골격(B·C 공통): CE `ExplosionCE` 뒤에 붙는 과압 단계다. 대상은 Main `BlastWarheadExtension`이 있는 폭발이다.

1. 폭심이 실내(`Room`, 지붕 있음)면 방 부피(칸 수 × 칸 면적 × 천장 높이 **[게임]**)와 환기 면적(열린 문, 깨진 창, 열린 지붕 칸 **[게임]**)을 구한다.
2. 방 안 폰은 max(입사 과압 × 반사, 준정적 압력 × 지속 하중 몫)을 받는다. 바깥 폰은 입사 과압만 받는다.
3. 압력을 피해로 바꾼다. CE 셀 피해와 이중으로 적용하지 않으려면 둘 중 하나다. ① 그 폭발의 CE 폰 피해를 헤로드 압력 피해로 **대체**하거나, ② 실내 증폭분(헤로드 피해 − 개활지 피해)만 **추가**한다.
4. 열압력 탄두(`BlastWarheadExtension`에 열압력 표시, 예: XM1060)는 다음을 더한다.
   - 후연소 에너지 계수 **[게임]**(TNT 등가에 더함)
   - 더 긴 지속 시간(지속 하중 몫 상향)
   - 산소 소모: 방 안 폰에 저산소 hediff, 방 부피 대비 연료량으로 강도와 지속 **[게임]**
   - 화재: CE 화염 셀
5. 피해 종류: 폭압 피해는 둔상(장기 손상: 폐·고막 부위 가중)으로 둔다. 헤로드 방탄판은 폭압을 막지 않는다(판정 대상 아님).

선택지:

- **A. 도입 안 함.** CE 폭발 그대로.
- **B. 헤로드 탄두만, 실내 증폭분 추가 + 열압력(권장).** 개활지에서는 CE 피해 그대로라 기존 밸런스(§16.1 파생값)가 유지된다. 실내에서만 준정적·반사 하중의 증폭분과 열압력 효과(지속·산소·화재)를 더한다.
  - Main: 순수 함수(방 하중, 열압력 계수, 저산소 강도)와 회귀 테스트, 저산소 hediff Def. CE 이름 없음.
  - 어댑터: `ExplosionCE` Postfix, 방 기하 수집.
  - 구현량: Main 약 150줄 + 테스트, 어댑터 약 250줄, XML(hediff, XM1060 열압력 표시).
  - CE off: Main 바닐라 경로에 붙이지 않으므로 그대로다. 나중에 바닐라에도 붙일 수 있다.
- **C. 헤로드 탄두의 폰 피해를 헤로드 폭압으로 대체 + 열압력.** 개활지 피해도 Kingery-Bulmash 압력 곡선을 따른다. 물리 정합성이 가장 높다. 하지만 CE 파생값(§16.1)과 CE 탄약 카드 표시가 실제 피해와 어긋나 재조정이 필요하다. 구현량은 B + 약 100줄과 밸런스 표 작업이다.

D와의 경계: 열압력 판정은 탄종 분류(`HD_GrenadeThermobaric`, §23)가 아니라 Main 탄두 확장의 표시로 한다. 분류 이름이 바뀌어도 영향이 없다.

### 26.4 결정 (2026-12-02, 사용자)

- 2(폭발 파편): **B. 헤로드 탄두만 가상 파편장.** D1을 이렇게 고친다. 가상 파편장(`virtualFragmentCount` > 0)이 있는 헤로드 탄두는 CE에서도 Main 가상 파편장을 쓴다. 표적 파편(명시 개수) 탄두와 CE 자체 탄은 CE 파편을 쓴다.
- 3(폭압): **B. 실내 증폭분 + 열압력.**

### 26.5 구현

#### 26.5.1 가상 파편장 (Helodrace-CombatExtended `CEVirtualFragments.cs`, `CEWarheadResolver.cs`)

- `CEFragmentBridge`(D1 훅): `virtualFragmentCount` > 0이면 false를 돌려 Main `VirtualFragmentField.Burst`가 그대로 돈다. 표적 파편 탄두는 이전처럼 CE `Fragment_Small`로 낸다(상한 120).
- 명중 전달 `Patch_VirtualFragmentHit_CE`: Main `VirtualFragmentHit.Apply` 중 물체 명중만 대신한다. 땅 먼지와 사라진 표적은 Main 처리를 그대로 쓴다. 단계는 Main과 같다(소음, 전투 기록, 파편마다 `TakeDamage`, 같은 폭발 파편 상처 통합).
  - 피해: 헤로드 파편 Def의 피해(M67 12).
  - 관통: CE 단위. CE `Fragment_Small`의 `armorPenetrationSharp`(2 mm RHA)을 실행 시 읽는다 **[게임]**. D1 때 CE 파편이 받던 값과 같다.
- 헤로드 레이어: 인간형 표적이면 `Patch_ArmorUtilityCE_VirtualFragmentScope`(우선순위 Low)가 1단계 스코프 패치 뒤에서 스코프를 연다.
  - 탄: CE 기준탄(8 g, 7.82 mm, 연질)을 그 관통값의 속도로 쓰고, 기구는 `Fragment`다. D1 때 CE 파편 투사체가 거치던 `ce-equivalent` 변환과 같다.
  - 판·헬멧·방패를 판정한다. 스코프 종료와 상태 복원은 1단계 패치의 Finalizer가 한다.
  - 시드: 파편마다 일련번호를 쓴다. 같은 틱에 맞은 파편끼리 산포가 겹치지 않는다.
  - 트레이스 단계: `VirtualFragment`.
- 잃는 것: 그 탄두 파편의 CE 높이 엄폐와 날아가는 궤적 그림. 부분 엄폐는 Main처럼 바닐라 `ShotReport` 확률로 본다(파편 사격 동사 `Verb_GrenadeFragmentShot`).
- 개수: 실측 개수 그대로다(M67 1340, MK II 300, FPV HE 400, 60mm M720 350). 기대 명중은 `Virtual_Fragments.md` §5·§6 표와 같다.

#### 26.5.2 실내 폭압·열압력

- Main(CE 이름 없음):
  - `InteriorBlastModel`(코어):
    - `Load`: 입사 과압. 실내면 벽 반사(×2)와, 기폭 + 후연소 에너지의 준정적 압력 × 환기 몫(τ = V/(Cd·A·c))을 더한다.
    - `AfterburnEnergyJ`: 산소 한도는 Thornton 규칙(산소 1 kg당 13.1 MJ) **[실험]**이다. 공기 밀도 1.2 kg/m³, 산소 질량비 0.232 **[물리]**.
    - `ExtraDamage`: Main `CrewBlastDamage`(200 kPa 기준)로 실내 하중의 피해에서 개활지 입사 하중의 피해를 뺀다 **[게임]**.
    - `HypoxiaSeverity`: 산소 소모 몫 × max(환기 몫, 0.25) **[게임]**.
  - `BlastWarheadExtension.thermobaricAfterburnTntKilograms`(0이면 일반 탄두). 후연소는 준정적(지속) 압력에만 더하고 기폭파는 바꾸지 않는다.
  - Hediff `HD_ThermobaricHypoxia`(산소 결핍, 한국어 번역 포함)를 추가했다. 의식 −10%/−30%/최대 10%이고, 0.3부터 호흡 감소, 약 1시간에 회복한다 **[게임]**.
  - 바닐라 경로(CE off)는 이 모델을 부르지 않는다. 동작이 바뀌지 않는다.
- 어댑터 `CEInteriorBlast.cs`: `ExplosionCE.StartExplosionCE` Postfix다. §16의 직격 몫 Prefix 뒤에 돌며, 그 Prefix가 제외한 직격 표적은 건너뛴다.
  - 대상: 투사체(없으면 무기)에 `BlastWarheadExtension`이 있는 폭발. 폭심이 닫힌 방(`PsychologicallyOutdoors` 아님, 맵 가장자리 아님)이어야 한다.
  - 방 기하는 CE 척도다 **[게임]**:
    - 부피 = 칸 수 × 25 m² × 3.5 m(벽 높이 2 × 1.75 m).
    - 환기 = 열린 지붕 칸 × 25 m² + 열린 문 × 5 × 3.5 m².
  - 같은 방의 폰에게 추가 피해를 준다. 피해 정의·관통·가해자·무기는 그 폭발 값이고, 0.5 미만은 버린다.
  - 열압력 탄두는 추가로 산소 결핍(육체 폰)을 주고, 산소 소모 몫 × 방 칸 수만큼 화재를 낸다(최대 20칸) **[게임]**.
  - 개발자 모드 로그: `[Helodrace CE] Interior blast …`(방 크기, 부피, 환기, 준정적 압력, 산소 소모, 피해 폰 수).
- XM1060(`HD_40mmXM1060_ProjCE`): 후연소 TNT 등가 0.15 kg **[게임]**. 공개 충전량 자료가 없어 기폭 0.09 kg의 약 1.7배로 정했다.

**CE 척도의 결과(계산값):** CE 칸은 가로 5 m라 3×3칸 방이 787 m³다.

| 탄두, 3×3칸 닫힌 방 | 거리(칸) | 입사 kPa | 실내 kPa | 추가 피해 | 산소 소모 |
|---|---|---|---|---|---|
| XM1060 | 0.3 | 94 | 188 | 15.9 | 0.02% |
| XM1060 | 1 | 12.6 | 25 | 2.1 | 0.02% |
| M67 | 0.3 | 191 | 382 | 53.5 | 0 |
| M67 | 1 | 20.6 | 41 | 5.8 | 0 |

- 소형 탄두의 실내 효과는 사실상 벽 반사뿐이다. 준정적 압력(XM1060 0.5 kPa)과 산소 결핍·화재는 거의 일어나지 않는다. 물리적으로는 맞다(40 mm 열압력탄은 작다).
- 열압력 효과가 의미 있으려면 수 kg급 탄두가 작은 방에서 터져야 한다(예: 2 kg + 후연소 3 kg, 2×2칸 방에서 준정적 24 kPa, 산소 1%).
- 게임 체감을 키우려면 실내 척도 보정(방 높이·칸 면적을 사람 크기로 보는 계수)이 필요하다. 미결정이다.

### 26.6 검증

- 빌드: Main, Helodrace-CombatExtended 모두 오류 0, 경고 0. DLL은 커밋하지 않았다.
- BallisticsCore 374,154개 검사 통과. `BlastTests.InteriorBlast`를 추가했다:
  - 개활지 무증폭, 벽 반사 ×2
  - 작은 방·밀폐의 준정적 우위
  - 후연소가 기폭파를 바꾸지 않음
  - 산소 한도(Thornton)
  - 열압력만 산소 결핍
- BulletFragmentation 102개 검사 통과.
- 인게임 확인 목록:
  1. M67·MK II, FPV HE, 60mm M720 투하: CE 파편 투사체가 날지 않고 맞은 폰에 "(파편 N개)" 통합 상처가 나는지. 근거리(1~2칸) 살상력이 CE off와 비슷한지.
  2. 헤로드 판 착용 폰이 가상 파편을 맞을 때: 디버그 표시에 `VirtualFragment` 단계와 레이업 판정이 나오는지. 판이 막는지.
  3. 엄폐(모래주머니) 뒤 폰: 일부 파편이 엄폐물에 맞는지. 벽 뒤는 전부 막히는지.
  4. 프레임: 같은 수류탄 연속 투척을 CE 파편(이전 빌드)과 비교한다.
  5. 표적 파편 탄두(가상 파편장 없는 헤로드 포탄): 여전히 CE `Fragment_Small`이 나는지.
  6. 실내 M67·XM1060: 같은 방 폰만 추가 피해를 받는지(개발자 모드 로그 확인). 문을 열면 환기 값이 오르는지. 실외에서는 로그가 없는지.
  7. XM1060 실내: 산소 결핍 hediff·화재가 사실상 생기지 않는지(위 계산과 일치).
  8. 로드 오류 없음(`HD_ThermobaricHypoxia`, `thermobaricAfterburnTntKilograms` 필드).

## 27. B 기록: 그래프 모듈러 화기와 CE (2026-12-02)

§21의 B 항목이다. 절차적 총성·총구 화염, 신규 AR-15(M4A1, M16A1–A4, MK18)의 CE 연결, PMAG 탄창 창을 다뤘다.

### 27.1 Main (중립 훅)

- `GraphWeaponShots.NotifyFired(Verb)`(`GraphWeaponWorldEffects.cs`): "발사 1회" 진입점이다.
  - 그래프 화기는 `CompGraphModularWeapon.NotifyShot`으로 간다. 가동부 순환, 생성 총구 화염·연기, 탄피, 합성 총성(`GraphGunshotAudio`), 탄도 초음속 파열음(`GraphBulletCrack`)이 여기서 나온다.
  - `ProceduralGunfireExtension`이 있는 일반 총·포탑 총은 `ProceduralGunfire.NotifyShot`으로 간다. 그래프 화기가 아닌 무기 29종(`Patches/ProceduralGunfire.xml`: 명사수 무기 대부분, M1917·M2HB 포탑, CROWS, M167 VADS)이 이 경로다.
  - 바닐라 `Verb_LaunchProjectile.TryCastShot` 후행 패치는 이제 이 함수만 부른다. CE off 동작은 같다.
- `ProceduralGunfire.NotifyShot`의 포탑 판정을 `Building_TurretGun`에서 `Building_Turret`로 넓혔다. CE 포탑(`Building_TurretGunCE`)도 포탑 상단 오프셋과 총구 거리를 쓴다. Main 포탑은 모두 `Building_TurretGun`이므로 CE off 동작은 같다.
- `CompGraphModularWeapon`
  - `ExternalMagazine`(정적 `Func<CompGraphModularWeapon, GraphMagazineReading?>`): 탄약을 소유한 통합 모드가 그래프 화기의 탄창(남은 탄 수, 그릴 탄종)을 알려 준다. null을 돌려주면 기존 `MagazineRounds`(개인화기 재장전)를 쓴다. 탄창을 그릴 때마다 묻기 때문에 따로 동기화하지 않는다.
  - `MagazineAmmoShown`: 탄창 스택·PMAG 창에 그릴 탄. 통합 모드가 준 탄이 프레임의 탄약 목록에 있으면 그것, 아니면 `Ammo`. 세계 렌더러와 개조 창의 탄창 스택이 이것을 쓴다.
  - `Changed`(정적 이벤트): 부품·가스 조절·장전 탄이 바뀐 뒤 발생한다(불러오기 제외).
- 테스트: `Source/Tests/ModularGraph/Checks.cs`의 탄약 개수 기대값을 6에서 9로 고쳤다. a1a467cca가 예광탄 3종(M196, M856, M856A1)을 프레임에 넣은 뒤 갱신되지 않아 첫 실패에서 나머지 검사가 돌지 않았다.

### 27.2 Helodrace-CombatExtended

`Source/HelodraceCombatExtended/CEGraphModularWeapons.cs`, `Patches/CombatExtended_HelodGraphAR15.xml`, `Defs/GraphAmmoImagesCE.xml`(모두 새 파일).

- 발사: `Verb_LaunchProjectileCE.TryCastShot` 후행 패치가 성공한 발사마다 `GraphWeaponShots.NotifyFired`를 부른다. `Verb_ShootCE`와 하위 verb는 이 기반 메서드를 한 발에 한 번 부른다(산탄 펠릿은 그 안에서 반복). 하부총열 모드(`CompUnderBarrel.usingUnderBarrel`)에서는 부르지 않는다. 유탄발사기는 자기 verb의 `soundCast`·`muzzleFlashScale`을 쓴다.
  - 결과로 CE에서 그래프 화기뿐 아니라 절차적 총성 무기 29종도 소리가 난다. Main이 시작할 때 이 무기들의 `def.Verbs` 발사음·화염을 끄는데, CE 패치가 넣은 `VerbPropertiesCE`도 그 목록에 있어서 지금까지 CE에서는 무음이었다.
  - `ProceduralGunfireVerbsCE`: CE 명사수 verb(`CompProperties_SharpshooterCE.sharpshooterVerbProps`)는 `def.Verbs` 밖에 있어 Main이 끄지 못한다. 절차적 총성 무기에서 이것의 `soundCast`·`soundCastTail`·`muzzleFlashScale`도 끈다. 안 끄면 명사수 모드에서 바닐라 총성과 절차적 총성이 겹친다.
- AR-15 패치(`CombatExtended_HelodGraphAR15.xml`)
  - 6정 각각의 verb를 CE 소총 verb 1개로 바꿨다. 조준·사거리·연사 수·간격은 각 Main 1번 verb 값 그대로다. 기본 탄은 `Bullet_556x45mmNATO_FMJ`, `soundCast` 없음, `muzzleFlashScale` 0(절차적 총성·화염을 쓴다).
  - `HDG_AR15GraphBase`에 `CompProperties_AmmoUser`(`AmmoSet_556x45mmNATO`, 30발, 2.2초), `CompProperties_FireModes`, `CompProperties_GraphUnderBarrelCE`를 넣었다.
  - `HD_M16FamilyBase`: CE 스탯(조준경 1, 산포 0.1, 흔들림 1.1, 부피 4; M4A1 3.6, MK18 3.2)과 `ToolCE`. Main 명사수 comp는 뺐다(27.4).
- M203A2(`CompGraphUnderBarrelCE : CompUnderBarrel`)
  - CE `CompUnderBarrel` 방식이다. `AmmoSet_HD40x46mm` 1발, 2.4초. verb는 Main M203 verb 값(1.15초, 27.9칸, 최소 2.9칸)과 M79 CE verb의 반동·`ignorePartialLoSBlocker`를 따른다.
  - 전환 버튼은 부품 그래프에 발사기 부품이 달렸을 때만 보인다(`CompGraphModularWeapon.Launcher`). 전환 문구는 CE 기본 번역을 쓴다.
  - 발사기를 선택한 채로 떼면 `Changed`에서 소총으로 되돌리고, 하부총열에 남은 유탄은 꺼낸다.
  - Main의 `Verb_ShootModularUnderbarrel`은 CE verb 목록에서 빠지므로 Main 발사기 버튼(발사·재장전·탄 선택)도 저절로 사라진다.
- 탄창(`GraphMagazineBridgeCE`)
  - `ExternalMagazine`에 `CompAmmoUser.CurMagCount`·`CurrentAmmo`를 연결했다. 하부총열 모드에서는 CE가 소총 탄을 맡겨 두는 `mainGunMagCount`·`mainGunLoadedAmmo`를 읽는다.
  - CE 탄 → 그래프 탄 이미지는 `GraphAmmoImageMapDef`(XML)가 정한다: `Ammo_HDM855A1`→M855A1, FMJ→M855, AP→M995, HP→MK262. 목록에 없는 탄(소이·고폭·날개안정)은 소총에 선택된 탄 이미지로 그린다.
  - `CompAmmoUser.MagSize` 후행 패치: 장착한 탄창 부품의 `Performance.Capacity`(20·30발 등). 하부총열 모드에서는 CE 값.
  - `Changed`: `MagazineCapacity` 스탯 캐시를 지우고, 작은 탄창으로 바꾸면 넘친 탄을 소지품(없으면 바닥)으로 꺼낸다.
- §20의 경계 그대로다. CE에서는 `PersonalReload.ExternalAmmunitionOwner`가 참이라 Main 재장전·복합탄창은 꺼지고 `MagazineRounds`는 null이다. 탄창 창은 `CompAmmoUser`만 본다.

### 27.3 부품 그래프 스탯 → CE

Main에서도 그래프 성능(`GraphWeaponPerformance`)은 verb 스탯을 바꾸지 않는다. 탄창 용량(개인화기 재장전)과 연사 속도(가동부 애니메이션·총성)만 실제로 쓰인다. 그래서 이번에는 탄창 용량만 CE로 넘겼다. 나머지는 확장점만 있다.

| 그래프 값 | CE 대상 | 상태 |
|---|---|---|
| `Capacity`(탄창 부품) | `CompAmmoUser.MagSize` | 연결 |
| `Burst`(방아쇠 뭉치: 반자동·점사·자동) | `CompFireModes` 사격 모드, verb `burstShotCount` | 남음. Main verb도 아직 고정값(3·6발)이다. 연결하려면 `Changed`에서 인스턴스 verb props 복제본을 바꾸고 `InitAvailableFireModes()`를 다시 불러야 한다. 명사수·하부총열과 같은 교체 순서 문제가 있다. |
| `RoundsPerMinute`(가스·버퍼) | `TicksBetweenBurstShots` 스탯 | 남음. Main verb 간격과 함께 정한다. |
| `CycleChance`(신뢰도) | CE 기능고장 | 남음. Main에도 실제 고장 처리가 없다(개조 창 표시만). §21.3 H 편집기의 기능고장 대처와 함께 설계한다. |
| `MassKg` | `Mass`·`Bulk` | 남음. Main `Mass`도 Def 고정값이다. |
| 광학·가늠자·총열 길이 | `SightsEfficiency`·`ShotSpread`·`SwayFactor` | 남음. 트리 모듈러의 `ModularWeaponConvertedStats`에 해당하는 그래프 쪽 계산이 아직 없다. |

### 27.4 결정과 남은 일

- **AR-15의 명사수 모드는 CE에서 끈다.** `CompSharpshooterCE`와 `CompUnderBarrel`이 둘 다 `PrimaryVerb.verbProps`와 `CompFireModes.props`를 바꾼다. 한 무기에서 둘을 함께 쓰려면 교체 소유권을 하나로 묶는 설계가 필요하다. 이번에는 Main comp를 패치에서 빼서 시작 게이트 경고에도 나오지 않는다.
- CE AI는 `CompUnderBarrel`을 스스로 전환하지 않는다(CE 코드에 AI 쪽 호출이 없다). NPC는 CE에서 M203을 쓰지 않는다. Main의 습격대 발사기 사용(`LauncherSafe`)에 맞춘 AI 전환은 후속 작업이다.
- 하부총열 모드에서 세계 렌더러의 M203 장전 표시(`launcherRound`)는 Main 발사기 comp 상태를 그대로 본다. CE 하부총열 탄 수와 묶지 않았다.
- CE 조명 판정(`LightingTracker.Notify_ShotsFiredAt`)은 verb `muzzleFlashScale`을 쓴다. 절차적 총성 무기는 이 값이 0이라 CE의 야간 총구 화염 노출이 없다. 값을 살리면 바닐라 화염 플렉이 생성 화염과 겹친다. 필요하면 CE 판정만 따로 넣는 후행 패치를 만든다.
- CE off에서 Main M203 verb(`Verb_ShootModularUnderbarrel`, `Verb_LaunchProjectile` 계열)도 그래프 화기의 `NotifyShot`을 타서 소총 총성이 유탄 발사음과 함께 난다. 이번 범위(CE off 동작 불변) 밖이라 고치지 않았다.
- 개조 창의 탄약 애니메이션(약실 탄, 탄창 교체 연출)은 여전히 `comp.Ammo`를 그린다. CE에서는 개조 창의 탄약 칸이 숨겨지므로(`GraphAmmo.CombatExtendedActive`) 탄창 스택만 CE 탄을 따른다.

### 27.5 검증

- Main, Helodrace-CombatExtended 빌드 오류 0.
- `Source/Tests/ModularGraph` 실제 1.7 검사: 349개 통과, 실패 0(COMPLETE). 첫 재실행에서 LANCE 원거리 검사가 "coupling" 프레임을 놓쳐 한 번 실패했다. 이 변경이 닿지 않는 LANCE 전용 효과의 프레임 샘플링 문제로 보이며 재실행에서는 통과했다.
- 인게임 확인(CE on):
  1. M4A1·M16A2로 사격: 절차적 총성, 초음속 파열음, 생성 총구 화염·연기, 탄피가 나오고 바닐라 총성·화염은 없는지. 점사·자동 사격 모두.
  2. M1919A6, M1911 등 절차적 총성 무기와 M2HB 포탑: 이제 소리가 나는지, 명사수 모드에서 총성이 겹치지 않는지. 포탑은 화염이 총구 쪽에 생기는지.
  3. PMAG 창: 쏠 때마다 창에 보이는 탄이 줄고, CE 재장전 후 다시 차는지. CE 탄약 메뉴에서 AP로 바꿔 장전하면 M995 이미지로 바뀌는지.
  4. 개조 창에서 20발 탄창으로 바꾸면 CE 장탄 표시가 20/20이 되고 넘친 탄이 소지품으로 가는지.
  5. 발사기 부품이 없는 M4A1에는 하부총열 버튼이 없고, M203A2를 달면 생기는지. 전환 후 40mm 탄 장전·발사(유탄 발사음, 소총 총성 없음), 다시 소총으로 돌아오면 소총 장탄 수와 탄창 창이 그대로인지.
  6. 하부총열 모드에서 M203A2를 떼면 소총으로 돌아오고 유탄이 소지품으로 오는지.
  7. 저장·불러오기 후 2·5번 상태가 유지되는지.
  8. 로드 로그에 `CombatExtended_HelodGraphAR15.xml` 패치 실패, `GraphAmmoImageMapDef` 참조 오류가 없는지. 명사수 게이트 경고에 AR-15가 없는지.

## 28. G 기록: CROWS II 원격 무장 체계와 CE (2026-12-02)

§21의 G 항목이다. §24.6 메모를 따랐다.

### 28.1 Main(9d4d25854)

Main 코드에는 CE 이름이 들어가지 않는다.

- 중립 인터페이스 `ICrowsStation`(`ModernWar/CrowsWeaponMount.cs`). 구현 클래스는 `Building`이어야 하고 `IThingHolder`(설치 자재 보관)다.
  - `Mount`, `Computer`(컴퓨터만 설정), `CrowsTop`, `CanFireNow`, `StopRemoteFire()`.
  - `FitGun(Thing)`: 내부 총을 새 총으로 바꾸고 옛 총을 없앤다.
  - `NotifyWeaponInstalled()`: `InstalledWeapon`이 정해진 뒤 탄약 급탄·그래픽을 갱신한다.
  - `FillAmmunition()`: 맵 생성 시 다른 세력 거치대의 탄을 채운다.
- 설치 상태를 `CrowsWeaponMount` 클래스로 옮겼다(선택 무장, 반입 자재, 작업량, 저장, 버튼, 점검 문자열, 해체·포획 시 정리). 저장 키는 그대로다. `Building_Crows`는 기존 공개 멤버를 이 객체로 넘긴다.
- `Building_Crows` 타입을 직접 쓰던 곳을 인터페이스로 바꿨다: `Building_CrowsComputer`(연결 대상은 `Building`, `LinkedStation`), 연결 버튼, 설치 작업(`WorkGiver_InstallCrowsWeapon`, 자재 운반·설치 JobDriver), `CompCrowsGraphic`, 날씨 명중 보정, 사수 명중(`HeavyMachineGunAccuracy.Gunner`), HIGH 접촉 무선국 맵 생성(감시 카메라, 거치대 배치·무장·탄 채우기).
- CE off 동작은 바뀌지 않는다. `Building_Crows`의 탄약은 전처럼 `CompCrowsAmmo`(강철)다.
- `Source/Tests/Crows`가 이 작업 전부터 컴파일되지 않았다. 설치 미리보기, 복합탄띠, 질량 스탯, 거치 장치 스텁이 없었고, 테스트가 `weaponMass`를 읽지 않아 설정 오류로 멈췄다. 스텁(`SharedStubs.cs`)과 읽기를 고쳐 다시 통과한다.

### 28.2 Helodrace-CombatExtended(1a413e6)

`Source/HelodraceCombatExtended/CECrows.cs`, `Patches/CombatExtended_HelodCrows.xml`(모두 새 파일).

- `Building_CrowsCE : Building_AnimatedTurretGunCE, ICrowsStation`. 그래서 `IAnimatedTurret`·`ITurretTargetReset`도 구현한다.
  - 사격 조건은 Main과 같다(무장, 전원, 연결된 컴퓨터에 앉은 조작수). 조건이 깨지면 매 틱 조준·예열·연사를 끊는다. `TryStartShootSomething`이 표적 획득을 막고, `Verb_CrowsCE`(`Verb_ShootCE` 파생)가 발마다 다시 확인한다. 발사하면 `CompCrowsGraphic.NotifyShotFired`(M2 총열 후퇴)를 부른다.
  - 강제 표적: CE는 조작수가 있는 포탑에만 허용한다. 이 거치대는 무장했고 플레이어 소유면 허용한다(Main과 같다).
  - 무장 설치(`FitGun`): CE 포탑은 총(`gunInt`)과 캐시한 comp(`compAmmo`, `compFireModes`, `compChangeable`)를 private으로 둔다. 리플렉션으로 바꾸고 `InitGun`을 다시 불러 동사 시전자·연사 종료 콜백과 `CompAmmoUser.turret`을 잇는다. 옛 총에 장전된 탄은 CE 탄약으로 바닥에 내린다(빈 거치대에서만 설치하므로 실제로는 없다). 새 총은 빈 탄창으로 온다(Main처럼 공짜 탄 없음).
  - 재장전: 조작수가 포탑 옆에 있지 않으므로 CE의 무인 포탑 경로다. 정착민이 CE 포탑 재장전 작업(`WorkGiver_ReloadTurret`)으로 채운다. 인접 자동 장전기도 쓴다.
  - 질량: Main은 무장 질량을 `CompCrowsAmmo`에서 더했다. CE에서는 그 comp를 빼므로 `CompCrowsWeaponMassCE`가 더한다.
- 패치
  - 거치대: `thingClass` 교체, `CompProperties_CrowsAmmo`·`CompProperties_MixedBelt` 제거, 질량 comp 추가, `Bulk` 60, `AimingAccuracy` 1.0(안정화 조준기, 사수 없음) **[게임]**, `ai_combatDangerous`.
  - 빈 거치대 총: 비활성 CE 동사(사거리 0, `Bullet_50BMG_FMJ`).
  - 무장 네 종. 탄창 크기는 Main의 급탄 용량을 그대로 썼다 **[게임]**. 연사 수·간격·최소 사거리·발사음은 Main 값이다. 사거리는 CE 대응 화기 값이다. 조준경 효율 2.0, 반동은 거치 패턴으로 낮췄다 **[게임]**.

| 무장 | CE 탄약 세트 | 탄창·장전 | 사거리 | 비교 |
|---|---|---|---|---|
| M2HB QCB | `AmmoSet_50BMG` | 100발·8초 | 70 | 헤로드 M2HB 거치대 CE 값 |
| Mk 19 | `AmmoSet_40x53mmGrenade`(CE 고속 유탄: HE, 시한신관 HE, HEDP, EMP, 연막) | 48발·10.9초 | 55(최소 5.9) | CE ADE GLT(40×53) |
| M240B | `AmmoSet_762x51mmNATO` | 200발·7초 | 62 | 헤로드 M60E3 CE 값 |
| M249 | `AmmoSet_556x45mmNATO` | 200발·6초 | 55 | |

  - Mk 19가 CE 40×53 mm 세트를 쓰므로 Main `HD_40mmHV_Proj`(§16.2에서 남긴 바닐라 투사체)는 CE에서 쓰이지 않는다. Main Def는 그대로 둔다.
- §20 복합탄띠 판단: **CE에서는 옮기지 않고 후속으로 남긴다.**
  - CE `CompAmmoUser`는 탄창 하나에 탄종 하나(`currentAmmoInt`)만 담는다. 순차 탄띠를 하려면 발마다 탄종을 바꾸는 패치(`CurAmmoProjectile`, `Notify_ShotFired`)만으로는 부족하다. 여러 탄종을 비율대로 싣는 장전 작업(CE `JobDriver_ReloadTurret`은 탄종 하나만 가져온다), 탄종이 섞인 탄창의 하역(`TryUnload`), 탄약 버튼 UI, 저장이 모두 바뀐다.
  - 이번에는 CE 표준대로 플레이어가 탄종 하나를 고른다(CE 탄약 버튼). M2HB 거치대(§24)와 같은 상태다.
  - 옮긴다면 CE 포탑 전체(M2HB, M167, CROWS)에 공통으로 하는 별도 작업이다. Main `MixedBeltExtension`·`CompMixedBelt.SequenceFor`를 순서 정의로 그대로 쓸 수 있다.

### 28.3 검증

- 빌드: Main, Helodrace-CombatExtended 모두 오류 0, 경고 0. DLL은 커밋하지 않았다.
- `Source/Tests/Crows`: 통과(연결·조작수 전용 사격, 제어 상실 시 연사 중단, 네 무장 자재·작업 설치, 취소·환불, 대기 상태 저장, 무장 그래픽·동사, 거치대별 탄약 분리, 설치 작업). `Verify-GameApi.ps1`(실제 1.7 API 대조)도 통과.
- xpath 검사(§16.3 스크립트): 840개 연산 중 실패 1개. 이 작업 것이 아니다(§24.5와 같은 `CombatExtended_HelodRevolverReload.xml`의 `ReloadSpeed/parts`). 패치 적용 뒤 거치대 클래스·comp 목록과 총 다섯 종의 동사 클래스·기본 탄·탄약 세트·탄창·아이콘을 확인했다. 참조한 CE 탄약 세트 4종과 기본 탄 4종이 모두 있다.
- 인게임 확인 목록(CE on):
  1. 로드 로그: `CombatExtended_HelodCrows.xml` 패치 실패, `Building_CrowsCE`·`Verb_CrowsCE` 형식 오류, `Gun ... referenced before PostMake` 경고가 없는지.
  2. 새 거치대: 무장 없음 표시, 무장 선택 버튼, 자재 반입·설치 작업이 Main과 같은지. 설치가 끝나면 총 층이 바뀌고 CE 탄약 버튼(탄종 선택, 장탄 0/용량)이 생기는지.
  3. 재장전: 정착민이 CE 재장전 작업으로 맞는 탄을 가져와 채우는지. Mk 19는 40×53 mm 탄종(HE, HEDP 등)을 고를 수 있는지.
  4. 원격 조작: 컴퓨터 연결 전, 연결 후 조작수 없음, 조작수가 걷는 중에는 쏘지 않는지. 앉으면 자동 표적 획득·강제 공격이 되는지. 사격 중 조작수가 일어나거나 전원이 끊기면 연사가 바로 멈추는지.
  5. 그래픽: 회전 상단 위 무장 층, M2 총열 후퇴, 발사 시 절차적 총성(M2·M240B·M249).
  6. 탄이 떨어지면 사격을 멈추고 재장전 작업이 생기는지. 조작수가 앉아 있어도 정착민 재장전이 되는지.
  7. 해체: 장전된 탄이 바닥에 떨어지는지(CE 해체 하역). 설치 중 해체하면 자재가 돌아오는지.
  8. 저장·불러오기: 설치된 총, 장탄 수, 컴퓨터 연결, 설치 대기 자재가 유지되는지.
  9. HIGH 접촉 무선국 맵: 적 CROWS가 무장·장전된 상태로 생기고, 컴퓨터 요원이 앉으면 쏘는지. 감시 카메라 탐지가 되는지.
  10. 미니화한 거치대 질량에 무장 질량이 더해지는지.
- 남은 문제:
  - CE 명중은 조작수 기술을 보지 않는다. CE는 `CompMannable` 조작수만 사수로 보므로 원격 조작수의 사격 능력·Main 사수 공식(`HeavyMachineGunAccuracy`)과 날씨 70% 경감(`Patch_CrowsWeatherAccuracy`, 바닐라 `ShotReport`)이 CE 사격에는 걸리지 않는다. 거치대 `AimingAccuracy`가 대신한다. 필요하면 CE `ShooterPawn`이나 조준 계수에 조작수를 연결하는 후행 패치를 따로 단다.
  - 복합탄띠(28.2)는 후속이다.


## 29. M 기록: 미사일 지붕 충돌·Javelin 근거리·Hellfire 품목·표적 획득 대 CE 월드맵 포격 (2026-12-03)

§21.2의 M 항목이다. 두 저장소 모두 `main`, 자기 파일만 경로 지정 커밋, DLL은 커밋하지 않았다.

### 29.1 지붕에 맞아도 사라지지 않음 (`GuidedMissileCE`)

- 원인: CE `ProjectileCE.CheckCellForCollision`은 맨 앞에서 칸의 최고 엄폐 높이가 투사체 높이(`min(LastPos.y, ExactPosition.y)`)보다 낮으면 바로 `return false`한다. 지붕 판정(`TryCollideWithRoof`)은 그 뒤에 있다. 엄폐보다 높이 나는 투사체는 지붕 칸을 지나가도 지붕 판정이 한 번도 돌지 않는다. 다이브 미사일(로프트 15칸)이 정확히 그 경우다. 미사일은 지붕 슬래브를 뚫고 내려가 지붕 아래 지면까지 날거나 계속 날았다.
- 수정(`CEGuidedMissiles.cs`, `TryStrikeRoof`): 기체 모델이 한 틱 움직인 선분(`before → state.Position`)을 0.1칸 간격으로 나누어, 지붕 칸에서 슬래브(`WallCollisionHeight`=2 위로 지붕 두께)와 겹치는 첫 점에서 `landed = true; Impact(null)`을 부른다. 슬래브 두께는 CE `CE_Utility.GetBoundsFor(cell, roof)`와 같다(천연·두꺼운 지붕은 배수 적용, 최소 0.1). `LastPos`는 이동 방향의 반대쪽에 두어 리졸버가 진입 방향을 읽는다. CE의 `ignoreRoof`(지붕 아래에서 높이 쏜 투사체)는 그대로 따른다.
- 착탄은 항상 `CEWarheadResolver.Detonate`를 거치므로 직격 → CE 폭발·파편이 지붕 위에서 난다. 그 뒤 `base.Impact`가 미사일을 없앤다.
- 지붕 아래에서 쏘면 상승하다 천장에서 터지는 규칙(§17.3)은 CE 자체 판정이 낮은 높이에서 맡으므로 그대로다.

### 29.2 FGM-148 근거리(10–20칸)

- 재현: 실제 Def 값(`poweredSpeed` 없음 → 투사체 속도 50칸/초 = 0.833칸/틱, 하중 12 G, 제어 속도 0.45)을 `MissileFlightModel`에 넣었다(`Source/Tests/BallisticsCore/MissileFlightTests.cs`, `JavelinShortRange`). 10칸 표적에서 강하는 일찍 시작되지만(`diving` true) 최고 3.7칸에서 표적 위를 지나쳐 19칸 밖 지면에 떨어졌다. Main(CE 없음)도 같은 기체값이라 똑같이 지나친다. CE 높이 단위 환산(§17.3)과는 무관하다.
- 원인: 선회 반경 `R = v²/(maxLoadG·g)`는 제어 속도 위에서 속도 제곱에 비례한다. 0.833칸/틱에서 R ≈ 14.4칸이라, 18° 상승으로 나온 미사일이 −60° 강하로 꺾을 선회 거리(`R(sin18°+sin60°)` ≈ 17칸)와 높이(손실 7칸 이상)가 10–20칸 사거리 안에 없다. 기존 검사는 `PoweredSpeed = 0.5`로 돌아서 이 차이를 보지 못했다.
- 수정(Main `Defs/ColdWar/Items/Weapons_ColdWar.xml`): `HD_FGM148_Proj`에 `poweredSpeed` 0.4(24칸/초)를 지정했다. CE 쪽 Def는 같은 `GuidedMissileExtension`을 쓰므로 함께 바뀐다(CE 패치의 표기 속도도 24로 맞췄다). 로프트·강하각·탐색기는 손대지 않았다.
- 검증: `JavelinShortRange`가 10·12·15·20·30·45칸을 모두 위에서 맞힌다. 기존 `JavelinTopAttackScale`(12–79칸, 정점 15칸 이하, 장거리 정점 13.5칸 이상) 통과. `BallisticsCore` 전체 통과.
- 남은 점: 선회 한계는 모델 규칙이라 속도를 올리면 근거리가 다시 막힌다. 속도를 올릴 때는 `JavelinShortRange`를 같이 돌린다.

### 29.3 AGM-114K·L 품목이 게임에서 사라짐

- 원인: CE `AmmoBase`는 `menuHidden`과 `destroyOnDrop`이 모두 true이고, `AmmoInjector.InjectAmmos`가 이를 푸는 대상은 총의 `ammoSet`에 든 탄약뿐이다. `AmmoSet_HDAGM114`는 §17.2에서 "그 세트를 쓰는 총이 없다"고 정해 만들었다. 그래서 Hellfire 두 품목이 CE `HeavyAmmoBase`를 이어받으면서 디버그 메뉴에서 숨겨지고, 바닥에 놓이는 순간 삭제되는 상태가 되었다. FGM-148 탄은 Javelin의 `ammoSet`이 있어서 영향이 없었다.
- 탄종 분류 커밋(CE `4232539`)은 무관하다. 그 커밋이 바꾼 것은 XM1060·WP·M651·스펀지 등의 `ammoClass`뿐이고 Hellfire를 건드리지 않았다.
- 수정(`Patches/CombatExtended_HelodOrdnance.xml`): `HD_AGM114K_Missile`·`HD_AGM114L_Missile`에 `menuHidden` false, `destroyOnDrop` false를 더했다.

### 29.4 표적 획득(`TargetAcquisition`) 대 CE 월드맵 포격

겹치는 곳(정적 분석):

| 항목 | Main 쪽 | CE 쪽 |
|---|---|---|
| 포 산포 | 획득 지점이 `Verb_LaunchProjectile.TryCastShot`·`GetForcedMissTarget`·`GetForceMissFactorFor`, `LongRangeFireUtility.ScatterCell`을 건드려 사수 계수를 1로 두고 탄착점을 오차만큼 민다 | `Verb_ShootMortarCE.ShiftVecReportFor`(거리·날씨·조명·연막)와 `ArtilleryMarker`(표지가 있으면 산포 ×0.5, 날씨·조명 ×0.25)가 산포를 정한다 |
| 월드맵 | `CompLongRangeFire`(ToT, MRSI, 포다리·포신 방열, 인카운터 맵 간 포격) | `Command_ArtilleryTarget`, `Building_TurretGunCE.TryAttackWorldTarget`, `TravelingShell` |
| 표적 지정 | 작업자가 지점을 골라 측정(품질 × 작업자 계수, 반경 `(1−품질)×20`칸) | 표지·`GlobalTargetInfo` |

현재 상태: CE 박격포·곡사포 건물은 `Building_TurretGunCE`이고 `CompLongRangeFire`는 이미 뺐다(§11.3). CE 포 verb(`Verb_ShootMortarCE`)는 `Verb_LaunchProjectileCE` 계열이라 Main의 획득 패치 대상(`Verb_LaunchProjectile`)을 타지 않는다. 즉 CE에서는 둘이 충돌하기 전에 획득 지점이 아무 포에도 닿지 않는다. 명령만 살아 있어 측정을 해도 효과가 없다.

| | CE 월드맵 포격 유지 | Main 획득·장거리 포격 유지 |
|---|---|---|
| 잃는 것 | 획득 품질·오차 체계, ToT·MRSI, 포다리 방열 순서, 인카운터 맵 간 포격(Main 방식) | CE 날씨·조명 편차, 표지(`ArtilleryMarker`), 월드맵 타일 포격 |
| 구현량 | 작음: 획득 명령을 CE에서 끈다(아래) | 큼: CE 포에 맞춘 `CompLongRangeFire`(1300줄, `Building_TurretGun`·바닐라 장전 전제)와 획득 산포를 `Verb_ShootMortarCE`에 이식, CE 월드맵 UI 차단 |
| 레이저 지시 | 유지(CAS·AGM-114K가 씀) | 유지 |

결정(사용자, 2026-12-03): **CE 월드맵 포격 유지.**

구현:
- Main `TargetAcquisition.DisabledReason`(`Func<string>`, 기본 null): 값을 돌려주는 동안 `Command()`가 만드는 `표적 획득` 명령(휴대 장비·FPV·RQ-11·MQ-1 모두 같은 함수)이 비활성으로 보이고 이유를 표시한다. Main 코드에 CE 이름은 없다.
- 어댑터 `CEMortarSupportBootstrap`이 `DisabledReason`을 채운다. 안내 문구는 `Languages/*/Keyed/HelodraceCE_Acquisition.xml`(`HD_AcquireOffCE`, 영어·한국어).
- 레이저 지시(`LaserDesignation`)는 건드리지 않았다. CAS(SCR-300)·AGM-114K는 그대로 레이저 점을 쓴다.
- CE 없이 Main만 켜면 동작은 이전과 같다.

### 29.5 검증

- Main `BallisticsCore` 테스트 전체 통과, Main·어댑터 빌드 오류 0, 경고 0. `xpath_check.py`는 저장소에 없어 돌리지 못했다. 바뀐 XML(CE 패치의 값 추가 두 곳, Main Def의 `poweredSpeed` 한 줄, Keyed 두 개)은 XML 파싱만 확인했다.
- 인게임 확인 목록:
  1. 다이브 미사일(Javelin)로 지붕 있는 건물의 지붕 아래 표적을 쏜다. 지붕 위에서 터지고 미사일이 사라지는지. 지붕을 비스듬히 스쳐 지나는 경우(건물 가장자리)도 확인한다.
  2. 같은 미사일을 지붕 없는 표적에 쏜다. 이전과 같은지. 지붕 아래에서 쏘면 천장에서 터지는지(§17.3 4).
  3. Javelin을 10·15·20칸 표적에 쏜다. 위에서 맞는지. 30칸 이상과 70칸 장거리도 이전처럼 맞는지. 비행 속도가 이전보다 느려 보이는 것은 정상이다.
  4. Hellfire K·L: 디버그 메뉴 스폰에 나오는지, 바닥에 놓아도 남는지, MQ-1이 8칸 안에서 레일에 장전하는지, 유폭하는지.
  5. 표적 획득 명령이 CE에서 비활성으로 보이고 안내가 나오는지. 레이저 점 지시와 CAS 유도는 그대로인지.
  6. CE 박격포 월드맵 포격이 이전처럼 동작하는지(§24 6번과 같이).

## 30. 2차 인게임 검토 (2026-12-03)

사용자 2차 검토 결과다. §21과 같은 방식으로 항목마다 담당 세션을 정했다(§13 규칙 그대로: 같은 체크아웃 `main`, 자기 파일만 경로 지정 커밋, DLL은 계획 세션이 묶음마다 빌드). 각 세션은 끝날 때 §31 이후 빈 번호로 기록 절을 추가한다.

### 30.1 판정 (1차 수정분)

| 항목 | 결과 | 담당 |
|---|---|---|
| 절차적 총성·총구 화염(§27) | 작동 | — |
| 고정화기 사격각 제한(§24) | 작동 | — |
| 파편화·EPR(§26) | 작동 | — |
| AR-15 탄창 창 연동(§27) | 작동 | — |
| 탄종 분류(§23) | 소총탄 계열 분류 추가 필요 | P |

### 30.2 개별 문제

| 항목 | 원인 추정(정적) | 담당 |
|---|---|---|
| CE 방패로 바꾼 뒤 신체 결손으로 방패를 못 낌 | CE 패치가 방패 `bodyPartGroups`를 `LeftShoulder`로 바꿈. 헤로드 몸(`HD_HelodBody`)에는 그 부위 그룹이 없음 | N |
| 가방이 안 껴짐. 등 장비 공통 처리 필요 | CE 배낭은 `Backpack` 층. 헤로드 등 장비(SCR-300 무전기 `Belt`+`HD_FieldRadio`, 화염방사기 연료통 등)와 층·태그가 겹치거나 헤로드 몸에서 막힘 | N |
| 야투(야간 투시) 호환 | 헤로드 NVG(`HD_MH_Slot_NightVision` 모듈 헬멧 슬롯 등)에 CE `NightVisionEfficiency` 연결 없음 | N |
| 패닝을 지향사격(CE 스냅샷) 고정으로 | `CESharpshooter`의 패닝 대체 사격이 CE 조준 모드를 따름 | Q |
| 근접 공격 호환 | 헤로드 근접 무기·종족 도구 중 CE `ToolCE`(관통값) 변환이 빠진 것 | R |
| 기총소사 탄이 기총이 아닌 곳에서 나감 | `CECasSupport`가 탄을 CE 높이 12칸(`StrafeShotHeight`)에서 발사. CE는 높이를 화면 위쪽으로 그려 기체 그림과 어긋남 | S |

### 30.3 세션

N 착용 장비: 방패·등 장비·야간 투시(Opus) · P 소총탄 분류(Sonnet) · Q 패닝 지향사격 고정(Sonnet) · R 근접 공격(Sonnet) · S 기총소사 발사 위치(Sonnet).

## 31. P 기록: 소총탄 계열 탄종 분류 (2026-12-03)

§30의 P 항목이다. 헤로드가 CE에 올려 둔 소총·기관총탄과, CE 모드에서 헤로드 소총이 실제로 쏘는 CE 탄을 전수 조사했다.

### 31.1 조사 결과: CE에서 소총탄이 어디서 오는가

CE 모드에서 Main의 `HD_Ammunition_*` 탄(M193, M855, M995, MK262, MK318, M198, M948, M993, M1158, MK316, MK319, M80A1, 예광탄 M196·M856·M62·M959 등)은 쓰이지 않는다. 헤로드 소총·기관총은 CE `AmmoSet_556x45mmNATO`·`AmmoSet_762x51mmNATO`·`AmmoSet_300AACBlackout`를 쓰고, 그래프 모듈러 화기의 탄창 그림만 `GraphAmmoImageMapDef`로 Main 탄 그림에 연결한다(§27).
CE 세트의 탄은 FMJ(`FullMetalJacket`), AP(`ArmorPiercing`), HP(`HollowPoint`), 소이(`IncendiaryAP`), HE(`ExplosiveAP`), Sabot(`Sabot`)으로 이미 나뉘어 있다. CE 원본 탄 Def는 바꾸지 않는다(모든 CE 화기에 영향).
따라서 분류를 정할 수 있는 탄은 **헤로드 어댑터가 직접 정의한 탄**뿐이다.

| 탄 | 전 | 판단 | 후 |
|---|---|---|---|
| 5.56 M855A1 (`Ammo_HDM855A1`) | `ArmorPiercing` | AP로 보이면 "철갑탄"이 되어 EPR(§26)의 파편 1개 규칙과 어긋나고, CE에서 같은 AP 목록에 섞인다. 새 분류 | **`HD_EnhancedPenetrator`** |
| .300 BLK TACTX (`Ammo_HD300BLKTACTX`) | `HollowPoint` | 확장탄이라 HP가 맞다 | 유지 |
| .30-40 크라그 FMJ·AP·HP | `FullMetalJacket`·`ArmorPiercing`·`HollowPoint` | 맞다 | 유지 |
| .44 캡앤볼, .58 미니에 | `MusketBall` | §23에서 이미 정리 | 유지 |

CE 세트 탄과 Main 탄의 대응(그래프 이미지 표기): FMJ→M855, AP→M995, HP→MK262, M855A1→M855A1. 이 대응은 그림만 정한다.
CE에 대응이 없어 **분류 대상이 없는 것**(Main 소총 탄종): M193, MK318, M198 듀플렉스, M948·M959 SLAP, M993·M1158 7.62 AP, MK316·MK319 7.62 매치·OTM, M80A1 EPR(7.62), 예광탄 전부, 아음속탄, 연습탄. CE 모드에는 해당 탄 아이템이 없다. 새로 만들면 그때 분류를 정한다. CE 7.62 HP는 `HD_Bullet_76251MK319_Proj` 파편화 출처(§26.1)로 이미 묶여 있다. 새 탄 아이템은 이 세션 범위가 아니다.

### 31.2 새 분류 (`Defs/Ammo/AmmoCategories_HelodCE.xml`, 한국어는 `DefInjected/CombatExtended.AmmoCategoryDef/HelodraceCE_AmmoCategories.xml`)

| defName | 영어 label / short | 한국어 label / short | 쓰는 탄 |
|---|---|---|---|
| `HD_EnhancedPenetrator` | enhanced performance / EPR | 강화 성능탄 / EPR | 5.56 M855A1 |

설명은 영어·한국어로 같이 썼다. `advanced` 아님.

### 31.3 코드 연결 (EPR이 §26과 어긋나지 않게)

`CEBallisticScope.ClassOf`가 ammoClass 이름으로 탄심 등급을 정한다. 새 분류는 이름이 낯설어 기본값(연질)으로 떨어지므로, `HD_EnhancedPenetrator`를 `ArmorPiercing`과 같은 경강(`HardSteel`)으로 넣었다. 그래서 M855A1의 방탄 판정은 전과 같고, 파편화 출처 연결(`Bullet_HDM855A1` → `HD_Bullet_556M855A1_Proj`, 파편 1개)은 투사체 기준이라 바뀌지 않는다.

### 31.4 사라지는 탄약 점검

- `Ammo_HDM855A1`의 ammoClass가 가리키는 `HD_EnhancedPenetrator`는 같은 어댑터의 Defs에 정의되어 있고(로드 순서 무관: 같은 Def 단계), 5.56 세트 연결 패치(`CombatExtended_HelodModularWeapons.xml`)는 ammoClass와 무관하게 탄을 목록에 넣는다. 제작 레시피 `MakeAmmo_HDM855A1`·그래프 이미지 대응도 Def 이름 기준이라 영향 없다.
- 헤로드 CE Defs·Patches가 쓰는 ammoClass는 모두 CE 분류 파일 또는 `AmmoCategories_HelodCE.xml`에 있다(§23.4의 17종 + 이번 1종). 없는 이름이 가리켜져 탄이 사라지는 사례는 없다.

### 31.5 검증

- 바뀐 XML 3개 파싱 통과. 어댑터 빌드 오류 0, 경고 0(출력은 임시 폴더, DLL은 커밋하지 않았다).
- 이 세션에서는 게임을 돌리지 않았다.

### 31.6 인게임 확인 목록

1. 로드 로그에 `Could not resolve cross-reference ... AmmoCategoryDef`가 없는지.
2. M855A1이 5.56 탄약 선택(CE 탄약 버튼)과 제작대 목록에 그대로 나오는지. 분류 표시가 "강화 성능탄"(EPR)인지, AP 목록에 섞이지 않는지.
3. M855A1 폰 사격: 주 상처 옆에 파편 상처 1개, SAPI 관통 시 파편화 감소(§26.2)가 그대로인지. 철갑 AP 5.56과 방탄 관통이 비슷한지.
4. TACTX가 .300 BLK 선택에 "hollow point"로, 크라그 3종이 전처럼 나오는지.
5. 한국어 번역에서 새 분류 라벨·설명이 보이는지.

### 31.7 남은 문제

- Main의 소총 탄종 중 CE 아이템이 없는 것(7.62 EPR M80A1, 예광탄, 매치탄, 아음속, 프랜저블, 연습탄)을 CE에 올릴지는 별도 결정이다. 올린다면 매치탄은 분류 `HD_MatchBullet` 같은 새 이름이 필요하고, 예광탄은 CE `Tracer` 분류가 없어 새로 만들어야 한다.

## 32. Q 기록: 패닝 지향사격 고정 (2026-12-03)

### 32.1 변경

- 어댑터 `CompProperties_SharpshooterCE`에 `lockSnapshotAim` 플래그를 추가했다. 켜진 무기는 명사수 대체 모드(패닝) 동안 CE 조준 모드가 `AimMode.Snapshot`(한국어 CE 번역 '지향 사격')으로 고정된다. 콜트 SAA, 콜트 1860, S&W 모델 3 패치(`CombatExtended_HelodWeapons.xml`)에 지정했다. Main 코드는 바꾸지 않았다.
- 고정 방식: 대체 모드 쪽 `CompFireModes.AvailableAimModes`를 `Snapshot` 하나로 줄이고 `CurrentAimMode`를 `Snapshot`으로 맞춘다. 조준 사격·제압 사격 선택이 사라지므로 AI·다른 코드가 조준 모드를 바꿔도 목록에 없어 적용되지 않는다. `Sync()`(60틱마다 및 모드 변경 때)도 어긋난 값을 되돌린다.
- 복귀: 일반 모드를 떠날 때 기존 로직이 사용자가 고른 조준 모드를 `normalAimMode`에 저장하고, 일반 모드로 돌아오면 그대로 복원한다. 고정은 복원 뒤에 적용되며 대체 쪽 값은 저장하지 않으므로 일반 모드 선택이 덮어써지지 않는다. 저장·불러오기도 같은 필드를 쓴다.
- 표시: `CompFireModes.GenerateGizmos` 후처리 패치가 고정 중 조준 모드 버튼 자리에 비활성 '지향 사격' 버튼을 넣는다. 설명과 비활성 사유에 현재 무기 모드 이름을 넣어 고정됐음을 알린다. 새 키 `HD_SharpshooterCE_AimLockedDesc`, `HD_SharpshooterCE_AimLockedReason`을 영/한으로 추가했다.
- CE off: 이 변경은 모두 어댑터 모드 안에 있어 CE off 동작은 그대로다.

### 32.2 빌드

어댑터 `dotnet build -c Release` 오류 0·경고 0. 인게임은 검증하지 못했다.

### 32.3 인게임 확인 목록

1. 리볼버(콜트 SAA 등)를 든 헤로드/명사수 폰의 일반 모드에서 조준 모드를 '제압 사격' 등으로 바꿔 둔다.
2. 패닝으로 전환한다. 조준 모드 버튼이 비활성 '지향 사격'으로 보이고, 눌러도 바뀌지 않으며, 툴팁에 패닝 고정 안내가 나오는지. 발사 시 스냅샷 조준(산포 큼)으로 나가는지.
3. 패닝 중 제압 사격 표적 지정이 되지 않고 일반 사격만 되는지.
4. 일반 모드로 돌아오면 1에서 고른 조준 모드가 그대로인지(조준 사격으로 바뀌지 않았는지). 몇 번 오가도 같은지.
5. 패닝 중 저장 후 불러와도 고정이 유지되고, 일반으로 돌아오면 고른 모드가 복원되는지.
6. 소총 등 `lockSnapshotAim`이 없는 명사수 무기는 이전과 같이 조준 모드를 고를 수 있는지. CE off에서 패닝 동작이 이전과 같은지.
7. 한국어에서 새 설명·사유 문구가 보이는지.

## 33. S 기록: 기총소사 탄 발사 위치 (2026-12-03)

- Helodrace-CombatExtended(`CECasSupport.cs`만 변경, Main 코드 무변경, CE off 무영향: 이 대리자는 CE가 켜질 때만 등록된다).
- 원인: Main은 기체를 지면 좌표 (x, z)에 높이 오프셋 없이 그린다(`DrawAircraft`, `AircraftDrawPosition`; 고도 연출은 크기 배율뿐). CE는 탄을 `(x, z + 0.84·높이)`에 그린다(`BaseTrajectoryWorker.ExactPosToDrawPos`, 처음 `TickToTruePos` 틱 동안 오프셋을 0에서 선형으로 키움). 기존에는 높이 12칸을 기체 원점 z에서 쏴서 탄이 총구보다 약 10.1칸 위에 그려졌고, 처음 몇 틱은 총구 아래에서 위로 미끄러졌다.
- 수식(`h` = 발사 높이 12, `k` = 0.84, 총구 화면 위치 `(x_m, z_m)`):
  - 발사 평면 z: `z0 = z_m − k·h` (x는 그대로). 그러면 첫 그림 위치 `z0 + k·h = z_m`, 곧 총구다.
  - 하강하며 `y(t)`가 줄어 오프셋 `k·y`도 0으로 줄어, 착탄 때 그림과 물리 위치가 일치한다. 착탄점(`impact`)은 바꾸지 않았다.
  - 발사각·방위는 보정한 원점 `(x_m, h, z0)`에서 CE 탄도 해(`CanReachPos`/`ShotAngle`/`ShotRotation`)로 다시 구한다. 해가 없으면 `atan2(−h, 거리)`.
  - `ticksToTruePosition = 0`으로 두어 오프셋 서서히 키우기를 끈다(이미 정렬됨).
  - 지도 남쪽 가장자리: `z0 < 0.5`이면 `z0 = min(z_m, 0.5)`로 막고 `h = max(2, (z_m − z0)/k)`로 낮춰 정렬을 유지한다.
- 탄도 판정: 높이는 12 그대로(가장자리 예외만 낮음)라 벽(2)·엄폐(`HighestCoverAt < min(LastPos.y, ExactPosition.y)`)·지붕(`shotHeight ≥ WallCollisionHeight`면 `ignoreRoof`) 판정은 이전과 같다. 평면 경로가 총구 남쪽 약 10칸에서 시작해 거리가 그만큼 길어지지만 그 구간은 높이 12 근처라 아무것도 맞지 않는다. 탄은 보정 원점 칸에 생성한다.
- 다른 경로 비교(`ArrivalHeight` 탄두): 폭탄·로켓·미사일은 착탄 틱에 착탄점에서 터뜨리고 탄두를 비행시키지 않아(§19.2) 탄두 그림이 보이지 않는다. 도착선(`LastPos → ExactPosition`)은 방향 계산용이라 화면 정렬과 무관하다. 변경 없음. 낙하 그림은 Main의 `DrawFallingBomb`다.
- 빌드: 오류 0, 경고 0. 게임 실행은 하지 않았다.
- 인게임 확인 목록 **[게임]**
  1. CE 켠 채 A-10C·P-47 기총소사: 첫 프레임부터 탄이 기체 그림 총구(A-10C는 기수 쪽 오프셋 위치)에서 나오고, 기체 위로 떠 있다가 내려오지 않는지.
  2. 탄이 조준 칸 부근에 떨어지고 흙먼지·피격이 화면상 착탄점에서 나는지(이전과 같은 착탄점).
  3. 벽 뒤·엄폐물 뒤의 적: 이전과 같이 엄폐가 탄을 막는지, 지붕 아래 적도 맞는지.
  4. 지도 남쪽 가장자리 가까이(10칸 안)에서 소사해도 탄이 정상 발사·착탄하는지.
  5. 비행 방향 4방향 모두(기체가 위·아래·좌·우로 날 때)에서 정렬이 맞는지.
  6. CE 끈 상태에서 기총소사가 이전과 같은지.

## 34. R 기록: 근접 공격 CE 호환 (2026-12-03)

### 34.1 조사 범위와 원인

Main `Defs` 전체에서 `<tools>`를 가진 Def 46개를 조사했다(근접 무기 8, 총기·발사기 30, 종족 1, 의복 1, 음식 1, 총기 가계 기반 3, 나머지는 개머리판 하나만 가진 총). 헤로드 몸 외에 동물·기계 종족은 Main에 도구가 없다(Lobos 쪽 도구는 이 세션 범위 밖).

- CE의 `GunAutoPatcher`/`RaceUtil.ConvertTool`은 `ToolCE`가 없는 모든 도구를 **무기 종류와 무관하게** `armorPenetrationSharp 0.5 / armorPenetrationBlunt 2`로 바꾼다. CE 어댑터가 따로 지정한 곳은 헤로드 종족, M16 가계, MP5, M14 넷뿐이었고 나머지 42개 Def는 이 자동 변환값을 받았다. 그러면 곤봉(CE 4)보다 단단한 야구 방망이는 2.0, 3 kg 군도(CE 군도 0.48/0.43)도 0.5가 되는 식으로 무기 사이 위계가 맞지 않는다.
- `Bulk`, `MeleeCounterParryBonus`, 장비 `MeleeCritChance/MeleeParryChance/MeleeDodgeChance`는 근접 무기 8개 모두 없었다. 없으면 CE에서 무게 0 인벤토리, 막기·회피 보정 0이다. 총기 Bulk는 §16~§27 패치가 이미 담당한다.
- 헤로드 종족 도구가 CE 인간 도구보다 한 자릿수 크다. CE 인간은 주먹 위력 1(`UnarmedDamage` 기술 보너스가 더해짐)인데 헤로드 주먹은 8.2, 이빨은 인간 1 대비 12였다. 바닐라 인간 대비 헤로드 배율(주먹 1.64배, 이빨 6배)을 CE 인간 값에 곱해 다시 정했다.

### 34.2 도구 값 표 (모두 `Patches/CombatExtended_HelodMelee.xml`, 헤로드 종족만 `CombatExtended_HelodRaceAndArmor.xml`)

| 대상 | 수정 후 `ToolCE` | CE 기준과 근거 |
|---|---|---|
| 소총·카빈·기관단총·산탄총·LMG 20종 (M1A1 Harrington, M3A1, M1897, M1A1/M2 Carbine, M1 Garand, M1D, 스프링필드 M1903/A4/Pedersen/Krag, Henry, 윈체스터 1887/95, M249, M60E3, BAR M1918A2, M1919A6) | 개머리판 Blunt 8 / 1.55 s / apB 2.755 / 확률 1.5, 총열 Blunt 5 / 2.02 s / apB 1.63, 총구 Poke 8 / 1.55 s / apB 2.755 | CE `Gun_AssaultRifle`, `Gun_LMG`, `Gun_BoltActionRifle`, `Gun_PumpShotgun`의 같은 세 도구. CE는 LMG에도 같은 값을 쓴다 |
| 권총·리볼버 6종 (M8 조명총, M1911, Glock 19, Colt SAA, Colt 1860, S&W Model 3) | 손잡이 Blunt 2 / 1.54 s / apB 0.555 / 확률 1.5, 총구 Poke 2 / 1.54 s / apB 0.555 | CE `Gun_Revolver`, `Gun_Autopistol` |
| 못총 | 몸체 Blunt 3 / 1.7 s / apB 0.9 | CE에 없다. 2.2 kg이라 권총 값의 약 1.6배 |
| 발사통·화염방사기·LANCE LRA-7 (Dragon, Javelin, M9A1, M2 화염방사기, LRA-7) | 총열 Blunt 10 / 2.44 s / apB 3.5 | CE `Gun_TripleRocket`, `Gun_Minigun` |
| M79 | 개머리판 하나, 소총 개머리판과 같음 | 기존 구조(도구 하나)를 유지 |
| 접이식 경찰봉 (0.65 kg) | Blunt 8 / 1.2 s / apB 1.5, Bulk 1, 막기 보너스 0.12 | 곤봉과 칼 사이. 철퇴(apB 5.625, 3.5 kg)보다 훨씬 가볍다 |
| 나무 방망이 | 손잡이 Poke 4 / apB 1.0, 타격면 Blunt 13 / 2.0 s / apB 3.6, Bulk 3.5 | CE `Club`(손잡이 복사, 머리 11 / 3.48 s / apB 4). 방망이는 휘두르므로 쿨다운 단축 |
| 쇠 방망이 | 손잡이 Poke 4 / apB 1.1, 타격면 Blunt 15 / 1.9 s / apB 4.2, Bulk 3 | `Club`(4)과 `Mace`(5.625, 15, 1.9 s) 사이 |
| 파워포지 착암기 (6.6 kg) | 드릴 Blunt 15 / 2.2 s / apB 4.5, 비트 Blunt 1.5 / 0.3 s / apB 0.6, Bulk 9 | CE `BreachAxe`(17, 2.65 s, apB 3.375, Bulk 9.5). 0.2 s 비트의 위계는 유지하되 위력을 CE 단위로 |
| 동력 절단기 (5.2 kg) | 손잡이 Poke 5 / apB 1.5, 날 Cut 32 / 2.0 s / apS 1.2 / apB 3.0, Bulk 9 | 손잡이는 `BreachAxe`. 날은 Gladius 날(20, apS 0.43)과 LongSword 날(40, apS 0.72) 사이에 동력 날 가산 |
| M1902 장교 사브르 | 손잡이 Poke 2, 찌르기 Stab 16 / apS 0.40, 베기 Cut 15 / apS 0.35, Bulk 3, 막기 0.30 | 의례용이라 설명(전투용 기병도보다 못함)에 맞춰 Gladius(27/20) 아래, Knife(11/10) 위 |
| M1860 기병 사브르 (1.4 kg) | 손잡이 Poke 3, 찌르기 25 / apS 0.50, 베기 27 / apS 0.60 / apB 1.3, Bulk 4.5, 막기 0.45 | Gladius 바로 아래, LongSword(Bulk 8)보다 훨씬 가벼움 |
| USMC 전투 단검 (의복, 허리) | 찌르기 Stab 12 / 1.3 s / apS 0.45, 베기 Cut 11 / 1.25 s / apS 0.34, 확률 1.08/1.05 유지, Bulk 1 | CE `Knife`(11 / 0.42, 10 / 0.32). 입고만 있어도 막기 보정이 붙지 않게 `equippedStatOffsets`는 넣지 않았다 |
| 건빵 | Blunt 1.5 / apB 0.15 | 장난 무기. CE 인간 주먹(1, 0.5) 이하 |
| 헤로드 주먹 | Blunt 1.7 / 1.26 s / apB 0.8 (기습 Stun 14 유지) | CE `Human` 주먹(1 / 1.26 s / 0.5)에 바닐라 대비 배율 1.64 |
| 헤로드 이빨 | Bite 6 / 2.6 s / apS 0.9 / apB 2.5 / 확률 0.4 (기습 Bite 18→9) | CE `Human` 이빨(1 / apS 0.15 / apB 1.0)에 배율 6 |

장비 오프셋(`MeleeCritChance/MeleeParryChance/MeleeDodgeChance`)과 `CE_OneHandedWeapon` 태그는 무기 종류별 CE 무기 값(경찰봉=칼, 방망이=곤봉, 사브르=Gladius, 착암기·절단기=BreachAxe)을 따랐다. M16·MP5·M14 가계 도구는 그대로 두었다(개머리판 apB 2.7, 총열 apS 2는 CE 소총 값과 조금 다르다. 별도 정리 후보).

### 34.3 C# 근접 처리

- CE는 근접 maneuver의 verb를 `Verb_MeleeAttackCE`로 바꾼다. 이 클래스는 바닐라 `Verb_MeleeAttackDamage`의 자식이 아니라 형제(`Verb_MeleeAttack`의 자식)다. Main의 `Patch_HelodSocialFight`(`Verb_MeleeAttackDamage.DamageInfosToApply` 후처리)는 CE에서 한 번도 실행되지 않아 **헤로드 사회적 싸움 피해 상한(6)이 사라졌고, 치명적일 수 있었다**.
- 같은 이유로 CE의 `DamageInfosToApply` 복사본은 `tool.extraMeleeDamages`만 읽고 `tool.surpriseAttack.extraMeleeDamages`는 읽지 않는다. 헤로드 도구의 기습 추가 피해(주먹 Stun 14, 이빨 Bite)가 CE에서 조용히 사라졌다.
- 수정: CE 어댑터 `CEMeleeAdapter.cs`가 `Verb_MeleeAttackCE.DamageInfosToApply`에 후처리를 건다. 헤로드 시전자에게만 적용한다. 사회적 싸움 중이면 각 피해를 상한으로 자른다(바닐라 패치처럼 관통을 0으로 만들지 않는다. CE는 막힌 날카로운 피해를 둔기로 바꿀 때 입력 관통값으로 나누므로 0이면 NaN이 된다). 기습이면 도구의 `surpriseAttack` 추가 피해를 CE가 하는 방식(0.8~1.2배, 부위 유지)으로 덧붙인다.
- 복합 방탄: 근접에는 탄 문맥이 없으므로 §4.1대로 문맥을 열지 않는다. CE의 장비 방어 판정이 `ArmorRating_Sharp/Blunt`(레이업 대표 RHA, `StatPart_ModularLayupRhaCE`)로 결정한다. CE 근접 관통은 0.2~5 mm 범위라 판 레이업(8 mm RHA 이상)은 항상 막고, CE가 `LastAttackVerb.ArmorPenetrationBlunt`로 둔기 전환한다. 바닐라 `ArmorUtility.GetPostArmorDamage` 후처리(Main 복합 방탄)는 CE 변환기가 이 호출 자체를 지우므로 근접에서 이중 적용되지 않는다. 판 내구도(`PlateWear`)는 근접으로는 닳지 않는다(알려진 단순화).
- 착용형 근접 무기(`CompWornMeleeWeapon`)는 `EquipmentSource`가 의복이라 CE 근접 verb가 그대로 읽는다. 코드 변경 없음.

### 34.4 검증

- `dotnet build`(다른 세션이 쓰는 `CEBackGear.cs`는 Main DLL 재빌드 전이라 제외하고 별도 출력 폴더로 확인): 오류 0, 경고 0. 저장소의 `Assemblies/*.dll`은 건드리지 않았다.
- `CombatExtended_HelodMelee.xml`·`CombatExtended_HelodRaceAndArmor.xml` 파싱 확인. Main `Defs` 전체를 합친 트리에서 모든 xpath를 평가했다: 교체 대상 42개 Def 전부 1개 일치, 조건부 추가 대상 전부 일치(`weaponTags` 추가는 바로 앞 조건 연산이 만든 뒤에 일치하는 순서).
- CE off: 패치는 `PatchOperationFindMod`로 감쌌고 C#은 CE 어댑터 DLL에만 있다. Main 파일 변경 없음.

### 34.5 인게임 확인 목록

1. 건빵·방망이·사브르·소총 개머리판 등을 든 폰의 정보 창에서 근접 관통(날카로움/둔함)과 피해 값이 표와 같고 무기 사이 순서(방망이 쇠 > 나무, 기병도 > 장교도)가 맞는지. 보유 무게(Bulk)가 인벤토리에 잡히는지.
2. 헤로드 주먹·이빨 근접 정보가 인간과 비슷한 자릿수(주먹 약 1.7 + 근접 기술 보너스, 이빨 약 6)인지. 헤로드와 인간 근접전에서 헤로드가 압도적이지 않은지.
3. 헤로드 둘의 사회적 싸움: 피해가 6을 넘지 않고 죽지 않는지. CE 끈 상태도 같은지.
4. 헤로드가 기습(접근 전 눈치채지 못한 상대)으로 때릴 때 주먹은 기절, 이빨은 추가 피해가 붙는지.
5. 복합 방탄 조끼·삽입판·헬멧을 입은 상대를 군도·곤봉으로 칠 때 베기는 막히고 둔상으로 바뀌어 약하게 들어가는지(오류 로그 없이).
6. 허리에 USMC 단검을 찬 폰이 근접전에서 단검을 쓰는지, 입기만 해서 막기 확률이 오르지 않는지.
7. 착암기·동력 절단기의 DPS가 극단적이지 않은지(0.3 s 비트).
8. 시작 시 CE `LogUnpatchedTools`나 도구 변환 경고 로그에 헤로드 Def가 더는 나오지 않는지.

## 35. N 기록: 방패 착용·등 장비와 CE 배낭·야간 투시 (2026-12-03)

§30.2의 N 세 항목. 코드는 Main에 중립 훅 둘(등 장비 표식, 종족 허용 층), 나머지는 어댑터.

### 35.1 방패: 헤로드 몸에 CE 부위 그룹 추가

- 원인: 바닐라 `ApparelUtility.HasPartsToWear`는 의복 `bodyPartGroups` 중 하나에 속한 결손 아닌 부위가 있어야 착용을 허용한다. CE 방패(`Apparel_Shield`)는 `LeftShoulder` 그룹이고, CE는 이 그룹(과 `RightShoulder`, `LeftArm`, `RightArm`)을 `Human` 몸에만 붙인다(CE `Patches/Core/Bodies/Bodies_Humanlike/Human.xml`). `HD_HelodBody`에는 없어서 헤로드는 언제나 "신체 결손"으로 못 꼈다.
- 또 CE 방패의 둔상 통과 처리(`ArmorUtilityCE`)는 팔(`LeftArm`/`RightArm`) → `LeftShoulder` 순으로 `First()`를 불러, 그룹이 없으면 예외가 난다.
- 수정: 방패 쪽 그룹을 바꾸지 않고 헤로드 몸에 CE와 같은 네 그룹을 붙였다(`Helodrace-CombatExtended/Patches/CombatExtended_HelodBodyGroups.xml`). 이 그룹들은 CE만 쓰므로 영향이 가장 작고, 인간 몸은 CE가 이미 처리한다.
- 남은 것(범위 밖): `HD_Apparel_ShieldIronHideRiot`(진압 방패)은 CE 방패로 변환되지 않았는데, 어댑터의 `Patch_DirectionalBallisticShield_UseCE`가 `CompDirectionalBallisticShield`의 바닐라 판정을 모든 방패에서 끈다. CE에서 진압 방패가 아무것도 막지 않을 수 있다. 확인 필요.

### 35.2 등 장비와 CE 배낭

- 원인: 층 충돌이 아니었다. CE 배낭은 `Backpack` 층·`Shoulders` 그룹이라 헤로드의 `Belt` 층 장비와 겹치지 않는다. 헤로드는 `HelodRaceSettings`의 `apparelList`·`whiteApparelList`에 있는 의복만 입을 수 있고(`HelodRace.CanWear`), CE 장비는 하나도 없었다.
- 등 장비 전수 조사(Main 의복 전체의 층·그룹·설명):

| 장비 | 층 / 그룹 | 등 장비 |
|---|---|---|
| SCR-300 무전기 | Belt / Torso, Shoulders | 예 (등짐 무전기) |
| M1 박격포 포신 | Belt / Shoulders | 예 (멜빵 등짐) |
| M1 박격포 밑판 | Belt / Torso | 예 ("heavy back load") |
| M1 박격포 양각대 | Belt / Waist | 아니오 (묶음 휴대) |
| AN/PRC-163 | Belt / Shoulders | 아니오 (휴대용 무전기) |
| 의무 가방 | HD_MedicalBag / Shoulders | 아니오 (어깨걸이) |
| 무기 체계 시험 하네스(M6) | Belt / Waist | 아니오 |
| 화염방사기 연료통 | — | 의복이 아님. 무기(`HD_Gun_M2FlameThrower_Weapon`) 그림·질량의 일부 |

- 사용자 결정(2026-12-03): CE 장비 중 **배낭만** 허용, 등 장비와 배낭은 **택일**.
- Main(중립 훅, CE 이름 없음):
  - `Helodrace.BackGearExtension`(표식 DefModExtension, `Source/Helodrace/Helod/BackGearExtension.cs`). SCR-300, 포신, 밑판에 붙였다. Main 동작은 바뀌지 않는다.
  - `HelodRaceSettingsDef.whiteApparelLayers`: 모든 층이 이 목록에 든 의복도 헤로드에게 허용. Main에서는 비어 있다.
- 어댑터:
  - `Patches/CombatExtended_HelodBackGear.xml`: `whiteApparelLayers`에 `Backpack`. CE 배낭 3종과 다른 모드의 CE 배낭이 들어온다. 배낭은 `renderUtilityAsPack`이라 헤로드 몸 변형 그림 없이 허용된다(`HelodBodyVariants.IsIndependent`). 웹빙 등 다른 CE 장비는 여전히 막힌다.
  - 같은 파일: SCR-300과 AN/PRC-163을 CE 장거리 무전기(`ApparelDefExtension.isRadioPack`)로 인정. CE 포격 지정(`Verb_MarkForArtilleryCE`) 조건을 채운다.
  - 규칙 한 곳: `Source/HelodraceCombatExtended/CEBackGear.cs`의 `ApparelUtility.CanWearTogether` Postfix. 등 장비와 `Backpack` 층 의복은 함께 입을 수 없다. 착용·옷차림 최적화·생성 모두 이 함수를 쓴다.
- 계획과 다른 점: 처음 생각은 등 장비를 `Backpack` 층으로 옮기는 것이었다. 그러나 박격포 짐은 "그룹을 달리해 한 사람이 둘 이상 질 수 있게" 설계되어 있다(Items_GreatWar.xml 주석). 층·그룹을 옮기면 포신+밑판을 한 사람이 못 지게 된다. 그래서 층은 그대로 두고 배낭과의 관계만 Postfix로 정했다. 등 장비끼리의 기존 관계(무전기와 포신·밑판은 같은 Belt 층·겹치는 그룹이라 택일, 포신+밑판은 함께)는 CE에서도 같다.

### 35.3 야간 투시

- 헤로드 자체 처리: GPNVG-18(`HD_FASTMTPart_GPNVG18`, 슬롯 `HD_MH_Slot_NightVision`)은 조명과 무관한 상시 보정(`AimingDelayFactor` −0.10, `ShootingAccuracyFactor_Short/Medium/Long` ×1.05/1.10/1.15)으로 야간 전투를 대신했다. 바닐라에 어둠 명중 모델이 없어서 쓴 대용이다. CE는 `ShootingAccuracyFactor_*`를 읽지 않는다(CE 원본 검색 0건).
- CE: `NightVisionEfficiency`(폰 스탯)는 `StatPart_StatMaxima`가 착용 의복의 `NightVisionEfficiency_Apparel`, 무기, 이식물 중 최댓값을 고른다. 의복 값은 ThingDef+품질 단위로 캐시되므로(`EquipmentStatKey`) 헬멧 한 개체에 어떤 부품이 달렸는지 반영할 수 없다.
- 수정:
  - `Patches/CombatExtended_HelodNightVision.xml`: CE에서 GPNVG-18의 상시 보정 `statModifiers`를 지우고, 어댑터 `NightVisionPartExtension`(`nightVisionEfficiency` 0.6 = CE 고급 야간 투시경)을 붙인다.
  - `Source/HelodraceCombatExtended/CENightVision.cs`: `StatPart_ModularNightVisionCE`를 `NightVisionEfficiency`에 추가. 착용 의복의 `CompModularArmor.InstalledParts`를 직접 읽어 최댓값으로 합친다. 부품을 떼면 바로 0이 되고, 고글·이식물과 더하지 않는다. 정보 창에 "헬멧 야간 투시경 (GPNVG-18)" 줄이 나온다(EN/KO Keyed).
  - 이 값은 CE 명중 어둠 보정(`CE_Utility` 조명 감쇠), AI 사격 모드·기회 사격 판단(`CompFireSelection`, `CompOpportunisticSwitch`)이 모두 쓴다.

### 35.4 검증

- 빌드: Main `Helodrace.csproj`, 어댑터(새 Main DLL 참조) 모두 경고 0·오류 0(임시 출력 폴더로 빌드, DLL 미커밋).
- XML: 바뀐 파일 전부 파싱 성공. Main Defs 병합 문서에서 xpath 대상 수: 몸 그룹 4개 각 1, GPNVG-18 `statModifiers` 1·Def 1, 종족 설정 1(`whiteApparelLayers`는 없음 → nomatch 쪽 추가), 무전기 2.
- CE 끔: Main 변경은 표식 확장과 빈 `whiteApparelLayers`뿐이라 착용·그림·스탯이 같다.

### 35.5 인게임 확인 목록

1. 헤로드와 인간이 DefenTech·IronHide 방패를 낀다. 왼팔을 잃은 헤로드도 왼어깨가 있으면 낀다. 방패에 둔상이 통과할 때 오류 없이 팔(없으면 왼어깨)이 맞는다.
2. 헤로드가 CE 배낭(일반·아이·부족)을 낀다. 웹빙(전술 조끼)은 여전히 "종족 제한"으로 못 낀다.
3. SCR-300·포신·밑판을 진 헤로드에게 배낭을 입히면 등 장비를 벗고, 반대도 같다. 포신+밑판은 함께 진다. SCR-300 + 웹빙 없는 흉부 장비 조합은 전과 같다.
4. SCR-300·AN/PRC-163 정보 창에 CE "장거리 무전기: 예". 쌍안경 등 포격 지정이 박격포 없이도 가능.
5. GPNVG-18 단 FAST MT 착용자의 정보 창 야간 투시 효율 60%, 부품을 떼면 0%. 밤에 어두운 표적 명중률이 오른다. CE에서 GPNVG-18 상시 명중·조준 보정은 사라진다.
6. CE 끈 상태에서 방패·무전기·박격포 짐·GPNVG-18 동작이 이전과 같다.

## 36. P 후속: 소총·중기관총탄 CE 추가 (2026-12-03)

§31.7의 남은 탄종을 CE에 올린다(사용자 결정: 7.62x51, 5.56x45, 12.7x99, 이미 대응되는 탄은 추가 안 함, 예광은 공용 텍스처, HEIAP·APEI는 피해 순서를 다르게). CE 세트는 `AmmoSet_556x45mmNATO`, `AmmoSet_762x51mmNATO`, `AmmoSet_50BMG`이고 CE 원본 Def는 건드리지 않는다.

### 36.1 대응 표

CE 세트의 기존 탄: 5.56·7.62은 FMJ·AP·HP·소이(`IncendiaryAP`)·HE(`ExplosiveAP`)·Sabot, 12.7은 FMJ·AP·소이·HE·Sabot. CE에는 예광 개념이 없다.

| 구경 | Main 탄 | 처리 | 근거 |
|---|---|---|---|
| 5.56 | M193, M855 | 기존 FMJ | CE 5.56 FMJ는 §26에서 M855 파편화 출처로 이미 묶임 |
| 5.56 | M855A1 | 이미 추가(§31) | EPR |
| 5.56 | M995 | 기존 AP | 텅스텐 관통 AP |
| 5.56 | MK262, MK318 | 기존 HP | 개방첨두. CE HP는 MK262 파편화 출처로 묶임 |
| 5.56 | M196, M856, M856A1 | **추가 1종: M856A1 예광** | CE 예광 없음. 세 탄은 같은 역할이라 현행 규격 M856A1만 올린다 |
| 7.62 | M80 | 기존 FMJ | |
| 7.62 | M80A1 | **추가: EPR** | CE 7.62에 EPR 없음. 분류 `HD_EnhancedPenetrator` 재사용 |
| 7.62 | M993, M1158 | 기존 AP | |
| 7.62 | M948 SLAP | 기존 Sabot | 텅스텐 SLAP = CE Sabot |
| 7.62 | MK316, MK319, M118LR | 기존 HP | 매치·OTM |
| 7.62 | M198 듀플렉스 | **추가** | 탄 2발. 대응 없음. 분류 `HD_Duplex` |
| 7.62 | M62, M62A1 | **추가 1종: M62 예광** | 위와 같은 이유 |
| 7.62 | M959 SLAP-T | 제외 | Sabot + 예광 조합. 기존 Sabot과 예광으로 갈음 |
| 12.7 | M2/M33 볼 | 기존 FMJ | |
| 12.7 | M8, M1 | 기존 소이 | |
| 12.7 | M903 SLAP | 기존 Sabot | |
| 12.7 | M17 | **추가: 예광** | |
| 12.7 | M20 API-T, MK300, M962 | 제외 | 소이/SLAP + 예광 조합. 기존 소이·Sabot과 예광으로 갈음 |
| 12.7 | MK211 HEIAP | **추가** | 분류 `HD_HEIAP`, 피해 순서 §36.2 |
| 12.7 | MK169 APEI | **추가** | 분류 `HD_APEI`, 피해 순서 §36.2 |

CE 기존 `AP-HE`(12.7 HE)는 CE 소유라 그대로 둔다(폭발이 일반 `Bomb_Secondary`로 관통 여부와 무관하게 들어간다).

### 36.2 HEIAP·APEI 피해 순서 (사용자 확정: 이름 순서대로)

CE의 기존 동작: 폰에게는 `ApplyDamageToPart` 후처리에서 주 피해 뒤에 2차 피해(폭발·화염)를 같은 명중에 곧바로 넣는다. 방호구를 뚫었는지와 무관하다(방패가 막으면 건너뜀). 비폰(건물·차량)은 주 피해 뒤에 2차를 넣는다. 즉 CE는 "관통 후 내부 효과"를 구분하지 않는다.
실물: Raufoss Mk 211은 텅스텐 관통자와 폭발·소이 혼합물을 지닌 탄이며 관통 뒤 신관이 작동하는 설계로 알려져 있다. Mk 169 APEI의 공개 신관 자료는 찾지 못했다. 그래서 실물 대신 이름 순서(HE가 앞 / AP가 앞)를 따르기로 했다(사용자 선택).

| 탄 | 순서 | 관통 실패 시 |
|---|---|---|
| MK211 HEIAP (`HD_HEIAP`) | 폭발·소이가 방호 표면에 먼저 들어가고, 이어 관통체가 방호를 판정한다 | 표면 효과는 이미 들어갔다 |
| MK169 APEI (`HD_APEI`) | 관통체가 방호를 먼저 판정하고, 관통에 성공했을 때에만 안쪽에서 폭발·소이가 들어간다 | 내부 효과 없음 |

구현(`CEFillerTiming.cs`, 탄 Def의 `CEFillerTiming` 확장 `timing` = `Surface` / `AfterPenetration`):
- CE의 후처리(`Harmony_DamageWorker_AddInjury_ApplyDamageToPart.Postfix`)는 이 확장이 있는 탄이면 건너뛴다.
- `ApplyDamageToPart` 앞에서 Surface면 2차 피해를 먼저 넣는다. 2차 피해는 자기 피해 종류의 방호(열·폭발)를 따로 거친다.
- `ArmorUtilityCE.GetAfterArmorDamage` 뒤에서 "관통했는가"(튕김·방패 흡수 아님, 남은 피해량 > 0; 부분 관통 포함)를 기록하고, `ApplyDamageToPart` 뒤에서 AfterPenetration이면 관통했을 때에만 2차 피해를 넣는다. 기록이 없으면(방호 계산을 안 거침) 관통으로 본다.
- 비폰(건물·차량)은 CE 순서 그대로다(관통 여부를 CE가 알려 주지 않는다).
- 탄심 등급: `HD_HEIAP`은 텅스텐, `HD_APEI`는 경강(`CEBallisticScope.ClassOf`, Main 값과 같다).
- CE 기존 `AP-HE`(12.7 HE)는 CE 소유라 CE 순서(주 피해 직후)를 유지한다.

### 36.3 추가한 것

- `Defs/Ammo/Ammo_HelodRifleVariantsCE.xml`: 탄·투사체·제작법 7종 (5.56 M856A1 예광, 7.62 M80A1 EPR·M62 예광·M198 듀플렉스, 12.7 M17 예광·MK211 HEIAP·MK169 APEI). 한국어는 `DefInjected/ThingDef`·`RecipeDef/HelodraceCE_RifleVariants.xml`.
- `Patches/CombatExtended_HelodRifleAmmoSets.xml`: `AmmoSet_556x45mmNATO`·`AmmoSet_762x51mmNATO`·`AmmoSet_50BMG`의 `ammoTypes`에 덧붙인다(기존 탄은 그대로, `_SB` 세트는 확장하지 않음).
- 분류 4종(`AmmoCategories_HelodCE.xml`, 한국어 `HelodraceCE_AmmoCategories.xml`): `HD_Tracer` 예광탄, `HD_Duplex` 듀플렉스탄, `HD_HEIAP` 고폭 소이 철갑탄, `HD_APEI` 철갑 폭발 소이탄. M80A1은 `HD_EnhancedPenetrator`(§31) 재사용.
- 예광 투사체는 Main 공용 텍스처 `Projectiles/Common/Bullet_Big_Tracer`(`TransparentPostLight`)를 쓴다. CE에는 예광 표시 장치가 없어 투사체 그림으로 구분한다.
- M80A1은 Main `HD_Bullet_76251M80A1_Proj`를 파편화 출처로 연결(§26.1, 파편 1개). 듀플렉스는 CE `pelletCount` 2, `spreadMult` 1.2.
- 그래프 탄 그림(`GraphAmmoImagesCE.xml`): M856A1, M80A1, M62, M198을 Main 탄 그림에 연결. 12.7은 그래프 화기가 없어 없다.

### 36.4 검증

- XML 7개 파싱 통과. 부모 Def(`556x45mmNATOBase` 등), `AmmoRecipeBase`, `TableMachining`, `FSX`, `Flame_Secondary`, `Bomb_Secondary`, 그래프 탄 8종, 분류 5종 참조 확인(CE Defs와 Main Defs 대조).
- 어댑터 빌드 오류 0, 경고 0(출력은 임시 폴더, DLL 커밋 없음).
- 게임은 돌리지 않았다. 수치(피해·관통·제작 재료)는 CE 같은 구경 탄과 Main 값을 보고 정한 게임 값이다.

### 36.5 인게임 확인 목록

1. 로드 로그에 `Could not resolve cross-reference`, `AmmoCategoryDef`, `CEFillerTiming`, Harmony 패치 오류가 없는지.
2. 5.56·7.62·12.7 탄약 선택(CE 탄약 버튼)에 CE 기존 탄이 그대로 있고 새 탄이 덧붙는지. 분류 라벨이 한국어로 나오는지.
3. 새 탄이 제작대(`TableMachining`)에 나오고 재료·작업량이 맞는지. MK211·MK169는 강철+FSX.
4. 예광: 투사체가 공용 예광 그림으로 날고, 탄 카드 분류가 "예광탄"인지.
5. M198: 한 발에 두 발이 나가고 가까이 맞는지. M80A1: 폰 사격 시 파편 상처 1개.
6. MK211(HEIAP): 방탄복 위에 먼저 폭발·화염 피해가 방호구에 들어가는지(방호구 내구가 폭발로 먼저 깎임), 관통체가 이어서 뚫는지.
7. MK169(APEI): 방탄복에 막혔을 때 안쪽 폭발·화염이 없고, 뚫렸을 때에만 같은 부위에 폭발·화염 상처가 나는지. 맨몸에는 두 탄 모두 폭발·화염이 들어가는지.
8. 건물·차량에 쏘면 CE 순서(주 피해 뒤 2차)로 들어가는지.

### 36.6 남은 문제

- M196·M856, M62A1, M959·M962 SLAP-T, M20·MK300 API-T(Main에는 있고 CE에는 올리지 않음): 대응 표의 근거대로 제외. 필요하면 별도 결정.
- 비폰 대상의 관통 후 효과는 CE가 관통 여부를 주지 않아 구분하지 못한다.
- 아음속·연습탄은 Main에도 소총탄 아이템이 없어 올릴 대상이 없다.

## 37. 그래프 화기의 세팅 목적별 명사수 모드 (2026-12-16)

설계는 `Docs/ModularWeapon_SetupRole_GripStyle.md` Step 4–5다. 그래프 화기(AR-15, M14)의 명사수 모드는 대체 verb 없이 부품 조립의 세팅 목적이 정한다. 목적별 사격 방식은 Main `GraphFireModeDef`다(저격, 더블탭, 지향사격, 제압 점사).

### 37.1 Main

- `CompSharpshooterWeapon`에 `ISharpshooterModeSource`를 두었다. 같은 Thing의 comp(`CompGraphModularWeapon`)가 준비 틱, 워밍업·사거리·쿨다운 배율, 명중 배율, AI 방어 태그, 라벨을 정한다.
- AR-15 7정의 index 1 대체 `Verb_Shoot`을 지웠다. 이제 그래프 화기의 verb는 사격 verb 하나(와 M203)다.

### 37.2 Helodrace-CombatExtended

- `Patches/CombatExtended_HelodGraphAR15.xml`: `HDG_AR15GraphBase`에 Main 명사수 comp를 넣었다. §27.2에서 `HD_M16FamilyBase`의 comp를 뺀 것은 그대로다. 그 comp는 대체 verb를 쓰는 방식이었고, 이번 comp는 verb가 없다.
- `CESharpshooter.cs`: CE 명사수 comp를 붙이는 대상에서 그래프 화기를 뺐다. 준비 틱 후행 패치는 `PreparationTicks`를 쓴다.
- `CEGraphFireMode.cs`(새 파일)
  - `StatPart_GraphFireModeCE`: CE `BurstShotCount`는 사격 방식의 연사 수로 바꾸고, `ShotSpread`·`SwayFactor`는 명중 배율로 나눈다. 모드가 유효(준비 완료)하고 하부총열을 쓰지 않을 때만 적용한다. 시작할 때 코드로 세 스탯에 붙인다.
  - 워밍업·사거리·쿨다운은 CE도 바닐라 스탯을 읽으므로 Main 후행 패치가 그대로 적용된다. 연사 간격은 Main `TicksBetweenBurstShots` 후행 패치가 맡는다.
  - 모드 전환, 부품 교체(`Changed`), 준비 상태가 바뀔 때 스탯 캐시와 verb 연사 캐시(`cachedBurstShotCount`, `cachedTicksBetweenBurstShots`, AccessTools)를 지운다.
  - CE 제압 상태에서는 준비가 처음으로 돌아간다(CE 소유 모드와 같다).
- Keyed `HD_GraphFireModeCE_Burst`(영어·한국어).

### 37.3 검증과 한계

- CE 모듈 빌드에서 새 코드의 오류는 0이다. 전체 빌드는 기존 `CEMortarSupport.cs` 오류 2개로 실패한다. Main에 `Projectile_WhitePhosphorusRocket`이 없고 `ApplyAftermath` 인수 수가 맞지 않는다. 이번 작업과 무관하다.
- CE 런타임 검사 하네스가 없어 실게임 확인은 하지 못했다. 수동 확인 항목:
  - MK18(VFG)이 더블탭이고, 자동 모드에서 2발씩 쏘는지.
  - M16A2+A4 상부+TA51+TA11이 저격이고, 2초 정지 뒤에만 산포가 줄어드는지. 제압되면 준비가 다시 시작되는지.
  - MK18+60발 드럼이 제압 점사이고 연사 수가 1.6배(최소 5발)인지.
  - M203을 고른 동안에는 모드 효과가 없는지.
- CE 단발 모드에서는 CE가 연사 수를 1로 두므로 더블탭·제압 점사의 연사 수가 적용되지 않는다. 명중·간격 등 나머지 값은 적용된다.

## 38. M1914 11mm 중기관총 (2026-12-23)

- `Patches/CombatExtended_HelodM1914Hotchkiss.xml`: M1917과 같은 구성(`Building_AnimatedTurretGunCE`, 연료 comp 제거, CE 탄약·사격 방식·verb)이다. 탄창은 보탄판 한 개인 24발, 재장전 2.5초다. 본체의 선회 범위 comp는 그대로 둔다.
- `Defs/Ammo/Ammo_Helod11x59RCE.xml`: CE에 없는 11x59mmR 탄약 세트(보통탄, 소이탄). 제작법과 상인 재고는 없다. CE `.45-70 Government`를 기준으로 둔탁 관통은 총구 에너지, 탄속은 실제 탄속에 비례시켰다. 소이탄은 철갑탄이 아니므로 날카로운 관통을 보통탄 수준(7)으로 두었다. 개량탄 설정에 따라 피해는 본체와 같은 폭으로 올려 보통탄 22, 소이탄 19다.
- 총과 탄약은 본체 사건 `HD_M1914HotchkissShipment`로만 들어온다. 패치가 화물의 탄약을 CE 보통탄 360~540발과 소이탄 120~180발로 바꾼다.
- 보탄판 그림은 본체 `ProceduralGunfire.NotifyShot`에서 발사 알림을 받는다. CE에는 연료 comp가 없으므로 24발을 쏜 횟수로만 판을 바꾼다. 탄창을 도중에 재장전하면 그림과 실제 잔탄이 어긋날 수 있다.
- CE를 켠 1.7 게임에서 확인: 화물이 CE 탄약을 가져오고, 포탑이 24발 탄창에서 8발을 쏘면 보탄판도 8칸 움직인다.

## 39. 백린탄·핵포탄 맞춤과 빌드 복구 (2026-12-23)

- 본체가 백린탄을 불타는 파편으로, W48을 90칸으로 퍼지는 화재·EMP 파동으로 바꾼 뒤 `CEMortarSupport.cs`가 빌드되지 않았다. CE 백린 포탄은 이제 `WhitePhosphorusUtility.Burst`/`AirBurst`로 같은 파편을 뿌린다. CE W48은 본체 `ApplyAftermath`의 파동을 쓰고, 겹치던 15칸 EMP 폭발은 뺐다. CE W48의 폭발 반경은 25칸 그대로다(본체 60칸).
- `CombatExtended_HelodOrdnance.xml`이 본체에서 사라진 `WhitePhosphorusRocketExtension`을 지우려다 실패해, 뒤의 패치 66개(M9A1, 박격포 탄 등)가 적용되지 않고 있었다. 그 항목을 지웠다.
- CE를 켠 1.7 게임에서 확인: 81mm 파편 18개, 155mm 파편 30개, W48 파동 1개(EMP 35, 90칸). 155mm와 W48은 착탄 처리를 직접 불러 확인했고 곡사포로 쏘지는 않았다.

## 40. 81mm 지원 포격·M14·리볼버 재장전 수정 (2026-12-23)

- 81mm 지원 포격: CE는 비행 중력을 칸 너비(5 m)로 나눈 `GravityPerWidth`로 계산하는데 `CEMortarSupportBootstrap`은 나누지 않은 값을 써서 5배 멀리 날아갔다. 이제 `GravityPerWidth`와 발사 높이로 초속을 구한다.
- M14: 본체가 comps·스탯·도구를 공용 부모 `HDG_M14GraphBase`로 옮겨 CE 패치가 실패했다. 패치 대상을 그 부모로 바꿨고, 같은 부모를 쓰는 MK14 EBR에도 CE 사격 설정을 넣었다. 두 총의 발사음·화염은 AR-15 계열처럼 본체의 절차적 효과만 쓴다.
- 리볼버 재장전: CE `ReloadSpeed`에 `parts`가 없으면 목록째로 추가한다. 총잡이 특성의 재장전 배율과 CE용 설명이 적용된다.
- CE를 켠 1.7 게임에서 확인: 81mm HE·WP가 9~114칸 다섯 방향에서 목표 0.3칸 안에 떨어진다. M14(20발)와 MK14 EBR(30발)은 CE 7.62mm FMJ를 쏘고 탄약을 써서 재장전한다. 총잡이가 리볼버를 들면 재장전 속도가 3.33배이고 M14를 들면 그대로다.

## 41. M27 IAR·M1014·M107·MK22·P320 CE 추가 (2026-12-23)

- M27 IAR은 `CombatExtended_HelodGraphAR15.xml`, 나머지 4종은 `CombatExtended_HelodGraphWeapons.xml`에 CE 사격·탄약·근접 설정을 넣었다. 저격총과 산탄총의 사거리·조준 시간은 기존 CE 소총(M1903A4, M1897)이 본체 값에서 늘어난 비율을 따랐다.
- 탄약: M27 5.56mm, M1014 12게이지(한 발씩 장전), M107 .50 BMG, P320 9x19mm는 CE 탄약 세트를 쓴다. CE에 없는 .300 노르마 매그넘은 `Ammo_Helod300NMCE.xml`에 OTM 1종으로 추가했다.
- MK22 구경 전환: 무기 Def의 `GraphCaliberAmmoCE`가 총열 구경별 탄약 세트를 정한다. 총열을 바꾸면 CE 하부총열처럼 그 총의 `CompAmmoUser.props`만 바꾸고, 들어 있던 탄은 사용자의 소지품으로 돌려준다. .338 노르마 탄은 이 총열만 쓰므로 `UsedAmmoCallbacks`로 제작·거래를 켠다.
- P320: 본체가 두 번째 바닐라 verb와 함께 넣는 특성 전용 명사수 comp는 CE에서 뺀다. 세팅 목적이 정하는 모드는 남는다.
- CE를 켠 1.7 게임에서 확인: 5종과 MK22의 .338·7.62mm 총열이 맞는 CE 탄을 쏘고 재장전한다. MK22는 총열 교체 때 탄 10발을 돌려주고, 저장 후 불러와도 구경과 장탄수가 남는다.

## 42. AR-15 계열 9mm·.458 총열 (2026-12-23)

- `HDG_AR15GraphBase`에 `GraphCaliberAmmoCE`를 넣어 9mm 총열은 `AmmoSet_9x19mmPara`, .458 총열은 CE에 있는 `AmmoSet_458SOCOM`을 쓴다. 탄창 용량은 본체 부품 값(.458은 30발 탄창에 10발)을 따른다.
- 하부 유탄발사기: CE는 소총으로 돌아올 때 `CompUnderBarrel._compPropsAmmo`를 되돌린다. 구경이 바뀌면 이 값을 함께 바꾼다. 유탄발사기를 고른 채 총열을 바꾸면 유탄은 두고 보관 중인 소총탄만 돌려준다.
- CE를 켠 1.7 게임에서 확인: M4A1의 5.56·9mm·.458, M27 IAR의 .458 사격·재장전·저장 후 불러오기, 유탄발사기를 고른 상태의 총열 교체·저장·왕복 전환, 총열과 유탄발사기를 동시에 뗄 때의 탄 반환.
