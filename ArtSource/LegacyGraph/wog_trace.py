"""Draw a family's part groups from a World of Guns 3D model: orthographic side projections traced to vectors.

Each graph part (wog_map.json "map", plus "trace.split" parts cut out of another part by depth) is
projected alone, so parts hidden by others are drawn whole (Rules §6). Each outline is grown by
one pixel so parts that touch in the model overlap in the art (Rules §5). Faces are toned by which way
they point: up-facing light, side mid, down-facing dark, in the part's material colours, so round
parts get the flat light/mid/dark bands of the graph art style. The part outline is traced as one
base shape in the mid tone and the light and dark bands are laid over it, so bands never leave
see-through slivers.

The drawing order of the parts comes from the model's depth: wherever two parts overlap in the side
view, the one nearer the viewer is drawn later.

wog_map.json "trace" section:
  "materials": {"metal": ["#light", "#mid", "#dark"], ...}
  "parts": {"g_part": {"material": "metal", "objects": {"bullet_1": "copper"},
                       "tip": {"material": "copper", "from_rear_cm": 6.33}}}
      objects: material per model object; tip: faces further forward than from_rear_cm from each
      object's rear end take that material (bullets of one-piece cartridge meshes)
  "split": {"g_receiver_inner": {"from": "g_receiver", "keep": "far", "material": "metal_dark"}}
      the source part keeps the faces nearer the viewer than the bore plane, the split part the far ones
  "tone": {"up": 0.5, "down": -0.5}

Writes the part groups into the family SVG (only empty groups, or every listed group with --force),
reorders the groups, writes assemblies.default into dimensions.json and the colours into palette.json.

Usage:
    python -I ArtSource/LegacyGraph/wog_trace.py <Family> --wog <wog_extract out dir> [--force] [--only g_a,g_b]
"""
import argparse
import json
import os
import sys
import xml.etree.ElementTree as ET

import numpy as np
from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

from dimensions import Dimensions  # noqa: E402
from svg_extract import INK_NS, SODI_NS, XLINK_NS, family_paths, label, q  # noqa: E402
from trace_regions import area, boundary_loops, simplify  # noqa: E402
from wog_sheet import Model, to_canvas  # noqa: E402

SS = 4            # supersampling of the projection before tracing
EPSILON = 0.35    # simplification tolerance, canvas px
MIN_AREA = 1.5    # smallest traced outline piece, canvas px²
BAND_MIN_AREA = 8.0  # smallest light/dark band, canvas px²
BAND_OPEN = 6     # bands thinner than about 2 * BAND_OPEN / SS canvas px (3 px) are dropped
BASE_GROW = 4     # outlines grow by BASE_GROW / SS canvas px (1 px)
TONES = ("light", "mid", "dark")


def part_triangles(model, cfg, place):
    """{graph part: [(depth, tone index, material, [(x, y)*3] canvas px)]}"""
    tr = cfg.get("trace", {})
    up_t, down_t = tr.get("tone", {}).get("up", 0.5), tr.get("tone", {}).get("down", -0.5)
    owner = {n: p for p, names in cfg["map"].items() for n in names}
    specs = tr.get("parts", {})
    split_of = {v["from"]: (k, v.get("keep", "far")) for k, v in tr.get("split", {}).items()}
    out = {}
    for name, v, f in model.objects:
        part = owner.get(name)
        if part is None:
            continue
        spec = specs.get(part, {})
        mat_default = spec.get("objects", {}).get(name, spec.get("material", "metal"))
        x, y = place(v[:, 0], v[:, 1])
        p = v[f]
        n = np.cross(p[:, 1] - p[:, 0], p[:, 2] - p[:, 0])
        n /= np.linalg.norm(n, axis=1, keepdims=True) + 1e-12
        tone = np.where(n[:, 1] > up_t, 0, np.where(n[:, 1] < down_t, 2, 1))
        depth = p[:, :, 2].max(axis=1)
        centre_z = p[:, :, 2].mean(axis=1)
        fwd = p[:, :, 0].mean(axis=1)
        rear = v[:, 0].min()
        tip = spec.get("tip")
        for t, tri in enumerate(f):
            mat = mat_default
            if tip and fwd[t] - rear > tip["from_rear_cm"]:
                mat = tip["material"]
            target = part
            if part in split_of:
                other, keep = split_of[part]
                far = centre_z[t] < 0
                if far == (keep == "far"):
                    target = other
                    mat = tr["split"][other].get("material", mat)
            out.setdefault(target, []).append((depth[t], int(tone[t]), mat, [(x[i], y[i]) for i in tri]))
    return out


def raster(tris, size, materials):
    """Painter's raster of one part: label image (0 empty, else 1 + material*3 + tone) at SS, and its box."""
    xs = np.array([pt[0] for _, _, _, pts in tris for pt in pts])
    ys = np.array([pt[1] for _, _, _, pts in tris for pt in pts])
    x0, y0 = int(np.floor(xs.min())) - 3, int(np.floor(ys.min())) - 3
    x1, y1 = int(np.ceil(xs.max())) + 3, int(np.ceil(ys.max())) + 3
    img = Image.new("I", ((x1 - x0) * SS, (y1 - y0) * SS), 0)
    d = ImageDraw.Draw(img)
    mats = list(materials)
    for depth, tone, mat, pts in sorted(tris, key=lambda t: t[0]):
        d.polygon([((px - x0) * SS, (py - y0) * SS) for px, py in pts], fill=1 + mats.index(mat) * 3 + tone)
    return np.asarray(img), (x0, y0)


def grow(mask, steps):
    out = mask.copy()
    for _ in range(steps):
        m = out.copy()
        m[1:, :] |= out[:-1, :]
        m[:-1, :] |= out[1:, :]
        m[:, 1:] |= out[:, :-1]
        m[:, :-1] |= out[:, 1:]
        out = m
    return out


def shrink(mask, steps):
    return ~grow(~mask, steps)


def clean(mask, steps=BAND_OPEN):
    """Open by ``steps`` supersampled pixels: drops hairlines and specks of a tone band."""
    return grow(shrink(mask, steps), steps)


def trace_mask(mask, offset, min_area=MIN_AREA):
    loops = []
    for loop in boundary_loops(mask):
        pts = simplify(loop, EPSILON * SS)
        if len(pts) < 3 or area(pts) < min_area * SS * SS:
            continue
        loops.append(pts)
    if not loops:
        return None
    ox, oy = offset
    return " ".join("M" + " L".join("%.2f,%.2f" % (ox + px / SS, oy + py / SS) for px, py in l) + " Z" for l in loops)


def draw_part(tris, materials):
    labels, offset = raster(tris, None, materials)
    mats = list(materials)
    solid = labels > 0
    counts = {m: int(((labels - 1) // 3 == i)[solid].sum()) for i, m in enumerate(mats)}
    shapes = []
    # one base outline per material in its mid tone (largest material first), then the light and dark bands
    for i, mat in sorted(enumerate(mats), key=lambda t: -counts[t[1]]):
        if not counts[mat]:
            continue
        # grown by BASE_GROW so parts that meet in the model overlap instead of leaving an anti-aliased seam
        mmask = grow(solid & ((labels - 1) // 3 == i), BASE_GROW)
        d = trace_mask(mmask, offset)
        if d:
            shapes.append((materials[mat][1], d))
    for i, mat in enumerate(mats):
        if not counts[mat]:
            continue
        for tone in (0, 2):
            d = trace_mask(clean(labels == 1 + i * 3 + tone), offset, BAND_MIN_AREA)
            if d:
                shapes.append((materials[mat][tone], d))
    return shapes


def depth_order(part_tris, size, current):
    """Order parts so that, where two overlap, the nearer one comes later."""
    w, h = size
    zbuf = np.full((h, w), -np.inf)
    owner = np.full((h, w), -1, dtype=np.int32)
    names = sorted(part_tris)
    masks = {}
    for i, name in enumerate(names):
        img = Image.new("F", (w, h), -1e9)
        d = ImageDraw.Draw(img)
        m = Image.new("L", (w, h), 0)
        dm = ImageDraw.Draw(m)
        for depth, _, _, pts in sorted(part_tris[name], key=lambda t: t[0]):
            d.polygon(pts, fill=float(depth))
            dm.polygon(pts, fill=255)
        z = np.asarray(img)
        masks[name] = np.asarray(m) > 0
        nearer = masks[name] & (z > zbuf)
        zbuf[nearer] = z[nearer]
        owner[nearer] = i
    wins = {}
    for i, a in enumerate(names):
        for j, b in enumerate(names):
            if j <= i:
                continue
            both = masks[a] & masks[b]
            if not both.any():
                continue
            wa, wb = int((owner[both] == i).sum()), int((owner[both] == j).sum())
            if wa != wb:
                wins[(a, b)] = wa - wb  # >0: a in front of b
    # insertion by pairwise votes, starting from the current order for parts with no overlaps
    order = [p for p in current if p in part_tris] + [p for p in names if p not in current]
    changed = True
    rounds = 0
    while changed and rounds < 200:
        changed = False
        rounds += 1
        for i in range(len(order) - 1):
            for j in range(i + 1, len(order)):
                a, b = order[i], order[j]
                v = wins.get((a, b), -wins.get((b, a), 0))
                if v > 0:  # a is in front of b but drawn before it
                    order.insert(j, order.pop(i))
                    changed = True
                    break
            if changed:
                break
    return order


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("family")
    ap.add_argument("--wog", required=True)
    ap.add_argument("--force", action="store_true", help="redraw groups that already hold shapes")
    ap.add_argument("--only", help="comma-separated part groups to draw")
    args = ap.parse_args()
    paths = family_paths(args.family)
    with open(os.path.join(paths["dir"], "wog_map.json"), encoding="utf-8") as f:
        cfg = json.load(f)
    dims = Dimensions(paths["dimensions"])
    model = Model(args.wog, cfg)
    place = to_canvas(model, cfg, dims)
    materials = cfg["trace"]["materials"]
    part_tris = part_triangles(model, cfg, place)
    order = depth_order(part_tris, dims.canvas, dims.raw.get("assemblies", {}).get("default", []))

    for prefix, uri in (("", "http://www.w3.org/2000/svg"), ("inkscape", INK_NS), ("sodipodi", SODI_NS),
                        ("xlink", XLINK_NS)):
        ET.register_namespace(prefix, uri)
    tree = ET.parse(paths["svg"])
    root = tree.getroot()
    layer = next(g for g in root.findall(q("g")) if label(g) == "parts")
    groups = {label(g): g for g in layer.findall(q("g"))}
    only = set(args.only.split(",")) if args.only else None
    drawn = []
    for part in order:
        g = groups.get(part)
        if g is None:
            g = ET.SubElement(layer, q("g"), {"id": part, "{%s}label" % INK_NS: part})
            groups[part] = g
        if (only and part not in only) or (len(g) and not args.force):
            continue
        for child in list(g):
            g.remove(child)
        for i, (colour, d) in enumerate(draw_part(part_tris[part], materials)):
            ET.SubElement(g, q("path"), {"id": "%s_%d" % (part[2:], i), "d": d,
                                         "style": "fill:%s;fill-rule:evenodd;stroke:none" % colour})
        drawn.append(part)
    for part in order:
        layer.remove(groups[part])
        layer.append(groups[part])
    ET.indent(layer, space="  ", level=1)
    tree.write(paths["svg"], xml_declaration=True, encoding="utf-8")

    raw = dims.raw
    raw.setdefault("assemblies", {})["default"] = order
    raw["assemblies"]["note"] = "drawing order, bottom first; from the WOG model's depth (wog_trace.py)"
    for part in order:
        raw.setdefault("parts", {}).setdefault(part, {"method": "W", "notes": "traced from the WOG model"})
    with open(paths["dimensions"], "w", encoding="utf-8") as f:
        json.dump(raw, f, indent=2, ensure_ascii=False)
    with open(paths["palette"], "w", encoding="utf-8") as f:
        json.dump({"colors": [{"name": "%s_%s" % (m, TONES[i]), "hex": c}
                              for m, cs in materials.items() for i, c in enumerate(cs)]}, f, indent=2)
        f.write("\n")
    print("order:", " < ".join(p[len("g_" + args.family.lower()) + 1:] for p in order))
    print("drew %d group(s)" % len(drawn))


if __name__ == "__main__":
    main()
