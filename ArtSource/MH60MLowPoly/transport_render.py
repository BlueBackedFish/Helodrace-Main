"""blender -b --factory-startup -P transport_render.py -- glb out_dir     Flat renders for the transport sprite: from starboard, 64 degrees up,
nose to the right, on the canvas of the old hand-drawn sprite. The starboard cabin door is a layer of its own, so that the game can slide it."""
import json, math, os, sys
import bpy
from mathutils import Matrix, Vector
HERE = os.path.dirname(os.path.abspath(__file__)); GLB, OUT = map(os.path.abspath, sys.argv[sys.argv.index('--') + 1:][:2]); os.makedirs(OUT, exist_ok=True)
v = json.load(open(os.path.join(HERE, '..', 'MH60M', 'style.json')))['view']; C, ppm = v['canvas'], v['pixels_per_meter']; hx, hy = v['hub_pixel']
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=GLB); O = bpy.data.objects; s = bpy.context.scene
O['mh60m'].scale = (1 / .875,) * 3
s.render.engine = 'BLENDER_WORKBENCH'; sh = s.display.shading; sh.light = 'FLAT'; sh.color_type = 'TEXTURE'
s.view_settings.view_transform = 'Standard'; s.render.film_transparent = True; s.display.render_aa = '8'
cam = O.new('camera', bpy.data.cameras.new('camera')); s.collection.objects.link(cam); s.camera = cam
cam.data.type = 'ORTHO'; cam.data.clip_end = 500; cam.data.ortho_scale = C / ppm; s.render.resolution_x = s.render.resolution_y = 2 * C
e = math.radians(v['elevation_deg']); r = Vector((0, 1, 0)); u = Vector((-math.sin(e), 0, math.cos(e))); back = r.cross(u)
at = Vector((0, 0, 3.7)) - r * (hx - C / 2) / ppm + u * (hy - C / 2) / ppm
cam.matrix_world = Matrix.Translation(at + back * 100) @ Matrix((r, u, back)).transposed().to_4x4()
body = [o for o in O if o.type == 'MESH' and (o.name in ('mast', 'swashplate') or o.parent.name not in ('main_rotor', 'tail_rotor')) and not o.name.startswith(('hf_antenna', 'tail_whip', 'nav_antenna', 'boom_handle'))]
door = [o for o in body if o.parent.name == 'door_r']
for name, on in (('body', [o for o in body if o not in door]), ('door', door)):
    for o in O:
        if o.type == 'MESH': o.hide_render = o not in on
    s.render.filepath = os.path.join(OUT, name + '.png'); bpy.ops.render.render(write_still=True)
