"""12게이지 12/70(2-3/4in) 산탄 탄 텍스처 SVG 생성기: 00 벅샷(빨간 플라스틱 탄피).

치수(mm)는 C.I.P. Cal. 12 TAB. VII 도면을 쓴다: 림 Ø22.45 두께 1.85, 황동 헤드 Ø20.60, 탄피 Ø20.20, 전장 69.80.
황동 헤드 높이(17.5)와 끝 말림(스타 크림프) 형상은 도면에 없어 실물 비율로 잡았다. 캔버스 256px, 2.15 px/mm(Ammo556과 같은 척도),
탄은 세로·끝이 위, 캔버스 중앙. 채색은 Ammo556과 같다(축 기준 줄인 윤곽 3단 셀, 곡면/경사면 톤 구분, 외곽선·그라데이션·반투명 없음).

    python ArtSource/Ammo12ga/make_ammo12ga.py
"""
import os, subprocess, shutil

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "output")
S = 2.15
OAL = 69.8
CX, BASE = 128.0, 128.0 + OAL*S/2

G_D, RIM_T, D_D, H_D, HEAD_L = 22.45, 1.85, 20.60, 20.20, 17.5
BRASS = "d5a515"
TYPES = {"12Buck": "c8342a"}   # 이름: 탄피 색

def px(a, r): return (CX + r*S, BASE - a*S)
def poly(pts, k=1.0):
    right = [px(a, r*k) for a, r in pts]
    left = [px(a, -r*k) for a, r in reversed(pts)]
    return " ".join(f"{x:.2f},{y:.2f}" for x, y in right+left)

def hex2rgb(h): return tuple(int(h[i:i+2], 16) for i in (0, 2, 4))
def tone(h, fct):
    c = hex2rgb(h)
    if fct <= 1: v = [x*fct for x in c]
    else: v = [x + (255-x)*(fct-1)*0.9 for x in c]
    return "#%02x%02x%02x" % tuple(max(0, min(255, round(x))) for x in v)
CURVED = [(1.00, 0.80), (0.80, 1.00), (0.40, 1.10)]  # 곡면: 3단 셀, 가장자리 / 기본 / 가운데
SLOPE = [(1.00, 0.72), (0.80, 0.85), (0.45, 0.98)]   # 경사면: 곡면보다 어두운 3단
GROOVE = [(1.00, 0.68), (0.80, 0.80), (0.45, 0.94)]  # 홈 바닥 평면: 가장 어두운 3단

def region(rid, pts, base, defs, body, bands=None):
    bands = bands or CURVED
    defs.append(f'<clipPath id="{rid}c"><polygon points="{poly(pts)}"/></clipPath>')
    body.append(f'<g clip-path="url(#{rid}c)">')
    body.append(f'<polygon points="{poly(pts)}" fill="{tone(base, bands[0][1])}"/>')
    for k, fct in bands[1:]:
        body.append(f'<polygon points="{poly(pts, k)}" fill="{tone(base, fct)}"/>')
    body.append('</g>')

HEAD = '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256" width="256" height="256"><defs>'

def write(name, defs, body):
    os.makedirs(OUT, exist_ok=True)
    p = os.path.join(OUT, name + ".svg")
    open(p, "w", encoding="utf-8").write(HEAD + "".join(defs) + "</defs>" + "".join(body) + "</svg>")
    ink = shutil.which("inkscape")
    if ink:
        subprocess.run([ink, p, "-o", p[:-4] + ".png", "-w", "256", "-h", "256"], check=True, capture_output=True)

def round_group(name, hull):
    defs, body = [], []
    f = 0.4
    parts = [("rim", [(0, G_D/2-f), (f, G_D/2), (RIM_T, G_D/2), (RIM_T, D_D/2)], BRASS, CURVED),
             ("head", [(RIM_T, D_D/2), (HEAD_L, D_D/2)], BRASS, CURVED),
             ("hull", [(HEAD_L, H_D/2), (66.0, H_D/2)], hull, CURVED),
             ("crimp", [(66.0, H_D/2), (67.6, 9.9), (68.8, 9.2), (69.4, 8.5), (OAL, 7.8)], hull, SLOPE)]
    for pid, pp, col, bd in parts:
        region(f"{name}_{pid}", pp, col, defs, body, bd)
    return defs, body

def main():
    for n, hull in TYPES.items():
        defs, body = round_group(n, hull)
        write(f"HD_Bullet_{n}", defs, body)
    print("done", OUT)

if __name__ == "__main__":
    main()
