"""Fit the unpacked World of Guns winchester_1873 to the real rifle before tracing. Writes a changed copy outside the repo.

    python3 -P ArtSource/WinM1873Vector/prep_model.py <unpacked model dir> <output dir>

- Butt: the model's length of pull is about 38.5 cm against 33 on the rifle. The wood between the comb notch and the
  buttplate is squeezed by 5 cm and sheared so that its mean slope stays; the buttplate moves with it unsqueezed.
- Hammer: turned 42 degrees forward (clockwise on screen) from the fallen position. The game draws a gun at rest with
  the hammer picture turned 90 degrees back (GraphWeaponAnimator.HammerDrawAngle), so rest shows the rifle's
  own cock, 48 degrees back from fallen. In clips: hammer 20.3 is fallen, 0 cocked, -3.5 pushed fully back by the bolt.
The longer barrel and the opened dust cover are plain map entries (make_map.py).
"""
import json
import os
import shutil
import sys

import numpy as np

SHORTEN, X0, X1 = 5.0, -35.0, -50.5          # cm forward of the model origin; forward is -x in the model
SLOPE = 0.244                                # mean slope of comb and belly
HAMMER_PIN = (-14.765, 16.19)                # Mesh18: forward, up
HAMMER_FORWARD_DEG = 42.0


def butt(v):
    f, u = -v[:, 0], v[:, 1].copy()
    k = (X0 - X1 - SHORTEN) / (X0 - X1)
    inside = (f < X0) & (f > X1)
    out = f.copy()
    out[inside] = X0 + (f[inside] - X0) * k
    out[f <= X1] = f[f <= X1] + SHORTEN
    # the squeezed run drops by its old mean slope over the new length only
    run = np.clip(X0 - f, 0, X0 - X1)
    u += SLOPE * run * (1 - k)
    v = v.copy()
    v[:, 0], v[:, 1] = -out, u
    return v


def hammer(v):
    a = np.radians(HAMMER_FORWARD_DEG)
    f, u = -v[:, 0] - HAMMER_PIN[0], v[:, 1] - HAMMER_PIN[1]
    v = v.copy()
    v[:, 0] = -(HAMMER_PIN[0] + f * np.cos(a) + u * np.sin(a))
    v[:, 1] = HAMMER_PIN[1] - f * np.sin(a) + u * np.cos(a)
    return v


def main(src, dst):
    os.makedirs(dst, exist_ok=True)
    with open(os.path.join(src, "parts.json"), encoding="utf-8") as f:
        info = json.load(f)
    z = dict(np.load(os.path.join(src, "meshes.npz")))
    todo = {"stock": butt, "buttplate": butt, "recoil_pad_screws_1": butt, "recoil_pad_screws_2": butt, "hammer": hammer}
    for p in info["parts"]:
        if "/frame/" in p["path"] and p["name"] in todo:
            key = p["key"] + "_v"
            z[key] = todo[p["name"]](z[key]).astype(z[key].dtype)
            p["min"], p["max"] = z[key].min(0).tolist(), z[key].max(0).tolist()
            print(p["name"], p["min"], p["max"])
    np.savez(os.path.join(dst, "meshes.npz"), **z)
    with open(os.path.join(dst, "parts.json"), "w", encoding="utf-8") as f:
        json.dump(info, f)
    shutil.copy(os.path.join(src, "hierarchy.txt"), dst)


if __name__ == "__main__":
    main(*sys.argv[1:3])
