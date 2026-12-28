"""blender -b --factory-startup -P build_wreck.py -- m2a4_tan | m2a4_tan_full [--out dir]     Makes the two wrecks of one variant out of the finished models
(model/<variant>.glb and the broken parts) and parts_wreck.py: <variant>_burnt.glb and <variant>_blown.glb. Run build_model.py first."""
import json, math, os, sys
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE); sys.dont_write_bytecode = True
import bmesh, bpy
import numpy as np
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree
import parts as P, parts_wreck as W, style
args = sys.argv[sys.argv.index('--') + 1:]; NAME = args[0]; OUT = os.path.abspath(args[args.index('--out') + 1]) if '--out' in args else os.path.join(HERE, 'model'); IN = OUT if os.path.exists(os.path.join(OUT, NAME + '.glb')) else os.path.join(HERE, 'model'); FULL = NAME.endswith('_full')
ROT = lambda axis, deg: Matrix.Rotation(math.radians(deg), 4, axis)


def about(p, R): return Matrix.Translation(p) @ R @ Matrix.Translation(-Vector(p))
def texture(im):
    """The finished texture twice over, burnt and scorched, and a row of swatches."""
    w, h = im.size; a = np.empty(w * h * 4, np.float32); im.pixels.foreach_get(a); a = (a.reshape(h, w, 4)[::-1] * 255 + .5).astype(np.uint8); used = int(np.nonzero(a[..., :3].any((1, 2)))[0].max()) + 1; H = (used + 3) // 4 * 4; assert 2 * H + 4 <= h, 'no room for the second copy'
    new = np.zeros_like(a); new[..., 3] = 255; u, inv = np.unique(a[:H, :, :3].reshape(-1, 3), axis=0, return_inverse=True)
    for k, zone in enumerate(style.ZONES): new[k * H:(k + 1) * H, :, :3] = np.array([style.burn(tuple(int(v) for v in c), zone) for c in u], np.uint8)[inv.ravel()].reshape(H, w, 3)
    pots = {}
    def pot(c):
        if c not in pots: q = 4 * len(pots); pots[c] = ((q + 2) / w, 1 - (2 * H + 2) / h); new[2 * H:2 * H + 4, q:q + 4, :3] = c
        return pots[c]
    return new, H / h, pot


def build(state):
    bpy.ops.wm.read_factory_settings(use_empty=True); O = bpy.data.objects; scene = bpy.context.scene
    bpy.ops.import_scene.gltf(filepath=os.path.join(IN, NAME + '.glb')); bpy.ops.import_scene.gltf(filepath=os.path.join(IN, NAME.replace('_full', '') + '_damage.glb')); scene.frame_set(0); bpy.context.view_layer.update()
    for o in O: o.animation_data_clear()
    for a in list(bpy.data.actions): bpy.data.actions.remove(a)
    upd = bpy.context.view_layer.update; turret = O['turret']; pivot = turret.matrix_world.translation.copy(); spin = {o.name for o in turret.children_recursive}; gun = O['gun'].matrix_world.translation.copy(); ramp = O['ramp'].matrix_world.translation.copy(); hinge = O['roof_hatch_hinge'].matrix_world.translation.copy()
    under = lambda n: {o.name for o in (O[n], *O[n].children_recursive)}; use = [k for k in W.BROKEN[state] if FULL or not k.startswith('ifl_')]
    gone = {n for k in W.GONE[state] for n in under(k)} | {n for k in use for q in P.DAMAGE[k] if q in O for n in under(q)} | {k for k in P.DAMAGE if k not in use}; ids = {q['name']: q['node'] for q in P.PARTS}; spin |= {k for k in use if ids[k] != 'root'}
    of = {'barrel': under('gun_barrel'), 'ramp': under('ramp'), 'roof': under('roof_hatch_hinge'), 'lid': {'gunner_hatch', 'base_126'}}; mesh = [o for o in O if o.type == 'MESH' and o.name not in gone]
    im = bpy.data.images[0]; new, shift, pot = texture(im)
    # --- everything flat under two nodes, vertices in world coordinates
    world = {o: o.matrix_world.copy() for o in mesh}
    for o in mesh:
        o.data = o.data.copy(); o.parent = None; o.data.transform(world[o]); o.matrix_world = Matrix.Identity(4)
        for k in list(o.keys()): del o[k]
    for o in [o for o in O if o not in mesh]: O.remove(o)
    root, hull, tur = [O.new(n, None) for n in (f'm2a4_{state}', 'wreck_hull', 'wreck_turret')]; lost = {}
    for e in (root, hull, tur): scene.collection.objects.link(e)
    down = about(ramp, ROT('X', 90)); ramp_low = min((down @ v.co).z for o in mesh if o.name in of['ramp'] for v in o.data.vertices)      # its lowest point when it hangs open
    for o in mesh:
        n = o.name; me = o.data; tilted = {'barrel': about(gun, ROT('X', W.GUN_DROP[state])), 'ramp': down, 'roof': about(hinge, ROT('X', 100)), 'lid': about((0, -.24, 2.262), ROT('X', 112))}
        for k, X in tilted.items():
            if n in of[k]: me.transform(X)
        if n in of['ramp'] and state == 'blown': me.transform(Matrix.Translation(W.RAMP['move']) @ about(ramp, ROT('Z', W.RAMP['turn'])) @ Matrix.Translation((0, 0, P.GROUND + .004 - ramp_low)))
        if n in W.CASES:                                          # knock single cases out of the rows
            bm = bmesh.new(); bm.from_mesh(me); part = {}; key = lambda v: tuple(round(c, 4) for c in v.co)
            def find(a):
                while part.setdefault(a, a) != a: a = part[a]
                return a
            for f in bm.faces:
                k = [find(key(v)) for v in f.verts]
                for q in k[1:]: part[find(q)] = find(k[0])
            isle = {}
            for f in bm.faces: isle.setdefault(find(key(f.verts[0])), []).append(f)
            mid = {k: [sum(v.co[i] for f in fs for v in f.verts) / sum(len(f.verts) for f in fs) for i in range(3)] for k, fs in isle.items()}
            out = [k for i, k in enumerate(sorted(isle, key=lambda k: (round(mid[k][1], 1), mid[k][2], mid[k][0]))) if W.LOST[state](n, i, mid[k])]; lost[n] = f'{len(out)}/{len(isle)}'
            bmesh.ops.delete(bm, geom=[f for k in out for f in isle[k]], context='FACES'); bm.to_mesh(me); bm.free()
        if n == 'hull' and state == 'blown':
            x0, x1, y0, y1, z = W.ROOF; flat = lambda p: p.normal.z > .999 and all(abs(me.vertices[v].co.z - z) < .012 and x0 - .02 < me.vertices[v].co.x - P.CX < x1 + .02 and y0 - .02 < me.vertices[v].co.y < y1 + .02 for v in p.vertices)
            bm = bmesh.new(); bm.from_mesh(me); bm.faces.ensure_lookup_table(); out = [bm.faces[p.index] for p in me.polygons if flat(p)]; area = sum(f.calc_area() for f in out); assert abs(area - (x1 - x0) * (y1 - y0)) < .08, area
            bmesh.ops.delete(bm, geom=out, context='FACES'); bm.to_mesh(me); bm.free()
        uv = me.uv_layers[0].data; soft = n.startswith(W.SINGED)
        for p in me.polygons:
            if soft and n not in ('base_66',) or n == 'hull' and min(me.vertices[v].co.y for v in p.vertices) > W.NOSE:
                for li in p.loop_indices: uv[li].uv.y -= shift
    warn = []
    for q in W.PARTS[state]:
        m = q['mesh']; me = bpy.data.meshes.new(q['name']); me.from_pydata([(v[0] + P.CX, v[1], v[2]) for v in m.V], [], [f for f, _ in m.F]); lay = me.uv_layers.new(name='UVMap').data; strip = {}
        for i, (f, t) in enumerate(m.F): c = [m.V[j] for j in f]; strip[m.S.get(i, i)] = strip.get(m.S.get(i, i), 0) + sum(np.cross(c[j] - c[0], c[j + 1] - c[0]) for j in range(1, len(c) - 1))
        for p in me.polygons:
            s = strip[m.S.get(p.index, p.index)]; at = pot(style.wreck(m.F[p.index][1], style.lit(float(s[2] / (np.linalg.norm(s) or 1))) + q['step']))
            for li in p.loop_indices: lay[li].uv = at
        e = {}
        for f, _ in m.F:
            for a, b in zip(f, f[1:] + f[:1]): e[a, b] = e.get((a, b), 0) + 1
        bad = sum(1 for (a, b), k in e.items() if k > 1 or (b, a) not in e)
        if bad or m.volume() <= 0: warn.append(f"{q['name']}: {bad} open edges, volume {m.volume():.4f}")
        me.materials.append(mesh[0].data.materials[0]); me.shade_flat(); o = O.new(q['name'], me); scene.collection.objects.link(o); mesh.append(o)
        if q['turret']: spin.add(q['name'])
    # --- the turret: tipped, turned, and in the blown wreck lowered until it lies on something
    t = W.TURRET[state]; pose = Matrix.Translation(pivot + Vector(t['move'])) @ ROT('Z', t['yaw']) @ ROT('Y', t['tilt'][1]) @ ROT('X', t['tilt'][0]); T = [o for o in mesh if o.name in spin]; H = [o for o in mesh if o.name not in spin]
    for o in T: o.data.transform(Matrix.Translation(-pivot))
    def tree(objs, X=Matrix.Identity(4)):
        V, F = [], []
        for o in objs: k = len(V); V += [X @ v.co for v in o.data.vertices]; F += [[k + i for i in p.vertices] for p in o.data.polygons]
        return BVHTree.FromPolygons(V, F), [o.name for o in objs for _ in o.data.polygons]
    rest = []
    if state == 'blown':
        solid = [o for o in H if o.name not in ('blown_petals',)]; th, nh = tree(solid); z = 1.2
        while not tree(T, Matrix.Translation((0, 0, z)) @ pose)[0].overlap(th): z -= .01; assert z > -1.5, 'nothing under the turret'
        pose = Matrix.Translation((0, 0, z - .03)) @ pose; tt, nt = tree(T, pose); rest = sorted({(nt[a], nh[b]) for a, b in tt.overlap(th)})
    tur.matrix_world = pose; upd()
    hull.parent = root; tur.parent = root
    for o in H: o.parent = hull
    for o in T: o.parent = tur
    upd()
    im2 = bpy.data.images.new(f'm2a4_{state}', *im.size, alpha=True); im2.pixels.foreach_set((new[::-1].astype(np.float32) / 255).ravel()); im2.filepath_raw = os.path.join(OUT, f'{NAME}_{state}_texture.png'); im2.file_format = 'PNG'; im2.save(); im2.pack(); os.remove(im2.filepath_raw)
    mats = {s.material for o in mesh for s in o.material_slots}; mat = mesh[0].data.materials[0]
    for o in mesh: o.data.materials.clear(); o.data.materials.append(mat); o.data.polygons.foreach_set('material_index', [0] * len(o.data.polygons))
    for nd in mat.node_tree.nodes:
        if nd.type == 'TEX_IMAGE': nd.image = im2
    mat.name = 'm2a4_wreck'
    for m in mats - {mat}: bpy.data.materials.remove(m)
    for i in [i for i in bpy.data.images if i is not im2]: bpy.data.images.remove(i)
    bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, f'{NAME}_{state}.glb'), export_format='GLB', export_yup=True, export_animations=False)
    return dict(triangles=sum(len(p.vertices) - 2 for o in mesh for p in o.data.polygons), turret_pivot=[round(c, 4) for c in pose.translation], turret_yaw=t['yaw'], cases_lost=lost, turret_lies_on=rest, warnings=warn)


rep = {s: build(s) for s in W.STATES}
json.dump(rep, open(os.path.join(OUT, f'{NAME}_wreck.json'), 'w'), indent=1); print('BUILT', NAME, json.dumps(rep))
