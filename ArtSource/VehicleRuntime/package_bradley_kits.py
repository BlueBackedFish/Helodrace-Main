"""Publish the M3A3 Bradley (Standard / BUSK III settings 1-2 / Iron Fist) to an Arsenal checkout.

Source: ArtSource/M3A3BradleyBUSK rest build (output/) + posed state builds (states/<name>/output,
render_states.py). One merged model gives every variant: base layers carry no kit, and each kit
piece is a layer with a `requires` condition the game resolves from the installed upgrades:
  busk (either BUSK III setting), busk1, busk2, ironfist; "!flag" negates; comma = all must hold.
BRAT tiles and track skirts are per-module crops (one layer per module per state/direction).

Writes <mod>/Textures/Vehicles/M3A3/Kits/**, <mod>/Defs/Vehicles/M3A3Art.xml and the size /
module list in <mod>/Defs/Vehicles/M3A3.xml. Usage:
  python ArtSource/VehicleRuntime/package_bradley_kits.py --mod-root <Helodrace-LobosArsenal>
"""
from pathlib import Path
import argparse
import json
import math
import shutil
import sys
import xml.etree.ElementTree as E

import numpy as np
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT/"ArtSource/VehiclePipeline"))
import pipeline as P
from images import resize_linear
from outline_review import black_outline

VEHICLE = ROOT/"ArtSource/M3A3BradleyBUSK"
NS = "Helodrace.LobosArsenal.Vehicles."
TEXTURE_ROOT = "Vehicles/M3A3/Kits"
HULL_STATES = {"roof_closed_ramp_closed": "output", "roof_open_ramp_closed": "states/roof_open/output",
               "roof_closed_ramp_open": "states/ramp_open/output", "roof_open_ramp_open": "states/all_open/output"}
TURRET_STATES = {"stowed": "output", "deployed": "states/all_open/output"}
DIRECTIONS = ("north", "east", "south", "west")
# Turret renders are top-down "east" (gun to screen-right); other facings rotate the canvas about the pivot.
TURRET_ROTATION = {"east": 0, "north": 90, "west": 180, "south": -90}
OLD_DRAW_SIZE, OLD_ORTHO = 6.19354839, 8.7
HEALTH = {"brat": 100, "skirt": 140}


def vec(v):
    return "("+",".join(f"{float(x):.8f}" for x in v)+")"


def parse(text):
    return [float(x) for x in text.strip("()").split(",")]


def setv(parent, tag, value):
    node = parent.find(tag)
    if node is None:
        node = E.SubElement(parent, tag)
    node.text = str(value)
    return node


def write(root, path):
    E.indent(root, space="  ")
    E.ElementTree(root).write(path, encoding="utf-8", xml_declaration=True)


class Camera:
    """The pipeline's orthographic game cameras (blender_build.aim), for projecting 3D points."""

    def __init__(self, render):
        self.k = render["master"]/render["ortho_scale"]
        self.half = render["master"]/2
        self.render = render

    def hull(self, direction, point):
        r = self.render
        e, a = math.radians(r["hull_elevation"]), math.radians(r["hull_directions"][direction]["azimuth"])
        fwd = -np.array([math.cos(e)*math.cos(a), math.cos(e)*math.sin(a), math.sin(e)])
        up = np.array([0, 0, 1.0])-fwd*fwd[2]
        up /= np.linalg.norm(up)
        right = np.cross(fwd, up)
        d = np.asarray(point)-np.array(r["hull_view_targets"][direction])
        return [self.half+d @ right*self.k, self.half-d @ up*self.k]

    def turret(self, direction, point):
        # top-down east: screen right = world -Y (forward), screen up = world +X (left)
        d = np.asarray(point)-np.array(self.render["turret_pivot"])
        x, y = -d[1]*self.k, d[0]*self.k
        t = math.radians(TURRET_ROTATION[direction])
        x, y = x*math.cos(t)-y*math.sin(t), x*math.sin(t)+y*math.cos(t)
        return [self.half+x, self.half-y]


def geometry():
    profile = P.read_json(VEHICLE/"vehicle.json")
    model = P.read_obj(profile["sources"]["obj"]["path"])
    vertices = np.array([P.transform(v, profile["axes"]) for v in model["vertices"]])
    selection = P.partition(model, profile)
    return profile, model, vertices, selection


def module_specs(profile, model, vertices, selection):
    """Module per BRAT tile / skirt panel: id, frame, outward normal (game frame), PCA box volume."""
    layers = {d["id"]: d for d in profile["damage_layers"]}
    out = []
    pivot = np.array(next(r for r in profile["rigs"] if r["id"] == "TURRET_YAW")["pivot"])
    for key, family in (("bratUpper", "brat"), ("bratLower", "brat"), ("bratTurret", "brat"), ("skirts", "skirt")):
        spec = layers[key]
        groups = [[p] for p in spec["parts"]] if spec["segments"] is True else spec["segments"]
        for members in groups:
            faces = [f for p in members for f in selection[p]]
            co = vertices[sorted({v for f in faces for v in model["faces"][f]["vertices"]})]
            centre = co.mean(0)
            normals, areas = [], []
            for f in faces:
                q = vertices[model["faces"][f]["vertices"]]
                n = np.sum(np.cross(q[1:-1]-q[0], q[2:]-q[0]), axis=0)
                if np.linalg.norm(n) > 0:
                    normals.append(n/np.linalg.norm(n)); areas.append(np.linalg.norm(n)/2)
            normals, areas = np.array(normals), np.array(areas)
            # side tiles / skirts face straight out sideways, front tiles forward and up,
            # turret tiles radially out from the yaw axis
            if key == "bratTurret":
                outward = np.append((centre-pivot)[:2], 0)
            else:
                outward = np.array([np.sign(centre[0]), 0, 0]) if abs(centre[0]) > 1.4 else np.array([0, -1.0, .6])
            facing = normals @ (outward/np.linalg.norm(outward)) > .7
            n = (normals[facing]*areas[facing, None]).sum(0) if facing.any() else outward
            n /= np.linalg.norm(n)
            _, _, frame = np.linalg.svd(co-centre, full_matrices=False)
            volume = float(np.prod(np.ptp((co-centre) @ frame.T, axis=0)))
            side = "L" if centre[0] > 1.4 else "R" if centre[0] < -1.4 else "F"
            out.append(dict(layer=key, family=family, members=members, centre=centre, side="T" if key == "bratTurret" else side,
                            turret=key == "bratTurret",
                            normal=[-n[0], n[2], -n[1]], volume=max(volume, 1e-4)))
    counters = {}
    for m in sorted(out, key=lambda m: (m["family"], m["side"], m["layer"], m["centre"][1], -m["centre"][2])):
        prefix = ("SKIRT_"+m["side"]) if m["family"] == "skirt" else \
            "BRAT_"+m["side"]+("L" if m["layer"] == "bratLower" else "")
        counters[prefix] = counters.get(prefix, 0)+1
        m["id"] = f"{prefix}_{counters[prefix]:02d}"
    return out


def crop(image, dest, rel):
    box = image.getchannel("A").getbbox()
    if box is None:
        return None
    path = dest/rel
    path.parent.mkdir(parents=True, exist_ok=True)
    image.crop(box).save(path)
    return dict(file=rel, x=box[0], y=image.height-box[3], width=box[2]-box[0], height=box[3]-box[1])


def segment_images(out_dir, view, key, size):
    """{segment index: full-canvas RGBA} rebuilt from the pipeline atlas."""
    meta = json.loads((out_dir/f"{view}__{key}_atlas.json").read_text())
    atlas = Image.open(out_dir/f"{view}__{key}_atlas.png").convert("RGBA")
    result = {}
    for e in meta["segments"]:
        x, y, w, h = e["atlas"]
        canvas = Image.new("RGBA", (size, size))
        canvas.paste(atlas.crop((x, y, x+w, y+h)), tuple(e["canvas"]))
        result[e["index"]] = (canvas, e["depth"])
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--mod-root", type=Path, required=True)
    mod = parser.parse_args().mod_root.resolve()
    defs, textures = mod/"Defs/Vehicles", mod/"Textures"/TEXTURE_ROOT
    if textures.exists():
        shutil.rmtree(textures)
    textures.mkdir(parents=True)
    rest = json.loads((VEHICLE/"output/report.json").read_text())["render"]
    for folder in {*HULL_STATES.values(), *TURRET_STATES.values()}:
        r = json.loads((VEHICLE/folder/"report.json").read_text())["render"]
        if abs(r["ortho_scale"]-rest["ortho_scale"]) > 1e-6 or r["hull_view_targets"] != rest["hull_view_targets"]:
            raise ValueError(f"{folder}: state build framing differs from the rest build; rebuild the states")
    size = rest["master"]
    camera = Camera(rest)
    for direction in DIRECTIONS:
        got = camera.hull(direction, rest["turret_pivot"])
        want = rest["hull_directions"][direction]["turret_anchor_pixels"]
        if max(abs(g-w) for g, w in zip(got, want)) > 1.0:
            raise ValueError(f"Projection check failed for {direction}: {got} vs {want}")
    profile, model, vertices, selection = geometry()
    modules = module_specs(profile, model, vertices, selection)
    by_segment = {(m["layer"], i+1): m for key in ("bratUpper", "bratLower", "bratTurret", "skirts")
                  for i, m in enumerate([m for m in modules if m["layer"] == key])}
    draw_size = OLD_DRAW_SIZE*rest["ortho_scale"]/OLD_ORTHO

    bradley = E.parse(defs/"M3A3.xml").getroot()
    props = bradley.find(f".//li[@Class='{NS}CompProperties_Bradley']")
    art_tree = E.parse(defs/"M3A3Art.xml")
    art = art_tree.getroot()[0]
    old_anchors = {n.findtext("direction"): n for n in art.find("anchors")}
    old_size = float(props.findtext("drawSize"))
    for tag in ("states", "anchors", "towMuzzles", "modulePositions"):
        node = art.find(tag)
        if node is not None:
            art.remove(node)
    states, anchors, muzzles, positions = (E.SubElement(art, t) for t in ("states", "anchors", "towMuzzles", "modulePositions"))

    def add_layer(layers, entry, **extra):
        if entry is None:
            return
        li = E.SubElement(layers, "li")
        for k, v in {**entry, **extra}.items():
            setv(li, k, str(v).lower() if isinstance(v, bool) else v)

    for direction in DIRECTIONS:
        view = f"hull_{direction}"
        for state, folder in HULL_STATES.items():
            out = VEHICLE/folder
            node = E.SubElement(states, "li")
            setv(node, "key", f"{direction}:hull:{state}")
            layers = E.SubElement(node, "layers")
            rel = lambda name: f"Hull/{state}/{direction}/{name}.png"
            add_layer(layers, crop(Image.open(out/f"{view}.png").convert("RGBA"), textures, rel("base")))
            for index, (image, _) in sorted(segment_images(out, view, "skirts", size).items()):
                module = by_segment[("skirts", index)]
                entry = crop(image, textures, rel(module["id"]))
                add_layer(layers, entry, requires="!busk1")
                add_layer(layers, entry, requires="busk1", module=module["id"])
            add_layer(layers, crop(Image.open(out/f"{view}__buskHullKit.png").convert("RGBA"), textures, rel("busk_kit")),
                      requires="busk")
            tiles = []
            for key, need in (("bratLower", "busk2"), ("bratUpper", "busk")):
                for index, (image, depth) in segment_images(out, view, key, size).items():
                    tiles.append((depth, key, index, image, need))
            for depth, key, index, image, need in sorted(tiles, key=lambda t: -t[0]):
                module = by_segment[(key, index)]
                add_layer(layers, crop(image, textures, rel(module["id"])), requires=need, module=module["id"])
            for key, component, need in (("leftHeadlight", "leftHeadlight", "!busk"), ("rightHeadlight", "rightHeadlight", "!busk"),
                                         ("buskLeftHeadlight", "leftHeadlight", "busk"), ("buskRightHeadlight", "rightHeadlight", "busk")):
                add_layer(layers, crop(Image.open(out/f"{view}__{key}.png").convert("RGBA"), textures, rel(key)),
                          component=component, requires=need)
        for state, folder in TURRET_STATES.items():
            out = VEHICLE/folder
            node = E.SubElement(states, "li")
            setv(node, "key", f"{direction}:turret:{state}")
            layers = E.SubElement(node, "layers")
            turn = lambda name: Image.open(out/f"{name}.png").convert("RGBA").rotate(TURRET_ROTATION[direction])
            rel = lambda name: f"Turret/{state}/{direction}/{name}.png"
            add_layer(layers, crop(turn("turret_east"), textures, rel("base")))
            # BUSK III turret tiles: only without Iron Fist, far to near
            for index, (image, depth) in sorted(segment_images(out, "turret_east", "bratTurret", size).items(), key=lambda kv: -kv[1][1]):
                module = by_segment[("bratTurret", index)]
                add_layer(layers, crop(image.rotate(TURRET_ROTATION[direction]), textures, rel(module["id"])),
                          requires="busk,!ironfist", module=module["id"])
            for key, extra in (("turret_east__commanderViewer", {}), ("turret_east__gunnerSight", {"component": "gunnerSight"}),
                               ("turret_east__buskTurretKit", {"requires": "busk"}), ("turret_east__ironFist", {"requires": "ironfist"}),
                               ("turret_east__ironFistFront", {"requires": "ironfist", "component": "ironFistFront"}),
                               ("turret_east__ironFistRear", {"requires": "ironfist", "component": "ironFistRear"})):
                add_layer(layers, crop(turn(key), textures, rel(key.split("__")[1])), **extra)
            add_layer(layers, crop(turn("barrel_east"), textures, rel("gun")), recoiling=True)

        # Anchors: keep the turret pivot where the old art put it in the world (gameplay offsets,
        # VF turret renderProperties and muzzles stay valid); turretOffset is no longer needed.
        old = old_anchors[direction]
        old_pixel, old_offset, old_turret = parse(old.findtext("pixel")), parse(old.findtext("drawOffset")), parse(old.findtext("turretOffset"))
        world = np.array([old_offset[0]+(old_pixel[0]/1024-.5)*old_size+old_turret[0],
                          old_offset[1]+(.5-old_pixel[1]/1024)*old_size+old_turret[1]])
        pixel = rest["hull_directions"][direction]["turret_anchor_pixels"]
        offset = world-np.array([(pixel[0]/size-.5)*draw_size, (.5-pixel[1]/size)*draw_size])
        anchor = E.SubElement(anchors, "li")
        for k, v in dict(direction=direction, pixel=vec(pixel), drawOffset=vec(offset), turretOffset=vec([0, 0])).items():
            setv(anchor, k, v)
        for m in modules:
            p = E.SubElement(positions, "li")
            pixel = camera.turret(direction, m["centre"]) if m["turret"] else camera.hull(direction, m["centre"])
            for k, v in dict(direction=direction, module=m["id"], pixel=vec(pixel)).items():
                setv(p, k, v)

    # TOW muzzle (deployed): the launcher's front-most points after the TOW_DEPLOY rotation.
    rig = next(r for r in profile["rigs"] if r["id"] == "TOW_DEPLOY")
    tow = vertices[sorted({v for p in rig["parts"] for f in selection[p] for v in model["faces"][f]["vertices"]})]
    a = math.radians(rig["open_degrees"])
    rot = np.array([[math.cos(a), 0, math.sin(a)], [0, 1, 0], [-math.sin(a), 0, math.cos(a)]])
    tow = (tow-rig["pivot"]) @ rot.T+rig["pivot"]
    mouth = tow[tow[:, 1] < tow[:, 1].min()+.02].mean(0)
    for direction in DIRECTIONS:
        m = E.SubElement(muzzles, "li")
        setv(m, "direction", direction)
        setv(m, "pixel", vec(camera.turret(direction, mouth)))

    # Module list (M3A3.xml): BRAT tiles reactive, skirts non-reactive (BUSK setting 1 only).
    module_list = props.find("modules")
    module_list.clear()
    for m in modules:
        li = E.SubElement(module_list, "li")
        for k, v in dict(id=m["id"], turret=str(m["turret"]).lower(), reactive=str(m["family"] == "brat").lower(), health=HEALTH[m["family"]],
                         volume=f"{m['volume']:.10f}", normal=vec(m["normal"])).items():
            setv(li, k, v)
    setv(props, "drawSize", f"{draw_size:.8f}")
    setv(props, "textureRoot", TEXTURE_ROOT)
    for graphic in bradley.iter("graphicData"):
        if graphic.find("drawSize") is not None and graphic.findtext("texPath", "").startswith("Vehicles/M3A3/vehicle"):
            setv(graphic, "drawSize", vec([draw_size, draw_size]))
    write(bradley, defs/"M3A3.xml")
    write(art_tree.getroot(), defs/"M3A3Art.xml")

    # Composite sprites for VF menus / icons (outlined, Standard and kit previews).
    outline = int(props.findtext("outlineWidth"))

    def composite(direction, flags):
        hull = Image.new("RGBA", (size, size))
        node = next(s for s in states if s.findtext("key") == f"{direction}:hull:roof_closed_ramp_closed")
        tur = next(s for s in states if s.findtext("key") == f"{direction}:turret:stowed")

        def stack(canvas, state):
            for li in state.find("layers"):
                need = li.findtext("requires") or ""
                if any((t[1:] in flags) if t.startswith("!") else (t not in flags) for t in filter(None, need.split(","))):
                    continue
                im = Image.open(textures/li.findtext("file")).convert("RGBA")
                x, y = int(li.findtext("x")), int(li.findtext("y"))
                layer = Image.new("RGBA", (size, size))
                layer.paste(im, (x, size-y-im.height))
                canvas = Image.alpha_composite(canvas, layer)
            return canvas
        hull = black_outline(stack(hull, node), outline)
        turret = black_outline(stack(Image.new("RGBA", (size, size)), tur), outline)
        ax, ay = rest["hull_directions"][direction]["turret_anchor_pixels"]
        full = hull.copy()
        full.alpha_composite(turret, (round(ax-size/2), round(ay-size/2)))
        return full, turret
    sprites = mod/"Textures/Vehicles/M3A3"
    for direction in DIRECTIONS:
        full, turret = composite(direction, set())
        full.save(sprites/f"vehicle_{direction}.png")
        turret.save(sprites/f"turret_{direction}.png")
    composite("east", set())[0].save(sprites/"UI.png")
    composite("east", {"busk", "busk1"})[0].save(sprites/"BUSK1Kit.png")
    composite("east", {"busk", "busk2"})[0].save(sprites/"BUSKKit.png")
    composite("east", {"ironfist"})[0].save(sprites/"IronFistKit.png")

    board = Image.new("RGB", (4*300, 300), (67, 70, 72))
    draw = ImageDraw.Draw(board)
    for i, (label, flags) in enumerate([("Standard", set()), ("BUSK 1", {"busk", "busk1"}), ("BUSK 2", {"busk", "busk2"}),
                                        ("BUSK 2 + Iron Fist", {"busk", "busk2", "ironfist"})]):
        thumb = resize_linear(composite("east", flags)[0], 300)
        board.paste(thumb, (i*300, 0), thumb)
        draw.text((i*300+6, 6), label, fill="white")
    report = ROOT/"ArtSource/VehicleRuntime/output"
    report.mkdir(parents=True, exist_ok=True)
    board.save(report/"bradley_kits_sheet.png")
    (report/"bradley_kits.json").write_text(json.dumps(dict(
        draw_size=draw_size, ortho_scale=rest["ortho_scale"], states=len(states), modules=len(modules),
        module_positions=len(positions), texture_root=TEXTURE_ROOT), indent=2)+"\n")
    print(f"BRADLEY_KITS_PASS: {len(states)} states, {len(modules)} modules, drawSize {draw_size:.4f}")


if __name__ == "__main__":
    main()
