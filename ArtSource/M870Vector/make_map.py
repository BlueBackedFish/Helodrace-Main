"""Write ArtSource/M870Vector/wog_map.json and hand_drawn.svg: the World of Guns remington870 objects grouped into M870 parts.

The model is a 20-inch riot gun with a magazine extension, a synthetic pistol-grip stock and a long slide handle.
The service gun of the 1960s has a walnut stock, so that stock is drawn here; the model's own stock is the black
synthetic swap. Coordinates are gun centimetres (forward, up) from the model.

Usage:
    python -I ArtSource/M870Vector/make_map.py
"""
import json
import os
import re

HERE = os.path.dirname(os.path.abspath(__file__))
PX = 24.04592
BUTT, MARGIN = -52.95, 100          # butt plate end (cm forward), canvas margin
BORE_U, BORE_Y = 18.845, 151        # bore height in the model, and on the canvas (dimensions.json BORE_Y)
MUZZLE_F = 52.99                    # 20-inch barrel's muzzle
RAIL_DOWN = -10.77                  # the saddle mount's holes come down onto the receiver's two pins (up 15.55)
BREACH_BACK = -9.31                 # the breaching standoff's shoulder meets the muzzle

METAL = ["#1e1f21", "#27282a", "#313335", "#3c3e41", "#484a4e", "#57595d"]
WOOD = ["#5c3a29", "#683f2e", "#764a37", "#845440", "#925e48", "#a06951"]
POLYMER = ["#1b1c1e", "#232527", "#2b2d2f", "#333538", "#3c3e41", "#46484b"]
LADDERS = {"metal": METAL, "wood": WOOD, "polymer": POLYMER}

X = lambda f: MARGIN + (f - BUTT) * PX
Y = lambda u: BORE_Y - (u - BORE_U) * PX
pt = lambda f, u: "%.2f,%.2f" % (X(f), Y(u))


def path(*segs):
    """"M", point / "L", point, ... / "C", three points: gun centimetres to canvas path data, closed."""
    out, cmd = [], None
    for s in segs:
        if isinstance(s, str):
            cmd = s
            out.append(s)
        else:
            out.append(pt(*s))
    return " ".join(out) + " Z"


def poly(level, *pts, material=None):
    d = {"level": level, "d": "M" + " L".join(pt(*p) for p in pts) + " Z"}
    return dict(d, material=material) if material else d


def box(level, f0, f1, u0, u1, material=None):
    return poly(level, (f0, u1), (f1, u1), (f1, u0), (f0, u0), material=material)


# --- receiver saddle rail: the model's teeth are 2.3 cm apart, so the rail is drawn to MIL-STD-1913 instead: 24.05 px
# (10.0 mm) from slot to slot, slots 5.2 mm wide and 3 mm deep. The side plate keeps the model's outline.
RAIL_F0, RAIL_SLOTS, RAIL_TOP = -13.3, 15, 31.91      # up before RAIL_DOWN is added
TOOTH, STEP = 0.48, 1.0002
RAIL_F1 = RAIL_F0 + STEP * RAIL_SLOTS + TOOTH
t = RAIL_TOP
RAIL = [
    poly(5, (-13.3, 31.0), (RAIL_F1, 31.0), (RAIL_F1, 30.75), (-7.0, 30.75), (-7.35, 30.55), (-7.75, 30.1), (-9.75, 26.35), (-9.95, 26.05),
         (-10.3, 25.88), (-15.35, 25.86), (-15.7, 26.0), (-15.85, 26.35), (-15.6, 26.8), (-13.55, 29.15), (-13.3, 29.7)),
    box(2, RAIL_F0, RAIL_F1, 30.98, 31.33),
    box(5, RAIL_F0, RAIL_F1, 31.3, 31.62),
] + [box(5, RAIL_F0 + STEP * k, RAIL_F0 + STEP * k + TOOTH, 31.6, RAIL_TOP) for k in range(RAIL_SLOTS + 1)]
slot_f = lambda k: RAIL_F0 + TOOTH + STEP * k + (STEP - TOOTH) / 2       # centre of slot k

G = "g_m870_"


# --- hand-drawn parts ----------------------------------------------------------------------------
def shape(name, fill, d):
    return '<path id="%s" fill="%s" d="%s"/>' % (name, fill, d)


def P(level, material, *pts):
    return LADDERS[material][level], "M" + " L".join(pt(*p) for p in pts) + " Z"


# walnut stock: comb and heel from the model (3.8 and 6.4 cm below the sight line, as on the real stock), the half
# pistol grip and straight belly of the service stock instead of the model's full pistol grip. Its front runs under
# the receiver.
TOP = ["M", (-15.9, 14.35), "L", (-17.35, 18.55), "L", (-17.7, 18.45), "C", (-19.6, 17.75), (-22.0, 16.6), (-23.8, 15.95),
       "C", (-25.0, 15.5), (-25.9, 15.45), (-26.8, 15.75), "C", (-27.7, 16.05), (-28.8, 16.12), (-30.0, 16.05)]
STOCK = path(*TOP, "L", (-51.35, 13.75), "L", (-50.35, 0.95), "L", (-31.0, 8.25), "C", (-29.6, 8.8), (-28.4, 8.75), (-27.4, 8.25),
             "C", (-26.4, 7.65), (-25.2, 7.55), (-24.4, 8.35), "C", (-23.4, 9.6), (-22.6, 11.1), (-20.6, 12.2), "C", (-19.0, 13.1), (-17.9, 13.35), (-16.9, 13.6))
# the lower half, two steps darker: the line runs along the middle of the wood from the butt plate to the receiver
BELLY = path("M", (-15.9, 14.35), "L", (-16.9, 13.6), "C", (-17.9, 13.35), (-19.0, 13.1), (-20.6, 12.2), "C", (-22.6, 11.1), (-23.4, 9.6), (-24.4, 8.35),
             "C", (-25.2, 7.55), (-26.4, 7.65), (-27.4, 8.25), "C", (-28.4, 8.75), (-29.6, 8.8), (-31.0, 8.25), "L", (-50.35, 0.95), "L", (-50.86, 7.5),
             "L", (-31.0, 12.1), "C", (-28.2, 12.75), (-25.4, 12.6), (-23.2, 13.4), "C", (-21.0, 14.2), (-19.2, 15.6), (-16.6, 16.4))
PAD = path("M", (-51.3, 13.76), "L", (-52.35, 13.62), "C", (-52.8, 13.55), (-52.95, 13.2), (-52.9, 12.7), "L", (-52.0, 1.0), "C", (-51.95, 0.55), (-51.7, 0.4), (-51.3, 0.55), "L", (-50.3, 0.95))

# synthetic stock: the model's outline with its full pistol grip and hollow behind it, in two flat areas
SYN_LOW = ["C", (-25.3, 6.25), (-25.8, 6.45), (-26.6, 6.75), "L", (-29.6, 7.42), "C", (-31.0, 7.6), (-32.4, 7.5), (-33.6, 7.08)]
SYN = path(*TOP, "L", (-49.65, 13.88), "L", (-48.9, 1.15), "L", (-33.6, 7.08), "C", (-32.4, 7.5), (-31.0, 7.6), (-29.6, 7.42), "L", (-26.6, 6.75),
           "C", (-25.8, 6.45), (-25.3, 6.25), (-25.0, 6.9), "C", (-24.5, 8.9), (-23.8, 10.6), (-22.0, 11.93), "C", (-20.4, 12.9), (-18.4, 13.3), (-16.9, 13.7))
SYN_BELLY = path("M", (-16.9, 13.7), "C", (-18.4, 13.3), (-20.4, 12.9), (-22.0, 11.93), "C", (-23.8, 10.6), (-24.5, 8.9), (-25.0, 6.9), *SYN_LOW,
                 "L", (-48.9, 1.15), "L", (-49.05, 3.5), "L", (-34.2, 9.2), "C", (-32.4, 9.9), (-30.6, 10.0), (-29.0, 9.6), "C", (-27.6, 9.2), (-26.6, 9.3), (-25.8, 10.3),
                 "C", (-24.0, 12.4), (-20.6, 13.4), (-16.9, 13.7))
SYN_PAD = path("M", (-49.6, 13.88), "L", (-52.0, 13.65), "C", (-52.7, 13.55), (-52.95, 13.2), (-52.9, 12.6), "L", (-52.1, 0.7), "C", (-52.05, 0.2), (-51.8, 0.05), (-51.4, 0.2), "L", (-48.85, 1.15))

# receiver, from the model's section heights: the near wall in one flat area with the ejection port cut through it, and
# the far wall seen through the port. The port's upper edge stays below the roof, over the top of the bolt.
WALL = [(-17.68, 18.5), (-16.5, 19.0), (-14.0, 19.88), (-12.9, 20.13), (-11.6, 20.25), (-10.0, 20.28), (-6.0, 20.3), (4.32, 20.3), (4.32, 13.81), (2.5, 13.81)]
OUTLINE = path("M", WALL[0], "L", *WALL[1:], "C", (2.2, 13.95), (2.0, 14.36), (1.5, 14.36), "L", (-5.3, 14.36), "C", (-5.8, 14.36), (-6.0, 14.2), (-6.4, 14.2), "L", (-16.16, 14.2))
PORT = path("M", (-4.75, 19.8), "L", (2.0, 19.8), "C", (2.25, 19.8), (2.42, 19.62), (2.42, 19.37), "L", (2.42, 18.25), "C", (2.42, 17.97), (2.25, 17.8), (2.0, 17.8),
            "L", (-4.75, 17.8), "C", (-5.0, 17.8), (-5.17, 17.97), (-5.17, 18.25), "L", (-5.17, 19.37), "C", (-5.17, 19.62), (-5.0, 19.8), (-4.75, 19.8))
# The roof and the belly curve away from the flat side; the edges run where they do on a detailed model of the gun, over the port and past the pins.
ROOF = path("M", WALL[0], "L", *WALL[1:8], "L", (4.32, 19.26), "L", (2.42, 19.26), "L", (2.42, 19.37), "C", (2.42, 19.62), (2.25, 19.8), (2.0, 19.8), "L", (-4.75, 19.8),
            "C", (-5.0, 19.8), (-5.17, 19.62), (-5.17, 19.37), "L", (-5.17, 19.26), "L", (-8.6, 19.26), "C", (-11.4, 19.2), (-14.2, 18.55), (-17.4, 17.68))
BELLY_EDGE = path("M", (-16.49, 15.14), "L", (4.32, 15.14), "L", (4.32, 13.81), "L", (2.5, 13.81), "C", (2.2, 13.95), (2.0, 14.36), (1.5, 14.36), "L", (-5.3, 14.36), "C", (-5.8, 14.36), (-6.0, 14.2), (-6.4, 14.2), "L", (-16.16, 14.2))
EJECTOR = P(2, "metal", (-5.95, 19.1), (-1.35, 19.1), (-1.35, 18.55), (-5.95, 18.55))

# slide handle: the model's outline; one colour, with the panel of lengthwise grooves as a flat area
FOREND = path("M", (10.95, 12.93), "L", (10.95, 15.75), "C", (10.95, 16.15), (11.2, 16.37), (11.6, 16.4), "C", (12.9, 16.5), (13.7, 17.2), (14.5, 18.43),
              "L", (34.85, 18.43), "C", (35.1, 18.43), (35.25, 18.2), (35.25, 17.95), "L", (35.25, 12.93))
FOREND_PANEL = path("M", (17.0, 15.0), "L", (32.8, 15.0), "C", (33.3, 15.0), (33.6, 15.35), (33.6, 15.85), "C", (33.6, 16.35), (33.3, 16.7), (32.8, 16.7),
                    "L", (17.0, 16.7), "C", (16.5, 16.7), (16.2, 16.35), (16.2, 15.85), "C", (16.2, 15.35), (16.5, 15.0), (17.0, 15.0))

FOREND_BELLY = path("M", (10.95, 12.93), "L", (10.95, 13.95), "L", (35.25, 13.95), "L", (35.25, 12.93))        # where the underside curves in

# front plug of the plain magazine cap: closes the model's extension nut (up 13.82..16.80 at its front)
CAP_PLUG = [P(2, "metal", (38.35, 16.55), (38.85, 16.3), (38.85, 14.32), (38.35, 14.07))]
BEAD = P(5, "metal", (51.7, 20.1), (51.85, 20.52), (52.15, 20.52), (52.3, 20.1))

# turned parts along the bore and the tube below it, one tone each
def tube(level, f0, f1, u0, u1):
    return box(level, f0, f1, u0, u1, "metal")


BARREL = [tube(1, -0.66, 4.25, 17.49, 20.2), tube(1, 35.0, 36.75, 13.66, 17.6), tube(3, 4.2, MUZZLE_F, 17.52, 20.18)]
MAG_TUBE = [tube(2, 3.5, 37.6, 13.94, 16.67)]
BARS = [poly(3, (-4.85, 16.7), (-4.55, 17.16), (34.0, 17.16), (34.0, 16.35), (-4.55, 16.35), material="metal")]


# hammer: the model's outline, standing fallen on the firing pin; the game turns it back about its pin to cock it
LIFTER_PIN = (-10.16, 15.55)        # the shell lifter turns on the tube around the front trigger-plate pin
HAMMER_PIN = (-7.13, 14.97)
HAMMER = [poly(3, (-7.7, 14.6), (-7.55, 16.05), (-6.8, 17.4), (-6.95, 18.25), (-7.4, 18.5), (-8.0, 18.42), (-8.37, 18.7), (-8.25, 19.25),
               (-7.5, 19.45), (-6.55, 19.55), (-6.27, 17.9), (-6.5, 17.1), (-6.6, 16.05), (-6.55, 14.6), material="metal")]


def hand_svg():
    pin = lambda n, f, r: shape(n, METAL[2], disc(f, 15.55, r))
    forend = lambda n, c, body, panel: [shape(n, c[body], FOREND), shape(n + "_belly", c[panel], FOREND_BELLY), shape(n + "_panel", c[panel], FOREND_PANEL)]
    groups = {
        "receiver_inner": [shape("receiver_far_wall", METAL[0], OUTLINE), shape("receiver_ejector", *EJECTOR)],
        "receiver": [shape("receiver_wall", METAL[4], OUTLINE + " " + PORT).replace("<path ", '<path fill-rule="evenodd" '),
                     shape("receiver_roof", METAL[3], ROOF), shape("receiver_belly", METAL[3], BELLY_EDGE),
                     pin("receiver_pin_rear", -15.27, 0.3), pin("receiver_pin_front", -10.16, 0.24)],
        "forend_wood": forend("forend_wood", WOOD, 4, 3),
        "forend_polymer": forend("forend_polymer", POLYMER, 2, 0),
        "stock_wood": [shape("stock_wood", WOOD[4], STOCK), shape("stock_wood_belly", WOOD[2], BELLY), shape("stock_pad", POLYMER[1], PAD)],
        "mag_cap_plug": [shape("mag_cap_plug", *CAP_PLUG[0])],
        "bead": [shape("bead", *BEAD)],
    }
    body = "".join('<g id="%s%s">%s</g>' % (G, k, "".join(v)) for k, v in groups.items())
    return ('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 2876 708" width="2876" height="708">' + body + "</svg>\n")


def disc(f, u, r):
    x, y, r = X(f), Y(u), r * PX
    return "M%.2f,%.2f A%.2f %.2f 0 1 1 %.2f,%.2f A%.2f %.2f 0 1 1 %.2f,%.2f Z" % (x - r, y, r, r, x + r, y, r, r, x - r, y)


MAP = {
    "barrel": ["barrel"],
    "bolt": ["bolt", "slide_assembly", "locking_block_assembli", "firing_pin", "extractor", "Cylinder13"],
    "action_bars": ["fore_end_tube_assembly"],
    "mag_tube": ["magazine_follower"],
    "mag_nut": ["magazine_cap"],
    "mag_extension": ["magazine_tube", "magazine_band", "uv2_det_06", "magazine_band_screw"],
    "trigger_group": ["trigger_plate", "trigger_plate_pin_bushing", "polySurface2",
                      "sear", "hammer_plunger", "safety_mechanism", "connector_left"],
    "lifter": ["carrier_assembly", "carrier_dog", "carrier_dog_washer"],
    "trigger": ["trigge"],
    "hammer": ["hammer"],
    "stock_synthetic": ["stock", "buttplate"],      # keeps the butt datum on the model; both drawn flat (redraw)
    "rail": ["rail", "polySurface10", "polySurface11"],
    "breacher": ["custom_muzzlebreack"],
}
MAP = {G + k: v for k, v in MAP.items()}


def main():
    with open(os.path.join(HERE, "model_objects.json"), encoding="utf-8") as f:
        names = json.load(f)
    keep = {o for v in MAP.values() for o in v}
    hand = "ArtSource/M870Vector/hand_drawn.svg"
    grafts = [("receiver_inner", "hammer"), ("receiver", "trigger_group"), ("stock_wood", "trigger_group"), 
              ("forend_wood", "receiver"), ("forend_polymer", "forend_wood"), ("mag_cap_plug", "mag_nut"), ("bead", "barrel")]
    cfg = {
        "model": "remington870",
        "source": "World of Guns remington870, unpacked from the user's WOG-dump folder with wog_extract.py; used only as a "
                  "measuring reference; written by make_map.py",
        "root": "remington870_hd/receiver_assembli",
        "exclude_exact": sorted(set(names) - keep),
        "axes": {"forward": "-x", "up": "+y", "toward_viewer": "+z"},
        "units_cm": 1.0,
        "align": {"model": "breech", "canvas": "CHAMBER_X,BORE_Y"},
        "breech": {"part": "barrel", "end": "rear"},
        "bore": {"part": "custom_muzzlebreack", "near": "rear", "span_cm": 3},
        "map": MAP,
        "moves": {"_note": "optional parts come from their exploded places onto the gun",
                  "rail": [0, RAIL_DOWN, 0], "polySurface10": [0, 0, -5.5], "polySurface11": [0, 0, -5.5],
                  "custom_muzzlebreack": [BREACH_BACK, 0, 0]},
        "hand_levels": {
            "barrel": 3, "bolt": 5, "slide_assembly": 3, "locking_block_assembli": 3, "extractor": 2, "firing_pin": 2, "Cylinder13": 2,
            "fore_end_tube_assembly": 3, "magazine_follower": 2, "magazine_cap": 3, "magazine_tube": 2,
            "magazine_band": 4, "uv2_det_06": 2, "magazine_band_screw": 2,
            "trigger_plate": 2, "carrier_assembly": 3, "polySurface2": 1, "safety_mechanism": 4, "trigge": 4, "hammer": 3,
            "polySurface10": 1, "polySurface11": 1, "custom_muzzlebreack": 4,
        },
        "hand_order": [[G + a, G + b] for a, b in [
            ("barrel", "bolt"), ("hammer", "trigger_group"), ("trigger", "trigger_group"), ("trigger_group", "lifter"), ("mag_tube", "barrel"), ("barrel", "action_bars"),
            ("barrel", "mag_extension"), ("mag_extension", "mag_nut"), ("breacher", "barrel"), ("trigger_group", "rail"), ("stock_synthetic", "trigger_group")]],
        "trace": {
            "materials": LADDERS,
            "finish": "parkerized",
            "parts": {
                G + "barrel": {"cylinder": True}, G + "bolt": {}, G + "action_bars": {},
                G + "mag_tube": {"cylinder": True}, G + "mag_nut": {"cylinder": True}, G + "mag_extension": {"cylinder": ["magazine_tube"]},
                G + "trigger_group": {}, G + "lifter": {}, G + "trigger": {}, G + "hammer": {},
                G + "stock_synthetic": {"material": "polymer"}, G + "rail": {}, G + "breacher": {},
            },
            "fit_arcs": True, "square_muzzle": True,
            "redraw": {"stock": [{"material": "polymer", "level": 2, "d": SYN}, {"material": "polymer", "level": 1, "d": SYN_BELLY}],
                       "buttplate": [{"material": "polymer", "level": 0, "d": SYN_PAD}],
                       "hammer": HAMMER,
                       "rail": [dict(r, material="metal", d=drop(r["d"])) for r in RAIL], "barrel": BARREL,
                       "magazine_follower": MAG_TUBE, "fore_end_tube_assembly": BARS},
            "graft": [{"part": G + p, "svg": hand, "group": G + p, "butt_x": MARGIN, "bore_y": BORE_Y, "after": G + a} for p, a in grafts],
        },
        "auto": {"tool": "make_map.py", "review": [], "unnamed": [], "hand": []},
    }
    with open(os.path.join(HERE, "hand_drawn.svg"), "w", encoding="utf-8", newline="\n") as f:
        f.write(hand_svg())
    with open(os.path.join(HERE, "wog_map.json"), "w", encoding="utf-8", newline="\n") as f:
        json.dump(cfg, f, indent=1, ensure_ascii=False)
        f.write("\n")


def drop(d):
    """The rail's shapes, written at the model's exploded height, brought down with RAIL_DOWN."""
    return re.sub(r"([-\d.]+),([-\d.]+)", lambda m: "%s,%.2f" % (m[1], float(m[2]) - RAIL_DOWN * PX), d)


if __name__ == "__main__":
    main()
