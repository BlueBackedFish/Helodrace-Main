"""Trace the parts of a textured glTF gun into flat SVG shapes for a family's extra_art.py.

For guns whose parts come from a second model than the family's own (the M700's aftermarket parts): the side view of each listed
object is cut into depth steps, near faces light and far faces dark, and traced like wog_trace.py does. That suits flat
plates and pressed ribs; on round and sloped bodies the steps look like stairs, so those are traced as one outline ("flat") and
extra_art.py draws their seams, grooves and panels on it. The result goes to
``ArtSource/<Family>Vector/traced.json``, which extra_art.py draws; the models themselves stay outside the repository.

``ArtSource/<Family>Vector/gltf_map.json``:
  "canvas": {"bore_y_cm", "bore_y", "x0", "warp": [[model cm, shift px], ...]}   model forward cm * 24.0459 + x0 + shift
  "parts": {name: {"file": "build1", "objects": ["regex", ...], "ramp": [far color, ..., near color],
                   "range_cm": [far, near] (depth from the middle of the gun), "flat": step, "clip_cm": [rear, front], "warp": [...] in place of the canvas's,
                   "move_cm": {"regex": forward shift of an object the export left out of place},
                   "draw_px": shift that keeps a long part on the canvas (build_defs.py moves it back with offsetAdjust),
                   "close_px": widest gap between two pieces that is painted over}}

Usage:
    python3 -P ArtSource/LegacyGraph/gltf_parts.py <Family> <folder with the exported models> [part ...]
"""
import glob
import json
import os
import re
import struct
import sys

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

from dimensions import SCALE_PX_PER_CM  # noqa: E402
from extra_parts import path  # noqa: E402
from wog_trace import BASE_GROW, SS, STEP_MIN_AREA, clean, grow, loops_d, raster, shrink, trace_mask  # noqa: E402

REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
KINDS = {5126: "<f4", 5123: "<u2", 5125: "<u4", 5121: "u1"}


def load(folder):
    """[(object path, vertices in cm: right, up, forward, triangles)] of the one glTF file in ``folder``."""
    file, = glob.glob(os.path.join(glob.escape(folder), "*.gltf"))
    with open(file, encoding="utf-8") as f:
        g = json.load(f)
    data = [open(os.path.join(folder, os.path.basename(b["uri"])), "rb").read() for b in g["buffers"]]

    def accessor(i):
        a = g["accessors"][i]
        view, width = g["bufferViews"][a["bufferView"]], {"SCALAR": 1, "VEC3": 3}[a["type"]]
        kind = np.dtype(KINDS[a["componentType"]])
        step = view.get("byteStride") or kind.itemsize * width
        start = view.get("byteOffset", 0) + a.get("byteOffset", 0)
        return np.array([struct.unpack_from("<%d%s" % (width, kind.char), data[view["buffer"]], start + step * k) for k in range(a["count"])])

    def matrix(n):
        if "matrix" in n:
            return np.array(n["matrix"]).reshape(4, 4).T
        x, y, z, w = n.get("rotation", [0, 0, 0, 1])
        m = np.eye(4)
        m[:3, :3] = np.array([[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
                              [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
                              [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]]) * np.array(n.get("scale", [1, 1, 1]))
        m[:3, 3] = n.get("translation", [0, 0, 0])
        return m

    out = []

    def walk(i, m, name):
        n = g["nodes"][i]
        m, name = m @ matrix(n), name + "/" + n.get("name", str(i))
        for prim in g["meshes"][n["mesh"]]["primitives"] if "mesh" in n else ():
            out.append((name, prim, m))
        for child in n.get("children", ()):
            walk(child, m, name)

    for root in g["scenes"][g.get("scene", 0)]["nodes"]:
        walk(root, np.eye(4), "")

    def mesh(prim, m):
        v = accessor(prim["attributes"]["POSITION"])
        return (np.c_[v, np.ones(len(v))] @ m.T)[:, :3] * 100, accessor(prim["indices"]).ravel().astype(int).reshape(-1, 3)

    return [(name, lambda prim=prim, m=m: mesh(prim, m)) for name, prim, m in out]


def shapes(objects, spec, canvas):
    """SVG shapes of one part, far steps first."""
    at, shift = zip(*spec.get("warp", canvas["warp"]))
    tris = []
    for v, f in objects:
        x = canvas["x0"] + spec.get("draw_px", 0) + SCALE_PX_PER_CM * v[:, 2] + np.interp(v[:, 2], at, shift)
        y = canvas["bore_y"] - SCALE_PX_PER_CM * (v[:, 1] - canvas["bore_y_cm"])
        near = canvas["middle_cm"] - v[:, 0]           # the right side faces the viewer
        lo, hi = spec.get("clip_cm", (-1e9, 1e9))
        for t in f:
            if lo <= v[t, 2].mean() <= hi:
                tris.append((0, "m", list(zip(x[t], y[t])), near[t], 0))
    mat, z, _, offset = raster(tris, ["m"])
    here, ramp = mat > 0, spec["ramp"]
    base = grow(here, BASE_GROW)
    gap = round(spec.get("close_px", 0) * SS / 2)
    if gap:
        base |= shrink(grow(np.pad(base, gap), gap), gap)[gap:-gap, gap:-gap]
    if "flat" in spec:
        return [path(loops_d(trace_mask(base, offset)), ramp[spec["flat"]])]
    lo, hi = spec["range_cm"]
    level = np.clip(np.floor((z - lo) / (hi - lo) * len(ramp)), 0, len(ramp) - 1).astype(int)
    floor = int(level[here].min())
    out = [path(loops_d(trace_mask(base, offset)), ramp[floor])]
    for k in range(floor + 1, len(ramp)):
        step = grow(clean(here & (level >= k)), BASE_GROW) & base
        loops = trace_mask(step, offset, STEP_MIN_AREA) if step.any() else None
        if loops:
            out.append(path(loops_d(loops), ramp[k]))
    return out


def main():
    family, models, only = sys.argv[1], sys.argv[2], sys.argv[3:]
    here = os.path.join(REPO, "ArtSource", family + "Vector")
    with open(os.path.join(here, "gltf_map.json"), encoding="utf-8") as f:
        cfg = json.load(f)
    target = os.path.join(here, "traced.json")
    traced = json.load(open(target, encoding="utf-8")) if only else {}
    files = {}
    for name, spec in cfg["parts"].items():
        if only and name not in only:
            continue
        meshes = files.setdefault(spec["file"], load(os.path.join(models, spec["file"])))
        found = []
        for full, get in meshes:
            own = full.rsplit("/", 1)[1]
            if any(re.search(p, own) for p in spec["objects"]):
                v, f = get()
                found.append((v + [0, 0, sum(d for p, d in spec.get("move_cm", {}).items() if re.search(p, own))], f))
        assert found, "%s: no object matches %s" % (name, spec["objects"])
        traced[name] = shapes(found, spec, cfg["canvas"])
        print(name, len(found), "object(s),", len(traced[name]), "step(s)")
    with open(target, "w", encoding="utf-8", newline="\n") as f:
        f.write(json.dumps(traced, indent=1) + "\n")


if __name__ == "__main__":
    main()
