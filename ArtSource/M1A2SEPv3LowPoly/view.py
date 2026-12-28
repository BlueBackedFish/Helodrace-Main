"""blender -b --factory-startup -P view.py -- out_prefix view[,view..] [scale] [cx,cy,cz] [glb ...]     Flat pictures of the finished model for checking by eye."""
import bpy, math, os, sys
from mathutils import Vector
a = sys.argv[sys.argv.index('--') + 1:]; out, views = os.path.abspath(a[0]), a[1].split(','); scale = float(a[2]) if len(a) > 2 else 10.5; c = Vector(tuple(map(float, a[3].split(',')))) if len(a) > 3 else Vector((0, 1, 1.2))
bpy.ops.wm.read_factory_settings(use_empty=True); here = os.path.dirname(os.path.abspath(__file__))
for g in a[4:] or [os.path.join(here, 'model', 'm1a2.glb')]: bpy.ops.import_scene.gltf(filepath=g)
D = {'front': (0, 1, 0), 'rear': (0, -1, 0), 'left': (-1, 0, 0), 'right': (1, 0, 0), 'top': (0, 0, 1), 'fr': (1, 1.1, 1), 'fl': (-1, 1.1, 1), 'rl': (-1, -1.1, 1), 'rr': (1, -1.1, 1)}
s = bpy.context.scene; s.render.engine = 'BLENDER_WORKBENCH'; sh = s.display.shading; sh.light = 'FLAT'; sh.color_type = 'TEXTURE'; sh.show_object_outline = True; s.view_settings.view_transform = 'Standard'; s.render.film_transparent = True; s.render.resolution_x, s.render.resolution_y = 1400, 1000
cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); s.collection.objects.link(cam); s.camera = cam; cam.data.type = 'ORTHO'; cam.data.ortho_scale = scale; cam.data.clip_end = 200
for v in views:
    d = Vector(D[v]).normalized(); cam.location = c + d * 50; cam.rotation_euler = (0, 0, math.pi / 2) if v == 'top' else d.to_track_quat('Z', 'Y').to_euler(); s.render.filepath = f'{out}_{v}.png'; bpy.ops.render.render(write_still=True)
