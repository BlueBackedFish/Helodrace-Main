"""20x102mm 단발 탄 텍스처 생성기: HEI(M56A3), HEI-T(M242), API(M53).

치수(mm)는 NATO 20x102 탄 도면(M56A3 HEI / PGU-28/B)의 수치를 쓴다: 전장 168.0, 탄피 길이 101.90, 림 지름 29.59,
탄피 밑 지름 25.53(0.035/in 테이퍼로 84.53 지점에서 28.07), 어깨 38° 포함각 후 목 지름 26.67, 탄두 지름 19.91, 탄두 띠 지름 21.03,
탄두 끝: 30° 원뿔 구간 21.97 + 반지름 2R(50.8) 오자이브 + 끝 둥근 반지름 3.60. 캔버스 256px, 1.00 px/mm: 기존
HD_20X102MM_a.png 와 탄피 길이·밑면 위치(탄 밑 y=207.5)가 같다(탄두가 도면대로 길어 끝은 y≈39.5). 기존 텍스처처럼 검은 외곽선
(5px)을 두른다. 채색 방식은 Ammo556과 같다(축 기준 줄인 윤곽 3단 셀, 곡면/경사면/홈 바닥 톤 구분, 그라데이션·블러·반투명 없음).
미군 식별색: HEI 노란 탄체+회색 신관 끝에 빨간 띠, HEI-T 노란 탄체+빨간 신관부(예광), API 검은 탄체+빨간 끝. 탄두 띠는 구리색.
_a/_b 는 건드리지 않으므로 파일명은 HD_20X102MM_<탄종>.png.

    python ArtSource/Ammo20/make_ammo20.py
"""
import math, os, subprocess, shutil

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "output")
TEX = os.path.join(HERE, "..", "..", "Textures", "Weapons", "ColdWar", "Ammo", "20x102mm")
S = 1.00            # px per mm
CX, BASE = 128.0, 207.5
OUTLINE = 5.0       # 외곽선두께(px)

# ---- 탄피 실치수 (mm) ----
OAL, CASE_L = 168.0, 101.90
RIM_D, RIM_T, GRV_D = 29.59, 1.6, 24.8      # 림 지름, 림 두께(근사), 추출 홈 지름(근사)
BASE_D, BODY_D, BODY_L = 25.53, 28.07, 84.53
SH_L, NECK_D = 86.56, 26.67                 # 38° 어깨 끝, 목 지름
MOUTH_D = 23.2                              # 입구 조임 지름(근사)
BUL_D, BAND_D, BAND_L = 19.91, 21.03, 3.6
CASE = [(0, RIM_D/2-0.5), (0.5, RIM_D/2), (RIM_T, RIM_D/2), (RIM_T, GRV_D/2), (3.04, GRV_D/2),
        (4.4, BASE_D/2), (BODY_L, BODY_D/2), (SH_L, NECK_D/2), (93.0, NECK_D/2),
        (98.5, MOUTH_D/2), (CASE_L, MOUTH_D/2)]
TIP_R, CONE_L, ARC_R = 3.60, 21.97, 50.8    # 끝 둥근 반지름, 끝 원뿔 구간 길이, 오자이브 반지름
CONE_HALF = math.radians(15)                # 30° 포함각

COPPER = "bb6b30"
YELLOW, RED, GRAY, BLACK = "efcf1d", "c41a1a", "b4b8be", "26262a"
# segs: 끝에서부터 색 구간 [(색, 길이mm)], jacket: 나머지 탄체 색
TYPES = {
    "HEI":  dict(jacket=YELLOW, segs=[(GRAY, 5.0), (RED, 4.0)]),
    "HEIT": dict(jacket=YELLOW, segs=[(RED, 12.0)]),
    "API":  dict(jacket=BLACK, segs=[(RED, 12.0)]),
}
BRASS = "d5a515"

def bullet_profile():
    rb = BUL_D/2
    # 끝 둥근 부분과 접하는 원뿔: 접점 반지름 R cos15, 접점 a = OAL-R+R sin15
    tan_a = OAL - TIP_R + TIP_R*math.sin(CONE_HALF)
    tan_r = TIP_R*math.cos(CONE_HALF)
    cone_start = OAL - CONE_L
    r_cone = tan_r + (tan_a - cone_start)*math.tan(CONE_HALF)
    drop = rb - r_cone
    x_arc = math.sqrt(ARC_R**2 - (ARC_R-drop)**2)
    arc_start = cone_start - x_arc
    pts = [(CASE_L, rb), (arc_start, rb)]
    for i in range(1, 41):
        x = x_arc*i/40
        pts.append((arc_start+x, rb - (ARC_R - math.sqrt(ARC_R**2 - x*x))))
    pts.append((tan_a, tan_r))
    for deg in range(16, 91, 5):
        ph = math.radians(deg)
        pts.append((OAL-TIP_R + TIP_R*math.sin(ph), TIP_R*math.cos(ph)))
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
    parts = [("rim", CASE[:4], CURVED), ("grv", [(RIM_T, GRV_D/2), (3.04, GRV_D/2)], GROOVE),
             ("gs", [(3.04, GRV_D/2), (4.4, BASE_D/2)], SLOPE),
             ("body", [(4.4, BASE_D/2), (BODY_L, BODY_D/2)], CURVED),
             ("sh", [(BODY_L, BODY_D/2), (SH_L, NECK_D/2)], SLOPE),
             ("neck", [(SH_L, NECK_D/2), (93.0, NECK_D/2)], CURVED),
             ("mt", [(93.0, NECK_D/2), (98.5, MOUTH_D/2)], SLOPE),
             ("mouth", [(98.5, MOUTH_D/2), (CASE_L, MOUTH_D/2)], CURVED)]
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
    # 탄두 띠(구리색): 탄피 입구 위로 드러난 구간
    band = [(CASE_L, BAND_D/2), (CASE_L+BAND_L, BAND_D/2)]
    body.append(f'<polygon points="{poly(band)}" fill="{tone(COPPER, CURVED[0][1])}"/>')
    region(f"{name}_band", band, COPPER, defs, body)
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
