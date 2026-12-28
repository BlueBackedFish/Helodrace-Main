"""blender -b --factory-startup -P sprite_render.py -- out_dir scheme [variant ...]     Flat renders at twice the master size; sprite_compose.py outlines and shrinks them."""
import os, sys
import bpy
from mathutils import Matrix, Vector
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE); sys.dont_write_bytecode = True
from sprite_view import CANVAS, CENTRE, PPM, VIEWS
OUT, SCHEME, *VARIANTS = sys.argv[sys.argv.index('--') + 1:]; os.makedirs(OUT, exist_ok=True)
for variant in VARIANTS or ('soft', 'open'):
    bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=os.path.join(HERE, 'model', f'hmmwv_{variant}_{SCHEME}.glb')); O = bpy.data.objects; s = bpy.context.scene
    O['hmmwv'].scale = (1 / .875,) * 3
    s.render.engine = 'BLENDER_WORKBENCH'; sh = s.display.shading; sh.light = 'FLAT'; sh.color_type = 'TEXTURE'; sh.show_backface_culling = True
    s.view_settings.view_transform = 'Standard'; s.render.film_transparent = True; s.display.render_aa = '8'
    cam = O.new('camera', bpy.data.cameras.new('camera')); s.collection.objects.link(cam); s.camera = cam
    cam.data.type = 'ORTHO'; cam.data.clip_end = 500; cam.data.ortho_scale = CANVAS / PPM; s.render.resolution_x = s.render.resolution_y = 2 * CANVAS
    for view, (right, above) in VIEWS.items():
        r, u = Vector(right), Vector(above); back = r.cross(u); at = Vector(CENTRE)
        cam.matrix_world = Matrix.Translation(at + back * 100) @ Matrix((r, u, back)).transposed().to_4x4()
        s.render.filepath = os.path.join(OUT, f'{variant}_{SCHEME}_{view}.png'); bpy.ops.render.render(write_still=True)
