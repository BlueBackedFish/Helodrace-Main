"""Build the M3A1 family SVG: the traced M3 with the M3A1's own parts.

The WOG model (wog_map.json, wog/m3a1smg_traced.svg) is an M3. The M3A1 drops the retracting crank and
its lever and oiler clip (left out of the map) and cocks by a finger hole in the bolt through a longer ejection port under a
larger cover: port, cover and bolt come from the former drawing (legacy Krita shapes), whose port's
front end lies within 1 px of the model's.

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
from svg_compose import STEEL, hole_mask, legacy_shape, masked, register, shape, sling_loop, take, traced_groups  # noqa: E402
from svg_extract import INK_NS, family_paths, label, q  # noqa: E402

FAMILY = "M3A1SMG"
KRA = os.path.join(REPO, "..", ".texture", "HD_m3a1.kra")
SPAN_KRA = (31.7, 741.3)    # wire stock's rear end to the muzzle in .kra px
BORE_KRA_Y = 288.55
PORT = (1120.0, 1397.0, 186.0, 235.0)   # x0, x1, y0, y1: front end and height of the model's port, the M3A1's length
BOLT_TRAVEL_KRA = 64.0
COVER = {7: STEEL[2], 8: STEEL[4], 9: STEEL[4], 10: STEEL[0]}   # legacy cover shapes and their steel tones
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
    group("trigger").extend(take(src, t + "trigger"))
    group("barrel").extend(take(src, t + "barrel"))
    group("magazine").extend(take(src, t + "magazine"))
    group("stock").extend(take(src, t + "stock"))
    # sling hook welded under the wire stock (legacy 38), moved down to the model's straight rod
    hook = legacy_shape(found, 38, a, "none", dy=-6.0)
    hook[0].set("stroke", STEEL[4])
    group("rear_hook").append(hook)
    g = group("cover")
    for n, fill in COVER.items():
        g.append(legacy_shape(found, n, a, fill))
    group("trigger_guard").extend(take(src, t + "trigger_guard"))

    g = group("receiver_inner")
    shape(g, "rect", "inner_wall", STEEL[0], x=PORT[0] - 3, y=PORT[2] - 3, width=PORT[1] - PORT[0] + 6, height=PORT[3] - PORT[2] + 6)
    shape(g, "rect", "inner_catch", STEEL[1], x=1290, y=300, width=32, height=34)

    g = group("bolt")
    # full length behind the port when closed; the finger hole sits so that it reaches the open port's rear when open
    shape(g, "rect", "bolt_body", STEEL[3], x=PORT[0] - 2, y=PORT[2] - 1, width=PORT[1] - PORT[0] + 4, height=PORT[3] - PORT[2] + 2)
    g.append(legacy_shape(found, 36, a, STEEL[1], dx=travel))

    g = group("receiver")
    cut = masked(g, "receiver_port_cut", "port_cut")
    cut.extend(take(src, t + "connector"))
    cut.extend(take(src, t + "magazine_catch"))
    cut.extend(take(src, t + "trunnion", drop=("barrel_ratch_spring", "barrel_ratch_spring1")))
    cut.extend(take(src, t + "receiver"))
    g.extend(take(src, t + "housing"))
    # the crank's pivot hole in the housing: closed on the M3A1
    shape(g, "circle", "crank_hole_closed", STEEL[4], cx=1160.5, cy=375, r=12)

    g = group("sling_base_front")
    shape(g, "rect", "sling_base_front_boss", STEEL[3], x=LOOPS["front"][0] - 10, y=LOOPS["front"][1] - 16, width=20, height=26, rx=4)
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
        "bolt": ("C", "M3A1 bolt with its finger hole (legacy 36), full length behind the port"),
        "body": ("W", "still parts: traced receiver, barrel, collar, housing, magazine catch, guard and wire stock without the M3's crank; "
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
