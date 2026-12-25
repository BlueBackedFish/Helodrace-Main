"""Draw the M870 parts the model lacks: field barrel, heat shield, rail clamp, shell sleeve and pistol-grip stock.

Usage:
    python3 -P ArtSource/M870Vector/extra_art.py
"""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "LegacyGraph"))
from extra_parts import POLYMER, STEEL, box, export, poly, rail_plate, rib, shell_cuff  # noqa: E402

BARREL = "#3c3e41"
PARTS = {
    "barrel_rib": rib(1480, 2640, 104, 119, STEEL[2]),
    # The front of the 26-inch barrel, drawn 400 px too far back to stay on the canvas; build_defs.py moves it forward.
    "barrel_field_tip": [box(BARREL, 2200, 119, 2613.4, 183), *rib(2232, 2612, 104, 119, STEEL[2]), box("#c9c3b0", 2598, 98, 2606, 105, 2)],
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
    export("M870", PARTS)
