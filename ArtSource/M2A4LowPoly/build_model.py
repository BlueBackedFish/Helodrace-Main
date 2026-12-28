"""blender -b --factory-startup -P build_model.py [-- [--source model.gltf] [--out dir] [--colour tan|base]]
Loads the untouched M3A3, takes off what an M2A4 does not have, adds parts.py and writes model/m2a4_<colour>.glb, m2a4_<colour>_full.glb,
one .blend per colour (kits are collections) and report.json."""
import json, math, os, shutil, sys, tempfile
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE); sys.dont_write_bytecode = True
import bmesh, bpy
import numpy as np
from mathutils import Matrix, Vector
import geom, style
import parts as P

args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
def opt(k, d): return args[args.index(k) + 1] if k in args else d
SRC = opt('--source', os.path.expanduser('~/Downloads/low-poly-m3a3-bradley/source/model.gltf')); OUT = os.path.abspath(opt('--out', os.path.join(HERE, 'model'))); os.makedirs(OUT, exist_ok=True)
SHA = '8e460962d460cf56f56a77503b4b5cd8bd6388b0d2ff68574aca5d1393c09992'
import hashlib
sha = hashlib.sha256(open(SRC, 'rb').read()).hexdigest()
assert sha == SHA, f'base model changed: {sha}'
# node and material indices as names, in a scratch copy: Blender does not keep them
doc = json.load(open(SRC)); N = doc['nodes']
for i, n in enumerate(N): n['name'] = f'n{i}'
for i, m in enumerate(doc['materials']): m['name'] = f'm{i}'
gone = {i for k in P.REMOVE.values() for i in k}; report = {}


def build(colour):
    bpy.ops.wm.read_factory_settings(use_empty=True); O = bpy.data.objects; scene = bpy.context.scene
    tmp = tempfile.mkdtemp(); f = os.path.join(tmp, 'base.gltf'); json.dump(doc, open(f, 'w')); bpy.ops.import_scene.gltf(filepath=f); shutil.rmtree(tmp)
    scene.frame_set(0); bpy.context.view_layer.update()
    rest = {o.name: o.matrix_world.copy() for o in O}
    def drop(i):
        for c in N[i].get('children', []): drop(c)
        O.remove(O[f'n{i}'])
    for i in gone:
        assert not N[i].get('children'); O.remove(O[f'n{i}'])
    for i in (153, 278, 296, 298): drop(i) if not any(c in gone for c in N[i].get('children', [])) else [O.remove(o) for o in [O[f'n{i}'], *O[f'n{i}'].children_recursive]]
    tex = {}                                                     # base textures as rows of texels, top row first
    for m in bpy.data.materials:
        im = next((t.image for t in m.node_tree.nodes if t.type == 'TEX_IMAGE'), None)
        if im: w, h = im.size; a = np.empty(w * h * 4, np.float32); im.pixels.foreach_get(a); tex[int(m.name[1:])] = (a.reshape(h, w, 4)[::-1] * 255 + .5).astype(np.uint8)
    # --- tone of every surface of the base model
    jobs = {}; base_objs = [o for o in O if o.type == 'MESH']
    for o in base_objs:
        i = int(o.name[1:]); me = o.data; R = o.matrix_world.to_3x3(); nrm = [(R @ p.normal).normalized() for p in me.polygons]
        round_ = doc['meshes'][N[i]['mesh']].get('name', '') in ('cylinder', 'tube') or KIND[i] in ('cylinder', 'tube'); lim = math.cos(math.radians(52 if round_ else 14))
        root = list(range(len(nrm)))
        def find(a):
            while root[a] != a: root[a] = root[root[a]]; a = root[a]
            return a
        edge = {}
        for p in me.polygons:
            q = [tuple(round(c, 4) for c in me.vertices[v].co) for v in p.vertices]
            for a, b in zip(q, q[1:] + q[:1]): edge.setdefault(frozenset((a, b)), []).append(p.index)
        for l in edge.values():
            for a in l[1:]:
                if nrm[a].dot(nrm[l[0]]) > lim: root[find(a)] = find(l[0])
        mean = {}
        for p in me.polygons: g = find(p.index); mean[g] = mean.get(g, Vector()) + nrm[p.index] * p.area
        for p in me.polygons:
            m = int(me.materials[p.material_index].name[1:]); v = mean[find(p.index)]; nz = v.normalized().z if v.length > 1e-9 else 0
            if i in style.SLOPES and nz > .05: nz = max(nz, .5)
            wide = v.length > .25 * sum(q.area for q in me.polygons if find(q.index) == find(p.index)) if round_ and abs(nz) > .3 else True
            jobs[o.name, p.index] = (m, None) if colour == 'base' or m not in tex else (m, style.lit(nz if wide else 0) + style.STEP.get(i, 0), i in (0, 24))
    # --- one texture: a recoloured copy of each base texture per tone in use, and a strip of swatches for the new parts
    tiles = {k: tex[k[0]] for k in set(jobs.values()) if k[0] in tex}
    for k in list(tiles):
        if k[1] is not None: a = tiles[k][..., :3]; u, inv = np.unique(a.reshape(-1, 3), axis=0, return_inverse=True); b = tiles[k].copy(); b[..., :3] = np.array([style.recolour(tuple(int(c) for c in q), *k) for q in u], np.uint8)[inv.ravel()].reshape(a.shape); tiles[k] = b
    place = {}; W = 512
    while True:
        x, y, h, ok = 0, 4, 0, True
        for k in sorted(tiles, key=lambda k: (-tiles[k].shape[0], str(k))):
            th, tw = tiles[k].shape[:2]
            if x + tw > W: x, y, h = 0, y + h, 0
            if y + th > W or tw > W: ok = False; break
            place[k] = (x, y); x += tw; h = max(h, th)
        if ok: break
        W *= 2
    img = np.zeros((W, W, 4), np.uint8); img[..., 3] = 255
    for k, (x, y) in place.items(): h, w = tiles[k].shape[:2]; img[y:y + h, x:x + w] = tiles[k]
    pots = {}
    def pot(c):
        if c not in pots: q = 4 * len(pots); assert q + 4 <= W; pots[c] = ((q + 2) / W, 1 - 2 / W); img[0:4, q:q + 4, :3] = c
        return pots[c]
    white = pot(style.swatch(colour, '', 5))                     # inner volume of the turret: no texture in the base model, never seen
    mat = bpy.data.materials.new('m2a4'); mat.use_nodes = True; nt = mat.node_tree
    for o in base_objs:
        me = o.data; uv = me.uv_layers[0].data if me.uv_layers else me.uv_layers.new(name='UVMap').data
        for p in me.polygons:
            k = jobs[o.name, p.index]
            for li in p.loop_indices:
                if k not in place: uv[li].uv = white; continue
                h, w = tiles[k].shape[:2]; u, v = uv[li].uv; assert -1e-3 <= u <= 1.001 and -1e-3 <= v <= 1.001, (o.name, u, v)
                uv[li].uv = ((place[k][0] + u * w) / W, 1 - (place[k][1] + (1 - v) * h) / W)
        me.materials.clear(); me.materials.append(mat); me.polygons.foreach_set('material_index', [0] * len(me.polygons))
    # --- hierarchy: base nodes stay as they are, under one root
    root = O.new('m2a4', None); col = scene.collection; col.objects.link(root)
    for o in [o for o in O if o.parent is None and o is not root]: o.parent = root
    hinge = O.new('ramp', None); hinge.location = (P.CX, -1.79, .38); hinge.parent = root; col.objects.link(hinge); bpy.context.view_layer.update()
    for i in (191, 194): O[f'n{i}'].parent = hinge; O[f'n{i}'].matrix_parent_inverse = hinge.matrix_world.inverted()
    for i, n in enumerate(N):
        o = O.get(f'n{i}')
        if o: o.name = style.NAMES.get(i, f'base_{i}'); o['base_node'] = i
    for side in ('left', 'right'):                               # each belt in two, so that either half can be swapped for a broken one
        o = O[f'track_belt_{side}']; two = o.copy(); two.data = o.data.copy(); col.objects.link(two); o.name = f'track_{side}_front'; two.name = f'track_{side}_rear'; base_objs.append(two)
        for q, front in ((o, True), (two, False)):
            bm = bmesh.new(); bm.from_mesh(q.data); w = q.matrix_world; bmesh.ops.delete(bm, geom=[f for f in bm.faces if ((w @ f.calc_center_median()).y > P.TRACK_SPLIT) != front], context='FACES'); bm.to_mesh(q.data); bm.free()
    o = O['hull']; two = o.copy(); two.data = o.data.copy(); col.objects.link(two); two.name = 'engine_deck'; base_objs.append(two)      # raised deck over the engine: closed blocks of their own inside the hull mesh
    for q, deck in ((o, False), (two, True)):
        bm = bmesh.new(); bm.from_mesh(q.data); w = q.matrix_world; R = w.to_3x3(); bmesh.ops.delete(bm, geom=[f for f in bm.faces if P.is_deck([w @ v.co for v in f.verts], (R @ f.normal).normalized()) != deck], context='FACES')
        e = {}
        for f in bm.faces:
            k = [tuple(round(c, 3) for c in w @ v.co) for v in f.verts]
            for a, b in zip(k, k[1:] + k[:1]): e[a, b] = e.get((a, b), 0) + 1; e[b, a] = e.get((b, a), 0) - 1
        if deck: assert len(bm.faces) == 34 and all(abs(p[1] - 1.469) < .002 for d, n in e.items() if n for p in d), 'the engine deck does not come off whole'      # the base model has no face where it meets the roof
        bm.to_mesh(q.data); bm.free()
    node = {'root': root, **{k: O[k] for k in ('turret', 'gun', 'tow_launcher', 'tow_doors')}}; bpy.context.view_layer.update(); colls = {None: bpy.data.collections.new('m2a4_parts'), **{k: bpy.data.collections.new('kit_' + k) for k in P.KITS}, 'damage': bpy.data.collections.new('damage')}
    for c in colls.values(): col.children.link(c)
    def empty(name, at, parent, c):
        e = O.new(name, None); e.parent = parent; e.empty_display_size = .1; c.objects.link(e); bpy.context.view_layer.update(); e.matrix_world = Matrix.Translation(at); bpy.context.view_layer.update(); return e
    holder = {}
    for k, n in P.KITS.items(): holder[k] = empty('kit_' + k, node[n].matrix_world.translation, node[n], colls[k])
    for k, (p, by, kit_) in P.PIVOT.items(): node[k] = empty(k, (p[0] + P.CX, p[1], p[2]), {**node, **{'kit_' + h: o for h, o in holder.items()}}[by], colls[kit_])
    for o, by in ((O['base_109'], node['civ']), (O['tow_doors'], O['tow_launcher'])):                # the viewer gets a real axis; the doors stay on the launcher when it swings up
        was = o.parent.matrix_world.copy(); o.parent = by; o.matrix_parent_inverse = by.matrix_world.inverted() @ was
    warn, tri = [], {None: sum(len(p.vertices) - 2 for o in base_objs for p in o.data.polygons)}; base_tri = tri[None]
    for q in P.PARTS:
        m = q['mesh']; par = node[q['node']] if q['kit'] in (None, 'damage') or q['node'] in P.PIVOT else holder[q['kit']]; inv = par.matrix_world.inverted()
        V = [Vector((v[0] + P.CX, v[1], v[2])) for v in m.V]; me = bpy.data.meshes.new(q['name']); me.from_pydata([inv @ v for v in V], [], [f for f, _ in m.F]); lay = me.uv_layers.new(name='UVMap').data; strip = {}
        for i, (f, t) in enumerate(m.F):
            c = [m.V[j] for j in f]
            strip[m.S.get(i, i)] = strip.get(m.S.get(i, i), 0) + sum(np.cross(c[j] - c[0], c[j + 1] - c[0]) for j in range(1, len(c) - 1))
        for p in me.polygons:
            t = m.F[p.index][1] or q['tone'] or ''; more = int(t) if t.lstrip('-').isdigit() else 0; t = '' if more else t; s = strip[m.S.get(p.index, p.index)]; nz = float(s[2] / (np.linalg.norm(s) or 1))
            at = pot(style.swatch(colour, t, style.lit(nz, colour) + q['step'] + more))      # a tag that is a number: tones up or down on top of the part's own step
            for li in p.loop_indices: lay[li].uv = at
            if p.area < 1e-6: warn.append(f"{q['name']}: zero-area face {p.index}")
        me.materials.append(mat); me.shade_flat()
        if q['smooth']: me.shade_smooth(); me.set_sharp_from_angle(angle=math.radians(q['smooth']))
        o = O.new(q['name'], me); assert o.name == q['name'], q['name']; o.parent = par; colls[q['kit']].objects.link(o)
        e = {}
        for f, _ in m.F:
            for a, b in zip(f, f[1:] + f[:1]): e[a, b] = e.get((a, b), 0) + 1
        bad = sum(1 for (a, b), k in e.items() if k > 1 or (b, a) not in e)
        if bad: warn.append(f"{q['name']}: {bad} open or badly wound edges")
        if m.volume() <= 0: warn.append(f"{q['name']}: inside out")
        tri[q['kit']] = tri.get(q['kit'], 0) + sum(len(f) - 2 for f, _ in m.F)
    # --- texture and material
    im = bpy.data.images.new('m2a4_' + colour, W, W, alpha=True); im.pixels.foreach_set((img[::-1].astype(np.float32) / 255).ravel()); im.filepath_raw = os.path.join(OUT, f'm2a4_{colour}.png'); im.file_format = 'PNG'; im.save(); im.pack()
    bs = nt.nodes['Principled BSDF']; bs.inputs['Roughness'].default_value = 1; bs.inputs['Metallic'].default_value = 0
    tx = nt.nodes.new('ShaderNodeTexImage'); tx.image = im; tx.interpolation = 'Closest'; nt.links.new(tx.outputs[0], bs.inputs['Base Color'])
    for m in [m for m in bpy.data.materials if m is not mat]: bpy.data.materials.remove(m)
    for i in [i for i in bpy.data.images if i is not im]: bpy.data.images.remove(i)
    # the base model must not have moved
    scene.frame_set(0); bpy.context.view_layer.update()
    for o in O:
        if 'base_node' in o: d = max(abs(a - b) for r, s in zip(o.matrix_world, rest[f"n{o['base_node']}"]) for a, b in zip(r, s)); assert d < 1e-4, (o.name, d)
    kit = {o for k in P.KITS for o in colls[k].objects}; broken = set(colls['damage'].objects); other = set(colls['brat_turret'].objects)
    for full in (False, True):
        for o in O: o.select_set(o not in broken and o not in other and (full or o not in kit))
        bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, f"m2a4_{colour}{'_full' if full else ''}.glb"), export_format='GLB', export_yup=True, use_selection=True, export_extras=True)
    for o in O: o.select_set(o in broken)
    bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, f'm2a4_{colour}_damage.glb'), export_format='GLB', export_yup=True, use_selection=True, export_extras=True, export_animations=False)
    for o in O: o.select_set(o in other and o.type == 'MESH')
    bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, f'm2a4_{colour}_brat_turret.glb'), export_format='GLB', export_yup=True, use_selection=True, export_extras=True, export_animations=False)
    for o in broken | other: o.hide_set(True); o.hide_render = True
    bpy.context.preferences.filepaths.save_version = 0; bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, f'm2a4_{colour}.blend'), compress=True)
    report[colour] = dict(texture=W, triangles_base_model=sum(d for d in [sum(doc['accessors'][q['indices']]['count'] // 3 for q in doc['meshes'][n['mesh']]['primitives']) for n in N if 'mesh' in n]),
                          triangles_kept_from_base=base_tri, triangles_new=tri[None] - base_tri, triangles_by_kit={k: tri[k] for k in P.KITS}, triangles_m2a4=tri[None], triangles_full=sum(v for k, v in tri.items() if k not in ('damage', 'brat_turret')), triangles_damage={o.name: sum(len(p.vertices) - 2 for p in o.data.polygons) for o in sorted(broken, key=lambda o: o.name)},
                          new_parts=sum(q['kit'] not in ('damage', 'brat_turret') for q in P.PARTS), warnings=warn)
    print('BUILT', colour, report[colour])


KIND = {i: k for i, k in enumerate(json.load(open(SRC))['nodes'])}; KIND = {i: n.get('name', '') for i, n in KIND.items()}
build(opt('--colour', 'tan'))
report['base_sha256'] = SHA; report['removed_base_nodes'] = P.REMOVE; report['damage'] = P.DAMAGE
report['pivots'] = {'turret': [-.285, -.034, 1.522], 'gun': [-.219, 1.142, 1.994], 'tow_launcher': [-1.051, .488, 2.258], 'ramp': [P.CX, -1.79, .38], **{k: [round(v[0] + P.CX, 4), v[1], v[2]] for k, (v, _, _) in P.PIVOT.items()}}
json.dump(report, open(os.path.join(OUT, 'report.json'), 'w'), indent=1)
