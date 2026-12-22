"""Automatic first draft of a family's wog_map.json from a World of Guns model (Docs/ModularWeapon_WOG_Conversion.md §4).

The hand-made M1 Hartwell map (ArtSource/M1RifleVector/wog_map.json) is the reference the rules
here were checked against: `compare` reports every place where the draft differs from a hand map.

Stages (each reads the wog_extract.py output folder):
  init     root, exclusions, axes, draft part map, materials, cylinders, cartridge tip
           -> ArtSource/<Family>Vector/wog_map.json (or --out); never overwrites without --force
  compare  draft vs a hand map: objects mapped to another part, exclusions, axes, settings
  derive   slices and split, draw order, cut_behind, grooves, legacy paint lines and flat_levels from the projections
  dims     dimensions.json from the model (canvas, datums, legacy placement kept or fitted)
  build    init, dims, scaffold, derive, trace and export into a work folder
  anim-spec  anim_spec.json for legacy_anim.py from a build (moving parts, order and points carried over)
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
import metal_tone  # noqa: E402

# --- exclusions -----------------------------------------------------------------------------------
# WOG keeps cutaway and disassembly copies beside the assembled gun, extras the player can fit, and
# empty helper boxes that group the pieces of an assembly. Names are matched on whole words.
EXTRA_PREFIXES = ("custom_",)          # optional fittings (bayonet, scope, cheek pad); their children too
EXTRA_NAMES = ("guide_bullet", "fire_muzzle", "lazer_beam", "lighter_cone", "gas_anim", "case_fired")
COPY_SUFFIX = re.compile(r"_(in|out|cut)(\d*)$")
HELPER_MAX_VERTS = 24                  # an empty box (8 corners, 3 normals each)
PLACEHOLDER_MAX_VERTS = 4              # a point or a single triangle

# --- roles ----------------------------------------------------------------------------------------
# Graph part role -> object name patterns, most specific first. The first pattern that matches an
# object's own name decides; objects that match none take the role of their nearest mapped ancestor,
# then of the nearest mapped object in space. Matched without case (the Colt 1911 model capitalises
# its names and spells hammer "Hummer").
ROLE_PATTERNS = [
    ("rounds", r"^(case|bullet|cartridge|shell|round)s?_?\d*( \d+)?$"),
    ("sling_swivels", r"swivel"),
    # pistols: grip panels and their screws, the frame's plungers, mainspring and magazine catch, the
    # slide with what rides in its nose (bushing, recoil spring plug), the grip safety
    ("grips", r"^(left|right)_grip(_screw_?\d*)?$|^grip_panel"),
    ("receiver", r"^plunger_tube$|^(slide_stop|safety_lock)_plunger$|^plunger_spring$|^mainspring|magazine_catch"),
    ("slide", r"^slide$|recoil_spring_plug|barrel_bushing"),
    ("grip_safety", r"^grip_safety$"),
    ("op_rod_spring", r"operating_rod_spring|follower_rod$|recoil_spring|action_spring|driving_spring|main_spring_guide"),
    ("handguard_front", r"barrel_band|lower_band|band_pin|front_handguard|forearm|fore_grip|handguard_ferrule"),
    ("handguard_rear", r"rear_handguard|upper_handguard|top_handguard"),
    ("trigger_group", r"trigger_housing|trigger_guard|clip_ejector|^sear|disconnector|h[au]mmer_pin|housing_pin|trigger_pin|trigger_spring"),
    ("hammer", r"^h[au]mmer"),
    ("trigger", r"^trigger\d*$"),
    ("safety", r"^safety$|safety_lever|safety_lock$|fire_selector"),
    ("op_rod", r"operating_rod_handle|^op_rod|charging_handle|cocking_handle|retracting_handle"),
    ("bolt", r"^bolt(_carrier|_sleeve|_head)?$|extractor|extracrot|ejector|firing_pin|striker|cocking_piece|cam_pin"),
    ("follower", r"follower|accelerator|magazine_spring|magazine_follower"),
    ("magazine", r"^magazine$|magazine_(body|plate|floor|base)"),
    ("clip", r"^clip$"),
    ("barrel", r"^barr?e?l$|barrel_block|barrel_extension|^barrel_link|^chamber"),
    ("gas_system", r"gas_cylinder|gas_block|gas_tube|front_sight|gas_plug"),
    ("stock", r"stock|butt|^cap$|plunger|recoil_pad|cheek|grip_cap"),
    ("receiver", r"receiver|frame|rear_sight|aperture|windage|elevating|nut_lock|clip_latch|bolt_stop|slide_stop|trunnion"),
]
# helper groups name what their pieces belong to (before the pieces' own generic names)
HELPER_ROLES = [("follower", r"_magazine_assembly"), ("op_rod_spring", r"_follower_rod_mechanism")]
WOOD_ROLES = ("stock", "handguard_front", "handguard_rear", "grips")
WOOD_NAMES = re.compile(r"stock|handguard|forearm|fore_grip|^grip|grip_panel|_grip$", re.I)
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
        if re.search(pat, name, re.I):
            return role
    return None


def detect_axes(objs, roles):
    """forward / up / toward_viewer in model axes.

    forward: the longest extent; its sign points from the gun's centre to the barrel's centre.
    up: of the other two, the one along which the parts that hang below the bore (stock, grip,
    trigger guard, magazine) sit furthest from the barrel; the longer one when there are none (a
    bipod spread sideways can be wider than the gun is tall). Sign: the barrel is above them.
    toward_viewer: the right side. Unity is left-handed, so right = up x forward; checked against
    the operating handle, which is on the right of a right-handed gun when the model has one."""
    allv = np.vstack([v for _, v, _ in objs.values()])
    lo, hi = allv.min(0), allv.max(0)
    ext = hi - lo
    fi = int(np.argmax(ext))
    rest = [i for i in range(3) if i != fi]
    barrel = [v for n, (r, v, _) in objs.items() if r == "barrel"]
    bv = np.vstack(barrel) if barrel else allv
    centre = (lo + hi) / 2
    fs = 1.0 if bv[:, fi].mean() > centre[fi] else -1.0
    under = [v for n, (r, v, _) in objs.items() if r in ("trigger_group", "trigger", "magazine", "stock", "grips")]
    uv = np.vstack(under) if under else allv
    if under and barrel:
        ui = max(rest, key=lambda i: abs(bv[:, i].mean() - uv[:, i].mean()))
    else:
        ui = max(rest, key=lambda i: ext[i])
    vi = next(i for i in rest if i != ui)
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
        helper = next((r for b in reversed(bits) for r, pat in HELPER_ROLES if re.search(pat, b, re.I)), None)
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
    # nearest mapped object in space for the rest: by the distance between the meshes' vertices
    from scipy.spatial import cKDTree
    trees = {n: cKDTree(o[1][:: max(1, len(o[1]) // 3000)]) for n, o in objs.items() if o[0]}
    for name, o in objs.items():
        if o[0]:
            continue
        pts = o[1][:: max(1, len(o[1]) // 500)]
        best, bd = None, np.inf
        for other, tree in trees.items():
            d = float(np.median(tree.query(pts)[0]))
            if d < bd:
                best, bd = other, d
        o[0] = objs[best][0]
        review.append("%s: no name rule, placed with %s, the nearest object (%s, %.2f cm median distance)"
                      % (name, o[0], best, bd))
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


MATERIALS = {  # the ladders (far/dark to near/light), Docs §2-3; metal and clip follow the finish (metal_tone.py)
    "metal": metal_tone.ladder("parkerized"),
    "wood": ["#5c3a29", "#683f2e", "#764a37", "#845440", "#925e48", "#a06951"],
    "brass": ["#7a5c2c", "#886630", "#9a7339", "#ac8242", "#be944f", "#d1a85e"],
    "copper": ["#6e4129", "#7a482d", "#8b5234", "#9c5d3a", "#ad6942", "#bf784d"],
    "clip": metal_tone.ladder("parkerized", metal_tone.BASE_CLIP),
}


def materials_for(finish):
    """MATERIALS with the steel ladders (metal, clip) of a finish: parkerized or blued."""
    return dict(MATERIALS, metal=metal_tone.ladder(finish), clip=metal_tone.ladder(finish, metal_tone.BASE_CLIP))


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
        "trace": {"materials": materials_for(args.finish), "finish": args.finish, "parts": trace_parts(mapping, view, axes, roles, review), "fit_arcs": True,
                  "square_muzzle": True},
        "auto": {"tool": "wog_auto.py init", "review": review,
                 "unnamed": sorted(r.split(":")[0] for r in review if "no name rule" in r),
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


# --- derive: settings that need the projections --------------------------------------------------
MOVING = ("bolt", "op_rod", "op_rod_spring", "follower", "clip", "clip_rounds", "chamber_round", "magazine",
          "magazine_rounds", "trigger", "hammer", "safety", "charging_handle", "slide", "grip_safety")
SLICE_STEP_CM = 0.4
SLICE_MIN_THICK_CM = 1.5      # only objects at least this thick across have two walls to slice
SLICE_GAP = 0.3               # a layer between the walls covers less than this share of the largest layer
SLICE_MIN_SHARE = 0.03        # only objects that cover this share of the gun's side view
MIN_REGION_PX = 4             # canvas px² of a region where the lower part is nearer, after opening
TOUCH_SAME = 0.5              # share of a shared border in the same colour that counts as merged
TOUCH_MIN_PX = 12             # and at least this long (canvas px)
FLAT_MAX_SHIFT = 2            # an object's own step moves at most this far


def _layer_areas(v, f, place, step):
    """[(z0, z1, side-view area in canvas px²)] of the object's depth layers, nearest first."""
    from PIL import Image, ImageDraw
    from wog_trace import clip_slab
    zmax, zmin = float(v[:, 2].max()), float(v[:, 2].min())
    tris = v[f]
    x, y = place(v[:, 0], v[:, 1])
    x0, y0 = int(x.min()) - 2, int(y.min()) - 2
    w, h = int(x.max()) - x0 + 4, int(y.max()) - y0 + 4
    out = []
    top = zmax
    while top > zmin:
        z0, z1 = max(top - step, zmin), top
        top -= step
        img = Image.new("L", (w, h), 0)
        d = ImageDraw.Draw(img)
        sel = (tris[:, :, 2].max(axis=1) >= z0) & (tris[:, :, 2].min(axis=1) <= z1)
        for tri in tris[sel]:
            for a, b, c in clip_slab(tri, z0, z1):
                P = np.array([a, b, c])
                px, py = place(P[:, 0], P[:, 1])
                d.polygon([(px[i] - x0, py[i] - y0) for i in range(3)], fill=255)
        out.append((z0, z1, int((np.asarray(img) > 0).sum())))
    return out


def derive_slices(model, cfg, place, report):
    """Large objects with two walls (a receiver): sliced into SLICE_STEP_CM layers; the near run of
    wall layers stays with the part, the far run goes to a split part <part>_inner, the layers in
    between (top edges, the inside of rings) are left out."""
    owner = {n: p for p, ns in cfg["map"].items() for n in ns}
    side = {}
    for name, v, f in model.objects:
        x, y = place(v[:, 0], v[:, 1])
        side[name] = (np.ptp(x) * np.ptp(y), np.ptp(v[:, 2]))
    total = sum(a for a, _ in side.values())
    slices, split = {}, {}
    for name, v, f in model.objects:
        area, thick = side[name]
        part = owner.get(name)
        if part is None or area < SLICE_MIN_SHARE * total or thick < SLICE_MIN_THICK_CM:
            continue
        if name in cfg["trace"].get("redraw", {}):
            continue          # drawn by hand: there are no walls to tell apart
        spec = cfg["trace"]["parts"].get(part, {})
        if spec.get("objects", {}).get(name, spec.get("material", "metal")) == "wood":
            continue
        if part.split("_", 2)[-1] in MOVING:
            continue          # moving parts are drawn whole (Rules §6)
        layers = _layer_areas(v, f, place, SLICE_STEP_CM)
        big = max(a for _, _, a in layers)
        # the gap: a run of thin layers (top and bottom edges only) with a wall layer on each side
        thin = [a < SLICE_GAP * big for _, _, a in layers]
        if not any(thin[1:-1]):
            continue
        first = next(i for i in range(1, len(thin) - 1) if thin[i])
        last = max(i for i in range(1, len(thin) - 1) if thin[i])
        near, far = first, len(layers) - 1 - last
        if not near or not far or not all(thin[first:last + 1]):
            continue
        z_near = layers[near - 1][0]
        z_far = layers[len(layers) - far][1]
        inner = part + "_inner"
        slices[name] = {"step_cm": SLICE_STEP_CM,
                        "keep": {part: [[round(z_near, 2), 99]], inner: [[-99, round(z_far, 2)]]},
                        "top_level": LEVELS_DEFAULT - 2}
        split[inner] = {"from": part, "keep": "far"}
        report.append("slices %s: near wall z >= %.2f (%d layers), far wall z <= %.2f (%d layers), %d layers "
                      "between left out" % (name, z_near, near, z_far, far, len(layers) - near - far))
    return slices, split


LEVELS_DEFAULT = 6


def _part_images(projected):
    """{part: (true depth image, solid mask, (x, y) offset)} with the part's objects merged (nearest wins)."""
    from wog_trace import SS
    out = {}
    for part, objs in projected.items():
        if not objs:
            continue
        x0 = min(o[2][0] for o in objs.values())
        y0 = min(o[2][1] for o in objs.values())
        x1 = max(o[2][0] + o[0].shape[1] // SS for o in objs.values())
        y1 = max(o[2][1] + o[0].shape[0] // SS for o in objs.values())
        z = np.full(((y1 - y0) * SS, (x1 - x0) * SS), -np.inf)
        for mat, zi, (ox, oy) in objs.values():
            dy, dx = (oy - y0) * SS, (ox - x0) * SS
            win = z[dy:dy + mat.shape[0], dx:dx + mat.shape[1]]
            m = (mat > 0) & (zi > win)
            win[m] = zi[m]
        out[part] = (z, np.isfinite(z), (x0, y0))
    return out


def _overlap(a, b):
    """Slices of two part images over their shared box, or None."""
    from wog_trace import SS
    za, ma, (ax, ay) = a
    zb, mb, (bx, by) = b
    x0, y0 = max(ax, bx), max(ay, by)
    x1 = min(ax + za.shape[1] // SS, bx + zb.shape[1] // SS)
    y1 = min(ay + za.shape[0] // SS, by + zb.shape[0] // SS)
    if x1 <= x0 or y1 <= y0:
        return None
    sa = np.s_[(y0 - ay) * SS:(y1 - ay) * SS, (x0 - ax) * SS:(x1 - ax) * SS]
    sb = np.s_[(y0 - by) * SS:(y1 - by) * SS, (x0 - bx) * SS:(x1 - bx) * SS]
    return za[sa], ma[sa], zb[sb], mb[sb]


def _pair_counts(imgs):
    """{(a, b): (pixels where a is nearer, pixels where b is nearer)} over every overlap (true depth)."""
    from wog_trace import CUT_EPS_CM, SS
    out = {}
    names = sorted(imgs)
    for i, a in enumerate(names):
        for b in names[i + 1:]:
            ov = _overlap(imgs[a], imgs[b])
            if ov is None:
                continue
            za, ma, zb, mb = ov
            both = ma & mb
            if not both.any():
                continue
            out[(a, b)] = (int((both & (za > zb + CUT_EPS_CM)).sum()) / SS ** 2,
                           int((both & (zb > za + CUT_EPS_CM)).sum()) / SS ** 2)
    return out


def depth_rank(imgs, counts):
    """Bottom-first order in which, for every overlapping pair, the part nearer over more of the
    overlap comes later; cycles are broken where they cost the fewest pixels (Eades-Lin-Smyth)."""
    w = {}
    for (a, b), (na, nb) in counts.items():
        if na > nb:
            w[(b, a)] = na - nb      # b below a
        elif nb > na:
            w[(a, b)] = nb - na
    nodes = set(imgs)
    first, last = [], []
    while nodes:
        moved = True
        while moved:
            moved = False
            for n in sorted(nodes):
                outs = [v for (u, v) in w if u == n and v in nodes]
                ins = [u for (u, v) in w if v == n and u in nodes]
                if not outs:          # nothing above it: goes on top
                    last.insert(0, n)
                    nodes.remove(n)
                    moved = True
                    break
                if not ins:           # nothing below it: goes to the bottom
                    first.append(n)
                    nodes.remove(n)
                    moved = True
                    break
        if nodes:
            n = max(sorted(nodes), key=lambda n: sum(c for (u, v), c in w.items() if u == n and v in nodes)
                    - sum(c for (u, v), c in w.items() if v == n and u in nodes))
            first.append(n)
            nodes.remove(n)
    return first + last


def _canvas_stack(imgs, canvas):
    """(part names, depth stack [part, y, x] at canvas px, -inf where the part is absent)."""
    from wog_trace import SS
    W, H = canvas
    parts = sorted(imgs)
    Z = np.full((len(parts), H, W), -np.inf, np.float32)
    for k, p in enumerate(parts):
        z, _, (x0, y0) = imgs[p]
        zz = z[SS // 2::SS, SS // 2::SS]
        h, w = zz.shape
        ys, xs = slice(max(y0, 0), min(y0 + h, H)), slice(max(x0, 0), min(x0 + w, W))
        Z[k, ys, xs] = zz[ys.start - y0:ys.stop - y0, xs.start - x0:xs.stop - x0]
    return parts, Z


def composite_order(parts, Z, start, moving=(), pins=()):
    """Bottom-first order that minimises the canvas pixels where the part drawn on top is not the
    nearest part there (the picture, not the pairwise votes, is what is judged): insertion moves
    from the painter's vote order until no single move helps."""
    cov = np.isfinite(Z)
    multi = cov.sum(0) >= 2
    ys, xs = np.nonzero(multi)
    C = cov[:, ys, xs]
    N = np.argmax(np.where(C, Z[:, ys, xs], -1e9), 0)
    index = {p: k for k, p in enumerate(parts)}
    # a moving part hidden where it is in front costs more: the animation is what shows it
    weight = np.where(np.isin(N, [index[p] for p in moving if p in index]), MOVING_WEIGHT, 1)

    def cost(order):
        top = np.full(len(ys), -1)
        for p in order:
            top = np.where(C[index[p]], index[p], top)
        return int(((top != N) * weight).sum())

    def allowed(order):
        pos = {p: i for i, p in enumerate(order)}
        return all(pos[a] < pos[b] for a, b in pins)

    order = [p for p in start if p in index] + [p for p in parts if p not in start]
    for a, b in pins:
        if order.index(a) > order.index(b):
            order.remove(b)
            order.insert(order.index(a) + 1, b)
    best = cost(order)
    improved = True
    while improved:
        improved = False
        for p in list(order):
            i = order.index(p)
            base = order[:i] + order[i + 1:]
            tries = [(cost(base[:j] + [p] + base[j:]), j) for j in range(len(base) + 1)
                     if allowed(base[:j] + [p] + base[j:])]
            c, j = min(tries)
            if c < best:
                order, best = base[:j] + [p] + base[j:], c
                improved = True
    return order, best, cost(start)


def derive_pairs(projected, roles, canvas, start, report):
    """Draw order, cut_behind, grooves (Docs §4 S5).

    The order minimises the wrongly covered pixels of the whole picture (composite_order). Where the
    part on top is still not the nearest part:
      both fixed: the top part is cut there (cut_behind), so the nearer part shows;
      otherwise: listed for review (a moving part needs a split part or a pinned order).
    A moving part drawn above a fixed one that it lies in front of leaves a groove floor (step 0) in
    the fixed part where nothing fixed covers it, seen when the moving part travels (the op rod in
    the rear handguard's channel)."""
    from wog_trace import CUT_EPS_CM
    imgs = _part_images(projected)
    parts, Z = _canvas_stack(imgs, canvas)
    order, wrong, wrong_start = composite_order(parts, Z, start, [p for p in parts if roles[p] in MOVING])
    report.append("draw order: %d wrongly covered px, moving parts counted x%d (painter's vote order: %d)"
                  % (wrong, MOVING_WEIGHT, wrong_start))
    index = {p: k for k, p in enumerate(parts)}
    cov = np.isfinite(Z)
    near = np.where(cov.any(0), np.argmax(np.where(cov, Z, -1e9), 0), -1)
    zn = np.take_along_axis(Z, np.maximum(near, 0)[None], 0)[0]

    def wrong_pairs(order):
        top = np.full(Z.shape[1:], -1)
        for p in order:
            top = np.where(cov[index[p]], index[p], top)
        zt = np.take_along_axis(Z, np.maximum(top, 0)[None], 0)[0]
        bad = (top >= 0) & (top != near) & (zn > zt + CUT_EPS_CM)
        pairs = {}
        for t_, n_ in zip(top[bad], near[bad]):
            pairs[(t_, n_)] = pairs.get((t_, n_), 0) + 1
        return pairs

    pins = []
    for _ in range(8):
        # a moving part in front of a fixed part over a large visible stretch is drawn above it (an op rod
        # in its channel along the stock), even where that hides some of the fixed part
        pairs = wrong_pairs(order)
        todo = [(n, parts[ti], parts[ni]) for (ti, ni), n in pairs.items()
                if n >= PIN_MIN_PX and roles[parts[ni]] in MOVING and roles[parts[ti]] not in MOVING]
        if not todo:
            break
        n, upper, lower = max(todo)
        pins.append([upper, lower])
        order, wrong, _ = composite_order(parts, Z, order, [p for p in parts if roles[p] in MOVING], pins)
        report.append("order: %s (moving) pinned above %s, in front of it over %d visible px" % (lower, upper, n))
    if pins:
        report.append("draw order with the pins: %d wrongly covered px (moving parts x%d)" % (wrong, MOVING_WEIGHT))
    pairs = wrong_pairs(order)
    cuts, grooves, review = [], [], []
    for (ti, ni), n in sorted(pairs.items(), key=lambda kv: -kv[1]):
        if n < MIN_REGION_PX:
            continue
        upper, lower = parts[ti], parts[ni]
        mv_u, mv_l = roles[upper] in MOVING, roles[lower] in MOVING
        if not mv_u and not mv_l:
            cuts.append([upper, lower])
            report.append("cut_behind: %s cut where %s is nearer (%d px)" % (upper, lower, n))
        elif [lower, upper] in pins:
            report.append("%s (moving, pinned above) hides %s over %d px where that one is nearer" % (upper, lower, n))
        else:
            review.append("%s%s drawn over %s%s, which is nearer over %d px" % (
                upper, " (moving)" if mv_u else "", lower, " (moving)" if mv_l else "", n))
    # grooves: a moving part on top in front of a fixed part below it, nothing fixed above covering
    for p in order:
        if roles[p] not in MOVING:
            continue
        k = index[p]
        pos = order.index(p)
        fixed_above = [index[q] for q in order[pos + 1:] if roles[q] not in MOVING]
        covered = cov[fixed_above].any(0) if fixed_above else np.zeros(Z.shape[1:], bool)
        for q in order[:pos]:
            if roles[q] in MOVING:
                continue
            j = index[q]
            seen = cov[k] & cov[j] & (Z[k] > Z[j] + CUT_EPS_CM) & ~covered
            n = int(seen.sum())
            if n < GROOVE_MIN_PX:
                continue
            from wog_trace import grow
            ring = grow(seen, 3) & ~seen & cov[j]
            if not ring.any():
                continue
            recess = float(np.median(Z[j][ring]) - np.median(Z[j][seen]))
            if recess >= GROOVE_DEPTH_CM:
                # an open channel: through it the part's own far side shows, which would read as surface
                grooves.append({"part": q, "by": p, "level": 0})
                report.append("groove: %s keeps a floor where %s (moving) lies in front of it (%d px seen when "
                              "it moves; the surface there is %.1f cm behind the part around it)" % (q, p, n, recess))
    return order, cuts, grooves, review


MOVING_WEIGHT = 3       # a pixel of a moving part hidden where it is in front counts this many times
PIN_MIN_PX = 1000       # canvas px of a moving part in front of a fixed part drawn over it: pin it above
GROOVE_MIN_PX = 200     # canvas px² of floor that shows when the moving part travels
GROOVE_DEPTH_CM = 1.0   # only an open channel (the part's surface there this far behind its surroundings) gets a floor;
                        # a shallow recess already reads darker from its true depth


def _apply_pins(order, pins):
    for below, above in pins:
        if order.index(below) > order.index(above):
            order.remove(above)
            order.insert(order.index(below) + 1, above)
    return order


FLAT_MAX_PX = 3000     # canvas px²: larger objects (unless round or already one colour) are not made one colour
ONE_COLOUR = 0.8       # an object with this share of its pixels in one step is as good as one colour


def derive_flat_levels(projected, order, cfg, ranges, report, review):
    """Touching objects of one material must differ by a step along their border (Rules §4/§5):
    where two objects meet in the same colour along most of their border, the eligible one (small,
    or a full cylinder; never a painted or hand-set one) takes one flat step of its own, the step
    nearest its own depth that differs from every same-material neighbour along their borders.
    Objects are settled from the largest to the smallest, so small parts adapt to the large ones
    (a lock against a gas cylinder against a barrel)."""
    from wog_trace import LEVELS, SS, painted_levels
    mats = list(cfg["trace"]["materials"])
    specs = cfg["trace"].get("parts", {})
    given = dict(cfg["trace"].get("flat_levels", {}))
    W = H = 0
    for part in order:
        for obj, (mat, z, (ox, oy)) in projected.get(part, {}).items():
            W, H = max(W, ox + mat.shape[1] // SS), max(H, oy + mat.shape[0] // SS)
    objc = np.full((H, W), -1, np.int32)
    lev = np.full((H, W), -1, np.int32)
    matc = np.full((H, W), -1, np.int32)
    info = []
    import wog_trace as wt
    layer_levels = {}
    for part in order:
        layer_levels.update(wt.slice_levels({o: None for o in projected.get(part, {})}, ranges, cfg))
    lo = np.array([ranges[m][0] for m in mats])
    hi = np.array([ranges[m][1] for m in mats])
    for part in order:
        for obj, (mat, z, (ox, oy)) in projected.get(part, {}).items():
            m = mat[SS // 2::SS, SS // 2::SS]
            zz = z[SS // 2::SS, SS // 2::SS]
            solid = m > 0
            if not solid.any():
                continue
            mi = np.where(solid, m - 1, 0)
            lv = np.clip(np.floor((zz - lo[mi]) / (hi[mi] - lo[mi]) * LEVELS), 0, LEVELS - 1).astype(int)
            spec = specs.get(part, {})
            painted = obj in spec.get("paint", {})
            if painted:
                lv = painted_levels(spec["paint"][obj], mat, (ox, oy), z)[SS // 2::SS, SS // 2::SS]
            if obj in layer_levels:
                lv[:] = layer_levels[obj]
            if obj in given:
                lv[:] = given[obj]
            cyl = spec.get("cylinder") is True or obj in (spec.get("cylinder") or [])
            one = np.bincount(lv[solid]).max() >= ONE_COLOUR * solid.sum()
            k = len(info)
            info.append({"part": part, "obj": obj, "area": int(solid.sum()), "z": float(np.median(zz[solid])),
                         "natural": int(np.median(lv[solid])), "mat": int(np.bincount(mi[solid]).argmax()),
                         "painted": painted,
                         "eligible": not painted and obj not in given and " z " not in obj
                         and (int(solid.sum()) <= FLAT_MAX_PX or cyl or one)})
            win = np.s_[oy:oy + m.shape[0], ox:ox + m.shape[1]]
            objc[win][solid] = k
            lev[win][solid] = lv[solid]
            matc[win][solid] = mi[solid]
    # borders: per pair, border length, same-colour length, and each side's commonest step on it
    border = {}
    for sa, sb in ((np.s_[:, :-1], np.s_[:, 1:]), (np.s_[:-1, :], np.s_[1:, :])):
        a, b = objc[sa], objc[sb]
        m = (a >= 0) & (b >= 0) & (a != b) & (matc[sa] == matc[sb])
        for x, y, la, lb in zip(a[m], b[m], lev[sa][m], lev[sb][m]):
            key = (min(x, y), max(x, y))
            e = border.setdefault(key, {"n": 0, "same": 0, "lev": {}})
            e["n"] += 1
            e["same"] += int(la == lb)
            e["lev"].setdefault(x, []).append(la)
            e["lev"].setdefault(y, []).append(lb)
    conflict = {k for k, e in border.items() if e["same"] >= TOUCH_MIN_PX and e["same"] >= TOUCH_SAME * e["n"]}
    nodes = sorted({i for k in conflict for i in k}, key=lambda i: -info[i]["area"])
    level = {}

    def side_level(i, key):
        if i in level:
            return level[i]
        return int(np.bincount(border[key]["lev"][i]).argmax())

    def other(k, i):
        return k[0] if k[1] == i else k[1]

    for key in sorted(conflict, key=lambda k: -border[k]["n"]):
        a, b = key
        if side_level(a, key) != side_level(b, key):
            continue              # an earlier change already set them apart
        movable = [i for i in sorted((a, b), key=lambda i: info[i]["area"]) if info[i]["eligible"] and i not in level]
        pick = None
        for i in movable:
            j = other(key, i)
            keys = [k for k, e in border.items() if i in k and e["n"] >= 6]
            # settled neighbours, those that cannot change, and the one it clashes with constrain it
            taken = {side_level(other(k, i), k) for k in keys
                     if other(k, i) in level or not info[other(k, i)]["eligible"] or other(k, i) == j}
            nat = info[i]["natural"]
            up = info[i]["z"] >= info[j]["z"]     # nearer than the part it meets: lighter first
            cands = sorted((L for L in range(LEVELS) if abs(L - nat) <= FLAT_MAX_SHIFT),
                           key=lambda L: (abs(L - nat), (L < nat) if up else (L > nat)))
            pick = next((L for L in cands if L not in taken), None)
            if pick is not None:
                break
        if pick is None:
            continue
        level[i] = pick
        for k in keys:
            border[k]["lev"][i] = [pick]
        report.append("flat_levels %s = %d (own depth step %d; met %s in step %d along %d of %d border px)" % (
            info[i]["obj"], pick, nat, info[j]["obj"], side_level(j, key), border[key]["same"], border[key]["n"]))
    for (a, b) in sorted(conflict):
        la, lb = side_level(a, (a, b)), side_level(b, (a, b))
        if info[a]["painted"] and info[b]["painted"]:
            continue      # both follow the legacy paint line
        if info[a]["obj"].split(" z ")[0] == info[b]["obj"].split(" z ")[0] and " z " in info[a]["obj"]:
            continue      # layers of one sliced object
        if la == lb:
            review.append("%s meets %s in the same colour along %d of %d border px and neither can take a step of "
                          "its own: needs a paint line or a split" % (info[a]["obj"], info[b]["obj"],
                                                                      border[(a, b)]["same"], border[(a, b)]["n"]))
    out = dict(given)
    out.update({info[i]["obj"]: L for i, L in level.items()})
    return out


PAINT_SMOOTH_PX = 101    # median window along the line, canvas px (wide enough to pass over a sling slot's notch)
PAINT_OUTLIER_PX = 6     # columns further than this from the running median are dropped
PAINT_SIGMA_PX = 24      # then a gaussian along the line, so it bends in curves and not in steps
PAINT_EPS_PX = 1.5       # straightening tolerance of the smoothed line, canvas px
PAINT_FOLLOW_SIGMA_PX = 30   # hand_paint "follow": "top": gaussian on the top edge the line runs under


def _smooth_line(xs, ys, sigma):
    """Gaussian along a line sampled at xs (gaps bridged straight), returned at xs."""
    full = np.arange(xs[0], xs[-1] + 1)
    yf = np.interp(full, xs, ys)
    r = int(3 * sigma)
    kern = np.exp(-0.5 * (np.arange(-r, r + 1) / sigma) ** 2)
    pad = np.r_[np.full(r, yf[0]), yf, np.full(r, yf[-1])]
    yf = np.convolve(pad, kern / kern.sum(), mode="valid")
    return np.interp(xs, full, yf)


def _rdp(pts, eps):
    pts = np.asarray(pts, float)
    if len(pts) < 3:
        return pts.tolist()
    a, b = pts[0], pts[-1]
    e = pts - a
    d = np.abs((b - a)[0] * e[:, 1] - (b - a)[1] * e[:, 0]) / (np.linalg.norm(b - a) + 1e-9)
    i = int(np.argmax(d))
    if d[i] <= eps:
        return [a.tolist(), b.tolist()]
    return _rdp(pts[:i + 1], eps)[:-1] + _rdp(pts[i:], eps)


LEGACY_WOOD_SHARE = 0.7     # visible pixels over legacy wood colour that make an object wood
LEGACY_METAL_SHARE = 0.15   # ... at most this share and a wooden object becomes metal
LEGACY_MIN_PX = 60          # visible canvas px needed to judge
LEGACY_AMBIGUOUS_PX = 2000  # a larger object between the two shares goes to review


def _legacy_on_canvas(dims, repo):
    from PIL import Image
    leg = dims.raw.get("legacy", {})
    if not leg.get("png"):
        return None
    k, tx, ty = dims.legacy_placement()
    W, H = dims.canvas
    src = np.asarray(Image.open(os.path.join(repo, leg["png"])).convert("RGBA")).astype(int)
    gx, gy = np.meshgrid(np.arange(W) + 0.5, np.arange(H) + 0.5)
    lx = ((gx - tx) / k).astype(int)
    ly = ((gy - ty) / k).astype(int)
    inside = (lx >= 0) & (ly >= 0) & (lx < src.shape[1]) & (ly < src.shape[0])
    img = src[np.clip(ly, 0, src.shape[0] - 1), np.clip(lx, 0, src.shape[1] - 1)]
    img[~inside] = 0
    return img


def _is_wood(img):
    r, g, b, a = img[..., 0], img[..., 1], img[..., 2], img[..., 3]
    return (a > 128) & (r > g) & (g > b) & (r - b > 30)


def derive_materials(projected, order, cfg, dims, repo, report, review):
    """Wood or metal from the legacy picture: an object whose visible pixels (on top in the drawn
    picture) lie mostly over the legacy wood colour is wood, a wooden one that lies mostly over
    other colours is metal. Catches parts the name rules cannot read (Object05 for a handguard).
    Returns True when a material changed (the projection must be redone)."""
    from wog_trace import SS
    img = _legacy_on_canvas(dims, repo)
    if img is None:
        return False
    wood = _is_wood(img)
    seen = img[..., 3] > 128
    W, H = dims.canvas
    top = np.full((H, W), -1, np.int32)
    keys = []
    for part in order:
        for obj, (mat, z, (ox, oy)) in projected.get(part, {}).items():
            m = mat[SS // 2::SS, SS // 2::SS] > 0
            h, w = m.shape
            ys, xs = slice(max(oy, 0), min(oy + h, H)), slice(max(ox, 0), min(ox + w, W))
            sub = m[ys.start - oy:ys.stop - oy, xs.start - ox:xs.stop - ox]
            top[ys, xs][sub] = len(keys)
            keys.append((part, obj))
    changed = False
    specs = cfg["trace"]["parts"]
    unnamed = set(cfg.get("auto", {}).get("unnamed", []))
    for k, (part, obj) in enumerate(keys):
        # only objects no name rule could read, on fixed parts: a moving part sits elsewhere in the legacy picture
        if " z " in obj or obj not in unnamed or part.split("_", 2)[-1] in MOVING:
            continue
        vis = (top == k) & seen
        n = int(vis.sum())
        if n < LEGACY_MIN_PX:
            continue
        share = float(wood[vis].mean())
        spec = specs.setdefault(part, {})
        cur = spec.get("objects", {}).get(obj, spec.get("material", "metal"))
        new = None
        if cur != "wood" and share >= LEGACY_WOOD_SHARE:
            new = "wood"
        elif cur == "wood" and share <= LEGACY_METAL_SHARE:
            new = "metal"
        if not new and n >= LEGACY_AMBIGUOUS_PX and LEGACY_METAL_SHARE < share < LEGACY_WOOD_SHARE:
            review.append("%s/%s (%s, no name rule): %.0f%% of its %d visible px over legacy wood, too mixed to "
                          "call wood or metal" % (part, obj, cur, share * 100, n))
        if new:
            objs = spec.setdefault("objects", {})
            if new == spec.get("material", "metal"):
                objs.pop(obj, None)
            else:
                objs[obj] = new
            if spec.get("cylinder") is True:
                spec["cylinder"] = []
            elif obj in (spec.get("cylinder") or []):
                spec["cylinder"].remove(obj)
            if obj in spec.get("round_columns", []):
                spec["round_columns"].remove(obj)
            report.append("material %s/%s: %s -> %s (%.0f%% of its %d visible px over legacy wood)"
                          % (part, obj, cur, new, share * 100, n))
            changed = True
    return changed


def derive_paint(projected, cfg, dims, repo, report):
    """The legacy picture's two wood tones as one shade line across every wooden part (Docs §4 S6):
    per canvas column, the legacy border between the light and the dark wood is taken as a share of
    the legacy wood height there and put at the same share of the model's wood height, then smoothed
    and straightened. Each wooden object takes the ladder step nearest the legacy light tone above
    the line and the one nearest the dark tone below it."""
    from PIL import Image
    from wog_trace import SS
    leg = dims.raw.get("legacy", {})
    if not leg.get("png"):
        return {}
    k, tx, ty = dims.legacy_placement()
    W, H = dims.canvas
    src = np.asarray(Image.open(os.path.join(repo, leg["png"])).convert("RGBA")).astype(int)
    gx, gy = np.meshgrid(np.arange(W) + 0.5, np.arange(H) + 0.5)
    lx = np.clip(((gx - tx) / k).astype(int), 0, src.shape[1] - 1)
    ly = np.clip(((gy - ty) / k).astype(int), 0, src.shape[0] - 1)
    img = src[ly, lx]
    r, g, b, a = img[..., 0], img[..., 1], img[..., 2], img[..., 3]
    wood_leg = (a > 128) & (r > g) & (g > b) & (r - b > 30)
    if wood_leg.sum() < 100:
        return {}
    lum = 0.299 * r + 0.587 * g + 0.114 * b
    vals = lum[wood_leg]
    lo, hi = np.percentile(vals, 20), np.percentile(vals, 80)
    for _ in range(10):
        cut = (lo + hi) / 2
        lo, hi = vals[vals < cut].mean(), vals[vals >= cut].mean()
    light = wood_leg & (lum >= cut)
    mats = cfg["trace"]["materials"]
    wood_parts = {}
    union = np.zeros((H, W), bool)
    for part, objs in projected.items():
        spec = cfg["trace"]["parts"].get(part, {})
        for obj, (mat, z, (ox, oy)) in objs.items():
            if spec.get("objects", {}).get(obj, spec.get("material", "metal")) != "wood":
                continue
            m = mat[SS // 2::SS, SS // 2::SS] > 0
            h, w = m.shape
            union[oy:oy + h, ox:ox + w] |= m
            wood_parts.setdefault(part, []).append(obj)
    if not wood_parts:
        return {}
    def runs(col):
        idx = np.nonzero(col)[0]
        return 0 if not len(idx) else 1 + int((np.diff(idx) > 1).sum())

    line = []
    share = cfg.get("hand_paint", {}).get("share")
    for x in range(W):
        rows = np.nonzero(union[:, x])[0]
        if share is not None:
            # hand: the border at a fixed share of the model's wood height (legacy wood elsewhere)
            if len(rows) >= 3:
                line.append((x, rows.min() + share * (rows.max() - rows.min())))
            continue
        lrows = np.nonzero(wood_leg[:, x])[0]
        if len(rows) < 3 or len(lrows) < 3:
            continue
        lt, lb = lrows.min(), lrows.max()
        col = light[lt:lb + 1, x].astype(int)
        # border: the row that best splits light above from dark below
        above = np.concatenate([[0], np.cumsum(1 - col)])        # dark rows above the split
        below = np.concatenate([np.cumsum(col[::-1])[::-1], [0]])  # light rows below the split
        s = int(np.argmin(above + below))
        if s in (0, len(col)):
            continue                                              # no border in this column
        ratio = (rows.max() - rows.min()) / max(lb - lt, 1)
        if runs(union[:, x]) == 1 and runs(wood_leg[:, x]) == 1 and 0.6 <= ratio <= 1.6:
            # the same share of the wood height (the shapes differ a little)
            line.append((x, rows.min() + s / len(col) * (rows.max() - rows.min())))
        else:
            line.append((x, lt + s))                              # broken columns: where the legacy border is
    if not line:
        return {}
    xs = np.array([p[0] for p in line], float)
    ys = np.array([p[1] for p in line], float)
    hp = cfg.get("hand_paint", {})
    top = {}
    if hp.get("follow") == "top":
        # hand: the line keeps a slowly changing depth under the wood's top edge, so it bends with the top's
        # curve (comb, wrist) and takes no bend of its own from the legacy border or the grip below
        for x in range(W):
            rows = np.nonzero(union[:, x])[0]
            if len(rows):
                top[x] = rows.min()
        tx = np.array([top.get(int(x), np.nan) for x in xs])
        ok = ~np.isnan(tx)
        xs, ys, tx = xs[ok], ys[ok], tx[ok]
        # the depth under the top: one straight fit per wooden piece (gap > 40 px), so the line is the top's
        # own curve, softened, tilted at most a little along the piece
        tx = _smooth_line(xs, tx, hp.get("follow_sigma_px", PAINT_FOLLOW_SIGMA_PX))
        cuts = np.r_[0, np.nonzero(np.diff(xs) > 40)[0] + 1, len(xs)]
        for a, b in zip(cuts[:-1], cuts[1:]):
            c = np.polyfit(xs[a:b], ys[a:b] - tx[a:b], 1) if b - a > 1 else [0, ys[a] - tx[a]]
            ys[a:b] = tx[a:b] + np.polyval(c, xs[a:b])
    half = PAINT_SMOOTH_PX // 2
    med = np.array([np.median(ys[max(0, i - half):i + half + 1]) for i in range(len(ys))])
    keep = np.abs(ys - med) <= PAINT_OUTLIER_PX
    xs, ys = xs[keep], med[keep]
    # every column of the span (gaps bridged straight), then a gaussian: the median alone leaves the
    # legacy border's small steps (a slot, the receiver's edge), which read as a wavy line
    full = np.arange(xs[0], xs[-1] + 1)
    yf = np.interp(full, xs, ys)
    r = int(3 * PAINT_SIGMA_PX)
    kern = np.exp(-0.5 * (np.arange(-r, r + 1) / PAINT_SIGMA_PX) ** 2)
    pad = np.r_[np.full(r, yf[0]), yf, np.full(r, yf[-1])]
    yf = np.convolve(pad, kern / kern.sum(), mode="valid")
    xs, ys = full, yf
    pts = _rdp(np.c_[xs, ys], PAINT_EPS_PX)
    pts = [[round(x), round(y)] for x, y in pts]
    x0, x1 = pts[0][0] - 40, pts[-1][0] + 40
    if hp.get("extend"):
        # hand: the line runs on, level, to both ends of the wood, so a light band does not stop short
        # in the middle of a forend where the legacy border was lost
        cols = np.nonzero(union.any(axis=0))[0]
        x0, x1 = min(x0, int(cols.min()) - 2), max(x1, int(cols.max()) + 2)
    inside = [[x0, pts[0][1]]] + pts + [[x1, pts[-1][1]], [x1, 0], [x0, 0]]
    rgb = lambda h: np.array([int(h[i:i + 2], 16) for i in (1, 3, 5)])
    lad = np.array([0.299 * c[0] + 0.587 * c[1] + 0.114 * c[2] for c in map(rgb, mats["wood"])])
    step_light = int(np.argmin(np.abs(lad - hi)))
    step_dark = int(np.argmin(np.abs(lad - lo)))
    if step_light <= step_dark:
        step_light = min(step_dark + 1, len(lad) - 1)
    out = {}
    for part, objs in wood_parts.items():
        out[part] = {o: {"inside": inside, "levels": [step_light, step_dark]} for o in objs}
    report.append("paint: legacy wood tones (luminance %.0f light, %.0f dark) as steps %d / %d along a line of "
                  "%d points over %d columns, on %s" % (hi, lo, step_light, step_dark, len(pts), len(line),
                                                        ", ".join(sorted(o for v in wood_parts.values() for o in v))))
    return out


def cmd_derive(args):
    """Fill trace.slices, split, order, cut_behind, groove and flat_levels of a draft map from the
    projections, then write the map back (--out, default: the same file)."""
    from dimensions import Dimensions
    from wog_sheet import Model, to_canvas
    import wog_trace as wt
    with open(args.map, encoding="utf-8") as f:
        cfg = json.load(f)
    paths = family_paths(args.family)
    dims = Dimensions(args.dims or paths["dimensions"])
    model = Model(args.wog, cfg)
    place = wt_place = to_canvas(model, cfg, dims)
    tr = cfg["trace"]
    for k in ("slices", "split", "order", "draw_order", "cut_behind", "groove", "flat_levels"):
        tr.pop(k, None)
    report = []
    repo = os.path.dirname(os.path.dirname(HERE))
    # materials first, on whole objects: a wooden object is neither sliced nor stepped as metal
    part_tris, names = wt.part_triangles(model, cfg, place)
    projected = wt.project(part_tris, cfg, tr["materials"], names)
    early_review = []
    derive_materials(projected, wt.depth_order(part_tris, dims.canvas, []), cfg, dims, repo, report, early_review)
    slices, split = derive_slices(model, cfg, place, report)
    # hand slices (map "hand_slices": {object: [near wall z from, far wall z to]}) for walls the rule
    # misses, such as a receiver whose far wall has thin chamfered edges
    owner = {n: p for p, ns in cfg["map"].items() for n in ns}
    for name, (z_near, z_far) in cfg.get("hand_slices", {}).items():
        part = owner[name]
        inner = part + "_inner"
        slices[name] = {"step_cm": SLICE_STEP_CM, "keep": {part: [[z_near, 99]], inner: [[-99, z_far]]},
                        "top_level": LEVELS_DEFAULT - 2}
        split[inner] = {"from": part, "keep": "far"}
        report.append("slices %s (hand): near wall z >= %.2f, far wall z <= %.2f" % (name, z_near, z_far))
    # hand levels (map "hand_levels": {object: level}): a sliced object's nearest layer is capped at the
    # level (a barrel seen through a heat shield's holes, kept a step below the shield); others are flat
    for name, level in cfg.get("hand_levels", {}).items():
        if name in slices:
            slices[name]["top_level"] = level
            report.append("slices %s: top level %d (hand)" % (name, level))
    if slices:
        tr["slices"], tr["split"] = slices, split
        for inner, s in split.items():
            cfg["map"].setdefault(inner, [])
    part_tris, names = wt.part_triangles(model, cfg, place)
    materials = tr["materials"]
    projected = wt.project(part_tris, cfg, materials, names)
    roles = {p: p.split("_", 2)[2] if p.count("_") >= 2 else p for p in part_tris}
    for inner, s in split.items():
        roles[inner] = roles[s["from"]]
    vote = wt.depth_order(part_tris, dims.canvas, [])
    order, cuts, grooves, review = derive_pairs(projected, roles, dims.canvas, vote, report)
    # hand order (map "hand_order": [[below, above], ...]): a moving part that shows only through an
    # opening of a fixed part in front of it (a bolt behind a receiver wall's port) is drawn below it
    for below, above in cfg.get("hand_order", []):
        order = _apply_pins(order, [[below, above]])
        report.append("order: %s drawn over %s (hand)" % (above, below))
    if cfg.get("hand_order"):
        tr["order"] = cfg["hand_order"]
        # the review line of a pinned pair ("<below> (moving) drawn over <above>, which is nearer") is settled
        review[:] = [r for r in review if not any(r.startswith(b + " ") and (" over " + a) in r
                                                  for b, a in cfg["hand_order"])]
    tr["draw_order"] = order
    if cuts:
        tr["cut_behind"] = cuts
    if grooves:
        tr["groove"] = grooves
    wt.cut_behind(projected, cuts)
    wt.tone_depths(projected, cfg)
    ranges = wt.depth_ranges(projected, materials)
    repo = os.path.dirname(os.path.dirname(HERE))
    paint = derive_paint(projected, cfg, dims, repo, report)
    for part, objs in paint.items():
        tr["parts"].setdefault(part, {})["paint"] = objs
    # hand: an object kept off the legacy line, e.g. a ribbed slide handle in one tone with its grooves a
    # step darker (map "hand_paint": {"objects": {obj: {"levels": [in, out], "recess": {...}}}})
    for obj, over in cfg.get("hand_paint", {}).get("objects", {}).items():
        for part, spec in tr["parts"].items():
            if obj in spec.get("paint", {}):
                spec["paint"][obj] = dict(spec["paint"][obj], **over)
                report.append("paint: %s set by hand (%s)" % (obj, json.dumps(over)))
    flat = derive_flat_levels(projected, order, cfg, ranges, report, review)
    for name, level in cfg.get("hand_levels", {}).items():
        if name not in slices:
            flat[name] = level
            report.append("flat_levels %s = %d (hand)" % (name, level))
    if flat:
        tr["flat_levels"] = flat
    cfg.setdefault("auto", {})["derive"] = report
    review = early_review + review
    cfg["auto"]["derive_review"] = review
    out = args.out or args.map
    with open(out, "w", encoding="utf-8") as f:
        json.dump(cfg, f, indent=2, ensure_ascii=False)
        f.write("\n")
    for r in report:
        print(r)
    for r in review:
        print("review:", r)
    print("->", out)


# --- dims: dimensions.json from the model (Docs §4 S3) ---------------------------------------------
MARGIN_PX = 100


def _legacy_fit(png, model_mask, bore_canvas, k0, x0_canvas):
    """Legacy placement (anchor_legacy y at the bore) that best overlaps the model's side silhouette:
    the legacy picture is scaled so its drawn span matches the model length and slid up and down."""
    from PIL import Image
    im = np.asarray(Image.open(png).convert("RGBA"))
    alpha = im[..., 3] > 128
    ys, xs = np.nonzero(alpha)
    H, W = model_mask.shape
    best = None
    for k in k0 * np.array([0.98, 0.99, 1.0, 1.01, 1.02]):
        sm = Image.fromarray((alpha * 255).astype(np.uint8)).resize(
            (max(1, int(alpha.shape[1] * k)), max(1, int(alpha.shape[0] * k))), Image.NEAREST)
        a = np.asarray(sm) > 0
        ax = int(xs.min() * k)
        for dy in range(-H, H, 2):
            tx, ty = x0_canvas - ax, dy
            canvas = np.zeros((H, W), bool)
            y0, y1 = max(ty, 0), min(ty + a.shape[0], H)
            x0, x1 = max(tx, 0), min(tx + a.shape[1], W)
            if y1 <= y0 or x1 <= x0:
                continue
            canvas[y0:y1, x0:x1] = a[y0 - ty:y1 - ty, x0 - tx:x1 - tx]
            iou = (canvas & model_mask).sum() / max((canvas | model_mask).sum(), 1)
            if best is None or iou > best[0]:
                best = (iou, k, tx, ty)
    iou, k, tx, ty = best
    return {"k": k, "tx": tx, "ty": ty, "iou": iou, "span": [int(xs.min()), int(xs.max())]}


def cmd_dims(args):
    """dimensions.json for a family from its draft map and the model: canvas, datums (butt, chamber,
    muzzle, bore) measured on the model, the legacy picture's placement (kept from an existing
    dimensions.json, else fitted to the model silhouette) and the part list."""
    from dimensions import SCALE_PX_PER_CM
    from wog_sheet import Model
    with open(args.map, encoding="utf-8") as f:
        cfg = json.load(f)
    model = Model(args.wog, cfg)
    allv = np.vstack([v for _, v, _ in model.objects])
    rear, front = allv[:, 0].min(), allv[:, 0].max()
    low, high = allv[:, 1].min(), allv[:, 1].max()
    bv = model.verts_of(cfg["breech"]["part"])
    breech, muzzle = bv[:, 0].min(), bv[:, 0].max()
    near = bv[np.abs(bv[:, 0] - muzzle) <= 3]
    bore = (near[:, 1].min() + near[:, 1].max()) / 2
    s = SCALE_PX_PER_CM
    W = int(np.ceil(MARGIN_PX * 2 + (front - rear) * s))
    H = int(np.ceil(MARGIN_PX * 2 + (high - low) * s))
    bore_y = int(round(MARGIN_PX + (high - bore) * s))
    old = {}
    old_path = args.existing or family_paths(args.family)["dimensions"]
    if os.path.exists(old_path):
        with open(old_path, encoding="utf-8") as f:
            old = json.load(f)
    kept_canvas = False
    if old.get("canvas_px") and isinstance(old.get("datums", {}).get("BORE_Y"), (int, float)) \
            and old["datums"].get("BUTT_X") == MARGIN_PX:
        # the family's canvas and datums are part of its Defs: keep them while the model fits inside
        oW, oH = old["canvas_px"]
        oB = old["datums"]["BORE_Y"]
        top, bottom = oB - (high - bore) * s, oB + (bore - low) * s
        if 0 <= top and bottom <= oH and MARGIN_PX + (front - rear) * s <= oW:
            W, H, bore_y, kept_canvas = oW, oH, int(oB), True
    length = round(float(front - rear), 2)
    dims = {
        "family": args.family,
        "canvas_px": [W, H],
        "reference": old.get("reference") or {"overall_length": {"cm": length},
                                              "source": "WOG model %s (no published length given)" % cfg["model"]},
        "datums": {
            "BUTT_X": MARGIN_PX,
            "CHAMBER_X": {"from": "BUTT_X", "cm": round(float(breech - rear), 2), "source": "WOG model barrel rear end"},
            "MUZZLE_X": {"from": "BUTT_X", "cm": round(float(muzzle - rear), 2), "source": "WOG model barrel front end"},
            "BORE_Y": bore_y,
        },
        "assemblies": {"default": []},
    }
    if kept_canvas:
        # with the canvas: the barrel datums the Defs were made for; the model fills in missing ones
        # barrel datums not measured on the model (a legacy length) give way to the model's
        kept = {k: v for k, v in old["datums"].items()
                if k not in ("CHAMBER_X", "MUZZLE_X") or "WOG model" in str(v.get("source", "") if isinstance(v, dict) else "")}
        dims["datums"] = dict(dims["datums"], **kept)
    dims.update({
        "parts": {p: {"method": "W", "notes": "traced from the WOG model"} for p in cfg["map"]},
    })
    legacy = old.get("legacy")
    png = args.legacy_png or (legacy or {}).get("png")
    if legacy and not args.legacy_png:
        dims["legacy"] = legacy
        how = "kept from %s" % os.path.relpath(old_path)
    elif png:
        from PIL import Image, ImageDraw
        place = lambda f, u: (MARGIN_PX + (f - rear) * s, bore_y - (u - bore) * s)
        mask = Image.new("L", (W, H), 0)
        d = ImageDraw.Draw(mask)
        for _, v, f in model.objects:
            x, y = place(v[:, 0], v[:, 1])
            for tri in f[:: max(1, len(f) // 4000)]:
                d.polygon([(x[i], y[i]) for i in tri], fill=255)
        repo = os.path.dirname(os.path.dirname(HERE))
        from PIL import Image as _I
        al = np.asarray(_I.open(os.path.join(repo, png)).convert("RGBA"))[..., 3] > 128
        xs = np.nonzero(al.any(0))[0]
        k0 = (front - rear) * s / max(xs.max() - xs.min(), 1)
        fit = _legacy_fit(os.path.join(repo, png), np.asarray(mask) > 0, bore_y, k0, MARGIN_PX)
        k = fit["k"]
        dims["legacy"] = {"png": png, "span_px": fit["span"], "real": {"cm": round((fit["span"][1] - fit["span"][0]) * k / s, 2)},
                          "anchor_legacy": [fit["span"][0], round((bore_y - fit["ty"]) / k, 1)],
                          "anchor_canvas": "BUTT_X,BORE_Y",
                          "note": "placed by wog_auto.py dims: scaled to the model length, slid to the best silhouette "
                                  "overlap (IoU %.3f)" % fit["iou"]}
        how = "fitted (IoU %.3f)" % fit["iou"]
    else:
        how = "none"
    with open(args.out, "w", encoding="utf-8") as f:
        json.dump(dims, f, indent=2, ensure_ascii=False)
        f.write("\n")
    print("canvas %dx%d%s, model %.1f cm, chamber %.2f cm, muzzle %.2f cm from the butt, legacy %s -> %s" % (
        W, H, " (kept)" if kept_canvas else "", length, breech - rear, muzzle - rear, how, args.out))


def cmd_build(args):
    """Everything from the model into --work: init, dims, scaffold SVG, derive, trace, export, check."""
    import subprocess
    work = os.path.abspath(args.work)
    os.makedirs(work, exist_ok=True)
    fam = args.family
    mp = os.path.join(work, "wog_map.json")
    dp = os.path.join(work, "dimensions.json")
    svg = os.path.join(work, fam.lower() + ".svg")
    me = os.path.abspath(__file__)

    def run(cmd, py):
        print(">", " ".join(os.path.basename(c) if c.endswith(".py") else c for c in cmd[2:]))
        r = subprocess.run([py] + cmd[1:], capture_output=True, text=True, encoding="utf-8",
                           env=dict(os.environ, PYTHONUTF8="1"))
        out = (r.stdout + r.stderr).strip().splitlines()
        for line in out[-args.tail:]:
            print("   ", line)
        if r.returncode:
            sys.exit("failed: %s" % " ".join(cmd))

    up = [sys.executable, "-P"]
    if args.map:
        # a corrected map (hand review of init's draft): derive refills its derived keys, the rest is kept
        import shutil
        shutil.copyfile(args.map, mp)
        print("> map", args.map)
        if args.finish:
            with open(mp, encoding="utf-8") as f:
                cfg = json.load(f)
            cfg["trace"]["materials"] = dict(cfg["trace"]["materials"], **{
                k: v for k, v in materials_for(args.finish).items() if k in ("metal", "clip")})
            cfg["trace"]["finish"] = args.finish
            with open(mp, "w", encoding="utf-8") as f:
                json.dump(cfg, f, indent=2, ensure_ascii=False)
            print("> finish", args.finish)
    else:
        run(up + [me, "init", fam, "--wog", args.wog, "--model", args.model, "--out", mp, "--force",
                  "--finish", args.finish or "parkerized"], up[0])
    extra = ["--legacy-png", args.legacy_png] if args.legacy_png else []
    run(up + [me, "dims", fam, "--wog", args.wog, "--map", mp, "--out", dp] + extra, up[0])
    if os.path.exists(svg):
        os.remove(svg)
    run(up + [os.path.join(HERE, "svg_scaffold.py"), fam, "--svg", svg, "--dims", dp], args.inkscape_python)
    run(up + [me, "derive", fam, "--wog", args.wog, "--map", mp, "--dims", dp], up[0])
    run(up + [os.path.join(HERE, "wog_trace.py"), fam, "--wog", args.wog, "--force", "--map", mp, "--work", work], up[0])
    run(up + [os.path.join(HERE, "svg_extract.py"), fam, "--svg", svg, "--out", os.path.join(work, "tex"), "--dims", dp],
        args.inkscape_python)
    print("built into", work)


def cmd_state(args):
    """Trace the model in another state of its parts (map "states": {name: {"turns", "moves", "drop_pieces",
    "pieces", "map", "group"}}), such as a bolt turned open, on the family's canvas: builds a copy of the map with the state's
    turns and moves into --work and writes the traced SVG and its dimensions to the family's
    wog/<family>_<name>.svg, where the map's trace.graft takes the state's group from."""
    import argparse
    import shutil
    with open(args.map, encoding="utf-8") as f:
        cfg = json.load(f)
    st = cfg["states"][args.name]
    var = json.loads(json.dumps(cfg))
    var.pop("states", None)
    var["trace"].pop("graft", None)
    var["turns"] = var.get("turns", []) + st.get("turns", [])
    var["moves"] = dict(var.get("moves", {}), **st.get("moves", {}))
    gone = set()
    for g in st.get("drop_pieces", []):
        gone |= {p["name"] for p in var.get("pieces", {}).pop(g, [])}
    # a part made only of dropped pieces (a bolt handle back in its bolt) is gone in this state, and its pins with it
    empty = {part for part, objs in var["map"].items() if objs and set(objs) <= gone}
    var["map"] = {part: [o for o in objs if o not in gone] for part, objs in var["map"].items() if part not in empty}
    if var.get("hand_order"):
        var["hand_order"] = [pin for pin in var["hand_order"] if not empty & set(pin)]
    # pieces cut after the state's turns (the handle of a bolt standing up), and the parts they go to
    var["pieces"] = dict(var.get("pieces", {}), **st.get("pieces", {}))
    for part, objs in st.get("map", {}).items():
        var["map"][part] = var["map"].get(part, []) + objs
    os.makedirs(args.work, exist_ok=True)
    vmap = os.path.join(os.path.abspath(args.work), "state_map.json")
    with open(vmap, "w", encoding="utf-8") as f:
        json.dump(var, f, indent=2, ensure_ascii=False)
    paths = family_paths(args.family)
    keep = open(paths["dimensions"], encoding="utf-8").read()
    try:
        cmd_build(argparse.Namespace(family=args.family, wog=args.wog, model=args.model, work=args.work,
                                     legacy_png=None, map=vmap, finish=args.finish,
                                     inkscape_python=args.inkscape_python, tail=args.tail))
    finally:
        # build writes the family's dimensions.json; the state leaves the family as it was
        with open(paths["dimensions"], "w", encoding="utf-8") as f:
            f.write(keep)
    out = os.path.join(os.path.dirname(paths["dimensions"]), "wog", "%s_%s.svg" % (args.family.lower(), args.name))
    os.makedirs(os.path.dirname(out), exist_ok=True)
    shutil.copyfile(os.path.join(args.work, args.family.lower() + ".svg"), out)
    shutil.copyfile(os.path.join(args.work, "dimensions.json"), out[:-4] + "_dimensions.json")
    print("state %s -> %s (group %s)" % (args.name, out, st["group"]))


# --- anim-spec: a traced build into legacy_anim.py (Docs §4 S8) -----------------------------------
# W roles -> the legacy_anim motion that carries them
ANIM_MOTION = {"bolt": ("BoltCarrier", "ChargingHandle"), "op_rod": ("BoltCarrier", "ChargingHandle"),
               "slide": ("BoltCarrier",),
               "op_rod_spring": None, "charging_handle": ("ChargingHandle", "BoltCarrier"),
               "trigger": ("Trigger",), "lever": ("Lever",), "hammer": ("Hammer",),
               "magazine": ("magazine",), "magazine_rounds": ("magazine",), "follower": ("magazine",),
               "clip": ("magazine",), "clip_rounds": ("magazine",)}
HANDLE_NAMES = re.compile(r"handle|knob", re.I)


def cmd_anim_spec(args):
    """anim_spec.json for legacy_anim.py from a traced build: the shapes are the build's model objects; each
    moving part of the existing spec takes the objects whose W part carries that motion (a BoltHandle part the
    bolt's handle and knob objects); the rest are fixed, split into runs in the build's drawing order so the
    moving parts keep their place in it; the hand, port and pivot points are carried from the old canvas onto
    the new one (same butt, same scale, bore to bore). The traced SVG and dimensions are copied next to it."""
    import shutil
    import legacy_anim as la
    work = os.path.abspath(args.work)
    fam = args.family
    paths = family_paths(fam)
    old_path = args.spec or os.path.join(paths["dir"], "anim_spec.json")
    with open(old_path, encoding="utf-8") as f:
        old = json.load(f)
    with open(os.path.join(work, "dimensions.json"), encoding="utf-8") as f:
        wd = json.load(f)
    with open(paths["dimensions"], encoding="utf-8") as f:
        od = json.load(f)
    repo = os.path.dirname(os.path.dirname(HERE))
    svg_rel = os.path.relpath(os.path.join(paths["dir"], "wog", fam.lower() + "_traced.svg"), repo).replace("\\", "/")
    dims_rel = svg_rel.replace("_traced.svg", "_traced_dimensions.json")
    os.makedirs(os.path.join(repo, os.path.dirname(svg_rel)), exist_ok=True)
    shutil.copyfile(os.path.join(work, fam.lower() + ".svg"), os.path.join(repo, svg_rel))
    shutil.copyfile(os.path.join(work, "dimensions.json"), os.path.join(repo, dims_rel))

    review = []
    # old .kra points -> old canvas -> new canvas
    ospec = la.Spec.__new__(la.Spec)
    ospec.family, ospec.dir, ospec.raw = fam, paths["dir"], old
    ospec.k = old["length_cm"] * la.PX_PER_CM / (old["span_kra"][1] - old["span_kra"][0])
    obore = od["datums"]["BORE_Y"]
    wb = wd["datums"]["BORE_Y"]

    def carry(p):
        x, y = ospec.kra_to_canvas(p, obore)
        return [round(x, 1), round(y - obore + wb, 1)]

    new = {k: v for k, v in old.items() if k not in (
        "kra", "tilt_deg", "drop", "edit_shapes", "cut_shapes", "barrel_level", "body_backing_kra", "order",
        "span_kra", "bore_kra_y", "points_kra", "allowGaps", "allowGaps_note", "length_cm", "length_source", "parts")}
    muzzle_cm = wd["datums"]["MUZZLE_X"]["cm"]
    new["wog"] = {"svg": svg_rel, "dims": dims_rel, "model": args.model or "",
                  "note": "drawing traced from the World of Guns model (wog_auto.py build, then anim-spec)"}
    new["length_cm"] = muzzle_cm
    new["length_source"] = "WOG model, butt to muzzle"
    new["span_kra"] = [wd["datums"]["BUTT_X"], round(wd["datums"]["BUTT_X"] + muzzle_cm * la.PX_PER_CM, 1)]
    new["bore_kra_y"] = wb
    new["points_kra"] = {k: carry(v) for k, v in old["points_kra"].items()}

    # shapes and their anim part
    new["wog"]["svg"] = svg_rel
    spec = la.Spec.__new__(la.Spec)
    spec.raw = new
    shapes = la.source_shapes(spec)
    by_motion = {}
    for name, p in old["parts"].items():
        key = "magazine" if name == "magazine" else p.get("motion")
        if key:
            by_motion.setdefault(key, name)
    fixed_mag = old["parts"].get("magazine", {}).get("fixed")
    owner = []
    template = {}   # new part -> the old part it copies (a moving part's far-wall "_inner" group moves with it)
    for layer, _, el, _ in shapes:
        role = layer.split("_", 2)[-1]
        obj = el.get("{http://www.inkscape.org/namespaces/inkscape}label") or ""
        target = None
        base = role[:-len("_inner")] if role.endswith("_inner") else role
        if role == "bolt_lifted":
            # the bolt traced turned open (wog_auto.py state): drawn in place of the closed bolt once lifted
            target = role
        elif base != role and old["parts"].get(base, {}).get("motion"):
            target = role
            template[role] = base
        elif role in old["parts"] and (old["parts"][role].get("motion") or role == "magazine") and not (
                role in ("bolt", "op_rod", "charging_handle") and HANDLE_NAMES.search(obj) and "BoltHandle" in by_motion):
            # a group named after a moving part of the old spec (a pump gun's forend beside its bolt) goes to it
            target = role
        elif role in ("bolt", "op_rod", "charging_handle") and HANDLE_NAMES.search(obj) and "BoltHandle" in by_motion:
            target = by_motion["BoltHandle"]
        else:
            for m in ANIM_MOTION.get(role) or ():
                if m in by_motion and not (m == "magazine" and fixed_mag and role != "magazine"):
                    target = by_motion[m]
                    break
        owner.append(target)
    # runs in drawing order; a moving part split into several runs keeps its biggest one
    runs = []
    for n, o in enumerate(owner):
        if runs and runs[-1][0] == o:
            runs[-1][1].append(n)
        else:
            runs.append([o, [n]])
    keep = {}
    for i, (o, ns) in enumerate(runs):
        if o is not None and (o not in keep or len(ns) > len(runs[keep[o]][1])):
            keep[o] = i
    # a moving part (not the magazine) whose groups lie at two depths, such as a bolt behind the receiver's
    # right wall and an operating slide in front of it, becomes one part per run, all with the same motion
    for i, (o, ns) in enumerate(runs):
        if o is not None and o != "magazine" and keep[o] != i and old["parts"].get(template.get(o, o), {}).get("motion"):
            k = 2
            while "%s_%d" % (o, k) in keep:
                k += 1
            name = "%s_%d" % (o, k)
            template[name] = template.get(o, o)
            runs[i][0] = name
            keep[name] = i
            review.append("%s: %d shape(s) drawn at another depth in the traced order: part %s with the same motion"
                          % (o, len(ns), name))
    order, parts, fixed_runs = [], {}, []
    pending = []
    for i, (o, ns) in enumerate(runs):
        if o is None:
            pending += ns
            continue
        if keep[o] != i:
            review.append("%s: %d shape(s) drawn apart from the rest of it in the traced order, moved to its main run"
                          % (o, len(ns)))
            continue
        if pending:
            fixed_runs.append(pending)
            order.append(None)
            pending = []
        order.append(o)
    if pending:
        fixed_runs.append(pending)
        order.append(None)
    for o, i in keep.items():
        base = {"lifted": True} if o == "bolt_lifted" else old["parts"][template.get(o, o)]
        parts[o] = dict(base, shapes=sorted(n for j, (oo, ns) in enumerate(runs) if oo == o for n in ns))
        if parts[o].get("pivot_kra"):
            parts[o]["pivot_kra"] = carry(parts[o]["pivot_kra"])
        parts[o].pop("draw_kra", None)
    if "bolt_lifted" in parts:
        # the lifted image shows the handle up: the closed handle no longer swings in the picture's plane, it
        # rides back with the bolt until the lifted image takes over
        for name, p in parts.items():
            if p.get("motion") == "BoltHandle":
                p["motion"] = "BoltCarrier"
                p.pop("swing", None)
                p.pop("pivot_kra", None)
                review.append("%s: rides with the carrier; the traced bolt_lifted image shows the handle turned up" % name)
    for name, p in old["parts"].items():
        if name not in parts and p.get("motion") or name == "magazine" and name not in parts:
            review.append("%s (%s): no traced object carries it; drawn nowhere" % (name, p.get("motion", "magazine")))
    # the biggest fixed run is the body (every shape not listed); the others are fixed groups
    big = max(range(len(fixed_runs)), key=lambda i: len(fixed_runs[i])) if fixed_runs else None
    names = []
    k = 0
    for o in order:
        if o is None:
            if k == big:
                names.append("body")
            else:
                nm = "fixed_%d" % (sum(1 for x in names if x.startswith("fixed_")) + 1)
                parts[nm] = {"shapes": fixed_runs[k]}
                names.append(nm)
            k += 1
        else:
            names.append(o)
    new["parts"] = {n: parts[n] for n in names if n in parts}
    # points the model gives exactly: the muzzle on the bore, the bolt handle's ball (its lowest end)
    if "muzzle" in new["points_kra"]:
        new["points_kra"]["muzzle"] = [new["span_kra"][1], wb]
    handle = next((n for n, p in new["parts"].items() if p.get("motion") == "BoltHandle"), None)
    if handle:
        pts = []
        for n in new["parts"][handle]["shapes"]:
            el = shapes[n][2]
            for e in el.iter():
                if e.tag.endswith("path"):
                    d = la.ARC_PARAMS.sub(" ", e.get("d", ""))
                    v = [float(x) for x in re.findall(r"[-+]?\d*\.?\d+", d)]
                    pts += list(zip(v[0::2], v[1::2]))
        if pts:
            P = np.array(pts)
            low = P[P[:, 1] >= P[:, 1].max() - 10]
            ball = [round(float(low[:, 0].mean()), 1), round(float(P[:, 1].max() - 5), 1)]
            for k in ("handle", "action_hand"):
                if k in new["points_kra"]:
                    new["points_kra"][k] = ball
            # the handle turns about the bolt's axis: the bore line at the handle's root
            new["parts"][handle]["pivot_kra"] = [ball[0], wb]
    if "bolt_lifted" in new["parts"] and "action_hand" in new["points_kra"]:
        # the bolt turned open stands its knob straight up: the highest point of the lifted image, where the hand
        # holds it while the bolt is drawn back
        pts = []
        for n in new["parts"]["bolt_lifted"]["shapes"]:
            for e in shapes[n][2].iter():
                if e.tag.endswith("path"):
                    v = [float(x) for x in re.findall(r"[-+]?\d*\.?\d+", la.ARC_PARAMS.sub(" ", e.get("d", "")))]
                    pts += list(zip(v[0::2], v[1::2]))
        if pts:
            P = np.array(pts)
            top = P[P[:, 1] <= P[:, 1].min() + 10]
            new["points_kra"]["action_hand_lifted"] = [round(float(top[:, 0].mean()), 1), round(float(P[:, 1].min() + 5), 1)]
    trig = next((n for n, p in new["parts"].items() if p.get("motion") == "Trigger"), None)
    if trig:
        boxes = [la.svg_box(shapes[n][2]) for n in new["parts"][trig]["shapes"]]
        boxes = [b for b in boxes if b]
        if boxes:
            x0, y0 = min(b[0] for b in boxes), min(b[1] for b in boxes)
            x1 = max(b[2] for b in boxes)
            # a trigger turns on its pin near the top of the blade
            new["parts"][trig]["pivot_kra"] = [round((x0 + x1) / 2, 1), round(y0 + 0.15 * (x1 - x0) + 2, 1)]
            review.append("muzzle, %s points and the handle and trigger pivots taken from the traced drawing; the others carried from the old "
                          "drawing: check them on the brief" % "/".join(k for k in ("handle", "action_hand")
                                                                         if k in new["points_kra"]))
    # pivots the map names on the model: {part: object}, the object's centre (a hammer on its pin)
    mp = os.path.join(work, "wog_map.json")
    cfg = json.load(open(mp, encoding="utf-8")) if os.path.exists(mp) else {}
    if cfg.get("pivots"):
        if not args.wog:
            raise SystemExit("the map names pivots: pass --wog")
        from dimensions import Dimensions
        from wog_sheet import Model, to_canvas
        model = Model(args.wog, cfg)
        place = to_canvas(model, cfg, Dimensions(os.path.join(work, "dimensions.json")))
        for part, obj in cfg["pivots"].items():
            if part not in new["parts"]:
                review.append("pivot for %s: no such part" % part)
                continue
            v = model.verts_of(obj)
            x, y = place((v[:, 0].min() + v[:, 0].max()) / 2, (v[:, 1].min() + v[:, 1].max()) / 2)
            new["parts"][part]["pivot_kra"] = [round(float(x), 1), round(float(y), 1)]
            review.append("%s pivot at the centre of the model's %s" % (part, obj))
    new["order"] = names
    # anti-aliased hairlines where separately exported groups meet: every pair of groups
    new["allowGaps"] = [["g_%s_%s" % (fam.lower(), a), "g_%s_%s" % (fam.lower(), b)]
                        for i, a in enumerate(names) for b in names[i + 1:]]
    new["allowGaps_note"] = "traced parts meet edge to edge; the fixed runs are split only to keep the drawing order"
    new["auto"] = {"tool": "wog_auto.py anim-spec", "review": review,
                   "shapes": {str(n): "%s/%s" % (l, e.get("{http://www.inkscape.org/namespaces/inkscape}label"))
                              for n, (l, _, e, _) in enumerate(shapes)}}
    out = args.out or old_path
    with open(out, "w", encoding="utf-8") as f:
        json.dump(new, f, indent=2, ensure_ascii=False)
        f.write("\n")
    print("order:", " < ".join(names))
    for o in keep:
        print("%s: %d shapes" % (o, len(new["parts"][o]["shapes"])))
    for r in review:
        print("review:", r)
    print("->", out)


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
    b, size_b = _placed(args.b)
    rows = []
    worst = []
    same_canvas = size == size_b
    if not same_canvas:
        print("different canvases (%dx%d, %dx%d): no per-part numbers" % (size + size_b))
    for part in sorted(set(a) | set(b)) if same_canvas else []:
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
    if args.compose:
        tiles = []
        for placed, dims_path, (w, h) in ((a, args.dims_a, size), (b, args.dims_b, size_b)):
            with open(dims_path, encoding="utf-8") as f:
                order = json.load(f)["assemblies"]["default"]
            img = Image.new("RGBA", (w, h), (158, 163, 153, 255))
            for part in order:
                if part in placed:
                    img.alpha_composite(Image.fromarray(placed[part]))
            tiles.append(img.convert("RGB"))
        sheet = Image.new("RGB", (max(t.width for t in tiles), tiles[0].height + tiles[1].height + 8), (0, 0, 0))
        sheet.paste(tiles[0], (0, 0))
        sheet.paste(tiles[1], (0, tiles[0].height + 8))
        sheet.save(args.compose)
        print("assembled A over B ->", args.compose)
    if args.sheet and same_canvas:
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
    a.add_argument("--finish", choices=sorted(metal_tone.FINISHES), default="parkerized",
                   help="steel finish: blued for pre-war blued guns, parkerized (default) for phosphate or anodized")
    a.set_defaults(fn=cmd_init)
    c = sub.add_parser("compare")
    c.add_argument("family")
    c.add_argument("--wog", required=True)
    c.add_argument("--draft", required=True)
    c.add_argument("--hand")
    c.set_defaults(fn=cmd_compare)
    d = sub.add_parser("derive")
    d.add_argument("family")
    d.add_argument("--wog", required=True)
    d.add_argument("--map", required=True, help="the draft wog_map.json to complete")
    d.add_argument("--dims", help="dimensions.json (default: the family's own)")
    d.add_argument("--out")
    d.set_defaults(fn=cmd_derive)
    m = sub.add_parser("dims")
    m.add_argument("family")
    m.add_argument("--wog", required=True)
    m.add_argument("--map", required=True)
    m.add_argument("--out", required=True)
    m.add_argument("--legacy-png", help="legacy picture (repo path) to fit when there is no dimensions.json to keep")
    m.add_argument("--existing", help="dimensions.json whose legacy placement and reference are kept")
    m.set_defaults(fn=cmd_dims)
    bd = sub.add_parser("build")
    bd.add_argument("family")
    bd.add_argument("--wog", required=True)
    bd.add_argument("--model", required=True)
    bd.add_argument("--work", required=True)
    bd.add_argument("--legacy-png")
    bd.add_argument("--map", help="start from this corrected wog_map.json instead of init's draft")
    bd.add_argument("--finish", choices=sorted(metal_tone.FINISHES),
                    help="steel finish (init's default parkerized; with --map, replaces the map's steel ladders)")
    bd.add_argument("--inkscape-python", default="python", help="interpreter that can run Inkscape exports")
    bd.add_argument("--tail", type=int, default=6)
    bd.set_defaults(fn=cmd_build)
    stp = sub.add_parser("state")
    stp.add_argument("family")
    stp.add_argument("name")
    stp.add_argument("--wog", required=True)
    stp.add_argument("--model", required=True)
    stp.add_argument("--work", required=True)
    stp.add_argument("--map", required=True)
    stp.add_argument("--finish", choices=sorted(metal_tone.FINISHES))
    stp.add_argument("--inkscape-python", default="python")
    stp.add_argument("--tail", type=int, default=3)
    stp.set_defaults(fn=cmd_state)
    an = sub.add_parser("anim-spec")
    an.add_argument("family")
    an.add_argument("--work", required=True, help="a wog_auto.py build folder")
    an.add_argument("--model", help="WOG model name, recorded")
    an.add_argument("--wog", help="the extracted model folder (needed when the map names pivots)")
    an.add_argument("--spec", help="the existing anim_spec.json (default the family's)")
    an.add_argument("--out", help="write here instead of over the existing anim_spec.json")
    an.set_defaults(fn=cmd_anim_spec)
    c = sub.add_parser("compare-art")
    c.add_argument("a", help="exported texture folder with manifest.json")
    c.add_argument("b")
    c.add_argument("--iou", type=float, default=0.98)
    c.add_argument("--colour", type=float, default=0.9)
    c.add_argument("--sheet")
    c.add_argument("--worst", type=int, default=8)
    c.add_argument("--compose", help="write both sets assembled, A above B (needs --dims-a and --dims-b)")
    c.add_argument("--dims-a")
    c.add_argument("--dims-b")
    c.set_defaults(fn=cmd_compare_art)
    args = ap.parse_args()
    args.fn(args)


if __name__ == "__main__":
    main()
