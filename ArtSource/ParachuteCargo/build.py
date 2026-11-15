"""Build the 3D airdrop cargo models and publish their four-view sprites.

Models (one model unit = one game tile, forward -Y, up +Z, ground at Z=0, root at the footprint centre):
  HD_CargoBundle            1x1 soft cargo bag on a plywood skid, FDE canvas and coyote webbing (Main).
  HD_FreeDropBundle         1x1 free-drop bundle: a slightly larger bag on a stacked honeycomb crush pad, with
                            foam corner bumpers and a foam top cushion; no parachute hardware (Main).
  HDA_HELLVADSCargoPlatform 3x5 HELLVADS cargo platform: metal deck, side rails, tie-downs, corner clevises (Lobos).
  HDA_HELLVADSCargoLoad     netted FDE load stack, rendered with the platform's cameras as a descent overlay (Lobos).

Presentation follows IndustrialMachines/PRESENTATION_CALIBRATION.md: 256 px per footprint tile on the long side,
ortho scale and drawSize 1.5 x long side (170.6667 px per game unit), four real 64-degree orthographic views,
a constant 12 px black outline, at least 12 px clear margin, fixed RGB Emission only (no lights, shadows or AO).
These are not stuff-tinted, so no material masks are published. The shared canopy sprite is cut from the
HELLVADS canopy render. Sling attachment points are projected through every camera into registration.json.

    & 'C:/Program Files/Blender Foundation/Blender 5.1/blender.exe' -b --python-exit-code 1 --python ArtSource/ParachuteCargo/build.py -- --lobos ../Helodrace-LobosArsenal
"""
from pathlib import Path
import sys, math, json, hashlib, os, tempfile
import bpy
import numpy as np
from mathutils import Vector
from bpy_extras.object_utils import world_to_camera_view

HERE = Path(__file__).resolve().parent
MAIN = HERE.parent.parent
sys.path.insert(0, str(HERE.parent / 'IndustrialMachines'))
import sprite_common as s

args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
LOBOS = (MAIN / args[args.index('--lobos') + 1]).resolve() if '--lobos' in args else (MAIN.parent / 'Helodrace-LobosArsenal')
OUTLINE = 12
DIRECTIONS = [('north', -90), ('east', 0), ('south', 90), ('west', 180)]

s.start()
scene = bpy.context.scene
scene['presentation_rule'] = 'one_model_unit_per_game_tile'
scene['outline_pixels'] = OUTLINE

# Display sRGB, top / front / side. FDE canvas, coyote webbing, birch plywood, neutral platform metal.
fde = s.pal('FDE_canvas_', [(170, 147, 110), (152, 130, 96), (139, 118, 86)], False)
fde_cover = s.pal('FDE_cover_flap_', [(181, 158, 120), (160, 138, 103), (146, 125, 92)], False)
coyote = s.pal('Coyote_webbing_', [(122, 101, 71), (108, 89, 62), (99, 81, 57)], False)
ply = s.pal('Plywood_skid_', [(203, 174, 128), (178, 149, 106), (165, 137, 97)], False)
runner = s.pal('Skid_runner_', [(141, 112, 76), (121, 95, 63), (111, 87, 57)], False)
hardware = s.pal('Suspension_hardware_', [(92, 92, 88), (74, 74, 71), (66, 66, 63)], False)
deck = s.pal('Platform_deck_', [(150, 152, 149), (128, 130, 127), (118, 120, 117)], False)
rail = s.pal('Platform_side_rail_', [(176, 178, 175), (146, 148, 145), (136, 138, 135)], False)
recess = s.pal('Deck_panel_joint_', [(86, 88, 86), (76, 78, 76), (70, 72, 70)], False)
crate = s.pal('FDE_crate_', [(160, 136, 100), (141, 119, 87), (129, 109, 79)], False)
crate_b = s.pal('FDE_crate_dark_', [(144, 121, 88), (126, 105, 76), (116, 97, 70)], False)
drum = s.pal('Coyote_drum_', [(118, 100, 72), (104, 88, 63), (96, 81, 58)], False)
net = s.pal('Cargo_net_', [(96, 80, 56), (86, 71, 50), (80, 66, 46)], False)

groups = {}
def tag(name):
    def deco(fn):
        def run(*a, **k):
            before = set(scene.objects)
            fn(*a, **k)
            groups.setdefault(name, []).extend(o for o in scene.objects if o not in before)
        return run
    return deco

anchors = {}

@tag('bundle')
def bundle():
    for x in (-.30, .30):
        s.cube('Bundle_01_skid_runner', (x, 0, .025), (.10, .90, .05), runner)
    s.cube('Bundle_02_plywood_skid', (0, 0, .07), (.92, .92, .04), ply)
    s.cube('Bundle_03_honeycomb_pad', (0, 0, .105), (.84, .84, .03), s.pal('Honeycomb_pad_', [(196, 166, 117), (176, 147, 101), (163, 136, 93)], False))
    s.cube('Bundle_04_canvas_bag', (0, 0, .29), (.84, .84, .34), fde)
    s.cube('Bundle_05_cover_flap', (0, 0, .475), (.78, .78, .05), fde_cover)
    s.cube('Bundle_06_gathered_top', (0, 0, .515), (.30, .30, .04), fde)
    # Two straps each way over the top and down every face, plus a girth strap.
    for d in (-.19, .19):
        s.cube('Bundle_07_strap_X', (0, d, .505), (.86, .07, .012), coyote)
        s.cube('Bundle_07_strap_Y', (d, 0, .507), (.07, .86, .012), coyote)
        for sx in (-1, 1):
            s.cube('Bundle_08_strap_side_X', (sx * .426, d, .29), (.012, .07, .40), coyote)
            s.cube('Bundle_08_strap_side_Y', (d, sx * .426, .29), (.07, .012, .40), coyote)
    for sx in (-1, 1):
        s.cube('Bundle_09_girth_X', (sx * .427, 0, .25), (.012, .86, .06), coyote)
        s.cube('Bundle_09_girth_Y', (0, sx * .427, .25), (.86, .012, .06), coyote)
    pts = []
    for sx in (-1, 1):
        for sy in (-1, 1):
            p = (sx * .36, sy * .36, .53)
            s.ring('Bundle_10_suspension_D_ring', p, .045, .028, .02, hardware, axis='X' if sx * sy > 0 else 'Y')
            pts.append(p)
    anchors['HD_CargoBundle'] = pts

# Free drop: no canopy, so the impact is taken by a deep kraft honeycomb stack under the bag, foam
# bumpers on the vertical edges and a foam cushion on top. The bag is a little larger than the
# parachute bundle and the whole load fills more of its tile.
honeycomb_a = s.pal('Honeycomb_layer_light_', [(204, 176, 128), (184, 156, 111), (171, 145, 102)], False)
honeycomb_b = s.pal('Honeycomb_layer_dark_', [(178, 150, 106), (160, 133, 93), (148, 123, 86)], False)
liner = s.pal('Pad_divider_sheet_', [(120, 98, 68), (106, 86, 59), (98, 80, 55)], False)
foam = s.pal('FDE_foam_bumper_', [(196, 181, 148), (176, 161, 129), (163, 149, 119)], False)

@tag('freedrop')
def freedrop():
    for x in (-.33, .33):
        s.cube('FreeDrop_01_skid_runner', (x, 0, .025), (.11, .96, .05), runner)
    s.cube('FreeDrop_02_plywood_skid', (0, 0, .07), (.98, .98, .04), ply)
    # Three honeycomb layers separated by dark divider sheets: the crush pad.
    z = .09
    for i, mats in enumerate((honeycomb_a, honeycomb_b, honeycomb_a)):
        s.cube(f'FreeDrop_03_honeycomb_layer_{i}', (0, 0, z + .03), (.94, .94, .06), mats)
        z += .06
        s.cube(f'FreeDrop_04_divider_sheet_{i}', (0, 0, z + .005), (.95, .95, .01), liner)
        z += .01
    base = z  # top of the crush pad
    s.cube('FreeDrop_05_plywood_load_board', (0, 0, base + .015), (.92, .92, .03), ply)
    base += .03
    bag_h = .36
    s.cube('FreeDrop_06_canvas_bag', (0, 0, base + bag_h / 2), (.86, .86, bag_h), fde)
    s.cube('FreeDrop_07_cover_flap', (0, 0, base + bag_h + .02), (.80, .80, .04), fde_cover)
    s.cube('FreeDrop_08_foam_top_cushion', (0, 0, base + bag_h + .065), (.62, .62, .05), foam)
    top = base + bag_h + .09
    # Foam edge bumpers on all four vertical edges of the bag.
    for sx in (-1, 1):
        for sy in (-1, 1):
            s.cube('FreeDrop_09_foam_corner_bumper', (sx * .43, sy * .43, base + bag_h / 2 + .01), (.13, .13, bag_h + .04), foam)
    # Webbing: two straps each way over the cushion and down to the skid, plus a girth strap.
    for d in (-.2, .2):
        s.cube('FreeDrop_10_strap_X', (0, d, top + .006), (.90, .07, .012), coyote)
        s.cube('FreeDrop_10_strap_Y', (d, 0, top + .008), (.07, .90, .012), coyote)
        for sx in (-1, 1):
            s.cube('FreeDrop_11_strap_side_X', (sx * .436, d, (top + .07) / 2), (.012, .07, top - .07), coyote)
            s.cube('FreeDrop_11_strap_side_Y', (d, sx * .436, (top + .07) / 2), (.07, .012, top - .07), coyote)
    for sx in (-1, 1):
        s.cube('FreeDrop_12_girth_X', (sx * .437, 0, base + bag_h * .45), (.012, .74, .06), coyote)
        s.cube('FreeDrop_12_girth_Y', (0, sx * .437, base + bag_h * .45), (.74, .012, .06), coyote)

@tag('platform')
def platform():
    width, length = 2.9, 4.9
    for sx in (-1, 1):
        s.cube('Platform_01_side_rail', (sx * (width / 2 - .05), 0, .09), (.10, length, .18), rail)
        for i in range(10):
            y = -length / 2 + .35 + i * (length - .7) / 9
            s.ring('Platform_02_tie_down_ring', (sx * (width / 2 - .04), y, .19), .05, .032, .02, hardware, axis='Y')
    panels = 10
    for i in range(panels):
        y = -length / 2 + (i + .5) * length / panels
        s.cube('Platform_03_deck_panel', (0, y, .10), (width - .2, length / panels - .03, .12), deck)
        s.cube('Platform_04_panel_joint', (0, y + length / panels / 2 - .007, .085), (width - .2, .02, .10), recess)
    for sy in (-1, 1):
        s.cube('Platform_05_end_bracket', (0, sy * (length / 2 + .03), .10), (width - .4, .08, .14), recess)
        for x in (-.75, .75):
            s.cube('Platform_06_extraction_lug', (x, sy * (length / 2 + .05), .17), (.14, .10, .12), hardware)
    pts = []
    for sx in (-1, 1):
        for sy in (-1, 1):
            p = (sx * (width / 2 - .05), sy * (length / 2 - .12), .26)
            s.cube('Platform_07_suspension_clevis', (p[0], p[1], .20), (.13, .13, .10), hardware)
            s.ring('Platform_08_clevis_ring', p, .06, .036, .025, hardware, axis='X')
            pts.append(p)
    anchors['HDA_HELLVADSCargoPlatform'] = pts

@tag('load')
def load():
    # A generic netted load resting on the deck (Z = 0.16): two tight columns of FDE crates and coyote
    # drums on top, held by a cargo net. Crates touch so the outlined silhouette has no internal gaps.
    z0 = .16
    rows = [(-1.82, 1.10, (.62, .55)), (-.72, 1.10, (.74, .66)), (.38, 1.10, (.58, .70)), (1.48, 1.10, (.66, .52))]
    tops = []
    for y, depth, heights in rows:
        for x, h, mats in ((-.64, heights[0], crate), (.64, heights[1], crate_b)):
            size = (1.28, depth, h)
            s.cube('Load_01_crate', (x, y, z0 + h / 2), size, mats)
            s.cube('Load_02_crate_lid_band', (x, y, z0 + h - .02), (1.29, .08, .04), coyote)
            tops.append((x, y, size, z0 + h))
    for x in (-.30, .30):
        s.cyl('Load_03_drum', (x - .64 + .64, -.72, z0 + .74 + .13), .24, .26, drum)
    def height_at(x, y):
        h = z0
        for cx, cy, size, top in tops:
            if abs(x - cx) <= size[0] / 2 + .03 and abs(y - cy) <= size[1] / 2 + .03:
                h = max(h, top)
        if abs(y + .72) < .3 and abs(x) < .6:
            h = max(h, z0 + 1.0)
        return h + .02
    for x in np.linspace(-1.20, 1.20, 7):
        points = [Vector((x, y, height_at(x, y))) for y in np.linspace(-2.36, 2.02, 26)]
        s.path('Load_04_net_cord_long', points, .016, net)
    for y in np.linspace(-2.25, 1.95, 9):
        points = [Vector((x, y, height_at(x, y))) for x in np.linspace(-1.27, 1.27, 14)]
        s.path('Load_04_net_cord_cross', points, .016, net)

bundle(); freedrop(); platform(); load()
assert all(o.type != 'LIGHT' for o in scene.objects)
assert all(n.type != 'BSDF_PRINCIPLED' for m in bpy.data.materials if m.use_nodes for n in m.node_tree.nodes)

def shape_hash(objects):
    bpy.context.view_layer.update()
    data = [[o.name, [list(r) for r in o.matrix_world], [list(v.co) for v in o.data.vertices],
             [[list(p.vertices), p.material_index] for p in o.data.polygons],
             [[m.name, list(m.diffuse_color)] for m in o.data.materials]]
            for o in sorted(objects, key=lambda o: o.name) if o.type == 'MESH']
    return hashlib.sha256(json.dumps(data, separators=(',', ':')).encode()).hexdigest()

def outline(path, radius):
    """Black alpha dilation beneath the render, the shared building outline."""
    im = bpy.data.images.load(str(path), check_existing=False); im.colorspace_settings.name = 'Non-Color'
    w, h = im.size; p = np.empty(w * h * 4, np.float32); im.pixels.foreach_get(p); p = p.reshape(h, w, 4)
    a = p[:, :, 3]; padded = np.pad(a, radius); grown = np.zeros_like(a)
    for dy in range(-radius, radius + 1):
        for dx in range(-radius, radius + 1):
            if dx * dx + dy * dy <= radius * radius:
                np.maximum(grown, padded[radius + dy:radius + dy + h, radius + dx:radius + dx + w], out=grown)
    ratio = np.divide(a, grown, out=np.zeros_like(a), where=grown > 0)
    p[:, :, :3] *= ratio[:, :, None]; p[:, :, 3] = grown
    out = bpy.data.images.new('Outlined', w, h, alpha=True); out.colorspace_settings.name = 'Non-Color'
    out.pixels.foreach_set(p.ravel()); out.file_format = 'PNG'
    tmp = str(path) + '.tmp.png'; out.filepath_raw = tmp; out.save(); os.replace(tmp, path)
    return p

def publish(stem, objects, footprint, dest, frame_objects=None):
    """Four real 64-degree views of `objects` at the calibrated density; returns registration."""
    frame_objects = frame_objects or objects
    for o in scene.objects:
        if o.type == 'MESH': o.hide_render = o not in objects
    scale = 1.5 * max(footprint); resolution = 256 * max(footprint)
    points = [o.matrix_world @ v.co for o in frame_objects for v in o.data.vertices]
    target = Vector((0, 0, 0)); cams = []; vertical = []; horizontal = 0
    for name, az in DIRECTIONS:
        a, e = math.radians(az), math.radians(64)
        data = bpy.data.cameras.new(stem + '_' + name); data.type = 'ORTHO'; data.ortho_scale = scale
        c = bpy.data.objects.new(stem + '_camera_' + name, data); scene.collection.objects.link(c)
        c.location = target + 20 * Vector((math.cos(a) * math.cos(e), math.sin(a) * math.cos(e), math.sin(e)))
        c.rotation_euler = (target - c.location).to_track_quat('-Z', 'Y').to_euler()
        q = c.rotation_euler.to_quaternion(); right, up = q @ Vector((1, 0, 0)), q @ Vector((0, 1, 0))
        vertical.extend(p.dot(up) for p in points); horizontal = max(horizontal, max(abs(p.dot(right)) for p in points))
        cams.append((name, c))
    limit = scale / 2 - (12 + OUTLINE) * scale / resolution
    lower, upper = max(vertical) - limit, min(vertical) + limit
    assert horizontal <= limit and lower <= upper, stem + ' exceeds the fixed-density canvas'
    draw_offset = max(lower, min(0., upper))
    for _, c in cams: c.location.z += draw_offset / math.cos(math.radians(64))
    scene.render.engine = 'BLENDER_EEVEE'; scene.render.film_transparent = True
    scene.render.resolution_x = scene.render.resolution_y = resolution; scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = 'PNG'; scene.render.image_settings.color_mode = 'RGBA'
    scene.view_settings.view_transform = 'Standard'; scene.view_settings.look = 'None'
    dest.mkdir(parents=True, exist_ok=True)
    report = dict(footprint=list(footprint), resolution=resolution, draw_size=scale, draw_offset_z=draw_offset,
                  pixels_per_game_unit=resolution / scale, outline_pixels=OUTLINE, views={})
    for name, c in cams:
        scene.camera = c; path = dest / f'{stem}_{name}.png'
        net_objects = [o for o in objects if o.name.startswith('Load_04_net')]
        for o in net_objects: o.hide_render = True
        scene.render.filepath = str(path); bpy.ops.render.render(write_still=True)
        pixels = outline(path, OUTLINE)
        if net_objects:
            for o in objects: o.hide_render = o not in net_objects
            net_path = dest / f'.{stem}_{name}_net.png'
            scene.render.filepath = str(net_path); bpy.ops.render.render(write_still=True)
            im = bpy.data.images.load(str(net_path), check_existing=False); im.colorspace_settings.name = 'Non-Color'
            netpx = np.empty(resolution * resolution * 4, np.float32); im.pixels.foreach_get(netpx)
            netpx = netpx.reshape(resolution, resolution, 4); a = netpx[:, :, 3:4]
            pixels[:, :, :3] = netpx[:, :, :3] * a + pixels[:, :, :3] * (1 - a)
            pixels[:, :, 3] = np.maximum(pixels[:, :, 3], netpx[:, :, 3])
            out = bpy.data.images.new('Composite', resolution, resolution, alpha=True); out.colorspace_settings.name = 'Non-Color'
            out.pixels.foreach_set(pixels.ravel()); out.file_format = 'PNG'; out.filepath_raw = str(path); out.save()
            os.remove(net_path)
            for o in objects: o.hide_render = o in net_objects and False
            for o in scene.objects:
                if o.type == 'MESH': o.hide_render = o not in objects
        ys, xs = np.where(pixels[:, :, 3] > .5)
        margin = int(min(xs.min(), ys.min(), resolution - 1 - xs.max(), resolution - 1 - ys.max()))
        assert margin >= 12, f'{stem} {name}: margin {margin}'
        forward = c.rotation_euler.to_quaternion() @ Vector((0, 0, -1))
        assert abs(math.degrees(math.asin(-forward.z)) - 64) < 1e-3
        view = dict(minimum_margin=margin)
        if stem in anchors:
            # Sprite-relative tile offsets from the ground origin (sprite centre + draw offset), x right, z up.
            view['sling_anchors'] = [[round((u - .5) * scale, 5), round((v - .5) * scale + draw_offset, 5)]
                                     for u, v, _ in (world_to_camera_view(scene, c, Vector(p)) for p in anchors[stem])]
        report['views'][name] = view
    return report

meshes = lambda key: [o for o in groups[key] if o.type == 'MESH']
before = shape_hash(scene.objects)
registration = {}
registration['HD_CargoBundle'] = publish('HD_CargoBundle', meshes('bundle'), (1, 1), MAIN / 'Textures/Items/Airdrop')
registration['HD_FreeDropBundle'] = publish('HD_FreeDropBundle', meshes('freedrop'), (1, 1), MAIN / 'Textures/Items/Airdrop')
platform_and_load = meshes('platform') + meshes('load')
registration['HDA_HELLVADSCargoPlatform'] = publish('HDA_HELLVADSCargoPlatform', meshes('platform'), (3, 5),
                                                     LOBOS / 'Textures/Vehicles/HeavyDrop', platform_and_load)
registration['HDA_HELLVADSCargoLoad'] = publish('HDA_HELLVADSCargoLoad', meshes('load'), (3, 5),
                                                 LOBOS / 'Textures/Vehicles/HeavyDrop', platform_and_load)
p, l = registration['HDA_HELLVADSCargoPlatform'], registration['HDA_HELLVADSCargoLoad']
assert p['draw_offset_z'] == l['draw_offset_z'], 'Load overlay must share the platform registration'

# Shared canopy: top-left canopy of the HELLVADS render (already outlined at 12 px).
canopy_src = bpy.data.images.load(str(HERE.parent / 'HeavyAirdrop/output/m8/Textures/canopy_east.png'), check_existing=False)
cw, ch = canopy_src.size; px = np.empty(cw * ch * 4, np.float32); canopy_src.pixels.foreach_get(px); px = px.reshape(ch, cw, 4)[::-1]
quarter = px[:ch // 2, :cw // 2]; ys, xs = np.where(quarter[:, :, 3] > 0)
y0, y1, x0, x1 = max(0, ys.min() - 4), ys.max() + 5, max(0, xs.min() - 4), xs.max() + 5
crop = quarter[y0:y1, x0:x1][::-1].copy()
canopy = bpy.data.images.new('Canopy', crop.shape[1], crop.shape[0], alpha=True); canopy.colorspace_settings.name = 'Non-Color'
canopy.pixels.foreach_set(crop.ravel()); canopy.file_format = 'PNG'; canopy.filepath_raw = str(MAIN / 'Textures/Items/Airdrop/Canopy.png'); canopy.save()
registration['canopy'] = dict(pixels=[crop.shape[1], crop.shape[0]], tiles=[round(crop.shape[1] / 170.6667, 4), round(crop.shape[0] / 170.6667, 4)],
                              skirt_center=[0, 0], skirt_radius=[.42, .42])

for o in scene.objects:
    if o.type == 'MESH': o.hide_render = False
bpy.context.preferences.filepaths.save_version = 0
blend = HERE / 'airdrop_cargo.blend'
bpy.ops.wm.save_as_mainfile(filepath=str(blend))
bpy.ops.wm.open_mainfile(filepath=str(blend))
after = shape_hash(bpy.context.scene.objects)
assert after == before, 'Save/reload changed the model'
registration['validation'] = dict(geometry_palette_sha256=before, geometry_preserved_after_save_reload=True,
                                  lighting='fixed RGB Emission only', downward_degrees=64, in_game_tested=False)
(HERE / 'registration.json').write_text(json.dumps(registration, indent=2) + '\n')
print('PARACHUTE_CARGO_BUILD_PASS', json.dumps({k: v.get('draw_offset_z') for k, v in registration.items() if isinstance(v, dict)}))
