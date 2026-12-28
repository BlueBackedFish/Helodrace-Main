"""blender -b --factory-startup -P verify_wreck.py -- m2a4_tan_burnt | m2a4_tan_blown | m2a4_tan_full_burnt | ...     Reopens one wreck: two nodes, one material,
nothing under the ground, the new parts closed, what is gone gone, what was left alone where it was, the turret lying on the hull with its weight over it."""
import json, os, sys
sys.dont_write_bytecode = True; HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
import bpy
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree
import parts as P, parts_wreck as W
NAME = sys.argv[sys.argv.index('--') + 1]; base, state = NAME.rsplit('_', 1); full = base.endswith('_full'); rep = json.load(open(os.path.join(HERE, 'model', base + '_wreck.json')))[state]
def load(n):
    bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=os.path.join(HERE, 'model', n + '.glb')); bpy.context.scene.frame_set(0); bpy.context.view_layer.update()
    return {o.name: ([o.matrix_world @ v.co for v in o.data.vertices], [tuple(p.vertices) for p in o.data.polygons]) for o in bpy.data.objects if o.type == 'MESH'}
was = load(base); M = load(NAME); O = bpy.data.objects
assert len(bpy.data.materials) == 1 and len(bpy.data.images) == 1 and not bpy.data.actions, 'one material, one picture, no animation'
hull, turret = [{o.name for o in O[n].children_recursive if o.type == 'MESH'} for n in ('wreck_hull', 'wreck_turret')]; assert hull | turret == set(M) and not hull & turret
assert (O['wreck_turret'].matrix_world.translation - Vector(rep['turret_pivot'])).length < 1e-3; assert sum(len(f) - 2 for _, F in M.values() for f in F) == rep['triangles'] and not rep['warnings'], rep['warnings']
want = [k for k in W.BROKEN[state] if full or not k.startswith('ifl_')] + [k + '_broken' for k, on in P.BREAKS.items() if full and any(n not in M for n in on)]; assert {n for n in M if n.endswith('_broken')} == set(want); assert not [n for n in W.GONE[state] if n in M] and not [n for k in want for n in P.DAMAGE[k] if n in M]
low = {n: min(v.z for v in V) for n, (V, _) in M.items()}; floor = min(v.z for V, _ in was.values() for v in V); assert min(low.values()) > floor - .02, ('under the ground', {n: z for n, z in low.items() if z <= floor - .02}, floor)
for q in W.PARTS[state]:
    V, F = M[q['name']]; key = [tuple(round(c, 4) for c in v) for v in V]; e = {}
    for f in F:
        for a, b in zip(f, f[1:] + f[:1]): e[key[a], key[b]] = e.get((key[a], key[b]), 0) + 1
    assert all(e.get((b, a), 0) == n for (a, b), n in e.items()), ('open', q['name']); assert (q['name'] in turret) == q['turret']
span = lambda V: [f(v[i] for v in V) for f in (min, max) for i in range(3)]; ramp = {'base_187', 'base_188', 'base_189', 'base_192', 'base_193'}
moved = {n for n in hull if n in was and max(abs(a - b) for a, b in zip(span(M[n][0]), span(was[n][0]))) > 1e-3}; may = ramp | ({'roof_hatch'} if state == 'burnt' else set()) | set(W.CASES)
assert ramp <= moved <= may, ('moved', moved ^ ramp)
def tree(names):
    V, F = [], []
    for n in names: k = len(V); V += M[n][0]; F += [[k + i for i in f] for f in M[n][1]]
    return BVHTree.FromPolygons(V, F), [n for n in names for _ in M[n][1]]
(tt, nt), (th, nh) = tree(sorted(turret)), tree(sorted(hull)); hit = tt.overlap(th); print('OK', NAME, 'triangles', rep['triangles'], 'hull parts that moved', sorted(moved), 'ramp lowest', round(min(low[n] for n in ramp), 3), 'ground', round(floor, 3), 'turret touches', sorted({nh[b] for _, b in hit}))
if state == 'blown':                                              # weight over the middle of what it lies on
    fv = [tt_v for a, _ in hit for tt_v in [sum((Vector(p) for p in poly), Vector()) / len(poly) for poly in [[M[nt[a]][0][i] for i in M[nt[a]][1][a - nt.index(nt[a])]]]]]; c = sum(M['turret_shell'][0], Vector()) / len(M['turret_shell'][0])
    print('   middle of the turret shell', [round(v, 2) for v in (c.x - P.CX, c.y, c.z)], 'hull roof x', W.ROOF[:2], 'y', W.ROOF[2:4]); assert W.ROOF[0] < c.x - P.CX < W.ROOF[1] and W.ROOF[2] < c.y < W.ROOF[3], 'it would slide off'
