"""7.62x51mm 탄 텍스처 SVG 생성기 (8종 + M959 SLAP-T + 예광 2종: M62, M62A1).

실치수(mm)는 .308 Winchester C.I.P. 최대 치수 도면을 쓴다. 캔버스 256px, 단발 2.0 px/mm·5발 묶음 2.12 px/mm(기존
HD_Bullet_76251*, HD_Ammunition_76251* 와 같은 척도·위치). M948 SLAP 형상은 실물 사진을 따른다. 원통 음영은 축 기준으로 줄인 윤곽을
겹쳐 그려 셀 채색 3단(가장자리·기본·가운데)으로 칠한다: 곡면은 기본 톤, 경사면(홈 경사·어깨)과 홈 바닥은 더 어두운 톤. 구분선은 쓰지 않는다. 그라데이션·블러 없음. 검은 외곽선은 쓰지 않는다.

    python ArtSource/Ammo762/make_ammo762.py
"""
import math, os, subprocess, shutil

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "output")
S = 2.0             # px per mm (render가 단발/묶음에 맞춰 바꾼다)
CX, BASE = 128.0, 189.0
PITCH = 27.0        # 5발 묶음의 탄 간격(px)

# ---- 탄피 실치수 (mm) ----
R1, E1, P1, P2, H1, G1 = 12.01, 10.39, 11.96, 11.53, 8.72, 7.85
f, Rr, e, E = 0.38, 1.37, 1.40, 3.85
L1, L2, L3, L6 = 39.62, 43.48, 51.18, 71.12
beta = 35
chamf = f / math.tan(math.radians(beta))
CASE = [(0, R1/2-chamf), (f, R1/2), (Rr, R1/2), (Rr, E1/2), (Rr+e, E1/2), (E, P1/2),
        (L1, P2/2), (L2, H1/2), (L3, H1/2)]

# ---- 탄두 형태: cyl 원통부, rt 끝 반경, cap 둥근 끝 높이, zone 색 구간(끝에서 mm) ----
# M948 SLAP(실물 사진): 새빗 모따기 시작 a, 윗면 a, 윗면 반경, 관통자 밑 반경 [mm]
SLAP_M948 = (55.5, 57.7, 3.0, 2.4)
TYPES = {
    "M80":    dict(cyl=2.0, rt=0.45, cap=0.30, jacket="bb6b30", tip=None, hole=False),
    "M80A1":  dict(cyl=2.0, rt=0.45, cap=0.30, jacket="bb6b30", tip=("5b5b5b", 9.0), hole=False),
    "M198":   dict(cyl=2.0, rt=0.45, cap=0.30, jacket="bb6b30", tip=("1c411c", 9.0), hole=False),
    "M948":   dict(slap=SLAP_M948, jacket="c08a3a", tip=("b0b3b8", L6 - SLAP_M948[1] - 0.05), hole=False),
    "M993":   dict(cyl=2.0, rt=0.45, cap=0.30, jacket="bb6b30", tip=("1c1c1c", 9.0), hole=False),
    "M1158":  dict(cyl=2.0, rt=0.45, cap=0.30, jacket="bb6b30", tip=("28311a", 9.0), hole=False),
    # M959 SLAP-T(사진): M948과 같은 호박색 새빗 위에 관통자 대신 구리색 둥근 노즈(밑 반경 nose_r, 길이 nose, 끝 반경 0.5)가 나온다. 전장은 M948과 같다(71.1).
    "M959":   dict(slap=SLAP_M948, nose=13.3, nose_r=2.9, jacket="d29a22", tip=("b5582c", 13.5), hole=False),
    "MK316":  dict(cyl=1.5, rt=0.70, cap=0.00, jacket="bb6b30", tip=None, hole=True),
    "MK319":  dict(cyl=1.5, rt=0.90, cap=0.00, jacket="bb6b30", tip=None, hole=True),
}
BRASS = "d5a515"

# 예광탄: 기본 탄종의 팁 위에 주황 예광 팁 5.0mm를 덧칠한다. 오픈팁 구멍은 없앤다. (실제로 있는 대응 예광탄만 둔다: M62=M80, M62A1=M80A1. M959 SLAP-T 는 사진을 따라 별도 형상. 나머지 탄종에는 대응 예광탄이 없다)
TRACER = {"M62": "M80", "M62A1": "M80A1"}
for _t, _b in TRACER.items():
    TYPES[_t] = dict(TYPES[_b], hole=False, tr=("e0561b", 5.0))

def bullet_profile(c):
    if c.get("slap"):
        ch, top, r_top, pen_r = c["slap"]
        if c.get("nose"):
            L = c["nose"]; rt = 0.5; pen_r = c.get("nose_r", pen_r)
            rho = (pen_r*pen_r + L*L) / (2*pen_r)
            pts = [(L3, G1/2), (ch, G1/2), (top, r_top), (top + 0.05, pen_r)]
            for i in range(1, 91):
                x = L*i/90
                r = math.sqrt(max(rho**2 - x*x, 0)) + pen_r - rho
                if r < rt: break
                pts.append((top + 0.05 + x, r))
            pts.append((pts[-1][0] + 0.2, rt*0.6))
            return pts
        return [(L3, G1/2), (ch, G1/2), (top, r_top), (top + 0.05, pen_r), (L6, 0.1)]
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
CURVED = [(1.00, 0.80), (0.80, 1.00), (0.40, 1.10)]  # 곡면(림·몸통·목·탄두): 3단 셀, 가장자리 / 기본 / 가운데
SLOPE = [(1.00, 0.72), (0.80, 0.85), (0.45, 0.98)]   # 경사면(홈 경사·어깨): 곡면보다 어두운 3단
GROOVE = [(1.00, 0.68), (0.80, 0.80), (0.45, 0.94)]  # 추출 홈 바닥 평면: 가장 어두운 3단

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
                a0, r0 = pts[i-1]
                t = (a_cut-a0)/(a-a0) if a != a0 else 0
                out.append((a_cut, r0+(r-r0)*t))
            out.append((a, r))
    return out

def cut_below(pts, a_cut):
    out = []
    for i, (a, r) in enumerate(pts):
        if a <= a_cut: out.append((a, r))
        else:
            a0, r0 = pts[i-1]
            out.append((a_cut, r0+(r-r0)*(a_cut-a0)/(a-a0)))
            break
    return out

def round_group(name, c):
    defs, body = [], []
    prof = bullet_profile(c)
    # 탄피를 면 종류별로 나눈다: 곡면(림·몸통·목)·경사면(홈 경사·어깨)·홈 바닥을 각각 3단 셀로 칠한다.
    body.append(f'<polygon points="{poly(CASE)}" fill="{tone(BRASS, 0.8)}"/>')
    parts = [("rim", CASE[:4], CURVED), ("grv", [(Rr, E1/2), (Rr+e, E1/2)], GROOVE),
             ("gs", [(Rr+e, E1/2), (E, P1/2)], SLOPE),
             ("body", [(E, P1/2), (L1, P2/2)], CURVED), ("sh", [(L1, P2/2), (L2, H1/2)], SLOPE),
             ("neck", [(L2, H1/2), (L3, H1/2)], CURVED)]
    for pid, pp, bd in parts:
        region(f"{name}_{pid}", pp, BRASS, defs, body, bd)
    if c["tip"]:
        # 색 팁은 구리색 위에 겹치지 않고 팁 시작선에서 잘라 따로 칠한다(가장자리에 구리색이 비치지 않게).
        col, d = c["tip"]
        a_cut = prof[-1][0] - d
        tip = cut(prof, a_cut)
        body.append(f'<polygon points="{poly(tip)}" fill="{tone(col, CURVED[0][1])}"/>')
        region(f"{name}_jkt", cut_below(prof, a_cut), c["jacket"], defs, body)
        region(f"{name}_tip", tip, col, defs, body)
    else:
        region(f"{name}_jkt", prof, c["jacket"], defs, body)
    if c.get("tr"):
        # 예광탄: 기본 탄종의 팁 위에 주황 예광 팁을 덧칠한다(같은 3단 셀).
        tcol, td = c["tr"]
        trp = cut(prof, prof[-1][0] - td)
        body.append(f'<polygon points="{poly(trp)}" fill="{tone(tcol, CURVED[0][1])}"/>')
        region(f"{name}_tr", trp, tcol, defs, body)
    if not c.get("slap"):                # 입구 크림프 홈(캐넬루어)
        cann = cut_below(cut(prof, L3 + 0.4), L3 + 1.3)
        region(f"{name}_can", cann, tone(c["jacket"], 0.62)[1:], defs, body)
    if c["hole"]:
        # 오픈팁 구멍: 불투명 반원을 탄두 윤곽으로 잘라 끝면에 딱 맞게 둔다(튀어나오지 않게, 반투명 없음).
        cxp, cyp = px(prof[-1][0], 0)
        hw, dp = c["rt"]*S*1.05, 1.1   # 끝면 너비를 거의 다 채우는 얕은 반원
        body.append(f'<g clip-path="url(#{name}_jktc)"><path d="M{cxp-hw:.2f},{cyp:.2f} A{hw:.2f},{dp} 0 0 0 {cxp+hw:.2f},{cyp:.2f} Z" fill="#2a1608"/></g>')
    return defs, body

HEAD = ('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256" width="256" height="256">'
        '<defs>')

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
    global S, BASE
    for n, c in TYPES.items():
        for prefix, fn in (("HD_Bullet_76251", svg_single), ("HD_Ammunition_76251", svg_group)):
            S, BASE = (2.0, 189.0) if fn is svg_single else (2.12, 193.0)
            p = os.path.join(OUT, f"{prefix}{n}.svg")
            open(p, "w", encoding="utf-8").write(fn(n, c))
            if ink:
                subprocess.run([ink, p, "-o", p[:-4] + ".png", "-w", "256", "-h", "256"], check=True, capture_output=True)
    print("done", OUT)

if __name__ == "__main__":
    main()
