"""Shared geometry/IO for the low-poly workflow. numpy + stdlib only (also runs in Blender's Python).

Canonical space everywhere: X = vehicle left/right, front = -Y, Z = up, metres of the source.
A mesh is a dict: v (n,3) float, f (m,3) int triangles, c (m,3) sRGB 0..255 per face.
"""
import base64
import hashlib
import json
import struct
import sys
import zlib
from pathlib import Path

import numpy as np

HERE = Path(__file__).resolve().parent


def read_json(path):
    return json.loads(Path(path).read_text(encoding="utf-8"))


def write_json(path, value):
    Path(path).parent.mkdir(parents=True, exist_ok=True)
    Path(path).write_text(json.dumps(value, ensure_ascii=False, indent=1) + "\n", encoding="utf-8")


def sha256(path):
    h = hashlib.sha256()
    with open(path, "rb") as s:
        for b in iter(lambda: s.read(1 << 20), b""):
            h.update(b)
    return h.hexdigest()


# ---------------------------------------------------------------- basic geometry
def mesh(v, f, c=None):
    v, f = np.asarray(v, float).reshape(-1, 3), np.asarray(f, int).reshape(-1, 3)
    c = np.full((len(f), 3), 128) if c is None else np.broadcast_to(np.asarray(c), (len(f), 3)).copy()
    return {"v": v, "f": f, "c": c.astype(int)}


def join(items):
    items = [m for m in items if len(m["f"])]
    if not items:
        return mesh([], [])
    off = np.cumsum([0] + [len(m["v"]) for m in items[:-1]])
    return {"v": np.vstack([m["v"] for m in items]), "f": np.vstack([m["f"] + o for m, o in zip(items, off)]),
            "c": np.vstack([m["c"] for m in items])}


def subset(m, faces):
    f = m["f"][faces]
    used, inv = np.unique(f.ravel(), return_inverse=True)
    return {"v": m["v"][used], "f": inv.reshape(-1, 3), "c": m["c"][faces]}


def normals_areas(m):
    t = m["v"][m["f"]]
    n = np.cross(t[:, 1] - t[:, 0], t[:, 2] - t[:, 0])
    l = np.linalg.norm(n, axis=1)
    return n / np.maximum(l, 1e-15)[:, None], l / 2


def weld(m, tol=1e-4):
    _, first, inv = np.unique(np.round(m["v"] / tol).astype(np.int64), axis=0, return_index=True, return_inverse=True)
    f = inv.reshape(-1)[m["f"]]
    ok = (f[:, 0] != f[:, 1]) & (f[:, 1] != f[:, 2]) & (f[:, 0] != f[:, 2])
    return {"v": m["v"][first], "f": f[ok], "c": m["c"][ok]}, np.flatnonzero(ok)


def shells(m, tol=1e-4):
    """Connected components after welding: list of face-index arrays into m, largest area first."""
    w, keep = weld(m, tol)
    label = np.arange(len(w["v"]))
    f = w["f"]
    while True:                                 # min-label propagation with pointer jumping
        low = label[f].min(1)
        new = label.copy()
        for k in range(3):
            np.minimum.at(new, f[:, k], low)
        new = new[new]
        if (new == label).all():
            break
        label = new
    face = label[f[:, 0]]
    order = np.argsort(face, kind="stable")
    parts = np.split(order, np.flatnonzero(np.diff(face[order])) + 1)
    _, area = normals_areas(w)
    return [keep[p] for p in sorted(parts, key=lambda p: -area[p].sum())]


def sample(m, n, seed=0):
    r = np.random.default_rng(seed)
    nn, a = normals_areas(m)
    pick = r.choice(len(a), n, p=a / a.sum())
    b = r.dirichlet([1, 1, 1], n)
    return (m["v"][m["f"][pick]] * b[:, :, None]).sum(1), nn[pick], pick


def nearest(a, b, cell=.12):
    """Distance and index of the closest b for each a (chunked brute force)."""
    d, j = np.empty(len(a)), np.empty(len(a), int)
    b32 = b.astype(np.float32)
    bb = (b32 ** 2).sum(1)
    for s in range(0, len(a), 2000):
        q = a[s:s + 2000].astype(np.float32)
        e = (q ** 2).sum(1)[:, None] + bb - 2 * q @ b32.T
        j[s:s + 2000] = k = e.argmin(1)
        d[s:s + 2000] = np.linalg.norm(a[s:s + 2000] - b[k], axis=1)
    return d, j


def obb(v):
    """Oriented box: tries world axes first, PCA only when clearly tighter. -> centre, axes(rows), size."""
    best = None
    c0 = v.mean(0)
    _, _, pca = np.linalg.svd(v - c0, full_matrices=False) if len(v) > 3 else (0, 0, np.eye(3))
    # yaw / pitch / roll-only frames cover almost every bolted-on vehicle part
    frames = [np.eye(3)]
    for ax in range(3):
        o = [i for i in range(3) if i != ax]
        q = v[:, o] - v[:, o].mean(0)
        _, _, w = np.linalg.svd(q, full_matrices=False)
        R = np.eye(3)
        R[np.ix_(o, o)] = w
        frames.append(R)
    frames.append(pca)
    for R in frames:
        if np.linalg.det(R) < 0:
            R = R * np.array([[1], [1], [-1]])
        p = v @ R.T
        lo, hi = p.min(0), p.max(0)
        vol = np.prod(hi - lo + 2e-3)
        if best is None or vol < best[0] * .85:
            best = vol, (lo + hi) / 2 @ R, R, hi - lo
    return best[1:]


# ---------------------------------------------------------------- readers
def load_obj(path, forward="x", up="y"):
    """War Thunder export (Dagor Asset Explorer): keeps group and material per face."""
    sys.path.insert(0, str(HERE.parent / "VehiclePipeline"))
    import pipeline
    raw = pipeline.read_obj(path)
    axes = {"forward": forward, "up": up, "scale": 1}
    v = np.array([pipeline.transform(p, axes) for p in raw["vertices"]])
    tri, owner = [], []
    for i, face in enumerate(raw["faces"]):
        q = face["vertices"]
        for k in range(1, len(q) - 1):
            tri.append((q[0], q[k], q[k + 1]))
            owner.append(i)
    owner = np.array(owner)
    group = np.empty(len(raw["faces"]), object)
    for g in raw["groups"]:
        group[g["faces"]] = g["group"]
    m = mesh(v, tri)
    return m, group[owner], np.array([f["material"] for f in raw["faces"]], object)[owner]


def _png(data):
    """Minimal 8-bit PNG decoder (Blockbench textures: RGB/RGBA/palette, non-interlaced)."""
    pos, idat, plte, trns = 8, b"", None, None
    while pos < len(data):
        n, kind = struct.unpack(">I4s", data[pos:pos + 8])
        body = data[pos + 8:pos + 8 + n]
        pos += n + 12
        if kind == b"IHDR":
            w, h, depth, ctype, _, _, inter = struct.unpack(">IIBBBBB", body)
        elif kind == b"PLTE":
            plte = np.frombuffer(body, np.uint8).reshape(-1, 3)
        elif kind == b"tRNS":
            trns = np.frombuffer(body, np.uint8)
        elif kind == b"IDAT":
            idat += body
    if inter or (depth != 8 and ctype != 3):
        raise ValueError("unsupported PNG")
    ch = {0: 1, 2: 3, 3: 1, 4: 2, 6: 4}[ctype]
    stride, bpp = (w * ch * depth + 7) // 8, max(1, ch * depth // 8)
    raw = np.frombuffer(zlib.decompress(idat), np.uint8).reshape(h, stride + 1)
    out, prev = np.zeros((h, stride), np.uint8), np.zeros(stride, int)
    for y in range(h):
        kind, line = raw[y, 0], raw[y, 1:].astype(int)
        if kind == 2:
            line = (line + prev) & 255
        elif kind:
            for x in range(stride):
                a = line[x - bpp] if x >= bpp else 0
                b, c = prev[x], prev[x - bpp] if x >= bpp else 0
                if kind == 1:
                    p = a
                elif kind == 3:
                    p = (a + b) // 2
                else:
                    pa, pb, pc = abs(b - c), abs(a - c), abs(a + b - 2 * c)
                    p = a if pa <= pb and pa <= pc else b if pb <= pc else c
                line[x] = (line[x] + p) & 255
        out[y] = prev = line
    if ctype == 3:
        idx = np.unpackbits(out, axis=1).reshape(h, -1, depth)[:, :w] @ (1 << np.arange(depth)[::-1]) if depth < 8 else out
        a = np.full(len(plte), 255, np.uint8)
        if trns is not None:
            a[:len(trns)] = trns
        return np.dstack([plte[idx], a[idx]])
    out = out.reshape(h, w, ch)
    if ch == 4:
        return out
    if ch == 3:
        return np.dstack([out, np.full((h, w), 255, np.uint8)])
    return np.dstack([out[..., 0]] * 3 + [out[..., 1] if ch == 2 else np.full((h, w), 255, np.uint8)])


def load_gltf(path, turn=True):
    """-> list of parts {name, path, v, f, c, uvdens, local}. Face colour = dominant texel of the face.

    glTF is Y up. turn=True maps a -Z-facing model (Blockbench "north") to front -Y.
    turn=False maps a +Z-facing model.  Handles .gltf (embedded/external) and .glb.
    """
    path = Path(path)
    raw = path.read_bytes()
    blob = None
    if raw[:4] == b"glTF":
        n = struct.unpack("<I", raw[12:16])[0]
        g = json.loads(raw[20:20 + n])
        blob = raw[28 + n:]
    else:
        g = json.loads(raw)

    def uri(u):
        return base64.b64decode(u.split(",", 1)[1]) if u.startswith("data:") else (path.parent / u).read_bytes()
    buf = [uri(b["uri"]) if "uri" in b else blob for b in g["buffers"]]
    kinds = {5120: np.int8, 5121: np.uint8, 5122: np.int16, 5123: np.uint16, 5125: np.uint32, 5126: np.float32}
    width = {"SCALAR": 1, "VEC2": 2, "VEC3": 3, "VEC4": 4, "MAT4": 16}

    def acc(i):
        a = g["accessors"][i]
        b = g["bufferViews"][a["bufferView"]]
        t, w = np.dtype(kinds[a["componentType"]]), width[a["type"]]
        start, step = b.get("byteOffset", 0) + a.get("byteOffset", 0), b.get("byteStride", t.itemsize * w)
        if step == t.itemsize * w:
            return np.frombuffer(buf[b["buffer"]], t, a["count"] * w, start).reshape(-1, w)
        q = np.frombuffer(buf[b["buffer"]], np.uint8, step * (a["count"] - 1) + t.itemsize * w, start)
        return np.lib.stride_tricks.as_strided(q, (a["count"], t.itemsize * w), (step, 1)).copy().view(t)
    images = []
    for im in g.get("images", []):
        if "uri" in im:
            images.append(_png(uri(im["uri"])))
        else:
            b = g["bufferViews"][im["bufferView"]]
            images.append(_png(buf[b["buffer"]][b.get("byteOffset", 0):b.get("byteOffset", 0) + b["byteLength"]]))

    def local(n):
        if "matrix" in n:
            return np.array(n["matrix"], float).reshape(4, 4).T
        x, y, z, w = n.get("rotation", [0, 0, 0, 1])
        R = np.array([[1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
                      [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
                      [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]])
        m = np.eye(4)
        m[:3, :3] = R * np.array(n.get("scale", [1, 1, 1]))
        m[:3, 3] = n.get("translation", [0, 0, 0])
        return m
    S = np.array([[-1, 0, 0], [0, 0, 1], [0, 1, 0]] if turn else [[1, 0, 0], [0, 0, -1], [0, 1, 0]], float)
    bary = np.random.default_rng(0).dirichlet([1, 1, 1], 16)
    out = []

    def walk(i, parent, trail):
        n = g["nodes"][i]
        M = parent @ local(n)
        name = f"{i}:{n.get('name', '')}"
        if "mesh" in n:
            items, dens = [], []
            for p in g["meshes"][n["mesh"]]["primitives"]:
                v = acc(p["attributes"]["POSITION"]).astype(float)
                f = (acc(p["indices"]) if "indices" in p else np.arange(len(v))).reshape(-1, 3).astype(int)
                mat = g["materials"][p["material"]] if "material" in p else {}
                pbr = mat.get("pbrMetallicRoughness", {})
                base = np.array(pbr.get("baseColorFactor", [1, 1, 1, 1])[:3], float)
                base = np.where(base <= .0031308, base * 12.92, 1.055 * np.maximum(base, 1e-9) ** (1 / 2.4) - .055) * 255
                c = np.tile(np.round(base), (len(f), 1))
                w = (np.c_[v, np.ones(len(v))] @ M.T)[:, :3] @ S.T
                q = mesh(w, f, c)
                q["uv"], q["im"] = np.zeros((len(f), 3, 2)), np.full(len(f), -1)
                if "baseColorTexture" in pbr and "TEXCOORD_0" in p["attributes"]:
                    k = g["textures"][pbr["baseColorTexture"]["index"]]["source"]
                    im = images[k]
                    h, wd = im.shape[:2]
                    uv = acc(p["attributes"]["TEXCOORD_0"]).astype(float)[f]
                    q["uv"], q["im"] = uv * [wd, h], np.full(len(f), k)
                    s = np.einsum("kb,fbd->fkd", bary, uv)
                    px = im[np.clip((s[..., 1] * h).astype(int), 0, h - 1), np.clip((s[..., 0] * wd).astype(int), 0, wd - 1), :3]
                    code = px.astype(int) @ [65536, 256, 1]
                    dom = np.array([np.bincount(np.unique(r, return_inverse=True)[1]).argmax() for r in code])
                    top = np.array([np.unique(r)[d] for r, d in zip(code, dom)])
                    q["c"] = np.c_[top >> 16, top >> 8 & 255, top & 255]
                    e1, e2 = uv[:, 1] - uv[:, 0], uv[:, 2] - uv[:, 0]
                    ua = abs(e1[:, 0] * e2[:, 1] - e1[:, 1] * e2[:, 0]) / 2 * h * wd
                    _, a = normals_areas(q)
                    dens.append(np.c_[np.sqrt(ua / np.maximum(a, 1e-12)), a, (code != code[:, :1]).any(1)])
                items.append(q)
            m = join(items)
            m["uv"], m["im"], m["images"] = np.concatenate([q["uv"] for q in items]), np.concatenate([q["im"] for q in items]), images
            m.update(name=name, path=trail, uvdens=np.vstack(dens) if dens else None, scale=1)
            out.append(m)
        for k in n.get("children", []):
            walk(k, M, trail + [n.get("name", str(i))])
    for r in g["scenes"][g.get("scene", 0)]["nodes"]:
        walk(r, np.eye(4), [])
    return out


# ---------------------------------------------------------------- charts, pixels, model files
def charts(m, angle=7):
    """Coplanar connected face patches. -> list of (face indices, unit normal)"""
    w, keep = weld(m, 1e-5)
    n, a = normals_areas(w)
    edges = {}
    for i, t in enumerate(w["f"]):
        for k in range(3):
            edges.setdefault(tuple(sorted((t[k], t[(k + 1) % 3]))), []).append(i)
    near = [[] for _ in w["f"]]
    for e in edges.values():
        if len(e) == 2:
            near[e[0]].append(e[1])
            near[e[1]].append(e[0])
    cos, done, out = np.cos(np.radians(angle)), np.zeros(len(n), bool), []
    for s in np.argsort(-a, kind="stable"):
        if done[s]:
            continue
        done[s], stack, got = True, [s], [s]
        while stack:
            for j in near[stack.pop()]:
                if not done[j] and n[j] @ n[s] > cos:
                    done[j] = True
                    stack.append(j)
                    got.append(j)
        out.append((keep[np.array(got)], n[s]))
    return out


def frame(n):
    """Pixel axes of a face: u horizontal, v up the slope. World aligned so neighbours share a pixel grid."""
    n = n / np.linalg.norm(n)
    if abs(n[2]) > .95:
        u, v = np.array([1., 0, 0]), np.array([0, 1., 0])
        v = v - n * (v @ n)
        v /= np.linalg.norm(v)
        return np.cross(v, n), v
    u = np.cross([0, 0, 1.], n)
    u /= np.linalg.norm(u)
    return u, np.cross(n, u)


def make_charts(m, px, angle=7):
    out = []
    for faces, n in charts(m, angle):
        u, v = frame(n)
        t = m["v"][m["f"][faces]]
        uv = np.stack([t @ u, t @ v], -1) / px
        lo = np.floor(uv.reshape(-1, 2).min(0) + 1e-6)
        size = np.maximum(1, np.ceil(uv.reshape(-1, 2).max(0) - lo - 1e-6)).astype(int)
        out.append({"faces": faces, "n": n, "u": u, "v": v, "lo": lo, "size": size, "uv": uv - lo,
                    "off": float((t.reshape(-1, 3) @ n).mean()), "area": normals_areas({"v": m["v"], "f": m["f"][faces]})[1].sum()})
    return out


def texel_points(ch, px):
    w, h = ch["size"]
    x, y = np.meshgrid(np.arange(w) + .5, np.arange(h) + .5)
    q = (np.stack([x, y], -1) + ch["lo"]) * px
    return q[..., :1] * ch["u"] + q[..., 1:] * ch["v"] + ch["off"] * ch["n"]




def rebake(v, f, look, spec):
    """Re-chart any mesh on the shared pixel grid. look(face, bary) -> [ramp, tone]; one call per texel."""
    m, out = mesh(v, f), []
    for ch in make_charts(m, spec["px"], spec["chart_angle"]):
        w, h = ch["size"]
        x, y = np.meshgrid(np.arange(w) + .5, np.arange(h) + .5)
        q = np.stack([x, y], -1).reshape(-1, 1, 2)
        a, b, c = ch["uv"][:, 0], ch["uv"][:, 1], ch["uv"][:, 2]
        den = (b[:, 1] - c[:, 1]) * (a[:, 0] - c[:, 0]) + (c[:, 0] - b[:, 0]) * (a[:, 1] - c[:, 1])
        den = np.where(abs(den) < 1e-9, 1e-9, den)
        l0 = ((b[:, 1] - c[:, 1]) * (q[..., 0] - c[:, 0]) + (c[:, 0] - b[:, 0]) * (q[..., 1] - c[:, 1])) / den
        l1 = ((c[:, 1] - a[:, 1]) * (q[..., 0] - c[:, 0]) + (a[:, 0] - c[:, 0]) * (q[..., 1] - c[:, 1])) / den
        L = np.stack([l0, l1, 1 - l0 - l1], -1)
        best = np.minimum(L.min(-1), 0).argmax(1)       # containing triangle, or the closest one for border texels
        B = np.clip(L[np.arange(len(best)), best], 0, 1)
        B /= B.sum(1, keepdims=True)
        px = [look(int(ch["faces"][i]), t) for i, t in zip(best, B)]
        out.append({"n": np.round(ch["n"], 5).tolist(), "f": m["f"][ch["faces"]].tolist(), "uv": np.round(ch["uv"], 3).tolist(),
                    "px": [px[r * w:(r + 1) * w] for r in range(h)]})
    return out


def part_faces(p):
    return np.array([t for c in p["charts"] for t in c["f"]], int)


def model_mesh(model, keep=lambda p: True):
    return join([mesh(p["v"], part_faces(p)) for p in model["parts"] if keep(p)])


def png(rgba):
    h, w = rgba.shape[:2]
    raw = np.c_[np.zeros((h, 1), np.uint8), rgba.reshape(h, -1)].tobytes()

    def chunk(k, b):
        return struct.pack(">I", len(b)) + k + b + struct.pack(">I", zlib.crc32(k + b))
    return b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 6, 0, 0, 0)) + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b"")


def pack(sizes):
    """Shelf packing with 1px gutters -> positions, atlas side"""
    order = sorted(range(len(sizes)), key=lambda i: (-sizes[i][1], -sizes[i][0]))
    side = 64
    while True:
        pos, x, y, shelf = {}, 1, 1, 0
        for i in order:
            w, h = sizes[i]
            if x + w + 1 > side:
                x, y, shelf = 1, y + shelf + 1, 0
            if x + w + 1 > side or y + h + 1 > side:
                break
            pos[i] = (x, y)
            x, shelf = x + w + 1, max(shelf, h)
        else:
            return pos, side
        side *= 2


def export_glb(path, model, spec):
    """One nearest-filtered atlas, one node per part, rig empties as parents. Blockbench opens this directly."""
    pal = spec["palette"]
    every = [(p, c) for p in model["parts"] for c in p["charts"]]
    pos, side = pack([(len(c["px"][0]), len(c["px"])) for _, c in every])
    atlas = np.zeros((side, side, 4), np.uint8)
    for i, (p, c) in enumerate(every):
        x, y = pos[i]
        a = np.array([[pal[t[0]][t[1]] + [255] for t in row] for row in c["px"]], np.uint8)[::-1]
        h, w = a.shape[:2]
        atlas[y - 1:y + h + 1, x - 1:x + w + 1] = np.pad(a, ((1, 1), (1, 1), (0, 0)), "edge")
        c["_uv"] = (x, y, h)
    blob, views, accs, meshes, nodes = b"", [], [], [], []

    def add(a, kind, target=None):
        nonlocal blob
        b = a.tobytes()
        views.append({"buffer": 0, "byteOffset": len(blob), "byteLength": len(b), **({"target": target} if target else {})})
        blob += b + b"\0" * (-len(b) % 4)
        accs.append({"bufferView": len(views) - 1, "componentType": 5126 if a.dtype == np.float32 else 5125, "count": len(a) if a.ndim > 1 else a.size, "type": kind,
                     **({"min": a.min(0).tolist(), "max": a.max(0).tolist()} if kind == "VEC3" else {})})
        return len(accs) - 1

    def up(v):                      # canonical (front -Y, Z up) -> glTF, front -Z like the Blockbench reference
        v = np.asarray(v, float)
        return np.stack([-v[..., 0], v[..., 2], v[..., 1]], -1)
    rigs = {r["id"]: r for r in model.get("rigs", [])}
    index, kids = {}, {}
    for r in rigs.values():
        index[r["id"]] = len(nodes)
        nodes.append({"name": r["id"]})
    for r in rigs.values():
        o = up(r["pivot"]) - (up(rigs[r["parent"]]["pivot"]) if r.get("parent") else 0)
        nodes[index[r["id"]]]["translation"] = o.tolist()
        if r.get("parent"):
            kids.setdefault(r["parent"], []).append(index[r["id"]])
    for p in model["parts"]:
        V, N, T = [], [], []
        v = np.array(p["v"], float)
        for c in p["charts"]:
            x, y, h = c["_uv"]
            t = v[np.array(c["f"])]
            n = np.tile(c["n"], (len(t), 1))        # one normal per flat patch: snapping cannot show as creases
            uv = np.array(c["uv"], float)
            V.append(t.reshape(-1, 3)); N.append(np.repeat(n, 3, 0))
            T.append(np.stack([x + uv[..., 0], y + h - uv[..., 1]], -1).reshape(-1, 2) / side)
            del c["_uv"]
        rig = p.get("rig")
        V = up(np.vstack(V)) - (up(rigs[rig]["pivot"]) if rig in rigs else 0)
        prim = {"attributes": {"POSITION": add(V.astype(np.float32), "VEC3", 34962), "NORMAL": add(up(np.vstack(N)).astype(np.float32), "VEC3", 34962),
                               "TEXCOORD_0": add(np.vstack(T).astype(np.float32), "VEC2", 34962)},
                "indices": add(np.arange(len(V), dtype=np.uint32), "SCALAR", 34963), "material": 0}
        meshes.append({"name": p["id"], "primitives": [prim]})
        if rig in rigs:
            kids.setdefault(rig, []).append(len(nodes))
        nodes.append({"name": p["id"], "mesh": len(meshes) - 1, "extras": {k: p[k] for k in ("role", "group", "op") if k in p}})
    for k, c in kids.items():
        nodes[index[k]]["children"] = c
    child = {c for k in kids.values() for c in k}
    img = png(atlas)
    views.append({"buffer": 0, "byteOffset": len(blob), "byteLength": len(img)})
    blob += img + b"\0" * (-len(img) % 4)
    g = {"asset": {"version": "2.0", "generator": "Helodrace LowPolyPipeline"}, "scene": 0, "scenes": [{"nodes": [i for i in range(len(nodes)) if i not in child]}],
         "nodes": nodes, "meshes": meshes, "accessors": accs, "bufferViews": views, "buffers": [{"byteLength": len(blob)}],
         "images": [{"bufferView": len(views) - 1, "mimeType": "image/png"}], "samplers": [{"magFilter": 9728, "minFilter": 9728}],
         "textures": [{"source": 0, "sampler": 0}],
         "materials": [{"name": spec["name"], "doubleSided": True, "pbrMetallicRoughness": {"baseColorTexture": {"index": 0}, "metallicFactor": 0, "roughnessFactor": 1}}]}
    j = json.dumps(g, separators=(",", ":")).encode()
    j += b" " * (-len(j) % 4)
    Path(path).write_bytes(struct.pack("<4sII", b"glTF", 2, 28 + len(j) + len(blob)) + struct.pack("<I4s", len(j), b"JSON") + j + struct.pack("<I4s", len(blob), b"BIN\0") + blob)
    return side


def write_model(path, model):
    """Model file: json, pixel rows stored compactly as 'ramp-letter+index' strings."""
    def enc(c):
        return {**c, "px": [" ".join(f"{t[0]}:{t[1]}" for t in row) if len({tuple(t) for t in row}) > 1 else f"{row[0][0]}:{row[0][1]}*{len(row)}" for row in c["px"]]}
    out = {**model, "parts": [{**p, "charts": [enc(c) for c in p["charts"]]} for p in model["parts"]]}
    Path(path).parent.mkdir(parents=True, exist_ok=True)
    Path(path).write_text(json.dumps(out, ensure_ascii=False, separators=(",", ":")).replace('{"id":', '\n{"id":') + "\n", encoding="utf-8")


def read_model(path):
    def row(s):
        def t(x):
            a, b = x.split(":")
            return [a, int(b)]
        if "*" in s:
            a, n = s.split("*")
            return [t(a)] * int(n)
        return [t(x) for x in s.split(" ")]
    m = read_json(path)
    for p in m["parts"]:
        for c in p["charts"]:
            c["px"] = [row(r) for r in c["px"]]
    return m
