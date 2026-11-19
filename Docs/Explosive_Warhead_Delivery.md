# 폭발 탄두의 직격·폭발 피해 분리

2026-11-14. 설계 및 구현 기록. 코드는 `Source/Helodrace/Ballistics/Defs/WarheadDelivery.cs`이고, 차량 쪽 연결은 Lobos `Source.Vehicles/Armor/ReactiveArmor.cs` `VehicleJetDelivery`에 있다.

## 1. 문제

폭발 투사체에 피해를 두 번(직격 + 폭발) 단순히 주면 다음 문제가 생긴다.

- 직격으로 죽은 폰의 시체가 바로 뒤따르는 폭발 피해를 받는다. 시체가 훼손되거나 날아간다.
- 직격을 맞고 버틴 표적이 폭발 피해까지 전부 받는다. 탄두 효과가 이중으로 계산된다.
- 직격 피해의 방향·각도가 실제 착탄과 맞지 않는다. 다이브·오버플라이 미사일이 측면 피해로 처리된다.

## 2. 규칙 [게임]

`WarheadDeliveryExtension`을 단 `Projectile_Explosive`는 접촉 신관(`explosionDelay` 0)으로 무언가에 맞으면 다음 순서로 처리한다.

1. **직격** (`WarheadDelivery.Strike`)
   - 맞은 대상에 `directDamageDef`(기본 Bullet), `directDamageAmount`, `directArmorPenetration`(음수면 투사체 값)으로 피해를 한 번 준다.
   - 방향은 투사체의 실제 진행 방위(`ProjectilePhysics.HeadingDegrees`)다. 유도 미사일이면 비행 상태값이다.
   - `DirectHitHandlers`에 등록된 통합 처리기가 먼저 받는다. 예를 들어 Lobos의 장갑 차량은 성형작약 제트를 차량 장갑 모델로 처리한다.
2. **폭발 연결** (`Explosion.StartExplosion` 앞)
   - 직격이 폰을 죽였으면 그 시체를 폭발의 `ignoredThings`에 넣는다. 폭발은 시체를 건드리지 않는다.
   - 직격 대상이 아직 서 있으면 이 폭발을 그 대상에 묶는다.
3. **폭발 피해 조정** (`Thing.TakeDamage` 앞, `Explosion.AffectCell` 안에서만)
   - 묶인 대상이 이 폭발 자체의 피해 종류로 받는 피해만 조정한다. 양은 `directTargetBlastShare`(기본 0.25)를 곱한 값이 된다.
   - 0이면 피해를 건너뛴다.
   - 다른 대상과 다른 폭발은 그대로다.
4. **해제**: 폭발이 사라지면(`Explosion.DeSpawn`) 묶음을 풀어 준다.

폭발은 여러 틱에 걸쳐 칸을 넓혀 가며 피해를 준다. 그래서 묶음은 폭발이 끝날 때까지 유지한다. 지연 신관이나 무엇에도 맞지 않고 지면에 떨어진 경우에는 직격이 없다. 이때 폭발은 원래 값 그대로 터진다.

## 3. 다른 시스템과의 관계

- **차량**: 성형작약 탄은 직격이 제트다. 뒤따르는 폭발은 같은 차량에 몫만 남긴다(사용자 결정 2026-11-10). 차량 내부에서 처리된 폭풍 탄두(`VehicleBlastDamage`)는 직격이 없다. 그래서 `VehicleJetDelivery.ExpectBlast`가 따로 내부 폭발 몫을 건다.
- **유도 미사일**: 오버플라이 하향 탄두는 강하각 90°로 보고된다. 다이브는 실제 강하각으로 보고된다. 차량 장갑의 상면 판정(30° 이상)이 이 값을 그대로 읽는다(`Docs/Guided_Missile_Flight.md`).
- **적용 대상**: 현재는 TOW(BGM-71A·TOW 2A)와 M222 Dragon이다. 다른 폭발 무기도 확장을 달면 같은 규칙을 따른다.

## 4. 검증 (2026-11-14, 실제 1.7)

`Source/Tests/M47Dragon/Start-Checks.ps1 -Mode Trace`의 두 시나리오로 확인했다. 두 시나리오 모두 직격을 결정적 처리기로 바꿔 폭발만 측정한다.

- `killedCorpse`: 직격이 표적을 죽인다. 뒤따르는 폭발은 옆 폰에게 Bomb 120을 줬지만, 시체에는 피해 0이었고 체력도 100/100 그대로였다.
- `survivorShare`: 직격 뒤에도 서 있는 표적은 Bomb 30을 받았다. 옆 폰이 받은 120의 25%다.

## 투사체가 아닌 탄두 (2026-11-19)

드론(스위치블레이드, FPV HEAT/HE)은 투사체가 아니라 `WarheadDelivery.Strike(Thing, DamageInfo, 표적 폭발 비율 0.25)`로 같은 순서를 따른다: 직격 피해를 먼저 주고 바로 `GenExplosion.DoExplosion`을 시작하면, 직격으로 죽은 폰의 시체는 폭발에서 빠지고 살아남은 표적은 폭발의 25%만 받는다. 이전 드론 코드는 표적을 폭발에서 빼고 폭발을 시작한 뒤 직격 피해를 따로 줬다. 그래서 직격으로 생긴 시체가 아직 퍼지는 폭발에 맞아 부서졌다. 대형 장갑 표적의 성형작약 처리기(`DirectHitHandlers`)는 투사체를 받으므로 드론 직격에는 쓰지 않는다.

