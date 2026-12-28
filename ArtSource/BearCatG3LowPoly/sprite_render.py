"""blender -b --factory-startup -P sprite_render.py -- out_dir scheme [variant ...]     Flat renders at twice the master size, one per layer:
body, turret (ring and hatch lid) and, for the police variant, the lenses of the warning lights."""
import os, sys
import bpy
from mathutils import Matrix, Vector
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE); sys.dont_write_bytecode = True
from sprite_view import CANVAS, CENTRE, PPM, VIEWS
OUT, SCHEME, *VARIANTS = sys.argv[sys.argv.index('--') + 1:]; os.makedirs(OUT, exist_ok=True)
for variant in VARIANTS or ('police', 'field', 'slick'):
    bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=os.path.join(HERE, 'model', f'bearcat_g3_{variant}_{SCHEME}.glb')); O = bpy.data.objects; s = bpy.context.scene
    O['bearcat_g3'].scale = (1 / .875,) * 3
    s.render.engine = 'BLENDER_WORKBENCH'; sh = s.display.shading; sh.light = 'FLAT'; sh.color_type = 'TEXTURE'; sh.show_backface_culling = True
    s.view_settings.view_transform = 'Standard'; s.render.film_transparent = True; s.display.render_aa = '8'
    cam = O.new('camera', bpy.data.cameras.new('camera')); s.collection.objects.link(cam); s.camera = cam
    cam.data.type = 'ORTHO'; cam.data.clip_end = 500; cam.data.ortho_scale = CANVAS / PPM; s.render.resolution_x = s.render.resolution_y = 2 * CANVAS
    parts = [o for o in O if o.type == 'MESH']; up = lambda o: o.parent.name in ('turret', 'hatch')
    lens = lambda o: o.name.startswith(('lightbar_lens', 'pod_front_lens', 'pod_back_lens', 'back_flash_l', 'back_flash_r', 'grille_flash'))
    layers = {'body': [o for o in parts if not up(o)]}
    if variant == 'slick': layers['turret'] = [o for o in parts if up(o)]                      # the same on every variant
    if variant == 'police': layers['lights'] = [o for o in parts if lens(o)]
    for view, (right, above) in VIEWS.items():
        r, u = Vector(right), Vector(above); back = r.cross(u); at = Vector(CENTRE)
        cam.matrix_world = Matrix.Translation(at + back * 100) @ Matrix((r, u, back)).transposed().to_4x4()
        for layer, on in layers.items():
            if view == 'top' and layer != 'turret': continue
            for o in parts: o.hide_render = o not in on
            hold = layer == 'lights'                         # the rest of the vehicle still hides lenses on the far side
            for o in parts:
                o.is_holdout = hold and o not in on
                if o.is_holdout: o.hide_render = False
            s.render.filepath = os.path.join(OUT, f'{variant}_{SCHEME}_{view}_{layer}.png'); bpy.ops.render.render(write_still=True)
