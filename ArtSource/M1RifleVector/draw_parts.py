"""First drawing of the M1 Hartwell parts into m1rifle.svg (Docs/ModularWeapon_LegacyConversion_M1_P320.md, Step 2).

Every shape is written in centimetres from the heel of the butt (x, toward the muzzle) and from the bore
axis (y, down), then snapped to whole canvas pixels (24.04592 px/cm, BUTT_X / BORE_Y from dimensions.json),
so straight lines are straight, lines that should meet sit on the same pixel row, and parts that butt
against each other overlap by a pixel under the part drawn on top (Rules §4, §5).

The shapes follow the legacy art (HD_m1garand.png, under the SVG in ref_legacy and the draft layer) with
its perspective removed: the muzzle, gas cylinder and butt ends are flat, the barrel and handguard lines
are level, and the moving parts are drawn whole (Rules §6).

This script only fills part groups that are empty; after hand edits in Inkscape the SVG is the source.
Run with --force to throw the hand edits away and redraw.

Usage:
    python -I ArtSource/M1RifleVector/draw_parts.py [--force]
"""
import argparse
import json
import os
import sys
import xml.etree.ElementTree as ET

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, "..", "LegacyGraph"))

from dimensions import SCALE_PX_PER_CM, Dimensions  # noqa: E402
from svg_extract import INK_NS, family_paths, label, q  # noqa: E402

FAMILY = "M1Rifle"
PATHS = family_paths(FAMILY)
DIMS = Dimensions(PATHS["dimensions"])
BX, BY = DIMS.datum("BUTT_X"), DIMS.datum("BORE_Y")
S = SCALE_PX_PER_CM

# Colours: walnut from the legacy art, metal in the graph M14's blue-grey parkerizing, brass rounds.
C = {
    "wood_l": "#8d5843", "wood": "#7a4e3b", "wood_d": "#6a4430", "wood_dd": "#4a2f22",
    "met_h": "#444e5e", "met_l": "#3d4756", "met": "#2f3642", "met_d": "#222730", "met_dd": "#1c2028",
    "clip": "#5a6270", "clip_d": "#454c58",
    "brass": "#b48c46", "brass_d": "#8c6a32", "copper": "#a2603c", "primer": "#7a6a4a",
}

BOLT_FACE = 110.7 - 24 * 2.54      # chamber end of the 24 in barrel, cm from the heel
TOP_ROUND_Y = 0.75                 # centre of the top round in a full clip, cm under the bore
ROUND_PITCH = 0.58
CASE_HEAD_X = 40.8                 # case heads of the rounds in the clip


def px(x, y):
    return "%d,%d" % (round(BX + x * S), round(BY + y * S))


def path(*items):
    """'M', (x, y), 'L', (x, y), ... 'Z' in cm -> SVG path data in whole pixels."""
    out = []
    for item in items:
        out.append(item if isinstance(item, str) else px(*item))
    return " ".join(out)


def rect(x0, y0, x1, y1):
    return path("M", (x0, y0), "L", (x1, y0), (x1, y1), (x0, y1), "Z")


def circle(cx, cy, r):
    x, y, rr = BX + cx * S, BY + cy * S, r * S
    return "M %.1f,%.1f a %.1f,%.1f 0 1,0 %.1f,0 a %.1f,%.1f 0 1,0 %.1f,0 Z" % (x - rr, y, rr, rr, 2 * rr, rr, rr, -2 * rr)


def shapes(*pairs):
    """(colour, d) pairs, drawn in order."""
    return list(pairs)


# ------------------------------------------------------------------ parts

def stock():
    outline = path(
        "M", (0.0, 2.4), "L", (21.5, 2.75),
        "C", (22.6, 2.8), (23.2, 3.4), (24.2, 3.3),
        "C", (26.0, 3.1), (28.0, 1.9), (29.6, 1.4),
        "L", (30.6, 1.3), (66.0, 1.3),
        "C", (66.6, 1.3), (66.8, 0.0), (67.4, 0.0),
        "L", (75.84, 0.0), (75.84, 3.6),
        "L", (52.0, 5.9),
        "C", (51.4, 6.0), (51.0, 6.3), (50.4, 6.3),
        "L", (40.6, 6.3),
        "C", (39.8, 6.3), (39.4, 5.8), (38.8, 5.8),
        "L", (31.6, 5.8),
        "C", (30.2, 5.8), (28.6, 6.4), (27.4, 7.8),
        "C", (26.4, 9.0), (25.4, 9.9), (24.0, 10.1),
        "L", (21.4, 9.6), (1.6, 14.4),
        "C", (1.2, 14.5), (1.0, 14.4), (1.0, 14.1),
        "Z")
    light = path(
        "M", (0.6, 2.4), "L", (21.5, 2.75),
        "C", (22.6, 2.8), (23.2, 3.4), (24.2, 3.3),
        "C", (26.0, 3.1), (28.0, 1.9), (29.6, 1.4),
        "L", (30.6, 1.3), (31.2, 1.3),
        "C", (30.2, 2.4), (28.6, 3.6), (26.6, 4.4),
        "L", (0.8, 9.6), "Z")
    channel = path("M", (52.4, 1.3), "L", (66.0, 1.3), "C", (66.6, 1.3), (66.8, 0.0), (67.4, 0.0),
                   "L", (75.84, 0.0), (75.84, 0.35), (67.6, 0.35), "C", (67.0, 0.35), (66.8, 1.65), (66.0, 1.65),
                   "L", (52.4, 1.65), "Z")
    butt_plate = path("M", (0.0, 2.4), "L", (0.55, 2.41), (1.5, 14.25), "C", (1.2, 14.5), (1.0, 14.4), (1.0, 14.1), "Z")
    return shapes((C["wood_d"], outline), (C["wood_l"], light), (C["wood_dd"], channel), (C["met"], butt_plate))


def receiver():
    wall = path(
        "M", (31.0, 1.34), "L", (31.0, -0.3),
        "C", (31.0, -0.9), (31.6, -1.7), (32.4, -1.7),
        "L", (40.5, -1.7), (40.5, -0.3), (50.3, -0.3), (50.3, -2.0), (52.44, -2.0), (52.44, 1.34), "Z")
    top = path("M", (32.4, -1.7), "L", (40.5, -1.7), (40.5, -1.3), (31.4, -1.3), "C", (31.6, -1.5), (31.9, -1.7), (32.4, -1.7), "Z")
    ring = rect(50.3, -2.0, 52.44, -1.55)
    rail = rect(40.5, -0.3, 50.3, 0.05)
    sight_base = path("M", (33.6, -1.7), "L", (33.9, -2.3), (38.0, -2.3), (38.4, -1.7), "Z")
    aperture = path("M", (34.4, -2.3), "L", (34.4, -3.1), "C", (34.4, -3.3), (35.9, -3.3), (35.9, -3.1), "L", (35.9, -2.3), "Z")
    peep = circle(35.15, -2.75, 0.17)
    knob = circle(37.1, -2.0, 0.78)
    knob_cap = circle(37.1, -2.0, 0.42)
    clip_latch = rect(39.6, -0.9, 40.5, 0.6)
    return shapes((C["met"], wall), (C["met_l"], top), (C["met_l"], ring), (C["met_d"], rail),
                  (C["met"], sight_base), (C["met_l"], aperture), (C["met_dd"], peep),
                  (C["met_d"], knob), (C["met_h"], knob_cap), (C["met_d"], clip_latch))


def receiver_inner():
    far = rect(39.9, -1.75, 50.6, 1.3)
    ledge = rect(39.9, -0.6, 50.6, -0.3)
    return shapes((C["met_dd"], far), (C["met_d"], ledge))


def bolt():
    body = path("M", (41.2, -1.25), "C", (41.2, -1.55), (41.5, -1.65), (41.8, -1.65),
                "L", (BOLT_FACE, -1.65), (BOLT_FACE, 0.9), (41.8, 0.9), "C", (41.5, 0.9), (41.2, 0.7), (41.2, 0.4), "Z")
    top = rect(41.8, -1.65, BOLT_FACE, -1.3)
    lug = rect(47.6, -1.3, BOLT_FACE, -0.95)
    roller = circle(44.6, -0.55, 0.42)
    return shapes((C["met_l"], body), (C["met_h"], top), (C["met"], lug), (C["met_d"], roller))


def op_rod():
    rod = path(
        "M", (43.4, -1.0), "C", (43.4, -1.5), (44.0, -1.6), (44.6, -1.4),
        "L", (45.6, -1.0), (50.6, -1.0), (50.6, -1.7), (52.9, -1.7), (52.9, -0.05),
        "C", (53.6, -0.05), (54.0, -0.05), (54.4, -0.05),
        "L", (95.8, -0.05), (95.8, 0.4), (97.2, 0.4), (97.2, 1.0), (95.8, 1.0), (95.8, 1.35),
        "L", (53.4, 1.35), "C", (52.8, 1.35), (52.6, 0.4), (51.8, 0.4),
        "L", (50.6, 0.4), (50.6, -0.2), (43.4, -0.2), "Z")
    handle = rect(50.6, -1.7, 52.9, 0.4)
    ridges = [rect(51.0 + 0.45 * i, -1.5, 51.2 + 0.45 * i, 0.2) for i in range(4)]
    top = rect(53.0, -0.05, 95.8, 0.25)
    return shapes((C["met"], rod), (C["met_l"], handle), *[(C["met_d"], r) for r in ridges], (C["met_l"], top))


def op_rod_spring():
    tube = rect(55.0, 0.25, 92.0, 1.05)
    coils = [rect(55.3 + 0.9 * i, 0.25, 55.6 + 0.9 * i, 1.05) for i in range(40)]
    rod = rect(53.6, 0.5, 56.0, 0.8)
    return shapes((C["met_l"], tube), *[(C["met_d"], c) for c in coils], (C["met"], rod))


def round_shapes(x0, cy, r=0.6):
    """One .30-06 round lying along the bore, case head at x0."""
    case_end, neck = x0 + 6.33, x0 + 5.4
    case = path("M", (x0, cy - r), "L", (x0 + 4.9, cy - r), (neck, cy - 0.37), (case_end, cy - 0.37),
                (case_end, cy + 0.37), (neck, cy + 0.37), (x0 + 4.9, cy + r), (x0, cy + r), "Z")
    bullet = path("M", (case_end, cy - 0.36), "L", (x0 + 7.2, cy - 0.33), "C", (x0 + 7.9, cy - 0.25), (x0 + 8.48, cy - 0.06), (x0 + 8.48, cy),
                  "C", (x0 + 8.48, cy + 0.06), (x0 + 7.9, cy + 0.25), (x0 + 7.2, cy + 0.33), "L", (case_end, cy + 0.36), "Z")
    rim = rect(x0, cy - r, x0 + 0.15, cy + r)
    groove = rect(x0 + 0.15, cy - r + 0.1, x0 + 0.35, cy + r - 0.1)
    return [(C["copper"], bullet), (C["brass"], case), (C["brass_d"], rim), (C["brass_d"], groove)]


def clip_rounds():
    out = []
    for i in reversed(range(8)):        # lower rounds first, the top round over them
        out += round_shapes(CASE_HEAD_X + (0.15 if i % 2 else 0.0), TOP_ROUND_Y + i * ROUND_PITCH)
    return out


def clip():
    plate = path("M", (41.0, 0.45), "L", (46.2, 0.45), (46.2, 5.55), (41.0, 5.55), "Z")
    lip = rect(41.0, 0.3, 46.2, 0.6)
    ribs = [rect(41.7, 1.2, 45.5, 1.55), rect(41.7, 4.45, 45.5, 4.8)]
    window = rect(42.3, 2.1, 44.9, 3.9)
    return shapes((C["clip"], plate), (C["clip_d"], lip), *[(C["clip_d"], r) for r in ribs], (C["clip_d"], window))


def follower():
    return shapes((C["met_l"], rect(41.3, 5.45, 49.3, 5.95)), (C["met_d"], rect(48.4, 5.0, 49.3, 5.95)))


def chamber_round():
    return round_shapes(BOLT_FACE, 0.0)


def barrel():
    r0, r1, r2, r3 = 1.5, 1.0, 0.86, 0.79
    outline = path(
        "M", (BOLT_FACE - 0.04, -r0), "L", (54.0, -r0), (58.0, -r1), (94.4, -r2), (94.4, -r3), (110.7, -r3),
        (110.7, r3), (94.4, r3), (94.4, r2), (58.0, r1), (54.0, r0), (BOLT_FACE - 0.04, r0), "Z")
    top = path("M", (94.4, -r3), "L", (110.7, -r3), (110.7, -0.45), (94.4, -0.45), "Z")
    bore = rect(110.55, -0.15, 110.7, 0.15)
    return shapes((C["met_d"], outline), (C["met"], top), (C["met_dd"], bore))


def gas_system():
    tube = path("M", (95.0, 0.75), "L", (110.0, 0.75), (110.0, 2.5), (95.0, 2.5), "Z")
    ring = rect(94.36, -1.15, 96.2, 1.3)
    band_top = rect(94.36, -1.15, 96.2, -0.85)
    plug = path("M", (110.0, 0.95), "L", (110.7, 0.95), (110.7, 2.3), (110.0, 2.3), "Z")
    lock = rect(108.5, -0.95, 110.0, 2.5)
    sight_base = rect(106.0, -1.1, 108.3, -0.75)
    ears = path("M", (106.2, -1.1), "L", (106.2, -2.7), (106.7, -2.9), (107.0, -2.9), (107.0, -1.1), "Z")
    blade = path("M", (107.2, -1.1), "L", (107.2, -2.6), (107.7, -2.6), (108.0, -1.1), "Z")
    lug = rect(103.4, 2.5, 105.6, 3.1)
    tube_low = rect(95.0, 2.15, 110.0, 2.5)
    return shapes((C["met"], tube), (C["met_d"], tube_low), (C["met"], ring), (C["met_l"], band_top),
                  (C["met"], lock), (C["met_l"], plug), (C["met"], sight_base), (C["met_l"], ears),
                  (C["met"], blade), (C["met_d"], lug))


def handguard_rear():
    wood = path("M", (52.4, -2.0), "L", (75.88, -2.0), (75.88, 0.04), (52.4, 0.04), "Z")
    lower = rect(52.4, -0.55, 75.88, 0.04)
    return shapes((C["wood_l"], wood), (C["wood"], lower))


def handguard_front():
    wood = path("M", (77.5, -1.75), "L", (94.44, -1.45), (94.44, 2.7), (77.5, 2.7), "Z")
    lower = path("M", (77.5, 0.6), "L", (94.44, 0.6), (94.44, 2.7), (77.5, 2.7), "Z")
    band = path("M", (75.8, -2.2), "L", (77.6, -2.2), (77.6, 3.85), (75.8, 3.85), "Z")
    band_hi = rect(75.8, -2.2, 77.6, -1.85)
    return shapes((C["wood_l"], wood), (C["wood_d"], lower), (C["met"], band), (C["met_l"], band_hi))


def trigger_group():
    housing = rect(31.4, 1.3, 41.6, 5.9)
    guard = path(
        "M", (38.9, 5.7), "L", (38.9, 7.4), "C", (38.9, 8.4), (38.4, 8.8), (37.5, 8.8),
        "L", (33.6, 8.8), "C", (32.6, 8.8), (32.0, 8.3), (31.8, 7.5), "L", (31.3, 5.7), "Z",
        "M", (38.2, 5.9), "L", (38.2, 7.3), "C", (38.2, 7.9), (37.9, 8.1), (37.4, 8.1),
        "L", (33.8, 8.1), "C", (33.2, 8.1), (32.8, 7.8), (32.6, 7.3), "L", (32.2, 5.9), "Z")
    pin = circle(36.8, 5.0, 0.2)
    return [(C["met_d"], housing), (C["met"], guard), (C["met_dd"], pin)]


def trigger():
    blade = path("M", (36.3, 4.5), "L", (37.3, 4.5), (37.2, 6.2), "C", (37.0, 7.3), (36.5, 7.7), (35.9, 7.9),
                 "L", (35.7, 7.65), "C", (36.2, 7.0), (36.4, 6.6), (36.4, 6.0), "Z")
    return shapes((C["met_l"], blade))


def hammer():
    body = path("M", (38.7, -0.3), "L", (39.6, -0.3), (40.0, 2.4), "C", (40.2, 3.1), (39.0, 3.2), (38.9, 2.5), "Z")
    pin = circle(39.45, 2.6, 0.22)
    return shapes((C["met"], body), (C["met_dd"], pin))


def safety():
    lever = path("M", (38.1, 5.9), "L", (38.9, 5.9), (38.9, 6.4), (38.5, 7.1), (38.1, 7.1), "Z")
    return shapes((C["met_l"], lever))


def sling_swivels():
    front = path("M", (76.1, 3.8), "L", (77.3, 3.8), (77.3, 5.6), "C", (77.3, 5.9), (76.1, 5.9), (76.1, 5.6), "Z",
                 "M", (76.45, 4.2), "L", (76.95, 4.2), (76.95, 5.4), (76.45, 5.4), "Z")
    # rear swivel hangs square to the bottom line of the butt
    rear = path("M", (10.9, 11.5), "L", (12.1, 11.25), (12.4, 13.3), "C", (12.45, 13.6), (11.3, 13.85), (11.2, 13.55), "Z",
                "M", (11.3, 12.3), "L", (11.75, 12.2), (12.0, 13.2), (11.55, 13.3), "Z")
    gas = path("M", (95.3, 2.3), "L", (96.5, 2.3), (96.5, 4.0), "C", (96.5, 4.3), (95.3, 4.3), (95.3, 4.0), "Z",
               "M", (95.65, 2.75), "L", (96.15, 2.75), (96.15, 3.8), (95.65, 3.8), "Z")
    return shapes((C["met"], front), (C["met"], rear), (C["met"], gas))


ORDER = ["receiver_inner", "hammer", "follower", "clip_rounds", "clip", "chamber_round", "barrel", "op_rod_spring",
         "bolt", "receiver", "trigger_group", "trigger", "safety", "op_rod", "stock", "handguard_rear",
         "handguard_front", "gas_system", "sling_swivels"]
DRAW = {name: globals()[name] for name in ORDER}


def write_palette():
    legacy = []
    if os.path.exists(PATHS["palette"]):
        with open(PATHS["palette"], encoding="utf-8") as f:
            old = json.load(f)
        legacy = old.get("legacy", old.get("colors", []))
    with open(PATHS["palette"], "w", encoding="utf-8") as f:
        json.dump({"colors": [{"name": k, "hex": v} for k, v in C.items()], "legacy": legacy}, f, indent=2)
        f.write("\n")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--force", action="store_true", help="redraw groups that already hold shapes")
    args = ap.parse_args()
    ET.register_namespace("", "http://www.w3.org/2000/svg")
    ET.register_namespace("inkscape", INK_NS)
    ET.register_namespace("sodipodi", "http://sodipodi.sourceforge.net/DTD/sodipodi-0.dtd")
    tree = ET.parse(PATHS["svg"])
    root = tree.getroot()
    parts = next(g for g in root.findall(q("g")) if label(g) == "parts")
    groups = {label(g): g for g in parts.findall(q("g"))}
    drawn = []
    for name in ORDER:
        key = "g_m1rifle_" + name
        g = groups.get(key)
        if g is None:
            g = ET.SubElement(parts, q("g"), {"id": key, "{%s}label" % INK_NS: key})
        if len(g) and not args.force:
            continue
        for child in list(g):
            g.remove(child)
        for i, (colour, d) in enumerate(DRAW[name]()):
            ET.SubElement(g, q("path"), {"id": "%s_%d" % (name, i), "d": d, "style": "fill:%s;fill-rule:evenodd;stroke:none" % colour})
        drawn.append(name)
    # drawing order = ORDER
    for name in ORDER:
        g = next(g for g in parts.findall(q("g")) if label(g) == "g_m1rifle_" + name)
        parts.remove(g)
        parts.append(g)
    ET.indent(parts, space="  ", level=1)
    tree.write(PATHS["svg"], xml_declaration=True, encoding="utf-8")
    write_palette()
    print("drew %d group(s): %s" % (len(drawn), ", ".join(drawn) or "none (use --force)"))


if __name__ == "__main__":
    main()
