"""Write ArtSource/MK22Vector/wog_map.json: the World of Guns barrett_mrad objects grouped into MK22 parts.

The model is the civilian-length rifle; the service rifle in .300 Norma Magnum has a 26-inch barrel, so the
barrel is stretched and the brake moved with it. The model's telescope is swapped for a 5-25x56 on a 35 mm tube, drawn
from the published measurements. Coordinates below are gun centimetres (forward, up) from the model.

Usage:
    python -I ArtSource/MK22Vector/make_map.py
"""
import json
import math
import os

HERE = os.path.dirname(os.path.abspath(__file__))
PX = 24.04592
BUTT, MARGIN = -40.21, 100          # butt plate end (cm forward), canvas margin
BORE_U, BORE_Y = 16.31, 370         # bore height in the model, and on the canvas (dimensions.json BORE_Y)
LONGER = 9.3                        # cm: the model's barrel is 22.3 in from the case head, the MK22's 26

X = lambda f: MARGIN + (f - BUTT) * PX
Y = lambda u: BORE_Y - (u - BORE_U) * PX
pt = lambda f, u: "%.1f,%.1f" % (X(f), Y(u))


def poly(level, *pts, material=None):
    d = {"level": level, "d": "M" + " L".join(pt(*p) for p in pts) + " Z"}
    return dict(d, material=material) if material else d


def box(level, f0, f1, u0, u1, material=None):
    return poly(level, (f0, u1), (f1, u1), (f1, u0), (f0, u0), material=material)


def disc(level, f, u, r, material):
    x, y, r = X(f), Y(u), r * PX
    return {"material": material, "level": level,
            "d": "M%.1f,%.1f A%.1f,%.1f 0 1 1 %.1f,%.1f A%.1f,%.1f 0 1 1 %.1f,%.1f Z" % (x - r, y, r, r, x + r, y, r, r, x - r, y)}


# --- telescope: 15.67 in long, 35 mm tube, objective 2.54 in, eyepiece 1.76 in across, objective section 6.2 in,
# eyepiece section 3.3 in (Leupold's published drawing). One flat tone per turned section, brighter where wider.
# The Army's is flat dark earth (leupold.com/blog/post/leupold-mark-5hd-selected-by-army-precision-sniper-rifle-program).
# Its issued mount is not named in any source found, so the two rings are plain ones.
AX = 23.5                           # optical axis: 38 mm above the rail
EYE, OBJ = -13.5, 26.3
sec = lambda lv, f0, f1, r: box(lv, f0, f1, AX - r, AX + r, "fde")
SCOPE = [
    sec(1, -5.4, 11.0, 1.75),
    poly(2, (10.55, AX + 1.75), (17.2, AX + 3.1), (17.2, AX - 3.1), (10.55, AX - 1.75), material="fde"),
    sec(4, 17.0, OBJ, 3.23),
    sec(4, EYE + 0.9, -6.9, 2.235),
    sec(2, EYE, EYE + 0.95, 2.15),
    sec(3, -6.95, -4.9, 2.05),
    box(3, 0.9, 5.3, AX - 2.1, AX + 2.1, "fde"),
    box(2, 1.3, 4.9, AX + 2.0, AX + 2.5, "fde"),
    poly(4, (1.0, AX + 2.45), (1.0, AX + 4.0), (1.25, AX + 4.25), (4.95, AX + 4.25), (5.2, AX + 4.0), (5.2, AX + 2.45),
         material="fde"),
    disc(5, 3.1, AX, 1.65, "fde"),
]


def ring(f):
    # a ring's body and its clamp foot on the rail, one colour
    return [poly(4, (f - 1.1, AX + 2.05), (f + 1.1, AX + 2.05), (f + 1.1, 20.3), (f + 1.35, 20.0), (f + 1.35, 19.05),
                 (f - 1.35, 19.05), (f - 1.35, 20.0), (f - 1.1, 20.3), material="metal")]


def rod(level, material, *stations):
    """A turned part along the bore from (forward, radius) stations, one colour."""
    return poly(level, *[(f, BORE_U + r) for f, r in stations], *[(f, BORE_U - r) for f, r in reversed(stations)], material=material)


# --- barrel: one step below the darkest face of the top rail; radii measured on the model, front end moved forward; the flute facing the viewer is one darker area
def barrel(shift):
    """The barrel with its front end ``shift`` cm from the 26-inch one's; the breech stays where the receiver clamps it."""
    return [
        rod(1, "coyote", (11.1, 1.42), (12.3, 1.42), (12.3, 1.92), (22.9, 1.87), (23.3, 1.7), (74.6 + shift, 1.29), (78.6 + shift, 1.28)),
        rod(0, "coyote", (34.35, 0.0), (34.95, 0.3), (74.4 + shift, 0.3), (75.0 + shift, 0.0)),
    ]


BARREL = barrel(0)
# The other two calibres of the MK22 set. The model has one barrel, so these are the same turned shape at the published
# lengths: .338 Norma Magnum 27 in, 7.62x51mm 20 in (https://barrett.net/products/firearms/mrad-mk22/).
OTHER_BARRELS = {"barrel_338": barrel(2.54), "barrel_762": barrel(-6 * 2.54)}

# --- nine-slot MIL-STD-1913 rail section under the front of the M-LOK handguard; not on the model, drawn to the
# standard: 24 canvas px (10.0 mm) from slot to slot, slots 5.2 mm wide and 3 mm deep
RAIL_X, RAIL_TOP, RAIL_SLOTS = 1925, 427, 9


# --- top rail and the receiver's shoulder below it, one tone per face by its slope instead of by depth (the trace cut the
# shoulder's single slope into three bands). Faces measured on the model: the teeth's upper flank faces up, the undercut
# faces down, the neck stands upright, the shoulder faces up again. The rail falls 20 minutes of angle toward the front.
def top_rail_svg(teeth_top):
    fall = lambda x, y: y + 0.00582 * (x - 946)
    rear, front = lambda y: 1198 - y, lambda y: 2016 + y                   # the slanted ends of the rail
    foot = 317.4
    apex_r, apex_f = fall(903, 294.9), fall(2318, 294.9)                   # teeth's widest line, rear and front end
    neck_r, neck_f = fall(896, 302.1), fall(2326, 302.1)
    band = lambda r0, f0, r1, f1: [(rear(r0), r0), (front(f0), f0), (front(f1), f1), (rear(r1), r1)]
    # shoulder: around the bolt slot, the ejection port and the twelve M-LOK slots, whose dark walls stay
    shoulder = [[(632, 316), (rear(316), 316), (rear(foot), foot), (front(foot), foot), (front(327), 327), (632, 327)],
                [(632, 327), (1075, 327), (1075, 339), (632, 339)], [(1075, 327), (1325, 327), (1325, 331.5), (1075, 331.5)],
                [(1325, 327), (1597, 327), (1592.2, 332), (1592.2, 336), (1596, 340), (1325, 340)],
                [(2305.5, 327), (front(327), 327), (front(340), 340), (2306.5, 340), (2308.7, 336), (2308.7, 332)]]
    for k in range(11):
        x = 1630.25 + 61.475 * k
        shoulder.append([(x, 327), (x + 25.4, 327), (x + 22.7, 333), (x + 22.7, 336.5), (x + 24.5, 340),
                         (x + 0.8, 340), (x + 2.6, 336.5), (x + 2.6, 333)])
    faces = [(5, [teeth_top + [(front(apex_f), apex_f), (rear(apex_r), apex_r)]]), (2, [band(apex_r, apex_f, neck_r, neck_f)]),
             (3, [band(neck_r, neck_f, foot, foot)]), (5, shoulder)]
    path = lambda pts: "M" + " L".join("%.2f,%.2f" % p for p in pts) + " Z"
    return '<g id="%stop_rail">%s</g>' % (G, "".join(
        '<path id="top_rail_%d" fill="%s" d="%s"/>' % (i, COYOTE[level], " ".join(map(path, polys)))
        for i, (level, polys) in enumerate(faces)))


# --- magazines A, C and D. The model's is the A type: a waffle of recessed panels, six ribs down the front edge. Measured on
# it (canvas px); photographs of the three (charliescustomclones.com, opticsplanet.com) show that D differs only in its
# letter, and that C has three ribs and a bottom row of panels 5 mm lower, so its body is that much shorter.
MAG_SLOPE = 0.0583                   # the front edge leans forward toward the bottom
MAG_PANELS = [                       # corners of each panel; the front column runs out into the rounded front corner
    [(1090.3, 407.7), (1152.8, 405.6), (1153.9, 427.6), (1091.3, 431.4)], [(1092.0, 439.7), (1154.5, 436.6), (1155.6, 458.9), (1093.1, 463.0)],
    [(1168.3, 405.6), (1240.8, 404.3), (1241.1, 422.5), (1169.3, 426.6)], [(1170.0, 435.5), (1242.1, 432.1), (1242.8, 453.7), (1171.0, 458.9)],
    [(1171.7, 467.5), (1243.9, 463.7), (1245.6, 508.7), (1174.1, 523.8)], [(1174.8, 532.1), (1246.9, 519.0), (1248.3, 557.5), (1176.5, 568.5)],
    [(1255.9, 403.9), (1308.9, 403.2), (1309.4, 418.4), (1256.9, 421.1)], [(1257.2, 431.1), (1309.9, 428.7), (1310.8, 451.7), (1258.6, 454.4)],
    [(1259.0, 462.7), (1311.1, 460.3), (1312.5, 496.0), (1260.7, 505.3)], [(1261.7, 514.2), (1312.8, 504.6), (1314.5, 548.5), (1263.4, 555.8)]]
MAG_ARCH = [[(1093.7, 471.3), (1156.3, 468.2), (1158.7, 527.6), (1142.5, 537.2), (1127.1, 550.9), (1116.8, 564.7), (1109.9, 576.0), (1104.7, 578.4),
             (1099.2, 574.3)],
            [(1154.5, 539.6), (1159.7, 542.4), (1161.1, 570.9), (1125.3, 576.7), (1120.9, 570.5), (1128.8, 557.8), (1140.8, 546.5)]]
MAG_LOW_PANELS = [[(1099.6, 588.0), (1161.8, 580.1), (1163.1, 612.8), (1101.0, 621.0)], [(1177.2, 576.7), (1249.7, 567.1), (1250.4, 598.7), (1178.9, 609.7)],
                  [(1264.1, 564.0), (1315.1, 557.1), (1316.6, 590.1), (1265.8, 597.0)]]
LETTERS = {                          # 8 x 9.5 units: outline, then the hole
    "a": [[(0, 9.5), (3, 0), (5, 0), (8, 9.5), (5.9, 9.5), (5.4, 7.6), (2.6, 7.6), (2.1, 9.5)], [(3.1, 5.9), (4.9, 5.9), (4, 2.7)]],
    "c": [[(2, 0), (6, 0), (8, 2), (8, 3.2), (6, 3.2), (6, 2.6), (5.2, 1.9), (2.8, 1.9), (2, 2.7), (2, 6.8), (2.8, 7.6), (5.2, 7.6), (6, 6.9), (6, 6.3),
           (8, 6.3), (8, 7.5), (6, 9.5), (2, 9.5), (0, 7.5), (0, 2)]],
    "d": [[(0, 0), (5.2, 0), (8, 2.6), (8, 6.9), (5.2, 9.5), (0, 9.5)], [(2, 1.9), (4.5, 1.9), (6, 3.3), (6, 6.2), (4.5, 7.6), (2, 7.6)]],
}


def path_px(*loops):
    return " ".join("M" + " L".join("%.2f,%.2f" % p for p in loop) + " Z" for loop in loops)


def rounded_px(pts, r, only=None):
    """A polygon in canvas px with its corners (or just the listed ones) cut to a curve of about radius r."""
    out = []
    for i, p in enumerate(pts):
        if only is not None and i not in only:
            out.append("%.2f,%.2f" % p)
            continue
        ends = []
        for q in (pts[i - 1], pts[(i + 1) % len(pts)]):
            n = math.dist(p, q)
            k = min(r, n / 2) / n
            ends.append((p[0] + (q[0] - p[0]) * k, p[1] + (q[1] - p[1]) * k))
        out.append("%.2f,%.2f Q%.2f,%.2f %.2f,%.2f" % (*ends[0], *p, *ends[1]))
    return "M" + " L".join(out) + " Z"


def magazine(kind):
    """(body shapes, floor plate shapes) of a magazine type: "a", "c" or "d"."""
    short = 12.5 if kind == "c" else 0                                   # 0.52 cm
    low = lambda pts: [(x - 0.057 * short, y - short) for x, y in pts]
    front = lambda y: 1324 + (y - 398) * MAG_SLOPE
    ribs = [[(front(y - 4.4), y - 4.4), (front(y) + 5.6, y - 3.4), (front(y) + 6.9, y), (front(y) + 6.5, y + 2.4), (front(y), y + 4.4)]
            for y in (502.1 + 14.6 * i - short for i in range(3 if kind == "c" else 0, 6))]
    outline = ([(1074.3, 399), (1076.5, 395.3), (1081, 394), (1311.3, 391.5), (1319.8, 392), (1323.3, 395), (1324, 398)] + sum(ribs, [])
               + low([(1335.5, 595), (1336, 602), (1087.5, 637), (1086.3, 634)])
               + [(1081.5, 541.8), (1078.3, 540), (1077, 532), (1080.5, 520.3)])
    corner = [(1308.4, 391.6), (1319.8, 392), (1323.3, 395), (1324, 398)] + low([(1335.5, 595), (1316.7, 597.5)])
    bars = [[(front(y) - 8, y - 2.6), (front(y) + 3, y - 2.6), (front(y) + 3, y + 2.6), (front(y) - 8, y + 2.6)] for y in (r[2][1] for r in ribs)]
    bottom = [[a, b, *low([c, d])] for a, b, c, d in MAG_LOW_PANELS]
    panels = MAG_PANELS + bottom
    plain = lambda level, d: {"material": "polymer", "level": level, "d": d}
    body = [plain(3, path_px(outline)), plain(2, path_px(corner)), plain(4, path_px(*bars))]
    body.append(plain(1, " ".join([rounded_px(p, 5, (0, 3) if p[0][0] > 1255 else None) for p in panels] + [rounded_px(p, 3) for p in MAG_ARCH])))
    # the letter in its square, moulded on the bottom rear panel
    ox, oy = 1106.5, 598.5 - 0.6 * short
    local = lambda pts, dx=0, dy=0: [(ox + (x + dx) + 0.05 * (y + dy), oy - 0.13 * (x + dx) + (y + dy)) for x, y in pts]
    square = lambda a, b: local([(a, a), (b, a), (b, b), (a, b)])
    body.append(plain(4, path_px(square(0, 15), square(1.4, 13.6), *[local(loop, 3.5, 2.75) for loop in LETTERS[kind]])))
    plate = [plain(4, path_px(low([(1344.3, 600.3), (1339, 606.8), (1091.5, 643.8), (1089.5, 643.8), (1086.5, 638.5), (1087.5, 631.5), (1094.5, 624.8),
                                   (1335, 588.8), (1340.5, 590.8), (1343, 594.5)]))),
             plain(2, path_px(low([(1344.3, 600.3), (1339, 606.8), (1091.5, 643.8), (1089.5, 643.8), (1087.3, 639.5), (1093, 637), (1338, 600.5)])))]
    return body, plate


PIN = (-3.18, 13.52)                 # a pin hole of the lower receiver that shows once the handle is up: filled with its pin


def hand_svg(outlines):
    teeth = "".join("M%.2f,440 L%.2f,440 L%.2f,451 L%.2f,451 Z " % (x, x + 11.5, x + 11.5, x)
                    for x in (RAIL_X + 24.05 * k for k in range(RAIL_SLOTS + 1)))
    end = RAIL_X + 24.05 * RAIL_SLOTS + 11.5
    base = "M%d,%d L%.2f,%d L%.2f,440 L%d,440 Z" % (RAIL_X, RAIL_TOP, end, RAIL_TOP, end, RAIL_X)
    barrels = "".join('<g id="%s">%s</g>' % (G + name, "".join(
        '<path id="%s_%d" fill="%s" d="%s"/>' % (name, i, COYOTE[s["level"]], s["d"]) for i, s in enumerate(shapes)))
        for name, shapes in OTHER_BARRELS.items())
    barrels += "".join('<g id="%smagazine_%s">%s</g>' % (G, kind, "".join(
        '<path id="magazine_%s_%d" fill="%s" fill-rule="evenodd" d="%s"/>' % (kind, i, POLYMER[s["level"]], s["d"])
        for i, s in enumerate(sum(magazine(kind), [])))) for kind in "ac")
    rail = top_rail_svg([tuple(map(float, p.split(","))) for p in outlines["rail_top"][1:].split(" L")])
    return ('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 3173 860" width="3173" height="860">'
            '<g id="g_mk22_rail_bottom"><path id="rail_base" fill="%s" d="%s"/><path id="rail_teeth" fill="%s" d="%s"/></g>'
            '<g id="g_mk22_lower_pin"><path id="lower_pin" fill="%s" d="%s"/></g>%s</svg>\n'
            % (POLYMER[2], base, POLYMER[4], teeth.strip(), POLYMER[3], disc(3, *PIN, 0.21, "polymer")["d"], barrels + rail))


# steps half as wide as the usual ladder: the upper and lower receiver sit four steps apart and looked like two finishes
COYOTE = ["#736049", "#7b684e", "#846f54", "#8c775a", "#947f61", "#9c8768"]
FDE = ["#685a42", "#73644a", "#7e6e53", "#89785b", "#948264", "#9f8d6e"]         # the telescope, a little yellower than the rifle
POLYMER = ["#1b1c1e", "#232527", "#2b2d2f", "#333538", "#3c3e41", "#46484b"]
G = "g_mk22_"
LIFTED = "ArtSource/MK22Vector/wog/mk22_bolt_lifted"      # wog_auto.py state MK22 bolt_lifted

MAP = {
    G + "lower": ["lower_receiver", "magazine_catch_pin", "receiver_latch_pin", "receiver_latch", "safety_lewer"],
    G + "magazine_catch": ["magazine_catch"],
    G + "upper": ["upper_receiver", "index_pin", "barrel_screw1", "barrel_screw2", "upper_receiver_pin"],
    G + "barrel": ["barrel"],
    G + "muzzle_brake": ["muzzle_brake", "muzzle_brake_nut"],
    G + "bolt": ["bolt_carrier", "bolt_head", "extractor", "cocking_piece_shroud", "bolt_stop"],
    G + "bolt_handle": ["bolt_handle_arm", "bolt_handle_knob"],
    G + "guide": ["rear_guide_far", "front_guide_far"],
    G + "guide_near": ["rear_bolt_guide"],
    G + "trigger_group": ["trigger_housing", "sear", "trigger_set_screw", "trigger_weight_screw"],
    G + "trigger": ["trigger"],
    G + "magazine": ["magazine", "magazine_floor_plate"],
    G + "pistol_grip": ["pistol_grip"],
    G + "stock": ["folding_stock", "fold_stock_pin_bushing_1", "fold_stock_pin_bushing_2", "folding_stock_pin", "buttpad_base_plate",
                  "buttpad_base_plate_rod_1", "buttpad_base_plate_rod_2", "folding_stock_bushing_1", "folding_stock_bushing_2",
                  "folding_stock_button", "buttpad_base_plate_latch", "stock_cheek_piece", "cheek_piece_lock_knob", "buttpad"],
    G + "scope": ["custom_optic_trijicontr23"],
    G + "scope_mount": ["lock1", "lock2"],
}
KEEP = sorted({o for v in MAP.values() for o in v} - {"bolt_handle_arm", "rear_guide_far", "front_guide_far"} | {"front_bolt_guide"})

TURNED = ["bolt_carrier", "bolt_handle_knob", "bolt_head", "extractor", "rear_bolt_guide"]


def main():
    with open(os.path.join(HERE, "model_objects.json"), encoding="utf-8") as f:
        names = json.load(f)
    with open(os.path.join(HERE, "outlines.json"), encoding="utf-8") as f:
        outlines = json.load(f)
    cfg = {
        "model": "barrett_mrad",
        "source": "World of Guns barrett_mrad, unpacked from the user's WOG-dump folder with wog_extract.py; used only as a "
                  "measuring reference; written by make_map.py",
        "root": "barrett_mrad_hd/lower_receiver",
        "exclude_exact": sorted(set(names) - set(KEEP)),
        "axes": {"forward": "-x", "up": "+y", "toward_viewer": "+z"},
        "units_cm": 1.0,
        "align": {"model": "breech", "canvas": "CHAMBER_X,BORE_Y"},
        "breech": {"part": "barrel", "end": "rear"},
        "bore": {"part": "barrel", "near": "front", "span_cm": 3},
        "map": MAP,
        "pieces": {
            "bolt_carrier": [{"name": "bolt_handle_arm", "axis": "toward_viewer", "above_cm": 1.5, "cut": True}],
            "rear_bolt_guide": [{"name": "rear_guide_far", "axis": "toward_viewer", "below_cm": 0, "cut": True}],
            "front_bolt_guide": [{"name": "front_guide_far", "axis": "toward_viewer", "below_cm": 0, "cut": True}],
        },
        "moves": {"_note": "the brake follows the longer barrel; the telescope comes down from its exploded place onto the rail",
                  "muzzle_brake": [LONGER, 0, 0], "muzzle_brake_nut": [LONGER, 0, 0],
                  "custom_optic_trijicontr23": [0, -4.45, 0], "lock1": [0, -4.45, 0], "lock2": [0, -4.45, 0]},
        "stretches": [{"objects": ["barrel"], "axis": "forward", "above_cm": 45, "by_cm": LONGER}],
        "hand_slices": {"upper_receiver": [0.5, -0.5], "lower_receiver": [0.6, -0.8]},
        "hand_levels": {
            "upper_receiver": 4, "lower_receiver": 3, "barrel_screw1": 2, "barrel_screw2": 2, "index_pin": 2, "upper_receiver_pin": 2,
            "magazine_catch_pin": 2, "receiver_latch_pin": 2, "receiver_latch": 1, "safety_lewer": 4, "magazine_catch": 3,
            "muzzle_brake": 3, "muzzle_brake_nut": 1,
            "bolt_carrier": 4, "bolt_head": 3, "extractor": 2, "cocking_piece_shroud": 2, "bolt_stop": 5,
            "bolt_handle_arm": 4, "bolt_handle_knob": 5, "rear_guide_far": 0, "front_guide_far": 0, "rear_bolt_guide": 2,
            "trigger_housing": 1, "sear": 1, "trigger_set_screw": 2, "trigger_weight_screw": 2, "trigger": 4,
            "magazine": 2, "magazine_floor_plate": 4,
            "stock_cheek_piece": 3, "cheek_piece_lock_knob": 5, "buttpad": 2, "folding_stock_button": 4, "folding_stock_pin": 2,
            "fold_stock_pin_bushing_1": 2, "fold_stock_pin_bushing_2": 2, "folding_stock_bushing_1": 2, "folding_stock_bushing_2": 2,
            "buttpad_base_plate_rod_1": 3, "buttpad_base_plate_rod_2": 3, "buttpad_base_plate": 1, "buttpad_base_plate_latch": 1,
        },
        "hand_order": [[G + a, G + b] for a, b in [
            ("upper_inner", "guide"), ("guide", "barrel"), ("barrel", "bolt"), ("bolt", "guide_near"), ("guide_near", "upper"), ("upper", "lower"),
            ("lower_inner", "trigger_group"), ("trigger_group", "trigger"), ("trigger", "magazine"), ("magazine_catch", "lower"),
            ("magazine", "lower"), ("lower", "bolt_handle"), ("upper_inner", "lower_inner"), ("lower", "pistol_grip"),
            ("lower", "stock"), ("barrel", "muzzle_brake"), ("upper", "scope_mount"), ("scope", "scope_mount")]],
        "trace": {
            "materials": {"metal": ["#1e1f21", "#27282a", "#313335", "#3c3e41", "#484a4e", "#57595d"],
                          "coyote": COYOTE, "polymer": POLYMER, "fde": FDE},
            "finish": "parkerized",
            "parts": {
                G + "lower": {"material": "coyote", "objects": {o: "metal" for o in ("magazine_catch_pin", "receiver_latch_pin", "receiver_latch", "safety_lewer")}},
                G + "upper": {"material": "coyote", "objects": {o: "metal" for o in ("index_pin", "barrel_screw1", "barrel_screw2", "upper_receiver_pin")}},
                G + "barrel": {"material": "coyote", "cylinder": True},
                G + "magazine": {"material": "polymer"}, G + "guide": {"material": "polymer"}, G + "guide_near": {"material": "polymer"},
                G + "pistol_grip": {"material": "polymer"},
                G + "stock": {"material": "coyote", "objects": dict(
                    {o: "metal" for o in ("fold_stock_pin_bushing_1", "fold_stock_pin_bushing_2", "folding_stock_pin", "buttpad_base_plate_rod_1", "buttpad_base_plate_rod_2",
                                          "folding_stock_bushing_1", "folding_stock_bushing_2", "folding_stock_button", "buttpad_base_plate_latch", "buttpad_base_plate")},
                    stock_cheek_piece="polymer", cheek_piece_lock_knob="polymer", buttpad="polymer")},
                G + "scope": {"material": "fde"}, G + "scope_mount": {},
            },
            "fit_arcs": True, "square_muzzle": True,
            "graft": [
                {"part": G + part, "svg": LIFTED + ".svg", "group": G + group, "dims": LIFTED + "_dimensions.json", "after": G + after}
                for part, group, after in (("bolt_lifted", "bolt", "bolt"), ("guide_near_lifted", "guide_near", "bolt_lifted"),
                                           ("bolt_handle_lifted", "bolt_handle", "bolt_handle"))
            ] + [{"part": G + "rail_bottom", "svg": "ArtSource/MK22Vector/hand_drawn.svg", "group": G + "rail_bottom",
                  "butt_x": MARGIN, "bore_y": BORE_Y, "after": G + "upper"},
                 {"part": G + "top_rail", "svg": "ArtSource/MK22Vector/hand_drawn.svg", "group": G + "top_rail",
                  "butt_x": MARGIN, "bore_y": BORE_Y, "after": G + "upper"},
                 {"part": G + "lower_pin", "svg": "ArtSource/MK22Vector/hand_drawn.svg", "group": G + "lower_pin",
                  "butt_x": MARGIN, "bore_y": BORE_Y, "after": G + "lower"}]
               + [{"part": G + name, "svg": "ArtSource/MK22Vector/hand_drawn.svg", "group": G + name,
                   "butt_x": MARGIN, "bore_y": BORE_Y, "after": G + "barrel"} for name in OTHER_BARRELS]
               + [{"part": G + "magazine_" + kind, "svg": "ArtSource/MK22Vector/hand_drawn.svg", "group": G + "magazine_" + kind,
                   "butt_x": MARGIN, "bore_y": BORE_Y, "after": G + "magazine"} for kind in "ac"],
            "redraw": {"barrel": BARREL, "magazine": magazine("d")[0], "magazine_floor_plate": magazine("d")[1], "pistol_grip": [{"material": "polymer", "level": 3, "d": outlines["pistol_grip"]}],
                       "custom_optic_trijicontr23": SCOPE, "lock1": ring(8.43), "lock2": ring(-1.685)},
        },
        "states": {"bolt_lifted": {
            "group": G + "bolt",
            "_note": "bolt, handle and rear guide turned 60 degrees about the bore: three rows of lugs, and the handle root then "
                     "lies in the receiver's slot (model: root at -33 degrees closed, slot at +27)",
            "turns": [{"objects": TURNED, "about": [BORE_U, 0.0], "deg": 60}]}},
        "auto": {"tool": "make_map.py", "review": [], "unnamed": [], "hand": []},
    }
    with open(os.path.join(HERE, "hand_drawn.svg"), "w", encoding="utf-8", newline="\n") as f:
        f.write(hand_svg(outlines))
    with open(os.path.join(HERE, "wog_map.json"), "w", encoding="utf-8", newline="\n") as f:
        json.dump(cfg, f, indent=1, ensure_ascii=False)
        f.write("\n")


if __name__ == "__main__":
    main()
