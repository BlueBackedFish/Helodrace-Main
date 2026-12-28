"""blender -b --factory-startup -P verify.py -- m2a4_tan_full [png_prefix]     Reopens one GLB (both without a name): hierarchy, pivots, what turns with the turret, clearance
over a full turn, new parts closed and facing outward. With a prefix it also renders the turret, ramp and launchers moved."""
import json, math, os, sys
sys.dont_write_bytecode = True; HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
import bpy
from mathutils import Euler, Matrix, Vector
from mathutils.bvhtree import BVHTree
import parts as P
rep = json.load(open(os.path.join(HERE, 'model', 'report.json'))); args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
new = {q['name']: q for q in P.PARTS}


def tree(objs):
    V, F = [], []
    for o in objs: k = len(V); V += [o.matrix_world @ v.co for v in o.data.vertices]; F += [[k + i for i in p.vertices] for p in o.data.polygons]
    return BVHTree.FromPolygons(V, F)


def damage(name):
    """The broken parts: closed, facing outward, on the ground, inside the picture, and what they touch on the vehicle they are put into."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    for f in (name.replace('_damage', '_full'), name): bpy.ops.import_scene.gltf(filepath=os.path.join(HERE, 'model', f + '.glb'))
    bpy.context.scene.frame_set(0); bpy.context.view_layer.update(); O = bpy.data.objects; assert {o.name for o in O if o.name.endswith('_broken')} == set(P.DAMAGE), 'broken parts missing'
    out = lambda k: {q for n in P.DAMAGE[k] for q in (O[n], *O[n].children_recursive)}; ids = {q['name']: q['node'] for q in P.PARTS if q['kit'] == 'damage'}; gone = set().union(*(out(k) for k in P.DAMAGE)); onto = {q for q in O if q.type == 'MESH' and q.name not in P.DAMAGE}
    spin = set(O['turret'].children_recursive); hull = [q for q in onto - spin]; hn = [q.name for q in hull for _ in q.data.polygons]; ht = tree(hull)
    for k in P.DAMAGE:
        o = O[k]; V = [o.matrix_world @ v.co for v in o.data.vertices]; key = [tuple(round(c, 5) for c in v) for v in V]; e = {}; vol = 0
        for p in o.data.polygons:
            f = [key[i] for i in p.vertices]; vol += sum(Vector(f[0]).dot(Vector(f[i]).cross(Vector(f[i + 1]))) for i in range(1, len(f) - 1))
            for a, b in zip(f, f[1:] + f[:1]): e[a, b] = e.get((a, b), 0) + 1
        assert vol > 0 and all(e.get((b, a), 0) == n for (a, b), n in e.items()), ('open or inside out', k)
        assert sum(len(p.vertices) - 2 for p in o.data.polygons) == rep['tan']['triangles_damage'][k]
        lo, hi = [min(v[i] for v in V) for i in range(3)], [max(v[i] for v in V) for i in range(3)]; assert lo[2] > P.GROUND - .002, (k, lo)
        rest = [q for q in O if q.type == 'MESH' and q.name not in P.DAMAGE and q not in out(k)]; names = [q.name for q in rest for _ in q.data.polygons]
        print('OK', k, 'y', round(lo[1], 2), round(hi[1], 2), 'x', round(lo[0] - P.CX, 2), round(hi[0] - P.CX, 2), 'touches', sorted({names[j] for _, j in tree([o]).overlap(tree(rest))}))
        if ids[k] == 'root' and not k.startswith(('track', 'skirt', 'suspension')):      # turret and gun, whole and broken, pass over it
            at = O['turret'].matrix_world.translation; r = [q for q in O if q.type == 'MESH' and (q in spin or ids.get(q.name, 'root') != 'root')]; hit = {}
            for a in range(0, 360, 5):
                X = Matrix.Translation(at) @ Matrix.Rotation(math.radians(a), 4, 'Z') @ Matrix.Translation(-at); n = [q.name for q in r for _ in q.data.polygons]; h = {n[j] for _, j in BVHTree.FromPolygons([X @ v for v in V], [list(p.vertices) for p in o.data.polygons]).overlap(tree(r))}
                if h: hit[a] = sorted(h)
            print('   turret contacts over a full turn', hit, 'highest', round(hi[2], 3)); assert not hit
        if ids[k] == 'root': continue
        assert (o.matrix_world.translation - O[ids[k]].matrix_world.translation).length < 1e-4, ('not on its axis', k)
        def swept(at, objs, t, names, first=None):                 # contacts while it goes round; first: contacts to leave out, by default those at rest
            hit = {}
            for a in range(0, 360, 15):
                X = Matrix.Translation(at) @ Matrix.Rotation(math.radians(a), 4, 'Z') @ Matrix.Translation(-at); W = [X @ v for v in V]; h = {names[j] for _, j in BVHTree.FromPolygons(W, [list(p.vertices) for p in o.data.polygons]).overlap(t)}; first = h if first is None else first
                if h - first: hit[a] = sorted(h - first)
            return hit
        print('   round with the turret, contacts with the hull', swept(O['turret'].matrix_world.translation, [o], ht, hn, set()))
        if k.startswith('ifl_'): r = [q for q in rest if q in spin and q not in gone]; print('   round on its own foot, new contacts', swept(o.matrix_world.translation, [o], tree(r), [q.name for q in r for _ in q.data.polygons]))

    names = sorted(P.DAMAGE); t = {k: tree([O[k]]) for k in names}; print('BROKEN PARTS that touch each other', [(a, b) for i, a in enumerate(names) for b in names[i + 1:] if t[a].overlap(t[b])])


if args and args[0].endswith('_damage'): damage(args[0]); sys.exit()
for colour in ('tan',):
    for full in (False, True):
        name = f"m2a4_{colour}{'_full' if full else ''}"
        if args and args[0] != name: continue
        bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=os.path.join(HERE, 'model', name + '.glb')); bpy.context.scene.frame_set(0); O = bpy.data.objects
        upd = bpy.context.view_layer.update; upd()
        for o in O: o.animation_data_clear()
        for k, p in rep['pivots'].items():
            if k in O: assert (O[k].matrix_world.translation - Vector(p)).length < 2e-3, (k, O[k].matrix_world.translation, p)
            else: assert k.startswith('ifl_') and not full, k
        assert O['gun'].parent == O['turret'] and len(bpy.data.materials) == 1
        kits = [k for k in P.KITS if 'kit_' + k in O]; assert kits == ([k for k in P.KITS if k != 'brat_turret'] if full else []), kits
        mesh = [o for o in O if o.type == 'MESH']; spin = {o for o in O['turret'].children_recursive}; tris = sum(len(p.vertices) - 2 for o in mesh for p in o.data.polygons)
        assert tris == rep[colour]['triangles_full' if full else 'triangles_m2a4'], tris
        for q in P.PARTS:                                            # present or absent, right parent, closed, outward
            if q['kit'] == 'damage': assert q['name'] not in O and all(n in O for n in P.DAMAGE[q['name']] if full or not n.lower().startswith(('ifl_', 'brat_'))); continue
            if q['kit'] == 'brat_turret' or q['kit'] and not full: assert q['name'] not in O; continue
            o = O[q['name']]; assert (o in spin) == (q['node'] in P.TURNS), q['name']
            key = lambda i: tuple(round(c, 5) for c in o.data.vertices[i].co); e = {}; vol = 0
            for p in o.data.polygons:
                f = [key(i) for i in p.vertices]; vol += sum(Vector(f[0]).dot(Vector(f[i]).cross(Vector(f[i + 1]))) for i in range(1, len(f) - 1))
                for a, b in zip(f, f[1:] + f[:1]): e[a, b] = e.get((a, b), 0) + 1
            assert vol > 0 and all(e.get((b, a), 0) == n for (a, b), n in e.items()), ('open or inside out', q['name'])
        # new parts against the other layer over a full turn (parts of the base model already touch each other at the turret ring)
        still = [o for o in mesh if o not in spin]; fresh = lambda objs, want: [o for o in objs if (o.name in new) == want]
        sn, so = tree(fresh(still, True)), tree(fresh(still, False)); rest = O['turret'].matrix_world.copy(); before = {o: o.matrix_world.copy() for o in mesh}; hits = []
        O['turret'].rotation_mode = 'QUATERNION'; q0 = O['turret'].rotation_quaternion.copy()
        for a in range(0, 360, 15):
            O['turret'].rotation_quaternion = q0 @ Euler((0, 0, math.radians(a))).to_quaternion(); upd()
            t = [o for o in mesh if o in spin]; n = len(tree(t).overlap(sn)) + (len(tree(fresh(t, True)).overlap(so)) if fresh(t, True) else 0)
            if n: hits.append((a, n))
            if a == 90:
                assert all((o.matrix_world.translation - before[o].translation).length < 1e-5 for o in still)
                R = Matrix.Translation(rest.translation) @ Matrix.Rotation(math.radians(90), 4, 'Z') @ Matrix.Translation(-rest.translation)
                assert all(max(abs(x - y) for r, s in zip(o.matrix_world, R @ before[o]) for x, y in zip(r, s)) < 1e-4 for o in t), 'turret parts do not follow'
        O['turret'].rotation_quaternion = q0; upd()
        # what moves on its own, over its whole travel, against everything else (its own foot and hinge excepted)
        own = {}
        def sweep(k, axis, angles, ignore=()):
            m = [o for o in O[k].children_recursive if o.type == 'MESH' and not o.name.endswith('_turntable')]; near = [o for o in mesh if o not in m and o.name not in ignore]; t = tree(near); at = O[k].matrix_world.translation.copy(); names = [o.name for o in near for _ in o.data.polygons]; at_rest = None
            for a in angles:
                X = Matrix.Translation(at) @ Matrix.Rotation(math.radians(a), 4, axis) @ Matrix.Translation(-at); V, F = [], []
                for o in m: n = len(V); V += [X @ o.matrix_world @ v.co for v in o.data.vertices]; F += [[n + i for i in p.vertices] for p in o.data.polygons]
                h = {names[j] for _, j in BVHTree.FromPolygons(V, F).overlap(t)}; at_rest = h if at_rest is None else at_rest
                if h - at_rest: own.setdefault(k, {})[a] = sorted(h - at_rest)
        if full: sweep('ifl_launcher_r', 'Z', range(0, 360, 15), ('ifl_launcher_r_turntable',)); sweep('ifl_launcher_l', 'Z', range(0, 360, 15), ('ifl_launcher_l_turntable',))
        sweep('civ', 'Z', range(0, 360, 15)); sweep('tow_launcher', 'Y', range(0, 91, 15)); sweep('roof_hatch_hinge', 'X', range(0, 101, 20)); sweep('ramp', 'X', range(0, 91, 15))
        print('MOVING PARTS new contacts', own); print('OK', name, 'triangles', tris, 'turret contacts over a full turn (angle, faces)', hits)
        if len(args) > 1:
            O['turret'].rotation_quaternion = q0 @ Euler((0, 0, math.radians(-60))).to_quaternion()
            for k, ax, d in (('ramp', 'X', 90), ('roof_hatch_hinge', 'X', 100), ('civ', 'Z', 120), ('tow_launcher', 'Y', 90), ('ifl_launcher_r', 'Z', -50), ('ifl_launcher_l', 'Z', 60)):
                if k not in O: continue
                O[k].rotation_mode = 'QUATERNION'; O[k].rotation_quaternion @= Matrix.Rotation(math.radians(d), 4, ax).to_quaternion()
            upd(); s = bpy.context.scene; s.render.engine = 'BLENDER_WORKBENCH'; sh = s.display.shading; sh.light = 'FLAT'; sh.color_type = 'TEXTURE'; sh.show_object_outline = True; s.view_settings.view_transform = 'Standard'; s.render.film_transparent = True
            cam = O.new('cam', bpy.data.cameras.new('cam')); s.collection.objects.link(cam); s.camera = cam; cam.data.type = 'ORTHO'; cam.data.ortho_scale = 6.4; cam.data.clip_end = 200; s.render.resolution_x = s.render.resolution_y = 900
            for v, d in (('rear', (-1, -1.2, .9)), ('front', (1, 1.1, .8))):
                d = Vector(d).normalized(); cam.location = Vector((-.3, .2, 1.1)) + d * 50; cam.rotation_euler = d.to_track_quat('Z', 'Y').to_euler(); s.render.filepath = os.path.abspath(args[1]) + f'_{v}.png'; bpy.ops.render.render(write_still=True)
