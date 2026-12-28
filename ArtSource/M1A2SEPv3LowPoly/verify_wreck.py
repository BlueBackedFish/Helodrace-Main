"""blender -b --factory-startup -P verify_wreck.py -- burnt|blown     Reopens one wreck next to the finished vehicle: closed meshes, nothing under the ground, what is gone gone, what was
not touched where it was, the turret where the report says and, thrown, on the hull with its weight over it. Prints what the kit parts touch."""
import json, os, sys
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE); sys.dont_write_bytecode = True
import bpy
from mathutils import Vector
from mathutils.bvhtree import BVHTree
import parts_wreck as K
STATE = sys.argv[sys.argv.index('--') + 1]; rep = json.load(open(os.path.join(HERE, 'model', f'm1a2_{STATE}.json'))); assert not rep['warnings'], rep['warnings']
def load(*files):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    for f in files: bpy.ops.import_scene.gltf(filepath=os.path.join(HERE, 'model', f + '.glb'))
    bpy.context.view_layer.update(); return {o.name: ([o.matrix_world @ v.co for v in o.data.vertices], [tuple(p.vertices) for p in o.data.polygons], o.parent.name) for o in bpy.data.objects if o.type == 'MESH'}
was = load('m1a2', 'm1a2_damage', *(f'm1a2_kit_{k}' for k in K.KITS)); M = load(f'm1a2_{STATE}'); O = bpy.data.objects; assert len(bpy.data.materials) == len(bpy.data.images) == 1
want = {q['name']: (side, kit) for q, side, kit in K.rows(STATE)}; assert set(want) == set(M), set(want) ^ set(M); assert all(M[n][2] == f'wreck_{a}_{b}' for n, (a, b) in want.items())
gone = set(K.GONE[STATE]) | set(K.BLANK[STATE]); assert not gone & set(M), gone & set(M)
for n, (V, F, _) in M.items():
    key = [tuple(round(c, 4) for c in v) for v in V]; e = {}
    for f in F:
        for a, b in zip(f, f[1:] + f[:1]): e[key[a], key[b]] = e.get((key[a], key[b]), 0) + 1
    assert all(e.get((b, a), 0) == c for (a, b), c in e.items()), ('open', n)
low = {n: min(v.z for v in V) for n, (V, _, g) in M.items()}; assert min(low.values()) > -.003, ('under the ground', {n: round(z, 3) for n, z in low.items() if z <= -.003})
span = lambda V: [f(v[i] for v in V) for f in (min, max) for i in range(3)]; node = {q['name']: q['node'] for q in K.PARTS}; far = lambda n: max(abs(a - b) for a, b in zip(span(M[n][0]), span(was[n][0])))
moved = {n for n in M if n in was and n in node and far(n) > 2e-3}; may = {n for n in M if n in node and (node[n] in K.OPEN[STATE] or node[n] == 'gun' and K.TURRET[STATE]['gun'] or STATE == 'blown' and want[n][0] == 'turret')}; assert moved <= may, ('moved', moved - may)
for g in [o for o in O if o.name.startswith('wreck_turret')]: assert (g.matrix_world.translation - Vector(rep['turret_pivot'])).length < 1e-3
def tree(names):
    V, F, who = [], [], []
    for n in names: k = len(V); V += M[n][0]; F += [[k + i for i in f] for f in M[n][1]]; who += [n] * len(M[n][1])
    return BVHTree.FromPolygons(V, F), who
side = lambda s: tree(sorted(n for n, (a, _) in want.items() if a == s)); (t, nt), (h, nh) = side('turret'), side('hull'); hit = t.overlap(h); pairs = sorted({(nt[a], nh[b]) for a, b in hit}); print('OK', STATE, len(M), 'parts', rep['triangles'], 'turret (kits too) touches', pairs)
if STATE == 'blown':
    flat = [i for i, (a, b) in enumerate(hit) if want[nt[a]][1] == want[nh[b]][1] == 'none']; assert flat; V = M['turret_shell'][0]; c = sum(V, Vector()) / len(V); print('   middle of the shell', [round(x, 2) for x in c]); assert abs(c.x) < K.W and -3.33 < c.y < K.YF, 'it would slide off'
else: assert not [p for p in pairs], pairs
