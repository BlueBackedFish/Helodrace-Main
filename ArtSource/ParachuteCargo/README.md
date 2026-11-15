# 낙하산 보급 화물 3D 모델

`build.py`가 Blender에서 모델 4개를 만들고 네 방향 그림을 출력한다. 단위 1 = 게임 1칸, 앞 −Y, 위 +Z, 지면 Z=0, 기준점은 점유 영역 중심이다.

| 모델 | 점유 | 그림 | 용도 |
| --- | --- | --- | --- |
| `HD_CargoBundle` | 1×1 | Main `Textures/Items/Airdrop/HD_CargoBundle_{north,east,south,west}.png` 256px | 낙하산 보급 묶음(`HD_ParachuteCargo`, `HD_SupplyBundle`) |
| `HD_FreeDropBundle` | 1×1 | Main `Textures/Items/Airdrop/HD_FreeDropBundle_{north,east,south,west}.png` 256px | 자유낙하 묶음(`HD_FreeDropCargo`, `HD_FreeDropBundle`) |
| `HDA_HELLVADSCargoPlatform` | 3×5 | Lobos `Textures/Vehicles/HeavyDrop/…` 1280px | HELLVADS 화물 플랫폼 건물 |
| `HDA_HELLVADSCargoLoad` | 3×5 | Lobos `Textures/Vehicles/HeavyDrop/…` 1280px | 강하 중 플랫폼 위 그물 화물 겹침층 |

- **보급 묶음:** 합판 받침과 활주대, 허니컴 패드, FDE 캔버스 화물백과 덮개, 코요테색 웨빙(상면 십자 2줄씩·측면·허리), 네 모서리 현수 D링.
- **자유낙하 묶음:** 낙하산 묶음보다 조금 큰 0.86칸 화물백, 0.98칸 합판 받침과 활주대, 3겹 크래프트 허니컴 완충판과 어두운 칸막이 판, 합판 적재판, 네 모서리 FDE 폼 범퍼, 위 폼 쿠션, 코요테색 웨빙. 낙하산 고리 없음.
- **화물 플랫폼:** 금속 갑판 패널 10장과 이음매, 측면 레일, 결속 고리, 양 끝 브래킷과 견인 러그, 네 모서리 현수 클레비스.
- **그물 화물:** 서로 맞닿은 FDE 화물 상자 두 줄과 위에 올린 코요테색 드럼, 화물 그물.

## 표시 규칙

`IndustrialMachines/PRESENTATION_CALIBRATION.md`를 따른다.
- 점유 긴 변 1칸당 256px. 정사영 크기와 drawSize는 긴 변의 1.5배(게임 1단위당 170.6667px).
- 북·동·남·서는 실제 64° 하향 정사영 카메라다(북쪽 방위 −90°).
- 외곽선은 12px 검은색이고, 여백은 최소 12px이다.
- 고정 RGB Emission만 쓴다. 조명·그림자·AO는 없다.
- 재질 마스크는 없다. 건설 재료로 색이 바뀌지 않는 장비다.

그물 화물 겹침층은 상자 덩어리의 외곽선만 그린다. 그물 줄은 외곽선 없이 위에 겹친다. 줄마다 12px 외곽선을 두르면 굵은 검은 띠가 되기 때문이다.

색(표시 sRGB, 윗면/앞면/옆면):

| 재질 | 윗면 | 앞면 | 옆면 |
| --- | --- | --- | --- |
| FDE 캔버스 | 170,147,110 | 152,130,96 | 139,118,86 |
| FDE 덮개 | 181,158,120 | 160,138,103 | 146,125,92 |
| 코요테 웨빙 | 122,101,71 | 108,89,62 | 99,81,57 |
| 합판 | 203,174,128 | 178,149,106 | 165,137,97 |
| 허니컴 밝은 층 | 204,176,128 | 184,156,111 | 171,145,102 |
| 허니컴 어두운 층 | 178,150,106 | 160,133,93 | 148,123,86 |
| 칸막이 판 | 120,98,68 | 106,86,59 | 98,80,55 |
| FDE 폼 | 196,181,148 | 176,161,129 | 163,149,119 |
| FDE 상자 | 160,136,100 | 141,119,87 | 129,109,79 |
| 플랫폼 갑판 | 150,152,149 | 128,130,127 | 118,120,117 |

## 슬링 고정점과 낙하산

각 모델의 현수 고정점(D링·클레비스)을 각 카메라로 투영해 `registration.json`에 기록한다. `configure.py`가 이 값을 `ParachuteLoadArt` 확장에 쓴다. 기록하는 값은 drawSize, 지면 drawOffset, 네 방향의 고정점이다. 그래서 실행 중 슬링이 그림 위의 실제 고리 위치에서 시작한다.

공용 낙하산 그림 `Canopy.png`는 HELLVADS 캐노피 렌더(`HeavyAirdrop/output/m8/Textures/canopy_east.png`)의 왼쪽 위 낙하산을 잘라 쓴다.

## 재생성

```powershell
& 'C:/Program Files/Blender Foundation/Blender 5.1/blender.exe' -b --python-exit-code 1 --python ArtSource/ParachuteCargo/build.py -- --lobos ../Helodrace-LobosArsenal
python ArtSource/ParachuteCargo/configure.py --lobos ../Helodrace-LobosArsenal
```

## 검증

빌드에서 확인하는 항목:
- 네 카메라의 64° 각도와 각 그림의 해상도
- 최소 여백
- 조명·Principled 재질이 없는지
- 저장 후 다시 열었을 때 형상·재질 해시가 같은지(`airdrop_cargo.blend`)
- 플랫폼과 겹침층의 drawOffset이 같은지

게임 내 표시는 Lobos `Run-AirdropGameChecks.ps1` 스크린샷으로 확인한다.
