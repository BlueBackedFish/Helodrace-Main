"""40x46mm 저속 유탄 텍스처 SVG 생성기 (M381 HE, M433 HEDP, M576 MP, M651 CS, 스펀지, M441 HE, XM1060 열압력탄).

치수(mm)는 C.I.P. TAB X 40x46(미국) 도면(tabxcal-en-page17)을 쓴다: 림 Ø43.61 두께 1.93, 헤드 Ø41.15,
통 Ø40.51. 탄종별 형상은 실물 사진·TM 43-0001-28 도면을 따른다: M381 접선 오자이브(전체 98.8mm), M433 검은 띠+은색 링+
둥근 돔, M576 검은 플라스틱 캡+가는 원통(67.2mm), M651 회색 캡+빨간 띠(116.1mm). 회전 밴드 홈 두 줄이 탄피/탄두 이음선에 있다.
채색: 공격용(M381·M433·M576) 탄피·몸통은 MCT 도색, 비살상용(M651·스펀지)은 무도색 알루미늄·회색.
캔버스 256px, 2.0 px/mm. 셀 채색 방식은 Ammo556과 같다(축 기준 줄인 윤곽 3단, 외곽선·그라데이션·반투명 없음).

    python ArtSource/Ammo40/make_ammo40.py
"""
import math, os, subprocess, shutil

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "output")
S = 2.0
CX, BASE = 127.5, 244.0
OUTLINE = 10.0      # 외곽선 두께(px), 검은 단색
ITEM_SCALE = 0.92   # 두꺼운 외곽선이 캔버스에서 잘리지 않도록 아이템 아이콘 탄약 크기를 줄이는 배율

# ---- C.I.P. 치수 (mm) ----
G_D, D_D, H_D, RIM_T = 43.61, 41.15, 40.51, 1.93
RT = H_D / 2
MCT = "b49a6a"       # 공격용 도색
ALU = "c3c7cc"       # 무도색 알루미늄
GRAY = "9aa0a6"
YEL, BLACK, GOLD = "e0b62a", "2a2d33", "b7993a"
ORANGE, STEELGRAY = "dd9a2c", "b6bcc1"

def base_pts(joint):
    """플랜지·헤드 테이퍼·통 + 이음선의 회전 밴드 홈 두 줄(joint에서 joint+3.6)."""
    pts = [(0, G_D/2-0.4), (0.4, G_D/2), (RIM_T, G_D/2), (RIM_T, D_D/2), (8.0, D_D/2), (12.0, RT), (joint, RT)]
    for k in range(2):
        a = joint + 1.8*k
        pts += [(a, RT+0.5), (a+1.0, RT+0.5), (a+1.0, RT), (a+1.8, RT)]
    return pts, joint + 3.6

def dome(a0, top, r0, r_top, n=40, p=2.0):
    return [(a0 + (top-a0)*i/n, r_top + (r0-r_top)*(1-(i/n)**p)**(1/p)) for i in range(1, n+1)]

def round_edge(a_edge, top, r, rr, n=10):
    pts = []
    for i in range(1, n+1):
        t = math.radians(90*i/n)
        pts.append((a_edge + rr*math.sin(t), r - rr + rr*math.cos(t)))
    return pts

def t_m381():
    top, j = 98.8, 50.0
    pts, a = base_pts(j)
    pts += dome(top-32.8, top, RT, 3.0, p=1.7)       # TM 43-0001-28: 둥근 끝의 접선 오자이브
    return dict(top=top, joint=j, prof=pts, case=MCT, segs=[(53.6, ALU), (66.0, STEELGRAY), (top, ORANGE)])
def t_m433():
    top, j = 99.0, 44.0
    pts, a = base_pts(j)
    pts += dome(top-25.8, top, RT, 0.6, p=2.0)       # 사진: 거의 반구형 돔
    return dict(top=top, joint=j, prof=pts, case=MCT, segs=[(69.0, BLACK), (73.5, ALU), (top, GOLD)])
def t_m576():
    top, j = 67.2, 42.0
    pts, a = base_pts(j)
    pts += [(55.0-5.0, RT)] + round_edge(50.0, 55.0, RT, 5.0)[:] + [(55.0, 11.2), (top, 11.2), (top, 0.4)]
    return dict(top=top, joint=j, prof=pts, case=MCT, segs=[(55.0, BLACK), (top, "3a3d44")])
def t_m651():
    top, j = 116.1, 47.0
    pts, a = base_pts(j)
    pts += [(top-9.0, RT)] + round_edge(top-9.0, top, RT, 9.0) + [(top, 0.4)]
    return dict(top=top, joint=j, prof=pts, case=ALU, segs=[(65.0, "d5421c"), (top, "d3d0c2")])
def t_sponge():
    top, j = 98.0, 46.0
    pts, a = base_pts(j)
    pts += [(top-20.0, RT)] + dome(top-20.0, top, RT, 0.6, p=2.0)
    return dict(top=top, joint=j, prof=pts, case=ALU, segs=[(62.0, BLACK), (top, "2b7fc2")])   # 원래 색: 청색 머리 + 검정 링
def t_xm1060():
    top, j = 135.0, 28.0                              # 사진: 짧은 알루미늄 탄피 + 긴 카키 몸통 + 반구 돔
    pts, a = base_pts(j)
    pts += [(108.0, RT)] + dome(111.0, top, RT, 0.6, p=2.0)[:0] + [(111.0, RT)] + dome(111.0, top, RT, 0.6, p=2.0)
    return dict(top=top, joint=j, prof=pts, case="c9bba3", segs=[(a, ALU), (108.0, "7b6e50"), (111.0, ALU), (top, "e39a1d")], scale=1.75)
def t_m441():
    top, j = 99.0, 50.0
    pts, a = base_pts(j)
    pts += dome(top-24.0, top, RT, 0.8, p=2.0)
    return dict(top=top, joint=j, prof=pts, case=MCT, segs=[(53.6, ALU), (73.0, "2f8f7c"), (75.0, ALU), (top, "cdb676")])

TYPES = {"M381HE": t_m381, "M433DP": t_m433, "M576MP": t_m576, "M651CS": t_m651, "Sponge": t_sponge, "XM1060": t_xm1060, "M441": t_m441}
LAUNCHER_NAMES = {"M433DP": "M433HEDP"}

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



def round_group(name, fn, with_outline=False):
    defs, body, outline = [], [], []
    global S
    t = fn(); j, prof = t["joint"], t["prof"]
    S = t.get("scale", 2.0) * (ITEM_SCALE if with_outline else 1.0)
    cparts = [("fl", [(0, G_D/2-0.4), (0.4, G_D/2), (RIM_T, G_D/2), (RIM_T, D_D/2)], CURVED),
              ("tp", [(RIM_T, D_D/2), (8.0, D_D/2), (12.0, RT)], SLOPE),
              ("tb", [(12.0, RT), (j, RT)], CURVED)]
    for pid, pp, bd in cparts:
        outline.append(pp)
        region(f"{name}_{pid}", pp, t["case"], defs, body, bd)
    lo = j
    for i, (hi, col) in enumerate(t["segs"]):
        seg = cut_below(cut(prof, lo), hi + (0.3 if i < len(t["segs"])-1 else 0))
        outline.append(seg)
        region(f"{name}_s{i}", seg, col, defs, body)
        lo = hi
    if with_outline:
        # 검은 외곽선: 모든 영역 윤곽을 굵은 검은 선으로 먼저 깐다(단색, 반투명 없음).
        base = [f'<polygon points="{poly(pp)}" fill="#000" stroke="#000" stroke-width="{OUTLINE*2}" stroke-linejoin="round"/>' for pp in outline]
        body[:0] = base
    return defs, body

HEAD = ('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256" width="256" height="256"><defs>')

def svg_single(name, fn):
    defs, body = round_group(name, fn, with_outline=True)
    return HEAD + "".join(defs) + "</defs>" + "".join(body) + "</svg>"

def launcher_svg(name, fn):
    """AR-15 그래프 장전 애니메이션용 가로 방향 탄약 그림."""
    t = fn()
    scale = t.get("scale", 2.0)
    width_mm, height_mm = t["top"], G_D
    view_x = 256 - BASE
    view_y = CX - G_D * scale / 2
    view_width, view_height = width_mm * scale, height_mm * scale
    out_width = round(width_mm / height_mm * 103)
    global S
    old_scale = S
    defs, body = round_group(name, fn)
    S = old_scale
    return (
        f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="{view_x:.2f} {view_y:.2f} {view_width:.2f} {view_height:.2f}" '
        f'width="{out_width}" height="103"><defs>' + "".join(defs) + "</defs>"
        '<g transform="rotate(90 128 128)">' + "".join(body) + "</g></svg>"
    ), out_width

def main():
    os.makedirs(OUT, exist_ok=True)
    launch_out = os.path.join(OUT, "launcher")
    os.makedirs(launch_out, exist_ok=True)
    ink = shutil.which("inkscape")
    for n, fn in TYPES.items():
        p = os.path.join(OUT, f"HD_40MMLow{n}.svg")
        open(p, "w", encoding="utf-8").write(svg_single(n, fn))
        if ink:
            subprocess.run([ink, p, "-o", p[:-4] + ".png", "-w", "256", "-h", "256"], check=True, capture_output=True)
        side_svg, side_width = launcher_svg(n, fn)
        launcher_name = LAUNCHER_NAMES.get(n, n)
        side = os.path.join(launch_out, f"HDG_AR15_Grenade_{launcher_name}.svg")
        open(side, "w", encoding="utf-8").write(side_svg)
        if ink:
            subprocess.run([ink, side, "-o", side[:-4] + ".png", "-w", str(side_width), "-h", "103"], check=True, capture_output=True)
    print("done", OUT)

if __name__ == "__main__":
    main()
