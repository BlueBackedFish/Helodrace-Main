"""What the World of Guns model leaves out of ArtSource/HiPowerVector/hipower.svg. Safe to run again.

Run after the trace (wog_auto.py dims and derive, wog_trace.py; map in wog_map.json). Canvas px, 24.04592 px/cm.
* the grasping grooves at the rear of the slide, which the model keeps in its normal map only;
* the front of the slide below the frame line in the tone of the slide, so that it parts from the frame's dust cover;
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
SLIDE, GROOVE = "#3e4249", "#2a2d32"
GROOVES = dict(first=163, count=11, pitch=5.5, width=2.6, top=113, bottom=157)
LUG = (467, 160, 577, 183)


def rect(name, x0, y0, x1, y1, tone):
    return '<path id="hipower_%s" d="M%g,%g H%g V%g H%g Z" style="fill:%s;stroke:none" />' % (name, x0, y0, x1, y1, x0, tone)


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
    shapes = [rect("slide__lug", *LUG, SLIDE)]
    g = GROOVES
    for i in range(g["count"]):
        x = g["first"] + i * g["pitch"]
        shapes.append(rect("slide__groove_%d" % i, x, g["top"], x + g["width"], g["bottom"], GROOVE))
    block = '\n      <g id="hipower_slide__drawn" inkscape:label="drawn">\n        ' + "\n        ".join(shapes) + "\n      </g>"
    head, tail = text.split('<g id="g_hipower_slide" ', 1)
    end = re.search(r"\n    </g>", tail).start()  # last child: drawn over the traced shapes
    with open(SVG, "w", encoding="utf-8", newline="\n") as f:
        f.write(head + '<g id="g_hipower_slide" ' + tail[:end] + block + tail[end:])


if __name__ == "__main__":
    main()
