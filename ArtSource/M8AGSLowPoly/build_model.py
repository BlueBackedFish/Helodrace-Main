"""blender -b --factory-startup -P build_model.py     parts.py and parts_damage.py -> model/: one GLB per level, m8_damage.glb (broken parts, same axes, to be laid over it),
m8.blend with everything, the palette and report.json. 0.875 units to the metre like the other low-poly vehicles (../LowPolyPipeline/spec.json)."""
import json, os, sys
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE); sys.dont_write_bytecode = True
import bpy
import numpy as np
from mathutils import Matrix, Vector
import geom, style
import parts as P, parts_damage as D
K = .875; OUT = os.path.join(HERE, 'model'); os.makedirs(OUT, exist_ok=True); bpy.ops.wm.read_factory_settings(use_empty=True); O = bpy.data.objects; scene = bpy.context.scene
ALL = P.PARTS + D.BROKEN; paint = {p['name']: style.paint(p) for p in ALL}; colours = sorted({c for v in paint.values() for c in v}); W = 4 * len(colours); img = np.zeros((4, W, 4), np.float32); img[..., 3] = 1
for i, c in enumerate(colours): img[:, 4 * i:4 * i + 4, :3] = np.array(c) / 255
im = bpy.data.images.new('m8_palette', W, 4); im.pixels.foreach_set(img.ravel()); im.filepath_raw = os.path.join(OUT, 'm8_palette.png'); im.file_format = 'PNG'; im.save(); im.pack()
mat = bpy.data.materials.new('m8'); mat.use_nodes = True; nt = mat.node_tree; bs = nt.nodes['Principled BSDF']; bs.inputs['Roughness'].default_value = 1; tx = nt.nodes.new('ShaderNodeTexImage'); tx.image = im; tx.interpolation = 'Closest'; nt.links.new(tx.outputs[0], bs.inputs['Base Color'])
coll = {k: bpy.data.collections.new(n) for k, n in ((None, 'm8_parts'), ('l2', 'kit_l2'), ('l3', 'kit_l3'), ('damage', 'damage'))}
for c in coll.values(): scene.collection.children.link(c)
node = {'root': O.new('m8', None)}; at = {'root': np.zeros(3)}      # an axis is called <node>_axis: hatches and guns are names of parts
for n, (p, by) in P.NODE.items(): node[n] = O.new(n + '_axis', None); node[n].parent = node[by]; at[n] = np.array(p, float); node[n].location = (at[n] - at[by]) * K; node[n].empty_display_size = .1
for o in node.values(): coll[None].objects.link(o)
tri = {}
for p in ALL:
    m = p['mesh']; me = bpy.data.meshes.new(p['name']); F, C = [], []
    for (f, _), c in zip(m.F, paint[p['name']]):
        for t in geom.triangles([m.V[i] for i in f]) if len(f) > 4 else [range(len(f))]: F.append([f[i] for i in t]); C.append(c)
    me.from_pydata([Vector((v - at[p['node']]) * K) for v in m.V], [], F); uv = me.uv_layers.new(name='UVMap').data
    for q, c in zip(me.polygons, C):
        for i in q.loop_indices: uv[i].uv = ((4 * colours.index(c) + 2) / W, .5)
    me.materials.append(mat); me.shade_flat(); o = O.new(p['name'], me); assert o.name == p['name']; o.parent = node[p['node']]; coll[p['kit']].objects.link(o)
    if p['unit']: o['unit'] = p['unit']
    tri[p['name']] = sum(len(f) - 2 for f in F)
levels = {}
def export(name, names):
    for o in O: o.select_set(o.type == 'EMPTY' or o.name in names)
    bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, name + '.glb'), export_format='GLB', export_yup=True, use_selection=True, export_extras=True, export_animations=False)
for l in P.LEVELS: q = P.shown(l); levels[l] = dict(parts=len(q), triangles=sum(tri[p['name']] for p in q)); export('m8_' + l, {p['name'] for p in q})
export('m8_damage', {p['name'] for p in D.BROKEN})
for o in coll['damage'].objects: o.hide_set(True); o.hide_render = True
bpy.context.preferences.filepaths.save_version = 0; bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, 'm8.blend'), compress=True)
json.dump(dict(units_per_metre=K, metres_per_cell=1.34, levels=levels, colours=len(colours), pivots_metres={n: dict(at=p, carried_by=by) for n, (p, by) in P.NODE.items()}, damage={b: dict(instead_of=D.DAMAGE[b], triangles=tri[b]) for b in sorted(D.DAMAGE)}, components=D.COMPONENT, breaks=P.BREAKS, replaced_by_kit=P.INSTEAD), open(os.path.join(OUT, 'report.json'), 'w'), indent=1)
print('BUILT', levels, len(colours), 'colours')
