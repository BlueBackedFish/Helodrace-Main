# 일반 총기·거치 기관총의 절차적 총성·화염

그래프 모딩 소총(`ModularWeapon_GraphModding.md`)의 절차적 총성, 초음속 파열음, 총구 화염·연기를 모드의 일반 총기와 거치·포탑 기관총에 적용한다. 설정은 실총 자료에서 가져온다. 트리 모딩 모듈식 총기(`CompModularWeaponNode`·`Dialog_ModularWeapon`)와 그래프 소총은 대상이 아니다.

## 구조

| 위치 | 내용 |
|---|---|
| `Defs/ModernWar/ModularGraph/ProceduralGunfire.xml` | 실탄약 `GunCartridgeDef`(구경, 기준 총열의 탄속·에너지, 탄두 길이, 산탄 지름, 흑색화약)와 소염기 `GunMuzzleDeviceDef` |
| `Patches/ProceduralGunfire.xml` | 총기별 `ProceduralGunfireExtension`(탄약, 총열 길이, 총구 장치, 발사 속도, 자동 장전 여부, 필요하면 총구 거리). 총기와 설정의 대응표는 이 파일 하나다. |
| `Source/Helodrace/ModernWar/ModularGraph/ProceduralGunfire.cs` | Def·확장 클래스, 시작 시 바닐라 사운드·화염 끄기, 발사 1회 처리 |
| `GraphWeaponWorldEffects.cs` | `Verb_LaunchProjectile.TryCastShot` 후처리 패치 하나가 그래프 소총과 일반 총기를 모두 처리한다. |

- **XML 일괄 편집 방식**: 패치(`PatchOperationAddModExtension`)를 택했다. 총기 Def 파일을 건드리지 않고 대응표를 한 파일에 모은다. 생성 스크립트는 두지 않는다.
- **바닐라 사운드·화염 끄기**: XML에서 지우지 않는다. 확장이 붙은 ThingDef의 모든 Verb에서 `soundCast`·`soundCastTail`을 비우고 `muzzleFlashScale`을 0으로 만든다(`ProceduralGunfire` 정적 생성자, `[StaticConstructorOnStartup]`). 확장이 있으면 절차적 사운드를 쓴다는 규칙이 한 곳에 있다.
- **설정 변환**: 탄약 Def는 실측 기준 총열(`referenceBarrelInches`)의 탄속과 에너지를 그대로 적는다. 합성기의 `GraphCartridge`로 바꿀 때 에너지는 M855(20인치 4.02 g, 948 m/s, 1806 J)에 대한 비율로, 탄속은 기존 0.18제곱 법칙으로 20인치 값으로 되돌린다. 그래서 총기 총열이 기준 총열과 같으면 공표 탄속이 그대로 나온다(M2HB 887 m/s, 글록 19 381 m/s).
- **추가한 합성 입력**: 흑색화약(`blackPowder`)은 장약과 거의 무관하게 연기 양을 1.6~2.2로 둔다(무연화약은 0.1~1.2). 산탄은 `crackDiameterMm`으로 파열음을 펠릿 지름(8.4 mm)으로 계산하고, 총성의 구경은 산탄총 구경(18.5 mm)을 쓴다. 두 값의 기본값은 기존 그래프 소총에 영향이 없다.
- **자동 장전**: 수동 작동(볼트·레버·펌프·리볼버·단발·전강식)과 외부 동력(M61)은 `selfLoading=false`라 노리쇠 충돌음이 없다. 반자동은 작동 기구의 1회 순환 속도를 `roundsPerMinute`로 적는다(추정값, 표에 표시).
- **총구 위치**: 들고 쏘는 총은 장착 위치(폰 중심에서 0.4 + `equippedDistanceOffset`칸) 앞 그래픽 길이의 45%, 포탑은 상부 그래픽 크기의 절반(`turretTopDrawSize`/2, `turretTopOffset` 포함)이다. 방향은 표적 방향이다. 맞지 않으면 확장의 `muzzleDistance`로 덮어쓴다.
- **캐시**: 총성 클립은 기존 `GraphGunshotAudio` 키(총열, 구경, 에너지, 탄속, 장치 음량, 소음기·제퇴기, 가스, 발사 속도)로 공유한다. 같은 키의 총은 한 클립을 쓴다. 화염·연기 프레임도 `GraphMuzzleFx` 키로 공유하고, 확장은 자기 프레임 묶음을 기억한다.

## 탄약

| Def | 실탄 | 구경 mm | 탄두 | 탄속 m/s (기준 총열) | 에너지 J (M855 대비) | 탄두 길이 mm | 비고 |
|---|---|---|---|---|---|---|---|
| `HDG_Cartridge_556x45_M855A1` | 5.56×45mm M855A1 | 5.56 | 4.02 g | 961 (20") | 1856 (1.03) | 25 | |
| `HDG_Cartridge_762x51_M80` | 7.62×51mm M80 | 7.62 | 9.53 g | 853 (22") | 3466 (1.92) | 28.9 | |
| `HDG_Cartridge_762x51_M80A1` | 7.62×51mm M80A1 | 7.62 | 8.42 g | 884 (22") | 3290 (1.82) | 31 | |
| `HDG_Cartridge_127x99_M8` | .50 BMG M8 API | 12.7 | 40.3 g | 887 (45") | 15850 (8.78) | 58 | |
| `HDG_Cartridge_3006_M2Ball` | .30-06 M2 Ball | 7.82 | 9.85 g | 855 (24") | 3600 (1.99) | 28.4 | |
| `HDG_Cartridge_3006_M1Ball` | .30-06 M1 Ball | 7.82 | 11.3 g | 807 (24") | 3680 (2.04) | 34 | 기관총용 보트테일 |
| `HDG_Cartridge_3040Krag` | .30-40 Krag | 7.82 | 14.3 g | 610 (30") | 2660 (1.47) | 33 | |
| `HDG_Cartridge_3018Auto` | .30-18 Auto (페더슨) | 7.85 | 5.18 g | 396 (24") | 406 (0.22) | 15 | |
| `HDG_Cartridge_30Carbine_M1` | .30 Carbine M1 | 7.62 | 7.13 g | 607 (18") | 1313 (0.73) | 16.9 | |
| `HDG_Cartridge_45ACP_M1911` | .45 ACP M1911 Ball | 11.43 | 14.9 g | 253 (5") | 477 (0.26) | 17 | 아음속 |
| `HDG_Cartridge_9x19_M882` | 9×19mm M882 | 9.01 | 8.04 g | 381 (4.9") | 584 (0.32) | 15.5 | |
| `HDG_Cartridge_12ga_00Buck` | 12게이지 00 벅샷 | 18.5 | 8.4 mm × 9 (31.4 g) | 404 (28") | 2565 (1.42) | 8.4 | 파열음은 펠릿 지름 |
| `HDG_Cartridge_20x102_M56` | 20×102mm M56 HEI | 20 | 102 g | 1030 (60") | 54100 (30.0) | 73 | |
| `HDG_Cartridge_12ga_00Buck_BlackPowder` | 12게이지 흑색화약 00 벅샷 | 18.5 | 31.4 g | 366 (30") | 2100 (1.16) | 8.4 | 흑색화약 |
| `HDG_Cartridge_45Colt_BlackPowder` | .45 Colt (흑색화약 40gr) | 11.48 | 16.5 g | 274 (7.5") | 620 (0.34) | 19 | 흑색화약, 아음속 |
| `HDG_Cartridge_44Percussion_BlackPowder` | .44 뇌관식 원형탄 (흑색화약 30gr) | 11.5 | 9.1 g | 305 (8") | 423 (0.23) | 11.5 | 흑색화약, 아음속 |
| `HDG_Cartridge_44Russian_BlackPowder` | .44 Russian (흑색화약 23gr) | 10.9 | 15.9 g | 235 (6.5") | 440 (0.24) | 19 | 흑색화약, 아음속 |
| `HDG_Cartridge_44Henry_BlackPowder` | .44 Henry 림파이어 (흑색화약 28gr) | 11.18 | 13 g | 343 (24") | 765 (0.42) | 17 | 흑색화약, 아음속 |
| `HDG_Cartridge_58Minie_BlackPowder` | .58 미니에 탄 (흑색화약 60gr) | 14.7 | 32.4 g | 290 (40") | 1360 (0.75) | 25 | 흑색화약, 아음속 |
| `HDG_Cartridge_4570Gov_BlackPowder` | .45-70 Government (흑색화약 70gr) | 11.6 | 26.2 g | 411 (32.6") | 2215 (1.23) | 28 | 흑색화약 |
| `HDG_Cartridge_11x59R` | 11x59mmR 소이탄 | 11 | 17.5 g | 610 (31") | 3256 (1.80) | 25 | 탄속을 잰 총열을 몰라 기관총 총열 길이로 둠 |

음속 판정은 기존대로 343 m/s의 1.03배(353 m/s)를 넘을 때다.

## 총구 장치

| Def | 실물 | 화염 억제 | 원뿔 반각 | 측면 분출 | 음량 변화 |
|---|---|---|---|---|---|
| (없음) | 맨 총구 | 0 | 14° | 없음 | 0 dB |
| `HDG_MuzzleDevice_SlottedHider` | M60·M240·M249의 슬롯형 소염기 | 0.6 | 7° | ±72°, 0.45 | -0.5 dB |
| `HDG_MuzzleDevice_ConeHider` | M1D의 M2 원뿔형 소염기, M1918A2·M1919A6·M1917A1의 원뿔형 소염기 | 0.45 | 10° | 없음 | 0 dB(총성은 맨 총구와 같은 클립) |

대상 실총 중 제퇴기나 소음기를 기본으로 단 총은 없어 해당 Def는 만들지 않았다.

## 총기

게임 이름이 가상화된 총은 실물 이름을 괄호에 적는다.

| ThingDef | 실물 | 탄약 | 총열 | 총구 | 작동·발사 속도 |
|---|---|---|---|---|---|
| `HD_Gun_Glock19Gen5_Weapon` | 글록 19 Gen5 | 9×19 M882 | 4.02" | 맨 총구 | 쇼트 리코일 반자동, 순환 약 1100(글록 18 기준 추정) |
| `HD_Gun_M1A1Harrington_Weapon` | M1A1 해링턴 (톰슨 M1A1) | .45 ACP | 10.5" | 맨 총구(컷츠 보정기 없음) | 블로우백 700 |
| `HD_Gun_M3A1_Weapon` | M3A1 | .45 ACP | 8" | 맨 총구 | 블로우백 450 |
| `HD_Gun_M1A1Carbine_Weapon` | M1A1 카빈 | .30 Carbine | 18" | 맨 총구 | 가스 반자동, 순환 750(M2와 같은 기구) |
| `HD_Gun_M2Carbine_Weapon` | M2 카빈 | .30 Carbine | 18" | 맨 총구 | 가스 750 |
| `HD_Gun_M1Garand_Weapon` | M1 하트웰 (M1 개런드) | .30-06 M2 | 24" | 맨 총구 | 가스 반자동, 순환 약 600(추정) |
| `HD_Gun_M1941_Weapon` | M1941 소총 (존슨 M1941) | .30-06 M2 | 22" | 맨 총구 | 쇼트 리코일 반자동, 순환 약 600(추정) |
| `HD_Gun_M1D_Weapon` | M1D | .30-06 M2 | 24" | 원뿔형 | 가스 반자동, 순환 약 600(추정) |
| `HD_Gun_M1918A2HAR_Weapon` | M1918A2 HAR (BAR) | .30-06 M2 | 24" | 원뿔형 | 가스, 고속 550 |
| `HD_Gun_M1919A6LMG_Weapon` | M1919A6 | .30-06 M1 | 24" | 원뿔형 | 반동 500 |
| `HD_Gun_M60E3_Weapon` | M60E3 | 7.62 M80 | 22" | 슬롯형 | 가스 550 |
| `HD_Gun_SprMThree_Weapon` | 그레이록 M1903 (스프링필드 M1903) | .30-06 M2 | 24" | 맨 총구 | 볼트 |
| `HD_Gun_M1903A4_Weapon` | 그레이록 M1903A4 | .30-06 M2 | 24" | 맨 총구 | 볼트 |
| `HD_Gun_M700_Weapon` | M700 | 7.62 M80 | 24" | 맨 총구 | 볼트 |
| `HD_Gun_MK22_Weapon` | MK22 MRAD (바렛 MRAD) | .300 노르마 매그넘 | 26" | 제퇴기 | 볼트 |
| `HD_Gun_MK22_Weapon` (구경 교체) | MK22 MRAD (바렛 MRAD) | .338 노르마 매그넘 / 7.62×51 | 27" / 20" | 제퇴기 | 볼트 |
| `HD_Gun_M107_Weapon` | M107 (바렛 M107) | 12.7×99 Mk 211 | 29" | 2실식 제퇴기 | 쇼트 리코일 반자동 |
| `HD_Gun_M249_Weapon` | M249 | 5.56 M855A1 | 18.3" (E3 13.7") | 슬롯형 | 가스 750 |
| `HD_Gun_MP5_Weapon` | MP5 | 9×19 M882 | 8.9" (SD 5.7") | 없음 / 소음기 | 자동 800 |
| `HD_Gun_MP7_Weapon` | MP7 (H&K MP7A1) | 4.6×30 DM11 | 7.1" | 소염기 | 단행정 가스 피스톤 950 |
| `HD_Gun_M7_Weapon` | M7 (SIG MCX 스피어) | 6.8×51 M1186 | 13" | 소음기 | 단행정 가스 피스톤 750(추정) |
| `HD_Gun_M250_Weapon` | M250 | 6.8×51 M1186 | 16" (A1 13") | 소음기 | 단행정 가스 피스톤 825 |
| `HD_Gun_HiPower_Weapon` | 하트먼 하이파워 (브라우닝 하이파워) | 9×19 M882 | 4.7" | 맨 총구 | 쇼트 리코일 반자동 |
| `HD_Gun_M1903Pedersen_Weapon` | M1903 휘트모어 장치 (페더슨 장치) | .30-18 Auto | 24" | 맨 총구 | 블로우백 반자동, 순환 약 600(추정) |
| `HD_Gun_KragJorgensen_Weapon` | 그레이록 M1892 (크라그-요르겐센) | .30-40 Krag | 30" | 맨 총구 | 볼트 |
| `HD_Gun_WinMNinetyFive_Weapon` | 프런티어 암스 M1895 (윈체스터 1895) | .30-40 Krag | 28" | 맨 총구 | 레버 |
| `HD_Gun_M1897_Weapon` | 프런티어 암스 M1897 (윈체스터 1897 트렌치건) | 12ga 00 벅 | 20" | 맨 총구 | 펌프 |
| `HD_Gun_Auto5_Weapon` | 오토-5 산탄총 (브라우닝 오토-5) | 12ga 00 벅 | 26.9" | 맨 총구 | 롱 리코일 반자동 |
| `HD_Gun_M870_Weapon` | M870 산탄총 (레밍턴 870) | 12ga 00 벅 | 20" | 맨 총구 | 펌프 |
| `HD_Gun_M500_Weapon` | M500 산탄총 (모스버그 500) | 12ga 00 벅 | 20" | 맨 총구 | 펌프 |
| `HD_Gun_WinM1887_Weapon` | 프런티어 암스 M1887 (윈체스터 1887) | 12ga 흑색화약 00 벅 | 30" | 맨 총구 | 레버 |
| `HD_Gun_ColtSAA_Weapon` | 아이언팽 SAA (콜트 SAA) | .45 Colt | 7.5" | 맨 총구 | 싱글 액션 |
| `HD_Gun_ColtArmyModel1860_Weapon` | 아이언팽 M1860 아미 (콜트 1860 아미) | .44 뇌관식 | 8" | 맨 총구 | 싱글 액션 |
| `HD_Gun_SWModelThree_Weapon` | W&M 모델 3 (S&W 모델 3) | .44 Russian | 6.5" | 맨 총구 | 싱글 액션 |
| `HD_Gun_Henry_Weapon` | 헨리 소총 | .44 Henry | 24" | 맨 총구 | 레버 |
| `HD_Gun_WinM1873_Weapon` | 프런티어 암스 M1873 (윈체스터 1873) | .44-40 흑색화약 | 24" | 맨 총구 | 레버 |
| `HD_Gun_SprMOne_Weapon` | 그레이록 M1861 (스프링필드 1861) | .58 미니에 | 40" | 맨 총구 | 전강식 |
| `HD_Gun_SprMThreeHigh_Weapon` | 그레이록 M1873 (스프링필드 1873 트랩도어) | .45-70 | 32.6" | 맨 총구 | 단발 |
| `HD_Gun_M1874_Weapon` | M1874 버팔로 소총 (샤프스 1874) | .45-70 | 30" | 맨 총구 | 단발 |
| `HD_Gun_M1917HMG_TurretGun` | M1917(A1) 수랭식 중기관총 | .30-06 M1 | 24" | 원뿔형 | 반동 500 |
| `HD_Gun_M1914Hotchkiss_TurretGun` | 호치키스 M1914 11mm | 11x59mmR | 31"(8mm형 길이) | 맨 총구 | 가스 450 |
| `HD_Gun_M2HB_TurretGun` | M2HB | .50 BMG M8 | 45" | 맨 총구 | 반동 500 |
| `HD_Gun_CrowsII` | CROWS II M2HB QCB | .50 BMG M8 | 45" | 맨 총구 | 반동 500 |
| `HD_Gun_CrowsII_M240B` | CROWS II M240B | 7.62 M80A1 | 24.7" | 슬롯형 | 가스 750 |
| `HD_Gun_CrowsII_M249Weapon` | CROWS II M249 | 5.56 M855A1 | 20.5" | 슬롯형 | 가스 850 |
| `HD_Gun_M167VADS_TurretGun` | M167 VADS (M61A1) | 20×102 M56 | 60" | 맨 총구 | 전기 구동 3000(대공 고속) |

발사 속도는 공식 범위의 중간값이다(M2HB 450~600, M1919A6 400~550, M240B 650~950, M249 725~1000, M60 500~650, M1918A2 고속 500~650). 합성기는 노리쇠 타이밍을 300~1400발/분으로 제한하므로 M61의 3000발/분은 문서값이다. M61은 외부 동력이라 노리쇠 충돌음을 넣지 않는다.

## 제외

| 대상 | 이유 |
|---|---|
| 그래프 소총(`HDG_Gun_*_GraphWeapon`) | 이미 파츠 조합에서 설정을 만든다 |
| M79, M32, M203 계열, CROWS Mk 19 | 유탄발사기 |
| M9A1 바주카, M47 드래곤, FGM-148 재블린, M220 TOW, 스위치블레이드 | 로켓·미사일 |
| M1916 37mm, 박격포, 곡사포 | 기관총이 아닌 화포 |
| M2 화염방사기, M8 신호권총, 네일건, 건빵·수류탄 | 총탄을 쏘는 총이 아님 |
| LANCE LRA7 | 미래 무기. 설정집 기반의 별도 경로([LANCE_LRA7_Effects.md](LANCE_LRA7_Effects.md)) |
| `HD_Gun_CrowsII_Empty` | 빈 거치대 |

## 한계

- 흑색화약은 연기만 바꾼다. 총성의 음색(낮고 둥근 폭음)과 화염의 불티는 아직 모델에 없다.
- 리볼버의 실린더 간극 분출과 산탄총의 와드는 그리지 않는다.
- 일반 총기는 탄피 배출을 그리지 않는다(탄피 텍스처가 없다).
- 포탑은 표적 방향으로 총구를 놓는다. 포탑 상부가 아직 회전 중이면 그림과 조금 어긋날 수 있다.

## 검증

`Source/Tests/ModularGraph/GunfireChecks.cs`가 그래프 모딩 검사(`Checks.cs`) 안에서 실행된다. 실행 방법은 `ModularWeapon_GraphModding.md`의 검증 절과 같다.

- 대상 총기 목록과 확장 일치, 설정 Def 오류 없음, 대상 Verb의 바닐라 사운드·화염 꺼짐, 모듈식 총기는 바닐라 사운드 유지.
- 총기별 총성 렌더링과 측정(초반 50ms 음량, 피크, 중심 주파수), 음량·음색 순서, 음속 판정, 흑색화약 연기.
- 서로 다른 클립 설정 수와 공유 그룹.
- 실사격: 폰이 M1 개런드(소총), M1903A4(저격), 글록 19(권총), 톰슨 M1A1(기관단총, 아음속), M1919A6(경기관총), 스프링필드 1861(흑색화약)을 벽에 쏘고, M2HB 포탑이 쏜다. 각 사격의 총성 재생·캐시, 화염·연기, 초음속 탄만의 파열음을 확인하고 `gunfire-<종류>-flash.png`·`gunfire-<종류>-smoke.png`를 남긴다.
- 산출물: `gunfire-*.wav`(대표 9종), `gunfire-spectrograms.png`.

### 결과 (2026-11-25, `.codex-staging/gunfire-20261125e`)

- 대상 29종, 탄약 Def 20종, 총구 장치 2종, 바닐라 사운드·화염을 끈 Verb 52개. 모듈식 총기는 바닐라 사운드 그대로.
- 총성 설정 24종(29정 중 공유: M1A1·M2 카빈, M1·M1D, M1919A6·M1917, M1903·M1903A4, M2HB·CROWS M2HB). 24종 변형 하나씩 합성에 199 ms.
- 초반 50ms 음량: M2HB -8.4, M1 -9.0, M1A1 카빈 -14.2, 페더슨 -19.4 dB(M4A1 기준 -10.6 dB). 중심 주파수: 12.7mm 7800, .30 8744, 5.56mm 9258 Hz. 클리핑 없음.
- 연기: M1861(흑색화약) 1.91, M1 0.90.
- 실사격 7종 모두 캐시된 총성 재생, 화염·연기 표시, 초음속 탄(M1·M1903A4·글록·M1919A6·M2HB)만 파열음, 톰슨·M1861은 파열음 없음. 검사 끝 캐시 설정 25종(그래프 소총 포함), 생성 클립 39개.
