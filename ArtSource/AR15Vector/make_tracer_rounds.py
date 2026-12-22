"""AR-15 편집 창의 5.56 예광탄 측면 그림(HDG_AR15_Round_M196/M856/M856A1)을 만든다.

벡터 추출(extract_parts.py)로 나온 기본 탄종 그림(M193/M855/M855A1, 142x24, 탄두가 오른쪽)에서 탄두 끝 4mm(약 10px)를
주황(e0561b)으로 다시 칠한다. 명암은 M193 그림의 같은 위치 명암비를 쓰므로 기존 탄 그림과 같은 3단 음영을 유지한다.
(M196=M193, M856=M855, M856A1=M855A1 의 예광탄이다. 기본 탄종 그림은 건드리지 않는다.)

    python ArtSource/AR15Vector/make_tracer_rounds.py
"""
import os
import numpy as np
from PIL import Image

DIR = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "ArtSource", "FullTextures", "Weapons", "ModularGraph", "AR15")
TIP_X = 131                  # 142px = 57.4mm 에서 끝 4mm
ORANGE = np.array([0xe0, 0x56, 0x1b], dtype=float)
PAIRS = {"M196": "M193", "M856": "M855", "M856A1": "M855A1"}

def lum(a): return 0.299*a[..., 0] + 0.587*a[..., 1] + 0.114*a[..., 2]

def main():
    ref = np.array(Image.open(os.path.join(DIR, "HDG_AR15_Round_M193.png")).convert("RGBA")).astype(float)
    copper = lum(ref[12, 114:128]).mean()          # 탄두 몸통의 기준 명도
    for tracer, base in PAIRS.items():
        a = np.array(Image.open(os.path.join(DIR, f"HDG_AR15_Round_{base}.png")).convert("RGBA")).astype(float)
        for y in range(a.shape[0]):
            for x in range(TIP_X, a.shape[1]):
                if a[y, x, 3] <= 0: continue
                k = lum(ref[y, x]) / copper if ref[y, x, 3] > 0 else 1.0
                a[y, x, :3] = np.clip(ORANGE * k, 0, 255)
        Image.fromarray(a.astype(np.uint8), "RGBA").save(os.path.join(DIR, f"HDG_AR15_Round_{tracer}.png"))
    print("done", DIR)

if __name__ == "__main__":
    main()
