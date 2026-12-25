"""Write ArtSource/M249Vector/wog_map.json and hand_drawn.svg: the World of Guns m249_saw objects grouped into M249 parts.

The model is the fixed-stock, long-barrel gun (the E2 set). Every E3 part is drawn here: the short barrel, the railed
handguard, the cover rail and the collapsible stock. Coordinates are gun centimetres (forward, up) from the model.

Usage:
    python -I ArtSource/M249Vector/make_map.py
"""
import json
import os

HERE = os.path.dirname(os.path.abspath(__file__))
G = "g_m249_"
PX = 24.04592
BUTT, MARGIN = -47.15, 100          # butt plate end (cm forward), canvas margin
BORE_U, BORE_Y = 29.7, 256          # bore height in the model, and on the canvas (dimensions.json BORE_Y)

X = lambda f: MARGIN + (f - BUTT) * PX
Y = lambda u: BORE_Y - (u - BORE_U) * PX
pt = lambda f, u: "%.2f,%.2f" % (X(f), Y(u))

METAL = ["#1e1f21", "#27282a", "#313335", "#3c3e41", "#484a4e", "#57595d"]
POLYMER = ["#1b1c1e", "#232527", "#2b2d2f", "#333538", "#3c3e41", "#46484b"]
GREEN = ["#364028", "#3b462c", "#414d31", "#475436", "#4d5a3a", "#54613f"]
# parts that stand out to the side share the steel ladder but not its depth range, or they would darken the receiver
LADDERS = {"metal": METAL, "steel_out": METAL, "steel_far": METAL, "polymer": POLYMER, "green": GREEN}


def path(*segs):
    """"M", point / "L", point, ... / "C", three points: gun centimetres to canvas path data, closed."""
    return " ".join(s if isinstance(s, str) else pt(*s) for s in segs) + " Z"


def poly(*pts):
    return "M" + " L".join(pt(*p) for p in pts) + " Z"


def box(f0, f1, u0, u1):
    return poly((f0, u1), (f1, u1), (f1, u0), (f0, u0))


px = lambda x0, x1, y0, y1: "M%g,%g L%g,%g L%g,%g L%g,%g Z" % (x0, y0, x1, y0, x1, y1, x0, y1)


def tube(f0, f1, r, u=BORE_U):
    return box(f0, f1, u - r, u + r)


# ---- flat areas over the model's outline (E2 stock: the traced cheek hollow and pad serrations are left out)
STOCK = path("M", (-44.3, 30.95), "L", (-37.6, 30.35), "C", (-36.0, 30.2), (-35.6, 29.6), (-35.0, 28.9), "C", (-34.3, 28.1), (-33.4, 27.8), (-32.2, 28.0),
             "L", (-26.2, 29.35), "C", (-24.6, 29.7), (-23.8, 30.2), (-22.9, 31.0), "L", (-21.5, 32.15), "L", (-19.4, 24.5), "L", (-25.3, 24.5), "L", (-30.9, 23.45),
             "C", (-32.4, 23.2), (-33.2, 22.2), (-32.8, 21.3), "C", (-32.5, 20.7), (-32.0, 20.6), (-32.0, 19.9), "C", (-32.0, 19.3), (-32.5, 19.1), (-33.0, 19.08),
             "L", (-44.3, 18.6))
STOCK_BELLY = path("M", (-44.3, 21.6), "L", (-35.4, 22.0), "C", (-33.8, 22.1), (-33.4, 24.4), (-31.4, 25.0), "L", (-25.6, 26.1), "L", (-19.85, 26.1), "L", (-19.4, 24.5),
                   "L", (-25.3, 24.5), "L", (-30.9, 23.45), "C", (-32.4, 23.2), (-33.2, 22.2), (-32.8, 21.3), "C", (-32.5, 20.7), (-32.0, 20.6), (-32.0, 19.9),
                   "C", (-32.0, 19.3), (-32.5, 19.1), (-33.0, 19.08), "L", (-44.3, 18.6))
PAD = path("M", (-44.25, 31.0), "L", (-45.0, 31.05), "L", (-46.3, 31.8), "L", (-47.15, 30.2), "C", (-46.5, 29.2), (-46.35, 28.4), (-46.3, 27.4), "L", (-45.95, 19.4),
           "C", (-45.9, 18.8), (-45.6, 18.55), (-45.1, 18.52), "L", (-44.25, 18.52))
def rounded(x0, x1, y0, y1, r):
    """A rectangle with round corners, canvas px."""
    return ("M%g,%g L%g,%g A%g,%g 0 0 1 %g,%g L%g,%g A%g,%g 0 0 1 %g,%g L%g,%g A%g,%g 0 0 1 %g,%g L%g,%g A%g,%g 0 0 1 %g,%g Z"
            % (x0 + r, y0, x1 - r, y0, r, r, x1, y0 + r, x1, y1 - r, r, r, x1 - r, y1, x0 + r, y1, r, r, x0, y1 - r, x0, y0 + r, r, r, x0 + r, y0))


REDRAW = {
    # the belt box: the traced corners were bent lines inside a rim 22 px wide, with a step halfway down each side
    "magazine_cap": [("green", 2, rounded(1175, 1389, 364.25, 779.5, 34))],
    "magazine1": [("green", 3, px(1221, 1343, 362.5, 380))],
    "magazine": [("green", 4, rounded(1184, 1380, 373.25, 770.5, 25)), ("green", 5, rounded(1184, 1380, 463, 770.5, 25))],
    # the strap from the handle down to the barrel; the traced one left specks where the receiver cuts through its ring
    "carry_handle_ring": [("steel_out", 0, px(1472.5, 1501.25, 157.5, 242.25))],
    "buttstock": [("polymer", 3, STOCK), ("polymer", 2, STOCK_BELLY)],
    "buttplate": [("polymer", 1, PAD)],
}

# ---- E3 parts, drawn from the old picture and the published lengths: 349 mm barrel, 893 mm overall with the stock drawn
# out and 775 mm pushed in. MIL-STD-1913 teeth: 24 px from slot to slot, slots 0.48 cm wide.
STEP, TOOTH = 24 / PX, 24 / PX - 0.48
RAIL_F0, RAIL_SLOTS = -11.5, 17
RAIL_F1 = RAIL_F0 + STEP * RAIL_SLOTS + TOOTH
RAIL_TOP, RAIL_FLOOR = 34.5, 34.15
HG_F0, HG_SLOTS = 8.1, 15
HG_F1 = HG_F0 + STEP * HG_SLOTS
SIGHT_BACK = -3.6                   # the E3 cover carries the rear sight behind the rail
STOCK_STEP, STOCK_STEPS = 71, 4     # five positions over 118 mm
E3_MUZZLE = 8.0 + 34.9 - 1.0        # the traced barrel starts 1.0 cm in front of the chamber end


def teeth(f0, n, u0, u1):
    return " ".join(box(f0 + STEP * k, f0 + STEP * k + TOOTH, u0, u1) for k in range(n))


def slots(f0, n, u0, u1):
    return " ".join(box(f0 + STEP * k + TOOTH, f0 + STEP * (k + 1), u0, u1) for k in range(n))


disc = lambda x, y, r: "M%g,%g A%g,%g 0 1 1 %g,%g A%g,%g 0 1 1 %g,%g Z" % (x - r, y, r, r, x + r, y, r, r, x - r, y)

HAND = {
    # the receiver's far wall and its lower pin, seen through the openings of the near wall (canvas pixels)
    "receiver_inner": [("metal", 1, px(806, 830, 214, 260) + " " + px(806, 1960, 240, 345) + " " + px(1205, 1360, 199, 242) + " " + px(1950, 1992, 290, 330)),
                       ("metal", 3, disc(1146.5, 390, 13))],
    # the far half of the heat shield, seen through its vent holes
    "heat_shield_inner": [("metal", 1, px(1506, 1894, 190, 238))],
    # inside the ejection port, in front of the belt
    "port_inner": [("metal", 1, px(1206, 1228, 311, 327))],
    # the bipod head behind the leg's fork
    "bipod_inner": [("steel_out", 1, px(1986, 2006, 430, 454))],
    "cover_rail": [("metal", 3, box(RAIL_F0, RAIL_F1, 33.2, RAIL_FLOOR)), ("metal", 2, box(RAIL_F0, RAIL_F1, 33.2, 33.62)),
                   ("metal", 5, teeth(RAIL_F0, RAIL_SLOTS + 1, RAIL_FLOOR - 0.03, RAIL_TOP))],
    "barrel_e3": [("metal", 1, tube(5.55, 10.0, 1.95)), ("metal", 3, tube(9.9, 37.0, 1.1)), ("metal", 2, tube(36.9, 40.7, 0.95)),
                  ("metal", 1, tube(40.6, E3_MUZZLE, 0.62))],
    "muzzle_e3": [("metal", 3, tube(40.5, 41.1, 1.1)), ("metal", 4, tube(41.1, 45.3, 0.95)), ("metal", 1, box(42.0, 44.7, 29.52, 29.88)),
                  ("metal", 3, tube(45.3, 45.75, 1.05)), ("metal", 2, tube(45.75, 46.2, 0.7))],
    "handguard_e3": [("polymer", 2, path("M", (8.1, 23.3), "L", (8.1, 28.1), "C", (8.1, 28.5), (8.35, 28.7), (8.7, 28.7), "L", (HG_F1 - 0.5, 28.7), "C", (HG_F1 - 0.15, 28.7),
                                         (HG_F1, 28.5), (HG_F1, 28.1), "L", (HG_F1, 23.3))),
                     ("polymer", 5, box(HG_F0, HG_F1, 24.9, 27.1)), ("polymer", 1, slots(HG_F0, HG_SLOTS, 24.9, 27.1)),
                     ("polymer", 4, box(HG_F0, HG_F1, 23.3, 23.75)), ("polymer", 4, teeth(HG_F0, HG_SLOTS, 22.95, 23.33))],
    "stock_block": [("metal", 2, path("M", (-27.4, 26.0), "L", (-27.4, 29.0), "L", (-20.9, 29.0), "L", (-20.0, 26.0))),
                    ("metal", 3, path("M", (-27.0, 28.9), "C", (-27.3, 28.9), (-27.5, 29.1), (-27.5, 29.4), "L", (-27.5, 30.7), "C", (-27.5, 31.0), (-27.3, 31.2), (-27.0, 31.2),
                                      "L", (-20.8, 31.2), "L", (-20.6, 28.9))),
                    ("metal", 3, path("M", (-27.0, 23.85), "C", (-27.3, 23.85), (-27.5, 24.05), (-27.5, 24.35), "L", (-27.5, 25.7), "C", (-27.5, 26.0), (-27.3, 26.2), (-27.0, 26.2),
                                      "L", (-19.4, 26.2), "L", (-19.0, 23.85)))],
    "stock_buffer": [("metal", 4, tube(-29.8, -27.0, 1.15, 27.55)), ("metal", 2, tube(-30.6, -29.8, 0.7, 27.55))],
    "stock_rods": [("metal", 2, box(-42.0, -25.6, 29.4, 30.65)), ("metal", 2, box(-42.0, -25.6, 24.35, 25.6))],
    "stock_e3": [("metal", 3, path("M", (-42.6, 32.2), "L", (-41.6, 32.2), "L", (-40.8, 31.1), "C", (-40.5, 29.4), (-40.55, 28.6), (-40.65, 27.4), "L", (-41.0, 23.6),
                                   "L", (-41.7, 22.5), "L", (-42.6, 22.5))),
                 ("polymer", 1, path("M", (-42.0, 32.2), "L", (-42.7, 32.2), "C", (-43.0, 32.2), (-43.15, 31.9), (-43.1, 31.6), "C", (-42.6, 29.0), (-42.65, 25.4), (-43.1, 23.1),
                                     "C", (-43.15, 22.8), (-43.0, 22.5), (-42.7, 22.5), "L", (-42.2, 22.5), "C", (-41.7, 25.4), (-41.6, 29.2), (-42.0, 32.2)))],
}

MAP = {
    "receiver": ["receiver", "trunnion", "buttstock_lock_pin1", "buttstock_lock_pin2", "extract_window",
                 "extract_window_pin", "barrel_locking_lever", "barrel_locking_lever_pin", "magazine_catch"],
    "feed_tray": ["feed_cover"],
    "top_cover": ["feed_tray_cover", "feed_tray_cover_locker1", "feed_tray_cover_locker2", "dust_cover", "dust_cover_spring_stop1",
                  "dust_cover_spring_stop2", "feed_tray_cover_pin", "feed_tray_cover_fix", "feed_lever", "feed_pawl_base",
                  "feed_pawl1", "feed_pawl2", "cartrige_guide1", "cartrige_guide2"],
    "rear_sight": ["rear_sight_body", "windage_knob", "elevation_knob", "Cylinder007", "Cylinder009", "sight_leaf",
                   "Rectangle013", "peep_sight", "slack_plate"],
    "bolt": ["bolt", "bolt_carrier", "bolt_carrier_pin", "firing_pin", "firing_pin_stop_pin", "feed_lever_manager", "extractor",
             "operating_rod_tower", "operating_rod_tube", "operating_rod_piston"],
    "spring": ["main_spring"],
    "buffer": ["main_spring_rod_base", "main_spring_rod", "main_spring_rod1", "buffer_plate"],
    "charging_handle": ["charging_handle", "charging_handle_stop"],
    "trigger_group": ["trigger_housing", "trigger_guard", "pistol_grip", "pistol_grip_plate", "safety", "sear_pin",
                      "trigger_pin", "sear_spring_pin", "ChamferCyl005"],
    "trigger": ["trigger", "sear_spring_stop_pin"],
    "gas_system": ["gas_cylinder"],
    "barrel": ["barrel", "barrel_extension"],
    "gas_block": ["gas_block", "gas_block_pin", "Line020", "Rectangle046", "front_sight_body", "front_sight_peep", "Cylinder014", "Tube026"],
    "carry_handle": ["carry_handle_ring", "carry_handle_bar", "carry_handle_rubber", "Cylinder018"],
    "muzzle_e2": ["flash_hider", "flash_hider_shim"],
    "heat_shield": ["heat_shield", "heat_shield_top_cover"],
    "handguard_e2": ["handguard", "handguard_pin"],
    "stock_e2": ["buttstock", "buttplate", "buttplate_clamp1"],
    "backplate": ["Rectangle010"],
    "bipod": ["bipod_base", "leg_base", "right_leg", "right_leg1", "right_leg_stop"],
    "magazine": ["magazine", "magazine_cap", "magazine1"],
    "links": ["link_1", "link_2", "link_3", "link_4"],
}
MAP = {G + k: v for k, v in MAP.items()}


GRAFTS = [("receiver_inner", "backplate"), ("heat_shield_inner", "receiver_inner"), ("bipod_inner", "heat_shield_inner"), ("port_inner", "bipod_inner"), ("barrel_e3", "barrel"), ("muzzle_e3", "muzzle_e2"), ("handguard_e3", "handguard_e2"), ("cover_rail", "top_cover"),
          ("stock_buffer", "stock_e2"), ("stock_rods", "stock_buffer"), ("stock_block", "stock_rods"), ("stock_e3", "stock_block")]


def hand_svg():
    body = "".join('<g id="%s%s">%s</g>' % (G, k, "".join('<path id="%s_%d" fill="%s" d="%s"/>' % (k, i, LADDERS[m][l], d) for i, (m, l, d) in enumerate(v)))
                   for k, v in HAND.items())
    return '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 2696 1000" width="2696" height="1000">' + body + "</svg>\n"


def main():
    with open(os.path.join(HERE, "model_objects.json"), encoding="utf-8") as f:
        names = json.load(f)
    keep = {o for v in MAP.values() for o in v}
    missing = keep - set(names)
    assert not missing, missing
    cfg = {
        "model": "m249_saw",
        "source": "World of Guns m249_saw, unpacked from the user's WOG-dump folder with wog_extract.py; used only as a "
                  "measuring reference; written by make_map.py",
        "root": "m249_saw_hd/receiver",
        "exclude_exact": sorted(set(names) - keep),
        "axes": {"forward": "-x", "up": "+y", "toward_viewer": "+z"},
        "units_cm": 1.0,
        "align": {"model": "breech", "canvas": "CHAMBER_X,BORE_Y"},
        "breech": {"part": "barrel", "end": "rear"},
        "bore": {"part": "barrel", "near": "front", "span_cm": 3},
        "map": MAP,
        "hand_levels": {"right_leg": 2, "right_leg1": 3, "right_leg_stop": 1},
        "hand_order": [],
        "trace": {
            "materials": LADDERS, "finish": "parkerized",
            "parts": dict({k: {} for k in MAP}, **{
                G + "handguard_e2": {"material": "polymer"},
                G + "stock_e2": {"material": "polymer", "objects": {"buttplate_clamp1": "metal"}},
                G + "trigger_group": {"objects": {"pistol_grip": "polymer", "pistol_grip_plate": "polymer"}},
                G + "charging_handle": {"material": "steel_out"},
                G + "bipod": {"material": "steel_out"},
                G + "links": {"material": "steel_far"},
                G + "carry_handle": {"material": "steel_out", "objects": {"carry_handle_rubber": "polymer"}},
                G + "magazine": {"material": "green"},
                G + "barrel": {"cylinder": True},
            }),
            "split": ["receiver"],
            "fit_arcs": True, "square_muzzle": True,
            "redraw": {o: [{"material": m, "level": l, "d": d} for m, l, d in v] for o, v in REDRAW.items()},
            "graft": [{"part": G + p, "svg": "ArtSource/M249Vector/hand_drawn.svg", "group": G + p, "butt_x": MARGIN, "bore_y": BORE_Y, "after": G + a}
                      for p, a in GRAFTS],
        },
        "auto": {"tool": "make_map.py", "review": [], "unnamed": [], "hand": []},
    }
    with open(os.path.join(HERE, "hand_drawn.svg"), "w", encoding="utf-8", newline="\n") as f:
        f.write(hand_svg())
    with open(os.path.join(HERE, "wog_map.json"), "w", encoding="utf-8", newline="\n") as f:
        json.dump(cfg, f, indent=1, ensure_ascii=False)
        f.write("\n")


if __name__ == "__main__":
    main()
