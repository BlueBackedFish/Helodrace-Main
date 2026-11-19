"""Render the FPV drone's game layers at the fixed building tile density.

Run: blender --background --python ArtSource/CivilianFPV/render_game.py
Then: python ArtSource/CivilianFPV/publish_game.py

Rule (ArtSource/IndustrialMachines/PRESENTATION_CALIBRATION.md): a 1x1 footprint is a 256px canvas,
orthographic scale and drawSize 1.5 (170.6667 px per game unit), 64-degree downward cameras aimed at
the model ground origin, one model unit per game unit, and a 12px outline with at least 12px margin.
"""
import json
import math
from pathlib import Path

import bpy
from mathutils import Euler, Vector

ROOT = Path(__file__).resolve().parent
RAW = ROOT / 'output' / 'game_raw'
RAW.mkdir(parents=True, exist_ok=True)
RESOLUTION = 256
SCALE = 1.5
OUTLINE = 12
ELEVATION = 64
# Camera azimuths that show the nose (-Y) pointing to each game direction. The model's
# review names (build.py) follow camera position, so east/west are swapped there.
DIRECTIONS = {'north': 90, 'south': -90, 'east': 180}

bpy.ops.wm.open_mainfile(filepath=str(ROOT / 'output' / 'civilian_fpv.blend'))
scene = bpy.context.scene
scene.frame_set(1)
scene.render.engine = 'CYCLES'
scene.cycles.samples = 32
scene.cycles.use_denoising = False
scene.render.film_transparent = True
scene.render.resolution_x = scene.render.resolution_y = RESOLUTION
scene.render.resolution_percentage = 100
scene.render.image_settings.file_format = 'PNG'
scene.render.image_settings.color_mode = 'RGBA'
scene.render.image_settings.color_depth = '8'
scene.view_settings.view_transform = 'Standard'
scene.view_settings.look = 'None'

meshes = [o for o in scene.objects if o.type == 'MESH']
discs = [o for o in meshes if '_flight_disc' in o.name]
blades = [o for o in meshes if '_blade_' in o.name]


def collection_meshes(name):
    return [o for o in bpy.data.collections[name].objects if o.type == 'MESH']


module_meshes = {name: collection_meshes(name) for name in
                 ('Module_HEAT', 'Module_HE', 'Module_MortarDrop', 'Module_TargetAcquisition', 'Accessory_FiberSpool')}
all_module_meshes = [o for group in module_meshes.values() for o in group]
body = [o for o in meshes if o not in discs and o not in blades and o not in all_module_meshes]
assert len(discs) == 8 and len(blades) == 12, (len(discs), len(blades))
drop = module_meshes['Module_MortarDrop']
# Texture suffix -> payload meshes. Drop2/1/0: rounds left on the release (the right round goes first).
MODULES = {
    '': [],
    '_HEAT': module_meshes['Module_HEAT'],
    '_HE': module_meshes['Module_HE'],
    '_Drop2': drop,
    '_Drop1': [o for o in drop if not o.name.startswith('Drop_round_R')],
    '_Drop0': [o for o in drop if not o.name.startswith('Drop_round_')],
    '_Acq': module_meshes['Module_TargetAcquisition'],
}
FIBER = {'': [], '_Fiber': module_meshes['Accessory_FiberSpool']}
bpy.context.view_layer.update()


def make_camera(name, azimuth, elevation, target):
    data = bpy.data.cameras.new(name)
    data.type = 'ORTHO'
    data.ortho_scale = SCALE
    cam = bpy.data.objects.new(name, data)
    scene.collection.objects.link(cam)
    a, e = math.radians(azimuth), math.radians(elevation)
    cam.location = target + 10 * Vector((math.cos(a) * math.cos(e), math.sin(a) * math.cos(e), math.sin(e)))
    cam.rotation_euler = (target - cam.location).to_track_quat('-Z', 'Y').to_euler()
    return cam


# Ground-anchored target; shift up only if the model would leave the margin (compensated by drawOffset).
points = [o.matrix_world @ v.co for o in meshes for v in o.data.vertices]
target = Vector((0, 0, 0))
cameras = {name: make_camera('Game_' + name, az, ELEVATION, target) for name, az in DIRECTIONS.items()}
limit = SCALE / 2 - (OUTLINE + OUTLINE) * SCALE / RESOLUTION
vertical, horizontal = [], 0
for cam in cameras.values():
    q = cam.rotation_euler.to_quaternion()
    right, up = q @ Vector((1, 0, 0)), q @ Vector((0, 1, 0))
    vertical += [(p - target).dot(up) for p in points]
    horizontal = max(horizontal, max(abs((p - target).dot(right)) for p in points))
lower, upper = max(vertical) - limit, min(vertical) + limit
assert horizontal <= limit and lower <= upper, 'FPV exceeds the fixed-density canvas'
draw_offset = max(lower, min(0., upper))
dz = draw_offset / math.cos(math.radians(ELEVATION))
for cam in cameras.values():
    cam.location.z += dz

# Straight-down camera for the flight shadow; screen up is the nose (-Y), i.e. heading 0.
top_data = bpy.data.cameras.new('Game_shadow_top')
top_data.type = 'ORTHO'
top_data.ortho_scale = SCALE
top = bpy.data.objects.new('Game_shadow_top', top_data)
scene.collection.objects.link(top)
top.location = (0, 0, 10)
top.rotation_euler = Euler((0, 0, math.pi))


def show(visible):
    for obj in meshes:
        obj.hide_render = obj not in visible
        obj.is_holdout = False


def shoot(path, cam):
    scene.camera = cam
    scene.render.filepath = str(path)
    bpy.ops.render.render(write_still=True)


variants = []
for module_suffix, module in MODULES.items():
    for fiber_suffix, fiber in FIBER.items():
        suffix = module_suffix + fiber_suffix
        variants.append(suffix)
        hull = body + module + fiber
        for name, cam in cameras.items():
            show(hull + blades)
            shoot(RAW / f'ground{suffix}_{name}.png', cam)
            show(hull)
            shoot(RAW / f'flight_body{suffix}_{name}.png', cam)
            show(hull + discs)
            for obj in hull:
                obj.is_holdout = True
            shoot(RAW / f'flight_discs{suffix}_{name}.png', cam)
        show(hull + discs)
        shoot(RAW / f'flight_shadow_top{suffix}.png', top)

# Item icons: each module (and the spool) alone, front three-quarter view, framed on its own bounds.
ICONS = {'HEAT': 'Module_HEAT', 'HE': 'Module_HE', 'MortarDrop': 'Module_MortarDrop',
         'TargetAcquisition': 'Module_TargetAcquisition', 'FiberSpool': 'Accessory_FiberSpool'}
for icon, collection in ICONS.items():
    parts = module_meshes[collection]
    show(parts)
    pts = [o.matrix_world @ v.co for o in parts for v in o.data.vertices]
    low = Vector([min(p[i] for p in pts) for i in range(3)])
    high = Vector([max(p[i] for p in pts) for i in range(3)])
    cam = make_camera('Icon_' + icon, -55, 32, (low + high) / 2)
    cam.data.ortho_scale = max(high - low) * 1.7
    shoot(RAW / f'icon_{icon}.png', cam)

info = {
    'resolution': RESOLUTION, 'orthographic_scale': SCALE, 'draw_size': [SCALE, SCALE],
    'pixels_per_game_unit': RESOLUTION / SCALE, 'outline_pixels': OUTLINE,
    'outline_width_in_game_units': OUTLINE * SCALE / RESOLUTION, 'downward_degrees': ELEVATION,
    'camera_azimuths': DIRECTIONS, 'draw_offset_z': draw_offset,
    'ground_anchor': [0, 0, 0], 'shadow_camera': 'straight down, nose up',
    'variants': variants,
    'icons': list(ICONS),
    'layers': {'ground': 'body + static blades', 'flight_body': 'body without blades',
               'flight_discs': 'translucent rotor discs with the body as holdout'},
}
(RAW / 'render_info.json').write_text(json.dumps(info, indent=2) + '\n', encoding='utf-8')
print('FPV_GAME_RENDERED', json.dumps(info))
