"""Draw the M1911 replacement parts: target slide sights, beavertail, ring hammer, grips, trigger, magazine and compensator.

The M45A1's frame, slide and sights, the 11-round magazine and the Pachmayr grips are traced from another model
(gltf_map.json, traced.json; see LegacyGraph/gltf_parts.py).

Usage:
    python3 -P ArtSource/M1911Vector/extra_art.py
"""
import json
import os
import re
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "LegacyGraph"))
from extra_parts import POLYMER, STEEL, box, dot, export, path, poly, recolor  # noqa: E402

BLUE = ["#1a1c1f", "#2a2d32", "#34373d", "#3e4249", "#4b5057"]
SILVER = "#767c84"

PARTS = {
    # Laid over the standard slide: adjustable rear sight, ramp front sight and a second set of grasping grooves.
    "slide_target": [poly(BLUE[0], "172,58 172,46 180,39 205,39 209,46 222,50 222,58"), dot(BLUE[4], 190, 49, 3.5),
                     poly(BLUE[0], "604,57 622,42 632,42 634,57"),
                     *(box(BLUE[1], x, 68, x + 3.4, 103) for x in range(570, 624, 6))],
    # The tail sweeps up behind the web of the hand, so the hammer cannot pinch it.
    "beavertail": [path("M160,138 C140,139 120,132 105,122 C96,116 82,117 83,126 C86,142 98,158 114,166 C128,171 142,172 152,182 L172,182 L172,138 Z", BLUE[1])],
    # The longer barrel's thread, bare unless something is screwed onto it.
    "barrel_thread": [box(BLUE[1], 646, 68, 676, 100), *(box(BLUE[0], x, 68, x + 2, 100) for x in range(650, 676, 5))],
    # Hammer with a ring instead of the spur, clear of the longer grip safety.
    "hammer_ring": [path("M156,73 L172,68 L178,75 L188,116 L196,126 L195,140 L186,148 L179,155 L170,154 L157,139 Z", BLUE[1]),
                    path("M160,83 a17,17 0 1 0 -34,0 a17,17 0 1 0 34,0 Z M150,83 a7,7 0 1 1 -14,0 a7,7 0 1 1 14,0 Z", BLUE[1])],
    "magazine_pad": [poly(POLYMER[1], "139,368 238,381 235,399 134,386")],
    "compensator": [poly(BLUE[3], "644,53 706,53 712,59 712,141 706,147 644,147"), box(BLUE[2], 644, 118, 712, 147, 4),
                    box(BLUE[0], 660, 53, 670, 76), box(BLUE[0], 682, 53, 692, 76)],
}

if __name__ == "__main__":
    with open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "traced.json"), encoding="utf-8") as f:
        PARTS.update(json.load(f))
    # The long magazine's witness holes go through its wall, so that the rounds behind it show.
    wall, *marks = PARTS["magazine_11"]
    holes = "".join(re.search(r' d="([^"]+)"', m)[1] for m in marks if " A" in m)
    PARTS["magazine_11"] = [wall.replace('"/>', holes + '"/>'), *(m for m in marks if " A" not in m)]
    # Screws and the brass medallion on the rubber: too small and too even for the trace.
    PARTS["grips_pachmayr"] += [dot(BLUE[4], 238.5, 162, 7), dot(BLUE[4], 169, 346.5, 7), dot("#9c8350", 216, 234, 12)]
    export("M1911", PARTS, (748, 540))
    screws = {"#4b5057": "#4b5057"}
    recolor("M1911", "grips", "grips_rubber", {"#845440": POLYMER[1], **screws})
    recolor("M1911", "grips", "grips_g10", {"#845440": "#5b5f50", **screws})
    recolor("M1911", "trigger", "trigger_match", {"#3e4249": SILVER})
