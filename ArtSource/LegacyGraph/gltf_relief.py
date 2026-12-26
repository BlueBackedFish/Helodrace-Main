"""Faces of a glTF part as its normal maps show them.

Game models keep many steps, rims and sunk panels in the normal map alone, so the mesh cannot tell where one face ends. This module draws the
right side of the part, turns the surface of the mesh by the normal map, and cuts it into faces along the lines where that surface turns or steps.
The height that the normal map stands for is added up from its slopes and joined to the depth of the mesh, enlarged by RELIEF_GAIN because it is
mostly under a millimetre. A pin, a cover or a button is a loose piece of the mesh: no face runs from one piece into another, and the color texture
tells whether a piece is bare steel or painted aluminum.

gltf_parts.py calls ``relief`` for parts with "relief": {...} in gltf_map.json:
    "turn": degrees        the surface must turn at least this much for a border (TURN)
    "features": [{"name", "at": [[x, y], ...], "tone": 0..1}, ...]   the part taken apart by hand: every feature of the real gun (a rail, a boss, a pin) with the surfaces
                           of the mesh it is made of, each named by a canvas point on it, and its one tone. Surfaces that are not listed join the feature they
                           border on most. With "from": "piece" a point names a whole loose piece of the mesh (a pin, a screw), with "from": "bumps"
                           a face of the normal map, for what the mesh does not have.
                           "area": [[[x, y], ...], ...] are canvas polygons that the feature takes over last, to straighten a border by hand.
                           ("range_cm" is then [0, 1] and "contrast" 0)
    "steel": saturation    a piece is steel if most of its colors are duller than this (left out: the part is of one material)
"""
import glob
import heapq
import json
import os
import re

import numpy as np
from PIL import Image, ImageDraw

from dimensions import SCALE_PX_PER_CM

RES = 2                 # pixels per canvas px
TURN = 14               # degrees
STEP_CM = 0.12          # a jump of the mesh this deep is a border too
RELIEF_GAIN = 8
REACH = 60              # canvas px: how far the slopes of the normal map are trusted to add up
EVEN = 3                # pixels: how far the borders are smoothed
FACET = 9               # degrees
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


def facets(parts):
    """Number of the flat or evenly bent surface that each triangle belongs to, per primitive: grown from the largest triangle over neighbours within
    FACET degrees of the surface so far. Triangles that face away from the viewer get -1."""
    out, count = [], 0
    for (v, normal, *_, tris, _, _), piece in zip(parts, pieces(parts)):
        corner = v[tris]
        up = np.cross(corner[:, 1] - corner[:, 0], corner[:, 2] - corner[:, 0])
        size = np.linalg.norm(up, axis=1)
        up /= np.maximum(size, 1e-12)[:, None]
        up *= np.where((up * normal[tris].mean(1)).sum(1) < 0, -1, 1)[:, None]
        spot = np.unique(np.round(v, 3), axis=0, return_inverse=True)[1].reshape(-1)[tris]
        beside = {}
        for i, (a, b, c) in enumerate(spot.tolist()):
            for edge in ((a, b), (b, c), (c, a)):
                beside.setdefault((min(edge), max(edge)), []).append(i)
        near = [[k for edge in ((a, b), (b, c), (c, a)) for k in beside[min(edge), max(edge)] if k != i] for i, (a, b, c) in enumerate(spot.tolist())]
        seen, number, close = -up[:, 0] > 0.05, np.full(len(tris), -1), np.cos(np.radians(FACET))
        for first in np.argsort(-size):
            if number[first] >= 0 or not seen[first]:
                continue
            number[first], todo, whole = count, [first], up[first] * size[first]
            while todo:
                for k in near[todo.pop()]:
                    if number[k] < 0 and seen[k] and up[k] @ whole > close * np.linalg.norm(whole):
                        number[k] = count
                        whole = whole + up[k] * size[k]
                        todo.append(k)
            count += 1
        out.append(number)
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
    """Depth (cm, -inf outside), surface normal (canvas right, canvas down, toward the viewer), color, mesh piece and facet (-1 outside) of the right side,
    and the corner's canvas place."""
    flat = []
    for (v, *rest), piece, facet in zip(parts, pieces(parts), facets(parts)):
        x, y = moved(canvas["x0"] + SCALE_PX_PER_CM * v[:, 2], canvas["bore_y"] - SCALE_PX_PER_CM * (v[:, 1] - canvas["bore_y_cm"]))
        flat.append((x, y, canvas["middle_cm"] - v[:, 0], v[:, 2], piece, facet, *rest))
    x0, y0 = (int(np.floor(min(p[k].min() for p in flat))) - 4 for k in (0, 1))
    x1, y1 = (int(np.ceil(max(p[k].max() for p in flat))) + 4 for k in (0, 1))
    shape = (y1 - y0) * RES, (x1 - x0) * RES
    depth, normal, color = np.full(shape, -np.inf, np.float32), np.zeros(shape + (3,), np.float32), np.zeros(shape + (3,), np.float32)
    owner, side_of = np.full(shape, -1), np.full(shape, -1)
    for px, py, near, forward, piece, facet, up, along, side, uv, tris, bumps, paint in flat:
        px, py = (px - x0) * RES - 0.5, (py - y0) * RES - 0.5
        for t, surface in zip(tris, facet):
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
            owner[box][new], side_of[box][new] = piece[t[0]], surface
            if paint is not None:
                color[box][new] = sample(paint, at)
    return depth, normal / np.maximum(np.linalg.norm(normal, axis=2), 1e-9)[..., None], color, owner, side_of, (x0, y0)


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


def features(wanted, facet, piece, bumps, inside, corner):
    """The number of each pixel's feature (from 1; 0 outside) and its tone."""
    spot = lambda x, y: (int((y - corner[1]) * RES), int((x - corner[0]) * RES))
    out, owner = np.zeros(inside.shape, int), {}
    for i, feature in enumerate(wanted, 1):
        for x, y in () if "from" in feature else feature["at"]:
            surface = facet[spot(x, y)]
            assert surface >= 0 and owner.setdefault(surface, i) == i, "%s: no surface of its own at %g, %g" % (feature["name"], x, y)
    _, small = np.unique(np.where(inside, facet, -2), return_inverse=True)
    small = small.reshape(inside.shape)
    ids = np.unique(np.where(inside, facet, -2))
    now = np.array([owner.get(k, 0) for k in ids])
    a, b = np.concatenate([small[1:].ravel(), small[:, 1:].ravel()]), np.concatenate([small[:-1].ravel(), small[:, :-1].ravel()])
    meet = (a != b) & (ids[a] != -2) & (ids[b] != -2)
    pairs, length = np.unique(np.sort(np.c_[a[meet], b[meet]], axis=1), axis=0, return_counts=True)
    # A surface goes to its own loose piece's features first.
    loose = np.zeros(len(ids), int)
    loose[small] = piece
    length = length * np.where(loose[pairs[:, 0]] == loose[pairs[:, 1]], 1, 0.01)
    while True:
        votes = np.zeros((len(ids), len(wanted) + 1))
        for one, two in (pairs.T, pairs.T[::-1]):
            np.add.at(votes, (one, now[two]), length)
        votes[:, 0] = 0
        votes[now > 0] = 0
        if not votes.any():
            break
        # The surest first: what borders on a feature with the largest share of its rim.
        share = votes.max(1) / np.maximum(votes.sum(1), 1) * (votes.max(1) > 0)
        rows = np.flatnonzero(share >= share.max() - 1e-9)
        now[rows] = votes[rows].argmax(1)
    out = now[small] * inside
    for i, feature in enumerate(wanted, 1):
        if "from" in feature:
            whole = {"piece": piece, "bumps": bumps}[feature["from"]]
            out[np.isin(whole, [whole[spot(x, y)] for x, y in feature["at"]]) & inside] = i
    for i, feature in enumerate(wanted, 1):
        for polygon in feature.get("area", ()):
            mask = Image.new("1", inside.shape[::-1])
            ImageDraw.Draw(mask).polygon([((x - corner[0]) * RES - 0.5, (y - corner[1]) * RES - 0.5) for x, y in polygon], fill=1)
            out[np.array(mask) & inside] = i
    return out, np.array([0] + [f["tone"] for f in wanted], float)[out]


def relief(folder, patterns, moved, canvas, spec, clip=(-1e9, 1e9), from_cm=-1e9):
    """Face number (-1 outside), depth with the enlarged relief (cm), steel mask, and the canvas place of the corner. RES pixels per canvas px."""
    from scipy import ndimage as nd
    depth, normal, color, piece, facet, corner = draw(surfaces(folder, patterns), moved, canvas, clip, from_cm)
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
    if "features" in spec:
        label, high = features(spec["features"], facet, piece, label, inside, corner)
    else:
        high = np.where(inside, depth, 0) + RELIEF_GAIN * height(depth, normal, inside)
    return np.where(inside, label, -1), high, steel, corner
