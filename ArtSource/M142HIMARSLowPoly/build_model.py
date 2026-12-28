"""blender -b --factory-startup -P build_model.py [-- out_dir]   Writes himars.glb (with pod), himars_empty.glb (pod bay empty), .obj, .blend,
.png and report.json. The environment variable HIMARS_SCHEME picks the paint (style.SCHEMES)."""
import json, os, sys
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
sys.dont_write_bytecode = True
import bpy
import numpy as np
from mathutils import Vector
import geom, style
import parts as P

args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
OUT = os.path.abspath(args[0]) if args else os.path.join(HERE, 'model'); os.makedirs(OUT, exist_ok=True)
S, PX, NAME = style.SCALE, style.PX, 'himars'

# --- one chart per face, on a texel grid shared by the whole truck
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
    if len({q for r in c['img'] for q in r}) == 1: c['flat'] = c['img'][0][0]            # one colour needs only one texel block
flat = sorted({c['flat'] for c in charts if 'flat' in c}); W = 64
while True:
    img = np.zeros((W, W, 3), np.uint8); fp = {}; ok = True; k = W // 4
    for i, col in enumerate(flat):
        fx, fy = 4 * (i % k), 4 * (i // k); fp[col] = (fx + 2, fy + 2); img[fy:fy + 4, fx:fx + 4] = col
    x, y, h = 0, 4 * -(-len(flat) // k), 0
    for c in sorted((c for c in charts if 'flat' not in c), key=lambda c: (-c['h'], -c['w'])):
        if c['w'] > W: ok = False; break
        if x + c['w'] > W: x = 0; y += h; h = 0
        if y + c['h'] > W: ok = False; break
        c['at'] = (x, y); img[y:y + c['h'], x:x + c['w']] = np.array(c['img'], np.uint8); x += c['w']; h = max(h, c['h'])
    if ok and y <= W: break
    W *= 2

bpy.ops.wm.read_factory_settings(use_empty=True)
im = bpy.data.images.new(NAME, W, W); px = np.ones((W, W, 4), np.float32); px[..., :3] = img / 255.
im.pixels.foreach_set(px.ravel()); im.filepath_raw = os.path.join(OUT, NAME + '.png'); im.file_format = 'PNG'; im.save(); im.pack()
mat = bpy.data.materials.new(NAME); mat.use_nodes = True; nt = mat.node_tree
bs = nt.nodes['Principled BSDF']; bs.inputs['Roughness'].default_value = 1; bs.inputs['Metallic'].default_value = 0
tx = nt.nodes.new('ShaderNodeTexImage'); tx.image = im; tx.interpolation = 'Closest'; nt.links.new(tx.outputs[0], bs.inputs['Base Color'])
mat.use_backface_culling = True

# --- nodes
col = bpy.context.scene.collection; colls = {}
for k in ('truck', 'pod'): colls[k] = bpy.data.collections.new(k); col.children.link(colls[k])
root = bpy.data.objects.new(NAME, None); colls['truck'].objects.link(root); node = {}
def inpod(k): return k == 'pod'


for k, (p, up) in P.NODES.items():
    e = bpy.data.objects.new(k, None); q = P.NODES[up][0] if up else (0, 0, 0)
    e.location = Vector([a - b for a, b in zip(p, q)]) * S; e.parent = node[up] if up else root; e.empty_display_size = .2
    colls['pod' if inpod(k) else 'truck'].objects.link(e); node[k] = e

byf = {(c['p'], c['f']): c for c in charts}; tris = {'truck': 0, 'pod': 0}; warn = []; per = {}
for pi, part in enumerate(P.PARTS):
    m = part['mesh']; piv = np.array(P.NODES[part['node']][0], float)
    me = bpy.data.meshes.new(part['name']); me.from_pydata([tuple((v - piv) * S) for v in m.V], [], [f for f, _ in m.F]); me.uv_layers.new(name='UVMap')
    for poly in me.polygons:
        c = byf[pi, poly.index]
        for li, q in zip(poly.loop_indices, c['uv']):
            if 'flat' in c: u, v = fp[c['flat']]
            else: u, v = c['at'][0] + 1 + q[0] - c['lo'][0], c['at'][1] + 1 + q[1] - c['lo'][1]
            me.uv_layers[0].data[li].uv = (u / W, v / W)
        if poly.area < 1e-6: warn.append(f"{part['name']}: zero-area face {poly.index}")
    me.materials.append(mat); me.shade_flat()
    g = 'pod' if inpod(part['node']) else 'truck'; o = bpy.data.objects.new(part['name'], me); o.parent = node[part['node']]; colls[g].objects.link(o)
    t = sum(len(f) - 2 for f, _ in m.F); tris[g] += t; per[part['name']] = t
    e = {}
    for f, _ in m.F:
        for a, b in zip(f, f[1:] + f[:1]): e[a, b] = e.get((a, b), 0) + 1
    bad = sum(1 for (a, b), k in e.items() if k > 1 or (b, a) not in e)
    if bad: warn.append(f"{part['name']}: {bad} open or badly wound edges")
    if m.volume() <= 0: warn.append(f"{part['name']}: inside out")
bpy.context.view_layer.update()
assert not [o.name for o in bpy.data.objects if '.0' in o.name], 'two parts share a name'
V = np.array([(o.matrix_world @ v.co)[:] for o in bpy.data.objects if o.type == 'MESH' for v in o.data.vertices])
json.dump(dict(triangles={'himars': tris['truck'] + tris['pod'], 'himars_empty': tris['truck'], 'pod': tris['pod']}, largest_parts=dict(sorted(per.items(), key=lambda q: -q[1])[:8]), parts=len(P.PARTS), scheme=style.SCHEME,
               texture=W, colours=len(flat), bounds_units=[V.min(0).round(3).tolist(), V.max(0).round(3).tolist()], pivots_m={k: [round(float(a), 4) for a in p] for k, (p, _) in P.NODES.items()},
               parents={k: up for k, (_, up) in P.NODES.items()}, warnings=warn), open(os.path.join(OUT, 'report.json'), 'w'), indent=1)


def choose(*ks):
    for o in bpy.data.objects: o.select_set(False)
    for k in ks:
        for o in colls[k].objects: o.select_set(True)


for f, ks in ((NAME, ('truck', 'pod')), (NAME + '_empty', ('truck',))):
    choose(*ks); bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, f + '.glb'), export_format='GLB', export_yup=True, use_selection=True)
choose('truck', 'pod'); bpy.ops.wm.obj_export(filepath=os.path.join(OUT, NAME + '.obj'), export_selected_objects=True, export_materials=True, path_mode='STRIP', forward_axis='NEGATIVE_Z', up_axis='Y', export_triangulated_mesh=False)
bpy.context.preferences.filepaths.save_version = 0
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, NAME + '.blend'), compress=True)
print('BUILT', tris, 'parts', len(P.PARTS), 'tex', W, 'warnings', warn)
