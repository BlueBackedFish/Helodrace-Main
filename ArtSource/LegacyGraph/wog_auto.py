"""Automatic first draft of a family's wog_map.json from a World of Guns model (Docs/ModularWeapon_WOG_Conversion.md §4).

The hand-made M1 Hartwell map (ArtSource/M1RifleVector/wog_map.json) is the reference the rules
here were checked against: `compare` reports every place where the draft differs from a hand map.

Stages (each reads the wog_extract.py output folder):
  init     root, exclusions, axes, draft part map, materials, cylinders, cartridge tip
           -> ArtSource/<Family>Vector/wog_map.json (or --out); never overwrites without --force
  compare  draft vs a hand map: objects mapped to another part, exclusions, axes, settings
  compare-art  two exported texture sets (svg_extract.py --out): per-part silhouette IoU and colour match

Decisions the rules cannot make are listed under "review" in the report (Docs §4 S2, gate G1).

Usage:
    python3 -P ArtSource/LegacyGraph/wog_auto.py init <Family> --wog <dir> --model <wog model> [--out f] [--force]
    python3 -P ArtSource/LegacyGraph/wog_auto.py compare <Family> --wog <dir> --draft <draft.json> [--hand <map.json>]
"""
import argparse
import json
import os
import re
import sys

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

from svg_extract import family_paths  # noqa: E402

# --- exclusions -----------------------------------------------------------------------------------
# WOG keeps cutaway and disassembly copies beside the assembled gun, extras the player can fit, and
# empty helper boxes that group the pieces of an assembly. Names are matched on whole words.
EXTRA_PREFIXES = ("custom_",)          # optional fittings (bayonet, scope, cheek pad); their children too
EXTRA_NAMES = ("guide_bullet", "fire_muzzle", "lazer_beam", "lighter_cone")
COPY_SUFFIX = re.compile(r"_(in|out|cut)(\d*)$")
HELPER_MAX_VERTS = 24                  # an empty box (8 corners, 3 normals each)
PLACEHOLDER_MAX_VERTS = 4              # a point or a single triangle

# --- roles ----------------------------------------------------------------------------------------
# Graph part role -> object name patterns, most specific first. The first pattern that matches an
# object's own name decides; objects that match none take the role of their nearest mapped ancestor,
# then of the nearest mapped object in space.
ROLE_PATTERNS = [
    ("rounds", r"^(case|bullet|cartridge|shell|round)s?_?\d*( \d+)?$"),
    ("sling_swivels", r"swivel"),
    ("op_rod_spring", r"operating_rod_spring|follower_rod$|recoil_spring|action_spring|driving_spring|main_spring_guide"),
    ("handguard_front", r"barrel_band|lower_band|band_pin|front_handguard|forearm|fore_grip|handguard_ferrule"),
    ("handguard_rear", r"rear_handguard|upper_handguard|top_handguard"),
    ("trigger_group", r"trigger_housing|trigger_guard|clip_ejector|^sear|disconnector|hammer_pin|housing_pin|trigger_pin|trigger_spring"),
    ("hammer", r"^hammer"),
    ("trigger", r"^trigger\d*$"),
    ("safety", r"^safety$|safety_lever|fire_selector"),
    ("op_rod", r"operating_rod_handle|^op_rod|charging_handle|cocking_handle|retracting_handle|^slide$"),
    ("bolt", r"^bolt(_carrier|_sleeve|_head)?$|extractor|extracrot|ejector|firing_pin|striker|cocking_piece|cam_pin"),
    ("follower", r"follower|accelerator|magazine_spring|magazine_follower"),
    ("magazine", r"^magazine$|magazine_(body|plate|floor|base)"),
    ("clip", r"^clip$"),
    ("barrel", r"^barr?e?l$|barrel_block|barrel_extension|^chamber"),
    ("gas_system", r"gas_cylinder|gas_block|gas_tube|front_sight|gas_plug"),
    ("stock", r"stock|butt|^cap$|plunger|recoil_pad|cheek|grip_cap"),
    ("receiver", r"receiver|frame|rear_sight|aperture|windage|elevating|nut_lock|clip_latch|bolt_stop|slide_stop|trunnion"),
]
# helper groups name what their pieces belong to (before the pieces' own generic names)
HELPER_ROLES = [("follower", r"_magazine_assembly"), ("op_rod_spring", r"_follower_rod_mechanism")]
WOOD_ROLES = ("stock", "handguard_front", "handguard_rear")
WOOD_NAMES = re.compile(r"stock|handguard|forearm|fore_grip|^grip|grip_panel")
METAL_FITTINGS = re.compile(r"ferrule|band|plate|screw|pin|swivel|^cap|spring|plunger|nut|rivet|ring|clamp|latch")
SPRING_NAMES = re.compile(r"spring")


def load(wog_dir):
    with open(os.path.join(wog_dir, "parts.json"), encoding="utf-8") as f:
        parts = json.load(f)["parts"]
    arrays = np.load(os.path.join(wog_dir, "meshes.npz"))
    return parts, arrays


def find_root(parts):
    """The node that holds the assembled gun: the deepest path prefix that still holds at least
    90% of the drawable objects outside the cutaway/disassembly copies."""
    keep = [p["path"] for p in parts if not COPY_SUFFIX.search(p["name"]) and p["name"] not in EXTRA_NAMES]
    counts = {}
    for path in keep:
        bits = path.split("/")
        for i in range(1, len(bits) + 1):
            pre = "/".join(bits[:i])
            counts[pre] = counts.get(pre, 0) + 1
    need = 0.9 * len(keep)
    best = max((pre for pre, n in counts.items() if n >= need), key=lambda s: s.count("/"))
    return best


def excluded(parts, root):
    """{object name: reason} for the objects under root that are not part of the drawn gun."""
    out = {}
    for p in parts:
        if not (p["path"] == root or p["path"].startswith(root + "/")):
            continue
        name, bits = p["name"], p["path"][len(root):].split("/")
        if COPY_SUFFIX.search(name):
            out[name] = "cutaway or disassembly copy"
        elif any(b.startswith(EXTRA_PREFIXES) for b in bits):
            out[name] = "optional fitting (custom_ group)"
        elif name in EXTRA_NAMES:
            out[name] = "loose extra"
        elif name.startswith("_") and p["verts"] <= HELPER_MAX_VERTS:
            out[name] = "empty helper box of an assembly group"
        elif p["verts"] <= PLACEHOLDER_MAX_VERTS:
            out[name] = "placeholder"
    return out


def role_of(name):
    for role, pat in ROLE_PATTERNS:
        if re.search(pat, name):
            return role
    return None


def detect_axes(objs, roles):
    """forward / up / toward_viewer in model axes.

    forward: the longest extent; its sign points from the gun's centre to the barrel's centre.
    up: the longer of the other two; sign: the barrel sits above the gun's middle (stock, grip,
    trigger guard and magazine hang below the bore).
    toward_viewer: the right side. Unity is left-handed, so right = up x forward; checked against
    the operating handle, which is on the right of a right-handed gun when the model has one."""
    allv = np.vstack([v for _, v, _ in objs.values()])
    lo, hi = allv.min(0), allv.max(0)
    ext = hi - lo
    fi = int(np.argmax(ext))
    rest = [i for i in range(3) if i != fi]
    ui = max(rest, key=lambda i: ext[i])
    vi = next(i for i in rest if i != ui)
    barrel = [v for n, (r, v, _) in objs.items() if r == "barrel"]
    bv = np.vstack(barrel) if barrel else allv
    centre = (lo + hi) / 2
    fs = 1.0 if bv[:, fi].mean() > centre[fi] else -1.0
    under = [v for n, (r, v, _) in objs.items() if r in ("trigger_group", "trigger", "magazine", "stock")]
    uv = np.vstack(under) if under else allv
    us = 1.0 if bv[:, ui].mean() > uv[:, ui].mean() else -1.0
    f = np.zeros(3)
    f[fi] = fs
    u = np.zeros(3)
    u[ui] = us
    right = np.cross(u, f)  # left-handed model space
    vs = float(np.sign(right[vi])) or 1.0
    notes = []
    handle = [v for n, (r, v, _) in objs.items() if r == "op_rod"]
    if handle:
        hv = np.vstack(handle)
        side = np.sign(hv[:, vi].max() + hv[:, vi].min() - 2 * bv[:, vi].mean())
        if side and side != vs:
            notes.append("operating handle is on the other side: left-handed gun or a mirrored model; "
                         "keeping the right side as the viewer side")
    name = lambda s, i: ("+" if s > 0 else "-") + "xyz"[i]
    return {"forward": name(fs, fi), "up": name(us, ui), "toward_viewer": name(vs, vi)}, notes


def draft(parts, arrays, family):
    root = find_root(parts)
    ex = excluded(parts, root)
    by_path = {p["path"]: p for p in parts}
    objs = {}
    review = []
    fam = family.lower()
    for p in parts:
        if not (p["path"] == root or p["path"].startswith(root + "/")) or p["name"] in ex:
            continue
        v = arrays[p["key"] + "_v"].astype(np.float64)
        f = arrays[p["key"] + "_f"]
        if not len(f):
            review.append("%s: mesh could not be unpacked" % p["name"])
            continue
        objs[p["name"]] = [None, v, f, p["path"]]
    # own name, then helper groups, then ancestors
    for name, o in objs.items():
        o[0] = role_of(name)
    for name, o in objs.items():
        bits = o[3][len(root):].split("/")[1:-1]
        helper = next((r for b in reversed(bits) for r, pat in HELPER_ROLES if re.search(pat, b)), None)
        if helper and (o[0] is None or o[0] in ("op_rod", "receiver", "bolt")) and o[0] != "rounds":
            if not (helper == "op_rod_spring" and o[0] not in (None,)) or o[0] is None:
                o[0] = helper
        if o[0] is None:
            for b in reversed(bits):
                anc = objs.get(b)
                r = anc[0] if anc else role_of(b)
                if r:
                    o[0] = r
                    break
    # rounds: the one in the chamber (under the bolt, or level with the barrel's rear end) apart
    barrel = [o[1] for o in objs.values() if o[0] == "barrel"]
    for name, o in objs.items():
        if o[0] != "rounds":
            continue
        chamber = "/bolt/" in o[3] or any(re.search(r"/bolt[^/]*/", o[3]) for _ in [0])
        o[0] = "chamber_round" if chamber else ("clip_rounds" if any(n == "clip" for n in objs) else "magazine_rounds")
    # nearest mapped object in space for the rest
    boxes = {n: (o[1].min(0), o[1].max(0)) for n, o in objs.items()}
    for name, o in objs.items():
        if o[0]:
            continue
        lo, hi = boxes[name]
        best, bd = None, np.inf
        for other, oo in objs.items():
            if other == name or not oo[0]:
                continue
            olo, ohi = boxes[other]
            gap = np.maximum(0, np.maximum(olo - hi, lo - ohi))
            d = float(np.linalg.norm(gap))
            if d < bd:
                best, bd = oo[0], d
        o[0] = best
        review.append("%s: no name rule, placed with the nearest part (%s, %.2f cm away)" % (name, best, bd))
    mapping = {}
    for name, o in objs.items():
        mapping.setdefault("g_%s_%s" % (fam, o[0]), []).append(name)
    view = {n: (o[0], o[1], o[2]) for n, o in objs.items()}
    axes, notes = detect_axes(view, None)
    review += notes
    return root, ex, mapping, axes, view, review


def _circle(p):
    a = np.c_[p, np.ones(len(p))]
    c, *_ = np.linalg.lstsq(a, (p ** 2).sum(1), rcond=None)
    cx, cy = c[0] / 2, c[1] / 2
    return np.array([cx, cy]), float(np.sqrt(max(c[2] + cx * cx + cy * cy, 0)))


def _rings(t, p, centre=None):
    """Mask of vertices on lathe rings: vertices at one position t along the axis (0.05 mm) that lie
    on one circle (3%) and go round it with no gap over 90 degrees. With centre, the circles are
    about that point; without, each slice's circle is fitted and trimmed."""
    key = np.round(t / 0.005).astype(int)
    on = np.zeros(len(t), bool)
    for k in np.unique(key):
        idx = np.nonzero(key == k)[0]
        for _ in range(4):
            if len(idx) < 6:
                break
            pts = p[idx]
            if centre is not None:
                r_all = np.hypot(*(pts - centre).T)
                # the largest group of equal radii
                srt = np.sort(r_all)
                best = max(range(len(srt)), key=lambda i: np.sum(np.abs(srt - srt[i]) <= max(0.03 * srt[i], 0.003)))
                c, r = centre, srt[best]
            else:
                c, r = _circle(pts)
                for _ in range(3):
                    res = np.abs(np.hypot(*(pts - c).T) - r)
                    keep = res <= np.quantile(res, 0.6)
                    if keep.sum() < 6:
                        break
                    c, r = _circle(pts[keep])
            inl = np.abs(np.hypot(*(pts - c).T) - r) <= max(0.03 * r, 0.003)
            if inl.sum() < 6 or r < 1e-3:
                break
            a = np.sort(np.arctan2(*(pts[inl] - c).T[::-1]))
            if np.max(np.diff(np.concatenate([a, [a[0] + 2 * np.pi]]))) >= np.pi / 2:
                break
            on[idx[inl]] = True
            idx = idx[~inl]
    return on


def ring_score(v, fi, max_tilt=12.0):
    """(share of vertices on lathe rings about the object's long axis, tilt of that axis from the
    forward axis in degrees). The long axis is the principal axis when it is within max_tilt of
    forward (rounds lying a little tilted in a clip), else forward itself."""
    c0 = v.mean(0)
    ax = np.linalg.svd(v - c0, full_matrices=False)[2][0]
    f = np.zeros(3)
    f[fi] = 1.0
    tilt = float(np.degrees(np.arccos(min(1.0, abs(ax @ f)))))
    if tilt > max_tilt:
        ax = f
    e1 = np.cross(ax, [0, 1, 0] if abs(ax[1]) < 0.9 else [1, 0, 0])
    e1 /= np.linalg.norm(e1)
    e2 = np.cross(ax, e1)
    t = (v - c0) @ ax
    p = np.c_[(v - c0) @ e1, (v - c0) @ e2]
    box_centre = (p.min(0) + p.max(0)) / 2
    score = max(_rings(t, p, box_centre).mean(), _rings(t, p).mean())
    if ax is not f:
        # a lathe part only a degree or two off forward (rings exactly at one x) scores on forward itself
        g = np.c_[(v - c0)[:, [i for i in range(3) if i != fi]]]
        tf = (v - c0)[:, fi]
        score = max(score, _rings(tf, g, (g.min(0) + g.max(0)) / 2).mean(), _rings(tf, g).mean())
    return float(score), min(tilt, 90.0)


def arch_share(v, f, fi, ui, vi):
    """Share of side-view columns whose visible depth arches like a round section: the nearest
    point at least half the column's half height in front of its top and bottom edges."""
    from wog_trace import SS, raster
    k = 24.04592
    x, y, z = v[:, fi] * k, -v[:, ui] * k, v[:, vi]
    tris = [(0, "m", [(x[i], y[i]) for i in tri], [z[i] for i in tri], 0) for tri in f]
    mat, zi, _, _ = raster(tris, {"m": 0})
    solid = mat > 0
    ok = n = 0
    for c in range(solid.shape[1]):
        rows = np.nonzero(solid[:, c])[0]
        if len(rows) < 4:
            continue
        half = len(rows) / SS / k / 2
        drop = zi[rows, c].max() - (zi[rows[0], c] + zi[rows[-1], c]) / 2
        n += 1
        ok += drop >= 0.5 * half
    return ok / max(n, 1)


RING_MIN = 0.25    # share of vertices on lathe rings for a sure cylinder
ARCH_MIN = 0.6     # share of round-looking columns for a "maybe" on long parts
LONG = 3.0         # a long part: at least this many diameters long


def cylinder_kind(v, f, axes):
    """"yes" (a lathe-turned part along the bore: one flat colour per section), "maybe" (a long
    part that looks round from the side but is not a clean lathe part: a tube with a lug, a coil
    spring, a rod with hooks; left to the reviewer) or "no", with the scores."""
    fi, ui, vi = ("xyz".index(axes[k][1]) for k in ("forward", "up", "toward_viewer"))
    length = float(np.ptp(v[:, fi]))
    dia = float(max(np.ptp(v[:, ui]), np.ptp(v[:, vi])))
    thin = float(min(np.ptp(v[:, ui]), np.ptp(v[:, vi])))  # a tube with a lug: the tube's own diameter
    rs, tilt = ring_score(v, fi)
    if rs >= RING_MIN and tilt <= 12 and length >= 0.8 * dia:
        return "yes", rs, None
    if length >= LONG * thin:
        a = arch_share(v, f, fi, ui, vi)
        if a >= ARCH_MIN:
            return "maybe", rs, a
    return "no", rs, None


def trace_parts(mapping, view, axes, roles_of_part, review):
    """trace.parts: material per part and object, cylinders, the cartridge tip."""
    fi = "xyz".index(axes["forward"][1])
    out = {}
    case_len = None
    for name, (r, v, f) in view.items():
        if r == "chamber_round" and re.match(r"case", name):
            case_len = float(np.ptp(v[:, fi]))
    for part, names in mapping.items():
        role = roles_of_part[part]
        spec = {}
        if role in WOOD_ROLES:
            spec["material"] = "wood"
            metal = {n: "metal" for n in names if not WOOD_NAMES.search(n) or METAL_FITTINGS.search(n)}
            if metal:
                spec["objects"] = metal
        elif role in ("chamber_round", "clip_rounds", "magazine_rounds"):
            spec["material"] = "brass"
            bullets = {n: "copper" for n in names if n.startswith("bullet")}
            if bullets:
                spec["objects"] = bullets
            cases = [n for n in names if n.startswith("case")]
            one_piece = [n for n in cases if "bullet_" + n.split("_", 1)[1] not in view]
            if one_piece and case_len:
                spec["tip"] = {"material": "copper", "from_rear_cm": round(case_len, 2)}
        elif role == "clip":
            spec["material"] = "clip"
        kinds = {n: cylinder_kind(view[n][1], view[n][2], axes) for n in names
                 if not (spec.get("material") == "wood" and n not in spec.get("objects", {}))}
        cyl = sorted(n for n, k in kinds.items() if k[0] == "yes")
        cols = sorted(n for n, k in kinds.items() if k[0] == "maybe")
        if cols:
            # long parts that look round from the side but are no clean lathe part (a tube with a lug, a
            # coil spring, a rod with a handle): flat per column only where the column itself is round
            spec["round_columns"] = cols
            for n in cols:
                review.append("%s/%s: round only in places (%.0f%% of columns round, %.0f%% of vertices on "
                              "lathe rings): one colour per round column" % (part, n, kinds[n][2] * 100, kinds[n][1] * 100))
        if cyl and len(cyl) == len(names):
            spec["cylinder"] = True
        elif cyl:
            spec["cylinder"] = cyl
        if spec:
            out[part] = spec
    return out


MATERIALS = {  # the M1 ladders (far/dark to near/light), Docs §2-3
    "metal": ["#1a1e25", "#22272f", "#2b313b", "#353c48", "#404856", "#4d5767"],
    "wood": ["#5c3a29", "#683f2e", "#764a37", "#845440", "#925e48", "#a06951"],
    "brass": ["#7a5c2c", "#886630", "#9a7339", "#ac8242", "#be944f", "#d1a85e"],
    "copper": ["#6e4129", "#7a482d", "#8b5234", "#9c5d3a", "#ad6942", "#bf784d"],
    "clip": ["#3e444f", "#484f5b", "#535a67", "#5e6573", "#69717f", "#757d8c"],
}


def cmd_init(args):
    parts, arrays = load(args.wog)
    root, ex, mapping, axes, view, review = draft(parts, arrays, args.family)
    roles = {p: p.split("_", 2)[2] for p in mapping}
    barrel = next((p for p in mapping if roles[p] == "barrel"), None)
    bore_obj = next((n for n in mapping.get(barrel, []) if role_of(n) == "barrel" and re.match(r"barr?e?l$", n)),
                    (mapping.get(barrel) or [None])[0])
    cfg = {
        "model": args.model,
        "source": "World of Guns %s, unpacked from the user's WOG-dump folder with wog_extract.py; "
                  "used only as a measuring reference" % args.model,
        "root": root,
        "exclude_exact": sorted(ex),
        "axes": axes,
        "units_cm": 1.0,
        "align": {"model": "breech", "canvas": "CHAMBER_X,BORE_Y"},
        "breech": {"part": bore_obj, "end": "rear"},
        "bore": {"part": bore_obj, "near": "front", "span_cm": 3},
        "map": {p: sorted(ns) for p, ns in sorted(mapping.items())},
        "trace": {"materials": MATERIALS, "parts": trace_parts(mapping, view, axes, roles, review)},
        "auto": {"tool": "wog_auto.py init", "review": review,
                 "exclude_reasons": {n: r for n, r in sorted(ex.items())}},
    }
    out = args.out or os.path.join(family_paths(args.family)["dir"], "wog_map.json")
    if os.path.exists(out) and not args.force:
        sys.exit("%s exists; pass --force or --out" % out)
    os.makedirs(os.path.dirname(out) or ".", exist_ok=True)
    with open(out, "w", encoding="utf-8") as f:
        json.dump(cfg, f, indent=2, ensure_ascii=False)
        f.write("\n")
    print("root %s, %d objects in %d parts, %d excluded, axes %s" % (
        root, sum(map(len, mapping.values())), len(mapping), len(ex), axes))
    for r in review:
        print("review:", r)
    print("->", out)


def cmd_compare(args):
    with open(args.draft, encoding="utf-8") as f:
        d = json.load(f)
    hand_path = args.hand or os.path.join(family_paths(args.family)["dir"], "wog_map.json")
    with open(hand_path, encoding="utf-8") as f:
        h = json.load(f)
    parts, _ = load(args.wog)
    in_root = [p["name"] for p in parts if p["path"] == h["root"] or p["path"].startswith(h["root"] + "/")]
    hand_ex = {n for n in in_root if any(x in n for x in h.get("exclude", []))}
    draft_ex = set(d.get("exclude_exact", []))
    hown = {n: p for p, ns in h["map"].items() for n in ns}
    down = {n: p for p, ns in d["map"].items() for n in ns}
    same = sum(1 for n in hown if down.get(n) == hown[n])
    print("root: draft %s, hand %s" % (d["root"], h["root"]))
    print("axes: draft %s, hand %s" % (d["axes"], h["axes"]))
    print("excluded: %d same, only draft %s, only hand %s" % (
        len(hand_ex & draft_ex), sorted(draft_ex - hand_ex), sorted(hand_ex - draft_ex)))
    print("map: %d of %d hand-mapped objects in the same part" % (same, len(hown)))
    for n in sorted(set(hown) | set(down)):
        if hown.get(n) != down.get(n):
            print("  %-32s draft %-30s hand %s" % (n, down.get(n), hown.get(n)))
    hp, dp = h["trace"].get("parts", {}), d["trace"].get("parts", {})
    for part in sorted(set(hp) | set(dp)):
        a = {k: v for k, v in hp.get(part, {}).items() if k != "paint"}
        b = dp.get(part, {})
        if a != b:
            print("  trace.parts %s\n     draft %s\n     hand  %s" % (part, json.dumps(b), json.dumps(a)))


def _placed(tex_dir):
    from PIL import Image
    with open(os.path.join(tex_dir, "manifest.json"), encoding="utf-8") as f:
        man = json.load(f)
    w, h = man["canvas_px"]
    out = {}
    for part, e in man["parts"].items():
        img = np.zeros((h, w, 4), np.uint8)
        im = np.asarray(Image.open(os.path.join(tex_dir, e["file"])).convert("RGBA"))
        x, y = e["x"], e["y"]
        ih, iw = im.shape[:2]
        x0, y0, x1, y1 = max(x, 0), max(y, 0), min(x + iw, w), min(y + ih, h)
        img[y0:y1, x0:x1] = im[y0 - y:y1 - y, x0 - x:x1 - x]
        out[part] = img
    return out, (w, h)


def cmd_compare_art(args):
    """Per part: silhouette IoU (alpha >= 128) and the share of shared pixels whose colour is the same
    (within 6 per channel), between two exported texture sets; writes a sheet of the differences."""
    from PIL import Image
    a, size = _placed(args.a)
    b, _ = _placed(args.b)
    rows = []
    worst = []
    for part in sorted(set(a) | set(b)):
        if part not in a or part not in b:
            rows.append((part, None, None))
            continue
        ma, mb = a[part][..., 3] >= 128, b[part][..., 3] >= 128
        inter, union = (ma & mb).sum(), (ma | mb).sum()
        iou = inter / max(union, 1)
        diff = np.abs(a[part][..., :3].astype(int) - b[part][..., :3].astype(int)).max(-1)
        same = ((diff <= 6) & ma & mb).sum() / max(inter, 1)
        rows.append((part, iou, same))
        worst.append((iou * same, part))
    for part, iou, same in rows:
        if iou is None:
            print("  %-34s only in one set" % part)
        else:
            print("  %-34s IoU %.3f  same colour %.3f%s" % (part, iou, same, "" if iou >= args.iou and same >= args.colour
                                                             else "   <-- below %.2f / %.2f" % (args.iou, args.colour)))
    if args.sheet:
        w, h = size
        tiles = []
        for _, part in sorted(worst)[: args.worst]:
            ma, mb = a[part][..., 3] >= 128, b[part][..., 3] >= 128
            ys, xs = np.nonzero(ma | mb)
            y0, y1, x0, x1 = ys.min(), ys.max() + 1, xs.min(), xs.max() + 1
            diff = np.abs(a[part][..., :3].astype(int) - b[part][..., :3].astype(int)).max(-1) > 6
            d = np.zeros((h, w, 3), np.uint8)
            d[ma & mb] = (90, 90, 90)
            d[ma & mb & diff] = (255, 200, 0)
            d[ma & ~mb] = (230, 40, 40)
            d[mb & ~ma] = (40, 90, 230)
            strip = np.concatenate([a[part][y0:y1, x0:x1, :3], b[part][y0:y1, x0:x1, :3], d[y0:y1, x0:x1]], 0)
            tiles.append(Image.fromarray(strip))
        if tiles:
            W = max(t.width for t in tiles)
            H = sum(t.height + 6 for t in tiles)
            sheet = Image.new("RGB", (W, H), (0, 0, 0))
            y = 0
            for t in tiles:
                sheet.paste(t, (0, y))
                y += t.height + 6
            sheet.save(args.sheet)
            print("sheet (each tile: A, B, difference: grey same, yellow other colour, red only A, blue only B) ->",
                  args.sheet)


def main():
    ap = argparse.ArgumentParser()
    sub = ap.add_subparsers(dest="cmd", required=True)
    a = sub.add_parser("init")
    a.add_argument("family")
    a.add_argument("--wog", required=True)
    a.add_argument("--model", required=True)
    a.add_argument("--out")
    a.add_argument("--force", action="store_true")
    a.set_defaults(fn=cmd_init)
    c = sub.add_parser("compare")
    c.add_argument("family")
    c.add_argument("--wog", required=True)
    c.add_argument("--draft", required=True)
    c.add_argument("--hand")
    c.set_defaults(fn=cmd_compare)
    c = sub.add_parser("compare-art")
    c.add_argument("a", help="exported texture folder with manifest.json")
    c.add_argument("b")
    c.add_argument("--iou", type=float, default=0.98)
    c.add_argument("--colour", type=float, default=0.9)
    c.add_argument("--sheet")
    c.add_argument("--worst", type=int, default=8)
    c.set_defaults(fn=cmd_compare_art)
    args = ap.parse_args()
    args.fn(args)


if __name__ == "__main__":
    main()
