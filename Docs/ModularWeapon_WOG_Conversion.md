# WOG 3D 모델 기반 총기 이관: 대상 목록과 M1 작업 절차

- 작성일: 2026-12-17 (사용자 요청)
- 요청 내용: WOG 덤프에 3D 모델이 있는 총기를 먼저 정리하고, 이 총기들은 3D 모델 기반으로 작업한다. M1 작업에서 나온 과정, 결과물 방향성, 작업 방식을 빠짐없이 기록한다. M1 작업을 완전히 자동화할 수 있을 만큼 과정을 정립한다.
- 결정: **WOG 모델이 있는 총기는 방식 W(3D 투영, M1 Hartwell 방식)로 작업한다.**
  - 규칙 §8과 [ShapeIntent §4](ModularWeapon_LegacyConversion_ShapeIntent.md)의 "구형 도형(K)이 있으면 K 우선"은 WOG 모델이 없는 총기에만 적용한다.
  - 이미 K로 옮긴 애니메이션 전용 총기도 WOG 모델이 있으면 W로 다시 만들 후보다. 순서는 §1 표의 우선순위를 따른다.
- 관련 문서:
  - 이관 규칙: [ModularWeapon_LegacyConversion_Rules.md](ModularWeapon_LegacyConversion_Rules.md)
  - M1 계획과 결과 기록: [ModularWeapon_LegacyConversion_M1_P320.md](ModularWeapon_LegacyConversion_M1_P320.md) Step 1·2
  - 도형 보존 방식(K): [ModularWeapon_LegacyConversion_ShapeIntent.md](ModularWeapon_LegacyConversion_ShapeIntent.md)
  - 작동 부품 목록: [LegacyGunAnimation_WorkingParts.md](LegacyGunAnimation_WorkingParts.md)
  - 사용자의 M14·M27 작업 지침(저장소 밖): `C:\Users\human\.gemini\antigravity\brain\be07c50b-b231-4338-81f1-a105474f17cb\weapon_svg_workflow_guide.md`

---

## 1. WOG 모델이 있는 총기 목록

### 1-1. WOG 덤프

- 위치: `~/Desktop/WOG-dump`
  - `assets/<모델>.unity3d`: 305개
  - `keys.txt`: 268개
- 키가 없는 모델은 풀 수 없다. 예: `m1895_leenavy`.
- 푸는 도구: `wog_extract.py`. UnityPy가 있는 `python3`(UnityPy 1.25.4)로 실행한다. 기본 `python`(Inkscape 쪽)에는 UnityPy가 없다.
- 모델과 렌더는 제3자 자산이다. 저장소에 넣지 않고 `.texture/모듈무기/<계열>/wog/`에 둔다. 저장소에는 측정값과 판단만 기록한다.

### 1-2. Helodrace 총기와 WOG 모델 대응

조사 방법:
- `Defs/`의 `HD_Gun_*` 58종을 모델 이름과 대조했다.
- 후보 모델 31개를 2026-12-17에 실제로 풀었다. 오브젝트 이름으로 형식(변형)을 확인했다.
- 크기는 조립 상태 오브젝트의 상자 크기다. 양각대·분해 부품이 섞이면 실제보다 크다.

**일치**는 같은 형식이고, **근사**는 같은 계열의 다른 형식이라 차이를 그려야 하며, **없음**은 맞는 모델이 없다는 뜻이다.

| Helodrace 총기 (defName) | 가상 이름 | 지금 상태 | WOG 모델 | 대응 | 형식 차이·메모 |
|---|---|---|---|---|---|
| `HD_Gun_M1Garand_Weapon` | M1 Hartwell | 애니메이션 전용(W, 2026-12-22) | `m1_garand` | 일치 | 기준 작업(§2). 총검·조준경·뺨받침은 `custom_`이라 뺀다 |
| `HD_Gun_M1D_Weapon` | M1D Hartwell | 애니메이션 전용(W, 2026-12-22) | `m1_garand` (+`custom_scope`, `custom_cheekpad`) | 근사 | M1 그림을 공유하고 조준경·볼받침만 모델에서 얹었다. 소염기는 모델에 없어 그렸다 |
| `HD_Gun_M14_Weapon`, `HD_Gun_MK14EBR_Weapon` | M14, MK14 EBR | 그래프(모딩). 사용자가 WOG 기반으로 작성 | `m14` | 일치 / 근사 | M1 op rod 홈을 같이 넣었다(8f93468a8) |
| `HD_Gun_M16A1_Weapon` | M16A1 | 그래프(AR-15) | `m16_a1` | 일치 | AR-15 계열은 별도 SVG 체계다(사용자 지침 §1-2) |
| `HD_Gun_M16A2/A3/A4_Weapon` | M16A2~A4 | 그래프(AR-15) | `m16_a1` | 근사 | 가늠자·총열덮개·개머리판이 다르다 |
| `HD_Gun_M4A1_Weapon`, `HD_Gun_MK18_Weapon` | M4A1, MK18 | 그래프(AR-15) | `m4_carbine` | 일치 / 근사 | |
| `HD_Gun_M27IAR_Weapon` | M27 IAR | 그래프(AR-15) | `hk_416` | 근사 | M27은 HK416 계열. 사용자 지침의 M27 작업은 Tarkov `.blend`를 썼다 |
| `HD_Gun_Henry_Weapon` | Henry rifle | 애니메이션 전용(K) | `henry_leveract_rifle` | 없음 | 모델은 현대형 .22 LR Henry다(강철 총몸, 나무 앞덮개, 따로 붙은 탄창관). 1860 Henry와 달라 K 그림을 유지한다(2026-12-22) |
| `HD_Gun_WinMNinetyFive_Weapon` | Frontier Arms M1895 | 애니메이션 전용(K, Step 11) | `winchester_1895` | 일치 | 머스킷형으로 W 전환했다(2026-12-17). 레버·방아쇠·공이치기 축은 모델 핀이다 |
| `HD_Gun_M1897_Weapon` | Frontier Arms M1897 | 애니메이션 전용(K) | `winchester_1897` | 일치 | `custom_trench_gun` 변형(방열 덮개)이 있다. 참호형으로 쓴다(2026-12-17 사용자 결정) |
| `HD_Gun_SprMThree_Weapon` | Graylock M1903 | 애니메이션 전용(K) | `springfield_m1903` | 일치 | |
| `HD_Gun_M1903A4_Weapon` | Graylock M1903A4 | 애니메이션 전용(K) | `springfield_m1903` (+`custom_scope`) | 근사 | W 전환했다(2026-12-18). 모델의 `custom_scope1`(Weaver 330-C형 조준경, Redfield 링)과 `custom_scope`(Redfield Junior 받침)를 썼다 |
| `HD_Gun_M1903Pedersen_Weapon` | Graylock M1903 Whitmore device | 애니메이션 전용(W, 2026-12-18) | `springfield_m1903` | 근사 | 소총은 모델 추적. Pedersen 장치·탄창은 모델에 없어 Springfield Armory Museum 도판 78을 트레이싱해 그림(`device_drawn.svg`) |
| `HD_Gun_M1918A2HAR_Weapon` | M1918A2 HAR | 애니메이션 전용(K) | `bar` | 일치 | 양각대·운반 손잡이가 있다 |
| `HD_Gun_M1919A6LMG_Weapon` | M1919A6 | 애니메이션 전용(K) | `browning_1919a4` | 근사 | A6의 개머리판·양각대·소염기·운반 손잡이가 없다. A4의 삼각대 받침은 뺀다 |
| `HD_Gun_M1A1Carbine_Weapon` | M1A1 carbine | 애니메이션 전용(K) | `m1_carbine` | 근사 | W 전환했다(2026-12-18). 모델 총대를 손목에서 자르고, 모델에 없는 권총손잡이와 접이식 개머리판은 옛 그림에서 옮겨 붙였다(`trace.graft`) |
| `HD_Gun_M2Carbine_Weapon` | M2 carbine | 애니메이션 전용(K) | `m1_carbine` | 근사 | W 전환했다(2026-12-18). 모델의 15발 탄창을 30발 탄창(두 몸통을 11°로 이음)으로 늘렸다. 조정간은 왼쪽이라 보이지 않는다 |
| `HD_Gun_M1A1Harrington_Weapon` | M1A1 Harrington | 애니메이션 전용(W, 2026-12-22) | `thompson` | 근사 | 모델은 M1928A1이다. 매끈한 총열·가늠쇠·오른쪽 장전 손잡이·노리쇠는 그렸다 |
| `HD_Gun_M3A1_Weapon` | M3A1 submachine gun | 애니메이션 전용(W, 2026-12-22) | `m3_grease_gun` | 근사 | 모델은 M3다. 크랭크 부품을 빼고 긴 배출구·큰 덮개·손가락 구멍 노리쇠를 넣었다 |
| `HD_Gun_M60E3_Weapon` | M60E3 | 그래프(모딩, W+K, 2026-12-20) | `m60` | 근사 | 기본 M60을 WOG 투영으로 13파츠 분리하고, E3 전방 수직 손잡이·100발 국방색 천 탄띠 파우치는 구형 `m60e3.svg`에서 옮겨 붙였다 |
| `HD_Gun_M249_Weapon` | M249 | 그래프(개조 가능, W, 2026-12-24) | `m249_saw` | 일치 | |
| `HD_Gun_CrowsII_M240B` | CROWS II M240B | 포탑 | `m240` | 근사 | 포탑 전용 그림이라 우선순위 낮음 |
| `HD_Gun_M2HB_TurretGun`, `HD_Gun_CrowsII` | M2HB | 포탑 | `browning_m2` | 일치 | 메시 일부를 UnityPy가 풀지 못한다. 2026-12-17에 `wog_extract.py`가 그 메시만 건너뛰게 고쳤다 |
| `HD_Gun_M1911_Weapon` | Ironfang M1911 | 그래프(모딩, W, 2026-12-19) | `colt_1911` | 일치 | 모딩 가능 그래프 총기(8파츠: 프레임·슬라이드·총열·공이치기·그립 안전장치·방아쇠·호두나무 그립·7발 탄창). 외장 공이치기 각도(`swing`), 직선 후퇴 방아쇠(`travel`), 그립 안전장치(`GripSafety`) C# 구현 |
| `HD_Gun_Glock19Gen5_Weapon` | Glock 19 Gen5 | 구형 | `glock_19` | 근사 | 모델 세대는 확인해야 한다(Gen5는 손가락 홈이 없다) |
| `HD_Gun_MP5_Weapon` | MP5 | 그래프(개조 가능, W, 2026-12-24) | `mp5`, `hk_mp5k` | 일치 / 근사 | `mp5`는 접는 개머리판(A3)이고 레이저·조준경은 `custom_` |
| `HD_Gun_ColtSAA_Weapon` | Ironfang SAA | 그래프(모딩, W, 2026-12-20) | `colt_saa` | 일치 | 모딩 가능 8파츠 리볼버(프레임·7.5인치 총열·배출봉·6발 실린더·공이치기·방아쇠·메인스프링·호두나무 그립). 우측 배출봉 후퇴(`ChargingHandle`)·공이치기(`Hammer`)·방아쇠(`Trigger`)·6연발 패닝 모드 유지 |
| `HD_Gun_SWModelThree_Weapon` | W&M Model 3 | 그래프(모딩, W, 2026-12-20) | `sw_schofield` | 근사 | 모딩 가능 8파츠 중절식 리볼버(프레임·총열 걸쇠·7인치 총열·6발 실린더·공이치기·방아쇠·메인스프링·호두나무 그립). 재장전 시 총열+실린더가 `joint_pivot` 둘레로 65° 중절 개방(`Lever`) |
| `HD_Gun_M79_Weapon` | M79 | 그래프(애니메이션 전용, W, 2026-12-24) | `m79` | 일치 | |
| `HD_Gun_M32_Weapon` | M32 | 그래프(애니메이션 전용, W, 2026-12-24) | `m32` | 일치 | 새 총. 뒷부분을 옆으로 젖혀 한 발씩 장전 |
| `HD_Gun_MP7_Weapon` | MP7 | 그래프(개조 가능, W, 2026-12-24) | `hk_mp7` | 일치 | 새 총. 4.6×30mm 탄약 함께 추가 |
| `HD_Gun_M7_Weapon` | M7 | 그래프(개조 가능, 2026-12-25) | 없음 (스피어 glTF 모델) | 일치 | 새 총. 6.8×51mm 탄약 함께 추가. `ModularWeapon_Tiers.md`의 M7 항목 참고 |
| `HD_Gun_M250_Weapon` | M250 | 그래프(개조 가능, 2026-12-27) | 없음 (미 육군 옆모습 사진) | 일치 | 새 총. `ModularWeapon_Tiers.md`의 M250 항목 참고 |
| `HD_Gun_HiPower_Weapon` | 하트먼 하이파워 | 그래프(애니메이션 전용, W, 2026-12-25) | `browning_hp` | 일치 | 새 총. 9×19mm 13발 |
| `HD_Gun_ColtArmyModel1860_Weapon` | Ironfang M1860 Army | 구형 | 없음 (`colt_walker`는 1847) | 없음 | 형상 참고만 |
| `HD_Gun_KragJorgensen_Weapon` | Graylock M1892 | 애니메이션 전용(K) | 없음 | 없음 | K 유지 |
| `HD_Gun_WinM1887_Weapon` | Frontier Arms M1887 | 애니메이션 전용(K) | 없음 | 없음 | K 유지 |
| `HD_Gun_SprMOne_Weapon` | Graylock M1861 | 애니메이션 전용(K) | 없음 (`harpers_ferry`는 부싯돌식 권총) | 없음 | K 유지 |
| `HD_Gun_SprMThreeHigh_Weapon` | Graylock M1873 | 애니메이션 전용(K) | 없음 (`sharps_1874`는 다른 후장식) | 없음 | K 유지 |
| `HD_Gun_P320_Weapon` | P320 | 구형 모듈 | 없음 (`sig_p226_x5` 등은 다른 총) | 없음 | |
| 나머지(박격포, 곡사포, 발사기, 화염방사기, 조명탄총, 네일건, 미래 총기) | | | 없음 | 없음 | |

### 1-3. 작업 우선순위 (제안)

1. **애니메이션 전용 총기 중 모델이 일치하는 것.** 노출 부품과 작동부를 모델에서 바로 얻을 수 있다.
   - Henry, M1895, M1897, M1903(SprMThree), M1918A2
2. **같은 모델에서 파생되는 것.** 1번의 SVG를 복제한 뒤 차이 부품만 그린다(방식 B·C).
   - M1903A4, Pedersen, M1A1·M2 카빈
3. **근사 모델.**
   - M1919A6, M60E3, M3A1, M1A1 Harrington
4. **새 그래프 코드가 필요한 총기.** 권총(M1911, Glock 19), 리볼버(SAA, Model 3).
5. **이미 그래프인 AR-15·M14 계열.** 모델 대조만 한다.

---

## 2. M1 Hartwell 작업 기록 (2026-12-16, 빠짐없이)

### 2-1. 시간 순서: 사용자 지시, 정정, 결과

| # | 사용자 지시·정정 (요지) | 한 일 | 커밋 |
|---|---|---|---|
| 1 | 구형 총기를 작은 수치 조정으로 신형 시스템에 옮길 규칙과 계획을 만든다. 후보는 M1(일반)과 P320(모듈) | 규칙 문서와 계획서 작성 | - |
| 2 | 결정 사항부터 정한다 | 결정 1~7 (M1 계획서 "결정 사항") | - |
| 3 | 수정 그림은 모두 SVG로 한다. 카메라 원근 오류(둥근 총구)를 고친다. 장전 애니메이션을 위해 볼트·작동봉을 분리한다. 512 기준 대략 그림이라 생긴 빈틈과 끊긴 직선도 고친다 | 규칙 §0·§3~§6 추가 | - |
| 4 | Step 1 시작 | 공용 도구: `dimensions.py`, `svg_scaffold.py`, `trace_regions.py`, `svg_extract.py`, `check_art.py`, `graph_defs_common.py`, `selftest.py` | Step 1 |
| 5 | Step 2 시작 | 치수표, 뼈대, 구형 그림 초안, 손으로 잡은 파츠 19개 | d576dcc5d |
| 6 | 개머리판 앞끝 근처(총구 쪽)에 단차가 있어 어울리지 않는다. 리시버는 M14와 비슷하니 가져와 본다 | 가스 실린더 뒤 띠가 총열덮개 끝을 감싸게 했다. 그래프 M14의 리시버, 가늠자, 노리쇠, 작동봉 손잡이를 평행이동 (37, 77)으로 옮겼다 | 2830455d9 |
| 7 | 임의로 대충 만들어 형상이 크게 다르다. WOG 덤프에 3D가 있으니 **대조용 시트를 만든다** | `wog_extract.py`, `wog_sheet.py`, `wog_map.json`. 차이 표 작성 | fbd5a4569 |
| 8 | 그림을 고친다 | 파츠 19개를 모두 WOG 모델에서 투영해 다시 그렸다(`wog_trace.py`). 손그림과 M14에서 옮긴 부분은 지웠다 | 2507d6c8f |
| 9 | (정정) 면 방향 명암(위 밝음·옆·아래 어둠)은 M14에서 정한 **Z깊이 규칙과 다르다** | 깊이 포스터화로 바꿨다: 가까울수록 밝게, 재질마다 5단, 원통은 구간마다 단색 | 05ea2f82c |
| 10 | 리시버를 더 자세히 나눈다. M14처럼 **모든 부품을 따로 그려 색을 먼저 칠하고 합친다** | 오브젝트마다 따로 투영·채색·추적한다. 리시버 조각을 가까운 벽과 먼 벽으로 나눴다. 6단. 반 픽셀 포함 래스터 | 249703178 |
| 11 | op rod 홈이 나올 때까지 더 나누고, **특정 레이어만 살린다** | `slices`: 리시버를 0.4 cm Z 층으로 나눠 오른쪽 벽(z ≥ 1.0)과 왼쪽 벽(z ≤ -1.0) 층만 남겼다. 층 확인용 `--slice-sheet` | cdeef2616 |
| 12 | 개머리판은 **기존 선을 따라** 칠한다. 조준기 원형 부품은 따로 칠한다. 원으로 추정되는 것은 도형으로 바꾼다 | `paint`(구형 명암선), `flat_levels`, 원 맞춤(`<circle>`, 원호 구멍) | 0174ba4fd |
| 13 | 총구 쪽 디테일도 잡는다 | `cut_behind`(가스 실린더가 감싼 총열이 드러나게), 맞닿은 원통의 `flat_levels` | dce2939cd |
| 14 | 지금대로 둔다 | - | - |
| 15 | M14 리시버에도 op rod 구멍을 낸다(M14는 볼트 후퇴 공간 때문에 리시버를 바꿨으니 고려한다). 앞 목재와 위 총열덮개 채색을 기존 그림과 비슷하게 한다 | 앞 목재와 총열덮개를 구형 그림의 수평 명암선(y 236)으로 칠했다 | 46044c475 |
| 16 | 위 총열덮개 쪽, 리시버 앞의 op rod 홈이 M14와 M1 둘 다 없다 | `groove`: op rod가 더 앞에 있는 총열덮개 픽셀을 홈 바닥으로 칠한다. M14 원본 SVG에도 홈을 넣었다 | 8f93468a8 |
| 17 | 가늠쇠가 각진 폴리곤이다. 곡면으로 바꾸면 끝날 것 같다. **그런데 이 방식은 생산성이 안 나온다.** 도형 의도 파악 뒤 살짝만 고치는 소극적 방식이 필요하다 | `redraw`: 가늠쇠를 반타원과 원(열쇠구멍)으로 그렸다. 이후 방식 K(ShapeIntent)를 만들었다 | 3f5f33165 |

정리하면 M1은 그림까지 완성했다. Def와 애니메이션(M1 계획서 Step 3)은 하지 않았다. 게임은 아직 구형 `HD_m1garand.png`를 쓴다.

### 2-2. 결과물 방향성 (사용자가 정한 것)

1. **직교 측면도.**
   - 총구, 총열 끝, 가스 실린더 끝은 수직이다.
   - 원통의 위아래 선은 평행하다.
   - 보어 축과 총몸 윗선은 수평이다.
   - 원근 흔적은 "구형 외형 보존"이라는 이유로도 남기지 않는다.
2. **실측 치수.**
   - 배율은 24.04592 px/cm로 고정한다.
   - 공개 제원(전장, 총열)과 WOG 모델 측정값을 쓴다.
   - 근거 없는 값은 `"source"`에 추정이라고 적는다.
3. **오른쪽 면.**
   - 반대쪽(왼쪽) 부품은 보이는 벽에 그리지 않는다(먼 쪽 파츠로 보낸다).
4. **Z깊이 명암.**
   - 가까울수록 밝게, 재질마다 4~6단 평면으로 칠한다.
   - 원통은 구간마다 단색이고, 굵을수록 밝다.
   - 하이라이트 띠, 면 방향 명암, 2중 테두리, 외곽선(stroke)을 쓰지 않는다.
   - 출처: 사용자 M14 지침 §1-1, 메모리 `weapon-art-z-depth-rules`.
5. **부품마다 따로 그리고 칠한 뒤 합친다.** 모델 오브젝트 하나가 하위 그룹 하나다.
6. **맞닿는 부품은 한 단계 이상 다른 색이다.** 같은 깊이라 같은 색이 되면 `flat_levels`로 떼어 놓는다.
7. **구형 그림의 인상은 지킨다.** 목재 두 톤 명암선처럼 구형 그림에서 정체성이 되는 선은 `paint`로 옮긴다.
8. **원으로 추정되는 윤곽은 원 도형으로 바꾼다.** 곡면은 꺾은선이 아닌 호와 베지어로 그린다.
9. **실물에 있는 홈, 구멍, 노출 구조를 그린다.** op rod 레일 홈과 총열덮개 홈이 그 예다. 움직이는 부품이 비켜나면 드러나는 면을 끝까지 그린다.
10. **작동부는 분리한다.** 가려진 부분까지 전체 형상을 그린다(노리쇠, 작동봉, 스프링, 송탄기, 클립, 탄, 방아쇠, 공이치기, 안전장치).
11. **생산성.** 부품마다 손을 대는 반복을 줄여야 한다. 이 문서 §4의 자동화가 그 답이다.
12. **자료 근거 (2026-12-17, M1895 작업에서 추가).**
    - 추정으로 형상을 정하지 않는다.
    - 참고자료(3D 모델, 사진, 도면)와 대조하고 출처를 기록한다.
    - 작동 부품 목록을 먼저 만든 뒤 작업한다.

### 2-3. 작업 방식 (도구와 설정)

**환경**

| 항목 | 값 |
|---|---|
| UnityPy | `python3`에 있다(1.25.4). `python3 -P ArtSource/LegacyGraph/wog_extract.py ...` |
| 나머지 도구 | `python -I` (Inkscape가 PATH에 있다) |
| WOG 덤프 | `~/Desktop/WOG-dump` (`keys.txt`, `assets/`) |
| 모델 출력 | `.texture/모듈무기/<계열>/wog/` (저장소 밖) |
| 원본 SVG | `ArtSource/<Family>Vector/<family>.svg` |
| 설정 | `ArtSource/<Family>Vector/dimensions.json`, `wog_map.json`, `palette.json`(생성됨) |
| 텍스처 | `Textures/Weapons/ModularGraph/<Family>/` + `manifest.json` (생성물, 손으로 고치지 않음) |

**WOG 모델 구조 (M1에서 확인)**

- 루트 `<모델>_hd` 아래 `receiver`가 조립 상태다.
- `_in`, `_out`, `_cut`, `*_assembly_*`는 분해·단면용 복사본이다. `custom_`은 선택 부품(총검, 조준경)이다. `fire_muzzle`과 `guide_bullet`은 효과와 도우미다. 이것들은 모두 `exclude`로 뺀다.
- 단위는 cm다. 축은 앞 -x, 위 +y, 오른쪽 면(보는 쪽) +z다. 다른 모델은 축을 확인해야 한다.
- 오브젝트 원점이 WOG가 부품을 돌리는 축이다. 끝 자세의 회전축으로 쓴다.
- 이름이 실제 기능과 다를 때가 있다. M1의 `operating_rod_handle`은 작동봉 전체이고, `operating_rod`는 탄창 쪽 멈치다. `map_note`에 적는다.

**`wog_map.json` 항목 (M1 값)**

| 항목 | M1 값 | 뜻 |
|---|---|---|
| `model`, `root`, `exclude` | `m1_garand`, `m1_garand_hd/receiver`, `custom_` `_cut` `fire_muzzle` `guide_bullet` `_assembly_` `_magazine_assembly` `_follower_rod_mechanism` `top_bullets` `bayonet` `scope_` | 조립 상태만 남긴다. 총검·조준경·분해 복사본·탄창 기구 복사본 제외 |
| `axes`, `units_cm` | 앞 -x, 위 +y, 보는 쪽 +z / 1.0 | |
| `align`, `breech`, `bore` | 총열 뒤끝을 `CHAMBER_X, BORE_Y`에 맞춤. 보어 높이는 총열 앞 3 cm 구간의 중심 | |
| `map` | 그래프 파츠 19개 → 모델 오브젝트 이름 | §2-1 #7 |
| `trace.materials` | metal, wood, brass, copper, clip 각 6색, 먼 쪽(어둠)부터 | 금속 `#1a1e25`→`#4d5767`, 목재 `#5c3a29`→`#a06951` |
| `trace.parts.<p>.material`·`objects`·`tip`·`cylinder` | 재질, 오브젝트별 재질, 탄두 구간(탄 뒤끝에서 6.33 cm 앞부터 구리), 원통 단색 | |
| `trace.split` | `receiver_inner` = `receiver`의 먼 쪽 | 연결 조각 단위로 나누고, 보어 평면을 양쪽으로 0.3 cm 넘게 걸치는 조각만 면 단위로 자른다 |
| `trace.slices` | `receiver`를 0.4 cm 층으로 나눠 가까운 쪽 z ≥ 1.0, 먼 쪽 z ≤ -1.0만 남김. `top_level` 4 | op rod 레일 홈은 z 1.4..1.8 층에서 드러난다 |
| `trace.order` | (stock, op_rod), (handguard_rear, op_rod) | 깊이 투표가 틀린 쌍을 고정한다. 작동봉은 개머리판 홈 속에 있어 개머리판 위에 그리고, 총열덮개 뒤쪽이 그 윗부분을 덮는다 |
| `trace.paint` | 개머리판과 총열덮개를 구형 명암선 다각형 안팎으로 4단과 1단 | |
| `trace.flat_levels` | 방향 손잡이 5, 잠금쇠 4, 너트·스프링 3, 가스 실린더 2, 잠금 3, 나사 2, 가늠쇠 3, 가늠쇠 볼트 4, 총열 4 | |
| `trace.cut_behind` | (gas_system, barrel) | 가스 실린더 메시가 총열 뒤를 감싼다 |
| `trace.groove` | handguard_rear by op_rod, 단계 0 | |
| `trace.redraw` | 가늠쇠: 반타원(rx 26.1, ry 22.5)과 반지름 5 px 원 | 손으로 맞춘 경로라 다시 추적해도 유지된다 |

**`wog_trace.py` 상수**

| 상수 | 값 | 뜻 |
|---|---|---|
| `SS` | 4 | 투영 초과 표본 |
| `LEVELS` | 6 | 재질당 깊이 단계 |
| `RANGE_PCT` | (0.5, 99.9) | 재질 깊이 범위(투영 면적 백분위) |
| `BASE_GROW` | 1 px | 외곽 키우기. 맞닿는 부품이 겹친다 |
| `STEP_OPEN` | 3 px | 이보다 얇은 단계는 버린다 |
| `EPSILON` | 0.35 px | 단순화 허용치 |
| `MIN_AREA` / `STEP_MIN_AREA` | 1.5 / 8 px² | 이보다 작은 외곽 조각 / 깊이 단계는 버린다 |
| `CIRCLE_TOL` / `CIRCLE_MIN_R` | 0.35 px 또는 반지름의 6% / 1.2 px | 원 판정 |
| `CUT_EPS_CM` | 0.05 | `cut_behind` 판정 거리 |
| `SPLIT_SPAN_CM` | 0.3 | 면 단위로 자를 조각 |

**`dimensions.json` (M1)**

- 캔버스 2860×620. `BUTT_X` 100, `BORE_Y` 220.
- 모델에서 잰 기준선:
  - `MUZZLE_X` 110.25 cm
  - `CHAMBER_X` 49.74 cm
  - `RECEIVER_FACE_X` 1339 px
  - `LOWER_BAND_X` 75.8 cm
  - `GAS_CYLINDER_X` 94.32 cm
- `assemblies.default`: `wog_trace.py`가 깊이 투표로 쓴다.
- `cylinders`: 보이는 총열 구간만 적는다. 약실 앞과 총구.
- `poses` 5개: `bolt_back`(-226 px), `charge_mid`, `trigger_pulled`, `clip_entering`, `clip_ejecting`.
  - 회전축은 WOG 오브젝트 원점이다. 방아쇠 940.6, 330.4 / 클립 1122.7, 289.3.
- `allowGaps`: 모델 실루엣의 오목한 모서리(총몸 두 쪽의 외곽 홈, 안전장치·방아쇠울 V자 홈)만 넣는다.
- 모델의 개머리판과 총열덮개 윗선은 직선이 아니다. 그래서 `edges` 검사와 Y 기준선 3개는 뺐다.

**검증 수치 (M1 최종)**

- `check_art` 실패 0. 구형 실루엣 IoU 0.621.
- `selftest` 실패 0.
- WOG 대조 IoU: 파츠마다 0.89–0.99, 위치 차이 0.1 cm 미만.
  - 예외: 총몸 0.82(먼 쪽을 따로 나눔), 작동봉 스프링 0.74(가는 코일).
- 실측: 전장 0%, 총열 +0.1%, 총몸 -0.3%.

### 2-4. M1에서 생긴 문제와 해결 (자동화에서 처음부터 막을 것)

| 문제 | 원인 | 해결 | 자동화 규칙 |
|---|---|---|---|
| 임의로 그린 형상이 실물과 크게 다름 | 근거 없이 손으로 그림 | WOG 투영 | 모델이 있으면 처음부터 투영한다. 손그림을 먼저 하지 않는다 |
| 면 방향 명암 | 규칙 미확인 | Z깊이 포스터화 | 깊이 명암만 구현한다 |
| 핀·손잡이가 큰 부품에 묻힘 | 파츠 단위 투영 | 오브젝트 단위 투영 | 항상 오브젝트 단위로 한다 |
| 왼쪽 부품이 오른쪽 벽에 그려짐 | 보어 평면으로 면을 자름 | 연결 조각 단위 분리 | 조각 중심 깊이로 보내고, 걸친 조각만 자른다 |
| 부품 사이 머리카락 틈 | 픽셀 중심 판정 | 반 픽셀 포함, 1 px 키움 | 기본값 |
| op rod 레일 홈이 안 보임 | 벽이 한 메시라 단차가 한 색 | Z 층 나누기와 층 선택 | 층 시트를 자동으로 만들고, 단차가 드러나는 층을 판정한다(§4 S5) |
| 작동봉 순서가 틀림 | 깊이 투표(홈 속 막대) | `order` | 홈 검출 결과로 순서를 정한다 |
| 개머리판 명암이 구형 그림과 다름 | 깊이 단계만 씀 | `paint` 명암선 | 구형 그림에서 명암 경계를 자동으로 잰다(§4 S6) |
| 총열이 가스 실린더에 가려짐 | 감싸는 메시 | `cut_behind` | 감싸는 쌍을 자동 검출한다 |
| 총열과 관이 같은 색 | 같은 지름 | `flat_levels` | 맞닿은 쌍의 색 차이를 검사해 자동으로 뗀다 |
| 총열덮개 op rod 홈 없음 | 순서상 총열덮개가 위 | `groove` | 앞에 있는 막대가 지나는 면을 자동으로 홈으로 만든다 |
| 가늠쇠가 각짐 | 꺾은선 추적 | `redraw`(손으로 맞춘 호) | 원·타원호 맞춤을 자동으로 한다(§4 S7) |
| 넓게 자르면 엉뚱한 곳(양각대 다리)까지 바뀜 | 규칙 범위가 넓음 | 범위 축소 | 총구 4% 안, 양 끝이 보어 대역 안인 것만 |
| 새로 쓴 텍스처를 다른 프로그램이 잡음 | Windows 파일 잠금(Errno 22) | 임시 파일과 재시도 | 모든 쓰기는 재시도한다 |
| 손으로 고친 SVG가 생성기로 덮어씀 | 생성기 재실행 | 빈 그룹만 채움, `--force` | 사용자가 고친 그룹은 읽기 전용으로 둔다(사용자 지침 §4) |

---

## 3. 이 방식을 다른 총기에 쓸 때 정해야 하는 것

부품마다 판단이 들어가는 지점이다. 자동화(§4)는 이 판단을 규칙으로 바꾼다. 판단할 수 없으면 사용자 검수로 넘긴다.

1. **모델 형식이 맞는지.** §1-2의 "근사"면 차이 부품 목록을 만든다.
2. **부품 대응(`map`).** 모델 오브젝트를 그래프 파츠로 묶는다. 작동부는 따로 묶는다.
3. **작동 부품 목록.** 움직임, 회전축, 이동량, 가려짐, 레이어 순서. 자료 출처도 적는다([작동 부품 목록](LegacyGunAnimation_WorkingParts.md) 형식).
4. **보이는 면.** 오른쪽 면이 기본이다. 반대쪽 부품은 먼 쪽 파츠로 보낸다.
5. **구형 그림에서 지킬 인상.** 명암선, 색.
6. **치수 근거.** 공개 제원과 모델 측정값.

---

## 4. 자동화 절차 (M1 작업의 완전 자동화)

모든 단계는 같은 입력이면 같은 출력을 낸다. 사람의 판단은 G1~G3 검수에서만 한다.

입력은 셋이다.
- Helodrace 총기 defName
- WOG 모델 이름
- 공개 제원(전장, 총열 길이)과 출처

### S0. 준비 검사

- UnityPy(`python3`), Inkscape, `keys.txt`에 모델 키가 있는지, 구형 PNG와 `.kra`가 있는지 확인한다.
- 없으면 중단하고 무엇이 없는지 보고한다.

### S1. 모델 풀기

```
python3 -P ArtSource/LegacyGraph/wog_extract.py <model> --out .texture/모듈무기/<family>/wog/raw
```

- 출력: `hierarchy.txt`, `meshes.npz`, `parts.json`(이름, 경로, 상자, 원점).
- 자동 판정:
  - 루트(`<모델>_hd`)와 조립 하위 트리를 찾는다. 분해 복사본(`_in`/`_out`/`_cut`/`_assembly_`)과 `custom_`을 뺀다.
  - **축.** 가장 긴 상자 축이 앞뒤 축이다. 총열 오브젝트의 앞끝 방향이 앞이다. 개머리판이나 손잡이가 있는 쪽이 아래다. 보는 쪽은 오른쪽이다. 장전 손잡이나 작동봉 손잡이가 있으면 그쪽이 오른쪽이다.
  - 풀리지 않는 메시는 건너뛰고 목록에 적는다.

### S2. 부품 대응 초안 (`wog_map.json` 생성)

- 이름 사전으로 오브젝트를 파츠에 묶는다. 사전 항목:
  - barrel → `barrel`
  - receiver / frame → `receiver`
  - bolt / extractor / ejector / firing_pin → `bolt`
  - operating_rod_handle / slide / charging_handle → `op_rod` 또는 `charging_handle`
  - trigger_housing / guard → `trigger_group`
  - trigger, hammer, safety → 각각 같은 이름 파츠
  - stock / butt_plate → `stock`
  - handguard / forearm → `handguard`
  - magazine / follower / clip → `magazine`·`clip`
  - case_N / bullet_N → `rounds`
  - sling_swivel → `sling_swivels`
  - front_sight / gas_cylinder → `gas_system` 또는 `front_sight`
- 이름이 `Cylinder12`, `Object05`처럼 의미가 없는 오브젝트(M16A1, BAR, M1919 등)는 다음 순서로 묶는다.
  1. 상자 포함 관계
  2. 계층 부모
  3. 이웃 부품과의 접촉
  4. 그래도 남으면 "미배정" 목록에 넣는다.
- 작동부는 [작동 부품 목록](LegacyGunAnimation_WorkingParts.md)을 따라 따로 묶는다.
- 재질:
  - stock / handguard / grip이 목재 모델이면 wood
  - case → brass, bullet → copper
  - 나머지 → metal
  - 색 사다리는 M1 값을 기본으로 쓰고, 구형 그림의 평균색으로 밝기 중심만 옮긴다.
- **G1 검수 (사용자):** 대응표와 미배정 목록, 작동 부품 목록, 반대 면 부품 목록을 확인받는다.

### S3. 치수표와 뼈대

- `dimensions.json`을 만든다.
  - 캔버스: 전장 × 24.04592 px + 여백. 높이는 모델 높이에 맞춘다.
  - `BUTT_X` 100. `BORE_Y`는 위 여백 + 보어 높이.
  - 기준선 `MUZZLE_X`, `CHAMBER_X`, `RECEIVER_FACE_X` 등을 모델에서 잰다. `source`에 "WOG model ..."이라고 적는다.
  - 구형 그림 `legacy`: 외곽선을 뺀 폭(`span_px`)과 k.
  - `poses`: 작동 부품 목록의 이동량과 회전각에서 만든다. 회전축은 모델 오브젝트 원점이다.
- 실행:

```
python -I ArtSource/LegacyGraph/svg_scaffold.py <Family>
```

### S4. 대조 시트

```
python -I ArtSource/LegacyGraph/wog_sheet.py <Family> --wog <raw> --out .texture/모듈무기/<family>/wog --svg-layer
```

- 출력은 `wog_side.png`, `wog_vs_graph.png`, `parts_sheet.png`, `wog_trace.png`, `parts.json`이다.
- 공개 제원과 모델 전장의 차이를 표로 만든다. 1%를 넘으면 기록한다.

### S5. 투영과 자동 보정

```
python -I ArtSource/LegacyGraph/wog_trace.py <Family> --wog <raw> --force --slice-sheet <dir>
```

M1에서 손으로 넣은 설정을 아래 규칙으로 자동으로 정한다. 지금 도구에 없는 규칙은 "구현 필요"로 표시했다.

| 설정 | 자동 규칙 | 상태 |
|---|---|---|
| 오브젝트 단위 투영, 1 px 키움, 반 픽셀 포함 | 기본값 | 있음 |
| 깊이 6단, 원통 단색 | 기본값. 원통 판정은 오브젝트 단면이 원에 가깝고 길이가 지름의 3배 이상일 때 | 원통 자동 판정은 구현 필요 |
| `split` (가까운 벽 / 먼 벽) | 보어 평면 양쪽에 두께가 있는 큰 메시(리시버, 프레임)는 항상 나눈다 | 대상 선택은 구현 필요 |
| `slices` | 큰 메시를 0.4 cm 층으로 자른다. 층마다 앞쪽 층에 없는 닫힌 오목 영역(홈, 레일)이 처음 드러나는 층과 벽 층만 남긴다. 두 벽 사이 층은 뺀다 | 층 선택 판정은 구현 필요 |
| `order` | 한 파츠가 다른 파츠의 홈 안에 들어 있으면(다른 파츠 깊이가 앞뒤 양쪽으로 감쌈) 안에 있는 쪽을 감싸는 파츠 위, 홈을 덮는 파츠 아래에 둔다 | 구현 필요 |
| `cut_behind` | 위 파츠가 아래 파츠를 감싸 실루엣 안에서 아래 파츠보다 뒤에 있는 픽셀이 30% 이상이면 자동으로 넣는다 | 구현 필요 |
| `groove` | 움직이는 막대(작동봉, 장전 손잡이)가 고정 파츠보다 앞에 있는 겹침 픽셀이 있으면 그 파츠에 홈 바닥 단계 0을 칠한다 | 구현 필요 |
| `flat_levels` | 맞닿은(1 px 이내) 두 오브젝트가 같은 단계면, 지름이 큰 쪽(또는 더 앞쪽)을 한 단계 밝게 한다. 둘레 4 px 안이 모두 같은 색인 작은 원형 부품도 뗀다 | 구현 필요 |
| 원 도형 | 0.35 px 또는 반지름 6% 안이면 원 | 있음 |
| `redraw` (곡면) | 꺾은선 구간을 원호, 타원호, 3차 베지어로 맞춘다. 오차 0.5 px 안이면 바꾼다 | 구현 필요 |
| 총구 끝면 | 총구 쪽 끝 4% 안, 양 끝이 보어 대역 안인 면을 수직으로 세운다. 불룩한 끝은 평평하게 한다 | 구형 도형 쪽(`legacy_anim.py`)과 투영 쪽(`wog_trace.py` `trace.square_muzzle`) 모두 있음 |

### S6. 구형 그림 인상 옮기기

- 목재 명암선(`paint`):
  - 구형 PNG의 목재 영역에서 열마다 밝은 색과 어두운 색의 경계 높이를 잰다.
  - 그 높이를 그 열 목재 높이에 대한 비율로 바꾼다.
  - 새 그림에 같은 비율로 옮기고 직선 구간으로 단순화한다(M1: 개머리 뒤끝 → 손잡이 → 총몸 앞, 총몸 앞부터는 수평 y 236).
  - 자동화 상태: 구현 필요. M1은 손으로 쟀다.
- 금속 색: 구형 그림의 금속 평균 명도를 6단 사다리의 3~4단에 맞춘다.

### S7. 내보내기와 검사

```
python -I ArtSource/LegacyGraph/svg_extract.py <Family>
python -I ArtSource/LegacyGraph/check_art.py <Family> --out ArtSource/<Family>Vector/review
python -I ArtSource/LegacyGraph/selftest.py
```

- 통과 기준(규칙 §9):
  - 이음매 틈 0
  - 원통 직교
  - 끝 자세 구멍 0
  - 팔레트 밖 색 0
  - WOG 대조 IoU 0.85 이상(가는 코일은 예외로 기록)
  - 실측 ±1%
- 실패하면 원인을 분류해 S5의 해당 규칙을 고친다. `allowGaps`는 모델 실루엣의 오목한 모서리일 때만 넣는다.
- **G2 검수 (사용자):** 이 이미지들을 나란히 보낸다.
  - 구형 그림, 새 그림, 겹침 (`compare_legacy.png`)
  - 끝 자세 전부
  - WOG 대조 시트

### S8. Def와 애니메이션

- 비모딩 구형 총기(2026-12-16 사용자 결정): 파츠를 여럿으로 나누지 않고 애니메이션만 붙인다.
  - 본체 하나와 작동부만 둔다.
  - `legacy_anim.py`의 frame, 파츠, 클립 생성기를 쓴다. 입력은 그 총의 `anim_spec.json`이다.
  - 그림만 W 투영 SVG에서 렌더한 것으로 바꾼다. `wog_auto.py build` 다음에 `wog_auto.py anim-spec <Family> --work <폴더>`, `legacy_anim.py art`, `legacy_anim.py defs` 순서로 돌린다(아래 "legacy_anim 연결 결과").
- 모딩 총기(M1, M14 계열): M1 계획서 Step 3 절차.
- 게임 검사:

```
Source/Tests/ModularGraph/Start-Checks.ps1 -RuntimeRoot .codex-staging/ModularGraph/<name>
```

  - 통과 수가 줄지 않고 실패가 0이어야 한다.
- **G3 검수 (사용자):** 맵·모딩 창 실제 크기 스크린샷과 애니메이션 끝 자세.

### S9. 기록과 커밋

- 설계서의 해당 Step 아래 `#### Step N 결과 (YYYY-MM-DD)`를 쓴다.
- 자기 변경만 `main`에 커밋한다.
- 저장소 밖(모델, 렌더)에 둔 파일은 경로만 적는다.

---

## 5. 자동화를 위해 남은 도구 작업

S5·S6에서 "구현 필요"로 표시한 것을 묶었다. 한 번에 하나씩 만들고, 만들 때마다 M1에 돌려서 손으로 넣은 설정을 그대로 다시 만드는지 확인한다(M1 설정이 정답 자료다).

1. 대응 초안 생성기(S2). 이름 사전과 상자·접촉 규칙.
2. 축 자동 판정(S1).
3. 원통 자동 판정.
4. `cut_behind`, `order`, `groove` 자동 검출.
5. `flat_levels` 자동 분리(맞닿은 같은 색).
6. `slices` 층 선택 판정.
7. 곡선 맞춤(`redraw` 자동화).
8. 구형 명암선 측정(`paint` 자동화).
9. 투영 SVG에서 애니메이션 전용 생성기(`legacy_anim.py`)로 잇는 경로.
10. 총구 끝면 정리를 투영 쪽에도 적용.

**완료 기준:** 위 1~8로 M1을 처음부터 다시 만든 `wog_map.json`이 지금 손으로 만든 것과 같은 그림을 낸다. 파츠별 IoU 0.98 이상이고, 다른 부분은 이유를 적는다.

#### 자동화 도구 결과 (2026-12-17)

**도구:** `ArtSource/LegacyGraph/wog_auto.py`. 명령 하나로 S2~S7을 돈다.

```
python3 -P ArtSource/LegacyGraph/wog_auto.py build <Family> --wog <풀어 둔 모델> --model <모델 이름> --work <작업 폴더>
```

순서: `init`(대응 초안) → `dims`(치수표) → `svg_scaffold.py`(뼈대) → `derive`(자동 보정) → `wog_trace.py`(투영) → `svg_extract.py`(내보내기). 결과는 작업 폴더에만 쓴다. 저장소 텍스처는 바꾸지 않는다. 비교는 `wog_auto.py compare`(대응표끼리)와 `compare-art`(텍스처끼리: 파츠별 IoU·같은 색 비율, `--compose`로 조립 그림 위아래 비교)로 한다.

| §5 항목 | 상태 | 방법 |
|---|---|---|
| 1. 대응 초안 | 완료 | 뿌리 경로는 복사본(`_in`/`_out`/`_cut`)이 아닌 물체 90% 이상을 품는 가장 깊은 경로다. 이름 사전과 보조 묶음 역할, 조상 이름 상속을 쓴다. 남은 물체는 꼭짓점 사이 중앙 거리로 가장 가까운 물체의 파츠에 넣고 `auto.unnamed`와 검토 목록에 적는다. |
| 2. 축 | 완료 | 총열 긴 축이 앞, 조준기·덮개 쪽이 위다. 오른쪽은 위 × 앞(왼손 좌표계)이다. |
| 3. 원통 | 완료 | 선반 고리 점수 0.25 이상이면 `cylinder`다. 긴 부품 중 둥근 열이 60% 이상이면 `round_columns`(열마다 최대 깊이 한 색)이다. |
| 4. 순서·자르기·홈 | 완료 | 잘못 덮인 화소 합을 최소로 하는 삽입 탐색을 쓴다(움직이는 파츠 ×3). 움직이는 파츠가 1000 px 이상 앞이면 고정한다. 고정 파츠끼리는 4 px 이상일 때 `cut_behind`다. 홈은 1 cm 이상 들어간 열린 홈에만 판다. |
| 5. flat_levels | 완료 | 같은 재질이 같은 단계로 12 px 이상, 경계의 절반 넘게 맞닿으면 나눈다. 작은 쪽을 최대 두 단계까지 옮기고, 긴 경계부터 처리한다. |
| 6. slices | 완료 | 1.5 cm 이상 두꺼운 고정 금속 물체를 0.4 cm 층으로 자른다. 가장 큰 층의 0.3배 미만인 층이 양쪽 벽 사이에 이어지면 틈으로 본다. |
| 7. 곡선 맞춤 | 완료 (아래 결과) | `trace.fit_arcs`. 짧은 면이 이어진 구간을 원 또는 축 정렬 타원 호로 바꾼다. |
| 8. 명암선 | 완료 | 구형 그림에서 목재 밝음/어두움 경계를 열마다 재고, 목재 높이 비율로 옮긴다. 중앙값 41 px와 RDP 4 px로 다듬는다. 단계는 구형 명도에 가까운 사다리 단계다. |
| 재질(추가) | 완료 | 이름 규칙이 없는 고정 파츠 물체는 구형 그림 위에서 보이는 화소의 70% 이상이 목재색이면 목재, 15% 이하면 금속으로 정한다. 그 사이이면서 2000 px 이상이면 검토 목록에 넣는다. |
| 치수표(추가) | 완료 | 기존 `dimensions.json`의 캔버스에 모델이 들어가면 캔버스·기준선·구형 그림 배치를 그대로 쓴다. 없으면 모델에서 재고, 구형 그림을 실루엣이 가장 많이 겹치는 위치에 놓는다. |
| 9. legacy_anim 연결 | 완료 (아래 결과) | `wog_auto.py anim-spec`와 `legacy_anim.py`의 `wog` 그림 원본 |
| 10. 투영 총구 끝면 | 완료 (아래 결과) | `trace.square_muzzle` |

**M1 처음부터 재생성 (손 설정 없음, `build` 한 번, 약 1분 30초):**
- `compare`: 뿌리, 축, 제외 목록, 84개 물체의 파츠 배정이 손 지도와 같다.
- 캔버스 2860×620은 유지된다. 그려진 순서는 손 순서와 주요 관계가 같다. 작동봉은 개머리판 위로 고정되고, 작동봉 홈은 뒤 핸드가드에 하나만 파인다.
- 실루엣 IoU(손 텍스처 대비): 19개 중 18개가 0.98 이상이다(0.982~1.000).
  - 예외인 `handguard_rear`(0.861)는 자동이 총열이 더 가까운 곳 312 px를 `cut_behind`로 잘라서 생긴다. 손 지도는 이것을 자르지 않았다. 모델 깊이로는 자동 쪽이 맞다.
- 같은 색 비율이 0.9 미만인 파츠(총열 0.19, 가스 장치 0.11, 볼트 0.37, 공이치기 0.38, 핸드가드, 개머리판 0.70 등)는 모두 단계 선택 차이다. 손 작업에서 사람이 본 인상으로 고른 `flat_levels`와 명암 단계를 자동은 깊이 단계와 충돌 규칙으로 고른다.
  - 총열과 가스 장치는 자동이 한 단계 밝다.
  - 개머리판 명암 단계는 자동이 3/1, 손이 4/1이다.
  - 조립 그림은 위아래가 거의 같다.
- 판정: 완료 기준의 IoU는 18/19가 충족했다. 나머지 1개와 색 차이는 위 이유로 설명된다. 곡선 맞춤(7)이 없어서 조준기 고리 같은 원형 부품은 손 결과처럼 정확한 원이 아니다.

**두 번째 총(M1903, `springfield_m1903`) 시험:**
- 손 지도 없이 `build`로 그렸다.
- 목재 개머리판, 노리쇠, 탄창, 방아쇠울, 띠쇠, 조준기는 제자리에 나온다.
- 남은 문제:
  - 상부 핸드가드 `Cylinder01`은 이름 규칙이 없다. 구형 그림에서 목재색이 45%뿐이라(구형 그림의 비율이 모델과 다름) 금속으로 남았다. 검토 목록에 올라간다.
  - 이름 없는 작은 물체 7개(나사·핀)가 구형 그림 위치 때문에 목재로 바뀐다. 구형 그림이 생략한 금속 부속일 수 있다.
  - `upper_band` 등 이름 없는 띠쇠가 `stock` 파츠에 들어간다(가장 가까운 물체 규칙). 띠쇠 역할 이름을 사전에 더해야 한다.
- 결론: 이름이 정리되지 않은 모델은 `auto.review`, `auto.derive_review`를 사람이 한 번 보고 `map`·`objects` 몇 줄을 고친 다음 `derive`부터 다시 돌린다.

**상수**는 `wog_auto.py` 머리에 있다:
- slices: `SLICE_STEP_CM` 0.4, `SLICE_MIN_THICK_CM` 1.5, `SLICE_GAP` 0.3
- 겹침: `MIN_REGION_PX` 4, `MOVING_WEIGHT` 3, `PIN_MIN_PX` 1000
- 홈: `GROOVE_MIN_PX` 200, `GROOVE_DEPTH_CM` 1.0
- 맞닿음·flat_levels: `TOUCH_SAME` 0.5, `TOUCH_MIN_PX` 12, `FLAT_MAX_PX` 3000, `ONE_COLOUR` 0.8, `FLAT_MAX_SHIFT` 2
- 명암선: `PAINT_SMOOTH_PX` 41, `PAINT_OUTLIER_PX` 6, `PAINT_EPS_PX` 4
- 원통: `RING_MIN` 0.25, `ARCH_MIN` 0.6
- 구형 그림 재질: `LEGACY_WOOD_SHARE` 0.7, `LEGACY_METAL_SHARE` 0.15

**남은 과제:**
- 곡선 맞춤(7)
- legacy_anim 연결(9)
- 투영 총구 끝면(10)
- 띠쇠·핸드가드 이름 사전 보강
- 구형 그림 재질 판정에서 작은 부속의 오판 줄이기

#### 곡선 맞춤 결과 (2026-12-17)

**방법** (`wog_trace.py`, `trace.fit_arcs: true`일 때. `wog_auto.py init`이 켠다. 손 지도에는 없으므로 손 지도로 다시 그린 결과는 그대로다):
1. 단순화한 윤곽 꼭짓점 중에서 꺾임이 1°~40°인 꼭짓점이 이어진 구간을 찾는다. 면은 3개 이상이어야 한다. 40°보다 크게 꺾이면 모서리, 1°보다 작으면 직선 변으로 둔다.
2. 그 구간의 세밀한 윤곽점(0.5 SS px 단순화)이 원 하나 위에 있으면 원, 아니면 축 정렬 타원(축 비율 2 이하) 위에 있으면 타원으로 맞춘다. 허용 오차는 1.0 px 또는 반지름의 3% 중 큰 값이다. 모델의 16각 원형 부품은 참 원에서 약 0.9 px 떨어진다.
3. 윤곽이 한 방향으로만 돌아야 하고, 각도가 40° 이상이어야 하며, 양 끝 꼭짓점도 곡선 위에 있어야 한다.
4. 호를 90° 이하 조각으로 나눠 쓴다. 그러면 큰 호 선택이 필요 없고, SVG가 고르는 중심이 맞춘 중심과 같다.
5. 렌더러가 그리는 방식(SVG 1.1 F.6.5)으로 각 조각을 다시 계산해, 바꾸려는 윤곽에서 1.5배 오차 넘게 벗어나는지 본다. 벗어나면 원래 직선을 둔다.
6. 닫힌 원 전체는 기존 `fit_circle`이 맡는다.

**M1 처음부터 재생성 (호 포함):**
- SVG에 호 조각 360개가 생겼다.
- 가늠쇠: 자동 결과는 `A26.52,26.52`로 2623.25,163.25 → 2675.5,165다. 손 `redraw`의 `A26.125,22.5`(164.25에서 시작)와 거의 같은 곡선이 나온다. 손 설정 없이 손 작업과 같은 결과다.
- 방아쇠울 고리, 볼트·작동봉 둥근 끝도 각진 면 대신 곡선이 된다.
- 실루엣 IoU(손 텍스처 대비)는 호를 넣기 전과 비슷하다:
  - 0.98 이상: 19개 중 16개
  - `handguard_rear` 0.861: 기존 `cut_behind` 차이
  - `op_rod_spring` 0.969, `hammer` 0.978: 손은 다각형이고 자동은 곡선이라 생기는 가장자리 차이
- 시행착오:
  - 큰 호 플래그와 반지름 축소로 SVG가 다른 중심을 고르면서 수신기 위에 반원이 생겼다. 90° 조각으로 나누고 다시 그려 확인해 막았다.
  - 꼭짓점마다 꺾임 방향이 같아야 한다는 조건은 계단 흔들림 때문에 가늠쇠 곡선을 끊었다. 그래서 각도 단조 조건으로 바꿨다.
- M1903 `build`: 호 65개. 오류나 부풀어 오른 곡선이 없다.

**치수표 보완:** 기존 캔버스를 유지할 때, 기존 기준선에 없는 `CHAMBER_X`/`MUZZLE_X`는 모델 측정값으로 채운다(M1903).

**남은 과제:**
- 조준 구멍처럼 면이 2개뿐인 작은 곡선은 직선으로 남는다(`ARC_MIN_SEGS` 3).
- legacy_anim 연결(9)
- 투영 총구 끝면(10)

#### legacy_anim 연결 결과 (2026-12-17)

**`legacy_anim.py`에 추가한 것:** `anim_spec.json`에 `wog` {"svg", "dims"}가 있으면 Krita 파일 대신 투영 SVG에서 도형을 읽는다(`source_shapes`).
- 모델 물체 하나(파츠 그룹 안의 하위 그룹)가 도형 하나다. 번호는 문서 순서대로 아래부터 매긴다.
- "kra px"는 그 SVG의 캔버스 px다. 그래서 `span_kra`는 BUTT_X부터 MUZZLE_X까지, `bore_kra_y`는 BORE_Y이고 배율 k는 1이다.
- 상자는 경로 점과 호 끝점에서 잰다(`svg_box`). 투영 그림은 이미 수평이고 총구 끝면도 정리되어 있어 `edit_shapes`는 건너뛴다.
- 구형 그림 배치는 빌드의 `dimensions.json`에서 가져온다.
- 기울기가 0이면 `kra_extract`를 읽지 않는다.
- Krita 방식의 결과는 바뀌지 않는다. M1903으로 다시 돌려 확인했다.

**`wog_auto.py anim-spec <Family> --work <build 폴더>`:**
1. 기존 `anim_spec.json`을 바탕으로 새 스펙을 쓴다.
2. 투영 SVG와 치수표는 `ArtSource/<Family>Vector/wog/<family>_traced*.`로 복사한다.
3. 움직이는 파츠는 W 역할로 정한다:

   | W 역할 | legacy_anim 파츠 |
   |---|---|
   | bolt·op_rod·charging_handle | BoltCarrier/ChargingHandle 파츠 |
   | 이름이 handle·knob·sphere로 시작하는 물체 | BoltHandle 파츠 |
   | trigger | Trigger |
   | lever | Lever |
   | magazine 계열 | magazine. 고정 탄창이면 magazine 물체만 |

4. 나머지는 고정이다. 투영 그림의 그리는 순서대로 묶음을 나누고, 가장 큰 묶음을 `body`, 나머지를 `fixed_N`으로 한다. 움직이는 파츠가 여러 묶음에 흩어져 있으면 가장 큰 묶음 자리로 모으고 검토 목록에 적는다.
5. 손·배출구·탄창 입구·회전축 점은 옛 캔버스에서 새 캔버스로 옮긴다(개머리판 끝과 배율이 같고, 총열 축끼리 맞춘다).
6. `allowGaps`는 모든 그룹 쌍에 둔다. 따로 내보낸 그룹이 맞닿는 곳의 안티에일리어싱 실선 때문이다.

**M1903으로 끝까지 시험** (`build` → `anim-spec` → `art` → `defs` → 게임 검사; 시험 뒤 M1903 파일은 모두 원래대로 돌림):
- 파츠: `body` < `trigger` < `magazine`(고정) < `fixed_1`(개머리판 쪽) < `bolt`, 그리고 `bolt_handle`. 볼트 물체 15개, 손잡이 공 1개.
- `check_art`: 실패 0. 볼트 후퇴 자세에서 볼트와 손잡이가 함께 물러난다.
- 게임 검사: PASS 862, FAIL 0.
  - 기준 863보다 1 적다. 옛 Lower·Upper 텍스처 두 장이 Fixed1 한 장이 되어 텍스처 읽기 검사가 하나 줄었다.
  - 로그의 TraderKindDef 참조 오류 2건은 작업 중인 무역 Def 변경 때문이고 이 작업과 무관하다.
- M1903을 이 경로로 실제 전환하지는 않았다. 상부 핸드가드가 금속으로 남고(재질 검토 항목), 손잡이 줄기가 `bolt` 메시에 붙어 있어 손잡이 회전은 공만 돈다. 전환 전에 `map`·`objects`를 고치고 G3 검수를 받아야 한다.

**남은 과제:**
- 손잡이가 볼트 메시와 한 덩어리인 모델의 손잡이 분리
- 투영 총구 끝면(10)

#### 투영 총구 끝면 결과 (2026-12-17)

**방법** (`wog_trace.py` `square_front`, `trace.square_muzzle: true`일 때. `wog_auto.py init`이 켠다. 손 지도는 그대로다). 규칙 §2: 원통 끝은 수직 직선이다.
1. 윤곽의 가장 앞 x가 MUZZLE_X에서 개머리판–총구 길이의 4% 안이면 대상이다.
2. 그 앞점 둘레에서 앞 x로부터 5 px 안에 이어진 점들이 앞 끝 구간이다. 이 구간이 보어선 ±2 cm 안에 있어야 한다. 그래서 조준기·착검 돌기는 그대로 둔다.
3. 구간을 앞 x에 세운 수직 면으로 바꾼다. 모서리는 다른 투영 모서리와 같이 1 px로 깎는다.
4. 바꾼 모서리는 45° 꺾임이라 곡선 맞춤(7)이 호로 만들지 않는다.

**결과:**
- M1903: 총열 앞 끝이 3~4 px 깊이로 둥글었다(모델의 크라운). 이제 x 2757.5에서 곧게 선다.
- M1: 2 px 모따기가 1 px 모서리의 곧은 면이 되었다(x 2750.5).
- 실루엣 IoU는 바뀌지 않았다(M1: 손 텍스처 대비 앞 결과와 같음).
- 자체 테스트: 실패 0.

**§5 남은 과제:** 10개 도구 항목은 모두 만들었다. 남은 것:
- 이름이 정리되지 않은 모델의 대응·재질 검토(M1903 상부 핸드가드, 띠쇠, 작은 부속)
- 볼트 메시에 붙은 손잡이 분리
- 조준 구멍 같은 아주 작은 곡선
- 손 작업과 단계 선택이 다른 곳의 색(자동은 깊이 단계와 충돌 규칙을 따른다)

#### M1903 W 전환 결과 (2026-12-17)

Graylock M1903(`SprMThree`, 모델 `springfield_m1903`)의 그림을 구형 Krita 도형에서 WOG 투영으로 바꿨다. 비모딩 애니메이션 총(S8) 그대로다.

**순서:**
1. `init` 초안을 사람이 고쳐 `ArtSource/SprMThreeVector/wog_map.json`에 둔다.
2. `build --map`
3. `anim-spec`
4. `legacy_anim.py art`, `defs`, `brief`
5. 게임 검사

**대응 지도 수정** (`auto.hand`에 기록):
- `pieces`(새 기능, `wog_sheet.cut_pieces`): 한 모델 물체의 면을 중심 좌표로 나눠 이름 붙은 물체로 만든다. 볼트 손잡이가 볼트 메시와 한 덩어리라, 보는 쪽으로 1.1 cm 넘게 나온 면을 `bolt_handle`로 잘랐다. 볼트 몸통 지름이 1.8 cm이고 손잡이는 5.5 cm까지 나온다.
- `Cylinder01` = 호두나무 상부 핸드가드. 총열 파츠에서 개머리판 파츠로 옮기고 목재로 바꿨다.
- 구형 그림이 생략한 금속 부속은 금속으로 고정하고 구형 그림 재질 판정에서 뺐다:
  - 개머리판 끝판 나사·뚜껑 부품
  - 개머리판 관통 볼트 끝
  - 하부 띠쇠 스프링
  - 끝판 `Rectangle12`
  - 하부 띠쇠 `Circle05`
- `Sphere01`은 반대쪽(z −1.4)에 있어 손잡이 공이 아니다. 그래서 `anim-spec`의 손잡이 이름 규칙에서 sphere를 뺐다.

**도구 보완:**
- `build --map`: 고친 지도에서 시작한다.
- `dims`: 기존 캔버스를 유지해도, 모델에서 재지 않은 `CHAMBER_X`/`MUZZLE_X`(구형 길이 109.7 cm)는 모델 값으로 바꾼다. 총구 110.47 cm.
- `anim-spec`에서 그림으로 정하는 점과 회전축:
  - 총구는 총열 축 위 MUZZLE_X다.
  - `handle`/`action_hand`는 손잡이 조각의 가장 낮은 끝(공)이다.
  - 손잡이 회전축은 손잡이 뿌리 x의 총열 축이다.
  - 방아쇠 회전축은 방아쇠 위쪽(핀 자리)이다.
  - 나머지 점은 옛 그림에서 옮겼다(brief 그림으로 확인).

**결과:**
- 파츠: `body` < `trigger` < `magazine`(고정 탄창) < `fixed_1`(개머리판·핸드가드·띠쇠) < `bolt`(물체 16개) < `bolt_handle`
- `check_art`: 실패 0
- 볼트 후퇴 자세: 볼트와 손잡이가 9.5 cm 함께 물러나고 방아쇠가 돈다.
- 게임 검사: PASS 862, FAIL 0. 기준 863보다 1 적은 것은 Lower·Upper 텍스처 두 장이 Fixed1 한 장이 되어 텍스처 읽기 검사가 하나 줄어서다.
- 구형 실루엣 IoU 0.48: 구형 그림에는 멜빵과 비율 차이가 있어 낮다. 정보일 뿐 검사 항목이 아니다.

**남은 것:**
- **G3 사용자 검수가 아직이다.** 맵·모딩 창 실제 크기 스크린샷과 장전 애니메이션 끝 자세를 봐야 한다.
- 옛 그림에서 옮긴 손·배출구·탄창 입구·장전 점은 brief에서 대략 맞지만 게임 안에서는 확인하지 않았다.
- 손잡이를 여는 회전(60°)은 옆에서 본 2D 회전이다. 실물은 볼트 축을 도는 회전이다.

#### 금속 마감 색 정리 결과 (2026-12-17)

사용자 결정: 금속 청색빛이 너무 강하다. 청색은 블루잉 강철에만 쓰고, 그것도 너무 밝게 하지 않는다. AR-15·M14 같은 기존 총기도 채도를 크게 낮춘다.

**마감 근거:**
- 파커라이징(인산염)은 중간 회색에서 거의 검정까지다. 녹색빛은 장기 보관 중 방청유와 반응한 결과로 본다. M14는 초기 M1과 같은 색이다.
- 블루잉은 청흑색이다. 1차 대전기 M1903은 블루잉이다.
- AR-15 상·하부 총몸은 아노다이징(검정·회색)이다. 이 항목의 색은 검색 결과로 확인하지 못했고 일반적인 무광 흑회색으로 둔다.
- 참고: [NRA Women, 5 Firearm Finishes](https://nrawomen.com/content/5-firearm-finishes-what-s-the-difference), [American Rifleman, Trench Gun Finishes](https://americanrifleman.org/content/rifleman-q-a-u-s-trench-gun-finishes), [milsurps.com 토론](https://www.milsurps.com/archive/index.php/t-25890.html)

**규칙** (`ArtSource/LegacyGraph/metal_tone.py`):
- 금속 칠 판정: 색상 190–250°, HLS 채도 0.35 미만, 명도 0.55 미만. 나무·황동·구리·조준경 렌즈(채도 0.55 이상)·표시는 바뀌지 않는다.
- `parkerized`(파커라이징·아노다이징): 채도 ×0.25. 옛 사다리 `#1a1e25…#4d5767`이 `#1e1f21…#57595d`가 된다.
- `blued`(블루잉): 채도 ×0.55, 명도 ×0.9. `#1a1c1f…#4b5057`이 된다.
- 같은 식을 SVG 색 값과 PNG 픽셀(색 사이 안티앨리어싱 포함)에 쓴다. 두 결과는 같은 색을 낸다.

**적용:**
- `wog_auto.py`의 기본 금속·클립 사다리는 parkerized다. `init --finish blued`와 `build --map … --finish`로 고를 수 있다. 지도에 `trace.finish`가 기록된다.
- M1903: `wog_map.json` 금속·클립 사다리를 blued로 바꾸고 같은 차원 파일에서 다시 빌드했다. `anim_spec`·`dimensions`·manifest는 그대로이고 색만 바뀌었다. `check_art` 실패 0.
- AR-15·M14:
  - 원본 SVG(`.texture/모듈무기/ar15/ar15.svg` 230색, `m14/m14.svg` 66색, 저장소 밖)를 parkerized로 바꿨다. 바꾸기 전 파일은 같은 폴더의 `*.before_metal_tone.svg`로 남겼다.
  - 내보낸 PNG는 다시 내보내지 않고 같은 식으로 픽셀만 바꿨다. AR15 186장, M14 29장이고, 이 중 173장이 실제로 바뀌었다.
  - 바뀐 173장 모두 "HEAD 파일에 같은 식을 쓴 결과와 픽셀이 같다"를 확인했다. 그러니 사용자 수정분은 섞이지 않았다.
  - 모양·크기·manifest는 그대로다.
- selftest 실패 0.

**남은 것:**
- M1(Hartwell)의 손그림 `m1rifle.svg`와 M1 지도는 사용자가 나중으로 미뤘다. 아직 옛 청회색이다.
- 옛 Krita 변환 총(헨리·크래그 등)은 이번 범위가 아니다.

#### 다음 총기 자동 초안 결과 (2026-12-17)

`build`로 지도를 고치지 않은 첫 초안만 만들었다. 저장소 밖(scratch)에 두었고 커밋하지 않았다. 마감: Henry·M1895·M1897은 blued, M1918A2는 parkerized. 구형 그림과 나란히 놓고 대조했다.

| 총기 | 초안에서 본 문제 | 정할 것 |
|---|---|---|
| Henry | 모델이 1860 Henry가 아니다. 황동 프레임이 아닌 강철 프레임이고, 총열과 따로 짧은 탄창관이 있으며, 총 모양이 현대식 레버 액션이다. §1-2의 "일치"는 틀렸다 | K 유지 또는 모델 형식 확인 |
| M1895 | 모델은 군용 머스킷형이다(총열 띠·착검 돌기·긴 총열). 구형 그림은 반 앞나무 스포츠형이다. 앞나무·총열덮개가 금속으로 칠해졌다 | 머스킷형으로 전환 완료 (아래 결과) |
| M1897 | 앞나무·총열덮개가 황동색으로 칠해졌다(재질 이름 판정 오류). 구형 그림은 방열 덮개와 착검 돌기가 있는 참호형인데 `init`이 `custom_trench_gun`을 뺐다 | 참호형으로 전환 완료 (아래 결과) |
| M1918A2 | 옆이 아니라 위에서 본 투영이 나왔다. 축 판정이 틀렸고(양각대가 위아래로 펼쳐져 보인다) 보는 축을 고쳐야 한다 | 전환 완료 (아래 결과) |

M1·M1 Thompson(Harrington)·M3A1은 사용자 지시로 나중에 했다(2026-12-22 결과 참고).

#### M1918A2 HAR W 전환 결과 (2026-12-17)

M1918A2 HAR(`M1918A2HAR`, 모델 `bar`)의 그림을 구형 Krita 도형에서 WOG 투영으로 바꿨다. 비모딩 애니메이션 총(S8) 그대로다. 마감은 parkerized다(`build --finish parkerized`). 순서는 M1903과 같다: 지도 수정 → `build --map` → `anim-spec` → `legacy_anim.py art`, `defs`, `brief` → 게임 검사.

**도구 보완:**
- `wog_auto.detect_axes`: 위쪽 축은 앞쪽이 아닌 두 축 가운데, 아래로 달린 부품(trigger_group·trigger·magazine·stock)이 총열 평균에서 가장 멀리 있는 축이다. 그런 부품이 없을 때만 가장 긴 축을 쓴다. 전에는 BAR 양각대가 옆으로 벌어진 폭이 총 높이보다 커서 위에서 본 투영이 나왔다. 모든 추출 모델에 돌려 보니 바뀌는 것은 bar, m240, m249, m60뿐이다.
- 지도 `hand_slices` (`{물체: [z_near, z_far]}`): `derive_slices` 결과에 사람이 정한 층 범위를 더한다. BAR 리시버(`frame`)는 얇은 뒤 끝 층 때문에 연속 판정에서 빠져 자동으로 잘리지 않았다. 판정 규칙을 느슨하게 하면 M1903 리시버와 M1 trigger_housing까지 새로 잘려서 규칙은 그대로 두고 이 항목을 만들었다. BAR: `frame` [1.14, −1.26].
- 지도 `hand_paint.share`: 목재 명암 경계를 열마다 모델 목재 합집합의 위 끝 + share × 높이로 둔다. 구형 BAR 개머리판은 나무색이 아니어서 구형 그림에서 경계를 읽으면 앞나무에 밝은 사각형이 생겼다. 밝고 어두운 단계 색은 여전히 구형 그림에서 가져온다. BAR: 0.45.
- `check_art`의 자세별 `allowHoles` (`anim_spec.json`의 `allowHoles`, `legacy_anim`이 자세로 옮긴다): `[x0,y0,x1,y1,이유]` 상자 안의 구멍은 실패로 치지 않는다. BAR `bolt_back`: 가스 실린더 통기 구멍은 양쪽 벽을 뚫은 구멍이라, 쉴 때는 가스 피스톤이 막고 후퇴하면 비친다.
- `legacy_anim.write_icon`: 아이템 아이콘 캔버스를 모든 텍스처가 들어가도록 넓힌다. 그린 캔버스(3119×959)가 구형 캔버스(2976×760)보다 커서 양각대 아래와 소염기 앞이 잘렸고, 아이콘 축척이 게임 그림과 어긋났다. 게임 검사 `factory picture lines up with its assembled item texture`가 실패했다(covers 0.964, within 0.974, 기준 0.98). 다른 구형 총은 텍스처가 구형 캔버스 안에 있어 결과가 바뀌지 않는다.

**대응 지도 수정** (`ArtSource/M1918A2HARVector/wog_map.json`, `auto.hand`에 기록):
- 운반 손잡이(`_carryng_handle`, `polySurface1-5`, 손잡이 나사 셋): 총열 파츠, 금속. 실물은 총열에 고정되어 총열과 함께 빠진다.
- 장전 손잡이(`operating_handle`과 플런저·스프링·핀): 작동봉(op_rod) 파츠로 옮겼다. 모델에서 장전 손잡이는 z −4.6..−2.0, 왼쪽(먼 쪽)에 있다.
- `left_bolt_support`, `right_bolt_support`: 탄창에서 리시버로 옮겼다.
- `Shape02`(리시버)와 `forearm_shield`: 금속으로 정했다.

**작동 부품과 근거:**
- FM 23-15: 가스 피스톤이 슬라이드를 뒤로 밀고, 장전 손잡이를 뒤로 당겨 장전한다. 손잡이가 어느 쪽에 있는지는 적혀 있지 않아 모델을 따랐다.
- 볼트 파츠(BoltCarrier, 도형 17개): 작동봉 슬라이드, 가스 피스톤, 장전 손잡이, 노리쇠 묶음.
- 후퇴 거리 `travel_cm`을 2.5에서 12.1로 바꿨다. 모델에서 슬라이드 뒤 끝(앞쪽으로 −16.8 cm)이 완충기 머리(−28.9 cm)까지 물러난다. 리시버의 가까운 벽이 배출구를 뺀 나머지 볼트를 가린다.
- `carrierTravel`이 60.1에서 291.0 px로 바뀌었다. 장전 애니메이션의 오른손 당김 끝을 1204에서 973으로 손으로 고쳤다(1264 − 291).

**결과:**
- 파츠: `fixed_1`(도형 56개) < `magazine`(43) < `fixed_2`(27) < `bolt`(17) < `fixed_3`(9) < `trigger` < `body`
- 그림으로 정한 점: 총구 [2875.6, 279], 배출구 [1263.9, 268.5], 탄창 입구 [1231, 397.8], 사수 손 [798.1, 446.7], 받침 손 [1665.1, 379.6], 장전 손잡이 [1264.1, 273.6]. 방아쇠 회전축 [1026.2, 400].
- `check_art`: 실패 0. selftest: 실패 0.
- 게임 검사(`barw3`): PASS 865, FAIL 0. 아이콘을 고치기 전 `barw2`는 FAIL 1에서 멈춰 PASS 308이었다.
- 로그에 BAR 오류는 없다. TraderKindDef 오류와 저장 시험의 load ID 경고는 다른 총·파일의 것이다.

**남은 것:**
- **G3 사용자 검수가 아직이다.** 맵·모딩 창 실제 크기 스크린샷과 장전 애니메이션 끝 자세를 봐야 한다.
- 개머리판 색: 구형 그림은 어두운 회갈색이고 모델은 호두나무다. 호두나무(목재 사다리)로 유지한다(2026-12-17 사용자 결정).
- 받침 손·탄창 입구 등 옛 그림에서 옮긴 점은 brief에서 대략 맞지만 게임 안에서는 확인하지 않았다.

#### M1897 참호형 W 전환 결과 (2026-12-17)

Frontier Arms M1897(`M1897`, 모델 `winchester_1897`)의 그림을 WOG 투영으로 바꿨다. 사용자 결정(2026-12-17)으로 참호형이다: 모델의 `custom_trench_gun`을 쓰고 대검 자체(`custom_bayonet`)는 달지 않는다. 마감은 blued다. 순서는 BAR와 같다.

**자료 조사:**
- 작동: 펌프 손잡이를 당기면 노리쇠가 곧게 뒤로 가고, 슬라이드와 노리쇠의 왕복이 드러난 공이치기를 젖힌다. 노리쇠는 공이치기를 밀어 젖히면서 기관부 뒤로 빠져나온다. 탄 운반판(carrier)은 뒤쪽 경첩을 축으로 기관부 아래에서 내려온다. ([Shooting Illustrated](https://www.shootingillustrated.com/articles/2018/7/5/classic-guns-winchester-model-1897-trench-gun), [American Rifleman, 1897 회고](https://www.americanrifleman.org/articles/2020/7/15/the-winchester-model-1897-a-look-back), [Wikipedia](https://en.wikipedia.org/wiki/Winchester_Model_1897), [RECOIL](https://www.recoilweb.com/winchester-model-97-jmbs-most-iconic-shotgun-192502.html))
- 참호형(M1917): 20인치 원통형 총열 위에 구멍 뚫린 강철 방열 덮개를 씌우고, M1917 대검용 착검 어댑터와 멜빵 고리를 단다. ([IMFDB](https://www.imfdb.org/wiki/Winchester_Model_1897), [American Rifleman, The 'Trench Gun' In World War I](https://www.americanrifleman.org/content/the-trench-gun-in-world-war-i/))

**작동 부품 목록** (모델 물체, cm):

| 부품 | 움직임 | 모델 물체 |
|---|---|---|
| 노리쇠 | 뒤로 8.5 cm (BoltCarrier) | `breechbolt`(−1.6..9.3), `acton_slide_hook`과 나사, 공이·추출기 |
| 펌프 손잡이 | 노리쇠와 함께 | `act_slide_guard`(나무), `action_slide`(관 바깥 벽·안쪽 벽), `act_slde_slv_scrw_cap` |
| 공이치기 | `hammer_pin`(8.49, 16.0) 축 회전 | `hammer`, `hammer_stirrup` 등 |
| 방아쇠 | 회전 | `trigger` |
| 탄 운반판 | 고정 | `carrier`: 옆에서 보면 기관부 가까운 벽 뒤에 다 가려진다 |
| 참호형 부품 | 고정 | `barrel_trench_gun`, `shroud`(방열 덮개), `shroud1`(오른쪽 착검 어댑터), `ring`(앞 멜빵 고리), 나사 |

- 후퇴 거리: 오른쪽 배출구가 x −1.3..6.9이고 노리쇠 면이 −1.6에 있다. 배출구를 다 열려면 8.5 cm다(구형 추정 9.0). 이때 노리쇠 뒤 끝(9.3 + 8.5)은 기관부 뒤 끝(13.9)보다 약 3.9 cm 밖으로 나온다. 자료의 "노리쇠가 기관부 뒤로 나온다"와 맞는다.
- 모델의 공이치기는 내려앉은 상태다(타격면이 공이 뒤끝 8.54에 닿음). 엔진은 그림을 내려앉은 자세(0°)로, 젖힌 자세를 −90°로 그린다. 그래서 피벗만 모델에서 가져왔다.

**대응 지도 수정** (`ArtSource/M1897Vector/wog_map.json`, `auto.hand`):
- 표준 총열(`barrel`, `ajusting_sleeve`)을 빼고 참호형 총열·방열 덮개·어댑터·고리·나사를 총열 파츠에 넣었다. breech·bore 기준도 `barrel_trench_gun`으로 바꿨다.
- 노리쇠·연결 갈고리를 리시버에서 bolt로, 펌프 손잡이를 황동(rounds)·탄창에서 새 `forend` 그룹(나무, 금속 슬리브)으로 옮겼다. 추출기와 공이치기 스프링 같은 고정 부품은 리시버로 옮겼다.
- `pivots.hammer = hammer_pin`
- `hand_levels.barrel_trench_gun = 2`: 방열 덮개(최상 4단계)와 총열이 같은 단계라 덮개 옆 구멍이 사라졌다. 구멍으로 보이는 총열은 덮개 뒤에 있으므로 2단계 어둡게 했다.

**도구 보완:**
- `anim-spec`:
  - 옛 spec의 움직이는 파츠와 이름이 같은 그룹은 그 파츠로 간다(펌프 총의 `forend`가 `bolt`와 따로 움직인다).
  - 그 그룹의 `_inner`(먼 벽)는 같은 움직임의 파츠가 된다(`forend_inner`: 탄창관 뒤의 슬리브 벽).
  - `hammer` 역할은 Hammer 움직임이다.
  - 지도 `pivots`(`{파츠: 모델 물체}`)는 물체 중심을 회전축으로 쓴다(`--wog` 필요).
- `derive`: 지도 `hand_levels`(`{물체: 단계}`)는 잘린 물체의 최상 단계 상한, 아니면 평면 단계를 정한다.
- `legacy_anim.bolt_part`: 캐리어를 타는 파츠가 여럿이면 `bolt`라는 이름의 파츠를 쓴다(Defs 주석과 노리쇠 기준).

**결과:**
- 파츠 순서: `fixed_1` < `forend_inner` < `fixed_2` < `magazine`(고정 관형) < `body` < `forend` < `hammer` < `bolt` < `trigger` < `fixed_3`(방아쇠 뭉치·리시버·개머리판). 노리쇠는 리시버 가까운 벽 아래에 그려져 배출구로만 보인다. 슬리브 먼 벽은 탄창관 아래에 있다.
- 모델에서 정한 점: 배출구(배출구 가운데), 받침 손·장전 손잡이(나무 손잡이 가운데 아래), 장전구(기관부 아래 장전구), 공이치기 축. 사수 손과 탄창 입구는 옛 그림에서 옮겼다.
- 설명문을 참호형 장비(방열 덮개, 착검 어댑터)에 맞춰 영어·한국어로 고쳤다.
- `check_art`: 실패 0. selftest: 실패 0. 구형 실루엣 IoU 0.656.
- 게임 검사(`m97w1`): PASS 867, FAIL 0. 로그에 M1897 오류는 없다.

**남은 것:**
- **G3 사용자 검수가 아직이다.** 펌프 동작과 노리쇠가 뒤로 나오는 모습을 게임에서 봐야 한다.
- 공이치기는 엔진 공통 각도(−90°)로 젖혀진다. 실물 1897은 노리쇠가 공이치기를 눌러 덮으므로 각도가 다를 수 있다.
- 탄 운반판은 옆에서 가려져 움직이지 않는다. 노리쇠 잠금 블록이 기울어지는 동작도 그리지 않았다.
- 애니메이션은 legacy_anim 임시 동작이다.

#### M1895 머스킷형 W 전환 결과 (2026-12-17)

Frontier Arms M1895(`WinMNinetyFive`, 모델 `winchester_1895`)의 그림을 WOG 투영으로 바꿨다. 사용자 결정(2026-12-17)으로 모델대로 머스킷형이다. 구형 그림은 스포츠형이었지만 설명문의 "28인치 총열, 긴 앞총대"는 머스킷형과 맞는다. 마감은 blued다. 순서는 M1897과 같다.

**자료 조사:**
- 작동: 레버가 노리쇠를 직접 뒤로 민다. 1894처럼 노리쇠 뒤를 잠근다. 레버가 방아쇠와 이어져 있어 레버를 조작할 때마다 방아쇠가 내려갔다 돌아온다. 상자형 탄창이 기관부 아래에 있고, 위에서 채운다. ([Shooting Times](https://www.shootingtimes.com/editorial/winchester-model-1895-review/367432), [American Rifleman, Rifleman Review](https://www.americanrifleman.org/content/rifleman-review-winchester-model-1895), [Wikipedia](https://en.wikipedia.org/wiki/Winchester_Model_1895), [Forgotten Weapons](https://www.forgottenweapons.com/winchester-lever-action-development-model-1895/))
- 머스킷형: 28인치 총열, 나무 총열덮개까지 덮은 긴 총대, 총열 띠 두 개. 미군 1898년 계약분은 앞 띠에 착검 돌기가 있다. 러시아 계약분(7.62×54R)에는 클립 장전 가이드가 있다. ([Gun Digest](https://gunvalues.gundigest.com/winchester-repeating-arms/16048/model-1895/), [College Hill Arsenal](https://collegehillarsenal.com/us-military-winchester-m-1895-rare?tag=95), [American Rifleman, Russian Musket](https://www.americanrifleman.org/articles/winchester-model-1895-russian-musket))

**작동 부품 목록** (모델 물체, cm):

| 부품 | 움직임 | 모델 물체 |
|---|---|---|
| 노리쇠 | 뒤로 8.0 cm (BoltCarrier) | `bolt`(10.6..20.8), 공이·추출기·배출기·공이 잠금 |
| 레버 | `pCylinder1`(11.65, 14.63) 축 −70° (Lever) | `finger_lever`, `lever_latch`과 핀·스프링, 링크 앞 핀 `polySurface1`. 먼 벽은 `lever_inner` |
| 방아쇠와 링크 | 아래 탱 핀 `Capsule004`(23.85, 9.53) 축 10.6° (Lever) | `trigger`, `Circle009`/`Circle008`(링크), 핀·스프링 |
| 공이치기 | `Sphere023`(21.31, 12.41) 축 (Hammer) | `hammer`, 부속 핀 |
| 뒤 잠금 블록 | 고정 | `Rectangle006`/`Rectangle008`: 기관부 벽 안에서 내려가 옆에서 보이지 않는다 |
| 탄 받침·급탄 레버 | 고정 | `carrier`, `carrier_cam_lever`: 탄창 안 |
| 머스킷 부품 | 고정 | `forend`·`handguard`(나무)와 금속 고정쇠, 띠 `Object004`(앞, 착검 돌기)·`Box014`(뒤)와 멜빵 고리, 클립 가이드 `Box015`/`Box016` |

- 후퇴 거리: 기관부 위는 10.6 cm부터 뒤로 열려 있다. 클립을 눌러 넣으려면 노리쇠 면(10.6)이 클립 가이드 뒤 끝(18.6)을 지나야 하므로 8.0 cm다(맨 위 탄 뒤 끝은 18.2). 이때 노리쇠 뒤 끝은 손목 위로 나온다.
- 모델의 공이치기는 내려앉은 상태다(공이 뒤끝 20.91에 닿음). 엔진 규약과 같다.
- 방아쇠 링크는 레버 판에 고정되어 있지 않다. 레버를 연 위치에서 링크 앞 핀까지의 거리가 링크 길이와 맞지 않는다(5.1 → 12.7 cm). 그래서 옛 spec의 10.6°(조금 내려갔다 돌아옴)를 유지했다.

**대응 지도 수정** (`ArtSource/WinMNinetyFiveVector/wog_map.json`, `auto.hand`):
- 레버·방아쇠 링크·공이치기를 리시버에서 각자의 그룹으로 옮겼다. 링크를 나무로 칠한 것을 금속으로 되돌렸다. 손으로 정한 물체는 `auto.unnamed`에서 빼서 구형 그림 재질 판정이 덮어쓰지 않게 했다.
- 앞총대·총열덮개를 `handguard_front`(나무)로 옮기고 고정쇠는 금속으로 했다. 총열 띠·멜빵 고리·가늠쇠는 총열 파츠다.
- 뒤 잠금 블록과 그 핀, 공이치기 스프링: 리시버(고정)
- `wg_sign`(WOG 로고판), `case_fired`, `gas_anim`, `custom_clip`은 뺐다.
- `pivots`: lever·lever_inner `pCylinder1`, trigger `Capsule004`, hammer `Sphere023`

**결과:**
- 파츠 순서: `bolt` < `fixed_1` < `hammer` < `lever_inner` < `fixed_2` < `magazine`(고정) < `fixed_3` < `trigger` < `lever` < `body`
- 모델에서 정한 점: 배출구(약실 뒤 위 열림), 장전(클립 가이드 아래 맨 위 탄), 탄창 입구(맨 위 탄 `case_2`보다 0.8 cm 위), 세 회전축. 사수 손·조작 손은 손가락 고리 안으로 옮겼고, 받침 손은 옛 그림에서 옮겼다.
- `allowHoles.lever_open`: 아래 탱의 레버·링크 홈. 쉬는 자세에서는 링크가 채우고 레버를 열면 링크가 내려가 비친다.
- 설명문을 머스킷형 장비(긴 앞총대와 총열덮개, 띠 두 개, 착검 돌기, 클립 가이드)에 맞춰 영어·한국어로 고쳤다.
- `check_art`: 실패 0. selftest: 실패 0. 구형 실루엣 IoU 0.486(스포츠형 그림과 비교라 낮다).
- 게임 검사: 첫 실행(`m95w1`)은 M1895와 무관한 "A scoped rifle fires aimed single shots after settling for two seconds"(M16A2+TA11 사거리 x1.00, 기대 1.15) 하나가 실패해 멈췄다. 같은 작업 트리로 다시 돌린 `m95w2`는 PASS 869, FAIL 0이다. 시간에 따라 갈리는 검사로 보인다. 로그에 M1895 오류는 없다.

**남은 것:**
- **G3 사용자 검수가 아직이다.** 레버를 연 자세와 장전 애니메이션을 게임에서 봐야 한다.
- 방아쇠 링크 각도(10.6°)는 옛 그림에서 잰 값이다. 레버를 열 때 실제 링크가 어떻게 움직이는지는 자료로 확인하지 못했다.
- 조준 사수 검사(M16A2+TA11)가 가끔 실패하는 원인은 따로 봐야 한다.
- 애니메이션은 legacy_anim 임시 동작이다.

#### M1903A4 W 전환 결과 (2026-12-18)

Graylock M1903A4(`M1903A4`, 모델 `springfield_m1903`)를 M1903의 지도에서 출발해 WOG 투영으로 바꿨다(§1-3의 2번, 같은 모델 파생). 마감은 M1903과 같은 blued다.

**자료 조사:**
- 가늠자·가늠쇠가 없고 조준경(Weaver 330-C, 군 제식명 M73B1)만 있다. M1903A3에서 가늠자를 뺀 변형으로 시작했다. 조준경은 Redfield Junior 받침 위 Redfield 링에 얹는다. M73B1은 3/4인치 주관에 북 모양 고저·편차 조절 손잡이가 있다. 볼트 손잡이는 조준경을 피하게 굽히고 갈아 냈다. 총대는 주로 반권총형 손잡이의 "scant" 총대이고, 완전 권총형 "C" 총대도 많았다. 띠와 방아쇠울은 A3의 프레스 강판 부품이다. ([Guns & Ammo, Searching for the Best World War II Sniper Rifle: Part 4](https://www.gunsandammo.com/editorial/best-world-war-ii-sniper-rifle-4-springfield-m1903a4/527413))
- 경매·수집 자료에서 같은 조합(Redfield Jr. 한 덩어리 받침, 3/4인치 링, M73B1)을 확인했다. 배율은 자료마다 2.2·2.5·2.75배로 다르다. ([GunsAmerica Digest](https://gunsamerica.com/digest/milsurp-collecting-model-1903a4-sniper-rifle/), [Rock Island Auction](https://www.rockislandauction.com/detail/4098/3292/wwii-us-remington-model-1903a4-sniper-rifle-with-m73b1-scope), [SSUSA, M73G4](https://www.ssusa.org/articles/2019/5/10/new-vintage-sniper-optics-using-the-m73g4-sniper-scope-for-competition))

**작동 부품 목록:** M1903과 같다. 노리쇠 뒤로 9.5 cm(BoltCarrier), 볼트 손잡이 회전 50°(BoltHandle), 방아쇠(Trigger), 고정 탄창. 조준경·받침은 고정 부품이다. 조준경 때문에 클립 장전을 하지 않고 한 발씩 넣는다(옛 spec 유지).

**모델 확인:**
- 모델의 기관부 다리에 가늠자가 있다(A3형 배치). A4에서는 이것과 총열 가늠쇠(받침·덮개·핀)를 모두 뺐다.
- `custom_scope1`은 주관(길이 29.0 cm, 앞 대물 −3.89, 뒤 접안 25.11), 앞 링 `spring49:Cylinder02`, 뒤 링 `Cylinder04`, 링 나사 셋이다. `custom_scope`는 한 덩어리 받침 `mount_plate`(4.76..19.01, 앞 고리에서 다리까지)와 나사 `Cylinder20`·`Cylinder03`, 뒤 링 편차 나사 `Cylinder19`·`Cylinder30`이다. 렌즈(`custom_lens*`, `lens6`, `lens:pso:*`)는 관 끝 안쪽이라 옆에서 보이지 않아 뺐다.
- 모델은 받침과 조준경을 분해 위치에 둔다. 받침 아래면(22.25 / 22.58)이 기관부 앞 고리 위(16.31)와 다리 위(16.58)에서 5.9~6.0 cm 떠 있다. 편차 나사 하나(`Cylinder30`)는 6 cm 옆에 떨어져 있다.

**도구 수정:** `wog_sheet.Model`이 지도의 `moves` {물체: [앞, 위, 보는 쪽] cm}를 읽어 분해 위치의 물체를 제자리로 옮긴다. 지도에 없는 물체 이름이면 멈춘다.

**대응 지도** (`ArtSource/M1903A4Vector/wog_map.json`):
- M1903 지도의 그룹을 이어받고 `scope`(관·링·링 나사)와 `scope_mount`(받침·나사)를 더했다.
- `moves`: 받침과 나사 −5.95 cm(앞 고리·다리에 앉음), 조준경 −7.13 cm(뒤 링 발이 받침 윗면 23.42에 앉음. 앞 링의 비둘기꼬리 발은 받침 안으로 들어간다), `Cylinder30`은 `Cylinder19`의 맞은편으로.
- `hand_levels`: 보는 쪽으로 나온 정도에 따라 기관부 1.91 cm(3단계), 링 1.13 cm(3), 가까운 편차 나사 1.37 cm(2), 받침 0.93 cm(1). 처음 초안은 앞 링과 받침이 같은 색으로 붙었다.

**결과:**
- 파츠: `body` < `trigger` < `magazine`(고정) < `fixed_1` < `bolt` < `bolt_handle`. 옛 `lower`·`upper`·`scope` 텍스처는 지웠다.
- 배출구·탄창 입구·장전점·손 위치는 M1903(모델 기반)의 점을 이 캔버스로 옮겼다(조준경 때문에 위가 90 px 높다).
- 설명문을 그린 장비에 맞췄다: 가늠자 없음, 링 두 개, 앞 고리와 다리를 잇는 한 덩어리 받침. 그리지 않은 굽은 볼트 손잡이는 설명문에서 뺐다. 총대는 아래 확인 뒤 "짧은 반권총형 손잡이"를 넣었다(영어·한국어).
- `check_art`: 실패 0, 구형 실루엣 IoU 0.621. selftest: 실패 0.
- 게임 검사(`a4w1`): PASS 867, FAIL 0. 로그에 M1903A4 오류는 없다.

**남은 것:**
- **G3 사용자 검수가 아직이다.**
- 볼트 손잡이는 모델(M1903)의 곧은 손잡이다. A4의 굽은 손잡이는 각도·길이 자료를 찾지 못해 그리지 않았다.
- 손잡이 앞끝이 사진보다 약 1.7 cm 뒤에 있다(아래 확인). 사진 한 장의 원근 오차 안이라 고치지 않았다.
- 조준경 배율은 자료마다 달라 Def 수치는 바꾸지 않았다.

#### M1903A4 총대 형식 확인 (2026-12-18)

사용자가 A4 총대를 scant 총대로 하라고 했다(2026-12-18). 바꾸기 전에 모델 총대가 어느 형식인지 사진 두 장과 대조했다. 결론: **모델 총대는 이미 scant형이다.** 위 결과의 "곧은 총대"라는 판단은 틀렸다. 형상은 고치지 않았다.

**자료 조사:**
- Type S(곧은 총대)는 손잡이 굴곡이 없다. Type C(1929년 제식)는 완전 권총형 손잡이이고, 빗(comb)과 개머리판 뒤끝의 낙차가 S보다 작고 당김 길이가 길다. scant는 S용 목재 블랭크를 C 가공기로 깎아, 치수는 C와 같고 손잡이만 짧은 반권총형이다. ([American Rifleman, Rifleman Q&A: M1903 and M1903A1 Stocks](https://www.americanrifleman.org/content/rifleman-q-a-springfield-m1903-and-m1903a1-stocks), [American Rifleman, The Model 1903 National Match Rifle](https://www.americanrifleman.org/articles/2020/9/10/the-model-1903-national-match-rifle-a-peerless-precision-shooter/), [milsurps.com 토론](https://www.milsurps.com/showthread.php?p=40490))
- 대부분의 M1903A4는 scant 총대이고, 초기 일부는 전쟁 전 C 총대를 썼다(위 Guns & Ammo 기사와 검색 요약).

**대조 방법:** 사진은 저장소에 넣지 않고 브라우저에서 총대 위·아래 윤곽만 재었다.
- scant: NRA 국립화기박물관 M1903A4(M82 조준경), 오른쪽 면 ([NRA Museums](https://www.nramuseum.org/guns/the-galleries/wwii,-korea,-vietnam-and-beyond-1940-to-present/case-41-korean-war-firearms/us-remington-model-1903a4-with-m82-telescopic-sight.aspx))
- S: 스웨덴 육군박물관 M1903, 오른쪽 면 ([Wikimedia Commons](https://commons.wikimedia.org/wiki/File:M1903_Springfield_-_USA_-_30-06_-_Arm%C3%A9museum.jpg))
- 총 길이로 맞추면 사진 원근 때문에 상하가 1 cm 넘게 어긋났다. 그래서 개머리판 뒤끝의 위·아래 모서리 두 점으로 맞췄다. 두 사진의 배율이 총 길이로 잰 배율과 1.5% 안에서 같았다.
- 겹친 그림: `ArtSource/M1903A4Vector/review/stock_compare.png` (갈색 모델, 빨강 scant 사진, 파랑 S 사진)

**결과:**
- 손잡이 아래 굴곡: 모델은 캔버스 x 640에서 466 px, x 720에서 488 px(약 0.9 cm 내려감). scant 사진은 466 → 488로 같다. S 사진은 같은 구간에서 403 → 374로 곧게 올라간다.
- 빗 윗선도 모델과 scant 사진이 겹친다.
- 차이는 손잡이 앞끝뿐이다. 사진에서는 굴곡이 방아쇠울 쪽으로 약 40 px(1.7 cm) 더 이어진다. 사진 한 장의 원근·렌즈 오차 범위라 고치지 않았다.
- 설명문에 "짧은 반권총형 손잡이"를 넣었다(영어·한국어). selftest 실패 0. 그림·애니메이션은 바뀌지 않았다.

#### M2 카빈 W 전환 결과 (2026-12-18)

M2 카빈(`M2Carbine`, 모델 `m1_carbine`)을 WOG 투영으로 바꿨다. 사용자가 다음 총을 골라 계속하라고 했다(2026-12-18). 마감은 parkerized다.

**자료 조사:**
- M2는 M1 카빈에 조정간(기관부 왼쪽)을 달고 멈치·작동 슬라이드·방아쇠 뭉치를 바꾼 자동 사격형이다. 30발 굽은 탄창을 쓴다. ([Wikipedia, M1 carbine](https://en.wikipedia.org/wiki/M1_carbine))
- 30발 탄창은 15발 탄창 몸통 두 개를 "11도"로 이어 용접해 만들었다. 왼쪽에 멈치 돌기가 하나 더 있다. ([Small Arms Review, Iannamico, Design and Development of the U.S. Carbine Thirty-Round Magazine](https://smallarmsreview.com/?p=3912))
- 사진은 저장소에 넣지 않고 브라우저에서 비율만 재었다. 포트 루이스 박물관 M2 오른쪽 면에서 30발 탄창이 총대 아래로 보이는 길이가 기관부 위~총대 아래 깊이의 약 2.35배(약 12.2 cm)다. ([Wikimedia Commons, US_M2_Carbine.jpg](https://commons.wikimedia.org/wiki/File:US_M2_Carbine.jpg), 15발 탄창 사진 [SPAR1288](https://commons.wikimedia.org/wiki/File:M2_Carbine_SPAR1288_FEB._17._2005.jpg))

**작동 부품 목록:** 작동 슬라이드와 노리쇠(BoltCarrier, 같은 움직임), 방아쇠(Trigger), 탄창(빠짐). 장전점은 작동 슬라이드 손잡이다.
- 이동 거리: 옛 spec의 3.8 cm("추정")는 탄 한 발보다 짧았다. 모델에서 노리쇠 면(약실 뒤 0.47 cm)이 맨 위 탄의 뒤끝(5.94 cm)을 지나야 다음 탄이 올라오므로 5.47 cm, 올려서 **5.6 cm**로 했다.

**모델 확인:**
- 모델의 탄창은 15발짜리다(y 4.49..14.49, 총대 아래로 6.6 cm). 탄 간격은 0.466 cm/발이라 15발을 더하면 7.0 cm 늘어 약 13.6 cm가 보인다. 사진의 약 12.2 cm와 원근 오차 안에서 맞는다.
- 모델에는 원뿔 소염기와 착검 돌기가 없다(Type 2 총열 고리, 조절식 경사 가늠자). 옛 그림에 있던 이 두 가지는 그리지 않았다.
- 총열 덮개 `handguard`와 그 뒤 조각 `Object05`가 총열 그룹에 묶여 금속으로 칠해졌다. `gas_anim`·`gas_anim2`는 가스 효과 메시다.
- 작동 슬라이드는 총대 홈 안(보는 쪽 z 1.0..1.96)에 있고, 총대 바깥 벽(z 2.2)이 그 앞을 가린다.

**도구 수정:**
- `wog_sheet.bend`: 지도의 `bends`로 물체의 무릎 아래를 늘리고 꺾는다. 무릎과 자르는 높이를 지나는 삼각형은 먼저 그 높이에서 잘라(`split_at`), 꺾인 곳 위아래 벽이 곧게 남는다.
- `pieces`에 `within`(다른 축의 범위) 조건을 더했다. 총대 바깥 벽을 슬라이드가 지나는 구간만 떼어 낼 때 쓴다.
- derive가 지도의 `hand_order` [[아래, 위]]를 그리기 순서에 고정하고, 그 쌍의 review 줄을 지운다.
- anim-spec: 움직이는 파츠(탄창 제외)가 그리기 순서에서 두 깊이로 나뉘면 같은 움직임의 파츠를 하나 더 만든다(`operating_slide_2`). 전에는 작은 쪽을 큰 쪽 순서로 옮겨 깊이가 틀렸다.

**대응 지도** (`ArtSource/M2CarbineVector/wog_map.json`):
- `handguard`·`Object05`를 `handguard_rear`(목재, 옛 그림의 칠 선)로 옮기고 `gas_anim`·`gas_anim2`는 뺐다.
- `bends`: `magazine`·`magazine_base`·`magazine_base1`·`magazine_spring`을 무릎 5.0 cm(15발 몸통의 바닥 쪽), 자름 4.8 cm, 7.0 cm 늘림, 11° 앞으로 꺾음.
- `pieces`: 총대 중 z > 2.0이고 앞뒤 −1..15 cm(기관부 앞에서 슬라이드 앞끝까지)인 면을 `stock_wall`로 떼어 슬라이드 위에 그린다.
- `hand_slices` 기관부 [1.2, 1.19]: 오른쪽 벽을 노리쇠 위에, 나머지(윗면·고리·왼쪽 벽)를 아래에 그린다. `hand_order`로 기관부를 노리쇠 위에 고정했다(노리쇠는 배출구로 보인다). 처음에 벽 둘로 나눴더니 가운데 윗면이 빠져 구멍이 났다.

**결과:**
- 파츠: `fixed_1` < `magazine` < `fixed_2` < `trigger` < `body` < `operating_slide`(노리쇠) < `fixed_3` < `operating_slide_2`(작동 슬라이드) < `fixed_4`.
- 배출구(약실 뒤끝 위)와 탄창 입구(탄창이 총대를 나오는 곳의 가운데)는 모델에서 잡았다. 손 위치는 옛 그림에서 옮겼다. 애니메이션 클립은 다듬어진 것이라 그대로 두었다.
- 설명문을 그린 장비에 맞췄다: 조절식 가늠자, 총열 고리, 두 몸통을 약간 꺾어 이은 30발 탄창(영어·한국어).
- `check_art`: 실패 0, 구형 실루엣 IoU 0.602. selftest: 실패 0.
- 게임 검사(`m2w1`): PASS 872, FAIL 0. 로그에 M2Carbine 오류는 없다.

**남은 것:**
- **G3 사용자 검수가 아직이다.**
- 30발 탄창의 왼쪽 돌기는 보는 면 반대쪽이라 그리지 않았다.
- 탄창 교환 클립의 탄창 내림 거리(329 px)는 늘어난 탄창을 감안하지 않은 옛 값이다. 화면 밖으로 사라지는 구간이라 그대로 두었다.

#### M1A1 카빈 W 전환 결과 (2026-12-18)

M1A1 카빈(`M1A1Carbine`, 모델 `m1_carbine`)을 WOG 투영으로 바꿨다. M2 카빈과 같은 모델이라 M2 지도에서 출발했다(30발 탄창 `bends`는 뺐다). 마감은 parkerized다.

**자료 조사:**
- M1A1은 공수부대용으로, Inland(GM)가 1942년 말 두 차례에 걸쳐 약 14만 정을 만들었다. 옆으로 접히는 개머리판을 스프링 캠으로 고정한다. 그 밖에는 M1과 같다. 초기형은 조절되지 않는 "L"형 가늠자와 착검 돌기 없는 총열 고리를 썼다. ([Wikipedia, M1 carbine](https://en.wikipedia.org/wiki/M1_carbine) — 변형 절은 직접 읽지 못하고 요약으로만 확인했다)
- 목재 권총손잡이와 접이식 개머리판의 구성은 American Rifleman 기사로 확인했다. 개머리판의 재질은 자료마다 철사(wire)·금속으로 다르게 쓴다. 접은 길이는 복제품 판매 자료마다 25.4~27.5인치로 다르다. ([American Rifleman, The M1A1 Carbine](https://www.americanrifleman.org/articles/2016/5/25/the-m1a1-carbine/) 검색 요약. 본문은 시간 초과로 읽지 못했다. 판매 자료: [Inland M1A1 Paratrooper](https://www.impactguns.com/inland-m1a1-paratrooper/))
- 사진은 저장소에 넣지 않고 브라우저에서 윤곽만 재었다. 오른쪽 면 사진에서 목재가 시작되는 곳이 개머리판 끝에서 약 27.1 cm다(총 길이 90.4 cm 기준). 옛 그림에서는 26.45 cm다. ([Wikimedia Commons, M1A1_Carbine_tri_army.jpg](https://commons.wikimedia.org/wiki/File:M1A1_Carbine_tri_army.jpg))

**작동 부품 목록:** M2와 같다. 작동 슬라이드와 노리쇠(BoltCarrier, 같은 움직임, 5.6 cm), 방아쇠(Trigger), 탄창(15발, 빠짐). 개머리판은 펼친 상태만 그린다(접기 동작은 없다).

**도구 수정:**
- `wog_trace`의 `trace.graft`: 모델에 없는 부품을 옛 그림의 도형으로 옮겨 붙인다. 옛 캔버스의 개머리판 끝·총강 기준선을 새 캔버스의 기준선에 맞춰 옮긴다. 배율은 둘 다 24.04592 px/cm다. 이동량은 좌표에 직접 써 넣는다(뒤 단계가 그룹 변환을 읽지 않는다). 색은 그 마감의 팔레트에서 가장 가까운 색으로 바꾸거나, `spread`로 옛 색의 밝기 순서를 한 재질의 단계에 고르게 나눈다(가까운 색으로만 바꾸면 옛 그림의 밝은 회색들이 한 단계로 합쳐졌다).
- `pieces`의 `cut`: 경계를 지나는 삼각형을 먼저 그 선에서 잘라, 조각의 끝이 곧은 선이 된다(처음에는 면 중심으로만 나눠 자른 곳에 나무 조각이 삐져나왔다).
- 옛 그림의 도형은 `ArtSource/M1A1CarbineVector/legacy_stock.svg`에 따로 두었다. `m1a1carbine.svg`는 art 단계가 다시 쓰기 때문이다.

**대응 지도** (`ArtSource/M1A1CarbineVector/wog_map.json`):
- 총대 중 개머리판 끝에서 26.45 cm 뒤(앞뒤 −18.6 cm 미만, 옛 그림의 목재가 시작되는 곳)를 잘라 뺐다. 개머리판 끝판과 나사도 뺐다.
- `grip`: 옛 그림의 목재 권총손잡이(kra_18), 나무 팔레트. `folding_stock`: 접이식 개머리판(kra_22~40, 틀·덮개판·리벳·끝판·경첩), 금속 팔레트에 `spread`.
- 총대 바깥 벽(`stock_wall`), 기관부 오른쪽 벽(`hand_slices`), `hand_order`는 M2와 같다.

**결과:**
- 파츠: `fixed_1` < `magazine` < `fixed_2` < `trigger` < `fixed_3` < `operating_slide`(노리쇠) < `body` < `operating_slide_2`(작동 슬라이드) < `fixed_4`.
- 배출구와 탄창 입구는 M2의 모델 기반 점을 이 캔버스로 옮겼다. 손 위치는 옛 그림의 권총손잡이를 그대로 붙였으므로 옛 점을 썼다.
- 설명문을 그린 장비에 맞췄다: 조절식 가늠자, 총열 고리로 묶은 앞총대, 접이식 철사 개머리판이 달린 권총손잡이(영어·한국어).
- `check_art`: 실패 0, 구형 실루엣 IoU 0.481(M2는 0.602. 옛 그림의 기관부·총열 모양이 모델과 더 달랐다). selftest: 실패 0.
- 게임 검사(`m1a1w1`): PASS 877, FAIL 0. 로그에 M1A1Carbine 오류는 없다.

**남은 것:**
- **G3 사용자 검수가 아직이다.**
- 가늠자는 모델의 조절식이다. 초기 M1A1의 "L"형 가늠자는 그리지 않았다.
- 권총손잡이와 접이식 개머리판은 옛 그림 그대로라 모델 부분처럼 깊이 단계로 칠해지지 않았다. 리벳의 황동색 테두리는 금속 단계로 바뀌어 거의 보이지 않는다.

#### 개머리판 칠 선·M1897·M1895·M2 수정 결과 (2026-12-18)

사용자 지시(2026-12-18): 개머리판 두 색 경계가 우글거린다. M1897이 부자연스럽다. M1895 공이치기와 총몸이 같은 색이다. M2 개머리판 뒤쪽 안으로 들어간 부분의 아래쪽이 구분되지 않는다.

**개머리판 칠 선** (`wog_auto.derive_paint`):
- 원인: 옛 그림의 밝은/어두운 나무 경계를 열마다 읽고 41 px 중앙값과 4 px 직선화만 했다. 멜빵 구멍이나 기관부 가장자리에서 옛 경계가 끊긴 곳이 작은 계단으로 남았다(M2 구멍 둘레 80 px 솟음, M1903A4 기관부 앞 16 px 계단 등).
- 수정: 중앙값 창을 101 px로 넓히고, 빈 열을 직선으로 이은 뒤 가우스(σ 24 px)로 부드럽게 하고, 1.5 px로 직선화했다. 선이 계단 대신 곡선으로 꺾인다.
- 다시 그린 총: M1903A4, M1918A2 HAR(앞나무), M1A1·M2 카빈, M1897, M1895. M1 Hartwell(손으로 그은 선)과 칠 선이 없는 M1903은 그대로다.

**우묵한 곳** (`wog_trace.recess_mask`, M2 개머리판):
- 원인: 칠 선이 물체 전체를 두 색으로 덮어, 멜빵 구멍 안벽(z ≈ 0)이 개머리판 겉면(z ≈ 1.6)과 같은 색이 됐다. 예전 선은 구멍 위에서만 솟아 위쪽 안벽만 어두웠다.
- 수정: 칠한 물체에서 양쪽(좌우 또는 위아래 40 px 안)의 겉면보다 0.5 cm 넘게 깊은 픽셀은 어두운 칠보다 한 단계 더 어둡게 한다. 한쪽만 겉면인 둥근 가장자리는 해당하지 않는다. 멜빵 구멍의 위아래 안벽이 모두 어둡게 보인다.

**M1897:** 사진([IMFDB, Winchester Model 1897](https://www.imfdb.org/wiki/Winchester_Model_1897_%22Trench_Gun%22))과 대조했다. 비율, 방열 덮개 위치, 착검 어댑터와 멜빵 고리는 맞았다. 다른 점은 셋이었다.
- 배출구 안의 밝은 삼각형은 탄 안내판(`shell_guide`, z 1.21)이다. 맨 위 단계 5로 칠해져 앞의 기관부 벽(단계 4)보다 밝았다. 단계 3으로 낮추고, 그 뒤의 운반대(`carrier`)는 단계 1로 낮췄다(`hand_levels`).
- 사진의 펌프 손잡이는 홈이 뚜렷한데 그림에서는 거의 보이지 않았다. 손잡이 전체가 개머리판 칠 선 밖이라 어두운 단계 하나였다. 새 지도 항목 `hand_paint.objects`로 손잡이를 밝은 단계 3으로 하고, 홈(능선 사이 0.05~0.1 cm 깊이, 약 1 cm 간격)을 단계 1로 칠했다.
- 개머리판 칠 선의 계단은 위 수정으로 고쳤다.

**M1895:** 공이치기(`hammer`)가 기관부 벽과 같은 단계 4였다. 공이치기는 기관부 가운데 홈 안, 오른쪽 벽보다 안쪽에 있으므로 단계 2로 낮췄다(`hand_levels`).

**도구 수정:**
- `hand_paint.objects` {물체: {"levels", "recess"}}: 칠 선 대신 손으로 정한 단계와 홈 설정을 쓴다.
- `paint.recess`: true(기본) 또는 {"cm", "span_px", "level"}.

**적용 방법:** 각 총의 지금 지도로 다시 빌드한 뒤 anim-spec을 지금 spec으로 다시 돌렸다. 새 캔버스의 기준선이 46~80 px 달라져 점과 축이 같은 양만큼 함께 옮겨졌고, 글·이동량 등은 그대로다.
- BAR는 노리쇠가 두 깊이로 나뉘어 `bolt`·`bolt_2`(같은 움직임) 파츠가 됐다(M2 때 넣은 anim-spec 규칙).
- M1895 앞나무의 밝은 띠가 중간에서 끝나는 것은 옛 그림의 선이 거기서 끝나기 때문이다. 수정 전과 같다.

**검사:**
- `check_art`: 여섯 총 모두 실패 0. 구형 실루엣 IoU는 M1903A4 0.621, BAR 0.583, M1A1 0.481, M1897 0.656, M1895 0.486, M2 0.603.
- selftest: 실패 0.
- 게임 검사(`paintfix1`): PASS 879, FAIL 0, COMPLETE.

**남은 것:** G3 사용자 검수.

#### M1895·BAR 칠 선 2차 수정 결과 (2026-12-18)

사용자 지시(2026-12-18):
- M1895는 밝은 부분이 급하게 끊기고, 개머리판의 칠 선이 윗선 곡률보다 급격하다.
- BAR는 개머리판 칠 선에 변곡점이 너무 많다.

**원인:**
- 칠 선은 옛 그림의 경계를 따른다. 옛 경계가 손잡이 쪽에서 혼자 꺾이고, M1895 앞나무 중간에서 끝난다.
- 선이 끝난 곳 너머는 어두운 칠이 된다.

**수정** (`wog_auto.derive_paint`, 지도 `hand_paint`의 새 항목):
- `"follow": "top"`: 나무 윗선을 σ 30 px로 부드럽게 한 곡선 아래에 선을 둔다. 깊이는 나무 조각(40 px 넘게 떨어지면 다른 조각)마다 옛 경계에 맞춘 직선 하나다. 선은 윗선 곡률대로만 휘고, 스스로 꺾이지 않는다.
- `"extend": true`: 선을 나무 양 끝까지 같은 높이로 늘린다. M1895 앞나무의 밝은 띠가 총구 쪽 끝까지 이어진다.
- M1895와 BAR 지도에 두 항목을 넣었다. 다른 총은 그대로다.

**검사:**
- `check_art`: 실패 0. IoU는 M1895 0.486, BAR 0.583.
- selftest: 실패 0.
- Def와 spec은 바뀌지 않아(텍스처만 바뀜) 게임 검사는 앞의 `paintfix1` 결과로 갈음한다.

#### Pedersen 장치 W 전환 결과 (2026-12-18)

**자료:**
- [NPS Springfield Armory, Automatic Pistol](https://www.nps.gov/spar/learn/historyculture/automatic-pistol.htm): 장치가 볼트를 대신한다. Mk I은 기관부 왼쪽에 배출구가 있다. 40발 탄창. 전시장 사진(Case_28.jpg)에 장치와 탄창을 끼운 Mk I이 총구 오른쪽으로 걸려 있다.
- [Wikipedia, Pedersen device](https://en.wikipedia.org/wiki/Pedersen_device): 탄창은 오른쪽 위 45°로 총열과 직각을 이룬다. 블로백 방식이며 노리쇠는 장치 안에 있다. 탄창 뒷면에 잔탄 확인 구멍이 있다.

**사진 측정** (Case_28.jpg, 총 길이 546 px = 109.7 cm, 4.98 px/cm):
- 탄창: 개머리판 끝에서 43.6~46.9 cm, 폭 3.3 cm, 기관부 위로 15.4 cm. 45° 기울어 옆에서는 곧게 서고 짧아 보인다(23 cm × cos 45° ≈ 16 cm와 맞음).
- 장치 뒷몸통: 23.6~34.5 cm. 기관부 브리지 윗면 높이의 막대이고, 29.1 cm부터 1.7 cm 높은 덩어리가 있으며, 뒤 끝은 짧게 아래로 굽는다.

**작동 부품 목록:**

| 부품 | 오른쪽에서 보이나 | 움직임 | 처리 |
|---|---|---|---|
| 소총 몸통(개머리판·총열·기관부·가늠자) | 보임 | 고정 | 모델 추적(SprMThree 지도) |
| M1903 볼트·슬리브·공이 뭉치·손잡이 | 장치로 대체 | - | 제외 |
| M1903 탄창 상자·바닥판 | 보임 | 고정 | 방아쇠 뭉치에 넣음. 탄·급탄판은 제외 |
| 장치 몸통(볼트 길 안) | 벽 위로 조금 | 고정 | 그림, 단계 2(기관부 벽 뒤) |
| 장치 뒷몸통 | 보임 | 고정 | 그림, 단계 3 |
| 장치 노리쇠 | 안 보임(장치 안) | 블로백 | 그린 부품 없음. 오른쪽에서 왕복하는 부품이 없다 |
| 탄창 | 보임 | 위로 빼고 끼움 | 그림, 단계 4(보는 쪽으로 기움), 끝마개 단계 5 |
| 방아쇠 | 보임 | 회전 | 모델 추적 |

**지도·spec:**
- SprMThree 지도에서 볼트 뭉치, M1903 탄·급탄판을 빼고 탄창 상자를 방아쇠 뭉치로 옮겼다.
- `trace.graft`로 `device_drawn.svg`의 장치(기관부 아래 순서)와 탄창(맨 위)을 넣었다.
- 옛 그림의 미끄러지는 조각(bolt, BoltCarrier)은 근거가 없어 뺐다.
- `magwell`은 탄창 발 [1188, 405], `ejection_port`는 볼트 길 위 [1140, 410]이다. 실제 배출구는 왼쪽 벽이다.
- 본문 설명(EN/KO)에 장치 뒷몸통과 왼쪽 배출구를 더했다.

**남은 차이:** 모델의 가늠자는 기관부 브리지 위 구멍 가늠자이고, Mk I은 총열 위 M1905 가늠자다. SprMThree와 같은 모델이라 그대로 두었다.

**검사:**
- `check_art`: 실패 0, 구형 실루엣 IoU 0.621.
- selftest: 실패 0.
- 게임 검사(`pedw1`): PASS 876, FAIL 0, COMPLETE. 노리쇠 파츠가 빠져 검사가 3개 줄었다. 로그에 Pedersen 오류 없음.

#### Pedersen 장치 도판 트레이싱 결과 (2026-12-18)

사용자가 Springfield Armory Museum 도판 78 "U.S. Pistol, Model 1918 (Pedersen device)"을 주며 트레이싱하라고 지시했다(2026-12-18). 도판 이미지는 저장소에 넣지 않았고, 잰 윤곽만 `device_drawn.svg`에 좌표로 넣었다.

**측정:**
- 기준은 도판 위쪽 가운데의 장치를 끼운 소총(오른쪽 면, 총구 오른쪽)이다. 개머리판 끝(도판 x 200.7)부터 총구까지 524 px = 109.7 cm, 4.78 px/cm이다. 12 in 막대로 재면 4.68이다.
- 높이는 기관부 앞 고리와 볼트 길 벽 윗면에 맞췄다. 캔버스 x = 100 + (도판 x − 200.7) × 5.03, y = 400 + (도판 y − 191.8) × 5.03이다.
- 개머리판 끝에서 잰 위치:

| 부분 | 위치 | 앞 사진 측정과 비교 |
|---|---|---|
| 장치 뒤 끝 | 23.7 cm | 사진 23.6 cm와 맞음. 사진에서 아래로 굽어 보였던 끝은 도판에서 위로 꺾인 턱이다 |
| 꼬리·목 고리 | 23.7~30.3 cm | |
| 손잡이 홈이 있는 솟은 덩어리 | 30.3~35.8 cm | |
| 탄창 | 43.0~46.3 cm, 기관부 위로 14.3 cm | 끝마개, 잔탄 구멍, 옆면의 비스듬한 홈 11개(도판 위치 그대로) |

**단계:**
- 볼트 길 안 몸통은 2, 꼬리와 아래 몸통은 3, 목 고리와 덩어리는 4, 손잡이 홈은 2다.
- 탄창은 4, 끝마개는 5, 홈과 구멍은 1이다.

**점:** 새 캔버스 기준선(450)으로 옮겼다. `magwell`은 탄창 발 가운데 [1175, 423]이다.

**검사:**
- `check_art`: 실패 0, IoU 0.620.
- selftest: 실패 0.
- 게임 검사(`pedw2`): PASS 876, FAIL 0, COMPLETE. 로그에 Pedersen 오류 없음.

#### 볼트 들어 올린 상태 결과 (2026-12-18)

사용자 지시(2026-12-18): 볼트액션 총의 볼트를 위로 들어 올린 상태를 따로 그린다. 대상은 같은 모델(`springfield_m1903`)을 쓰는 M1903(SprMThree)과 M1903A4다.

**근거:**
- 회전 노리쇠는 손잡이를 위로 90° 돌려 잠금 돌기를 풀고 뒤로 당긴다. M1903은 열 때 공이가 젖혀진다(cock on opening). 출처: [Bolt action](https://en.wikipedia.org/wiki/Bolt_action), [M1903 Springfield](https://en.wikipedia.org/wiki/M1903_rifle).
- 모델에서 잰 값: 노리쇠 뒤끝의 경사 홈이 아래쪽에서 0.94 cm 깊다(−19.41 대 −20.35). 그래서 들어 올리면 공이 뭉치가 0.94 cm 뒤로 나온다.

**작동에 필요한 부품:**

| 부품(모델 객체) | 들어 올릴 때 |
|---|---|
| 노리쇠 몸통·손잡이(`bolt`, 손잡이는 이 객체의 일부) | 총열 축(위 14.652, z 0)을 중심으로 90° 돈다. 손잡이가 오른쪽에서 위로 선다 |
| 공이 뭉치(`cocking_piece`, `striker`, `firing_pin_sleeve`) | 돌지 않고 0.94 cm 뒤로 |
| 노리쇠 뒷덮개·안전장치·고정쇠(`bolt_sleeve`, `safety_lock`, `Sphere01`, `Spring01`, `sleeve_lock`, `Cylinder05`, `Spring04`) | 돌지 않음 |
| 추출기·고리, 배출기(`extractor`, `extractor_collar`, `ejector`, `Cylinder07`, `Spring03`) | 돌지 않음(고리가 노리쇠 위에서 따로 논다) |

**도구:**
- `wog_sheet.py`: 지도의 `turns`(`objects`, `about` [위, z], `deg`)로 객체를 총열 축 둘레로 돌린다. 양수면 가까운 쪽이 올라온다.
- `wog_auto.py state <Fam> <name>`: 지도의 `states[name]`(`turns`, `moves`, `drop_pieces`, `group`)로 바꾼 지도를 만들어 같은 흐름으로 투영한다. 결과는 `ArtSource/<Fam>Vector/wog/<fam>_<name>.svg`와 치수 파일이다. 본 그림의 `dimensions.json`은 건드리지 않는다.
- `wog_trace.py`: `trace.graft`의 `group`으로 다른 SVG의 그룹 하나를 통째로 옮겨 붙인다. 경로는 호 플래그를 지키며 옮긴다(`_move_path`).
- `wog_auto.py anim-spec`: `bolt_lifted` 그룹을 `lifted` 파츠로 둔다. 그때 닫힌 손잡이 파츠는 BoltCarrier로 노리쇠와 함께 움직인다. 들린 그림의 가장 높은 점을 `action_hand_lifted`(손잡이 머리)로 둔다.
- `legacy_anim.py`: `lifted` 파츠는 기본 조립·아이콘에서 빼고, Def의 `liftedLayers`(BoltCarrier)로 쓴다. 검수 그림에 `pose_bolt_lifted`를 더하고, `bolt_back`은 들린 노리쇠를 뒤로 민다. 작동 클립에서 오른손은 들린 손잡이 머리까지 올라간다.

**게임:**
- `GraphWeaponPartDef.liftedLayers`는 따로 둔 목록이라 개조 창·외곽선·아이콘은 그리지 않는다.
- 월드 렌더러는 `pose.boltLift`가 0.5(`LiftedFrom`) 이상이면 그 파츠의 BoltCarrier·BoltHandle 층 대신 들린 층을 그린다. 들린 층은 BoltCarrier라 노리쇠와 함께 뒤로 간다.
- ConfigErrors: 들린 층마다 texPath, offset, size가 있어야 하고 동작은 BoltCarrier여야 한다.

**검사:**
- `check_art`: 실패 0. IoU M1903 0.478, M1903A4 0.621(앞과 같음). selftest: 실패 0.
- 처음 실행(`liftw1`)에서 M1903 아이템 그림 맞춤 검사가 실패했다. 아이콘에 들린 노리쇠까지 겹쳐 그렸기 때문이다. 아이콘에서 `lifted` 파츠를 빼서 고쳤다.
- 새 게임 검사: 두 총 모두 들린 층이 하나 있고, 텍스처가 있으며, 작동 클립의 lift가 0.5를 넘는다.
- `liftw2`·`liftw3`에서 무관한 검사가 하나씩 실패했다(M16A2 조준 사수 모드의 회복 배율, 작업대 개조 창). `liftw4`는 PASS 878, FAIL 0, COMPLETE였다.
- 손 위치를 들린 손잡이 머리로 옮긴 뒤 다시 돌린 검사(`liftw5`): PASS 878, FAIL 0, COMPLETE. 로그에 두 총의 오류 없음.

#### M1911 W 전환 결과 (2026-12-19)

**사용자 지시와 결정:** `ModularWeapon_WOG_Workflow.md` 절차에 따라 Ironfang M1911(`HD_Gun_M1911_Weapon`)을 WOG `colt_1911` 모델 기반으로 전환한다. 기존 구형 모듈 Def(`ModularWeapons_M1911_Development.xml`)는 선택 파츠가 없는 단일 구성이었으므로 비모딩 애니메이션 전용 그래프 총기로 전환하고 구형 모듈 파츠 Def·프리셋·텍스처를 정리한다(단, `M1A1SMG`·`M3A1SMG`가 공용으로 참조하는 `HD_ModularPart_Ammunition_45ACPM1911_Part`와 `.45 ACP` 탄약·탄피 텍스처는 유지).

**자료 조사:**
- [Wikipedia, M1911 pistol](https://en.wikipedia.org/wiki/M1911_pistol): 쇼트 리코일 잠금 폐쇄식 반자동 권총. 전장 약 21.6 cm(8.5 in), 총열 5.03 in(127 mm), 단열 7발 탄창(.45 ACP). M1911A1은 곡면 메인스프링 하우징, 짧은 방아쇠, 방아쇠 뒤 프레임 절개, 길어진 그립 안전장치 탱을 갖춘다. WOG `colt_1911` 모델은 M1911A1형이며 전장 22.8 cm(랜야드 고리 끝 포함)다.
- 오른쪽 면(배출구 쪽): 슬라이드 배출구, 프레임 오른쪽을 관통하는 슬라이드 멈치 핀 끝, 탄창 멈치 잠금 나사, 해머·시어·메인스프링 하우징 핀, 호두나무 그립 패널과 나사 2개가 보인다. 슬라이드 멈치 레버·엄지 안전장치 레버·탄창 멈치 버튼은 왼쪽 면이다.

**작동 부품 목록:**

| 부품 | 움직임(종류, 거리·각도, 축) | 모델 물체 | 근거 |
|---|---|---|---|
| 슬라이드(가까운 벽 / 먼 벽) | `BoltCarrier`, 후퇴 4.3 cm(103.4 px) | `Slide`, `Barrel_bushing`, `Recoil_spring_plug`, `Extractor`, `Firing_pin`, `Firing_pin_spring`, `Firing_pin_stop`, `front_sight`, `Rear_sight` | 실물 후퇴량 약 1.7 in(4.3 cm). 모델 약실 뒤끝~상단 탄 뒤끝 3.65 cm·배출기 끝 3.75 cm를 지나 프레임 먼지덮개 앞끝(4.47 cm)에 맞춤 |
| 공이치기 | `Hammer`, 회전, 축 `Hummer_pin` `[177.2, 185.0]` | `Hammer`, `Hummer_strut`, `Hummer_strut_pin` | 모델 `Hummer_pin` 중심과 `Hammer` 원점이 0.3 px 이내로 일치 |
| 방아쇠 | `Trigger`, 회전 근사, 축 `[328.0, 195.0]` | `Trigger` | 실물은 직선 후퇴이나 그래프 `Trigger` 모션에 맞춰 방아쇠 위쪽 피벗으로 작은 회전 근사 |
| 탄창 | `magazine`, 아래로 탈착 | `Magazine_body`, `Magazine_base_plate`, `Feeder`, `Magazine_spring`, `case_2`..`case_7` | 7발 단열 강철 탄창(잔탄 확인 구멍 안 황동 탄피 포함) |
| 총열·그립 안전장치·슬라이드 멈치·엄지 안전장치 | 고정(추후 권총 코드에서 틸팅·회전 확장 가능) | `Barrel`, `Barrel_link`, `Barrel_link_pin`, `Grip_safety`, `Slide_stop`, `Safety_lock` | `Slide`를 보어 중심선에서 분할해 닫힌 배출구 안 총열이 드러남 |
| 복좌 스프링·약실 탄 | 제외(`drop`) | `Recoil_spring`, `bullet_1`, `case_1` | 복좌 스프링은 슬라이드 앞 통로 안에서 압축되어 외부에 드러나지 않음. 약실 탄은 게임이 동적 렌더링 |

**대응 지도 수정 (`ArtSource/M1911Vector/wog_map.json`):**
- `wog_auto.py`: 권총 역할 규칙(`grips`, `slide`, `grip_safety`, 프레임 플런저·메인스프링·탄창 멈치, `Hummer` 철자)과 `ANIM_MOTION["slide"] = ("BoltCarrier",)` 추가.
- `hand_slices`: `Slide`를 보어 중심선 `[0.17, 0.17]`에서 가까운 벽(`g_m1911_slide`, 배출구 개방)과 먼 벽(`g_m1911_slide_inner`)으로 분할해 닫힌 상태에서 배출구 안 총열 약실부가 보이게 함.
- `hand_levels`: `Slide` 4, `Frame` 3, `Barrel` 3, `Grip_safety` 2, `Mainspring_housing` 2, `Hammer` 2, `Trigger` 4로 맞닿는 부품 단계를 분리(`Grip_safety`–`Frame` 경계 경고 해소).
- `hand_paint`: 왼쪽 면 구형 PNG(`HD_m1911.png`)에서 잘못 옮겨진 사각형 칠 선을 없애고 `Right_grip` 평면 단계 3(`Left_grip` 1)으로 정리.
- `pivots`: `hammer` → `Hummer_pin`.

**결과:**
- 파츠 순서: `fixed_1` → `fixed_2` → `magazine` → `slide_inner`(`BoltCarrier`) → `hammer`(`Hammer`) → `fixed_3` → `trigger`(`Trigger`) → `body` → `slide`(`BoltCarrier`).
- 정한 점(캔버스 748×439, `bore_y` 84): `muzzle [648.2, 84]`, `ejection_port [365, 74]`, `chamber [345, 84]`, `magwell [190.7, 379.6]`, `top_round [267.2, 119.7]`, `firing_hand [215, 214]`, `support_hand [235, 239]`, `handle [220, 99]`.
- `allowGaps`: 탄창 바닥판 앞턱(`x 231-236 y 382`, 1 px)과 그립 안전장치 아래 틈(`x 148-149 y 250-251`, 2 px)의 실물 오목 틈 예외 등록.
- 생성물: `Textures/Weapons/ModularGraph/M1911/`, `Defs/GreatWar/ModularGraph/GraphParts_M1911.xml`, `GraphWeapons_M1911.xml`, `Animations/GraphAnims_M1911.xml`, 한국어 DefInjected, `Docs/LegacyGunAnimation/M1911.md/.png`.
- 정리: 구형 모듈 M1911 파츠 Def(공용 `.45 ACP` 탄약 Def 제외)·프리셋(`M1911_Default.xml`)·밸런스 패치·미사용 모듈 텍스처 18개 삭제. 밸런스 수치(`Cooldown 1`, `Accuracy 0.8/0.72/0.46/0.28`)는 `GraphWeapons_M1911.xml`에 직접 반영.

**검사:**
- `check_art` (`legacy_anim.py art M1911`): 실패 0, 구형 실루엣 IoU 0.689.
- `selftest.py`: 실패 0.
- 게임 검사(`m1911w3`): `Helodrace.dll`·`ModularGraphChecks.dll` 빌드 경고 0·오류 0. `Player.log`에서 `M1911`·`45ACP`·`M1A1SMG`·`M3A1SMG` 관련 ConfigError 및 cross-reference 오류 0건 확인(작업 트리 내 사용자의 미커밋 `HDGA_SprMThree_Reload`/`ReloadPartial` 채널 오류 `topRoundTilt`/`clipPush`로 전역 ConfigError 게이트가 먼저 중단됨).

**남은 것:**
- **G3 사용자 검수가 아직이다.**
- 틸팅 총열(`TiltingBarrel`)·슬라이드 멈치 회전(`HoldLever`)·그립 안전장치 회전·권총 전용 파지 규칙은 권총 그래프 코드(Step 4) 구현 후 연결한다.
- 작업 트리의 `SprMThree` 미커밋 오류가 정리된 뒤 전체 ModularGraph 게임 검사(`COMPLETE`)를 한 번 더 돌려 확인한다.

#### M1911 모듈 총기 전환·해머/그립세이프티/트리거 구현 결과 (2026-12-19)

**사용자 지시:** M1911을 M4A1·M14 같은 모딩 가능 그래프 총기로 전환하고, 해머(`Hammer`)·그립 안전장치(`GripSafety`)·직선 후퇴 방아쇠(`Trigger`) 동작을 구현한다.

**C# 그래프 모션 구현:**
- `GraphPartMotion.GripSafety` 추가(`GraphWeaponDefs.cs`, `GraphWeaponAnimator.cs`, `GraphWeaponWorldRenderer.cs`, `CompGraphModularWeapon.cs`, `Dialog_GraphModularWeapon.cs`, `GraphWeaponOutline.cs`):
  - 맵에서 폰이 장비 중(`ParentHolder is Pawn_EquipmentTracker`)이면 `pose.gripSafety = 1`로 피벗(`Safety_lock` 축) 둘레로 `swing`(-9°)만큼 손잡이 안쪽으로 눌리고, 바닥에 놓이면 `0`으로 복귀한다. 개조 창에서는 격발·`TriggerPull` 데모 중 눌린다. `IsDynamicMotion`에 포함해 외곽선이 함께 움직인다.
- `GraphPartMotion.Hammer` 회전각 일반화(`GraphPartLayer.swing`):
  - `GraphWeaponAnimator.HammerDrawAngle(fall, swing)`: `swing`이 0이면 기존 AR-15 기본값 90°(-90° 코킹~0° 격발)를 유지하고, 지정하면 해당 각도(M1911 `swing = 55`, -55° 코킹~0° 격발)를 사용한다.
- `GraphPartMotion.Trigger` 직선 후퇴 지원(`GraphPartLayer.travel`):
  - `travel`이 0이 아니면 회전 대신 `TriggerPullRatio(triggerAngle) * travel`(M1911 `travel = 8` px)만큼 뒤로 직선 이동한다. `travel != 0`인 트리거는 `pivot`을 요구하지 않는다(`ConfigErrors`).
- `graph_defs_common.py`: `L(..., travel=...)`와 `<travel>` XML 출력 추가.

**모듈 파츠 구성 (`ArtSource/M1911Vector/build_defs.py` → `Defs/GreatWar/ModularGraph/GraphParts_M1911.xml`):**
- WOG 투영 SVG(`ArtSource/M1911Vector/wog/m1911_traced.svg`)에서 파츠별 텍스처 16장을 추출하고 `HDG_M1911_Assembled.png`(1024×1024, 0.4 배율)을 합성했다.
- 8개 독립 모딩 파츠: `HDG_M1911_Frame`(루트, 소켓 7개), `HDG_M1911_Slide`(슬라이드 앞·뒤 2층 `BoltCarrier`, 기계식 조준기), `HDG_M1911_Barrel`(5인치, 총구 소켓), `HDG_M1911_Hammer`(`Hammer`, 피벗 `[177.2, 185.0]`, `swing 55`), `HDG_M1911_GripSafety`(`GripSafety`, 피벗 `[150.3, 199.8]`, `swing -9`), `HDG_M1911_Trigger`(`Trigger`, `travel 8`), `HDG_M1911_Grips_Walnut`, `HDG_M1911_Magazine_7`(7발).
- `GraphWeapons_M1911.xml`: `<moddable>false</moddable>` 제거, `slotGroups`(`receiver`/`barrel`/`furniture`/`ammo`), `defaultAmmo`·`ammunition`(.45 ACP FMJ), `inspectPoses`(슬라이드 `CarrierHold`, 총열/해머/그립 안전장치/트리거 `TriggerPull`, 탄창 하방 탈착) 추가. `GraphAnims_M1911.xml` 손 좌표를 `749×541` 캔버스(`bore_y 135`)에 맞춰 +51 px 보정.
- 번역: `Languages/English/Keyed/ModularGraph.xml`·`Languages/Korean (한국어)/Keyed/ModularGraph.xml`에 `HDG_Slot_slide`, `HDG_Slot_hammer`, `HDG_Slot_grip_safety` 추가 및 8개 파츠 한국어 DefInjected 작성.

**검사 (`m1911mod3`):**
- `Helodrace.dll`·`ModularGraphChecks.dll` 빌드: 경고 0, 오류 0.
- `Graph Defs load (186 parts, 28 rifles)` PASS, `Graph Defs have no config errors` PASS.
- M1911 텍스처 16개 전부 로드 PASS, `HDG_Frame_M1911` 공장 그림 해상도(1024 px)·아이콘 정합(1.000 / 1.000) PASS, M1911 번역 검사 PASS, `Player.log` M1911 오류 0건(413번째 검사의 무관한 `HDG_Frame_M60E3` 번역 미비에서 중단).

**남은 것:**
- **G3 사용자 검수** (개조 창에서 슬라이드·해머·그립 안전장치·방아쇠·탄창 분해/데모 및 인게임 사격/파지 확인).
- 추후 틸팅 총열(`TiltingBarrel`)·슬라이드 멈치 회전(`HoldLever`) 추가 시 `HDG_M1911_Barrel`과 슬라이드 멈치에 연결한다.

#### M1911 해머·스프링 분리, 경사 탄창 장전, 슬라이드 방향 보정 결과 (2026-12-19)

**사용자 피드백 반영:**
- **해머 형상 분리**: `wog_map.json`의 `g_m1911_hammer`에서 `Hummer_strut`·`Hummer_strut_pin`을 빼고 순수 `Hammer`만 남겨 회전 시 스트럿 꼬리가 손잡이 밖으로 튀어나오지 않게 했다.
- **해머 스프링·슬라이드 스프링 파츠 분리**:
  - `HDG_M1911_HammerSpring` (`slot="hammer_spring"`): `Hummer_strut`·`Hummer_strut_pin`·`Mainspring`·`Mainspring_cap`·`Mainspring_cap_pin`을 별도 파츠로 분리.
  - `HDG_M1911_RecoilSpring` (`slot="recoil_spring"`): `Recoil_spring_guid`(고정) + `Recoil_spring`(`motion="Spring"`, 슬라이드 후퇴 시 앞끝이 함께 압축)을 별도 파츠로 분리.
- **슬라이드·탄창 착탈 방향 보정**: `SLIDE_SEAT`를 프레임 레일 높이(`(400, 139)`)로 내려 개조 창 착탈 시 슬라이드가 프레임 위로 올라가게 하고, `MAGWELL`을 탄창 삽입구 상단(`(255, 144)`)으로 옮겨 탄창이 손잡이 각도대로 아래로 빠지게 했다.
- **탄창 장전 애니메이션(`GraphAnims_M1911.xml`)**: `Magazine_body` 메시에서 잰 12.9° 기울기(`dx/dy = -0.2294`)에 맞춰 `slot:magazine`의 `x` 트랙(`0 → -74 → -15 → 0`)과 `hand:left` 궤적을 동기화해 탄창이 프레임 앞쪽을 뚫지 않고 손잡이 통로를 따라 곧바로 빠지고 들어가게 고쳤다. `inspectPoses`의 탄창 이동 방향도 `-0.224,0.975`로 맞췄다.
- **트리거 수평 운동**: `HDG_M1911_Trigger`는 `motion="Trigger"`, `travel=8`(피벗 없음)으로 회전 없이 뒤로 8 px 수평 이동한다(인게임 직접 테스트 시 `Helodrace.csproj` 빌드 반영 필요).

**검사 (`m1911mod4`):**
- `Helodrace.dll`·`ModularGraphChecks.dll` 빌드 경고 0·오류 0.
- `PASS 415`(M1911 10파츠·19텍스처 전부 로드 PASS, 공장 그림 1024 px·아이콘 정합 `1.000 / 1.000` PASS, M1911 번역 PASS). 416번째 검사의 무관한 `HDG_Frame_M60E3` 번역 미비에서 중단.

#### M1014 (Benelli M4) 모듈 그래프 총기 추가 결과 (2026-12-19)

**사용자 지시:** M1014를 WOG `benelli_m4` 모델 기반으로 M14 수준의 파츠 분리도를 갖춘 모딩 가능 그래프 총기로 만든다.

**자료 조사:**
- [Wikipedia, Benelli M4](https://en.wikipedia.org/wiki/Benelli_M4): ARGO 자가 조절식 이중 단행정 가스 피스톤, 회전 노리쇠, 18.5인치(470 mm) 총열, 7발 관형 탄창(군용 7+1), 고스트 링 기계식 조준기, 리시버 상부 피카티니 레일, 3단계 신축식 개머리판. 전장 101.0 cm(개머리판 전개), 공허 질량 3.82 kg.
- 모델 축척: `benelli_m4` 모델 길이 69.0 단위 → `units_cm: 0.715` 적용 시 전장 101.02 cm, 총열 18.5인치, 피카티니 레일 12슬롯(24 px/슬롯)으로 실측과 일치.

**작동 부품 및 12파츠 모듈 구성 (`ArtSource/M1014Vector/build_defs.py` → `Defs/ModernWar/ModularGraph/GraphParts_M1014.xml`):**
- `HDG_M1014_Receiver`(루트, `polySurface15` 가까운/먼 벽 분할로 배출구 개방 + 고스트 링 가늠자), `HDG_M1014_TopRail`(12슬롯 피카티니 레일, `picatinny_receiver_front`/`rear` 소켓으로 공용 광학 EXPS3·G33·Vudu·TA51·RM33 호환), `HDG_M1014_Barrel`(18.5인치 총열 + 가늠쇠), `HDG_M1014_GasSystem`(ARGO 이중 가스 피스톤·플러그), `HDG_M1014_Bolt`(회전 노리쇠·운반체 + 리시버 위층 `bolt_handle`, `BoltCarrier` 204.4 px / 8.5 cm), `HDG_M1014_TriggerGroup`(방아쇠울·송탄판 + `Trigger` 피벗 `trigger_pin_02` + `Hammer` 피벗 `trigger_pin_bushing`), `HDG_M1014_Handguard`(좌우 분할 폴리머 총열덮개), `HDG_M1014_Magazine_7`(7발 관형 탄창), `HDG_M1014_PistolGrip`(고무 권총손잡이), `HDG_M1014_BufferTube`(3단계 연장 튜브), `HDG_M1014_Buffer`(복좌 스프링·플런저·힌지 링크 분리로 노리쇠 후퇴 시 돌출 방지), `HDG_M1014_Stock_Collapsible`(신축식 개머리판).
- 도구 보완: `svg_scaffold.py`가 구형 PNG(`legacy`)가 없는 신규 WOG 총기도 오류 없이 처리하도록 수정.
- 생성물: `Defs/ModernWar/ModularGraph/GraphParts_M1014.xml`, `GraphWeapons_M1014.xml`, `Animations/GraphAnims_M1014.xml`(12게이지 산탄 1발 장전·빈 총 장전), 한국어 DefInjected 4개, `Textures/Weapons/ModularGraph/M1014/`(21파츠 텍스처 + `1024×1024` 아이콘).

**검사:**
- `verify_graph.py --family M1014`: 12파츠, `unsupported=[]`, `two-parent=[]`, `loose=[]`, 공용 광학(EXPS3·G33·Vudu·TA51·RM33) 전부 `fits`.
- 게임 검사(`m1014w1`): `Helodrace.dll`·`ModularGraphChecks.dll` 빌드 경고 0·오류 0. `PASS 438`(ConfigError 0, M1014 텍스처 21장 전부 로드 PASS, 공장 그림 1024 px·아이콘 정합 `1.000 / 1.000` PASS, M1014 번역 PASS). 439번째 검사의 무관한 `HDG_Frame_M60E3` 번역 미비에서 중단.

**남은 것:** G3 사용자 검수(개조 창 분해/광학 장착 및 인게임 사격/장전 확인).

#### M60E3 모듈 그래프 총기 W 전환 결과 (2026-12-20)

**사용자 지시:** M60E3을 WOG `m60` 모델 기반의 모딩 가능 그래프 총기(M14·M1014 수준 파츠 분리)로 전환하고, 기존 M60E3 형식(전방 수직 손잡이 + 100발 국방색 천 탄띠 파우치)을 유지한다.

**모델 투영 및 구형 파츠 접합:**
- WOG `m60`(오브젝트 308개, 활성 168개)을 `forward: -x`, `up: +y`, `toward_viewer: +z`, `units_cm: 1.0`(전장 110.6 cm, `2859×1009` 캔버스, `parkerized` 마감)으로 투영했다. 펼쳐진 기본 M60 양각대(`left_leg`/`right_leg`/`bipod_pivot`)·반대편 대형 탄통(`polySurface111` 등)·정적 탄띠는 제외했다.
- `receiver`에 `hand_slices: [-2.6, -5.0]`을 지정해 탄피배출구·급탄구 너머로 노리쇠(`g_m60e3_bolt`)와 탄띠 황동 탄피가 드러나도록 했다.
- 기존 `ArtSource/M60E3Vector/m60e3.svg`에서 M60E3 전방 수직 손잡이(`kra_62_place`+`kra_105_place`, 파커라이징 폴리머 톤 보정)와 100발 국방색 천 탄띠 파우치(`g_m60e3_magazine`)를 `ArtSource/M60E3Vector/wog/m60e3_traced.svg`에 접합했다.

**13파츠 모듈 구성 (`ArtSource/M60E3Vector/build_defs.py` → `Defs/ColdWar/ModularGraph/GraphParts_M60E3.xml`):**
- `HDG_M60E3_Receiver`(루트, 접이식 사다리 가늠자, 소켓 9개), `HDG_M60E3_TopCover`(상부 급탄 덮개), `HDG_M60E3_Barrel`(22인치 신속교환 총열 + 높은 가늠쇠), `HDG_M60E3_Muzzle`(6슬롯 소염기), `HDG_M60E3_GasSystem`(총열 하부 가스 실린더·피스톤, `gasSystem=true`), `HDG_M60E3_Bolt`(오픈 볼트 회전 노리쇠·작동봉, `BoltCarrier` 192 px / 8.0 cm), `HDG_M60E3_ChargingHandle`(우측 장전 손잡이, `ChargingHandle`), `HDG_M60E3_TriggerGroup`(권총손잡이 방아쇠 뭉치, `burst=0`, `Trigger` 피벗 `trigger_pin` `[994.5, 506.9]`), `HDG_M60E3_Handguard`(통풍 리브 폴리머 총열덮개), `HDG_M60E3_Foregrip`(M60E3 전방 수직 손잡이, `slot="underbarrel"`), `HDG_M60E3_Buffer`(복좌 스프링·가이드·버퍼), `HDG_M60E3_Stock`(고정 폴리머 개머리판·접이식 어깨받이), `HDG_M60E3_Magazine_100`(100발 탄띠 파우치).
- `GraphWeapons_M60E3.xml`: `<moddable>false</moddable>` 제거, `slotGroups`, 7.62×51mm NATO 탄종 11종(`HD_ModularPart_Ammunition_762M80_Part` 기본), `inspectPoses` 7종 추가. `GraphAnims_M60E3.xml` 손 좌표를 `2859×1009` 캔버스에 맞춰 갱신.
- 번역: `ModularGraph.xml`(영/한)에 `HDG_Slot_top_cover` 및 `m60e3_*` 소켓 12종 라벨 추가, `GraphParts_M60E3.xml` 13파츠 한국어 DefInjected 작성.

**검사 (`m60e3w1`):**
- `Helodrace.dll`·`ModularGraphChecks.dll` 빌드 경고 0·오류 0.
- `PASS 452`: `Graph Defs load (211 parts, 29 rifles)` PASS, `Graph Defs have no config errors` PASS, M60E3 텍스처 18장 전부 로드 PASS, 공장 그림 해상도(1098 px, 1.07 cells)·아이콘 정합(`1.000 / 1.000`) PASS, 공장 파츠 스폰·리졸브·정상 가스(`1.00`, 550 rpm) PASS. (테스트 호스트 기본 언어 설정으로 인한 `HDG_Frame_M60E3 is translated` 1건에서 중단 — 한국어 DefInjected는 `ThingDef/GraphWeapons_M60E3.xml`·`GraphWeaponFrameDef/GraphWeapons_M60E3.xml`·`GraphWeaponPartDef/GraphParts_M60E3.xml`에 모두 완비.)

**남은 것:** G3 사용자 검수(개조 창 분해/데모 및 인게임 사격·재장전 확인).

#### Colt SAA · W&M Model 3 (Schofield) 모듈 리볼버 W 전환 결과 (2026-12-20)

**사용자 지시:** 스코필드(`HD_Gun_SWModelThree_Weapon`)와 콜트 SAA(`HD_Gun_ColtSAA_Weapon`)를 WOG `sw_schofield`·`colt_saa` 모델 기반의 모딩 가능 그래프 리볼버로 전환한다.

**1. Ironfang SAA (`colt_saa`, 블루잉 + 호두나무 그립, `967×509`, 전장 31.9 cm):**
- `ArtSource/ColtSAAVector/wog_map.json` → `wog/coltsaa_traced.svg`, `build_defs.py` → `Defs/WildWest/ModularGraph/GraphParts_ColtSAA.xml`.
- 8파츠 구성: `HDG_ColtSAA_Frame`(루트, `frame_inner`+`frame`, 장전 게이트·방아쇠울·백스트랩), `HDG_ColtSAA_Barrel`(7.5인치 기병 총열), `HDG_ColtSAA_Ejector`(우측 배출봉 하우징 + `ejector_rod` `ChargingHandle` 108 px), `HDG_ColtSAA_Cylinder`(6발 실린더, `actsAs=bolt`, `blowback=true`), `HDG_ColtSAA_Hammer`(`Hammer`, 피벗 `hammer_screw` `[285.3, 219.6]`, `swing=55`), `HDG_ColtSAA_Trigger`(`Trigger`, 피벗 `trigger_screw` `[321.2, 238.3]`), `HDG_ColtSAA_Mainspring`(판형 메인스프링), `HDG_ColtSAA_Grips_Walnut`(호두나무 그립).
- `GraphWeapons_ColtSAA.xml`·`GraphAnims_ColtSAA.xml`: 기존 6연발 패닝 모드(`CompProperties_SharpshooterWeapon`) 유지, 재장전 시 배출봉 후퇴 후 게이트로 `.45` 탄 삽입 애니메이션 구현.

**2. W&M Model 3 / Schofield (`sw_schofield`, 블루잉 + 호두나무 그립, `977×516`, 전장 32.3 cm):**
- `ArtSource/SWModelThreeVector/wog_map.json` → `wog/swmodelthree_traced.svg`, `build_defs.py` → `Defs/WildWest/ModularGraph/GraphParts_SWModelThree.xml`.
- 8파츠 구성: `HDG_SWModelThree_Frame`(루트, 사이드플레이트·전방 경첩 축), `HDG_SWModelThree_Latch`(`slot="barrel_latch"`, 스코필드 프레임 고정식 총열 걸쇠), `HDG_SWModelThree_Barrel`(7인치 리브 총열, `Lever` 피벗 `joint_pivot` `[474.0, 221.0]`, `swing=65`), `HDG_SWModelThree_Cylinder`(6발 실린더 + 성형 추출기, `Lever` 피벗 `joint_pivot` `swing=65`로 총열과 함께 중절 개방, `actsAs=bolt`, `blowback=true`), `HDG_SWModelThree_Hammer`(`Hammer`, 피벗 `hammer_stud` `[303.8, 216.3]`, `swing=55`), `HDG_SWModelThree_Trigger`(`Trigger`, 피벗 `trigger_pin` `[303.6, 246.3]`), `HDG_SWModelThree_Mainspring`, `HDG_SWModelThree_Grips_Walnut`.
- `GraphWeapons_SWModelThree.xml`·`GraphAnims_SWModelThree.xml`: 기존 6연발 패닝 모드 유지, 재장전 시 `pose:lever`로 총열과 실린더가 65° 아래로 중절 개방된 뒤 탄약을 장전하고 닫히는 애니메이션 구현.

**검사 (`revolversw1`):**
- `Helodrace.dll`·`ModularGraphChecks.dll` 빌드 경고 0·오류 0.
- `PASS 474`: `Graph Defs load (227 parts, 31 rifles)` PASS, `Graph Defs have no config errors` PASS, ColtSAA 텍스처 10장·SWModelThree 텍스처 8장 전부 로드 PASS, 두 리볼버 모두 공장 그림 1024 px·아이콘 정합(`1.000 / 1.000`) PASS.

**남은 것:** G3 사용자 검수(개조 창 분해/데모 및 인게임 사격·중절/게이트 재장전 확인).

#### 흔들리는 멜빵 고리 분리 결과 (2026-12-22)

멜빵 기능을 붙이기 전에, 실제로 핀에 매달려 움직이는 고리를 몸통 그림에서 떼어 `motion SlingSwivel` 레이어로 연결했다. 물리(`GraphSlingPhysics`)와 고리 외곽선(`GraphWeaponOutline.ForSwivel`)은 기존 코드를 그대로 쓴다.

- **나눈 고리** (텍스처 `HDG_<총기>_SlingLoop<위치>`, 회전축은 핀 중심의 캔버스 좌표):

| 총기 | 고리와 회전축 |
| --- | --- |
| M1903 | 뒤 306.1,490.1 · 가운데 밴드 1875.5,273.7 · 앞 밴드 2433.3,243.9 |
| M1903A4 | 뒤 306.1,495.1 · 가운데 1875.5,278.7 · 앞 2433.3,248.9 |
| M1903 Pedersen | 뒤 306.1,733.1 · 가운데 1875.5,516.7 · 앞 2433.3,486.9 |
| M1918A2 HAR | 뒤 449.6,429.4 · 앞 2017.3,253.5 |
| M1 Hartwell | 뒤 271.2,556 · 앞 1905.7,312.7 · 걸이 고리(stacking swivel) 2393.2,282.2 |
| M1897 | 앞 2443.9,182.5 |
| M1895 | 뒤 346.5,384.5 · 가운데 1686.8,168.8 · 앞 2361.9,152.1 |
| M1873 | 방아쇠울 1059.5,314 · 위 밴드 2831.6,239 / 2857.5,239 |
| M1861 | 방아쇠울 1067,316.5 |

- **가려졌던 곳**:
  - M1903 계열 뒤 고리는 받침판과 한 메시라 `*_traced.svg`에서 도형을 나누고, 고리 밑 받침의 빈틈을 메웠다.
  - M1873·M1861은 방아쇠울 고리가 울과 한 도형으로 비스듬히 그려져 있었다. 울에는 돌기만 남기고, 곧게 늘어진 고리와 핀을 새로 그렸다.
  - M1 뒤 고리는 개머리판 옆면 위로 올라온 막대를 자르고, 밑면에 받침을 그렸다. 받침이 개머리판 외곽선의 홈을 덮는다.
- **도구**: `anim_spec.json`의 `sling_loop_*` 부품(`motion SlingSwivel`, `pivot_kra`)이 원본이다. `legacy_anim.py art`가 ±60° 자세(`sling_back`, `sling_forward`)도 검사한다.
- **나누지 않은 총기**: M14·M1A1 Harrington·M3A1 앞 고리는 이미 흔들린다. Krag, AR-15 계열, M1/M2 카빈, Henry, M1887, M1014, M60E3, M1919A6은 흔들릴 고리가 그려져 있지 않거나 고정식이다. Krag는 밴드의 구멍까지만 그려져 있어 고리를 새로 그려야 한다.
- **검증**: 9정 `check_art` 실패 0, `selftest` 실패 0. 고리를 뺀 나머지 그림은 분리 전과 같고, 바뀐 곳은 위에 적은 자리뿐이다. ±72° 합성 그림을 눈으로 확인했다.
- **게임 검사**: 이 변경만 얹은 커밋 사본에서 M1을 뺀 8정의 Def 오류 없음, 고리 24개 각각의 외곽선 생성, 폰이 들고 겨눈 화면을 확인했다.
- **남은 일**: `ModularGraph` 전체 게임 검사는 이 작업과 무관한 오류(AR-15·P320 탄약 항목 등 Defs와 C#의 버전 차이) 때문에 두 번째 항목 `Graph Defs have no config errors`에서 멈춘다. M1 Hartwell은 그래프 Defs가 아직 커밋되지 않아 합성 그림으로만 확인했다.

#### M1A1 Harrington·M3A1 W 전환, M1D 그래프 전환 결과 (2026-12-22)

**사용자 지시:** Henry 모델이 현대형인지 확인하고, 재작업 목록의 1~5번(Henry, M1, M1D, M1A1, M3A1)을 진행한다.

**Henry:** `henry_leveract_rifle`은 현대형 .22 LR 총이다. 탄이 지름 6.6 mm·길이 24 mm이고, 나무 앞덮개와 총열 띠, 따로 붙은 탄창관이 있다. 1860 Henry로 쓸 수 없어 K 그림을 유지한다.

**자료 조사:**
- M1A1: [American Rifleman, The G.I. Thompson In World War II](https://www.americanrifleman.org/content/the-g-i-thompson-in-world-war-ii/), [Small Arms Review](https://smallarmsreview.com/?p=37511). 장전 손잡이가 오른쪽이고, 보정기·냉각핀이 없으며, 가늠자는 고정식이다.
- M3A1: [American Rifleman, The M3 & M3A1 "Grease Guns"](https://www.americanrifleman.org/content/the-m3-and-m3a1-grease-guns/). 크랭크를 없애고 노리쇠의 홈에 손가락을 넣어 당기며, 그래서 배출구가 커졌다.
- M1D: [Forgotten Weapons, M1D Sniper Garand](https://www.forgottenweapons.com/m1d-sniper-garand/), [American Rifleman, The M1C Garand Sniper Rifle](https://www.americanrifleman.org/content/the-m1c-garand-sniper-rifle/). 조준경은 클립을 피해 총 왼쪽으로 비켜 달리고 받침은 총열에 붙는다. T4 가죽 볼받침과 M2 소염기를 쓴다.

**작동 부품 목록:**

| 총기 | 부품 | 움직임 | 근거 |
|---|---|---|---|
| M1A1 | 노리쇠·장전 손잡이 | `BoltCarrier` 222.8 px(9.3 cm) | 손잡이 홈의 길이 |
| M1A1 | 방아쇠 | `Trigger`, 축 1127,298 | 모델의 프레임 핀 |
| M1A1 | 탄창 | 탄창구 1240,250 | 모델의 20발 탄창 몸통을 6.1 cm 늘려 30발 |
| M1A1 | 고리 | 뒤 339,597 · 앞 1824,352 | 모델의 고리 받침 |
| M3A1 | 노리쇠 | `BoltCarrier` 164.2 px(6.8 cm) | 손가락 구멍이 닫힌 자리에서 배출구 뒤끝까지 |
| M3A1 | 방아쇠 | `Trigger`, 축 898,301 | 모델의 방아쇠 핀 |
| M3A1 | 앞 고리 | 1478.3,318 | 앞 테두리 밑 |
| M1D | M1과 같음 | M1과 같음 | `GraphParts_M1Rifle.xml` |

**만든 방법:**
- 변형 총은 `<family>_traced.svg`(투영)와 직접 그린 부품을 `build_svg.py`가 합친다. 공용 함수는 `ArtSource/LegacyGraph/svg_compose.py`에 있다. 두 SMG는 캔버스와 보어 기준을 그대로 두어 장전 클립을 다시 만들지 않았다. M1A1은 탄창(+33 px)·장전 손잡이(+45 px)·손잡이(+20 px)만큼 손 좌표와 회전축을 옮겼다.
- M1D는 family를 `M1Rifle`로 두어 클립과 장전 동작을 M1과 함께 쓴다. `ArtSource/M1DVector/build_defs.py`가 M1 몸통 Def에 조준경(0.5)·볼받침(13.5)·소염기(17.5) 레이어를 더한다. **M1 몸통 Def를 고치면 이 스크립트를 다시 돌려야 한다.** 수치와 정밀 사격 모드(준비 120틱, 정확도 1.3배, 사거리 47.9)는 그대로다.
- M1 Hartwell Def에서 고친 것: 그래프 총성과 겹치던 `soundCast`·총구 화염 12 제거, 코드에 없는 `recoilControl`을 `recoilImpulse` 5.5·`muzzleRise` 4.8로 교체, 한국어 표기 `하트웰`을 `하츠웰`로 통일, 프레임 번역 추가.

**검사:**
- `check_art` 3정 실패 0, `selftest` 실패 0. `allowGaps`: 두 SMG의 방아쇠 끝, M1A1 탄창 어깨(모두 2~3 px 구석).
- 게임(`smgw3`): 네 정만 도는 임시 검사 32항목 통과. Def 오류, 텍스처 크기, 번역, 아이콘 정합, 장전 클립 연결, 폰의 실사격을 봤다.
- 전체 `ModularGraph` 검사는 이 작업과 무관한 오류(AR-15 탄약 항목 등)로 두 번째 항목에서 멈춘다.

**남은 것:**
- 사용자 검수. 장전 중 손과 탄창이 맞물리는 모습은 화면이 작아 확대해서 보지 못했다.
- M1과 M1D의 Def는 빈 클립 배출 C#(`ejectsClipOnEmpty`, 핑 소리, 남은 탄 그림, `ejectionStyle`)과 함께 커밋했다. 개인 장전 설정을 켰을 때만 남은 탄 수를 세어 클립을 배출한다. 8발·5발 표시, 마지막 발의 노리쇠 멈춤과 클립 배출을 게임에서 확인했다.

#### M3A1 채색·M1D 조준경 수정 (2026-12-22)

**사용자 지시:** M3A1은 Z깊이 명암만으로는 어울리지 않으니 원본과 대조해 고친다. M1D는 조준경의 단차를 세세하게 구분하고, 총열에 쓰던 원통 규칙을 조준경에 적용한다.

- **M3A1:** 깊이 명암을 쓰지 않는다. 둥글게 찍어 낸 강판이라 깊이로 나누면 등고선처럼 보인다. 윤곽은 모델 것을 쓰고, 색은 원본 그림(`HD_m3a1`)의 명암 순서를 따라 부품마다 한 색으로 칠했다. 밝은 순서는 몸통 > 탄창구 > 하부 하우징 > 총열·뒤 프레임 > 손잡이 > 탄창이다. 원본의 손잡이 안쪽 판, 탄창 윗띠, 노리쇠의 밝은 색을 되살렸다. 하부 하우징의 M3 크랭크 구멍은 막았다.
- **M1D 조준경:** 모델에서는 조준경이 한 물체(`custom_scope`)라 구간이 한 색으로 뭉쳤다. 지름에 따라 구간마다 단색을 주었다(굵을수록 밝다).

| 구간 | 지름(px) | 단계(`METAL`) |
|---|---|---|
| 접안부 | 92 | 5 |
| 눈받침 | 78(끝) | 3 |
| 마운트 고리 · 대물부 | 70 · 69 | 4 |
| 앞뒤 이음 고리 | 61 · 55 | 3 |
| 조절부 받침 · 줄어드는 목 | 51 · 55 | 2 |
| 경통 | 46 | 1 |

  조절 손잡이는 원통 규칙과 별개로 4단계다. 가는 선은 기존 화풍과 맞지 않아 쓰지 않는다(아래 2차 수정). 총열·가스 실린더는 M1과 같이 쓰는 그림이라 바꾸지 않았다.
- **도구:** `svg_compose.py`에 `flat`(깊이 단계를 한 색으로), `regions`(한 윤곽을 구간별로 칠하기), `box`를 더했다.

#### M3A1·M1D·M1 2차 수정 (2026-12-22)

**사용자 지적과 고친 것:**

| 총기 | 지적 | 고친 것 |
|---|---|---|
| M3A1 | 노리쇠 홈의 경사가 아니라 홈 전체가 칠해졌다 | 노리쇠를 홈이 없는 면(밝음)과 홈(어두움) 두 구간으로만 칠했다. 홈은 둥근 뒤끝에서 노리쇠 앞끝까지다 |
| M3A1 | 권총손잡이 미끄럼 방지 판이 앞으로 치우쳤다 | 12 px 뒤로 옮겨 좌우 여백을 맞췄다 |
| M3A1 | 개머리판 경첩의 색이 따로 논다 | 띠 하나만 있던 것을 원본처럼 윗판·띠·아랫판·핀 홈으로 된 한 부품으로 그렸다 |
| M1D | 조준경에 선이 많아 기존 화풍과 다르다 | 선을 모두 뺐다. 단차는 구간별 단색만으로 나눈다 |
| M1D | 접안부는 눈을 대기 쉽게 한쪽이 파여 있어야 한다 | 모델 윤곽대로 가까운 쪽 고무를 도려내고, 안쪽 먼 벽을 가장 어두운 단계로 칠했다 |
| M1D | 볼받침 반대쪽 면이 넘어와 보인다 | 반대쪽 면(`pad_front`)을 지웠다 |
| M1 공통 | 개머리판 덮개의 경첩이 나무 앞으로 나왔다 | `but_plate_swivel`을 개머리판 파츠로 옮겨 나무 아래에 그린다. 덮개 쪽 마디만 보인다 |
| M1 공통 | 핸드가드를 잇는 띠가 깊이 명암으로 나뉘었다 | `lower_barrel_band`·`lower_band_pin`·`stock_ferrule`·`front_handguard_ferrule`을 `flat_levels` 4로 한 색 처리했다 |

- **규칙:** 조준경 같은 원통 묶음의 단차는 색 단계로만 나누고 선을 긋지 않는다. 얇은 띠·고리도 깊이로 나누지 않고 한 색으로 칠한다.
- `wog_map.json`과 `m1rifle.svg`를 함께 고쳐, 다시 투영해도 같은 결과가 나오게 했다(다시 투영해 보지는 않았다). `SlingSwivels` 레이어의 위치와 크기가 바뀌어 `GraphParts_M1Rifle.xml`과 `GraphParts_M1D.xml`을 맞췄다.
- M1 아이콘은 옛 그림으로 만든 것이라 지금 그림으로 다시 만들었다.

#### M700 저격소총 추가 결과 (2026-12-22)

**사용자 지시:** 현대 시대별 총기 배치에서 부실한 부분을 채우는 방향으로 다음 총을 만든다. 냉전기와 현대에 볼트액션 저격소총이 하나도 없어, 1966년 채용된 해병대 M40을 골라 만들었다. 같은 날 사용자 지시로 이름을 M700으로 바꾸고, 조준경과 받침을 교체 부품으로 나눴다. 옛 그림이 없는 새 총이다.

**모델과 실물의 차이:** WOG `remington_700`은 민수형이다.

| 부분 | 모델 | 그린 총(1966년 M40 사양) | 처리 |
|---|---|---|---|
| 총열 | 22.8인치 | 24인치 | `stretches`로 총구 끝을 3.09 cm 앞으로. 사용자 지시로 약실 쪽 경사면까지는 `#313335`, 그 앞의 곧은 총열은 한 단계 밝은 `#3c3e41`로 나눴다 |
| 가늠자·가늠쇠 | 있음 | 없음 | 뺐다. 총열 윤곽의 나사 자국도 지웠다 |
| 조준경 받침 | 홈이 난 레일 두 조각, 위로 떠 있음 | 매끈한 한 덩어리 | 기본 받침은 매끈하게 다시 그렸다(배출구 위는 얇게, 뒤쪽에 좌우 조절 나사). 모델의 두 레일은 하나로 이어 교체 부품으로 만들고, 홈은 MIL-STD-1913 간격 15칸으로 다시 그렸다 |
| 조준경 | 현대식 수렵 조준경, 높은 조절탑 | 3-9×40, 청동빛이 도는 녹색 양극산화, 낮은 덮개 | 1966년 실물 사진의 비율로 다시 그렸다. 총열 중심에서 조준경 중심까지 4.0 cm. 낮고 둥근 강철 링 두 개 |
| 기관부 | 긴 기관부 | 짧은 기관부 | 모델 그대로 두었다(남은 차이) |

**움직이는 부품(2876×714 캔버스, 보어 y 249):**

| 부품 | 움직임 | 근거 |
|---|---|---|
| 노리쇠 | `BoltCarrier` 259.7 px(10.8 cm) | 닫힌 노리쇠 앞면에서 배출구 뒤끝까지 모델에서 잼(추정, 공개 수치 못 찾음) |
| 들린 노리쇠 | 90°, 공이 뭉치 0.85 cm 뒤로 | 노리쇠 뒤끝 홈 깊이(모델) |
| 방아쇠 | `Trigger`, 축 940.5,356 | 모델의 방아쇠 핀 |
| 멜빵 고리 | 뒤 251.7,605.3 · 앞 1784.1,342 | 모델의 고리 핀 |

- **부품:** 5종(기본 4종). 총몸·총열·총대는 한 부품, 고정 탄창, 매끈한 받침, 3-9×40 조준경, 피카티니 레일. 받침과 레일은 같은 칸(`top_rail`)을 쓰며, 레일로 바꾸면 기본 조준경이 빠지고 공용 광학 장비를 단다. 부품 정의는 `ArtSource/M700Vector/build_defs.py`가 쓴다(`legacy_anim.py defs`는 쓰지 않는다).
- **노리쇠 손잡이 색(사용자 지시, 2026-12-22):** 손잡이 대는 한 색, 둥근 끝만 다른 색.
- **게임 데이터:** `Defs/ColdWar/ModularGraph/GraphWeapons_M700.xml`. 7.62 mm M80, 5발, 한 발씩 장전. 연구는 `HelodSniperRifle`과 `HelodLowAutomaticRifle`이 모두 필요하다. 무기 태그는 `HD_ColdWarSniper`·`HD_ColdWarWeapon`이며, 이 태그로 무장하는 병과는 아직 없다.
- **개머리판 색(사용자 지시·확정, 2026-12-22):** 상하 두 단색으로 칠했다. 위 `#925e48`, 아래 `#683f2e`. 한 덩어리 나무라서 경계선을 뒤끝에서 앞총대 끝까지 이었다(지도 `trace.parts.g_m700_stock.paint`).
- **장전 동작:** 다섯 발을 한 클립에 담았다. 한 발씩 반복하는 `perRound` 클립은 처리 코드가 아직 커밋되지 않아 쓰지 않았다.
- **도구:** `stretches`, 상태 전용 `pieces`·`map`을 더했다. 손으로 다시 그린 물체는 두 벽 자동 분리에서 뺀다. `legacy_anim.py`는 옛 그림이 없는 총도 처리한다. `bore_y`(캔버스의 보어 높이 고정)와 부품의 `optional`(기본 조립에서 뺀 교체 부품)을 더했다.
- **검사:** `check_art` 실패 0, `selftest` 실패 0. HEAD에 이 변경만 얹은 복사본에서 빌드 경고 0·오류 0, M40·M1903A4만 추린 게임 검사 통과(정의 오류 없음, 텍스처, 번역, 아이콘 정합 1.000, 실제 사격). `ModularGraph` 전체 검사는 돌리지 않았고, 목록에 M40만 더했다(여기까지 M40 때 결과). M700으로 바꾸고 부품을 나눈 뒤에는 `check_art` 0, `selftest` 0, 기본 조립과 레일 교체, 레일에 공용 광학 장비 결합, XML·텍스처·번역 대조만 확인했다. 게임 실행은 하지 않았다.

#### MK22 MRAD 전환 결과 (2026-12-22)

**사용자 지시:** 현대 볼트액션 저격소총 MK22 MRAD를 M14·M1014 수준의 부품 교체식 총기로 새로 만든다. 옛 그림이 없는 새 총이다. 구경은 .300 노르마 매그넘으로 정했다(MK22의 세 구경 .308, .300 NM, .338 NM 가운데 하나).

**출처:** [제조사 MK22](https://barrett.net/products/firearms/mrad-mk22/) · [MRAD 설명서](https://defence.nioa.com.au/uploads/documents/MRAD-Manual-12925-REVB.pdf) · [Ronin's Grips](https://blog.roninsgrips.com/advanced-small-arms-systems-analysis-the-barrett-mk-22-precision-sniper-rifle-psr/)(노리쇠 60°) · [Leupold Mark 5HD](https://www.leupold.com/mark-5hd-5-25x56-m5c3-ffp-tmr-riflescope) · [American Rifleman .300 NM](https://www.americanrifleman.org/content/the-300-norma-magnum-history-performance/) · [.300 NM 치수](https://en.wikipedia.org/wiki/.300_Norma_Magnum)

**모델과 실물의 차이:** WOG `barrett_mrad`.

| 부분 | 모델 | MK22 | 처리 |
|---|---|---|---|
| 총열 | 22.3인치 | 26인치, 홈 총열 | 9.3 cm 늘이고 홈을 다시 그렸다. 전장 123.6 cm(공개값 122.9 cm) |
| 조준경 | 다른 제품 | 5-25x56, 35 mm 경통 | 손으로 다시 그렸다. 링은 레일 4번·14번 홈에 맞췄다 |
| 아래 레일 | 없음 | M-LOK 레일 토막 | 9칸짜리를 새로 그렸다 |
| 상부 레일 | 57칸 | 21.75인치(약 55칸) | 모델 그대로 두었다(남은 차이) |
| 양각대·소음기 | 없음 | 함께 지급 | 만들지 않았다(남은 차이) |

**움직이는 부품(3173×860 캔버스, 보어 y 370):**

| 부품 | 움직임 | 근거 |
|---|---|---|
| 노리쇠 | `BoltCarrier` 312.6 px(13.0 cm) | 공이 뭉치가 총몸 뒤에 닿는 거리(모델에서 잼, 공개 수치 못 찾음) |
| 들린 노리쇠 | 60°, 몸통과 손잡이 두 장(`liftedLayers`) | Ronin's Grips |
| 방아쇠 | `Trigger`, 축 955.8,494.3 | 모델의 방아쇠 핀 |
| 탄창 | 곧게 아래로 | MRAD 설명서 |

- **부품:** 12종. 24인치 총열은 26인치 그림에서 총열덮개에 가린 122 px를 뺀 것이다. 상부 레일 57칸과 아래 레일 9칸에 공용 광학 장비, 레이저, 앞손잡이가 맞는다.
- **맵 수정:** 권총손잡이 윤곽을 다시 땄다. 들린 노리쇠 상태에서 배경이 비치던 하부 총몸 핀 구멍을 메웠다. 안내통은 앞뒤로 움직이지 않으므로 들린 그림을 닫힌 그림 아래에 고정했다.
- **게임 데이터:** 사거리 49.9, 조준 2.3초, 장거리 명중 0.97, 무게 8.0 kg, 10발. 탄자 피해 21, 관통 0.38. 무기 태그 `HD_ModernSniper`.
- **도구 변경:** 없음.
- **허용한 틈:** M-LOK 구멍의 위아래 줄로 빛이 비치는 것은 실물과 같아 `allowGaps`에 적었다. 개머리판 구멍 가장자리의 8 px도 허용했다.
- **검사:** `check_art` 실패 0(위 허용 후), `selftest` 실패 0, `verify_graph` 떠 있는 부품 없음. HEAD에 이 총만 얹은 사본에서 빌드 경고 0·오류 0. MK22만 추린 게임 검사 `graph-mk22-1`, `-2`, `-4` 통과(정의 오류 없음, 텍스처, 번역, 아이콘 정합 1.000, 부품 5종 교체, 정착민 사격). `-3`은 다른 게임이 실행 중이라 시작하지 않았다. `ModularGraph` 전체 검사는 돌리지 않았다.

#### M107 대물 저격소총 추가 결과 (2026-12-22)

**사용자 지시:** 현대 시대에 12.7 mm 반자동 대물 저격소총 M107을 새 그래프 총기로 추가한다. 옛 그림이 없는 새 총이다.

**모델과 실물:** WOG `barrett_m107`은 M107A1이 아니라 M107이다(화살촉형 2실 제퇴기, 뒤 외다리, 강철 양각대).

| 부분 | 실물 | 처리 |
|---|---|---|
| 총열 | 쏠 때 약 25 mm 후퇴 | 엔진에 총열 후퇴 동작이 없어 고정으로 그렸다(근사) |
| 노리쇠 | 마지막 발 뒤에도 뒤에 멈추지 않음(교범) | 그대로. 빈 탄창 교체 뒤 오른손이 장전손잡이를 당긴다 |
| 조준경 | 4.5-14×50 | 모델 조준경을 레일 높이로 14.7 cm 내렸다 |
| 양각대 | 접고 펼침 | 항상 접힌 그림 |
| 총열 스프링, 왼쪽 운반손잡이 일부 | 있음 | 총몸 구멍으로 잡선이 비쳐 뺐다 |
| 노리쇠 뭉치 아래 레버 | 후퇴하면 접힘 | 총몸 아래로 나오는 부분을 잘랐다 |

**움직이는 부품(3668×966 캔버스, 보어 y 404, 24.05 px/cm):**

| 부품 | 움직임 | 근거 |
|---|---|---|
| 노리쇠 뭉치·장전손잡이 | `BoltCarrier` 457 px(19.0 cm) | 노리쇠 앞면이 다음 탄 뒤끝을 지나는 거리(추정, 공개 수치 못 찾음) |
| 방아쇠 | `Trigger`, 축 999.3,511.8 | 모델의 방아쇠 핀 |
| 탄창 | 앞 위 모서리 1478,452를 축으로 20° | 앞을 걸고 뒤를 올려 끼우는 구조 |

- **게임 데이터:** 부품 15개, 무게 12.9 kg(교범 28.5 lb). 기본탄 Mk 211(피해 30, 관통 0.48). 사거리 54.9, 조준 3.2초, 쿨다운 2.4초로 M700(44.9·1.8·2.5)과 MK22(49.9·2.3·2.8)보다 멀고 느리다. 교범이 금지한 SLAP탄은 뺐다. 무기 태그 `HD_ModernAntiMateriel`.
- **장전 동작:** 전술·빈 탄창 교체, 약실 확인, 총구 내려 쉬기. `build_anims.py`가 탄창 위치에서 왼손 위치를 계산한다. 탄창 입구의 탄은 그리지 않는다(손에 드는 12.7 mm 탄약 아이템이 없음).
- **도구:** `ArtSource/M107Vector/`의 `finish_art.py`, `build_defs.py`, `build_anims.py`, `make_rounds127.py`.
- **검사:** `check_art` 실패 0, `selftest` 실패 0, `verify_graph` 부품 15개 연결 이상 없음(EXPS3·Vudu·G33도 맞는다). HEAD에 이 변경만 얹은 복사본에서 빌드 경고 0·오류 0, M107만 추린 게임 검사 통과(정의 오류 없음, 텍스처, 번역, 아이콘 정합 1.000, 실제 사격과 노리쇠 후퇴). 장전 클립은 미리보기로 재생해 확대 확인했고, 실제 재장전과 `ModularGraph` 전체 검사는 돌리지 않았다.

**출처:** TM 9-1005-239-10 (https://archive.org/download/MManuals/UsArmyTm9-1005-239-10LrsrM107SniperRifle2004.pdf), https://en.wikipedia.org/wiki/Barrett_M82 , https://sadefensejournal.com/?p=851 , https://www.gunsandammo.com/editorial/barrett-m107a1-50-bmg/247941 , https://barrett.net/2011/01/12/announcing-the-new-m107a1

#### MK22·M107 연결과 합동 검사 결과 (2026-12-22)

**사용자 지시:** MRAD와 M107을 세션 두 개에서 동시에 만든다. 공용 파일은 겹치지 않게 시작한 세션에서 연결했다.

- **제작법·연구:** `HD_Make_Gun_MK22_Weapon`, `HD_Make_Gun_M107_Weapon`. 둘 다 `HelodSniperRifle`과 `HelodHighAutomaticRifle`이 필요하고, 5-25배 조준경이 기본인 MK22는 `HelodAdvancedWeaponOptics`도 필요하다. `HelodHighAutomaticRifle` 설명에 두 총을 적었다.
- **재장전 값:** 각 총 ThingDef 안에 `PersonalMagazineExtension`을 넣었다. 용량은 장착한 탄창 부품에서 온다.
- **격발 값 수정:** 프레임의 `<cartridge>`는 에너지를 1806 J로 나누고 속도를 20인치 총열로 환산한 값이어야 한다(`GunCartridgeDef.ToGraph`). MK22 904 → 862 m/s·3.44 → 3.37, M107 8.9 → 8.77, M700 853 → 839 m/s·1.96 → 1.92로 고쳤다.
- **게임 검사:** HEAD에 이 변경만 얹은 복사본에서 세 총(MK22, M107, M700)의 정의, 텍스처, 번역, 아이콘, 제작법, 실제 사격, 실제 재장전을 확인했다. 재장전은 4발 쏜 뒤와 다 쏜 뒤 모두 끝까지 찼다: MK22 216틱, M107 270틱, M700 240·300틱.
- **`ModularGraph` 전체 검사:** 통과 1174, 실패 4. 실패는 이 총들과 무관하다. HEAD의 M1911·9 mm·5.56 mm 정의가 아직 커밋되지 않은 C# 값을 찾는 것, M1014 탄창에 탄 위치가 없는 것, M1911과 SAA가 그래프 총기로 바뀐 뒤에도 총성 검사가 옛 방식으로 보는 것이다.
- **한 번 갈린 항목:** 조준경 단 M16A2의 사거리 배율이 전체 검사 세 번 중 한 번 1.15가 아니라 1.00으로 나왔다. 원인은 찾지 않았다.
- **검사 코드:** M1·M1D 전환 때 빠뜨린 목록을 채우고 M60E3을 개조 불가 목록에서 뺐다. 손으로 조작하는 개조형 총을 받아들이고, 실패한 정의 이름을 메시지에 적는다.

#### MK22 MRAD 구경 교체 추가 결과 (2026-12-22)

**사용자 지시:** 다른 두 구경도 모델이 있는지 확인하고 만든다. 검수는 총을 모두 추가한 뒤 한다.

**모델 확인:** WOG에는 MRAD가 `barrett_mrad` 하나뿐이고 구경별 부품이 없다. `custom_bullets`와 `top_bullets`는 점 세 개짜리 빈 자리 표시고, `custom_case1`·`custom_case2`는 원래 탄피와 같은 크기의 탄피와 탄이다. 모델의 탄피는 길이 70.1 mm, 지름 15.1 mm로 .338 라푸아 매그넘(69.2 mm)에 가깝다.

**만든 방법:**

| 부품 | 근거 | 처리 |
|---|---|---|
| .338 NM 총열 | 27인치, 9.4인치 1회전 | 26인치 총열과 같은 윤곽을 2.54 cm 늘여 다시 그렸다 |
| 7.62 총열 | 20인치, 8인치 1회전 | 같은 윤곽을 15.24 cm 줄여 다시 그렸다 |
| 7.62 노리쇠 | 노리쇠 머리가 다르다 | 다른 부분은 총몸 속이라 같은 그림을 쓴다 |
| 7.62 탄창 | 노르마용과 다른 제품, 같은 하부 총몸 | 겉모양 자료를 못 구해 같은 그림을 쓴다(추정). 속의 탄 간격만 다르다 |
| 노르마 공용 | 두 탄 모두 밑면 14.93 mm, 탄창은 공용 제품 | 노리쇠 공용은 밑면 치수로 판단했다(제조사 문구는 못 찾음) |

- **탄약:** .338 NM 19.44 g, 24인치에서 823 m/s. 피해 23, 관통 0.41(.300 NM 21/0.38, 12.7 mm M8 28/0.42). 목 길이 8.6 mm와 어깨 각 22°는 추정이다. 7.62는 M14의 탄 가운데 M198, M948, M959를 뺀 여덟 종이다.
- **검사:** `check_art` 실패 0(제퇴기 구멍은 `allowHoles`), `selftest` 실패 0, 총열·노리쇠·탄창 16가지 조합을 `verify_graph`의 조립 계산과 코드의 구경 규칙으로 대조해 짝이 맞는 4가지만 발사. 기존 MK22 그림은 바뀌지 않았다. 게임 검사는 돌리지 않았다.
- **출처:** [제조사 MK22](https://barrett.net/products/firearms/mrad-mk22/) · [.338 NM](https://en.wikipedia.org/wiki/.338_Norma_Magnum) · [.308용 탄창과 하부 총몸](https://www.gunsamerica.com/digest/barrett-mrad-308-win-review/) · [노르마 공용 탄창](https://www.opticsplanet.com/barrett-mrad-338-308-norma-mag-magazine-10rd-black.html)

#### WinM1873 결과 (2026-12-22)
- WOG 모델은 소총형(앞덮개 캡, 15발)이지만 탄 크기는 .357/.38급이고 보이는 총열은 21.75 in였다. 총열·탄창관·캡·가늠쇠를 5.73 cm 앞으로 옮겨 24 in로 맞추고 개머리판을 5 cm 줄였다. 전체 길이 113.1 cm(실총 약 109-110 cm).
- 먼지덮개는 뒤로 열린 상태로 고정했다. 토글 링크와 황동 캐리어는 프레임에 가려 그리지 않았다. 장전구 덮개는 움직이지 않는다.
- 재장전은 닫힌 상태에서 옆 장전구로 한 발씩 넣는다. 이 절차는 설명서 요약으로만 확인했다. 빈 총의 레버 조작은 없다.
- 탄속은 자료마다 1,245 ft/s와 1,300-1,325 ft/s로 갈리며 1,245를 썼다.
- 출처: https://en.wikipedia.org/wiki/.44-40_Winchester , https://en.wikipedia.org/wiki/Winchester_rifle , https://www.winchesterguns.com/support/owners-manuals/model-1873.html , https://www.americanrifleman.org/content/the-winchester-1873-winning-the-west-for-150-years

#### M1874 버팔로 소총 추가 결과 (2026-12-22)

**사용자 지시:** 서부 시대에 떨어지는 노리쇠식 단발 소총 M1874를 새 그래프 총기로 추가한다.

**모델과 실물:** WOG `sharps_1874`는 30인치 팔각 총열, 이중 방아쇠, 접이식 가늠자, 강철 덮개판을 갖춘 사냥용이다.

| 부분 | 실물·모델 | 처리 |
|---|---|---|
| 탄 | 모델의 탄은 치수가 .50-70에 가깝다 | .45-70 흑색화약탄 재사용. 1874는 .45-70으로도 팔렸고 두 탄의 에너지가 비슷하다 |
| 공이치기 | 반안전, 완전 젖힘 | 젖힌 각도 37°는 추정. 발사 뒤 장전 클립이 시작될 때까지 젖힌 채로 보인다 |
| 추출기, 연결 링크, 개머리판 나사 | 있음 | 튀어나오거나 가려져서 뺐다 |
| 총몸 옆판, 레버, 총열, 나무 | 곡면 | 단색 면 몇 단계로 다시 그렸다 |

**움직이는 부품(3091×614 캔버스, 보어 y 131, 24.05 px/cm):**

| 부품 | 움직임 | 근거 |
|---|---|---|
| 레버 | `Lever` −95°, 축 1170.8,219.7 | 모델의 레버 핀. 각도는 노리쇠가 탄 테두리를 비키는 데 필요한 값 |
| 노리쇠 뭉치 | 아래로 63.8 px(2.65 cm), `magazine` 자리를 클립이 움직임 | 모델 링크 치수로 계산 |
| 공이치기 | `BoltHandle` 51°, 축 1021.6,177.5 | 모델의 공이치기 나사. `Hammer` 동작은 늘 90°라 쓰지 않았다 |

- **게임 데이터:** 무게 5.0 kg, 사거리 38.9, 조준 2.0초, 쿨다운 3.4초, 정확도 .42/.66/.84/.84 (SprMThreeHigh는 4.2 kg, 34.9, 1.5초, 3.0초).
- **장전 동작:** 반안전 → 레버 내림(탄피 배출) → 약실에 탄 → 레버 올림 → 완전 젖힘. Cycle 클립은 없다.
- **층 순서:** 총열을 총몸 안벽과 다른 겹으로 나눴다. 합치면 넣는 탄이 총열 앞에 그려진다.
- **도구:** `ArtSource/M1874Vector/`의 `prep_model.py`, `build_defs.py`, `build_anims.py`.
- **검사:** `check_art` 실패 0, `selftest` 실패 0, XML 정상. 실제 클립 값을 읽은 미리보기 9장을 확대해 확인했다(손과 탄피가 날아가는 모습은 미리보기에 없다). 게임 검사는 돌리지 않았다.
- **출처(검색 결과 요약만 확인, 본문은 열지 않음):** [모델 개요](https://en.wikipedia.com/wiki/Sharps_Rifle) · [경매품](https://www.rockislandauction.com/detail/4098/1050/sharps-bridgeport-model-1874-sporting-buffalo-rifle) · [복제품 설명서](https://www.manualsdir.com/manuals/715112/uberti-1874-sharps-rifle.html?page=13) · [복제품 무게](https://athlonoutdoors.com/article/the-emf-hartford-model-1874-sharps-rifle/) · [.50-70](https://www.wikipedia.org/wiki/50-70)

#### M1941 소총 추가 결과 (2026-12-22)

**사용자 지시:** 대전기 반자동 소총 M1941을 새 그래프 총기로 추가한다.

| 부분 | 실물·모델 | 처리 |
|---|---|---|
| 크기 | 모델이 약 7% 작다 | 1.0787배로 키워 총열을 22인치에 맞췄다. 전체 길이 115.35 cm(공개 수치 116.5 cm) |
| 총열 | 발사 때 짧게 후퇴 | 움직일 수 없어 고정으로 그렸다 |
| 작동 방식 | 반동 이용식 | 빈 탄창에서 노리쇠를 열어 두는 기능이 가스식에만 있어 `gasSystem`으로 설정했다 |
| 삽탄띠 | 총 옆에서 대고 탄만 밀어 넣은 뒤 버린다 | 화면 위에서 들어와 탄과 함께 탄창 뒤로 사라진다 |
| 탄창 속 탄, 노리쇠 안쪽 연결대 | 있음 | 그리지 않았다. 연결대는 개머리판 위로 튀어나온다 |
| 탄창 갈비와 아래쪽 물결 | 굴곡 | 단순한 면으로 다시 그렸다 |

**움직이는 부품(2974×532 캔버스, 보어 y 128, 24.05 px/cm):**

| 부품 | 움직임 | 근거 |
|---|---|---|
| 노리쇠와 손잡이 | 뒤로 343.9 px(14.3 cm) | 모델의 손잡이 홈 길이. 공개 수치는 찾지 못했다 |
| 장전구 덮개 | 아래로 56 px, `magazine` 자리를 클립이 움직임 | 탄창 몸통 뒤로 들어간다 |
| 방아쇠, 멜빵 고리 | 회전 | 모델의 축 |

- **게임 데이터:** 무게 4.31 kg, 10발, 사거리 34.9, 조준 1.05초, 쿨다운 1.45초, 정확도 .55/.72/.84/.75 (M1은 조준 1.0초, 쿨다운 1.4초).
- **장전 동작:** 탄이 남으면 삽탄띠 1개(2.1초), 비면 2개를 넣고 손잡이를 당겼다 놓는다(4.1초).
- **층 순서:** 삽탄띠는 총몸(8)과 노리쇠 손잡이(9) 사이 8.5층에 그린다.
- **도구:** `ArtSource/M1941Vector/`의 `build_spec.py` → `legacy_anim.py art M1941` → `build_defs.py`. `art`가 삽탄띠 그림을 지우므로 `build_defs.py`를 꼭 뒤에 돌린다.
- **검사:** `check_art` 실패 0, `selftest` 실패 0, XML 정상. 닫힌·열린 노리쇠와 장전 장면 4장을 확대해 확인했다(손과 총 흔들림은 빠짐). 게임 검사는 돌리지 않았다.
- **출처:** [위키백과](https://en.wikipedia.org/wiki/M1941_Johnson_rifle) · [Modern Firearms](https://modernfirearms.net/en/military-rifles/self-loading-rifles/u-s-a-self-loading-rifles/m1941-johnson-eng/) · [Small Arms Review](https://smallarmsreview.com/?p=24021) · [식별 자료](https://johnsonautomatics.com/identification.htm)

#### 오토-5 산탄총 결과 (2026-12-22)
- WOG browning_a5 모델에서 추출. 전장 120.8 cm, 갈비 없는 26.9인치 총열, 노리쇠 이동 8.3 cm, 약 24.05 px/cm.
- 노리쇠와 장전 손잡이가 움직이고 마지막 발 뒤에 열린 채 멈춘다. 빈 총은 첫 탄이 약실로, 나머지는 관형 탄창으로 간다. 용량은 M1897과 같이 약실을 빼고 4발.
- 실총과의 차이: 엔진에 총열 후퇴 동작이 없어 장반동 총열을 고정했다. 탄창 차단 레버는 총 왼쪽에 있어 보이지 않는다. 첫 탄이 저절로 약실에 들어가는 방식은 1950년대부터의 공장 사양이라 초기형에는 없다. 탄 올림판은 별도로 움직이지 않는다. 기관부 뒤로 튀어나오던 연결 링크는 그리지 않았다.
- 틈 예외: 방아쇠 뒤와 방아쇠울 사이의 실제 빈 공간(`allowGaps`).
- 출처: https://www.browning.com/support/owners-manuals/auto-5-magnum.html , https://en.wikipedia.org/wiki/Browning_Auto-5 , https://www.americanrifleman.org/content/browning-auto-5-the-first-successful-semi-auto-shotgun

#### M870 산탄총 전환 결과 (2026-12-22)

**지시:** 냉전기 군용 펌프액션 산탄총을 부품 교체식 그래프 총기로 새로 만든다.

**출처:** [Wikipedia](https://en.wikipedia.org/wiki/Remington_Model_870)(Mark 1, 7발 관, 21인치 총열) · [American Rifleman 분해도](https://www.americanrifleman.org/content/exploded-view-remington-model-870-shotgun) · [US2645873](https://patents.google.com/patent/US2645873)(폐쇄 블록, 작동 막대 멈치) · [weaponsystems.net](https://old.weaponsystems.net/weaponsystem/AA03%20-%20M870.html)(제원)

**모델과 실물의 차이:** WOG `remington870`.

| 부분 | 모델 | 처리 |
|---|---|---|
| 개머리판 | 합성수지, 완전 권총손잡이형 | 교체 부품으로 돌리고 기본 호두나무 개머리판은 손으로 그렸다 |
| 전체 길이 | 105.9 cm | 실물 20인치형 103.6 cm. 모델을 따랐다(남은 차이) |
| 탄창관 | 연장관이 달린 상태 | 연장관을 떼고 마개를 그려 4발 관을 기본으로 했다 |
| 전방 손잡이 홈 | 촘촘한 홈 | 어두운 판 하나로 단순화 |
| 21인치 총열 | 없음 | 20인치 총열을 1인치 늘리고 소총식 조준기를 그렸다 |
| 레일 | 홈 간격 2.3 cm | MIL-STD-1913 간격 15칸으로 다시 그렸다 |
| 송탄판 | 정지 | 내려온 자세로 고정(남은 차이) |

노리쇠 이동 거리, 표면 처리, 총몸 가공은 공개 수치를 읽은 곳이 없어 모델에서 재거나 일반적인 모습으로 그렸다.

**움직이는 부품(2876×708 캔버스, 보어 y 151):** 노리쇠, 작동 막대, 손잡이가 `BoltCarrier` 204.4 px(8.5 cm)를 함께 움직인다. 공이치기와 방아쇠는 핀을 축으로 돈다.

- **부품:** 13종(기본 7종). 총열 2, 손잡이 2, 탄창관 2, 개머리판 2, 레일, 문 파괴용 총구.
- **클립:** 펌프 1, 장전 4(4발·7발 × 일반·빈 총), 저자세 1. 일반 장전은 발마다 길이가 같고, 빈 총은 마지막에 한 번 펌프한다.
- **게임 데이터:** 사거리 18.9, 조준 0.75, 재사용 1.8, 산포 0.78, 무게 3.6 kg. M1897과 M1014 사이. M500보다 무겁고 안정적이며 장탄이 적다.
- **검사:** `check_art` 0(실제로 뚫린 틈 3쌍과 1곳은 허용 항목에 이유를 적었다), `selftest` 0, `verify_graph`(냉전 폴더를 함께 읽는 임시 래퍼) 기본 조립과 교체 통과, 레일에 공용 광학장비 결합 확인, XML·HEAD 필드·텍스처 대조 통과. 게임 실행은 하지 않았다.
- **도구 변경:** 없음.

#### M500 산탄총 전환 결과 (2026-12-22)

**지시:** 냉전기 군용 펌프액션 산탄총을 부품 교체식 그래프 총기로 새로 만든다.

**출처:** [American Rifleman, 역사와 분해](https://www.americanrifleman.org/content/the-mossberg-model-500-history-disassembly)(노리쇠 잠금, 안전장치) · [Wikipedia](https://en.wikipedia.org/wiki/Mossberg_500)(총열과 탄창 조합, MILS) · [Pew Pew Tactical](https://www.pewpewtactical.com/remington-870-vs-mossberg-500/)(올라가 있는 송탄판) · [American Special Ops](https://www.americanspecialops.com/special-ops-weapons/m500-shotgun.php)(무게 7.0 lb, 검색 요약으로만 확인)

**모델과 실물의 차이:** WOG `mossberg_500`.

| 부분 | 모델 | 처리 |
|---|---|---|
| 총열 | 약 18.9인치, 고리형 가늠쇠 | 20인치로 늘리고 구슬 가늠쇠를 그렸다. 18.5인치와 고리형 가늠쇠 총열은 교체 부품 |
| 탄창관 | 5발 | 7발 관은 9.9 cm 늘였다. 5발 관은 모델 그대로 |
| 총열 고정 고리 | 총열에 달림 | 탄창관 그림에 넣었다. 실물은 총열마다 고리 위치가 정해져 20인치 총열에 5발 관을 섞어 쓸 수 없다(남은 차이) |
| 작동봉과 총열 사이 | 1.6 mm 틈 | 밝은 줄로 보여 작동봉을 위로 2 mm 넓혀 메웠다 |
| 송탄판 | 노리쇠를 다 당기면 내려간다 | 올라간 자세로 고정(남은 차이) |
| 작은 부품 | 멜빵 고리, 예비탄 꽂이, 총열 구멍, 라이터 | 뺐다 |
| 레일 | 모델 간격 | 공용 간격 24.05 px로 12칸을 다시 그렸다 |

**움직이는 부품(2620×860 캔버스, 보어 y 370):** 노리쇠, 작동봉, 전방 손잡이가 `BoltCarrier` 190 px(7.9 cm)를 함께 움직인다. 공개 수치를 찾지 못해 모델에서 손잡이가 기관부에 닿는 거리를 쟀다. 방아쇠는 핀을 축으로 돈다.

- **부품:** 17종(기본 7종). 7발 관은 20인치 총열에만 맞는다.
- **클립:** 펌프 1, 장전 4(7발·5발 × 일반·빈 총), 약실 확인 1. 장전 클립은 발수만큼 같은 길이로 나눴고, 빈 총은 마지막에 한 번 펌프한다.
- **게임 데이터:** 사거리 18.9, 조준 0.75, 재사용 1.9, 산포 0.78, 무게 3.24 kg. M1897과 M1014 사이.
- **검사:** `check_art` 0, `selftest` 0, `verify_graph`(냉전 폴더를 함께 읽는 임시 래퍼) 기본 조립과 교체 통과, XML과 번역 키 대조 통과. 게임 실행은 하지 않았다.
- **도구 변경:** 없음.

#### 새 총 여섯 정과 MK22 구경 연결·합동 검사 결과 (2026-12-22)

**사용자 지시:** M1873, 샤프스, M1941, 오토-5, M870, 모스버그 500과 MRAD의 다른 두 구경을 만든다. 그림 검수는 모두 추가한 뒤 총마다 따로 한다.

- **제작법·연구:** 여섯 총의 `HD_Make_Gun_*_Weapon`을 넣었다. M1873 `HelodLeverAction`, M1874 `HelodBreechLoadingGun`, M1941 `HelodBasicModernRifle`, 오토-5 `HelodSmokeLessGunpowder`와 `HelodSamiAutomaticPistol`, M870·M500 `HelodLowAutomaticRifle`. 마지막 연구의 설명에 두 산탄총을 적었다.
- **설비 수정:** M1874는 선삭 2·밀링 1을 요구했지만 그 공작기계는 이 총의 연구보다 뒤에 나온다. 다른 초기 후장식 총처럼 선삭 1로 낮췄다.
- **격발 값 수정:** M500은 28인치 총열의 속도를 환산하지 않고 적었다. 404 → 380 m/s, 1.45 → 1.42로 고쳐 M870·오토-5와 맞췄다. M1874에는 `blackPowder`를 넣었다.
- **합동 게임 검사:** HEAD에 이 변경만 얹은 복사본에서 통과 116, 실패 0. 여섯 총과 MK22의 정의, 텍스처, 번역, 아이콘, 제작법, 실제 사격, 실제 재장전을 확인했다. 다 쏜 뒤 재장전은 M1873 480틱, M1874 180, M1941 192, 오토-5 300, M870 312, M500 448, MK22 216.
- **부품 교체:** M870 6종과 M500 10종이 모두 달리고 발사할 수 있다. M500의 18.5인치 총열은 5발 관이, 고리형 가늠자는 레일이 먼저 있어야 한다.
- **MK22 구경:** 총열·노리쇠·탄창 16가지 조합 가운데 짝이 맞는 4가지만 발사할 수 있다. .338과 7.62 mm는 실제로 쏘아 맞는 탄자가 나가는 것까지 확인했다.
- **화면:** 옆으로 조준한 자세에서 재장전과 작동 클립을 단계별로 보았다. 카메라 거리 때문에 손가락 위치처럼 작은 부분은 판단하지 못했다.
- **`ModularGraph` 전체 검사:** 통과 1313, 실패 4. 실패는 MK22·M107 연결 때와 같은 네 건이며 이 총들과 무관하다.
- **남은 것:** M870·M500의 탄약별 `casingTexPath`는 M1014와 같이 아직 커밋되지 않은 C# 필드라서, 지금은 불러올 때 XML 오류가 기록되고 프레임의 탄피가 나온다. 상인 목록과 새 무기 태그를 쓰는 병과는 연결하지 않았다.

#### M107·MK22 권총손잡이를 AR-15 손잡이로 교체한 결과 (2026-12-23)

- **결정:** 사용자 요청으로 두 총의 전용 손잡이(`HDG_M107_PistolGrip`, `HDG_MK22_PistolGrip`)를 지우고 AR-15 부품을 함께 쓴다. 기본은 M107이 A2(`HDG_AR15_Grip_A2`), MK22가 새로 그린 MOE(`HDG_AR15_Grip_MOE`)다.
- **결합:** 두 하부 총몸에 `ar15_grip_mount` 소켓을 두었다. 손잡이 윗변은 총몸 바닥에, 앞변은 방아쇠울에 닿는다. AR-15 손잡이 다섯 종은 모두 `shared`이고, 두 총의 하부 총몸 위에 그려지도록 층을 7에서 15.5로 올렸다.
- **MOE 그림:** `ArtSource/AR15Vector/make_grip_moe.py`가 그린다. 몸통 윤곽은 MK22 모델에서 딴 손잡이 그대로이고, 뒤쪽 꼬리·오돌토돌한 옆판·앞뒤 가로 홈·이름판·바닥 마개는 제품 사진을 보고 더했다. 무게 0.08 kg은 판매처 표기 2.8 oz다.
- **수치:** 총 무게는 M107 12.85 kg, MK22 7.84 kg. 오른손 위치는 게임이 손잡이 그림에서 계산하는 점에 맞춰 M107 855,624, MK22 785.5,566.3으로 옮겼다.
- **생성기 정리:** AR-15의 9 mm 총구 부품 네 개는 `shared`가 생성된 XML에만 있어 `build_defs.py`를 돌리면 사라졌다. 스크립트에 넣었다.
- **검사:** `check_art` 실패 0(M107의 방아쇠 뭉치와 손잡이 심 사이 3픽셀 틈은 손잡이가 덮으므로 `allowGaps`에 넣음), `selftest` 실패 0. 두 총만 추린 게임 검사는 통과 38, 실패 0: 두 총과 M4A1에 손잡이 다섯 종이 모두 달리고 발사할 수 있으며, 실제 사격과 빈 탄창 재장전도 된다. `ModularGraph` 전체 검사는 통과 1317, 실패 4이고 실패는 앞 검사와 같은 네 건이다.

**출처:** https://www.opticsplanet.com/v/mag415-blk-magpul-moe-ar-grip-black-mpimag415blk.html

#### 비모딩 총기 고정 부품 병합 결과 (2026-12-23)

- **결정:** 사용자 요청으로 모딩하지 않는 WoG 총기의 움직이지 않는 부품을 합치고, 어느 자세에서도 보이지 않는 부품(탄창 용수철, 송탄판, 반대쪽 면 등)을 지웠다. 합치기 전 M1A1·M2 카빈의 분리 부품은 `ArtSource/CarbineParts_Backup/`에 되돌리는 방법과 함께 두었다.
- **방식:** 움직이는 부품(노리쇠·손잡이·레버·공이치기·방아쇠·멜빵 고리·탄창·약실의 탄·손에 든 탄)이 지나가는 자리를 모두 계산해, 그 앞뒤로 나눌 수 있는 가장 적은 수의 그림에 고정 부품을 모은다. 대부분 노리쇠 뒤 그림과 앞 그림 두 장이다. M1941과 두 카빈은 움직이는 부품이 고정 부품 사이를 지나가서 세 장이다.
- **고정 탄창:** 탄창 Def에는 그림이 하나 있어야 하므로, 고정 탄창 총은 뒤 그림을 탄창 Def가 가진다.

| 총 | 그림 층 (전 → 후) | 총 | 그림 층 (전 → 후) |
|---|---|---|---|
| M1 하츠웰 | 23 → 11 | M1D 하츠웰 | 26 → 11 |
| M1897 | 11 → 8 | WinMNinetyFive | 13 → 10 |
| M1903 (SprMThree) | 11 → 9 | M1903A4 | 11 → 9 |
| M1903Pedersen | 7 → 7 (안 보이는 도형만 삭제) | M1918A2HAR | 11 → 8 |
| M1A1Carbine | 9 → 7 | M2Carbine | 9 → 7 |
| M1941 | 12 → 9 | M1874 | 8 → 6 |
| Henry | 8 → 6 | WinM1873 | 9 → 6 |
| Auto5 | 7 → 5 | M1A1SMG·M3A1SMG | 이미 두 장이라 그대로 |

- **도구:** `ArtSource/LegacyGraph/merge_fixed.py`를 더했다. 순서는 `merge_fixed.py <Family>` → `legacy_anim.py art <Family>` → `merge_fixed.py <Family> --defs`다. M1941·Auto5·M1A1Carbine은 `--edge 100`으로 돌렸다. `legacy_anim.py`는 `anim_spec.json`의 `layers`(그리는 순서), `shape_order`, `front_boxes`, `body_draw_kra`를 읽는다. M1941 `build_spec.py`, Henry `make_henry.py`, WinM1873 `finish_art.py`, `wog_auto.py anim-spec`은 분리된 부품으로 되돌리므로, 그 뒤에 이 순서를 다시 돌린다.
- **M1·M1D:** 분리된 그림을 `ArtSource/M1RifleVector/parts`, `ArtSource/M1DVector/parts`로 옮기고 `merge_body.py`와 M1D `build_defs.py`가 합친다.
- **M1903 두 총:** 노리쇠가 총몸 앞쪽 벽 뒤로 지나가는 모습을 앞 그림 한 장(`front_boxes`)으로 만든다.
- **검사:** 합친 총 모두 `check_art` 실패 0, `selftest` 실패 0. 노리쇠·레버·멜빵 고리·탄창을 움직인 여러 자세를 합치기 전 그림과 겹쳐 비교했고, 외곽선 가장자리 픽셀과 WinMNinetyFive 2픽셀, M1941 8픽셀 말고는 같다. 열다섯 총만 추린 게임 검사에서 정의·그림 정렬·사격·재장전이 통과했다(`merge1`, `merge2`, `merge3`). 남은 실패 하나(`M1Rifle has a recipe`)는 검사가 만든 제작법 이름이 실제 이름(`M1Garand`)과 달라서 난 것이다.
- **전체 검사:** `ModularGraph` 전체는 통과 1263, 실패 4(`fullmerge3`)이고 실패는 앞 검사와 같은 네 건이다. 통과 수가 1317에서 줄어든 것은 지운 텍스처의 읽기 검사 54건이다. 앞선 `fullmerge2`에서는 M16A2 조준 사격 검사가 한 번 실패했다가 같은 파일로 다시 돌리자 통과했다.
- **주의한 점:** `legacy_anim.py art`가 폴더의 그림을 모두 지우고 다시 만들면서 `build_defs.py`가 그린 M1941 클립 그림까지 지웠다. 되살리고, `_Clip_` 그림은 남기도록 고쳤다.

#### 비모딩 총기 부품별 도형 합치기 결과 (2026-12-23)

- **결정:** 같은 날 먼저 한 픽셀 단위 자르기는 부품이 조각나 알아볼 수 없어서, 사용자 요청으로 걷어냈다. 대신 도형마다 WoG 모델의 어느 물체였는지(`anim_spec.json`의 `auto.shapes`)를 확인해 실제 부품 단위로 합쳤다.

| 총 | 그림 (전 → 후) | 넓이 Mpx (전 → 후) | 합친 구성 (뒤에서 앞으로) |
|---|---|---|---|
| M1A1Carbine | 7 → 5 | 1.36 → 0.98 | 탄창, 방아쇠, 총몸·총열·가늠쇠, 노리쇠·작동 슬라이드, 총대·덮개·가늠자·방아쇠 뭉치 |
| M2Carbine | 7 → 5 | 1.88 → 1.06 | M1A1Carbine과 같음 |
| M1897 | 8 → 6 | 1.63 → 1.14 | 총열·방열판·탄창관, 공이치기, 노리쇠·펌프·앞총대, 방아쇠, 총몸·총대, 멜빵 고리 |
| M1918A2HAR | 8 → 7 | 2.41 → 2.38 | 노리쇠와 작동봉·장전손잡이를 한 장으로 |
| WinMNinetyFive | 10 → 9 | 1.51 → 1.39 | 레버 안쪽 면과 바깥 면을 한 장으로 |

- **카빈의 중간·위 그림:** 갈라져 있던 까닭은 총몸 옆면(z 1.1~1.9 도형)이 노리쇠 앞, 작동 슬라이드 뒤에 있어서였다. 노리쇠를 총몸 레일 위와 홈에 보이는 두 띠만 남기고(`cuts`), 총몸 전체를 뒤 그림으로 보냈다. 노리쇠가 밑으로 들어가는 총몸 뒤쪽만 앞 그림에 한 번 더 그린다(`front_boxes`). 전과 다른 곳은 쉬는 자세의 33~34픽셀이다.
- **M1918A2 HAR 차개:** 차개·고정 핀·용수철은 방아쇠 뭉치에 고정된 부품인데 노리쇠와 함께 움직여, 노리쇠를 당기면 방아쇠울로 튀어나왔다. 가려지는 부품이라 뺐다. 관 안의 가스 피스톤도 뺐다.
- **그대로 둔 총:** M1·M1D의 노리쇠와 장전손잡이는 그 사이에 총몸이 있어, 한 장으로 하면 끝까지 당긴 자세에서 노리쇠 976픽셀이 총몸 위로 드러난다. M1941은 손에 든 클립이 총몸 앞, 총대 뒤를 지나가서 고정 그림을 더 합치지 못한다. 나머지 총은 자르기 전 그림으로 되돌렸다.
- **도구:** `legacy_anim.py`가 `anim_spec.json`의 `cuts`(`[{shapes, boxes}]`)를 읽는다. 적힌 도형은 상자 안만 그린다. 다섯 총의 `anim_spec.json`은 손으로 묶은 것이므로 `merge_fixed.py <Family>`를 `--defs` 없이 다시 돌리지 않는다.
- **검사:** 바꾼 다섯 총과 M1·M1D의 `check_art` 실패 0, `selftest` 실패 0. 노리쇠·레버·멜빵 고리·탄창을 움직인 자세를 전 그림과 겹쳐 비교해 카빈과 차개 말고는 가장자리 픽셀만 달랐다.
- **게임 검사:** 17정만 추린 검사(`obj1`, `obj2`)와 그 뒤 고친 세 총의 검사(`obj3`)에서 정의·그림 정렬·사격·재장전이 통과했다. 실패 셋(`M1Rifle`, `M1A1SMG`, `M3A1SMG` has a recipe)은 검사가 만든 제작법 이름이 실제 이름과 달라서 난 것이다. `ModularGraph` 전체(`fullobj2`)는 통과 1255, 실패 4이고 실패는 앞 검사와 같은 네 건이다.

#### M1897 채색 수정 결과 (2026-12-23)

**사용자 지시:** 총열이 원통 규칙을 지키지 않았고, 방열판과 총몸은 Z깊이로만 칠해 어색하니 고친다.

| 부위 | 고치기 전 | 고친 뒤 (`METAL` 단계) |
|---|---|---|
| 총열 | 깊이로 나뉜 가로 띠 세 개 | 전 구간 한 색(3). 탄창관(2)보다 한 단계 밝다 |
| 방열판 | 위아래 띠, 구멍마다 다른 색, 위쪽 구멍으로 배경이 비침 | 한 색(4). 구멍은 모두 그늘 색(1) |
| 착검 장치 | 돌기에 줄무늬 | 옆판(5)과 몸체(4) 두 색 |
| 총몸 | 가장자리를 따라 등고선처럼 나뉨 | 한 색(4). 배출구 안쪽만 어둡다(0) |
| 총몸 앞 고리, 방아쇠울, 앞총대 마개, 탄창 마개 | 깊이 띠 | 부품마다 한 색(5, 3, 4, 4) |

- **잘린 총구:** 색을 고치다 총구 쪽 99픽셀(약 4.1 cm)이 그림에서 잘려 있던 것을 찾았다. WoG 그림으로 바꿀 때 `m1897.svg`의 캔버스 폭이 옛 총 길이(2612)로 남아서였다. `svg_scaffold.py`가 이미 있는 SVG의 캔버스 크기도 `dimensions.json`에 맞추게 고쳤다. 착검 장치 앞부분과 총구가 돌아왔고, 총구 화염 위치(2710.7)와도 맞는다.
- **도구:** 칠은 `ArtSource/M1897Vector/paint.py`가 투영 그림(`wog/m1897_traced.svg`)에 한다. 다시 투영했으면 이것을 돌린 뒤 `legacy_anim.py art`를 돌린다. 아이콘도 새 그림으로 다시 만들었다.
- **검사:** `check_art` 실패 0, `selftest` 실패 0. M1897만 추린 게임 검사(`paint1`) 통과 28, 실패 0. `ModularGraph` 전체(`fullpaint1`)는 통과 1255, 실패 4이고 실패는 앞 검사와 같은 네 건이다.
- **남은 것:** 같은 까닭으로 M2 카빈의 탄창 아래쪽 약 8픽셀이 잘려 있다. 그 그림은 다른 작업에서 고치는 중이라 건드리지 않았다.

#### M1897 노리쇠와 올림판 결과 (2026-12-23)

**사용자 지시:** 실물은 노리쇠 위쪽이 그림처럼 복잡하지 않고, 노리쇠 아래 구조물(올림판)이 아래로 돌았다가 탄을 올린다. 확인하고 구현한다.

**실물 확인:** [약실을 연 사진](https://en.wikipedia.org/wiki/File:Action_open.JPG), [닫힌 총몸 사진](https://www.imfdb.org/images/2/21/WinchesterM1897.jpg), [American Rifleman 기사](https://www.americanrifleman.org/content/the-winchester-model-1897-a-look-back/).

- **노리쇠:** 위는 둥근 막대, 아래는 평평한 레일뿐이다. WoG 모델에서 비쳐 보이던 공이, 공이 잠금쇠와 나사·용수철, 왼쪽 차개 등은 노리쇠 속이나 반대편 부품이라 뺐다(`drop`). 두 색(3, 5)으로 칠한다.
- **올림판:** 총몸 그림에서 떼어 `HDG_M1897_Carrier`로 만들었다. 뒤쪽 핀(1015.6, 120.2)을 축으로 19도 내려간다. 각도는 약실을 연 사진에서 쟀다. 움직임은 레버와 같은 `Lever`이고 `pose` `lever` 채널로 움직인다.
- **작동 동작:** 펌프를 당기면 올림판이 내려오고, 밀면 다음 탄을 총열 높이로 올린다. 노리쇠가 탄을 약실로 밀어 넣고 나면 올림판이 노리쇠 밑으로 닫힌다. 탄은 `hand:round`로 그린다. 마지막 탄을 쏜 뒤에는 올릴 탄이 없으므로 그리지 않는다(`GraphWeaponWorldRenderer`의 `nothingToFeed`).
- **총열 뒤끝:** 약실로 들어가는 탄이 총열 위로 보이지 않게, 총열 뒤끝을 앞 그림에 한 번 더 그린다(`front_boxes`).
- **검사:** `check_art` 실패 0, `selftest` 실패 0. M1897만 추린 게임 검사(`lift1`)는 통과 28, 실패 0.. `ModularGraph` 전체(`fulllift1`)는 통과 1256, 실패 4이고 실패는 앞 검사와 같은 네 건이다.

#### M1A1·M2 카빈의 총몸 홈 결과 (2026-12-23)

**사용자 지시:** 작동봉 그림에 총몸 홈이 섞여 있는지 확인하고 고친다.

- **원인:** WoG 모델에서 총몸 바깥 도형(z 1.1~1.5)의 홈은 뚫려 있고, 그 바닥인 안쪽 벽(z 0.7~1.1)은 노리쇠보다 뒤에 그려진다. 그래서 홈 안에 노리쇠가 비쳐 보였다. 노리쇠와 작동봉을 한 장으로 합칠 때 그 부분까지 작동봉 그림에 들어가, 당기면 홈이 함께 움직였다.
- **총몸 홈:** 총몸 그림(`fixed_1`)에 고정된 어두운 홈으로 그린다(`draw_kra`).
- **노리쇠:** 작동봉에서 떼어 `HDG_<총>_Bolt`로 만들고 총몸 뒤(순서 4.5)에 둔다. 총몸 위로 윗부분만 보이고, 당기면 총몸 뒤쪽 속으로 들어간다. 노리쇠를 자르던 `cuts`와 총몸 뒤쪽을 앞 그림에 한 번 더 그리던 `front_boxes`는 필요 없어 지웠다. 그림은 총마다 5장에서 6장이 됐다.
- **검사:** 두 총의 `check_art` 실패 0, `selftest` 실패 0. 두 총만 추린 게임 검사(`slot1`)는 통과 38, 실패 0. `ModularGraph` 전체(`fullslot2`)는 통과 1258, 실패 4이고 실패는 앞 검사와 같은 네 건이다. 첫 실행(`fullslot1`)에서는 총기 개조대 검사 네 건이 더 실패했으나 같은 파일로 다시 돌리니 통과했다. 그 검사는 무작위로 만든 정착민을 쓴다.
- **남은 것:** M2 카빈의 탄창 아래쪽 약 8픽셀은 여전히 잘려 있다. SVG 캔버스는 이번에 바로잡혔으므로 탄창 그림만 다시 뽑으면 된다. 그 그림은 다른 작업에서 고치는 중이라 건드리지 않았다.

#### 비모딩 총기 6정의 뒤 그림 정리 결과 (2026-12-23)

**사용자 지시:** M1873·헨리의 뒤 그림은 통합하고, M1은 앞쪽에 따로 떨어진 조각을 합치고, M1D는 조준경을 자르지 말고 통째로 뒤로 빼고, BAR는 노리쇠 구멍만 막고, M1895는 탄창 부분만 남긴다.

| 총 | 뒤 그림 전 | 뒤 그림 후 |
| --- | --- | --- |
| M1873 | 2148×202 | 없음 |
| 헨리 | 2110×220 | 없음 |
| M1 | 1923×224 | 295×72 |
| M1D | 1923×303 | 693×180 |
| BAR | 738×232 | 216×53 |
| M1895 | 850×285 | 236×95 |

- **M1873·헨리:** 고정 부품이 앞 그림(`_Body`) 한 장이 됐다. 탄창 Def에는 그림이 꼭 있어야 하므로 이 한 장을 탄창 Def가 갖고, 몸통 Def에는 움직이는 부품만 남는다(`anim_spec.json`의 `picture`: `body`).
- **M1:** 총열과 총열 뒤쪽 총몸을 앞 그림으로 옮겼다. 뒤 그림은 노리쇠와 클립 위 구멍으로 보이는 안쪽 벽만 남는다(`merge_body.py`의 `OPENING`). `dimensions.json`의 약실 부분 원통 검사는 총열 아래쪽이 개머리판과 한 그림이 되어 잴 수 없으므로 지웠고, 총구 부분 검사는 앞 그림으로 옮겼다.
- **M1D:** 조준경과 받침을 자르지 않고 통째로 뒤 그림에 둔다.
- **BAR:** 뒤 그림은 노리쇠 구멍을 막는 사각형뿐이다. 가늠자 뒷부분은 앞 그림으로 옮기고, 노리쇠 아래의 뚫린 나사 구멍은 앞 그림에서 나사로 막았다.
- **M1895:** 총몸 아래로 나온 탄창만 남기고(`cuts`) 뒤쪽 멜빵 고리 받침은 앞 그림으로 옮겼다.
- **캔버스 폭:** BAR는 소염기가 발표된 전체 길이보다 앞으로 나와 다시 뽑으면 88픽셀이 잘렸다. `legacy_anim.py`가 캔버스 폭을 실제 그림 끝까지 잡게 고쳤다.
- **검사:** 닫힘·절반·끝까지 연 자세를 전과 비교해 M1873·M1·M1D·M1895는 다른 픽셀이 없고, 헨리는 총몸 가장자리에서 최대 298픽셀, BAR는 26픽셀이 다르다. 여섯 총의 `check_art` 실패 0, `selftest` 실패 0. 여섯 총만 추린 게임 검사(`five1`)는 77개 통과, 1개 실패(M1 제작법을 총 이름 `M1Rifle`로 찾은 검사 코드의 이름 차이, 실제 이름은 `M1Garand`). `ModularGraph` 전체(`fullfive1`)는 1256개 통과, 4개 실패(M1911·AR-15·P320 설정 오류, M1014 7발 탄창, 트리 모딩 총의 바닐라 소리, ColtSAA 발사음 — 모두 전부터 있던 것).

#### M1903 계열의 나무 경계와 M1903A4 조준경 받침 결과 (2026-12-23)

**사용자 지시:** M1903 앞쪽 윗덮개와 개머리판이 만나는 곳은 직선으로 나뉘어야 하는데 지저분해 보인다. M1903A4의 조준경 받침과 총몸 사이, 가늠자 자리에 있는 틈을 잇는다.

- **원인:** 나무의 두 색을 옛 그림에서 읽은 명암 선(`derive_paint`)으로 나눠, 윗덮개의 밝은 색이 개머리판 위쪽까지 물결처럼 번졌다. M1903, M1903A4, M1903 휘트모어 장치 모두 같았다.
- **나무 경계:** 윗덮개는 전부 밝은 색, 그 아래 개머리판은 전부 어두운 색으로 칠해 두 나무가 맞닿는 직선이 곧 색 경계다. 총몸 옆의 밝은 띠는 윗덮개 뒤끝에서 끝난다. 추적 SVG를 고쳤고, 다시 빌드해도 유지되게 `wog_map.json`의 `hand_paint`에도 같은 선을 넣었다.
- **조준경 받침:** 모델의 받침 밑면이 총몸보다 약 3픽셀 떠 있고 옛 가늠자 자리의 홈이 비어 있었다. 받침을 총몸까지 내려 붙였다(`body_draw_kra`).
- **검사:** 세 총의 `check_art` 실패 0, `selftest` 실패 0. 세 총만 추린 게임 검사(`wood1`)는 통과 48, 실패 0. `ModularGraph` 전체(`fullwood1`)는 통과 1256, 실패 4이고 실패는 앞 검사와 같은 네 건이다.

#### M1903 휘트모어 장치 총의 띠쇠 색 결과 (2026-12-23)

**사용자 지시:** 앞 나무의 연결부를 M1903과 같게 단색으로 칠한다.

- **원인:** 깊이 단계대로 칠해 가운데 띠쇠가 네 단계, 앞 연결부(`upper_band`)가 세 단계로 나뉘어 줄무늬처럼 보였다.
- **수정:** 가운데 띠쇠, 그 옆의 긴 부품, 앞 연결부의 나사를 각각 한 색으로 칠했다. 앞 연결부는 M1903과 같은 모양의 두 색(가장자리와 면)이다. 이 총의 밝은 회색 마감은 그대로다.
- **다시 빌드할 때:** 한 색인 부품은 `wog_map.json`의 `hand_levels`에 넣었다. 앞 연결부의 두 색은 추적 SVG에서만 고쳤으므로 다시 빌드하면 세 단계로 돌아간다.
- **검사:** `check_art` 실패 0, `selftest` 실패 0. 이 총만 추린 게임 검사(`ped1`)는 통과 28, 실패 0. `ModularGraph` 전체(`fullped1`)는 통과 1256, 실패 4이고 실패는 앞 검사와 같은 네 건이다.

#### 비모딩 총기의 부품 통합 결과 (2026-12-23)

**사용자 지시:** 오토 5, M1897, M1903A4, M1A1·M2 카빈의 부품을 합치고, 헨리의 노리쇠 앞쪽을 자르고, M1의 공이치기가 필요한지 확인한다.

| 총 | 그림 수 | 바뀐 점 |
|---|---|---|
| Auto-5 | 5 → 4 | 안쪽 마개는 노리쇠 구멍을 덮는 크기만 남김(1432x187 → 264x76). 탄창 구멍은 총몸에, 장전손잡이는 노리쇠에 합침 |
| M1897 | 7 → 8 | 안쪽 그림은 약실 구멍만 막음(1745x182 → 217x90). 나머지는 총몸과 개머리판에 합침. 총몸이 노리쇠와 앞 손잡이 사이에 놓이게 되어 한 장이던 둘을 나눔 |
| M1903A4 | 8 → 8 | 내부 그림을 M1903과 같은 수준으로 줄임(1958x253 → 1953x119) |
| M1A1·M2 카빈 | 6 → 5 | 개머리판에 가려지는 작동 슬라이드를 잘라내고 앞뒤 두 장이던 총 그림을 한 장으로 합침 |
| 헨리 | 5 → 5 | 노리쇠에서 보이지 않는 앞쪽을 자름(363x51 → 127x21) |
| M1, M1D | 11 → 10, 9 → 8 | 공이치기를 뺌 |

- **M1의 공이치기:** 평소에는 노리쇠 뒤 틈으로 조금 보일 뿐이고, 노리쇠가 물러나면 방아쇠울 안으로 튀어나와 보였다. 필요 없어서 뺐다.
- **달라 보이는 곳:** 오토 5의 손잡이는 노리쇠가 끝까지 물러나면 총몸 뒤로 가려진다. 카빈의 슬라이드는 앞쪽을 잘랐으므로 물러났을 때 홈 앞부분에 어두운 총열이 보인다.
- **`legacy_anim.py`:** 다시 그릴 때 전에 만든 자르기 틀이 SVG에 남아 새 틀 대신 쓰이던 문제를 고쳤다.
- **검사:** 여덟 총의 `check_art` 실패 0, `selftest` 실패 0. 게임 검사는 이번에 고친 총 12정을 함께 추려 돌렸고(`uni1`) 통과 133, 실패 5였다. 제작법 두 건은 검사가 이름을 못 찾는 전부터 있던 실패다. 재장전 동작 세 건(M1874, M1, M1D)은 네 총만 따로 돌린 `uni2`에서 모두 통과했다. `ModularGraph` 전체(`fulluni1`)는 통과 1247, 실패 8이었다. 네 건은 작업대 검사이고 다시 돌린 `fulluni2`에서 통과했다(통과 1251, 실패 4). 남은 네 건은 앞 검사와 같다.

#### 샤프스 M1874와 M1903의 색 결과 (2026-12-23)

**사용자 지시:** 샤프스의 나무를 두 색으로 나누고, 총몸 안쪽 그림이 필요한지와 총몸·총열이 단순 채색인지 확인한다. M1903의 노리쇠 손잡이는 M700처럼 단색으로 칠한다.

- **나무:** 가장자리만 어둡던 깊이 채색을 버리고 개머리판과 앞 나무를 위는 밝게, 아래는 어둡게 한 줄로 나눴다.
- **총열:** 팔각 총열인데 위아래가 대칭으로 칠해져 있었다. 윗면, 옆면, 아랫면의 세 색으로 바꿨다.
- **총몸:** 깊이마다 달랐던 색을 면과 가장자리의 두 색으로 줄였다. 측면판은 한 단계 밝게 남겼다.
- **총몸 안쪽:** 평소 자세에서 27픽셀만 보인다. 레버를 내린 자세에서도 빼기 전과 눈에 띄는 차이가 없다. 그림을 없앴다(6장에서 5장).
- **M1903 손잡이:** 팔을 한 색으로, 끝의 공을 한 색으로 칠했다. 닫힌 자세와 들어 올린 자세가 모두 같다. M1903A4도 같게 했다.
- **다시 빌드할 때:** 이 색은 추적 SVG에서 고쳤으므로 모델에서 다시 추적하면 깊이 채색으로 돌아간다.
- **검사:** 두 총의 `check_art` 실패 0. 게임 검사는 이번에 고친 총 12정을 함께 추려 돌렸고(`uni1`) 통과 133, 실패 5였다. 제작법 두 건은 검사가 이름을 못 찾는 전부터 있던 실패다. 재장전 동작 세 건(M1874, M1, M1D)은 네 총만 따로 돌린 `uni2`에서 모두 통과했다. `ModularGraph` 전체(`fulluni1`)는 통과 1247, 실패 8이었다. 네 건은 작업대 검사이고 다시 돌린 `fulluni2`에서 통과했다(통과 1251, 실패 4). 남은 네 건은 앞 검사와 같다.

#### BAR과 M1A1 톰슨의 탄창 홈 결과 (2026-12-23)

**사용자 지시:** M1918A2 HAR과 M1A1 톰슨의 탄창에 홈 음영을 넣는다. 총몸에 난 홈이 아니다. 앞서 총몸에 그린 탄창 입구와 M1A1 톰슨의 총몸 벽은 되돌렸다.

- **M1918A2 HAR:** 한 색이던 탄창 옆면에 모델의 세로 홈 두 줄을 그렸다. 뒤쪽 좁은 홈은 어두운 한 색, 앞쪽 넓은 홈은 그늘진 면과 빛을 받는 면의 두 색이다(`anim_spec.json`의 `magazine` `draw_kra`).
- **M1A1 톰슨:** 총에 끼우는 뒤쪽 레일, 레일 옆의 어두운 홈, 둥근 앞면을 몸통과 다른 색으로 나눴다(`build_svg.py`의 `rail`, `rail_channel`, `front_round`).
- **검사:** 두 총의 `check_art` 실패 0, `selftest` 실패 0. 두 총만 추린 게임 검사(`mag1`)는 통과 37, 실패 1이고 실패는 검사가 톰슨의 제작법 이름을 못 찾는 전부터 있던 건이다. `ModularGraph` 전체(`fullmag1`)는 통과 1251, 실패 4이고 실패는 앞 검사와 같은 네 건이다.

#### 총기 그림 0.4배 축소 결과 (2026-12-23)

**사용자 지시:** 원본은 남기고 조립 총기 그림을 0.4배로 줄인다. M1911이 256x256에 알맞게 들어가던 것이 원래 크기다. 이전 판의 M1911과 크기를 맞대어 본다.

| M1911 | 그림 | 총 |
|---|---|---|
| 2026-08-02 단일 그림 | 512x512 | 437x288 |
| 2026-11-07 실제 치수로 맞춘 단일 그림 | 256x256 | 235x162 (외곽선 16px 포함) |
| 줄이기 전 조립 총기 | 748x439 | 547x341 |
| 0.4배 | 299x176 | 219x137, 외곽선을 더하면 251x169 |

- **원본:** 줄이기 전 그림과 `manifest.json`을 `ArtSource/FullTextures/Weapons/ModularGraph/<총>/`에 둔다. 그림을 그리는 스크립트는 모두 이곳을 읽고 쓴다.
- **게임 그림:** `ArtSource/LegacyGraph/publish_textures.py`가 원본을 0.4배로 줄여 `Textures/`에 쓴다. 게임이 맵에 그리는 배율과 같다. Def의 위치와 크기는 캔버스 기준이라 그대로 두었다.
- **나눠 쓰는 그림:** `sourceRect`로 일부만 쓰는 그림은 조각마다 따로 줄이고 Def의 상자를 새 크기로 고쳤다(M1911, M14, M870, MK22, M1941). `graph_defs_common.py`도 새 상자를 쓴다.
- **그대로 둔 그림:** 아이템 그림(`_Assembled`)은 이미 게임 배율이다. AR-15의 탄과 탄피는 그림 크기가 곧 그리는 크기라 줄이지 않았다.
- **화질:** 맵에서는 전과 거의 같다. 모딩 창에서 크게 확대하면 가장자리가 전보다 흐리다.
- **검사:** `selftest` 실패 0. 총마다 돌린 `check_art` 결과는 줄이기 전과 같다. `ModularGraph` 전체(`fullsmall1`)는 통과 1251, 실패 4이고 실패는 전부터 있던 네 건이다. 전체 검사의 그림 크기 기준은 0.4배로 고쳤다. 게임이 합성한 42정의 그림은 줄이기 전과 거의 같다(픽셀 평균 차이 255 가운데 0.11 이하). 나눠 쓰는 그림이 있는 M1911, MK22, M870만 추린 검사(`small2`)는 통과 47, 실패 1이고 실패는 전부터 있던 M1911 방아쇠 설정 건이다.

#### M249 경기관총 전환 결과 (2026-12-24)

**지시:** 트리 모딩 M249를 탄띠 급탄 그래프 총기로 바꾼다. E2와 E3 부품을 모두 살린다.

**모델과 실물의 차이:** WOG `m249_saw`(고정 개머리판, 긴 총열).

| 부분 | 실물·모델 | 처리 |
|---|---|---|
| 전체 길이 | 실물 103.5~104.1 cm, 모델 103.8 cm | 모델을 따랐다 |
| E3 부품 전부 | 모델에 없음 | 옛 게임 그림과 공개 수치(총열 349 mm, 전장 893 mm)로 새로 그렸다. 덮개는 E2 덮개 위에 레일을 얹고 가늠자를 뒤로 옮겼다 |
| E3 개머리판 | 다섯 단계 신축 | 다 뽑은 모습 하나. 접은 길이 775 mm는 수치로만 적었다 |
| E2 개머리판 | 모델에 볼 홈과 톱니 | 평평한 두 면으로 다시 그렸다 |
| 운반 손잡이 고리 | 총몸 뒤로 돌아가는 고리 | 보이는 띠만 다시 그렸다 |
| 표면 | 인산염 피막 | 채도 낮은 회색 |
| 양각대 | 접힘 | 펼친 모습으로 고정(남은 차이) |
| 링크 | 탄을 쏘면 줄어든다 | 급탄판 위 링크는 빈 총에서도 보인다(남은 차이) |

**움직이는 부품(2696×1000 캔버스, 24.04592 px/cm, 보어 y 256):**

| 부품 | 움직임 | 근거 |
|---|---|---|
| 노리쇠와 작동봉 | 255 px(10.6 cm). 장전된 총은 뒤에 멈춰 있다 | 열린 노리쇠는 교범. **거리는 공개 수치를 찾지 못해 모델에서 쟀다** |
| 복좌 용수철 | 노리쇠를 따라 눌린다 | 모델 |
| 장전 손잡이(오른쪽) | 손으로 당겼다 다시 밀어 놓는다. 사격 중에는 서 있다 | 운용 교범 |
| 급탄 덮개 | 앞쪽 경첩으로 85도. 조준경도 함께 들린다 | 경첩은 교범과 모델, 각도는 추정 |
| 방아쇠 | 핀을 축으로 돈다 | 모델 |

- **부품:** 21종(기본 15종).
- **클립:** 일반 장전 6.2초, 빈 총 장전 7.55초(노리쇠 후퇴 → 손잡이 전진 → 덮개 → 상자 → 탄띠 → 덮개), 쉬는 자세 1. 게임에서는 장전 시간에 맞춰 늘거나 준다.
- **탄약:** M193, M855, M855A1, M995, Mk 262, Mk 318, M196, M856, M856A1. 그림은 AR-15 것을 쓴다.
- **레일:** TA51+TA11, EXPS3+G33, Vudu, TDVG 손잡이, PEQ-15(옆), M600(옆·아래)이 E3에 붙는다. RMR과 T2는 전용 받침이 있어야 한다. PEQ-15는 기본 위치에서 총열덮개 앞으로 조금 나온다.
- **검사:** `check_art` 0(실제 빈 공간 6쌍은 `allowGaps`에 이유를 적었다), `publish_textures --check` 0, `selftest` 0, `verify_graph` 기본·E3 조립 통과, XML 구문, HEAD 필드, 텍스처, 한국어 키 대조 통과. 게임 실행은 하지 않았다.
- **도구 변경:** 없음.
- **다시 만들 때:** `make_map.py` → `wog_auto.py build` → `build_defs.py`, `build_anims.py` → `publish_textures.py`. `dimensions.json`의 `assemblies`, `poses`, `allowGaps`는 빌드가 만들지 않으므로 커밋된 파일에서 옮긴다.

**출처:** [M249 (Wikipedia)](https://en.wikipedia.org/wiki/M249_Squad_Automatic_Weapon) · [FN Minimi (Wikipedia)](https://en.wikipedia.org/wiki/FN_Minimi) · [Para 총열 13.7인치](https://www.modarmory.com/product/fn-m249-para-barrel-13-7-8-length/) · [신축 개머리판](https://www.apexgunparts.com/m249-collapsible-buttstock-early-style-w-buffer-good.html) · [American Special Ops](https://www.americanspecialops.com/special-ops-weapons/m249.php) · [RECOIL](https://www.recoilweb.com/fn-m249-review-183754.html) · [TM 9-1005-201-10](https://www.scribd.com/document/439539946/TM9-1005-201-10-M249-OPERATOR-S-MANUAL-pdf) · [TM -10 사본](https://pdfcoffee.com/m249-10-tm-pdf-free.html) · [해병대 TBS B3M4138](https://www.trngcmd.marines.mil/Portals/207/Docs/TBS/B3M4138%20M249%20Light%20Machine%20Gun.pdf) · [FM 3-22.68](https://www.globalsecurity.org/military/library/policy/army/fm/3-22-68/c01.htm)(검색 발췌만 읽음)

#### MP5 재작업 결과 (2026-12-24)

| 부분 | 실물 | 처리 |
|---|---|---|
| 전체 길이 | A2 680~700 mm | 모델 그대로 708 mm |
| A3 개머리판 | 밀어 넣고 빼는 구조 | 모델은 접힌 상태라 15 cm 빼서 그렸다. 항상 펼친 그림이고 단계 조절은 없다 |
| 노리쇠 이동 | 공개 수치를 찾지 못함 | 모델의 장전손잡이 홈 길이 7.8 cm(187.6 px) |
| 장전손잡이 | 왼쪽, 비스듬히 위 | 관 뒤에 그려 손잡이 끝만 위로 보인다. 홈에 걸릴 때 6 px 오른다 |
| 15발 탄창 | 짧고 곧음 | 모델에는 곧은 30발뿐이라 8.55 cm 줄였다(총 높이 210 mm에 맞춤) |
| SD 총열·총열덮개·소음기 | 모델에 없음 | 옛 게임 그림의 크기와 공개된 146 mm 총열·구멍 30개로 그렸다. 소음기 길이의 출처는 찾지 못했다 |
| SD 전체 길이 | 약 780 mm | 약 808 mm |
| SD 탄속 | 구멍에서 가스가 빠져 느려짐 | 총열 길이만큼만 느려진다. 구멍 효과는 계산하지 않는다 |
| 집게식 레일 | 모델에 없음 | 총몸 돌기 위치에 MIL-STD-1913 간격으로 그렸다 |

**움직이는 부품(2480×1080 캔버스, 보어 y 400, 24.05 px/cm):** 노리쇠 `BoltCarrier` 187.6 px, 장전손잡이 `ChargingHandle`(쏠 때 정지), 방아쇠 축 1008.5,520.7, 공이치기 축 1059.2,490.9, 복좌용수철 `Spring`.

- **부품 무게:** 공개된 총 무게(A2 2.54 kg, A3 2.88 kg, 탄창 170 g·120 g)에 합을 맞췄고 부품별 나눔은 추정이다.
- **공용 부품:** 집게식 레일에 홀로그램 조준기·배율경·Vudu·TA51+TA11을 조합해 연결했다. 세 돌기 총구에는 공용 9mm 소음기도 맞는다. Vudu는 접안부가 가늠자 원통과 겹쳐 보인다.
- **도구 순서:** `prepare_model.py` → `make_map.py` → `svg_scaffold.py` → `wog_trace.py` → `finish_art.py` → `svg_extract.py` → `build_defs.py` → `build_anims.py` → `publish_textures.py`.
- **검사:** `check_art` 실패 0(A2, A3+조명+소음기+조준경, SD 조합 각각), `selftest` 실패 0, `verify_graph --family MP5` 이상 없음, 게임 텍스처 차이 0, 번역 누락 0, 새 정의의 필드가 모두 HEAD 소스에 있음. 장전 클립은 별도 미리보기로 프레임을 뽑아 봤다. **게임 실행, 빌드, `ModularGraph` 검사는 하지 않았다.**

**출처:** https://archive.org/stream/gunmanual_Hk_Mp5/Hk%20Mp5_djvu.txt (장전 순서, 무게, 총열), https://en.wikipedia.org/wiki/Heckler_%26_Koch_MP5 , https://www.americanrifleman.org/content/to-slap-or-not-to-slap-heckler-koch-s-mp5 , https://hk-usa.com/wp-content/uploads/2025/08/MP5-LE-Brochure.pdf , https://www.forgottenweapons.com/hk-mp5sd-the-cadillac-of-suppressed-submachine-guns/

#### MP7 W 제작 결과 (2026-12-24)

**사용자 지시:** MP7을 개조 가능한 새 그래프 총기로 만들고 4.6×30mm 탄약을 함께 넣는다.

**자료**

| 값 | 게임 | 근거 |
|---|---|---|
| 무게 | 2.0 kg(빈 20발 탄창 포함) | 총 1900 g, 빈 탄창 100 g / 40발 200 g |
| 총열, 발사 속도 | 7.1인치(180 mm), 950발/분 | 제조사 책자 |
| 개머리판 이동 | 22.3 cm, 세 위치 | 전체 길이 638 mm - 415 mm |
| DM11 (기본, AP) | 2.0 g, 720 m/s. 피해 7, 관통 0.32 | 518 J |
| DM21 (FMJ) | 2.6 g, 612 m/s. 피해 8, 관통 0.18 | RWS 자료, 300 m에서 372 m/s |
| 아음속 | 4.3 g, 320 m/s. 피해 6, 관통 0.15 | 책자, 220 J |
| 소음기 | 길이 179 mm, 총열 앞 140 mm, 지름 40 mm, 340 g | 소음기 자료표 |

- **탄약 위치:** 강철탄 관통은 9 mm AP(0.28)와 M855(0.24)보다 높고 M995(0.38)보다 낮다. 피해는 9 mm M882(8), M193(11)보다 낮다. 피해·관통·저지력·탄속은 이 순서에 맞춘 **제안값**이다.
- **총 위치:** 사거리 24.9(MP5 23.9, MK18 25.9), 조준 0.5초(0.55, 0.7), 명중률 0.82/0.71/0.50/0.29. **제안값.**

**실물·모델과 다른 점**

| 부분 | 처리 |
|---|---|
| 노리쇠 이동 거리 | 공개 값을 찾지 못했다. 멈치에 걸린 노리쇠 앞면이 다음 탄 뒤끝을 막 지나는 6.5 cm로 **추정** |
| 장전손잡이 | 쏠 때 움직이는지 확인하지 못했다. 움직이지 않는 것으로 그렸다 |
| 재장전 | 교범을 찾지 못했다. 손 순서와 시간(2.7초)은 **추정**. 노리쇠 멈치는 오른손 검지로 누른다 |
| 40발 탄창 | 모델에 없다. 20발 탄창 벽을 20×4.2 mm만큼 늘렸다 |
| 소음기 | 모델에 없다. 자료표 치수로 그렸다 |
| 접은 앞손잡이, 세운 조준기 | 모델 부품을 축에서 90° 돌린 별도 부품. 게임 안에서 접는 동작은 없다 |
| 레일 아래 총몸 구멍, 방아쇠 위 틈 | 뒤가 비쳐 보여 어두운 바탕을 댔다 |
| 탄 그림 | 뇌관 홈, 목 길이, 어깨 각도는 추정. DM11의 검은 탄두 끝은 구분용 표시 |

- **캔버스:** 2100×860, 보어 y 260, 24.05 px/cm. 개머리판은 편 상태로 그렸고 한 단계가 268 px이다(0 = 폄, 2 = 넣음). 개머리판 봉은 총몸 위, 뒤쪽 덮개(`receiver_cover`) 아래에 놓인다.
- **도구:** `ArtSource/MP7Vector/shade_parts.py` → `svg_extract.py MP7` → `build_defs.py` → `build_anims.py` → `publish_textures.py MP7`. 탄약 그림은 `ArtSource/Ammo46/make_ammo46.py`.
- **검사:** `check_art` 실패 0(예외 없음), `selftest` 실패 0, `publish_textures --check` 차이 0, `verify_graph` 부품 15개 연결 이상 없음. EXPS3, G33, Vudu, TA51, RM33, M600, ANPEQ-15, 측면 레일 패널이 맞는다. 낮은 T2 마운트는 가늠쇠를 밀어낸다. XML, 텍스처 경로, Def 참조, 한국어 키 확인. 두 재장전과 약실 확인은 클립 값을 읽은 미리보기로 눈으로 확인했고, 쉬는 자세는 보지 않았다. **게임 검사는 돌리지 않았다.**

**출처:** [MP7A1 책자](https://archive.org/download/MManuals/HkMp7a1_text.pdf) · [위키백과 MP7](https://en.wikipedia.org/wiki/Heckler_%26_Koch_MP7) · [위키백과 4.6×30mm](https://en.wikipedia.org/wiki/HK_4.6%C3%9730mm) · [RWS DM21](https://www.rws-technology.com/en/armed-forces-law-enforcement/product/46mmx30-dm21-weichkern-40gr-2315832) · [Rotex-LMX 자료표](https://bt-ag.ch/wp-content/uploads/datasheet/DS-123198-EN-Rotex-LMX_MP7.pdf)

#### M79 유탄발사기 W 전환 결과 (2026-12-24)

**사용자 지시:** 구형 M79를 새 그래프 총기로 다시 만든다. 개조하지 않는 총이라 파츠는 적게 둔다.

**자료:** 걸쇠를 오른쪽으로 끝까지 밀면 총열 뒤쪽이 들리며 열린다. 열 때 공이치기가 젖혀지고, 추출기가 탄피를 약 1/2인치 빼 주면 손으로 꺼낸다. 전체 길이 73.1 cm, 총열 35.56 cm(모델 73.6, 35.7). 출처(검색 결과 요약만 확인, 본문은 열지 않음): [tpub 82](https://tpub.com/gunners/82.htm) · [tpub 83](https://tpub.com/gunners/83.htm) · [위키백과](https://en.wikipedia.org/wiki/M79_grenade_launcher). 축 핀을 다룬 자료는 찾지 못했다. 총열과 앞총대가 함께 도는 것은 모델의 계층(`_barrel_and_fore_end_assembly`)과 `fulcrum_pin` 모양으로 정했다.

| 부품 | 움직임 | 근거 |
|---|---|---|
| 총열, 앞총대, 가늠자 고정대·손잡이 나사, 잠금 돌기, 추출기 | `Lever` +35°, 축 1253.2,340.4 | 축은 모델의 핀. **각도는 추정**: 약실 아래 끝이 걸쇠 위로 1 cm 넘게 올라오는 값 |
| 가늠자 사다리와 틀 받침 | `FoldingSight` -97.1°(접힌 사다리가 7.1° 기울어 있어, 세우면 총열과 수직), 축은 고정대 위쪽을 가로지르는 손잡이(좌우 조절) 나사. 모델에서 틀 받침의 양쪽 귀가 고정대 바깥에서 이 나사에 걸리고, 받침 뒤턱의 홈이 세웠을 때 총열을 피한다. 총열이 꺾이면 함께 돈다 | 조준할 때 서고 마지막 조준에서 5초 뒤 접힌다. 접으면 100 m까지, 더 멀면 세워 쓴다([FM 3.22-31 부록 A](https://www.globalsecurity.org/military/library/policy/army/fm/3-22-31/appa.htm), 검색 결과 요약만 확인). 게임에서는 거리와 관계없이 세운다. **서는 속도(20틱)는 추정** |
| 걸쇠 | `ChargingHandle`, 앞으로 9 px | 실물은 옆으로 돌므로 옆에서 짧아 보이는 만큼만 옮겼다 |
| 방아쇠 | `Trigger` | 모델의 방아쇠 핀 |

**실물·모델과 다른 점**

| 부분 | 처리 |
|---|---|
| 가늠자 | 모델대로 접은 그림을 돌려 세운다. 바닥에 놓거나 멘 총, 아이콘은 접은 상태 |
| 앞뒤 멜빵 고리 | 뺐다 |
| 추출기 | 총열에 고정해 그렸다. 탄피를 밀어 내는 움직임은 없다 |
| 공이치기, 안전장치 | 공이치기는 총몸 안이라 그리지 않았고, 안전장치는 고정이다 |

- **캔버스:** 1970×720, 보어 y 256, 24.05 px/cm. 층 순서는 방아쇠 1, 총열 뒤 돌기 2, 유탄 2.5, 총열 3, 가늠자 사다리·받침 3.2, 손잡이 나사 3.4, 총몸·개머리판 4, 걸쇠 5.
- **유탄:** M203의 `HDG_AR15_Grenade_*` 7종을 같은 크기로 쓴다. 탄피는 `HD_40MMLow_cartridge`의 색칠된 부분만 쓴다.
- **발사 동작:** 비교 대상인 M1874에 없어 만들지 않았다.
- **도구:** `ArtSource/M79Vector/make_svg.py` → `svg_extract.py M79` → `build_defs.py` → `publish_textures.py M79`.
- **검사:** `check_art` 실패 0, `selftest` 실패 0, `publish_textures --check` 차이 0, XML 6개 정상. 클립 값을 그대로 읽은 미리보기로 닫힘·열림·장전 단계와 유탄 7종을 확인했다. 탄피가 날아가는 모습은 미리보기에 없다. 게임 검사는 돌리지 않았다.

#### M32 6연발 유탄발사기 W 제작 결과 (2026-12-24)

**사용자 지시:** M32를 새 그래프 총기로 만든다. 개조하지 않으므로 파츠는 적게 두고, 실린더는 홈이 있는 깔끔한 단색 도형으로 그린다.

**자료:** 축 핀을 풀면 손잡이가 달린 뒷부분이 위쪽 지지대를 축으로 옆으로(뒤에서 보아 시계 반대 방향) 돈다. 빈 약실에 손가락을 넣어 실린더를 돌려 태엽을 감고, 유탄을 한 발씩 넣는다. 쏠 때마다 가스 피스톤이 실린더를 풀어 다음 약실로 돌린다. 출처(본문 확인): [위키백과](https://en.wikipedia.org/wiki/Milkor_MGL) · [Modern Firearms](https://modernfirearms.net/en/grenade-launchers/south-africa-grenade-launchers/milkor-mgl-eng/). 탄피는 보통 쏟아져 나오고 걸리면 밀어 뺀다는 내용은 검색 결과 요약만 보았다([TTAG](https://www.thetruthaboutguns.com/gun-review-milkor-m32-mgl-shoulder-fired-grenade-launcher/)). 재장전 시간을 적은 자료는 찾지 못했다.

| 값 | 게임 | 근거 |
|---|---|---|
| 무게 | 6.45 kg | Modern Firearms, 긴 실린더형 |
| 장전 | 여섯 발 9.5초(`reloadTicks` 150, `roundTicks` 70) | **추정.** 발사 간격을 더하면 분당 약 15발, 공표값은 18~21발 |
| 명중률, 대기 1.1초, 조준 1.25초 | M79에서 조정 | **추정** |
| 사거리·최소 사거리 | M79와 같음 | 같은 탄 |

**실물·모델과 다른 점**

| 부분 | 처리 |
|---|---|
| 전체 길이 | 모델은 개머리판을 길게 편 상태로 81.4 cm, 공표값은 79.5 cm |
| 유탄이 들어가는 약실 | 여섯 발 모두 같은 높이로 들어간다. 발마다 실린더를 돌리지 않는다 |
| 탄피 | 총구를 들고 쏟는 모습만 있다. 밀어 빼는 동작은 없다 |
| 발사 후 실린더 회전 | 그리지 않았다 |
| 개머리판 | 항상 길게 편 상태 |
| 작은 나사 구멍, 1 px 틈 | 단색 점으로 메웠다 |

- **캔버스:** 2090×820, 보어 y 400, 24.05 px/cm. 층 순서는 방아쇠 8, 총몸 10, 유탄 10.5, 실린더 11·12, 조준경 13, 방아쇠울 14, 뒷부분 15.
- **도구:** `ArtSource/M32Vector/make_svg.py` → `svg_extract.py M32` → `build_defs.py` → `publish_textures.py M32`. 미리보기는 `preview.py <출력.png>`.
- **검사:** `check_art` 실패 0(예외 없음), `selftest` 실패 0, `publish_textures --check` 차이 0, XML·텍스처 경로·한국어 키 확인. 클립 값을 읽은 미리보기로 닫힘, 열림, 장전 단계를 눈으로 확인했다. 탄피가 날아가는 모습은 미리보기에 없다. 게임 검사는 돌리지 않았다.

#### M249·MP5·M79·M32·MP7 연결과 합동 검사 결과 (2026-12-24)

**사용자 지시:** M249, MP5, M79를 다시 만들고 M32, MP7을 새로 만든다. 총마다 세션을 나누고, 모델에 없는 옛 변형(M249 E3, MP5SD)은 맞춰 그려 유지한다. 공용 파일은 겹치지 않게 시작한 세션에서 연결했다.

- **교체:** `M249_ModernWar.xml`, `MP5_ModernWar.xml`이 옛 트리 총기 파일을 대신한다. 옛 부품 정의 30개, 이 부품만 쓰던 그림 60장, 부품을 고치던 패치를 지웠다. 이름이 같은 프리셋 셋은 `graphParts`로 옮겼다. 해병대 M249는 M855 대신 기본탄 M855A1을 쓴다.
- **남은 트리 총기:** 없다. 트리 방식 부품 정의와 코드는 아직 남아 있다.
- **제작법:** `HD_Make_Gun_M32_Weapon`, `HD_Make_Gun_MP7_Weapon`.
- **유탄발사기 코드:** `CompM79Launcher`가 `capacity`와 `roundTicks`를 읽어 한 발씩 장전하고, 그래프 장전 클립이 실제 장전 진행을 따른다.
- **소리:** MP5와 MP7의 verb에 남은 `soundCast`를 지웠다. 그래프 총기의 총성과 겹쳐 났다.
- **함께 고친 오류:** 9 mm 탄 다섯 종의 `penetratorClass`가 없는 값(`Expanding`, `Hard`)이라 정의를 읽지 못했다. `Soft`, `HardSteel`로 고쳤다. 대상이 없던 P320 패치 하나를 지웠다.
- **시험 코드:** `ModularWeaponBalance`의 탄약 비교는 총 조립품 대신 시험용 조립품에서 한다. 트리 총기만 보던 기준표와 검사는 지웠다. 통과 3082.
- **게임 검사(세 총):** HEAD에 이 변경만 얹은 복사본에서 M249, MP5, MP7의 정의, 그림, 번역, 프리셋, 실제 사격, 실제 재장전을 확인했다. 재장전은 M249 420틱, MP5 186틱, MP7 162틱이다. 닫힌 노리쇠 총은 약실에 한 발이 남아 31발, 21발이 된다.
- **`ModularGraph` 전체 검사:** 두 번 연속 1492개 통과, 24개 실패다. M249, MP5, M79, M32, MP7 항목은 모두 통과했다. 유탄 탄피 검사는 앞 검사의 탄피가 사라진 뒤에 세도록 고쳤다. 작업대에서 조립 창을 여는 검사는 앞선 네 번 중 두 번 실패했고 원인은 찾지 못했다.

**이 변경과 무관한 실패**

| 실패 | 원인 |
|---|---|
| 명사수 모드 6건 | `77fc3b65`부터 두 번째 verb가 있는 총은 역할별 모드를 쓰지 않는다. AR-15 계열은 총열 아래 유탄발사기 verb가 두 번째라 여기에 걸린다 |
| 그림 크기 15건 | M700 13장과 M1A1·M2 카빈 탄창 2장이 0.4배로 줄지 않은 채 커밋됐다 |
| M1014 7발 탄창 | 탄 위치가 없다 |
| 총성 설정 2건 | SAA와 S&W Model 3에 그래프 총기로 바뀐 뒤에도 옛 총성 설정이 남아 있다 |

#### 하이파워 W 제작 결과 (2026-12-25)

**사용자 지시:** 하이파워가 있는지 확인하고 만든다. 모드에는 없었고, WoG 모델 `browning_hp`는 열 수 있었다.

- **이름:** 하트먼 하이파워(Hartmann Hi-Power). 브라우닝에 해당하는 모드 속 제조사가 하트먼이다.
- **시대와 연구:** 냉전 시대. `HelodLowAutomaticRifle` 연구에서 M870과 함께 열린다.
- **제작법:** `HD_Make_Gun_HiPower_Weapon`. 탄소강 30, 범용 기계 부품 4, 프레스 부품 2. 설비는 다른 반자동 권총과 같은 선삭 2, 밀링 1.
- **부품 9개:** 프레임, 슬라이드, 총열, 복좌 스프링, 공이치기, 해머 스프링, 방아쇠, 호두나무 그립, 13발 탄창. 멈치·안전장치·탄창 멈치는 프레임에, 조준기와 갈퀴는 슬라이드에 합쳤다.
- **움직임:** 슬라이드가 4.2 cm 후퇴하고 총열이 기울며 풀린다. 공이치기, 방아쇠, 복좌 스프링이 따로 움직인다. 슬라이드 앞 아랫부분은 프레임 뒤 층으로 나눠 그려, 후퇴할 때 프레임에 가려진다.
- **장전:** 전술 교환과 빈 총 교환. 탄창 안전장치가 탄창을 눌러 저절로 떨어지지 않으므로 두 동작 모두 왼손으로 뽑는다. 빈 총은 슬라이드 멈치를 눌러 끝낸다.
- **탄약:** P320과 같은 9 mm 일곱 종. 기본탄은 M882.
- **방패:** 진압 방패와 탄도 방패를 든 채 쓸 수 있는 권총 목록에 넣었다.

| 값 | 하이파워 | 근거 |
|---|---|---|
| 전체 길이 | 19.9 cm (공이치기 제외 약 19.7) | 공표 197 mm |
| 총열 | 4.7인치 | 공표 118~119 mm |
| 무게 | 1.0 kg | 공표 0.88~1.0 kg |
| 탄창 | 13발 | 공표값 |
| 사거리 21.9, 조준 0.24초, 명중률, 대기 0.6초 | M1911과 P320 사이 | **추정** |
| 재장전 2.2초, 시장가 520 | 같은 방식으로 정함 | **추정** |

- **모델 배율:** 모델은 실물보다 약 10% 작다(17.8 cm). `units_cm`에 1/1.105를 넣어 맞췄다.
- **손으로 더한 것(검수 뒤 고침):** 슬라이드의 미끄럼 방지 홈과 앞쪽 단차. 모델의 깊이에서 좌표를 읽어 그렸다.
  - 홈은 깊이가 0.8 mm라 자동 추적의 단계에 잡히지 않는다. 모델은 비스듬한 19줄이지만, 모두 그리면 0.4배 그림에서 바둑판 무늬로 뭉개져 같은 범위와 기울기로 한 줄 건너 10줄을 그렸다. 윗끝은 낮아 보여 모델보다 약 0.5 cm 높은 위쪽 모서리까지 올렸다(사용자 지시).
  - 슬라이드 앞쪽은 중심선에서 1.06 cm인 면이 위 0.89 cm, 아래 0.62 cm로 낮아진다. 한 단계와 두 단계 어둡게 나눴다.
- **캔버스:** 680×506, 보어 y 135, 24.05 px/cm.
- **도구:** `ArtSource/HiPowerVector/shade_parts.py` → `svg_extract.py HiPower` → `build_defs.py` → `build_anims.py` → `publish_textures.py HiPower`.
- **검사:** `check_art` 실패 0, `selftest` 실패 0, `publish_textures --check` 차이 0. `check_art`의 틈 예외 네 쌍은 공이치기와 슬라이드 사이, 방아쇠 끝과 방아쇠울 사이로, 실물에서도 비어 있는 자리다.
- **게임 검사:** HEAD에 이 변경만 얹은 복사본에서 정의, 그림, 번역, 실제 사격, 실제 재장전, 제작법을 확인했다(22개 통과). 재장전은 132틱이다. 탄이 남은 채 갈면 약실의 한 발을 더해 14발이 된다.
- **`ModularGraph` 전체 검사:** 1515개 통과, 24개 실패. 실패는 이 총을 넣기 전과 같은 항목이다.
- **공이치기 각도:** 55도로 젖히면 스퍼가 비버테일 아래로 겹쳐 32도로 줄였다. 전체 검사는 줄이기 전에, 위 게임 검사는 줄인 뒤에 돌렸다.

**출처:** [위키백과 Browning Hi-Power](https://en.wikipedia.org/wiki/Browning_Hi-Power) · [American Rifleman](https://www.americanrifleman.org/articles/2017/10/24/a-look-back-at-the-browning-high-power-pistol) · [Special Ops](https://special-ops.org/?p=79964)

#### 옛 트리식 조립 방식 제거 결과 (2026-12-25)

**사용자 지시:** 더는 쓰지 않는 트리식 총기 조립 방식을 지운다. P320 Flux Raider 파츠 상자와 총기 파츠 상자의 보관 기능은 없애고, 연구 화면의 「해금 부품」에는 그래프 부품과 탄약을 보여 준다.

- **지운 것:** 트리 부품 정의(`ModularWeapons_*.xml`), 조립 컴포넌트와 조립 창, 위치·부품 편집기, 트리 전용 작동 연출과 소리, 부품 분류·위치 패치, 파츠 상자 상인 패치, 쓰지 않는 문구 180개, 트리 그림 213장.
- **남긴 것:** 작업대와 파츠 상자(작업대에 끼우는 물건), 부품 스탯 환산, 조준 자세, 손전등과 레이저, 총열 아래 유탄발사기, 탄약 정의.
- **탄약:** `CompProperties_ModularAmmunition`이 투사체, 탄약 스탯, 필요 연구, 급탄 그림을 담는다. 옛 M1911·P320 파일에 있던 두 탄은 `Ammunition_Pistol.xml`로, M203 발사기 정의는 `UnderbarrelLauncher_M203A2.xml`로 옮겼다. 탄피 정의는 `WeaponCasings.xml`에 쓰는 것 세 개만 남겼다.
- **일부러 남긴 그림:** `300BLK` 3종과 `45ACP` JHP·예광탄의 아이콘 10장은 아직 쓰는 곳이 없지만 2026-12-20에 새로 그린 것이라 두었다.
- **검사 코드:** `ModularWeaponBalance`는 그래프 총기가 쓰는 환산식과 탄약만 검사한다(통과 704). 트리 창만 보던 `ModularWeaponNavigation`과 옛 창 비교 검사는 지우고, 스탯 막대의 움직임 검사는 `ModularWeaponStatMotion`으로 옮겼다.
- **게임 검사:** `ModularGraph`에 연구 화면 목록과 파츠 상자 검사 3개를 더했다. 세 번 모두 끝까지 돌았고, 두 번은 통과 1518, 실패 24로 실패 항목이 변경 전과 같다. 한 번은 M79와 M32가 쏘지 못해 실패가 26이었다. 시험 지도가 매번 무작위로 바뀌므로 사격선이 막힌 것으로 추정하며, 원인을 직접 확인하지는 않았다.
- **Combat Extended 애드온:** `CEModularWeaponStats.cs`가 지운 클래스를 참조한다. 그 부분을 걷어 내기 전에는 빌드되지 않고, 이미 빌드된 DLL도 맞지 않는다.
- **옛 문서:** 트리 창과 부품을 설명하는 `ModularWeapon_Placement_Workspace`, `_UI_Groups`, `_UI_Icons`, `_Icon_Performance`, `_PartConflicts`, `_ProceduralOutline`, `_Muzzle_XML`, `_Texture_Structure`, `_Pistol_Animation`, `_Flashlight_Port`, `_M14_Import`, `_Development_Status`, `_Stat_Audit`, `_PartStatAudit`는 당시 기록이며 지금 코드와 맞지 않는다.
