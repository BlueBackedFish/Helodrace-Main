"""blender -b --factory-startup -P verify.py -- m2a4_tan_full [png_prefix]     Reopens one GLB (all four without a name): hierarchy, pivots, what turns with the turret, clearance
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


for colour in ('tan', 'base'):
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
        kits = [k for k in P.KITS if 'kit_' + k in O]; assert kits == (list(P.KITS) if full else []), kits
        mesh = [o for o in O if o.type == 'MESH']; spin = {o for o in O['turret'].children_recursive}; tris = sum(len(p.vertices) - 2 for o in mesh for p in o.data.polygons)
        assert tris == rep[colour]['triangles_full' if full else 'triangles_m2a4'], tris
        for q in P.PARTS:                                            # present or absent, right parent, closed, outward
            if q['kit'] and not full: assert q['name'] not in O; continue
            o = O[q['name']]; assert (o in spin) == (q['node'] == 'turret' or q['node'] in P.PIVOT), q['name']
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
        O['turret'].rotation_quaternion = q0; upd(); print('OK', name, 'triangles', tris, 'turret contacts over a full turn (angle, faces)', hits)
        if len(args) > 1:
            O['turret'].rotation_quaternion = q0 @ Euler((0, 0, math.radians(-60))).to_quaternion()
            for k, ax, d in (('ramp', 'X', 78), ('ifl_launcher_r', 'Z', -50), ('ifl_launcher_l', 'Z', 60)):
                O[k].rotation_mode = 'QUATERNION'; O[k].rotation_quaternion @= Matrix.Rotation(math.radians(d), 4, ax).to_quaternion()
            upd(); s = bpy.context.scene; s.render.engine = 'BLENDER_WORKBENCH'; sh = s.display.shading; sh.light = 'FLAT'; sh.color_type = 'TEXTURE'; sh.show_object_outline = True; s.view_settings.view_transform = 'Standard'; s.render.film_transparent = True
            cam = O.new('cam', bpy.data.cameras.new('cam')); s.collection.objects.link(cam); s.camera = cam; cam.data.type = 'ORTHO'; cam.data.ortho_scale = 6.4; cam.data.clip_end = 200; s.render.resolution_x = s.render.resolution_y = 900
            for v, d in (('rear', (-1, -1.2, .9)), ('front', (1, 1.1, .8))):
                d = Vector(d).normalized(); cam.location = Vector((-.3, .2, 1.1)) + d * 50; cam.rotation_euler = d.to_track_quat('Z', 'Y').to_euler(); s.render.filepath = os.path.abspath(args[1]) + f'_{v}.png'; bpy.ops.render.render(write_still=True)
