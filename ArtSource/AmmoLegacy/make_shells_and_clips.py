"""Generates missing legacy/CIP round, spent casing (HD_Shell_*), and M1903 5-round stripper clip textures.

1. .30 Carbine (7.62x33mm) round from C.I.P. dimensions (L3=32.77, L6=42.67, R1=9.14, P1=9.04, P2=8.48, G1=7.82 mm).
2. Fired casing textures (HD_Shell_*) derived from each caliber's SVG case profile, with carbon soot near the mouth
   and a dark open-mouth rim, rendered upright on a 256x256 canvas at 2.15 px/mm (matching HD_Shell_3006.png):
   - HD_Shell_30Carbine (.30 Carbine)
   - HD_Shell_30Army (.30-40 Krag / .30 Army)
   - HD_Shell_12ga (12/70 open-crimp fired red hull from Ammo12ga)
   - HD_Shell_44Rimfire (.44 Henry Rimfire copper case)
   - HD_Shell_4570 (.45-70 Government)
   - HD_Shell_3018Auto (.30-18 Auto Pedersen)
3. M1903 5-round .30-06 stripper clip (HD_Clip_3006_5rd) built from Ammo3006's HD_3006_M2Ball.svg.

    python ArtSource/AmmoLegacy/make_shells_and_clips.py
"""
import copy
import math
import os
import shutil
import subprocess
import xml.etree.ElementTree as ET

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "output")
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
SHELL_DIR = os.path.join(REPO, "Textures", "Weapons", "Modular", "Ammunition", "Shell")
GW_AMMO_DIR = os.path.join(REPO, "Textures", "Weapons", "GreatWar", "Ammo")

S = 2.15
CX = 128.0
SVG_NS = "http://www.w3.org/2000/svg"

BRASS = "d5a515"
COPPER_CASE = "c47d45"
GILDING = "bb6b30"
RED_HULL = "c8342a"
CLIP_STEEL = "4a5058"
SOOT_RGB = (0x3a, 0x2e, 0x20)
MOUTH_COL = "#241b12"

CURVED = [(1.00, 0.80), (0.80, 1.00), (0.40, 1.10)]
SLOPE = [(1.00, 0.72), (0.80, 0.85), (0.45, 0.98)]
GROOVE = [(1.00, 0.68), (0.80, 0.80), (0.45, 0.94)]


def hex2rgb(h):
    h = h.lstrip("#")
    return tuple(int(h[i:i + 2], 16) for i in (0, 2, 4))


def tone(h, fct):
    c = hex2rgb(h)
    v = [x * fct for x in c] if fct <= 1 else [x + (255 - x) * (fct - 1) * 0.9 for x in c]
    return "#%02x%02x%02x" % tuple(max(0, min(255, round(x))) for x in v)


def blend_soot(h, k):
    c = hex2rgb(h)
    return "%02x%02x%02x" % tuple(round(a + (b - a) * k) for a, b in zip(c, SOOT_RGB))


def ogive(a0, length, radius, nose, meplat=0.6, steps=10):
    pts = [(a0, radius), (a0 + length - nose, radius)]
    for i in range(1, steps + 1):
        t = i / steps
        r = radius * math.cos(t * math.pi / 2)
        pts.append((a0 + length - nose + nose * math.sin(t * math.pi / 2), max(r, meplat if i == steps else r)))
    return pts


def render_svg(svg_path, png_path, w=256, h=256):
    ink = shutil.which("inkscape")
    if not ink:
        raise SystemExit("inkscape is needed to render " + svg_path)
    subprocess.run([ink, svg_path, "-o", png_path, "-w", str(w), "-h", str(h)], check=True, capture_output=True)


class Canvas256:
    def __init__(self, height_mm):
        self.base = 128.0 + height_mm * S / 2.0
        self.defs, self.body = [], []

    def px(self, a, r):
        return (CX + r * S, self.base - a * S)

    def poly(self, pts, k=1.0):
        right = [self.px(a, r * k) for a, r in pts]
        left = [self.px(a, -r * k) for a, r in reversed(pts)]
        return " ".join("%.2f,%.2f" % p for p in right + left)

    def region(self, rid, pts, base_col, bands=CURVED):
        self.defs.append('<clipPath id="%sc"><polygon points="%s"/></clipPath>' % (rid, self.poly(pts)))
        self.body.append('<g clip-path="url(#%sc)">' % rid)
        self.body.append('<polygon points="%s" fill="%s"/>' % (self.poly(pts), tone(base_col, bands[0][1])))
        for k, fct in bands[1:]:
            self.body.append('<polygon points="%s" fill="%s"/>' % (self.poly(pts, k), tone(base_col, fct)))
        self.body.append("</g>")

    def mouth_ring(self, case_l, mouth_d, depth_mm=0.9):
        r = mouth_d / 2.0
        pts = [(case_l - depth_mm, r * 0.96), (case_l, r)]
        self.body.append('<polygon points="%s" fill="%s"/>' % (self.poly(pts), MOUTH_COL))

    def write(self, name, dest_dir):
        os.makedirs(OUT, exist_ok=True)
        svg = os.path.join(OUT, name + ".svg")
        with open(svg, "w", encoding="utf-8") as f:
            f.write('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256" width="256" height="256"><defs>'
                    + "".join(self.defs) + "</defs>" + "".join(self.body) + "</svg>")
        png = svg[:-4] + ".png"
        render_svg(svg, png, 256, 256)
        os.makedirs(dest_dir, exist_ok=True)
        shutil.copy(png, os.path.join(dest_dir, name + ".png"))


def build_30_carbine():
    """C.I.P. .30 Carbine (7.62x33mm) live round + fired shell."""
    # C.I.P.: R1=9.14, R=1.24, E1=7.77, groove top ~2.60, P1=9.04, P2=8.48, L3=32.77, G1=7.82, L6=42.67
    f = 0.35
    rim_pts = [(0, 9.14 / 2 - f), (f, 9.14 / 2), (1.24, 9.14 / 2), (1.45, 7.77 / 2)]
    groove_pts = [(1.45, 7.77 / 2), (2.45, 7.77 / 2), (2.85, 9.04 / 2)]
    body_pts = [(2.85, 9.04 / 2), (32.77, 8.48 / 2)]

    # Live round
    r = Canvas256(42.67)
    r.region("c30_rim", rim_pts, BRASS, CURVED)
    r.region("c30_grv", groove_pts, BRASS, GROOVE)
    r.region("c30_body", body_pts, BRASS, CURVED)
    r.region("c30_bullet", ogive(32.77, 42.67 - 32.77, 7.82 / 2, 7.2, meplat=0.9), GILDING, CURVED)
    r.write("HD_Bullet_30Carbine", GW_AMMO_DIR)

    # Fired shell
    sh = Canvas256(32.77)
    sh.region("s30_rim", rim_pts, BRASS, CURVED)
    sh.region("s30_grv", groove_pts, BRASS, GROOVE)
    sh.region("s30_body", [(2.85, 9.04 / 2), (28.5, 8.56 / 2)], BRASS, CURVED)
    sh.region("s30_soot", [(28.5, 8.56 / 2), (32.77, 8.48 / 2)], blend_soot(BRASS, 0.38), CURVED)
    sh.mouth_ring(32.77, 8.48)
    sh.write("HD_Shell_30Carbine", SHELL_DIR)


def build_fired_shell_from_svg(bullet_svg_name, shell_name, case_l, mouth_d, soot_band_mm=4.0):
    """Strip the bullet group from an existing AmmoLegacy SVG, recenter vertically, and add soot + open mouth."""
    src = os.path.join(OUT, bullet_svg_name)
    ET.register_namespace("", SVG_NS)
    tree = ET.parse(src)
    root = tree.getroot()
    # Remove bullet clipPath and group
    defs = root.find("{%s}defs" % SVG_NS)
    for cp in list(defs):
        if cp.get("id", "").endswith("_bulletc"):
            defs.remove(cp)
    for g in list(root):
        if g.tag == "{%s}g" % SVG_NS and g.get("clip-path", "").endswith("_bulletc)"):
            root.remove(g)

    # Measure remaining y-span so we recenter the fired case at y=128
    ys = []
    for poly in root.iter("{%s}polygon" % SVG_NS):
        for pt in poly.get("points", "").split():
            ys.append(float(pt.split(",")[1]))
    top_y, bot_y = min(ys), max(ys)
    dy = 128.0 - (top_y + bot_y) / 2.0

    # Shift all polygons by dy and darken neck/top-of-body with soot
    soot_y = top_y + soot_band_mm * S
    for poly in root.iter("{%s}polygon" % SVG_NS):
        pts = []
        p_ys = []
        for pt in poly.get("points", "").split():
            x, y = map(float, pt.split(","))
            p_ys.append(y)
            pts.append("%.2f,%.2f" % (x, y + dy))
        poly.set("points", " ".join(pts))
        if poly.get("fill") and min(p_ys) <= top_y + 1.5 and max(p_ys) <= soot_y + 20.0:
            poly.set("fill", "#" + blend_soot(poly.get("fill"), 0.42))

    # Add open mouth dark rim at top_y + dy
    new_top = top_y + dy
    r_px = (mouth_d / 2.0) * S
    d_px = 0.9 * S
    ring = ET.SubElement(root, "{%s}polygon" % SVG_NS)
    ring.set("points", "%.2f,%.2f %.2f,%.2f %.2f,%.2f %.2f,%.2f" % (
        CX - r_px, new_top, CX + r_px, new_top, CX + r_px * 0.96, new_top + d_px, CX - r_px * 0.96, new_top + d_px))
    ring.set("fill", MOUTH_COL)

    out_svg = os.path.join(OUT, shell_name + ".svg")
    tree.write(out_svg, xml_declaration=True, encoding="utf-8")
    out_png = out_svg[:-4] + ".png"
    render_svg(out_svg, out_png, 256, 256)
    os.makedirs(SHELL_DIR, exist_ok=True)
    shutil.copy(out_png, os.path.join(SHELL_DIR, shell_name + ".png"))


def build_12ga_shell():
    """Fired 12/70 red shotgun hull (open unfolded crimp, brass head, carbon at mouth) from Ammo12ga C.I.P. dims."""
    f = 0.4
    oal = 69.8
    sh = Canvas256(oal)
    sh.region("s12_rim", [(0, 22.45 / 2 - f), (f, 22.45 / 2), (1.85, 22.45 / 2), (1.85, 20.60 / 2)], BRASS, CURVED)
    sh.region("s12_head", [(1.85, 20.60 / 2), (17.5, 20.60 / 2)], BRASS, CURVED)
    sh.region("s12_hull", [(17.5, 20.20 / 2), (63.5, 20.20 / 2)], RED_HULL, CURVED)
    # Unfolded slightly flared fired crimp mouth with light carbon
    sh.region("s12_crimp", [(63.5, 20.20 / 2), (oal, 20.45 / 2)], blend_soot(RED_HULL, 0.28), CURVED)
    sh.mouth_ring(oal, 20.45, depth_mm=1.6)
    sh.write("HD_Shell_12ga", SHELL_DIR)


def build_m1903_stripper_clip(count=5, out_name="HD_Clip_3006_5rd"):
    """M1903 .30-06 stripper clip holding `count` rounds (0 = empty steel clip) built from HD_3006_M2Ball.svg."""
    src = os.path.join(REPO, "ArtSource", "Ammo3006", "output", "HD_3006_M2Ball.svg")
    ET.register_namespace("", SVG_NS)
    tree = ET.parse(src)
    src_root = tree.getroot()

    # Canvas 256x256, 5-round clip width fixed at 5 * 26 px; rounds align from the top/front end of the clip.
    pitch = 26.0
    root = ET.Element("{%s}svg" % SVG_NS, {"viewBox": "0 0 256 256", "width": "256", "height": "256"})
    defs = ET.SubElement(root, "{%s}defs" % SVG_NS)
    src_defs = src_root.find("{%s}defs" % SVG_NS)

    ys = []
    for poly in src_root.iter("{%s}polygon" % SVG_NS):
        for pt in poly.get("points", "").split():
            ys.append(float(pt.split(",")[1]))
    base_y = max(ys)

    for i in range(count):
        dx = (i - 2) * pitch
        if src_defs is not None:
            for cp in src_defs:
                cp2 = copy.deepcopy(cp)
                cp2.set("id", f"r{i}_" + cp.get("id", ""))
                for poly in cp2.iter("{%s}polygon" % SVG_NS):
                    pts = ["%.2f,%.2f" % (float(p.split(",")[0]) + dx, float(p.split(",")[1])) for p in poly.get("points", "").split()]
                    poly.set("points", " ".join(pts))
                defs.append(cp2)
        for g in src_root:
            if g.tag != "{%s}g" % SVG_NS:
                continue
            g2 = copy.deepcopy(g)
            cp_ref = g2.get("clip-path", "")
            if cp_ref.startswith("url(#"):
                g2.set("clip-path", f"url(#r{i}_" + cp_ref[5:])
            for poly in g2.iter("{%s}polygon" % SVG_NS):
                pts = ["%.2f,%.2f" % (float(p.split(",")[0]) + dx, float(p.split(",")[1])) for p in poly.get("points", "").split()]
                poly.set("points", " ".join(pts))
            root.append(g2)

    # Steel M1903 stripper clip bar wrapping the rims (centered vertically when empty, else at base_y)
    left_x = CX - 2.5 * pitch - 3.0
    right_x = CX + 2.5 * pitch + 3.0
    bar_top = (128.0 - 9.5) if count == 0 else (base_y - 16.0)
    bar_bot = (128.0 + 9.5) if count == 0 else (base_y + 3.0)
    clip_g = ET.SubElement(root, "{%s}g" % SVG_NS, {"id": "stripper_clip"})
    ET.SubElement(clip_g, "{%s}rect" % SVG_NS, {
        "x": "%.2f" % left_x, "y": "%.2f" % bar_top,
        "width": "%.2f" % (right_x - left_x), "height": "%.2f" % (bar_bot - bar_top),
        "fill": tone(CLIP_STEEL, 0.78),
    })
    ET.SubElement(clip_g, "{%s}rect" % SVG_NS, {
        "x": "%.2f" % (left_x + 3.0), "y": "%.2f" % (bar_top + 2.5),
        "width": "%.2f" % (right_x - left_x - 6.0), "height": "%.2f" % (bar_bot - bar_top - 5.0),
        "fill": tone(CLIP_STEEL, 1.02),
    })
    for tx in (left_x + 1.5, right_x - 6.5):
        ET.SubElement(clip_g, "{%s}rect" % SVG_NS, {
            "x": "%.2f" % tx, "y": "%.2f" % (bar_top - 3.0),
            "width": "5.0", "height": "%.2f" % (bar_bot - bar_top + 3.0),
            "fill": tone(CLIP_STEEL, 0.65),
        })

    out_svg = os.path.join(OUT, out_name + ".svg")
    ET.ElementTree(root).write(out_svg, xml_declaration=True, encoding="utf-8")
    out_png = out_svg[:-4] + ".png"
    render_svg(out_svg, out_png, 256, 256)
    os.makedirs(GW_AMMO_DIR, exist_ok=True)
    shutil.copy(out_png, os.path.join(GW_AMMO_DIR, out_name + ".png"))


def main():
    build_30_carbine()
    build_fired_shell_from_svg("HD_Bullet_30Army.svg", "HD_Shell_30Army", 58.8, 8.58, soot_band_mm=9.5)
    build_fired_shell_from_svg("HD_Bullet_44Rimfire.svg", "HD_Shell_44Rimfire", 22.9, 11.4, soot_band_mm=3.5)
    build_fired_shell_from_svg("HD_Bullet_4570.svg", "HD_Shell_4570", 53.5, 12.17, soot_band_mm=5.5)
    build_fired_shell_from_svg("HD_Bullet_3018Auto.svg", "HD_Shell_3018Auto", 19.5, 8.4, soot_band_mm=3.5)
    build_12ga_shell()
    for n in (5, 4, 3, 2, 1):
        build_m1903_stripper_clip(n, f"HD_Clip_3006_{n}rd")
    build_m1903_stripper_clip(0, "HD_Clip_3006_Empty")
    print("Generated .30 Carbine round, 6 spent shells, and M1903 1-5rd + empty stripper clips.")


if __name__ == "__main__":
    main()
