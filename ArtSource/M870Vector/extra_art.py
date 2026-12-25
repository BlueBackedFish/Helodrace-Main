"""Draw the M870 parts the model lacks. The aftermarket ones are traced from other models, faces and all (gltf_map.json,
traced.json; see gltf_parts.py); the heat shield, rail clamp, shell sleeve and pistol-grip stock are drawn here.

Usage:
    python3 -P ArtSource/M870Vector/extra_art.py
"""
import json
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "LegacyGraph"))
from extra_parts import POLYMER, STEEL, box, export, poly, rail_plate, shell_cuff  # noqa: E402

# Barrel extension seen through the ejection port, as on the factory barrel.
BREECH = box(STEEL[1], 1357.4, 118.4, 1475.4, 183.6)
SHIFT = 400          # the long barrel and tube are traced this far back to stay on the canvas; build_defs.py moves them forward
PARTS = {
    "heat_shield": [box(STEEL[1], 1500, 110, 2190, 156, 6), *(box(STEEL[4], x, 118, x + 34, 128, 5) for x in range(1520, 2160, 58)),
                    *(box(STEEL[4], x, 138, x + 34, 148, 5) for x in range(1549, 2150, 58)), box(STEEL[2], 1600, 108, 1618, 190), box(STEEL[2], 2080, 108, 2098, 190)],
    "rail_clamp": [box(STEEL[1], 2338, 112, 2362, 190, 4), box(STEEL[1], 2452, 112, 2476, 190, 4), *rail_plate(2330, 151, 6, STEEL[2], STEEL[4])],
    "shell_cuff": shell_cuff("330,257 560,232 560,432 330,521", 341, 318),
    "stock_pistol_grip": [
        poly(POLYMER[2], "1002,158 1004,262 962,262 934,300 950,330 936,420 906,516 816,500 842,400 850,330 832,304 700,322 560,356 340,470 222,522 120,522 120,290 "
                         "330,262 640,240 860,190 955,153"),
        poly(POLYMER[1], "850,330 832,304 700,322 560,356 340,470 222,522 120,522 120,470 330,400 560,310 720,284 850,276 934,300 950,330 936,420 906,516 860,508 890,410 896,340"),
        poly(POLYMER[0], "101,292 120,290 120,524 104,522")],
}

if __name__ == "__main__":
    with open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "traced.json"), encoding="utf-8") as f:
        traced = json.load(f)
    traced["barrel_rifle_sights"].append(BREECH)
    traced["barrel_vent_rib"].append(box(STEEL[1], 1357.4 - SHIFT, 118.4, 1475.4 - SHIFT, 183.6))
    export("M870", {**PARTS, **traced})
