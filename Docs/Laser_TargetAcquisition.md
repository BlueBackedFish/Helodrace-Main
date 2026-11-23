# 레이저 지정과 표적 획득

2026-11-23 정립. 코드: `Source/Helodrace/ModernWar/LaserDesignation.cs`, `Source/Helodrace/ModernWar/TargetAcquisition.cs`.

## 레이저 지정

- 레이저 표적지시기(`HelodCasLaserDesignatorExtension`가 붙은 Def: AN/PEQ-1C, IZLID Ultra, LA-16u/PEQ)를 착용·장비·소지품·운반 중 하나로 가진 플레이어 정착민에게 `레이저 조사` 명령이 생긴다. 여러 명을 골라 누르면 표적이 보이는 정착민 모두에게 명령한다.
- 표적은 사람, 물체(건물·아이템·식물), 칸이다. 시야(`GenSight.LineOfSight`/`LineOfSightToThing`)와 안개 없는 칸이 필요하다.
- 레이저 점은 `HD_LaserDesignate` 작업과 수명이 같다. 정착민이 쓰러지거나, 표적이 사라지거나, 시야가 막히거나, 다른 명령을 받으면 꺼진다. 저장 상태는 작업뿐이며 점은 매번 맵 폰에서 다시 찾는다(일시정지 중 명령도 바로 보인다).
- 사람·물체 위의 점은 대상을 따라 움직인다.
- 표시: 장치 그림(AN/PEQ-1C는 놓은 자리에 고정), AN/PEQ-1C·LA-16u/PEQ는 표적 광점 깜빡임, IZLID는 정착민→표적 빔. CAS가 IZLID로 조종사에게 신호하는 동안은 CAS가 하늘 신호와 표적 신호를 그린다.

## 레이저 점을 보는 무기

- 레이저 유도 CAS(SCR-300): 무선 호출자는 레이저를 직접 가질 필요가 없다. 맵에 아군 점이 있어야 메뉴가 나오고, 경로 끝을 점이나 2.9칸 안에 두면 그 점에 붙는다. 계획은 점을 든 정착민(`HelodCasAttackPlan.LaserDesignator`)을 기억하고, 조준은 그 정착민의 현재 점을 따른다. 유도 확률·GBU-54 산포 감소는 그 정착민의 장치 수치를 쓴다. 점이 꺼지면 유도 시도는 실패(확률 0)한다.
- AGM-114K(MQ-1): MQ-1 공격 지점이 점에서 2.9칸 안이면 점의 대상을 표적으로 삼는다. 그 점을 향해 쏜 K형은 지상 레이저를 따라가 MQ-1을 잃어도 유도를 유지하고, 그 정착민의 점이 꺼지거나 다른 대상으로 옮겨지면 유도를 잃는다. 점이 아닌 곳에 쏜 K형은 이전처럼 MQ-1 자체 레이저를 따라간다. L형은 무관하다.

## 표적 획득

- 획득 지점: 정지 비행 중인 표적 획득 FPV 드론(드론 위치, 반경 12칸), 레이저 점(점 위치, 반경 6칸). 같은 세력의 사격만 받는다(장거리 포격은 세력 구분 없음).
- 반경 안을 노린 사격은 사수의 조준 영향(`VerbProperties.GetForceMissFactorFor` = 사수 `MortarMissRadiusFactor`)을 1로 둔다.
- 강제 빗나감 반경(`VerbUtility.CalculateAdjustedForcedMiss`)과 장거리 포격 산포(`LongRangeFireUtility.ScatterCell`)에 지점 거리에 따른 배율을 곱한다: 지점 0.35, 반경 끝 0.70, 사이는 선형. 여러 지점이 겹치면 가장 작은 배율.

## 검증

- 실제 1.7 검사 `Source/Tests/LaserDesignation/Start-Checks.ps1` 32 PASS(2026-11-23, `laser-designation-03`): 명령 표시, 일시정지 중 점 생성, 사람 추적, 반경별 배율(0.35/0.525/1), 기술 0 사수 배율 1.2→획득 시 1, 다른 세력 무효, 장거리 산포 3.5칸 이내, CAS 유도·조준 추적·확률 0.97, 2.9칸 붙기, K형이 발사자 소실 뒤에도 유도·점 소멸 시 유도 상실, 칸·물체 조사, 벽에 의한 시야 상실, 오류 로그 없음.
- `native-cas` 전환 비교(`native-cas-laser-03`) PASS: 레이저 그리기는 `LaserDrawUtility`와 고정 기준을 비교하고, 고정 기준의 이전 운용자 판정은 `Tests/EngineMigration/FrozenCasLaserContract.cs`에 둔다.
- 화면에서 그림(장치·빔·광점)을 눈으로 확인하지는 않았다.
