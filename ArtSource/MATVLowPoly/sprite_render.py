"""blender -b --factory-startup -P sprite_render.py -- out_dir scheme     Flat renders at twice the master size, one per layer:
hull_full (aerials, spare wheel), hull_slick, hull_crows (plated roof), turret_open, turret_cover, and turret_mk19 and turret_m240: the open turret with a gun
of the HMMWV on its pintle (gun.py of the JLTV, so that all three trucks carry the same guns; gun_art.py adds the M2HB). The thin radio whips and their bases stay in the model only."""
import importlib.util, os, sys
import bpy
from mathutils import Matrix, Vector
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE); sys.dont_write_bytecode = True
from sprite_view import CANVAS, CENTRE, PPM, VIEWS
spec = importlib.util.spec_from_file_location('jltv_gun', os.path.join(HERE, '..', 'JLTVLowPoly', 'gun.py')); jltv_gun = importlib.util.module_from_spec(spec); spec.loader.exec_module(jltv_gun)
GUNS = ('mk19', 'm240')
OUT, SCHEME = sys.argv[sys.argv.index('--') + 1:][:2]; SRC = os.environ.get('MATV_MODEL', os.path.join(HERE, 'model')); os.makedirs(OUT, exist_ok=True)
for variant, layers in (('cover', ('hull_full', 'turret_open', 'turret_cover', *(f'turret_{g}' for g in GUNS if SCHEME == 'tan'))), ('slick', ('hull_slick',)), ('crows', ('hull_crows',))):
    bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=os.path.join(SRC, f'matv_{variant}_{SCHEME}.glb')); O = bpy.data.objects; s = bpy.context.scene
    O['matv'].scale = (1 / .875,) * 3
    s.render.engine = 'BLENDER_WORKBENCH'; sh = s.display.shading; sh.light = 'FLAT'; sh.color_type = 'TEXTURE'; sh.show_backface_culling = True
    s.view_settings.view_transform = 'Standard'; s.render.film_transparent = True; s.display.render_aa = '8'
    cam = O.new('camera', bpy.data.cameras.new('camera')); s.collection.objects.link(cam); s.camera = cam
    cam.data.type = 'ORTHO'; cam.data.clip_end = 500; cam.data.ortho_scale = CANVAS / PPM; s.render.resolution_x = s.render.resolution_y = 2 * CANVAS
    parts = [o for o in O if o.type == 'MESH' and o.name not in ('whips', 'whip_base')]; up = [o for o in parts if o.parent.name == 'turret']
    for n in ('whips', 'whip_base'):
        if n in O: O[n].hide_render = True
    of = {}                                                             # gun mesh: its layer
    if variant == 'cover' and SCHEME == 'tan':
        bpy.context.view_layer.update(); at = Matrix.Translation(O['gun'].matrix_world.translation); axis = O['turret'].matrix_world.translation.y
        for g in GUNS:
            for o, m in jltv_gun.kit(g).items(): o.matrix_world = at @ m; of[o] = f'turret_{g}'
            bpy.context.view_layer.update(); print('MUZZLE', g, round(max((o.matrix_world @ v.co).y for o in of if of[o] == f'turret_{g}' for v in o.data.vertices) - axis, 3), 'm ahead of the turret axis')
    for view, (right, above) in VIEWS.items():
        r, u = Vector(right), Vector(above); back = r.cross(u); at = Vector(CENTRE)
        cam.matrix_world = Matrix.Translation(at + back * 100) @ Matrix((r, u, back)).transposed().to_4x4()
        for layer in layers:
            if view == 'top' and not layer.startswith('turret'): continue
            for o in parts: o.hide_render = (o in up) != layer.startswith('turret') or (o.name == 'gpk_cover' and layer != 'turret_cover')
            for o, l in of.items(): o.hide_render = l != layer
            s.render.filepath = os.path.join(OUT, f'{layer}_{SCHEME}_{view}.png'); bpy.ops.render.render(write_still=True)
