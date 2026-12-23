# WOG 투영(W 방식) 작업 절차서

작성 2026-12-18. 구형 총기 그림을 World of Guns(WOG) 3D 모델에서 투영해 다시 그리고, 애니메이션 전용 그래프 총으로 게임에 넣는 절차를 정리한다. 지금까지 전환한 총은 M1903·M1903A4·M1918A2 HAR·M1897 참호형·M1895 머스킷형·M2 카빈·M1A1 카빈·Pedersen 장치다. 총마다 남긴 결과와 시행착오는 [ModularWeapon_WOG_Conversion.md](ModularWeapon_WOG_Conversion.md)의 날짜별 결과 절에 있다. 이 문서는 그 결과를 지금 쓰는 순서로 묶은 것이다.

---

## 1. 원칙

### 1-1. 사용자가 정한 작업 원칙

| 원칙 | 내용 | 정한 때 |
|---|---|---|
| 근거 먼저 | 형상·동작을 바꾸기 전에 자료를 찾고 출처를 남긴다. 근거 없이 모양을 지어내지 않는다 | 2026-12-17 |
| 작동 부품 목록 | 움직이는 부품, 함께 움직이는 부품, 가려지는 부품, 레이어 순서를 표로 먼저 만든 뒤 작업한다 | 2026-12-17 |
| 모델이 있으면 투영 | WOG 모델이 있는 총은 손그림 대신 모델에서 투영한다 | 2026-12-16 |
| 비모딩 총은 애니메이션만 | 구형 비모딩 총은 파츠를 여럿으로 나누지 않는다. 본체와 작동부만 두고 연사·장전 애니메이션을 붙인다 | 2026-12-16 |
| 깊이 명암 | 카메라에 가까울수록 밝다. 재질당 4~6단의 평평한 색이다. 원통은 단색, 면 방향 명암은 쓰지 않는다 | M1 작업 |
| 금속 마감 | 청색은 블루잉 강철에만, 그것도 어둡게 쓴다. 파커라이징·아노다이징은 채도를 크게 낮춘 회색이다 | 2026-12-17 |
| 설명문 일치 | 설명문의 장비는 실제로 그린 것과 맞춘다. 그리지 않은 장비는 설명문에서 뺀다 | 텍스트 규칙 |
| 외부 자료 | WOG 모델·렌더·사진·도판은 저장소에 넣지 않는다. 잰 윤곽·좌표·투영 SVG만 넣는다 | 2026-12-16 |

### 1-2. 저장소 규칙 (AGENTS.md)

- `main`에서 작업한다. 검증된 조각마다 자기 변경만 커밋한다.
- 하위 호환은 두지 않는다. 쓰지 않게 된 텍스처·Def는 지운다.
- Def 텍스트는 영어로 쓰고, 한국어 DefInjected·Keyed를 같은 작업에서 넣는다.
- C#은 Waylith API를 쓴다. 새 Unity API 의존을 만들지 않는다.
- 결과는 `#### <제목> 결과 (YYYY-MM-DD)` 절로 남긴다.

---

## 2. 환경

| 항목 | 값 |
|---|---|
| 투영·분석 도구 | `python3 -P` (PIL, numpy, scipy, UnityPy 있음) |
| 애니메이션·Def 생성기 | `PYTHONUTF8=1 python -I -B` (`legacy_anim.py`, `selftest.py`) |
| Inkscape | PATH에 있다. 텍스처 내보내기에 쓴다 |
| WOG 덤프 | `~/Desktop/WOG-dump` (`keys.txt`, `assets/`) |
| 풀어 둔 모델 | 저장소 밖 작업 폴더 `<scratch>/wog/<모델>` (`wog_extract.py`로 푼다) |
| 빌드 작업 폴더 | 저장소 밖 `<scratch>/auto/<이름>` |
| 총별 원본 | `ArtSource/<Family>Vector/` — `wog_map.json`, `dimensions.json`, `anim_spec.json`, `wog/<family>_traced.svg`, `review/` |
| 원본 크기 그림 | `ArtSource/FullTextures/Weapons/ModularGraph/<Family>/` (`manifest.json` 포함). 고친 뒤 `python3 -P ArtSource/LegacyGraph/publish_textures.py <Family>`로 게임 그림을 만든다 |
| 생성물 | `Textures/Weapons/ModularGraph/<Family>/`(원본의 0.4배), `Defs/.../ModularGraph/GraphParts_<Family>.xml`, `Animations/GraphAnims_<Family>.xml`, `Docs/LegacyGunAnimation/<Family>.md/.png` |
| 캔버스 축척 | 24.05 px/cm (`PX_PER_CM`) |

도구는 모두 `ArtSource/LegacyGraph/`에 있다.

| 파일 | 맡은 일 |
|---|---|
| `wog_extract.py` | WOG 에셋에서 메시·계층·원점을 푼다 |
| `wog_sheet.py` | 모델을 읽어 지도대로 고르고, 조각 자르기(`pieces`)·옮기기(`moves`)·굽히기(`bends`)·돌리기(`turns`)를 한다. 대조 시트를 만든다 |
| `wog_trace.py` | 물체 단위로 옆면을 투영해 깊이 단계 SVG를 만든다. 칠 선, 홈, 원·호 맞춤, 총구 끝면, 다른 SVG 붙이기(`graft`) |
| `wog_auto.py` | `init`·`dims`·`derive`·`build`·`state`·`anim-spec`·`compare`·`compare-art` 명령 |
| `metal_tone.py` | 금속 마감 사다리(`parkerized`, `blued`) |
| `legacy_anim.py` | `anim_spec.json`에서 텍스처(`art`), Def·아이콘·클립(`defs`), 검수 문서(`brief`)를 만든다 |
| `graph_defs_common.py` | 파츠 Def XML 쓰기(`layers`, `liftedLayers`, 탄창 탄 쌓기, 부모 연결) |
| `publish_textures.py` | 원본 크기 그림을 게임 배율(0.4배)로 줄여 `Textures/`에 쓴다. `--check`는 둘이 맞는지만 본다 |
| `check_art.py`, `selftest.py` | 그림 검사, 도구 자체 시험 |

---

## 3. 한 총을 전환하는 순서

```
S0 준비 → S1 자료 조사·작동 부품 목록 → S2 모델 확인 → S3 지도 초안(init)
→ S4 지도 고치기 → S5 build → S6 그림 검수 → S7 anim-spec → S8 legacy_anim
→ S9 검사(check_art·selftest·게임) → S10 기록·커밋
```

들어 올린 볼트 같은 다른 상태 그림이 필요하면 S5 다음에 §5의 `state`를 돈다.

### S0. 준비

- §1-2의 대응표(`ModularWeapon_WOG_Conversion.md` §1-2)에서 모델 이름과 일치 정도(일치·근사·없음)를 확인한다.
- 모델 키가 `keys.txt`에 있는지, 구형 PNG가 있는지 본다.
- 모델을 푼다: `python3 -P ArtSource/LegacyGraph/wog_extract.py <model> --out <scratch>/wog/<model>`.

### S1. 자료 조사와 작동 부품 목록

**형상이나 동작을 바꾸기 전에 반드시 한다.**

1. 작동 방식을 자료로 확인한다: 무엇이 움직이는지, 어느 축으로 도는지, 얼마나 물러나는지, 무엇이 함께 가는지.
2. 형식(머스킷형·참호형·저격형 등)과 장비(띠, 가늠자, 조준경, 착검 장치)를 확인한다. 구형 그림·설명문과 모델이 다르면 사용자에게 어느 쪽으로 갈지 묻는다(M1897 참호형, M1895 머스킷형, M1903A4 scant 총대는 이렇게 정했다).
3. 작동 부품 목록을 표로 만든다.

   | 부품 | 움직임(종류, 거리·각도, 축) | 모델 물체 | 근거 |
   |---|---|---|---|

   - 움직임 종류는 엔진의 동작 이름(BoltCarrier, BoltHandle, ChargingHandle, Trigger, Hammer, Lever)으로 적는다.
   - 가려져서 안 보이는 부품도 "고정(가려짐)"으로 적는다(M1897 탄 운반판, M1895 잠금 블록).
   - 거리·각도는 모델에서 잰다. 예: 배출구를 다 여는 거리, 클립 가이드를 지나는 거리, 노리쇠 홈 깊이.
4. 출처는 마크다운 링크로 결과 절에 남긴다. 사진·도판은 저장소에 넣지 않는다. 도판에서 잰 경우 변환식(축척, 원점)을 기록한다(Pedersen: 캔버스 x = 100 + (도판 x − 200.7) × 5.03).

### S2. 모델 확인

- 축: 앞, 위, 보는 쪽. 모델마다 다르다. M1903은 앞 = −x(값이 작을수록 뒤), 위 = y, 보는 쪽 = z다. 자동 판정(`detect_axes`)은 아래로 달린 부품(방아쇠 뭉치·탄창·개머리판)이 있는 쪽을 아래로 본다.
- 분해 복사본(`_in`, `_out`, `_cut`, `_assembly_`), 선택 부품(`custom_`), 효과(`fire_muzzle`, `gas_anim`, `case_fired`), 로고판(`wg_sign`)을 뺀다. 필요한 선택 부품(참호형 덮개, 조준경)만 넣는다.
- 분해 위치에 떠 있는 물체가 있는지 본다(M1903A4 조준경 받침이 6 cm 떠 있었다) → `moves`.
- 한 메시에 붙은 부품이 있는지 본다(M1903 볼트 손잡이가 볼트 메시의 일부) → `pieces`.
- 이름이 실제 기능과 다른 물체를 적는다(M1 `operating_rod_handle`).

### S3. 지도 초안

```
python3 -P ArtSource/LegacyGraph/wog_auto.py init <Family> --wog <scratch>/wog/<model> --model <model> --finish blued|parkerized --out <draft.json>
```

- 이름 사전으로 물체를 파츠에 묶고, 남은 물체는 가장 가까운 물체의 파츠에 넣는다(`auto.unnamed`, `auto.review`에 적힌다).
- 같은 모델을 쓰는 파생형은 원형의 지도에서 시작한다(M1903A4 ← M1903, Pedersen ← M1903).

### S4. 지도 고치기

`auto.review`, `auto.derive_review`를 보고 `map`과 `trace.parts.*.objects`를 고친다. 손으로 고친 내용은 `auto.hand`에 적는다. 키는 §4에 모두 있다.

자주 하는 수정:
- 움직이는 부품을 자기 그룹으로 옮긴다(레버, 공이치기, 펌프 손잡이, 장전 손잡이).
- 목재·금속 오판을 고친다. 손으로 정한 물체는 `auto.unnamed`에서 빼서 구형 그림 재질 판정이 덮어쓰지 않게 한다.
- 맞닿은 부품이 같은 색으로 붙으면 `hand_levels`로 단계를 떼어 놓는다.

### S5. build

```
python3 -P ArtSource/LegacyGraph/wog_auto.py build <Family> --wog <scratch>/wog/<model> --model <model> --work <scratch>/auto/<work> --map <고친 지도> --finish blued|parkerized
```

- 순서: `dims` → `svg_scaffold` → `derive`(자동 보정) → `wog_trace`(투영) → `svg_extract`(내보내기).
- **`build`는 `ArtSource/<Family>Vector/dimensions.json`을 덮어쓴다.** 돌리기 전에 복사해 두고, 끝나면 되돌린다. 투영 그림이 쓰는 치수표는 `wog/<family>_traced_dimensions.json`이다.
- 출력: `<work>/wog_map.json`(자동 보정이 채운 지도), 투영 SVG, 그룹별 PNG.
- 미리보기: `<work>`의 그룹 PNG를 `trace.draw_order` 순서로 합성해 본다. `graft`로 붙인 그룹은 순서에 따로 넣어야 보인다.

### S6. 그림 검수

- 구형 그림과 나란히, 그리고 부분 확대로 본다: 부품이 빠지지 않았는지, 같은 색으로 붙은 부품, 칠 선 모양, 원형 부품이 원인지, 총구 끝면이 곧은지.
- 문제가 있으면 S4로 돌아가 지도를 고친다. 투영 SVG를 손으로 고치지 않는다. 다시 빌드하면 사라진다.

### S7. anim-spec

```
python3 -P ArtSource/LegacyGraph/wog_auto.py anim-spec <Family> --work <scratch>/auto/<work> --model <model> --wog <scratch>/wog/<model> --spec <지금 anim_spec 사본> --out <새 spec>
```

- 하는 일:
  - 투영 SVG와 치수표를 `ArtSource/<Family>Vector/wog/`로 복사한다.
  - 움직이는 그룹에 역할을 준다(bolt·op_rod·charging_handle → BoltCarrier/ChargingHandle, handle·knob → BoltHandle, trigger, hammer, lever, magazine).
  - 고정 그룹은 그리는 순서대로 묶어 가장 큰 묶음을 `body`, 나머지를 `fixed_N`으로 한다.
  - 점(총구, 배출구, 탄창 입구, 손, 장전점)과 회전축을 새 캔버스로 옮긴다. 총구·손잡이·방아쇠 회전축은 그림에서 다시 잰다. 지도의 `pivots`는 모델 물체 중심을 회전축으로 쓴다.
  - `bolt_lifted` 그룹이 있으면 `lifted` 파츠로 두고, 손잡이 머리 점 `action_hand_lifted`를 잰다(§5).
- **새 spec 출력을 그대로 쓴다.** 옛 점을 옛 좌표로 붙여 넣으면 기준선(`bore_kra_y`)이 바뀐 만큼 어긋난다(Pedersen에서 −18 px).
- 그다음 손으로 정했던 것을 다시 넣는다: 손으로 옮긴 점, 설명문(EN/KO), `travel_cm`, `allowHoles`.
- 이미 `lifted` 파츠가 있는 spec을 바탕으로 다시 돌리면 닫힌 손잡이가 볼트 파츠로 합쳐진다. 그 경우 바꾼 항목만 옮겨 넣는다.
- 바뀐 지도 `<work>/wog_map.json`을 `ArtSource/<Family>Vector/wog_map.json`으로 복사한다.

### S8. legacy_anim

```
PYTHONUTF8=1 python -I -B ArtSource/LegacyGraph/legacy_anim.py art <Family>
PYTHONUTF8=1 python -I -B ArtSource/LegacyGraph/legacy_anim.py defs <Family>
PYTHONUTF8=1 python -I -B ArtSource/LegacyGraph/legacy_anim.py brief <Family>
```

- `art`: 텍스처와 `review/`(조립, 자세별 그림, 구형 대조)를 만들고 `check_art`를 돈다.
- `defs`: 파츠·프레임 Def, 아이템 아이콘(`_Assembled.png`), 클립(Cycle, Reload), 번역을 쓴다.
- `brief`: `Docs/LegacyGunAnimation/<Family>.md/.png`에 점과 파츠를 그린 검수 문서를 쓴다.
- Windows 파일 잠금 오류(`OSError: [Errno 22]`)가 가끔 난다. 같은 명령을 다시 돌리면 된다.

모딩하지 않는 총은 `art` 앞뒤로 고정 부품을 합친다.

```
PYTHONUTF8=1 python3 -P ArtSource/LegacyGraph/merge_fixed.py <Family>
PYTHONUTF8=1 python -I -B ArtSource/LegacyGraph/legacy_anim.py art <Family>
PYTHONUTF8=1 python3 -P ArtSource/LegacyGraph/merge_fixed.py <Family> --defs
```

- 첫 명령은 분리된 부품의 Def·클립이 이미 있어야 한다(`art`·`defs`를 한 번 돌린 뒤). 어느 자세에서도 보이지 않는 도형은 `drop`으로 간다.
- `anim-spec`이나 총별 spec 스크립트를 다시 돌리면 부품이 분리된 상태로 돌아가므로 위 순서도 다시 돌린다.
- 고정 그림이 세 장 이상 남으면 `auto.shapes`로 도형이 어느 부품인지 보고 `anim_spec.json`의 `parts`를 실제 부품 단위로 고쳐 묶는다. 순서가 엇갈리는 도형은 `cuts`(상자 안만 그림)와 `front_boxes`(앞 그림에 한 번 더 그림)로 푼 뒤 `art`와 `--defs`만 돌린다. 예: 카빈 두 총, M1897.

### S9. 검사

| 검사 | 명령 | 기준 |
|---|---|---|
| 그림 | `legacy_anim art`에 포함 | 실패 0. 구형 실루엣 IoU는 참고값(형식이 다르면 낮다) |
| 게임 그림 | `python3 -P ArtSource/LegacyGraph/publish_textures.py <Family> --check` | 차이 0 |
| 도구 | `PYTHONUTF8=1 python -I -B ArtSource/LegacyGraph/selftest.py` | 실패 0 |
| 게임 | 아래 | FAIL 0, `COMPLETE`, PASS 수가 줄지 않음(줄면 이유를 적는다) |

게임 검사(PowerShell):

```powershell
& ./Source/Tests/ModularGraph/Start-Checks.ps1 -RuntimeRoot .codex-staging/ModularGraph/<이름>
```

```powershell
& ./Source/Tests/Wait-Game17Host.ps1 -RuntimeRoot "<절대 경로>/.codex-staging/ModularGraph/<이름>" -TimeoutSeconds 560
```

- C#은 소스에서 스테이징으로 빌드된다. 저장소의 `Assemblies/Helodrace.dll`은 바꾸지 않는다.
- 결과: `Evidence/checks.txt`에서 `^PASS`, `^FAIL` 수와 `^COMPLETE`(대소문자 구분)를 센다. `Player.log`에서 그 총의 오류를 찾는다.
- `Wait-Game17Host.ps1`이 "recorded PID belongs to another process"로 멈추면 게임은 계속 돈다. 몇 분 뒤 `checks.txt`를 직접 읽는다.
- 이 작업과 무관하게 가끔 실패하는 검사가 있다. 같은 작업 트리로 다시 돌려 통과하면 무관한 실패로 기록한다:
  - "A scoped rifle fires aimed single shots after settling for two seconds"(M16A2+TA11)
  - "The colonist walks to the bench and the graph modding window opens there"
- 스테이징 폴더는 쌓인다. 지울 때는 사용자에게 먼저 묻는다.

### S10. 기록과 커밋

- `ModularWeapon_WOG_Conversion.md` 끝에 `#### <총> W 전환 결과 (YYYY-MM-DD)` 절을 쓴다. 내용:
  - 사용자 지시와 결정
  - 자료 조사(출처 링크)
  - 작동 부품 목록
  - 대응 지도 수정
  - 도구 보완
  - 결과(파츠 순서, 정한 점, 설명문 변경)
  - 검사 수치(실행 이름 포함)
  - 남은 것(G3 사용자 검수 여부 포함)
- §1-2 표의 그 총 행을 고친다.
- 커밋 전에 `git diff --cached --name-only`로 자기 파일만 올라갔는지 본다. 올리지 않는 것: `Assemblies/Helodrace.dll`·`.pdb`, 사용자가 고치고 있는 Source·Defs·Languages, `obj/`, 저장소 밖 자료.
- 쓰지 않게 된 텍스처(옛 Lower·Upper 등)는 지운다.

---

## 4. `wog_map.json` 키

### 4-1. 위 단계

| 키 | 뜻 | 예 |
|---|---|---|
| `model`, `source` | 모델 이름, 출처 | `springfield_m1903` |
| `root` | 조립 상태 하위 트리 경로 | `m1_garand_hd/receiver` |
| `exclude`, `exclude_exact` | 뺄 물체(부분 일치 / 정확히 일치) | `custom_`, `_cut`, `wg_sign` |
| `axes`, `units_cm` | 앞·위·보는 쪽 축과 단위 | |
| `align`, `breech`, `bore` | 총열 뒤끝을 `CHAMBER_X, BORE_Y`에 맞춘다. 보어 높이 기준 물체 | M1897은 `barrel_trench_gun` |
| `map` | 그래프 그룹 → 모델 물체 목록 | |
| `pieces` | 한 물체의 면을 좌표 조건으로 잘라 새 이름의 물체로 만든다 | M1903: 보는 쪽으로 1.1 cm 넘게 나온 볼트 면 → `bolt_handle` |
| `moves` | `{물체: [앞, 위, 보는 쪽] cm}`. 분해 위치의 물체를 제자리로 옮긴다. 없는 이름이면 멈춘다 | M1903A4 받침 −5.95 cm |
| `stretches` | `[{objects, axis, above_cm 또는 below_cm, by_cm}]`. 축(`forward`·`up`·`toward_viewer`)의 한 값을 넘는 끝부분만 `by_cm`만큼 옮겨 길이를 바꾼다 | M700 총열 22.8→24인치 |
| `bends` | `[{objects, knee_up, cut_up, extend, angle_deg, pivot_forward}]`. 모델에 없는 변형을 만든다: 무릎(`knee_up`) 아래를 `extend`만큼 늘이고(`cut_up` 아래 바닥판은 그대로 내림), 무릎 아래를 앞으로 꺾는다 | M2 카빈 30발 굽은 탄창 |
| `turns` | `[{objects, about: [위, z], deg}]`. 물체를 총열 축 둘레로 돌린다. 양수면 가까운 쪽이 올라온다. `pieces`로 자른 이름이 아니라 원래 물체 이름을 쓴다 | 들린 볼트 |
| `states` | 이름 붙은 다른 상태(§5) | `bolt_lifted` |
| `pivots` | `{파츠: 물체}`. 물체 중심을 회전축으로 쓴다(`anim-spec --wog` 필요) | M1897 공이치기 `hammer_pin` |
| `hand_levels` | `{물체: 단계}`. 잘린 물체의 최상 단계 상한, 아니면 평면 단계 | M1897 총열 2 |
| `hand_slices` | `{물체: [z_near, z_far]}`. 자동 판정이 놓친 두꺼운 벽 층 범위 | BAR `frame` [1.14, −1.26] |
| `hand_order` | `[[아래, 위], ...]`. 그리는 순서를 손으로 고정한다. 앞 벽의 구멍으로만 보이는 움직이는 부품을 그 벽 아래에 둘 때 쓴다 | 리시버 벽 배출구 뒤의 노리쇠 |
| `hand_paint` | 목재 칠 선 손 설정(§4-3) | |
| `auto` | 도구 기록: `unnamed`, `review`, `derive_review`, `hand`(손으로 고친 내용) | |

### 4-2. `trace`

| 키 | 뜻 |
|---|---|
| `materials` | 재질별 6색 사다리, 먼 쪽(어둠)부터. metal, wood, brass, copper, clip |
| `finish` | `parkerized` 또는 `blued`(금속·클립 사다리) |
| `parts.<그룹>` | `material`, `objects`(물체별 재질), `tip`(탄두 구리 구간), `cylinder`(원통 단색) |
| `split` | 큰 메시를 가까운 벽 / 먼 벽(`_inner`)으로 나눈다. 연결 조각 단위, 보어 평면을 0.3 cm 넘게 걸친 조각만 면 단위로 자른다 |
| `slices` | 두꺼운 고정 금속을 0.4 cm 층으로 잘라 홈이 드러나는 층과 벽 층만 남긴다 |
| `order`, `draw_order` | 깊이 투표가 틀린 쌍의 순서 / 그룹을 그리는 순서 |
| `cut_behind` | 감싸는 메시(가스 실린더 등) 뒤로 들어간 부분을 자른다 |
| `groove` | 움직이는 막대가 지나는 고정 파츠 면에 홈 바닥을 칠한다 |
| `flat_levels` | 맞닿은 같은 색 물체를 단계로 뗀다 |
| `paint` | 목재 칠 선 다각형 안팎의 단계 |
| `fit_arcs` | 짧은 면이 이어진 구간을 원·타원 호로 바꾼다 |
| `square_muzzle` | 총구 끝면을 수직으로 세운다 |
| `redraw` | 손으로 맞춘 경로(다시 투영해도 유지) |
| `graft` | 다른 SVG의 도형을 그림에 붙인다(§4-4) |

### 4-3. 목재 칠 선 (`hand_paint`)

- `share`: 경계를 열마다 목재 위 끝 + share × 높이에 둔다. 구형 그림의 칠 선이 쓸모없을 때 쓴다(BAR 0.45).
- `follow: "top"`: 목재 윗선을 σ 30 px(`follow_sigma_px`)로 부드럽게 한 다음, 나무 조각마다(40 px 넘는 틈으로 나눔) 그 밑에 일정한 깊이를 직선으로 맞춘다. 칠 선이 윗선을 따라가면서 흔들리지 않는다(M1895, BAR).
- `extend: true`: 칠 다각형을 나무 양 끝까지 늘린다. 밝은 띠가 중간에 끊기지 않는다(M1895 앞총대).
- `objects`: `{물체: {"levels": [...], "recess": {...}}}`. 물체마다 단계를 다르게 하거나, 멜빵 홈 벽처럼 패인 곳을 어둡게 한다(`recess`: `cm` 깊이, `span_px`, `level`).

### 4-4. 붙이기 (`trace.graft`)

모델에 없는 부품(옛 그림의 권총 손잡이·접이 개머리판, 도판에서 그린 Pedersen 장치)이나 다른 상태 그림을 붙인다.

| 키 | 뜻 |
|---|---|
| `part` | 새 그룹 id |
| `svg` | 원본 SVG(저장소 경로) |
| `shapes` | 가져올 도형 id 목록 |
| `group` | 대신 그룹 하나를 통째로 가져온다. id에 접두를 붙이고 경로·원을 옮긴다 |
| `dims` | 원본 SVG의 치수표. 두 캔버스의 `BUTT_X`·`BORE_Y` 차이만큼 옮긴다 |
| `after` | 이 그룹 다음에 그린다 |
| `butt_x`, `bore_y` | `dims`가 없을 때 원본 SVG의 개머리판 끝 x와 보어 y |
| `materials` | 붙인 도형의 색을 맞출 재질 사다리(기본은 전부). 원본 색은 가장 가까운 사다리 색이 된다 |
| `spread` | 재질 이름. 원본 그림의 색을 어두운 것부터 그 재질의 단계에 고르게 펼친다(옛 그림의 밝은 회색들이 한 단계로 뭉치지 않게) |

경로 이동(`_move_path`)은 절대 명령(M L H V C S Q T A Z)만 받는다. 호의 반지름·플래그는 그대로 두고 끝점만 옮긴다. 상대 명령이 있으면 멈춘다.

---

## 5. 다른 상태 그림 (`states`)

같은 모델을 바꿔 다시 투영해 다른 자세의 그림을 만든다. 첫 사례는 볼트액션의 들어 올린 볼트다(M1903, M1903A4, 2026-12-18).

상태에는 `pieces`(돌린 뒤에 자를 조각)와 `map`(그 조각이 들어갈 그룹)도 적을 수 있다. `drop_pieces`로 비게 된 그룹과 그 그룹의 `hand_order`는 상태 그림에서 저절로 빠진다(M700).

### 5-1. 순서

1. **근거와 부품 목록.** 무엇이 돌고 무엇이 그대로인지 모델 물체 단위로 정한다. M1903:

   | 부품 | 들어 올릴 때 |
   |---|---|
   | `bolt`(손잡이 포함) | 총열 축(위 14.652, z 0) 둘레로 90° |
   | `cocking_piece`, `striker`, `firing_pin_sleeve` | 돌지 않고 0.94 cm 뒤로(노리쇠 뒤끝 경사 홈 깊이, 모델에서 잼) |
   | 뒷덮개·안전장치·고정쇠, 추출기·고리·배출기 | 그대로 |

2. **지도에 상태를 적는다.**

   ```json
   "states": {
     "bolt_lifted": {
       "group": "g_sprmthree_bolt",
       "turns": [{"objects": ["bolt"], "about": [14.652, 0.0], "deg": 90}],
       "moves": {"cocking_piece": [-0.94, 0, 0], "striker": [-0.94, 0, 0], "firing_pin_sleeve": [-0.94, 0, 0]},
       "drop_pieces": ["bolt"]
     }
   }
   ```

   - `group`: 상태 그림에서 가져올 그룹
   - `drop_pieces`: 돌린 물체에서 자르던 `pieces`(손잡이)를 끈다. 돌린 몸통에 손잡이가 붙은 채로 그려진다.

3. **상태를 투영한다.**

   ```
   python3 -P ArtSource/LegacyGraph/wog_auto.py state <Family> bolt_lifted --wog <모델> --model <model> --work <scratch>/auto/<state work> --map <지도> --finish blued
   ```

   - 결과: `ArtSource/<Family>Vector/wog/<family>_bolt_lifted.svg`, `_dimensions.json`
   - 본 그림의 `dimensions.json`은 되돌려 둔다.

4. **본 그림에 붙인다.** 지도 `trace.graft`에 넣고 본 그림을 다시 `build`한다.

   ```json
   {"part": "g_sprmthree_bolt_lifted", "svg": "ArtSource/SprMThreeVector/wog/sprmthree_bolt_lifted.svg",
    "group": "g_sprmthree_bolt", "dims": "ArtSource/SprMThreeVector/wog/sprmthree_bolt_lifted_dimensions.json",
    "after": "g_sprmthree_bolt_handle"}
   ```

   - 상태 그림의 캔버스가 더 클 수 있다(손잡이가 위로 섬: 2857×684 대 2856×527). `dims`의 기준선 차이로 맞춘다.

5. **S7~S9를 돈다.** `anim-spec`이 `bolt_lifted`를 `lifted` 파츠로 둔다.

### 5-2. 생성기와 게임이 하는 일

| 위치 | 동작 |
|---|---|
| `anim-spec` | `bolt_lifted` → `{"lifted": true}`. 닫힌 손잡이 파츠는 BoltHandle 대신 BoltCarrier(회전하지 않고 볼트와 함께 감). 들린 그림의 가장 높은 점 + 5 px를 `action_hand_lifted`로 둔다 |
| `legacy_anim` | `lifted` 파츠는 기본 조립과 아이템 아이콘에서 뺀다. Def에는 `liftedLayers`(BoltCarrier)로 쓴다. 검수 자세 `bolt_lifted`를 더하고, `bolt_back`은 들린 볼트를 뒤로 민다. Cycle 클립에서 오른손이 `action_hand_lifted` 높이까지 올라간다 |
| `GraphWeaponPartDef.liftedLayers` | 따로 둔 목록이라 개조 창·외곽선·아이콘은 그리지 않는다. 층마다 texPath·offset·size가 있어야 하고 동작은 BoltCarrier여야 한다(ConfigErrors) |
| `GraphWeaponWorldRenderer.Place` | `pose.boltLift ≥ 0.5`(`LiftedFrom`)이면 그 파츠의 BoltCarrier·BoltHandle 층 대신 들린 층을 그린다 |
| 게임 검사 | 들린 층이 하나 있고 텍스처가 있으며, Cycle 클립의 lift가 0.5를 넘는지 본다 |

---

## 6. 색과 마감

- 금속 사다리(`metal_tone.py`): 색상 190–250°, 채도 0.35 미만, 명도 0.55 미만인 색만 바꾼다.
  - `parkerized`: 채도 ×0.25 → `#1e1f21…#57595d`
  - `blued`: 채도 ×0.55, 명도 ×0.9 → `#1a1c1f…#4b5057`
- 목재: 호두나무 사다리 `#5c3a29`→`#a06951`. 구형 그림 색이 달라도 모델 재질을 따른다(BAR, 사용자 결정).
- 맞닿은 부품은 한 단계 이상 차이 나야 한다. 같은 색으로 붙으면 `hand_levels` 또는 `flat_levels`로 뗀다.
- 패인 곳(멜빵 홈 벽, 홈 바닥)은 어둡게 한다(`recess`, `groove`).

---

## 7. 자주 생긴 문제와 해결

| 문제 | 원인 | 해결 |
|---|---|---|
| 위에서 본 그림이 나옴 | 축 판정이 양각대 폭을 높이로 봄 | `detect_axes`가 아래로 달린 부품 쪽을 아래로 본다(BAR) |
| 손잡이만 돌고 줄기는 그대로 | 손잡이가 볼트 메시의 일부 | `pieces`로 자른다(M1903) |
| `turns`가 "모델에 없는 물체"로 멈춤 | `pieces`로 자른 이름을 씀 | 원래 물체 이름을 돌리고 `drop_pieces`로 조각을 끈다 |
| 부품이 공중에 뜸 | 모델이 분해 위치에 둠 | `moves`(M1903A4 조준경) |
| 두 부품이 한 덩어리로 보임 | 같은 깊이 단계 | `hand_levels`(M1903A4 링·받침, M1897 총열) |
| 칠 선이 울퉁불퉁하거나 변곡점이 많음 | 칠 선이 목재 윗선의 잔떨림을 따름 | `hand_paint.follow: "top"`(부드러운 윗선 + 직선 깊이) |
| 밝은 띠가 중간에 끊김 | 칠 다각형이 나무 끝까지 가지 않음 | `hand_paint.extend` |
| 점이 엉뚱한 곳에 있음 | 옛 점을 옛 좌표로 옮김 | `anim-spec`의 새 출력을 쓴다 |
| 붙인 그룹이 미리보기에 없음 | 합성 순서에 빠짐 | 미리보기 순서에 직접 넣는다 |
| 아이템 그림 맞춤 검사 실패 | 아이콘 캔버스가 좁음(BAR) / 들린 볼트까지 아이콘에 그림(M1903) | 아이콘 캔버스를 모든 텍스처에 맞춘다 / `lifted` 파츠를 아이콘에서 뺀다 |
| 열린 자세에서 구멍 검사 실패 | 실물에서도 비치는 구멍 | `allowHoles`에 상자와 이유를 적는다(BAR 가스 구멍, M1895 레버 홈) |
| 호를 붙이니 경로가 깨짐 | 정규식 이동이 호 플래그까지 옮김 | `_move_path`(끝점만 옮김) |
| `dimensions.json`이 바뀜 | `build`가 덮어씀 | 빌드 전에 복사, 뒤에 되돌림 |
| `OSError: [Errno 22]` | Windows 파일 잠금 | 다시 돌린다 |

---

## 8. 남은 것

- 모든 전환 총은 G3 사용자 검수(게임 안 실제 크기, 애니메이션 끝 자세)가 아직이다.
- 애니메이션은 `legacy_anim`의 임시 동작이다.
- 다음 전환 후보: M1919A6, M60E3. Henry는 모델 형식 결정이 필요하다. M1·Thompson·M3A1은 사용자 지시로 나중에 한다.
