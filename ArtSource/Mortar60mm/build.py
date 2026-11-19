"""60 mm HE mortar round: model and the item / projectile sprites.

  blender --background --python ArtSource/Mortar60mm/build.py
  python ArtSource/Mortar60mm/package.py

Side view, nose up, like the existing 81 mm shell icons (Textures/Weapons/GreatWar/Ammo/HD_81mm*): fixed
Emission colours, a lighter centre band and darker sides, no lights or shadows. Rendered at 1024 px for package.py,
which adds the outline and reduces to 256 px.
"""
import json, math, sys
from pathlib import Path

import bpy
from mathutils import Euler

ROOT = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT))
sys.path.insert(0, str(ROOT.parent / 'PropAssets'))
import profile as mortar
from modeling import start, material, save

OUT = ROOT / 'output'
OUT.mkdir(exist_ok=True)
scene = start()
scene.cycles.samples = 32

# FDE body like the drone payloads and missiles; metal fuze; yellow HE band.
PALETTE = {
    'body_light': [134, 113, 89], 'body_mid': [124, 104, 82], 'body_dark': [106, 90, 72],
    'boom_light': [115, 98, 77], 'boom_dark': [94, 80, 64],
    'fuze_light': [158, 154, 136], 'fuze_dark': [120, 117, 103],
    'band': [201, 162, 39],
}
M = {k: material(k, v) for k, v in PALETTE.items()}


def side_material(part, normal):
    # The camera looks along -X at the side; faces turned toward it are lighter.
    facing = abs(normal.x)
    if part == 'fuze':
        return M['fuze_light' if facing > .55 else 'fuze_dark']
    if part == 'band':
        return M['band']
    if part in ('boom', 'fin'):
        return M['boom_light' if facing > .55 else 'boom_dark']
    return M['body_light' if facing > .8 else 'body_mid' if facing > .45 else 'body_dark']


round_obj = mortar.revolve(bpy, 'Mortar60mm_HE', 1.0, side_material)
# Stand it nose up: model +Y (fuze to tail) -> world -Z, centred on its length.
round_obj.rotation_euler = Euler((-math.pi / 2, 0, 0))
round_obj.location = (0, 0, mortar.LENGTH / 2)

cam_data = bpy.data.cameras.new('Side')
cam_data.type = 'ORTHO'
cam_data.ortho_scale = mortar.LENGTH * 1.18
cam = bpy.data.objects.new('Side', cam_data)
scene.collection.objects.link(cam)
cam.location = (2, 0, 0)
cam.rotation_euler = Euler((math.pi / 2, 0, math.pi / 2))
scene.camera = cam
scene.render.resolution_x = scene.render.resolution_y = 1024
scene.render.filepath = str(OUT / 'side_1024.png')
bpy.ops.render.render(write_still=True)
save(OUT / 'mortar60mm.blend')
(OUT / 'report.json').write_text(json.dumps({
    'length_m': mortar.LENGTH, 'max_diameter_m': mortar.MAX_DIAMETER, 'palette_srgb': PALETTE,
    'view': 'orthographic side view, nose up', 'ortho_scale_m': cam_data.ortho_scale, 'render_px': 1024,
}, indent=2) + '\n', encoding='utf-8')
print('MORTAR60_RENDERED')
