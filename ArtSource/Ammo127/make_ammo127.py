"""12.7x99mm(.50 BMG) 탄 텍스처 SVG 생성기. 탄종 10종: M1, M2, M8, M17, M20, M903, M962, MK169, MK211, MK300.

치수(mm)는 .50 BMG 단면 도면(outputs/cartridge_drawing_3.svg)의 수치를 쓴다. 캔버스 512px, 2.22 px/mm
(기존 GreatWar/Ammo/HD_12X99MM*_a/_b 와 같은 척도·위치). 탄종별 팁 색·띠·SLAP 슬리브는 그 기존 텍스처를 따른다. 채색 방식은 Ammo556과 같다(축 기준 줄인 윤곽 3단 셀, 곡면/경사면/홈 바닥 톤 구분,
외곽선·그라데이션·반투명 없음).

    python ArtSource/Ammo127/make_ammo127.py
"""
import math, os, subprocess, shutil

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "output")
S = 2.22            # px per mm
CX, BASE = 256.0, 411.0
PITCH = 49.0        # 5발 묶음의 탄 간격(px)

# ---- 탄피 실치수 (mm) ----
OAL, CASE_L, RIM_D, RIM_T, GRV_D = 138.43, 100.20, 20.421, 2.108, 17.272
BUL_D, NECK_D, NECK_L, BODY_L = 12.979, 14.224, 16.103, 76.352
ANG = math.radians(15 + 44/60)
nr, nstart = NECK_D/2, CASE_L - NECK_L
rs = nr + (nstart - BODY_L)*math.tan(ANG)
BASE_R = 9.85
CASE = [(0, RIM_D/2-0.5), (0.5, RIM_D/2), (RIM_T, RIM_D/2), (RIM_T, GRV_D/2), (4.9, GRV_D/2),
        (7.2, BASE_R), (BODY_L, rs), (nstart, nr), (CASE_L, nr)]
A0 = 113.2          # 탄피 입구 위 원통부 끝

# ---- 탄두: rt 끝 반경, cap 둥근 끝 높이, segs 끝에서부터 색 구간 [(색, 길이mm)] ----
# 실물 식별 도색(미군 .50 BMG 표준): M1 소이탄 파란 팁, M8 API 알루미늄(은색) 팁, M17 예광탄 갈색 팁,
# M20 API-T 빨간 팁+알루미늄 띠, Mk211 초록 팁+알루미늄 띠, M2 볼은 무도색, M903/M962 SLAP은 은색 텅스텐 관통자 +
# 호박색(M903)/빨간색(M962 예광) 플라스틱 새빗. MK169·MK300은 기존 텍스처 색을 그대로 따른다.
# SLAP 형상: 전체 지름 새빗(플라스틱)이 둥글게 좁아지다 끝에서 가는 텅스텐 관통자(Ø5.7)가 길게 드러난다.
SLAP_CYL, SLAP_END, SLAP_PEN = 116.0, 125.0, 125.05
SABOT_NOSE_R, PEN_R, PEN_TIP_R = 3.1, 2.85, 0.35
CU, ALU = "bb6b30", "b8bcc2"
TYPES = {
    "M1":    dict(rt=1.2, cap=0.4, jacket=CU, segs=[("2f64b0", 13.5)]),
    "M2":    dict(rt=1.2, cap=0.4, jacket=CU, segs=[]),
    "M8":    dict(rt=1.2, cap=0.4, jacket=CU, segs=[(ALU, 13.5)]),
    "M17":   dict(rt=1.2, cap=0.4, jacket=CU, segs=[("6b3d1c", 13.5)]),
    "M20":   dict(rt=1.2, cap=0.4, jacket=CU, segs=[("c41a1a", 8.0), (ALU, 5.5)]),
    "M903":  dict(slap=True, jacket="c49a52", segs=[(ALU, OAL - SLAP_PEN)]),
    "M962":  dict(slap=True, jacket="a31f1a", segs=[(ALU, OAL - SLAP_PEN)]),
    "MK169": dict(rt=1.2, cap=0.4, jacket=CU, segs=[("d5b211", 8.0), ("dadada", 5.5)]),
    "MK211": dict(rt=1.2, cap=0.4, jacket=CU, segs=[("599620", 8.0), (ALU, 5.5)]),
    "MK300": dict(rt=1.2, cap=0.4, jacket=CU, segs=[("599620", 8.0), ("bd1010", 5.5)]),
}
BRASS = "d5a515"

def slap_profile():
    rb = BUL_D/2
    pts = [(CASE_L, rb), (SLAP_CYL, rb)]
    n = 24
    for i in range(1, n+1):               # 새빗 앞쪽: 1/4 타원으로 둥글게 좁아짐
        t = i/n
        pts.append((SLAP_CYL + (SLAP_END-SLAP_CYL)*t, SABOT_NOSE_R + (rb-SABOT_NOSE_R)*math.sqrt(1-t*t)))
    pts.append((SLAP_PEN, PEN_R))        # 새빗 끝면에서 관통자로 한 단 내려감
    L = OAL - SLAP_PEN
    cyl = 2.0                            # 관통자 원통부 뒤 접선 오자이브 + 끝
    pts.append((SLAP_PEN + cyl, PEN_R))
    m = 40
    for i in range(1, m+1):
        t = i/m
        pts.append((SLAP_PEN + cyl + (L-cyl)*t, PEN_TIP_R + (PEN_R-PEN_TIP_R)*(1-t**1.6)))
    return pts

def bullet_profile(c):
    if c.get("slap"): return slap_profile()
    rb = BUL_D/2
    target = (OAL - A0) - c["cap"]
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
    lo, hi = target, target*3
    for _ in range(80):
        m = (lo+hi)/2
        if m - dt(m) < target: lo = m
        else: hi = m
    Lp = lo; span = Lp - dt(Lp)
    pts = [(CASE_L, rb), (A0, rb)]
    N = 90
    for i in range(1, N+1):
        x = span*i/N
        pts.append((A0+x, prof(Lp, Lp-x)))
    a_end = A0 + span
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
    body.append(f'<polygon points="{poly(CASE)}" fill="{tone(BRASS, 0.8)}"/>')
    parts = [("rim", CASE[:4], CURVED), ("grv", [(RIM_T, GRV_D/2), (4.9, GRV_D/2)], GROOVE),
             ("gs", [(4.9, GRV_D/2), (7.2, BASE_R)], SLOPE),
             ("body", [(7.2, BASE_R), (BODY_L, rs)], CURVED), ("sh", [(BODY_L, rs), (nstart, nr)], SLOPE),
             ("neck", [(nstart, nr), (CASE_L, nr)], CURVED)]
    for pid, pp, bd in parts:
        region(f"{name}_{pid}", pp, BRASS, defs, body, bd)
    # 색 구간은 구리색 위에 겹치지 않고 구간 경계에서 잘라 따로 칠한다(가장자리에 구리색이 비치지 않게).
    top = prof[-1][0]
    bounds, a = [], top
    for col, d in c["segs"]:
        bounds.append((col, a - d, a)); a -= d
    bounds.append((c["jacket"], CASE_L, a))
    for i, (col, lo, hi) in enumerate(bounds):
        seg = cut_below(cut(prof, lo), hi) if hi < top else cut(prof, lo)
        body.append(f'<polygon points="{poly(seg)}" fill="{tone(col, CURVED[0][1])}"/>')
        region(f"{name}_s{i}", seg, col, defs, body)
    # 입구 크림프 홈(캐넬루어): 탄두가 탄피에 물리는 자리의 어두운 띠
    cann = cut_below(cut(prof, 103.0), 104.4)
    region(f"{name}_can", cann, tone(c["jacket"], 0.62)[1:], defs, body)
    return defs, body

HEAD = ('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512" width="512" height="512">'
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
    for n, c in TYPES.items():
        for prefix, fn in (("_a", svg_single), ("_b", svg_group)):
            p = os.path.join(OUT, f"HD_12X99MM{n}{prefix}.svg")
            open(p, "w", encoding="utf-8").write(fn(n, c))
            if ink:
                subprocess.run([ink, p, "-o", p[:-4] + ".png", "-w", "512", "-h", "512"], check=True, capture_output=True)
    print("done", OUT)

if __name__ == "__main__":
    main()
