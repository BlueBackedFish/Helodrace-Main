"""blender -b --factory-startup -P preview.py -- model_dir out.png     Flat renders of the GLBs: front and rear quarter, with pod, empty, raised."""
import math, os, sys
sys.dont_write_bytecode = True; HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
import bpy
import numpy as np
from mathutils import Matrix, Vector
from pose import pose
SRC, OUT = (os.path.abspath(a) for a in sys.argv[sys.argv.index('--') + 1:][:2]); W, H = 1100, 760; tiles = []
for glb, yaw, el in (('himars', 0, 0), ('himars_empty', 0, 0), ('himars', 28, 45)):
    bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=os.path.join(SRC, glb + '.glb')); s = bpy.context.scene
    pose(bpy.data.objects, yaw, el)
    s.render.engine = 'BLENDER_WORKBENCH'; sh = s.display.shading; sh.light = 'FLAT'; sh.color_type = 'TEXTURE'; sh.show_backface_culling = True
    s.view_settings.view_transform = 'Standard'; s.display.render_aa = '8'; s.render.resolution_x, s.render.resolution_y = W, H
    w = bpy.data.worlds.new('w'); s.world = w; w.color = (.73, .75, .71); s.render.film_transparent = True
    cam = bpy.data.objects.new('camera', bpy.data.cameras.new('camera')); s.collection.objects.link(cam); s.camera = cam; cam.data.type = 'ORTHO'; cam.data.ortho_scale = 8.6; cam.data.clip_end = 500
    for az in (35, 215):
        a, e = math.radians(az), math.radians(28); b = Vector((math.sin(a) * math.cos(e), math.cos(a) * math.cos(e), math.sin(e))); r = Vector((0, 0, 1)).cross(b).normalized(); u = b.cross(r)
        cam.matrix_world = Matrix.Translation(Vector((0, -.1, 1.25 + (el > 0) * .7)) + b * 60) @ Matrix((r, u, b)).transposed().to_4x4()
        s.render.filepath = OUT + '.tmp.png'; bpy.ops.render.render(write_still=True)
        im = bpy.data.images.load(OUT + '.tmp.png'); q = np.array(im.pixels[:], np.float32).reshape(H, W, 4); q[..., :3] = q[..., :3] * q[..., 3:] + np.array((.87, .88, .86)) * (1 - q[..., 3:]); q[..., 3] = 1; tiles.append(q)
g = np.concatenate([np.concatenate(tiles[i:i + 2], 1) for i in (4, 2, 0)], 0)
im = bpy.data.images.new('g', g.shape[1], g.shape[0]); im.pixels.foreach_set(g.ravel()); im.filepath_raw = OUT; im.file_format = 'PNG'; im.save(); os.remove(OUT + '.tmp.png')
