"""blender -b --factory-startup -P gun_check.py -- out_prefix [scheme]     Puts the M2HB that already exists (../HeavyMachineGuns, without its tripod) on
gun_mount, lists which parts of the vehicle its mesh crosses while it is elevated and the turret turns, and renders it. Nothing of the gun is saved here."""
import math, os, sys
import bpy
import numpy as np
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE); sys.dont_write_bytecode = True
from sprite_view import CENTRE, VIEWS
a = sys.argv[sys.argv.index('--') + 1:]; OUT, SCHEME = a[0], (a[1:] or ['tan'])[0]; SCALE = 1.654 / 1.6365          # real length over the length of the model
TRIPOD = ('Tripod_body_001_Low / mount',)
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=os.path.join(HERE, 'model', f'jltv_hgc_{SCHEME}.glb')); O = bpy.data.objects; s = bpy.context.scene
O['jltv'].scale = (1 / .875,) * 3; car = [o for o in O if o.type == 'MESH']
with bpy.data.libraries.load(os.path.join(HERE, '..', 'HeavyMachineGuns', 'output', 'M2HB', 'model.blend')) as (src, dst): dst.objects = list(src.objects)
gun = [o for o in dst.objects if o and o.type == 'MESH' and o.name not in TRIPOD]; hold = O.new('gun', None); s.collection.objects.link(hold)
for o in gun: s.collection.objects.link(o)
bpy.context.view_layer.update()
own = {o: o.matrix_world.copy() for o in gun}; mount, turret = O['gun_mount'], O['turret']; keep = turret.matrix_world.copy(); level = Matrix.Translation(mount.matrix_world.translation)
for m in bpy.data.materials:                                             # flat colours for Workbench
    e = next((n for n in m.node_tree.nodes if n.type == 'EMISSION'), None) if m.node_tree else None
    if e and not m.name.startswith('jltv'):
        i = e.inputs['Color']; m.diffuse_color = i.links[0].from_node.outputs[0].default_value if i.links and i.links[0].from_node.type == 'RGB' else i.default_value


def pose(turn, up):
    """Turret and gun at a bearing (degrees to port), the gun raised about its pintle pin."""
    t = Matrix.Translation(keep.translation) @ Matrix.Rotation(math.radians(turn), 4, 'Z') @ Matrix.Translation(-keep.translation); turret.matrix_world = t @ keep
    pin = Vector((0, 0, .06)); tilt = Matrix.Translation(pin) @ Matrix.Rotation(math.radians(up), 4, 'X') @ Matrix.Translation(-pin)
    for o in gun: o.matrix_world = t @ level @ Matrix.Scale(SCALE, 4) @ tilt @ own[o]
    bpy.context.view_layer.update()


def tree(o): return BVHTree.FromPolygons([o.matrix_world @ v.co for v in o.data.vertices], [p.vertices[:] for p in o.data.polygons])
def crossings():
    G = [(o.name, tree(o)) for o in gun]; hit = {}
    for c in car:
        t = tree(c)
        for n, g in G:
            if t.overlap(g): hit.setdefault(c.name, []).append(n.replace('Tripod_body_001_Low / ', '').replace(' / gun', ''))
    return hit


bad = {}
for turn, up in [(0, u) for u in (-10, -5, 0, 10, 20, 25, 30, 45)] + [(k * 30, u) for k in range(1, 12) for u in (-10, 0, 20)]:
    pose(turn, up)
    for c, g in crossings().items(): bad.setdefault(c, {}).setdefault((turn, up), sorted(set(x[:11] if x.startswith('ammo_belt') else x for x in g)))
for c, q in bad.items(): print('CROSS', c, {k: v for k, v in q.items()})
print('CHECKED', len(gun), 'gun parts; crossed besides the cradle:', sorted(c for c in bad if c != 'gpk_cradle'))
s.render.engine = 'BLENDER_WORKBENCH'; sh = s.display.shading; sh.light = 'FLAT'; sh.color_type = 'TEXTURE'; sh.show_backface_culling = False
s.view_settings.view_transform = 'Standard'; s.display.render_aa = '8'; s.render.film_transparent = True; s.render.resolution_x = 1200; s.render.resolution_y = 900
c = O.new('camera', bpy.data.cameras.new('camera')); s.collection.objects.link(c); s.camera = c; c.data.type = 'ORTHO'; c.data.clip_end = 300; at = Vector((0, -.1, 2.95))
for n, d, size, turn in (('g1', (1, 1.5, 1.0), 3.0, 0), ('g2', (-1, -1.3, 1.3), 3.0, 0), ('g3', (-.05, 1, .12), 3.0, 0), ('g4', None, 3.0, 0), ('g5', (1, 1.2, .9), 7.6, 0), ('g6', (1, 1.2, .9), 7.6, 60)):
    pose(turn, 0)
    if d: b = Vector(d).normalized(); r = Vector((0, 0, 1)).cross(b).normalized(); u = b.cross(r)
    else: r, u = (Vector(q) for q in VIEWS['east']); b = r.cross(u)
    c.data.ortho_scale = size; c.matrix_world = Matrix.Translation((at if size < 5 else Vector((0, 0, 1.5))) + b * 50) @ Matrix((r, u, b)).transposed().to_4x4()
    s.render.filepath = f'{OUT}_{n}.png'; bpy.ops.render.render(write_still=True)
