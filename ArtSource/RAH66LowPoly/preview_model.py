"""blender -b --factory-startup -P preview_model.py     model/preview.png from the exported GLB: shaded views with the parts at rest, and with doors open, gun and sensors turned."""
import math, os, sys
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE); sys.dont_write_bytecode = True
import bpy
import numpy as np
from mathutils import Matrix, Quaternion, Vector
import parts as P
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=os.path.join(HERE, 'model', 'rah66_efams_radar.glb')); O = bpy.data.objects; s = bpy.context.scene; O['rah66'].scale = (1 / .875,) * 3
s.render.engine = 'BLENDER_WORKBENCH'; sh = s.display.shading; sh.light = 'STUDIO'; sh.color_type = 'TEXTURE'; s.view_settings.view_transform = 'Standard'; s.display.render_aa = '8'
s.world = bpy.data.worlds.new('w'); s.world.color = (.72, .74, .70); sh.background_type = 'WORLD'
cam = O.new('camera', bpy.data.cameras.new('camera')); s.collection.objects.link(cam); s.camera = cam; cam.data.type = 'ORTHO'; w, h = 1000, 620; s.render.resolution_x, s.render.resolution_y = w, h
def turn(n, axis, deg): o = O[n]; o.rotation_mode = 'QUATERNION'; o.rotation_quaternion = o.rotation_quaternion @ Quaternion(axis, math.radians(deg))
def under(o, n): return o is not None and (o.name == n or under(o.parent, n))
def shot(at, d, width, hide):
    for o in O:
        if o.type == 'MESH': o.hide_render = any(under(o, n) for n in hide)
    d = Vector(d).normalized(); r = Vector((0, 0, 1)).cross(d).normalized(); u = d.cross(r); cam.matrix_world = Matrix.Translation(Vector(at) + d * 60) @ Matrix((r, u, d)).transposed().to_4x4(); cam.data.ortho_scale = width
    p = os.path.join(HERE, 'model', '_tmp.png'); s.render.filepath = p; bpy.ops.render.render(write_still=True); im = bpy.data.images.load(p); a = np.array(im.pixels[:], np.float32).reshape(h, w, 4); bpy.data.images.remove(im); os.remove(p); return a
CLEAN = ('efams_r', 'efams_l', 'radar_neck', 'radar_dome'); RADAR = ('radar_neck', 'radar_dome')
a = [shot((0, -1.1, .7), (1, 1, .5), 12.5, CLEAN), shot((0, -1.1, .7), (-1, -1, .6), 12.5, RADAR)]
for k, g in (('r', -1), ('l', 1)): turn('door_' + k, (0, 1, 0), g * P.OPEN)
turn('gun_turret', (0, 0, 1), -50); turn('gun', (1, 0, 0), -20); turn('sight', (0, 0, 1), -50); turn('sensor', (0, 0, 1), -30)
a += [shot((0, 1.2, .2), (1, 1.1, .25), 7.5, RADAR), shot((0, -.2, .3), (.7, 1, -.45), 7.5, ('efams_r', 'efams_l', 'main_rotor', *RADAR)), shot((0, -6.3, .6), (1, .35, .3), 5.2, CLEAN), shot((0, -.6, 1.2), (1, .9, .4), 12.5, ())]
g = np.concatenate([np.concatenate(a[i:i + 2], 1) for i in (4, 2, 0)], 0); im = bpy.data.images.new('p', g.shape[1], g.shape[0]); im.pixels.foreach_set(g.ravel()); im.filepath_raw = os.path.join(HERE, 'model', 'preview.png'); im.file_format = 'PNG'; im.save()
