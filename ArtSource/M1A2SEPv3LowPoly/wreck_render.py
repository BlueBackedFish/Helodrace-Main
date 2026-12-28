"""blender -b --factory-startup -P wreck_render.py -- out_dir burnt|blown [north,east,south,west,top]     Flat layers of one wreck, on the canvases of sprite_render.py: the hull from four sides with what lies about it, and
the turret from straight above as it lies (tipped, but turned back to north: whoever draws it turns it by turret_degrees). One picture for every set of kits that the vehicle may have worn."""
import json, math, os, sys
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE); sys.dont_write_bytecode = True
import bpy
import parts_wreck as K
from mathutils import Matrix, Vector
OUT, STATE, VIEWS = (sys.argv[sys.argv.index('--') + 1:] + ['north,east,south,west,top'])[:3]; OUT = os.path.join(os.path.abspath(OUT), STATE); os.makedirs(OUT, exist_ok=True); PPM, MID, e = 1024 / 8.71, Vector((0, .30, .9)), math.radians(64)
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=os.path.join(HERE, 'model', f'm1a2_{STATE}.glb')); O = bpy.data.objects; bpy.context.view_layer.update(); rep = json.load(open(os.path.join(HERE, 'model', f'm1a2_{STATE}.json')))
s = bpy.context.scene; s.render.engine = 'BLENDER_WORKBENCH'; sh = s.display.shading; sh.light = 'FLAT'; s.view_settings.view_transform = 'Standard'; s.render.film_transparent = True; s.render.dither_intensity = 0; s.render.image_settings.compression = 10
cam = O.new('camera', bpy.data.cameras.new('camera')); s.collection.objects.link(cam); s.camera = cam; cam.data.type = 'ORTHO'; cam.data.clip_end = 500
every = sorted((o for o in O if o.type == 'MESH'), key=lambda o: o.name); ID = {o.name: i for i, o in enumerate(every)}
for o in every: i = ID[o.name]; o.color = ((i % 16 + 1) / 17, (i // 16 % 16 + 1) / 17, (i // 256 + 1) / 17, 1)
def shoot(name, view, sets, side, C, at, right, up):
    back = right.cross(up); cam.matrix_world = Matrix.Translation(at + back * 100) @ Matrix((right, up, back)).transposed().to_4x4(); cam.data.ortho_scale = C / PPM; s.render.resolution_x = s.render.resolution_y = 2 * C
    for o in every: o.hide_render = o.parent.name not in {f'wreck_{side}_{k}' for k in ('none', *sets)}
    for kind in ('paint', 'id'): sh.color_type, s.display.render_aa = ('TEXTURE', '8') if kind == 'paint' else ('OBJECT', 'OFF'); s.render.filepath = os.path.join(OUT, f'{name}_{view}_{kind}.png'); bpy.ops.render.render(write_still=True)
pivot = Vector(rep['turret_pivot']); spots = {}
for v, ahead in {'north': (0, 1, 0), 'east': (-1, 0, 0), 'south': (0, -1, 0), 'west': (1, 0, 0)}.items():
    g = Vector(ahead); right = g.cross(Vector((0, 0, 1))); up = g * math.sin(e) + Vector((0, 0, math.cos(e))); d = pivot - MID; spots[v] = [round(512 + d.dot(right) * PPM, 2), round(512 - d.dot(up) * PPM, 2)]
    for n, sets in K.HULLS.items() if v in VIEWS else (): shoot('hull_' + n, v, sets, 'hull', 1024, MID, right, up)
back_ = Matrix.Translation(pivot) @ Matrix.Rotation(math.radians(-rep['turret_yaw']), 4, 'Z') @ Matrix.Translation(-pivot)
for o in [o for o in O if o.name.startswith('wreck_turret')]: o.matrix_world = back_ @ o.matrix_world
bpy.context.view_layer.update()
for n, sets in K.TURRETS.items() if 'top' in VIEWS else (): shoot('turret_' + n, 'top', sets, 'turret', 1536, Vector((*pivot.xy, 0)), Vector((1, 0, 0)), Vector((0, 1, 0)))
if 'top' in VIEWS: json.dump(dict(turret_pivot_pixels=spots, turret_degrees=rep['turret_yaw'], numbers=len(ID)), open(os.path.join(OUT, 'wreck.json'), 'w'))
