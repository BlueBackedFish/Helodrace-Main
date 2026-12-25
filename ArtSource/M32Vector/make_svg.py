"""Draw the M32's parts, m32.svg, from outlines measured on the WOG model (gun centimetres, outlines.json).

f runs forward, u up; X and Y turn them into canvas pixels (24.04592 px/cm, bore y 400). Each part is a few flat tones.
The rear part (plate, trigger housing, grip, stock) swings about the tube on top of the gun to open the cylinder. That turn is out of
the picture's plane, so the part is measured on the model three times: closed, half open (45 degrees) and open (90 degrees, the
grip pointing at the viewer).

Usage:
    python -I ArtSource/M32Vector/make_svg.py
    python -I ArtSource/LegacyGraph/svg_extract.py M32
"""
import json
import os

HERE = os.path.dirname(os.path.abspath(__file__))
K = 24.04592
CANVAS = (2090, 820)
BORE_U, BORE_Y = 15.98, 400
AXIS_U = 10.99                          # the cylinder's axis
HINGE_U = 21.3                          # the tube the rear part swings about
BUTT, MUZZLE = -47.22, 34.17


def X(f):
    return 1200 + f * K


def Y(u):
    return BORE_Y + (BORE_U - u) * K


M = ["#1e1f21", "#27282a", "#313335", "#3c3e41", "#484a4e", "#57595d"]      # Parkerized steel and anodized aluminum
B = ["#1b1c1e", "#232527", "#2b2d2f", "#333538", "#3c3e41", "#46484b"]      # black polymer and rubber

O = {k: [[tuple(float(v) for v in p.split(",")) for p in ring.split()] for ring in rings]
     for k, rings in json.load(open(os.path.join(HERE, "outlines.json"), encoding="utf-8")).items()}


# Half open, the strap that closes under the cylinder stands in front of it and reads as a stray flute: left out.
O["housing_half"][0] = [(f, u) for f, u in O["housing_half"][0] if not (f > -15.05 and u < 9)]


def poly(rings, fill, widen=0):
    """``widen`` px of the same colour around the shape: straps a pixel thin in the game, and slits between touching pieces."""
    d = "".join("M" + "L".join("%.2f,%.2f" % (X(f), Y(u)) for f, u in r) + "Z" for r in rings)
    return '<path fill-rule="evenodd" style="fill:%s%s" d="%s"/>' % (fill, ";stroke:%s;stroke-width:%g;stroke-linejoin:round" % (fill, widen) if widen else "", d)


def shape(name, fill, rings=None, widen=0):
    return poly(O[name][:rings], fill, widen)


def box(f0, f1, u0, u1, fill):
    return poly([[(f0, u1), (f1, u1), (f1, u0), (f0, u0)]], fill)


def patch(x0, x1, y0, y1, fill):
    """Canvas pixels: closes the pin-prick of background where two outlines touch at a corner."""
    return '<rect x="%g" y="%g" width="%g" height="%g" style="fill:%s"/>' % (x0, y0, x1 - x0, y1 - y0, fill)


def dot(f, u, r, fill):
    return '<circle cx="%.2f" cy="%.2f" r="%.2f" style="fill:%s"/>' % (X(f), Y(u), r * K, fill)


# Flutes seen from the side, as heights above and below the axis: one faces the viewer when the gun is closed on a chamber,
# none when the cylinder is half a chamber further round.
FLUTES = {"a": [(-1.95, 1.95), (4.8, 6.7), (-6.7, -4.8)], "b": [(2.0, 5.3), (-5.3, -2.0)]}


def cylinder(turn, inset=0.0):
    i = inset
    body = [(-15.06 + i, 18.1 - i), (-14.72, 18.1 - i), (-14.18, 18.71 - i), (-1.7, 18.71 - i), (-1.7, 3.27 + i), (-14.18, 3.27 + i), (-15.06 + i, 4.26 + i)]
    out = [box(-15.6, -14.8, 10.44, 11.54, M[1]), poly([body], M[4])]
    for lo, hi in FLUTES[turn]:
        lo, hi = AXIS_U + lo, AXIS_U + hi
        out.append(poly([[(-15.06 + i, hi), (-3.2, hi), (-2.5, hi - .55), (-2.5, lo + .55), (-3.2, lo), (-15.06 + i, lo)]], M[2]))
    band = [(-1.9, 19.2 - i), (-1.66, 19.57 - i), (-.1, 19.57 - i), (-.1, 18.71 - i), (.4, 18.71 - i), (.4, 3.27 + i), (-.1, 3.27 + i),
            (-.1, 2.4 + i), (-1.66, 2.4 + i), (-1.9, 2.76 + i)]
    return out + [poly([band], M[3])]


# Rear part, back to front: name, tone, outline rings used (None: all), widening.
REAR = [("strut", M[2], None, 0), ("butt", B[1], 2, 4), ("stock", M[4], None, 0), ("trigger", M[5], None, 0), ("hcover", M[3], 1, 0),
        ("housing", M[2], None, 0), ("knob", M[3], None, 0), ("plate", M[3], None, 0), ("safety", M[5], None, 0), ("guard", M[1], None, 0),
        ("pgrip", B[2], None, 0)]


def rear(state=""):
    # closed, the trigger and its guard are pictures of their own; swung, they turn with the rest
    out = []
    for name, tone, rings, widen in REAR:
        if state or name not in ("trigger", "guard"):
            # the butt's shell is two outlines from the side, more from below
            out.append(shape(name + state, tone, None if name == "butt" and state else rings, widen))
    if not state:
        strap = [(-15.4, 2.45), (-14.8, 2.3), (-8.7, 1.52), (-2.76, 1.48), (-2.76, 1.2), (-8.7, 1.24), (-14.9, 2.0), (-15.6, 2.3)]
        out += [poly([strap], M[2]), dot(-31.56, 18.27, .5, M[1]), dot(-18.14, 19.12, .42, M[1]), dot(-22.54, 20.22, .5, M[1]),
                patch(883, 890, 227, 232, M[3]), patch(834, 839, 678, 684, M[3]), patch(633, 637, 577, 585, B[2])]
    return out


PARTS = {
    "frame": [patch(1180, 1186, 290, 306, M[1]), patch(1157, 1164, 719, 730, M[2]), shape("hook", M[4]), box(6.0, 6.35, 10.2, 11.7, M[4]), shape("barrel", M[1]), shape("tube", M[1]), shape("rail", M[3]), shape("frame", M[2], 1), dot(1.16, 20.68, .55, M[4]), dot(3.05, 13.23, .32, M[4]), shape("cover", M[3], 1),
              shape("plug", M[4]), shape("grip_mount", M[3]), shape("fgrip", B[2])],
    "cylinder_turn": cylinder("b", .05),
    "cylinder": cylinder("a"),
    "sight": [shape("sight", M[2]), shape("mount", M[3]), shape("mount_side", M[4])],
    "trigger": [shape("trigger", M[5])],
    "rear": rear(),
    "guard": [shape("guard", M[1], None, 4)],
    "rear_half": rear("_half"),
    "rear_open": rear("_open"),
}
DEFAULT = ["trigger", "frame", "cylinder_turn", "cylinder", "sight", "guard", "rear"]        # bottom first (build_defs.py LAYER)
NOTES = {
    "cylinder": "flat tones; flutes placed from the depth of the model's side", "cylinder_turn": "the same, 30 degrees round",
    "rear_half": "model's rear part turned 45 degrees about the top tube", "rear_open": "model's rear part turned 90 degrees about the top tube",
}


def write_svg(path):
    out = ['<?xml version="1.0" encoding="UTF-8"?>', "<!-- Generated by ArtSource/M32Vector/make_svg.py. Edit the script, not this file. -->",
           '<svg xmlns="http://www.w3.org/2000/svg" xmlns:inkscape="http://www.inkscape.org/namespaces/inkscape" width="%dpx" height="%dpx" viewBox="0 0 %d %d">'
           % (CANVAS + CANVAS)]
    for name in DEFAULT + [n for n in PARTS if n not in DEFAULT]:
        out.append('<g id="g_m32_%s" inkscape:groupmode="layer" inkscape:label="g_m32_%s" style="display:%s">'
                   % (name, name, "inline" if name in DEFAULT else "none"))
        out += PARTS[name] + ["</g>"]
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(out + ["</svg>"]) + "\n")


TRIGGER_PIN = (-20.22, 12.2)


def write_dimensions(path):
    dims = {
        "family": "M32", "canvas_px": list(CANVAS),
        "reference": {"overall_length": {"cm": round(MUZZLE - BUTT, 1)},
                      "source": "WOG model m32, stock out; published length of the long-cylinder model 79.5 cm (modernfirearms.net)"},
        "datums": {"BUTT_X": round(X(BUTT), 1), "CHAMBER_X": round(X(-15.0), 1), "MUZZLE_X": round(X(MUZZLE), 1), "BORE_Y": BORE_Y},
        "assemblies": {"default": ["g_m32_" + n for n in DEFAULT], "note": "drawing order of build_defs.py LAYER, bottom first"},
        "parts": {"g_m32_" + n: {"method": "W", "notes": NOTES.get(n, "outline measured on the WOG model")} for n in PARTS},
        "dims": {},
        "poses": [{"name": "trigger_pulled", "rotate": {"g_m32_trigger": [-12, round(X(TRIGGER_PIN[0]), 1), round(Y(TRIGGER_PIN[1]), 1)]}}],
        "cylinders": [{"part": "g_m32_cylinder", "x": [round(X(-14)), round(X(-3))]}],
    }
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(json.dumps(dims, indent=2, ensure_ascii=False) + "\n")


if __name__ == "__main__":
    write_svg(os.path.join(HERE, "m32.svg"))
    write_dimensions(os.path.join(HERE, "dimensions.json"))
    with open(os.path.join(HERE, "palette.json"), "w", encoding="utf-8", newline="\n") as f:
        json.dump({"colors": [{"name": n + "_%d" % i, "hex": h} for n, r in (("metal", M), ("polymer", B)) for i, h in enumerate(r)]}, f, indent=2)
        f.write("\n")
