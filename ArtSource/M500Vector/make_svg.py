"""Draw the M500's part map, m500.svg, from outlines measured on the WOG model (gun centimetres).

f runs forward from the receiver, u up; X and Y turn them into canvas pixels (24.04592 px/cm, bore y 370).
Every part is a few flat tones: the outline, the side facing the viewer, and separate pieces such as pins.

Usage:
    python -I ArtSource/M500Vector/make_svg.py
    python -I ArtSource/LegacyGraph/svg_extract.py M500
"""
import json
import math
import os

HERE = os.path.dirname(os.path.abspath(__file__))
K = 24.04592
CANVAS = (2620, 860)
BORE_U, BORE_Y = 15.85, 370


def X(f):
    return 1200 + f * K


def Y(u):
    return BORE_Y + (BORE_U - u) * K


M = ["#1e1f21", "#27282a", "#313335", "#3c3e41", "#484a4e", "#57595d"]      # Parkerized steel and anodized aluminum
B = ["#1b1c1e", "#232527", "#2b2d2f", "#333538", "#3c3e41", "#46484b"]      # black polymer and rubber
W = ["#5c3a29", "#683f2e", "#764a37", "#845440", "#925e48", "#a06951"]      # walnut

MODEL_MUZZLE = 47.02
MUZZLE_20, MUZZLE_18 = 49.84, 46.03     # 20 and 18.5 in from the breech face
TUBE_7 = 9.9                            # the seven-shell tube is this much longer: two more 2 3/4 in shells
FOREND_SHIFT = -29.0                    # the model lays its spare parts out beside the gun: move them on
CHOKE_SHIFT = MUZZLE_20 - 62.84
GRIP_SHIFT = (5.31, 0.07)
TUBE_STOCK_SHIFT = 14.41
SIGHT_SHIFT = (-15.9, -6.8)

RAIL_REAR, RAIL_FRONT, RAIL_FOOT, RAIL_TOP = -13.04, -0.18, 17.50, 18.49
PITCH, TOOTH = 24.05, 11.5              # px
RAIL_FIRST = X(RAIL_REAR) + 4.6         # rear edge of the first tooth
slot_x = lambda k: round(RAIL_FIRST + TOOTH + (PITCH - TOOTH) / 2 + PITCH * k, 1)      # middle of slot k, 0..11


def pts(text):
    return [tuple(float(v) for v in p.split(",")) for p in text.split()]


def move(points, df=0.0, du=0.0):
    return [(f + df, u + du) for f, u in points]


def ring(points):
    return "M" + "L".join("%.2f,%.2f" % (X(f), Y(u)) for f, u in points) + "Z"


def poly(points, fill, *holes):
    return '<path fill-rule="evenodd" style="fill:%s" d="%s"/>' % (fill, "".join(ring(p) for p in (points,) + holes))


def box(f0, f1, u0, u1, fill):
    return poly([(f0, u1), (f1, u1), (f1, u0), (f0, u0)], fill)


def circle(f, u, r, n=24):
    return [(f + r * math.cos(2 * math.pi * i / n), u + r * math.sin(2 * math.pi * i / n)) for i in range(n)]


def dot(f, u, r, fill):
    return '<circle cx="%.2f" cy="%.2f" r="%.2f" style="fill:%s"/>' % (X(f), Y(u), r * K, fill)


O = json.load(open(os.path.join(HERE, "outlines.json"), encoding="utf-8"))
O = {k: pts(v) for k, v in O.items()}


# The stock's two flat tones meet on this line, butt to receiver.
STOCK_LINE = pts("-47,7.5 -45.77,7.6 -31.5,10.15 -29.2,10.4 -27.2,10.55 -25.4,10.95 -23.6,11.9 -21.8,13.0 -18,14.3")


def below(points, line):
    """The part of an outline that lies under a line running rear to front."""
    height = lambda f: next((u0 + (u1 - u0) * (f - f0) / (f1 - f0) for (f0, u0), (f1, u1) in zip(line, line[1:]) if f <= f1), line[-1][1])
    dense = []
    for (f0, u0), (f1, u1) in zip(points, points[1:] + points[:1]):
        n = max(1, int(math.hypot(f1 - f0, u1 - u0) / 0.05))
        dense += [(f0 + (f1 - f0) * i / n, u0 + (u1 - u0) * i / n) for i in range(n)]
    under = [u < height(f) for f, u in dense]
    first = next(i for i in range(len(dense)) if under[i] and not under[i - 1])
    dense, under = dense[first:] + dense[:first], under[first:] + under[:first]
    run = dense[:under.index(False)]
    assert not any(under[len(run):]), "the line crosses the outline more than twice"
    ends = sorted((run[0][0], run[-1][0]))
    top = [(f, height(f)) for f in [ends[0]] + [f for f, _ in line if ends[0] < f < ends[1]] + [ends[1]]]
    return run + (top if run[-1][0] < run[0][0] else top[::-1])


def stock(upper, lower, pad, spacer):
    return [poly(O["stock"], upper), poly(below(O["stock"], STOCK_LINE), lower), poly(O["recoil_pad"], pad),
            box(-46.1, -45.7, 0.3, 11.86, spacer)]


def forend(outline, side, under, line):
    """A flat side with a darker underside: no rim around it, which would make it bulge toward the viewer."""
    return [poly(outline, side), poly(below(outline, [(0, line), (60, line)]), under)]


def ribs(first, count, pitch, width, u0, u1, fill):
    return [box(first + i * pitch, first + i * pitch + width, u0, u1, fill) for i in range(count)]


def barrel(muzzle):
    """One dark tone for the turned barrel, breech to muzzle."""
    return [poly([(-1.05, 17.24), (2.2, 17.24), (2.2, 17.13), (10.4, 17.13), (17.0, 17.01), (muzzle, 17.01), (muzzle, 14.69), (17.0, 14.69),
                  (10.4, 14.57), (2.2, 14.57), (2.2, 14.46), (-1.05, 14.46)], M[1])]


def bead(muzzle):
    f = muzzle - 1.3
    return [poly([(f - .3, 16.95), (f - .3, 17.12), (f - .17, 17.2), (f - .17, 17.38), (f - .08, 17.5), (f + .08, 17.5), (f + .17, 17.38), (f + .17, 17.2),
                  (f + .3, 17.12), (f + .3, 16.95)], M[4])]


def magazine(extra):
    e = extra
    return [box(-0.71, 36.0 + e, 11.56, 14.09, M[1]),                                    # tube
            box(35.23 + e, 37.03 + e, 11.08, 15.0, M[2]),                                # barrel lug around it
            box(38.0 + e, 38.45 + e, 12.21, 13.2, M[1]),
            poly(move(pts("38.3,13.25 39.13,13.25 39.31,13.06 39.37,12.71 39.31,12.39 39.13,12.17 38.3,12.17"), e), M[2]),
            poly(move(pts("37.03,14.24 37.12,14.35 38.07,14.35 38.2,14.21 38.2,11.21 38.07,11.07 37.12,11.07 37.03,11.18"), e), M[3])]


def rail():
    out = [box(RAIL_REAR, RAIL_FRONT, RAIL_FOOT, 18.19, M[2])]
    for k in range(13):
        x = RAIL_FIRST + PITCH * k
        out.append('<rect x="%.2f" y="%.2f" width="%.2f" height="%.2f" style="fill:%s"/>' % (x, Y(RAIL_TOP), TOOTH, (RAIL_TOP - 18.12) * K, M[2]))
    return out + [box(RAIL_REAR, RAIL_FRONT, RAIL_FOOT, 17.80, M[1])]


def grip(outer, near):
    g = lambda name: move(O[name], *GRIP_SHIFT)
    out = [poly(g(outer), B[1]), poly(g(near), B[2])]
    # four flat finger panels across the grip, following its slope
    for i in range(4):
        u = 6.1 - 1.25 * i
        f = -21.6 - (6.86 - u) * 0.642
        out.append(poly([(f, u), (f + 2.4, u), (f + 2.4 - .42, u - .7), (f - .42, u - .7)], B[1]))
    return out


def tactical():
    s = lambda name: move(O[name], TUBE_STOCK_SHIFT)
    b = TUBE_STOCK_SHIFT
    return [poly(s("adapter_tube"), M[1]), box(-40.71 + b, -39.8 + b, 10.89, 14.54, M[3]),
            poly(s("tactical_latch_pin"), M[3]),
            poly(s("tactical_stock"), B[2], s("tactical_slot")), poly(s("tactical_wedge"), B[1]),
            box(-57.7 + b, -41.06 + b, 12.35, 14.4, B[3]), poly(s("tactical_latch"), B[3]), poly(s("tactical_pad"), B[0])]


RIBBED = move(O["forend"], FOREND_SHIFT)

PARTS = {
    # inside of the far receiver wall, seen through the ejection port, with the ejector and the raised shell elevator
    "receiver_inner": [box(-13.4, 0.8, 13.0, 17.3, M[0]), poly(O["elevator"], M[2]), box(-8.53, -3.29, 15.25, 16.14, M[2]),
                       dot(-4.69, 15.69, .31, M[3])],
    "receiver": [poly(O["receiver"], M[3], O["port"]), poly(O["receiver_side"], M[4], O["port"]),
                 dot(-15.67, 14.97, .37, M[3]), dot(-16.9, 13.19, .27, M[3]), dot(-7.17, 12.93, .29, M[3]),
                 poly(O["safety"], M[5])],
    "bolt": [poly(O["bolt"], M[5]), box(-3.1, -0.95, 15.70, 15.99, M[3]), box(-8.8, -1.04, 14.0, 14.9, M[3])],
    "action_bars": [box(-4.69, 12.4, 13.55, 14.62, M[2]), box(12.35, 14.17, 11.20, 14.46, M[3]), box(14.17, 32.04, 11.38, 14.27, M[3]),
                    box(32.04, 33.19, 11.24, 14.42, M[2]), box(33.1, 33.28, 11.35, 14.30, M[3])],
    "trigger_group": [poly(O["trigger_housing"], B[1], O["guard_opening"])],
    "trigger": [poly(O["trigger"], M[4])],
    "barrel_extension": [poly(pts("-3.72,17.24 -1.0,17.24 -1.0,15.15 -3.72,15.15"), M[1])],
    "barrel_20": barrel(MUZZLE_20) + bead(MUZZLE_20),
    "barrel_18": barrel(MUZZLE_18) + bead(MUZZLE_18),
    "barrel_20_ghost": barrel(MUZZLE_20) + [poly(move(O["front_sight"], MUZZLE_20 - MODEL_MUZZLE), M[2], move(O["front_sight_opening"], MUZZLE_20 - MODEL_MUZZLE)),
                                            box(43.05 + 2.82, 44.6 + 2.82, 19.3, 20.2, M[3])],
    "magazine_5": magazine(0),
    "magazine_7": magazine(TUBE_7),
    "forend_ribbed": forend(RIBBED, B[4], B[2], 11.55)
                     + ribs(45.60 + FOREND_SHIFT, 18, 0.651, 0.30, 11.55, 14.78, B[3]),
    "forend_wood": forend(O["wood_forend"], W[4], W[1], 11.75),
    "stock_polymer": stock(B[3], B[1], B[0], M[3]),
    "stock_wood": stock(W[4], W[1], B[1], B[0]),
    "grip": grip("grip", "grip_side"),
    "grip_tactical": tactical() + grip("tube_grip", "tube_grip_side"),
    "choke": [box(62.5 + CHOKE_SHIFT, 65.9 + CHOKE_SHIFT, 14.69, 17.01, M[2]), box(65.86 + CHOKE_SHIFT, 69.55 + CHOKE_SHIFT, 14.56, 17.14, M[3])]
             + [dot(f + CHOKE_SHIFT, u, .24, M[0]) for f, u in ((67.38, 16.4), (67.38, 15.3), (68.36, 15.85))],
    "top_rail": rail(),
    "rear_sight": [poly(move(O["rear_sight"], *SIGHT_SHIFT), M[3]), dot(4.84 + SIGHT_SHIFT[0], 26.34 + SIGHT_SHIFT[1], .43, M[5]),
                   dot(5.92 + SIGHT_SHIFT[0], 25.66 + SIGHT_SHIFT[1], .24, M[1])],
}

# Drawing order of the factory gun, bottom first (build_defs.py LAYER).
DEFAULT = ["receiver_inner", "barrel_extension", "bolt", "barrel_20", "magazine_7", "action_bars", "forend_ribbed", "trigger", "trigger_group", "stock_polymer",
           "receiver"]
NOTES = {
    "receiver_inner": "far wall, ejector and shell elevator measured on the WOG model",
    "top_rail": "redrawn at the shared 24.05 px pitch; length and height measured on the WOG model",
    "barrel_20": "model barrel drawn out to 20 in; bead sight drawn from photos, the model has none",
    "barrel_18": "model barrel cut to 18.5 in", "barrel_20_ghost": "model barrel and front sight, drawn out to 20 in",
    "magazine_7": "model tube drawn out by two shells",
    "stock_polymer": "same mould as the wooden stock", "stock_wood": "sling swivel stud left out",
}


def write_svg(path):
    out = ['<?xml version="1.0" encoding="UTF-8"?>', "<!-- Generated by ArtSource/M500Vector/make_svg.py. Edit the script, not this file. -->",
           '<svg xmlns="http://www.w3.org/2000/svg" xmlns:inkscape="http://www.inkscape.org/namespaces/inkscape" width="%dpx" height="%dpx" viewBox="0 0 %d %d">'
           % (CANVAS + CANVAS)]
    for name in DEFAULT + [n for n in PARTS if n not in DEFAULT]:
        out.append('<g id="g_m500_%s" inkscape:groupmode="layer" inkscape:label="g_m500_%s" style="display:%s">'
                   % (name, name, "inline" if name in DEFAULT else "none"))
        out += PARTS[name] + ["</g>"]
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(out + ["</svg>"]) + "\n")


TRAVEL = 190                            # px, 7.9 cm: the forend stops against the receiver


def write_dimensions(path):
    g = lambda *names: ["g_m500_" + n for n in names]
    dims = {
        "family": "M500", "canvas_px": list(CANVAS),
        "reference": {"overall_length": {"cm": round(MUZZLE_20 + 47.81, 1)},
                      "source": "WOG model from the butt to the breech, with a 20 in barrel (Mossberg 500 MILS, en.wikipedia.org/wiki/Mossberg_500)"},
        "datums": {"BUTT_X": round(X(-47.81), 1), "CHAMBER_X": round(X(-1.05), 1), "MUZZLE_X": round(X(MUZZLE_20), 1), "BORE_Y": BORE_Y},
        "assemblies": {"default": g(*DEFAULT), "note": "drawing order of build_defs.py LAYER, bottom first"},
        "parts": {"g_m500_" + n: {"method": "W", "notes": NOTES.get(n, "outline measured on the WOG model")} for n in PARTS},
        "dims": {"carrier_travel": {"px": TRAVEL, "source": "the model's smooth forend meets the receiver; no published figure found"}},
        "poses": [{"name": "bolt_back", "move": {k: [-TRAVEL, 0] for k in g("bolt", "action_bars", "forend_ribbed")}},
                  {"name": "trigger_pulled", "rotate": {"g_m500_trigger": [-12, round(X(-15.14), 1), round(Y(11.78), 1)]}}],
        "cylinders": [{"part": "g_m500_" + n, "x": [1620, end], "flatEnd": "right"} for n, end in (("barrel_20", 2360), ("barrel_18", 2260))],
        "allowGaps": [g("barrel_20", "magazine_7"), g("barrel_20", "action_bars"), g("barrel_20", "receiver")],
        "allowGapsNote": "the open strip between barrel and magazine tube",
    }
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(json.dumps(dims, indent=2, ensure_ascii=False) + "\n")


if __name__ == "__main__":
    write_svg(os.path.join(HERE, "m500.svg"))
    write_dimensions(os.path.join(HERE, "dimensions.json"))
    with open(os.path.join(HERE, "palette.json"), "w", encoding="utf-8", newline="\n") as f:
        json.dump({"colors": [{"name": n + "_%d" % i, "hex": h} for n, r in (("metal", M), ("polymer", B), ("walnut", W)) for i, h in enumerate(r)]}, f, indent=2)
        f.write("\n")
