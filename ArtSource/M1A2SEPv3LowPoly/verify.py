"""blender -b --factory-startup -P verify.py     Reopens the GLBs: names, parents, pivots, closed surfaces, triangle counts; then the turret over a full turn against the hull
(whole and broken parts, and how much air is left), what turns or opens by itself, and the broken parts on the vehicle. Fails on any contact that is not named in ALLOWED."""
import json, math, os, sys
sys.dont_write_bytecode = True; HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
import bpy
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree
import parts_kits as P
rep = json.load(open(os.path.join(HERE, 'model', 'report.json'))); STEP = 5; bad = []; bpy.ops.wm.read_factory_settings(use_empty=True); O = bpy.data.objects
for f in ('m1a2', 'm1a2_damage', *(f'm1a2_kit_{k}' for k in P.KITS)):
    f = os.path.join(HERE, 'model', f + '.glb')
    if os.path.exists(f): bpy.ops.import_scene.gltf(filepath=f)
bpy.context.view_layer.update(); part = {q['name']: q for q in P.PARTS}
def check(ok, *say):
    if not ok: bad.append(say); print('BAD', *say)
check({o.name for o in O if o.type == 'MESH'} == set(part), 'parts in the files are not those of parts.py', {o.name for o in O if o.type == 'MESH'} ^ set(part))
for k, (at, by) in P.PIVOT.items(): check((O[k].matrix_world.translation - Vector(at)).length < 1e-4 and O[k].parent.name == {'root': 'm1a2'}.get(by, by), 'pivot', k)
V, F, tris = {}, {}, 0
for n, q in part.items():
    o = O[n]; V[n] = [o.matrix_world @ v.co for v in o.data.vertices]; F[n] = [list(p.vertices) for p in o.data.polygons]; key = [tuple(round(c, 5) for c in v) for v in V[n]]; e = {}; vol = 0
    if q['kit'] is None: check(o.parent.name == {'root': 'm1a2'}.get(q['node'], q['node']), 'parent', n); tris += sum(len(f) - 2 for f in F[n])
    for f in F[n]:
        f = [key[i] for i in f]; vol += sum(Vector(f[0]).dot(Vector(f[i]).cross(Vector(f[i + 1]))) for i in range(1, len(f) - 1))
        for a, b in zip(f, f[1:] + f[:1]): e[a, b] = e.get((a, b), 0) + 1
    check(vol > 0 and all(e.get((b, a), 0) == k for (a, b), k in e.items()), 'open or inside out', n); check(min(v.z for v in V[n]) > -.003, 'below ground', n, round(min(v.z for v in V[n]), 3))
check(tris == rep['triangles'] and len(bpy.data.materials) <= 2 + len(P.KITS), 'triangles', tris)
def tree(names, X=None):
    A, B, who = [], [], []
    for n in names: k = len(A); A += [X @ v for v in V[n]] if X else V[n]; B += [[k + i for i in f] for f in F[n]]; who += [n] * len(F[n])
    return BVHTree.FromPolygons(A, B), who
def turn(at, axis, deg, lower=0): return Matrix.Translation(Vector(at) - Vector((0, 0, lower))) @ Matrix.Rotation(math.radians(deg), 4, axis) @ Matrix.Translation(-Vector(at))
def sweep(move, still, at, axis, angles, lower=0, rest=False):
    """Pairs that touch while move turns; rest: leave out what already touches at the first angle."""
    s, sn = tree(still); hit, first = {}, None
    for a in angles:
        m, mn = tree(move, turn(at, axis, a, lower)); h = {(mn[i], sn[j]) for i, j in m.overlap(s)}; first = h if first is None else first
        for p in h - first if rest else h: hit.setdefault(p, []).append(a)
    return hit
turns = {k for k, (_, by) in P.PIVOT.items() if by == 'turret'} | {'turret'}; whole = [n for n, q in part.items() if q['kit'] is None]; broken = [n for n, q in part.items() if q['kit'] == 'damage']; kits = [n for n, q in part.items() if q['kit'] not in (None, 'damage')]
T = [n for n in whole + broken + kits if part[n]['node'] in turns]; H = [n for n in whole + broken + kits if part[n]['node'] not in turns]; at = P.PIVOT['turret'][0]; full = range(0, 360, STEP)
hit = sweep(T, H, at, 'Z', full)
for p, a in hit.items(): check(False, 'turret over a full turn', p, 'at', a[0], '...', a[-1], len(a))
low = next((mm for mm in (2, 5, 10, 15, 20, 30, 40, 60) if sweep(T, [h for h in H if h != 'turret_ring'], at, 'Z', full, mm / 1000)), None); print('AIR under the turret and gun, level, over a full turn: less than', low, 'mm')
def spans(a):
    """Angles of a sweep as ranges, clockwise from straight ahead, -180 to 180."""
    c = sorted((-x + 180) % 360 - 180 for x in a); out = [[c[0], c[0]]]
    for x in c[1:]:
        if x - out[-1][1] <= STEP: out[-1][1] = x
        else: out.append([x, x])
    return out
for k in ('citv', 'loader_mg', 'crows'):                           # with what each set of kits puts on the turret; a shield on the machine gun turns with it
    for kit in (None, *P.SETS):
        worn = {n for q in P.worn(kit) for n in P.KIT_LAYERS[q][2]} if kit else set(); m = [n for n in T if part[n]['node'] == k and (n in whole or n in worn)]; r = [n for n in T if n not in m and (n in whole or n in worn)]
        h = sweep(m, r, P.PIVOT[k][0], 'Z', full, rest=True); print('ARC', k, kit or 'bare', {f'{a} / {b}': spans(v) for (a, b), v in h.items()})
for k, (axis, d, *lift) in P.SWING.items():
    m = [n for n in whole if part[n]['node'] == k]; r = [n for n in whole + kits if n not in m]; print(k, 'opened, new contacts', {p: (a[0], a[-1]) for p, a in sweep(m, r, P.PIVOT[k][0], axis, range(0, d + 1, 10), -sum(lift), rest=True).items()})
g = [n for n in whole if part[n]['node'] == 'gun']; r = [n for n in whole if n not in g]
for d in (20, -10): print('gun to', d, 'degrees, new contacts', {p: (a[0], a[-1]) for p, a in sweep(g, r, P.PIVOT['gun'][0], 'X', range(0, d, d // 10), rest=True).items()})
print('OK' if not bad else 'FAILED', len(whole), 'parts', tris, 'triangles,', len(broken), 'broken,', len(kits), 'kit parts'); sys.exit(bool(bad))
