"""Reference sheet: a World of Guns 3D model in orthographic side view against a family's graph art.

Reads the meshes written by wog_extract.py and the family's ArtSource/<Family>Vector/wog_map.json:

{
  "model": "m1_garand",
  "root": "m1_garand_hd/receiver",            # Transform path of the assembled gun
  "exclude": ["custom_", "_cut", "fire_muzzle"], # name fragments left out (cutaways, extras)
  "axes": {"forward": "-x", "up": "+y", "toward_viewer": "+z"},   # model axes; the viewer sees the right side
  "units_cm": 1.0,                              # model units per cm
  "align": {"model": "breech", "canvas": "CHAMBER_X,BORE_Y"},
  "breech": {"part": "barrel", "end": "rear"},  # model point lined up with the canvas point
  "bore": {"part": "barrel", "near": "front", "span_cm": 3},     # bore height: centre of this part near its end
  "map": {"g_m1rifle_receiver": ["receiver"], ...}               # graph part -> model object names
}

Writes into --out:
  wog_side.png         the model in orthographic side view, graph scale, each graph part in its own colour
  wog_vs_graph.png     model (top), graph art (middle), silhouette difference (bottom: red = model only,
                       blue = graph art only, grey = both)
  parts_sheet.png      one tile per mapped part: model silhouette (red) and graph part (blue) overlaid,
                       with box sizes in cm and IoU
  wog_trace.png        graph art with every model part's outline drawn over it (tracing aid)
  parts.json           the numbers in the tiles (boxes as [x0, x1, y0, y1] cm from "origin", default
                       BUTT_X,BORE_Y), plus overall lengths
With --svg-layer, wog_side.png is linked into the family SVG as the hidden, locked layer ref_wog
(reference layers are never exported).

The renders stay outside the repository with the model they come from; record the findings instead.

Usage:
    python -I ArtSource/LegacyGraph/wog_sheet.py <Family> --wog <wog_extract out dir> --out <dir>
"""
import argparse
import colorsys
import json
import os
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFont

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

from check_art import Art, union  # noqa: E402
from dimensions import SCALE_PX_PER_CM, Dimensions  # noqa: E402
from svg_extract import family_paths  # noqa: E402

SS = 2  # supersampling
BG = (158, 163, 153, 255)
LIGHT = np.array([0.35, 0.75, 0.55])


def axis(spec):
    sign = -1.0 if spec[0] == "-" else 1.0
    return sign, "xyz".index(spec[1])


PIECE_AXES = {"forward": 0, "up": 1, "toward_viewer": 2}


def cut_pieces(objects, pieces):
    """``pieces`` {object: [{"name", "axis": forward|up|toward_viewer, "above_cm" | "below_cm", "within", "cut"}]}: the object's
    faces whose centre lies beyond the bound on that axis (gun cm, after the axes are applied) become an object of
    their own under the given name (a bolt handle modelled in one mesh with the bolt). Listed in order; a face
    goes to the first piece it falls in."""
    if not pieces:
        return objects
    out = []
    for name, v, f in objects:
        rules = pieces.get(name)
        if not rules:
            out.append((name, v, f))
            continue
        for r in rules:
            if r.get("cut"):
                # triangles crossing the bound are cut on it first, so the piece ends on a straight line
                v, f = split_at(v, f, PIECE_AXES[r["axis"]], r.get("above_cm", r.get("below_cm")))
        left = np.ones(len(f), bool)
        centre = v[f].mean(axis=1)
        for r in rules:
            c = centre[:, PIECE_AXES[r["axis"]]]
            sel = left & ((c > r["above_cm"]) if "above_cm" in r else (c < r["below_cm"]))
            for ax, (lo, hi) in r.get("within", {}).items():
                # and only inside this span on another axis (a stock wall just where it covers a slide)
                sel &= (centre[:, PIECE_AXES[ax]] >= lo) & (centre[:, PIECE_AXES[ax]] <= hi)
            if sel.any():
                out.append(_compact(r["name"], v, f[sel]))
            left &= ~sel
        out.append(_compact(name, v, f[left]))
    return out


def _compact(name, v, f):
    used, inv = np.unique(f, return_inverse=True)
    return name, v[used], inv.reshape(f.shape).astype(f.dtype)


def split_at(v, f, axis, level):
    """Cut every triangle that crosses the plane v[:, axis] == level, so no edge passes through it."""
    v = list(map(tuple, v))
    out = []
    cache = {}

    def cut(i, j):
        key = (min(i, j), max(i, j))
        if key not in cache:
            a, b = np.asarray(v[i]), np.asarray(v[j])
            t = (level - a[axis]) / (b[axis] - a[axis])
            v.append(tuple(a + (b - a) * t))
            cache[key] = len(v) - 1
        return cache[key]

    for tri in f:
        s = [v[i][axis] - level for i in tri]
        neg = [k for k in range(3) if s[k] < -1e-9]
        pos = [k for k in range(3) if s[k] > 1e-9]
        if not neg or not pos:
            out.append(tuple(tri))
            continue
        # the lone vertex on one side, the other two on the other side (or one on the plane)
        lone = neg[0] if len(neg) == 1 else pos[0]
        a, b, c = tri[lone], tri[(lone + 1) % 3], tri[(lone + 2) % 3]
        sb, sc = v[b][axis] - level, v[c][axis] - level
        if abs(sb) <= 1e-9 or abs(sc) <= 1e-9:
            # one vertex on the plane: two triangles
            if abs(sb) <= 1e-9:            # b on the plane: cut a-c
                m = cut(a, c)
                out += [(a, b, m), (b, c, m)]
            else:                          # c on the plane: cut a-b
                m = cut(a, b)
                out += [(a, m, c), (m, b, c)]
            continue
        ab, ac = cut(a, b), cut(a, c)
        out += [(a, ab, ac), (ab, b, c), (ab, c, ac)]
    return np.asarray(v, dtype=np.float64), np.asarray(out, dtype=f.dtype)


def bend(v, f, b):
    """Lengthen and kink the part of an object below a knee (local cm), for a variant the model lacks,
    such as a longer magazine made of two bodies welded at an angle. Above knee_up: unchanged. Between
    cut_up and knee_up: stretched downward by extend. Below cut_up (a floor plate or flange): moved down
    by extend unchanged. Then everything below the knee turns by angle_deg about (pivot_forward, knee_up),
    positive turning the lower end forward. Triangles crossing either level are cut there first, so the
    walls stay straight on both sides of the kink."""
    k, c, e = b["knee_up"], b["cut_up"], b["extend"]
    v, f = split_at(v, f, 1, k)
    v, f = split_at(v, f, 1, c)
    v = v.copy()
    low = v[:, 1] < k - 1e-9
    u = v[low, 1]
    stretched = k + (u - k) * (k - c + e) / (k - c)
    u2 = np.where(u >= c - 1e-9, stretched, u - e)
    a = np.radians(b["angle_deg"])
    df, du = v[low, 0] - b["pivot_forward"], u2 - k
    v[low, 0] = b["pivot_forward"] + df * np.cos(a) - du * np.sin(a)
    v[low, 1] = k + df * np.sin(a) + du * np.cos(a)
    return v, f


class Model:
    def __init__(self, wog_dir, cfg):
        with open(os.path.join(wog_dir, "parts.json"), encoding="utf-8") as f:
            parts = json.load(f)["parts"]
        arrays = np.load(os.path.join(wog_dir, "meshes.npz"))
        root = cfg["root"]
        self.objects = []
        for p in parts:
            if not (p["path"] == root or p["path"].startswith(root + "/")):
                continue
            if any(x in p["name"] for x in cfg.get("exclude", [])) or p["name"] in cfg.get("exclude_exact", ()):
                continue
            self.objects.append((p["name"], arrays[p["key"] + "_v"].astype(np.float64), arrays[p["key"] + "_f"]))
        u = 1.0 / cfg.get("units_cm", 1.0)
        ax = cfg["axes"]
        fs, fi = axis(ax["forward"])
        us, ui = axis(ax["up"])
        vs, vi = axis(ax["toward_viewer"])
        # model -> (forward cm, up cm, toward viewer cm)
        self.local = lambda v: np.c_[fs * v[:, fi] * u, us * v[:, ui] * u, vs * v[:, vi] * u]
        self.objects = [(n, self.local(v), f) for n, v, f in self.objects]
        # "moves": {object: [forward, up, toward viewer] cm}: seats an object the model keeps in an exploded
        # (disassembly) position, such as a scope mount floating above the receiver
        moves = {k: v for k, v in cfg.get("moves", {}).items() if not k.startswith("_")}
        missing = sorted(set(moves) - {n for n, _, _ in self.objects})
        if missing:
            raise KeyError("moves name objects the model does not keep: %s" % ", ".join(missing))
        self.objects = [(n, v + np.asarray(moves[n], dtype=np.float64) if n in moves else v, f)
                        for n, v, f in self.objects]
        # "stretches": [{"objects": [...], "axis": forward|up|toward_viewer, "above_cm" | "below_cm": c, "by_cm": d}]: the
        # end of an object beyond c on that axis moves along it by d, which lengthens or shortens what joins it to the
        # rest, for a variant the model lacks (a longer barrel, a lower turret cap)
        for st in cfg.get("stretches", []):
            missing = sorted(set(st["objects"]) - {n for n, _, _ in self.objects})
            if missing:
                raise KeyError("stretches name objects the model does not keep: %s" % ", ".join(missing))

            def stretch(v, st=st):
                a = PIECE_AXES[st["axis"]]
                end = v[:, a] > st["above_cm"] if "above_cm" in st else v[:, a] < st["below_cm"]
                v = v.copy()
                v[end, a] += st["by_cm"]
                return v
            self.objects = [(n, stretch(v), f) if n in st["objects"] else (n, v, f) for n, v, f in self.objects]
        for b in cfg.get("bends", []):
            self.objects = [(n, *bend(v, f, b)) if n in b["objects"] else (n, v, f) for n, v, f in self.objects]
        # "turns": [{"objects": [...], "about": [up, toward viewer] cm, "deg": d}]: objects turned about a line
        # running forward through that point; a positive d brings the near side (toward the viewer) up, as a
        # bolt lifted open brings its handle up from the right side
        for t in cfg.get("turns", []):
            a = np.radians(t["deg"])
            cu, cz = t["about"]

            def turn(v, a=a, cu=cu, cz=cz):
                du, dz = v[:, 1] - cu, v[:, 2] - cz
                return np.c_[v[:, 0], cu + du * np.cos(a) + dz * np.sin(a), cz + dz * np.cos(a) - du * np.sin(a)]
            missing = sorted(set(t["objects"]) - {n for n, _, _ in self.objects})
            if missing:
                raise KeyError("turns name objects the model does not keep: %s" % ", ".join(missing))
            self.objects = [(n, turn(v), f) if n in t["objects"] else (n, v, f) for n, v, f in self.objects]
        self.objects = cut_pieces(self.objects, cfg.get("pieces", {}))
        self.names = sorted({n for n, _, _ in self.objects})

    def verts_of(self, name):
        vs = [v for n, v, _ in self.objects if n == name]
        if not vs:
            raise KeyError("model has no object %r" % name)
        return np.vstack(vs)


def to_canvas(model, cfg, dims):
    """Function (forward cm, up cm) -> canvas px, from the alignment in wog_map.json."""
    b = cfg["breech"]
    v = model.verts_of(b["part"])
    bx = v[:, 0].min() if b["end"] == "rear" else v[:, 0].max()
    bore = cfg["bore"]
    v = model.verts_of(bore["part"])
    edge = v[:, 0].max() if bore["near"] == "front" else v[:, 0].min()
    near = v[np.abs(v[:, 0] - edge) <= bore.get("span_cm", 3)]
    by = (near[:, 1].min() + near[:, 1].max()) / 2
    cx, cy = dims.point(cfg["align"]["canvas"])
    s = SCALE_PX_PER_CM
    return lambda f, u: (cx + (f - bx) * s, cy - (u - by) * s)


def render(model, mapping, place, size, only=None):
    """Painter's-algorithm render of the model; returns RGBA image and per-graph-part alpha masks."""
    w, h = size
    owner = {}
    for part, names in mapping.items():
        for n in names:
            owner[n] = part
    parts = sorted(mapping)
    hue = {p: i / max(1, len(parts)) for i, p in enumerate(parts)}
    tris = []
    for name, v, f in model.objects:
        if only is not None and owner.get(name) not in only:
            continue
        x, y = place(v[:, 0], v[:, 1])
        z = v[:, 2]
        p = v[f]
        n = np.cross(p[:, 1] - p[:, 0], p[:, 2] - p[:, 0])
        n /= np.linalg.norm(n, axis=1, keepdims=True) + 1e-12
        shade = 0.45 + 0.55 * np.abs(n @ LIGHT)
        part = owner.get(name)
        for t, tri in enumerate(f):
            tris.append((z[tri].max(), part, shade[t], [(x[i] * SS, y[i] * SS) for i in tri]))
    tris.sort(key=lambda t: t[0])
    img = Image.new("RGBA", (w * SS, h * SS), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    masks = {p: Image.new("L", (w * SS, h * SS), 0) for p in parts}
    mdraw = {p: ImageDraw.Draw(m) for p, m in masks.items()}
    for _, part, shade, pts in tris:
        if part is None:
            r, g, b = (0.55 * shade,) * 3
        else:
            r, g, b = colorsys.hsv_to_rgb(hue[part], 0.55, 0.35 + 0.6 * shade)
        draw.polygon(pts, fill=(int(r * 255), int(g * 255), int(b * 255), 255))
        if part is not None:
            mdraw[part].polygon(pts, fill=255)
    img = img.resize((w, h), Image.LANCZOS)
    masks = {p: np.asarray(m.resize((w, h), Image.BILINEAR), dtype=np.float64) for p, m in masks.items()}
    return img, masks


def add_svg_layer(svg_path, png, w, h):
    import xml.etree.ElementTree as ET
    from svg_extract import INK_NS, SODI_NS, XLINK_NS, label, q
    for prefix, uri in (("", "http://www.w3.org/2000/svg"), ("inkscape", INK_NS), ("sodipodi", SODI_NS),
                        ("xlink", XLINK_NS)):
        ET.register_namespace(prefix, uri)
    tree = ET.parse(svg_path)
    root = tree.getroot()
    layer = next((g for g in root.findall(q("g")) if label(g) == "ref_wog"), None)
    if layer is None:
        layer = ET.Element(q("g"), {"id": "ref_wog", "{%s}label" % INK_NS: "ref_wog",
                                    "{%s}groupmode" % INK_NS: "layer", "style": "display:none",
                                    "{%s}insensitive" % SODI_NS: "true"})
        children = list(root)
        at = next((i for i, c in enumerate(children) if label(c) == "datums"), len(children))
        root.insert(at, layer)
    for child in list(layer):
        layer.remove(child)
    href = os.path.relpath(png, os.path.dirname(svg_path)).replace("\\", "/")
    ET.SubElement(layer, q("image"), {"id": "ref_wog_image", "{%s}href" % XLINK_NS: href, "x": "0", "y": "0",
                                      "width": str(w), "height": str(h), "preserveAspectRatio": "none",
                                      "style": "opacity:0.6"})
    tree.write(svg_path, xml_declaration=True, encoding="utf-8")
    print("ref_wog layer ->", href)


def font(size):
    for name in ("malgun.ttf", "arial.ttf"):
        try:
            return ImageFont.truetype(name, size)
        except OSError:
            pass
    return ImageFont.load_default()


def box(mask):
    ys, xs = np.nonzero(mask >= 128)
    if not len(xs):
        return None
    return xs.min(), ys.min(), xs.max() + 1, ys.max() + 1


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("family")
    ap.add_argument("--wog", required=True, help="wog_extract.py output folder")
    ap.add_argument("--out", required=True)
    ap.add_argument("--manifest", help="graph manifest (default: the family's texture folder)")
    ap.add_argument("--svg-layer", action="store_true",
                    help="put wog_side.png (linked, not embedded) into the family SVG as the hidden, locked layer ref_wog")
    args = ap.parse_args()
    paths = family_paths(args.family)
    with open(os.path.join(paths["dir"], "wog_map.json"), encoding="utf-8") as f:
        cfg = json.load(f)
    dims = Dimensions(paths["dimensions"])
    art = Art(args.manifest or paths["manifest"], dims)
    model = Model(args.wog, cfg)
    mapping = {k: v for k, v in cfg["map"].items()}
    unknown = sorted({n for names in mapping.values() for n in names} - set(model.names))
    if unknown:
        sys.exit("names not in the model: %s\nmodel objects: %s" % (unknown, ", ".join(model.names)))
    unmapped = sorted(set(model.names) - {n for names in mapping.values() for n in names})
    place = to_canvas(model, cfg, dims)
    W, H = dims.canvas
    os.makedirs(args.out, exist_ok=True)

    img, masks = render(model, mapping, place, (W, H))
    side = Image.new("RGBA", (W, H), BG)
    side.alpha_composite(img)
    side.save(os.path.join(args.out, "wog_side.png"))

    # tracing aid: graph art with each model part's outline in that part's colour
    trace = Image.new("RGBA", (W, H), BG)
    for k in art.assembly():
        p = art.parts[k]
        trace.alpha_composite(art.rgba(k), (p["x"], p["y"]))
    lines = np.zeros((H, W, 4), dtype=np.uint8)
    parts_sorted = sorted(mapping)
    for i, part in enumerate(parts_sorted):
        m = masks[part] >= 128
        edge = m & ~(np.roll(m, 1, 0) & np.roll(m, -1, 0) & np.roll(m, 1, 1) & np.roll(m, -1, 1))
        r, g, b = colorsys.hsv_to_rgb(i / max(1, len(parts_sorted)), 0.9, 1.0)
        lines[edge] = (int(r * 255), int(g * 255), int(b * 255), 255)
    trace.alpha_composite(Image.fromarray(lines))
    trace.save(os.path.join(args.out, "wog_trace.png"))
    if args.svg_layer:
        add_svg_layer(paths["svg"], os.path.join(args.out, "wog_side.png"), W, H)

    # whole-gun comparison
    graph = Image.new("RGBA", (W, H), BG)
    keys = art.assembly()
    for k in keys:
        p = art.parts[k]
        graph.alpha_composite(art.rgba(k), (p["x"], p["y"]))
    m_all = np.asarray(img.getchannel("A"), dtype=np.float64) >= 128
    g_all = union([art.alpha(k) for k in keys]) >= 128
    diff = np.zeros((H, W, 4), dtype=np.uint8)
    diff[...] = BG
    diff[m_all & g_all] = (120, 120, 120, 255)
    diff[m_all & ~g_all] = (220, 40, 40, 255)
    diff[~m_all & g_all] = (40, 90, 230, 255)
    sheet = Image.new("RGBA", (W, H * 3), BG)
    for i, im in enumerate((side, graph, Image.fromarray(diff))):
        sheet.paste(im, (0, i * H))
    d = ImageDraw.Draw(sheet)
    f = font(22)
    for i, text in enumerate(("WOG %s, orthographic right side, graph scale, breech aligned" % cfg["model"],
                              "graph art (%s)" % args.family,
                              "red: model only   blue: graph art only   grey: both")):
        d.text((12, i * H + 8), text, fill=(20, 20, 20, 255), font=f)
    sheet.save(os.path.join(args.out, "wog_vs_graph.png"))

    def span_cm(mask):
        xs = np.nonzero(mask.any(axis=0))[0]
        return (xs.max() + 1 - xs.min()) / SCALE_PX_PER_CM if len(xs) else None

    report = {"model": cfg["model"], "overall_cm": {"model": span_cm(m_all), "graph": span_cm(g_all)},
              "unmapped_model_objects": unmapped, "parts": {}}

    # per-part tiles; positions in cm from the family's first datum pair (butt, bore)
    origin = cfg.get("origin", "BUTT_X,BORE_Y")
    ox, oy = dims.point(origin)
    report["origin"] = origin
    tiles = []
    for part in sorted(mapping):
        mm = masks[part]
        if part not in art.parts:
            continue
        gm = art.alpha(part)
        bm, bg = box(mm), box(gm)
        if bm is None or bg is None:
            continue
        x0, y0 = min(bm[0], bg[0]) - 12, min(bm[1], bg[1]) - 12
        x1, y1 = max(bm[2], bg[2]) + 12, max(bm[3], bg[3]) + 12
        x0, y0, x1, y1 = max(0, x0), max(0, y0), min(W, x1), min(H, y1)
        a, b = mm[y0:y1, x0:x1] >= 128, gm[y0:y1, x0:x1] >= 128
        tile = np.zeros((y1 - y0, x1 - x0, 4), dtype=np.uint8)
        tile[...] = (235, 235, 230, 255)
        tile[a & b] = (110, 110, 110, 255)
        tile[a & ~b] = (220, 40, 40, 255)
        tile[~a & b] = (40, 90, 230, 255)
        iou = (a & b).sum() / max(1, (a | b).sum())
        s = SCALE_PX_PER_CM
        entry = {"model": mapping[part], "iou": round(float(iou), 3),
                 "model_box_cm": [round((bm[2] - bm[0]) / s, 2), round((bm[3] - bm[1]) / s, 2)],
                 "graph_box_cm": [round((bg[2] - bg[0]) / s, 2), round((bg[3] - bg[1]) / s, 2)],
                 "model_xy_cm": [round((bm[0] - ox) / s, 2), round((bm[2] - ox) / s, 2), round((bm[1] - oy) / s, 2), round((bm[3] - oy) / s, 2)],
                 "graph_xy_cm": [round((bg[0] - ox) / s, 2), round((bg[2] - ox) / s, 2), round((bg[1] - oy) / s, 2), round((bg[3] - oy) / s, 2)],
                 "offset_cm": [round(((bg[0] + bg[2]) - (bm[0] + bm[2])) / 2 / s, 2),
                               round(((bg[1] + bg[3]) - (bm[1] + bm[3])) / 2 / s, 2)]}
        report["parts"][part] = entry
        tiles.append((part, entry, Image.fromarray(tile)))

    # lay tiles out in rows no wider than the canvas, scaled so small parts stay readable
    f_small = font(18)
    rows, row, row_w = [], [], 0
    prepared = []
    for part, entry, t in tiles:
        k = min(3.0, max(1.0, 160 / max(1, t.height)), 1300 / t.width) if t.width < 1300 else 1300 / t.width
        t = t.resize((max(1, round(t.width * k)), max(1, round(t.height * k))), Image.NEAREST)
        if t.width < 300:  # leave room for the label
            pad = Image.new("RGBA", (300, t.height), (250, 250, 246, 255))
            pad.paste(t, (0, 0))
            t = pad
        prepared.append((part, entry, t, k))
    for item in prepared:
        w = item[2].width + 20
        if row and row_w + w > W:
            rows.append(row)
            row, row_w = [], 0
        row.append(item)
        row_w += w
    if row:
        rows.append(row)
    heights = [max(it[2].height for it in r) + 78 for r in rows]
    out = Image.new("RGBA", (W, sum(heights) + 50), (250, 250, 246, 255))
    d = ImageDraw.Draw(out)
    d.text((12, 10), "%s vs WOG %s: red = model only, blue = graph art only, grey = both; boxes w x h in cm, "
                     "offset = graph centre - model centre (cm, +x toward the muzzle, +y down)" % (args.family, cfg["model"]),
           fill=(20, 20, 20, 255), font=f_small)
    y = 50
    for r, hgt in zip(rows, heights):
        x = 10
        for part, e, t, k in r:
            out.paste(t, (x, y + 70))
            short = part.split("_", 2)[-1]
            d.text((x, y), "%s  IoU %.2f  (x%.1f)" % (short, e["iou"], k), fill=(20, 20, 20, 255), font=f_small)
            d.text((x, y + 22), "model %.1f x %.1f   graph %.1f x %.1f" % (*e["model_box_cm"], *e["graph_box_cm"]),
                   fill=(60, 60, 60, 255), font=f_small)
            d.text((x, y + 44), "offset %+.1f, %+.1f" % tuple(e["offset_cm"]), fill=(60, 60, 60, 255), font=f_small)
            x += t.width + 20
        y += hgt
    out.save(os.path.join(args.out, "parts_sheet.png"))
    with open(os.path.join(args.out, "parts.json"), "w", encoding="utf-8") as f:
        json.dump(report, f, indent=1)
    print("overall: model %.1f cm, graph %.1f cm" % (report["overall_cm"]["model"], report["overall_cm"]["graph"]))
    for part, e in report["parts"].items():
        print("%-28s IoU %.2f  model %5.1f x %4.1f  graph %5.1f x %4.1f  offset %+5.1f %+5.1f"
              % (part, e["iou"], *e["model_box_cm"], *e["graph_box_cm"], *e["offset_cm"]))
    if unmapped:
        print("model objects not mapped:", ", ".join(unmapped))


if __name__ == "__main__":
    main()
