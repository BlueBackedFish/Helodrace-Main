# 로우폴리화 작업 플로우 (War Thunder → 16px 블록풍)

War Thunder OBJ를 `low-poly-m3a3-bradley`(Blockbench)와 같은 문법의 로우폴리 모델로 바꾸고, 부품을 서로 이식한다.
게임용 RimThunder식 렌더(`../VehiclePipeline`)와는 별개의 화풍이다. 그쪽 결과나 규칙을 덮어쓰지 않는다.

같은 원본(해시) + 같은 레시피 + 같은 `spec.json` = 같은 결과. 손으로 메시를 고치지 않고 레시피만 고친다.

## 대조에서 얻은 규칙

근거 수치는 `pairs/m3a3_bradley.report.json`, 적용값은 `spec.json`에 있다.

| 항목 | 참조 모델 실측 | 적용 |
|---|---|---|
| 축척 | 바퀴 배치 기준 0.88배. 폭 0.86, 높이 0.85, 차체 길이 0.92로 축마다 다름 | 실물 1 m = 0.875 unit, 세 축 동일 |
| 텍스처 | 1 unit당 16px, 보간 없음 | 모든 면을 16px 격자로 다시 굽는다 |
| 색 | 면 방향별 음영 없음. 부품마다 한 톤, 가까운 올리브 톤 약 10개 | 역할별 톤, 팔레트 번호로 저장 |
| 작은 디테일 | 볼트·손잡이·이음선·그릴은 형상이 아니라 1~2px 그림 | 작은 조각은 버리지 않고 픽셀로 옮긴다 |
| 원통 | 보기륜 16각, 드럼 12각, 연막탄 8각 | 지름 0.45 이상 16, 0.15 이상 12, 그 외 8 |
| 삼각형 | 22,070 (원본 223,389) | 차량 24,000 이하, 부품 400 이하 |

## 조각마다 하는 판단 (`blender_ops.py`)

위에서부터 처음 맞는 것을 쓴다.

1. 렌즈·광학창 재질 → 뒤 면에 그 색으로 칠한다.
2. 너무 작음, 손잡이처럼 가는 막대·고리, 바탕에 붙은 얇은 판 → 픽셀.
3. 밖에서 보이지 않음 → 뺀다.
4. 둥글면 `lathe`, 상자에 가까우면 `box`, 볼록하면 `hull`.
5. 나머지는 `reduce`: 평면 병합 후 원본과의 거리가 허용값을 넘지 않는 만큼만 줄인다.
6. 궤도는 `track`: 두꺼운 블록과 얇은 블록을 번갈아 잇는다.

## 새 차량

```powershell
cd ArtSource/LowPolyPipeline
python lowpoly.py build recipes/<차량>.json
python lowpoly.py parts models/<차량>/model.json "^hatch"
python lowpoly.py render models/<차량>/compare.png models/<차량>/model.glb models/m3a3_bradley/model.glb
```

1. `recipes/xm8.json`을 복사해 원본 경로·sha256·앞/위 축만 바꾸고 빌드한다. 대부분은 여기서 끝난다.
2. 그림을 보고 어색한 부품만 `rules`에 적는다. 이름이 실제 부품과 다를 수 있으니 `parts`의 좌표로 확인한다.
3. 그릴은 `regions`에 상자 범위와 줄무늬를 적는다.
4. 포탑이 돌아야 하면 `rigs`에 회전축과 그룹을 적는다. **이 저장소의 M3A3 회전축은 눈대중 값이라 애니메이션 전에 확인해야 한다.**
5. 오류 0, 경고는 하나씩 눈으로 확인한다.

`rules`의 키는 부품 ID(`그룹#조각번호`)에 대한 정규식이고, 뒤에 적은 것이 앞의 것을 덮는다.

| 값 | 뜻 |
|---|---|
| `op` | `box` `hull` `lathe` `reduce` `track`, 그룹 전체는 `box_group` `hull_group` `lathe_group` |
| `drop` / `keep` | 뺀다 / 작아도 형상으로 남긴다 |
| `tone` `ramp` `role` | 톤 번호 / 색 계열 / 역할 |
| `border` | 테두리 1px의 톤 차이 |
| `tolerance` `budget` | `reduce` 허용 오차 / 삼각형 한도 배수 |

## 부품 이식

`grafts/m3a3_test.json`이 예시다(참조 모델의 조준경, XM8의 기관총, 같은 차량 부품의 좌우 반전).

```powershell
python lowpoly.py graft grafts/<이름>.json
```

어디서 가져오든 이 순서를 거치므로 화풍이 맞춰진다: 축척 통일 → 격자 맞춤 → 바탕에 앉힘 → 16px로 다시 굽기 → 바탕과 1~3톤 차이가 나게 이동.

| 값 | 뜻 |
|---|---|
| `from` | `{model, parts}`(이 도구의 모델) 또는 `{gltf, nodes/bones, source_scale}`(외부 모델) |
| `real_length` | 축척을 모르는 모델: 가장 긴 변의 실제 길이(m). 축척 정보가 없으면 거부한다 |
| `to` | `[x, y]`면 그 자리의 바탕 위에 앉힌다. 세 번째 값은 그 높이 아래의 면만 찾는다 |
| `seat: false` | 경사면·측면용. `anchor`를 `to`로 그대로 옮긴다 |
| `yaw` `mirror` `raise` `rig` | 회전(도) / 좌우 반전 / 높이 보정 / 소속 회전축 |
| `remove` `remove_box` | 자리를 비울 부품: 정규식 / 상자 안에 완전히 들어오는 것 전부 |

War Thunder 부품은 먼저 그 차량을 `build`한 뒤 `model`로 가져온다. 원본 메시를 바로 붙이지 않는다.

**오류(실패 처리):** 떠 있음, 35% 넘게 묻힘, 바탕과 톤이 같거나 너무 다름, 픽셀 밀도 다름, 팔레트 밖 색.
검사는 접촉·축척·색을 본다. 부품이 그 자리에 있는 것이 자연스러운지는 그림으로 확인한다.

## 다른 참조 모델로 규칙을 다시 잡을 때

`pairs/m3a3_bradley.json`처럼 서로 대응하는 부품을 적고 `python lowpoly.py analyze pairs/<이름>.json`을 실행한다.
보고서를 보고 `spec.json`을 직접 고친다(자동 반영하지 않는다). `spec.json`을 바꾸면 모든 차량과 이식 결과를 다시 만든다.

`check <model.json> --pair <pair.json>`의 윤곽 일치도는 `source_vs_reference(ceiling)`와 비교해 읽는다.
원본과 참조 모델의 형상 자체가 달라 참조 대비 값은 그 근처가 한계다.

## 결과 (2026-12-22)

| | 삼각형 | 오류 | 윤곽 일치도(옆/앞/위) |
|---|---|---|---|
| M3A3 | 18,451 | 0 | 원본 대비 0.96 / 0.95 / 0.98, 참조 대비 0.80 / 0.83 / 0.89 (한계 0.79 / 0.81 / 0.89) |
| XM8 (부품별 조정 없음) | 16,365 | 0 | 측정 안 함 |

남은 차이:
- 참조 모델은 사람이 큰 면을 정리해서 더 단순하다. 여기서는 원본의 판 나눔이 남아 차체·포탑 면이 더 잘게 나뉜다.
- 해치 안쪽과 포탑 바구니에 뾰족한 조각이 일부 남는다.
- 전조등·후미등의 주황·빨강은 원본 재질로 구분되지 않아 흰색 한 가지다.
- XM8 포신 끝의 제퇴기가 삼각형 한도를 넘는다(1,689).
- Blockbench에서 여는 것과 게임 안 표시는 확인하지 않았다.

`models/`와 `cache/`는 다시 만들 수 있고 외부 모델의 형상이 들어 있어 커밋하지 않는다.

```powershell
python -m unittest discover -s ArtSource/LowPolyPipeline/tests
```
