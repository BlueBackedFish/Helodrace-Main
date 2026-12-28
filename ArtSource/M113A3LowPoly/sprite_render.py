"""blender -b --factory-startup -P sprite_render.py -- glb out_dir     Flat, unlit renders at twice the sprite size: hull, cupola and M2 as layers of their own."""
import os, sys
import bpy
from mathutils import Matrix, Vector
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE); sys.dont_write_bytecode = True
from sprite_view import CANVAS, CENTRE, PPM, TOP, VIEWS
import parts as P, style
GLB, OUT = sys.argv[sys.argv.index('--') + 1:][:2]; os.makedirs(OUT, exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=GLB); O = bpy.data.objects; s = bpy.context.scene
O['m113a3'].scale = (1 / style.SCALE,) * 3
s.render.engine = 'BLENDER_WORKBENCH'; sh = s.display.shading; sh.light = 'FLAT'; sh.color_type = 'TEXTURE'
s.view_settings.view_transform = 'Standard'; s.render.film_transparent = True; s.display.render_aa = '8'
cam = O.new('camera', bpy.data.cameras.new('camera')); s.collection.objects.link(cam); s.camera = cam; cam.data.type = 'ORTHO'; cam.data.clip_end = 300; cam.data.ortho_scale = CANVAS / PPM
s.render.resolution_x = s.render.resolution_y = 2 * CANVAS
kit = {p['name']: 'm2' if p['kit'] else 'cupola' if p['node'].startswith('cupola') else 'hull' for p in P.PARTS}
SKIP = ('aerial_l', 'aerial_r', 'aerial_guard_l', 'aerial_guard_r')          # whips and strips about a screen pixel wide
meshes = [o for o in O if o.type == 'MESH']


def shot(name, layer, right, up, centre):
    r, u = Vector(right), Vector(up); b = r.cross(u); cam.matrix_world = Matrix.Translation(Vector(centre) + b * 60) @ Matrix((r, u, b)).transposed().to_4x4()
    for o in meshes: o.hide_render = kit[o.name] != layer or o.name in SKIP
    s.render.filepath = os.path.join(OUT, f'{layer}_{name}.png'); bpy.ops.render.render(write_still=True)


for v, (r, u) in VIEWS.items():
    for layer in ('hull', 'cupola', 'm2'): shot(v, layer, r, u, CENTRE)
for layer in ('cupola', 'm2'): shot('top', layer, *TOP, (*P.CUP, 2))
