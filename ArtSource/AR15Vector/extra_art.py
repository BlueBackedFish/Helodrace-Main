"""Draw the AR-15 accessories that were traced from other models (gltf_map.json, traced.json; see LegacyGraph/gltf_parts.py)
and the M157 sight (m157.py).

They stand ``DOWN`` px lower here than on the rifle's canvas, so that tall sights and scopes fit above it; build_defs.py moves them back.

Usage:
    python3 -P ArtSource/AR15Vector/extra_art.py
"""
import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path[:0] = [os.path.join(HERE, "..", "LegacyGraph"), HERE]
from extra_parts import export  # noqa: E402
import m157  # noqa: E402

DOWN = 300

if __name__ == "__main__":
    with open(os.path.join(HERE, "traced.json"), encoding="utf-8") as f:
        export("AR15", {**json.load(f), "OpticM157": m157.shapes(DOWN)})
