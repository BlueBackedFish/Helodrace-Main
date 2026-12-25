"""Draw the M79's part map, m79.svg, from outlines measured on the WOG model (gun centimetres).

f runs forward from the receiver's rear face, u up; X and Y turn them into canvas pixels (24.04592 px/cm, bore y 256).
Every part is a few flat tones. The barrel group (tube, fore-end, sights and the lugs under and behind the tube) turns as
one piece about the fulcrum pin; the canvas leaves room below for the opened muzzle.

Usage:
    python -I ArtSource/M79Vector/make_svg.py
    python -I ArtSource/LegacyGraph/svg_extract.py M79
"""
import json
import math
import os

HERE = os.path.dirname(os.path.abspath(__file__))
K = 24.04592
CANVAS = (1970, 720)
BORE_U, BORE_Y = 8.18, 256
BUTT, BREECH, MUZZLE = -36.46, 1.46, 37.16
FULCRUM, OPEN_DEG = (11.5, 4.67), 35    # pin; no published angle: the bore's lower edge then clears the latch by over 1 cm
TRIGGER_PIN = (-0.64, 4.61)
# The windage screw through the clamp's two posts carries the sight frame's base by its ears, so base and leaf turn together
# about it. Folded, the leaf slopes 7.1 degrees down; raised, it stands square to the bore.
SIGHT_PIN, SIGHT_DEG = (21.94, 11.37), 97.1


def X(f):
    return 100 + (f - BUTT) * K


def Y(u):
    return BORE_Y + (BORE_U - u) * K


M = ["#1e1f21", "#27282a", "#313335", "#3c3e41", "#484a4e", "#57595d"]      # Parkerized steel and anodized aluminum
B = ["#1b1c1e", "#232527", "#2b2d2f"]                                       # rubber
W = ["#5c3a29", "#683f2e", "#764a37", "#845440", "#925e48", "#a06951"]      # walnut


def pts(text):
    return [tuple(float(v) for v in p.split(",")) for p in text.split()]


def ring(points):
    return "M" + "L".join("%.2f,%.2f" % (X(f), Y(u)) for f, u in points) + "Z"


def poly(points, fill, *holes):
    return '<path fill-rule="evenodd" style="fill:%s" d="%s"/>' % (fill, "".join(ring(p) for p in (points,) + holes))


def box(f0, f1, u0, u1, fill):
    return poly([(f0, u1), (f1, u1), (f1, u0), (f0, u0)], fill)


def dot(f, u, r, fill):
    return '<circle cx="%.2f" cy="%.2f" r="%.2f" style="fill:%s"/>' % (X(f), Y(u), r * K, fill)


def below(points, line):
    """The part of an outline under a line running rear to front."""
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


O = {k: pts(v) for k, v in json.load(open(os.path.join(HERE, "outlines.json"), encoding="utf-8")).items()}

STOCK_LINE = pts("-34,6.9 -24,7.0 -20.5,6.85 -17.5,6.4 -14.5,5.45 -12.5,4.85 -11,4.65 -9.5,4.85 -7.5,5.5 -5,6.3 -2.5,6.75 1,6.9")

# Near wall: breech block behind the barrel, then the tray under it out to the round nose around the fulcrum pin.
RECEIVER = pts("-0.82,11.54 1.5,11.54 1.5,7.62 1.59,7.62 1.63,7.28 1.83,6.96 2.1,6.77 2.67,6.67 11.49,6.67 11.49,5.78 11.96,5.71 12.22,5.57 "
               "12.54,5.02 12.6,4.78 12.59,4.45 12.54,4.22 12.45,4.05 12.31,3.9 -1,3.9 -1,10.5 -0.82,10.5")
FOREND = pts("15.51,6.67 27.59,6.67 28.25,6 28.37,5.79 28.23,5.34 28.08,5.03 27.72,4.55 27.5,4.36 27.19,4.18 26.32,3.9 13.68,3.9 13.68,5.04 15.51,5.04")
# reaches a little way in under the receiver nose, which covers it open and closed
BRACKET = pts("11.49,6.67 15.6,6.67 15.6,5.0 13.8,5.0 13.8,3.9 12.05,3.9 12.2,4.31 12.25,4.79 12.15,5.02 11.9,5.3 11.49,5.4")

PARTS = {
    "trigger": [poly(O["trigger"], M[5])],
    # behind the tube: the locking lug, the extractor and the lug that rides in the receiver tray
    "barrel_lugs": [poly(pts("-0.32,11.54 1.6,11.54 1.6,10.4 -0.32,10.4 -0.32,10.85 0.28,10.85 0.35,10.92 0.35,11.16 0.28,11.23 -0.32,11.23"), M[3]),
                    poly(pts("2,6.1 12.1,6.1 12.1,5 11.4,4.18 9.65,4.17 9.35,4.4 8.91,4.6 8.57,4.7 2,4.7"), M[1]),
                    poly(O["extractor"][:4] + pts("3,5.93 3,5.25") + O["extractor"][-11:], M[4])],
    "barrel": [box(BREECH, MUZZLE, 5.88, 10.49, M[2]),
               poly(pts("1.46,11.54 6.55,11.54 8.19,10.65 8.9,10.49 8.6,10.2 1.46,10.2"), M[4]),
               dot(2.92, 11.11, .27, M[2]), dot(5.16, 11.11, .27, M[2]),
               box(35.65, MUZZLE, 5.83, 10.55, M[3]),
               poly(BRACKET, M[3]), poly(FOREND, W[4]), poly(below(FOREND, [(13, 5.04), (30, 5.04)]), W[1]),
               box(21.37, 22.53, 6.58, 11.75, M[4]),
               box(35.95, 36.87, 10.5, 10.83, M[3]), poly(O["front_sight"], M[4])],
    # the frame base's near ear lies outside the clamp's post, the knob outside the ear
    "sight": [poly(O["sight_leaf"], M[3]), poly(O["sight_scale"], M[5]), poly(O["elevation_lock"], M[4]), poly(O["aperture"], M[4]),
              box(21.7, 22.65, 12.1, 12.78, M[3]), box(22.4, 22.88, 12.2, 12.56, M[3]), poly(O["sight_hinge"], M[3])],
    "sight_knob": [poly(O["sight_knob"], M[5])],
    "body": [poly([(min(f, 3.3), u) for f, u in O["guard"]], M[3]), box(-1.1, 1.57, 3.6, 4.1, M[3]), box(1.02, 1.57, 2.12, 3.7, M[3]),
             box(1.5, 2.1, 2.41, 3.26, M[3]), box(1.98, 3.48, 2.28, 3.39, M[2]),
             poly(RECEIVER, M[4]), box(-0.82, 1.5, 10.2, 11.54, M[3]),
             dot(.71, 5.39, .25, M[2]), dot(*FULCRUM, .39, M[2]),
             poly(O["safety"], M[3]), poly(O["stock"], W[4]), poly(below(O["stock"], STOCK_LINE), W[1]), poly([(f + .1 if f > -33.9 else f, u) for f, u in O["pad"]], B[1])],
    "latch": [poly([(f, 10.45 if -1.9 < f and u < 10.65 else u) for f, u in O["latch"] if f < 0], M[5]), dot(-1.17, 10.82, .15, M[2])],
}
# Drawing order, bottom first (build_defs.py LAYER).
DEFAULT = ["trigger", "barrel_lugs", "barrel", "sight", "sight_knob", "body", "latch"]
NOTES = {"barrel": "model outline; tube one tone breech to muzzle, sling swivels left out",
         "sight": "ladder leaf and the base it is fixed to, with the scale, aperture and elevation screw, drawn folded forward as in the model",
         "body": "stock, pad, receiver, trigger guard and safety measured on the WOG model; rear sling swivel left out"}


def write_svg(path):
    out = ['<?xml version="1.0" encoding="UTF-8"?>', "<!-- Generated by ArtSource/M79Vector/make_svg.py. Edit the script, not this file. -->",
           '<svg xmlns="http://www.w3.org/2000/svg" xmlns:inkscape="http://www.inkscape.org/namespaces/inkscape" width="%dpx" height="%dpx" viewBox="0 0 %d %d">'
           % (CANVAS + CANVAS)]
    for name in DEFAULT:
        out.append('<g id="g_m79_%s" inkscape:groupmode="layer" inkscape:label="g_m79_%s" style="display:inline">' % (name, name))
        out += PARTS[name] + ["</g>"]
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(out + ["</svg>"]) + "\n")


def write_dimensions(path):
    pivot = [round(X(FULCRUM[0]), 1), round(Y(FULCRUM[1]), 1)]
    dims = {
        "family": "M79", "canvas_px": list(CANVAS),
        "reference": {"overall_length": {"cm": round(MUZZLE - BUTT, 1)}, "source": "WOG model, butt to muzzle (published 73.1 cm)"},
        "datums": {"BUTT_X": 100, "CHAMBER_X": round(X(BREECH), 1), "MUZZLE_X": round(X(MUZZLE), 1), "BORE_Y": BORE_Y,
                   "TUBE_TOP": round(Y(10.49), 2), "TUBE_BOTTOM": round(Y(5.88), 2)},
        "assemblies": {"default": ["g_m79_" + n for n in DEFAULT], "note": "drawing order of build_defs.py LAYER, bottom first"},
        "parts": {"g_m79_" + n: {"method": "W", "notes": NOTES.get(n, "outline measured on the WOG model")} for n in PARTS},
        "dims": {"barrel_open_deg": {"px": OPEN_DEG, "source": "no published figure found: the bore's lower edge clears the latch by over 1 cm"}},
        "poses": [{"name": "barrel_open", "rotate": {"g_m79_" + n: [-OPEN_DEG] + pivot for n in ("barrel_lugs", "barrel", "sight", "sight_knob")}},
                  {"name": "sight_raised", "rotate": {"g_m79_sight": [SIGHT_DEG, round(X(SIGHT_PIN[0]), 1), round(Y(SIGHT_PIN[1]), 1)]}},
                  {"name": "trigger_pulled", "rotate": {"g_m79_trigger": [-12, round(X(TRIGGER_PIN[0]), 1), round(Y(TRIGGER_PIN[1]), 1)]}}],
        "edges": [{"datum": "TUBE_TOP", "side": "top", "parts": ["g_m79_barrel"], "span": [round(X(9.2)), round(X(20))]},
                  {"datum": "TUBE_BOTTOM", "side": "bottom", "parts": ["g_m79_barrel"], "span": [round(X(29)), round(X(35))]}],
        "allowGaps": [["g_m79_body", "g_m79_latch"]],
        "allowGapsNote": "the thumb piece of the latch stands clear of the stock and the safety",
    }
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(json.dumps(dims, indent=2, ensure_ascii=False) + "\n")


if __name__ == "__main__":
    write_svg(os.path.join(HERE, "m79.svg"))
    write_dimensions(os.path.join(HERE, "dimensions.json"))
    with open(os.path.join(HERE, "palette.json"), "w", encoding="utf-8", newline="\n") as f:
        json.dump({"colors": [{"name": n + "_%d" % i, "hex": h} for n, r in (("metal", M), ("rubber", B), ("walnut", W)) for i, h in enumerate(r)]}, f, indent=2)
        f.write("\n")
