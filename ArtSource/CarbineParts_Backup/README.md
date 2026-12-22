# M1A1·M2 카빈 분리 부품 백업 (2026-12-23)

비모딩 총의 고정 부품을 합치기 전 상태다. 카빈을 다시 부품별로 나눌 때 쓴다. 게임은 이 폴더를 읽지 않는다.

| 파일 | 내용 |
|---|---|
| `Textures/` | 분리된 부품 그림 전부와 위치표(`manifest.json`), 조립 그림 |
| `GraphParts_*.xml` | 부품별 층 번호·위치·동작이 적힌 정의 |
| `<총>.svg`, `*_traced.svg` | 부품별 그룹이 살아 있는 원본 도형 |
| `anim_spec.json`, `dimensions.json`, `wog_map.json` | 도형을 부품으로 묶은 설정 |

되돌리기: `anim_spec.json`을 `ArtSource/<총>Vector/`에 다시 넣고 `legacy_anim.py art <총>`을 돌린 뒤, `GraphParts_*.xml`의 `<layers>`를 옮긴다.
