"""5.56x45mm 탄 텍스처 SVG 생성기 (기존 6종: M193, M855, M855A1, M995, MK262, MK318).

실치수(mm)는 5.56x45 도면 수치를 쓴다. 캔버스 256px, 2.15 px/mm(기존 HD_Bullet_556* 와 같은 척도).
단발(HD_Bullet_556*)과 5발 묶음(HD_Ammunition_556*)을 낸다. 원통 음영은 축 기준으로 줄인 윤곽을
겹쳐 그린 뒤 살짝 흐려, 가운데는 밝고 좌우는 어둡게 한다. 검은 외곽선은 쓰지 않는다.

    python ArtSource/Ammo556/make_ammo556.py
"""
import math, os, subprocess, shutil

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "output")
S = 2.15            # px per mm
CX, BASE = 128.0, 174.5
PITCH = 25.35       # 5발 묶음의 탄 간격(px)

# ---- 탄피 실치수 (mm) ----
R1, E1, P1, P2, H1, G1 = 9.60, 8.43, 9.58, 9.00, 6.43, 5.70
f, Rr, e, E = 0.45, 1.14, 0.76, 3.13
L1, L2, L3, L6 = 36.52, 39.55, 44.70, 57.40
beta = 35
chamf = f / math.tan(math.radians(beta))
CASE = [(0, R1/2-chamf), (f, R1/2), (Rr, R1/2), (Rr, E1/2), (Rr+e, E1/2), (E, P1/2),
        (L1, P2/2), (L2, H1/2), (L3, H1/2)]

# ---- 탄두 형태: cyl 원통부, rt 끝 반경, cap 둥근 끝 높이, zone 색 구간(끝에서 mm) ----
TYPES = {
    "M193":   dict(cyl=1.5, rt=0.35, cap=0.25, jacket="bb6b30", tip=None, hole=False),
    "M855":   dict(cyl=1.5, rt=0.35, cap=0.25, jacket="bb6b30", tip=("0d5516", 3.4), hole=False),
    "M855A1": dict(cyl=1.2, rt=0.60, cap=0.30, jacket="bb6b30", tip=("5b5b5b", 4.2), hole=False),
    "M995":   dict(cyl=2.2, rt=0.40, cap=0.30, jacket="bb6b30", tip=("1c1c1c", 4.6), hole=False),
    "MK262":  dict(cyl=0.6, rt=0.65, cap=0.00, jacket="c88540", tip=None, hole=True),
    "MK318":  dict(cyl=1.2, rt=0.80, cap=0.00, jacket="bb6b30", tip=None, hole=True),
}
BRASS = "d5a515"

def bullet_profile(c):
    rb = G1/2
    vis = (L6 - L3) - c["cyl"] - c["cap"]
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
    a_end = a0 + span
    if c["cap"] > 0:
        for p in range(10, 91, 10):
            pts.append((a_end + c["cap"]*math.sin(math.radians(p)), c["rt"]*math.cos(math.radians(p))))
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
BANDS = [(1.00, 0.76), (0.90, 0.86), (0.75, 0.96), (0.52, 1.05), (0.28, 1.12)]

def region(rid, pts, base, defs, body):
    defs.append(f'<clipPath id="{rid}c"><polygon points="{poly(pts)}"/></clipPath>')
    body.append(f'<g clip-path="url(#{rid}c)">')
    body.append(f'<polygon points="{poly(pts)}" fill="{tone(base, BANDS[0][1])}"/><g filter="url(#soft)">')
    for k, fct in BANDS[1:]:
        body.append(f'<polygon points="{poly(pts, k)}" fill="{tone(base, fct)}"/>')
    body.append('</g></g>')

def cut(pts, a_cut):
    out = []
    for i in range(len(pts)):
        a, r = pts[i]
        if a >= a_cut: 
            if not out and i > 0:
                a0, r0 = pts[i-1]
                t = (a_cut-a0)/(a-a0) if a != a0 else 0
                out.append((a_cut, r0+(r-r0)*t))
            out.append((a, r))
    return out

def round_group(name, c):
    defs, body = [], []
    prof = bullet_profile(c)
    region(f"{name}_case", CASE, BRASS, defs, body)
    region(f"{name}_jkt", prof, c["jacket"], defs, body)
    if c["tip"]:
        col, d = c["tip"]
        a_tip = prof[-1][0]
        region(f"{name}_tip", cut(prof, a_tip-d), col, defs, body)
    # 세부선: 림 단, 탄피 입구, 밑면
    line = '<line x1="{:.2f}" y1="{:.2f}" x2="{:.2f}" y2="{:.2f}" stroke="{}" stroke-width="{}" stroke-linecap="round"/>'
    x1, y = px(L3, -H1/2); x2, _ = px(L3, H1/2)
    body.append(line.format(x1, y, x2, y, "#5b3f06", 0.7).replace('/>', ' opacity="0.65"/>'))
    for a, r0, r1, w in ((Rr, E1/2, R1/2, 0.8), (Rr+e, E1/2, E1/2, 0)):
        if w:
            xa, ya = px(a, -r1); xb, _ = px(a, -r0)
            xc, _ = px(a, r0); xd, _ = px(a, r1)
            body.append(line.format(xa, ya, xb, ya, "#5b3f06", w).replace('/>', ' opacity="0.6"/>'))
            body.append(line.format(xc, ya, xd, ya, "#5b3f06", w).replace('/>', ' opacity="0.6"/>'))
    xb0, yb0 = px(0, -(R1/2-chamf)); xb1, _ = px(0, R1/2-chamf)
    body.append(line.format(xb0, yb0-0.3, xb1, yb0-0.3, "#5b3f06", 0.8).replace('/>', ' opacity="0.7"/>'))
    if c["hole"]:
        cxp, cyp = px(prof[-1][0], 0)
        rx = c["rt"]*S*0.72
        body.append(f'<ellipse cx="{cxp:.2f}" cy="{cyp+0.4:.2f}" rx="{rx:.2f}" ry="1.0" fill="#2a1608"/>')
        body.append(f'<line x1="{cxp-c["rt"]*S:.2f}" y1="{cyp-0.15:.2f}" x2="{cxp+c["rt"]*S:.2f}" y2="{cyp-0.15:.2f}" stroke="#e7b784" stroke-width="0.7" opacity="0.8"/>')
    return defs, body

HEAD = ('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256" width="256" height="256">'
        '<defs><filter id="soft" filterUnits="userSpaceOnUse" x="0" y="0" width="256" height="256">'
        '<feGaussianBlur stdDeviation="1.1"/></filter>')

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
        for prefix, fn in (("HD_Bullet_556", svg_single), ("HD_Ammunition_556", svg_group)):
            p = os.path.join(OUT, f"{prefix}{n}.svg")
            open(p, "w", encoding="utf-8").write(fn(n, c))
            if ink:
                subprocess.run([ink, p, "-o", p[:-4] + ".png", "-w", "256", "-h", "256"], check=True, capture_output=True)
    print("done", OUT)

if __name__ == "__main__":
    main()
