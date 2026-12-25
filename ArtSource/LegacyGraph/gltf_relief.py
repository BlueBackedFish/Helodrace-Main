"""Faces of a glTF part as its normal maps show them.

Game models keep many steps, rims and sunk panels in the normal map alone, so the mesh cannot tell where one face ends. This module draws the
right side of the part, turns the surface of the mesh by the normal map, and cuts it into faces along the lines where that surface turns or steps.
The height that the normal map stands for is added up from its slopes and joined to the depth of the mesh, enlarged by RELIEF_GAIN because it is
mostly under a millimetre. A pin, a cover or a button is a loose piece of the mesh: no face runs from one piece into another, and the color texture
tells whether a piece is bare steel or painted aluminum.

gltf_parts.py calls ``relief`` for parts with "relief": {...} in gltf_map.json:
    "turn": degrees        the surface must turn at least this much for a border (TURN)
    "layers": [cm, ...]    the faces are layers of depth between these borders, and each layer has a tone of its own ("range_cm" is then [0, 1])
    "sunk": cm             with "layers": a face that the normal map sinks this deep goes one layer down (SUNK_CM)
    "steel": saturation    a piece is steel if most of its colors are duller than this (left out: the part is of one material)
"""
import glob
import heapq
import json
import os
import re

import numpy as np
from PIL import Image

from dimensions import SCALE_PX_PER_CM

RES = 2                 # pixels per canvas px
TURN = 14               # degrees
STEP_CM = 0.12          # a jump of the mesh this deep is a border too
RELIEF_GAIN = 8
REACH = 60              # canvas px: how far the slopes of the normal map are trusted to add up
EVEN = 3                # pixels: how far the borders are smoothed
WHOLE = 0.7             # a face with this share of itself in one layer belongs to that layer altogether
SUNK_CM = 0.02          # how far the normal map must sink a face for a layer of its own
TINY = 900              # pixels: smaller faces join a neighbour more readily
KINDS = {5126: "<f4", 5123: "<u2", 5125: "<u4", 5121: "u1"}
WIDTHS = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4}


def surfaces(folder, patterns):
    """Per primitive: vertices (cm), normals, tangents, bitangents, uv, triangles, normal map and color texture."""
    file, = glob.glob(os.path.join(glob.escape(folder), "*.gltf"))
    with open(file, encoding="utf-8") as f:
        g = json.load(f)
    data = [open(os.path.join(folder, os.path.basename(b["uri"])), "rb").read() for b in g["buffers"]]

    def accessor(i):
        a = g["accessors"][i]
        view, width, kind = g["bufferViews"][a["bufferView"]], WIDTHS[a["type"]], np.dtype(KINDS[a["componentType"]])
        step, start = view.get("byteStride") or kind.itemsize * width, view.get("byteOffset", 0) + a.get("byteOffset", 0)
        return np.ndarray((a["count"], width), kind, data[view["buffer"]], start, (step, kind.itemsize)).copy()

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

    def picture(texture):
        if not texture:
            return None
        name = os.path.basename(g["images"][g["textures"][texture["index"]]["source"]]["uri"])
        path = next(p for p in (os.path.join(folder, name), os.path.join(os.path.dirname(folder), name)) if os.path.exists(p))
        return np.array(Image.open(path).convert("RGB")).astype(np.float32)

    unit = lambda v: v / np.maximum(np.linalg.norm(v, axis=1), 1e-9)[:, None]
    out = []

    def walk(i, m):
        n = g["nodes"][i]
        m = m @ matrix(n)
        if "mesh" in n and any(re.search(p, n.get("name", "")) for p in patterns):
            for prim in g["meshes"][n["mesh"]]["primitives"]:
                a, material = prim["attributes"], g["materials"][prim["material"]]
                v = accessor(a["POSITION"])
                normal, tangent = unit(accessor(a["NORMAL"]) @ np.linalg.inv(m[:3, :3])), accessor(a["TANGENT"])
                along = unit(tangent[:, :3] @ m[:3, :3].T)
                gloss = material.get("extensions", {}).get("KHR_materials_pbrSpecularGlossiness", {})
                out.append(((np.c_[v, np.ones(len(v))] @ m.T)[:, :3] * 100, normal, along, np.cross(normal, along) * tangent[:, 3:], accessor(a["TEXCOORD_0"]),
                            accessor(prim["indices"]).ravel().astype(int).reshape(-1, 3), picture(material.get("normalTexture")),
                            picture(gloss.get("diffuseTexture") or material.get("pbrMetallicRoughness", {}).get("baseColorTexture"))))
        for child in n.get("children", ()):
            walk(child, m)

    for root in g["scenes"][g.get("scene", 0)]["nodes"]:
        walk(root, np.eye(4))
    return out


def pieces(parts):
    """Number of the loose piece of the mesh that each vertex belongs to, per primitive."""
    from scipy.sparse import coo_matrix
    from scipy.sparse.csgraph import connected_components
    out, count = [], 0
    for v, *_, tris, _, _ in parts:
        spot = np.unique(np.round(v, 3), axis=0, return_inverse=True)[1].reshape(-1)
        a, b = spot[tris[:, [0, 0]]].ravel(), spot[tris[:, 1:]].ravel()
        found, piece = connected_components(coo_matrix((np.ones(len(a)), (a, b)), (spot.max() + 1,) * 2), directed=False)
        out.append(piece[spot] + count)
        count += found
    return out


def sample(picture, uv):
    """Colors between the texture's pixels."""
    h, w = picture.shape[:2]
    x, y = uv[:, 0] % 1 * w - 0.5, uv[:, 1] % 1 * h - 0.5
    ix, iy = np.floor(x).astype(int), np.floor(y).astype(int)
    fx, fy = (x - ix)[:, None], (y - iy)[:, None]
    at = lambda a, b: picture[(iy + b) % h, (ix + a) % w]
    return (at(0, 0) * (1 - fx) + at(1, 0) * fx) * (1 - fy) + (at(0, 1) * (1 - fx) + at(1, 1) * fx) * fy


def draw(parts, moved, canvas, clip, from_cm):
    """Depth (cm, -inf outside), surface normal (canvas right, canvas down, toward the viewer), color and mesh piece (-1 outside) of the right side,
    and the corner's canvas place."""
    flat = []
    for (v, *rest), piece in zip(parts, pieces(parts)):
        x, y = moved(canvas["x0"] + SCALE_PX_PER_CM * v[:, 2], canvas["bore_y"] - SCALE_PX_PER_CM * (v[:, 1] - canvas["bore_y_cm"]))
        flat.append((x, y, canvas["middle_cm"] - v[:, 0], v[:, 2], piece, *rest))
    x0, y0 = (int(np.floor(min(p[k].min() for p in flat))) - 4 for k in (0, 1))
    x1, y1 = (int(np.ceil(max(p[k].max() for p in flat))) + 4 for k in (0, 1))
    shape = (y1 - y0) * RES, (x1 - x0) * RES
    depth, normal, color = np.full(shape, -np.inf, np.float32), np.zeros(shape + (3,), np.float32), np.zeros(shape + (3,), np.float32)
    owner = np.full(shape, -1)
    for px, py, near, forward, piece, up, along, side, uv, tris, bumps, paint in flat:
        px, py = (px - x0) * RES - 0.5, (py - y0) * RES - 0.5
        for t in tris:
            if not clip[0] <= forward[t].mean() <= clip[1] or near[t].mean() < from_cm:
                continue
            x, y = px[t], py[t]
            a0, a1, b0, b1 = int(np.ceil(x.min() - 0.01)), int(x.max()) + 1, int(np.ceil(y.min() - 0.01)), int(y.max()) + 1
            den = (y[1] - y[2]) * (x[0] - x[2]) + (x[2] - x[1]) * (y[0] - y[2])
            if a1 <= a0 or b1 <= b0 or abs(den) < 1e-6:
                continue
            gx, gy = np.meshgrid(np.arange(a0, a1), np.arange(b0, b1))
            l1 = ((y[1] - y[2]) * (gx - x[2]) + (x[2] - x[1]) * (gy - y[2])) / den
            l2 = ((y[2] - y[0]) * (gx - x[2]) + (x[0] - x[2]) * (gy - y[2])) / den
            l3, box = 1 - l1 - l2, np.s_[b0:b1, a0:a1]
            z = l1 * near[t[0]] + l2 * near[t[1]] + l3 * near[t[2]]
            new = (l1 >= -1e-3) & (l2 >= -1e-3) & (l3 >= -1e-3) & (z > depth[box])
            if not new.any():
                continue
            share = np.stack([l1[new], l2[new], l3[new]], 1)
            n, at = share @ up[t], share @ uv[t]
            if bumps is not None:
                b = sample(bumps, at) / 127.5 - 1
                n = share @ along[t] * b[:, :1] + share @ side[t] * b[:, 1:2] + n * np.maximum(b[:, 2:], 0.05)
            depth[box][new], normal[box][new] = z[new], np.stack([n[:, 2], -n[:, 1], -n[:, 0]], 1)
            owner[box][new] = piece[t[0]]
            if paint is not None:
                color[box][new] = sample(paint, at)
    return depth, normal / np.maximum(np.linalg.norm(normal, axis=2), 1e-9)[..., None], color, owner, (x0, y0)


def height(depth, normal, inside):
    """Height in cm that the normal map adds to the mesh: its slopes less the slopes of the mesh, added up."""
    from scipy.fft import dctn, idctn
    cm = 1 / (SCALE_PX_PER_CM * RES)
    slope = np.clip(-normal[..., :2] / np.maximum(normal[..., 2:], 0.2), -3, 3)
    z = np.where(inside, depth, 0)
    weights, wanted = [], []
    for axis, k in ((1, 0), (0, 1)):
        mesh, both = np.zeros_like(z), np.zeros_like(z)
        here, there = (np.s_[:, :-1], np.s_[:, 1:]) if axis else (np.s_[:-1], np.s_[1:])
        mesh[here], both[here] = (z[there] - z[here]) / cm, inside[there] & inside[here]
        both[np.abs(mesh) > 3.5] = 0
        extra = slope[..., k] - mesh
        wanted.append(np.where(np.abs(extra) < 0.02, 0, extra) * both * cm)
        both += 1e-4
        both[np.s_[:, -1] if axis else np.s_[-1]] = 0
        weights.append(both)
    hold = 1 / (REACH * RES) ** 2

    def back(p, q):
        r = -p - q
        r[:, 1:] += p[:, :-1]
        r[1:] += q[:-1]
        return r

    def apply(d):
        p, q = np.zeros_like(d), np.zeros_like(d)
        p[:, :-1], q[:-1] = d[:, 1:] - d[:, :-1], d[1:] - d[:-1]
        return back(weights[0] * p, weights[1] * q) + hold * d

    h, w = z.shape
    even = (2 - 2 * np.cos(np.pi * np.arange(h) / h))[:, None] + (2 - 2 * np.cos(np.pi * np.arange(w) / w))[None] + hold
    ease = lambda r: idctn(dctn(r, norm="ortho") / even, norm="ortho")
    left = back(weights[0] * wanted[0], weights[1] * wanted[1]).astype(float)
    out, start = np.zeros_like(left), np.linalg.norm(left)
    step = ease(left)
    size = (left * step).sum()
    for _ in range(150):
        if np.linalg.norm(left) <= 2e-3 * start:
            break
        pushed = apply(step)
        share = size / (step * pushed).sum()
        out += share * step
        left -= share * pushed
        eased = ease(left)
        size, last = (left * eased).sum(), size
        step = eased + size / last * step
    return out


def turning(normal, depth, inside, reach):
    """Degrees that the surface turns over 2 * ``reach`` pixels, the most of four directions. A deep step counts as a sharp turn."""
    out = np.zeros(depth.shape, np.float32)
    z, slant = np.where(inside, depth, -9), int(reach * 0.7)
    for move in ((0, reach), (reach, 0), (slant, slant), (slant, -slant)):
        other = -move[0], -move[1]
        one, two = (np.roll(normal, m, (0, 1)) for m in (move, other))
        angle = np.degrees(np.arccos(np.clip((one * two).sum(-1), -1, 1)))
        step = np.abs(np.roll(z, move, (0, 1)) - np.roll(z, other, (0, 1)))
        both = np.roll(inside, move, (0, 1)) & np.roll(inside, other, (0, 1))
        out = np.maximum(out, np.where(both, np.maximum(angle, np.where(step > STEP_CM, 60, 0)), 0))
    return out


def joined(label, turn, limit):
    """``label`` (0 outside) with faces joined, the flattest border first, until every border turns more than ``limit`` degrees."""
    count = label.max() + 1
    beside = [{} for _ in range(count)]
    for a, b, t in ((label[1:], label[:-1], np.maximum(turn[1:], turn[:-1])), (label[:, 1:], label[:, :-1], np.maximum(turn[:, 1:], turn[:, :-1]))):
        meet = (a != b) & (a > 0) & (b > 0)
        pairs, at = np.unique(np.minimum(a[meet], b[meet]) * count + np.maximum(a[meet], b[meet]), return_inverse=True)
        for pair, total, n in zip(pairs, np.bincount(at, t[meet]), np.bincount(at)):
            i, k = divmod(int(pair), count)
            border = beside[i].setdefault(k, [0, 0])
            border[0], border[1] = border[0] + total, border[1] + n
            beside[k][i] = border
    area, now = np.bincount(label.ravel(), minlength=count).astype(float), np.arange(count)
    cost = lambda i, k: beside[i][k][0] / beside[i][k][1] * min(1, (min(area[i], area[k]) / TINY) ** 0.5)
    queue = [(cost(i, k), i, k) for i in range(count) for k in beside[i] if i < k]
    heapq.heapify(queue)
    while queue and queue[0][0] <= limit:
        value, i, k = heapq.heappop(queue)
        if k not in beside[i] or abs(cost(i, k) - value) > 1e-6:
            continue
        if area[i] < area[k]:
            i, k = k, i
        now[now == k] = i
        area[i] += area[k]
        for other, border in beside[k].items():
            del beside[other][k]
            if other != i:
                old = beside[i].get(other, [0, 0])
                beside[i][other] = beside[other][i] = [border[0] + old[0], border[1] + old[1]]
        beside[k] = {}
        for other in beside[i]:
            heapq.heappush(queue, (cost(i, other), min(i, other), max(i, other)))
    return now[label]


def evened(label, piece, reach):
    """``label`` (0 outside) with smooth borders: every pixel goes to the face of its own piece that fills most of its surroundings."""
    from scipy import ndimage as nd
    best, out = np.zeros(label.shape, np.float32), label.copy()
    for i, box in enumerate(nd.find_objects(label), 1):
        if box is None:
            continue
        box = tuple(slice(max(s.start - 4 * reach, 0), s.stop + 4 * reach) for s in box)
        own = label[box] == i
        share = nd.gaussian_filter(own.astype(np.float32), reach)
        more = (share > best[box]) & (piece[box] == piece[box][own][0])
        best[box][more], out[box][more] = share[more], i
    return out


def layered(depth, added, face, piece, inside, borders, sunk):
    """Faces as layers of depth: all that lies between two ``borders`` (cm) is one layer. A face that the normal map sinks (raises) more than ``sunk`` cm
    against what surrounds it goes one layer down (up). Returns the face numbers and the layer of each pixel, 0 (far) to 1 (near)."""
    from scipy import ndimage as nd
    layer = np.digitize(nd.median_filter(np.where(inside, depth, -9), 2 * EVEN + 1), borders)
    # A border that nearly follows the edge of a face is drawn on that edge.
    votes = np.bincount(face[inside] * (len(borders) + 1) + layer[inside], minlength=(face.max() + 1) * (len(borders) + 1)).reshape(-1, len(borders) + 1)
    whole = votes.max(1) > WHOLE * np.maximum(votes.sum(1), 1)
    layer = np.where(inside & whole[face], votes.argmax(1)[face], layer)
    moved = np.zeros_like(layer)
    for i, box in enumerate(nd.find_objects(face), 1):
        if box is None:
            continue
        box = tuple(slice(max(s.start - 8 * RES, 0), s.stop + 8 * RES) for s in box)
        own = face[box] == i
        ring = nd.binary_dilation(own, iterations=6 * RES) & ~own & (piece[box] == piece[box][own][0])
        # A step in the mesh is a layer already. What is left must be closed in on most sides.
        ring &= np.abs(depth[box] - np.median(depth[box][own])) < 0.3
        if own.sum() < TINY or ring.sum() < 0.5 * (nd.binary_dilation(own, iterations=6 * RES) & ~own).sum():
            continue
        step = added[box][own].mean() - added[box][ring].mean()
        if abs(step) > sunk:
            moved[box][own] = np.sign(step)
    layer = np.clip(layer + moved, 0, len(borders))
    out, count = np.zeros_like(face), 0
    for p in np.unique(piece[inside]):
        for k in np.unique(layer[inside & (piece == p)]):
            found, n = nd.label(inside & (piece == p) & (layer == k))
            out[found > 0] = found[found > 0] + count
            count += n
    return evened(out, piece, EVEN), layer / len(borders)


def relief(folder, patterns, moved, canvas, spec, clip=(-1e9, 1e9), from_cm=-1e9):
    """Face number (-1 outside), depth with the enlarged relief (cm), steel mask, and the canvas place of the corner. RES pixels per canvas px."""
    from scipy import ndimage as nd
    depth, normal, color, piece, corner = draw(surfaces(folder, patterns), moved, canvas, clip, from_cm)
    inside = np.isfinite(depth)
    piece[inside] = np.unique(piece[inside], return_inverse=True)[1]
    dull = inside & (color[..., 0] - color[..., 2] < spec.get("steel", -1) * color.max(-1))
    steel = inside & (np.bincount(piece[inside], dull[inside]) / np.bincount(piece[inside]) > 0.5)[piece]
    smooth = np.stack([nd.gaussian_filter(normal[..., k], 1.2) for k in range(3)], -1)
    smooth /= np.maximum(np.linalg.norm(smooth, axis=2), 1e-6)[..., None]
    limit = spec.get("turn", TURN)
    turn = turning(smooth, depth, inside, 3)
    label, count = np.zeros(inside.shape, int), 0
    for i, box in enumerate(nd.find_objects(piece + 1)):
        part = piece[box] == i
        core, _ = nd.label(nd.binary_opening(part & (turn[box] < limit * 0.6)))
        core[np.bincount(core.ravel())[core] < 60] = 0
        if not core.any():                                  # too bent or too small for a core of its own
            core = part.astype(int)
        outside = core.max() + 1
        flood = nd.watershed_ift(np.clip(turn[box] * 2, 0, 250).astype(np.uint8), np.where(part, core, outside).astype(np.int32))
        # Water that came in from the outside leaves the rim without a face: it takes the nearest one.
        flood = flood[tuple(nd.distance_transform_edt(~part | (flood == outside), return_distances=False, return_indices=True))]
        label[box][part] = flood[part] + count
        count += outside
    label = np.unique(np.where(inside, label + 1, 0), return_inverse=True)[1].reshape(inside.shape)
    turn = turning(smooth, depth, inside, 4)
    turn[(nd.maximum_filter(piece, 3) != nd.minimum_filter(piece, 3)) & inside] = 90
    label = evened(joined(label, turn, limit), piece, EVEN)
    added = height(depth, normal, inside)
    if "layers" in spec:
        label, high = layered(depth, added, label, piece, inside, spec["layers"], spec.get("sunk", SUNK_CM))
    else:
        high = np.where(inside, depth, 0) + RELIEF_GAIN * added
    return np.where(inside, label, -1), high, steel, corner
