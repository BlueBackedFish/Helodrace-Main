"""9x19mm Parabellum (9 mm Luger) 탄 텍스처 SVG 생성기 (M882 FMJ, JHP, AP, Tracer).

실치수(mm)는 C.I.P. 9 mm Luger 최대 치수 도면(TDCC)을 따른다:
R1=9.96, E1=8.79, P1=9.93, H2=9.65, G1=9.03, Rr=1.27, e=0.90, E=2.98, L3=19.15, L6=29.69.
캔버스 256px, 2.15 px/mm(Ammo556과 같은 척도). 단발(HD_Bullet_919*)과 5발 묶음(HD_Ammunition_919*)을 생성한다.
채색은 Ammo556 규칙(축 기준 줄인 윤곽 3단 셀, 곡면/경사면/홈 바닥 톤 구분, 외곽선·그라데이션·블러·반투명 없음).

    python ArtSource/Ammo919/make_ammo919.py
"""
import math, os, subprocess, shutil

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "output")
S = 2.15            # px per mm
L3, L6 = 19.15, 29.69
CX, BASE = 128.0, 128.0 + L6 * S / 2
PITCH = 26.0        # 5발 묶음의 탄 간격(px)

# ---- 탄피 실치수 (mm, C.I.P. 9 mm Luger Cartridge Maxi) ----
R1, E1, P1, H2, G1 = 9.96, 8.79, 9.93, 9.65, 9.03
f, Rr, e, E = 0.30, 1.27, 0.90, 2.98
beta = 35
chamf = f / math.tan(math.radians(beta))
CASE = [
    (0, R1/2 - chamf), (f, R1/2), (Rr, R1/2),
    (Rr, E1/2), (Rr + e, E1/2), (E, P1/2),
    (L3, H2/2),
]

# ---- 탄두 형태: round_nose 타원형 라운드 노즈 또는 cyl/rt/cap 접선 오자이브 ----
TYPES = {
    "M882":         dict(cyl=1.5, round_nose=True, jacket="bb6b30", tip=None, hole=False),
    "JHP":          dict(cyl=1.4, rt=1.95, cap=0.00, jacket="bb6b30", tip=None, hole=True),
    "AP":           dict(cyl=1.5, round_nose=True, jacket="bb6b30", tip=("1c1c1c", 3.5), hole=False),
    "Tracer":       dict(cyl=1.5, round_nose=True, jacket="bb6b30", tip=None, hole=False, tr=("e0561b", 3.2)),
    # Speer Gold Dot 124gr +P: nickel-plated case, copper bonded JHP with deep cavity
    "GoldDot":      dict(cyl=1.4, rt=2.15, cap=0.00, jacket="c87a38", tip=None, hole=True, case_col="c4c9d0"),
    # Federal HST 147gr Subsonic: nickel-plated case, heavier blunt wide-mouth JHP
    "HST":          dict(cyl=1.8, rt=2.45, cap=0.00, jacket="b5652d", tip=None, hole=True, case_col="bfc5cc"),
    # Hornady Critical Duty 135gr +P: nickel-plated case, red elastomer Flex Tip
    "CriticalDuty": dict(cyl=1.4, rt=1.75, cap=1.35, jacket="c06d32", tip=("c82626", 2.8), hole=False, case_col="c6cbd2"),
}
BRASS = "d5a515"

def bullet_profile(c):
    rb = G1 / 2
    if c.get("round_nose"):
        vis = (L6 - L3) - c["cyl"]
        a0 = L3 + c["cyl"]
        pts = [(L3, rb), (a0, rb)]
        N = 90
        for i in range(1, N + 1):
            t = i / N
            x = vis * math.sin(t * math.pi / 2)
            r = rb * math.cos(t * math.pi / 2)
            pts.append((a0 + x, r))
        return pts
    vis = (L6 - L3) - c["cyl"] - c["cap"]
    def prof(Lp, d):
        rho = (rb*rb + Lp*Lp) / (2*rb)
        return math.sqrt(max(rho**2 - (Lp - d)**2, 0)) + rb - rho
    def dt(Lp):
        lo, hi = 0.0, Lp
        for _ in range(80):
            m = (lo + hi) / 2
            if prof(Lp, m) < c["rt"]: lo = m
            else: hi = m
        return lo
    lo, hi = vis, vis * 3
    for _ in range(80):
        m = (lo + hi) / 2
        if m - dt(m) < vis: lo = m
        else: hi = m
    Lp = lo
    span = Lp - dt(Lp)
    a0 = L3 + c["cyl"]
    pts = [(L3, rb), (a0, rb)]
    N = 90
    for i in range(1, N + 1):
        x = span * i / N
        pts.append((a0 + x, prof(Lp, Lp - x)))
    a_end = a0 + span
    if c["cap"] > 0:
        for p in range(10, 91, 10):
            pts.append((a_end + c["cap"] * math.sin(math.radians(p)), c["rt"] * math.cos(math.radians(p))))
    return pts

def px(a, r): return (CX + r * S, BASE - a * S)
def poly(pts, k=1.0):
    right = [px(a, r * k) for a, r in pts]
    left = [px(a, -r * k) for a, r in reversed(pts)]
    return " ".join(f"{x:.2f},{y:.2f}" for x, y in right + left)

def hex2rgb(h): return tuple(int(h[i:i+2], 16) for i in (0, 2, 4))
def tone(h, fct):
    c = hex2rgb(h)
    if fct <= 1: v = [x * fct for x in c]
    else: v = [x + (255 - x) * (fct - 1) * 0.9 for x in c]
    return "#%02x%02x%02x" % tuple(max(0, min(255, round(x))) for x in v)

CURVED = [(1.00, 0.80), (0.80, 1.00), (0.40, 1.10)]
SLOPE  = [(1.00, 0.72), (0.80, 0.85), (0.45, 0.98)]
GROOVE = [(1.00, 0.68), (0.80, 0.80), (0.45, 0.94)]

def region(rid, pts, base, defs, body, bands=None):
    bands = bands or CURVED
    defs.append(f'<clipPath id="{rid}c"><polygon points="{poly(pts)}"/></clipPath>')
    body.append(f'<g clip-path="url(#{rid}c)">')
    body.append(f'<polygon points="{poly(pts)}" fill="{tone(base, bands[0][1])}"/>')
    for k, fct in bands[1:]:
        body.append(f'<polygon points="{poly(pts, k)}" fill="{tone(base, fct)}"/>')
    body.append('</g>')

def cut(pts, a_cut):
    out = []
    for i in range(len(pts)):
        a, r = pts[i]
        if a >= a_cut:
            if not out and i > 0:
                a0, r0 = pts[i - 1]
                t = (a_cut - a0) / (a - a0) if a != a0 else 0
                out.append((a_cut, r0 + (r - r0) * t))
            out.append((a, r))
    return out

def cut_below(pts, a_cut):
    out = []
    for i, (a, r) in enumerate(pts):
        if a <= a_cut: out.append((a, r))
        else:
            a0, r0 = pts[i - 1]
            out.append((a_cut, r0 + (r - r0) * (a_cut - a0) / (a - a0)))
            break
    return out

def round_group(name, c):
    defs, body = [], []
    prof = bullet_profile(c)
    case_col = c.get("case_col", BRASS)
    body.append(f'<polygon points="{poly(CASE)}" fill="{tone(case_col, 0.8)}"/>')
    parts = [
        ("rim",  CASE[:4], CURVED),
        ("grv",  [(Rr, E1/2), (Rr + e, E1/2)], GROOVE),
        ("gs",   [(Rr + e, E1/2), (E, P1/2)], SLOPE),
        ("body", [(E, P1/2), (L3, H2/2)], CURVED),
    ]
    for pid, pp, bd in parts:
        region(f"{name}_{pid}", pp, case_col, defs, body, bd)
    if c["tip"]:
        col, d = c["tip"]
        a_cut = prof[-1][0] - d
        tip = cut(prof, a_cut)
        body.append(f'<polygon points="{poly(tip)}" fill="{tone(col, CURVED[0][1])}"/>')
        region(f"{name}_jkt", cut_below(prof, a_cut), c["jacket"], defs, body)
        region(f"{name}_tip", tip, col, defs, body)
    else:
        region(f"{name}_jkt", prof, c["jacket"], defs, body)
    if c.get("tr"):
        tcol, td = c["tr"]
        trp = cut(prof, prof[-1][0] - td)
        body.append(f'<polygon points="{poly(trp)}" fill="{tone(tcol, CURVED[0][1])}"/>')
        region(f"{name}_tr", trp, tcol, defs, body)
    if c["hole"]:
        cxp, cyp = px(prof[-1][0], 0)
        hw, dp = c["rt"] * S * 1.05, 1.4
        body.append(f'<g clip-path="url(#{name}_jktc)"><path d="M{cxp-hw:.2f},{cyp:.2f} A{hw:.2f},{dp} 0 0 0 {cxp+hw:.2f},{cyp:.2f} Z" fill="#2a1608"/></g>')
    return defs, body

HEAD = '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256" width="256" height="256"><defs>'

def svg_single(name, c):
    defs, body = round_group(name, c)
    return HEAD + "".join(defs) + "</defs>" + "".join(body) + "</svg>"

def svg_group(name, c):
    defs, body = round_group(name, c)
    out = HEAD + "".join(defs) + f'<g id="{name}_round">' + "".join(body) + "</g></defs>"
    for i in range(-2, 3):
        out += f'<use href="#{name}_round" transform="translate({i*PITCH:.2f},0)"/>'
    return out + "</svg>"

def main():
    os.makedirs(OUT, exist_ok=True)
    ink = shutil.which("inkscape")
    for n, c in TYPES.items():
        for prefix, fn in (("HD_Bullet_919", svg_single), ("HD_Ammunition_919", svg_group)):
            p = os.path.join(OUT, f"{prefix}{n}.svg")
            with open(p, "w", encoding="utf-8") as fp:
                fp.write(fn(n, c))
            if ink:
                subprocess.run([ink, p, "-o", p[:-4] + ".png", "-w", "256", "-h", "256"], check=True, capture_output=True)
    print("done", OUT)

if __name__ == "__main__":
    main()
