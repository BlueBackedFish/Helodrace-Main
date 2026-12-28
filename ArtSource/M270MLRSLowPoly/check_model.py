"""blender -b --factory-startup -P check_model.py -- model_dir [out.png]     Opens the GLBs again and checks triangles, closed shells, hierarchy, every moving part,
the jacks, and that the launcher clears the hull over its whole traverse and elevation. Writes clearance.json next to the models."""
import json, math, os, sys
sys.dont_write_bytecode = True; HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
import bpy, bmesh
import numpy as np
from mathutils import Euler, Matrix, Vector
from mathutils.bvhtree import BVHTree
import parts as P
from pose import jack, pose
from style import SCALE as S
a = sys.argv[sys.argv.index('--') + 1:]; SRC = os.path.abspath(a[0]); OUT = os.path.abspath(a[1]) if len(a) > 1 else None
rep = json.load(open(os.path.join(SRC, 'report.json'))); spec = json.load(open(os.path.join(HERE, '..', 'LowPolyPipeline', 'spec.json')))['limits']
O = None; upd = lambda: bpy.context.view_layer.update()
MANY = ('track_',)                               # belts of repeated links, over the limit per part as in the Bradley


def load(f):
    global O
    bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=os.path.join(SRC, f + '.glb')); upd(); O = bpy.data.objects
    return [o for o in O if o.type == 'MESH']
def turn(n, x=0, y=0, z=0): O[n].rotation_mode = 'XYZ'; O[n].rotation_euler = Euler([math.radians(v) for v in (x, y, z)]); upd()
def centre(n): o = O[n]; return sum((o.matrix_world @ v.co for v in o.data.vertices), Vector()) / len(o.data.vertices) / S
def under(o, k):
    while o and o.name != k: o = o.parent
    return bool(o)


assert not rep['warnings'], rep['warnings']
for f in ('m270_empty', 'm270'):
    mesh = load(f); total = 0
    for o in mesh:
        b = bmesh.new(); b.from_mesh(o.data); n = len(b.faces); total += n; bmesh.ops.remove_doubles(b, verts=b.verts, dist=1e-5); b.verts.index_update()
        e = {}                                                             # every directed edge needs its partner: pieces of one part may touch along an edge
        for q in b.faces:
            for l in q.loops: k = (l.vert.index, l.link_loop_next.vert.index); e[k] = e.get(k, 0) + 1
        bad = sum(e.get((y, x), 0) != c for (x, y), c in e.items())
        assert not bad and b.calc_volume(signed=True) > 0 and min(q.calc_area() for q in b.faces) > 1e-7, (f, o.name, 'open, inside out or empty faces', bad)
        assert n <= spec['triangles_per_part'] or o.name.startswith(MANY), (o.name, n); b.free()
    assert total == rep['triangles'][f] <= spec['triangles_per_vehicle'], (f, total); assert len(bpy.data.materials) == 1
    assert ('pod_l' in O) == ('pod_r' in O) == (f == 'm270'); print('OK', f, total, 'triangles,', len(mesh), 'closed parts')
for k, (p, up) in P.NODES.items(): assert (O[k].matrix_world.translation / S - Vector(p)).length < 1e-3 and O[k].parent.name == (up or 'm270'), k
# the pods are the pods of the HIMARS, corner for corner
for s, x in (('r', P.POD_X), ('l', -P.POD_X)):
    for n, m, _ in P.HM.pod((x, *P.POD_D[1:])):
        v = np.array([(O[f'{n}_{s}'].matrix_world @ q.co)[:] for q in O[f'{n}_{s}'].data.vertices]) / S; w = np.array(m.V); assert max(np.abs(w - q).max(1).min() for q in v) < 1e-4, n
print('OK both pods match the HIMARS pod')
# jacks
head0 = {s: O['launcher_pitch'].matrix_world.inverted() @ (Vector((sx * P.STRUT_HEAD[0], *P.STRUT_HEAD[1:])) * S) for s, sx in (('r', 1), ('l', -1))}
L = np.linalg.norm(np.array(P.STRUT_HEAD) - P.STRUT_FOOT); tip = Vector(P.STRUT_HEAD) - Vector(P.STRUT_FOOT); worst = 0; reach = max(jack(e)[1] for e in range(61))
for yaw in (0, 90, -140, 194):
    for el in range(0, 61, 10):
        pose(O, yaw, el); upd()
        for s in 'rl':
            worst = max(worst, (O['jack_rod_' + s].matrix_world @ (Vector((0, tip.y, tip.z)) * S) - O['launcher_pitch'].matrix_world @ head0[s]).length / S, (O['jack_' + s].matrix_world.translation - O['launcher_yaw'].matrix_world @ ((Vector(P.NODES['jack_' + s][0]) - Vector(P.NODES['launcher_yaw'][0])) * S)).length / S)
assert worst < 1e-3 and reach < L * .86, (worst, reach, L); print('OK jacks stay on both mounts from 0 to 60 degrees, largest gap %.5f m, rod out at most %.2f of %.2f m' % (worst, reach, L))
# clearance: hull and launcher as two sets of triangles
pose(O, 0, 0); upd(); mesh = [o for o in O if o.type == 'MESH']
def soup(objs, frame, skip=()):
    V, F = [], []; inv = frame.inverted()
    for o in objs:
        if o.name.startswith(skip) and skip: continue
        k = len(V); w = inv @ o.matrix_world; V += [w @ v.co for v in o.data.vertices]; F += [tuple(i + k for i in p.vertices) for p in o.data.polygons]
    return V, F
I = Matrix(); THIN = ('antenna_r', 'antenna_l')                            # whips bend; the turntable sits on the deck
hull = BVHTree.FromPolygons(*soup([o for o in mesh if not under(o, 'launcher_yaw')], I, THIN)); hv = soup([o for o in mesh if under(o, 'launcher_pitch')], O['launcher_pitch'].matrix_world)
turning = soup([o for o in mesh if under(o, 'launcher_yaw') and not under(o, 'launcher_pitch')], O['launcher_yaw'].matrix_world, ('turntable',))
def hits(yaw, el):
    pose(O, yaw, el); upd(); n = 0
    for (V, F), k in ((hv, 'launcher_pitch'), (turning, 'launcher_yaw')): w = O[k].matrix_world; n += len(BVHTree.FromPolygons([w @ v for v in V], F).overlap(hull))
    return n


STEP = 3; free = {y: [e for e in range(0, 61, STEP) if not hits(y, e)] for y in range(0, 195, 5)}
assert len(free[0]) == 21, ('raising the launcher straight ahead hits the hull', free[0])
band = [e for e in range(0, 61, STEP) if all(e in f for f in free.values())]; assert band and band == list(range(band[0], band[-1] + 1, STEP)), band
for y in (15, 45, 90, 150): assert [e for e in range(0, 61, 2 * STEP) if not hits(-y, e)] == [e for e in free[y] if e % (2 * STEP) == 0], ('not the same to the right', y)
span = lambda f: [f[0], f[-1]] if f == list(range(f[0], f[-1] + 1, STEP)) else f
json.dump(dict(about=f'launcher elevations in degrees ({STEP} degree steps) that clear cab, engine box and deck at each traverse, left and right alike', all_round=[band[0], band[-1]], by_traverse={y: span(f) for y, f in free.items()}), open(os.path.join(SRC, 'clearance.json'), 'w'), indent=1)
print('OK straight ahead 0 to 60 degrees is clear; clear all round between', band[0], 'and', band[-1], 'degrees; limited at', {y: span(f) for y, f in free.items() if len(f) < 21})
# launcher box and pods against the turning base and jacks
base = [o for o in mesh if under(o, 'launcher_yaw') and not under(o, 'launcher_pitch') and not o.name.startswith(('hinge_pin', 'jack_'))]; tb = {}
for e in range(0, 61, 5):
    pose(O, 0, e); upd(); t = BVHTree.FromPolygons(*soup(base, I)); w = O['launcher_pitch'].matrix_world
    if BVHTree.FromPolygons([w @ v for v in hv[0]], hv[1]).overlap(t): tb[e] = 1
    j = BVHTree.FromPolygons(*soup([o for o in mesh if o.name.startswith(('jack_barrel', 'jack_shaft'))], I)); q = soup([o for o in mesh if under(o, 'launcher_pitch') and not o.name.startswith('jack_head')], I)
    if BVHTree.FromPolygons(*q).overlap(j): tb[e] = tb.get(e, 0) + 2
assert not tb, ('launcher box touches the turning base (1) or the jacks (2) at', tb); print('OK launcher box clears its base and the jacks from 0 to 60 degrees')
pose(O, 0, 0); upd()
def moved(part, go, want): a = centre(part); go(); d = centre(part) - a; assert want(d), (part, d); print('OK', part, 'moves by', [round(v, 3) for v in d])


moved('front_sill', lambda: (pose(O, 90, 20), upd()), lambda d: d.x < -2); pose(O, 0, 0); upd()
for s in 'rl':
    moved('pod_tube_5_' + s, lambda: (setattr(O['pod_' + s], 'location', O['pod_' + s].location + Vector((0, 2 * S, 0))), upd()), lambda d: abs(d.y - 2) < 1e-3)
    moved('boom_arch_' + s, lambda: (setattr(O['hoist_' + s], 'location', O['hoist_' + s].location + Vector((0, 1.2 * S, 0))), upd()), lambda d: abs(d.y - 1.2) < 1e-3)
moved('cab_door_r', lambda: turn('door_r', z=65), lambda d: d.x > .3); moved('cab_door_l', lambda: turn('door_l', z=-65), lambda d: d.x < -.3)
moved('roof_hatch', lambda: turn('hatch', x=70), lambda d: d.z > .15)
round_ = 0
for w in [k for k in P.NODES if k.startswith(('wheel', 'roller', 'idler', 'sprocket'))]:
    m = O[w[:-1] + 'outer' + w[-2:]]; v = np.array([(m.matrix_world @ q.co)[:] for q in m.data.vertices]) / S; e = v.max(0) - v.min(0); round_ = max(round_, abs(e[1] - e[2]) / e[2]); z0 = v[:, 2].min()
    turn(w, x=45); v = np.array([(m.matrix_world @ q.co)[:] for q in m.data.vertices]) / S; assert abs(v[:, 2].min() - z0) < .03, w
assert round_ < .01, round_; print('OK wheels are round (%.4f) and turn on their axles' % round_)
if OUT:                                                  # everything open at once, launcher turned aside for reloading
    for s in 'rl': O['pod_' + s].location.y -= 2 * S
    pose(O, -100, 0); s = bpy.context.scene; s.render.engine = 'BLENDER_WORKBENCH'; sh = s.display.shading; sh.light = 'FLAT'; sh.color_type = 'TEXTURE'; sh.show_backface_culling = True; s.view_settings.view_transform = 'Standard'
    w = bpy.data.worlds.new('w'); s.world = w; w.color = (.72, .75, .70); sh.background_type = 'VIEWPORT'; sh.background_color = (.72, .75, .70); s.render.resolution_x, s.render.resolution_y = 1400, 950
    cam = O.new('camera', bpy.data.cameras.new('camera')); s.collection.objects.link(cam); s.camera = cam; cam.data.type = 'ORTHO'; cam.data.ortho_scale = 9.8; cam.data.clip_end = 500; e, z = math.radians(30), math.radians(50)
    b = Vector((math.sin(z) * math.cos(e), math.cos(z) * math.cos(e), math.sin(e))); r = Vector((0, 0, 1)).cross(b).normalized(); cam.matrix_world = Matrix.Translation(Vector((-.8, -.8, 1.2)) + b * 60) @ Matrix((r, b.cross(r), b)).transposed().to_4x4()
    s.render.filepath = OUT; bpy.ops.render.render(write_still=True)
