"""Draw the M1014 parts of the civilian model and the common upgrades.

Usage:
    python3 -P ArtSource/M1014Vector/extra_art.py
"""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "LegacyGraph"))
from extra_parts import POLYMER, STEEL, box, dot, export, poly, rail  # noqa: E402

GUARD, GUARD_DARK, GUARD_LIGHT = "#383d44", "#282c32", "#4c525b"

PARTS = {
    # The civilian tube is as long as the military one; two rings pressed into it stop the follower at the fifth shell.
    "magazine_5": [box(STEEL[2], 1446, 435, 1452, 472), box(STEEL[2], 1450, 424, 2471, 483), box(STEEL[2], 1478, 421, 1508, 486),
                   *(box(STEEL[0], x, 424, x + 9, 483) for x in (2070, 2092)),
                   poly(STEEL[3], "2471,420 2518,420 2532,435 2532,474 2518,487 2471,487")],
    # Fixed buttstock around the recoil tube; the pistol grip is drawn over it.
    "stock_fixed": [poly(POLYMER[3], "1000,398 905,412 700,452 640,458 236,462 236,742 300,730 420,640 560,596 720,560 860,528 1000,500"),
                    poly(POLYMER[2], "236,600 420,560 640,528 1000,470 1000,500 860,528 720,560 560,596 420,640 300,730 236,742"),
                    poly(POLYMER[0], "209,464 236,460 236,744 216,750"), dot(STEEL[4], 330, 672, 9)],
    # Aluminum handguard with slots along the side and a rail below for a light or a grip.
    "handguard_rail": [poly(GUARD, "1471,389 1478,386 1929,386 1929,497 1478,500 1471,497"), box(GUARD_DARK, 1471, 474, 1929, 498),
                       *(box(GUARD_DARK, x, 422, x + 62, 440, 8) for x in range(1500, 1880, 86)),
                       *rail(1530, 15, 524, 496, GUARD_LIGHT, GUARD, down=True)],
    "bolt_handle_large": [box(STEEL[2], 1366, 384, 1408, 410, 12), box(STEEL[5], 1370, 386, 1404, 406, 10)],
    # Screwed onto the threaded muzzle; the teeth bite into a door and the ports let the gas out.
    "choke_breaching": [box(STEEL[2], 2522, 357, 2546, 415), box(STEEL[3], 2546, 352, 2616, 420),
                        *(poly(STEEL[3], [(2616, y), (2630, y + 5), (2630, y + 9), (2616, y + 14)]) for y in range(352, 412, 18)),
                        *(dot(STEEL[0], x, y, 6) for x, y in ((2562, 372), (2562, 400), (2581, 386), (2600, 372), (2600, 400)))],
}

if __name__ == "__main__":
    export("M1014", PARTS)
