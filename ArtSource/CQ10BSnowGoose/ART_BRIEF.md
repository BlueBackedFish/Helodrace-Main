# 차량 아트 작업 기록 — MMIST CQ-10B SnowGoose ("Bravo")

## 자료와 목표

- 요청 형식: CQ-10B. 패러포일을 쓰는 CQ-10A와 달리 무동력 오토자이로 로터로 양력을 얻는 자력 이륙형이다.
- 원본 3D/청사진: **없음**. 2026-11-25 검색에서 공개 3D 모델·3면도를 찾지 못해 `build_model.py`로 직접 모델링했다(원본 면 없음).
- 참고 자료(저장소에 복사하지 않음):
  - MMIST CQ10B 제품 페이지(2017 아카이브): https://web.archive.org/web/20170719084527/http://www.mmist.ca/pg_ProductsSnowGooseAircraftCQ10B.php — CQ-10B 실물 사진 2장(정면 3/4). 마스트·로터 헤드·후방 지지대·프로펠러 가드 링·스키드 다리 배치의 근거.
  - Wikimedia Commons `MMIST CQ-10A Snow Goose '11' (26773697244).jpg` — CQ-10A 박물관 기체 측면 하부. 동체 단면, 측면 화물칸 문 3개(양쪽 6개), 스키드·완충기 배치의 근거.
  - Wikimedia Commons `CQ-10 SnowGoose.jpg` — HMMWV 위의 CQ-10A, 화물칸 구조.
  - Wikipedia / designation-systems.net: 길이 2.9 m, Rotax 914 추진식, 화물칸 6개.
- 좌표: 앞 −Y, 위 +Z, 왼쪽 +X, m, 지면 z = 0.
- 게임 drawSize / 출력 해상도: 미확인(이번 작업은 3D 모델까지).

## 치수

| 항목 | 값 | 근거 |
|---|---|---|
| 전장(기수~방향타 뒷전) | 2.97 m | 공개 2.9 m |
| 동체 길이 / 폭 / 높이 | 2.50 / 0.78 / 0.80 m | 사진 비율 추정 |
| 동체 하면 높이 | 0.62 m | B형 사진의 스키드 높이 추정 |
| 로터 허브 높이 | 2.40 m | 사진 비율(마스트 ≈ 동체 높이) 추정 |
| 로터 지름 | 7.6 m, 2엽 시소식 | **추정**(공개 값 없음, 같은 무게급 오토자이로 기준) |
| 프로펠러 | 지름 1.16 m, 3엽 추진식 | 지름 **추정**, 사진에서 3엽 확인 |
| 가드 링 지름 | 1.32 m | 사진 비율 추정 |
| 스키드 간격 | 1.60 m | 정면 사진 비율 추정 |

## 부품(오브젝트)

| 오브젝트 | 내용 | 피벗 |
|---|---|---|
| Fuselage | 동체 로프트, 측면 화물칸 문 6, 레일, 지붕 점검판, 기수 센서창·등, 냉각 흡입구, 배기관 | 원점 |
| RotorMast | 유선형 마스트, 후방·전측 지지대, 로터 베어링 하우징 | 원점 |
| Rotor | 허브, 2엽 블레이드(2° 코닝, 끝 빨강) | 로터 허브 (0, 0.02, 2.40) — Z축 회전 |
| PropGuard | 가드 링, 지지대 3개, 방향타 힌지 기둥과 방향타 | 원점 |
| Propeller | 스피너, 축, 3엽 블레이드 | 프로펠러 허브 (0, 1.34, 1.05) — Y축 회전 |
| LandingGear | 스키드 2, 다리 4, 완충기, 측면 보강대, 하부 가로대 | 원점 |

총 1,916면. 색은 사진의 밝은 회색 도장 기준의 임시 재질이며, 게임 스프라이트용 Emission 채색·명도 설계는 아직 하지 않았다.

## 미확인·남은 일

- 로터·프로펠러 지름, 마스트 위치(기체 중앙으로 둠), 방향타 형태는 사진 각도만으로 정했다. 측면/상면 사진이 생기면 다시 맞춘다.
- B형 기수는 사진상 평평한 센서 면이라 A형의 둥근 기수와 다르게 만들었다.
- 게임용 64° 렌더·Emission 채색·256/512 크기 검수·게임 내 확인은 미실시.

## 재생성

```powershell
& 'C:/Program Files/Blender Foundation/Blender 5.1/blender.exe' -b --python-exit-code 1 --python ArtSource/CQ10BSnowGoose/build_model.py
python ArtSource/CQ10BSnowGoose/sheet.py
```

출력: `output/cq10b.blend`, `output/cq10b.glb`, `output/views/*.png`(Workbench 참고 렌더), `output/review_sheet.png`.
