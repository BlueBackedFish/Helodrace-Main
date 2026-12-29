"""blender -b --factory-startup -P build_model.py [-- out_dir]   Writes model/m163.glb, m163_damage.glb (the broken parts alone, on the same nodes), .obj, .blend, .png and report.json. After ../M113A3LowPoly/build_model.py."""
import json, math, os, sys
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
sys.dont_write_bytecode = True
import bpy
import numpy as np
from mathutils import Matrix, Vector
import shapes
from shapes import geom, style
import parts as P, damage as D

args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
OUT = args[0] if args else os.path.join(HERE, 'model'); os.makedirs(OUT, exist_ok=True)
S, PX, NAME, ALL = style.SCALE, style.PX, 'm163', P.PARTS + D.BROKEN

# --- one chart per face, on a texel grid shared by the whole vehicle
charts = []
for pi, part in enumerate(ALL):
    m = part['mesh']
    for fi, (f, tag) in enumerate(m.F):
        pts = [m.V[i] for i in f]; n = geom.newell(pts)
        a = np.array((0, 1., 0)) if abs(n[1]) < .75 else np.array((1., 0, 0))
        u = a - n * a.dot(n); u /= np.linalg.norm(u); v = np.cross(n, u)
        if (abs(v[2]) > .3 and v[2] < 0) or (abs(v[2]) <= .3 and v[0] < 0): v = -v
        uv = np.array([(p.dot(u) / PX, p.dot(v) / PX) for p in pts]); lo = np.floor(uv.min(0) + 1e-3); hi = np.maximum(np.ceil(uv.max(0) - 1e-3), lo + 1)
        o = sum(pts) / len(pts); o = o - u * o.dot(u) - v * o.dot(v)
        c = dict(p=pi, f=fi, uv=uv, lo=lo, w=int(hi[0] - lo[0]) + 2, h=int(hi[1] - lo[1]) + 2)
        c['img'] = [[shapes.paint(part, tag, o + u * (lo[0] + i - .5) * PX + v * (lo[1] + j - .5) * PX, n) for i in range(c['w'])] for j in range(c['h'])]
        if len({q for r in c['img'] for q in r}) == 1: c['flat'] = c['img'][0][0]          # one colour needs one texel block
        charts.append(c)
flat = sorted({c['flat'] for c in charts if 'flat' in c})
W = 128
while True:
    img = np.zeros((W, W, 3), np.uint8); fp = {}; x = y = h = 0; ok = 4 * len(flat) <= W
    for i, col in enumerate(flat if ok else ()):
        fp[col] = (4 * i + 2, 2); img[0:4, 4 * i:4 * i + 4] = col
    y = 4
    for c in sorted((c for c in charts if 'flat' not in c), key=lambda c: (-c['h'], -c['w'])):
        if c['w'] > W: ok = False; break
        if x + c['w'] > W: x = 0; y += h; h = 0
        if y + c['h'] > W: ok = False; break
        c['at'] = (x, y); img[y:y + c['h'], x:x + c['w']] = np.array(c['img'], np.uint8); x += c['w']; h = max(h, c['h'])
    if ok: break
    W *= 2

bpy.ops.wm.read_factory_settings(use_empty=True)
im = bpy.data.images.new(NAME, W, W); px = np.ones((W, W, 4), np.float32); px[..., :3] = img / 255.
im.pixels.foreach_set(px.ravel()); im.filepath_raw = os.path.join(OUT, NAME + '.png'); im.file_format = 'PNG'; im.save(); im.pack()
mat = bpy.data.materials.new(NAME); mat.use_nodes = True; nt = mat.node_tree
bs = nt.nodes['Principled BSDF']; bs.inputs['Roughness'].default_value = 1; bs.inputs['Metallic'].default_value = 0
tx = nt.nodes.new('ShaderNodeTexImage'); tx.image = im; tx.interpolation = 'Closest'; nt.links.new(tx.outputs[0], bs.inputs['Base Color'])
mat.use_backface_culling = True

# --- moving groups; a node's own axes are the hinge or axle it turns about
col = bpy.context.scene.collection
root = bpy.data.objects.new(NAME, None); col.objects.link(root); node, world = {}, {}
for k, (parent, p, turn, _) in P.NODE.items():
    world[k] = Matrix.Translation(Vector(p) * S) @ (Matrix.Rotation(math.radians(turn[1]), 4, turn[0].upper()) if turn else Matrix())
    e = bpy.data.objects.new(k, None); e.empty_display_size = .2; e.parent = node[parent] if parent else root; col.objects.link(e); node[k] = e
    e.matrix_basis = (world[parent].inverted() if parent else Matrix()) @ world[k]
kits = {None: bpy.data.collections.new('vehicle'), 'damage': bpy.data.collections.new('damage')}
for c in kits.values(): col.children.link(c)
byf = {(c['p'], c['f']): c for c in charts}; rep = dict.fromkeys(kits, 0); warn = []; most = (0, '')
for pi, part in enumerate(ALL):
    m = part['mesh']; back = world[part['node']].inverted()
    me = bpy.data.meshes.new(part['name']); me.from_pydata([(back @ (Vector(v) * S))[:] for v in m.V], [], [f for f, _ in m.F]); me.uv_layers.new(name='UVMap')
    for poly in me.polygons:
        c = byf[pi, poly.index]
        for li, q in zip(poly.loop_indices, c['uv']):
            if 'flat' in c: u, v = fp[c['flat']]
            else: u, v = c['at'][0] + 1 + q[0] - c['lo'][0], c['at'][1] + 1 + q[1] - c['lo'][1]
            me.uv_layers[0].data[li].uv = (u / W, v / W)
        if poly.area < 1e-7: warn.append(f"{part['name']}: zero-area face {poly.index}")
    me.materials.append(mat); me.shade_flat()
    o = bpy.data.objects.new(part['name'], me); o.parent = node[part['node']]; kits[part['kit']].objects.link(o)
    t = sum(len(f) - 2 for f, _ in m.F); rep[part['kit']] += t; most = max(most, (t, part['name']))
    if t > 400: warn.append(f"{part['name']}: {t} triangles")
    e = {}
    for f, _ in m.F:
        for a, b in zip(f, f[1:] + f[:1]): e[a, b] = e.get((a, b), 0) + 1
    bad = sum(1 for (a, b), k in e.items() if k > 1 or (b, a) not in e)
    if bad: warn.append(f"{part['name']}: {bad} open or badly wound edges")
    # every closed shell of a part must face outward on its own
    up = list(range(len(m.V)))
    def find(i):
        while up[i] != i: up[i] = up[up[i]]; i = up[i]
        return i
    for f, _ in m.F:
        for i in f[1:]: up[find(i)] = find(f[0])
    vol = {}
    for f, _ in m.F:
        for i in range(1, len(f) - 1): vol[find(f[0])] = vol.get(find(f[0]), 0) + np.dot(m.V[f[0]], np.cross(m.V[f[i]], m.V[f[i + 1]]))
    if min(vol.values()) <= 0: warn.append(f"{part['name']}: a shell is inside out")
bpy.context.view_layer.update()
V = np.array([(o.matrix_world @ v.co)[:] for o in bpy.data.objects if o.type == 'MESH' and o.name not in P.WIRES and o.name in kits[None].objects for v in o.data.vertices])
json.dump(dict(triangles={'m163': rep[None], 'broken parts': rep['damage']}, largest_part=most, parts=len(P.PARTS), broken_parts={b['name']: list(D.DAMAGE[b['name']]) for b in D.BROKEN}, units={u: [p['name'] for p in P.PARTS if p['unit'] == u] for u in D.COMPONENT}, texture=W, colours=len({q for c in charts for r in c['img'] for q in r}),
               bounds_m_without_aerials=[(V.min(0) / S).round(3).tolist(), (V.max(0) / S).round(3).tolist()], nodes={k: dict(parent=n[0], pivot_m=n[1], frame=n[2], moves_about=n[3]) for k, n in P.NODE.items()}, warnings=warn), open(os.path.join(OUT, 'report.json'), 'w'), indent=1)


def choose(kit):
    for o in bpy.data.objects: o.select_set(o.type == 'EMPTY' or o.name in kits[kit].objects)


for kit, f in ((None, NAME), ('damage', NAME + '_damage')):
    choose(kit); bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, f + '.glb'), export_format='GLB', export_yup=True, use_selection=True)
choose(None); bpy.ops.wm.obj_export(filepath=os.path.join(OUT, NAME + '.obj'), export_selected_objects=True, export_materials=True, path_mode='STRIP', forward_axis='NEGATIVE_Z', up_axis='Y', export_triangulated_mesh=False)
bpy.context.preferences.filepaths.save_version = 0; kits['damage'].hide_viewport = kits['damage'].hide_render = True
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, NAME + '.blend'), compress=True)
assert not [o.name for o in bpy.data.objects if '.0' in o.name], 'two parts share a name'
print('BUILT', rep, 'parts', len(ALL), 'tex', W, 'warnings', warn)
