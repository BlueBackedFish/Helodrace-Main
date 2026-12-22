"""Runs inside Blender: turns source shells into low-poly parts. Called by lowpoly.py, not by hand.

blender -b --factory-startup -P blender_ops.py -- build job.json
"""
import heapq
import re
import sys
from pathlib import Path

import bmesh
import bpy
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

sys.path.insert(0, str(Path(__file__).resolve().parent))
import lp_core as lp  # noqa: E402

RAYS = np.array([(np.cos(a) * r, np.sin(a) * r, z) for i in range(20) for z in [-.35 + 1.33 * (i + .5) / 20]
                 for r in [np.sqrt(max(0, 1 - z * z))] for a in [i * 2.39996]])


def snap(v, step):
    return np.round(np.asarray(v) / step) * step


def to_bm(m):
    b = bmesh.new()
    vs = [b.verts.new(p) for p in m["v"]]
    for t in m["f"]:
        try:
            b.faces.new([vs[i] for i in t])
        except ValueError:
            pass
    return b


def from_bm(b):
    bmesh.ops.triangulate(b, faces=b.faces[:])
    b.verts.index_update()
    m = lp.mesh([v.co[:] for v in b.verts], [[v.index for v in f.verts] for f in b.faces])
    b.free()
    return m


def drop_slivers(m):
    _, a = lp.normals_areas(m)
    return lp.subset(m, np.flatnonzero(a > 1e-6)) if len(a) else m


def orient(m):
    b = to_bm(m)
    bmesh.ops.recalc_face_normals(b, faces=b.faces[:])
    return from_bm(b)


def box(v, step):
    c, R, size = lp.obb(v)
    size = np.maximum(snap(size, step), step)
    if np.allclose(abs(R), np.round(abs(R)), atol=.02):     # axis aligned: snap the faces, not only the size
        lo = snap(c - abs(R.T) @ size / 2, step)
        c = lo + abs(R.T) @ size / 2
    k = np.array([[x, y, z] for x in (-.5, .5) for y in (-.5, .5) for z in (-.5, .5)]) * size
    f = [(0, 1, 3), (0, 3, 2), (4, 6, 7), (4, 7, 5), (0, 4, 5), (0, 5, 1), (2, 3, 7), (2, 7, 6), (0, 2, 6), (0, 6, 4), (1, 5, 7), (1, 7, 3)]
    return orient(lp.mesh(k @ R + c, f))


def segments(spec, diameter):
    return next(n for d, n in spec["segments"] if diameter >= d)


def lathe(v, spec, axis=None):
    """Fit a round part. -> (relative roundness error, mesh)"""
    c, R, size = lp.obb(v)
    best = None
    step = spec["snap"]["primitive"]
    for k in range(3) if axis is None else [axis]:
        o = [i for i in range(3) if i != k]
        if abs(size[o[0]] - size[o[1]]) > .06 * max(size[o]) + .004:
            continue
        p = (v - c) @ R.T
        r = np.hypot(p[:, o[0]], p[:, o[1]])
        rad = r.max()
        a = np.floor((np.arctan2(p[:, o[1]], p[:, o[0]]) + np.pi) / (2 * np.pi) * 12).astype(int) % 12
        rim = np.array([r[a == i].max() if (a == i).any() else 0 for i in range(12)])
        err = (rad - rim).max() / rad
        if best is None or err < best[0]:
            best = err, k, o, p, r, rad
    if best is None:
        return 1, None
    err, k, o, p, r, rad = best
    h = size[k]
    cuts = np.unique(np.round(p[:, k], 4))
    prof = [(z, r[abs(p[:, k] - z) < max(.002, h * .02)].max()) for z in cuts]

    def rdp(q, tol):
        if len(q) < 3:
            return q
        a, b = np.array(q[0]), np.array(q[-1])
        t = [(z - a[0]) / max(b[0] - a[0], 1e-9) for z, _ in q]
        d = [abs(x[1] - (a[1] + s * (b[1] - a[1]))) for x, s in zip(q, t)]
        i = int(np.argmax(d))
        return [q[0], q[-1]] if d[i] < tol else rdp(q[:i + 1], tol)[:-1] + rdp(q[i:], tol)
    tol, full = max(.02, rad * .15), prof
    prof = rdp(full, tol)
    while len(prof) > spec["rings"]:                # fluting, muzzle brakes and hub steps stay a plain silhouette
        tol *= 1.3
        prof = rdp(full, tol)
    n = segments(spec, 2 * rad)
    ang = (np.arange(n) + .5) * 2 * np.pi / n
    grow = 1 / np.cos(np.pi / n) ** .5             # keep the visual diameter of the circle
    V, F = [], []
    z = np.array([q[0] for q in prof])
    if h > 2 * step:
        z = z - z[0]
        z = z * snap(h, step) / h - snap(h, step) / 2
    for zi, (_, ri) in zip(z, prof):
        q = np.zeros((n, 3))
        q[:, k], q[:, o[0]], q[:, o[1]] = zi, np.cos(ang) * ri * grow, np.sin(ang) * ri * grow
        V.append(q)
    for i in range(len(prof) - 1):
        for j in range(n):
            a, b, e, d = i * n + j, i * n + (j + 1) % n, (i + 1) * n + (j + 1) % n, (i + 1) * n + j
            F += [(a, b, e), (a, e, d)]
    for ring in (0, len(prof) - 1):
        F += [(ring * n, ring * n + j, ring * n + j + 1) for j in range(1, n - 1)]
    return err, orient(lp.weld(lp.mesh(np.vstack(V) @ R + c, F), 1e-4)[0])


def hull(v, spec, angle=10):
    b = bmesh.new()
    for p in np.unique(np.round(v, 4), axis=0):
        b.verts.new(p)
    r = bmesh.ops.convex_hull(b, input=b.verts[:])
    bmesh.ops.delete(b, geom=[g for g in set(r["geom_interior"] + r["geom_unused"]) if isinstance(g, bmesh.types.BMVert)], context="VERTS")
    bmesh.ops.dissolve_limit(b, angle_limit=np.radians(angle), verts=b.verts[:], edges=b.edges[:])
    bmesh.ops.remove_doubles(b, verts=b.verts[:], dist=.02)
    return from_bm(b)


def deviation(src_pts, m):
    """How far the source surface is from the replacement (95th percentile)."""
    if not len(m["f"]):
        return 9
    t = BVHTree.FromPolygons([tuple(p) for p in m["v"]], [tuple(map(int, f)) for f in m["f"]])
    return float(np.percentile([t.find_nearest(Vector(p))[3] or 0 for p in src_pts], 95))


def reduce(m, pts, spec, tol, ratios=(.6, .4, .28, .18, .12, .08, .05)):
    """Planar dissolve, then the strongest collapse that stays within tol. Snapped to the shared grid."""
    b = to_bm(lp.weld(m, 5e-4)[0])
    bmesh.ops.remove_doubles(b, verts=b.verts[:], dist=.006)
    bmesh.ops.dissolve_limit(b, angle_limit=np.radians(6), verts=b.verts[:], edges=b.edges[:])
    best = from_bm(b)
    me = bpy.data.meshes.new("t")
    me.from_pydata(best["v"].tolist(), [], best["f"].tolist())
    ob = bpy.data.objects.new("t", me)
    bpy.context.scene.collection.objects.link(ob)
    mod = ob.modifiers.new("d", "DECIMATE")
    lo, hi = m["v"].min(0), m["v"].max(0)
    for ratio in ratios:
        if len(best["f"]) * ratio < 8 and ratio < .6:
            break
        mod.ratio = ratio
        dg = bpy.context.evaluated_depsgraph_get()
        e = ob.evaluated_get(dg).to_mesh()
        e.calc_loop_triangles()
        q = lp.mesh([v.co[:] for v in e.vertices], [t.vertices[:] for t in e.loop_triangles])
        if not len(q["f"]) or deviation(pts, q) > tol or abs(q["v"].min(0) - lo).max() > 2 * tol or abs(q["v"].max(0) - hi).max() > 2 * tol:
            break
        keep = q
        best = keep
    bpy.data.objects.remove(ob)
    best = dict(best, v=snap(best["v"], spec["snap"]["mesh"]))
    return drop_slivers(lp.weld(best, 1e-4)[0])


def planes(m, angle, tol, speck):
    """Greedy merge of neighbouring faces into flat regions. -> region per face, (normal, offset) per region

    Two regions join when one plane keeps all their corners within tol; below `angle` for real faces, any angle for specks.
    """
    n, a = lp.normals_areas(m)
    N, C, A = list(n * a[:, None]), list(m["v"][m["f"]].mean(1) * a[:, None]), list(a)
    pts, live, ver = [set(t) for t in m["f"].tolist()], [True] * len(a), [0] * len(a)
    owner, near, edges = np.arange(len(a)), [set() for _ in a], {}
    for i, t in enumerate(m["f"].tolist()):
        for k in range(3):
            edges.setdefault(tuple(sorted((t[k], t[(k + 1) % 3]))), []).append(i)
    for e in edges.values():
        if len(e) == 2:
            near[e[0]].add(e[1])
            near[e[1]].add(e[0])
    unit = lambda q: q / max(np.linalg.norm(q), 1e-12)
    cos = np.cos(np.radians(angle))

    def cost(i, j):
        c = unit(N[i]) @ unit(N[j])
        if c < cos and min(A[i], A[j]) > speck:
            return None
        k = unit(N[i] + N[j])
        d = abs(m["v"][list(pts[i] | pts[j])] @ k - (C[i] + C[j]) @ k / max(A[i] + A[j], 1e-12)).max()
        return None if d > tol else round(float(d + .02 * (1 - c)), 7)
    heap = [(q, i, j, 0, 0) for i in range(len(a)) for j in sorted(near[i]) if i < j for q in [cost(i, j)] if q is not None]
    heapq.heapify(heap)
    while heap:
        _, i, j, vi, vj = heapq.heappop(heap)
        if not (live[i] and live[j]) or (ver[i], ver[j]) != (vi, vj):
            continue
        N[i], C[i], A[i], pts[i], live[j] = N[i] + N[j], C[i] + C[j], A[i] + A[j], pts[i] | pts[j], False
        owner[owner == j] = i
        ver[i] += 1
        near[i] = {k for k in near[i] | near[j] if k not in (i, j)}
        for k in sorted(near[i]):
            near[k].discard(j)
            near[k].add(i)
            q = cost(min(i, k), max(i, k))
            if q is not None:
                heapq.heappush(heap, (q, *((i, k, ver[i], ver[k]) if i < k else (k, i, ver[k], ver[i]))))
    return owner, {i: (unit(N[i]), C[i] @ unit(N[i]) / max(A[i], 1e-12)) for i in range(len(a)) if live[i]}


def facets(m, spec):
    """Strongest flattening that keeps the shape; a plate must keep its thickness, so its area may not shrink."""
    area, thin = lp.normals_areas(m)[1].sum(), lp.obb(m["v"])[2].min()
    F = spec["facet"]
    top = np.clip(F["relative"] * np.ptp(m["v"], axis=0).max(), *F["tolerance"])      # a hatch keeps its ring, a hull side may lose a pixel
    for tol in (1, .7, .5, .25):
        tol = min(top, .4 * thin) * tol
        if tol < .004:
            break
        q = flatten(m, spec, tol)
        if 4 <= len(q["f"]) <= len(m["f"]) and abs(lp.normals_areas(q)[1].sum() / area - 1) < F["area"] \
                and deviation(lp.sample(m, 200)[0], q) < tol and deviation(lp.sample(q, 200)[0], m) < tol:
            return q
    return m


def flatten(m, spec, tol):
    """Few clean facets instead of many small ones: every corner moves to where its flat regions meet."""
    F = spec["facet"]
    m = lp.weld(m, 1e-4)[0]
    owner, P = planes(m, F["angle"], tol, F["speck"])
    touch = [set() for _ in m["v"]]
    for t, o in zip(m["f"], owner):
        for i in t:
            touch[i].add(int(o))
    v = m["v"].copy()
    for i, regions in enumerate(touch):
        if not regions:
            continue
        n, d = np.array([P[r][0] for r in sorted(regions)]), np.array([P[r][1] for r in sorted(regions)])
        x = v[i] + np.linalg.solve(n.T @ n + np.eye(3) * .02, n.T @ (d - n @ v[i]))
        move = np.linalg.norm(x - v[i])
        v[i] += (x - v[i]) * min(1, 2 * tol / max(move, 1e-9))
    b = to_bm(dict(m, v=v))
    bmesh.ops.remove_doubles(b, verts=b.verts[:], dist=.008)
    bmesh.ops.dissolve_degenerate(b, edges=b.edges[:], dist=.004)
    bmesh.ops.dissolve_limit(b, angle_limit=np.radians(F["dissolve"]), verts=b.verts[:], edges=b.edges[:])
    q = from_bm(b)
    return drop_slivers(lp.weld(dict(q, v=snap(q["v"], spec["snap"]["mesh"])), 1e-4)[0])


def track(m, spec, link=.3125):
    """Belt with alternating thick/thin blocks, as in the reference."""
    v = m["v"]
    x0, x1 = snap(v[:, 0].min(), spec["px"]), snap(v[:, 0].max(), spec["px"])
    b = bmesh.new()
    for y, z in np.unique(np.round(v[:, 1:], 3), axis=0):
        b.verts.new((0, y, z))
    c = np.unique(np.round(v[:, 1:], 3), axis=0)
    c = c[np.lexsort((c[:, 1], c[:, 0]))]

    def half(p):
        h = []
        for q in p:
            while len(h) > 1 and (h[-1][0] - h[-2][0]) * (q[1] - h[-2][1]) - (h[-1][1] - h[-2][1]) * (q[0] - h[-2][0]) <= 0:
                h.pop()
            h.append(q)
        return h[:-1]
    b.free()
    loop = np.array(half(c) + half(c[::-1]))
    d = np.r_[0, np.cumsum(np.linalg.norm(np.roll(loop, -1, 0) - loop, axis=1))]
    n = 2 * round(d[-1] / link / 2)
    s = np.arange(n) * d[-1] / n
    closed = np.vstack([loop, loop[:1]])
    p = np.stack([np.interp(s, d, closed[:, i]) for i in (0, 1)], 1)
    V, F = [], []
    for i in range(n):
        a, e = p[i], p[(i + 1) % n]
        t = (e - a) / np.linalg.norm(e - a)
        inn = np.array([-t[1], t[0]])
        thick, out = (.07, 0) if i % 2 else (.09, .025)
        q = [a - t * .012 - inn * out, e + t * .012 - inn * out, e + t * .012 + inn * thick, a - t * .012 + inn * thick]
        k = len(V)
        V += [(x, *w) for x in (x0, x1) for w in q]
        F += [tuple(k + j for j in f) for f in ((0, 1, 5), (0, 5, 4), (1, 2, 6), (1, 6, 5), (2, 3, 7), (2, 7, 6), (3, 0, 4), (3, 4, 7), (0, 3, 2), (0, 2, 1), (4, 5, 6), (4, 6, 7))]
    return orient(lp.mesh(np.array(V, float), F))


def role_of(group, material, spec):
    for name, r in spec["roles"].items():
        for rx in r["match"]:
            if rx[0] == "@" and re.search(rx[1:], material) or rx[0] != "@" and re.search(rx, group):
                return name
    return "hull"


def bake(part, details, spec, regions, paints):
    """Pixel texture per flat patch: base tone, then dropped details, then recipe regions."""
    m, px = lp.mesh(part["v"], part["f"]), spec["px"]
    ramp, tone = part["ramp"], part["tone"]
    top = len(spec["palette"][ramp]) - 1
    D = spec["detail"]
    out = []
    for ch in lp.make_charts(m, px, spec["chart_angle"]):
        w, h = ch["size"]
        idx = np.full((h, w), tone)
        rmp = np.full((h, w), ramp, object)
        if part.get("border") is not None and min(w, h) >= 5:
            idx[[0, -1], :] = idx[:, [0, -1]] = np.clip(tone + part["border"], 0, top)
        if len(details["p"]) and ch["area"] >= .004 and part.get("detail", True):
            d = details["p"] @ ch["n"] - ch["off"]
            near = (d > -.02) & (d < D["distance"] + details["h"])
            q = np.stack([details["p"][near] @ ch["u"], details["p"][near] @ ch["v"]], -1) / px - ch["lo"]
            i = np.floor(q).astype(int)
            ok = ((i >= 0) & (i < [w, h])).all(1)
            for sign in np.unique(details["s"][near][ok]):
                if sign < 10 and ch["area"] < D["min_chart_area"]:
                    continue
                k = ok & (details["s"][near] == sign)
                cov = np.zeros((h, w))
                np.add.at(cov, (i[k, 1], i[k, 0]), details["a"][near][k] / px ** 2)
                if sign >= 10:
                    rr, tt = paints[int(sign) - 10]
                    hit = cov > (min(D["coverage"], cov.max() * .6) if cov.max() > .12 else 9)
                    idx[hit], rmp[hit] = tt, rr
                else:
                    idx[cov > D["coverage"]] = np.clip(tone + sign, 0, top)
        if regions:
            p = lp.texel_points(ch, px)
            for r in regions:
                if not re.search(r["part"], part["id"]) or abs(ch["n"] @ np.array(r.get("normal", ch["n"]))) < .7:
                    continue
                k = ((p >= np.array(r["box"][0])) & (p <= np.array(r["box"][1]))).all(-1)
                if not k.any():
                    continue
                if r["pattern"] == "stripes":
                    row = np.floor(p @ np.array(r["axis"], float) / (px * r.get("period", 2)) + 1e-6).astype(int) % len(r["tones"])
                else:
                    row = np.zeros((h, w), int)
                for j, (rr, tt) in enumerate(r["tones"]):
                    idx[k & (row == j)], rmp[k & (row == j)] = tt, rr
        out.append({"n": np.round(ch["n"], 5).tolist(), "f": part["f"][ch["faces"]].tolist(), "uv": np.round(ch["uv"], 3).tolist(),
                    "px": [[[r, int(t)] for r, t in zip(a, b)] for a, b in zip(rmp, idx)]})
    return out


def finish(part, details, spec, regions, paints):
    part["charts"] = bake(part, details, spec, regions, paints)
    part["triangles"] = len(part["f"])
    part["v"] = np.round(part["v"], 5).tolist()
    del part["f"]
    return part


def build(job):
    spec, rec = lp.read_json(job["spec"]), lp.read_json(job["recipe"])
    z = np.load(job["cache"], allow_pickle=False)
    s = rec.get("scale", spec["scale"])
    W = lp.mesh(z["v"] * s + np.array(rec.get("offset", [0, 0, 0])), z["f"])
    G, M = z["g"], z["m"]
    tree = BVHTree.FromPolygons([tuple(p) for p in W["v"]], [tuple(map(int, f)) for f in W["f"]])
    K, fit = spec["keep"], spec["fit"]
    parts, det, log, paints = [], [], [], []
    bodies = [{**b, "v": []} for b in rec.get("merge", [])]

    def rule(name):
        r = {}
        for rx, val in rec.get("rules", {}).items():
            if re.search(rx, name):
                r.update(val)
        return r

    def visible(m):
        """Fraction of the surface that can be seen from outside, per face for the reducer."""
        p, n, pick = lp.sample(m, min(400, max(24, int(lp.normals_areas(m)[1].sum() * 150))))
        seen = np.zeros(len(p), bool)
        for i, (a, b) in enumerate(zip(p, n)):
            for side in (1, -1):
                o = Vector(a + b * side * .004)
                if any(tree.ray_cast(o, Vector(d))[0] is None for d in RAYS if (d @ b) * side > .05):
                    seen[i] = True
                    break
        return seen.mean()

    rig_of = lambda g: next((k["id"] for k in rec.get("rigs", [])[::-1] if re.search(k["groups"], g)), None)
    own = {}

    def exposed(m, rig):
        """Drop faces nobody can see. Other rigs do not count as cover: they turn away."""
        if rig not in own:
            k = np.isin(G, [g for g in set(G) if rig_of(g) == rig and not rule(g).get("drop")])
            own[rig] = BVHTree.FromPolygons([tuple(p) for p in W["v"]], [tuple(map(int, f)) for f in W["f"][k]])
        n, _ = lp.normals_areas(m)
        t = m["v"][m["f"]]
        w = np.array([[1, 1, 1], [4, 1, 1], [1, 4, 1], [1, 1, 4], [3, 3, 1], [1, 3, 3], [3, 1, 3], [10, 1, 1], [1, 10, 1], [1, 1, 10]], float)
        w /= w.sum(1)[:, None]
        reach = spec["facet"]["reach"]                   # start clear of the source skin the simplified face replaced
        keep = [any(own[rig].ray_cast(Vector(p + b * side * reach), Vector(d))[0] is None
                    for p in w @ q for side in (1, -1) for d in RAYS if (d @ b) * side > .05) for q, b in zip(t, n)]
        return lp.subset(m, np.flatnonzero(keep))

    def add_detail(m, sign, height):
        p, _, _ = lp.sample(m, max(8, int(lp.normals_areas(m)[1].sum() / .0002)))
        a = lp.normals_areas(m)[1].sum() / len(p) / 2          # both sides of a thin part cover the same pixels
        det.append({"p": p, "a": np.full(len(p), a), "s": np.full(len(p), sign), "h": np.full(len(p), height), "rig": rig})

    for g in sorted(set(G)):
        r0 = rule(g)
        faces = np.flatnonzero(G == g)
        rig = rig_of(g)
        gm = lp.subset(W, faces)
        if r0.get("drop"):
            log.append([g, "drop", r0.get("why", "")])
            continue
        if r0.get("op") in ("track", "lathe_group", "box_group", "hull_group"):
            what = r0["op"]
            q = track(gm, spec) if what == "track" else lathe(gm["v"], spec, None)[1] if what == "lathe_group" else box(gm["v"], spec["snap"]["primitive"]) if what == "box_group" else hull(gm["v"], spec)
            jobs = [(g, None, q, what)]
        else:
            jobs = [(f"{g}#{i}", sh, None, None) for i, sh in enumerate(lp.shells(gm))]
        for pid, sh, q, op in jobs:
            body = next((b for b in bodies if sh is not None and re.search(b["parts"], pid)), None)
            if body:
                body["v"].append(gm["v"][np.unique(gm["f"][sh])])
                body.setdefault("group", g)
                body.setdefault("rig", rig)
                log.append([pid, "merged", body["id"]])
                continue
            r = {**r0, **rule(pid)}
            mat = M[faces[0]] if sh is None else M[faces[sh[0]]]
            role = r.get("role") or role_of(g, str(mat), spec)
            base = {"id": pid, "group": g, "role": role, "rig": rig, "ramp": r.get("ramp", spec["roles"][role]["ramp"]),
                    "tone": r.get("tone", spec["roles"][role]["tone"]), **{k: r[k] for k in ("border", "detail") if k in r}}
            if q is None:
                sm = lp.subset(gm, sh)
                _, _, size = lp.obb(sm["v"])
                d = np.sort(size)[::-1]
                rod = d[0] >= K["rod_length"]
                if r.get("drop"):
                    continue
                big = r.get("keep") or rod or (d[0] >= K["longest"] and d[1] >= K["second"])
                if spec["roles"][role]["ramp"] in ("glass", "lamp") and not r.get("keep"):
                    if d[0] >= .04:                     # lenses and sights are painted on whatever sits behind them
                        paints.append([base["ramp"], base["tone"]])
                        add_detail(sm, 9 + len(paints), .06)
                    continue
                if not big:
                    if d[0] >= spec["detail"]["longest"]:
                        add_detail(sm, -1, d[2] if d[2] < .1 else .1)
                    continue
                if not r.get("keep") and visible(sm) < K["visible"]:
                    log.append([pid, "hidden"])
                    continue
                if not r.get("keep") and not rod and d[2] < K["flush"] and d[0] * d[1] < K["flush_area"]:
                    add_detail(sm, 1, 0)
                    continue
                aa = lp.normals_areas(sm)[1].sum()
                # a bar or hoop covers little of its own bounding rectangle; a housing or plate covers it at least twice
                if not r.get("keep") and not rod and d[0] < K["wire_length"] and d[2] > .015 and aa < K["wire"] * d[0] * d[1]:
                    add_detail(sm, -1, d[2])            # handles, brackets, hoops: pixels, not geometry
                    continue
                pts = lp.sample(sm, 160)[0]
                tol = r.get("tolerance", fit["deviation"] * (1.4 if d[0] > 1.5 else 1))
                op = r.get("op")
                if op in (None, "lathe"):
                    err, c = lathe(sm["v"], spec)
                    if c is not None and (op or err < fit["cylinder"] + .012 / d[1]) and (op or deviation(pts, c) < max(tol, .12 * d[1])):
                        q, op = c, "lathe"
                if q is None and op in (None, "box", "hull"):
                    hb = hull(sm["v"], spec)
                    n, a = lp.normals_areas(hb)
                    c0 = hb["v"].mean(0)
                    vol = abs((((hb["v"][hb["f"]][:, 0] - c0) * n).sum(1) * a / 3).sum())
                    lim = max(fit["hull"], .1 * d[1]) * (2 if d[0] < fit["small"] else 1)    # fittings: a clean lump beats shards
                    # both directions: the second one rejects hulls that fill a hollow or an L shape
                    ok = op or deviation(pts, hb) < lim and deviation(lp.sample(hb, 160)[0], sm) < max(lim, (.02 + fit["hull_fill"] * d[1]) * (2 if d[0] < fit["small"] else 1))
                    fill = vol / max(np.prod(np.maximum(size, .002)), 1e-9)
                    lump = op is None and not r.get("keep") and not rod and d[0] < fit["lump"]
                    if lump and fill < fit["lump_box"] and d[2] < fit["lump_flat"]:     # tie-downs, brackets: a cone of shards at this size
                        add_detail(sm, -1, d[2])
                        continue
                    if op == "box" or op is None and (ok and fill > fit["box"] or lump and fill > fit["lump_box"]):
                        q, op = box(sm["v"], spec["snap"]["primitive"]), "box"
                    elif op == "hull" or ok:
                        hb["v"] = snap(hb["v"], spec["snap"]["mesh"])
                        q, op = drop_slivers(lp.weld(hb, 1e-4)[0]), "hull"
                if q is None:
                    q, op = reduce(sm, pts, spec, tol), "reduce"
                    for k in (2, 4, 6):
                        if len(q["f"]) <= spec["limits"]["triangles_per_part"] * r.get("budget", 1):
                            break
                        q = reduce(sm, pts, spec, tol * k)
            if not len(q["f"]):
                log.append([pid, "empty"])
                continue
            if op in ("reduce", "hull") and r.get("flatten", base["ramp"] == "paint"):     # barrels and aerials are round
                if op == "reduce" and np.ptp(q["v"], axis=0).max() > spec["facet"]["cull_from"]:
                    k = len(q["f"])
                    q = exposed(q, rig)
                    log.append([pid, "unseen", k - len(q["f"])])
                    if not len(q["f"]):
                        continue
                q = facets(q, spec)
            if op in ("reduce", "hull"):                # sheets have no inside: keep the winding of the source
                sp, sn, _ = lp.sample(gm if sh is None else sm, 400)
                n, a = lp.normals_areas(q)
                _, j = lp.nearest(q["v"][q["f"]].mean(1), sp)
                if ((n * sn[j]).sum(1) * a).sum() < 0:
                    q["f"] = q["f"][:, ::-1]
            parts.append({**base, "op": op, "v": q["v"], "f": q["f"]})
    for b in bodies:                                    # overlapping plates -> one convex body
        if not b["v"]:
            raise SystemExit(f"merge {b['id']}: no part matches {b['parts']}")
        q = facets(hull(np.vstack(b["v"]), spec, b.get("angle", 10)), spec)
        q = drop_slivers(lp.weld(dict(q, v=snap(q["v"], spec["snap"]["mesh"])), 1e-4)[0])
        n, a = lp.normals_areas(q)
        back = ((q["v"][q["f"]].mean(1) - q["v"].mean(0)) * n).sum(1) < 0      # convex: outward is away from the centre
        q["f"][back] = q["f"][back][:, ::-1]
        n = np.where(back[:, None], -n, n)
        n, off = n[a > 1e-4], (n * q["v"][q["f"][:, 0]]).sum(1)[a > 1e-4]
        gone = {p["id"] for p in parts if p["rig"] == b["rig"] and (p["v"] @ n.T - off).max() < b.get("swallow", .02)}
        parts = [p for p in parts if p["id"] not in gone]
        log += [[i, "inside", b["id"]] for i in sorted(gone)]
        role = b.get("role") or role_of(b["group"], "", spec)
        parts.append({"id": b["id"], "group": b["group"], "role": role, "rig": b["rig"], "ramp": spec["roles"][role]["ramp"],
                      "tone": b.get("tone", spec["roles"][role]["tone"]), "op": "merge", "v": q["v"], "f": q["f"]})
        print("MERGED", b["id"], len(b["v"]), "->", len(q["f"]), "swallowed", sorted(gone))
    empty = {"p": np.empty((0, 3)), "a": np.empty(0), "s": np.empty(0), "h": np.empty(0)}
    for p in parts:
        mine = [d for d in det if d["rig"] == p["rig"]]
        finish(p, {k: np.concatenate([d[k] for d in mine]) for k in empty} if mine else empty, spec, rec.get("regions", []), paints)
    model = {"schema": 1, "spec": spec["name"], "name": rec["name"], "source_scale": s, "palette": "olive",
             "rigs": [{k: r[k] for k in ("id", "pivot", "parent") if k in r} for r in rec.get("rigs", [])], "parts": parts}
    lp.write_model(job["out"], model)
    print("BUILT", len(parts), sum(p["triangles"] for p in parts), {o: sum(p["op"] == o for p in parts) for o in sorted({p["op"] for p in parts})}, "detail", len(det), "log", len(log))


def render(job):
    """Same cameras for every model; flat colour + outline, and shaded."""
    sc = bpy.context.scene
    sc.render.engine = "BLENDER_WORKBENCH"
    sh = sc.display.shading
    sh.color_type, sh.show_object_outline, sh.background_type, sh.background_color = "TEXTURE", False, "VIEWPORT", (.8, .8, .85)
    sc.view_settings.view_transform = "Standard"
    sc.view_settings.exposure = job.get("exposure", 1.6)
    sc.render.resolution_x, sc.render.resolution_y = job.get("size", [900, 600])
    for item in job["models"]:
        for o in list(bpy.data.objects):
            bpy.data.objects.remove(o)
        bpy.ops.import_scene.gltf(filepath=item["path"])
        for o in bpy.data.objects:
            o.hide_render = o.name.split(".")[0] in item.get("hide", [])
        for view in job["views"]:
            cam = bpy.data.objects.new("c", bpy.data.cameras.new("c"))
            sc.collection.objects.link(cam)
            cam.data.type, cam.data.ortho_scale, cam.data.clip_end = "ORTHO", view["span"], 200
            # Blender import of a front -Z glTF gives front +Y; views are written in canonical space
            C = lambda q: Vector((-q[0], -q[1], q[2]))
            d = C(view["dir"]).normalized()
            cam.location = C(np.array(view["at"]) + np.array(item.get("shift", [0, 0, 0]))) + d * 60
            cam.rotation_euler = d.to_track_quat("Z", "Y").to_euler()
            sc.camera = cam
            for light in job.get("lights", ["STUDIO"]):
                sh.light = light
                sc.render.filepath = f"{job['out']}/{item['name']}_{view['name']}_{light.lower()}.png"
                bpy.ops.render.render(write_still=True)


if __name__ == "__main__":
    bpy.ops.wm.read_factory_settings(use_empty=True)
    what, path = sys.argv[sys.argv.index("--") + 1:]
    {"build": build, "render": render}[what](lp.read_json(path))
