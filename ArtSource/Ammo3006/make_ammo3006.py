""".30-06 Springfield 단발 탄 텍스처 생성기: M1 볼, M2 볼(무도색), M2 AP(검은 끝), M1 예광(빨간 끝).

실치수(mm)는 .30-06 도면 수치(탄피 길이 63.35, 전장 84.8, 림 지름 12.01, 탄두 지름 7.82)를 쓴다. 캔버스 256px,
2.15 px/mm(Ammo556 과 같은 척도). 84.8mm x 2.15 = 182px 로 256px 에 들어가므로 척도를 줄이지 않는다. 탄은 세로·끝이 위,
캔버스 중앙(밑 y=219.2, 끝 y=36.8)에 둔다. 채색 방식은 Ammo556과 같다(축 기준 줄인 윤곽 3단 셀,
곡면/경사면/홈 바닥 톤 구분, 외곽선·그라데이션·반투명 없음; 기존 .30-06 텍스처가 없어 5.56 규칙을 따른다).
M1 볼은 172gr 보트테일 탄(원통부 짧음), M2 볼은 150gr 탄(원통부 김)으로 형상만 조금 다르다.
출력은 Textures/Weapons/GreatWar/Ammo/3006/ 로 복사한다.

    python ArtSource/Ammo3006/make_ammo3006.py
"""
import math, os, subprocess, shutil

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "output")
TEX = os.path.join(HERE, "..", "..", "Textures", "Weapons", "GreatWar", "Ammo", "3006")
S = 2.15            # px per mm
OAL, CASE_L = 84.8, 63.35
CX, BASE = 128.0, 128.0 + OAL*S/2

# ---- 탄피 실치수 (mm) ----
RIM_D, RIM_T, GRV_D = 12.01, 1.27, 10.3
BASE_D, SH_D, NECK_D, BUL_D = 11.94, 11.20, 8.64, 7.82
BODY_L = 50.8                                   # 몸통 끝(어깨 시작)
SH_L = BODY_L + (SH_D - NECK_D)/2/math.tan(math.radians(17.5))   # 어깨 끝
f = 0.4
CASE = [(0, RIM_D/2-f), (f, RIM_D/2), (RIM_T, RIM_D/2), (RIM_T, GRV_D/2), (2.6, GRV_D/2),
        (4.0, BASE_D/2), (BODY_L, SH_D/2), (SH_L, NECK_D/2), (CASE_L, NECK_D/2)]

# ---- 탄두 형태: cyl 원통부, rt 끝 반경, tip 색 끝 구간(끝에서 mm) ----
CU = "bb6b30"
TYPES = {
    "M1Ball":   dict(cyl=1.2, rt=0.45, jacket=CU, tip=None),
    "M2Ball":   dict(cyl=2.4, rt=0.45, jacket=CU, tip=None),
    "M2AP":     dict(cyl=2.4, rt=0.45, jacket=CU, tip=("1c1c1c", 6.0)),
    "M1Tracer": dict(cyl=1.2, rt=0.45, jacket=CU, tip=("c41a1a", 6.0)),
}
BRASS = "d5a515"

def bullet_profile(c):
    rb = BUL_D/2
    vis = (OAL - CASE_L) - c["cyl"]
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
    a0 = CASE_L + c["cyl"]
    pts = [(CASE_L, rb), (a0, rb)]
    for i in range(1, 91):
        x = span*i/90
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
SLOPE = [(1.00, 0.72), (0.80, 0.85), (0.45, 0.98)]   # 경사면(홈 경사·어깨)
GROOVE = [(1.00, 0.68), (0.80, 0.80), (0.45, 0.94)]  # 추출 홈 바닥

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

def round_svg(name, c):
    defs, body = [], []
    prof = bullet_profile(c)
    body.append(f'<polygon points="{poly(CASE)}" fill="{tone(BRASS, 0.8)}"/>')
    parts = [("rim", CASE[:4], CURVED), ("grv", [(RIM_T, GRV_D/2), (2.6, GRV_D/2)], GROOVE),
             ("gs", [(2.6, GRV_D/2), (4.0, BASE_D/2)], SLOPE),
             ("body", [(4.0, BASE_D/2), (BODY_L, SH_D/2)], CURVED),
             ("sh", [(BODY_L, SH_D/2), (SH_L, NECK_D/2)], SLOPE),
             ("neck", [(SH_L, NECK_D/2), (CASE_L, NECK_D/2)], CURVED)]
    for pid, pp, bd in parts:
        region(f"{name}_{pid}", pp, BRASS, defs, body, bd)
    if c["tip"]:
        col, d = c["tip"]
        a_cut = prof[-1][0] - d
        tip = cut(prof, a_cut)
        body.append(f'<polygon points="{poly(tip)}" fill="{tone(col, CURVED[0][1])}"/>')
        region(f"{name}_jkt", cut_below(prof, a_cut), c["jacket"], defs, body)
        region(f"{name}_tip", tip, col, defs, body)
    else:
        region(f"{name}_jkt", prof, c["jacket"], defs, body)
    return ('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256" width="256" height="256"><defs>'
            + "".join(defs) + "</defs>" + "".join(body) + "</svg>")

def main():
    os.makedirs(OUT, exist_ok=True)
    os.makedirs(TEX, exist_ok=True)
    ink = shutil.which("inkscape")
    for n, c in TYPES.items():
        p = os.path.join(OUT, f"HD_3006_{n}.svg")
        open(p, "w", encoding="utf-8").write(round_svg(n, c))
        if ink:
            subprocess.run([ink, p, "-o", p[:-4] + ".png", "-w", "256", "-h", "256"], check=True, capture_output=True)
            shutil.copy(p[:-4] + ".png", os.path.join(TEX, os.path.basename(p)[:-4] + ".png"))
    print("done", OUT)

if __name__ == "__main__":
    main()
