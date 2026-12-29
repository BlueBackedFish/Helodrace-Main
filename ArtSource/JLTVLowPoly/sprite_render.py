"""blender -b --factory-startup -P sprite_render.py -- out_dir scheme [variant ...]     Flat renders at twice the master size, one per layer:
body for every variant and turret (the gunner protection kit) once,
empty (turret) and with each of its guns in the cradle (turretm2, turretmk19, turretm240; see gun.py)."""
import os, sys
import bpy
from mathutils import Matrix, Vector
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE); sys.dont_write_bytecode = True
from sprite_view import CANVAS, CENTRE, PPM, VIEWS
from gun import GUNS, kit
OUT, SCHEME, *VARIANTS = sys.argv[sys.argv.index('--') + 1:]; os.makedirs(OUT, exist_ok=True)
for variant in VARIANTS or ('hgc', 'rws', 'gp'):
    bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=os.path.join(HERE, 'model', f'jltv_{variant}_{SCHEME}.glb')); O = bpy.data.objects; s = bpy.context.scene
    O['jltv'].scale = (1 / .875,) * 3
    s.render.engine = 'BLENDER_WORKBENCH'; sh = s.display.shading; sh.light = 'FLAT'; sh.color_type = 'TEXTURE'; sh.show_backface_culling = True
    s.view_settings.view_transform = 'Standard'; s.render.film_transparent = True; s.display.render_aa = '8'
    cam = O.new('camera', bpy.data.cameras.new('camera')); s.collection.objects.link(cam); s.camera = cam
    cam.data.type = 'ORTHO'; cam.data.clip_end = 500; cam.data.ortho_scale = CANVAS / PPM; s.render.resolution_x = s.render.resolution_y = 2 * CANVAS
    parts = [o for o in O if o.type == 'MESH']; up = lambda o: o.parent.name == 'turret'
    layers = {'body': [o for o in parts if not up(o)]}
    if variant == 'hgc':
        layers['turret'] = [o for o in parts if up(o)]; bpy.context.view_layer.update(); at = Matrix.Translation(O['gun_mount'].matrix_world.translation); axis = O['turret'].matrix_world.translation.y
        for name in GUNS:
            gun = kit(name)
            for o, m in gun.items(): o.matrix_world = at @ m
            bpy.context.view_layer.update(); muzzle = max((o.matrix_world @ v.co).y for o in gun for v in o.data.vertices) - axis
            print('MUZZLE', name, round(muzzle, 3), 'm ahead of the turret axis'); layers['turret' + name] = layers['turret'] + list(gun); parts += gun
    for view, (right, above) in VIEWS.items():
        r, u = Vector(right), Vector(above); back = r.cross(u); at = Vector(CENTRE)
        cam.matrix_world = Matrix.Translation(at + back * 100) @ Matrix((r, u, back)).transposed().to_4x4()
        for layer, on in layers.items():
            if view == 'top' and layer == 'body': continue
            for o in parts: o.hide_render = o not in on or o.name.startswith('whip_')      # a whip is thinner than the outline around it
            s.render.filepath = os.path.join(OUT, f'{variant}_{SCHEME}_{view}_{layer}.png'); bpy.ops.render.render(write_still=True)
