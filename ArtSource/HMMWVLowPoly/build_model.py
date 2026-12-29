"""blender -b --factory-startup -P build_model.py [-- out_dir]   Writes model/hmmwv_<variant>_<scheme>.glb, .obj, .blend, one texture per scheme and report.json"""
import json, os, sys
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
sys.dont_write_bytecode = True
import bpy
import numpy as np
from mathutils import Vector
import geom, style
import parts as P

args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
OUT = args[0] if args else os.path.join(HERE, 'model'); os.makedirs(OUT, exist_ok=True)
S, PX = style.SCALE, style.PX
KITS = ('top', 'doors', 'guard', 'rear_seats', 'rigid_doors', 'rear_doors', 'crew', 'short_cab', 'avenger', 'losat', 'm1151', 'gpk', 'gun_shield', 'gun_m2', 'gun_mk19', 'gun_m240', 'gun_tow', 'crows')      # what can be taken off; everything else is the common vehicle
VARIANTS = {'soft': ('top', 'doors', 'guard', 'rear_seats'), 'open': ('guard', 'rear_seats'),
            'crew': ('guard', 'rear_seats', 'rigid_doors', 'rear_doors', 'crew'), 'avenger': ('guard', 'rigid_doors', 'short_cab', 'avenger'),
            'losat': ('rear_seats', 'rigid_doors', 'rear_doors', 'losat'),
            **{f'm1151_{g}': ('rear_seats', 'm1151', 'gpk', 'gun_shield', f'gun_{g}') for g in ('m2', 'mk19', 'm240')}, 'm1151_tow': ('rear_seats', 'm1151', 'gpk', 'gun_tow'), 'm1151_crows': ('rear_seats', 'm1151', 'crows')}
PROPOSALS = ('soft', 'open')                                        # variants that also exist in the colours that were not chosen

# --- one chart per face, on a texel grid shared by the whole vehicle
charts = []
for pi, part in enumerate(P.PARTS):
    m = part['mesh']; strip = {}
    for fi, g in m.S.items():
        q = [m.V[i] for i in m.F[fi][0]]; strip[g] = strip.get(g, 0) + sum(np.cross(q[i] - q[0], q[i + 1] - q[0]) for i in range(1, len(q) - 1))
    for fi, (f, tag) in enumerate(m.F):
        pts = [m.V[i] for i in f]; n = geom.newell(pts)
        a = np.array((0, 1., 0)) if abs(n[1]) < .75 else np.array((1., 0, 0))
        u = a - n * a.dot(n); u /= np.linalg.norm(u); v = np.cross(n, u)
        if (abs(v[2]) > .3 and v[2] < 0) or (abs(v[2]) <= .3 and v[0] < 0): v = -v
        uv = np.array([(p.dot(u) / PX, p.dot(v) / PX) for p in pts]); lo = np.floor(uv.min(0) + 1e-3); hi = np.maximum(np.ceil(uv.max(0) - 1e-3), lo + 1)
        o = sum(pts) / len(pts); o = o - u * o.dot(u) - v * o.dot(v)
        charts.append(dict(p=pi, f=fi, uv=uv, lo=lo, w=int(hi[0] - lo[0]) + 2, h=int(hi[1] - lo[1]) + 2, u=u, v=v, o=o, n=n, tag=tag, s=strip[m.S[fi]] / (np.linalg.norm(strip[m.S[fi]]) or 1) if fi in m.S else n))
for c in charts:
    part = P.PARTS[c['p']]
    c['img'] = [[style.paint(part, c['tag'], c['o'] + c['u'] * (c['lo'][0] + i - .5) * PX + c['v'] * (c['lo'][1] + j - .5) * PX, c['n'], c['s']) for i in range(c['w'])] for j in range(c['h'])]
    # single-colour charts only need one texel block
    if len({q for r in c['img'] for q in r}) == 1: c['flat'] = c['img'][0][0]
keys = sorted({c['flat'] for c in charts if 'flat' in c}); W = 256
while True:                                                              # the layout holds (ramp, step), so every scheme fits the same UVs
    page = np.empty((W, W), object); page.fill(None); fp = {}; x = h = 0; y = 4; ok = 4 * len(keys) <= W
    for i, k in enumerate(keys):
        fp[k] = (4 * i + 2, 2)
        for r in range(4):
            for q in range(4): page[r, 4 * i + q] = k
    for c in sorted((c for c in charts if 'flat' not in c), key=lambda c: (-c['h'], -c['w'])):
        if x + c['w'] > W: x = 0; y += h; h = 0
        if c['w'] > W or y + c['h'] > W: ok = False; break
        c['at'] = (x, y)
        for r in range(c['h']):
            for q in range(c['w']): page[y + r, x + q] = c['img'][r][q]
        x += c['w']; h = max(h, c['h'])
    if ok: break
    W *= 2

bpy.ops.wm.read_factory_settings(use_empty=True)
images = {}
for name, pal in style.SCHEMES.items():
    px = np.ones((W, W, 4), np.float32); px[..., :3] = [[[v / 255 for v in pal[k[0]][k[1]]] if k else (0, 0, 0) for k in row] for row in page]
    im = images[name] = bpy.data.images.new(f'hmmwv_{name}', W, W); im.pixels.foreach_set(px.ravel()); im.filepath_raw = os.path.join(OUT, f'hmmwv_{name}.png'); im.file_format = 'PNG'; im.save(); im.pack(); im.use_fake_user = True
mat = bpy.data.materials.new('hmmwv'); mat.use_nodes = True; nt = mat.node_tree
bs = nt.nodes['Principled BSDF']; bs.inputs['Roughness'].default_value = 1; bs.inputs['Metallic'].default_value = 0
tx = nt.nodes.new('ShaderNodeTexImage'); tx.image = images[style.DEFAULT]; tx.interpolation = 'Closest'; nt.links.new(tx.outputs[0], bs.inputs['Base Color'])
mat.use_backface_culling = True

col = bpy.context.scene.collection; root = bpy.data.objects.new('hmmwv', None); col.objects.link(root); node = {}
for k, p in P.PIVOT.items():
    up = P.PARENT.get(k); e = bpy.data.objects.new(k, None); e.location = Vector(np.array(p) - np.array(P.PIVOT[up] if up else (0, 0, 0))) * S
    e.parent = node[up] if up else root; e.empty_display_size = .2; col.objects.link(e); node[k] = e
colls = {}
for k in (None, *KITS): colls[k] = bpy.data.collections.new(k or 'vehicle'); col.children.link(colls[k])
byf = {(c['p'], c['f']): c for c in charts}; count = {}; rep = dict.fromkeys(colls, 0); warn = []; limit = json.load(open(os.path.join(HERE, '..', 'LowPolyPipeline', 'spec.json')))['limits']
for pi, part in enumerate(P.PARTS):
    m = part['mesh']; o = np.array(P.PIVOT[part['node']], float); name = part['name']
    me = bpy.data.meshes.new(name); me.from_pydata([tuple((v - o) * S) for v in m.V], [], [f for f, _ in m.F]); me.uv_layers.new(name='UVMap')
    for poly in me.polygons:
        c = byf[pi, poly.index]
        for li, q in zip(poly.loop_indices, c['uv']):
            u, v = fp[c['flat']] if 'flat' in c else (c['at'][0] + 1 + q[0] - c['lo'][0], c['at'][1] + 1 + q[1] - c['lo'][1])
            me.uv_layers[0].data[li].uv = (u / W, v / W)
        if poly.area < 1e-6: warn.append(f'{name}: zero-area face {poly.index}')
    me.materials.append(mat); me.shade_flat()
    ob = bpy.data.objects.new(name, me); ob.parent = node[part['node']]; colls[part['kit']].objects.link(ob)
    t = count[name] = sum(len(f) - 2 for f, _ in m.F); rep[part['kit']] += t; e = {}
    for f, _ in m.F:
        for a, b in zip(f, f[1:] + f[:1]): e[a, b] = e.get((a, b), 0) + 1
    bad = sum(1 for (a, b), k in e.items() if k > 1 or (b, a) not in e)
    if bad: warn.append(f'{name}: {bad} open or badly wound edges')
    if m.volume() <= 0: warn.append(f'{name}: inside out')
    if t > limit['triangles_per_part']: warn.append(f'{name}: {t} triangles')
assert not (d := [o.name for o in bpy.data.objects if '.0' in o.name]), d
bpy.context.view_layer.update()
V = np.array([(o.matrix_world @ v.co)[:] for o in bpy.data.objects if o.type == 'MESH' for v in o.data.vertices])
loads = {k: rep[None] + sum(rep[w] for w in ws) for k, ws in VARIANTS.items()}
if max(loads.values()) > limit['triangles_per_vehicle']: warn.append('too many triangles')
json.dump(dict(triangles_by_variant=loads, kits_by_variant=VARIANTS, triangles_by_kit={k: rep[k] for k in KITS}, heaviest_part=max(count.items(), key=lambda q: q[1]), parts=len(P.PARTS), texture=W, bounds_units=[V.min(0).round(3).tolist(), V.max(0).round(3).tolist()],
               pivots_m=P.PIVOT, parents=P.PARENT, warnings=warn), open(os.path.join(OUT, 'report.json'), 'w'), indent=1)


def choose(ws):
    for o in bpy.data.objects: o.select_set(False)
    on = [*colls[None].objects, *(o for w in ws for o in colls[w].objects)]
    for o in [root, *(e for k, e in node.items() if k == 'hull' or any(o in on for o in e.children_recursive)), *on]: o.select_set(True)


for scheme, im in images.items():
    tx.image = im
    for k, ws in VARIANTS.items():
        if scheme != style.DEFAULT and k not in PROPOSALS: continue
        choose(ws); bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, f'hmmwv_{k}_{scheme}.glb'), export_format='GLB', export_yup=True, use_selection=True)
tx.image = images[style.DEFAULT]; choose(VARIANTS['soft'])
bpy.ops.wm.obj_export(filepath=os.path.join(OUT, 'hmmwv.obj'), export_selected_objects=True, export_materials=True, path_mode='STRIP', forward_axis='NEGATIVE_Z', up_axis='Y', export_triangulated_mesh=False)
bpy.context.preferences.filepaths.save_version = 0
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, 'hmmwv.blend'), compress=True)
print('BUILT', loads, 'parts', len(P.PARTS), 'tex', W, 'heaviest', max(count.items(), key=lambda q: q[1]), 'warnings', warn)
