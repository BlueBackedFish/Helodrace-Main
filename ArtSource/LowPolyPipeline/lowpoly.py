"""Low-poly workflow CLI.  python lowpoly.py <command> ...   (see README.md)

  analyze pairs/<name>.json          measure a source/low-poly pair, write pairs/<name>.report.json
  build   recipes/<name>.json        source -> models/<name>/model.json + model.glb, then check
  parts   models/<name>/model.json [regex]   list part ids, size, tone
  graft   grafts/<name>.json         put parts from any model onto another, then check
  check   models/<name>/model.json [--pair pairs/<name>.json]
  render  out.png a.glb [b.gltf ...] same cameras side by side
"""
import argparse
import glob
import re
import shutil
import subprocess
import sys
import tempfile
from collections import Counter
from pathlib import Path

import numpy as np

import lp_core as lp

HERE = lp.HERE
SPEC = HERE / "spec.json"


def blender(what, job):
    exe = shutil.which("blender") or next(iter(sorted(glob.glob("C:/Program Files/Blender Foundation/Blender */blender.exe"), reverse=True)), None)
    if not exe:
        raise SystemExit("Blender를 찾을 수 없습니다.")
    with tempfile.TemporaryDirectory() as d:
        lp.write_json(Path(d) / "job.json", job)
        r = subprocess.run([exe, "-b", "--factory-startup", "--python-exit-code", "1", "-P", str(HERE / "blender_ops.py"), "--", what, str(Path(d) / "job.json")],
                           capture_output=True, text=True, encoding="utf-8", errors="replace")
    if r.returncode:
        raise SystemExit(r.stdout[-3000:] + r.stderr[-3000:])
    return [x for x in r.stdout.splitlines() if x.startswith(("BUILT", "MERGED"))]


def source_cache(src):
    """Parsed source keyed by content hash; refuses a changed file because shell numbers would move."""
    digest = lp.sha256(src["path"])
    if src.get("sha256") and src["sha256"] != digest:
        raise SystemExit(f"원본 해시가 다릅니다: {src['path']}\n조각 번호(#n)가 달라졌을 수 있으니 레시피를 다시 확인하고 sha256을 갱신하세요.")
    out = HERE / "cache" / f"{digest[:16]}_{src['forward']}{src['up']}.npz"
    if not out.exists():
        m, g, mat = lp.load_obj(src["path"], src["forward"], src["up"])
        out.parent.mkdir(exist_ok=True)
        np.savez_compressed(out, v=m["v"], f=m["f"], g=g.astype(str), m=mat.astype(str))
    return out


# ------------------------------------------------------------------ analyze
def reference_parts(pair):
    r = pair["reference"]
    parts = lp.load_gltf(r["path"], r.get("front", "-z") == "-z")
    return [p for p in parts if not any(b in p["path"] for b in r.get("ignore_bones", []))]


def box_of(v):
    return np.array([v.min(0), v.max(0)])


def fit_pair(pair, ref, z):
    """Per-axis scale and offset from named landmarks (reference = scale * source + offset)."""
    rows = []
    for ids, rx in pair["landmarks"]:
        a = np.vstack([p["v"] for p in ref if int(p["name"].split(":")[0]) in ids])
        k = np.array([bool(re.search(rx, g)) for g in np.unique(z["g"])])
        b = z["v"][z["f"][np.isin(z["g"], np.unique(z["g"])[k])].ravel()]
        rows.append((box_of(a).mean(0), box_of(b).mean(0)))
    A, B = np.array([r[0] for r in rows]), np.array([r[1] for r in rows])
    return A, B


def analyze(path):
    pair = lp.read_json(path)
    ref, z = reference_parts(pair), np.load(source_cache(pair["source"]))
    A, B = fit_pair(pair, ref, z)
    s = float(((A[:, 1] - A[:, 1].mean()) * (B[:, 1] - B[:, 1].mean())).sum() / ((B[:, 1] - B[:, 1].mean()) ** 2).sum())
    axis = {}
    for name, (nodes, rx, ax) in pair.get("extents", {}).items():
        a = box_of(np.vstack([p["v"] for p in ref if int(p["name"].split(":")[0]) in nodes]))
        b = box_of(z["v"][z["f"][[bool(re.search(rx, g)) for g in z["g"]]].ravel()])
        axis[name] = {"axis": "xyz"[ax], "reference": round(float(np.ptp(a[:, ax])), 3), "source": round(float(np.ptp(b[:, ax])), 3), "ratio": round(float(np.ptp(a[:, ax]) / np.ptp(b[:, ax])), 3)}
    d = np.vstack([p["uvdens"] for p in ref if p["uvdens"] is not None])
    d = d[(d[:, 1] > 1e-3) & (d[:, 0] > .5)]
    o = np.argsort(d[:, 0])
    cum = np.cumsum(d[o, 1]) / d[:, 1].sum()
    size = np.array([np.sort(lp.obb(p["v"])[2])[::-1] for p in ref])
    seg = Counter()
    for p in ref:
        if "cylinder" in p["name"]:
            w = lp.weld(p, 1e-3)[0]["v"]
            c, R, _ = lp.obb(w)
            q = (w - c) @ R.T
            for k in range(3):
                e = [i for i in range(3) if i != k]
                ext = np.ptp(q[:, e], axis=0)
                if abs(ext[0] - ext[1]) < .08 * ext.max():
                    r = np.hypot(*q[:, e].T)
                    a = np.round(np.degrees(np.arctan2(*q[r > r.max() * .93][:, e].T)) / 4)
                    seg[f"{round(float(ext.max()), 2)}"] = max(seg[f"{round(float(ext.max()), 2)}"], len(np.unique(a % 90)))
                    break
    colour = Counter()
    for p in ref:
        _, a = lp.normals_areas(p)
        for c, w in zip(map(tuple, p["c"].tolist()), a):
            colour[c] += w
    total = sum(colour.values())
    report = {
        "scale_from_landmarks": round(s, 4), "landmark_error_m": round(float(np.abs((A[:, 1] - A[:, 1].mean()) - s * (B[:, 1] - B[:, 1].mean())).max()), 3),
        "offset_y": round(float(A[:, 1].mean() - s * B[:, 1].mean()), 3), "offset_x": round(float(A[:, 0].mean() - s * B[:, 0].mean()), 3),
        "extent_ratios": axis,
        "triangles": {"reference": int(sum(len(p["f"]) for p in ref)), "source": len(z["f"]), "reference_parts": len(ref)},
        "texels_per_unit_5_50_95": [round(float(d[o, 0][min(len(o) - 1, np.searchsorted(cum, q))]), 2) for q in (.05, .5, .95)],
        "part_size_longest_5_25_50": np.percentile(size[:, 0], [5, 25, 50]).round(3).tolist(),
        "part_size_second_5_25_50": np.percentile(size[:, 1], [5, 25, 50]).round(3).tolist(),
        "triangles_per_part_50_90_100": np.percentile([len(p["f"]) for p in ref], [50, 90, 100]).tolist(),
        "cylinder_diameter_to_segments": dict(sorted(seg.items(), key=lambda t: -float(t[0]))),
        "palette_area_percent": [[list(c), round(w / total * 100, 1)] for c, w in colour.most_common(20)]}
    out = Path(path).with_suffix(".report.json")
    lp.write_json(out, report)
    print(out)
    for k, v in report.items():
        print(f"  {k}: {v}")


# ------------------------------------------------------------------ check
def silhouettes(m, step=.03, n=260000):
    p = lp.sample(m, n)[0]
    return {k: np.unique(np.floor(p[:, ax] / step).astype(int) @ [1, 100003]) for k, ax in (("side", (1, 2)), ("front", (0, 2)), ("top", (0, 1)))}


def iou(a, b):
    return {k: round(len(np.intersect1d(a[k], b[k])) / len(np.union1d(a[k], b[k])), 3) for k in a}


def ray_down(m, q):
    """Height and face of the highest surface below each (x, y, z_top)."""
    t = m["v"][m["f"]]
    a, e1, e2 = t[:, 0], t[:, 1] - t[:, 0], t[:, 2] - t[:, 0]
    den = e1[:, 0] * e2[:, 1] - e1[:, 1] * e2[:, 0]
    ok = abs(den) > 1e-9
    a, e1, e2, den, ids = a[ok], e1[ok], e2[ok], den[ok], np.flatnonzero(ok)
    out = []
    for x, y, top in q:
        d = np.array([x, y]) - a[:, :2]
        u = (d[:, 0] * e2[:, 1] - d[:, 1] * e2[:, 0]) / den
        w = (e1[:, 0] * d[:, 1] - e1[:, 1] * d[:, 0]) / den
        z = a[:, 2] + u * e1[:, 2] + w * e2[:, 2]
        hit = (u >= -1e-6) & (w >= -1e-6) & (u + w <= 1 + 1e-6) & (z <= top)
        out.append((z[hit].max(), ids[hit][z[hit].argmax()]) if hit.any() else (None, None))
    return out


def dominant(part, ramp="paint"):
    c = Counter(t[1] for ch in part["charts"] for r in ch["px"] for t in r if t[0] == ramp)
    return c.most_common(1)[0][0] if c else None


def check(model, spec, base=None):
    """Errors break the shared look; warnings need eyes."""
    L, bad, warn = spec["limits"], [], []
    if model["spec"] != spec["name"]:
        bad.append(f"규격 이름이 다름: {model['spec']}")
    total = sum(p["triangles"] for p in model["parts"])
    if total > L["triangles_per_vehicle"]:
        warn.append(f"전체 삼각형 {total} > {L['triangles_per_vehicle']}")
    ids = Counter(p["id"] for p in model["parts"])
    bad += [f"{i}: ID 중복" for i, n in ids.items() if n > 1]
    for p in model["parts"]:
        v = np.array(p["v"])
        size = np.sort(np.ptp(v, axis=0))[::-1]
        if p["triangles"] > L["triangles_per_part"] and p["op"] != "track":
            warn.append(f"{p['id']}: 삼각형 {p['triangles']}")
        if size[0] < spec["keep"]["longest"] * .8:
            warn.append(f"{p['id']}: 너무 작은 형상 {size[0]:.3f}: 픽셀로 옮길 후보")
        ua = va = 0
        for c in p["charts"]:
            t, uv = v[np.array(c["f"])], np.array(c["uv"])
            a, b = uv[:, 1] - uv[:, 0], uv[:, 2] - uv[:, 0]
            ua += abs(a[:, 0] * b[:, 1] - a[:, 1] * b[:, 0]).sum() / 2
            va += np.linalg.norm(np.cross(t[:, 1] - t[:, 0], t[:, 2] - t[:, 0]), axis=1).sum() / 2
            for ramp, tone in {tuple(t) for r in c["px"] for t in r}:
                if not 0 <= tone < len(spec["palette"].get(ramp, [])):
                    bad.append(f"{p['id']}: 팔레트 밖 색 {ramp}:{tone}")
        dens = (ua / va) ** .5 * spec["px"] if va else 1
        if abs(dens - 1) > L["density_tolerance"]:
            bad.append(f"{p['id']}: 픽셀 밀도 {dens / spec['px']:.1f}/unit (기준 {1 / spec['px']:.0f})")
        g = p.get("graft")
        if g:
            if g["gap_px"] > L["contact_gap_px"]:
                bad.append(f"{p['id']}: 바닥에서 {g['gap_px']}px 떠 있음")
            if g.get("buried", 0) > L["buried"]:
                bad.append(f"{p['id']}: {g['buried']:.0%}가 바탕에 묻힘: 원래 경사면용 부품이거나 자리가 맞지 않음")
            if g["sink_px"] > L["sink_px"][1]:
                warn.append(f"{p['id']}: 바닥에 {g['sink_px']}px 묻힘: 받침이 맞지 않는 자리")
            if g.get("tone_gap") is not None and not L["tone_gap"][0] <= abs(g["tone_gap"]) <= L["tone_gap"][1]:
                bad.append(f"{p['id']}: 바탕과 톤 차이 {g['tone_gap']} (허용 {L['tone_gap']})")
    return {"triangles": total, "parts": len(model["parts"]), "errors": bad, "warnings": warn}


def similarity(model, pair, report):
    ref, z = reference_parts(pair), np.load(source_cache(pair["source"]))
    skip = set(pair["reference"].get("ignore_nodes", []))
    A = lp.join([p for p in ref if int(p["name"].split(":")[0]) not in skip])
    A["v"] = A["v"] - [report["offset_x"], report["offset_y"], 0]
    no = pair["source"].get("ignore_groups", "^$")
    ours = lp.model_mesh(model, lambda p: not re.search(no, p["group"]))
    f = np.array([not re.search(no, g) for g in z["g"]])
    src = lp.mesh(z["v"] * model["source_scale"], z["f"][f])
    a, b, c = silhouettes(A), silhouettes(ours), silhouettes(src)
    return {"silhouette_iou_ours_vs_source": iou(b, c), "silhouette_iou_ours_vs_reference": iou(b, a),
            "silhouette_iou_source_vs_reference(ceiling)": iou(c, a)}


def save(model, spec, folder):
    folder.mkdir(parents=True, exist_ok=True)
    lp.write_model(folder / "model.json", model)
    side = lp.export_glb(folder / "model.glb", model, spec)
    rep = {**check(model, spec), "atlas": side}
    lp.write_json(folder / "report.json", rep)
    show(folder, rep)
    return rep


def show(folder, rep):
    print(f"{folder}: 부품 {rep['parts']}, 삼각형 {rep['triangles']}, 오류 {len(rep['errors'])}, 경고 {len(rep['warnings'])}")
    for k in ("errors", "warnings"):
        for x in rep[k][:12]:
            print("  ", "오류" if k == "errors" else "경고", x)


def build(path):
    spec, rec = lp.read_json(SPEC), lp.read_json(path)
    folder = HERE / "models" / Path(path).stem
    folder.mkdir(parents=True, exist_ok=True)
    print(*blender("build", {"spec": str(SPEC), "recipe": str(Path(path).resolve()), "cache": str(source_cache(rec["source"])), "out": str(folder / "model.json")}))
    save(lp.read_model(folder / "model.json"), spec, folder)


# ------------------------------------------------------------------ graft
def to_tone(rgb, spec, base=None):
    """Colour of a foreign model -> shared palette. base=(luma, tone) of its main paint keeps relative steps."""
    best = min(((sum((a - b) ** 2 for a, b in zip(rgb, c)), r, i) for r, cs in spec["palette"].items() for i, c in enumerate(cs)))
    if best[0] <= 14 ** 2 or base is None:
        return [best[1], best[2]]
    luma = rgb @ np.array([.2126, .7152, .0722])
    if max(rgb) - min(rgb) < 8 and luma < 48:
        return ["dark", int(np.argmin([abs(c[1] - luma) for c in spec["palette"]["dark"]]))]
    if max(rgb) - min(rgb) > 90:
        return [best[1], best[2]]
    return ["paint", int(np.clip(base[1] + round((luma - base[0]) / 6), 0, len(spec["palette"]["paint"]) - 1))]


def donor(src, spec):
    """-> list of {id, role, op, v, f, look}, plus source units per metre"""
    if "model" in src:
        m = lp.read_model(HERE / src["model"])
        out = []
        for p in m["parts"]:
            if not re.search(src["parts"], p["id"]):
                continue
            own = [(c, k) for c in p["charts"] for k in range(len(c["f"]))]

            def look(i, b, own=own):
                c, k = own[i]
                u, v = b @ np.array(c["uv"][k])
                h, w = len(c["px"]), len(c["px"][0])
                return list(c["px"][min(h - 1, max(0, int(v)))][min(w - 1, max(0, int(u)))])
            out.append({"id": p["id"], "role": p["role"], "op": p["op"], "v": np.array(p["v"]), "f": lp.part_faces(p), "look": look})
        return out, m["source_scale"]
    out = []
    for p in lp.load_gltf(src["gltf"], src.get("front", "-z") == "-z"):
        node, name = p["name"].split(":", 1)
        if not (node in map(str, src.get("nodes", [])) or set(p["path"]) & set(src.get("bones", []))):
            continue
        _, a = lp.normals_areas(p)
        col = Counter()
        for c, w in zip(map(tuple, p["c"].tolist()), a):
            col[c] += w
        main = np.array(col.most_common(1)[0][0])
        base = (main @ [.2126, .7152, .0722], 5)
        memo = {}

        def look(i, b, p=p, base=base, memo=memo):
            if p["im"][i] < 0:
                rgb = tuple(p["c"][i])
            else:
                im = p["images"][p["im"][i]]
                u, v = b @ p["uv"][i]
                rgb = tuple(int(q) for q in im[min(im.shape[0] - 1, max(0, int(v))), min(im.shape[1] - 1, max(0, int(u))), :3])
            if rgb not in memo:
                memo[rgb] = to_tone(np.array(rgb), spec, base)
            return list(memo[rgb])
        out.append({"id": f"{name}{node}", "role": "equip", "op": "import", "v": p["v"], "f": p["f"], "look": look})
    return out, src.get("source_scale")


def graft(path):
    spec, job = lp.read_json(SPEC), lp.read_json(path)
    model = lp.read_model(HERE / job["base"])
    for rx in job.get("remove", []):
        n = len(model["parts"])
        model["parts"] = [p for p in model["parts"] if not re.search(rx, p["id"])]
        print(f"제거 {rx}: {n - len(model['parts'])}개")
    for lo, hi in job.get("remove_box", []):          # everything that lies wholly inside, small fittings included
        gone = [p["id"] for p in model["parts"] if (np.min(p["v"], axis=0) >= lo).all() and (np.max(p["v"], axis=0) <= hi).all()]
        model["parts"] = [p for p in model["parts"] if p["id"] not in gone]
        print(f"제거 상자: {', '.join(gone)}")
    model["name"] = job["name"]
    rigs = {r["id"] for r in model["rigs"]}
    for g in job["grafts"]:
        got, unit = donor(g["from"], spec)
        if not got:
            raise SystemExit(f"{g['id']}: 가져올 부품이 없습니다")
        P = np.vstack([p["v"] for p in got])
        if "real_length" in g:                        # longest side in metres: the surest way to size a foreign model
            k = g["real_length"] * spec["scale"] / np.ptp(P, axis=0).max()
        elif unit:
            k = spec["scale"] / unit
        else:
            raise SystemExit(f"{g['id']}: 원본 축척을 모릅니다. source_scale 또는 real_length(m)를 적으세요")
        a = np.radians(g.get("yaw", 0))
        R = np.array([[np.cos(a), -np.sin(a), 0], [np.sin(a), np.cos(a), 0], [0, 0, 1]]) @ np.diag([-1 if g.get("mirror") else 1, 1, 1]) * k
        lo, hi = P.min(0), P.max(0)
        anchor = np.array(g["anchor"], float) if "anchor" in g else np.array([(lo[0] + hi[0]) / 2, (lo[1] + hi[1]) / 2, lo[2]])
        Q = (P - anchor) @ R.T
        host = lp.model_mesh(model)
        owner = np.repeat(np.arange(len(model["parts"])), [len(lp.part_faces(p)) for p in model["parts"]])
        to = np.array(g["to"], float)
        info = {"scale": round(float(k), 4), "gap_px": 0, "sink_px": 0}
        under = None
        if g.get("seat", True):                       # rest on the host: footprint corners are ray cast down
            foot = Q[Q[:, 2] < Q[:, 2].min() + spec["px"]]
            c = np.array([[x, y] for x in (foot[:, 0].min(), foot[:, 0].max()) for y in (foot[:, 1].min(), foot[:, 1].max())]) * .9
            top = to[2] if len(to) > 2 else 99
            hit = ray_down(host, [(x + to[0], y + to[1], top) for x, y in np.vstack([c, [[c[:, 0].mean(), c[:, 1].mean()]]])])
            zs = np.array([np.nan if h[0] is None else h[0] for h in hit])
            if np.isnan(zs).all():
                raise SystemExit(f"{g['id']}: 아래에 바탕 표면이 없습니다")
            z = np.nanmin(zs)
            info["sink_px"] = round(float(np.nanmax(zs) - z) / spec["px"], 2)
            info["overhang_corners"] = int(np.isnan(zs).sum())
            under = model["parts"][owner[Counter(h[1] for h in hit if h[1] is not None).most_common(1)[0][0]]]
            to = np.array([to[0], to[1], z + g.get("raise", 0)])
        S = lp.sample({"v": Q + to, "f": np.vstack([p["f"] + o for p, o in zip(got, np.cumsum([0] + [len(p["v"]) for p in got[:-1]]))])}, 1500)[0]
        lo3, hi3 = S.min(0) - .3, S.max(0) + .3
        t = host["v"][host["f"]]
        near = np.flatnonzero((t.max(1) >= lo3).all(1) & (t.min(1) <= hi3).all(1))
        if not len(near):
            raise SystemExit(f"{g['id']}: 근처에 바탕이 없습니다")
        H, _, pick = lp.sample(lp.subset(host, near), 60000)
        inside = ((H >= lo3) & (H <= hi3)).all(1)
        dist, j = lp.nearest(S, H[inside])
        info["gap_px"] = round(max(0, float(dist.min()) - .012) / spec["px"], 2)     # .012 = sampling distance
        if under is None:
            touch = near[pick[inside][j[dist < max(dist.min() * 1.5, spec["px"])]]]
            under = model["parts"][Counter(owner[touch].tolist()).most_common(1)[0][0]]
        else:
            z = np.array([-9 if h[0] is None else h[0] for h in ray_down(host, [(x, y, to[2] + spec["px"] * 4) for x, y in S[:300, :2]])])
            info["buried"] = round(float((S[:300, 2] < z - spec["px"] / 2).mean()), 2)
        rig = g.get("rig", under.get("rig") if under else None)
        if rig is not None and rig not in rigs:
            raise SystemExit(f"{g['id']}: rig {rig} 없음")
        parts, at = [], 0
        for p in got:
            v = (p["v"] - anchor) @ R.T + to
            v = np.round(v / (spec["snap"]["mesh"] / 2)) * spec["snap"]["mesh"] / 2 if g.get("snap", True) else v
            f = p["f"][:, ::-1] if g.get("mirror") else p["f"]
            look = (lambda i, b, q=p["look"]: q(i, b[::-1])) if g.get("mirror") else p["look"]
            _, area = lp.normals_areas({"v": v, "f": f})
            ok = np.flatnonzero(area > 1e-7)
            ch = lp.rebake(v, f[ok], lambda i, b, q=look, ok=ok: q(int(ok[i]), b), spec)
            parts.append({"id": f"{g['id']}/{p['id']}", "group": g["id"], "role": p["role"], "rig": rig, "op": p["op"], "triangles": len(ok), "v": np.round(v, 5).tolist(), "charts": ch})
        # one shift for the whole assembly keeps its inner contrast
        if under is not None and g.get("recolor", True):
            big = max(parts, key=lambda p: (dominant(p) is not None, lp.normals_areas(lp.mesh(p["v"], lp.part_faces(p)))[1].sum()))
            th, tg = dominant(under), dominant(big)
            if th is not None and tg is not None:
                lo_, hi_ = spec["limits"]["tone_gap"]
                top = len(spec["palette"]["paint"]) - 1
                want = tg if lo_ <= abs(tg - th) <= hi_ else th + (1 if tg >= th else -1)
                want = th - 1 if want > top else th + 1 if want < 0 else want
                for p in parts:
                    for c in p["charts"]:
                        for r in c["px"]:
                            for t in r:
                                if t[0] == "paint":
                                    t[1] = int(np.clip(t[1] + want - tg, 0, top))
                info["tone_gap"] = int(want - th)
            info["host"] = under["id"]
        for p in parts:
            p["graft"] = info
        model["parts"] += parts
        print(f"이식 {g['id']}: {len(parts)}개, 배율 {info['scale']}, 바탕 {info.get('host')}, 톤 차이 {info.get('tone_gap')}, 틈 {info['gap_px']}px, 묻힌 비율 {info.get('buried', '-')}")
    return save(model, spec, HERE / "models" / Path(path).stem)


# ------------------------------------------------------------------ render
VIEWS = [{"name": "front", "dir": [-.8, -1, .9], "at": [0, 0, 1.2], "span": 7.5}, {"name": "rear", "dir": [.8, 1, .9], "at": [0, 0, 1.2], "span": 7.5}]


def render(out, paths, shifts):
    from PIL import Image
    with tempfile.TemporaryDirectory() as d:
        blender("render", {"out": d.replace("\\", "/"), "models": [{"name": f"m{i}", "path": str(Path(p).resolve()), "shift": s} for i, (p, s) in enumerate(zip(paths, shifts))], "views": VIEWS, "lights": ["STUDIO"]})
        im = [[Image.open(f"{d}/m{i}_{v['name']}_studio.png").convert("RGBA") for i in range(len(paths))] for v in VIEWS]
        w, h = im[0][0].size
        sheet = Image.new("RGB", (w * len(paths), h * len(VIEWS)), (225, 226, 230))
        for y, r in enumerate(im):
            for x, q in enumerate(r):
                sheet.paste(q.convert("RGB").point(lambda t: int(255 * (t / 255) ** .7)), (x * w, y * h), q.getchannel("A"))
        sheet.save(out)
    print(out)


def main():
    sys.stdout.reconfigure(errors="replace")            # cp949 consoles cannot print every character
    a = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    s = a.add_subparsers(dest="cmd", required=True)
    for c in ("analyze", "build", "graft"):
        s.add_parser(c).add_argument("path")
    q = s.add_parser("parts"); q.add_argument("path"); q.add_argument("regex", nargs="?", default=".")
    q = s.add_parser("check"); q.add_argument("path"); q.add_argument("--pair")
    q = s.add_parser("render"); q.add_argument("out"); q.add_argument("paths", nargs="+"); q.add_argument("--pair", help="맞춤 위치를 쓸 대조 파일(참조 glTF가 있을 때)")
    k = a.parse_args()
    if k.cmd == "analyze":
        analyze(k.path)
    elif k.cmd == "build":
        build(k.path)
    elif k.cmd == "graft":
        if graft(k.path)["errors"]:
            sys.exit(1)
    elif k.cmd == "parts":
        for p in lp.read_model(k.path)["parts"]:
            if re.search(k.regex, p["id"]):
                v = np.array(p["v"])
                print(f"{p['id']:28s} {p['op']:7s} {p['role']:9s} rig={p.get('rig')} tri={p['triangles']:4d} tone={dominant(p)} min={v.min(0).round(2).tolist()} max={v.max(0).round(2).tolist()}")
    elif k.cmd == "check":
        m = lp.read_model(k.path)
        rep = check(m, lp.read_json(SPEC))
        show(k.path, rep)
        if k.pair:
            for x, y in similarity(m, lp.read_json(k.pair), lp.read_json(Path(k.pair).with_suffix(".report.json"))).items():
                print("  ", x, y)
        sys.exit(bool(rep["errors"]))
    else:
        shifts = [[0, 0, 0]] * len(k.paths)
        if k.pair:
            r, ref = lp.read_json(Path(k.pair).with_suffix(".report.json")), lp.read_json(k.pair)["reference"]["path"]
            shifts = [[r["offset_x"], r["offset_y"], 0] if Path(p).resolve() == Path(ref).resolve() else [0, 0, 0] for p in k.paths]
        render(k.out, k.paths, shifts)


if __name__ == "__main__":
    main()
