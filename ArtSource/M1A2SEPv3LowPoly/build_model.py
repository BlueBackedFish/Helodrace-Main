"""blender -b --factory-startup -P build_model.py [-- --out dir]     Builds parts.py into model/m1a2.glb (intact), m1a2_damage.glb (broken parts, same
coordinates), m1a2_kits.glb if there are kits, m1a2.blend, the texture and report.json."""
import json, math, os, sys
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE); sys.dont_write_bytecode = True
import bpy
import numpy as np
from mathutils import Matrix, Vector
import style
import parts as P
args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []; OUT = os.path.abspath(args[args.index('--out') + 1] if '--out' in args else os.path.join(HERE, 'model')); os.makedirs(OUT, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True); O = bpy.data.objects; scene = bpy.context.scene; col = scene.collection; KITS = sorted({q['kit'] for q in P.PARTS} - {None, 'damage'})
root = O.new('m1a2', None); col.objects.link(root); node = {'root': root}; colls = {k: bpy.data.collections.new(k or 'vehicle') for k in (None, 'damage', *KITS)}
for c in colls.values(): col.children.link(c)
def empty(name, at, parent):
    e = O.new(name, None); e.parent = parent; e.empty_display_size = .15; col.objects.link(e); bpy.context.view_layer.update(); e.matrix_world = Matrix.Translation(at); bpy.context.view_layer.update(); return e
for k, (at, by) in P.PIVOT.items(): node[k] = empty(k, at, node[by])
W = 256; img = np.zeros((W, W, 4), np.uint8); img[..., 3] = 255; pots = {}
def pot(c):
    if c not in pots: i = len(pots); x, y = i % 32 * 8, i // 32 * 8; pots[c] = ((x + 4) / W, 1 - (y + 4) / W); img[y:y + 8, x:x + 8, :3] = c
    return pots[c]
mat = bpy.data.materials.new('m1a2'); mat.use_nodes = True; warn, tri = [], {}
assert len({q['name'] for q in P.PARTS}) == len(P.PARTS), 'two parts share a name'
for q in P.PARTS:
    m = q['mesh']; par = node[q['node']]; inv = par.matrix_world.inverted(); me = bpy.data.meshes.new(q['name']); me.from_pydata([inv @ Vector(v) for v in m.V], [], [f for f, _ in m.F]); lay = me.uv_layers.new(name='UVMap').data; strip = {}; area = {}
    for i, (f, _) in enumerate(m.F):
        c = [m.V[j] for j in f]; k = m.S.get(i, i); v = sum(np.cross(c[j] - c[0], c[j + 1] - c[0]) for j in range(1, len(c) - 1)); strip[k] = strip.get(k, 0) + v; area[k] = area.get(k, 0) + np.linalg.norm(v)
    for p in me.polygons:
        t = m.F[p.index][1] or q['tone'] or ''; more = int(t) if t.lstrip('-').isdigit() else 0; t = '' if t.lstrip('-').isdigit() else t; k = m.S.get(p.index, p.index); s = strip[k]; n = np.linalg.norm(s); at = pot(style.swatch(t, style.lit(float(s[2] / n) if n > .1 * area[k] else 0) + q['step'] + more))      # a turned part looks every way at once: tone of a wall
        for li in p.loop_indices: lay[li].uv = at
        if p.area < 1e-7: warn.append(f"{q['name']}: zero-area face {p.index}")
    me.materials.append(mat); me.shade_flat(); o = O.new(q['name'], me); assert o.name == q['name'], q['name']; o.parent = par; colls[q['kit']].objects.link(o); e = {}
    for f, _ in m.F:
        for a, b in zip(f, f[1:] + f[:1]): e[a, b] = e.get((a, b), 0) + 1
    bad = sum(1 for (a, b), k in e.items() if k > 1 or (b, a) not in e)
    if bad: warn.append(f"{q['name']}: {bad} open or badly wound edges")
    if m.volume() <= 0: warn.append(f"{q['name']}: inside out")
    tri.setdefault(q['kit'], {})[q['name']] = sum(len(f) - 2 for f, _ in m.F)
im = bpy.data.images.new('m1a2', W, W, alpha=True); im.pixels.foreach_set((img[::-1].astype(np.float32) / 255).ravel()); im.filepath_raw = os.path.join(OUT, 'm1a2.png'); im.file_format = 'PNG'; im.save(); im.pack()
nt = mat.node_tree; bs = nt.nodes['Principled BSDF']; bs.inputs['Roughness'].default_value = 1; bs.inputs['Metallic'].default_value = 0; tx = nt.nodes.new('ShaderNodeTexImage'); tx.image = im; tx.interpolation = 'Closest'; nt.links.new(tx.outputs[0], bs.inputs['Base Color'])
bpy.context.view_layer.update()
def export(name, kits, nodes=True):
    keep = {o for k in kits for o in colls[k].objects}
    for o in O: o.select_set(o in keep or nodes and o.type == 'EMPTY')
    bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, name + '.glb'), export_format='GLB', export_yup=True, use_selection=True, export_animations=False)
export('m1a2', [None])
if colls['damage'].objects: export('m1a2_damage', ['damage'])
if KITS: export('m1a2_kits', KITS)
for k in ('damage',):
    for o in colls[k].objects: o.hide_set(True); o.hide_render = True
bpy.context.preferences.filepaths.save_version = 0; bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, 'm1a2.blend'), compress=True)
rep = dict(triangles=sum(tri[None].values()), triangles_kits={k: sum(tri[k].values()) for k in KITS}, triangles_damage=tri.get('damage', {}), parts=len(tri[None]), heaviest=sorted(tri[None].items(), key=lambda t: -t[1])[:8], pivots={k: v[0] for k, v in P.PIVOT.items()}, parents={k: v[1] for k, v in P.PIVOT.items()}, warnings=warn)
json.dump(rep, open(os.path.join(OUT, 'report.json'), 'w'), indent=1); print('BUILT', {k: v for k, v in rep.items() if k in ('triangles', 'parts', 'heaviest', 'warnings')})
