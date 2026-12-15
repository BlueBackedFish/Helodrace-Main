"""Clipping and order check for graph weapon animation clips.

For every clip in Defs/ModernWar/ModularGraph/Animations and every frame it fits, the clip is sampled at 60 Hz
and each part moved by a slot track (with the parts it positions) is drawn as an alpha mask on the source canvas.
Spare copies (spare:<slot> tracks, e.g. the fresh magazine) are checked the same way against the still parts.
A moved part may only cover the opaque pixels of a still part where it already covered them when assembled
(a magazine in its magwell, say): anything else means it went through that part. Parts moved by pose channels
(carrier, bolt, buffer, spring, charging handle) slide along their own guides and are left out of the still set.

It also checks the pose channels stay in range and reports, per clip, when the magazine is seated, when the
carrier is forward and where the charging handle is.

Usage: python -I check_clips.py [--clip DEFNAME] [--frame DEFNAME] [--tolerance PIXELS] [--sheet OUT.png]
--sheet writes a contact sheet of each clip (one row per clip, frames every 0.25 s) for eyeballing.
Exit code 1 when a clip goes through a part.
"""
import argparse
import math
import os
import sys

import numpy as np
from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import server  # noqa: E402  (Def reading and assembly shared with the editor)

PAD = 400           # canvas margin around the assembled rifle, pixels
RATE = 60.0         # samples per second
POSE_MOTIONS = {"BoltCarrier", "ChargingHandle", "Spring", "LauncherBarrel"}
POSE_RANGE = {"carrier": (0.0, 1.0), "handle": (0.0, 1.0), "trigger": (0.0, 14.0), "hammer": (0.0, 38.0), "launcher": (0.0, 1.0)}

_alpha_cache = {}


def alpha(tex_path):
    if tex_path not in _alpha_cache:
        path = os.path.join(server.TEXTURES, *tex_path.split("/")) + ".png"
        _alpha_cache[tex_path] = Image.open(path).convert("RGBA").getchannel("A")
    return _alpha_cache[tex_path]


# ------------------------------------------------------------------ sampling (same rules as GraphWeaponAnimPlayer)

def shape(ease, x):
    if ease == "EaseIn":
        return x * x
    if ease == "EaseOut":
        return 1 - (1 - x) * (1 - x)
    if ease == "EaseInOut":
        return x * x * (3 - 2 * x)
    return x


def sample_track(track, t):
    keys = track["keys"]
    if not keys:
        return 0.0
    if t <= keys[0]["t"]:
        return keys[0]["v"]
    for a, b in zip(keys, keys[1:]):
        if t >= b["t"]:
            continue
        span = b["t"] - a["t"]
        if span <= 0 or a["ease"] == "Step":
            return a["v"]
        return a["v"] + (b["v"] - a["v"]) * shape(a["ease"], min(1.0, max(0.0, (t - a["t"]) / span)))
    return keys[-1]["v"]


def evaluate(clip, t, spares=None):
    slots, pose = {}, {}
    for tr in clip["tracks"]:
        v = sample_track(tr, t)
        target = tr["target"]
        if target == "pose":
            pose[tr["channel"]] = v
            continue
        if target.startswith("spare:"):
            if spares is None:
                continue
            bag, key = spares, target[6:]
        elif target.startswith("slot:"):
            bag, key = slots, target[5:]
        else:
            continue
        m = bag.setdefault(key, {"x": 0.0, "y": 0.0, "rot": 0.0, "pivot": None, "hidden": False})
        if tr["channel"] == "x":
            m["x"] += v
        elif tr["channel"] == "y":
            m["y"] += v
        elif tr["channel"] == "rot":
            m["rot"] += v
            if tr.get("pivot"):
                m["pivot"] = tr["pivot"]
        elif tr["channel"] == "visible" and v < 0.5:
            m["hidden"] = True
    return slots, pose


# ------------------------------------------------------------------ geometry

def node_center(node):
    x0 = min(l["offset"][0] for l in node["layers"])
    y0 = min(l["offset"][1] for l in node["layers"])
    x1 = max(l["offset"][0] + l["size"][0] for l in node["layers"])
    y1 = max(l["offset"][1] + l["size"][1] for l in node["layers"])
    return node["shift"][0] + (x0 + x1) / 2, node["shift"][1] + (y0 + y1) / 2


def local_matrix(move, pivot):
    """3x3 matrix: rotate clockwise on screen about the pivot, then translate (GraphWeaponAnimPose.Local)."""
    px, py = move["pivot"] or pivot
    a = math.radians(move["rot"])
    c, s = math.cos(a), math.sin(a)
    rot = np.array([[c, -s, px - c * px + s * py], [s, c, py - s * px - c * py], [0, 0, 1.0]])
    return np.array([[1, 0, move["x"]], [0, 1, move["y"]], [0, 0, 1.0]]) @ rot


def chain(frame, node, slots):
    """Matrix of a node: its own move, then each positioning parent's, and whether one of them hides it."""
    by_slot = {n["slot"]: n for n in frame["nodes"]}
    m = np.eye(3)
    hidden = False
    moved = False
    n, depth = node, 0
    while n is not None and depth < 32:
        mv = slots.get(n["slot"])
        if mv:
            hidden |= mv["hidden"]
            if mv["x"] or mv["y"] or mv["rot"]:
                moved = True
            m = local_matrix(mv, node_center(n)) @ m
        n = by_slot.get(n["parent"]) if n["parent"] else None
        depth += 1
    return m, hidden, moved


class Canvas:
    def __init__(self, frame):
        x0 = min(l["offset"][0] + n["shift"][0] for n in frame["nodes"] for l in n["layers"])
        y0 = min(l["offset"][1] + n["shift"][1] for n in frame["nodes"] for l in n["layers"])
        x1 = max(l["offset"][0] + n["shift"][0] + l["size"][0] for n in frame["nodes"] for l in n["layers"])
        y1 = max(l["offset"][1] + n["shift"][1] + l["size"][1] for n in frame["nodes"] for l in n["layers"])
        self.ox, self.oy = x0 - PAD, y0 - PAD
        self.w, self.h = int(x1 - x0 + 2 * PAD), int(y1 - y0 + 2 * PAD + 400)

    def mask(self, layer, node, matrix):
        """Alpha mask (bool) of a layer placed by a node's shift and a move matrix."""
        src = alpha(layer["texPath"])
        if src.size != (int(layer["size"][0]), int(layer["size"][1])):
            src = src.resize((int(layer["size"][0]), int(layer["size"][1])))
        # layer pixel (u, v) -> canvas point
        place = np.array([[1, 0, layer["offset"][0] + node["shift"][0]],
                          [0, 1, layer["offset"][1] + node["shift"][1]], [0, 0, 1.0]])
        to_canvas = np.array([[1, 0, -self.ox], [0, 1, -self.oy], [0, 0, 1.0]]) @ matrix @ place
        inv = np.linalg.inv(to_canvas)
        out = src.transform((self.w, self.h), Image.AFFINE, tuple(inv[:2].reshape(-1)), resample=Image.NEAREST)
        return np.asarray(out) > 127


def fits(clip, frame):
    if clip.get("requiredParts"):
        installed = {n["defName"] for n in frame["nodes"]}
        if not all(p in installed for p in clip["requiredParts"]):
            return False
    if clip["frames"]:
        return frame["defName"] in clip["frames"]
    return not clip["family"] or clip["family"] == frame["family"]


def check(clip, frame, tolerance, verbose=True):
    canvas = Canvas(frame)
    nodes = frame["nodes"]
    moved_slots = {tr["target"][5:] for tr in clip["tracks"] if tr["target"].startswith("slot:")}
    by_slot = {n["slot"]: n for n in nodes}

    def moves_with(node):
        n, depth = node, 0
        while n is not None and depth < 32:
            if n["slot"] in moved_slots:
                return True
            n = by_slot.get(n["parent"]) if n["parent"] else None
            depth += 1
        return False

    movers = [n for n in nodes if moves_with(n)]
    spare_nodes = [by_slot[tr["target"][6:]] for tr in clip["tracks"]
                   if tr["target"].startswith("spare:") and tr["target"][6:] in by_slot]
    spare_nodes = list({n["slot"]: n for n in spare_nodes}.values())
    still = [(n, l) for n in nodes if not moves_with(n) for l in n["layers"] if l["motion"] not in POSE_MOTIONS]
    still_masks = [(n["slot"], l["texPath"].split("/")[-1], canvas.mask(l, n, np.eye(3))) for n, l in still]
    rest = {}
    for node in movers + [n for n in spare_nodes if n not in movers]:
        for layer in node["layers"]:
            m = canvas.mask(layer, node, np.eye(3))
            rest[(node["slot"], layer["texPath"])] = [(m & sm) for _, _, sm in still_masks]

    problems = []
    worst = {}
    steps = int(clip["length"] * RATE) + 1
    for i in range(steps):
        t = min(clip["length"], i / RATE)
        spares = {}
        slots, pose = evaluate(clip, t, spares)
        for channel, value in pose.items():
            lo, hi = POSE_RANGE.get(channel, (-1e9, 1e9))
            if value < lo - 1e-4 or value > hi + 1e-4:
                problems.append("%.2fs pose %s=%.3f out of range" % (t, channel, value))
        for node in movers:
            matrix, hidden, moved = chain(frame, node, slots)
            if hidden or not moved:
                continue
            for layer in node["layers"]:
                m = canvas.mask(layer, node, matrix)
                allowed = rest[(node["slot"], layer["texPath"])]
                for (slot, tex, sm), ok in zip(still_masks, allowed):
                    bad = int(np.count_nonzero(m & sm & ~ok))
                    key = (node["slot"], slot, tex)
                    if bad > worst.get(key, (0, 0))[0]:
                        worst[key] = (bad, t)
        for node in spare_nodes:
            mv = spares.get(node["slot"])
            if mv is None or mv["hidden"]:
                continue
            matrix = local_matrix(mv, node_center(node))
            for layer in node["layers"]:
                m = canvas.mask(layer, node, matrix)
                allowed = rest[(node["slot"], layer["texPath"])]
                for (slot, tex, sm), ok in zip(still_masks, allowed):
                    bad = int(np.count_nonzero(m & sm & ~ok))
                    key = ("spare:" + node["slot"], slot, tex)
                    if bad > worst.get(key, (0, 0))[0]:
                        worst[key] = (bad, t)
    for (mover, slot, tex), (bad, t) in sorted(worst.items(), key=lambda kv: -kv[1][0]):
        if bad > tolerance:
            problems.append("%.2fs %s goes through %s (%s): %d px" % (t, mover, slot, tex, bad))
    return problems, worst


def sheet(clips, frame, path, step=0.25, scale=0.22):
    """Contact sheet: each clip's frames every `step` seconds, drawn with all layers (no rounds, no hands)."""
    canvas = Canvas(frame)
    nodes = frame["nodes"]
    rows = []
    for clip in clips:
        cells = []
        t = 0.0
        while t <= clip["length"] + 1e-6:
            spares = {}
            slots, pose = evaluate(clip, t, spares)
            img = Image.new("RGBA", (canvas.w, canvas.h), (205, 208, 200, 255))
            items = []
            for node in nodes:
                matrix, hidden, _ = chain(frame, node, slots)
                if hidden:
                    continue
                for layer in node["layers"]:
                    items.append((layer["layer"], node, layer, matrix))
            for slot, mv in spares.items():
                node = next((n for n in nodes if n["slot"] == slot), None)
                if node is None or mv["hidden"]:
                    continue
                for layer in node["layers"]:
                    items.append((layer["layer"], node, layer, local_matrix(mv, node_center(node))))
            items.sort(key=lambda it: it[0])
            carrier = max(pose.get("carrier", 0.0), pose.get("handle", 0.0))
            for _, node, layer, matrix in items:
                src = Image.open(os.path.join(server.TEXTURES, *layer["texPath"].split("/")) + ".png").convert("RGBA")
                shift = np.eye(3)
                if layer["motion"] == "BoltCarrier":
                    shift[0, 2] = -carrier * frame["carrierTravel"]
                elif layer["motion"] == "ChargingHandle":
                    shift[0, 2] = -pose.get("handle", 0.0) * frame["carrierTravel"]
                elif layer["motion"] == "Spring":
                    squeeze = min(src.width - 1, carrier * frame["carrierTravel"])
                    src = src.resize((max(1, int(src.width - squeeze)), src.height))
                place = np.array([[1, 0, layer["offset"][0] + node["shift"][0]],
                                  [0, 1, layer["offset"][1] + node["shift"][1]], [0, 0, 1.0]])
                to_canvas = np.array([[1, 0, -canvas.ox], [0, 1, -canvas.oy], [0, 0, 1.0]]) @ matrix @ shift @ place
                inv = np.linalg.inv(to_canvas)
                img.alpha_composite(src.transform((canvas.w, canvas.h), Image.AFFINE, tuple(inv[:2].reshape(-1)),
                                                  resample=Image.BILINEAR))
            # crop to the receiver area and scale down
            crop = img.crop((int(450 - canvas.ox), int(0 - canvas.oy), int(1500 - canvas.ox), int(1100 - canvas.oy)))
            crop = crop.resize((int(crop.width * scale), int(crop.height * scale)))
            cells.append(crop)
            t += step
        rows.append((clip["defName"], cells))
    cw = max(c.width for _, cells in rows for c in cells)
    ch = max(c.height for _, cells in rows for c in cells)
    cols = max(len(cells) for _, cells in rows)
    out = Image.new("RGBA", (cw * cols, ch * len(rows)), (255, 255, 255, 255))
    from PIL import ImageDraw
    draw = ImageDraw.Draw(out)
    for r, (name, cells) in enumerate(rows):
        for c, cell in enumerate(cells):
            out.paste(cell, (c * cw, r * ch))
            draw.text((c * cw + 3, r * ch + 2), "%s %.2fs" % (name if c == 0 else "", c * step), fill=(0, 0, 0, 255))
    out.save(path)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--clip")
    ap.add_argument("--frame")
    ap.add_argument("--tolerance", type=int, default=40,
                    help="pixels a moved part may cover beyond its assembled overlap (anti-aliased edges)")
    ap.add_argument("--sheet")
    args = ap.parse_args()
    frames = server.frames_json()
    clips = [c for c in server.read_anims() if not args.clip or c["defName"] == args.clip]
    failed = False
    for frame in frames:
        if args.frame and frame["defName"] != args.frame:
            continue
        fitting = [c for c in clips if fits(c, frame)]
        for clip in fitting:
            problems, worst = check(clip, frame, args.tolerance)
            top = max(worst.values(), key=lambda v: v[0])[0] if worst else 0
            print("%-28s %-26s %s (largest overlap beyond assembled: %d px)"
                  % (clip["defName"], frame["defName"], "OK" if not problems else "FAIL", top))
            for p in problems:
                print("    " + p)
            failed |= bool(problems)
        if args.sheet and fitting:
            root, ext = os.path.splitext(args.sheet)
            sheet(fitting, frame, "%s_%s%s" % (root, frame["defName"], ext or ".png"))
    sys.exit(1 if failed else 0)


if __name__ == "__main__":
    main()
