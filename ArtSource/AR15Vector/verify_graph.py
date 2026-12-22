"""Check the experimental AR-15 graph Defs and draw review images.

Mirrors GraphWeaponAssembly.Solve: every frame's default parts must all resolve,
and every candidate swap is reported as fits / loose / drops / no mount. Review
images composite the resolved layers with the same 8-direction outline the
modding window draws.

Usage:
    python -I verify_graph.py <output-dir> [--family M14]

With --family only that family's frames are checked, and only its own and shared parts are tried as swaps.
"""
import argparse
import math
import os
import sys
import xml.etree.ElementTree as ET

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, os.path.join(REPO, "ArtSource", "LegacyGraph"))

from publish_textures import full_path  # noqa: E402

DEFS = os.path.join(REPO, "Defs", "ModernWar", "ModularGraph")


def pt(text):
    x, y = text.split(",")
    return float(x), float(y)


def load():
    parts, frames = {}, {}
    for name in os.listdir(DEFS):
        if not name.endswith(".xml"):
            continue
        root = ET.parse(os.path.join(DEFS, name)).getroot()
        for e in root:
            if e.tag.endswith("GraphWeaponPartDef"):
                p = {"defName": e.findtext("defName"), "slot": e.findtext("slot"),
                     "family": e.findtext("family"), "shared": e.findtext("shared") == "true",
                     "required": e.findtext("required") == "true", "layers": [], "parents": [], "sockets": []}
                for li in e.find("layers"):
                    p["layers"].append({"tex": li.findtext("texPath"), "offset": pt(li.findtext("offset")),
                                        "size": pt(li.findtext("size")), "layer": float(li.findtext("layer")),
                                        "motion": li.findtext("motion")})
                if e.find("parents") is not None:
                    for li in e.find("parents"):
                        loose = [x.text for x in li.find("looseTypes")] if li.find("looseTypes") is not None else []
                        p["parents"].append({"type": li.findtext("type"), "positions": li.findtext("positions") == "true",
                                             "anchor": pt(li.findtext("anchor")) if li.findtext("anchor") else None,
                                             "loose": loose, "rail": li.find("screws") is not None})
                if e.find("sockets") is not None:
                    for li in e.find("sockets"):
                        p["sockets"].append({"type": li.findtext("type"), "point": pt(li.findtext("point")),
                                             "capacity": int(li.findtext("capacity") or 1),
                                             "rail": bool(li.findtext("railTrack"))})
                parts[p["defName"]] = p
            elif e.tag.endswith("GraphWeaponFrameDef") and e.find("defaultParts") is not None:
                frames[e.findtext("defName")] = {"family": e.findtext("family"),
                                                 "parts": [li.text for li in e.find("defaultParts")]}
    return parts, frames


def solve(parts, names):
    nodes = [{"part": parts[n], "supported": False, "shift": (0.0, 0.0), "links": []} for n in names]
    usage = {}
    changed = True
    while changed:
        changed = False
        for node in nodes:
            if node["supported"]:
                continue
            claimed, found = {}, []
            ok = True
            for link in node["part"]["parents"]:
                state = None
                for allow_loose in (False, True):
                    for prov in nodes:
                        if not prov["supported"]:
                            continue
                        for i, s in enumerate(prov["part"]["sockets"]):
                            loose = s["type"] != link["type"]
                            if loose and s["type"] not in link["loose"]:
                                continue
                            if loose != allow_loose:
                                continue
                            key = (id(prov), i)
                            # A rail takes several clamped parts; room along it is the game's to check.
                            if not (s["rail"] and link["rail"]) and usage.get(key, 0) + claimed.get(key, 0) >= s["capacity"]:
                                continue
                            state = (prov, s, loose, key, link)
                            break
                        if state:
                            break
                    if state:
                        break
                if not state:
                    ok = False
                    break
                claimed[state[3]] = claimed.get(state[3], 0) + 1
                found.append(state)
            if not ok:
                continue
            for k, v in claimed.items():
                usage[k] = usage.get(k, 0) + v
            node["links"] = found
            for prov, s, loose, key, link in found:
                if link["positions"]:
                    node["shift"] = (prov["shift"][0] + s["point"][0] - link["anchor"][0],
                                     prov["shift"][1] + s["point"][1] - link["anchor"][1])
            node["supported"] = True
            changed = True
    return nodes


def render(nodes, path, scale=0.5, edge=3):
    items = []
    for node in nodes:
        if not node["supported"]:
            continue
        for layer in node["part"]["layers"]:
            items.append((layer["layer"], layer, node["shift"]))
    items.sort(key=lambda t: t[0])
    canvas = Image.new("RGBA", (int(2600 * scale), int((760 + 120) * scale)), (158, 163, 153, 255))
    images = []
    for _, layer, shift in items:
        im = Image.open(full_path(layer["tex"])).convert("RGBA")
        w, h = max(1, round(layer["size"][0] * scale)), max(1, round(layer["size"][1] * scale))
        im = im.resize((w, h), Image.LANCZOS)
        pos = (round((layer["offset"][0] + shift[0]) * scale), round((layer["offset"][1] + shift[1]) * scale + 20 + 120 * scale))
        images.append((im, pos))
    for im, pos in images:
        black = Image.new("RGBA", im.size, (0, 0, 0, 255))
        black.putalpha(im.getchannel("A"))
        for i in range(8):
            a = i * math.pi / 4
            canvas.alpha_composite(black, (pos[0] + round(math.cos(a) * edge), pos[1] + round(math.sin(a) * edge)))
    for im, pos in images:
        canvas.alpha_composite(im, pos)
    canvas.save(path)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("out")
    ap.add_argument("--family", help="check only this family's frames (e.g. M14)")
    args = ap.parse_args()
    os.makedirs(args.out, exist_ok=True)
    parts, frames = load()
    if args.family:
        frames = {k: v for k, v in frames.items() if v["family"] == args.family}
        if not frames:
            sys.exit("no frame of family %s" % args.family)
    failed = False
    for frame, info in sorted(frames.items()):
        names = info["parts"]
        nodes = solve(parts, names)
        bad = [n["part"]["defName"] for n in nodes if not n["supported"]]
        multi = [n["part"]["defName"] for n in nodes if len(n["links"]) > 1]
        loose = [n["part"]["defName"] for n in nodes if any(l[2] for l in n["links"])]
        print("%s: %d parts, unsupported=%s, two-parent=%s, loose=%s" % (frame, len(nodes), bad, multi, loose))
        failed |= bool(bad) or bool(loose)
        render(nodes, os.path.join(args.out, frame + ".png"))
        # Every swap of one slot, as the window would offer it.
        for cand in sorted(parts.values(), key=lambda p: (p["slot"], p["defName"])):
            if cand["defName"] in names:
                continue
            if args.family and not (cand["shared"] or cand["family"] == args.family):
                continue
            nxt = [n for n in names if parts[n]["slot"] != cand["slot"]]
            index = next((i for i, n in enumerate(names) if parts[n]["slot"] == cand["slot"]), len(nxt))
            nxt.insert(min(index, len(nxt)), cand["defName"])
            nodes = solve(parts, nxt)
            me = next(n for n in nodes if n["part"] is cand)
            displaced = []
            if not me["supported"]:
                # Like GraphWeaponAssembly.Install: push off parts holding the sockets it needs.
                types = {l["type"] for l in cand["parents"]} | {t for l in cand["parents"] for t in l["loose"]}
                displaced = [n["part"]["defName"] for n in nodes
                             if n["supported"] and any(link[1]["type"] in types for link in n["links"])]
                if displaced:
                    nodes = solve(parts, [n for n in nxt if n not in displaced])
                    me = next(n for n in nodes if n["part"] is cand)
            if not me["supported"]:
                state = "no mount"
            else:
                dropped = displaced + [n["part"]["defName"] for n in nodes if not n["supported"]]
                state = ("LOOSE " if any(l[2] for l in me["links"]) else "") + ("drops %s" % dropped if dropped else "fits")
            print("    %-28s %s" % (cand["defName"], state))
    if "HDG_Frame_AR15_M4A1" not in frames:
        sys.exit(1 if failed else 0)
    # Demonstration swaps: long barrel into the carbine, carbine barrel into the M16A2.
    demo = list(frames["HDG_Frame_AR15_M4A1"]["parts"])
    demo[demo.index("HDG_AR15_Barrel_145")] = "HDG_AR15_Barrel_20A2"
    demo[demo.index("HDG_AR15_GasTube_Carbine")] = "HDG_AR15_GasTube_Rifle"
    demo[demo.index("HDG_AR15_Handguard_M4")] = "HDG_AR15_Handguard_A2"
    render(solve(parts, demo), os.path.join(args.out, "demo_M4A1_with_20in_barrel.png"))
    sys.exit(1 if failed else 0)


if __name__ == "__main__":
    main()
