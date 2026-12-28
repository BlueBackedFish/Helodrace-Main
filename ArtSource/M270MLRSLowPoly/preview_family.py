"""blender -b --factory-startup -P preview_family.py -- out.png     Bradley, HIMARS and M270 on one ground line at one scale: front quarter, side, straight above."""
import math, os, sys
sys.dont_write_bytecode = True; HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
import bpy
import numpy as np
from mathutils import Matrix, Vector
OUT = os.path.abspath(sys.argv[sys.argv.index('--') + 1]); U, W, GROUND = .875, 1000, -.063       # units per metre, tile width, ground height of the Bradley file
FILES = ('../M2A4LowPoly/model/m2a4_tan.glb', '../M142HIMARSLowPoly/model/himars.glb', 'model/m270.glb'); SPAN = 9.6
VIEWS = (((1, 1, .75), 760, 1.2), ((1, 0, 0), 420, 1.45), ((0, 0, 1), 420, 0)); grid = [[] for _ in VIEWS]
for f in FILES:
    bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=os.path.join(HERE, f)); s = bpy.context.scene; O = bpy.data.objects
    s.render.engine = 'BLENDER_WORKBENCH'; sh = s.display.shading; sh.light = 'FLAT'; sh.color_type = 'TEXTURE'; sh.show_backface_culling = True; s.view_settings.view_transform = 'Standard'; s.display.render_aa = '8'; s.render.film_transparent = True
    for o in O: o.hide_render = o.name.startswith('antenna_') and 'can' not in o.name
    bpy.context.view_layer.update(); v = np.array([(o.matrix_world @ Vector(c))[:] for o in O if o.type == 'MESH' and not o.hide_render for c in o.bound_box]); lo, hi = v.min(0), v.max(0)
    mid = (lo + hi) / 2; mid[2] = lo[2] if 'M2A4' not in f else GROUND; print(os.path.basename(f), 'size in metres', np.round((hi - lo) / U, 2))
    cam = O.new('camera', bpy.data.cameras.new('camera')); s.collection.objects.link(cam); s.camera = cam; cam.data.type = 'ORTHO'; cam.data.clip_end = 500; cam.data.ortho_scale = SPAN * U
    for row, (b, h, z) in zip(grid, VIEWS):
        b = Vector(b).normalized(); r = Vector((0, 1, 0)) if abs(b.x) < 1e-6 or b.y == 0 else Vector((0, 0, 1)).cross(b).normalized(); u = b.cross(r)
        cam.matrix_world = Matrix.Translation(Vector((mid[0], mid[1], mid[2] + z * U)) + b * 60) @ Matrix((r, u, b)).transposed().to_4x4(); s.render.resolution_x, s.render.resolution_y = W, h
        s.render.filepath = OUT + '.tmp.png'; bpy.ops.render.render(write_still=True); im = bpy.data.images.load(OUT + '.tmp.png'); q = np.array(im.pixels[:], np.float32).reshape(h, W, 4); bpy.data.images.remove(im)
        q[..., :3] = q[..., :3] * q[..., 3:] + np.array((.87, .88, .86)) * (1 - q[..., 3:]); q[..., 3] = 1; row.append(q)
g = np.concatenate([np.concatenate(r, 1) for r in reversed(grid)], 0)
im = bpy.data.images.new('g', g.shape[1], g.shape[0]); im.pixels.foreach_set(g.ravel()); im.filepath_raw = OUT; im.file_format = 'PNG'; im.save(); os.remove(OUT + '.tmp.png')
