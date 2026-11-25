"""Three-direction game sprites of the painted CQ-10B (54 deg elevation, like the MH-60M side sprite).

  blender -b ArtSource/CQ10BSnowGoose/output/cq10b.blend --python-exit-code 1 --python ArtSource/CQ10BSnowGoose/render_directions.py
  python ArtSource/CQ10BSnowGoose/publish_directions.py

Views (VectorTrace convention, same as the UH-60M four-direction jobs): east = nose east, starboard toward the
camera (azimuth 0); north = nose up, seen from behind (-90); south = nose down, seen from the front (90). West is the
east sprite mirrored in game. Orthographic, 1.3545 m per cell (MH-60M / MQ-1 / RQ-11 scale), canvas `CELLS` square
centred on the model point `CENTRE` so every layer of every direction shares one anchor.

Per direction it writes to output/directions_raw/<dir>/: body.png (rotor hidden) and spin/<deg>.png, the rotor alone
turned about its hub every `SPIN_STEP` degrees over one 120 deg blade period, with the airframe as a holdout so the
rotor is cut where the airframe is in front of it.
"""
from pathlib import Path
import json, math, sys

import bpy
from mathutils import Vector

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent / 'VectorTrace'))
import role_palette

CELLS = 6.5
METRES_PER_CELL = 1.3545
PIXELS_PER_CELL = 256 / 1.5
ELEVATION = 54.0
CENTRE = (0.0, 0.02, 2.0)
DIRECTIONS = {'east': 0.0, 'north': -90.0, 'south': 90.0}
SPIN_STEP = 1
PERIOD = 120
HUB = (0.0, 0.02, 2.40)  # build_model.py MAST_Y, HUB_Z

cfg, palettes = role_palette.load(HERE)
role_palette.set_palette(palettes, cfg.get('default_palette', palettes['default']), cfg['prefix'])
prefix = cfg['prefix'] + ' '
scene = bpy.context.scene
resolution = round(CELLS * PIXELS_PER_CELL)
scene.render.engine = 'CYCLES'
scene.cycles.use_denoising = False
scene.render.film_transparent = True
scene.render.resolution_x = scene.render.resolution_y = resolution
scene.render.resolution_percentage = 100
scene.render.filter_size = 1.5
scene.render.image_settings.file_format = 'PNG'
scene.render.image_settings.color_mode = 'RGBA'
scene.render.image_settings.color_depth = '8'
scene.render.dither_intensity = 0
scene.view_settings.view_transform = 'Standard'
scene.view_settings.look = 'None'

meshes = [o for o in scene.objects if o.type == 'MESH' and o.name.startswith(prefix)]
rotor = bpy.data.objects[prefix + 'Rotor']
# Spin about the hub. The blend's CTRL_rotor sits at the rotor's bounding-box centre, which for three blades is off the
# hub, so the rotor is re-parented here (the .blend is not saved).
saved = rotor.matrix_world.copy()
rotor.parent = None
rotor.matrix_world = saved
pivot = bpy.data.objects.new('Spin_hub', None)
scene.collection.objects.link(pivot)
pivot.location = HUB
pivot.rotation_mode = 'XYZ'
bpy.context.view_layer.update()
rotor.parent = pivot
rotor.matrix_parent_inverse = pivot.matrix_world.inverted()

data = bpy.data.cameras.new('Game_dir')
data.type = 'ORTHO'
data.ortho_scale = CELLS * METRES_PER_CELL
data.clip_end = 1000
camera = bpy.data.objects.new('Game_dir', data)
scene.collection.objects.link(camera)
scene.camera = camera

out = HERE / 'output' / 'directions_raw'
info = {'cells': CELLS, 'resolution': resolution, 'metres_per_cell': METRES_PER_CELL, 'elevation_deg': ELEVATION,
        'centre_model': CENTRE, 'directions': DIRECTIONS, 'spin_step_deg': SPIN_STEP, 'period_deg': PERIOD,
        'palette': scene.get('role_palette')}
e = math.radians(ELEVATION)
for name, azimuth in DIRECTIONS.items():
    a = math.radians(azimuth)
    view = Vector((math.cos(e) * math.cos(a), math.cos(e) * math.sin(a), -math.sin(e)))
    camera.location = Vector(CENTRE) - view * 200
    camera.rotation_mode = 'QUATERNION'
    camera.rotation_quaternion = view.to_track_quat('-Z', 'Y')
    d = out / name
    (d / 'spin').mkdir(parents=True, exist_ok=True)

    pivot.rotation_euler = (0, 0, 0)
    for o in meshes:
        o.hide_render = o is rotor
        o.is_holdout = False
    scene.cycles.samples = 16
    scene.render.filepath = str(d / 'body.png')
    bpy.ops.render.render(write_still=True)

    for o in meshes:
        o.hide_render = False
        o.is_holdout = o is not rotor
    scene.cycles.samples = 8
    for deg in range(0, PERIOD, SPIN_STEP):
        pivot.rotation_euler = (0, 0, math.radians(deg))  # counter-clockwise seen from above
        bpy.context.view_layer.update()
        scene.render.filepath = str(d / 'spin' / f'{deg:03d}.png')
        bpy.ops.render.render(write_still=True)

pivot.rotation_euler = (0, 0, 0)
for o in meshes:
    o.hide_render = False
    o.is_holdout = False
(out / 'render_info.json').write_text(json.dumps(info, indent=2) + '\n', encoding='utf-8')
print('DIRECTIONS_RENDERED', json.dumps(info))
