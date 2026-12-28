"""blender -b --factory-startup -P sprite_render.py -- out_dir scheme [variant ...]     Flat renders at twice the master size, one per layer:
body, turret (ring and hatch lid) and, for the tan police variant, the body without the warning light lenses; sprite_compose.py takes their layer from the difference.
For the black scheme also `gun`, the turret of the game: the ring turned half round with its lid open behind the gunner and the M240 of ../HMMWVLowPoly on the front edge."""
import math, os, sys
import bpy
from mathutils import Matrix, Vector
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE); sys.dont_write_bytecode = True
from sprite_view import CANVAS, CENTRE, PPM, VIEWS
from style import SCHEMES
GUN = (0, -.24, 2.80)                 # pintle of the gun: on the plate, in front of the open hatch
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
    if variant == 'police' and SCHEME == 'tan': layers['unlit'] = [o for o in parts if not up(o) and not lens(o)]      # the lenses are the same in every scheme

    def shoot(layers, views):
        for view in views:
            r, u = map(Vector, VIEWS[view]); back = r.cross(u)
            cam.matrix_world = Matrix.Translation(Vector(CENTRE) + back * 100) @ Matrix((r, u, back)).transposed().to_4x4()
            for layer, on in layers.items():
                for o in O:
                    if o.type == 'MESH': o.hide_render = o not in on
                s.render.filepath = os.path.join(OUT, f'{variant}_{SCHEME}_{view}_{layer}.png'); bpy.ops.render.render(write_still=True)

    shoot(layers, [v for v in VIEWS if v != 'top'])
    if variant == 'slick': shoot({'turret': layers['turret']}, ['top'])
    if variant != 'slick' or SCHEME != 'black': continue
    ring = layers['turret']
    for name, axis, angle in (('turret', 2, math.pi), ('hatch', 0, math.radians(105))): O[name].rotation_mode = 'XYZ'; O[name].rotation_euler[axis] = angle
    old = set(O); bpy.ops.import_scene.gltf(filepath=os.path.join(HERE, '..', 'HMMWVLowPoly', 'model', 'hmmwv_m1151_m240_tan.glb')); new = [o for o in O if o not in old]
    truck = next(o for o in new if o.name.startswith('hmmwv')); truck.scale = (1 / .875,) * 3; bpy.context.view_layer.update()
    gun = [o for o in new if o.name.startswith(('m240_', 'gpk_pintle'))]; truck.location = Vector(GUN) - O['m240_receiver'].matrix_world.translation
    flat = bpy.data.materials.new('box'); flat.use_nodes = True; tone = flat.node_tree.nodes.new('ShaderNodeTexImage'); tone.image = bpy.data.images.new('box', 1, 1)       # the box of the HMMWV is tan
    tone.image.pixels = [v / 255 for v in SCHEMES['black']['paint'][3]] + [1]; flat.node_tree.nodes.active = tone; O['m240_ammo'].data.materials[0] = flat
    shoot({'gun': ring + gun}, VIEWS)
