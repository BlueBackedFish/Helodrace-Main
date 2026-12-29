"""Data model, sampling, validation and export for Helodrace weapon animations.

No GUI imports here, so it can be tested and used from scripts.
Format spec: see README.md ("hdanim" format).

Coordinates: pixels at texture resolution, +x right, +y DOWN (screen space),
rot in degrees, positive = clockwise on screen (same convention as
GraphPartLayer.rotation in the game code).
"""
import copy
import json
import math
import os
import xml.sax.saxutils as _sx

FORMAT = "helodrace.weaponanim"
VERSION = 1

CHANNELS = {"x": 0.0, "y": 0.0, "rot": 0.0, "alpha": 1.0}
EASES = ("linear", "ease_in", "ease_out", "ease_in_out", "step")
CLIP_KINDS = ("reload", "clear_jam", "idle", "fire", "draw")
RELOAD_VARIANTS = ("tactical", "empty", "magazine", "single_round")
STOPPAGES = ("fail_to_feed", "fail_to_eject", "double_feed", "dud_round", "manual_cycle", "any")
# Events the runtime is expected to understand. Free-form names are allowed (warned).
EVENT_NAMES = (
    "sound",           # value = SoundDef name
    "eject_casing",
    "mag_out", "mag_in",
    "round_remove",    # round pulled from chamber / ejected unfired
    "round_chambered",
    "ammo_refill",     # magazine becomes full at this moment
    "stoppage_clear",  # the jam is considered cleared at this moment
    "hammer_cock",
    "flash",
)


# ----------------------------------------------------------------- creation
def new_document(name="NewWeapon"):
    return {
        "format": FORMAT, "version": VERSION,
        "weapon": {"name": name, "frameDef": "", "pixelsPerCell": 128.0},
        "parts": [{"id": "body", "label": "Body", "parent": "", "texture": "",
                   "offset": [0, 0], "size": [200, 60], "pivot": [100, 30],
                   "layer": 0, "color": "#6b7480"}],
        "clips": [new_clip("reload_1", "reload")],
    }


def new_clip(cid, kind="reload", length=None):
    clip = {"id": cid, "kind": kind,
            "length": length if length is not None else {"idle": 3.0}.get(kind, 2.0),
            "loop": kind == "idle", "tracks": [], "events": []}
    if kind == "reload":
        clip["variant"] = "tactical"
    elif kind == "clear_jam":
        clip["stoppage"] = "fail_to_feed"
    elif kind == "idle":
        clip["weight"] = 1.0
    return clip


def new_part(pid, parent=""):
    return {"id": pid, "label": pid, "parent": parent, "texture": "",
            "offset": [0, 0], "size": [40, 40], "pivot": [20, 20],
            "layer": 1, "color": "#c0883a"}


# ---------------------------------------------------------------------- IO
def load(path):
    with open(path, "r", encoding="utf-8") as f:
        doc = json.load(f)
    if doc.get("format") != FORMAT:
        raise ValueError("not a %s file" % FORMAT)
    if doc.get("version", 0) > VERSION:
        raise ValueError("file version %s is newer than this tool (%s)" % (doc["version"], VERSION))
    for clip in doc.get("clips", []):
        normalize_clip(clip)
    return doc


def save(doc, path):
    for clip in doc["clips"]:
        normalize_clip(clip)
    tmp = path + ".tmp"
    with open(tmp, "w", encoding="utf-8", newline="\n") as f:
        json.dump(doc, f, indent=2, ensure_ascii=False)
        f.write("\n")
    os.replace(tmp, path)


def normalize_clip(clip):
    for tr in clip.get("tracks", []):
        tr["keys"].sort(key=lambda k: k["t"])
    clip.get("events", []).sort(key=lambda e: e["t"])


def get_part(doc, pid):
    for p in doc["parts"]:
        if p["id"] == pid:
            return p
    return None


def get_clip(doc, cid):
    for c in doc["clips"]:
        if c["id"] == cid:
            return c
    return None


def get_track(clip, part, channel, create=False):
    for tr in clip["tracks"]:
        if tr["part"] == part and tr["channel"] == channel:
            return tr
    if not create:
        return None
    tr = {"part": part, "channel": channel, "keys": []}
    clip["tracks"].append(tr)
    return tr


# ---------------------------------------------------------------- sampling
def _ease(name, u):
    if name == "step":
        return 0.0
    if name == "ease_in":
        return u * u
    if name == "ease_out":
        return 1.0 - (1.0 - u) * (1.0 - u)
    if name == "ease_in_out":
        return u * u * (3.0 - 2.0 * u)
    return u


def sample_keys(keys, t, default):
    """Value of a key list at time t. The ease on a key shapes the segment that starts at it."""
    if not keys:
        return default
    if t <= keys[0]["t"]:
        return keys[0]["v"]
    if t >= keys[-1]["t"]:
        return keys[-1]["v"]
    for a, b in zip(keys, keys[1:]):
        if a["t"] <= t < b["t"]:
            span = b["t"] - a["t"]
            u = (t - a["t"]) / span if span > 0 else 1.0
            return a["v"] + (b["v"] - a["v"]) * _ease(a.get("ease", "linear"), u)
    return keys[-1]["v"]


def pose_at(doc, clip, t):
    """{part_id: {x,y,rot,alpha}} animated deltas (x,y,rot are added to the rest pose)."""
    pose = {p["id"]: dict(CHANNELS) for p in doc["parts"]}
    if clip is not None:
        for tr in clip["tracks"]:
            if tr["part"] in pose and tr["channel"] in CHANNELS:
                pose[tr["part"]][tr["channel"]] = sample_keys(tr["keys"], t, CHANNELS[tr["channel"]])
    return pose


# --------------------------------------------------------------- transforms
def mat_mul(m, n):
    a, b, c, d, e, f = m
    A, B, C, D, E, F = n
    return (a * A + c * B, b * A + d * B, a * C + c * D, b * C + d * D,
            a * E + c * F + e, b * E + d * F + f)


def mat_apply(m, x, y):
    return (m[0] * x + m[2] * y + m[4], m[1] * x + m[3] * y + m[5])


def mat_inv(m):
    a, b, c, d, e, f = m
    det = a * d - b * c
    if abs(det) < 1e-12:
        return (1, 0, 0, 1, 0, 0)
    ia, ib, ic, id_ = d / det, -b / det, -c / det, a / det
    return (ia, ib, ic, id_, -(ia * e + ic * f), -(ib * e + id_ * f))


def local_matrix(part, delta):
    ox, oy = part["offset"]
    px, py = part["pivot"]
    r = math.radians(delta["rot"])
    cs, sn = math.cos(r), math.sin(r)
    rot = (cs, sn, -sn, cs, 0.0, 0.0)
    m = (1, 0, 0, 1, ox + delta["x"] + px, oy + delta["y"] + py)
    m = mat_mul(m, rot)
    return mat_mul(m, (1, 0, 0, 1, -px, -py))


def world_matrices(doc, pose):
    """({part_id: matrix part-image space -> weapon space}, {part_id: alpha multiplied down the tree})."""
    parts = {p["id"]: p for p in doc["parts"]}
    out, alphas = {}, {}

    def resolve(pid, depth=0):
        if pid in out:
            return
        p = parts[pid]
        par = p.get("parent", "")
        if par and par in parts and depth < 64:
            resolve(par, depth + 1)
            base, a0 = out[par], alphas[par]
        else:
            base, a0 = (1, 0, 0, 1, 0, 0), 1.0
        out[pid] = mat_mul(base, local_matrix(p, pose[pid]))
        alphas[pid] = a0 * max(0.0, min(1.0, pose[pid]["alpha"]))

    for pid in parts:
        resolve(pid)
    return out, alphas


def descendants(doc, pid):
    kids = {}
    for p in doc["parts"]:
        kids.setdefault(p.get("parent", ""), []).append(p["id"])
    out, stack = [], [pid]
    while stack:
        cur = stack.pop()
        for k in kids.get(cur, []):
            out.append(k)
            stack.append(k)
    return out


# -------------------------------------------------------------- validation
def validate(doc):
    """Returns list of (level, message), level in 'error'|'warn'."""
    issues = []
    err = lambda m: issues.append(("error", m))
    warn = lambda m: issues.append(("warn", m))
    ids = [p["id"] for p in doc["parts"]]
    if len(set(ids)) != len(ids):
        err("duplicate part ids")
    idset = set(ids)
    for p in doc["parts"]:
        if not p["id"].replace("_", "").isalnum():
            err("part id '%s' must be letters/digits/underscore" % p["id"])
        if p.get("parent") and p["parent"] not in idset:
            err("part '%s' has unknown parent '%s'" % (p["id"], p["parent"]))
        seen, cur = set(), p
        while cur and cur.get("parent"):
            if cur["id"] in seen:
                err("parent cycle through '%s'" % p["id"])
                break
            seen.add(cur["id"])
            cur = get_part(doc, cur["parent"])
    cids = [c["id"] for c in doc["clips"]]
    if len(set(cids)) != len(cids):
        err("duplicate clip ids")
    for c in doc["clips"]:
        tag = "clip '%s'" % c["id"]
        if c["kind"] not in CLIP_KINDS:
            err("%s: unknown kind '%s'" % (tag, c["kind"]))
        if c["length"] <= 0:
            err("%s: length must be > 0" % tag)
        if c["kind"] == "reload" and c.get("variant") not in RELOAD_VARIANTS:
            warn("%s: unknown reload variant '%s'" % (tag, c.get("variant")))
        if c["kind"] == "clear_jam" and c.get("stoppage") not in STOPPAGES:
            warn("%s: unknown stoppage '%s'" % (tag, c.get("stoppage")))
        for tr in c["tracks"]:
            if tr["part"] not in idset:
                err("%s: track on unknown part '%s'" % (tag, tr["part"]))
            if tr["channel"] not in CHANNELS:
                err("%s: unknown channel '%s'" % (tag, tr["channel"]))
            ts = [k["t"] for k in tr["keys"]]
            if ts != sorted(ts):
                err("%s: keys of %s.%s not sorted" % (tag, tr["part"], tr["channel"]))
            if len(set(ts)) != len(ts):
                err("%s: duplicate key times on %s.%s" % (tag, tr["part"], tr["channel"]))
            if any(t < -1e-9 or t > c["length"] + 1e-9 for t in ts):
                warn("%s: %s.%s has keys outside 0..length" % (tag, tr["part"], tr["channel"]))
            if any(k.get("ease", "linear") not in EASES for k in tr["keys"]):
                err("%s: unknown ease on %s.%s" % (tag, tr["part"], tr["channel"]))
            if c.get("loop") and len(tr["keys"]) >= 2 and abs(tr["keys"][0]["v"] - tr["keys"][-1]["v"]) > 1e-6:
                warn("%s: loops but %s.%s first/last value differ (visible pop)" % (tag, tr["part"], tr["channel"]))
        names = [e["name"] for e in c["events"]]
        for e in c["events"]:
            if e["t"] < 0 or e["t"] > c["length"]:
                warn("%s: event '%s' outside clip length" % (tag, e["name"]))
            if e["name"] not in EVENT_NAMES:
                warn("%s: event '%s' is not a known runtime event" % (tag, e["name"]))
            if e["name"] == "sound" and not e.get("value"):
                warn("%s: sound event without a SoundDef value" % tag)
        if c["kind"] == "reload" and "mag_in" not in names and c.get("variant") != "single_round":
            warn("%s: reload without a mag_in event" % tag)
        if c["kind"] == "reload" and "ammo_refill" not in names:
            warn("%s: reload without an ammo_refill event (runtime cannot know when ammo is restored)" % tag)
        if c["kind"] == "clear_jam" and "stoppage_clear" not in names:
            warn("%s: clear_jam without a stoppage_clear event" % tag)
    return issues


# ------------------------------------------------------------------ export
def _fmt(v):
    s = ("%.4f" % v).rstrip("0").rstrip(".")
    return s if s not in ("", "-0") else "0"


def export_xml(doc):
    """Def-style XML. PROPOSED schema (no runtime class reads it yet).

    y is converted to z = -y so the file follows RimWorld/Vector3 (x,z) with z up;
    rot stays clockwise-positive.
    """
    esc = _sx.escape
    w = doc["weapon"]
    L = ['<?xml version="1.0" encoding="utf-8"?>', "<Defs>", "  <Helodrace.WeaponAnimDef>",
         "    <defName>HDAnim_%s</defName>" % esc(w["name"]),
         "    <frameDef>%s</frameDef>" % esc(w.get("frameDef", "")),
         "    <pixelsPerCell>%s</pixelsPerCell>" % _fmt(w.get("pixelsPerCell", 128)),
         "    <parts>"]
    for p in doc["parts"]:
        L += ["      <li>", "        <id>%s</id>" % esc(p["id"])]
        if p.get("parent"):
            L.append("        <parent>%s</parent>" % esc(p["parent"]))
        if p.get("texture"):
            L.append("        <texPath>%s</texPath>" % esc(p["texture"]))
        L += ["        <offset>(%s,%s)</offset>" % (_fmt(p["offset"][0]), _fmt(-p["offset"][1])),
              "        <pivot>(%s,%s)</pivot>" % (_fmt(p["pivot"][0]), _fmt(-p["pivot"][1])),
              "        <size>(%s,%s)</size>" % (_fmt(p["size"][0]), _fmt(p["size"][1])),
              "        <layer>%s</layer>" % _fmt(p["layer"]), "      </li>"]
    L.append("    </parts>")
    L.append("    <clips>")
    for c in doc["clips"]:
        L += ["      <li>", "        <id>%s</id>" % esc(c["id"]), "        <kind>%s</kind>" % c["kind"],
              "        <length>%s</length>" % _fmt(c["length"]),
              "        <loop>%s</loop>" % str(bool(c.get("loop"))).lower()]
        for extra in ("variant", "stoppage"):
            if c.get(extra):
                L.append("        <%s>%s</%s>" % (extra, esc(c[extra]), extra))
        if c["kind"] == "idle":
            L.append("        <weight>%s</weight>" % _fmt(c.get("weight", 1.0)))
        L.append("        <tracks>")
        for tr in c["tracks"]:
            ch = tr["channel"]
            sign = -1.0 if ch == "y" else 1.0
            L += ["          <li>", "            <part>%s</part>" % esc(tr["part"]),
                  "            <channel>%s</channel>" % ("z" if ch == "y" else ch), "            <keys>"]
            for k in tr["keys"]:
                L.append("              <li><t>%s</t><v>%s</v><ease>%s</ease></li>"
                         % (_fmt(k["t"]), _fmt(k["v"] * sign), k.get("ease", "linear")))
            L += ["            </keys>", "          </li>"]
        L.append("        </tracks>")
        L.append("        <events>")
        for e in c["events"]:
            L.append("          <li><t>%s</t><name>%s</name>%s</li>" % (
                _fmt(e["t"]), esc(e["name"]),
                "<value>%s</value>" % esc(str(e["value"])) if e.get("value") else ""))
        L += ["        </events>", "      </li>"]
    L += ["    </clips>", "  </Helodrace.WeaponAnimDef>", "</Defs>", ""]
    return "\n".join(L)


def clone(doc):
    return copy.deepcopy(doc)
