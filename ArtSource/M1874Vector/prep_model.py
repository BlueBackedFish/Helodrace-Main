"""M1874: copy the unpacked World of Guns model (kept outside the repository) with the hammer set to full cock.

The model stands at half cock, its nose clear of the firing pin. Measured on the mesh: turned 14 degrees forward about
its screw the nose meets the firing pin's head; full cock is taken as 37 degrees back from half cock (estimated: the
spur then clears the wrist, and no published figure was found).

    python3 -P ArtSource/M1874Vector/prep_model.py <model dir> <output dir>
"""
import json
import os
import shutil
import sys

import numpy as np

HAMMER_AXIS = (6.5047, 16.2290)   # hammer_screw, model x (rearward) and up
FULL_COCK_DEG = 37.0              # back from the model's half cock


def main(src, dst):
    os.makedirs(dst, exist_ok=True)
    with np.load(os.path.join(src, "meshes.npz")) as z:
        arrays = {k: z[k] for k in z.files}
    with open(os.path.join(src, "parts.json"), encoding="utf-8") as f:
        info = json.load(f)
    t = np.radians(-FULL_COCK_DEG)
    c, s = np.cos(t), np.sin(t)
    for p in info["parts"]:
        if p["name"] not in ("hammer", "hammer_screw"):
            continue
        v = arrays[p["key"] + "_v"].copy()
        x, y = v[:, 0] - HAMMER_AXIS[0], v[:, 1] - HAMMER_AXIS[1]
        v[:, 0], v[:, 1] = HAMMER_AXIS[0] + x * c - y * s, HAMMER_AXIS[1] + x * s + y * c
        arrays[p["key"] + "_v"] = v
        p["min"], p["max"] = v.min(0).tolist(), v.max(0).tolist()
    np.savez(os.path.join(dst, "meshes.npz"), **arrays)
    with open(os.path.join(dst, "parts.json"), "w", encoding="utf-8") as f:
        json.dump(info, f)
    shutil.copyfile(os.path.join(src, "hierarchy.txt"), os.path.join(dst, "hierarchy.txt"))


if __name__ == "__main__":
    main(*sys.argv[1:3])
