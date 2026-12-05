""".458 SOCOM FMJ 단발 탄 텍스처 SVG 생성기.

치수(mm)는 C.I.P. 458 SOCOM TAB. I 도면(Cartridge Maxi)을 쓴다: 림 Ø12.01 두께 1.32, 추출 홈 Ø10.34 폭 1.40, 몸통 Ø13.83→13.56,
어깨 L1 29.91 → L2 31.15(칼라 Ø12.40), 탄피 길이 L3 40.13, 탄 전장 L6 57.15, 탄두 Ø11.63. 탄두 끝 형상(뭉툭한 접선 오자이브)은 도면에 없어
FMJ 실물 비율로 잡았다. 캔버스 256px, 2.15 px/mm(Ammo556과 같은 척도), 탄은 세로·끝이 위, 캔버스 중앙.
채색은 Ammo556과 같다(축 기준 줄인 윤곽 3단 셀, 곡면/경사면/홈 바닥 톤 구분, 외곽선·그라데이션·반투명 없음).

    python ArtSource/Ammo458/make_ammo458.py
"""
import math, os, subprocess, shutil

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "output")
S = 2.15
L6, L3 = 57.15, 40.13
CX, BASE = 128.0, 128.0 + L6*S/2

R1, RIM_T, E1, E, GRV_W = 12.01, 1.32, 10.34, 4.35, 1.40
P1, P2, H1 = 13.83, 13.56, 12.40
L1, L2 = 29.91, 31.15
G1 = 11.63
f = 0.30
CASE = [(0, R1/2-f), (f, R1/2), (RIM_T, R1/2), (RIM_T, E1/2), (RIM_T+GRV_W, E1/2), (E, P1/2), (L1, P2/2), (L2, H1/2), (L3, H1/2)]
BRASS = "d5a515"
TYPES = {"458FMJ": dict(cyl=4.0, rt=1.6, jacket="bb6b30")}

def bullet_profile(c):
    rb = G1/2
    vis = (L6 - L3) - c["cyl"]
    def prof(Lp, d):
        rho = (rb*rb + Lp*Lp) / (2*rb)
        return math.sqrt(max(rho**2 - (Lp-d)**2, 0)) + rb - rho
    def dt(Lp):
        lo, hi = 0.0, Lp
        for _ in range(80):
            m = (lo+hi)/2
            if prof(Lp, m) < c["rt"]: lo = m
            else: hi = m
        return lo
    lo, hi = vis, vis*3
    for _ in range(80):
        m = (lo+hi)/2
        if m - dt(m) < vis: lo = m
        else: hi = m
    Lp = lo; span = Lp - dt(Lp)
    a0 = L3 + c["cyl"]
    pts = [(L3, rb), (a0, rb)]
    N = 90
    for i in range(1, N+1):
        x = span*i/N
        pts.append((a0+x, prof(Lp, Lp-x)))
    return pts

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

def round_group(name, c):
    defs, body = [], []
    body.append(f'<polygon points="{poly(CASE)}" fill="{tone(BRASS, 0.8)}"/>')
    parts = [("rim", CASE[:4], CURVED), ("grv", CASE[3:5], GROOVE), ("gs", CASE[4:6], SLOPE),
             ("body", CASE[5:7], CURVED), ("sh", CASE[6:8], SLOPE), ("neck", CASE[7:9], CURVED)]
    for pid, pp, bd in parts:
        region(f"{name}_{pid}", pp, BRASS, defs, body, bd)
    region(f"{name}_jkt", bullet_profile(c), c["jacket"], defs, body)
    return defs, body

def main():
    for n, c in TYPES.items():
        defs, body = round_group(n, c)
        write(f"HD_Bullet_{n}", defs, body)
    print("done", OUT)

if __name__ == "__main__":
    main()
