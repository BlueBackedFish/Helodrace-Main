"""blender -b --factory-startup -P sprite_render.py -- glb out_dir     Flat layer renders in the camera, scale and pivot of ../MH60M (the game sprite)."""
import json, math, os, sys
import bpy
from mathutils import Quaternion, Vector
HERE = os.path.dirname(os.path.abspath(__file__)); GLB, OUT = sys.argv[sys.argv.index('--') + 1:][:2]; os.makedirs(OUT, exist_ok=True)
v = json.load(open(os.path.join(HERE, '..', 'MH60M', 'style.json')))['view']
# under the missiles: landing gear, and the launcher rails. From above a rail really covers half of its missile; drawn below, the missile
# reads at game size and the bare rail shows once it has been fired.
UNDER = ('main_wheel', 'main_strut', 'axle', 'drag_beam', 'm299_web', 'm299_rails', 'm299_wires', 'm310_rails', 'm310_wires')
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=GLB); O = bpy.data.objects; s = bpy.context.scene
O['mh60m'].scale = (1 / .875,) * 3


def layer(o):
    if o.parent.name in ('main_rotor', 'tail_rotor'): return 'rotor'
    return 'under' if o.name.startswith(UNDER) else 'body'


for n in ('main_rotor', 'tail_rotor'): O[n].rotation_mode = 'QUATERNION'
O['main_rotor'].rotation_quaternion @= Quaternion((0, 0, 1), math.radians(v['parked_rotor_yaw_deg']))
O['tail_rotor'].rotation_quaternion @= Quaternion((1, 0, 0), math.radians(v['parked_tail_deg']))
s.render.engine = 'BLENDER_WORKBENCH'; sh = s.display.shading; sh.light = 'FLAT'; sh.color_type = 'TEXTURE'
s.view_settings.view_transform = 'Standard'; s.render.film_transparent = True; s.display.render_aa = '8'
cam = O.new('camera', bpy.data.cameras.new('camera')); s.collection.objects.link(cam); s.camera = cam; cam.data.type = 'ORTHO'; cam.data.clip_end = 500
e = math.radians(v['elevation_deg']); d = Vector((-math.cos(e), 0, -math.sin(e))); q = d.to_track_quat('-Z', 'Y'); C, ppm, (hx, hy) = v['canvas'], v['pixels_per_meter'], v['hub_pixel']
cam.rotation_euler = q.to_euler(); cam.data.ortho_scale = C / ppm
cam.location = Vector((0, 0, 3.6)) - d * 100 - q @ Vector((1, 0, 0)) * ((hx - C / 2) / ppm) + q @ Vector((0, 1, 0)) * ((hy - C / 2) / ppm)
s.render.resolution_x = s.render.resolution_y = 2 * C
for k in ('under', 'body', 'rotor'):
    for o in O:
        if o.type == 'MESH': o.hide_render = layer(o) != k
    s.render.filepath = os.path.join(OUT, k + '.png'); bpy.ops.render.render(write_still=True)
