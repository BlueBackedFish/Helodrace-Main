"""Build the M1A1 Harrington family SVG: the traced Thompson with the M1A1's own parts.

The WOG model (wog_map.json, wog/m1a1smg_traced.svg) is an M1928A1: receiver, frame, controls, stock,
grip, horizontal forend, stamped rear sight and the stick magazine (lengthened to 30 rounds) come from
it. The M1A1 differs in what is drawn here: a receiver wall without the drum slots, a smooth barrel with a plain front sight instead of the
finned barrel and compensator, and the cocking knob in a slot on the right side instead of on top.

Usage:
    python -I ArtSource/M1A1SMGVector/build_svg.py
then svg_extract.py M1A1SMG, check_art.py M1A1SMG and build_defs.py.
"""
import json
import os
import sys
import xml.etree.ElementTree as ET

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, os.path.join(REPO, "ArtSource", "LegacyGraph"))

from dimensions import Dimensions  # noqa: E402
from svg_body import merge_body  # noqa: E402
from svg_compose import STEEL, WOOD, hole_mask, masked, poly, register, shape, sling_loop, take, traced_groups  # noqa: E402
from svg_extract import INK_NS, family_paths, label, q  # noqa: E402

FAMILY = "M1A1SMG"
BORE_Y = 220.0
# Cocking slot and knob on the receiver's right side. Size, height and run from the former drawing, which
# was checked against a right-side photo (IMFDB Tommy_m1.jpg); placed by the ejection port, 45 px
# further forward on the model than in that drawing.
SLOT = (929.0, 1140.0, 213.0, 232.0)      # x0, x1, y0, y1
SLOT_NOTCH = (1030.0, 232.0, 17.0)        # takedown notch in the slot's lower edge: centre x, y, radius
KNOB = (1160.0, 222.5)
BOLT_TRAVEL = 222.8
BOLT = (938.0, 1356.0, 196.0, 250.0)      # closed bolt: rear end behind the knob, face at the chamber
BOLT_SIDE_Y = 206.5                       # flat side below 0.8 cm from the receiver top (same photo)
# ejection port: the model's outline, open through the near wall
PORT = "M 1223,185 H 1349 V 200 Q 1348,205 1342,207 L 1330,209 H 1232 Q 1226,206 1223,197 Z"
MAGWELL = (1200.0, 1318.0, 225.0, 278.0)   # x0, x1, y0, y1: near wall down to the receiver's lower edge
WITNESS = [(1224.0, 440.0 + 73.0 * i) for i in range(4)]   # five-round holes below the frame
LOOPS = {"rear": (339.0, 597.0), "front": (1824.0, 352.0)}
BODY = ["barrel", "receiver", "rear_sight", "sling_base_rear", "frame", "stock", "grip", "forend"]


def main():
    register()
    paths = family_paths(FAMILY)
    dims = Dimensions(paths["dimensions"])
    src = traced_groups(os.path.join(HERE, "wog", "m1a1smg_traced.svg"))
    tree = ET.parse(paths["svg"])
    root = tree.getroot()
    layer = next(g for g in root.findall(q("g")) if label(g) == "parts")
    for child in list(layer):
        layer.remove(child)
    for defs in root.findall(q("defs")):
        for e in list(defs):
            if e.get("id") in ("port_cut", "receiver_body", "receiver_cut", "forend_cut"):
                defs.remove(e)
    slot_rect = ("rect", {"x": SLOT[0], "y": SLOT[2], "width": SLOT[1] - SLOT[0], "height": SLOT[3] - SLOT[2],
                          "rx": (SLOT[3] - SLOT[2]) / 2})
    notch = ("circle", {"cx": SLOT_NOTCH[0], "cy": SLOT_NOTCH[1], "r": SLOT_NOTCH[2]})
    hole_mask(root, "receiver_cut", dims.canvas, [slot_rect, notch, ("path", {"d": PORT})])
    # the forend mesh has its sling swivel in one piece with the wood: cut off below the wood's edge
    hole_mask(root, "forend_cut", dims.canvas, [("rect", {"x": 1740, "y": 339, "width": 170, "height": 80})])

    def group(name):
        gid = "g_%s_%s" % (FAMILY.lower(), name)
        return ET.SubElement(layer, q("g"), {"id": gid, "{%s}label" % INK_NS: gid})

    t = "g_m1a1smg_"
    group("trigger").extend(take(src, t + "trigger"))

    g = group("receiver_inner")
    shape(g, "rect", "inner_wall", STEEL[0], x=900, y=190, width=470, height=64)
    shape(g, "rect", "inner_magwell_rear", STEEL[1], x=1192, y=250, width=20, height=26)

    g = group("bolt")
    shape(g, "rect", "bolt_top", STEEL[2], x=BOLT[0], y=BOLT[2], width=BOLT[1] - BOLT[0], height=BOLT_SIDE_Y - BOLT[2] + 1)
    shape(g, "rect", "bolt_side", STEEL[3], x=BOLT[0], y=BOLT_SIDE_Y, width=BOLT[1] - BOLT[0], height=BOLT[3] - BOLT_SIDE_Y)

    g = group("magazine")
    g.extend(take(src, t + "magazine"))
    # the model's own four holes were stretched with the body: closed, and drawn round every five rounds
    shape(g, "rect", "witness_strip", STEEL[5], x=1214, y=280, width=20, height=420)
    for i, (x, y) in enumerate(WITNESS):
        shape(g, "circle", "witness_%d" % i, STEEL[1], cx=x, cy=y, r=4.5)

    g = group("barrel")
    # smooth M1A1 barrel: 27.5 mm at the receiver tapering to 17 mm, square muzzle; round, so one flat tone
    poly(g, "barrel_tube", STEEL[3], [(1400, BORE_Y - 31), (1470, BORE_Y - 30), (1800, BORE_Y - 21), (2055, BORE_Y - 20),
                                      (2055, BORE_Y + 20), (1800, BORE_Y + 21), (1470, BORE_Y + 30), (1400, BORE_Y + 31)])
    # front sight: a blade on a band at the muzzle
    shape(g, "rect", "front_sight_band", STEEL[4], x=2016, y=BORE_Y - 25, width=37, height=50, rx=2)
    poly(g, "front_sight_blade", STEEL[4], [(2017, 197), (2019, 181), (2025, 178), (2027, 158), (2041, 158), (2050, 168),
                                            (2050, 181), (2052, 197)])

    g = group("receiver")
    cut = masked(g, "receiver_cut_group", "receiver_cut")
    # near wall over the whole length, then the traced depth steps on it
    cut.extend(take(src, t + "receiver_inner"))
    cut.extend(take(src, t + "receiver"))
    for i, (x0, x1, y) in enumerate(((735, 850, 210), (735, 850, 218), (737, 860, 233), (737, 860, 241))):
        shape(g, "rect", "marking_%d" % i, STEEL[3], x=x0, y=y, width=x1 - x0, height=3, rx=1.5)
    # the model's M1928 is cut open here for the drum; the M1A1 has no drum slots, so its wall covers the magazine's top
    x0, x1, y0, y1 = MAGWELL
    shape(g, "rect", "magwell_wall", STEEL[4], x=x0, y=y0, width=x1 - x0, height=y1 - y0)
    shape(g, "rect", "magwell_mouth", STEEL[0], x=x0 + 6, y=y1 - 8, width=x1 - x0 - 12, height=8)
    shape(g, "circle", "receiver_screw", STEEL[4], cx=1385, cy=205, r=5)

    group("rear_sight").extend(take(src, t + "rear_sight"))
    g = group("frame")
    g.extend(take(src, t + "frame"))

    g = group("cocking_knob")
    shape(g, "circle", "knob_rim", STEEL[5], cx=KNOB[0], cy=KNOB[1], r=21)
    shape(g, "circle", "knob_face", STEEL[1], cx=KNOB[0], cy=KNOB[1], r=15)

    g = group("sling_base_rear")
    # base plate along the stock's underside with its two screws; the loop hangs from the pin
    shape(g, "path", "rear_plate", STEEL[3], d="M 281,611 L 372,562 L 377,573 L 351,588 L 347,603 A 9 9 0 0 1 331,603 L 327,601 L 287,622 Z")
    g = group("stock")
    g.extend(take(src, t + "stock"))
    group("grip").extend(take(src, t + "grip"))
    g = group("forend")
    cut = masked(g, "forend_cut_group", "forend_cut")
    cut.extend(take(src, t + "forend"))
    shape(g, "rect", "finger_groove", WOOD[0], x=1500, y=277, width=350, height=30, rx=15)
    shape(g, "path", "front_plate", STEEL[3], d="M 1774,337 H 1874 V 343 H 1845 L 1834,352 A 10 10 0 0 1 1814,352 L 1803,343 H 1774 Z")
    for name in ("rear", "front"):
        sling_loop(group("sling_loop_" + name), "sling_loop_" + name, LOOPS[name])

    order = merge_body(layer, FAMILY, BODY, "receiver", q, INK_NS)
    ET.indent(layer, space="  ", level=1)
    tree.write(paths["svg"], xml_declaration=True, encoding="utf-8")

    raw = dims.raw
    raw["assemblies"] = {"default": order, "note": "drawing order, bottom first; still parts merged into the body (build_svg.py)"}
    raw["dims"]["bolt_travel"] = {"cm": 9.26, "source": "the cocking knob's run in its slot"}
    raw["poses"] = [
        {"name": "bolt_back", "move": {"g_m1a1smg_bolt": [-BOLT_TRAVEL, 0], "g_m1a1smg_cocking_knob": [-BOLT_TRAVEL, 0]},
         "rotate": {"g_m1a1smg_trigger": [-12, 1127, 298]}},
        {"name": "magazine_out", "move": {"g_m1a1smg_magazine": [0, 590]}},
        {"name": "loops_swung", "rotate": {"g_m1a1smg_sling_loop_rear": [45, *LOOPS["rear"]],
                                           "g_m1a1smg_sling_loop_front": [-45, *LOOPS["front"]]}},
    ]
    notes = {
        "trigger": ("W", "traced"), "magazine": ("W", "traced 20-round stick magazine, body lengthened 6.1 cm for 30 rounds; witness holes redrawn"),
        "receiver_inner": ("C", "far wall seen through the ejection port and the cocking slot"),
        "bolt": ("C", "M1A1 bolt block seen in the port (dark top, flat side) and the slot; the model's M1928 bolt has the top actuator"),
        "body": ("W", "still parts: traced receiver, frame, controls, stamped rear sight, stock, grip and forend; drawn smooth barrel, front sight, "
                      "cocking slot, markings, finger groove and swivel plates"),
        "cocking_knob": ("C", "side cocking knob of the M1A1"),
        "sling_loop_rear": ("C", "swinging loop"), "sling_loop_front": ("C", "swinging loop"),
    }
    raw["parts"] = {k: {"method": notes[k[len(t):]][0], "notes": notes[k[len(t):]][1]} for k in order}
    raw["wog"] = {"model": "thompson", "svg": "wog/m1a1smg_traced.svg", "map": "wog_map.json"}
    raw["allowGaps"] = [["g_m1a1smg_trigger", "g_m1a1smg_body"], ["g_m1a1smg_receiver_inner", "g_m1a1smg_magazine"]]
    raw["allowGaps_note"] = "the trigger tip and the guard or grip leave a 2 px corner, as do the magazine shoulder and the far wall"
    with open(paths["dimensions"], "w", encoding="utf-8") as f:
        json.dump(raw, f, indent=2, ensure_ascii=False)
        f.write("\n")
    print(FAMILY, len(order), "parts")


if __name__ == "__main__":
    main()
