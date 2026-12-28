"""blender -b --factory-startup -P sprite_render.py -- glb out_dir     Flat render from straight above, nose up, for the close air support sprite."""
import json, math, os, sys
import bpy
from mathutils import Quaternion
HERE = os.path.dirname(os.path.abspath(__file__)); GLB, OUT = sys.argv[sys.argv.index('--') + 1:][:2]; os.makedirs(OUT, exist_ok=True)
v = json.load(open(os.path.join(HERE, '..', 'MH60M', 'style.json')))['view']; C, ppm = v['canvas'], v['pixels_per_meter']
sys.path.insert(0, HERE); from sprite_view import CENTRE_Y
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=GLB); O = bpy.data.objects; s = bpy.context.scene
O['mh60m'].scale = (1 / .875,) * 3
for n, a in (('gun_r', 90), ('gun_l', -90)):             # the door miniguns are fixed forward on a DAP
    O[n].rotation_mode = 'QUATERNION'; O[n].rotation_quaternion @= Quaternion((0, 0, 1), math.radians(a))
s.render.engine = 'BLENDER_WORKBENCH'; sh = s.display.shading; sh.light = 'FLAT'; sh.color_type = 'TEXTURE'
s.view_settings.view_transform = 'Standard'; s.render.film_transparent = True; s.display.render_aa = '8'
cam = O.new('camera', bpy.data.cameras.new('camera')); s.collection.objects.link(cam); s.camera = cam
cam.data.type = 'ORTHO'; cam.data.clip_end = 500; cam.data.ortho_scale = C / ppm; cam.location = (0, CENTRE_Y, 100)
s.render.resolution_x = s.render.resolution_y = 2 * C
for o in O:                                              # the game draws the spinning rotors; wires thinner than a pixel only swell the outline, the small cross antenna reads as a blot
    if o.type == 'MESH': o.hide_render = o.parent.name in ('main_rotor', 'tail_rotor') or o.name.startswith(('hf_antenna', 'tail_whip', 'nav_antenna'))
s.render.filepath = os.path.join(OUT, 'body.png'); bpy.ops.render.render(write_still=True)
