"""20x102mm 단발 탄 텍스처 생성기: HEI(M56), HEI-T(M242), API(M53).

실치수(mm)는 20x102 도면 근사값(탄피 길이 102, 전장 147, 림 지름 25.4, 탄두 지름 20.0)이다. 캔버스 256px,
1.08 px/mm: 기존 HD_20X102MM_a.png 와 전장·밑면 위치(탄 밑 y=207.5, 끝 y≈49)가 같다. 기존 텍스처처럼 검은 외곽선
(5px)을 두른다. 채색 방식은 Ammo556과 같다(축 기준 줄인 윤곽 3단 셀, 곡면/경사면/홈 바닥 톤 구분, 그라데이션·블러·반투명 없음).
미군 식별색: HEI 노란 탄체+회색 신관부에 빨간 띠, HEI-T 노란 탄체+빨간 신관부(예광), API 검은 탄체+빨간 끝.
_a/_b 는 건드리지 않으므로 파일명은 HD_20X102MM_<탄종>.png.

    python ArtSource/Ammo20/make_ammo20.py
"""
import math, os, subprocess, shutil

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "output")
TEX = os.path.join(HERE, "..", "..", "Textures", "Weapons", "ColdWar", "Ammo", "20x102mm")
S = 1.08            # px per mm
CX, BASE = 128.0, 207.5
OUTLINE = 5.0       # 외곽선 두께(px)

# ---- 탄피 실치수 (mm) ----
OAL, CASE_L = 147.0, 102.0
RIM_D, RIM_T, GRV_D = 25.4, 2.0, 22.4
BASE_D, BODY_END_D, BODY_L = 24.0, 22.8, 86.0
NECK_D, NECK_START = 21.8, 92.0
BUL_D = 20.0
CASE = [(0, RIM_D/2-0.5), (0.5, RIM_D/2), (RIM_T, RIM_D/2), (RIM_T, GRV_D/2), (5.0, GRV_D/2),
        (7.0, BASE_D/2), (BODY_L, BODY_END_D/2), (NECK_START, NECK_D/2), (CASE_L, NECK_D/2)]
A0 = CASE_L + 3.0   # 탄피 입구 위 원통부 끝
RT, CAP = 1.8, 0.4  # 끝 반경, 둥근 끝 높이

YELLOW, RED, GRAY, BLACK = "efcf1d", "c41a1a", "b4b8be", "26262a"
# segs: 끝에서부터 색 구간 [(색, 길이mm)], jacket: 나머지 탄체 색
TYPES = {
    "HEI":  dict(jacket=YELLOW, segs=[(GRAY, 5.0), (RED, 3.5)]),
    "HEIT": dict(jacket=YELLOW, segs=[(RED, 9.0)]),
    "API":  dict(jacket=BLACK, segs=[(RED, 9.0)]),
}
BRASS = "d5a515"

def bullet_profile():
    rb = BUL_D/2
    target = (OAL - A0) - CAP
    def prof(Lp, d):
        rho = (rb*rb + Lp*Lp) / (2*rb)
        return math.sqrt(max(rho**2 - (Lp-d)**2, 0)) + rb - rho
    def dt(Lp):
        lo, hi = 0.0, Lp
        for _ in range(80):
            m = (lo+hi)/2
            if prof(Lp, m) < RT: lo = m
            else: hi = m
        return lo
    lo, hi = target, target*3
    for _ in range(80):
        m = (lo+hi)/2
        if m - dt(m) < target: lo = m
        else: hi = m
    Lp = lo; span = Lp - dt(Lp)
    pts = [(CASE_L, rb), (A0, rb)]
    for i in range(1, 91):
        x = span*i/90
        pts.append((A0+x, prof(Lp, Lp-x)))
    a_end = A0 + span
    for p in range(10, 91, 10):
        pts.append((a_end + CAP*math.sin(math.radians(p)), RT*math.cos(math.radians(p))))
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
    prof = bullet_profile()
    # 검은 외곽선: 탄피·탄두 윤곽을 굵은 검은 선으로 먼저 깐다(단색, 반투명 없음).
    for pts in (CASE, prof):
        body.append(f'<polygon points="{poly(pts)}" fill="#000" stroke="#000" stroke-width="{OUTLINE*2}" stroke-linejoin="round"/>')
    body.append(f'<polygon points="{poly(CASE)}" fill="{tone(BRASS, 0.8)}"/>')
    parts = [("rim", CASE[:4], CURVED), ("grv", [(RIM_T, GRV_D/2), (5.0, GRV_D/2)], GROOVE),
             ("gs", [(5.0, GRV_D/2), (7.0, BASE_D/2)], SLOPE),
             ("body", [(7.0, BASE_D/2), (BODY_L, BODY_END_D/2)], CURVED),
             ("sh", [(BODY_L, BODY_END_D/2), (NECK_START, NECK_D/2)], SLOPE),
             ("neck", [(NECK_START, NECK_D/2), (CASE_L, NECK_D/2)], CURVED)]
    for pid, pp, bd in parts:
        region(f"{name}_{pid}", pp, BRASS, defs, body, bd)
    top = prof[-1][0]
    bounds, a = [], top
    for col, d in c["segs"]:
        bounds.append((col, a - d, a)); a -= d
    bounds.append((c["jacket"], CASE_L, a))
    for i, (col, lo, hi) in enumerate(bounds):
        seg = cut_below(cut(prof, lo), hi) if hi < top else cut(prof, lo)
        body.append(f'<polygon points="{poly(seg)}" fill="{tone(col, CURVED[0][1])}"/>')
        region(f"{name}_s{i}", seg, col, defs, body)
    return ('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256" width="256" height="256"><defs>'
            + "".join(defs) + "</defs>" + "".join(body) + "</svg>")

def main():
    os.makedirs(OUT, exist_ok=True)
    os.makedirs(TEX, exist_ok=True)
    ink = shutil.which("inkscape")
    for n, c in TYPES.items():
        p = os.path.join(OUT, f"HD_20X102MM_{n}.svg")
        open(p, "w", encoding="utf-8").write(round_svg(n, c))
        if ink:
            subprocess.run([ink, p, "-o", p[:-4] + ".png", "-w", "256", "-h", "256"], check=True, capture_output=True)
            shutil.copy(p[:-4] + ".png", os.path.join(TEX, os.path.basename(p)[:-4] + ".png"))
    print("done", OUT)

if __name__ == "__main__":
    main()
