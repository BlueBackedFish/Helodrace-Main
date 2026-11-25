"""Render straight-down game sprites of a role-material aircraft .blend (nose up) at the fixed tile density.

  blender -b <vehicle>/<blend> --python-exit-code 1 --python ArtSource/VectorTrace/top_sprite_render.py -- <vehicle dir>
  python ArtSource/VectorTrace/top_sprite_publish.py <vehicle dir>

Settings come from <vehicle dir>/game_sprites.json:
  draw_cells          canvas and drawSize in game cells
  metres_per_cell     physical scale (the MH-60M runtime sprite: 1024 px / 16 cells at 47.25 px/m = 1.3545 m)
  variants            texture name -> objects hidden in that variant (by name without the role prefix)
  centre_xy           optional model point at the canvas centre (default: the centre of all meshes' bounds)
Density follows ArtSource/IndustrialMachines/PRESENTATION_CALIBRATION.md: 256 px per 1.5 cells (170.6667 px per
cell); the 12 px outline is added by top_sprite_publish.py. Raw layers go to <vehicle dir>/output/game_raw/.
"""
from pathlib import Path
import json, math, sys

import bpy
from mathutils import Euler, Vector

VT = Path(__file__).resolve().parent
sys.path.insert(0, str(VT))
import role_palette

args = sys.argv[sys.argv.index('--') + 1:]
vehicle = Path(args[0])
cfg, palettes = role_palette.load(vehicle)
game = json.loads((vehicle / 'game_sprites.json').read_text(encoding='utf-8'))
prefix = cfg['prefix'] + ' '
role_palette.set_palette(palettes, cfg.get('default_palette', palettes['default']), cfg['prefix'])

PIXELS_PER_CELL = 256 / 1.5
cells = game['draw_cells']
resolution = round(cells * PIXELS_PER_CELL)
ortho = cells * game['metres_per_cell']

scene = bpy.context.scene
scene.frame_set(1)
scene.render.engine = 'CYCLES'
scene.cycles.samples = 32
scene.cycles.use_denoising = False
scene.render.film_transparent = True
scene.render.resolution_x = scene.render.resolution_y = resolution
scene.render.resolution_percentage = 100
scene.render.image_settings.file_format = 'PNG'
scene.render.image_settings.color_mode = 'RGBA'
scene.render.image_settings.color_depth = '8'
scene.view_settings.view_transform = 'Standard'
scene.view_settings.look = 'None'

meshes = [o for o in scene.objects if o.type == 'MESH' and o.name.startswith(prefix)]
assert meshes, 'no role-material meshes'
bpy.context.view_layer.update()
points = [o.matrix_world @ v.co for o in meshes for v in o.data.vertices]
lo = Vector([min(p[i] for p in points) for i in range(3)])
hi = Vector([max(p[i] for p in points) for i in range(3)])
centre = (lo + hi) / 2
span = max(hi.x - lo.x, hi.y - lo.y)
if 'centre_xy' in game:  # e.g. a rotor hub, so a separate rotor layer spins about the canvas centre
    centre.x, centre.y = game['centre_xy']
    span = 2 * max(hi.x - centre.x, centre.x - lo.x, hi.y - centre.y, centre.y - lo.y)
limit = ortho - 2 * 24 * ortho / resolution  # 12 px outline + 12 px margin on each side
assert span <= limit, f'{span:.2f} m does not fit {ortho:.2f} m less outline and margin'

data = bpy.data.cameras.new('Game_top')
data.type = 'ORTHO'
data.ortho_scale = ortho
camera = bpy.data.objects.new('Game_top', data)
scene.collection.objects.link(camera)
camera.location = (centre.x, centre.y, hi.z + 10)
camera.rotation_euler = Euler((0, 0, math.pi))  # looking down, screen up = -Y = nose
scene.camera = camera

out = vehicle / 'output' / 'game_raw'
out.mkdir(parents=True, exist_ok=True)
for name, hidden in game['variants'].items():
    for obj in meshes:
        obj.hide_render = obj.name[len(prefix):] in hidden
    scene.render.filepath = str(out / f'{name}.png')
    bpy.ops.render.render(write_still=True)

info = {'resolution': resolution, 'draw_cells': cells, 'metres_per_cell': game['metres_per_cell'],
        'orthographic_scale_m': ortho, 'pixels_per_cell': PIXELS_PER_CELL,
        'pixels_per_metre': resolution / ortho, 'palette': scene.get('role_palette'),
        'model_bounds_m': {'min': list(lo), 'max': list(hi)}, 'span_m': span,
        'sprite_centre_model_xy': [centre.x, centre.y], 'view': 'straight down, nose up', 'variants': game['variants']}
(out / 'render_info.json').write_text(json.dumps(info, indent=2) + '\n', encoding='utf-8')
print('TOP_SPRITES_RENDERED', json.dumps(info))
