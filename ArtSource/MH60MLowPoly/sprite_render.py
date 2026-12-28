"""blender -b --factory-startup -P sprite_render.py -- glb out_dir     Flat renders for the close air support sprite: from straight
above (nose up) and from both sides. The near wing of a side view is a layer of its own, because its missiles hang behind it."""
import json, math, os, sys
import bpy
from mathutils import Matrix, Quaternion, Vector
HERE = os.path.dirname(os.path.abspath(__file__)); GLB, OUT = map(os.path.abspath, sys.argv[sys.argv.index('--') + 1:][:2]); os.makedirs(OUT, exist_ok=True)
v = json.load(open(os.path.join(HERE, '..', 'MH60M', 'style.json')))['view']; C, ppm = v['canvas'], v['pixels_per_meter']
sys.path.insert(0, HERE); from sprite_view import CENTRE_Y, CENTRE_Z, HUB_SPAN, NEAR, VIEWS
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=GLB); O = bpy.data.objects; s = bpy.context.scene
O['mh60m'].scale = (1 / .875,) * 3
for n, a in (('gun_r', 90), ('gun_l', -90)):             # the door miniguns are fixed forward on a DAP
    O[n].rotation_mode = 'QUATERNION'; O[n].rotation_quaternion @= Quaternion((0, 0, 1), math.radians(a))
s.render.engine = 'BLENDER_WORKBENCH'; sh = s.display.shading; sh.light = 'FLAT'; sh.color_type = 'TEXTURE'
s.view_settings.view_transform = 'Standard'; s.render.film_transparent = True; s.display.render_aa = '8'
cam = O.new('camera', bpy.data.cameras.new('camera')); s.collection.objects.link(cam); s.camera = cam
cam.data.type = 'ORTHO'; cam.data.clip_end = 500; cam.data.ortho_scale = C / ppm
s.render.resolution_x = s.render.resolution_y = 2 * C
for o in O:                                              # the game draws the spinning rotors; wires thinner than a pixel only swell the outline, the small cross antenna and the boom handles read as blots
    if o.type == 'MESH': o.hide_render = o.parent.name in ('main_rotor', 'tail_rotor') or o.name.startswith(('hf_antenna', 'tail_whip', 'nav_antenna', 'boom_handle'))
shown = [o for o in O if o.type == 'MESH' and not o.hide_render]
for name, (right, up, side) in VIEWS.items():
    r, u = Vector(right), Vector(up); back = r.cross(u); cam.matrix_world = Matrix.Translation(Vector((0, CENTRE_Y, CENTRE_Z)) + back * 100) @ Matrix((r, u, back)).transposed().to_4x4()
    for n in ('mast', 'swashplate'): O[n].hide_render = not side          # from above the rotor hub covers them
    seen = shown + [O[n] for n in ('mast', 'swashplate') if side]
    near = [o for o in shown if side and o.name.startswith(NEAR) and o.name.endswith('_' + side)]
    for layer, on in (('body', [o for o in seen if o not in near]), ('near', near)):
        if not on: continue
        for o in seen: o.hide_render = o not in on
        s.render.filepath = os.path.join(OUT, f'{name}_{layer}.png'); bpy.ops.render.render(write_still=True)
# the rotor head without blades, from above; sprite_compose.py smears it
for o in O:
    if o.type == 'MESH': o.hide_render = o.parent.name != 'main_rotor' or o.name in ('mast', 'swashplate', 'blade_1', 'blade_2', 'blade_3', 'blade_4')
cam.matrix_world = Matrix.Translation((0, 0, 100)); cam.data.ortho_scale = HUB_SPAN; s.render.resolution_x = s.render.resolution_y = round(4 * HUB_SPAN * ppm)
s.render.filepath = os.path.join(OUT, 'hub.png'); bpy.ops.render.render(write_still=True)
