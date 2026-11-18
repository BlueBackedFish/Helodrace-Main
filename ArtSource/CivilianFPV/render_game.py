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
scene.cycles.samples = 64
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
body = [o for o in meshes if o not in discs and o not in blades]
assert len(discs) == 8 and len(blades) == 12, (len(discs), len(blades))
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


for name, cam in cameras.items():
    show(body + blades)
    shoot(RAW / f'ground_{name}.png', cam)
    show(body)
    shoot(RAW / f'flight_body_{name}.png', cam)
    show(body + discs)
    for obj in body:
        obj.is_holdout = True
    shoot(RAW / f'flight_discs_{name}.png', cam)

show(body + discs)
shoot(RAW / 'flight_shadow_top.png', top)

info = {
    'resolution': RESOLUTION, 'orthographic_scale': SCALE, 'draw_size': [SCALE, SCALE],
    'pixels_per_game_unit': RESOLUTION / SCALE, 'outline_pixels': OUTLINE,
    'outline_width_in_game_units': OUTLINE * SCALE / RESOLUTION, 'downward_degrees': ELEVATION,
    'camera_azimuths': DIRECTIONS, 'draw_offset_z': draw_offset,
    'ground_anchor': [0, 0, 0], 'shadow_camera': 'straight down, nose up',
    'layers': {'ground': 'body + static blades', 'flight_body': 'body without blades',
               'flight_discs': 'translucent rotor discs with the body as holdout'},
}
(RAW / 'render_info.json').write_text(json.dumps(info, indent=2) + '\n', encoding='utf-8')
print('FPV_GAME_RENDERED', json.dumps(info))
