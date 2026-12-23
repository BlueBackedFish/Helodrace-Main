"""Local server for the graph weapon animation editor.

Serves web/ and a small JSON API over the mod's graph weapon Defs:
  GET  /api/info              paths in use
  GET  /api/frames            graph frames with their default parts assembled (canvas pixels)
  GET  /api/anims             every animation clip in Defs/ModernWar/ModularGraph/Animations/*.xml
  POST /api/save              {"file": "GraphAnims_AR15.xml", "clips": [...]} -> writes the repo file and the installed-mod mirror
  POST /api/play              {"defName": "...", "loop": true} or {"defName": "stop"} -> preview request for the running game
  GET  /tex/<texPath>.png     part textures from Textures/

Standard library only. Run: python server.py [--port 8765] [--mirror <installed mod folder>|none]
See Docs/ModularWeapon_GraphAnimEditor.md.
"""
import argparse
import json
import os
import re
import sys
import time
import xml.etree.ElementTree as ET
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer
from urllib.parse import unquote, urlparse

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.normpath(os.path.join(HERE, "..", ".."))
DEFS_DIR = os.path.join(REPO, "Defs")
GRAPH_DEFS = os.path.join(DEFS_DIR, "ModernWar", "ModularGraph")
ANIM_REL = os.path.join("Defs", "ModernWar", "ModularGraph", "Animations")
ANIM_DIR = os.path.join(REPO, ANIM_REL)
TEXTURES = os.path.join(REPO, "Textures")
WEB = os.path.join(HERE, "web")
NS = "Helodrace.ModernWar.ModularGraph."
DEFAULT_MIRROR = r"C:\Program Files (x86)\Steam\steamapps\common\RimWorld\Mods\HelodRace-Main"
REQUEST_PATH = os.path.join(os.path.expanduser("~"), "AppData", "LocalLow", "Ludeon Studios",
                            "RimWorld by Ludeon Studios", "Helodrace", "GraphAnimLive.txt")

MIRROR = None  # set in main()


def graph_def_dirs():
    """Return every Defs/<era>/ModularGraph directory that exists, sorted by era."""
    if not os.path.isdir(DEFS_DIR):
        return []
    dirs = []
    for era in sorted(os.listdir(DEFS_DIR)):
        d = os.path.join(DEFS_DIR, era, "ModularGraph")
        if os.path.isdir(d):
            dirs.append(d)
    return dirs


# ------------------------------------------------------------------ Def reading

def point(text):
    if text is None:
        return None
    parts = text.strip().strip("()").split(",")
    return [float(parts[0]), float(parts[1])]


def num(el, tag, default=0.0):
    child = el.find(tag)
    return float(child.text) if child is not None and child.text else default


def text(el, tag, default=None):
    child = el.find(tag)
    return child.text.strip() if child is not None and child.text else default


def kids(el, tag):
    child = el.find(tag)
    return [] if child is None else list(child)


def li_texts(el, tag):
    child = el.find(tag)
    return [] if child is None else [li.text.strip() for li in child.findall("li") if li.text]


def read_graph_defs():
    """Part and frame Defs of every XML in all ModularGraph folders (Animations excluded)."""
    parts, frames, named = {}, [], {}
    for gdir in graph_def_dirs():
        for name in sorted(os.listdir(gdir)):
            path = os.path.join(gdir, name)
            if not name.endswith(".xml") or not os.path.isfile(path):
                continue
            root = ET.parse(path).getroot()
            for el in root:
                if el.get("Name"):
                    named[el.get("Name")] = el
                if el.tag == NS + "GraphWeaponPartDef":
                    part = read_part(el)
                    parts[part["defName"]] = part
                elif el.tag == NS + "GraphWeaponFrameDef" and el.get("Abstract") != "True":
                    frames.append(el)
    return parts, [read_frame(el, named) for el in frames]


def read_part(el):
    layers = []
    for li in kids(el, "layers"):
        layers.append({
            "texPath": text(li, "texPath"), "offset": point(text(li, "offset")), "size": point(text(li, "size")),
            "layer": num(li, "layer"), "motion": text(li, "motion", "None"), "pivot": point(text(li, "pivot")),
            "rotation": num(li, "rotation"),
        })
    parents = []
    for li in kids(el, "parents"):
        parents.append({
            "type": text(li, "type"), "looseTypes": li_texts(li, "looseTypes"),
            "anchor": point(text(li, "anchor")), "positions": text(li, "positions") == "true",
        })
    sockets = []
    for li in kids(el, "sockets"):
        sockets.append({"type": text(li, "type"), "point": point(text(li, "point")), "capacity": int(num(li, "capacity", 1))})
    return {"defName": text(el, "defName"), "label": text(el, "label", ""), "slot": text(el, "slot"),
            "layers": layers, "parents": parents, "sockets": sockets,
            "capacity": int(num(el, "capacity")), "ejectionPort": point(text(el, "ejectionPort"))}


def inherited(el, named, tag):
    """Value of a frame field, following ParentName."""
    while el is not None:
        if el.find(tag) is not None:
            return el.find(tag)
        el = named.get(el.get("ParentName"))
    return None


def read_frame(el, named):
    travel = inherited(el, named, "carrierTravel")
    family = inherited(el, named, "family")
    parts = inherited(el, named, "defaultParts")
    return {"defName": text(el, "defName"), "label": text(el, "label", ""),
            "family": family.text.strip() if family is not None else "",
            "carrierTravel": float(travel.text) if travel is not None else 190.0,
            "defaultParts": [li.text.strip() for li in parts.findall("li")] if parts is not None else []}


def assemble(frame, parts):
    """Python port of GraphWeaponAssembly.Solve: nodes with their shift and positioning parent."""
    nodes = [{"def": parts[name], "shift": [0.0, 0.0], "supported": False, "parent": None}
             for name in frame["defaultParts"] if name in parts]
    usage = {}

    def find_socket(link, allow_loose, claimed):
        for provider in nodes:
            if not provider["supported"]:
                continue
            for i, socket in enumerate(provider["def"]["sockets"]):
                loose = socket["type"] != link["type"]
                if loose and socket["type"] not in link["looseTypes"]:
                    continue
                if loose != allow_loose:
                    continue
                key = (provider["def"]["defName"], i)
                if usage.get(key, 0) + claimed.get(key, 0) >= socket["capacity"]:
                    continue
                return provider, socket, key
        return None

    changed = True
    while changed:
        changed = False
        for node in nodes:
            if node["supported"]:
                continue
            found, claimed = [], {}
            for link in node["def"]["parents"]:
                state = find_socket(link, False, claimed) or find_socket(link, True, claimed)
                if state is None:
                    break
                claimed[state[2]] = claimed.get(state[2], 0) + 1
                found.append((link,) + state)
            else:
                for key, count in claimed.items():
                    usage[key] = usage.get(key, 0) + count
                for link, provider, socket, _ in found:
                    if link["positions"]:
                        node["shift"] = [provider["shift"][0] + socket["point"][0] - link["anchor"][0],
                                         provider["shift"][1] + socket["point"][1] - link["anchor"][1]]
                        node["parent"] = provider["def"]["slot"]
                node["supported"] = True
                changed = True
    return [{"defName": n["def"]["defName"], "label": n["def"]["label"], "slot": n["def"]["slot"],
             "shift": n["shift"], "parent": n["parent"], "layers": n["def"]["layers"],
             "capacity": n["def"]["capacity"], "ejectionPort": n["def"]["ejectionPort"]}
            for n in nodes if n["supported"]]


def frames_json():
    parts, frames = read_graph_defs()
    result = []
    for frame in frames:
        frame = dict(frame)
        frame["nodes"] = assemble(frame, parts)
        result.append(frame)
    return result


# ------------------------------------------------------------------ animation XML <-> JSON

ANIM_TAG = NS + "GraphWeaponAnimDef"
FIELDS = ["family", "kind", "variant", "stoppage", "length", "loop", "weight", "handTexPath", "handSize", "handLayer", "roundLayer"]


def read_anims():
    clips = []
    for gdir in graph_def_dirs():
        adir = os.path.join(gdir, "Animations")
        if not os.path.isdir(adir):
            continue
        for name in sorted(os.listdir(adir)):
            if not name.endswith(".xml"):
                continue
            root = ET.parse(os.path.join(adir, name)).getroot()
            for el in root.findall(ANIM_TAG):
                clips.append(read_clip(el, name))
    return clips


def read_clip(el, file_name):
    clip = {"file": file_name, "defName": text(el, "defName"), "label": text(el, "label", ""),
            "family": text(el, "family", ""), "frames": li_texts(el, "frames"),
            "requiredParts": li_texts(el, "requiredParts"),
            "kind": text(el, "kind", "Reload"), "variant": text(el, "variant", "Any"),
            "stoppage": text(el, "stoppage", "None"), "length": num(el, "length", 1.0),
            "loop": text(el, "loop") == "true", "weight": num(el, "weight", 1.0),
            "handTexPath": text(el, "handTexPath", ""), "handSize": point(text(el, "handSize")),
            "tracks": [], "events": []}
    for li in kids(el, "tracks"):
        keys = []
        for k in kids(li, "keys"):
            bits = k.text.replace(",", " ").split()
            keys.append({"t": float(bits[0]), "v": float(bits[1]), "ease": bits[2] if len(bits) > 2 else "Linear"})
        clip["tracks"].append({"target": text(li, "target"), "channel": text(li, "channel"),
                               "pivot": point(text(li, "pivot")), "keys": sorted(keys, key=lambda k: k["t"])})
    for li in kids(el, "events"):
        clip["events"].append({"t": num(li, "t"), "name": text(li, "name", ""), "value": text(li, "value", "")})
    return clip


def fmt(value):
    s = ("%.4f" % value).rstrip("0").rstrip(".")
    return "0" if s in ("", "-0") else s


def esc(value):
    return str(value).replace("&", "&amp;").replace("<", "&lt;").replace(">", "&gt;")


def clip_xml(clip):
    out = ["  <%s>" % ANIM_TAG, "    <defName>%s</defName>" % esc(clip["defName"])]
    if clip.get("label"):
        out.append("    <label>%s</label>" % esc(clip["label"]))
    if clip.get("family"):
        out.append("    <family>%s</family>" % esc(clip["family"]))
    if clip.get("frames"):
        out.append("    <frames>" + "".join("<li>%s</li>" % esc(f) for f in clip["frames"]) + "</frames>")
    if clip.get("requiredParts"):
        out.append("    <requiredParts>" + "".join("<li>%s</li>" % esc(p) for p in clip["requiredParts"]) + "</requiredParts>")
    out.append("    <kind>%s</kind>" % clip.get("kind", "Reload"))
    if clip.get("kind") == "Reload" and clip.get("variant", "Any") != "Any":
        out.append("    <variant>%s</variant>" % clip["variant"])
    if clip.get("kind") == "ClearStoppage" and clip.get("stoppage", "None") != "None":
        out.append("    <stoppage>%s</stoppage>" % clip["stoppage"])
    out.append("    <length>%s</length>" % fmt(clip.get("length", 1)))
    if clip.get("loop"):
        out.append("    <loop>true</loop>")
    if clip.get("kind") in ("Idle", "Reload", "LauncherReload") and clip.get("weight", 1) != 1:
        out.append("    <weight>%s</weight>" % fmt(clip["weight"]))
    if clip.get("handTexPath"):
        out.append("    <handTexPath>%s</handTexPath>" % esc(clip["handTexPath"]))
        size = clip.get("handSize") or [48, 48]
        out.append("    <handSize>%s,%s</handSize>" % (fmt(size[0]), fmt(size[1])))
    if clip.get("tracks"):
        out.append("    <tracks>")
        for track in clip["tracks"]:
            if not track.get("keys"):
                continue
            out.append("      <li>")
            out.append("        <target>%s</target><channel>%s</channel>" % (esc(track["target"]), esc(track["channel"])))
            if track.get("pivot"):
                out.append("        <pivot>%s,%s</pivot>" % (fmt(track["pivot"][0]), fmt(track["pivot"][1])))
            keys = sorted(track["keys"], key=lambda k: k["t"])
            out.append("        <keys>" + "".join(
                "<li>%s %s%s</li>" % (fmt(k["t"]), fmt(k["v"]), "" if k.get("ease", "Linear") == "Linear" else " " + k["ease"])
                for k in keys) + "</keys>")
            out.append("      </li>")
        out.append("    </tracks>")
    if clip.get("events"):
        out.append("    <events>")
        for e in sorted(clip["events"], key=lambda e: e["t"]):
            value = "<value>%s</value>" % esc(e["value"]) if e.get("value") else ""
            out.append("      <li><t>%s</t><name>%s</name>%s</li>" % (fmt(e["t"]), esc(e["name"]), value))
        out.append("    </events>")
    out.append("  </%s>" % ANIM_TAG)
    return "\n".join(out)


def file_xml(clips):
    body = "\n\n".join(clip_xml(c) for c in clips)
    return ('<?xml version="1.0" encoding="utf-8"?>\n'
            "<!-- Written by Tools/GraphAnimEditor (Docs/ModularWeapon_GraphAnimEditor.md). Hand edits are kept as long as they stay in this shape. -->\n"
            "<Defs>\n%s\n</Defs>\n" % body)


SAFE_FILE = re.compile(r"^[A-Za-z0-9_\-]+\.xml$")
SAFE_DEFNAME = re.compile(r"^[A-Za-z0-9_]+$")


def write_atomic(path, data):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    tmp = path + ".tmp"
    with open(tmp, "w", encoding="utf-8", newline="\n") as f:
        f.write(data)
    os.replace(tmp, path)


def save(payload):
    file_name = payload.get("file", "")
    if not SAFE_FILE.match(file_name):
        raise ValueError("bad file name: " + file_name)
    clips = payload.get("clips", [])
    names = set()
    for clip in clips:
        if not SAFE_DEFNAME.match(clip.get("defName", "")):
            raise ValueError("bad defName: %r" % clip.get("defName"))
        if clip["defName"] in names:
            raise ValueError("duplicate defName: " + clip["defName"])
        names.add(clip["defName"])
    data = file_xml(clips)
    ET.fromstring(data.split("\n", 1)[1])  # well-formed check
    repo_path = os.path.join(ANIM_DIR, file_name)
    for gdir in graph_def_dirs():
        candidate = os.path.join(gdir, "Animations", file_name)
        if os.path.isfile(candidate):
            repo_path = candidate
            break
    written = [repo_path]
    write_atomic(repo_path, data)
    if MIRROR:
        rel_path = os.path.relpath(repo_path, REPO)
        target = os.path.join(MIRROR, rel_path)
        try:
            write_atomic(target, data)
            written.append(target)
        except OSError as e:
            return {"written": written, "mirrorError": str(e)}
    return {"written": written}


def play(payload):
    name = payload.get("defName", "")
    if name != "stop" and not SAFE_DEFNAME.match(name):
        raise ValueError("bad defName")
    os.makedirs(os.path.dirname(REQUEST_PATH), exist_ok=True)
    with open(REQUEST_PATH, "w", encoding="utf-8") as f:
        f.write("%s\n%s\n%s\n" % (name, "loop" if payload.get("loop", True) else "once", time.time()))
    return {"request": REQUEST_PATH}


# ------------------------------------------------------------------ HTTP

class Handler(SimpleHTTPRequestHandler):
    def __init__(self, *args, **kwargs):
        super().__init__(*args, directory=WEB, **kwargs)

    def log_message(self, fmt_, *args):
        if "/api/" in (args[0] if args else ""):
            sys.stderr.write("%s\n" % (fmt_ % args))

    def send_json(self, value, status=200):
        data = json.dumps(value).encode("utf-8")
        self.send_response(status)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Cache-Control", "no-store")
        self.send_header("Content-Length", str(len(data)))
        self.end_headers()
        self.wfile.write(data)

    def do_GET(self):
        path = urlparse(self.path).path
        try:
            if path == "/api/info":
                return self.send_json({"repo": REPO, "animDir": ANIM_DIR, "mirror": MIRROR, "request": REQUEST_PATH})
            if path == "/api/frames":
                return self.send_json(frames_json())
            if path == "/api/anims":
                return self.send_json(read_anims())
            if path.startswith("/tex/"):
                return self.send_texture(unquote(path[5:]))
        except Exception as e:  # report to the page instead of dropping the connection
            return self.send_json({"error": "%s: %s" % (type(e).__name__, e)}, 500)
        return super().do_GET()

    def send_texture(self, rel):
        full = os.path.normpath(os.path.join(TEXTURES, rel))
        if not full.startswith(TEXTURES + os.sep) or not full.endswith(".png") or not os.path.isfile(full):
            self.send_error(404)
            return
        with open(full, "rb") as f:
            data = f.read()
        self.send_response(200)
        self.send_header("Content-Type", "image/png")
        self.send_header("Cache-Control", "max-age=300")
        self.send_header("Content-Length", str(len(data)))
        self.end_headers()
        self.wfile.write(data)

    def do_POST(self):
        path = urlparse(self.path).path
        length = int(self.headers.get("Content-Length", 0))
        try:
            payload = json.loads(self.rfile.read(length) or b"{}")
            if path == "/api/save":
                return self.send_json(save(payload))
            if path == "/api/play":
                return self.send_json(play(payload))
        except Exception as e:
            return self.send_json({"error": "%s: %s" % (type(e).__name__, e)}, 400)
        self.send_error(404)


def main():
    global MIRROR
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--port", type=int, default=int(os.environ.get("PORT", 8765)))
    parser.add_argument("--mirror", default=os.environ.get("HD_ANIM_MIRROR", DEFAULT_MIRROR),
                        help="installed mod folder that also receives saved clips ('none' to turn off)")
    args = parser.parse_args()
    if args.mirror and args.mirror.lower() != "none" and os.path.isdir(args.mirror) \
            and os.path.normcase(os.path.abspath(args.mirror)) != os.path.normcase(REPO):
        MIRROR = args.mirror
    print("Graph animation editor: http://localhost:%d" % args.port)
    print("  clips:  %s" % ANIM_DIR)
    print("  mirror: %s" % (MIRROR or "(off)"))
    ThreadingHTTPServer(("127.0.0.1", args.port), Handler).serve_forever()


if __name__ == "__main__":
    main()
