"""blender -b --factory-startup -P build_model.py [-- out_dir]   Writes model/rah66*.glb, .obj, .blend, .png and report.json."""
import json, math, os, sys
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE); sys.dont_write_bytecode = True
import bpy
import numpy as np
from mathutils import Matrix, Vector
import style, parts as P

args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
OUT = args[0] if args else os.path.join(HERE, 'model'); os.makedirs(OUT, exist_ok=True); S = style.SCALE
bpy.ops.wm.read_factory_settings(use_empty=True); col = bpy.context.scene.collection
# every face has one colour: the texture is a row of 4 px blocks
used = sorted({style.paint(p, t) for p in P.PARTS for _, t in p['mesh'].F}); W = 128; img = np.zeros((W, W, 3), np.uint8); at = {}
for i, c in enumerate(used): x, y = i % 32 * 4, i // 32 * 4; img[y:y + 4, x:x + 4] = c; at[c] = ((x + 2) / W, (y + 2) / W)
im = bpy.data.images.new('rah66', W, W); px = np.ones((W, W, 4), np.float32); px[..., :3] = img / 255.
im.pixels.foreach_set(px.ravel()); im.filepath_raw = os.path.join(OUT, 'rah66.png'); im.file_format = 'PNG'; im.save(); im.pack()
mat = bpy.data.materials.new('rah66'); mat.use_nodes = True; nt = mat.node_tree; bs = nt.nodes['Principled BSDF']; bs.inputs['Roughness'].default_value = 1; bs.inputs['Metallic'].default_value = 0
tx = nt.nodes.new('ShaderNodeTexImage'); tx.image = im; tx.interpolation = 'Closest'; nt.links.new(tx.outputs[0], bs.inputs['Base Color']); mat.use_backface_culling = True

root = bpy.data.objects.new('rah66', None); col.objects.link(root); node, rest = {}, {}
for k, p in P.PIVOT.items():
    ax, deg = P.BASE.get(k, ('x', 0)); rest[k] = Matrix.Translation(Vector(p)) @ Matrix.Rotation(math.radians(deg), 4, ax.upper())
    e = bpy.data.objects.new(k, None); e.empty_display_size = .2; col.objects.link(e); node[k] = e
for k, e in node.items():
    up = P.PARENT.get(k); m = (rest[up].inverted() if up else Matrix()) @ rest[k]; e.parent = node[up] if up else root; e.location = m.to_translation() * S; e.rotation_euler = m.to_euler()
colls = {}
for w in (None, 'efams', 'radar'): colls[w] = bpy.data.collections.new(w or 'airframe'); col.children.link(colls[w])
for sd, k in ((1, 'r'), (-1, 'l')):
    for n, nd, p, deg in P.MOUNTS:
        e = bpy.data.objects.new(f'hellfire_{n}_{k}', None); e.empty_display_size = .1; nd += '_' + k
        m = rest[nd].inverted() @ Matrix.Translation(Vector((sd * p[0], p[1], p[2]))) @ Matrix.Rotation(math.radians(deg), 4, 'X'); e.parent = node[nd]; e.location = m.to_translation() * S; e.rotation_euler = m.to_euler()
        colls['efams' if nd.startswith('efams') else None].objects.link(e)
rep, warn = {}, []
for part in P.PARTS:
    m = part['mesh']; inv = rest[part['node']].inverted(); me = bpy.data.meshes.new(part['name'])
    me.from_pydata([(inv @ Vector(v)) * S for v in m.V], [], [f for f, _ in m.F]); me.uv_layers.new(name='UVMap')
    for poly in me.polygons:
        for li in poly.loop_indices: me.uv_layers[0].data[li].uv = at[style.paint(part, m.F[poly.index][1])]
        if poly.area < 1e-6: warn.append(f"{part['name']}: zero-area face {poly.index}")
    me.materials.append(mat); me.shade_flat(); o = bpy.data.objects.new(part['name'], me); o.parent = node[part['node']]; colls[part['kit']].objects.link(o)
    rep[part['kit']] = rep.get(part['kit'], 0) + sum(len(f) - 2 for f, _ in m.F); e = {}
    for f, _ in m.F:
        for a, b in zip(f, f[1:] + f[:1]): e[a, b] = e.get((a, b), 0) + 1
    bad = sum(1 for (a, b), n in e.items() if n > 1 or (b, a) not in e)
    if bad: warn.append(f"{part['name']}: {bad} open or badly wound edges")
    if m.volume() <= 0: warn.append(f"{part['name']}: inside out")
bpy.context.view_layer.update()
V = np.array([(o.matrix_world @ v.co)[:] for o in bpy.data.objects if o.type == 'MESH' for v in o.data.vertices])
SETS = {'': (), '_efams': ('efams',), '_efams_radar': ('efams', 'radar')}
json.dump(dict(triangles={'rah66' + k: rep[None] + sum(rep[w] for w in ws) for k, ws in SETS.items()}, parts=len(P.PARTS), colours=len(used), bounds_units=[V.min(0).round(3).tolist(), V.max(0).round(3).tolist()], pivots_m=P.PIVOT,
               mounts_m={n: [round(float(q), 3) for q in p] for n, _, p, _ in P.MOUNTS}, warnings=warn), open(os.path.join(OUT, 'report.json'), 'w'), indent=1)
assert not [o.name for o in bpy.data.objects if '.0' in o.name], 'two parts share a name'


def choose(ws):
    for o in bpy.data.objects: o.select_set(False)
    for o in [root, *(e for k, e in node.items() if 'efams' in ws or not k.startswith('efams')), *colls[None].objects, *(o for w in ws for o in colls[w].objects)]: o.select_set(True)


for k, ws in SETS.items(): choose(ws); bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, f'rah66{k}.glb'), export_format='GLB', export_yup=True, use_selection=True)
choose(('efams',)); bpy.ops.wm.obj_export(filepath=os.path.join(OUT, 'rah66.obj'), export_selected_objects=True, export_materials=True, path_mode='STRIP', forward_axis='NEGATIVE_Z', up_axis='Y', export_triangulated_mesh=False)
colls['radar'].hide_viewport = colls['radar'].hide_render = True; bpy.context.preferences.filepaths.save_version = 0
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, 'rah66.blend'), compress=True)
print('BUILT', rep, 'parts', len(P.PARTS), 'colours', len(used), 'warnings', warn)
