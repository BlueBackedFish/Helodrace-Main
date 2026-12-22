"""Build the M3A1 family SVG: the traced M3 with the M3A1's own parts.

The WOG model (wog_map.json, wog/m3a1smg_traced.svg) is an M3. The M3A1 drops the retracting crank and
its lever and oiler clip (left out of the map) and cocks by a finger hole in the bolt through a longer ejection port under a
larger cover: port, cover and bolt come from the former drawing (legacy Krita shapes), whose port's
front end lies within 1 px of the model's.

Tones follow the former drawing, not the model's depth: the stamped, rounded sheet metal of this gun turns
into contour lines when shaded by depth. The model gives the outlines; every part gets one flat tone, in the
former drawing's order from light to dark: receiver tube, magazine housing, lower housing, grip, barrel, magazine.

Usage:
    python -I ArtSource/M3A1SMGVector/build_svg.py
then svg_extract.py M3A1SMG, check_art.py M3A1SMG and build_defs.py.
"""
import json
import os
import sys
import xml.etree.ElementTree as ET

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, os.path.join(REPO, "ArtSource", "LegacyGraph"))

from dimensions import Dimensions  # noqa: E402
from kra_shapes import load_shapes  # noqa: E402
from svg_body import merge_body  # noqa: E402
from svg_compose import STEEL, box, flat, hole_mask, legacy_shape, masked, poly, regions, register, shape, sling_loop, take, traced_groups  # noqa: E402
from svg_extract import INK_NS, family_paths, label, q  # noqa: E402

FAMILY = "M3A1SMG"
KRA = os.path.join(REPO, "..", ".texture", "HD_m3a1.kra")
SPAN_KRA = (31.7, 741.3)    # wire stock's rear end to the muzzle in .kra px
BORE_KRA_Y = 288.55
PORT = (1120.0, 1397.0, 186.0, 235.0)   # x0, x1, y0, y1: front end and height of the model's port, the M3A1's length
BOLT_TRAVEL_KRA = 64.0
# former tones (#8d .. #3e) carried over to the parkerized greys
TUBE, HOUSING, FRAME, GRIP, DARK = "#5c5f63", "#4c4e52", "#424448", "#36383b", "#292b2d"
PLATE, MAGWELL, PANEL = "#6b6e72", "#535559", "#3f4145"
BOLT, GROOVE = "#7b7e82", "#505256"    # the bolt has two areas only: its plain surface and the finger groove
HINGE = "#4f5155", "#626569", "#6e7175"      # stock hinge: lower plate, upper plate, lip
COVER = {7: "#303235", 8: "#4c4e52", 9: "#424448", 10: STEEL[0]}   # legacy cover shapes and their tones
LOOPS = {"front": (1478.3, 318.0)}
BODY = ["barrel", "stock", "rear_hook", "cover", "trigger_guard", "receiver", "sling_base_front"]


def main():
    register()
    paths = family_paths(FAMILY)
    dims = Dimensions(paths["dimensions"])
    k = (dims.datum("MUZZLE_X") - dims.datum("BUTT_X")) / (SPAN_KRA[1] - SPAN_KRA[0])
    a = np.array([[k, 0, dims.datum("BUTT_X") - SPAN_KRA[0] * k], [0, k, dims.datum("BORE_Y") - BORE_KRA_Y * k], [0, 0, 1]])
    travel = BOLT_TRAVEL_KRA * k
    _, found, _ = load_shapes(KRA)
    src = traced_groups(os.path.join(HERE, "wog", "m3a1smg_traced.svg"))
    tree = ET.parse(paths["svg"])
    root = tree.getroot()
    layer = next(g for g in root.findall(q("g")) if label(g) == "parts")
    for child in list(layer):
        layer.remove(child)
    for defs in root.findall(q("defs")):
        for e in list(defs):
            if e.get("id") in ("port_cut", "receiver_body"):
                defs.remove(e)
    hole_mask(root, "port_cut", dims.canvas, [("rect", {"x": PORT[0], "y": PORT[2], "width": PORT[1] - PORT[0],
                                                        "height": PORT[3] - PORT[2], "rx": 6})])

    def group(name):
        gid = "g_%s_%s" % (FAMILY.lower(), name)
        return ET.SubElement(layer, q("g"), {"id": gid, "{%s}label" % INK_NS: gid})

    t = "g_m3a1smg_"
    group("trigger").extend(flat(take(src, t + "trigger"), DARK))
    group("barrel").extend(flat(take(src, t + "barrel"), FRAME))
    group("magazine").extend(flat(take(src, t + "magazine"), "#303235"))
    shape(layer[-1], "path", "magazine_band", FRAME, d="M 1304,440 H 1372 V 489 Q 1372,497 1364,497 H 1304 Z")
    group("stock").extend(flat(take(src, t + "stock"), HOUSING))
    # sling hook welded under the wire stock (legacy 38), moved down to the model's straight rod
    hook = legacy_shape(found, 38, a, "none", dy=-6.0)
    hook[0].set("stroke", HOUSING)
    group("rear_hook").append(hook)
    g = masked(group("cover"), "cover_port_cut", "port_cut")
    for n, fill in COVER.items():
        g.append(legacy_shape(found, n, a, fill))
    group("trigger_guard").extend(flat(take(src, t + "trigger_guard"), MAGWELL))

    g = group("receiver_inner")
    shape(g, "rect", "inner_wall", STEEL[0], x=PORT[0] - 3, y=PORT[2] - 3, width=PORT[1] - PORT[0] + 6, height=PORT[3] - PORT[2] + 6)
    shape(g, "rect", "inner_catch", STEEL[1], x=1290, y=300, width=32, height=34)

    g = group("bolt")
    # full length behind the port when closed; the finger hole sits so that it reaches the open port's rear when open
    shape(g, "rect", "bolt_body", BOLT, x=PORT[0] - 2, y=PORT[2] - 1, width=PORT[1] - PORT[0] + 4, height=PORT[3] - PORT[2] + 2)
    x = PORT[0] + travel + 22      # the groove's rounded rear end (legacy 36); it runs out at the bolt's front
    shape(g, "path", "bolt_groove", GROOVE, d="M %g,185 H %g V 236 H %g C %g,226 %g,195 %g,185 Z"
          % (x + 30, PORT[1] + 2, x + 30, x, x, x + 30))

    g = group("receiver")
    cut = masked(g, "receiver_port_cut", "port_cut")
    connector = take(src, t + "connector")
    paths_ = [p for e in connector for p in e.iter(q("path"))]
    for p, fill in zip(paths_, (GRIP, HOUSING)):     # the plate behind the trigger, and the stamped rib across it
        p.set("style", "fill:%s;fill-rule:evenodd;stroke:none" % fill)
    cut.extend(connector)
    # barrel collar, front to back: thinner is darker
    regions(root, cut, "collar", lambda: take(src, t + "trunnion", only=("trunnion",)), [
        (box(1400, 160, 1480, 320), MAGWELL), (box(1477, 160, 1503, 320), HOUSING), (box(1502, 160, 1540, 320), GRIP)])
    # the receiver is one mesh with the grip, the sights and the magazine housing
    regions(root, cut, "receiver", lambda: take(src, t + "receiver", only=("receiver",)), [
        (box(680, 110, 1480, 600), FRAME),
        ("M 680,300 H 876 L 880,330 L 862,452 L 880,600 H 680 Z", GRIP),
        (box(1297, 270, 1480, 480), MAGWELL),
        (box(680, 177, 1409, 283), TUBE),
        (box(1409, 177, 1480, 306), MAGWELL),
        (box(680, 110, 1480, 177), HOUSING)])
    # recessed panel, centred on the grip
    shape(cut, "path", "grip_panel", PANEL,
          d="M 794,398 H 824 Q 836,398 833,412 L 801,540 Q 797,555 783,553 L 745,543 Q 731,539 736,526 L 777,411 Q 782,398 794,398 Z")
    # the hinge of the wire stock: one bracket of upper plate, bright lip and lower plate around the catch's slot
    shape(cut, "path", "stock_hinge_upper", HINGE[1], d="M 706,249 H 850 Q 858,249 858,257 V 281 H 706 Z")
    shape(cut, "path", "stock_hinge_lower", HINGE[0], d="M 706,301 H 861 V 312 L 816,338 H 754 L 709,313 L 706,303 Z")
    shape(cut, "path", "stock_hinge_lip", HINGE[2], d="M 706,279 H 865 V 303 H 706 Z")
    shape(cut, "path", "stock_catch_slot", DARK, d="M 780,338 V 303 A 15,15 0 0 1 810,303 V 338 Z")
    shape(cut, "circle", "stock_catch_pin", FRAME, cx=795, cy=306, r=9)
    cut.extend(flat(take(src, t + "magazine_catch"), PLATE))
    housing = g
    regions(root, housing, "housing", lambda: take(src, t + "housing", only=("housing",)), [
        (box(980, 270, 1320, 420), HOUSING), (box(1235, 300, 1320, 420), FRAME), (box(980, 270, 1236, 304), MAGWELL)])
    shape(g, "circle", "crank_hole_plug", HOUSING, cx=1160.5, cy=375, r=9)   # the M3 crank's hole; the M3A1 has none
    shape(g, "circle", "trigger_pin_end", DARK, cx=898, cy=339, r=5)   # the traced pin is a ring: close its middle
    for x in (1252, 1283):
        shape(g, "circle", "bracket_rivet_%d" % x, PLATE, cx=x, cy=322, r=4)

    g = group("sling_base_front")
    shape(g, "rect", "sling_base_front_boss", FRAME, x=LOOPS["front"][0] - 10, y=LOOPS["front"][1] - 16, width=20, height=26, rx=4)
    sling_loop(group("sling_loop_front"), "sling_loop_front", LOOPS["front"])

    order = merge_body(layer, FAMILY, BODY, "receiver", q, INK_NS)
    ET.indent(layer, space="  ", level=1)
    tree.write(paths["svg"], xml_declaration=True, encoding="utf-8")

    raw = dims.raw
    raw["assemblies"] = {"default": order, "note": "drawing order, bottom first; still parts merged into the body (build_svg.py)"}
    raw["dims"]["bolt_travel"] = {"cm": 6.83, "source": "finger hole from the closed bolt to the port's rear end (former drawing)"}
    raw["poses"] = [
        {"name": "bolt_open", "move": {"g_m3a1smg_bolt": [round(-travel, 1), 0]}, "rotate": {"g_m3a1smg_trigger": [-12, 898, 301]}},
        {"name": "magazine_out", "move": {"g_m3a1smg_magazine": [0, 660]}},
        {"name": "loop_swung", "rotate": {"g_m3a1smg_sling_loop_front": [-45, *LOOPS["front"]]}},
    ]
    notes = {
        "trigger": ("W", "traced"), "magazine": ("W", "traced"),
        "receiver_inner": ("C", "far wall seen through the ejection port, and the magazine catch's slot"),
        "bolt": ("C", "M3A1 bolt with its finger groove (rear end after legacy 36), full length behind the port"),
        "body": ("W", "still parts, outlines traced and toned part by part after the former drawing: receiver, barrel, collar, housing, magazine catch, guard and wire stock without the M3's crank; "
                      "M3A1 port cut to length, legacy open cover (7-10) and stock sling hook (38), swivel boss"),
        "sling_loop_front": ("C", "swinging loop"),
    }
    raw["parts"] = {key: {"method": notes[key[len(t):]][0], "notes": notes[key[len(t):]][1]} for key in order}
    raw["wog"] = {"model": "m3_grease_gun", "svg": "wog/m3a1smg_traced.svg", "map": "wog_map.json"}
    raw["allowGaps"] = [["g_m3a1smg_trigger", "g_m3a1smg_body"]]
    raw["allowGaps_note"] = "the trigger tip and the guard or grip leave a 2 px corner"
    with open(paths["dimensions"], "w", encoding="utf-8") as f:
        json.dump(raw, f, indent=2, ensure_ascii=False)
        f.write("\n")
    print(FAMILY, len(order), "parts, travel %.1f px" % travel)


if __name__ == "__main__":
    main()
