"""blender -b --factory-startup -P sprite_render.py -- out_dir [view ...]     Flat renders of the layers in sprite_view.order, from straight above (nose up) and from
both sides, and of the whole aircraft in each state for the check in sprite_compose.py. Naming a view renders only that one, so the three can run side by side."""
import math, os, sys
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE); sys.dont_write_bytecode = True
import bpy
from mathutils import Matrix, Quaternion, Vector
import style, parts as P
from sprite_view import CANVAS, CENTRE_Y, CENTRE_Z, OVER, PPM, VIEWS
args = sys.argv[sys.argv.index('--') + 1:]; OUT = os.path.abspath(args[0]); ONLY = args[1:] or list(VIEWS); os.makedirs(OUT, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=os.path.join(HERE, 'model', 'rah66_efams.glb')); O = bpy.data.objects; s = bpy.context.scene
O['rah66'].scale = (1 / style.SCALE,) * 3
s.render.engine = 'BLENDER_WORKBENCH'; sh = s.display.shading; sh.light = 'FLAT'; sh.color_type = 'TEXTURE'; s.display.render_aa = 'OFF'
s.view_settings.view_transform = 'Standard'; s.render.film_transparent = True; s.render.image_settings.compression = 5
cam = O.new('camera', bpy.data.cameras.new('camera')); s.collection.objects.link(cam); s.camera = cam; cam.data.type = 'ORTHO'; cam.data.clip_end = 500; cam.data.ortho_scale = CANVAS / PPM
s.render.resolution_x = s.render.resolution_y = CANVAS * OVER
mesh = [o for o in O if o.type == 'MESH']; under = lambda o, *k: any(q and q.name in k for q in (o.parent, o.parent.parent))
# the spinning blades are drawn by sprite_compose.py; a dark disc closes the duct where the fan turns
main = [o for o in mesh if under(o, 'main_rotor') and o.name.startswith('blade')]; fan = [o for o in mesh if under(o, 'fan')]
me = bpy.data.meshes.new('disc'); n = 64; r = P.HOLE + .02; me.from_pydata([(0, r * math.cos(2 * math.pi * i / n), r * math.sin(2 * math.pi * i / n)) for i in range(n)], [], [tuple(range(n))])
disc = O.new('disc', me); s.collection.objects.link(disc); disc.matrix_world = Matrix.Translation(P.PIVOT['fan']) @ Matrix.Rotation(math.radians(-P.CANT), 4, 'Y')
im = bpy.data.images.new('dark', 4, 4); im.pixels = [*(q / 255 for q in style.PALETTE['dark'][1]), 1] * 16
mat = bpy.data.materials.new('dark'); mat.use_nodes = True; tx = mat.node_tree.nodes.new('ShaderNodeTexImage'); tx.image = im; mat.node_tree.nodes.active = tx; me.materials.append(mat); me.uv_layers.new(name='UVMap')
SET = {f'door_{k}': [o for o in mesh if under(o, f'door_{k}')] for k in 'lr'} | {f'wing_{k}': [o for o in mesh if under(o, f'efams_{k}')] for k in 'lr'}
kit = [o for v in SET.values() for o in v]; body = [o for o in mesh if o not in main and o not in fan and o not in kit] + [disc]; doors = SET['door_l'] + SET['door_r']; wings = SET['wing_l'] + SET['wing_r']
hub = [O['hub'], O['hub_cap']]


def swing(deg):
    for k, sg in (('r', -1), ('l', 1)): o = O['door_' + k]; o.rotation_mode = 'QUATERNION'; o.rotation_quaternion = REST[k] @ Quaternion((0, 1, 0), math.radians(sg * deg))


REST = {k: O['door_' + k].rotation_quaternion.copy() for k in 'lr'}


def shoot(name, on):
    for o in mesh + [disc]: o.hide_render = o not in on
    s.render.filepath = os.path.join(OUT, name + '.png'); bpy.ops.render.render(write_still=True)


for view, (right, up, side) in VIEWS.items():
    if view not in ONLY: continue
    r, u = Vector(right), Vector(up); back = r.cross(u); cam.matrix_world = Matrix.Translation(Vector((0, CENTRE_Y, CENTRE_Z)) + back * 100) @ Matrix((r, u, back)).transposed().to_4x4()
    swing(0); shoot(f'{view}_body', body + doors); shoot(f'{view}_hub', hub)
    for w in (0, 1): shoot(f'{view}_whole_{w}0', body + doors + wings * w)
    swing(P.OPEN)
    if side: shoot(f'{view}_body_open', body)
    for k, v in SET.items(): shoot(f'{view}_{k}', v)
    for w in (0, 1): shoot(f'{view}_whole_{w}1', body + doors + wings * w)
    if side:                                            # where the fan shows: the disc in white, everything else in black
        sh.color_type = 'OBJECT'; swing(0)
        for o in mesh: o.color = (0, 0, 0, 1)
        disc.color = (1, 1, 1, 1); shoot(f'{view}_fan_mask', body + doors); sh.color_type = 'TEXTURE'
