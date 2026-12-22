"""Check a family's rendered part art against Docs/ModularWeapon_LegacyConversion_Rules.md §9.

Reads the family's manifest.json (parts at their assembled canvas positions) and dimensions.json:

* seams     - between two parts that meet, no see-through pixel (alpha < 250) with one part on one side
              and the other part on the opposite side within 2 px (pairs in ``allowGaps`` are skipped;
              one or two half-covered pixels at a silhouette corner are let through);
* edges     - each ``edges`` entry: the part's outline edge on that side sits on the datum, ±0.5 px,
              on both sides of every part boundary (so straight lines run on straight); ``span`` [a, b]
              limits the check to canvas x (top/bottom) or y (left/right) a..b;
* cylinders - each ``cylinders`` entry: top and bottom edges level over the x range (±0.5 px), or with
              ``taper`` straight and symmetric about the bore; with ``flatEnd`` the end face straight up
              and down (no rounded perspective ends);
* poses     - each ``poses`` entry: parts moved/rotated to an animation end pose open no see-through
              hole where the default assembly was solid and that joins no space already see-through
              (``allowHoles`` boxes, real through-holes such as tube vents, are left out);
* legacy    - silhouette overlap (IoU) with the legacy art at its graph scale, reported only;
* palette   - flat colours not in palette.json, reported only.

Assemblies: ``assemblies.default`` in dimensions.json lists the part keys drawn together (default: all).
Rotations use PIL's sense: positive degrees turn counter-clockwise on screen, about (px, py).

Usage:
    python -I ArtSource/LegacyGraph/check_art.py <Family> [--out review-dir]
Exit code 1 when a seam, edge, cylinder or pose check fails.
"""
import argparse
import json
import os
import sys

import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, HERE)

from dimensions import Dimensions  # noqa: E402
from svg_extract import family_paths, save_png  # noqa: E402

SOLID = 250
REACH = 2
TOL = 0.5
WINDOW = 6
CORNER_PX = 3


class Art:
    def __init__(self, manifest_path, dims):
        with open(manifest_path, encoding="utf-8") as f:
            self.manifest = json.load(f)
        self.dir = os.path.dirname(os.path.abspath(manifest_path))
        self.dims = dims
        self.w, self.h = dims.canvas
        self.parts = self.manifest["parts"]
        self._alpha = {}
        self._rgba = {}

    def rgba(self, key):
        if key not in self._rgba:
            p = self.parts[key]
            self._rgba[key] = Image.open(os.path.join(self.dir, p["file"])).convert("RGBA")
        return self._rgba[key]

    def alpha(self, key, move=(0, 0), rotate=None):
        """Part alpha (0-255 float) on the whole canvas, optionally moved and rotated."""
        if move == (0, 0) and rotate is None and key in self._alpha:
            return self._alpha[key]
        p = self.parts[key]
        layer = Image.new("L", (self.w, self.h), 0)
        layer.paste(self.rgba(key).getchannel("A"), (p["x"], p["y"]))
        if rotate is not None:
            deg, px, py = rotate
            layer = layer.rotate(deg, resample=Image.BILINEAR, center=(px, py))
        if move != (0, 0):
            layer = layer.transform(layer.size, Image.AFFINE, (1, 0, -move[0], 0, 1, -move[1]), resample=Image.BILINEAR)
        a = np.asarray(layer, dtype=np.float64)
        if move == (0, 0) and rotate is None:
            self._alpha[key] = a
        return a

    def assembly(self):
        keys = self.dims.raw.get("assemblies", {}).get("default")
        return [k for k in (keys or sorted(self.parts)) if k in self.parts]


def union(alphas):
    clear = np.ones_like(alphas[0])
    for a in alphas:
        clear *= 1.0 - a / 255.0
    return 255.0 * (1.0 - clear)


def shifted(mask, dx, dy):
    """mask moved by (dx, dy): out[y, x] = mask[y - dy, x - dx]."""
    out = np.zeros_like(mask)
    h, w = mask.shape
    ys, yd = (slice(0, h - dy), slice(dy, h)) if dy >= 0 else (slice(-dy, h), slice(0, h + dy))
    xs, xd = (slice(0, w - dx), slice(dx, w)) if dx >= 0 else (slice(-dx, w), slice(0, w + dx))
    out[yd, xd] = mask[ys, xs]
    return out


def between(a, b):
    """Pixels with ``a`` within REACH on one side and ``b`` within REACH on the opposite side."""
    result = np.zeros_like(a)
    for dx, dy in ((1, 0), (0, 1)):
        near_a_before = np.zeros_like(a)
        near_b_after = np.zeros_like(a)
        near_b_before = np.zeros_like(a)
        near_a_after = np.zeros_like(a)
        for i in range(1, REACH + 1):
            near_a_before |= shifted(a, dx * i, dy * i)
            near_b_after |= shifted(b, -dx * i, -dy * i)
            near_b_before |= shifted(b, dx * i, dy * i)
            near_a_after |= shifted(a, -dx * i, -dy * i)
        result |= (near_a_before & near_b_after) | (near_b_before & near_a_after)
    return result


def bbox(p, pad=0):
    return p["x"] - pad, p["y"] - pad, p["x"] + p["w"] + pad, p["y"] + p["h"] + pad


def overlaps(p, q, pad):
    a, b = bbox(p, pad), bbox(q, pad)
    return a[0] < b[2] and b[0] < a[2] and a[1] < b[3] and b[1] < a[3]


def clusters(mask):
    """8-connected pixel clusters of a sparse mask, as lists of (y, x)."""
    left = set(zip(*np.nonzero(mask)))
    out = []
    while left:
        stack = [left.pop()]
        cluster = []
        while stack:
            y, x = stack.pop()
            cluster.append((y, x))
            for dy in (-1, 0, 1):
                for dx in (-1, 0, 1):
                    if (y + dy, x + dx) in left:
                        left.remove((y + dy, x + dx))
                        stack.append((y + dy, x + dx))
        out.append(cluster)
    return out


def check_seams(art, failures, marks):
    keys = art.assembly()
    allowed = {frozenset(pair) for pair in art.dims.raw.get("allowGaps", [])}
    whole = union([art.alpha(k) for k in keys])
    see_through = whole < SOLID
    for i, ka in enumerate(keys):
        for kb in keys[i + 1:]:
            if frozenset((ka, kb)) in allowed or not overlaps(art.parts[ka], art.parts[kb], REACH + 1):
                continue
            gap = between(art.alpha(ka) >= SOLID, art.alpha(kb) >= SOLID) & see_through
            # One or two half-covered pixels where a sloped edge meets another part's side are
            # anti-aliasing at a corner of the silhouette, not a seam; judged per cluster, since a
            # pair of parts can meet at several corners.
            for cluster in clusters(gap):
                if len(cluster) < CORNER_PX and whole[tuple(np.array(cluster).T)].min() >= 128:
                    gap[tuple(np.array(cluster).T)] = False
            n = int(gap.sum())
            if n:
                ys, xs = np.nonzero(gap)
                failures.append("seam %s | %s: %d see-through px, x %d-%d y %d-%d"
                                % (ka, kb, n, xs.min(), xs.max(), ys.min(), ys.max()))
                marks |= gap


def edge_positions(alpha, side, at, span):
    """Sub-pixel outline edge near ``at`` for every column (top/bottom) or row (left/right) in ``span``."""
    lo, hi = int(np.floor(at)) - WINDOW, int(np.floor(at)) + WINDOW + 1
    out = []
    for i in range(*span):
        line = alpha[lo:hi, i] if side in ("top", "bottom") else alpha[i, lo:hi]
        if side in ("bottom", "right"):
            line = line[::-1]
        if len(line) < 2 or line[0] > 5 or line[-1] < SOLID:
            continue  # the edge is not inside the window here
        run = 0.0
        for a in line:
            if a >= 255:
                break
            run += 1.0 - a / 255.0
        out.append(lo + run if side in ("top", "left") else hi - run)
    return np.array(out)


def check_edges(art, failures):
    for spec in art.dims.raw.get("edges", []):
        at = art.dims.datum(spec["datum"])
        side = spec["side"]
        for key in spec["parts"]:
            if key not in art.parts:
                failures.append("edge %s: part %s not exported" % (spec["datum"], key))
                continue
            p = art.parts[key]
            span = (p["x"], p["x"] + p["w"]) if side in ("top", "bottom") else (p["y"], p["y"] + p["h"])
            if "span" in spec:  # only this stretch of the outline lies on the datum
                span = (max(span[0], int(round(spec["span"][0]))), min(span[1], int(round(spec["span"][1]))))
            pos = edge_positions(art.alpha(key), side, at, span)
            if len(pos) == 0:
                failures.append("edge %s %s: %s has no %s edge within %d px" % (spec["datum"], side, key, side, WINDOW))
                continue
            off = pos - at
            bad = np.abs(off) > TOL
            if abs(np.median(off)) > TOL or bad.mean() > 0.05:
                failures.append("edge %s %s: %s median %+.2f px, %d of %d samples off by more than %.1f px (worst %+.2f)"
                                % (spec["datum"], side, key, np.median(off), bad.sum(), len(off), TOL,
                                   off[np.argmax(np.abs(off))]))


def profile(line, from_end):
    """Sub-pixel distance from the start (or end) of ``line`` to where the part becomes solid."""
    line = line[::-1] if from_end else line
    run = 0.0
    for a in line:
        if a >= 255:
            return run
        run += 1.0 - a / 255.0
    return None


def check_cylinders(art, failures):
    for spec in art.dims.raw.get("cylinders", []):
        key = spec["part"]
        if key not in art.parts:
            failures.append("cylinder %s: part not exported" % key)
            continue
        a = art.alpha(key)
        x0, x1 = int(spec["x"][0]), int(spec["x"][1])
        tops, bottoms = [], []
        for x in range(x0, x1):
            col = a[:, x]
            t, b = profile(col, False), profile(col, True)
            if t is not None and b is not None:
                tops.append(t)
                bottoms.append(a.shape[0] - b)
        if not tops:
            failures.append("cylinder %s: nothing drawn at x %d-%d" % (key, x0, x1))
            continue
        tops, bottoms = np.array(tops), np.array(bottoms)
        cols = np.arange(len(tops))
        for name, edge in (("top", tops), ("bottom", bottoms)):
            if spec.get("taper"):
                # a tapered section: each edge a straight line, the two mirrored about the bore
                fit = np.polyval(np.polyfit(cols, edge, 1), cols)
                worst = np.abs(edge - fit).max()
                if worst > TOL:
                    failures.append("cylinder %s x %d-%d: %s edge is not straight (off a line by %.2f px)"
                                    % (key, x0, x1, name, worst))
            elif edge.max() - edge.min() > 2 * TOL:
                failures.append("cylinder %s x %d-%d: %s edge wanders %.2f px (%.2f-%.2f): not parallel to the bore"
                                % (key, x0, x1, name, edge.max() - edge.min(), edge.min(), edge.max()))
        if spec.get("taper"):
            axis_line = (tops + bottoms) / 2
            if axis_line.max() - axis_line.min() > 2 * TOL:
                failures.append("cylinder %s x %d-%d: centre line wanders %.2f px: the taper is lopsided"
                                % (key, x0, x1, axis_line.max() - axis_line.min()))
        end = spec.get("flatEnd")
        if end:
            chamfer = spec.get("chamfer", 0)
            y0, y1 = int(np.ceil(tops.max())) + chamfer + 1, int(np.floor(bottoms.min())) - chamfer - 1
            ends = []
            for y in range(y0, y1):
                e = profile(a[y, :], end == "right")
                if e is not None:
                    ends.append(e)
            if not ends:
                failures.append("cylinder %s: no %s end face found" % (key, end))
            elif max(ends) - min(ends) > 2 * TOL:
                failures.append("cylinder %s: %s end face is not a straight vertical line (wanders %.2f px): rounded perspective end?"
                                % (key, end, max(ends) - min(ends)))


def reach(mask, seeds):
    """Pixels of ``mask`` 4-connected to a pixel of ``seeds`` (inside ``mask``)."""
    out = seeds & mask
    while True:
        grown = out.copy()
        grown[1:, :] |= out[:-1, :]
        grown[:-1, :] |= out[1:, :]
        grown[:, 1:] |= out[:, :-1]
        grown[:, :-1] |= out[:, 1:]
        grown &= mask
        if np.array_equal(grown, out):
            return out
        out = grown


def check_poses(art, failures, out_dir):
    keys = art.assembly()
    default = union([art.alpha(k) for k in keys])
    solid, open_before = default >= SOLID, default < 128
    for pose in art.dims.raw.get("poses", []):
        moves = {k: tuple(v) for k, v in pose.get("move", {}).items()}
        rotations = {k: tuple(v) for k, v in pose.get("rotate", {}).items()}
        missing = [k for k in list(moves) + list(rotations) if k not in art.parts]
        if missing:
            failures.append("pose %s: parts not exported %s" % (pose["name"], missing))
            continue
        alphas = [art.alpha(k, moves.get(k, (0, 0)), rotations.get(k)) for k in pose.get("assembly", keys)]
        clear = union(alphas) < 128
        # A hole is newly opened see-through space that joins no space that was already see-through
        # (the outside, or an opening such as the inside of a trigger guard).
        holes = clear & solid & ~reach(clear, open_before)
        # real through-holes a moving part uncovers (a vent hole through both walls of a tube):
        # ``allowHoles`` [[x0, y0, x1, y1, reason]], canvas px, each a few px across
        for x0, y0, x1, y1, _ in pose.get("allowHoles", []):
            holes[int(y0):int(y1) + 1, int(x0):int(x1) + 1] = False
        n = int(holes.sum())
        if n:
            ys, xs = np.nonzero(holes)
            failures.append("pose %s: %d px see-through hole, x %d-%d y %d-%d"
                            % (pose["name"], n, xs.min(), xs.max(), ys.min(), ys.max()))
        if out_dir:
            review(art, pose.get("assembly", keys), holes, os.path.join(out_dir, "pose_%s.png" % pose["name"]),
                   moves, rotations)


def legacy_iou(art):
    if "legacy" not in art.dims.raw:
        return None
    k, tx, ty = art.dims.legacy_placement()
    legacy = Image.open(art.dims.legacy_path(REPO)).convert("RGBA").getchannel("A")
    legacy = legacy.resize((round(legacy.width * k), round(legacy.height * k)), Image.BILINEAR)
    canvas = Image.new("L", (art.w, art.h), 0)
    canvas.paste(legacy, (round(tx), round(ty)))
    old = np.asarray(canvas) >= 128
    new = union([art.alpha(k2) for k2 in art.assembly()]) >= 128
    inter, uni = (old & new).sum(), (old | new).sum()
    return inter / uni if uni else None


def compare_legacy(art, path):
    """Legacy art at graph scale, the new assembly, and the legacy art laid over it, stacked."""
    k, tx, ty = art.dims.legacy_placement()
    legacy = Image.open(art.dims.legacy_path(REPO)).convert("RGBA")
    legacy = legacy.resize((round(legacy.width * k), round(legacy.height * k)), Image.LANCZOS)
    placed = Image.new("RGBA", (art.w, art.h), (0, 0, 0, 0))
    placed.alpha_composite(legacy, (round(tx), round(ty)))
    old = Image.new("RGBA", (art.w, art.h), (158, 163, 153, 255))
    old.alpha_composite(placed)
    new = Image.new("RGBA", (art.w, art.h), (158, 163, 153, 255))
    for key in art.assembly():
        p = art.parts[key]
        new.alpha_composite(art.rgba(key), (p["x"], p["y"]))
    ghost = np.array(placed)
    ghost[..., 3] = (ghost[..., 3] * 0.45).astype(np.uint8)
    over = new.copy()
    over.alpha_composite(Image.fromarray(ghost))
    out = Image.new("RGBA", (art.w, art.h * 3))
    for i, im in enumerate((old, new, over)):
        out.paste(im, (0, i * art.h))
    save_png(out, path)


def off_palette(art):
    path = os.path.join(art.dims.dir, "palette.json")
    if not os.path.exists(path):
        return None
    with open(path, encoding="utf-8") as f:
        allowed = {c["hex"].lower() for c in json.load(f)["colors"]}
    counts = {}
    for key in art.parts:
        a = np.asarray(art.rgba(key), dtype=np.int32)
        rgb = a[..., 0] * 65536 + a[..., 1] * 256 + a[..., 2]
        flat = a[..., 3] == 255
        pad = np.pad(rgb, 1, mode="edge")
        for dy in (-1, 0, 1):
            for dx in (-1, 0, 1):
                flat &= pad[1 + dy:1 + dy + rgb.shape[0], 1 + dx:1 + dx + rgb.shape[1]] == rgb
        values, n = np.unique(rgb[flat], return_counts=True)
        for v, c in zip(values.tolist(), n.tolist()):
            hexv = "#%06x" % v
            if hexv not in allowed:
                counts[hexv] = counts.get(hexv, 0) + c
    return sorted(counts.items(), key=lambda t: -t[1])


def review(art, keys, marks, path, moves=None, rotations=None):
    moves, rotations = moves or {}, rotations or {}
    canvas = Image.new("RGBA", (art.w, art.h), (158, 163, 153, 255))
    for key in keys:
        p = art.parts[key]
        layer = Image.new("RGBA", (art.w, art.h), (0, 0, 0, 0))
        layer.paste(art.rgba(key), (p["x"], p["y"]))
        if key in rotations:
            deg, px, py = rotations[key]
            layer = layer.rotate(deg, resample=Image.BILINEAR, center=(px, py))
        if key in moves:
            dx, dy = moves[key]
            layer = layer.transform(layer.size, Image.AFFINE, (1, 0, -dx, 0, 1, -dy), resample=Image.BILINEAR)
        canvas.alpha_composite(layer)
    if marks is not None and marks.any():
        red = np.zeros((art.h, art.w, 4), dtype=np.uint8)
        red[marks] = (255, 0, 0, 255)
        canvas.alpha_composite(Image.fromarray(red))
    save_png(canvas, path)


def run(family, manifest_path=None, dims_path=None, out_dir=None):
    paths = family_paths(family)
    dims = Dimensions(dims_path or paths["dimensions"])
    if not manifest_path:   # pictures cut by cut_parts.py: check the uncut ones it keeps
        with open(paths["manifest"], encoding="utf-8") as f:
            manifest_path = os.path.join(paths["dir"], "parts", "manifest.json") if "cut_parts.py" in f.read() else paths["manifest"]
    art = Art(manifest_path, dims)
    failures = []
    marks = np.zeros((art.h, art.w), dtype=bool)
    if out_dir:
        os.makedirs(out_dir, exist_ok=True)
    check_seams(art, failures, marks)
    check_edges(art, failures)
    check_cylinders(art, failures)
    check_poses(art, failures, out_dir)
    if out_dir:
        review(art, art.assembly(), marks, os.path.join(out_dir, "assembly.png"))
        if "legacy" in art.dims.raw:
            compare_legacy(art, os.path.join(out_dir, "compare_legacy.png"))
    iou = legacy_iou(art)
    colours = off_palette(art)
    for f in failures:
        print("FAIL", f)
    if iou is not None:
        print("legacy silhouette IoU %.3f" % iou)
    if colours is not None:
        print("off-palette flat colours: %d%s" % (len(colours), (" (top: %s)" % ", ".join("%s x%d" % c for c in colours[:8])) if colours else ""))
    print("%s: %d failure(s)" % (family, len(failures)))
    return failures


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("family")
    ap.add_argument("--manifest", help="manifest.json to check (default: the family's texture folder, or its uncut parts)")
    ap.add_argument("--dims", help="dimensions.json (default: the family's own)")
    ap.add_argument("--out", help="write review images (assembly with seam gaps in red, poses with holes in red, "
                                  "legacy comparison)")
    args = ap.parse_args()
    sys.exit(1 if run(args.family, args.manifest, args.dims, args.out) else 0)


if __name__ == "__main__":
    main()
