# MH-60M 로우폴리 (새로 모델링)

`low-poly-m3a3-bradley`(Blockbench)와 같은 문법의 MH-60M 블랙호크. 2026-12-28 사용자 요청: 원본을 줄여서 고치는 방식이 아니라 **레퍼런스로만 보고 새로 만든다**.
게임용 RimThunder식 스프라이트(`../MH60M`)와는 별개의 화풍이며 그쪽 결과는 건드리지 않았다.

- 레퍼런스: `.texture/ref/mh-60m-dap-all-loadouts-broken-arrow`의 무장 없는 기본형(`1_MH_60M_clean`). 단면과 정투영 렌더에서 치수를 읽어 `parts.py`에 직접 적었다. 원본의 꼭짓점·면·텍스처는 복사하지 않았다.
- 규격: `../LowPolyPipeline/spec.json`과 같은 1 m = 0.875 unit, 1 unit = 16 px, 보간 없음, 부품마다 한 톤 + 1px 패널선.
- 축(Blender): 앞 +Y, 우현 +X, 위 +Z. 원점은 주로터 축 아래 지면.

## 빌드

```powershell
& "C:\Program Files\Blender Foundation\Blender 5.1\blender.exe" -b --factory-startup -P ArtSource/MH60MLowPoly/build_model.py
```

| 파일 | 내용 |
|---|---|
| `parts.py` | 형상. 동체는 고리 19개짜리 케이지(`RINGS`), 나머지는 상자·회전체·로프트. 치수는 m |
| `style.py` | 팔레트와 픽셀 채색 규칙(패널선, 점검창, 유리) |
| `geom.py` | 모델링 도구 |
| `model/` | `mh60m.glb` / `.obj` / `.blend` / `.png`(512px), `report.json`, `preview.png` |

## 움직이는 부분

`main_rotor`(Z), `tail_rotor`(로컬 X, 20° 기운 축), `door_l`/`door_r`(-Y로 미닫이), `stabilator`(X), `wheel_l`/`wheel_r`/`wheel_tail`(X), `flir`, `gun_l`/`gun_r`.
문 뒤에는 객실(바닥·벽·좌석)이 있다. 조종석은 내부가 없고 유리가 불투명하다.

## 검증 (2026-12-28)

- 삼각형 8,114 (참조 브래들리 23,522, 레퍼런스 75,850). 열린 모서리·뒤집힌 면·넓이 0인 면 없음.
- 레퍼런스와 윤곽 일치도(IoU): 옆 0.954, 위 0.955, 앞 0.950, 로터·꼬리를 뺀 동체 옆 0.964.
- GLB를 Blender에서 다시 열어 계층, 문 열림, 두 로터 회전을 렌더로 확인했다.
- Blockbench에서 여는 것과 게임 안 표시는 확인하지 않았다.

## 단순화·차이

- 유압 호스, 케이블 커터 일부, 하부 갈고리, 파일런 고정쇠는 뺐다. 수평안정판의 구멍 4개는 픽셀로 그렸다.
- 레퍼런스에서 한쪽만 유리인 기수 아래 창은 양쪽에 넣었다.
- 무장(M230·로켓·헬파이어)은 없다. 파일런은 비어 있다.
