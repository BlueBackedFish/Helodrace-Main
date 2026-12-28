"""python compare.py work_dir     Before / after sheet: base model, M2A4, M2A4 full, in the base colours and in tan. Runs Blender itself, writes model/preview.png."""
import os, subprocess, sys
sys.dont_write_bytecode = True
from PIL import Image, ImageDraw, ImageFont
HERE = os.path.dirname(os.path.abspath(__file__)); SRC = os.path.expanduser('~/Downloads/low-poly-m3a3-bradley/source/model.gltf'); BLENDER = r'C:\Program Files\Blender Foundation\Blender 5.1\blender.exe'
JOB = '''
import bpy, sys, os
from mathutils import Vector
glb, out = sys.argv[sys.argv.index('--') + 1:]
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=glb); s = bpy.context.scene; s.frame_set(0); bpy.context.view_layer.update()
for o in bpy.data.objects:
    if o.type == 'MESH' and (o.matrix_world @ Vector(o.bound_box[0])).x > 2: o.hide_render = True        # the missiles lying beside the base model
s.render.engine = 'BLENDER_WORKBENCH'; sh = s.display.shading; sh.light = 'FLAT'; sh.color_type = 'TEXTURE'; sh.show_object_outline = True
s.view_settings.view_transform = 'Standard'; s.render.film_transparent = True; s.render.resolution_x = s.render.resolution_y = 800
cam = bpy.data.objects.new('c', bpy.data.cameras.new('c')); s.collection.objects.link(cam); s.camera = cam; cam.data.type = 'ORTHO'; cam.data.ortho_scale = 6.3; cam.data.clip_end = 200
for n, d in (('front', (-1, 1.05, .8)), ('rear', (1, -1.05, .8)), ('top', (0, 0, 1))):
    d = Vector(d).normalized(); cam.location = Vector((-.31, .6, 1.2)) + d * 50; cam.rotation_euler = (0, 0, 0) if n == 'top' else d.to_track_quat('Z', 'Y').to_euler(); s.render.filepath = f'{out}_{n}.png'; bpy.ops.render.render(write_still=True)
'''
W = os.path.abspath(sys.argv[1]); os.makedirs(W, exist_ok=True); job = os.path.join(W, 'job.py'); open(job, 'w').write(JOB)
M = lambda n: os.path.join(HERE, 'model', n + '.glb')
rows = [('M3A3 (base model)', SRC, 'm3a3'), ('M2A4, base colours', M('m2a4_base'), 'b'), ('M2A4 full, base colours', M('m2a4_base_full'), 'bf'), ('M2A4, tan', M('m2a4_tan'), 't'), ('M2A4 full, tan', M('m2a4_tan_full'), 'tf')]
for p in [subprocess.Popen([BLENDER, '-b', '--factory-startup', '-P', job, '--', src, os.path.join(W, k)], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL) for _, src, k in rows]: assert p.wait() == 0
g = Image.new('RGBA', (5 * 560, 3 * 560), (138, 143, 128, 255)); f = ImageFont.load_default(26)
for i, (label, _, k) in enumerate(rows):
    for j, v in enumerate(('front', 'rear', 'top')): g.alpha_composite(Image.open(os.path.join(W, f'{k}_{v}.png')).convert('RGBA').resize((560, 560), Image.LANCZOS), (i * 560, j * 560))
    ImageDraw.Draw(g).text((i * 560 + 14, 10), label, (0, 0, 0), f)
g.convert('RGB').save(os.path.join(HERE, 'model', 'preview.png'))
