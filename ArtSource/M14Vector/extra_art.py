"""Draw the M14 parts of the civilian and special models: 16-inch barrel and gas system, scope rail, synthetic stock.

Usage:
    python3 -P ArtSource/M14Vector/extra_art.py
"""
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "LegacyGraph"))
from extra_parts import POLYMER, STEEL, box, dot, export, poly, rail, recolor  # noqa: E402

DARK, METAL, EDGE = "#2d2f31", "#36383b", "#3f4145"

PARTS = {
    # The 22-inch barrel's own profile, cut at 16.25 in; the brake covers the muzzle.
    "barrel_16": [poly(DARK, "1259,156 1323,156 1323,152 1403,152 1408,158 1487,158 1487,161 1968,161 1968,163 2251,163 "
                             "2251,202 1968,202 1968,205 1487,205 1487,208 1408,208 1403,213 1323,213 1323,210 1259,210"),
                  box(METAL, 1323, 152, 1403, 213)],
    # Gas cylinder as on the long rifle; the lock ring ahead of it is also the brake and carries the front sight.
    "gas_system_16": [box(METAL, 1987, 215, 2256, 253), box(METAL, 2106, 158, 2130, 257), box(METAL, 2194, 157, 2247, 256),
                      poly(DARK, "2256,220 2293,223 2305,226 2305,243 2293,246 2256,249"),
                      box(METAL, 2247, 156, 2395, 209, 4), box(EDGE, 2247, 156, 2264, 209),
                      *(box(STEEL[0], x, 170, x + 14, 195, 5) for x in (2282, 2310, 2338, 2366)),
                      poly(DARK, "2276,157 2282,140 2322,140 2328,157"), poly(EDGE, "2284,141 2284,112 2292,108 2292,141"),
                      poly(EDGE, "2314,141 2314,108 2322,112 2322,141"), poly(METAL, "2300,141 2300,116 2306,116 2306,141")],
    # A rail over the receiver, bolted to the clip guide and to the groove in the receiver wall.
    "scope_mount": [poly(STEEL[1], "1010,108 1122,108 1112,132 1098,176 1034,176 1020,132"), dot(STEEL[4], 1066, 156, 11), dot(STEEL[1], 1066, 156, 4),
                    *rail(985.6, 14, 86, 109, STEEL[4], STEEL[2])],
}

if __name__ == "__main__":
    export("M14", PARTS)
    wood = {"#6a4430": POLYMER[2], "#8d5843": POLYMER[4], "#2d2f31": "#2d2f31", "#3b3d40": "#3b3d40"}
    recolor("M14", "stock_wood", "stock_synthetic", wood)
    recolor("M14", "handguard", "handguard_synthetic", {"#753a23": POLYMER[3], "#5e3221": POLYMER[1], "#6a3622": POLYMER[2]})
