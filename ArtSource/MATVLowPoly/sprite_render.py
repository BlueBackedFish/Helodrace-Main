"""blender -b --factory-startup -P sprite_render.py -- out_dir scheme     Flat renders at twice the master size, one per layer:
hull_full (aerials, spare wheel), hull_slick, turret_open, turret_cover. The thin radio whips and their bases stay in the model only."""
import os, sys
import bpy
from mathutils import Matrix, Vector
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE); sys.dont_write_bytecode = True
from sprite_view import CANVAS, CENTRE, PPM, VIEWS
OUT, SCHEME = sys.argv[sys.argv.index('--') + 1:][:2]; SRC = os.environ.get('MATV_MODEL', os.path.join(HERE, 'model')); os.makedirs(OUT, exist_ok=True)
for variant, layers in (('cover', ('hull_full', 'turret_open', 'turret_cover')), ('slick', ('hull_slick',))):
    bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=os.path.join(SRC, f'matv_{variant}_{SCHEME}.glb')); O = bpy.data.objects; s = bpy.context.scene
    O['matv'].scale = (1 / .875,) * 3
    s.render.engine = 'BLENDER_WORKBENCH'; sh = s.display.shading; sh.light = 'FLAT'; sh.color_type = 'TEXTURE'; sh.show_backface_culling = True
    s.view_settings.view_transform = 'Standard'; s.render.film_transparent = True; s.display.render_aa = '8'
    cam = O.new('camera', bpy.data.cameras.new('camera')); s.collection.objects.link(cam); s.camera = cam
    cam.data.type = 'ORTHO'; cam.data.clip_end = 500; cam.data.ortho_scale = CANVAS / PPM; s.render.resolution_x = s.render.resolution_y = 2 * CANVAS
    parts = [o for o in O if o.type == 'MESH' and o.name not in ('whips', 'whip_base')]; up = [o for o in parts if o.parent.name == 'turret']
    for n in ('whips', 'whip_base'):
        if n in O: O[n].hide_render = True
    for view, (right, above) in VIEWS.items():
        r, u = Vector(right), Vector(above); back = r.cross(u); at = Vector(CENTRE)
        cam.matrix_world = Matrix.Translation(at + back * 100) @ Matrix((r, u, back)).transposed().to_4x4()
        for layer in layers:
            if view == 'top' and not layer.startswith('turret'): continue
            for o in parts: o.hide_render = (o in up) != layer.startswith('turret') or (o.name == 'gpk_cover' and layer == 'turret_open')
            s.render.filepath = os.path.join(OUT, f'{layer}_{SCHEME}_{view}.png'); bpy.ops.render.render(write_still=True)
