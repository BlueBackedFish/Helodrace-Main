"""blender -b --factory-startup -P build_model.py     parts.py and parts_damage.py -> model/: one GLB per level, m8_damage.glb (broken parts, same axes, to be laid over it),
m8.blend with everything, one GLB per wreck (two nodes, wreck_hull and wreck_turret, as they lie), the palettes and report.json. 0.875 units to the metre like the other low-poly vehicles (../LowPolyPipeline/spec.json)."""
import json, os, sys
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE); sys.dont_write_bytecode = True
import bpy
import numpy as np
from mathutils import Matrix, Vector
import geom, style
import parts as P, parts_damage as D, parts_wreck as W
K = .875; OUT = os.path.join(HERE, 'model'); os.makedirs(OUT, exist_ok=True); bpy.ops.wm.read_factory_settings(use_empty=True); O = bpy.data.objects; scene = bpy.context.scene
ALL = P.PARTS + D.BROKEN; paint = {p['name']: style.paint(p) for p in ALL}
def material(name, paint):
    """One texture of colour swatches. -> material, place of each colour on it"""
    colours = sorted({c for v in paint.values() for c in v}); w = 4 * len(colours); img = np.zeros((4, w, 4), np.float32); img[..., 3] = 1
    for i, c in enumerate(colours): img[:, 4 * i:4 * i + 4, :3] = np.array(c) / 255
    im = bpy.data.images.new(name + '_palette', w, 4); im.pixels.foreach_set(img.ravel()); im.filepath_raw = os.path.join(OUT, name + '_palette.png'); im.file_format = 'PNG'; im.save(); im.pack()
    mat = bpy.data.materials.new(name); mat.use_nodes = True; nt = mat.node_tree; bs = nt.nodes['Principled BSDF']; bs.inputs['Roughness'].default_value = 1; tx = nt.nodes.new('ShaderNodeTexImage'); tx.image = im; tx.interpolation = 'Closest'; nt.links.new(tx.outputs[0], bs.inputs['Base Color']); return mat, {c: ((4 * i + 2) / w, .5) for i, c in enumerate(colours)}
def build(p, colour, mat, spot, parent, origin, where):
    m = p['mesh']; me = bpy.data.meshes.new(p['name']); F, C = [], []
    for (f, _), c in zip(m.F, colour):
        for t in geom.triangles([m.V[i] for i in f]) if len(f) > 4 else [range(len(f))]: F.append([f[i] for i in t]); C.append(c)
    me.from_pydata([Vector((v - origin) * K) for v in m.V], [], F); uv = me.uv_layers.new(name='UVMap').data
    for q, c in zip(me.polygons, C):
        for i in q.loop_indices: uv[i].uv = spot[c]
    me.materials.append(mat); me.shade_flat(); o = O.new(p['name'], me); assert o.name == p['name']; o.parent = parent; where.objects.link(o)
    if p['unit']: o['unit'] = p['unit']
    return sum(len(f) - 2 for f in F)
mat, spot = material('m8', paint)
coll = {k: bpy.data.collections.new(n) for k, n in ((None, 'm8_parts'), ('l3', 'kit_l3'), ('damage', 'damage'))}
for c in coll.values(): scene.collection.children.link(c)
node = {'root': O.new('m8', None)}; at = {'root': np.zeros(3)}      # an axis is called <node>_axis: hatches and guns are names of parts
for n, (p, by) in P.NODE.items(): node[n] = O.new(n + '_axis', None); node[n].parent = node[by]; at[n] = np.array(p, float); node[n].location = (at[n] - at[by]) * K; node[n].empty_display_size = .1
for o in node.values(): coll[None].objects.link(o)
tri = {}
for p in ALL:
    tri[p['name']] = build(p, paint[p['name']], mat, spot, node[p['node']], at[p['node']], coll[p['kit']])
levels = {}
def export(name, names):
    for o in O: o.select_set(o.type == 'EMPTY' or o.name in names)
    bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, name + '.glb'), export_format='GLB', export_yup=True, use_selection=True, export_extras=True, export_animations=False)
for l in P.LEVELS: q = P.shown(l); levels[l] = dict(parts=len(q), triangles=sum(tri[p['name']] for p in q)); export('m8_' + l, {p['name'] for p in q})
export('m8_damage', {p['name'] for p in D.BROKEN})
for o in coll['damage'].objects: o.hide_set(True); o.hide_render = True
bpy.context.preferences.filepaths.save_version = 0; bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, 'm8.blend'), compress=True)
wrecks = {}
for l in P.LEVELS:
    for s in W.STATES:                                            # in a file of its own each: their parts have the names of the whole ones
        bpy.ops.wm.read_factory_settings(use_empty=True); O = bpy.data.objects; ps, info = W.wreck(l, s); c = {p['name']: style.paint(p) for p in ps}; m, where = material('m8_wreck', c); here = bpy.context.scene.collection; n = {k: O.new(k, None) for k in ('wreck_hull', 'wreck_turret')}; o = np.array(info['pivot'])
        for e in n.values(): here.objects.link(e)
        n['wreck_turret'].location = o * K; t = sum(build(p, c[p['name']], m, where, n['wreck_turret' if p['turret'] else 'wreck_hull'], o if p['turret'] else np.zeros(3), here) for p in ps); wrecks[f'{l}_{s}'] = dict(info, parts=len(ps), triangles=t, not_there=W.GONE[s] + (W.LOST[s] if l != 'level1' else [])); export(f'm8_{l}_{s}', {p['name'] for p in ps})
os.remove(os.path.join(OUT, 'm8_wreck_palette.png'))                # packed into the GLBs
json.dump(dict(units_per_metre=K, metres_per_cell=1.34, levels=levels, wrecks=wrecks, colours=len(spot), pivots_metres={n: dict(at=p, carried_by=by) for n, (p, by) in P.NODE.items()}, damage={b: dict(instead_of=D.DAMAGE[b], triangles=tri[b]) for b in sorted(D.DAMAGE)}, components=D.COMPONENT, breaks=P.BREAKS, replaced_by_kit=P.INSTEAD), open(os.path.join(OUT, 'report.json'), 'w'), indent=1)
print('BUILT', levels, {k: v['triangles'] for k, v in wrecks.items()}, len(spot), 'colours')
