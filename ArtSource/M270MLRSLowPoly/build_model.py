"""blender -b --factory-startup -P build_model.py [-- out_dir]   Writes m270.glb (both pods), m270_empty.glb (both bays empty), .obj, .blend, .png and report.json."""
import json, os, sys
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
sys.dont_write_bytecode = True
import bpy
import numpy as np
from mathutils import Vector
import geom, style, bradley, himars
import parts as P

args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
OUT = os.path.abspath(args[0]) if args else os.path.join(HERE, 'model'); os.makedirs(OUT, exist_ok=True)
S, NAME = style.SCALE, 'm270'

# --- one tone per face, picked from the surface it belongs to
for part in P.PARTS:
    m = part['mesh']; strip = {}; nrm = []
    for fi, (f, _) in enumerate(m.F):
        q = [m.V[i] for i in f]; a = sum(np.cross(q[i] - q[0], q[i + 1] - q[0]) for i in range(1, len(q) - 1)); nrm.append(a); g = m.S.get(fi, fi); strip[g] = strip.get(g, 0) + a
    part['paint'] = []
    for fi, (_, tag) in enumerate(m.F): s = strip[m.S.get(fi, fi)]; part['paint'].append(style.paint(part, tag, s / (np.linalg.norm(s) or 1)))
colours = sorted({c for q in P.PARTS for c in q['paint']}); W = 32; assert len(colours) <= 64
img = np.zeros((W, W, 3), np.uint8); at = {}
for i, c in enumerate(colours): x, y = 4 * (i % 8), 4 * (i // 8); img[y:y + 4, x:x + 4] = c; at[c] = ((x + 2) / W, (y + 2) / W)

bpy.ops.wm.read_factory_settings(use_empty=True)
im = bpy.data.images.new(NAME, W, W); px = np.ones((W, W, 4), np.float32); px[..., :3] = img / 255.
im.pixels.foreach_set(px.ravel()); im.filepath_raw = os.path.join(OUT, NAME + '.png'); im.file_format = 'PNG'; im.save(); im.pack()
mat = bpy.data.materials.new(NAME); mat.use_nodes = True; nt = mat.node_tree
bs = nt.nodes['Principled BSDF']; bs.inputs['Roughness'].default_value = 1; bs.inputs['Metallic'].default_value = 0
tx = nt.nodes.new('ShaderNodeTexImage'); tx.image = im; tx.interpolation = 'Closest'; nt.links.new(tx.outputs[0], bs.inputs['Base Color'])
mat.use_backface_culling = True

# --- nodes
GROUPS = ('vehicle', 'pod_l', 'pod_r'); col = bpy.context.scene.collection; colls = {}
for k in GROUPS: colls[k] = bpy.data.collections.new(k); col.children.link(colls[k])
group = lambda k: k if k in GROUPS else 'vehicle'
root = bpy.data.objects.new(NAME, None); colls['vehicle'].objects.link(root); node = {}
todo = dict(P.NODES)
while todo:                                                        # parents first
    for k, (p, up) in list(todo.items()):
        if up and up not in node: continue
        e = bpy.data.objects.new(k, None); q = P.NODES[up][0] if up else (0, 0, 0); e.location = Vector([a - b for a, b in zip(p, q)]) * S; e.parent = node[up] if up else root
        e.empty_display_size = .2; colls[group(k)].objects.link(e); node[k] = e; del todo[k]

tris = dict.fromkeys(GROUPS, 0); src = dict.fromkeys(P.SRC, 0); warn = []; per = {}
for part in P.PARTS:
    m = part['mesh']; piv = np.array(P.NODES[part['node']][0], float)
    me = bpy.data.meshes.new(part['name']); me.from_pydata([tuple((v - piv) * S) for v in m.V], [], [f for f, _ in m.F]); uv = me.uv_layers.new(name='UVMap').data
    for poly in me.polygons:
        for li in poly.loop_indices: uv[li].uv = at[part['paint'][poly.index]]
        if poly.area < 1e-6: warn.append(f"{part['name']}: zero-area face {poly.index}")
    me.materials.append(mat); me.shade_flat()
    g = group(part['node']); o = bpy.data.objects.new(part['name'], me); o.parent = node[part['node']]; o['source'] = part['src']; colls[g].objects.link(o)
    t = sum(len(f) - 2 for f, _ in m.F); tris[g] += t; src[part['src']] += t; per[part['name']] = t
    e = {}
    for f, _ in m.F:
        for a, b in zip(f, f[1:] + f[:1]): e[a, b] = e.get((a, b), 0) + 1
    bad = sum(1 for (a, b), k in e.items() if e.get((b, a), 0) != k)
    if bad: warn.append(f"{part['name']}: {bad} open or badly wound edges")
    if m.volume() <= 0: warn.append(f"{part['name']}: inside out")
bpy.context.view_layer.update()
assert not [o.name for o in bpy.data.objects if '.0' in o.name], 'two parts share a name'
V = np.array([(o.matrix_world @ v.co)[:] for o in bpy.data.objects if o.type == 'MESH' and not o.name.startswith('antenna') for v in o.data.vertices]) / S
json.dump(dict(triangles=dict(m270=sum(tris.values()), m270_empty=tris['vehicle'], pod_each=tris['pod_l']), triangles_by_source=src, largest_parts=dict(sorted(per.items(), key=lambda q: -q[1])[:8]), parts=len(P.PARTS),
               texture=W, colours=len(colours), bounds_m_without_antennas=[V.min(0).round(3).tolist(), V.max(0).round(3).tolist()], track=dict(half_links_per_side=2 * P.LINKS, half_link_lengths_m=[round(float(P.a), 4), round(float(P.b), 4)], idler_y_m=round(float(P.IDLER), 4)),
               from_bradley=dict(file='../M2A4LowPoly/model/m2a4_tan.glb', sha256=bradley.SHA, nodes=bradley.USED), from_himars=himars.USED,
               pivots_m={k: [round(float(a), 4) for a in p] for k, (p, _) in P.NODES.items()}, parents={k: up for k, (_, up) in P.NODES.items()}, warnings=warn), open(os.path.join(OUT, 'report.json'), 'w'), indent=1)


def choose(*ks):
    for o in bpy.data.objects: o.select_set(False)
    for k in ks:
        for o in colls[k].objects: o.select_set(True)


for f, ks in ((NAME, GROUPS), (NAME + '_empty', ('vehicle',))):
    choose(*ks); bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, f + '.glb'), export_format='GLB', export_yup=True, use_selection=True, export_extras=True)
choose(*GROUPS); bpy.ops.wm.obj_export(filepath=os.path.join(OUT, NAME + '.obj'), export_selected_objects=True, export_materials=True, path_mode='STRIP', forward_axis='NEGATIVE_Z', up_axis='Y', export_triangulated_mesh=False)
bpy.context.preferences.filepaths.save_version = 0
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, NAME + '.blend'), compress=True)
print('BUILT', tris, src, 'parts', len(P.PARTS), 'warnings', warn)
