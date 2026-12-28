"""blender -b --factory-startup -P sprite_render.py -- out_dir scheme [variant ...]     Flat renders at twice the master size; sprite_compose.py outlines and shrinks them.
The Avenger turret is a layer of its own, without its whip antennas (thinner than the outline).
The LOSAT comes closed (losat) and with the front flap folded down to fire (losat_ready); its sight is a layer too."""
import math, os, sys
import bpy
from mathutils import Matrix, Vector
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE); sys.dont_write_bytecode = True
from sprite_view import CANVAS, CENTRE, PPM, VIEWS
OUT, SCHEME, *VARIANTS = sys.argv[sys.argv.index('--') + 1:]; os.makedirs(OUT, exist_ok=True)
for variant in VARIANTS or (('soft', 'open', 'crew', 'avenger', 'losat') if SCHEME == 'tan' else ('soft', 'open')):
    bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=os.path.join(HERE, 'model', f'hmmwv_{variant}_{SCHEME}.glb')); O = bpy.data.objects; s = bpy.context.scene
    O['hmmwv'].scale = (1 / .875,) * 3
    s.render.engine = 'BLENDER_WORKBENCH'; sh = s.display.shading; sh.light = 'FLAT'; sh.color_type = 'TEXTURE'; sh.show_backface_culling = True
    s.view_settings.view_transform = 'Standard'; s.render.film_transparent = True; s.display.render_aa = '8'
    cam = O.new('camera', bpy.data.cameras.new('camera')); s.collection.objects.link(cam); s.camera = cam
    cam.data.type = 'ORTHO'; cam.data.clip_end = 500; cam.data.ortho_scale = CANVAS / PPM; s.render.resolution_x = s.render.resolution_y = 2 * CANVAS
    parts = [o for o in O if o.type == 'MESH']; up = lambda o: any(o in O[k].children_recursive for k in ('turret', 'launcher', 'sight') if k in O)
    layers = {variant: [o for o in parts if not up(o)]}
    if variant == 'avenger': layers['avenger_turret'] = [o for o in parts if up(o) and o.name != 'antenna_whips']
    if variant == 'losat': layers['losat_ready'] = layers['losat']; layers['losat_sight'] = [o for o in parts if up(o)]
    for view, (right, above) in VIEWS.items():
        r, u = Vector(right), Vector(above); back = r.cross(u); at = Vector(CENTRE)
        cam.matrix_world = Matrix.Translation(at + back * 100) @ Matrix((r, u, back)).transposed().to_4x4()
        for layer, on in layers.items():
            if view == 'top' and layer not in ('avenger_turret', 'losat_sight'): continue
            if variant == 'losat': O['flap'].rotation_mode = 'XYZ'; O['flap'].rotation_euler[0] = math.pi if layer == 'losat_ready' else 0
            for o in parts: o.hide_render = o not in on
            s.render.filepath = os.path.join(OUT, f'{layer}_{SCHEME}_{view}.png'); bpy.ops.render.render(write_still=True)
