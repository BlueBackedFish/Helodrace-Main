"""Draw the M700's replacement parts. Those that a model shows are traced from it, faces and all (gltf_map.json,
traced.json; see gltf_parts.py), and nothing is added to them here; only the rest is drawn by hand.

Usage:
    python3 -P ArtSource/M700Vector/extra_art.py
"""
import json
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "LegacyGraph"))
from extra_parts import POLYMER, STEEL, box, export, poly, recolor  # noqa: E402

OLIVE, OLIVE_DARK = "#5a5d43", "#454733"                    # painted fiberglass


def ai_magazine(bottom):
    """Accuracy International's magazine: a box of folded sheet steel with a long bead pressed into each side and a flat floorplate."""
    rear, front = bottom + 3, bottom - 5
    return [poly(STEEL[2], [(1040, 290), (1246, 290), (1246, front - 8), (1040, rear - 8)]),
            box(STEEL[1], 1040, 290, 1050, rear - 8), box(STEEL[1], 1228, 290, 1246, front - 8),
            box(STEEL[1], 1180, 290, 1204, bottom - 32, 11), box(STEEL[3], 1187, 290, 1197, bottom - 39, 5),
            poly(STEEL[1], [(1034, rear - 15), (1253, front - 14), (1253, front - 3), (1249, front), (1038, rear), (1034, rear - 4)]),
            box(STEEL[0], 1062, bottom - 30, 1078, bottom - 22, 3)]


PARTS = {
    "brake": [poly(STEEL[2], "2497,221 2512,215 2616,215 2622,221 2622,277 2616,283 2512,283 2497,277"),
              *(box(STEEL[0], x, 225, x + 15, 273, 4) for x in (2530, 2560, 2590)), box(STEEL[1], 2497, 221, 2512, 277)],
    # Steel well around the box magazine and the lever that lets it go.
    "magazine_well": [box(STEEL[1], 1022, 330, 1264, 386, 3), box(STEEL[2], 1022, 330, 1264, 340), poly(STEEL[3], "1004,376 1022,372 1022,402 1010,410 1002,400")],
    "magazine_ai_5": ai_magazine(446),
    "magazine_ai_10": ai_magazine(566),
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
