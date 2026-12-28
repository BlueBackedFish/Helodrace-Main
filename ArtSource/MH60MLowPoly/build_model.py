"""blender -b --factory-startup -P build_model.py [-- out_dir]   Writes model/mh60m*.glb (one per loadout), .obj, .blend, .png and report.json.
MH60M_PAINT=black in the environment: the black aircraft, only the .glb files and the .png, into model/black."""
import json, math, os, sys
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
sys.dont_write_bytecode = True
import bpy
import numpy as np
from mathutils import Vector
import geom, style
import parts as P
import arms

args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else []
OUT = args[0] if args else os.path.join(HERE, 'model', *(['black'] if style.BLACK else [])); os.makedirs(OUT, exist_ok=True)
S, PX = style.SCALE, style.PX

# --- one chart per face, on a texel grid shared by the whole aircraft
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
flat = sorted({c['flat'] for c in charts if 'flat' in c})
W = 256
while True:
    img = np.zeros((W, W, 3), np.uint8); fp = {}; x = y = h = 0; ok = True
    for i, col in enumerate(flat):
        fp[col] = (4 * i + 2, 2); img[0:4, 4 * i:4 * i + 4] = col
    y = 4
    for c in sorted((c for c in charts if 'flat' not in c), key=lambda c: (-c['h'], -c['w'])):
        if c['w'] > W: ok = False; break
        if x + c['w'] > W: x = 0; y += h; h = 0
        if y + c['h'] > W: ok = False; break
        c['at'] = (x, y); img[y:y + c['h'], x:x + c['w']] = np.array(c['img'], np.uint8); x += c['w']; h = max(h, c['h'])
    if ok and 4 * len(flat) <= W: break
    W *= 2

bpy.ops.wm.read_factory_settings(use_empty=True)
im = bpy.data.images.new('mh60m', W, W); px = np.ones((W, W, 4), np.float32); px[..., :3] = img / 255.
im.pixels.foreach_set(px.ravel()); im.filepath_raw = os.path.join(OUT, 'mh60m.png'); im.file_format = 'PNG'; im.save(); im.pack()
mat = bpy.data.materials.new('mh60m'); mat.use_nodes = True; nt = mat.node_tree
bs = nt.nodes['Principled BSDF']; bs.inputs['Roughness'].default_value = 1; bs.inputs['Metallic'].default_value = 0
if 'Specular IOR Level' in bs.inputs: bs.inputs['Specular IOR Level'].default_value = .5
tx = nt.nodes.new('ShaderNodeTexImage'); tx.image = im; tx.interpolation = 'Closest'; nt.links.new(tx.outputs[0], bs.inputs['Base Color'])
mat.use_backface_culling = True

col = bpy.context.scene.collection
root = bpy.data.objects.new('mh60m', None); col.objects.link(root); node = {}
for k, p in P.PIVOT.items():
    e = bpy.data.objects.new(k, None); e.location = Vector(p) * S; e.parent = root; e.empty_display_size = .2; col.objects.link(e); node[k] = e
# the tail rotor is canted: turn its node so that local X is the spin axis
TILT = {'tail_rotor': math.radians(-20)}
for k, a in TILT.items(): node[k].rotation_euler = (0, a, 0)


def local(part, v):
    d = v - np.array(P.PIVOT[part['node']], float); a = -TILT.get(part['node'], 0)
    return tuple(np.array([[math.cos(a), 0, math.sin(a)], [0, 1, 0], [-math.sin(a), 0, math.cos(a)]]) @ d * S) if a else tuple(d * S)


WINGS = ('wing_', 'pylon_', 'ejector_rack', 'tip_light')      # what the slick variant leaves off, with the probe
for p in P.PARTS:
    if p['name'].startswith(WINGS): p['weapon'] = 'wings'
    if p['name'].startswith('probe'): p['weapon'] = 'probe'
    if p['name'].startswith(('radar_', 'radome', 'flir_')): p['weapon'] = 'sensors'
    if p['name'] == 'nose_cap': p['weapon'] = 'plain_nose'
KIT = ('sensors', 'wings', 'probe'); colls = {}
for w in [None, *KIT, 'plain_nose', *arms.WEAPONS]:
    colls[w] = bpy.data.collections.new(w or 'airframe'); col.children.link(colls[w])
for sd, k in ((1, 'r'), (-1, 'l')):
    for n, st, _, p in arms.MOUNTS:           # empty rails of the M299 / M310: where a Hellfire goes, nose +Y
        e = bpy.data.objects.new(f'{n}_{k}', None); e.location = Vector((sd * p[0], p[1] - arms.RACK[0], p[2] - arms.RACK[1])) * S
        e.rotation_euler = (math.radians(2), 0, 0); e.parent = node[f'hp_{st}_{k}']; e.empty_display_size = .1; colls['m299' if st == 'inner' else 'm310'].objects.link(e)
byf = {(c['p'], c['f']): c for c in charts}; tris = 0; rep = {None: 0}; warn = []
for pi, part in enumerate(P.PARTS):
    m = part['mesh']
    me = bpy.data.meshes.new(part['name']); me.from_pydata([local(part, v) for v in m.V], [], [f for f, _ in m.F]); me.uv_layers.new(name='UVMap')
    for poly in me.polygons:
        c = byf[pi, poly.index]
        for li, q in zip(poly.loop_indices, c['uv']):
            if 'flat' in c: u, v = fp[c['flat']]
            else: u, v = c['at'][0] + 1 + q[0] - c['lo'][0], c['at'][1] + 1 + q[1] - c['lo'][1]
            me.uv_layers[0].data[li].uv = (u / W, v / W)
        if poly.area < 1e-6: warn.append(f"{part['name']}: zero-area face {poly.index}")
    me.materials.append(mat); me.shade_flat()
    o = bpy.data.objects.new(part['name'], me); o.parent = node[part['node']]; colls[part.get('weapon')].objects.link(o)
    t = sum(len(f) - 2 for f, _ in m.F); tris += t; rep[part.get('weapon')] = rep.get(part.get('weapon'), 0) + t
    e = {}
    for f, _ in m.F:
        for a, b in zip(f, f[1:] + f[:1]): e[a, b] = e.get((a, b), 0) + 1
    bad = sum(1 for (a, b), k in e.items() if k > 1 or (b, a) not in e)
    if bad: warn.append(f"{part['name']}: {bad} open or badly wound edges")
bpy.context.view_layer.update()
V = np.array([(o.matrix_world @ v.co)[:] for o in bpy.data.objects if o.type == 'MESH' for v in o.data.vertices])
SETS = {'transport': ('plain_nose',), 'slick': ('sensors',), **{k: KIT + ws for k, ws in arms.LOADOUTS.items()}}
loads = {k: rep[None] + sum(rep[w] for w in ws) for k, ws in SETS.items()}
if not style.BLACK: json.dump(dict(triangles_by_loadout=loads, triangles_by_weapon_pair={w: rep[w] for w in arms.WEAPONS}, parts=len(P.PARTS), texture=W, colours=len({q for c in charts for r in c['img'] for q in r}),
               bounds_units=[V.min(0).round(3).tolist(), V.max(0).round(3).tolist()], pivots_m=P.PIVOT, warnings=warn), open(os.path.join(OUT, 'report.json'), 'w'), indent=1)


def choose(ws):
    for o in bpy.data.objects: o.select_set(False)
    for o in [root, *(e for k, e in node.items() if 'wings' in ws or not k.startswith('hp_')), *colls[None].objects, *(o for w in ws for o in colls[w].objects)]: o.select_set(True)


for k, ws in SETS.items():
    choose(ws); bpy.ops.export_scene.gltf(filepath=os.path.join(OUT, 'mh60m.glb' if k == 'clean' else f'mh60m_{k}.glb'), export_format='GLB', export_yup=True, use_selection=True)
assert not [o.name for o in bpy.data.objects if '.0' in o.name], 'two parts share a name'
print('BUILT', loads, 'parts', len(P.PARTS), 'tex', W, 'warnings', warn)
if style.BLACK: sys.exit()
choose(KIT); bpy.ops.wm.obj_export(filepath=os.path.join(OUT, 'mh60m.obj'), export_selected_objects=True, export_materials=True, path_mode='STRIP', forward_axis='NEGATIVE_Z', up_axis='Y', export_triangulated_mesh=False)
for w in ('plain_nose', *arms.WEAPONS): colls[w].hide_viewport = colls[w].hide_render = w not in arms.LOADOUTS['cannon']
bpy.context.preferences.filepaths.save_version = 0
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, 'mh60m.blend'), compress=True)
