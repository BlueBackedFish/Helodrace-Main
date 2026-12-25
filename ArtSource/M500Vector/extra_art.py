"""Draw the M500 parts the model lacks: field barrel, heat shield, rail clamp and shell sleeve.

Usage:
    python3 -P ArtSource/M500Vector/extra_art.py
"""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "LegacyGraph"))
from extra_parts import STEEL, box, export, rail_plate, rib, shell_cuff  # noqa: E402

BARREL = "#27282a"
PARTS = {
    "barrel_rib": rib(1300, 2380, 325, 341, STEEL[2]),
    # The front of the 26-inch barrel, drawn 380 px too far back to stay on the canvas; build_defs.py moves it forward.
    "barrel_field_tip": [box(BARREL, 1980, 341, 2384.8, 399), *rib(1944, 2384, 325, 341, STEEL[2]), box("#c9c3b0", 2370, 319, 2378, 326, 2)],
    "heat_shield": [box(STEEL[2], 1240, 326, 1960, 372, 6), *(box(STEEL[0], x, 334, x + 34, 344, 5) for x in range(1260, 1930, 58)),
                    *(box(STEEL[0], x, 354, x + 34, 364, 5) for x in range(1289, 1920, 58)), box(STEEL[3], 1300, 324, 1318, 400), box(STEEL[3], 1870, 324, 1888, 400)],
    "rail_clamp": [box(STEEL[2], 2058, 334, 2082, 406, 4), box(STEEL[2], 2172, 334, 2196, 406, 4), *rail_plate(2050, 370, 6, STEEL[3], STEEL[5])],
    "shell_cuff": shell_cuff("226,460 446,441 446,594 226,683", 236, 492),
}

if __name__ == "__main__":
    export("M500", PARTS)
