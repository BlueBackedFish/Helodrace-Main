"""Unpack a World of Guns model bundle (from the user's WOG-dump folder) into world-space meshes for reference sheets.

The WOG-dump bundle holds one TextAsset whose bytes are the real Unity bundle XORed with
md5(key + "World of Guns: Gun Disassembly"), the key coming from WOG-dump/keys.txt (same scheme as
WOG-dump/xor.c). This decrypts it in Python, walks the Transform tree, and writes:

  <out>/hierarchy.txt   the GameObject tree (M marks objects that have a mesh)
  <out>/meshes.npz      for every active mesh object: world-space vertices and triangles
  <out>/parts.json      object name, Transform path, vertex/triangle counts, world bounds, and the
                        world position of the object's own origin (where WOG pivots moving parts)

The model stays outside the repository (third-party art): use it only as a measuring reference.

Needs UnityPy, which the Inkscape Python does not have. Run with a Python that has it, for example:
    python3 -P ArtSource/LegacyGraph/wog_extract.py m1_garand --out <scratch dir>
"""
import argparse
import functools
import hashlib
import json
import os
import struct
import tempfile

functools.cache = getattr(functools, "cache", functools.lru_cache)
import numpy as np  # noqa: E402
import UnityPy  # noqa: E402

WOG = os.path.expanduser(r"~\Desktop\WOG-dump")
SALT = "World of Guns: Gun Disassembly"


def decrypt(model, wog=WOG):
    keys = {}
    with open(os.path.join(wog, "keys.txt"), encoding="utf-8") as f:
        for line in f:
            parts = line.split()
            if len(parts) >= 2:
                keys[parts[0]] = parts[1]
    env = UnityPy.load(os.path.join(wog, "assets", model + ".unity3d"))
    raw = next(o for o in env.objects if o.type.name == "TextAsset").get_raw_data()
    name_len = struct.unpack_from("<I", raw, 0)[0]
    pos = (4 + name_len + 3) & ~3
    n = struct.unpack_from("<I", raw, pos)[0]
    data = np.frombuffer(raw[pos + 4:pos + 4 + n], dtype=np.uint8)
    key = np.frombuffer(hashlib.md5((keys[model] + SALT).encode()).hexdigest().encode(), dtype=np.uint8)
    plain = data ^ np.resize(key, len(data))
    return plain.tobytes()


def quat_matrix(q):
    x, y, z, w = q.x, q.y, q.z, q.w
    return np.array([
        [1 - 2 * (y * y + z * z), 2 * (x * y - z * w), 2 * (x * z + y * w)],
        [2 * (x * y + z * w), 1 - 2 * (x * x + z * z), 2 * (y * z - x * w)],
        [2 * (x * z - y * w), 2 * (y * z + x * w), 1 - 2 * (x * x + y * y)]])


def local_matrix(t):
    m = np.eye(4)
    s = t.m_LocalScale
    m[:3, :3] = quat_matrix(t.m_LocalRotation) @ np.diag([s.x, s.y, s.z])
    p = t.m_LocalPosition
    m[:3, 3] = [p.x, p.y, p.z]
    return m


def mesh_arrays(mesh):
    """Vertices and triangles of a Unity mesh, through UnityPy's OBJ export (handles packed formats)."""
    verts, tris = [], []
    obj = mesh.export("obj")
    if not isinstance(obj, str):
        # UnityPy returns False for a mesh it cannot unpack (seen on browning_m2); the object is listed, not drawn.
        return np.zeros((0, 3)), np.zeros((0, 3), dtype=np.int32)
    for line in obj.splitlines():
        if line.startswith("v "):
            verts.append([float(v) for v in line.split()[1:4]])
        elif line.startswith("f "):
            idx = [int(p.split("/")[0]) - 1 for p in line.split()[1:]]
            for i in range(1, len(idx) - 1):
                tris.append([idx[0], idx[i], idx[i + 1]])
    v = np.array(verts, dtype=np.float64).reshape(-1, 3)
    v[:, 0] *= -1  # UnityPy's OBJ export mirrors x (right- to left-handed); undo it
    return v, np.array(tris, dtype=np.int32).reshape(-1, 3)


def extract(model, out, wog=WOG):
    os.makedirs(out, exist_ok=True)
    with tempfile.TemporaryDirectory() as tmp:
        bundle = os.path.join(tmp, model + ".unity3d")
        with open(bundle, "wb") as f:
            f.write(decrypt(model, wog))
        env = UnityPy.load(bundle)
        objs = {o.path_id: o for o in env.objects}
        tr = {o.path_id: o.read() for o in env.objects if o.type.name == "Transform"}
        go = {}
        for tid, t in tr.items():
            g = objs.get(t.m_GameObject.path_id)
            go[tid] = g.read() if g else None
        mesh_of = {}
        for o in env.objects:
            if o.type.name == "MeshFilter":
                mf = o.read()
                if mf.m_Mesh.path_id:
                    mesh_of[mf.m_GameObject.path_id] = mf.m_Mesh
        kids, roots = {}, []
        for tid, t in tr.items():
            f = t.m_Father.path_id
            (kids.setdefault(f, []).append(tid)) if f in tr else roots.append(tid)

        lines, arrays, parts = [], {}, []

        def walk(tid, depth, parent_m, parent_path, active):
            t, g = tr[tid], go[tid]
            name = g.m_Name if g else "?"
            m = parent_m @ local_matrix(t)
            on = active and (g.m_IsActive if g else True)
            path = parent_path + "/" + name if parent_path else name
            has = g is not None and t.m_GameObject.path_id in mesh_of
            lines.append("%s%s %s%s" % ("  " * depth, "M" if has else " ", name, "" if on else "  (inactive)"))
            if has and on:
                v, f = mesh_arrays(mesh_of[t.m_GameObject.path_id].read())
                if len(f):
                    w = (np.c_[v, np.ones(len(v))] @ m.T)[:, :3]
                    key = "p%04d" % len(parts)
                    arrays[key + "_v"] = w.astype(np.float32)
                    arrays[key + "_f"] = f
                    parts.append({"key": key, "name": name, "path": path, "verts": len(v), "tris": len(f),
                                  "min": w.min(axis=0).round(4).tolist(), "max": w.max(axis=0).round(4).tolist(),
                                  "origin": m[:3, 3].round(4).tolist()})
            for k in kids.get(tid, []):
                walk(k, depth + 1, m, path, on)

        for r in roots:
            walk(r, 0, np.eye(4), "", True)
    with open(os.path.join(out, "hierarchy.txt"), "w", encoding="utf-8") as f:
        f.write("\n".join(lines) + "\n")
    np.savez_compressed(os.path.join(out, "meshes.npz"), **arrays)
    with open(os.path.join(out, "parts.json"), "w", encoding="utf-8") as f:
        json.dump({"model": model, "parts": parts}, f, indent=1)
    print("%s: %d mesh objects -> %s" % (model, len(parts), out))


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("model", help="bundle name in WOG-dump/assets, e.g. m1_garand")
    ap.add_argument("--out", required=True)
    ap.add_argument("--wog", default=WOG)
    args = ap.parse_args()
    extract(args.model, args.out, args.wog)


if __name__ == "__main__":
    main()
