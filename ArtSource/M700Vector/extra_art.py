"""Draw the M700's replacement parts. Most are traced from models (gltf_map.json, traced.json; see gltf_parts.py), the rest by hand.

Usage:
    python3 -P ArtSource/M700Vector/extra_art.py
"""
import json
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "LegacyGraph"))
from extra_parts import POLYMER, STEEL, box, export, poly, recolor  # noqa: E402

OLIVE, OLIVE_DARK = "#5a5d43", "#454733"                    # painted fiberglass

def box_magazine(bottom):
    """Straight steel box; only what hangs below the magazine well is seen."""
    return [poly(STEEL[2], [(1040, 290), (1246, 290), (1246, bottom - 10), (1240, bottom), (1046, bottom), (1040, bottom - 10)]),
            box(STEEL[1], 1040, bottom - 14, 1246, bottom, 3), box(STEEL[1], 1218, 290, 1224, bottom - 14)]


PARTS = {
    "brake": [poly(STEEL[2], "2497,221 2512,215 2616,215 2622,221 2622,277 2616,283 2512,283 2497,277"),
              *(box(STEEL[0], x, 225, x + 15, 273, 4) for x in (2530, 2560, 2590)), box(STEEL[1], 2497, 221, 2512, 277)],
    # Steel well around the box magazine and the lever that lets it go.
    "magazine_well": [box(STEEL[1], 1022, 330, 1264, 386, 3), box(STEEL[2], 1022, 330, 1264, 340), poly(STEEL[3], "1004,376 1022,372 1022,402 1010,410 1002,400")],
    "magazine_box_5": box_magazine(442),
    "bolt_knob": [poly(STEEL[2], "914,296 940,296 948,310 950,352 940,372 914,372 904,352 906,310"), box(STEEL[1], 906, 322, 949, 328),
                  box(STEEL[1], 905, 336, 950, 342), box(STEEL[1], 906, 350, 949, 356)],
    "bolt_knob_lifted": [poly(STEEL[2], "922,82 948,82 958,102 956,144 948,158 922,158 914,144 912,102"), box(STEEL[1], 913, 98, 957, 104),
                         box(STEEL[1], 913, 112, 957, 118), box(STEEL[1], 914, 126, 956, 132)],
}

if __name__ == "__main__":
    with open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "traced.json"), encoding="utf-8") as f:
        traced = json.load(f)
    # The thread protector stays on the short barrel until a muzzle device covers it.
    traced["barrel_20"] += traced.pop("thread_protector")
    export("M700", {**PARTS, **traced})
    wood = {"#683f2e": OLIVE_DARK, "#925e48": OLIVE, "#3c3e41": POLYMER[2], "#313335": POLYMER[1]}
    recolor("M700", "stock", "stock_fiberglass", wood)
    recolor("M700", "stock_far", "stock_fiberglass_far", {"#683f2e": "#3b3d2b", "#764a37": OLIVE_DARK, "#5c3a29": "#30321f", "#845440": "#4f523b"})
    recolor("M700", "trigger", "trigger_adjustable", {"#27282a": "#6b7077"})
