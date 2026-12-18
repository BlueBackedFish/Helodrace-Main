"""Draw a family's part groups from a World of Guns 3D model: orthographic side projections traced to vectors.

Each graph part (wog_map.json "map", plus "trace.split" parts cut out of another part by depth) is
projected alone, so parts hidden by others are drawn whole (Rules §6). Each outline is grown by
one pixel so parts that touch in the model overlap in the art (Rules §5).

Tones follow the graph art rule (Rules §4, Z depth): the nearer a surface is to the viewer, the
lighter it is. The model's depth toward the viewer is posterized into LEVELS flat steps per
material, over that material's depth range across the whole gun, so the same depth has the same
tone in every part. Parts (or the listed objects of a part) marked "cylinder" take, per column, the depth of the object's nearest
point there: a round part gets one flat colour per section, lighter where it is thicker, and no
highlight stripe. Parts marked "flat" are one colour (their median depth). The levels are traced
as nested shapes (the part's outline in its darkest level, then every step nearer laid over it),
so steps never leave see-through slivers.

The drawing order of the parts comes from the model's depth: wherever two parts overlap in the side
view, the one nearer the viewer is drawn later.

wog_map.json "trace" section:
  "materials": {"metal": ["#far", ..., "#near"], ...}   LEVELS colours each, far (dark) to near (light)
  "parts": {"g_part": {"material": "metal", "objects": {"bullet_1": "copper"},
                       "tip": {"material": "copper", "from_rear_cm": 6.33},
                       "cylinder": true or ["barrel", ...], "round_columns": ["gas_cylinder"], "flat": false}}
      round_columns: objects flat per column only where that column's depth arches like a round section
      objects: material per model object; tip: faces further forward than from_rear_cm from each
      object's rear end take that material (bullets of one-piece cartridge meshes)
  "order": [["g_stock", "g_op_rod"]]   pairs pinned bottom-first where the depth vote picks the wrong one
  "draw_order": ["g_a", "g_b", ...]    the whole bottom-first order instead of the depth vote
  "slices": {"receiver": {"step_cm": 0.4, "keep": {"g_receiver": [[1.0, 9]], "g_receiver_inner": [[-9, -1.0]]}}}
      cut an object into depth layers and keep only the listed ones, each part taking its own
  "parts": {"g_stock": {"paint": {"stock": {"inside": [[x, y], ...], "levels": [4, 1]}}}}
      the object takes step levels[0] inside the canvas polygon and levels[1] outside it
  "flat_levels": {"windage_knob": 5}   one depth step for the whole object
  "groove": [{"part": "g_handguard", "by": "g_op_rod", "level": 1}]   where the by part is nearer,
      the part keeps a groove floor in that depth step (draw the by part above the part)
  "square_muzzle": true   outlines ending at the muzzle get an upright front face (Rules §2)
  "fit_arcs": true   runs of short facets bending one way that lie on one circle are drawn as arcs
  "graft": [{"part": "g_grip", "svg": "ArtSource/<Fam>Vector/<fam>.svg", "shapes": ["kra_18"], "after": "g_stock"}]
      shapes the model lacks (an M1A1's pistol grip and folding stock) taken from the old drawing: its butt
      and bore datums are put on this canvas's, each fill recoloured to the nearest colour of the finish
      (of the palettes named in "materials", all when left out), or with "spread": "<material>" the
      old colours' order of lightness spread over that material's steps
  "redraw": {"front_sight": [{"level": 3, "d": "M ... A ... Z"}]}   an object's traced polygon replaced
      by hand-fitted primitives (arcs for curved outlines); the path d is in canvas px
  "cut_behind": [["g_gas_system", "g_barrel"]]   take the upper part's pixels that lie behind the lower part out of it
  "split": {"g_receiver_inner": {"from": "g_receiver", "keep": "far", "material": "metal_far"}}
      the source part keeps the faces nearer the viewer than the bore plane, the split part the far ones

Each model object is projected, toned and traced on its own and becomes a sub-group (labelled with
the object name) of its part group; the sub-groups are stacked by the same depth vote as the parts.

Writes the part groups into the family SVG (only empty groups, or every listed group with --force),
reorders the groups, writes assemblies.default into dimensions.json and the colours into palette.json.

Usage:
    python -I ArtSource/LegacyGraph/wog_trace.py <Family> --wog <wog_extract out dir> [--force] [--only g_a,g_b]
        [--slice-sheet <dir>]
"""
import argparse
import json
import os
import re
import sys
import xml.etree.ElementTree as ET

import numpy as np
from PIL import Image, ImageDraw

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

from dimensions import SCALE_PX_PER_CM, Dimensions  # noqa: E402
from svg_extract import INK_NS, SODI_NS, XLINK_NS, family_paths, label, q  # noqa: E402
from trace_regions import area, boundary_loops, simplify  # noqa: E402
from wog_sheet import Model, to_canvas  # noqa: E402

SS = 4            # supersampling of the projection before tracing
EPSILON = 0.35    # simplification tolerance, canvas px
MIN_AREA = 1.5    # smallest traced outline piece, canvas px²
STEP_MIN_AREA = 8.0  # smallest depth step, canvas px²
STEP_OPEN = 6     # depth steps thinner than about 2 * STEP_OPEN / SS canvas px (3 px) are dropped
BASE_GROW = 4     # outlines grow by BASE_GROW / SS canvas px (1 px)
LEVELS = 6        # depth steps per material (the guide allows 4-6)
CIRCLE_TOL = 0.35   # a loop is a circle when no point is further than this (canvas px) off it
CIRCLE_MIN_R = 1.2  # smallest circle radius, canvas px
CUT_EPS_CM = 0.05   # cut_behind: the lower part must be this much nearer
SPLIT_SPAN_CM = 0.3  # a piece is cut at the bore plane only if it reaches this far to both sides
RANGE_PCT = (0.5, 99.9)  # depth range of a material: these percentiles of its projected area


def components(v, f):
    """Connected piece index of every triangle (vertices at the same position count as shared)."""
    _, inv = np.unique(np.round(v, 3), axis=0, return_inverse=True)
    ff = inv.ravel()[f]
    parent = np.arange(ff.max() + 1)

    def find(a):
        while parent[a] != a:
            parent[a] = parent[parent[a]]
            a = parent[a]
        return a

    for a, b, c in ff:
        ra = find(a)
        parent[find(b)] = ra
        parent[find(c)] = ra
    return np.array([find(a) for a in ff[:, 0]])


def clip_slab(tri, z0, z1):
    """The part of a 3D triangle with z0 <= z <= z1, as a fan of triangles (Sutherland-Hodgman)."""
    poly = [np.asarray(p, float) for p in tri]
    for keep_above, zc in ((True, z0), (False, z1)):
        out = []
        for i in range(len(poly)):
            a, b = poly[i], poly[(i + 1) % len(poly)]
            ina = a[2] >= zc if keep_above else a[2] <= zc
            inb = b[2] >= zc if keep_above else b[2] <= zc
            if ina:
                out.append(a)
            if ina != inb:
                out.append(a + (b - a) * (zc - a[2]) / (b[2] - a[2]))
        poly = out
        if len(poly) < 3:
            return []
    return [(poly[0], poly[i], poly[i + 1]) for i in range(1, len(poly) - 1)]


def part_triangles(model, cfg, place):
    """{graph part: [(depth, material, [(x, y)*3] canvas px, [z]*3, object index)]}

    A part with a "split" goes piece by piece: every connected piece of its objects goes whole to the
    near or the far part by its centre depth; only a piece that spans the bore plane by more than
    SPLIT_SPAN_CM on both sides is cut there, triangle by triangle."""
    tr = cfg.get("trace", {})
    owner = {n: p for p, names in cfg["map"].items() for n in names}
    specs = tr.get("parts", {})
    split_of = {v["from"]: (k, v.get("keep", "far")) for k, v in tr.get("split", {}).items()}
    out = {}
    names = [o[0] for o in model.objects]
    slices = tr.get("slices", {})
    for oi, (name, v, f) in enumerate(model.objects):
        part = owner.get(name)
        if part is None:
            continue
        if name in slices:
            slice_object(name, v, f, slices[name], specs.get(part, {}), place, names, out)
            continue
        spec = specs.get(part, {})
        mat_default = spec.get("objects", {}).get(name, spec.get("material", "metal"))
        x, y = place(v[:, 0], v[:, 1])
        p = v[f]
        depth = p[:, :, 2].max(axis=1)
        centre_z = p[:, :, 2].mean(axis=1)
        fwd = p[:, :, 0].mean(axis=1)
        rear = v[:, 0].min()
        tip = spec.get("tip")
        far = None
        if part in split_of:
            comp = components(v, f)
            far = np.zeros(len(f), bool)
            for c in np.unique(comp):
                sel = comp == c
                zs = v[f[sel].ravel(), 2]
                if zs.min() < -SPLIT_SPAN_CM and zs.max() > SPLIT_SPAN_CM:
                    far[sel] = centre_z[sel] < 0
                else:
                    far[sel] = zs.mean() < 0
        for t, tri in enumerate(f):
            mat = mat_default
            if tip and fwd[t] - rear > tip["from_rear_cm"]:
                mat = tip["material"]
            target = part
            if far is not None:
                other, keep = split_of[part]
                if far[t] == (keep == "far"):
                    target = other
                    mat = tr["split"][other].get("material", mat)
            out.setdefault(target, []).append((depth[t], mat, [(x[i], y[i]) for i in tri],
                                               [v[i, 2] for i in tri], oi))
    return out, names


RECESS_CM = 0.5       # a painted object's pixel this far behind the surface on both sides of it is a recess
RECESS_SPAN_PX = 40  # canvas px looked at on each side (across a sling slot, about 30 px wide)


def recess_mask(mat_img, z_img, depth_cm=None, span_px=None):
    """Pixels of an object lying in a pit of its own surface (the inner wall of a sling slot or an
    inletting): more than RECESS_CM behind the nearest surface on both sides, left and right or above
    and below. A rounded edge has the surface on one side only, so it is not a recess."""
    from scipy.ndimage import maximum_filter1d
    z = np.where(mat_img > 0, z_img, -1e9).astype(float)
    n = (span_px or RECESS_SPAN_PX) * SS | 1
    h = n // 2 + 1
    out = np.zeros(z.shape, bool)
    for axis in (0, 1):
        c = maximum_filter1d(z, n, axis=axis, mode="constant", cval=-1e9)   # centred window of n px
        pad = [(0, 0), (0, 0)]
        pad[axis] = (h, h)
        cp = np.pad(c, pad, constant_values=-1e9)
        L = z.shape[axis]
        before = np.take(cp, np.arange(0, L), axis=axis)            # window ending 1 px before the pixel
        after = np.take(cp, np.arange(2 * h, 2 * h + L), axis=axis)  # window starting 1 px after it
        out |= np.minimum(before, after) - z > (depth_cm or RECESS_CM)
    return out & (mat_img > 0)


def painted_levels(paint, mat_img, offset, z_img=None):
    """Depth step image of a painted object: paint["levels"] = [inside, outside] of the polygon
    paint["inside"] (canvas px). Used where the art keeps a line of the legacy picture (the stock's
    light upper half) instead of depth steps. With z_img, recesses of the surface (recess_mask) take
    one step below the darker paint level, so a sling slot's wall shows inside the slot."""
    h, w = mat_img.shape
    ox, oy = offset
    img = Image.new("L", (w, h), 0)
    ImageDraw.Draw(img).polygon([((x - ox) * SS, (y - oy) * SS) for x, y in paint["inside"]], fill=1)
    inside = np.asarray(img) > 0
    out = np.where(inside, paint["levels"][0], paint["levels"][1])
    rec = paint.get("recess", True)
    if z_img is not None and rec:
        # paint["recess"]: true (defaults) or {"cm", "span_px", "level"} for shallow grooves such as a slide
        # handle's ribs
        rec = rec if isinstance(rec, dict) else {}
        mask = recess_mask(mat_img, z_img, rec.get("cm"), rec.get("span_px"))
        out = np.where(mask, rec.get("level", max(min(paint["levels"]) - 1, 0)), out)
    return out


def slice_levels(by_obj, ranges, cfg):
    """Depth step of each sliced layer of a part: the nearest layer takes the step of its front
    depth, and every layer behind it one step darker, so adjacent layers (a groove floor and the
    wall around it) always differ by a step even when they are closer than a step apart."""
    owner_mat = {}
    for name, part in ((n, p) for p, ns in cfg["map"].items() for n in ns):
        spec = cfg.get("trace", {}).get("parts", {}).get(part, {})
        owner_mat[name] = spec.get("objects", {}).get(name, spec.get("material", "metal"))
    layers = {}
    for obj in by_obj:
        base, sep, rng = obj.partition(" z ")
        if sep:
            layers.setdefault(base, []).append((float(rng.split("..")[1]), obj))
    out = {}
    for base, items in layers.items():
        items.sort(reverse=True)
        lo, hi = ranges[owner_mat.get(base, "metal")]
        top = int(np.clip(np.floor((items[0][0] - lo) / (hi - lo) * LEVELS), 0, LEVELS - 1))
        top = min(top, cfg["trace"].get("slices", {}).get(base, {}).get("top_level", LEVELS - 1))
        for rank, (_, obj) in enumerate(items):
            out[obj] = max(top - rank, 0)
    return out


def slice_object(name, v, f, spec, part_spec, place, names, out):
    """Cut one object into depth layers step_cm thick, from its nearest point back; every layer is
    its own drawn object ("name z a..b"). keep maps a graph part to the depth ranges whose layers
    it takes (a layer goes by its middle depth); layers in no range are left out, so a wall can be
    drawn without what lies between it and the viewer or the other wall. Each layer is one colour
    (slice_levels)."""
    step = spec.get("step_cm", 0.4)
    zmax, zmin = float(v[:, 2].max()), float(v[:, 2].min())
    mat = part_spec.get("objects", {}).get(name, part_spec.get("material", "metal"))
    tris = v[f]
    top = zmax
    while top > zmin:
        z0, z1 = max(top - step, zmin), top
        top -= step
        mid = (z0 + z1) / 2
        target = next((p for p, ranges in spec["keep"].items() if any(a <= mid <= b for a, b in ranges)), None)
        if target is None:
            continue
        sel = (tris[:, :, 2].max(axis=1) >= z0) & (tris[:, :, 2].min(axis=1) <= z1)
        pieces = [piece for tri in tris[sel] for piece in clip_slab(tri, z0, z1)]
        if not pieces:
            continue
        oi = len(names)
        names.append("%s z %.1f..%.1f" % (name, z0, z1))
        for a, b, c in pieces:
            P = np.array([a, b, c])
            x, y = place(P[:, 0], P[:, 1])
            out.setdefault(target, []).append((P[:, 2].max(), mat, list(zip(x, y)), list(P[:, 2]), oi))


def raster(tris, materials):
    """Painter's raster of one part at SS: material image (0 empty, else 1 + index), depth image
    (cm toward the viewer, interpolated over each triangle), object image, and the box origin."""
    xs = np.array([pt[0] for _, _, pts, _, _ in tris for pt in pts])
    ys = np.array([pt[1] for _, _, pts, _, _ in tris for pt in pts])
    x0, y0 = int(np.floor(xs.min())) - 3, int(np.floor(ys.min())) - 3
    x1, y1 = int(np.ceil(xs.max())) + 3, int(np.ceil(ys.max())) + 3
    w, h = (x1 - x0) * SS, (y1 - y0) * SS
    mat_img = np.zeros((h, w), np.int32)
    z_img = np.full((h, w), -np.inf)
    obj_img = np.full((h, w), -1, np.int32)
    mats = list(materials)
    for depth, mat, pts, zs, oi in tris:
        P = np.array([((px - x0) * SS, (py - y0) * SS) for px, py in pts])
        bx0, by0 = np.floor(P.min(axis=0)).astype(int)
        bx1, by1 = np.ceil(P.max(axis=0)).astype(int) + 1
        bx0, by0, bx1, by1 = max(bx0, 0), max(by0, 0), min(bx1, w), min(by1, h)
        if bx1 <= bx0 or by1 <= by0:
            continue
        gx, gy = np.meshgrid(np.arange(bx0, bx1) + 0.5, np.arange(by0, by1) + 0.5)
        (ax, ay), (bx, by), (cx, cy) = P
        den = (by - cy) * (ax - cx) + (cx - bx) * (ay - cy)
        if abs(den) < 1e-9:
            continue
        l1 = ((by - cy) * (gx - cx) + (cx - bx) * (gy - cy)) / den
        l2 = ((cy - ay) * (gx - cx) + (ax - cx) * (gy - cy)) / den
        l3 = 1 - l1 - l2
        # a pixel counts when its centre is within half a pixel of the triangle (like a polygon fill
        # that includes its edges), so neighbouring triangles and touching parts leave no hairline
        # (bounded by the triangle's box, or a sliver triangle would reach far past its tips); the depth
        # there is taken from the nearest point inside the triangle, never extrapolated
        twice_area = abs(den)
        tol = [min(0.5 * np.hypot(*(P[(k + 2) % 3] - P[(k + 1) % 3])) / twice_area, 1.0) for k in range(3)]
        lo_x, lo_y = P.min(axis=0) - 0.5
        hi_x, hi_y = P.max(axis=0) + 0.5
        inside = ((l1 >= -tol[0]) & (l2 >= -tol[1]) & (l3 >= -tol[2])
                  & (gx >= lo_x) & (gx <= hi_x) & (gy >= lo_y) & (gy <= hi_y))
        c1, c2, c3 = np.clip(l1, 0, 1), np.clip(l2, 0, 1), np.clip(l3, 0, 1)
        total = c1 + c2 + c3 + 1e-12
        z = (c1 * zs[0] + c2 * zs[1] + c3 * zs[2]) / total
        win = z_img[by0:by1, bx0:bx1]
        nearer = inside & (z > win)
        win[nearer] = z[nearer]
        mat_img[by0:by1, bx0:bx1][nearer] = 1 + mats.index(mat)
        obj_img[by0:by1, bx0:bx1][nearer] = oi
    return mat_img, z_img, obj_img, (x0, y0)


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


def clean(mask, steps=STEP_OPEN):
    """Open by ``steps`` supersampled pixels: drops hairlines and specks of a depth step."""
    return grow(shrink(mask, steps), steps)


def fit_circle(pts):
    """(cx, cy, r) when a traced loop is a circle within CIRCLE_TOL, else None (pts in SS px)."""
    p = np.asarray(pts, float)
    if len(p) < 6:
        return None
    x, y = p[:, 0], p[:, 1]
    a = np.column_stack([x, y, np.ones(len(p))])
    c, *_ = np.linalg.lstsq(a, x * x + y * y, rcond=None)
    cx, cy = c[0] / 2, c[1] / 2
    r = np.sqrt(c[2] + cx * cx + cy * cy)
    if not np.isfinite(r) or r < CIRCLE_MIN_R * SS:
        return None
    dev = np.abs(np.hypot(x - cx, y - cy) - r)
    if dev.max() > max(CIRCLE_TOL * SS, 0.06 * r):
        return None
    # the loop must go all the way round, not be an arc with a chord
    ang = np.sort(np.arctan2(y - cy, x - cx))
    if np.max(np.diff(np.concatenate([ang, [ang[0] + 2 * np.pi]]))) > np.pi / 3:
        return None
    if abs(area(pts) / (np.pi * r * r) - 1) > 0.08:
        return None
    return cx, cy, r


ARC_TOL = 1.0        # canvas px: the outline points of an arc run lie this close to one circle (model facets of a 16-sided round sit about 0.9 px off)
ARC_TOL_SHARE = 0.03  # ... or this share of its radius, whichever is larger
ARC_MAX_TURN = 40.0  # degrees: a sharper bend is a corner, not a facet of a curve
ARC_MIN_TURN = 1.0   # degrees: a straighter join is a straight side
ARC_MIN_SPAN = 40.0  # degrees: an arc run must bend at least this much in all
ARC_MIN_SEGS = 3     # and have at least this many facets
ARC_R = (1.5, 150.0) # canvas px: radius range
FIT_ARCS = False     # set from trace.fit_arcs


def _circle(p):
    x, y = p[:, 0], p[:, 1]
    a = np.column_stack([x, y, np.ones(len(p))])
    c, *_ = np.linalg.lstsq(a, x * x + y * y, rcond=None)
    cx, cy = c[0] / 2, c[1] / 2
    r = np.sqrt(c[2] + cx * cx + cy * cy)
    return cx, cy, r


ARC_ELLIPSE = 2.0    # an axis-aligned ellipse is tried when no circle fits, up to this axis ratio


def _ell_dev(p, cx, cy, rx, ry):
    """Approximate distance (SS px) of points from an axis-aligned ellipse."""
    return np.abs(np.hypot((p[:, 0] - cx) / rx, (p[:, 1] - cy) / ry) - 1) * min(rx, ry)


def _arc_shape(p, tol_px):
    """(cx, cy, rx, ry) of the circle, else the axis-aligned ellipse, the points lie on, or None."""
    cx, cy, r = _circle(p)
    if np.isfinite(r) and ARC_R[0] * SS <= r <= ARC_R[1] * SS:
        if _ell_dev(p, cx, cy, r, r).max() <= max(tol_px, ARC_TOL_SHARE * r):
            return cx, cy, r, r
    x, y = p[:, 0], p[:, 1]
    a = np.column_stack([x * x, y * y, x, y])
    try:
        (A, B, C, D), *_ = np.linalg.lstsq(a, np.ones(len(p)), rcond=None)
    except np.linalg.LinAlgError:
        return None
    if A <= 0 or B <= 0:
        return None
    cx, cy = -C / (2 * A), -D / (2 * B)
    k = 1 + C * C / (4 * A) + D * D / (4 * B)
    if k <= 0:
        return None
    rx, ry = np.sqrt(k / A), np.sqrt(k / B)
    if not (ARC_R[0] * SS <= min(rx, ry) and max(rx, ry) <= ARC_R[1] * SS and max(rx, ry) / min(rx, ry) <= ARC_ELLIPSE):
        return None
    if _ell_dev(p, cx, cy, rx, ry).max() > max(tol_px, ARC_TOL_SHARE * min(rx, ry)):
        return None
    return cx, cy, rx, ry


def svg_arc_points(p0, p1, rx, ry, large, sweep, n=12):
    """Points along the SVG elliptical arc (rotation 0) from p0 to p1, as a renderer draws it
    (SVG 1.1 implementation notes F.6.5, radii scaled up when too small)."""
    (x1, y1), (x2, y2) = p0, p1
    xp, yp = (x1 - x2) / 2, (y1 - y2) / 2
    if xp == 0 and yp == 0:
        return np.array([p0])
    lam = xp * xp / (rx * rx) + yp * yp / (ry * ry)
    if lam > 1:
        rx, ry = rx * np.sqrt(lam), ry * np.sqrt(lam)
    num = rx * rx * ry * ry - rx * rx * yp * yp - ry * ry * xp * xp
    den = rx * rx * yp * yp + ry * ry * xp * xp
    coef = (-1 if large == sweep else 1) * np.sqrt(max(0.0, num / den))
    cxp, cyp = coef * rx * yp / ry, -coef * ry * xp / rx
    cx, cy = cxp + (x1 + x2) / 2, cyp + (y1 + y2) / 2
    t1 = np.arctan2((yp - cyp) / ry, (xp - cxp) / rx)
    t2 = np.arctan2((-yp - cyp) / ry, (-xp - cxp) / rx)
    dt = t2 - t1
    if sweep and dt < 0:
        dt += 2 * np.pi
    elif not sweep and dt > 0:
        dt -= 2 * np.pi
    s = t1 + dt * np.linspace(0, 1, n)
    return np.column_stack([cx + rx * np.cos(s), cy + ry * np.sin(s)])


def fit_arcs(pts, dense):
    """Runs of short facets that bend one way by small steps and whose outline lies on one circle
    become circular arcs; corners and straight sides stay. pts: simplified vertices, dense: the
    finer outline (both SS px, same loop). Returns [("M", p0), ("L", p) | ("A", r, large, sweep, p), ...]
    or None when nothing was fitted."""
    v = np.asarray(pts, float)
    n = len(v)
    if n < ARC_MIN_SEGS + 2:
        return None
    d = np.asarray(dense, float)
    # where each vertex sits on the dense outline
    idx = np.array([int(np.argmin(((d - q) ** 2).sum(1))) for q in v])
    seg = np.roll(v, -1, 0) - v
    ang = np.degrees(np.arctan2(seg[:, 1], seg[:, 0]))
    turn = (ang - np.roll(ang, 1) + 180) % 360 - 180        # bend at vertex i (from segment i-1 to i)
    soft = (np.abs(turn) >= ARC_MIN_TURN) & (np.abs(turn) <= ARC_MAX_TURN)
    corners = [i for i in range(n) if not soft[i]]
    start = corners[0] if corners else 0
    order = [(start + k) % n for k in range(n)]
    out = []
    fitted = False
    k = 0

    def dense_between(i, j):
        a, b = idx[i], idx[j]
        return d[a:b + 1] if a <= b else np.vstack([d[a:], d[:b + 1]])

    while k < n:
        i = order[k]
        best = None
        # grow a run i .. j over soft interior vertices with one turning sign
        m = k + 1
        while m < n and soft[order[m]]:
            m += 1
            j = order[m % n]
            segs = m - k
            if segs < ARC_MIN_SEGS:
                continue
            p = dense_between(i, j)
            if len(p) < 5:
                continue
            fit = _arc_shape(p, max(ARC_TOL * SS, 0.0))
            if fit is None:
                continue
            cx, cy, rx, ry = fit
            # direction and sweep from the outline itself (y down: sweep 1 = angle increasing)
            th = np.unwrap(np.arctan2((p[:, 1] - cy) / ry, (p[:, 0] - cx) / rx))
            total = th[-1] - th[0]
            if abs(total) < np.radians(ARC_MIN_SPAN) or abs(total) > 2 * np.pi - 0.3:
                continue
            if np.any(np.diff(th) * np.sign(total) < -0.05):
                continue          # the outline must go round one way
            # the arc drawn between the two vertices must stay on the outline
            tol = max(ARC_TOL * SS, ARC_TOL_SHARE * min(rx, ry))
            if max(_ell_dev(np.array([v[i], v[j]]), cx, cy, rx, ry)) > tol:
                continue
            best = (m, (rx, ry), cx, cy, th[0], total)
        if best:
            m, (rx, ry), cx, cy, th0, total = best
            # pieces of at most 90 degrees: no large-arc choice, and the SVG centre is the fitted one
            pieces = int(np.ceil(abs(total) / (np.pi / 2)))
            ends = [(cx + rx * np.cos(th0 + total * q / pieces), cy + ry * np.sin(th0 + total * q / pieces))
                    for q in range(1, pieces)] + [tuple(v[order[m % n]])]
            arcs = [("A", (rx, ry), 0, int(total > 0), e) for e in ends]
            # check the arcs as drawn against the outline they replace
            run = dense_between(order[k], order[m % n])
            prev, ok = tuple(v[order[k]]), True
            tol = max(ARC_TOL * SS, ARC_TOL_SHARE * min(rx, ry)) * 1.5
            for c in arcs:
                sp = svg_arc_points(prev, c[4], rx, ry, 0, c[3])
                dist = np.sqrt(((sp[:, None, :] - run[None, :, :]) ** 2).sum(-1)).min(1)
                if dist.max() > tol:
                    ok = False
                    break
                prev = c[4]
            if ok:
                out.extend(arcs)
                fitted = True
                k = m
                continue
        out.append(("L", tuple(v[order[(k + 1) % n]])))
        k += 1
    return [("M", tuple(v[start]))] + out if fitted else None


MUZZLE_REACH = 0.04   # of the butt-to-muzzle span: an outline ending this close to the muzzle is at the muzzle end
MUZZLE_BAND_CM = 2.0  # the face must lie this close to the bore line (sights and bayonet lugs stay as traced)
MUZZLE_DEPTH = 5.0    # canvas px behind the front-most point that a rounded or leaning end may take
MUZZLE = None         # (BUTT_X, MUZZLE_X, BORE_Y) canvas px, set from trace.square_muzzle


def square_front(pts, offset):
    """Rules §2: a cylinder's end is an upright straight line. An outline (SS px) ending at the muzzle has the
    run of points at its front within MUZZLE_DEPTH of the front-most x and inside the bore band set upright
    at that x, with the one-pixel corner every traced corner has. Returns the new points, or pts unchanged."""
    if MUZZLE is None or len(pts) < 4:
        return pts
    butt, muzzle, bore = MUZZLE
    ox, oy = offset
    p = np.asarray(pts, float)
    cx = ox + p[:, 0] / SS
    cy = oy + p[:, 1] / SS
    front = cx.max()
    if front < muzzle - MUZZLE_REACH * (muzzle - butt):
        return pts
    near = cx >= front - MUZZLE_DEPTH
    n = len(p)
    i0 = int(np.argmax(cx))
    # the contiguous run of near points around the front-most one
    a = i0
    while near[(a - 1) % n] and (a - 1) % n != i0:
        a = (a - 1) % n
    b = i0
    while near[(b + 1) % n] and (b + 1) % n != a:
        b = (b + 1) % n
    run = [(a + k) % n for k in range(((b - a) % n) + 1)]
    if len(run) >= n - 1:
        return pts
    ys = cy[run]
    band = MUZZLE_BAND_CM * SCALE_PX_PER_CM
    if ys.min() < bore - band or ys.max() > bore + band:
        return pts
    top, bottom = ys.min(), ys.max()
    if bottom - top < 3:
        return pts
    # in outline order: from where the run starts to where it ends
    first_top = cy[run[0]] < cy[run[-1]]
    y0, y1 = (top, bottom) if first_top else (bottom, top)
    s = 1 if first_top else -1
    new = [(front - 1, y0), (front, y0 + s), (front, y1 - s), (front - 1, y1)]
    new = [((x - ox) * SS, (y - oy) * SS) for x, y in new]
    keep = [tuple(p[k % n]) for k in range(b + 1, b + 1 + n - len(run))]
    return new + keep


def trace_mask(mask, offset, min_area=MIN_AREA):
    """Traced loops in canvas px: ("circle", cx, cy, r) for loops that are circles (holes and pins
    get exact circles, as the M14 art does), else ("poly", [(x, y), ...])."""
    loops = []
    ox, oy = offset
    for loop in boundary_loops(mask):
        pts = simplify(loop, EPSILON * SS)
        if len(pts) < 3 or area(pts) < min_area * SS * SS:
            continue
        pts = square_front(pts, offset)
        circle = fit_circle(simplify(loop, 0.5))
        if circle:
            cx, cy, r = circle
            loops.append(("circle", ox + cx / SS, oy + cy / SS, r / SS))
        else:
            arcs = fit_arcs(pts, simplify(loop, 0.5)) if FIT_ARCS else None
            if arcs:
                at = lambda q: (ox + q[0] / SS, oy + q[1] / SS)
                loops.append(("arcs", [("A", (c[1][0] / SS, c[1][1] / SS), c[2], c[3], at(c[4])) if c[0] == "A" else (c[0], at(c[1]))
                                       for c in arcs]))
            else:
                loops.append(("poly", [(ox + px / SS, oy + py / SS) for px, py in pts]))
    return loops or None


def loops_d(loops):
    parts = []
    for loop in loops:
        if loop[0] == "circle":
            _, cx, cy, r = loop
            parts.append("M%.2f,%.2f A%.2f,%.2f 0 1 0 %.2f,%.2f A%.2f,%.2f 0 1 0 %.2f,%.2f Z"
                         % (cx + r, cy, r, r, cx - r, cy, r, r, cx + r, cy))
        elif loop[0] == "arcs":
            cmds = []
            for c in loop[1]:
                if c[0] == "A":
                    _, (rx, ry), large, sweep, (x, y) = c
                    cmds.append("A%.2f,%.2f 0 %d %d %.2f,%.2f" % (rx, ry, large, sweep, x, y))
                else:
                    cmds.append("%s%.2f,%.2f" % (c[0], c[1][0], c[1][1]))
            parts.append(" ".join(cmds) + " Z")
        else:
            parts.append("M" + " L".join("%.2f,%.2f" % p for p in loop[1]) + " Z")
    return " ".join(parts)


def project(part_tris, cfg, materials, names):
    """{part: {object name: (material image, depth image used for tones, offset)}}

    Every model object of a part is projected and toned on its own (M14 practice: draw each piece
    separately, colour it, then put the pieces together), so a pin or a knob keeps its own outline
    and depth steps instead of merging into the part it sits on."""
    specs = cfg.get("trace", {}).get("parts", {})
    out = {}
    for part, tris in part_tris.items():
        spec = specs.get(part, {})
        cyl = spec.get("cylinder")
        by_obj = {}
        for t in tris:
            by_obj.setdefault(t[4], []).append(t)
        out[part] = {}
        for oi, otris in by_obj.items():
            mat_img, z_img, obj_img, offset = raster(otris, materials)
            if not (mat_img > 0).any():
                continue
            out[part][names[oi]] = (mat_img, z_img, offset)
    return out


def tone_depths(projected, cfg):
    """Turn the true depths into the depths used for tones (after cut_behind, which needs the true
    ones): cylinder objects take their nearest depth per column, flat parts one median depth."""
    specs = cfg.get("trace", {}).get("parts", {})
    for part, objs in projected.items():
        spec = specs.get(part, {})
        cyl = spec.get("cylinder")
        for name, (mat_img, z_img, offset) in list(objs.items()):
            solid = mat_img > 0
            if cyl is True or (cyl and name in cyl):
                col = np.where(solid, z_img, -np.inf).max(axis=0)
                z_img = np.where(solid, np.broadcast_to(col, z_img.shape), z_img)
            if name in spec.get("round_columns", []):
                z_img = round_columns(solid, z_img)
            if spec.get("flat"):
                z_img = np.where(solid, np.median(z_img[solid]), z_img)
            objs[name] = (mat_img, z_img, offset)


def round_columns(solid, z_img):
    """Each column of an object whose visible depth arches like a round section (its nearest point at
    least half its half height in front of its top and bottom edges) takes that nearest depth, so a
    round stretch is one colour per section while flat stretches (a lug, a handle) keep their steps."""
    out = z_img.copy()
    for c in range(solid.shape[1]):
        rows = np.nonzero(solid[:, c])[0]
        if len(rows) < 4:
            continue
        col = z_img[rows, c]
        half = len(rows) / SS / SCALE_PX_PER_CM / 2
        if col.max() - (col[0] + col[-1]) / 2 >= 0.5 * half:
            out[rows, c] = col.max()
    return out


def cut_behind(projected, pairs):
    """For each [upper, lower] pair: pixels of the upper part that lie behind the lower part are
    taken out of the upper part, so the lower part shows there (a sleeve drawn over a barrel that
    actually passes in front of it in the middle). The lower part must be drawn below the upper."""
    for upper, lower in pairs:
        for obj, (mat_u, z_u, (ux, uy)) in list(projected.get(upper, {}).items()):
            hu, wu = mat_u.shape
            behind = np.zeros_like(mat_u, bool)
            for mat_l, z_l, (lx, ly) in projected.get(lower, {}).values():
                hl, wl = mat_l.shape
                dx, dy = (lx - ux) * SS, (ly - uy) * SS
                x0, y0 = max(dx, 0), max(dy, 0)
                x1, y1 = min(dx + wl, wu), min(dy + hl, hu)
                if x1 <= x0 or y1 <= y0:
                    continue
                zu = z_u[y0:y1, x0:x1]
                zl = z_l[y0 - dy:y1 - dy, x0 - dx:x1 - dx]
                ml = mat_l[y0 - dy:y1 - dy, x0 - dx:x1 - dx] > 0
                behind[y0:y1, x0:x1] |= ml & (zl > zu + CUT_EPS_CM)
            if behind.any():
                mat_u = np.where(behind, 0, mat_u)
                projected[upper][obj] = (mat_u, z_u, (ux, uy))
            if not (mat_u > 0).any():
                del projected[upper][obj]


def groove_masks(projected, grooves):
    """{(part, object): mask} for each {"part", "by"} groove: the pixels of the part's objects where
    the "by" part is nearer (true depth). They are painted grooves[i]["level"] (the groove floor), so
    the part keeps its floor there when the by part (an op rod in its channel) moves away."""
    out = {}
    for gv in grooves:
        for obj, (mat_u, z_u, (ux, uy)) in projected.get(gv["part"], {}).items():
            hu, wu = mat_u.shape
            m = np.zeros_like(mat_u, bool)
            for mat_l, z_l, (lx, ly) in projected.get(gv["by"], {}).values():
                hl, wl = mat_l.shape
                dx, dy = (lx - ux) * SS, (ly - uy) * SS
                x0, y0 = max(dx, 0), max(dy, 0)
                x1, y1 = min(dx + wl, wu), min(dy + hl, hu)
                if x1 <= x0 or y1 <= y0:
                    continue
                zl = z_l[y0 - dy:y1 - dy, x0 - dx:x1 - dx]
                ml = mat_l[y0 - dy:y1 - dy, x0 - dx:x1 - dx] > 0
                m[y0:y1, x0:x1] |= ml & (zl > z_u[y0:y1, x0:x1] + CUT_EPS_CM) & (mat_u[y0:y1, x0:x1] > 0)
            if m.any():
                out[(gv["part"], obj)] = (m, gv["level"])
                print("groove %s/%s: %d px, %d px where %s is behind" % (
                    gv["part"], obj, m.sum() // SS ** 2, behind_count(projected, gv, obj) // SS ** 2, gv["by"]))
    return out


def behind_count(projected, gv, obj):
    mat_u, z_u, (ux, uy) = projected[gv["part"]][obj]
    n = 0
    for mat_l, z_l, (lx, ly) in projected.get(gv["by"], {}).values():
        hl, wl = mat_l.shape
        hu, wu = mat_u.shape
        dx, dy = (lx - ux) * SS, (ly - uy) * SS
        x0, y0 = max(dx, 0), max(dy, 0)
        x1, y1 = min(dx + wl, wu), min(dy + hl, hu)
        if x1 <= x0 or y1 <= y0:
            continue
        zl = z_l[y0 - dy:y1 - dy, x0 - dx:x1 - dx]
        ml = mat_l[y0 - dy:y1 - dy, x0 - dx:x1 - dx] > 0
        n += int((ml & (zl <= z_u[y0:y1, x0:x1] + CUT_EPS_CM) & (mat_u[y0:y1, x0:x1] > 0)).sum())
    return n


def depth_ranges(projected, materials):
    """Per material, the depth range that the LEVELS steps cover."""
    mats = list(materials)
    ranges = {}
    for i, mat in enumerate(mats):
        zs = [z[m == 1 + i] for objs in projected.values() for m, z, _ in objs.values()]
        zs = np.concatenate([a for a in zs if a.size]) if any(a.size for a in zs) else np.zeros(1)
        lo, hi = np.percentile(zs, RANGE_PCT)
        ranges[mat] = (float(lo), float(max(hi, lo + 1e-3)))
    return ranges


def draw_part(mat_img, z_img, offset, materials, ranges, fixed_level=None, level_img=None):
    """Shapes of one drawn object: [(colour, loops)]. fixed_level paints it all in one depth step
    (a sliced layer or a part listed in flat_levels); level_img gives the step of every pixel (a
    painted object)."""
    mats = list(materials)
    solid = mat_img > 0
    counts = {m: int((mat_img == 1 + i).sum()) for i, m in enumerate(mats)}
    shapes = []
    for i, mat in sorted(enumerate(mats), key=lambda t: -counts[t[1]]):
        if not counts[mat]:
            continue
        here = mat_img == 1 + i
        lo, hi = ranges[mat]
        level = np.clip(np.floor((z_img - lo) / (hi - lo) * LEVELS), 0, LEVELS - 1).astype(int)
        if fixed_level is not None:
            level = np.full_like(level, fixed_level)
        if level_img is not None:
            level = np.where(level_img >= 0, level_img, level)
        # the outline is grown by BASE_GROW so parts that meet in the model overlap instead of leaving
        # an anti-aliased seam; nearer steps grow with it so no darker rim shows along the outline
        base = grow(here, BASE_GROW)
        d = trace_mask(base, offset)
        if not d:
            continue
        floor_level = int(level[here].min())
        shapes.append((materials[mat][floor_level], d))
        for k in sorted(set(np.unique(level[here]).tolist()) - {floor_level}):
            step = clean(here & (level >= k))
            if not step.any():
                break
            step = grow(step, BASE_GROW) & base & ~grow(solid & ~here, 0)
            d = trace_mask(step, offset, STEP_MIN_AREA)
            if d:
                shapes.append((materials[mat][k], d))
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
        for depth, _, pts, _, _ in sorted(part_tris[name], key=lambda t: t[0]):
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


def write_slice_sheets(model, cfg, place, out_dir):
    """One tile per depth layer of every sliced object (all layers, the kept ones marked with their
    part), grey by depth, so the layers to keep can be chosen by eye."""
    os.makedirs(out_dir, exist_ok=True)
    for name, spec in cfg.get("trace", {}).get("slices", {}).items():
        obj = next(o for o in model.objects if o[0] == name)
        everything = dict(spec, keep={"*": [[-1e9, 1e9]]})
        tiles_tris, tile_names = {}, []
        slice_object(name, obj[1], obj[2], everything, {}, place, tile_names, tiles_tris)
        tris = tiles_tris.get("*", [])
        if not tris:
            continue
        xs = [p[0] for t in tris for p in t[2]]
        ys = [p[1] for t in tris for p in t[2]]
        x0, y0, x1, y1 = int(min(xs)) - 4, int(min(ys)) - 4, int(max(xs)) + 4, int(max(ys)) + 4
        zmin, zmax = float(obj[1][:, 2].min()), float(obj[1][:, 2].max())
        tiles = []
        for oi, layer in enumerate(tile_names):
            img = Image.new("RGB", ((x1 - x0) * 2, (y1 - y0) * 2 + 18), (150, 158, 146))
            d = ImageDraw.Draw(img)
            for depth, _, pts, _, li in sorted((t for t in tris if t[4] == oi), key=lambda t: t[0]):
                g = int(30 + 130 * (depth - zmin) / max(zmax - zmin, 1e-6))
                d.polygon([((px - x0) * 2, (py - y0) * 2 + 18) for px, py in pts], fill=(g, g + 5, g + 15))
            rng = layer.partition(" z ")[2]
            a, b = (float(v) for v in rng.split(".."))
            mid = (a + b) / 2
            keep = next((p for p, rs in spec["keep"].items() if any(lo <= mid <= hi for lo, hi in rs)), "left out")
            d.text((4, 3), "z %s cm  ->  %s" % (rng, keep), fill=(255, 255, 0))
            tiles.append(img)
        w, h = tiles[0].size
        sheet = Image.new("RGB", (w * 2, h * ((len(tiles) + 1) // 2)), (0, 0, 0))
        for i, t in enumerate(tiles):
            sheet.paste(t, ((i % 2) * w, (i // 2) * h))
        sheet.save(os.path.join(out_dir, "slices_%s.png" % name))


def _hex(c):
    c = c.lstrip("#")
    return np.array([int(c[i:i + 2], 16) for i in (0, 2, 4)], dtype=float)


def graft_group(gr, layer, groups, dims, materials, family):
    """Copy shapes of an old drawing (its own canvas with BUTT_X and BORE_Y datums, the same px per cm) into
    the part gr["part"], moved so the two drawings' butts and bores meet. Fills and strokes take the nearest
    colour of this finish's palettes, so grafted wood and steel match the traced ones."""
    repo = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
    src = ET.parse(os.path.join(repo, gr["svg"])).getroot()
    old_dims = json.load(open(os.path.join(repo, gr["dims"]), encoding="utf-8")) if gr.get("dims") else None
    ob = old_dims["datums"] if old_dims else {"BUTT_X": gr["butt_x"], "BORE_Y": gr["bore_y"]}
    nx, ny = dims.point("BUTT_X,BORE_Y")
    dx, dy = nx - float(ob["BUTT_X"]), ny - float(ob["BORE_Y"])
    palette = [c for m, cs in materials.items() if m in gr.get("materials", materials) for c in cs]
    pal = np.array([_hex(c) for c in palette])

    spread = {}
    if gr.get("spread"):
        # the old drawing's tones kept apart: its colours, darkest to lightest, spread evenly over the
        # one material's steps (nearest colour would fold an old drawing's light greys into one step)
        cs = sorted({c.get(a) for sid in gr["shapes"] for c in src.iter() for a in ("fill", "stroke")
                     if (c.get(a) or "").startswith("#") and len(c.get(a)) == 7}, key=lambda c: _hex(c).sum())
        lum = [_hex(c).sum() for c in cs]
        lo, hi = min(lum), max(lum)
        steps = materials[gr["spread"]]
        for c, l in zip(cs, lum):
            spread[c] = steps[int(round((l - lo) / max(hi - lo, 1e-9) * (len(steps) - 1)))]

    def nearest(c):
        if not c or not c.startswith("#") or len(c) != 7:
            return c
        if c in spread:
            return spread[c]
        return palette[int(np.argmin(((pal - _hex(c)) ** 2).sum(axis=1)))]

    g = groups.get(gr["part"])
    if g is None:
        g = ET.SubElement(layer, q("g"), {"id": gr["part"], "{%s}label" % INK_NS: gr["part"]})
        groups[gr["part"]] = g
    for child in list(g):
        g.remove(child)
    by_id = {e.get("id"): e for e in src.iter() if e.get("id")}
    parent = {c: p for p in src.iter() for c in p}
    tag = gr["part"][2:]
    if gr.get("group"):
        # a whole traced group (another state of the model, wog_auto.py state): its object groups as they are,
        # moved between the canvases; the colours are this build's ladders already
        for el in by_id[gr["group"]]:
            copy = ET.fromstring(ET.tostring(el))
            for c in copy.iter():
                if c.get("id"):
                    c.set("id", "%s__%s" % (tag, c.get("id")))
                t = c.tag.split("}")[-1]
                if t == "path":
                    c.set("d", _move_path(c.get("d"), dx, dy))
                elif t in ("circle", "ellipse"):
                    c.set("cx", "%.2f" % (float(c.get("cx")) + dx))
                    c.set("cy", "%.2f" % (float(c.get("cy")) + dy))
            g.append(copy)
        return g
    for sid in gr["shapes"]:
        e = by_id[sid]
        place = parent.get(e)
        el = place if place is not None and (place.get("id") or "").endswith("_place") else e
        copy = ET.fromstring(ET.tostring(el))
        for c in copy.iter():
            if c.get("id"):
                c.set("id", "%s__%s" % (tag, c.get("id")))
            for a in ("fill", "stroke"):
                if c.get(a):
                    c.set(a, nearest(c.get(a)))
        # the place group's scale and offset (and the move between the canvases) written into the coordinates:
        # the shape readers downstream take path data and circles as they stand
        a, e, f = _scale_offset(copy.get("transform", ""))
        e, f = e + dx, f + dy
        for c in copy.iter():
            t = c.tag.split("}")[-1]
            if t == "path":
                nums = iter(float(n) for n in re.findall(r"-?[\d.]+(?:e-?\d+)?", c.get("d")))
                c.set("d", re.sub(r"-?[\d.]+(?:e-?\d+)?,?\s*-?[\d.]+(?:e-?\d+)?",
                                  lambda m: "%.3f %.3f" % (next(nums) * a + e, next(nums) * a + f), c.get("d")))
            elif t in ("circle", "ellipse"):
                c.set("cx", "%.3f" % (float(c.get("cx")) * a + e))
                c.set("cy", "%.3f" % (float(c.get("cy")) * a + f))
                for r in ("r", "rx", "ry"):
                    if c.get(r):
                        c.set(r, "%.3f" % (float(c.get(r)) * a))
            if c.get("stroke-width"):
                c.set("stroke-width", "%.3f" % (float(c.get("stroke-width")) * a))
            if t != "g" and c.get("transform"):
                raise ValueError("graft %s: a transform inside the shape is not handled" % sid)
        if "transform" in copy.attrib:
            del copy.attrib["transform"]
        g.append(copy)
    return g


def _move_path(d, dx, dy):
    """Absolute path data (M L H V C S Q T A Z) moved by (dx, dy); arc radii, angles and flags kept."""
    if not dx and not dy:
        return d
    out = []
    for cmd, body in re.findall(r"([MLHVCSQTAZmlhvcsqtaz])([^MLHVCSQTAZmlhvcsqtaz]*)", d):
        if cmd.islower() and cmd != "z":
            raise ValueError("graft: relative path commands are not handled (%s)" % cmd)
        n = [float(x) for x in re.findall(r"-?[\d.]+(?:e-?\d+)?", body)]
        if cmd == "A":
            for i in range(0, len(n), 7):
                n[i + 5] += dx
                n[i + 6] += dy
            txt = " ".join("%g %g %g %d %d %.2f,%.2f" % tuple(n[i:i + 7]) for i in range(0, len(n), 7))
        elif cmd == "H":
            txt = " ".join("%.2f" % (x + dx) for x in n)
        elif cmd == "V":
            txt = " ".join("%.2f" % (y + dy) for y in n)
        elif cmd in "Zz":
            txt = ""
        else:
            txt = " ".join("%.2f,%.2f" % (n[i] + dx, n[i + 1] + dy) for i in range(0, len(n), 2))
        out.append(cmd + txt)
    return " ".join(out)


def _scale_offset(tf):
    """A place group's transform, matrix(a 0 0 a e f) or empty, as (a, e, f)."""
    if not tf:
        return 1.0, 0.0, 0.0
    m = [float(n) for n in re.findall(r"-?[\d.]+(?:e-?\d+)?", tf)]
    if not tf.startswith("matrix") or m[1] or m[2] or abs(m[0] - m[3]) > 1e-9:
        raise ValueError("graft: only an even scale and offset are handled (%s)" % tf)
    return m[0], m[4], m[5]


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("family")
    ap.add_argument("--wog", required=True)
    ap.add_argument("--force", action="store_true", help="redraw groups that already hold shapes")
    ap.add_argument("--only", help="comma-separated part groups to draw")
    ap.add_argument("--slice-sheet", metavar="DIR",
                    help="also write slices_<object>.png there: every depth layer of each sliced object, kept or not")
    ap.add_argument("--map", help="read this wog_map.json instead of the family's own (wog_auto.py drafts)")
    ap.add_argument("--work", metavar="DIR",
                    help="write the SVG, dimensions.json and palette.json into DIR (copies of the family's) "
                         "instead of the family's own files")
    args = ap.parse_args()
    paths = family_paths(args.family)
    if args.work:
        import shutil
        os.makedirs(args.work, exist_ok=True)
        for key in ("svg", "dimensions"):
            dst = os.path.join(args.work, os.path.basename(paths[key]))
            if not os.path.exists(dst):
                shutil.copyfile(paths[key], dst)
            paths[key] = dst
        paths["palette"] = os.path.join(args.work, "palette.json")
    with open(args.map or os.path.join(paths["dir"], "wog_map.json"), encoding="utf-8") as f:
        cfg = json.load(f)
    global FIT_ARCS
    FIT_ARCS = bool(cfg.get("trace", {}).get("fit_arcs"))
    dims = Dimensions(paths["dimensions"])
    global MUZZLE
    if cfg.get("trace", {}).get("square_muzzle"):
        d = dims.datums()
        MUZZLE = (d["BUTT_X"], d["MUZZLE_X"], d["BORE_Y"])
    model = Model(args.wog, cfg)
    place = to_canvas(model, cfg, dims)
    materials = cfg["trace"]["materials"]
    part_tris, names = part_triangles(model, cfg, place)
    if args.slice_sheet:
        write_slice_sheets(model, cfg, place, args.slice_sheet)
    projected = project(part_tris, cfg, materials, names)
    cut_behind(projected, cfg.get("trace", {}).get("cut_behind", []))
    grooves = groove_masks(projected, cfg.get("trace", {}).get("groove", []))
    tone_depths(projected, cfg)
    ranges = depth_ranges(projected, materials)
    fixed_order = cfg.get("trace", {}).get("draw_order")
    if fixed_order:
        # a whole bottom-first order (wog_auto.py derive ranks the parts by true depth)
        order = [p for p in fixed_order if p in part_tris] + sorted(p for p in part_tris if p not in fixed_order)
    else:
        order = depth_order(part_tris, dims.canvas, dims.raw.get("assemblies", {}).get("default", []))
    for below, above in cfg.get("trace", {}).get("order", []):
        # a part that is in front only in some places (a rod in a channel, seen in a gap) cannot follow
        # the pixel vote; wog_map.json pins those pairs
        if order.index(below) > order.index(above):
            order.remove(above)
            order.insert(order.index(below) + 1, above)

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
        by_obj = {}
        for t in part_tris[part]:
            by_obj.setdefault(names[t[4]], []).append(t)
        layer_levels = slice_levels(by_obj, ranges, cfg)
        flat_levels = cfg["trace"].get("flat_levels", {})
        for obj in depth_order(by_obj, dims.canvas, []):
            if obj not in projected[part]:
                continue
            safe = "".join(ch if ch.isalnum() else "_" for ch in obj)
            sub = ET.SubElement(g, q("g"), {"id": "%s__%s" % (part[2:], safe), "{%s}label" % INK_NS: obj})
            mat_img, z_img, offset = projected[part][obj]
            fixed = layer_levels.get(obj, flat_levels.get(obj))
            paint = cfg["trace"].get("parts", {}).get(part, {}).get("paint", {}).get(obj)
            level_img = painted_levels(paint, mat_img, offset, z_img) if paint else None
            if (part, obj) in grooves:
                gmask, glevel = grooves[(part, obj)]
                if level_img is None:
                    level_img = np.full(mat_img.shape, -1)
                level_img = np.where(gmask, glevel, level_img)
            shapes = draw_part(mat_img, z_img, offset, materials, ranges, fixed, level_img)
            redrawn = cfg["trace"].get("redraw", {}).get(obj)
            if redrawn:
                # the traced polygon replaced by the shape it was meant to be (arcs, straight sides)
                shapes = [(materials[r.get("material", "metal")][r["level"]], r["d"]) for r in redrawn]
            for i, (colour, loops) in enumerate(shapes):
                sid = "%s__%s_%d" % (part[2:], safe, i)
                style = "fill:%s;fill-rule:evenodd;stroke:none" % colour
                if isinstance(loops, str):
                    ET.SubElement(sub, q("path"), {"id": sid, "d": loops, "style": style})
                elif len(loops) == 1 and loops[0][0] == "circle":
                    _, cx, cy, r = loops[0]
                    ET.SubElement(sub, q("circle"), {"id": sid, "cx": "%.2f" % cx, "cy": "%.2f" % cy,
                                                     "r": "%.2f" % r, "style": style})
                else:
                    ET.SubElement(sub, q("path"), {"id": sid, "d": loops_d(loops), "style": style})
        drawn.append(part)
    for gr in cfg.get("trace", {}).get("graft", []):
        g = graft_group(gr, layer, groups, dims, materials, args.family)
        if gr["part"] in order:
            order.remove(gr["part"])
        order.insert(order.index(gr["after"]) + 1 if gr.get("after") in order else len(order), gr["part"])
        drawn.append(gr["part"])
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
        json.dump({"colors": [{"name": "%s_%d" % (m, i), "hex": c}
                              for m, cs in materials.items() for i, c in enumerate(cs)],
                   "note": "per material, depth step 0 (farthest, darkest) to %d (nearest)" % (LEVELS - 1),
                   "depthRangesCm": {m: [round(a, 3), round(b, 3)] for m, (a, b) in ranges.items()}},
                  f, indent=2)
        f.write("\n")
    print("order:", " < ".join(p[len("g_" + args.family.lower()) + 1:] for p in order))
    print("drew %d group(s)" % len(drawn))


if __name__ == "__main__":
    main()
