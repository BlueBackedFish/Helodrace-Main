"""blender -b --factory-startup -P check_model.py -- model_dir [out.png]     Opens the GLBs again and checks triangles, closed shells, hierarchy and every moving part."""
import json, math, os, sys
sys.dont_write_bytecode = True; HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
import bpy, bmesh
import numpy as np
from mathutils import Euler, Matrix, Vector
import parts as P
from pose import jack, pose
from style import SCALE as S
a = sys.argv[sys.argv.index('--') + 1:]; SRC = os.path.abspath(a[0]); OUT = os.path.abspath(a[1]) if len(a) > 1 else None
rep = json.load(open(os.path.join(SRC, 'report.json'))); spec = json.load(open(os.path.join(HERE, '..', 'LowPolyPipeline', 'spec.json')))['limits']
O = None; upd = lambda: bpy.context.view_layer.update()


def load(f):
    global O
    bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=os.path.join(SRC, f + '.glb')); upd(); O = bpy.data.objects      # a new file, a new list
    return [o for o in O if o.type == 'MESH']
def turn(n, x=0, y=0, z=0): O[n].rotation_mode = 'XYZ'; O[n].rotation_euler = Euler([math.radians(v) for v in (x, y, z)]); upd()
def centre(n): o = O[n]; return sum((o.matrix_world @ v.co for v in o.data.vertices), Vector()) / len(o.data.vertices) / S


for f in ('himars_empty', 'himars'):
    mesh = load(f); total = 0
    for o in mesh:
        b = bmesh.new(); b.from_mesh(o.data); bmesh.ops.remove_doubles(b, verts=b.verts, dist=1e-5); n = len(b.faces); total += n
        bad = [e for e in b.edges if len(e.link_faces) % 2 or (len(e.link_faces) == 2 and not e.is_contiguous)]
        assert not bad and b.calc_volume(signed=True) > 0 and min(q.calc_area() for q in b.faces) > 1e-7, (f, o.name, 'open, inside out or empty faces', len(bad))
        assert n <= spec['triangles_per_part'], (o.name, n); b.free()
    assert total == rep['triangles'][f] <= spec['triangles_per_vehicle'], (f, total); assert len(bpy.data.materials) == 1
    assert ('pod' in O) == (f == 'himars'); print('OK', f, total, 'triangles,', len(mesh), 'closed parts')
for k, (p, up) in P.NODES.items():
    assert (O[k].matrix_world.translation / S - Vector(p)).length < 1e-3 and O[k].parent.name == (up or 'himars'), k
# launcher: jacks stay on both mounts, rod never leaves the barrel, launcher clears the base
head0 = {s: O['launcher_pitch'].matrix_world.inverted() @ (Vector((sx * P.STRUT_HEAD[0], *P.STRUT_HEAD[1:])) * S) for s, sx in (('r', 1), ('l', -1))}
L = np.linalg.norm(np.array(P.STRUT_HEAD) - P.STRUT_FOOT); tip = Vector(P.STRUT_HEAD) - Vector(P.STRUT_FOOT); worst = 0
for yaw in (0, 90, -140):
    for el in range(0, 61, 15):
        pose(O, yaw, el); upd()
        for s in 'rl': worst = max(worst, (O['jack_rod_' + s].matrix_world @ (Vector((0, tip.y, tip.z)) * S) - O['launcher_pitch'].matrix_world @ head0[s]).length / S)
        assert jack(el)[1] < L * .86, ('rod leaves the barrel at', el)
assert worst < 1e-3, worst; print('OK jacks follow the launcher from 0 to 60 degrees, largest gap %.5f m' % worst)
pose(O, 0, 0); upd()
def moved(part, go, want):
    a = centre(part); go(); d = centre(part) - a; assert want(d), (part, d); print('OK', part, 'moves by', [round(v, 3) for v in d])


moved('side_box_nose_r', lambda: (pose(O, 90, 0), upd()), lambda d: d.x < -2); pose(O, 0, 0); upd()
moved('pod_tube_5', lambda: (setattr(O['pod'], 'location', O['pod'].location + Vector((0, 0, 1.4 * S))), upd()), lambda d: abs(d.z - 1.4) < 1e-3)
moved('boom_arch', lambda: (setattr(O['hoist'], 'location', O['hoist'].location + Vector((0, .8 * S, 0))), upd()), lambda d: abs(d.y - .8) < 1e-3)
moved('cab_door_r', lambda: turn('door_r', z=65), lambda d: d.x > .3); moved('cab_door_l', lambda: turn('door_l', z=-65), lambda d: d.x < -.3)
moved('roof_hatch', lambda: turn('hatch', x=70), lambda d: d.z > .3)
for w in [k for k in P.NODES if k.startswith('wheel')]:
    m = O['tyre' + w[5:]]; turn(w, x=45); v = [m.matrix_world @ q.co for q in m.data.vertices]; assert abs(min(q.z for q in v) / S) < .03, w
print('OK wheels turn on their axles')
if OUT:                                                  # everything open at once
    s = bpy.context.scene; s.render.engine = 'BLENDER_WORKBENCH'; sh = s.display.shading; sh.light = 'FLAT'; sh.color_type = 'TEXTURE'; sh.show_backface_culling = True; s.view_settings.view_transform = 'Standard'
    w = bpy.data.worlds.new('w'); s.world = w; sh.background_type = 'VIEWPORT'; sh.background_color = (.72, .75, .70); s.render.resolution_x, s.render.resolution_y = 1400, 950
    cam = O.new('camera', bpy.data.cameras.new('camera')); s.collection.objects.link(cam); s.camera = cam; cam.data.type = 'ORTHO'; cam.data.ortho_scale = 8.8; cam.data.clip_end = 500; e, z = math.radians(30), math.radians(50)
    b = Vector((math.sin(z) * math.cos(e), math.cos(z) * math.cos(e), math.sin(e))); r = Vector((0, 0, 1)).cross(b).normalized(); cam.matrix_world = Matrix.Translation(Vector((0, 0, 1.5)) + b * 60) @ Matrix((r, b.cross(r), b)).transposed().to_4x4()
    s.render.filepath = OUT; bpy.ops.render.render(write_still=True)
