"""Draw the M32A1's parts, m32.svg, from outlines measured on a 3D model of the M32A1 (gun centimetres, outlines.json).

f runs forward, u up; X and Y turn them into canvas pixels (24.04592 px/cm, bore y 400). Each part is a few flat tones.
The stock is drawn slid out by 9.1 cm, the travel between the published lengths. The model's laser, light and range finder are left out.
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
CANVAS = (1848, 820)
OX = 1340                               # canvas x of f 0
BORE_U, BORE_Y = 15.98, 400
AXIS_U = 11.73                          # the cylinder's axis
BUTT, MUZZLE = -53.33, 18.17


def X(f):
    return OX + f * K


def Y(u):
    return BORE_Y + (BORE_U - u) * K


M = ["#1e1f21", "#27282a", "#313335", "#3c3e41", "#484a4e", "#57595d"]      # Parkerized steel and anodized aluminum
F = ["#685a42", "#73644a", "#7e6e53", "#89785b", "#948264", "#9f8d6e"]      # flat dark earth finish
B = ["#1b1c1e", "#232527", "#2b2d2f", "#333538", "#3c3e41", "#46484b"]      # black polymer and rubber

O = {k: [[tuple(float(v) for v in p.split(",")) for p in ring.split()] for ring in rings]
     for k, rings in json.load(open(os.path.join(HERE, "outlines.json"), encoding="utf-8")).items()}


def poly(rings, fill, widen=0):
    """``widen`` px of the same colour around the shape: straps a pixel thin in the game, and slits between touching pieces."""
    d = "".join("M" + "L".join("%.2f,%.2f" % (X(f), Y(u)) for f, u in r) + "Z" for r in rings)
    return '<path fill-rule="evenodd" style="fill:%s%s" d="%s"/>' % (fill, ";stroke:%s;stroke-width:%g;stroke-linejoin:round" % (fill, widen) if widen else "", d)


def shape(name, fill, rings=None, widen=0):
    return poly(O[name][:rings], fill, widen)


def face(name, lo, hi, fill):
    """The part of a shape between two heights: one face of a body that bends along its length, holes kept."""
    rings = O[name]
    for limit, side in ((lo, 1), (hi, -1)):
        cut = []
        for ring in rings:
            out = []
            for (f0, u0), (f1, u1) in zip(ring, ring[1:] + ring[:1]):
                a, b = (u0 - limit) * side, (u1 - limit) * side
                if a >= 0:
                    out.append((f0, u0))
                if a * b < 0:
                    out.append((f0 + (f1 - f0) * a / (a - b), limit))
            if len(out) > 2:
                cut.append(out)
        rings = cut
    return poly(rings, fill)


def box(f0, f1, u0, u1, fill):
    return poly([[(f0, u1), (f1, u1), (f1, u0), (f0, u0)]], fill)


def dot(f, u, r, fill):
    return '<circle cx="%.2f" cy="%.2f" r="%.2f" style="fill:%s"/>' % (X(f), Y(u), r * K, fill)


# Accessory rails, painted as on the mod's other guns: square teeth a tone lighter than the body, a dark foot; seen face on, light
# teeth and dark slots over the full height. Teeth stand where the model has them.
PITCH, TOOTH = .995, .46


def teeth(first, n, u0, u1, fill, f0=-99, f1=99):
    spans = [(max(first + PITCH * k, f0), min(first + PITCH * k + TOOTH, f1)) for k in range(n)]
    return poly([[(a, u1), (b, u1), (b, u0), (a, u0)] for a, b in spans], fill)


def rail_edge(f0, f1, first, n, tip, root, foot, dark=M[1]):
    """A rail seen from the side; the teeth point from ``foot`` to ``tip``, up or down."""
    middle = root + (foot - root) * .45
    return [box(f0, f1, *sorted((root, foot)), M[2]), box(f0, f1, *sorted((middle, foot)), dark),
            teeth(first, n, *sorted((root, tip)), M[4], f0, f1)]


def rail_face(f0, f1, first, n, u0, u1):
    return [box(f0, f1, u0, u1, B[1]), teeth(first, n, u0, u1, B[5], f0, f1)]


# The hollows between the chambers seen from the side, as heights above and below the axis: with a chamber on top (as the gun is
# closed), and with the cylinder half a chamber further round.
FLUTES = {"a": (6.5, [(-1.3, 1.3), (4.3, 5.6), (-5.6, -4.3)]), "b": (6.15, [(1.75, 4.1), (-4.1, -1.75)])}


def cylinder(turn, i=0.0):
    high, flutes = FLUTES[turn]
    high -= i
    ring = lambda pts: poly([[(f, AXIS_U + h) for f, h in pts] + [(f, AXIS_U - h) for f, h in reversed(pts)]], F[4])
    out = [ring([(-15.5 + i, high - .6), (-15.0, high - .6), (-14.4, high), (-3.7, high)])]
    for lo, hi in flutes:
        cut = min(.55, (hi - lo) / 2 - .1)
        lo, hi = AXIS_U + lo, AXIS_U + hi
        out.append(poly([[(-15.5 + i, hi), (-5.2, hi), (-4.6, hi - cut), (-4.6, lo + cut), (-5.2, lo), (-15.5 + i, lo)]], F[1]))
    return out + [box(-3.95, -2.0, AXIS_U - 7.2 + i, AXIS_U + 7.2 - i, F[3])]


# Rear part, back to front: name, tone. Swung, the lower pieces come nearer to the viewer, in the same order.
REAR = [("tube_s", M[1]), ("collar", M[3]), ("pad", B[0]), ("stock", B[2]), ("cheek", B[4]), ("link", M[2]), ("pin_s", M[0]), ("housing", F[3]),
        ("retainer", F[2]), ("plate", M[1]), ("strap", F[2]), ("adapter", F[1]), ("guard", M[2]), ("trigger", M[4]), ("safety", M[2]), ("pgrip", B[2])]
# Plain strips drawn straight: f0, f1, u0, u1. The retainer turns about its own middle.
STRIPS = {"tube_s": (-43.0, -19.88, 17.4, 20.0), "tube_s_half": (-43.0, -19.88, 17.65, 20.55), "cheek": (-52.0, -35.85, 18.05, 20.2), "cheek_half": (-52.0, -35.85, 19.45, 20.72),
          "retainer": (-18.55, -13.1, 19.15, 21.74), "retainer_half": (-18.55, -13.1, 19.15, 21.74), "retainer_open": (-18.55, -13.1, 19.15, 21.74)}


def rear(state=""):
    # closed, the trigger and its guard are pictures of their own; swung, they turn with the rest. Half open, the strap that closes
    # under the cylinder stands in front of it and reads as a stray flute: left out. From below the cheek piece is hidden.
    skip = {"": ("trigger", "guard"), "_half": ("strap",), "_open": ("cheek",)}[state]
    out = [box(*STRIPS[n + state], tone) if n + state in STRIPS else shape(n + state, tone) for n, tone in REAR if n not in skip]
    if not state:
        out.insert(0, box(-23.2, -15.9, 12.0, 12.9, F[3]))      # closes the notches in the housing's lower edge
        out.insert(0, box(-16.8, -16.2, 8.45, 12.2, F[2]))      # and the slit between the guard and the strap
        out.insert(0, shape("adapter", F[1], None, 4))          # and the one between the guard and the grip
    return out


PARTS = {
    "frame": [shape("cap", M[1]), box(-18.98, -18.3, 18.9, 21.74, M[1]), shape("hook", M[4], None, 3), shape("barrel", M[2]), shape("frame", F[2]), box(-.05, .95, 17.7, 20.6, F[3]), dot(-1.32, 20.1, .5, F[0]), shape("tube", F[1]), shape("tube_rail", M[1]), *rail_edge(-12.35, -3.9, -10.82, 6, 22.68, 22.38, 21.7), box(-12.35, -11.36, 22.38, 22.68, M[4]), box(-4.88, -3.9, 22.38, 22.68, M[4]), shape("latch", M[2]),
              box(7.9, 17.0, 13.6, 14.6, M[0]), shape("low", M[3]), face("low", 0, 14.86, M[2]), face("low", 0, 14.0, M[1]), *rail_edge(7.72, 17.13, 7.72, 10, 12.43, 12.73, 13.2, M[0]),
              # darker the further a face lies from the viewer: 3.1 cm out at the side rail, the 45 degree slope runs in to 1.4 cm at the top rail
              box(3.0, 16.4, 16.5, 18.2, M[1]), shape("shroud", F[4]), face("shroud", 17.8, 99, F[3]), face("shroud", 18.32, 99, F[2]), face("shroud", 18.84, 99, F[1]), face("shroud", 0, 15.43, F[3]),
              *rail_edge(2.75, 15.15, 2.75, 13, 20.15, 19.85, 19.35), *rail_face(3.75, 16.13, 3.75, 13, 15.3, 17.35), box(8.8, 12.4, 11.5, 12.5, M[0]), shape("fgrip", F[2]),
              box(8.95, 11.95, 9.75, 10.05, F[0]), box(8.95, 11.95, 8.05, 8.35, F[0]), box(8.95, 11.95, 6.35, 6.65, F[0])],
    "cylinder_turn": cylinder("b", .05),
    "cylinder": cylinder("a"),
    "sight": [shape("eyepiece", M[1]), shape("sight_foot", M[1]), shape("sight", M[2]), shape("mount", M[3]), *rail_face(-13.2, -2.1, -13.335, 12, 26.74, 28.56),
              box(-13.2, -2.1, 29.75, 30.16, M[1]), teeth(-13.335, 12, 30.15, 30.45, M[4], -13.2, -2.1), shape("sight_lever", M[1]),
              shape("mount_clamp", M[1])],
    "trigger": [shape("trigger", M[4])],
    "rear": rear(),
    "guard": [shape("guard", M[2], None, 3)],
    "rear_half": rear("_half"),
    "rear_open": rear("_open"),
}
DEFAULT = ["trigger", "frame", "cylinder_turn", "cylinder", "sight", "guard", "rear"]        # bottom first (build_defs.py LAYER)
NOTES = {
    "cylinder": "flat tones; hollows placed from the depth of the model's side", "cylinder_turn": "the same, 30 degrees round",
    "rear": "stock slid out by 9.1 cm", "rear_half": "model's rear part turned 45 degrees about the top tube",
    "rear_open": "model's rear part turned 90 degrees about the top tube",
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


TRIGGER_PIN = (-19.5, 13.2)


def write_dimensions(path):
    dims = {
        "family": "M32", "variant": "M32A1", "canvas_px": list(CANVAS),
        "reference": {"overall_length": {"cm": round(MUZZLE - BUTT, 1)},
                      "source": "3D model of the M32A1 at its own scale (62.4 cm with the stock in, 8-inch barrel); published 64.8 cm in, 73.9 cm out with the issue stock (weaponsystems.net)"},
        "datums": {"BUTT_X": round(X(BUTT), 1), "CHAMBER_X": round(X(-15.0), 1), "MUZZLE_X": round(X(MUZZLE), 1), "BORE_Y": BORE_Y},
        "assemblies": {"default": ["g_m32_" + n for n in DEFAULT], "note": "drawing order of build_defs.py LAYER, bottom first"},
        "parts": {"g_m32_" + n: {"method": "W", "notes": NOTES.get(n, "outline measured on the M32A1 model")} for n in PARTS},
        "dims": {},
        "poses": [{"name": "trigger_pulled", "rotate": {"g_m32_trigger": [-12, round(X(TRIGGER_PIN[0]), 1), round(Y(TRIGGER_PIN[1]), 1)]}}],
        "cylinders": [{"part": "g_m32_cylinder", "x": [round(X(-14)), round(X(-4.2))]}],
    }
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        f.write(json.dumps(dims, indent=2, ensure_ascii=False) + "\n")


if __name__ == "__main__":
    write_svg(os.path.join(HERE, "m32.svg"))
    write_dimensions(os.path.join(HERE, "dimensions.json"))
    with open(os.path.join(HERE, "palette.json"), "w", encoding="utf-8", newline="\n") as f:
        json.dump({"colors": [{"name": n + "_%d" % i, "hex": h} for n, r in (("metal", M), ("fde", F), ("polymer", B)) for i, h in enumerate(r)]}, f, indent=2)
        f.write("\n")
