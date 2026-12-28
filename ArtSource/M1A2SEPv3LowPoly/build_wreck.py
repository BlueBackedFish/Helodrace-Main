"""blender -b --factory-startup -P build_wreck.py [-- burnt|blown]     Builds model/m1a2_<state>.glb from parts_wreck.py. Nodes wreck_hull_<kit> and wreck_turret_<kit>: none is the vehicle,
the others are what is left of a kit; wear those that the vehicle wore. Checks every mesh and lays the thrown turret on the hull; model/<state>.json has where it ended up."""
import json, math, os, sys
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE); sys.dont_write_bytecode = True
import bpy
import numpy as np
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree
import parts_wreck as K, style
ROT = lambda axis, deg: Matrix.Rotation(math.radians(deg), 4, axis)


def build(state):
    bpy.ops.wm.read_factory_settings(use_empty=True); O = bpy.data.objects; col = bpy.context.scene.collection; T = K.TURRET[state]; pivot = Vector(K.PIVOT['turret'][0]); warn = []; W = 128; img = np.zeros((W, W, 4), np.uint8); img[..., 3] = 255; pots = {}
    def pot(c):
        if c not in pots: i = len(pots); x, y = i % 16 * 8, i // 16 * 8; pots[c] = ((x + 4) / W, 1 - (y + 4) / W); img[y:y + 8, x:x + 8, :3] = c
        return pots[c]
    mat = bpy.data.materials.new('m1a2_wreck'); mat.use_nodes = True; root = O.new(f'm1a2_{state}', None); col.objects.link(root); node = {}; geo = {'hull': [], 'turret': []}; made = []
    for q, side, kit in K.rows(state):
        m = q['mesh'].copy(); n = q['name']; tone = style.paint(q)
        if q['node'] in K.OPEN[state]:
            axis, deg, *lift = K.SWING[q['node']]; m.rot(axis.lower(), deg, K.PIVOT[q['node']][0]); m.move((0, 0, sum(lift)))
        if q['node'] == 'gun': m.rot('x', T['gun'], K.PIVOT['gun'][0])
        me = bpy.data.meshes.new(n); me.from_pydata([tuple(Vector(v) - (pivot if side == 'turret' else Vector())) for v in m.V], [], [f for f, _ in m.F]); lay = me.uv_layers.new(name='UVMap').data
        for p in me.polygons:
            zone = 'scorched' if n.startswith(K.SCORCHED) or n.endswith('hull') and np.mean([m.V[i][1] for i in p.vertices]) > K.NOSE else 'burnt'; c = style.burn(tone[p.index], zone); c = style.rgb(style.WRECK['rust']) if m.F[p.index][1] == 'rust' else c
            for li in p.loop_indices: lay[li].uv = pot(c)
        e = {}
        for f, _ in m.F:
            for a, b in zip(f, f[1:] + f[:1]): e[a, b] = e.get((a, b), 0) + 1
        bad = sum(1 for (a, b), k in e.items() if k > 1 or (b, a) not in e)
        if bad or m.volume() <= 0: warn.append(f'{n}: {bad} open edges, volume {m.volume():.4f}')
        if side == 'hull' and min(v[2] for v in m.V) < -.003: warn.append(f'{n}: below ground {min(v[2] for v in m.V):.3f}')
        me.materials.append(mat); me.shade_flat(); g = f'wreck_{side}_{kit}'
        if g not in node: node[g] = O.new(g, None); col.objects.link(node[g]); node[g].parent = root
        o = O.new(n, me); col.objects.link(o); o.parent = node[g]; made.append(o)
        if kit == 'none': geo[side].append((n, me))
    def tree(rows, X=Matrix.Identity(4)):
        V, F, who = [], [], []
        for n, me in rows: k = len(V); V += [X @ v.co for v in me.vertices]; F += [[k + i for i in p.vertices] for p in me.polygons]; who += [n] * len(me.polygons)
        return BVHTree.FromPolygons(V, F), who
    pose = Matrix.Translation(Vector((*T['at'], pivot.z))) @ ROT('Z', T['yaw']) @ ROT('Y', T['tilt'][1]) @ ROT('X', T['tilt'][0]); hull, hn = tree([r for r in geo['hull'] if r[0] != 'blown_petals'])
    if state == 'blown':
        z = 1.2
        while not tree(geo['turret'], Matrix.Translation((0, 0, z)) @ pose)[0].overlap(hull): z -= .01; assert z > -1.5, 'nothing under the turret'
        pose = Matrix.Translation((0, 0, z - .02)) @ pose
    t, tn = tree(geo['turret'], pose); lies = sorted({(tn[a], hn[b]) for a, b in t.overlap(hull)})
    for g, o in node.items():
        if 'turret' in g: o.matrix_world = pose
    im = bpy.data.images.new(f'm1a2_{state}', W, W, alpha=True); im.pixels.foreach_set((img[::-1].astype(np.float32) / 255).ravel()); im.filepath_raw = os.path.join(HERE, 'model', f'm1a2_{state}.png'); im.file_format = 'PNG'; im.save(); im.pack(); os.remove(im.filepath_raw)
    nt = mat.node_tree; bs = nt.nodes['Principled BSDF']; bs.inputs['Roughness'].default_value = 1; bs.inputs['Metallic'].default_value = 0; tx = nt.nodes.new('ShaderNodeTexImage'); tx.image = im; tx.interpolation = 'Closest'; nt.links.new(tx.outputs[0], bs.inputs['Base Color'])
    bpy.context.view_layer.update(); bpy.ops.export_scene.gltf(filepath=os.path.join(HERE, 'model', f'm1a2_{state}.glb'), export_format='GLB', export_yup=True, export_animations=False)
    rep = dict(triangles={g: sum(len(p.vertices) - 2 for o in made if o.parent.name == g for p in o.data.polygons) for g in node}, turret_pivot=[round(c, 4) for c in pose.translation], turret_yaw=T['yaw'], turret_touches=lies, warnings=warn)
    json.dump(rep, open(os.path.join(HERE, 'model', f'm1a2_{state}.json'), 'w'), indent=1); print('BUILT', state, json.dumps(rep)); return warn


args = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else K.STATES
sys.exit(bool(sum((build(s) for s in args), [])))
