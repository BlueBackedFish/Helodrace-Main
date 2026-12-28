"""blender -b --factory-startup -P preview.py -- out.png glb [node=degrees ...]     Four corner views of the exported model, optionally with parts moved."""
import math, os, sys
import bpy
import numpy as np
from mathutils import Matrix, Quaternion, Vector
out, glb, *moves = sys.argv[sys.argv.index('--') + 1:]
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE); sys.dont_write_bytecode = True
import parts as P
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=glb); O = bpy.data.objects; s = bpy.context.scene
for m in moves:
    k, a = m.split('=')
    O[k].rotation_mode = 'QUATERNION'; O[k].rotation_quaternion = O[k].rotation_quaternion @ Quaternion({'x': (1, 0, 0), 'y': (0, 1, 0), 'z': (0, 0, 1)}[P.NODE[k][3]], math.radians(float(a)))
s.render.engine = 'BLENDER_WORKBENCH'; sh = s.display.shading; sh.light = 'STUDIO'; sh.color_type = 'TEXTURE'; sh.show_backface_culling = True
s.view_settings.view_transform = 'Standard'; s.display.render_aa = '8'; w = bpy.data.worlds.new('w'); s.world = w; w.color = (.72, .75, .71)
cam = O.new('camera', bpy.data.cameras.new('camera')); s.collection.objects.link(cam); s.camera = cam; cam.data.type = 'ORTHO'; cam.data.clip_end = 500; cam.data.ortho_scale = 6.0
s.render.resolution_x, s.render.resolution_y = 1200, 860; tiles = []
for i, (az, el) in enumerate(((35, 32), (-35, 32), (145, 32), (-145, 32))):
    a, e = math.radians(az), math.radians(el); d = Vector((math.sin(a) * math.cos(e), math.cos(a) * math.cos(e), math.sin(e))); r = Vector((0, 0, 1)).cross(d).normalized()
    cam.matrix_world = Matrix.Translation(Vector((0, -.2, 1.0)) + d * 60) @ Matrix((r, d.cross(r), d)).transposed().to_4x4()
    s.render.filepath = f'{out}.{i}.png'; bpy.ops.render.render(write_still=True); im = bpy.data.images.load(s.render.filepath); tiles.append(np.array(im.pixels[:], np.float32).reshape(860, 1200, 4)); os.remove(s.render.filepath)
g = np.concatenate([np.concatenate(tiles[2:], 1), np.concatenate(tiles[:2], 1)], 0); im = bpy.data.images.new('g', 2400, 1720); im.pixels.foreach_set(g.ravel()); im.filepath_raw = out; im.file_format = 'PNG'; im.save()
