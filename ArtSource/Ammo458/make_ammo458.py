""".458 SOCOM 탄종 및 빈 탄피 텍스처 SVG/PNG 생성기.

치수(mm)는 C.I.P. 458 SOCOM TAB. I 도면(Cartridge Maxi)을 쓴다:
림 Ø12.01 두께 1.32, 추출 홈 Ø10.34 폭 1.40, 몸통 Ø13.83→13.56,
어깨 L1 29.91 → L2 31.15(칼라 Ø12.40), 탄피 길이 L3 40.13, 탄 전장 L6 57.15, 탄두 Ø11.63.
캔버스 256px, 2.15 px/mm(Ammo556과 같은 척도), 탄은 세로·끝이 위, 캔버스 중앙.
채색은 Ammo556과 같다(축 기준 줄인 윤곽 3단 셀, 곡면/경사면/홈 바닥 톤 구분, 외곽선·그라데이션·반투명 없음).

출력:
- ArtSource/Ammo458/output/HD_Bullet_458*.svg/.png, HD_Case_458Socom.svg/.png
- Textures/Weapons/Modular/Ammunition/HD_Bullet_458*.png (세로 단발 탄 아이콘 / 복합탄창 UI 원본)
- Textures/Weapons/Modular/Ammunition/Shell/HD_Shell_458Socom.png (세로 빈 탄피)
- ArtSource/FullTextures/Weapons/ModularGraph/AR15/HDG_AR15_Round_458*.png (가로 탄창/약실용, 141x35)
- ArtSource/FullTextures/Weapons/ModularGraph/AR15/HDG_AR15_Case_458.png (가로 탄피 배출용, 탄두 제거)

    python ArtSource/Ammo458/make_ammo458.py
"""
import math, os, subprocess, shutil
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, "..", ".."))
OUT = os.path.join(HERE, "output")
TEX_BULLET = os.path.join(ROOT, "Textures", "Weapons", "Modular", "Ammunition")
TEX_SHELL = os.path.join(TEX_BULLET, "Shell")
TEX_AR15 = os.path.join(ROOT, "ArtSource", "FullTextures", "Weapons", "ModularGraph", "AR15")

S = 2.15
L6, L3 = 57.15, 40.13
CX, BASE = 128.0, 128.0 + L6 * S / 2

R1, RIM_T, E1, E, GRV_W = 12.01, 1.32, 10.34, 4.35, 1.40
P1, P2, H1 = 13.83, 13.56, 12.40
L1, L2 = 29.91, 31.15
G1 = 11.63
f = 0.30
CASE = [(0, R1/2-f), (f, R1/2), (RIM_T, R1/2), (RIM_T, E1/2), (RIM_T+GRV_W, E1/2),
        (E, P1/2), (L1, P2/2), (L2, H1/2), (L3, H1/2)]
BRASS = "d5a515"

TYPES = {
    # 300gr JHP: 구리 피갑 + 할로우 포인트 평탄 팁
    "458JHP": dict(cyl=4.0, rt=2.2, jacket="bb6b30", hollow="3a2a20", ar15="HDG_AR15_Round_458Socom"),
    # 500gr Subsonic FMJ: 길고 묵직한 아음속 라운드노즈
    "458Sub500": dict(cyl=8.0, rt=3.3, jacket="9a5828", ar15="HDG_AR15_Round_458Sub500"),
    # Barnes 300gr TAC-TX: 모노리식 동탄 + 파란 폴리머 팁
    "458TacTx": dict(cyl=3.5, rt=0.7, jacket="c87236", tip_len=4.4, tip_color="1f5ea8", ar15="HDG_AR15_Round_458TacTx"),
    # Hornady 325gr FTX: 구리 피갑 + 빨간 Flex Tip
    "458Ftx": dict(cyl=4.2, rt=0.8, jacket="bb6b30", tip_len=4.0, tip_color="b82622", ar15="HDG_AR15_Round_458Ftx"),
    # Lehigh 300gr Xtreme Penetrator: 절삭 동탄 + 플루트 관통 탄두
    "458XP": dict(cyl=4.8, rt=2.5, jacket="d28446", flute="8a4c1e", ar15="HDG_AR15_Round_458XP"),
    # 405gr Hard Cast: 경질 납 평두탄 + 구리 가스체크 밴드
    "458Cast": dict(cyl=6.5, rt=3.6, jacket="5e6268", band_len=2.2, band_color="b86c32", ar15="HDG_AR15_Round_458Cast"),
}


def bullet_profile(c):
    rb = G1 / 2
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


def slice_profile(pts, a_min, a_max):
    """프로파일에서 높이 [a_min, a_max] 구간만 보간해 자른다."""
    out = []
    for i in range(len(pts) - 1):
        a0, r0 = pts[i]
        a1, r1 = pts[i + 1]
        if a1 < a_min or a0 > a_max:
            continue
        if a0 < a_min <= a1 and a1 > a0:
            t = (a_min - a0) / (a1 - a0)
            out.append((a_min, r0 + (r1 - r0) * t))
        elif a0 >= a_min:
            out.append((a0, r0))
        if a0 <= a_max < a1 and a1 > a0:
            t = (a_max - a0) / (a1 - a0)
            out.append((a_max, r0 + (r1 - r0) * t))
    if pts[-1][0] <= a_max and pts[-1][0] >= a_min:
        out.append(pts[-1])
    return out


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


CURVED = [(1.00, 0.80), (0.80, 1.00), (0.40, 1.10)]
SLOPE = [(1.00, 0.72), (0.80, 0.85), (0.45, 0.98)]
GROOVE = [(1.00, 0.68), (0.80, 0.80), (0.45, 0.94)]


def region(rid, pts, base, defs, body, bands=None):
    if len(pts) < 2:
        return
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
    return p[:-4] + ".png"


def case_group(name, y_shift_mm=0.0):
    """탄두 없이 .458 SOCOM 황동 탄피만 그린다."""
    defs, body = [], []
    pts = [(a + y_shift_mm, r) for a, r in CASE]
    body.append(f'<polygon points="{poly(pts)}" fill="{tone(BRASS, 0.8)}"/>')
    parts = [("rim", pts[:4], CURVED), ("grv", pts[3:5], GROOVE), ("gs", pts[4:6], SLOPE),
             ("body", pts[5:7], CURVED), ("sh", pts[6:8], SLOPE), ("neck", pts[7:9], CURVED)]
    for pid, pp, bd in parts:
        region(f"{name}_{pid}", pp, BRASS, defs, body, bd)
    return defs, body


def round_group(name, c):
    defs, body = case_group(name)
    bpts = bullet_profile(c)
    if "tip_len" in c:
        split = L6 - c["tip_len"]
        region(f"{name}_jkt", slice_profile(bpts, L3, split), c["jacket"], defs, body)
        region(f"{name}_tip", slice_profile(bpts, split, L6), c["tip_color"], defs, body)
    elif "band_len" in c:
        split = L3 + c["band_len"]
        region(f"{name}_band", slice_profile(bpts, L3, split), c["band_color"], defs, body)
        region(f"{name}_jkt", slice_profile(bpts, split, L6), c["jacket"], defs, body)
    else:
        region(f"{name}_jkt", bpts, c["jacket"], defs, body)
    if "hollow" in c:
        # 할로우 포인트 팁 끝단 음영
        hpts = slice_profile(bpts, L6 - 0.9, L6)
        if len(hpts) >= 2:
            body.append(f'<polygon points="{poly(hpts, 0.72)}" fill="#{c["hollow"]}"/>')
    if "flute" in c:
        # Xtreme Penetrator 플루트 절삭면 음영
        fpts = slice_profile(bpts, L3 + c["cyl"] + 1.0, L6 - 0.6)
        if len(fpts) >= 2:
            body.append(f'<polygon points="{poly(fpts, 0.38)}" fill="#{c["flute"]}"/>')
    return defs, body


def export_horizontal(src_png, dst_png, target_h=35):
    """세로 256x256 PNG를 90도 시계방향 회전(림 왼쪽, 탄두 오른쪽)해 AR-15 캔버스 척도로 저장한다."""
    im = Image.open(src_png).convert("RGBA")
    bbox = im.getchannel("A").getbbox()
    cropped = im.crop(bbox).rotate(-90, expand=True)
    # 256px 세로 기준: 지름 13.83mm * 2.15 = 29.7px -> AR-15 캔버스에서 35px 높이(scale ~1.178)
    scale = target_h / cropped.height
    w = max(1, round(cropped.width * scale))
    resized = cropped.resize((w, target_h), Image.LANCZOS)
    os.makedirs(os.path.dirname(dst_png), exist_ok=True)
    resized.save(dst_png)
    return resized.size


def main():
    os.makedirs(TEX_BULLET, exist_ok=True)
    os.makedirs(TEX_SHELL, exist_ok=True)
    os.makedirs(TEX_AR15, exist_ok=True)
    for n, c in TYPES.items():
        defs, body = round_group(n, c)
        png = write(f"HD_Bullet_{n}", defs, body)
        shutil.copyfile(png, os.path.join(TEX_BULLET, f"HD_Bullet_{n}.png"))
        sz = export_horizontal(png, os.path.join(TEX_AR15, c["ar15"] + ".png"), target_h=35)
        print(f"  {n}: upright + {c['ar15']}.png {sz}")
    # 빈 탄피 (탄두 제거, 캔버스 중앙 정렬)
    cdefs, cbody = case_group("458Case", y_shift_mm=(L6 - L3) / 2.0)
    cpng = write("HD_Case_458Socom", cdefs, cbody)
    shutil.copyfile(cpng, os.path.join(TEX_SHELL, "HD_Shell_458Socom.png"))
    csz = export_horizontal(cpng, os.path.join(TEX_AR15, "HDG_AR15_Case_458.png"), target_h=35)
    print(f"  Case: HD_Shell_458Socom.png + HDG_AR15_Case_458.png {csz}")
    print("done", OUT)


if __name__ == "__main__":
    main()
