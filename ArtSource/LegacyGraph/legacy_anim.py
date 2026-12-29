"""Bring a non-moddable legacy gun onto the graph system for its animation only.

Docs/ModularWeapon_LegacyConversion_ShapeIntent.md Step 5: the legacy Krita shapes are kept as drawn and
scaled onto the graph canvas; the shapes of the moving parts (trigger, bolt or slide, magazine) get layers
of their own and everything else becomes one body texture. The gun becomes one body part plus the
magazine, not moddable, with reload animations made from a template.

Per gun, ArtSource/<Family>Vector/anim_spec.json says which shapes move and gives the points and numbers
(see ``Spec``). Shape numbers are kra_shapes.py's; shape_zoom.py draws them large enough to read.

Usage:
    python -I ArtSource/LegacyGraph/legacy_anim.py art <Family>    # dimensions, SVG, textures, check_art
    python -I ArtSource/LegacyGraph/legacy_anim.py defs <Family>   # Defs, icon, animations, translations,
                                                                   # and the legacy Def and patches removed
    python -I ArtSource/LegacyGraph/legacy_anim.py brief <Family>  # Docs/LegacyGunAnimation/<Family>.md and .png:
                                                                   # where each object is, for drawing new clips
                                                                   # (Docs/LegacyGunAnimation_AIGuide.md)
"""
import copy
import json
import os
import re
import sys
import xml.etree.ElementTree as ET
from xml.sax.saxutils import escape, unescape

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, HERE)

from graph_defs_common import L, P, S, write_parts_xml  # noqa: E402
from kra_shapes import analyse, load_shapes  # noqa: E402
from svg_extract import INK_NS, SODI_NS, XLINK_NS, family_paths, q  # noqa: E402

PX_PER_CM = 24.04592
ROUND_PX_PER_MM = 2.15   # the round art of Ammo556, Ammo3006, Ammo12ga and AmmoLegacy
MANUAL_ACTIONS = ("bolt", "lever", "pump", "breech", "muzzle")
BUTT_X = 100
MARGIN = 48
KRA_DIR = os.path.join(REPO, "..", ".texture")
KOREAN = os.path.join(REPO, "Languages", "Korean (한국어)", "DefInjected")
GRAPH_NS = "Helodrace.ModernWar.ModularGraph."
REFERENCE_ENERGY_J = 1767.0   # 5.56 mm M855 from a 20-inch barrel: GraphCartridge.energy 1
CASES = {   # shell picture and case length (cm) per gunfire cartridge
    "HDG_Cartridge_3006_M2Ball": ("HD_Shell_3006", 6.34),
    "HDG_Cartridge_3006_M1Ball": ("HD_Shell_3006", 6.34),
    "HDG_Cartridge_762x51_M80": ("HD_Shell_76251", 5.1),
    "HDG_Cartridge_9x19_M882": ("HD_Shell_919", 1.92),
    "HDG_Cartridge_45ACP_M1911": ("HD_Shell_45ACP", 2.29),
}
# Frame handling points per kind of gun (the factory build is the baseline, so these set no stat by
# themselves; they keep the stat converter in the range it was tuned for).
FRAME_STATS = {
    "smg": dict(recoilImpulse=2.5, muzzleRise=3.0, aimSpeed=64, aimStability=56, mechanicalPrecision=38,
                momentOfInertia=0.03, identificationDistanceMeters=115, receiverLengthMeters=0.29, naturalSupport=0.14),
    "carbine": dict(recoilImpulse=3.2, muzzleRise=3.0, aimSpeed=60, aimStability=60, mechanicalPrecision=50,
                    momentOfInertia=0.035, identificationDistanceMeters=200, receiverLengthMeters=0.2, naturalSupport=0.15),
    "rifle": dict(recoilImpulse=5.5, muzzleRise=4.8, aimSpeed=55, aimStability=65, mechanicalPrecision=72,
                  momentOfInertia=0.06, identificationDistanceMeters=300, receiverLengthMeters=0.21, naturalSupport=0.15),
    "lmg": dict(recoilImpulse=6.0, muzzleRise=4.0, aimSpeed=40, aimStability=70, mechanicalPrecision=60,
                momentOfInertia=0.12, identificationDistanceMeters=300, receiverLengthMeters=0.3, naturalSupport=0.2),
    "shotgun": dict(recoilImpulse=6.5, muzzleRise=5.0, aimSpeed=58, aimStability=55, mechanicalPrecision=30,
                    momentOfInertia=0.05, identificationDistanceMeters=120, receiverLengthMeters=0.22, naturalSupport=0.15),
    "pistol": dict(recoilImpulse=2.0, muzzleRise=3.5, aimSpeed=75, aimStability=40, mechanicalPrecision=35,
                   momentOfInertia=0.01, identificationDistanceMeters=80, receiverLengthMeters=0.12, naturalSupport=0.05),
}


# ---------------------------------------------------------------- spec

class Spec:
    """anim_spec.json of one gun.

    family, weapon (legacy ThingDef), kra (file in ../.texture), legacy_png, def_file (where the legacy
    ThingDef is), out_dir (Defs folder for the new files), kind (FRAME_STATS key), length_cm (real overall
    length), span_kra [butt x, muzzle x], bore_kra_y, drop {shape: reason};
    parts {name: {shapes, z: below|above, motion, pivot_kra, swing}} with "magazine" (``fixed``: built in, loaded
    through the gun) and one BoltCarrier part (a lever gun may have none);
    gunfire (the removed ProceduralGunfire patch values: cartridge, barrelInches, roundsPerMinute,
    casingMoteDef, muzzleDevice); travel_cm (bolt or slide run), points_kra {muzzle, ejection_port, magwell, firing_hand, support_hand,
    handle}, action gas|blowback|bolt|lever|pump|breech|muzzle (the manual ones add points ``action_hand``, where the
    right hand works the action, and ``load``, where rounds go in, and ``open_to_load``; ``stripper`` loads the
    magazine with one clip push; breech and muzzle are single shots loaded after every shot, with no Cycle clip),
    burst (0 automatic, 1 semi), auto_shots, capacity, magazine_kg, magazine_out (up when the magazine leaves upward);
    rounds [{projectile, tex}] (the loose round of each kind drawn in the hand while loading, art tip up at
    ``ROUND_PX_PER_MM``; the first stands in for any other);
    text {body_label, body_desc, mag_label, mag_desc, ko_body_label, ko_body_desc, ko_mag_label, ko_mag_desc}.
    A part with ``rides`` (another part's name) takes that part's motion, pivot and swing: a lever gun's trigger and
    breech parts turn out of the receiver with the lever. ``barrel_level`` {shapes, pivot_kra, deg, points} turns
    shapes drawn off the bore (a barrel set at its own angle in the legacy drawing) clockwise on screen by ``deg``
    about ``pivot_kra`` before the whole drawing is levelled, and the named points with them.
    Written by merge_fixed.py for a gun whose parts are never exchanged: ``shape_order`` (drawing order of the shapes,
    where merged groups need another than their numbers; ``[n]`` is a copy of shape n in ``body``, cut to
    ``front_boxes``), ``body_draw_kra`` (``draw_kra`` of the body) and ``layers`` {part: draw order in the game}.
    ``cuts`` [{shapes, boxes}]: of these shapes only what lies in the boxes (canvas px) is drawn: a bolt that shows
    above the receiver's rail and in its slot can then lie over the receiver, joined with what lies over it anyway.
    A built-in magazine with ``picture`` "body" has no picture of its own: its Def carries the body's (``box_shapes``: its
    shapes, for its size only).
    """

    def __init__(self, family):
        self.family = family
        self.dir = os.path.join(REPO, "ArtSource", family + "Vector")
        with open(os.path.join(self.dir, "anim_spec.json"), encoding="utf-8") as f:
            self.raw = json.load(f)
        r = self.raw
        self.k = r["length_cm"] * PX_PER_CM / (r["span_kra"][1] - r["span_kra"][0])
        self.fam = family.lower()
        for p in r["parts"].values():
            if p.get("rides"):
                host = r["parts"][p["rides"]]
                p.update({k: host[k] for k in ("motion", "pivot_kra", "swing") if k in host})

    def level(self):
        """``barrel_level``: the shapes it turns, and the turn in .kra px (identity when there is none)."""
        b = self.raw.get("barrel_level")
        if not b:
            return set(), np.eye(3)
        t = np.radians(b["deg"])
        (px, py), c, s = b["pivot_kra"], np.cos(t), np.sin(t)
        return set(b["shapes"]), np.array([[c, -s, px - c * px + s * py], [s, c, py - s * px - c * py], [0, 0, 1]])

    def __getitem__(self, key):
        return self.raw[key]

    def get(self, key, default=None):
        return self.raw.get(key, default)

    def straighten(self):
        """Rotation that levels a drawing made at an angle (``tilt_deg``: the bore's slope, clockwise on
        screen), about the .kra canvas centre. span_kra and bore_kra_y are read on the levelled drawing;
        every other .kra point is given as drawn."""
        t = np.radians(self.raw.get("tilt_deg", 0.0))
        if not t:
            return np.eye(3)
        with open(os.path.join(self.dir, "kra_extract", "shapes.json"), encoding="utf-8") as f:
            cx, cy = json.load(f)["canvas_px"]
        cx, cy = cx / 2, cy / 2
        c, s = np.cos(-t), np.sin(-t)
        return np.array([[c, -s, cx - c * cx + s * cy], [s, c, cy - s * cx - c * cy], [0, 0, 1]])

    def matrix(self, bore_y):
        k, (x0, _), by = self.k, self.raw["span_kra"], self.raw["bore_kra_y"]
        return np.array([[k, 0, BUTT_X - x0 * k], [0, k, bore_y - by * k], [0, 0, 1]]) @ self.straighten()

    def kra_to_canvas(self, p, bore_y):
        v = self.matrix(bore_y) @ [p[0], p[1], 1]
        return (round(float(v[0]), 1), round(float(v[1]), 1))

    def pt(self, name, bore_y):
        p = self.raw["points_kra"][name]
        if name in self.raw.get("barrel_level", {}).get("points", []):
            p = (self.level()[1] @ [p[0], p[1], 1])[:2]
        return self.kra_to_canvas(p, bore_y)

    def key(self, part):
        return "g_%s_%s" % (self.fam, part)

    def bolt_part(self):
        # the part named "bolt" when several ride the carrier (a pump gun's slide handle, its far wall)
        riders = [n for n, p in self.raw["parts"].items() if p.get("motion") in ("BoltCarrier", "ChargingHandle")]
        return "bolt" if "bolt" in riders else next(iter(riders), None)

    @property
    def manual(self):
        """Worked by hand after each shot (no gas or blowback)."""
        return self.raw["action"] in MANUAL_ACTIONS

    @property
    def cycles(self):
        """Works its action by hand between shots (a Cycle clip): a manual repeater, not a single shot."""
        return self.raw["action"] in ("bolt", "lever", "pump")

    def order(self):
        """Drawing order, bottom first: ``order`` when given (part names and "body", for drawings whose moving
        shapes sit between fixed ones; a fixed group is a part without motion), else the parts below the body,
        the body, the parts above it."""
        if self.raw.get("order"):
            return list(self.raw["order"])
        return ([n for n, p in self.raw["parts"].items() if p.get("z") == "below"] + ["body"]
                + [n for n, p in self.raw["parts"].items() if p.get("z") != "below"])

    def motion_parts(self, motion):
        return [n for n, p in self.raw["parts"].items() if p.get("motion") == motion]

    def lifted_parts(self):
        """Parts drawn only with the bolt turned open (``lifted``: the bolt traced in that state)."""
        return [n for n, p in self.raw["parts"].items() if p.get("lifted")]


def layout(spec, shapes):
    """Bore line and canvas size from the drawn extent."""
    k = spec.k
    by = spec["bore_kra_y"]
    drop = {int(n) for n in spec.get("drop", {})} - {n[0] for n in spec.get("shape_order", []) if isinstance(n, list)}
    bbox = {n: b for n, b in shape_boxes(spec).items() if n not in drop}
    top = min(b[1] for b in bbox.values())
    bottom = max(b[3] for b in bbox.values())
    # ``bore_y``: the line held where it was, for a gun whose clips and points are already made on that canvas
    bore_y = spec.get("bore_y") or round(MARGIN + (by - top) * k)
    right = max(b[2] for b in bbox.values()) - spec["span_kra"][0]   # a muzzle brake may stand past the published length
    w = round(BUTT_X + max(spec["length_cm"] * PX_PER_CM + 100, right * k + MARGIN))
    h = round(bore_y + (bottom - by) * k + MARGIN)
    return bore_y, (w, h)


def source_shapes(spec):
    """The drawing's shapes as [(layer, opacity, element, matrix to drawing px)] in shape-number order.

    From the .kra file, or with ``wog`` {"svg"} from a drawing traced from the World of Guns model
    (wog_trace.py): each model object's sub-group of a part group is one shape, numbered bottom first in
    document order, its layer the part group's id. Its "drawing px" are that SVG's canvas px, so span_kra and
    bore_kra_y are its BUTT_X to MUZZLE_X and BORE_Y and every *_kra point is a canvas point of it."""
    if spec.get("wog"):
        root = ET.parse(os.path.join(REPO, spec["wog"]["svg"])).getroot()
        out = []
        for g in root.iter(q("g")):
            gid = g.get("{%s}label" % INK_NS) or ""
            if not gid.startswith("g_") or g.get("{%s}groupmode" % INK_NS) == "layer":
                continue
            for sub in g.findall(q("g")):
                out.append((gid, 1.0, sub, np.eye(3)))
        return out
    return load_shapes(os.path.join(KRA_DIR, spec["kra"]))[1]


ARC_PARAMS = re.compile(r"A\s*[-\d.eE]+[ ,]+[-\d.eE]+\s+[-\d.eE]+\s+[01][ ,]*[01][ ,]*")


def _wog_legacy(spec):
    """The legacy picture's placement of a traced drawing's build (``wog`` {"dims"}): relative to BUTT_X and BORE_Y,
    so it holds on this canvas too."""
    w = spec.get("wog") or {}
    if not w.get("dims"):
        return None
    with open(os.path.join(REPO, w["dims"]), encoding="utf-8") as f:
        return json.load(f).get("legacy")


def svg_box(el):
    """[x0, y0, x1, y1] of the paths and circles under an element (path points and arc ends, no transforms)."""
    xs, ys = [], []
    for e in el.iter():
        tag = e.tag.split("}")[-1]
        if tag == "path":
            d = ARC_PARAMS.sub(" ", e.get("d", ""))
            nums = [float(v) for v in re.findall(r"[-+]?\d*\.?\d+(?:[eE][-+]?\d+)?", d)]
            xs += nums[0::2]
            ys += nums[1::2]
        elif tag == "circle":
            cx, cy, r = (float(e.get(k, 0)) for k in ("cx", "cy", "r"))
            xs += [cx - r, cx + r]
            ys += [cy - r, cy + r]
    return [min(xs), min(ys), max(xs), max(ys)] if xs else None


def shape_names(spec):
    """{shape number: "part/object"} of a traced drawing (``wog``), for the spec and the brief."""
    return {n: "%s/%s" % (layer, el.get("{%s}label" % INK_NS)) for n, (layer, _, el, _) in enumerate(source_shapes(spec))}


def shape_boxes(spec):
    """Each shape's box on the levelled drawing (its .kra box corners turned by ``Spec.straighten``)."""
    if spec.get("wog"):
        return {n: b for n, (_, _, el, _) in enumerate(source_shapes(spec)) for b in [svg_box(el)] if b}
    with open(os.path.join(spec.dir, "kra_extract", "shapes.json"), encoding="utf-8") as f:
        data = json.load(f)
    r = spec.straighten()
    out = {}
    for sh in data["shapes"]:
        x0, y0, x1, y1 = sh["bbox"]
        c = np.array([r @ [x, y, 1] for x, y in ((x0, y0), (x1, y0), (x0, y1), (x1, y1))])
        out[sh["n"]] = [c[:, 0].min(), c[:, 1].min(), c[:, 0].max(), c[:, 1].max()]
    return out


# ---------------------------------------------------------------- art

def matrix_attr(m):
    return "matrix(%.6f %.6f %.6f %.6f %.4f %.4f)" % (m[0, 0], m[1, 0], m[0, 1], m[1, 1], m[0, 2], m[1, 2])


def copy_shape(el, m, opacity, n):
    """The legacy element with its whole transform baked into one matrix on a wrapper group."""
    e = copy.deepcopy(el)
    e.attrib.pop("transform", None)
    e.set("id", "kra_%d" % n)
    for a in list(e.attrib):
        if a.startswith("{http://krita.org") or a.startswith("{%s}" % SODI_NS):
            del e.attrib[a]
    g = ET.Element(q("g"), {"id": "kra_%d_place" % n, "transform": matrix_attr(m)})
    if opacity < 0.999:
        g.set("opacity", "%.3f" % opacity)
    e.tag = q(e.tag.split("}")[-1])
    g.append(e)
    return g


def art(family):
    from check_art import run as check_run
    from svg_extract import extract_family
    from svg_scaffold import scaffold

    spec = Spec(family)
    shapes = source_shapes(spec)
    bore_y, canvas = layout(spec, shapes)
    a = spec.matrix(bore_y)
    drop = {int(n) for n in spec.get("drop", {})}
    moving = {}
    for name, p in spec["parts"].items():
        for n in p.get("shapes", []):
            moving[n] = name
    order = spec.order()
    paths = family_paths(family)
    travel = round(spec["travel_cm"] * PX_PER_CM, 1)
    mag_box = _part_box(spec, "magazine")
    mag_h = (mag_box[3] - mag_box[1]) * spec.k
    poses = []
    # The carrier's run takes every part that rides on it (a pump's slide, a bolt's handle).
    riders = spec.motion_parts("BoltCarrier") + spec.motion_parts("ChargingHandle") + spec.motion_parts("BoltHandle")
    lifted = spec.lifted_parts()
    # ``optional``: drawn and exported, but fitted only in place of another part (a rail for a scope base)
    optional = [n for n, p in spec["parts"].items() if p.get("optional")]
    at_rest = [n for n in order if n not in lifted and n not in optional]
    # a bolt traced turned open (``lifted`` parts) stands in for the closed bolt and handle once lifted: the
    # open bolt is checked where it turns and where it is drawn back
    open_view = [n for n in order if n not in optional
                 and (n not in riders or spec["parts"][n].get("motion") == "ChargingHandle")]
    if lifted:
        poses.append({"name": "bolt_lifted", "assembly": [spec.key(n) for n in open_view]})
    if riders:
        moved = lifted if lifted else riders
        pose = {"name": "bolt_back", "move": {spec.key(n): [-travel, 0] for n in moved}}
        if lifted:
            pose["assembly"] = [spec.key(n) for n in open_view]
        poses.append(pose)
    for name, p in spec["parts"].items():
        if p.get("motion") == "Trigger" and poses:
            pivot = list(spec.kra_to_canvas(p["pivot_kra"], bore_y))
            poses[0]["rotate"] = {spec.key(name): [-12, *pivot]}
    if spec.motion_parts("Lever"):
        # check_art turns counterclockwise for a positive angle; the game's swing is clockwise on screen. The lever
        # and every part riding on it turn in one pose.
        poses.append({"name": "lever_open", "rotate": {
            spec.key(n): [-spec["parts"][n]["swing"], *spec.kra_to_canvas(spec["parts"][n]["pivot_kra"], bore_y)]
            for n in spec.motion_parts("Lever")}})
    if spec.motion_parts("SlingSwivel"):
        # The sling loops swing up to 72 degrees either way about their pins (GraphSlingPhysics).
        for side, deg in (("back", -60), ("forward", 60)):
            poses.append({"name": "sling_" + side, "rotate": {
                spec.key(n): [deg, *spec.kra_to_canvas(spec["parts"][n]["pivot_kra"], bore_y)]
                for n in spec.motion_parts("SlingSwivel")}})
    if spec.get("magazine_out_check", True) and not spec["parts"]["magazine"].get("fixed"):
        # A pouch hung outside the gun (magazine_out_check false) covers open air, not a magazine well.
        poses.append({"name": "magazine_out", "move": {spec.key("magazine"): [0, round(mag_h * 1.2)]}})
    for pose in poses:
        # anim_spec.json allowHoles {pose: [[x0, y0, x1, y1, reason]]}: real through-holes the pose uncovers
        if spec.get("allowHoles", {}).get(pose["name"]):
            pose["allowHoles"] = spec["allowHoles"][pose["name"]]
    dims = {
        "family": family,
        "canvas_px": list(canvas),
        "reference": {"overall_length": {"cm": spec["length_cm"]},
                      "source": spec.get("length_source", "published overall length; every other length from the legacy shapes")},
        "legacy": _wog_legacy(spec) or (spec.get("legacy_png") and {"png": spec["legacy_png"], "span_px": spec["span_kra"], "real": {"cm": spec["length_cm"]},
                   "anchor_legacy": [spec["span_kra"][0], spec["bore_kra_y"]], "anchor_canvas": "BUTT_X,BORE_Y",
                   "note": "the game texture is the .kra drawing; span from the butt to the muzzle in .kra px"}),
        "kra": ({"file": ".texture/" + spec["kra"], "note": "shape numbers from kra_shapes.py; moving shapes in anim_spec.json"}
                if not spec.get("wog") else
                {"file": spec["wog"]["svg"], "note": "traced from the World of Guns model (wog_auto.py build); one shape per "
                 "model object, numbered bottom first; moving shapes in anim_spec.json"}),
        "datums": {"BUTT_X": BUTT_X, "MUZZLE_X": {"from": "BUTT_X", "cm": spec["length_cm"]}, "BORE_Y": bore_y},
        "dims": {"bolt_travel": {"cm": spec["travel_cm"], "source": spec.get("travel_source", "anim_spec.json")}},
        "poses": poses,
        "parts": {spec.key(n): {"method": "K", "notes": "legacy shapes %s" % (
            sorted(set(range(len(shapes))) - set(moving) - drop) if n == "body" else
            spec["parts"][n].get("shapes", []) + (["added"] if spec["parts"][n].get("draw_kra") else []))}
            for n in order},
        "assemblies": {"default": [spec.key(n) for n in at_rest],
                       "note": "drawing order, bottom first (anim_spec.json order, or moving parts below the body, the body, moving parts above it)"},
        "allowGaps": spec.get("allowGaps", []),
        "allowGaps_note": spec.get("allowGaps_note", ""),
    }
    if not dims["legacy"]:
        del dims["legacy"]   # a gun made without a legacy picture has nothing to be compared with
    with open(paths["dimensions"], "w", encoding="utf-8") as f:
        json.dump(dims, f, indent=2, ensure_ascii=False)
        f.write("\n")

    for prefix, uri in (("", "http://www.w3.org/2000/svg"), ("inkscape", INK_NS), ("sodipodi", SODI_NS),
                        ("xlink", XLINK_NS)):
        ET.register_namespace(prefix, uri)
    scaffold(family)
    tree = ET.parse(paths["svg"])
    root = tree.getroot()
    layer = next(g for g in root.findall(q("g")) if g.get("{%s}label" % INK_NS) == "parts")
    for child in list(layer):
        layer.remove(child)
    groups = {}
    for name in order:
        gid = spec.key(name)
        groups[name] = ET.SubElement(layer, q("g"), {"id": gid, "{%s}label" % INK_NS: gid})
    levelled, turn = spec.level()
    edited = {} if spec.get("wog") else edit_shapes(spec, shapes)   # traced drawings are already level and square
    scale = a @ np.linalg.inv(spec.straighten())   # levelled .kra px -> canvas
    ranked = spec.get("shape_order", [])
    placed = {n for n in ranked if not isinstance(n, list)}
    defs = root.find(q("defs"))
    for old in [c for c in defs if re.match(r"front_boxes$|cut_\d+$", c.get("id") or "")]:   # of the run before
        defs.remove(old)
    if spec.get("front_boxes"):
        clip = ET.SubElement(root.find(q("defs")), q("clipPath"), {"id": "front_boxes", "clipPathUnits": "userSpaceOnUse"})
        for x0, y0, x1, y1 in spec["front_boxes"]:
            ET.SubElement(clip, q("rect"), {"x": "%g" % x0, "y": "%g" % y0, "width": "%g" % (x1 - x0), "height": "%g" % (y1 - y0)})
    cuts = {}
    for i, c in enumerate(spec.get("cuts", [])):
        clip = ET.SubElement(root.find(q("defs")), q("clipPath"), {"id": "cut_%d" % i, "clipPathUnits": "userSpaceOnUse"})
        for x0, y0, x1, y1 in c["boxes"]:
            ET.SubElement(clip, q("rect"), {"x": "%g" % x0, "y": "%g" % y0, "width": "%g" % (x1 - x0), "height": "%g" % (y1 - y0)})
        cuts.update(dict.fromkeys(c["shapes"], "url(#cut_%d)" % i))
    for n in ranked + [n for n in range(len(shapes)) if n not in placed]:
        cut = isinstance(n, list)
        n = n[0] if cut else n
        if n in drop and not cut:
            continue
        _, op, el, m = shapes[n]
        if n in edited:
            shape = copy_shape(edited[n], scale, op, n)
        else:
            shape = copy_shape(el, a @ turn @ m if n in levelled else a @ m, op, n)
        if cut:
            # the part of a far shape that also stands in front of the moving parts
            for e in shape.iter():
                if e.get("id"):
                    e.set("id", e.get("id") + "_front")
            g = ET.SubElement(groups["body"], q("g"), {"id": "kra_%d_cut" % n, "clip-path": "url(#front_boxes)"})
            g.append(shape)
        elif n in cuts:
            ET.SubElement(groups[moving.get(n, "body")], q("g"), {"id": "kra_%d_cut" % n, "clip-path": cuts[n]}).append(shape)
        else:
            groups[moving.get(n, "body")].append(shape)
    # Exposed parts the legacy drawing left out (ShapeIntent workflow), drawn in .kra px as drawn: rects,
    # polygons and circles, each filled and optionally stroked.
    for name, p in [*spec["parts"].items(), ("body", {"draw_kra": spec.get("body_draw_kra")})]:
        if p.get("draw_kra"):
            g = ET.SubElement(groups[name], q("g"), {"id": "%s_added" % spec.key(name), "transform": matrix_attr(a)})
            for i, r in enumerate(p["draw_kra"]):
                g.append(added_shape(r, "%s_added_%d" % (spec.key(name), i)))
    # Backing under the whole body where two legacy shapes meet with an anti-aliased hairline that a
    # moving part used to cover (spec ``body_backing_kra``: rects in .kra px).
    if spec.get("body_backing_kra"):
        g = ET.Element(q("g"), {"id": "%s_backing" % spec.key("body"), "transform": matrix_attr(a)})
        for i, r in enumerate(spec["body_backing_kra"]):
            x, y, w, h = r["rect"]
            ET.SubElement(g, q("rect"), {"id": "%s_backing_%d" % (spec.key("body"), i), "x": "%g" % x, "y": "%g" % y,
                                          "width": "%g" % w, "height": "%g" % h, "style": "fill:%s;stroke:none" % r["fill"]})
        groups["body"].insert(0, g)
    ET.indent(layer, space="  ", level=1)
    tree.write(paths["svg"], xml_declaration=True, encoding="utf-8")
    print("%s: canvas %dx%d, bore y %d, k=%.4f, travel %.1f px" % (family, canvas[0], canvas[1], bore_y, spec.k, travel))

    tex_dir = paths["tex_dir"]
    if os.path.isdir(tex_dir):
        for f in os.listdir(tex_dir):
            if f.endswith(".png") and not f.endswith("_Assembled.png") and "_Clip_" not in f:   # reload clips come from build_defs
                os.remove(os.path.join(tex_dir, f))
    extract_family(family)
    return check_run(family, out_dir=os.path.join(spec.dir, "review"))


def added_shape(r, eid):
    """One drawn-in shape of ``draw_kra``: rect [x, y, w, h] (rx), poly [[x, y], ...] or circle [cx, cy, r]."""
    style = "fill:%s;stroke:%s;stroke-width:%g;stroke-linejoin:round" % (
        r.get("fill", "none"), r.get("stroke", "none"), r.get("stroke_px", 0))
    if "rect" in r:
        x, y, w, h = r["rect"]
        return ET.Element(q("rect"), {"id": eid, "x": "%g" % x, "y": "%g" % y, "width": "%g" % w, "height": "%g" % h,
                                      "rx": "%g" % r.get("rx", 0), "style": style})
    if "circle" in r:
        cx, cy, rad = r["circle"]
        return ET.Element(q("circle"), {"id": eid, "cx": "%g" % cx, "cy": "%g" % cy, "r": "%g" % rad, "style": style})
    # poly: one ring, or rings (the first the outline, the rest holes, filled even-odd).
    rings = r["poly"] if isinstance(r["poly"][0][0], (list, tuple)) else [r["poly"]]
    return ET.Element(q("path"), {"id": eid, "style": style + ";fill-rule:evenodd",
                                  "d": " ".join("M " + " L ".join("%g,%g" % tuple(v) for v in ring) + " Z" for ring in rings)})


def added_box(r):
    """Box [x0, y0, x1, y1] of one ``draw_kra`` shape in .kra px."""
    if "rect" in r:
        x, y, w, h = r["rect"]
        return [x, y, x + w, y + h]
    if "circle" in r:
        cx, cy, rad = r["circle"]
        return [cx - rad, cy - rad, cx + rad, cy + rad]
    pts = np.array([v for ring in (r["poly"] if isinstance(r["poly"][0][0], (list, tuple)) else [r["poly"]]) for v in ring])
    return [pts[:, 0].min(), pts[:, 1].min(), pts[:, 0].max(), pts[:, 1].max()]


MUZZLE_REACH = 0.04  # of the butt-to-muzzle span: a shape ending this close to the muzzle is at the muzzle end
CURVE_DEPTH = 8      # .kra px behind a shape's front a rounded end may bulge
MUZZLE_BAND = 30     # .kra px above and below the bore a muzzle face may reach (sights stay as drawn)
FACE_DEG = 10.0      # a front face this close to vertical was meant square to the bore


def edit_shapes(spec, shapes):
    """Legacy shapes redrawn as levelled polygons where their nodes are moved: {shape: path element in levelled
    .kra px}. Two kinds of edit:

    - every muzzle end squared: on a shape ending within ``MUZZLE_REACH`` of the muzzle, a front face
      within ``FACE_DEG`` of vertical inside the bore band is set upright at its mean x, and a rounded end there
      set flat between its two corners (a side view shows a
      cut barrel end as a vertical line; the legacy drawing leaned some of them);
    - ``edit_shapes`` [{shapes, box [x0, y0, x1, y1], x | y}] in levelled .kra px: the nodes inside the box take
      the given x or y (a barrel jacket's edges set level, a shape trimmed to a new outline).
    """
    S = spec.straighten()
    levelled, turn = spec.level()
    x0, x1 = spec["span_kra"]
    by = spec["bore_kra_y"]
    drop = {int(n) for n in spec.get("drop", {})}
    rules = spec.get("edit_shapes", [])
    cuts = spec.get("cut_shapes", {})   # {shape: [shapes cut out of it]}
    out, work = {}, {}
    for n, (layer, op, el, m) in enumerate(shapes):
        if n in drop:
            continue
        M = S @ (turn @ m if n in levelled else m)
        info, subs = analyse(layer, el, M)
        if not subs:
            continue
        if info["fill"] in ("none", None):
            # A blob drawn as a few nodes under a thick round stroke (a screw head): a circle of its stroke colour.
            if (spec.get("round_parts", True) and info["stroke"] not in ("none", None) and info["stroke_px"] >= 3
                    and info["nodes"] <= 4 and "line" not in info["form"]):
                P = np.array([p for sub in subs for p in sub["pts"]], float)
                w, h = np.ptp(P[:, 0]), np.ptp(P[:, 1])
                if max(w, h) + info["stroke_px"] <= ROUND_MAX:
                    c = P.min(0) + [w / 2, h / 2]
                    out[n] = ET.Element(q("circle"), {"id": el.get("id") or "kra_%d" % n, "cx": "%.3f" % c[0], "cy": "%.3f" % c[1],
                                                      "r": "%.3f" % ((w + h) / 4 + info["stroke_px"] / 2), "fill": info["stroke"]})
            continue
        changed = False
        right = max(p[0] for sub in subs for p in sub["pts"])
        if right >= x1 - MUZZLE_REACH * (x1 - x0) and spec.get("square_muzzle", True):
            band = lambda y: by - MUZZLE_BAND <= y <= by + MUZZLE_BAND
            for sub in subs:
                P, cv = sub["pts"], sub["curve"]
                k = len(P)
                # Straight faces leaning off vertical.
                for i in range(k if sub["closed"] else k - 1):
                    j = (i + 1) % k
                    if cv[j]:
                        continue
                    a, b = P[i], P[j]
                    dx, dy = b[0] - a[0], b[1] - a[1]
                    if abs(dy) < 3 or max(a[0], b[0]) < right - 4 or not (band(a[1]) and band(b[1])):
                        continue
                    if 0.1 < np.degrees(np.arctan2(abs(dx), abs(dy))) < FACE_DEG:
                        xm = (a[0] + b[0]) / 2
                        P[i], P[j] = np.array([xm, a[1]]), np.array([xm, b[1]])
                        changed = True
                # Rounded faces (a cylinder end drawn as a bulge): the curve and its two corners set flat.
                i = 0
                while i < k:
                    if not (cv[i] and P[i][0] >= right - CURVE_DEPTH and band(P[i][1])):
                        i += 1
                        continue
                    run = [(i - 1) % k]
                    while i < k and cv[i] and P[i][0] >= right - CURVE_DEPTH and band(P[i][1]):
                        run.append(i)
                        i += 1
                    if len(run) >= 4 and abs(P[run[-1]][1] - P[run[0]][1]) >= 6:
                        xm = (P[run[0]][0] + P[run[-1]][0]) / 2
                        for r_ in run:
                            P[r_] = np.array([xm, P[r_][1]])
                        changed = True
        for r in rules:
            if n not in r["shapes"]:
                continue
            bx0, by0, bx1, by1 = r["box"]
            for sub in subs:
                for i, p in enumerate(sub["pts"]):
                    if bx0 <= p[0] <= bx1 and by0 <= p[1] <= by1:
                        sub["pts"][i] = np.array([r.get("x", p[0]), r.get("y", p[1])])
                        changed = True
        if str(n) in spec.get("replace_shapes", {}):
            # The shape's outline redrawn by hand (.kra px as drawn): rings, the first the outline, the rest holes.
            R = S @ (turn if n in levelled else np.eye(3))
            subs = [{"pts": [(R @ [x, y, 1])[:2] for x, y in ring], "curve": [False] * len(ring), "closed": True}
                    for ring in spec["replace_shapes"][str(n)]["rings"]]
            changed = True
        for c in cuts.get(str(n), []):
            # A shape drawn under this one shows through a hole of its outline (the hole's nodes kept inside the
            # outline, so the even-odd fill never paints outside it).
            cl, _, cel, cm = shapes[c]
            _, csubs = analyse(cl, cel, S @ (turn @ cm if c in levelled else cm))
            outer = np.array(subs[0]["pts"])
            for csub in csubs:
                subs.append({"pts": [_inside(np.array(p, float), outer) for p in csub["pts"]],
                             "curve": [False] * len(csub["pts"]), "closed": True})
            changed = True
        circle = _round_part(info, subs) if spec.get("round_parts", True) else None
        work[n] = [el, M, subs, changed, circle]
    # A thin shape laid on a squared muzzle-end shape (a highlight stripe) is cut back to that shape's new front.
    def extent(subs):
        a = np.array([p for sub in subs for p in sub["pts"]])
        return a[:, 0].min(), a[:, 1].min(), a[:, 0].max(), a[:, 1].max()
    squared = [n for n, w in work.items() if w[3]]
    for n, w in work.items():
        ax0, ay0, ax1, ay1 = extent(w[2])
        for b in squared:
            if b == n or b > n:   # only a shape drawn over the squared one
                continue
            bx0, by0_, bx1, by1_ = extent(work[b][2])
            if by0_ <= ay0 and ay1 <= by1_ and ax0 > bx0 and bx1 < ax1 <= bx1 + CURVE_DEPTH:
                for sub in w[2]:
                    sub["pts"] = [np.array([min(p[0], bx1), p[1]]) for p in sub["pts"]]
                w[3] = True
    for n, (el, M, subs, changed, circle) in work.items():
        if circle is not None:
            e = ET.Element(q("circle"), {"id": el.get("id") or "kra_%d" % n, "cx": "%.3f" % circle[0],
                                         "cy": "%.3f" % circle[1], "r": "%.3f" % circle[2]})
        elif not changed:
            continue
        else:
            e = None
        d = " ".join("M " + " L ".join("%.3f,%.3f" % (p[0], p[1]) for p in sub["pts"]) + (" Z" if sub["closed"] else "")
                     for sub in subs)
        if e is None:
            e = ET.Element(q("path"), {"id": el.get("id") or "kra_%d" % n, "d": d})
        sw = float(el.get("stroke-width", 0) or 0) * np.sqrt(abs(np.linalg.det(M[:2, :2])))
        for k in ("fill", "stroke", "fill-rule", "stroke-linejoin", "stroke-linecap", "opacity", "fill-opacity",
                  "stroke-opacity", "style"):
            if el.get(k) is not None:
                e.set(k, el.get(k))
        if el.get("stroke-width") is not None:
            e.set("stroke-width", "%g" % sw)
        if str(n) in cuts or str(n) in spec.get("replace_shapes", {}):
            e.set("fill-rule", "evenodd")
        out[n] = e
    return out


def _inside(p, poly):
    """p, or the nearest point of the closed polygon's outline when p lies outside it."""
    x, y = p
    inside = False
    for i in range(len(poly)):
        (x1, y1), (x2, y2) = poly[i], poly[i - 1]
        if (y1 > y) != (y2 > y) and x < x1 + (y - y1) * (x2 - x1) / (y2 - y1):
            inside = not inside
    if inside:
        return p
    best, bd = p, 1e9
    for i in range(len(poly)):
        a, b = poly[i - 1], poly[i]
        ab = b - a
        t = np.clip(np.dot(p - a, ab) / max(np.dot(ab, ab), 1e-9), 0, 1)
        q_ = a + t * ab
        d = np.hypot(*(p - q_))
        if d < bd:
            best, bd = q_, d
    return best


ROUND_MAX = 16       # .kra px: a small part no wider than this...
ROUND_FILL = (0.66, 0.9)   # ...filling this share of its box (a circle fills 0.785, a square 1, a triangle 0.5)...
ROUND_ASPECT = 1.3   # ...and about as tall as wide, drawn as a many-sided polygon, is a round part (screw, pin)


def _round_part(info, subs):
    """(cx, cy, r) when a legacy shape is a round part drawn as a polygon, so it is redrawn as a circle of the
    same area; None otherwise (already a circle, a line, or not round)."""
    if info["element"] in ("circle", "ellipse") or len(subs) != 1 or not subs[0]["closed"] or "line" in info["form"]:
        return None
    P = np.array(subs[0]["pts"], float)
    if len(P) < 5:
        return None
    w, h = np.ptp(P[:, 0]), np.ptp(P[:, 1])
    if max(w, h) > ROUND_MAX or max(w, h) < 2.5 or max(w, h) / max(min(w, h), 1e-6) > ROUND_ASPECT:
        return None
    x, y = P[:, 0], P[:, 1]
    a = 0.5 * (np.dot(x, np.roll(y, -1)) - np.dot(y, np.roll(x, -1)))
    if not ROUND_FILL[0] <= abs(a) / (w * h) <= ROUND_FILL[1]:
        return None
    cx = np.sum((x + np.roll(x, -1)) * (x * np.roll(y, -1) - np.roll(x, -1) * y)) / (6 * a)
    cy = np.sum((y + np.roll(y, -1)) * (x * np.roll(y, -1) - np.roll(x, -1) * y)) / (6 * a)
    return (cx, cy, np.sqrt(abs(a) / np.pi))


def _part_box(spec, name):
    boxes = shape_boxes(spec)
    p = spec["parts"][name]
    b = [boxes[n] for n in p.get("shapes", []) + p.get("box_shapes", [])]
    b += [added_box(r) for r in p.get("draw_kra", [])]
    b = np.array(b)
    return [b[:, 0].min(), b[:, 1].min(), b[:, 2].max(), b[:, 3].max()]


# ---------------------------------------------------------------- defs

def legacy_block(text, weapon):
    i = text.index("<defName>%s</defName>" % weapon)
    a = text.rfind("<ThingDef", 0, i)
    b = text.index("</ThingDef>", i) + len("</ThingDef>")
    return a, b


def graph_thingdef(block, spec, tex_icon):
    """The legacy ThingDef with the graph graphic, comps and one verb without vanilla sound or flash."""
    s = block
    s = re.sub(r"<texPath>[^<]*</texPath>\s*<graphicClass>[^<]*</graphicClass>",
               "<!-- The texPath image is the item icon; on the map the gun is drawn from its parts. -->\n"
               "      <texPath>%s</texPath>\n      <graphicClass>%sGraphic_GraphModularWeapon</graphicClass>"
               % (tex_icon, GRAPH_NS), s, count=1)
    graph_comps = ('      <li Class="%sCompProperties_GraphModularWeapon" />\n'
                   '      <!-- The mode comes from the gun\'s role (CompGraphModularWeapon), not a second verb. -->\n'
                   '      <li Class="Helodrace.CompProperties_SharpshooterWeapon" />\n') % GRAPH_NS
    if "<comps>" in s:
        # The legacy mode comp ends at its own closing tag (its aiModeTags hold <li> lines of their own).
        s = re.sub(r'\n[ \t]*<li Class="Helodrace.CompProperties_SharpshooterWeapon">.*?\n[ \t]{6}</li>', "", s, count=1, flags=re.S)
        s = re.sub(r"<comps>[ \t]*\n", lambda m: "<comps>\n" + graph_comps, s, count=1)
    else:
        s = s.replace("    <verbs>", "    <comps>\n" + graph_comps + "    </comps>\n    <verbs>", 1)
    verbs = re.search(r"<verbs>(.*?)</verbs>", s, re.S)
    # The first verb (a shotgun's carries its own VerbProperties class).
    first = re.search(r"<li(?: Class=\"[^\"]*\")?>.*?</li>", verbs.group(1), re.S).group(0)
    first = re.sub(r"\s*<soundCast>[^<]*</soundCast>", "", first)
    first = re.sub(r"\s*<soundCastTail>[^<]*</soundCastTail>", "", first)
    first = re.sub(r"<muzzleFlashScale>[^<]*</muzzleFlashScale>", "<muzzleFlashScale>0</muzzleFlashScale>", first)
    if "<muzzleFlashScale>" not in first:
        first = first.replace("</li>", "  <muzzleFlashScale>0</muzzleFlashScale>\n      </li>")
    s = s[:verbs.start(1)] + "\n      " + first + "\n    " + s[verbs.end(1):]
    return s


def gunfire(spec):
    """The gun's former ProceduralGunfireExtension values: anim_spec.json ``gunfire`` (kept there because
    the conversion removes the patch), else Patches/ProceduralGunfire.xml."""
    if spec.get("gunfire"):
        return spec["gunfire"]
    weapon = spec["weapon"]
    text = open(os.path.join(REPO, "Patches", "ProceduralGunfire.xml"), encoding="utf-8").read()
    m = re.search(r'defName="%s"\]</xpath>\s*<value>(.*?)</value>' % weapon, text, re.S)
    if not m:
        raise SystemExit("no gunfire patch for " + weapon)
    return {k: v for k, v in re.findall(r"<(\w+)>([^<]+)</\1>", m.group(1))}


def gunfire_def(kind, def_name):
    text = open(os.path.join(REPO, "Defs", "ModernWar", "ModularGraph", "ProceduralGunfire.xml"), encoding="utf-8").read()
    m = re.search(r"<%s%s>\s*<defName>%s</defName>(.*?)</%s%s>" % (GRAPH_NS, kind, def_name, GRAPH_NS, kind), text, re.S)
    if not m:
        raise SystemExit("no %s %s" % (kind, def_name))
    return m.group(1)


def case_picture(name, length_cm):
    from PIL import Image
    path = os.path.join(REPO, "Textures", "Weapons", "Modular", "Ammunition", "Shell", name + ".png")
    img = Image.open(path).convert("RGBA")
    x0, y0, x1, y1 = img.getchannel("A").point(lambda v: 255 if v > 16 else 0).getbbox()
    h = round(length_cm * PX_PER_CM)
    w = max(4, round(h * (x1 - x0) / (y1 - y0)))
    return "Weapons/Modular/Ammunition/Shell/" + name, (w, h), (x0, y0, x1 - x0, y1 - y0)


def frame_xml(spec, weapon_label, bore_y, fire):
    cart = gunfire_def("GunCartridgeDef", fire["cartridge"])
    num = lambda tag: float(re.search(r"<%s>([^<]+)</%s>" % (tag, tag), cart).group(1))
    lines = [
        "  <%sGraphWeaponFrameDef>" % GRAPH_NS,
        "    <defName>HDG_Frame_%s</defName>" % spec.family,
        "    <label>%s</label>" % escape(weapon_label),
        "    <weapon>%s</weapon>" % spec["weapon"],
        "    <family>%s</family>" % spec.family,
        "    <!-- Animation-only legacy gun: one body part plus the magazine, nothing to swap at the bench. -->",
        "    <moddable>false</moddable>",
        "    <roundsPerMinute>%s</roundsPerMinute>" % fire.get("roundsPerMinute", spec.get("rpm", 60)),
        "    <internalStats>",
    ]
    for k_, v in FRAME_STATS[spec["kind"]].items():
        lines.append("      <%s>%g</%s>" % (k_, v, k_))
    lines += [
        "      <massPositionMeters>0</massPositionMeters>",
        "    </internalStats>",
        "    <!-- The %s's run (anim_spec.json travel_cm, %.2f cm). -->" % ((spec.bolt_part() or "breech").replace("_", " "), spec["travel_cm"]),
        "    <carrierTravel>%.1f</carrierTravel>" % (spec["travel_cm"] * PX_PER_CM),
        "    <automaticBurstShots>%d</automaticBurstShots>" % spec.get("auto_shots", 5),
    ]
    case = CASES.get(fire["cartridge"])
    if case and fire.get("casingMoteDef"):
        tex, size, rect = case_picture(*case)
        lines += [
            "    <casingTexPath>%s</casingTexPath>" % tex,
            "    <casingRotation>90</casingRotation>",
            "    <casingSize>%d,%d</casingSize>" % size,
            "    <casingSourceRect>%d,%d,%d,%d</casingSourceRect>" % rect,
        ]
    lines += load_rounds_xml(spec)
    lines += [
        "    <!-- %s (Defs/ModernWar/ModularGraph/ProceduralGunfire.xml). -->" % fire["cartridge"],
        "    <cartridge>",
        "      <boreMm>%g</boreMm>" % num("boreMm"),
        "      <energy>%.2f</energy>" % (num("muzzleEnergyJoules") / REFERENCE_ENERGY_J),
        "      <velocityMs>%g</velocityMs>" % num("velocityMs"),
        "      <bulletLengthMm>%g</bulletLengthMm>" % num("bulletLengthMm"),
        "    </cartridge>",
        "    <defaultParts>",
        "      <li>HDG_%s_Body</li>" % spec.family,
        "      <li>HDG_%s_Magazine</li>" % spec.family,
        "    </defaultParts>",
        "  </%sGraphWeaponFrameDef>" % GRAPH_NS,
    ]
    return "\n".join(lines)


def load_round(tex):
    """Draw size on the canvas and the round's box in its texture (art tip up at ROUND_PX_PER_MM)."""
    from PIL import Image
    img = Image.open(os.path.join(REPO, "Textures", tex + ".png")).convert("RGBA")
    x0, y0, x1, y1 = img.getchannel("A").point(lambda v: 255 if v > 16 else 0).getbbox()
    k = PX_PER_CM / 10 / ROUND_PX_PER_MM
    return (round((x1 - x0) * k, 1), round((y1 - y0) * k, 1)), (x0, y0, x1 - x0, y1 - y0)


def stack_xml(spec):
    """The rounds in the magazine (spec ``magazine_stack``), drawn one by one by the game as many as are left. A belt with a ``link``
    has no picture of its own: each round brings its link."""
    st = spec.get("magazine_stack")
    if not st:
        return []
    size, rect, link = st["round"]["size"], st["round"]["rect"], st.get("link")
    lines = ["<magazineStack>"]
    if st.get("single"):
        lines.append("  <singleStack>true</singleStack>")
    lines += ["  <roundSize>%g,%g</roundSize>" % tuple(size), "  <roundRotation>90</roundRotation>",
              "  <roundSourceRect>%d,%d,%d,%d</roundSourceRect>" % tuple(rect)]
    if st.get("layer"):
        lines.append("  <layer>%g</layer>" % st["layer"])
    if st.get("outlined"):
        lines.append("  <outlined>true</outlined>")
    if link:
        lines += ["  <linkTexPath>Weapons/ModularGraph/%s/%s</linkTexPath>" % (spec.family, link["tex"]),
                  "  <linkSize>%g,%g</linkSize>" % tuple(link["size"]), "  <linkOffset>%g,%g</linkOffset>" % tuple(link["offset"])]
    lines += ["  <rounds>"] + ["    <li>%g,%g,%g</li>" % tuple(p) for p in st["rounds"]] + ["  </rounds>", "</magazineStack>"]
    return lines


def load_rounds_xml(spec):
    if not spec.get("rounds"):
        return []
    lines = ["    <!-- %s -->" % ("Rounds drawn in the magazine, by the projectile they fire." if spec.get("magazine_stack")
             else "Loose rounds drawn in the hand while loading (anim_spec.json rounds; art at %g px/mm)." % ROUND_PX_PER_MM),
             "    <loadRounds>"]
    for r in spec["rounds"]:
        size, rect = load_round(r["tex"])
        lines.append("      <li><projectile>%s</projectile><texPath>%s</texPath><size>%g,%g</size><sourceRect>%d,%d,%d,%d</sourceRect></li>"
                     % ((r["projectile"], r["tex"]) + size + rect))
    lines.append("    </loadRounds>")
    return lines


def muzzle_device(fire):
    if not fire.get("muzzleDevice"):
        return None
    body = gunfire_def("GunMuzzleDeviceDef", fire["muzzleDevice"])
    dev = re.search(r"<device>(.*?)</device>", body, re.S).group(1)
    out = {}
    for tag in ("flashSuppression", "coneSpread", "blastGainDb"):
        m = re.search(r"<%s>([^<]+)</%s>" % (tag, tag), dev)
        out[tag] = float(m.group(1)) if m else 0.0
    for tag in ("baffled", "brake"):
        if re.search(r"<%s>true</%s>" % (tag, tag), dev):
            out[tag] = True
    return out


def anim_xml(spec, bore_y, manifest):
    """Tactical (magazine straight out and in) and empty (plus the bolt or slide worked) reloads."""
    mx, my = spec.pt("magwell", bore_y)
    sx, sy = spec.pt("support_hand", bore_y)
    fx, fy = spec.pt("firing_hand", bore_y)
    hx, hy = spec.pt("handle", bore_y)
    mag = manifest[spec.key("magazine")]
    # The magazine leaves downward, or upward (``magazine_out`` up: a magazine standing on top of the gun).
    up = -1 if spec.get("magazine_out") == "up" else 1
    drop = up * round(mag["h"] * 1.1)
    under = round(my + up * mag["h"] * 0.75)
    pull = round(spec["travel_cm"] * PX_PER_CM)
    tactical = """  <Helodrace.ModernWar.ModularGraph.GraphWeaponAnimDef>
    <defName>HDGA_{f}_ReloadTactical</defName>
    <label>{label} magazine change</label>
    <family>{f}</family>
    <kind>Reload</kind>
    <variant>Tactical</variant>
    <length>2.6</length>
    <weight>1.0</weight>
    <tracks>
      <li><target>weapon</target><channel>rot</channel>
        <keys><li>0 0 EaseOut</li><li>0.28 -8 EaseInOut</li><li>1.5 -8 EaseOut</li><li>1.58 -10.5 EaseInOut</li><li>1.7 -7.5 EaseInOut</li><li>2.2 -7.5 EaseInOut</li><li>2.55 0</li></keys></li>
      <li><target>weapon</target><channel>y</channel>
        <keys><li>0 0 EaseOut</li><li>0.28 -10 EaseInOut</li><li>1.5 -10 EaseOut</li><li>1.58 -20 EaseInOut</li><li>1.7 -10 EaseInOut</li><li>2.2 -10 EaseInOut</li><li>2.55 0</li></keys></li>
      <li><target>hand:left</target><channel>x</channel>
        <keys><li>0 {sx} EaseInOut</li><li>0.3 {mx} EaseInOut</li><li>0.5 {mx} EaseIn</li><li>0.72 {mx} Step</li><li>0.9 {mx} EaseOut</li><li>1.5 {mx} EaseInOut</li><li>1.72 {mx} EaseInOut</li><li>2.5 {sx} EaseInOut</li></keys></li>
      <li><target>hand:left</target><channel>y</channel>
        <keys><li>0 {sy} EaseInOut</li><li>0.3 {under} EaseInOut</li><li>0.5 {under2} EaseIn</li><li>0.72 {low} Step</li><li>0.9 {low2} EaseOut</li><li>1.5 {under} EaseInOut</li><li>1.72 {under} EaseInOut</li><li>2.5 {sy} EaseInOut</li></keys></li>
      <li><target>hand:left</target><channel>visible</channel>
        <keys><li>0 1 Step</li><li>0.72 0 Step</li><li>0.9 1 Step</li></keys></li>
      <li><target>hand:right</target><channel>x</channel><keys><li>0 {fx}</li></keys></li>
      <li><target>hand:right</target><channel>y</channel><keys><li>0 {fy}</li></keys></li>
      <li><target>slot:magazine</target><channel>y</channel>
        <keys><li>0 0</li><li>0.5 0 EaseIn</li><li>0.72 {drop} Step</li><li>0.9 {drop} EaseOut</li><li>1.3 {near} EaseIn</li><li>1.5 0</li></keys></li>
      <li><target>slot:magazine</target><channel>visible</channel>
        <keys><li>0 1 Step</li><li>0.72 0 Step</li><li>0.9 1 Step</li></keys></li>
    </tracks>
    <events>
      <li><t>0.5</t><name>MagOut</name></li>
      <li><t>1.5</t><name>MagIn</name></li>
      <li><t>1.5</t><name>Refill</name></li>
    </events>
  </Helodrace.ModernWar.ModularGraph.GraphWeaponAnimDef>
"""
    empty = """  <Helodrace.ModernWar.ModularGraph.GraphWeaponAnimDef>
    <defName>HDGA_{f}_ReloadEmpty</defName>
    <label>{label} empty reload</label>
    <family>{f}</family>
    <kind>Reload</kind>
    <variant>Empty</variant>
    <length>3.1</length>
    <weight>1.0</weight>
    <tracks>
      <li><target>weapon</target><channel>rot</channel>
        <keys><li>0 0 EaseOut</li><li>0.24 -9 EaseInOut</li><li>1.42 -9 EaseOut</li><li>1.5 -11.5 EaseInOut</li><li>1.62 -8 EaseInOut</li><li>2.0 6 EaseInOut</li><li>2.5 6 EaseInOut</li><li>3.0 0</li></keys></li>
      <li><target>weapon</target><channel>y</channel>
        <keys><li>0 0 EaseOut</li><li>0.24 -12 EaseInOut</li><li>1.42 -12 EaseOut</li><li>1.5 -22 EaseInOut</li><li>1.62 -12 EaseInOut</li><li>2.0 -6 EaseInOut</li><li>2.5 -6 EaseInOut</li><li>3.0 0</li></keys></li>
      <li><target>hand:left</target><channel>x</channel>
        <keys><li>0 {sx} EaseInOut</li><li>0.28 {mx} EaseInOut</li><li>0.46 {mx} EaseIn</li><li>0.66 {mx} Step</li><li>0.84 {mx} EaseOut</li><li>1.42 {mx} EaseInOut</li><li>1.64 {mx} EaseInOut</li><li>2.1 {sx} EaseInOut</li></keys></li>
      <li><target>hand:left</target><channel>y</channel>
        <keys><li>0 {sy} EaseInOut</li><li>0.28 {under} EaseInOut</li><li>0.46 {under2} EaseIn</li><li>0.66 {low} Step</li><li>0.84 {low2} EaseOut</li><li>1.42 {under} EaseInOut</li><li>1.64 {under} EaseInOut</li><li>2.1 {sy} EaseInOut</li></keys></li>
      <li><target>hand:left</target><channel>visible</channel>
        <keys><li>0 1 Step</li><li>0.66 0 Step</li><li>0.84 1 Step</li></keys></li>
      <li><target>hand:right</target><channel>x</channel>
        <keys><li>0 {fx}</li><li>1.7 {fx} EaseInOut</li><li>1.98 {hx} EaseInOut</li><li>2.08 {hx} EaseInOut</li><li>2.34 {hxb} EaseOut</li><li>2.5 {hxb} EaseInOut</li><li>2.95 {fx}</li></keys></li>
      <li><target>hand:right</target><channel>y</channel>
        <keys><li>0 {fy}</li><li>1.7 {fy} EaseInOut</li><li>1.98 {hy} EaseInOut</li><li>2.34 {hy} EaseOut</li><li>2.5 {hy2} EaseInOut</li><li>2.95 {fy}</li></keys></li>
      <li><target>slot:magazine</target><channel>y</channel>
        <keys><li>0 0</li><li>0.46 0 EaseIn</li><li>0.66 {drop} Step</li><li>0.84 {drop} EaseOut</li><li>1.24 {near} EaseIn</li><li>1.42 0</li></keys></li>
      <li><target>slot:magazine</target><channel>visible</channel>
        <keys><li>0 1 Step</li><li>0.66 0 Step</li><li>0.84 1 Step</li></keys></li>
{work}
    </tracks>
    <events>
      <li><t>0.46</t><name>MagOut</name></li>
      <li><t>0.46</t><name>MagDrop</name></li>
      <li><t>1.42</t><name>MagIn</name></li>
      <li><t>1.42</t><name>Refill</name></li>
      <li><t>2.44</t><name>BoltRelease</name></li>
      <li><t>2.56</t><name>RoundChambered</name></li>
    </events>
  </Helodrace.ModernWar.ModularGraph.GraphWeaponAnimDef>
"""
    if spec.get("open_bolt"):
        # Open bolt: the handle draws the bolt back onto the sear and goes forward alone; the bolt stays back.
        work = ("      <li><target>pose</target><channel>handle</channel>\n"
                "        <keys><li>0 0</li><li>2.08 0 EaseInOut</li><li>2.34 1 Step</li><li>2.44 1 EaseIn</li><li>2.56 0</li></keys></li>\n"
                "      <li><target>pose</target><channel>carrier</channel>\n"
                "        <keys><li>0 0</li><li>2.08 0 EaseInOut</li><li>2.34 1</li><li>3.1 1</li></keys></li>")
    else:
        work = ("      <li><target>pose</target><channel>carrier</channel>\n"
                "        <keys><li>0 0</li><li>2.08 0 EaseInOut</li><li>2.34 1 Step</li><li>2.44 1 EaseIn</li><li>2.52 0.06</li><li>2.56 0</li></keys></li>")
    v = dict(work=work, f=spec.family, label=escape(spec["text"]["weapon_label"]), sx=round(sx), sy=round(sy), mx=round(mx),
             under=under, under2=under + up * 40, low=under + up * 260, low2=under + up * 300, fx=round(fx), fy=round(fy),
             hx=round(hx), hy=round(hy), hxb=round(hx - pull), hy2=round(hy + 17), drop=drop, near=round(drop * 0.2))
    header = ('<?xml version="1.0" encoding="utf-8"?>\n<!-- Generated by ArtSource/LegacyGraph/legacy_anim.py from '
              'anim_spec.json: the magazine goes straight down out of the well and back; an empty gun is then '
              'worked with the %s. Placeholder motion, made from a template; Docs/LegacyGunAnimation_AIGuide.md says how to '
              'replace it. -->\n<Defs>\n' % spec["text"].get("handle_name", "cocking handle"))
    return header + tactical.format(**v) + "\n" + empty.format(**v) + "</Defs>\n"


MANUAL_EN = {"bolt": "bolt worked", "lever": "lever worked", "pump": "slide worked"}
MANUAL_KO = {"bolt": "노리쇠 조작", "lever": "레버 조작", "pump": "펌프 조작"}


def _keys(pairs):
    return "".join("<li>%g %g%s</li>" % (t, v, (" " + e) if e else "") for t, v, e in pairs)


def _track(target, channel, pairs, pivot=None):
    return ("      <li><target>%s</target><channel>%s</channel>%s\n        <keys>%s</keys></li>\n"
            % (target, channel, "<pivot>%g,%g</pivot>" % pivot if pivot else "", _keys(pairs)))


def _rotate(p, pivot, deg):
    a = np.radians(deg)
    x, y = p[0] - pivot[0], p[1] - pivot[1]
    return (pivot[0] + x * np.cos(a) - y * np.sin(a), pivot[1] + x * np.sin(a) + y * np.cos(a))


def manual_anim_xml(spec, bore_y):
    """A manual gun's clips: Cycle (the action worked after each shot, the case thrown out at the end of the
    opening stroke) and Reload (rounds pushed in one at a time at the ``load`` point, the action opened first
    when ``open_to_load``)."""
    action = spec["action"]
    f, label = spec.family, escape(spec["text"]["weapon_label"])
    sx, sy = spec.pt("support_hand", bore_y)
    fx, fy = spec.pt("firing_hand", bore_y)
    ax, ay = spec.pt("action_hand", bore_y) if "action_hand" in spec["points_kra"] else (fx, fy)
    lx, ly = spec.pt("load", bore_y)
    travel = spec["travel_cm"] * PX_PER_CM
    hammer = bool(spec.motion_parts("Hammer"))
    # The hand works the part named "lever"; other Lever parts (a link and its trigger) turn on their own pivots.
    levers = sorted((n for n in spec.motion_parts("Lever") if not spec["parts"][n].get("rides")), key=lambda n: n != "lever")
    swing = spec["parts"][levers[0]]["swing"] if levers else 0.0
    pivot = spec.kra_to_canvas(spec["parts"][levers[0]]["pivot_kra"], bore_y) if levers else None
    R = lambda v: round(float(v), 1)

    # Cycle: 1 s of clip, stretched to the time between shots (repeaters only).
    cyc = ""
    eject = 0.0
    if not spec.cycles:
        pass
    elif action == "bolt":
        # Hand to the knob, lift, draw back (case out), push home, turn down, hand back to the grip.
        cyc += _track("hand:right", "x", [(0, R(fx), "EaseInOut"), (0.16, R(ax), "EaseInOut"), (0.3, R(ax), "EaseInOut"),
                                          (0.48, R(ax - travel), "EaseInOut"), (0.56, R(ax - travel), "EaseInOut"),
                                          (0.72, R(ax), "EaseInOut"), (0.82, R(ax), "EaseInOut"), (1, R(fx), "")])
        # a bolt traced turned open carries the knob up to its lifted point; otherwise the hand barely rises
        uy = spec.pt("action_hand_lifted", bore_y)[1] if "action_hand_lifted" in spec["points_kra"] else ay - 6
        cyc += _track("hand:right", "y", [(0, R(fy), "EaseInOut"), (0.16, R(ay), "EaseInOut"), (0.3, R(uy), "EaseInOut"),
                                          (0.72, R(uy), "EaseInOut"), (0.82, R(ay), "EaseInOut"), (1, R(fy), "")])
        cyc += _track("hand:left", "x", [(0, R(sx), "")])
        cyc += _track("hand:left", "y", [(0, R(sy), "")])
        cyc += _track("pose", "lift", [(0, 0, ""), (0.18, 0, "EaseInOut"), (0.3, 1, ""), (0.72, 1, "EaseInOut"), (0.82, 0, "")])
        cyc += _track("pose", "carrier", [(0, 0, ""), (0.3, 0, "EaseInOut"), (0.48, 1, ""), (0.56, 1, "EaseInOut"), (0.72, 0, "")])
        eject = 0.48
    elif action == "pump":
        # The support hand draws the slide back (case out) and drives it home; the hammer is cocked on the way back.
        cyc += _track("hand:left", "x", [(0, R(sx), ""), (0.12, R(sx), "EaseInOut"), (0.4, R(sx - travel), ""),
                                         (0.48, R(sx - travel), "EaseInOut"), (0.74, R(sx), "")])
        cyc += _track("hand:left", "y", [(0, R(sy), "")])
        cyc += _track("hand:right", "x", [(0, R(fx), "")])
        cyc += _track("hand:right", "y", [(0, R(fy), "")])
        cyc += _track("pose", "carrier", [(0, 0, ""), (0.12, 0, "EaseInOut"), (0.4, 1, ""), (0.48, 1, "EaseInOut"), (0.74, 0, "")])
        eject = 0.4
    else:
        # The firing hand throws the lever forward in its loop (case out) and pulls it back.
        steps = [0, 0.1, 0.2, 0.3, 0.38, 0.46, 0.54, 0.62, 0.7, 0.8]
        throw = lambda t: 0.0 if t <= 0.08 else 1.0 if 0.38 <= t <= 0.46 else (
            (t - 0.08) / 0.3 if t < 0.38 else max(0.0, 1 - (t - 0.46) / 0.3))
        pts = [(t, _rotate((ax, ay), pivot, throw(t) * swing)) for t in steps]
        cyc += _track("hand:right", "x", [(0, R(fx), "EaseInOut"), (0.06, R(ax), "")] + [(t, R(p[0]), "") for t, p in pts if t >= 0.1]
                      + [(0.9, R(ax), "EaseInOut"), (1, R(fx), "")])
        cyc += _track("hand:right", "y", [(0, R(fy), "EaseInOut"), (0.06, R(ay), "")] + [(t, R(p[1]), "") for t, p in pts if t >= 0.1]
                      + [(0.9, R(ay), "EaseInOut"), (1, R(fy), "")])
        cyc += _track("hand:left", "x", [(0, R(sx), "")])
        cyc += _track("hand:left", "y", [(0, R(sy), "")])
        cyc += _track("pose", "lever", [(0, 0, ""), (0.08, 0, "EaseInOut"), (0.38, 1, ""), (0.46, 1, "EaseInOut"), (0.76, 0, "")])
        if spec.bolt_part():
            cyc += _track("pose", "carrier", [(0, 0, ""), (0.08, 0, "EaseInOut"), (0.38, 1, ""), (0.46, 1, "EaseInOut"), (0.76, 0, "")])
        eject = 0.38
    if hammer and spec.cycles:
        # Down from the shot until the action cocks it.
        cyc += _track("pose", "hammer", [(0, 38, ""), (0.1, 38, "EaseIn"), (eject, 0, "")])
    cyc += _track("weapon", "rot", [(0, 0, "EaseInOut"), (eject, -2, "EaseInOut"), (1, 0, "")])
    cycle = "" if not spec.cycles else ("  <%sGraphWeaponAnimDef>\n    <defName>HDGA_%s_Cycle</defName>\n    <label>%s %s</label>\n"
             "    <family>%s</family>\n    <kind>Cycle</kind>\n    <length>1</length>\n    <tracks>\n%s    </tracks>\n"
             "    <events>\n      <li><t>%g</t><name>Eject</name></li>\n    </events>\n  </%sGraphWeaponAnimDef>\n"
             % (GRAPH_NS, f, label, MANUAL_EN.get(action, ""), f, cyc, eject, GRAPH_NS))

    # Reload: the clip's time follows how full the magazine is (CompPersonalMagazine.ReloadProgress), so its keys
    # run over 0..1 of the reload and the length is 1.
    reload = ("  <%sGraphWeaponAnimDef>\n    <defName>HDGA_%s_Reload</defName>\n    <label>%s loading</label>\n"
              "    <family>%s</family>\n    <kind>Reload</kind>\n    <length>1</length>\n    <tracks>\n%s    </tracks>\n%s"
              "  </%sGraphWeaponAnimDef>\n" % (GRAPH_NS, f, label, f, reload_tracks(spec, bore_y), reload_events(spec), GRAPH_NS))
    header = ('<?xml version="1.0" encoding="utf-8"?>\n<!-- Generated by ArtSource/LegacyGraph/legacy_anim.py from '
              'anim_spec.json: %s. Placeholder motion, made from a template; Docs/LegacyGunAnimation_AIGuide.md says how '
              'to replace it. -->\n<Defs>\n' % ACTION_NOTE[action])
    return header + (cycle + "\n" if spec.cycles else "") + reload + "</Defs>\n"


ACTION_NOTE = {
    "bolt": "the bolt action worked after each shot, and the gun loaded through the open action",
    "lever": "the lever action worked after each shot, and the gun loaded a round at a time",
    "pump": "the slide worked after each shot, and the gun loaded a round at a time",
    "breech": "a single shot: the breech opened, the case thrown out and a round pushed in for every shot",
    "muzzle": "a single shot: a cartridge rammed down the muzzle for every shot",
}


def _round_pushes(hx, hy, rx, ry, rv, pts, R):
    """Hand and loose-round keys for pushes from below the load point: each push brings a round up (visible
    from the pouch), presses it in, and comes back empty. ``pts`` is [(t0, t_in, t_back, (lx, ly), rot)]."""
    for t0, t_in, t_back, (lx, ly), _ in pts:
        hx += [(R3(t0), R(lx), "EaseIn"), (R3(t_in), R(lx), "EaseOut"), (R3(t_back), R(lx), "")]
        hy += [(R3(t0), R(ly + 40), "EaseIn"), (R3(t_in), R(ly + 4), "EaseOut"), (R3(t_back), R(ly + 40), "")]
        rx += [(R3(t0), R(lx), "EaseIn"), (R3(t_in), R(lx), "")]
        ry += [(R3(t0), R(ly + 34), "EaseIn"), (R3(t_in), R(ly - 2), "")]
        rv += [(R3(t0), 1, "Step"), (R3(t_in), 0, "Step")]


def reload_tracks(spec, bore_y):
    """Placeholder loading motion (rough on purpose): the gun tilted toward the shooter, the action opened when it
    must be, the right hand bringing rounds (drawn in the hand, ``hand:round``) to the load point."""
    action = spec["action"]
    R = lambda v: round(float(v), 1)
    sx, sy = spec.pt("support_hand", bore_y)
    fx, fy = spec.pt("firing_hand", bore_y)
    lx, ly = spec.pt("load", bore_y)
    hx, hy, rx, ry, rv = [(0, R(fx), "EaseInOut")], [(0, R(fy), "EaseInOut")], [(0, R(lx), "")], [(0, R(ly + 34), "")], [(0, 0, "Step")]
    out = ""
    if action == "muzzle":
        # Muzzle up, the cartridge into the muzzle, the ramrod drawn, driven down and put back, the hammer cocked.
        mx, my = spec.pt("muzzle", bore_y)
        hx += [(0.12, R(mx - 20), "EaseInOut"), (0.3, R(mx + 4), "EaseInOut"), (0.36, R(mx + 4), "EaseInOut"),
               (0.44, R(mx - 120), "EaseInOut"), (0.62, R(mx - 120), "EaseInOut"), (0.8, R(mx - 160), "EaseInOut"), (1, R(fx), "")]
        hy += [(0.12, R(my - 30), "EaseInOut"), (0.3, R(my - 6), ""), (0.44, R(my + 24), ""), (0.8, R(my + 24), "EaseInOut"), (1, R(fy), "")]
        rx += [(0.12, R(mx - 20), "EaseInOut"), (0.3, R(mx + 4), "")]
        ry += [(0.12, R(my - 36), "EaseInOut"), (0.3, R(my - 8), "")]
        rv += [(0.12, 1, "Step"), (0.31, 0, "Step")]
        out += _track("hand:round", "rot", [(0, -90, "")])
        rod = 0.8 * (mx - spec.pt("magwell", bore_y)[0])
        out += _track("slot:magazine", "x", [(0, 0, ""), (0.36, 0, "EaseInOut"), (0.44, R(rod), "EaseInOut"), (0.5, R(rod), "EaseInOut"),
                                              (0.6, 0, "EaseInOut"), (0.66, R(rod * 0.3), "EaseInOut"), (0.72, 0, "")])
        out += _track("weapon", "rot", [(0, 0, "EaseOut"), (0.1, -55, ""), (0.82, -55, "EaseInOut"), (0.95, 0, "")])
        if spec.motion_parts("Hammer"):
            out += _track("pose", "hammer", [(0, 38, ""), (0.84, 38, "EaseInOut"), (0.92, 0, "")])
    elif action == "breech":
        # Hammer to half cock, the block thrown open (the case out), a round pushed into the chamber, the block shut.
        hx += [(0.08, R(lx - 30), "EaseInOut")]
        hy += [(0.08, R(ly - 20), "EaseInOut")]
        _round_pushes(hx, hy, rx, ry, rv, [(0.42, 0.62, 0.7, (lx, ly), 0)], R)
        hx += [(0.78, R(lx - 30), "EaseInOut"), (1, R(fx), "")]
        hy += [(0.78, R(ly - 20), "EaseInOut"), (1, R(fy), "")]
        out += _track("pose", "lever", [(0, 0, ""), (0.12, 0, "EaseOut"), (0.24, 1, ""), (0.72, 1, "EaseIn"), (0.82, 0, "")])
        if spec.motion_parts("Hammer"):
            out += _track("pose", "hammer", [(0, 38, ""), (0.04, 38, "EaseInOut"), (0.1, 20, ""), (0.84, 20, "EaseInOut"), (0.92, 0, "")])
        out += _track("weapon", "rot", [(0, 0, "EaseOut"), (0.06, -8, ""), (0.94, -8, "EaseInOut"), (1, 0, "")])
        out += _track("weapon", "y", [(0, 0, "EaseOut"), (0.06, -10, ""), (0.94, -10, "EaseInOut"), (1, 0, "")])
    else:
        opened = spec.get("open_to_load", False)
        start, end = (0.12, 0.86) if opened else (0.06, 0.94)
        n = 1 if spec.get("stripper") else max(1, min(int(spec["capacity"]), 6))
        step = (end - start) / n
        hx.append((start, R(lx), ""))
        hy.append((start, R(ly + 40), ""))
        _round_pushes(hx, hy, rx, ry, rv, [(start + i * step + step * 0.05, start + i * step + step * 0.45,
                                            start + i * step + step * 0.75, (lx, ly), 0) for i in range(n)], R)
        hx.append((1, R(fx), ""))
        hy.append((1, R(fy), ""))
        out += _track("weapon", "rot", [(0, 0, "EaseOut"), (0.06, -8, ""), (0.94, -8, "EaseInOut"), (1, 0, "")])
        out += _track("weapon", "y", [(0, 0, "EaseOut"), (0.06, -10, ""), (0.94, -10, "EaseInOut"), (1, 0, "")])
        if opened:
            if action == "bolt":
                out += _track("pose", "lift", [(0, 0, ""), (0.04, 0, "EaseInOut"), (0.07, 1, ""), (0.9, 1, "EaseInOut"), (0.96, 0, "")])
                out += _track("pose", "carrier", [(0, 0, ""), (0.07, 0, "EaseInOut"), (0.11, 1, ""), (0.86, 1, "EaseInOut"), (0.9, 0, "")])
            elif action == "lever":
                out += _track("pose", "lever", [(0, 0, ""), (0.04, 0, "EaseInOut"), (0.11, 1, ""), (0.88, 1, "EaseInOut"), (0.96, 0, "")])
                if spec.bolt_part():
                    # The lever holds the bolt back, so the action stays open while the rounds go in.
                    out += _track("pose", "carrier", [(0, 0, ""), (0.04, 0, "EaseInOut"), (0.11, 1, ""), (0.88, 1, "EaseInOut"), (0.96, 0, "")])
            else:
                out += _track("pose", "carrier", [(0, 0, ""), (0.04, 0, "EaseInOut"), (0.11, 1, ""), (0.88, 1, "EaseInOut"), (0.96, 0, "")])
    tracks = _track("hand:right", "x", hx) + _track("hand:right", "y", hy)
    tracks += _track("hand:left", "x", [(0, R(sx), "")]) + _track("hand:left", "y", [(0, R(sy), "")])
    if spec.get("rounds"):
        tracks += _track("hand:round", "x", rx) + _track("hand:round", "y", ry) + _track("hand:round", "visible", rv)
    return tracks + out


def reload_events(spec):
    """A breech opened to load throws out the fired case."""
    if spec["action"] == "breech":
        return "    <events>\n      <li><t>0.24</t><name>Eject</name></li>\n    </events>\n"
    return ""


def R3(v):
    return round(float(v), 3)


def write_icon(spec, manifest, tex_dir, order):
    from PIL import Image
    w, h = spec_canvas(spec)
    # a traced drawing's canvas can be larger than the legacy span's (a bipod below, a flash hider ahead):
    # cover every placed texture, or the gun is cut and the icon's scale no longer matches the game's picture
    w = max([w] + [manifest[k]["x"] + manifest[k]["w"] for k in order])
    h = max([h] + [manifest[k]["y"] + manifest[k]["h"] for k in order])
    canvas = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    for key in order:
        e = manifest[key]
        canvas.alpha_composite(Image.open(os.path.join(tex_dir, e["file"])).convert("RGBA"), (e["x"], e["y"]))
    gun = canvas.crop(canvas.getchannel("A").getbbox())
    # The game's picture of the gun (GraphWeaponImage) is 0.4 item-texture px per canvas px, shrunk to fit one
    # cell when the gun and its outline (16 / 0.4 canvas px, plus 2) are longer than a cell; the icon matches it.
    size_cells = max(1.0, (max(gun.width, gun.height) + 2 * (16 / 0.4 + 2)) * 0.4 / 1024)
    scale = 0.4 / size_cells
    gun = gun.resize((round(gun.width * scale), round(gun.height * scale)), Image.LANCZOS)
    icon = Image.new("RGBA", (1024, 1024), (0, 0, 0, 0))
    icon.alpha_composite(gun, ((1024 - gun.width) // 2, (1024 - gun.height) // 2))
    icon.save(os.path.join(tex_dir, "HDG_%s_Assembled.png" % spec.family), optimize=True)


def spec_canvas(spec):
    with open(family_paths(spec.family)["dimensions"], encoding="utf-8") as f:
        return tuple(json.load(f)["canvas_px"])


def remove_patch_ops(path, weapon):
    """Drop the patch operations that target only this gun (and a comment line right above each)."""
    text = open(path, encoding="utf-8", newline="").read()
    pat = re.compile(r'(?:[ \t]*<!--[^\n]*-->\r?\n)?[ \t]*<Operation[^>]*>(?:(?!</Operation>).)*?defName="%s"\](?:(?!</Operation>).)*?</Operation>[ \t]*\r?\n' % weapon, re.S)
    out, n = pat.subn("", text)
    if n:
        open(path, "w", encoding="utf-8", newline="").write(out)
    return n


def move_korean_thingdef(weapon, target):
    folder = os.path.join(KOREAN, "ThingDef")
    lines = []
    for name in sorted(os.listdir(folder)):
        path = os.path.join(folder, name)
        if os.path.abspath(path) == os.path.abspath(target):
            continue
        text = open(path, encoding="utf-8", newline="").read()
        keep, moved = [], []
        for line in text.splitlines(keepends=True):
            (moved if "<%s." % weapon in line else keep).append(line)
        if moved:
            open(path, "w", encoding="utf-8", newline="").write("".join(keep))
            lines += [m.rstrip("\r\n") for m in moved]
    return lines


def write_text(path, text):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="") as f:
        f.write(text)


def defs(family):
    spec = Spec(family)
    paths = family_paths(family)
    with open(paths["manifest"], encoding="utf-8") as f:
        manifest = json.load(f)["parts"]
    with open(paths["dimensions"], encoding="utf-8") as f:
        dims = json.load(f)
    bore_y = dims["datums"]["BORE_Y"]
    # every drawn part, the lifted bolt too (the default assembly leaves it out: at rest the bolt is closed)
    order = [spec.key(n) for n in spec.order()]
    t = spec["text"]
    fire = gunfire(spec)
    tex = "Weapons/ModularGraph/%s/" % family
    out_dir = os.path.join(REPO, spec["out_dir"])

    layer_value, below, above = {}, 1, 11
    for i, key in enumerate(order):
        name = key[len("g_%s_" % spec.fam):]
        if name in spec.get("layers", {}):
            layer_value[name] = spec["layers"][name]
        elif spec.get("order"):
            layer_value[name] = i + 1
        elif name == "body":
            layer_value[name] = 10
        elif spec["parts"][name].get("z") == "below":
            layer_value[name] = below
            below += 1
        else:
            layer_value[name] = above
            above += 1
    m = spec.matrix(bore_y)
    body_layers, lifted_layers = [], []
    for key in order:
        name = key[len("g_%s_" % spec.fam):]
        if name == "magazine":
            continue
        p = spec["parts"].get(name, {})
        pivot = None
        if p.get("pivot_kra"):
            pivot = spec.kra_to_canvas(p["pivot_kra"], bore_y)
        if p.get("lifted"):
            # drawn in place of the closed bolt once lifted, back with the carrier (GraphWeaponPartDef.liftedLayers)
            lifted_layers.append(L(key, name, "BoltCarrier"))
            continue
        body_layers.append(L(key, name, p.get("motion"), pivot, swing=p.get("swing")))
    weapon_mass = spec["mass_kg"]
    mag_kg = spec.get("magazine_kg", 0.3)
    body = dict(
        defName="HDG_%s_Body" % family,
        slot="receiver",
        actsAs=spec.get("acts_as", ["bolt", "trigger_group", "barrel", "stock", "pistol_grip", "handguard"]),
        required=True,
        massKg=round(weapon_mass - mag_kg, 2),
        burst=spec["burst"],
        barrelLengthInches=float(fire["barrelInches"]),
        label=t["body_label"],
        description=t["body_desc"],
        layers=body_layers,
        liftedLayers=lifted_layers,
        sockets=[S("%s_magwell" % spec.fam, spec.pt("magwell", bore_y))],
        ejectionPort=spec.pt("ejection_port", bore_y),
        # The round in the chamber: on the bore line under the ejection port (points_kra "chamber" when given).
        chamberRound=spec.pt("chamber", bore_y) if "chamber" in spec["points_kra"] else (spec.pt("ejection_port", bore_y)[0], bore_y),
        muzzle=spec.pt("muzzle", bore_y),
        sight="IronFront",
        ironPair=True,
        firingHand=spec.pt("firing_hand", bore_y),
        internalStats=dict(aimStability=1.0),
    )
    if spec["action"] == "gas":
        body.update(gasSystem=True, gasDrive=1.0, bufferMass=1.0)
    elif spec["action"] == "blowback":
        body.update(blowback=True)
    # A manual action has neither: it fires single shots and a Cycle clip works it after each one.
    if spec.get("open_bolt"):
        body["openBolt"] = True
    if spec["kind"] != "pistol":
        body["stock"] = dict(adjustable=False, retractedSupport=0.9, extendedSupport=0.9,
                             retractedLengthMeters=0.3, extendedLengthMeters=0.3)
    md = muzzle_device(fire)
    if md:
        body["muzzleDevice"] = md
    magazine = dict(
        defName="HDG_%s_Magazine" % family,
        slot="magazine",
        massKg=mag_kg,
        capacity=spec["capacity"],
        # The top round: just under the magazine well (points_kra "top_round" when given).
        magazineRound=spec.pt("top_round", bore_y) if "top_round" in spec["points_kra"]
        else (spec.pt("magwell", bore_y)[0], round(spec.pt("magwell", bore_y)[1] + 0.8 * PX_PER_CM, 1)),
        label=t["mag_label"],
        description=t["mag_desc"],
        layers=[] if spec.get("magazine_stack", {}).get("link") else [L(spec.key("magazine"), "magazine")],
        extraXml=stack_xml(spec),
        parents=[P("%s_magwell" % spec.fam, spec.pt("magwell", bore_y), True)],
    )
    write_parts_xml([body, magazine], manifest, out=os.path.join(out_dir, "GraphParts_%s.xml" % family), tex=tex,
                    family=family, layer_order=layer_value, generator="ArtSource/LegacyGraph/legacy_anim.py")
    # the item picture shows the gun at rest: the closed bolt, not its lifted image
    write_icon(spec, manifest, paths["tex_dir"], [spec.key(n) for n in spec.order()
                                                     if n not in spec.lifted_parts() and not (n == "magazine" and not magazine["layers"])])

    # The legacy ThingDef: out of its file, into the graph file with the frame.
    def_path = os.path.join(REPO, spec["def_file"])
    text = open(def_path, encoding="utf-8", newline="").read()
    graph_path = os.path.join(out_dir, "GraphWeapons_%s.xml" % family)
    if "<defName>%s</defName>" % spec["weapon"] in text:
        a, b = legacy_block(text, spec["weapon"])
        block = text[a:b]
        start = text.rfind("\n", 0, a) + 1
        end = b
        while end < len(text) and text[end] in "\r\n":
            end += 1
        rest = text[:start] + text[end:]
        label = re.search(r"<label>([^<]+)</label>", block).group(1)
        thing = graph_thingdef(block.replace("\r\n", "\n"), spec, tex + "HDG_%s_Assembled" % family)
        # The legacy file loses the ThingDef only once its graph copy is made.
        open(def_path, "w", encoding="utf-8", newline="").write(rest)
        write_text(graph_path, '<?xml version="1.0" encoding="utf-8"?>\n<!-- %s: animation-only graph gun '
                   '(Docs/ModularWeapon_LegacyConversion_ShapeIntent.md Step 5). The ThingDef keeps the legacy stats; '
                   'the frame gives the gunfire, rate and moving parts. -->\n<Defs>\n  %s\n\n%s\n</Defs>\n'
                   % (escape(label), thing, frame_xml(spec, label, bore_y, fire)))
    elif os.path.exists(graph_path):
        # Converted before: the ThingDef stays as it is and the frame is written again.
        text = open(graph_path, encoding="utf-8", newline="").read()
        a = text.index("  <%sGraphWeaponFrameDef>" % GRAPH_NS)
        b = text.index("</%sGraphWeaponFrameDef>" % GRAPH_NS) + len("</%sGraphWeaponFrameDef>" % GRAPH_NS)
        label = unescape(re.search(r"<label>([^<]+)</label>", text[a:b]).group(1))
        write_text(graph_path, text[:a] + frame_xml(spec, label, bore_y, fire) + text[b:])
    # A manual gun keeps its personal-magazine settings: the time between shots its action takes and loading one
    # round at a time.
    for patch in ("ProceduralGunfire.xml",) if spec.manual else ("ProceduralGunfire.xml", "PersonalMagazines.xml"):
        remove_patch_ops(os.path.join(REPO, "Patches", patch), spec["weapon"])

    # Clips made to replace the placeholders (Docs/LegacyGunAnimation_AIGuide.md) drop the "Placeholder motion"
    # header and are kept.
    anim_file = os.path.join(out_dir, "Animations", "GraphAnims_%s.xml" % family)
    if os.path.exists(anim_file) and "Placeholder motion" not in open(anim_file, encoding="utf-8").read(400):
        print("%s: %s has finished clips; left as it is" % (family, os.path.relpath(anim_file, REPO)))
    else:
        write_text(anim_file, manual_anim_xml(spec, bore_y) if spec.manual else anim_xml(spec, bore_y, manifest))

    pre = '<?xml version="1.0" encoding="utf-8"?>\n<LanguageData>\n'
    write_text(os.path.join(KOREAN, GRAPH_NS + "GraphWeaponPartDef", "GraphParts_%s.xml" % family), pre +
               "  <HDG_{f}_Body.label>{a}</HDG_{f}_Body.label>\n  <HDG_{f}_Body.description>{b}</HDG_{f}_Body.description>\n\n"
               "  <HDG_{f}_Magazine.label>{c}</HDG_{f}_Magazine.label>\n  <HDG_{f}_Magazine.description>{d}</HDG_{f}_Magazine.description>\n"
               .format(f=family, a=escape(t["ko_body_label"]), b=escape(t["ko_body_desc"]), c=escape(t["ko_mag_label"]),
                       d=escape(t["ko_mag_desc"])) + "</LanguageData>\n")
    write_text(os.path.join(KOREAN, GRAPH_NS + "GraphWeaponFrameDef", "GraphWeapons_%s.xml" % family), pre +
               "  <HDG_Frame_%s.label>%s</HDG_Frame_%s.label>\n</LanguageData>\n" % (family, escape(t["ko_weapon_label"]), family))
    if spec.manual:
        anim_ko = (("  <HDGA_{f}_Cycle.label>{n} {c}</HDGA_{f}_Cycle.label>\n" if spec.cycles else "")
                   + "  <HDGA_{f}_Reload.label>{n} 장전</HDGA_{f}_Reload.label>\n")
    else:
        anim_ko = ("  <HDGA_{f}_ReloadTactical.label>{n} 탄창 교환</HDGA_{f}_ReloadTactical.label>\n"
                   "  <HDGA_{f}_ReloadEmpty.label>{n} 공탄 재장전</HDGA_{f}_ReloadEmpty.label>\n")
    write_text(os.path.join(KOREAN, GRAPH_NS + "GraphWeaponAnimDef", "GraphAnims_%s.xml" % family), pre +
               anim_ko.format(f=family, n=escape(t["ko_weapon_label"]), c=MANUAL_KO.get(spec["action"], "")) + "</LanguageData>\n")
    ko_thing = os.path.join(KOREAN, "ThingDef", "GraphWeapons_%s.xml" % family)
    moved = move_korean_thingdef(spec["weapon"], ko_thing)
    if moved:
        write_text(ko_thing, pre + "\n".join(moved) + "\n</LanguageData>\n")
    print("%s: Defs, icon, animations and translations written; %d Korean ThingDef lines moved" % (family, len(moved)))


# ---------------------------------------------------------------- brief (for drawing new clips)

BRIEF_DIR = os.path.join(REPO, "Docs", "LegacyGunAnimation")
POSE_CHANNEL = {   # part motion -> the pose channel that moves it, and its unit
    "BoltCarrier": ("carrier", "0..1 of the carrier travel, drawn back (toward -x)"),
    "BoltHandle": ("lift", "0..1 of the swing, turned about the pivot; then moves back with `carrier`"),
    "Trigger": ("trigger", "degrees about the pivot (about 0..12)"),
    "Hammer": ("hammer", "0 cocked .. 38 fallen, degrees about the pivot"),
    "Lever": ("lever", "0..1 of the swing, about the pivot"),
}
POINT_NOTES = {
    "muzzle": "bore at the muzzle", "ejection_port": "where fired cases leave", "magwell": "magazine seat",
    "firing_hand": "right hand on the grip, at rest", "support_hand": "left hand under the fore-end, at rest",
    "handle": "what the right hand grips to work the action", "action_hand": "right hand working the action",
    "action_hand_lifted": "right hand on the knob of the bolt turned open",
    "load": "where rounds are pushed in",
}


def _defs_file(pattern):
    import glob
    found = glob.glob(os.path.join(REPO, "Defs", "*", "ModularGraph", pattern)) + \
        glob.glob(os.path.join(REPO, "Defs", "*", "ModularGraph", "Animations", pattern))
    return found[0] if found else None


def brief(family):
    from PIL import Image, ImageDraw, ImageFont
    spec = Spec(family)
    paths = family_paths(family)
    with open(paths["manifest"], encoding="utf-8") as f:
        manifest = json.load(f)
    with open(paths["dimensions"], encoding="utf-8") as f:
        dims = json.load(f)
    bore_y = dims["datums"]["BORE_Y"]
    cw, ch = manifest["canvas_px"]
    tex = "Weapons/ModularGraph/%s/" % family
    frame_path = _defs_file("GraphWeapons_%s.xml" % family)
    anim_path = _defs_file("GraphAnims_%s.xml" % family)
    label = spec["text"]["weapon_label"]
    rel = lambda q: os.path.relpath(q, REPO).replace("\\", "/") if q else "-"

    points = {k: spec.pt(k, bore_y) for k in spec["points_kra"]}
    rows, boxes, pivots = [], [], []
    for key in dims["assemblies"]["default"]:
        name = key[len("g_%s_" % spec.fam):]
        m = manifest["parts"][key]
        p = spec["parts"].get(name, {})
        motion = p.get("motion", "")
        channel = ""
        if motion in POSE_CHANNEL:
            channel = "`pose` `%s`: %s" % POSE_CHANNEL[motion]
        elif name == "magazine":
            channel = "`slot:magazine` x, y, rot, visible" + (" (built in: moved only for show)" if p.get("fixed") else "")
        pivot = ""
        if p.get("pivot_kra"):
            px, py = spec.kra_to_canvas(p["pivot_kra"], bore_y)
            pivot = "%.1f, %.1f" % (px, py)
            pivots.append((name, px, py))
        extra = ("swing %g deg" % p["swing"]) if p.get("swing") else ""
        if motion == "BoltCarrier":
            extra = "travel %.1f px (%.2f cm)" % (spec["travel_cm"] * PX_PER_CM, spec["travel_cm"])
        rows.append("| %s | `%s%s` | %d, %d, %d, %d | %s | %s | %s | %s |" % (
            name, tex, m["file"][:-4], m["x"], m["y"], m["w"], m["h"], motion or "fixed", channel or "-", pivot or "-", extra or "-"))
        boxes.append((name, m["x"], m["y"], m["w"], m["h"], bool(motion) or name == "magazine"))

    rounds = []
    for r in spec.get("rounds", []):
        size, rect = load_round(r["tex"])
        rounds.append("| %s | `%s` | %.1f x %.1f |" % (r["projectile"], r["tex"], size[0], size[1]))

    clips = []
    if anim_path:
        text = open(anim_path, encoding="utf-8").read()
        for block in re.findall(r"<defName>(.*?)</defName>.*?<kind>(.*?)</kind>.*?<length>(.*?)</length>(.*?)</tracks>", text, re.S):
            tracks = sorted(set(re.findall(r"<target>(.*?)</target><channel>(.*?)</channel>", block[3])))
            clips.append("| %s | %s | %s | %s |" % (block[0], block[1], block[2], ", ".join("%s %s" % t for t in tracks)))

    action = spec.get("action", "gas")
    manual = spec.manual
    need = []
    if manual:
        if spec.cycles:
            need.append("- **Cycle** (`kind` Cycle, keys over 0..1, length 1): work the %s after each shot. One `Eject` event at the moment the case leaves." % action)
        need.append("- **Reload** (`kind` Reload, keys over 0..1 of the whole reload, length 1): %s. Show `hand:round` (visible 1) while each round travels from the hand to `load`, and hide it when it goes in." % (
            "push %d rounds in one at a time" % spec["capacity"] if spec["capacity"] > 1 and not spec.get("stripper")
            else "one stripper clip pushed in" if spec.get("stripper") else "load the single round"))
    else:
        need.append("- **ReloadTactical** (`kind` Reload, `variant` Tactical, seconds, about 2.6): magazine out (`MagOut`), fresh magazine in (`MagIn`); the bolt stays forward.")
        need.append("- **ReloadEmpty** (`kind` Reload, `variant` Empty, seconds, about 3.1): as above, then the bolt or charging handle worked (`BoltRelease`, `RoundChambered`).")
    need.append("- Optional: **Draft** (once on drafting) and **Idle** (`weight`, fidgets now and then), in seconds.")

    lines = [
        "# %s (%s)" % (label, family), "",
        "Generated by `python -I ArtSource/LegacyGraph/legacy_anim.py brief %s`; do not edit by hand. "
        "Format and rules: [LegacyGunAnimation_AIGuide.md](../LegacyGunAnimation_AIGuide.md). Picture: [%s.png](%s.png)." % (family, family, family), "",
        "- Action: **%s**, %d round%s, %s." % (action, spec["capacity"], "" if spec["capacity"] == 1 else "s",
                                             "loaded through the gun" if spec["parts"].get("magazine", {}).get("fixed") else "detachable magazine"),
        "- Canvas: **%d x %d px**, %.4f px per cm; x right toward the muzzle, y down. Bore line y = **%.1f**." % (cw, ch, PX_PER_CM, bore_y),
        "- Frame: `%s`. Clips: `%s`." % (rel(frame_path), rel(anim_path)), "",
        "## Points (canvas px)", "", "| point | x, y | meaning |", "|---|---|---|",
    ]
    lines += ["| %s | %.1f, %.1f | %s |" % (k, x, y, POINT_NOTES.get(k, "")) for k, (x, y) in points.items()]
    lines += ["", "## Parts (drawn bottom to top)", "",
              "Box is the texture's place on the canvas: left, top, width, height.", "",
              "| part | texture | box | motion | moved by | pivot | range |", "|---|---|---|---|---|---|---|"] + rows
    if rounds:
        lines += ["", "## Loose round in the hand (`hand:round`)", "",
                  "Drawn at x, y (its centre), rot 0 lies it tip forward (toward +x); rot -90 stands it tip up. The kind loaded picks the texture.", "",
                  "| projectile | texture | size on canvas, as the picture stands tip up (w x h px) |", "|---|---|---|"] + rounds
    lines += ["", "## Clips now (placeholders)", "", "| defName | kind | length | tracks |", "|---|---|---|---|"] + clips
    lines += ["", "## Clips needed", ""] + need + [""]
    os.makedirs(BRIEF_DIR, exist_ok=True)
    write_text(os.path.join(BRIEF_DIR, family + ".md"), "\n".join(lines))

    # The labelled picture: the assembled gun, a 100 px grid in canvas units, part boxes, points and pivots.
    gun = Image.new("RGBA", (cw, ch))
    for key in dims["assemblies"]["default"]:
        m = manifest["parts"][key]
        part = Image.open(os.path.join(paths["tex_dir"], m["file"])).convert("RGBA")
        gun.alpha_composite(part.resize((m["w"], m["h"])) if part.size != (m["w"], m["h"]) else part, (m["x"], m["y"]))
    scale = min(1.0, 2400.0 / cw)
    pad = 60
    W, H = int(cw * scale) + 2 * pad, int(ch * scale) + 2 * pad
    img = Image.new("RGBA", (W, H), (236, 236, 230, 255))
    img.alpha_composite(gun.resize((int(cw * scale), int(ch * scale))), (pad, pad))
    d = ImageDraw.Draw(img)
    try:
        font = ImageFont.truetype("arial.ttf", 15)
    except OSError:
        font = ImageFont.load_default()
    S = lambda x, y: (pad + x * scale, pad + y * scale)
    for gx in range(0, cw + 1, 100):
        X = S(gx, 0)[0]
        d.line([(X, pad), (X, H - pad)], fill=(0, 0, 0, 28 if gx % 500 else 70))
        if gx % 500 == 0:
            d.text((X + 2, 4), str(gx), fill=(0, 0, 0, 255), font=font)
    for gy in range(0, ch + 1, 100):
        Y = S(0, gy)[1]
        d.line([(pad, Y), (W - pad, Y)], fill=(0, 0, 0, 28 if gy % 500 else 70))
        d.text((4, Y - 8), str(gy), fill=(0, 0, 0, 255), font=font)
    d.line([S(0, bore_y), S(cw, bore_y)], fill=(40, 90, 220, 160), width=1)
    for name, x, y, w, h, moving in boxes:
        if name == "body":
            continue
        col = (220, 40, 40, 255) if moving else (120, 120, 120, 255)
        d.rectangle([S(x, y), S(x + w, y + h)], outline=col, width=2)
        if moving:
            d.text(S(x + 2, y - 18 / scale), name, fill=col, font=font, stroke_width=2, stroke_fill=(255, 255, 255, 255))
    for name, x, y in pivots:
        X, Y = S(x, y)
        d.line([(X - 7, Y), (X + 7, Y)], fill=(220, 40, 40, 255), width=2)
        d.line([(X, Y - 7), (X, Y + 7)], fill=(220, 40, 40, 255), width=2)
    spots = {}
    for k, (x, y) in points.items():
        spots.setdefault((round(x), round(y)), []).append(k)
    for (x, y), names in spots.items():
        X, Y = S(x, y)
        d.ellipse([X - 5, Y - 5, X + 5, Y + 5], fill=(20, 150, 60, 255))
        d.text((X + 7, Y + 3), "%s %d,%d" % ("/".join(names), x, y), fill=(10, 100, 40, 255), font=font, stroke_width=2, stroke_fill=(255, 255, 255, 255))
    img.convert("RGB").save(os.path.join(BRIEF_DIR, family + ".png"))
    print("%s: Docs/LegacyGunAnimation/%s.md and .png written" % (family, family))


if __name__ == "__main__":
    if len(sys.argv) != 3 or sys.argv[1] not in ("art", "defs", "brief"):
        raise SystemExit(__doc__)
    if sys.argv[1] == "art":
        sys.exit(1 if art(sys.argv[2]) else 0)
    if sys.argv[1] == "brief":
        brief(sys.argv[2])
        sys.exit(0)
    defs(sys.argv[2])
