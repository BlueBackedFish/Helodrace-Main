"""What the World of Guns model leaves out of ArtSource/HiPowerVector/hipower.svg. Safe to run again.

Run after the trace (wog_auto.py dims and derive, wog_trace.py; map in wog_map.json). Canvas px, 24.04592 px/cm.
* the grasping grooves of the slide, too shallow (0.8 mm) for a depth step of the trace: every other one of the model's
  nineteen slanted cuts (all of them blur into a check pattern at the game's 0.4 scale), under the extractor and drawn on
  up to the top bevel, half a centimetre higher than the model's;
* the front of the slide, which the model sets back twice: 1.06 cm from the centre line at the rear, 0.89 above and 0.62
  below. One tone darker for each, the bevels along its top and bottom edges one more;
* the rounds go: the game draws the chambered round and those in the magazine itself.

    python -I ArtSource/HiPowerVector/shade_parts.py
"""
import json
import os
import re

HERE = os.path.dirname(os.path.abspath(__file__))
SVG = os.path.join(HERE, "hipower.svg")
DIMENSIONS = os.path.join(HERE, "dimensions.json")
UNUSED = ("g_hipower_chamber_round", "g_hipower_magazine_rounds", "g_hipower_barrel_inner")
# Open air on the gun too: the notch between the hammer spur and the slide, and the tip of the trigger over its guard.
OPEN = [["g_hipower_hammer", "g_hipower_slide"], ["g_hipower_hammer", "g_hipower_slide_inner"],
        ["g_hipower_trigger", "g_hipower_receiver"], ["g_hipower_trigger", "g_hipower_receiver_inner"]]
GROOVE, FRONT, LOWER, EDGE = "#2a2d32", "#34373d", "#2a2d32", "#212428"
# Deep side of the first groove at the slide's lower edge, x step to the next, lean (px right per px up), width, y range.
GROOVES = dict(first=189.2, count=10, pitch=8.3, lean=0.2235, width=3.4, top=113, bottom=161)
STEP = 475  # where the front is set back
TOP = [(475, 111.6), (576, 113.9)]  # the slide's upper edge


def shape(name, d, tone):
    return '<path id="hipower_slide__%s" d="%s" style="fill:%s;stroke:none" />' % (name, d, tone)


def drawn():
    (x0, y0), (x1, y1) = TOP
    shapes = [
        shape("front", "M%g,120 H%g V154 H484 Q475.5,154.5 474,163.2 H%g Z" % (STEP, x1, STEP - 1), FRONT),
        shape("front_bevel", "M%g,%g L%g,%g V120 H%g Z" % (x0, y0, x1, y1, x0), LOWER),
        shape("nose", "M576,117.5 H578.7 V156.5 H576 Z", LOWER),
        shape("front_lower", "M466.5,163.2 H474 Q475.5,154.5 484,154 H576 V187.5 H466.5 Z", LOWER),
        shape("front_lower_edge", "M466.5,187.5 H576 V191 H466.5 Z", EDGE),
    ]
    g = GROOVES
    lean = lambda y: (g["bottom"] - y) * g["lean"]
    for i in range(g["count"]):
        x = g["first"] + i * g["pitch"]
        shapes.append(shape("groove_%d" % i, "M%.2f,%g h%g L%.2f,%g h%g Z" % (
            x, g["bottom"], g["width"], x + g["width"] + lean(g["top"]), g["top"], -g["width"]), GROOVE))
    shapes.append('<circle id="hipower_slide__pin_hole" cx="237.7" cy="145.1" r="2.9" style="fill:%s;stroke:none" />' % EDGE)
    return shapes


def main():
    with open(SVG, encoding="utf-8") as f:
        text = f.read()
    text = re.sub(r'\s*<g id="hipower_slide__drawn".*?</g>', "", text, flags=re.S)
    for name in UNUSED:
        text = re.sub(r'\n    <g id="%s" (?:[^>]*/>|[^>]*[^/]>.*?\n    </g>)' % name, "", text, flags=re.S)
    with open(DIMENSIONS, encoding="utf-8") as f:
        dims = json.load(f)
    dims["parts"] = {k: v for k, v in dims["parts"].items() if k not in UNUSED}
    dims["assemblies"]["default"] = [k for k in dims["assemblies"]["default"] if k not in UNUSED]
    dims["allowGaps"] = OPEN
    with open(DIMENSIONS, "w", encoding="utf-8", newline="\n") as f:
        f.write(json.dumps(dims, indent=2, ensure_ascii=False) + "\n")
    shapes = drawn()
    block = '\n      <g id="hipower_slide__drawn" inkscape:label="drawn">\n        ' + "\n        ".join(shapes) + "\n      </g>"
    head, tail = text.split('\n      <g id="hipower_slide__extractor" ', 1)  # drawn over the slide, under the extractor
    with open(SVG, "w", encoding="utf-8", newline="\n") as f:
        f.write(head + block + '\n      <g id="hipower_slide__extractor" ' + tail)


if __name__ == "__main__":
    main()
