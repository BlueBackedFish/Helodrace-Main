"""40x46mm 저속 유탄 텍스처 SVG 생성기 (기존 5종: M381 HE, M433 HEDP, M576 MP, M651 CS, 스펀지).

치수(mm)는 C.I.P. TAB X 40x46(미국) 도면(tabxcal-en-page17)을 쓴다: 림 Ø43.61 두께 1.93, 헤드 Ø41.15,
통 Ø40.51, 전체 길이 최대 110, 탄두 상단 돔 R19.81. 탄종별 전체 길이·탄두 윤곽은 공개 자료(M381 98.8mm, M576 67.2mm,
M651 116.1mm)와 기존 텍스처 비례를 따르고, 채색은 새로 정했다(구리·황동 계열이 아닌 알루미늄 금색 탄피 + 탄종별 도색).
캔버스 256px, 2.0 px/mm. 셀 채색 방식은 Ammo556과 같다(축 기준 줄인 윤곽 3단, 외곽선·그라데이션·반투명 없음).

    python ArtSource/Ammo40/make_ammo40.py
"""
import math, os, subprocess, shutil

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "output")
S = 2.0
CX, BASE = 127.5, 244.0

# ---- C.I.P. 치수 (mm) ----
G_D, D_D, H_D, RIM_T = 43.61, 41.15, 40.51, 1.93
RT = H_D / 2
JOINT = 46.0          # 탄피 입구(40x46의 46): 탄피와 탄두가 만나는 이음선
CASE_COL = "c8a24c"   # 양극산화 알루미늄 금색
JOINT_COL = "7a6428"

def base_pts():
    return [(0, G_D/2-0.4), (0.4, G_D/2), (RIM_T, G_D/2), (RIM_T, D_D/2), (8.0, D_D/2), (12.0, RT), (JOINT, RT)]

def dome(a0, top, r0, r_top, n=40, p=2.0):
    """a0에서 반경 r0, top에서 반경 r_top(평평한 끝면 반경)로 닫히는 둥근 돔."""
    pts = []
    for i in range(1, n+1):
        t = i/n
        pts.append((a0 + (top-a0)*t, r_top + (r0-r_top)*(1-t**p)**(1/p)))
    return pts

def rounded_top(a_edge, top, r, rr=3.0, n=10):
    pts = [(a_edge, r)]
    for i in range(1, n+1):
        t = math.radians(90*i/n)
        pts.append((top-rr + rr*math.sin(t), r-rr + rr*math.cos(t)))
    return pts

OD, YEL, STEEL = "6a7a3c", "e0b62a", "9aa0a8"
# parts: (끝 a, 색) 목록은 아래에서 위로. 윤곽은 outline(), 색 구간은 segs.
def t_m381():
    top = 98.8
    pts = base_pts() + dome(top-19.81, top, RT, 0.4, p=2.0)
    return top, pts, [(top-19.81-8, OD), (top-19.81-3.5, YEL), (top-19.81, OD), (top-5.0, OD), (top, STEEL)]
def t_m433():
    top = 99.0
    pts = base_pts() + dome(top-13.5, top-3.0, RT, 8.0, p=2.0)
    pts += [(top-3.0, 8.0), (top-3.0, 8.0), (top, 8.0), (top, 0.4)]
    return top, pts, [(top-13.5-8, OD), (top-13.5-3.5, YEL), (top-3.0, OD), (top, STEEL)]
def t_m576():
    top = 67.2
    pts = base_pts() + [(60.0, RT), (60.0, RT-1.2), (top-2.0, RT-1.2)]
    for i in range(1, 9):
        t = math.radians(90*i/8)
        pts.append((top-2.0 + 2.0*math.sin(t), RT-1.2-2.0 + 2.0*math.cos(t)))
    pts.append((top, 0.4))
    return top, pts, [(60.0, "30343a"), (top, STEEL)]
def t_m651():
    top = 116.1
    pts = base_pts() + [(104.0, RT), (104.0, RT-0.9), (top-3.0, RT-0.9)]
    for i in range(1, 9):
        t = math.radians(90*i/8)
        pts.append((top-3.0 + 3.0*math.sin(t), RT-0.9-3.0 + 3.0*math.cos(t)))
    pts.append((top, 0.4))
    return top, pts, [(70.0, "a9afb6"), (77.0, "b8321f"), (104.0, "a9afb6"), (top, "2e3238")]
def t_sponge():
    top = 98.0
    pts = base_pts() + [(70.0, RT), (70.0, RT-0.9)] + dome(70.0, top, RT-0.9, 6.0, p=2.0)
    pts.append((top, 0.4))
    return top, pts, [(70.0, "2a2d33"), (top, "f0a020")]

TYPES = {"M381HE": t_m381, "M433DP": t_m433, "M576MP": t_m576, "M651CS": t_m651, "Sponge": t_sponge}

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


def round_group(name, fn):
    defs, body = [], []
    top, prof, segs = fn()
    # 탄피: 플랜지(곡면) · 헤드 테이퍼(경사면) · 통(곡면) · 이음선 홈
    cparts = [("fl", [(0, G_D/2-0.4), (0.4, G_D/2), (RIM_T, G_D/2), (RIM_T, D_D/2)], CURVED),
              ("tp", [(RIM_T, D_D/2), (8.0, D_D/2), (12.0, RT)], SLOPE),
              ("tb", [(12.0, RT), (JOINT-1.2, RT)], CURVED),
              ("jt", [(JOINT-1.2, RT), (JOINT+0.6, RT)], GROOVE)]
    for pid, pp, bd in cparts:
        col = JOINT_COL if pid == "jt" else CASE_COL
        region(f"{name}_{pid}", pp, col, defs, body, bd)
    # 탄두 색 구간(이음선 위): 다음 구간이 위에 덮이도록 조금 겹쳐 그려 이음새를 없앤다.
    lo = JOINT + 0.6
    for i, (hi, col) in enumerate(segs):
        seg = cut_below(cut(prof, lo), hi + (0.3 if i < len(segs)-1 else 0))
        region(f"{name}_s{i}", seg, col, defs, body)
        lo = hi
    return defs, body

HEAD = ('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256" width="256" height="256"><defs>')

def svg_single(name, fn):
    defs, body = round_group(name, fn)
    return HEAD + "".join(defs) + "</defs>" + "".join(body) + "</svg>"

def main():
    os.makedirs(OUT, exist_ok=True)
    ink = shutil.which("inkscape")
    for n, fn in TYPES.items():
        p = os.path.join(OUT, f"HD_40MMLow{n}.svg")
        open(p, "w", encoding="utf-8").write(svg_single(n, fn))
        if ink:
            subprocess.run([ink, p, "-o", p[:-4] + ".png", "-w", "256", "-h", "256"], check=True, capture_output=True)
    print("done", OUT)

if __name__ == "__main__":
    main()
