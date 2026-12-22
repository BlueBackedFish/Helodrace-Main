"""Shrink the graph weapons' full-size art to the size the game draws it at.

The art scripts read and write the full-size pictures and manifest.json in ArtSource/FullTextures/Weapons/ModularGraph/<Family>
(24.04592 px/cm, one picture px per canvas px). The game draws a canvas px as 0.4 px of a 1024 px map cell
(GraphWeaponWorldRenderer.CellsPerPixel), so Textures/Weapons/ModularGraph/<Family> holds the same pictures at 0.4: a pistol fits
a 256 px picture there. The Defs keep the canvas sizes (<size>, <offset>), so only the pictures change.

Item icons (_Assembled) and the AR-15's rounds and cases, whose drawn size is their picture's own, are copied as they are.
A picture used in pieces (<sourceRect>) is shrunk piece by piece, so that each piece keeps whole pixels; ``game_rect`` gives the
piece's box in the small picture for the Defs.

Usage, after any script that changed full-size pictures:
    python ArtSource/LegacyGraph/publish_textures.py [Family ...] [--check]
``--check`` writes nothing and fails when a game picture is missing, left over or differs from its full-size one.
"""
import argparse
import os
import re
import shutil
import sys

import numpy as np
from PIL import Image

REPO = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
GRAPH = "Weapons/ModularGraph/"
FULL = os.path.join(REPO, "ArtSource", "FullTextures")
GAME = os.path.join(REPO, "Textures")
SCALE = 0.4
AS_IS = re.compile(r"_Assembled$|^HDG_AR15_(Round|Case)_")
# Pictures used in pieces: the pieces' edges across and down, in full-size px.
CUTS = {
    "HDG_M14_SlingSwivels": ((3, 16, 17, 1605, 1618), (4, 8, 50, 212, 249, 253)),
    "HDG_M14_EBR_ButtstockAdapter": ((148,), ()),
    "HDG_M1911_Slide": ((), (72,)),
    "HDG_M1941_Clip_M2Ball": ((93, 162), (24, 232)),
    "HDG_M1941_Clip_M1Ball": ((93, 162), (24, 232)),
    "HDG_M1941_Clip_M2AP": ((93, 162), (23, 232)),
    "HDG_M1941_Clip_M1Tracer": ((93, 162), (23, 232)),
    "HDG_M870_Barrel": ((1051,), ()),
    "HDG_MK22_Barrel": ((897, 1019), ()),
}


def full_path(tex):
    """The full-size picture of a Def's texPath (the picture itself for one outside the graph weapons' folder)."""
    return os.path.join(FULL if tex.startswith(GRAPH) else GAME, *tex.split("/")) + ".png"


def small(v):
    return int(v * SCALE + 0.5)


def game_rect(rect):
    """A piece's box (x, y, w, h) of the full-size picture, in the game's picture."""
    x, y, w, h = rect
    return small(x), small(y), small(x + w) - small(x), small(y + h) - small(y)


def shrink(image, cuts=((), ())):
    """The picture box-filtered to 0.4, colour weighted by opacity, with the colour carried on under clear pixels."""
    a = np.asarray(image.convert("RGBA")).astype(float)
    a[..., :3] *= a[..., 3:] / 255
    for axis, edges in ((1, cuts[0]), (0, cuts[1])):
        n = a.shape[axis]
        spans = []
        for lo, hi in zip((0, *edges), (*edges, n)):
            count = max(1, small(hi) - small(lo)) if not edges else small(hi) - small(lo)
            if count < 1:
                raise SystemExit("a piece of %d px is lost" % (hi - lo))
            spans += [(lo + (hi - lo) * i / count, lo + (hi - lo) * (i + 1) / count) for i in range(count)]
        total = np.concatenate([np.zeros_like(a.take([0], axis)), a.cumsum(axis)], axis)

        def upto(points):
            i = np.minimum(np.floor(points).astype(int), n - 1)
            part = (points - i).reshape([-1 if d == axis else 1 for d in range(3)])
            return total.take(i, axis) + a.take(i, axis) * part
        lo, hi = np.array(spans).T
        a = (upto(hi) - upto(lo)) / (hi - lo).reshape([-1 if d == axis else 1 for d in range(3)])
    alpha = np.rint(a[..., 3])
    solid = alpha > 0
    rgb = np.where(solid[..., None], a[..., :3] * 255 / np.maximum(a[..., 3:], 1e-6), 0)
    for _ in range(4):
        if solid.all() or not solid.any():
            break
        padded, known = np.pad(rgb, ((1, 1), (1, 1), (0, 0))), np.pad(solid, 1).astype(float)
        near = [(slice(1 + dy, padded.shape[0] - 1 + dy), slice(1 + dx, padded.shape[1] - 1 + dx)) for dy, dx in ((0, 1), (1, 0), (0, -1), (-1, 0))]
        weight = sum(known[s] for s in near)
        grown = ~solid & (weight > 0)
        rgb[grown] = (sum(padded[s] * known[s][..., None] for s in near) / np.maximum(weight, 1)[..., None])[grown]
        solid |= grown
    return Image.fromarray(np.dstack([np.rint(rgb.clip(0, 255)), alpha]).astype(np.uint8), "RGBA")


def publish(family, check=False):
    """Write the family's game pictures; returns the names of those that differed."""
    source, target = (os.path.join(root, *GRAPH.split("/"), family) for root in (FULL, GAME))
    names = {f for f in os.listdir(source) if f.endswith(".png")}
    changed = []
    os.makedirs(target, exist_ok=True)
    for f in sorted(names):
        as_is = AS_IS.search(f[:-4])
        image = Image.open(os.path.join(source, f)).convert("RGBA")
        made = image if as_is else shrink(image, CUTS.get(f[:-4], ((), ())))
        path = os.path.join(target, f)
        if os.path.exists(path):
            with Image.open(path) as now:
                if now.size == made.size and np.array_equal(np.asarray(now.convert("RGBA")), np.asarray(made)):
                    continue
        changed.append(f)
        if check:
            continue
        if as_is:
            shutil.copyfile(os.path.join(source, f), path)
        else:
            made.save(path, optimize=True)
    for f in sorted(set(os.listdir(target)) - names):
        if f.endswith(".png"):
            changed.append(f + " (no full-size picture)")
    return changed


def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[0])
    ap.add_argument("families", nargs="*")
    ap.add_argument("--check", action="store_true")
    args = ap.parse_args()
    changed = 0
    for family in args.families or sorted(os.listdir(os.path.join(FULL, *GRAPH.split("/")))):
        names = publish(family, args.check)
        changed += len(names)
        if names:
            print("%s: %s" % (family, ", ".join(names)))
    print("%d picture(s) %s" % (changed, "differ" if args.check else "written or left over"))
    sys.exit(1 if args.check and changed else 0)


if __name__ == "__main__":
    main()
