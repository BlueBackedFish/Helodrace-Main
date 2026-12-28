"""blender -b --factory-startup -P preview.py -- model.glb out_prefix [studio] [open]     Four oblique views; open = doors, hood and tailgate opened, brush guard off, front wheels steered; turn = turret 50 degrees to port, weapon raised; fire = LOSAT flap down, sight turned."""
import bpy, sys, math
from mathutils import Matrix, Vector
a = sys.argv[sys.argv.index('--') + 1:]
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=a[0]); s = bpy.context.scene; O = bpy.data.objects
O['hmmwv'].scale = (1 / .875,) * 3
s.render.engine = 'BLENDER_WORKBENCH'; sh = s.display.shading; sh.light = 'STUDIO' if 'studio' in a else 'FLAT'; sh.show_cavity = 'studio' in a; sh.color_type = 'TEXTURE'; sh.show_backface_culling = True
s.view_settings.view_transform = 'Standard'; s.display.render_aa = '8'; s.render.film_transparent = True; s.render.resolution_x = 1200; s.render.resolution_y = 800
c = O.new('camera', bpy.data.cameras.new('camera')); s.collection.objects.link(c); s.camera = c; c.data.type = 'ORTHO'; c.data.clip_end = 200; tall = any(k in O for k in ('turret', 'sight', 'gpk', 'crows')); mg = 'gpk' in O or 'crows' in O; c.data.ortho_scale = 6.9 if tall else 5.9
if 'open' in a:
    for n, (ax, v) in dict(door_front_l=(2, -60), door_front_r=(2, 60), door_back_l=(2, -60), door_back_r=(2, 60), hood=(0, -55), tailgate=(0, 100), steer_l=(2, 22), steer_r=(2, 22)).items():
        if n in O: O[n].rotation_mode = 'XYZ'; O[n].rotation_euler[ax] = math.radians(v)
    for o in list(O):
        if o.name.startswith('guard_'): o.hide_render = True                    # the raised hood needs its room
if 'fire' in a: O['flap'].rotation_mode = O['sight'].rotation_mode = 'XYZ'; O['flap'].rotation_euler[0] = math.pi; O['sight'].rotation_euler[2] = math.radians(-35)
if 'turn' in a:
    for k, ax, v in (('turret', 2, 50), ('launcher', 0, 35), ('gpk', 2, 50), ('gun', 0, 12), ('crows', 2, 50), ('crowsgun', 0, 25)):
        if k in O: O[k].rotation_mode = 'XYZ'; O[k].rotation_euler[ax] = math.radians(v)
for n, d in {'p1': (1, 1.2, .9), 'p2': (-1, -1.2, .9), 'p3': (-1, 1.2, .5), 'p4': (1, -1.2, .5)}.items():
    back = Vector(d).normalized(); r = Vector((0, 0, 1)).cross(back).normalized(); u = back.cross(r)
    c.matrix_world = Matrix.Translation(Vector((0, -.2, 1.1) if mg else (0, -.3, 1.35) if tall else (0, 0, 1.0)) + back * 50) @ Matrix((r, u, back)).transposed().to_4x4()
    s.render.filepath = a[1] + '_' + n + '.png'; bpy.ops.render.render(write_still=True)
