"""Draw the M32A1's parts, m32.svg, from outlines measured on the WOG model of the M32 (gun centimetres, outlines.json).

The M32A1 is the M32 with an 8-inch barrel in a quad-rail forend, a vertical grip and a carbine stock on a jointed tube. Those are
drawn here, their proportions read off side-view photographs; everything else is the model's.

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
CANVAS = (1905, 820)
OX = 1260                               # canvas x of f 0
BORE_U, BORE_Y = 15.98, 400
AXIS_U = 10.99                          # the cylinder's axis
HINGE_U = 21.3                          # the tube the rear part swings about
BUTT, MUZZLE = -49.9, 24.0              # 73.9 cm with the stock out; the barrel is 4 inches shorter than the model's


def X(f):
    return OX + f * K


def Y(u):
    return BORE_Y + (BORE_U - u) * K


M = ["#1e1f21", "#27282a", "#313335", "#3c3e41", "#484a4e", "#57595d"]      # Parkerized steel and anodized aluminum
F = ["#685a42", "#73644a", "#7e6e53", "#89785b", "#948264", "#9f8d6e"]      # flat dark earth finish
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
    """Canvas pixels with f 0 at x 1200: closes the pin-prick of background where two outlines touch at a corner."""
    x0, x1 = x0 + OX - 1200, x1 + OX - 1200
    return '<rect x="%g" y="%g" width="%g" height="%g" style="fill:%s"/>' % (x0, y0, x1 - x0, y1 - y0, fill)


def dot(f, u, r, fill):
    return '<circle cx="%.2f" cy="%.2f" r="%.2f" style="fill:%s"/>' % (X(f), Y(u), r * K, fill)


# Flutes seen from the side, as heights above and below the axis: one faces the viewer when the gun is closed on a chamber,
# none when the cylinder is half a chamber further round.
FLUTES = {"a": [(-1.95, 1.95), (4.8, 6.7), (-6.7, -4.8)], "b": [(2.0, 5.3), (-5.3, -2.0)]}


def cylinder(turn, inset=0.0):
    i = inset
    body = [(-15.06 + i, 18.1 - i), (-14.72, 18.1 - i), (-14.18, 18.71 - i), (-1.7, 18.71 - i), (-1.7, 3.27 + i), (-14.18, 3.27 + i), (-15.06 + i, 4.26 + i)]
    out = [box(-15.6, -14.8, 10.44, 11.54, M[1]), poly([body], F[4])]
    for lo, hi in FLUTES[turn]:
        lo, hi = AXIS_U + lo, AXIS_U + hi
        out.append(poly([[(-15.06 + i, hi), (-3.2, hi), (-2.5, hi - .55), (-2.5, lo + .55), (-3.2, lo), (-15.06 + i, lo)]], F[1]))
    band = [(-1.9, 19.2 - i), (-1.66, 19.57 - i), (-.1, 19.57 - i), (-.1, 18.71 - i), (.4, 18.71 - i), (.4, 3.27 + i), (-.1, 3.27 + i),
            (-.1, 2.4 + i), (-1.66, 2.4 + i), (-1.9, 2.76 + i)]
    return out + [poly([band], F[3])]


# The carbine stock on its jointed tube, back to front: name, tone, outlines (f, u), half width across the gun. The first outline is
# the shape, the rest are holes.
STOCK = [
    ("tube", M[1], [[(-34.0, 19.9), (-23.2, 19.9), (-23.2, 17.7), (-34.0, 17.7)]], 1.1),
    ("collar", M[3], [[(-26.0, 20.4), (-25.7, 20.7), (-24.1, 20.7), (-23.8, 20.4), (-23.8, 17.3), (-24.1, 17.0), (-25.7, 17.0), (-26.0, 17.3)]], 1.75),
    ("joint", M[2], [[(-23.8, 20.3), (-20.6, 20.6), (-20.2, 20.2), (-20.2, 18.0), (-20.6, 17.6), (-23.8, 17.9)]], 1.5),
    ("link", M[1], [[(-20.6, 20.1), (-19.8, 20.2), (-19.5, 20.8), (-16.4, 20.8), (-16.4, 18.6), (-18.2, 18.2), (-20.6, 18.2)]], 1.2),
    ("strut", F[2], [[(-48.6, 17.6), (-33.6, 17.2), (-33.6, 15.5), (-34.8, 14.9), (-37.6, 14.7), (-41.9, 12.6), (-44.4, 8.7), (-45.7, 7.7), (-47.2, 8.1)],
                     [(-46.0, 14.9), (-38.9, 15.6), (-42.6, 13.7), (-44.6, 10.6), (-46.4, 11.6)]], 1.0),
    ("cheek", F[4], [[(-48.9, 20.9), (-31.9, 21.6), (-31.3, 21.2), (-31.3, 17.4), (-31.8, 16.7), (-34.2, 16.4), (-48.4, 15.9)]], 2.6),
    ("cheek_low", F[3], [[(-48.7, 19.0), (-31.3, 19.7), (-31.3, 17.4), (-31.8, 16.7), (-34.2, 16.4), (-48.4, 15.9)]], 2.6),
    ("pad", B[2], [[(-49.9, 20.0), (-49.4, 20.7), (-48.6, 20.9), (-48.2, 17.0), (-47.4, 12.0), (-46.0, 7.8), (-46.6, 7.4), (-47.4, 7.7), (-48.6, 11.6), (-49.6, 16.0)]], 1.7),
]
HALF = 2 ** -.5


def stock(state):
    """Closed as listed; swung, each outline is turned about the hinge's height and spread by its half width."""
    out = []
    for name, tone, rings, wide in sorted(STOCK, key=lambda s: ("strut", "pad").index(s[0]) if s[0] in ("strut", "pad") else -1) if state == "_open" else STOCK:
        if not state:
            out.append(poly(rings, tone))
        elif state == "_open":                                  # from below: the strut and the lower half of the cheek piece are the near side
            if name != "cheek":
                fs = [f for f, _ in rings[0]]
                out.append(box(min(fs), max(fs), HINGE_U - wide, HINGE_U + wide, tone))
        else:
            for ring in rings:
                turned = [(f, HINGE_U + (u - HINGE_U) * HALF) for f, u in ring]
                w = wide * HALF
                for (f0, u0), (f1, u1) in zip(turned, turned[1:] + turned[:1]):
                    out.append(poly([[(f0, u0 - w), (f0, u0 + w), (f1, u1 + w), (f1, u1 - w)]], tone, 1))
            out.append(poly([[(f, HINGE_U + (u - HINGE_U) * HALF) for f, u in ring] for ring in rings], tone, 1))
    return out


# The model's rear part, back to front: name, tone, outline rings used (None: all).
REAR = [("trigger", M[4], None), ("hcover", F[3], 1), ("housing", F[2], 1), ("plate", M[1], None), ("safety", M[2], None), ("guard", M[1], None),
        ("pgrip", B[2], None)]


def rear(state=""):
    # closed, the trigger and its guard are pictures of their own; swung, they turn with the rest
    out = stock(state)
    for name, tone, rings in REAR:
        if state or name not in ("trigger", "guard"):
            out.append(shape(name + state, tone, rings))
    if not state:
        strap = [(-15.4, 2.45), (-14.8, 2.3), (-8.7, 1.52), (-2.76, 1.48), (-2.76, 1.2), (-8.7, 1.24), (-14.9, 2.0), (-15.6, 2.3)]
        out += [poly([strap], F[2]), dot(-22.0, 19.1, .55, M[0]),
                patch(883, 890, 227, 232, M[3]), patch(834, 839, 678, 684, M[1]), patch(633, 637, 577, 585, B[2])]
    return out


# Forend: a shroud with four accessory rails round the 8-inch barrel, and a vertical grip under it.
RAIL = (6.6, 22.4)
AXIS = 15.98


def teeth(f0, f1, inner, outer):
    """A rail seen from the side: a base strip with a tooth every centimetre, on the side of ``outer``."""
    base = inner + (outer - inner) * .55
    ring, f = [(f0, inner), (f0, base)], f0 + .25
    while f + .52 < f1:
        ring += [(f, base), (f, outer), (f + .52, outer), (f + .52, base)]
        f += 1.0
    return [ring + [(f1, base), (f1, inner)]]


def forend():
    f0, f1 = RAIL
    out = [box(.92, MUZZLE - .15, AXIS - 2.48, AXIS + 2.48, M[2]), box(23.0, MUZZLE, AXIS - 2.62, AXIS + 2.62, M[3]),
           box(f0, f1, AXIS - 3.0, AXIS + 3.0, M[1]), poly(teeth(f0, f1, AXIS + 2.9, AXIS + 3.95), M[2]), poly(teeth(9.6, f1, AXIS - 2.9, AXIS - 3.95), M[2])]
    for lo, hi in ((1.55, 2.3), (-2.3, -1.55)):
        out += [box(f, f + 2.5, AXIS + lo, AXIS + hi, M[0]) for f in (9.6, 12.85, 16.1, 19.35)]
    out.append(box(f0, f1, AXIS - 1.05, AXIS + 1.05, M[3]))
    f = f0 + .77
    while f + .48 < f1:
        out.append(box(f, f + .48, AXIS - 1.05, AXIS + 1.05, M[1]))
        f += 1.0
    grip = [(13.6, 11.6), (18.0, 11.6), (18.0, 11.0), (17.7, 10.6), (18.4, 4.3), (18.1, 3.9), (14.4, 3.9), (14.1, 4.3), (13.9, 10.6), (13.6, 11.0)]
    panel = [(14.6, 9.6), (17.0, 9.6), (17.5, 5.0), (14.9, 5.0)]
    return out + [poly([grip], F[3]), poly([panel], F[1]), box(13.3, 18.3, 11.4, 12.7, M[1])]


PARTS = {
    "frame": [patch(1180, 1186, 290, 306, F[1]), patch(1157, 1164, 719, 730, F[2]), shape("hook", F[1]), box(6.0, 6.35, 10.2, 11.7, F[1])] + forend()
             + [shape("tube", F[1]), shape("rail", M[3]), shape("frame", F[2], 1), dot(1.16, 20.68, .55, F[0]), dot(3.05, 13.23, .32, F[0]),
                shape("cover", F[3], 1), shape("plug", F[1])],
    "cylinder_turn": cylinder("b", .05),
    "cylinder": cylinder("a"),
    "sight": [shape("sight", M[2]), shape("mount", M[3]), shape("mount_side", M[4])],
    "trigger": [shape("trigger", M[4])],
    "rear": rear(),
    "guard": [shape("guard", M[1], None, 4)],
    "rear_half": rear("_half"),
    "rear_open": rear("_open"),
}
DEFAULT = ["trigger", "frame", "cylinder_turn", "cylinder", "sight", "guard", "rear"]        # bottom first (build_defs.py LAYER)
NOTES = {
    "cylinder": "flat tones; flutes placed from the depth of the model's side", "cylinder_turn": "the same, 30 degrees round",
    "frame": "model's frame and top tube; barrel and forend drawn from photographs", "rear": "model's housing and grip; stock drawn from photographs",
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
        "family": "M32", "variant": "M32A1", "canvas_px": list(CANVAS),
        "reference": {"overall_length": {"cm": round(MUZZLE - BUTT, 1)},
                      "source": "published for the M32A1 with the stock out, 739 mm (weaponsystems.net); 203 mm barrel (milkorusa.com)"},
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
        json.dump({"colors": [{"name": n + "_%d" % i, "hex": h} for n, r in (("metal", M), ("fde", F), ("polymer", B)) for i, h in enumerate(r)]}, f, indent=2)
        f.write("\n")
