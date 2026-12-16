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
    "m14_recv": "#262c35", "m14_sight": "#2e3541", "m14_knob": "#424b5a", "m14_back": "#171b21",
    "m14_bolt": "#2d3440", "m14_roller": "#454f60", "m14_extractor": "#353e4c", "m14_oprod": "#38404e",
    "m14_handle": "#485263",
    "clip": "#5a6270", "clip_d": "#454c58",
    "brass": "#b48c46", "brass_d": "#8c6a32", "copper": "#a2603c", "primer": "#7a6a4a",
}

BOLT_FACE = 110.7 - 24 * 2.54      # chamber end of the 24 in barrel, cm from the heel
RECEIVER_FACE = (DIMS.datum("RECEIVER_FACE_X") - BX) / S   # front of the receiver ring, rear of the handguard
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
    """(colour, d) or (colour, d, transform) tuples, drawn in order."""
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
    channel = path("M", (RECEIVER_FACE, 1.3), "L", (66.0, 1.3), "C", (66.6, 1.3), (66.8, 0.0), (67.4, 0.0),
                   "L", (75.84, 0.0), (75.84, 0.35), (67.6, 0.35), "C", (67.0, 0.35), (66.8, 1.65), (66.0, 1.65),
                   "L", (RECEIVER_FACE, 1.65), "Z")
    butt_plate = path("M", (0.0, 2.4), "L", (0.55, 2.41), (1.5, 14.25), "C", (1.2, 14.5), (1.0, 14.4), (1.0, 14.1), "Z")
    return shapes((C["wood_d"], outline), (C["wood_l"], light), (C["wood_dd"], channel), (C["met"], butt_plate))


# ---- receiver, bolt and op rod handle after the graph M14 (the M14 receiver grew out of the M1's).
# Points below are in M14 SVG coordinates (.texture/모듈무기/m14/m14.svg, same 24.04592 px/cm scale);
# M14_SHIFT moves the M14 breech (x 1259.1, bore y 143) onto the M1 breech (CHAMBER_X, BORE_Y).
# Left out: the M14 stripper clip guide (the bridge top is closed instead), connector and selector.
M14_SHIFT = (37, 77)
M14_MOVE = "translate(%d,%d)" % M14_SHIFT


def m14(x, y):
    """M14 SVG point -> M1 cm."""
    return ((x + M14_SHIFT[0] - BX) / S, (y + M14_SHIFT[1] - BY) / S)


def receiver():
    wall = path(
        "M", m14(814.5, 176.3), "L", m14(825.5, 118.5), m14(893.17, 116.5), m14(916.5, 116.5), m14(920.83, 116.5),
        m14(929.67, 116.5),
        "C", m14(929.67, 111.49), m14(929.95, 106.58), m14(931.33, 99.67),
        "C", m14(936.17, 92.32), m14(943.37, 87.23), m14(952.0, 85.5),
        "C", m14(962.68, 87.44), m14(971.77, 93.45), m14(981.83, 97.5),
        "C", m14(997.67, 101.69), m14(1013.95, 103.67), m14(1030.33, 103.67),
        "L", m14(1062.0, 103.67), "C", m14(1068.0, 103.67), m14(1074.0, 108.0), m14(1074.0, 116.0),
        "L", m14(1074.0, 142.0), m14(1214.33, 139.17),
        "C", m14(1218.0, 140.2), m14(1221.14, 142.14), m14(1223.83, 144.83),
        "C", m14(1225.31, 150.26), m14(1225.33, 155.88), m14(1225.33, 161.5),
        "L", m14(1259.83, 160.33), m14(1259.83, 113.92), m14(1185.83, 113.92), m14(1220.67, 104.5),
        m14(1303.67, 104.5), m14(1303.67, 187.17), m14(1286.33, 204.5), m14(1240.0, 204.5), m14(1240.0, 176.3), "Z")
    bridge = path("M", m14(1030.33, 103.67), "L", m14(1062.0, 103.67), "C", m14(1068.0, 103.67), m14(1074.0, 108.0),
                  m14(1074.0, 116.0), "L", m14(1074.0, 120.0), m14(1030.33, 120.0), "Z")
    ring_top = path("M", m14(1220.67, 104.5), "L", m14(1303.67, 104.5), m14(1303.67, 112.0), m14(1192.0, 112.0), "Z")
    side = rect(m14(1074.0, 0)[0], m14(0, 139.5)[1], m14(1214.0, 0)[0], m14(0, 147.0)[1])
    aperture = ("M 937.17,60.33 H 945 c 1.46,7.81 2.62,15.81 6.33,22.84 19.43,13.38 42.43,20.4 65.84,23.33 v 14 "
                "c -5.99,-1.12 -13.28,0.05 -17.34,-4.5 -6.51,1.87 -11.22,-3.17 -18,-3.17 -4.01,-6.43 -15.16,-1.23 "
                "-17.83,-8.33 -2.27,0.76 -3.62,-1.52 -6,-1.67 l -0.5,-1.5 c -2.99,-0.17 -5.08,-1.11 -6.33,-3.83 "
                "-6.26,1.7 -8.65,-4.5 -14,-8.17 z")
    sight_base = ("m 961.5,92.17 c 11.24,5.35 22.98,9.58 35,12.83 v 15.67 h -55.17 l -3.66,-15.34 h -7.17 "
                  "l -0.67,15.25 h -7.58 V 91 c 2.17,-8.07 7.07,-15.15 13.75,-20.17 5.73,-0.95 11.59,-0.88 17.33,0 "
                  "5.78,4.1 10.79,9.44 13,16.17 -0.78,1.77 -2.89,1.5 -4.83,1.5 z")
    knob = "M 926.48,108.26 a 26.02,26.02 0 1,0 52.04,0 a 26.02,26.02 0 1,0 -52.04,0 Z"
    knob_cap = "M 940.5,108.26 a 12,12 0 1,0 24,0 a 12,12 0 1,0 -24,0 Z"
    clip_latch = rect(m14(1076.0, 0)[0], m14(0, 150.0)[1], m14(1092.0, 0)[0], m14(0, 172.0)[1])
    return shapes((C["m14_recv"], wall), (C["met_l"], bridge), (C["met_l"], ring_top), (C["met"], side),
                  (C["m14_sight"], sight_base, M14_MOVE), (C["m14_sight"], aperture, M14_MOVE),
                  (C["m14_knob"], knob, M14_MOVE), (C["met_h"], knob_cap, M14_MOVE), (C["met_d"], clip_latch))


def receiver_inner():
    back = ("M 1056.33,114.00 L 1065.00,114.00 L 1067.00,116.00 L 1066.83,120.67 L 1161.00,120.67 L 1185.33,114.00 "
            "L 1268.17,114.00 L 1268.17,168.17 L 1055.00,168.17 L 1055.00,116.33 L 1055.67,116.83 L 1056.33,114.00 Z")
    return shapes((C["m14_back"], back, M14_MOVE))


def bolt():
    body = ("m 1231.5,118.14777 c 8.86,0 17.91,-0.78 26.5,1.37 V 121 h 8.5 l 1.25,1.25 v 14 h -6.63 V 148 h 5.38 "
            "l 1.25,1.62 v 13.76 l -1.25,1.24 c -8.04,0 -16.04,-0.73 -24,-1.87 l -40,-1.94 h -75.75 l -54.5,4.42872 "
            "L 1057,164.62 v -33.62238 c 4.06,0 9.0857,0.78143 10,1.51887 h 4.75 V 131.5194 H 1216 "
            "c 3.11,-3.43 8.19,-4.00163 12.75,-4.00163 z")
    top = "M 1071.75,118.5 L 1229,118.5 L 1229,124 L 1071.75,124 Z"
    roller = ("M 1257.19,152.42 C 1257.19,158.88 1251.95,164.12 1245.49,164.12 C 1239.03,164.12 1233.79,158.88 "
              "1233.79,152.42 C 1233.79,145.95 1239.03,140.72 1245.49,140.72 C 1251.95,140.72 1257.19,145.95 "
              "1257.19,152.42 Z M 1253.35,152.73 C 1253.35,148.40 1249.84,144.88 1245.50,144.88 C 1241.17,144.88 "
              "1237.65,148.40 1237.65,152.73 C 1237.65,157.07 1241.17,160.58 1245.50,160.58 C 1249.84,160.58 "
              "1253.35,157.07 1253.35,152.73 Z")
    extractor = ("M 1267.69,128.62 L 1267.69,155.50 L 1265.88,156.38 C 1260.06,154.81 1254.72,152.41 1250.38,148.25 "
                 "L 1250.38,143.00 L 1246.56,142.12 L 1246.56,163.25 L 1237.25,162.62 L 1237.25,125.38 L 1238.38,123.50 "
                 "C 1244.66,121.78 1250.56,126.31 1256.38,129.25 C 1260.22,129.45 1263.88,128.09 1267.69,128.62 Z")
    return shapes((C["m14_bolt"], body, M14_MOVE), (C["met_l"], top, M14_MOVE),
                  (C["m14_extractor"], extractor, M14_MOVE), (C["m14_roller"], roller, M14_MOVE))


def op_rod():
    # M14 handle and arm, then the M1's longer rod drops into the stock channel and runs to the gas piston.
    rod = path(
        "M", m14(1314.75, 104.75), "L", m14(1317.25, 107.25), m14(1317.25, 139.5), (53.4, m14(0, 139.5)[1]),
        "C", (54.0, m14(0, 139.5)[1]), (54.2, -0.05), (54.8, -0.05),
        "L", (95.8, -0.05), (95.8, 0.4), (97.2, 0.4), (97.2, 1.0), (95.8, 1.0), (95.8, 1.35), (54.6, 1.35),
        "C", (53.8, 1.35), (53.6, m14(0, 159.0)[1]), (52.8, m14(0, 159.0)[1]),
        "L", m14(1210.25, 159.0), "C", m14(1210.25, 163.5), m14(1207.0, 165.5), m14(1203.8, 165.5),
        "L", m14(1188.75, 165.5), m14(1188.75, 135.25), m14(1240.75, 135.25), m14(1256.25, 128.0),
        "C", m14(1262.42, 120.18), m14(1266.99, 111.0), m14(1274.75, 104.75), "Z")
    handle = ("m 1314.75,104.75 c 4.51,4.76 2.37,12.18 2.37,18.74 v 26.39 c -4.74,0.04 -9.53,0.46 -13.87,2.37 "
              "0.21,4.45 1.46,8.79 3.5,12.75 H 1210 c 0,2.53 -3.81,1.25 -6.34,1.25 h -14.78 v -31 h 51.87 l 15.5,-7.25 "
              "c 6.17,-7.82 10.74,-17 18.5,-23.25 z")
    top = rect(55.0, -0.05, 95.8, 0.25)
    return shapes((C["m14_oprod"], rod), (C["m14_handle"], handle, M14_MOVE), (C["met_l"], top))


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
    # the rear band of the gas cylinder wraps the tip of the front handguard
    ring = path("M", (93.9, -1.65), "L", (96.2, -1.65), (96.2, 0.8), "C", (96.2, 2.0), (95.6, 2.85), (94.6, 2.85),
                "L", (93.9, 2.85), "Z")
    band_top = rect(93.9, -1.65, 96.2, -1.3)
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
    wood = path("M", (RECEIVER_FACE, -2.0), "L", (75.88, -2.0), (75.88, 0.04), (RECEIVER_FACE, 0.04), "Z")
    lower = rect(RECEIVER_FACE, -0.55, 75.88, 0.04)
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
        for i, shape in enumerate(DRAW[name]()):
            colour, d = shape[:2]
            attrs = {"id": "%s_%d" % (name, i), "d": d, "style": "fill:%s;fill-rule:evenodd;stroke:none" % colour}
            if len(shape) > 2:
                attrs["transform"] = shape[2]
            ET.SubElement(g, q("path"), attrs)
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
