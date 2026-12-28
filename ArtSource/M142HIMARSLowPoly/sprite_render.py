"""blender -b --factory-startup -P sprite_render.py -- himars.glb layer_dir     Flat renders, no light and no outline, at twice the sprite size."""
import os, sys
sys.dont_write_bytecode = True; HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
import bpy
from mathutils import Matrix, Vector
import parts as P
from pose import pose
from style import SCALE
from sprite_view import CANVAS, CENTRE, HIDDEN, PPM, RAISED, TOP, VIEWS
GLB, OUT = (os.path.abspath(a) for a in sys.argv[sys.argv.index('--') + 1:][:2]); os.makedirs(OUT, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=GLB); O = bpy.data.objects; s = bpy.context.scene
O['himars'].scale = (1 / SCALE,) * 3
s.render.engine = 'BLENDER_WORKBENCH'; sh = s.display.shading; sh.light = 'FLAT'; sh.color_type = 'TEXTURE'; sh.show_backface_culling = True
s.view_settings.view_transform = 'Standard'; s.render.film_transparent = True; s.display.render_aa = '8'
cam = O.new('camera', bpy.data.cameras.new('camera')); s.collection.objects.link(cam); s.camera = cam
cam.data.type = 'ORTHO'; cam.data.clip_end = 500; cam.data.ortho_scale = CANVAS / PPM; s.render.resolution_x = s.render.resolution_y = 2 * CANVAS
mesh = [o for o in O if o.type == 'MESH' and o.name not in HIDDEN]
for n in HIDDEN: O[n].hide_render = True


def under(o, k):
    while o and o.name != k: o = o.parent
    return bool(o)


HULL = {o for o in mesh if not under(o, 'launcher_yaw')}; POD = {o for o in mesh if under(o, 'pod')}; EMPTY = {o for o in mesh if under(o, 'launcher_yaw')} - POD


def shot(name, on, view, centre=CENTRE):
    for o in mesh: o.hide_render = o not in on
    r, u = (Vector(v) for v in view); back = r.cross(u); cam.matrix_world = Matrix.Translation(Vector(centre) + back * 60) @ Matrix((r, u, back)).transposed().to_4x4()
    s.render.filepath = os.path.join(OUT, name + '.png'); bpy.ops.render.render(write_still=True)


for v, view in VIEWS.items():
    pose(O, 0, 0, 1 * SCALE); shot(f'hull_{v}', HULL, view); shot(f'launcher_{v}', EMPTY | POD, view); shot(f'launcher_empty_{v}', EMPTY, view)
    pose(O, 0, RAISED, 1 * SCALE); shot(f'launcher_raised_{v}', EMPTY | POD, view); shot(f'launcher_raised_empty_{v}', EMPTY, view)
pose(O, 0, 0, 1 * SCALE); axis = P.NODES['launcher_yaw'][0]
shot('launcher_top', EMPTY | POD, TOP, axis); shot('launcher_empty_top', EMPTY, TOP, axis); shot('pod_top', POD, TOP, P.NODES['pod'][0]); shot('hull_top', HULL, TOP)
