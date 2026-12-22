"""Build the M1D Hartwell's own parts: the M81/M84 telescope, the T4 cheek pad and the M2 flash hider.

Everything else is the M1 Hartwell's art (ArtSource/M1RifleVector); this family shares its canvas
datums (24.04592 px/cm, butt x 100, bore y 220). The scope is traced from the WOG M1 model's custom_scope
(wog/m1d_traced.svg). The pad's outline follows the traced custom_cheekpad with the lacing's ragged
edge straightened; the far side's edge, seen past the near one in the model, is left out. The model has no flash hider: it is drawn, as long as in the former drawing.

Usage:
    python -I ArtSource/M1DVector/build_svg.py
then svg_extract.py M1D, check_art.py M1D and build_defs.py.
"""
import os
import sys
import xml.etree.ElementTree as ET

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, os.path.join(REPO, "ArtSource", "LegacyGraph"))

from svg_compose import box, poly, regions, register, shape, take, traced_groups  # noqa: E402
from svg_extract import INK_NS, family_paths, label, q  # noqa: E402

FAMILY = "M1D"
BORE_Y = 220.0
MUZZLE_X = 2916.0     # the hider's mouth, 6.9 cm ahead of the barrel's end
METAL = ["#1a1e25", "#22272f", "#2b313b", "#353c48", "#404856", "#4d5767"]   # the M1's ladder (M1RifleVector/palette.json)
LEATHER = ["#6b3029", "#7a3830"]


def main():
    register()
    src = traced_groups(os.path.join(HERE, "wog", "m1d_traced.svg"))
    path = family_paths(FAMILY)["svg"]
    tree = ET.parse(path)
    layer = next(g for g in tree.getroot().findall(q("g")) if label(g) == "parts")
    for child in list(layer):
        layer.remove(child)

    def group(name):
        gid = "g_m1d_" + name
        return ET.SubElement(layer, q("g"), {"id": gid, "{%s}label" % INK_NS: gid})

    g = group("scope")
    root = tree.getroot()
    if root.find(q("defs")) is None:
        root.insert(0, ET.Element(q("defs")))
    # The barrel's rule: one tone per cylinder, the thicker the brighter. Diameters in canvas px.
    regions(root, g, "scope", lambda: take(src, "g_m1d_scope", only=("custom_scope",)), [
        (box(970, 50, 1700, 260), METAL[1]),       # tube, 46: everything not named below
        (box(970, 80, 1030, 190), METAL[3]),       # eyecup, tapering to 78
        # the cup is cut away on the near side to let the eye in: the hollow shows the far wall's dark inside
        ("M 970,109.25 H 1006 C 1016,110 1022,122 1026.5,132 C 1029,143 1029.25,152 1029.25,160.75 "
         "L 1016.25,158.5 L 1011.25,165.25 L 970,149 Z", METAL[0]),
        (box(1030, 80, 1090, 190), METAL[5]),      # eyepiece, 92
        (box(1089, 80, 1155, 175), METAL[2]),      # rear reducer, 55
        (box(1118, 80, 1155, 175), METAL[3]),      # its collar
        (box(1266, 80, 1408, 163), METAL[4]),      # ring block of the mount, 70
        (box(1200, 163, 1500, 260), METAL[2]),     # the mount's foot
        (box(1436, 50, 1500, 163), METAL[2]),      # turret saddle, 51
        (box(1425, 50, 1500, 108), METAL[4]),      # turret cap
        (box(1500, 80, 1522, 163), METAL[3]),      # collar, 61
        (box(1545, 80, 1553, 172), METAL[2]),      # front reducer
        (box(1552, 80, 1680, 172), METAL[4]),      # objective, 69
    ])

    g = group("cheekpad")
    shape(g, "path", "pad_side", LEATHER[1],
          d="M 264,310 Q 480,296 672,300 Q 668,352 640,382 Q 590,430 580,472 L 299,560 Q 262,450 262,360 Z")
    shape(g, "path", "pad_top", LEATHER[0], d="M 266,288 Q 480,272 673,274 L 672,300 Q 480,296 264,310 Z")

    g = group("flash_hider")
    # clamp ring over the gas cylinder's front end, then the plain cone, its mouth a darker rim
    poly(g, "hider_cone", METAL[4], [(2745, BORE_Y - 18), (MUZZLE_X, BORE_Y - 29), (MUZZLE_X, BORE_Y + 29), (2745, BORE_Y + 18)])
    shape(g, "rect", "hider_mouth", METAL[2], x=MUZZLE_X - 8, y=BORE_Y - 29, width=8, height=58)
    shape(g, "rect", "hider_ring", METAL[5], x=2722, y=BORE_Y - 25, width=32, height=50, rx=3)

    ET.indent(layer, space="  ", level=1)
    tree.write(path, xml_declaration=True, encoding="utf-8")
    print(FAMILY, len(list(layer)), "parts")


if __name__ == "__main__":
    main()
