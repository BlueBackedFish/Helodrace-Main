"""Trace the parts of a textured glTF gun into flat SVG shapes for a family's extra_art.py.

For guns whose parts come from a second model than the family's own (the M700's aftermarket parts): the side view of each listed
object is cut into depth steps, near faces light and far faces dark, and traced like wog_trace.py does. That suits flat
plates and pressed ribs. On round and sloped bodies the steps look like stairs, so those are cut along the model's own faces
("faces"): triangles that meet at less than that angle are one face, and each face gets one tone, darker the further in it lies.
Nothing is drawn by hand on top of it. The result goes to
``ArtSource/<Family>Vector/traced.json``, which extra_art.py draws; the models themselves stay outside the repository.

``ArtSource/<Family>Vector/gltf_map.json``:
  "canvas": {"bore_y_cm", "bore_y", "x0", "warp": [[model cm, shift px], ...]}   model forward cm * 24.0459 + x0 + shift
  "parts": {name: {"file": "build1", "objects": ["regex", ...], "ramp": [far color, ..., near color],
                   "range_cm": [far, near] (depth from the middle of the gun), "flat": step, "faces": degrees, "contrast": share of the ramp between faces that meet,
                   "paint": [[x0, y0, x1, y1, ramp], ...] (faces of another material: those centred in the canvas box),
                   "join": [[x, y, x, y], ...] (two canvas points on faces that the mesh splits but the real part does not), "clip_cm": [rear, front], "from_cm": depth (what lies further in is left out: the far wall seen through a port),
                   "panel": [[x0, y0, x1, y1, far cm, near cm], ...] (a sunk panel whose edge is too soft to split the face: what lies between the two depths in the box is a face of its own),
                   "solid": [[x0, y0, x1, y1], ...] (everything in the box is one face),
                   "wheel": [[x0, y0, x1, y1], ...] (a thumbwheel in the box: one tone, with lines across it for the grip),
                   "fit_y": [{"rows": [[canvas y, shift px], ...], "at": [[model cm, share of the shift], ...]}, ...] (up and down, one after another: brings a
                            part onto a gun whose receiver is a little higher or lower than the model's; without "at" it holds along the whole part),
                   "marks": [{"box": [x0, y0, x1, y1] | "poly": [[x, y], ...] | "disc": [x, y, r], "round": corner px, "repeat": [count, step px], "tone": 0..1 of the ramp}, ...]
                            (relief that the model has only in its texture: grooves, grip panels; placed where the texture shows it, before "warp" and "fit_y"; with "drawn": true where it is drawn, to meet a part of our own),
                   "above_bore": tone (what stands above the barrel's own round, such as a rib or a sight),
                   "behind": true (openings show the dark inside of the part, not what lies behind the gun),
                   "from_px": x (nothing is drawn behind this canvas x: the rear of a barrel that lies inside the receiver),
                   "turned": x (forward of this canvas x the part is drawn as if turned on a lathe, for a cap whose cuts would leave a ragged outline), "only": [[x, y], ...] (draw just the faces under these canvas points, for a layer that covers a moving part), "warp": [...] in place of the canvas's,
                   "move_cm": {"regex": forward shift of an object the export left out of place},
                   "turn": {"regex": [cm forward, cm up, degrees]} (an object turned about a hinge, rear end up, such as a folded sight that is to stand),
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
from PIL import Image, ImageDraw  # noqa: E402
from wog_trace import BASE_GROW, SS, STEP_MIN_AREA, clean, grow, loops_d, raster, shrink, trace_mask  # noqa: E402

REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
FACE_OPEN = 9         # supersampled px: a face thinner than twice this would read as a line, so it joins its neighbours
FACE_CORNER = 12      # ... and how far the corners that rounds off are filled again
FACE_MIN_AREA = 40    # smallest face, canvas px²
FACE_GROW = 2         # supersampled px a face reaches under the nearer ones, so that no gap shows
FACE_BORDER = 10      # canvas px: faces that touch along less than this need no contrast
FACE_CONTRAST = 0.13  # share of the ramp between two faces that meet
WHEEL_LINE, WHEEL_LINE_TONE = 4, 0.45           # width of a thumbwheel's ribs, and how much darker they are
WHEEL_RIM = 3                                   # canvas px between the ribs' ends and the wheel's edge
WHEEL_LINES = (-50, -25, 0, 25, 50)             # where they stand around the rim, degrees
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


def smooth_faces(v, f, degrees):
    """Face number of each triangle: neighbours that meet at less than ``degrees`` belong to one face."""
    corner = np.unique(np.round(v, 3), axis=0, return_inverse=True)[1].reshape(-1)[f]
    normal = np.cross(v[f[:, 1]] - v[f[:, 0]], v[f[:, 2]] - v[f[:, 0]])
    normal /= np.maximum(np.linalg.norm(normal, axis=1), 1e-12)[:, None]
    parent = list(range(len(f)))

    def root(i):
        while parent[i] != i:
            parent[i] = parent[parent[i]]
            i = parent[i]
        return i

    edges = {}
    for i, t in enumerate(corner):
        for a, b in ((0, 1), (1, 2), (2, 0)):
            edges.setdefault((min(t[a], t[b]), max(t[a], t[b])), []).append(i)
    for first, *others in edges.values():
        for i in others:
            if abs(normal[first] @ normal[i]) > np.cos(np.radians(degrees)):
                parent[root(first)] = root(i)
    return np.array([root(i) for i in range(len(f))])


def fill_from_neighbours(label, where):
    """Give every unlabelled (-1) pixel of ``where`` the label of the nearest labelled one."""
    flat = label.reshape(-1)                                # the picture has an empty border, so no neighbour lies outside it
    todo = np.flatnonzero(where & (label < 0))
    while len(todo):
        found = np.full(len(todo), -1)
        for step in (1, -1, label.shape[1], -label.shape[1]):
            found = np.where(found < 0, flat[todo + step], found)
        if (found < 0).all():
            return
        flat[todo] = found
        todo = todo[found < 0]


def round_open(mask, steps):
    """Like ``clean``, but round things stay round: every other step also takes the diagonal neighbours."""
    def wider(m, square):
        m = grow(m, 1)
        if square:
            up, down = m[1:].copy(), m[:-1].copy()
            m[:-1] |= up
            m[1:] |= down
            left, right = m[:, :-1].copy(), m[:, 1:].copy()
            m[:, 1:] |= left
            m[:, :-1] |= right
        return m

    whole, mask = mask, np.pad(mask, steps + 2)
    for sign in (True, False):
        mask = mask ^ sign
        for k in range(steps):
            mask = wider(mask, k % 2)
        mask = mask ^ sign
    mask = mask[steps + 2:-steps - 2, steps + 2:-steps - 2]
    for k in range(FACE_CORNER):
        mask = wider(mask, k % 2) & whole
    return mask


def face_shapes(face, z, base, offset, spec):
    """One flat shape per face of the model, far ones first."""
    spot = lambda x, y: (round((y - offset[1]) * SS), round((x - offset[0]) * SS))
    window = lambda x0, y0, x1, y1: tuple(slice(max(a, 0), max(b, 0)) for a, b in zip(spot(x0, y0), spot(x1, y1)))
    for x0, y0, x1, y1, far, near in spec.get("panel", ()):
        part, depths = face[window(x0, y0, x1, y1)], z[window(x0, y0, x1, y1)]
        part[(part >= 0) & (depths >= far) & (depths <= near)] = face.max() + 1
    for area in spec.get("solid", ()):
        part = face[window(*area)]
        part[part >= 0] = face.max() + 1
    wheels = []
    for area in spec.get("wheel", ()):
        part, whole = face[window(*area)], np.bincount(face[face >= 0])
        ids, inside = np.unique(part[part >= 0], return_counts=True)
        wheels.append(face.max() + 1)
        part[np.isin(part, ids[inside > 0.7 * whole[ids]])] = wheels[-1]
    for x0, y0, x1, y1 in spec.get("join", ()):
        face[face == face[spot(x1, y1)]] = face[spot(x0, y0)]
    label = np.full(face.shape, -1)
    ys, xs = np.nonzero(face >= 0)
    order = np.argsort(face[ys, xs], kind="stable")
    ys, xs = ys[order], xs[order]
    ids, start = np.unique(face[ys, xs], return_index=True)
    for i, fy, fx in zip(ids, np.split(ys, start[1:]), np.split(xs, start[1:])):
        if len(fy) < FACE_MIN_AREA * SS * SS:
            continue
        window = slice(fy.min(), fy.max() + 1), slice(fx.min(), fx.max() + 1)
        own = round_open(face[window] == i, FACE_OPEN)
        if own.sum() >= FACE_MIN_AREA * SS * SS:
            label[window][own] = i
    known = label >= 0
    wheels = [np.unique(label[known]).tolist().index(w) for w in wheels]
    number, at = np.unique(label[known], return_inverse=True)
    depth = np.bincount(at, z[known]) / np.bincount(at)
    label[known] = at
    fill_from_neighbours(label, base)

    # Lengths of the borders between faces, in canvas px.
    border = {}
    for a, b in ((label[1:], label[:-1]), (label[:, 1:], label[:, :-1])):
        both = (a != b) & (a >= 0) & (b >= 0)
        for pair, n in zip(*np.unique(np.sort(np.c_[a[both], b[both]], axis=1), axis=0, return_counts=True)):
            border[tuple(pair)] = border.get(tuple(pair), 0) + n / SS
    lo, hi = spec["range_cm"]
    tone = np.clip((depth - lo) / (hi - lo), 0, 1)
    # Two faces that meet must differ: the large ones keep the tone of their depth, a smaller one goes darker or lighter than those it touches.
    contrast, done = spec.get("contrast", FACE_CONTRAST), set()
    for i in np.argsort(-np.bincount(label[label >= 0])):
        met = [a if b == i else b for (a, b), n in border.items() if i in (a, b) and n >= FACE_BORDER]
        above = [tone[k] + contrast for k in met if k in done and depth[k] <= depth[i]]
        below = [tone[k] - contrast for k in met if k in done and depth[k] > depth[i]]
        tone[i] = np.clip(min([max([tone[i], *above]), *below]), 0, 1)
        done.add(i)
    ramps = [spec["ramp"]] * len(number)
    ys, xs = np.nonzero(label >= 0)
    size = np.bincount(label[ys, xs])
    cx, cy = (o + np.bincount(label[ys, xs], at) / size / SS for o, at in zip(offset, (xs, ys)))
    for x0, y0, x1, y1, ramp in spec.get("paint", ()):
        for i in np.nonzero((cx > x0) & (cx < x1) & (cy > y0) & (cy < y1))[0]:
            ramps[i] = ramp
    # The whole outline lies under the faces, for the crumbs too small to trace.
    main = np.argmax(size)
    if "only" in spec:
        base &= np.isin(label, [label[spot(x, y)] for x, y in spec["only"]])
    out = [path(loops_d(trace_mask(base, offset)), blend(ramps[main], tone[main]))]
    for i in np.argsort(depth):
        loops = trace_mask(grow(label == i, FACE_GROW) & base, offset, FACE_MIN_AREA) if (base & (label == i)).any() else None
        if loops:
            out.append(path(loops_d(loops), blend(ramps[i], tone[i])))
    for i in wheels:
        # The ribs stand evenly around the rim, so toward its ends they close up. They end inside the wheel's own outline.
        color, wheel = blend(ramps[i], max(tone[i] - WHEEL_LINE_TONE, 0)), label == i
        inside, (ys, xs) = shrink(wheel, WHEEL_RIM * SS), np.nonzero(wheel)
        x0, x1, y0, y1 = (o + side / SS for o, side in ((offset[0], xs.min()), (offset[0], xs.max() + 1), (offset[1], ys.min()), (offset[1], ys.max() + 1)))
        upright = y1 - y0 > x1 - x0
        for turn in WHEEL_LINES:
            across = np.sin(np.radians(turn)) / 2
            if upright:
                y = (y0 + y1) / 2 + across * (y1 - y0)
                line = x0, y - WHEEL_LINE / 2, x1, y + WHEEL_LINE / 2
            else:
                x = (x0 + x1) / 2 + across * (x1 - x0)
                line = x - WHEEL_LINE / 2, y0, x + WHEEL_LINE / 2, y1
            rib = np.zeros_like(wheel)
            rib[tuple(slice(*(round((v - o) * SS) for v in ends)) for o, ends in ((offset[1], line[1::2]), (offset[0], line[::2])))] = True
            if (rib & inside).any():
                out.append(path(loops_d(trace_mask(rib & inside, offset, 1)), color))
    return out


def blend(ramp, tone):
    """Color at ``tone`` (0 far, 1 near) along a ramp of colors."""
    rgb = np.array([[int(c[k:k + 2], 16) for k in (1, 3, 5)] for c in ramp], float)
    at = np.linspace(0, 1, len(ramp))
    return "#%02x%02x%02x" % tuple(int(round(np.interp(tone, at, rgb[:, k]))) for k in range(3))


def place(spec, canvas):
    """The way from canvas points as the model stands to where the part is drawn."""
    at, shift = zip(*spec.get("warp", canvas["warp"]))

    def moved(x, y):
        cm, y = (np.asarray(x, float) - canvas["x0"]) / SCALE_PX_PER_CM, np.asarray(y, float)
        for fit in spec.get("fit_y", ()):
            where, share = zip(*fit.get("at", [[0, 1]]))
            y = y + np.interp(y, *zip(*fit["rows"])) * np.interp(cm, where, share)
        return np.asarray(x, float) + spec.get("draw_px", 0) + np.interp(cm, at, shift), y

    return moved


def mark_shapes(base, offset, spec, moved):
    """The relief that only the texture shows, cut to the part's outline."""
    out = []
    for mark in spec.get("marks", ()):
        count, step = mark.get("repeat", (1, 0))
        area = Image.new("1", base.shape[::-1])
        draw = ImageDraw.Draw(area)
        for k in range(count):
            if "poly" in mark:
                pts = np.array(mark["poly"], float) + [k * step, 0]
            else:
                x0, y0, x1, y1 = mark["box"] if "box" in mark else [mark["disc"][0] - mark["disc"][2], mark["disc"][1] - mark["disc"][2], mark["disc"][0] + mark["disc"][2], mark["disc"][1] + mark["disc"][2]]
                r = mark["disc"][2] if "disc" in mark else mark.get("round", 0)
                turn = np.radians(np.arange(0, 91, 10))
                pts = np.concatenate([np.c_[cx + r * np.cos(turn + q), cy + r * np.sin(turn + q)] for cx, cy, q in (
                    (x1 - r, y1 - r, 0), (x0 + r, y1 - r, np.pi / 2), (x0 + r, y0 + r, np.pi), (x1 - r, y0 + r, 3 * np.pi / 2))]) + [k * step, 0]
            x, y = pts.T if mark.get("drawn") else moved(*pts.T)
            draw.polygon(list(zip((x - offset[0]) * SS, (y - offset[1]) * SS)), fill=1)
        loops = trace_mask(np.array(area) & base, offset, 1)
        if loops:
            out.append(path(loops_d(loops), blend(spec["ramp"], mark["tone"])))
    return out


def above_bore(here, offset, canvas):
    """What stands higher over the bore than the barrel hangs below it."""
    axis = round((canvas["bore_y"] - offset[1]) * SS)
    columns = np.flatnonzero(here[axis])
    below = np.array([np.argmin(here[axis:, c]) for c in columns])        # the first gap ends it: lugs beneath stand off
    half = np.interp(columns, columns[below <= np.median(below) * 1.3], below[below <= np.median(below) * 1.3])
    out = np.zeros_like(here)
    for c, h in zip(columns, np.round(half).astype(int)):
        out[:max(axis - h, 0), c] = here[:max(axis - h, 0), c]
    return clean(out, 2)


def shapes(objects, spec, canvas):
    """SVG shapes of one part, far steps first."""
    moved = place(spec, canvas)
    tris, faces = [], 0
    for v, f in objects:
        face = faces + (smooth_faces(v, f, spec["faces"]) if "faces" in spec else np.zeros(len(f), int))
        faces += len(f)
        x, y = moved(canvas["x0"] + SCALE_PX_PER_CM * v[:, 2], canvas["bore_y"] - SCALE_PX_PER_CM * (v[:, 1] - canvas["bore_y_cm"]))
        near = canvas["middle_cm"] - v[:, 0]           # the right side faces the viewer
        lo, hi = spec.get("clip_cm", (-1e9, 1e9))
        for t, i in zip(f, face):
            if lo <= v[t, 2].mean() <= hi and near[t].mean() >= spec.get("from_cm", -1e9):
                tris.append((0, "m", list(zip(x[t], y[t])), near[t], i))
    mat, z, number, offset = raster(tris, ["m"])
    if "from_px" in spec:
        behind = slice(None), slice(max(round((spec["from_px"] - offset[0]) * SS), 0))
        mat[behind], number[behind] = 0, -1
    if "turned" in spec:
        first, axis = round((spec["turned"] - offset[0]) * SS), round((canvas["bore_y"] - offset[1]) * SS)
        cap = number[:, first:] >= 0
        depth = z[:, first:][cap].mean()
        for column in np.flatnonzero(cap.any(axis=0)):
            half = np.abs(np.flatnonzero(cap[:, column]) - axis).max()
            whole = slice(axis - half, axis + half + 1), first + column
            mat[whole], z[whole], number[whole] = 1, depth, faces
    here, ramp = mat > 0, spec["ramp"]
    base = grow(here, BASE_GROW)
    gap = round(spec.get("close_px", 0) * SS / 2)
    if gap:
        base |= shrink(grow(np.pad(base, gap), gap), gap)[gap:-gap, gap:-gap]
    outline, under = base.copy(), []
    if spec.get("behind"):
        whole = Image.fromarray(np.pad(~base, 1, constant_values=True).astype(np.uint8)).copy()
        ImageDraw.floodfill(whole, (0, 0), 2)
        outline = np.array(whole)[1:-1, 1:-1] != 2
        under = [path(loops_d(trace_mask(outline, offset)), ramp[0])]
    marks = mark_shapes(outline, offset, spec, moved)
    if "flat" in spec:
        out = under + [path(loops_d(trace_mask(base, offset)), ramp[spec["flat"]])]
        if "above_bore" in spec:
            out.append(path(loops_d(trace_mask(above_bore(here, offset, canvas), offset, 4)), blend(ramp, spec["above_bore"])))
        return out + marks
    if "faces" in spec:
        return under + face_shapes(number, z, base, offset, spec) + marks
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
                for p, (forward, up, degrees) in spec.get("turn", {}).items():
                    if re.search(p, own):
                        c, s = np.cos(np.radians(degrees)), np.sin(np.radians(degrees))
                        v = np.c_[v[:, 0], (v[:, 1:] - [up, forward]) @ [[c, s], [-s, c]] + [up, forward]]
                found.append((v + [0, 0, sum(d for p, d in spec.get("move_cm", {}).items() if re.search(p, own))], f))
        assert found, "%s: no object matches %s" % (name, spec["objects"])
        traced[name] = shapes(found, spec, cfg["canvas"])
        print(name, len(found), "object(s),", len(traced[name]), "step(s)")
    with open(target, "w", encoding="utf-8", newline="\n") as f:
        f.write(json.dumps(traced, indent=1) + "\n")


if __name__ == "__main__":
    main()
