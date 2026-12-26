"""The M157 fire control sight, from the drawing in m157_drawing.svg (the vector layer of a Krita file, in points).

The drawing's faces keep their outlines. Here it is brought to the guns' scale (10.5 inches long) and seated on the rail, its greys
become the M7's tans, darker the further in a face lies. The ribs of the power ring, the notches of the turret, the mount's pockets
and bolts and the switch at the front are added.
"""
import math
import os
import re

from gltf_parts import blend
from extra_parts import dot, path

HERE = os.path.dirname(os.path.abspath(__file__))
LEFT, RIGHT = 36.6, 360.9                     # the ends of the tube, in points
SCALE = 10.5 * 2.54 * 24.0459 / (RIGHT - LEFT)
REAR_BOLT, BOLT_Y = 129.5, 233.4
BOLT_X = 1070 - 9 * 24.05                    # the rear bolt lies in a rail slot; the front one eight slots ahead
RAIL_SLOT = 134                              # half way down the teeth: the bolts pass through the slots
BODY = ["#473a2a", "#6b5b42", "#87755a", "#9f8c6c", "#b8a581"]      # sand of the housing, a little greener than the rifle
TAN = ["#4a3527", "#7c5a42", "#90694c", "#a87d5a", "#ba906c"]       # the copper of the rifle's grip: focus ring and mount
STEEL = ["#17191c", "#26292c", "#33363b", "#3f4348", "#4d5157"]
FACES = [  # drawing order: shape of the drawing, ramp, tone
    ("0", BODY, .30), ("1", BODY, .80), ("2", BODY, .38), ("3", BODY, .22), ("4", BODY, .30), ("5", TAN, .68), ("6", BODY, .50),
    ("7", BODY, .66), ("8", BODY, .56), ("9", BODY, .52), ("10", BODY, .34), ("11", BODY, .78), ("12", BODY, .64), ("01", BODY, .46),
    ("02", BODY, .62), ("04", BODY, .44), ("17", BODY, .34), ("20", BODY, .66), ("21", BODY, .84), ("22", BODY, .62), ("23", BODY, .44),
    ("24", BODY, .24), ("25", BODY, .46)]


def x_px(x):
    return BOLT_X + (x - REAR_BOLT) * SCALE


def y_px(y):
    return RAIL_SLOT + (y - BOLT_Y) * SCALE


def shapes(down):
    """The sight's faces on the AR-15 canvas, ``down`` px lower."""
    with open(os.path.join(HERE, "m157_drawing.svg"), encoding="utf-8") as f:
        text = f.read()

    def place(d, dx=0.0, dy=0.0):
        n = iter(re.findall(r"[A-Z]|-?[\d.]+(?:e-?\d+)?", d))
        out = []
        for t in n:
            out.append(t if t.isalpha() else "%.2f,%.2f" % (x_px(float(t) + dx), y_px(float(next(n)) + dy) + down))
        return " ".join(out)

    drawn = {}
    for tag in re.findall(r"<path [^>]*>", text):
        move = re.search(r'translate\(([-\d.e]+), ([-\d.e]+)\)', tag)
        drawn[re.search(r'id="shape(\w+)"', tag)[1]] = place(re.search(r' d="([^"]*)"', tag)[1], *(map(float, move.groups()) if move else ()))
    circle = lambda ramp, tone, x, y, r: dot(blend(ramp, tone), x_px(x), y_px(y) + down, r * SCALE)
    face = lambda ramp, tone, d: path(place(d), blend(ramp, tone))
    out = [face(STEEL, .5, "M 350 213 L 358.8 213 L 358.8 225.6 L 350 225.6 Z")]                       # switch socket
    out += [path(drawn[n], blend(ramp, tone)) for n, ramp, tone in FACES]
    out += [circle(BODY, .62, 154.4, 158.1, 5.4), circle(BODY, .95, 154.4, 158.1, 3.2)]                 # cap of the laser's adjuster
    line = lambda ramp, tone, x0, y0, x1, y1: face(ramp, tone, "M %g %g L %g %g L %g %g L %g %g Z" % (x0, y0, x1, y0, x1, y1, x0, y1))
    out += [line(BODY, .30, 106, y, 125, y + 1.8) for y in range(171, 210, 6)]                          # grip of the power ring
    cx, cy = 253.845, 191.205
    out += [circle(BODY, .98, cx, cy, 16.92), circle(BODY, .40, cx, cy, 10.2)]
    for k in range(8):                                                                                  # notches of the turret
        a = math.radians(45 * k)
        ends = [(cx + r * math.cos(a) - s * math.sin(a), cy + r * math.sin(a) + s * math.cos(a)) for r, s in ((8, -1.5), (13, -1.5), (13, 1.5), (8, 1.5))]
        out.append(face(BODY, .40, "M " + " L ".join("%.3f %.3f" % e for e in ends) + " Z"))
    out += [circle(BODY, .98, cx, cy, 7.6), line(BODY, .30, cx - 4.6, cy - .8, cx + 4.6, cy + .8)]
    out += [face(TAN, .78, "M 122.13 224.235 L 111.96 232.605 L 111.69 239.175 L 119.07 246.78 L 157.545 246.825 L 166.95 236.925 "
                           "L 197.955 236.925 L 207.81 246.712 L 242.257 246.746 L 263.722 229.432 L 260.955 224.741 Z"),
            face(TAN, .22, "M 134 228.4 L 223.7 228.4 L 223.7 243.4 L 211 243.4 L 200.6 233.4 L 164.4 233.4 L 154.6 243.4 L 140 243.4 L 134 237.6 Z"),
            face(TAN, .22, "M 230.6 228.4 L 256.6 228.4 L 256.6 231.6 L 241.6 243.4 L 230.6 243.4 Z")]
    front = REAR_BOLT + 8 * 24.05 / SCALE
    for x in (REAR_BOLT, front):                                                                        # clamp bolts
        out += [face(STEEL, .45, "M %g 226.2 L %g 226.2 L %g 233.4 L %g 240.6 L %g 240.6 L %g 233.4 Z" % (x - 4.2, x + 4.2, x + 8.4, x + 4.2, x - 4.2, x - 8.4)),
                circle(STEEL, .95, x, BOLT_Y, 4.2)]
    return out
