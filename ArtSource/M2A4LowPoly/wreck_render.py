"""blender -b --factory-startup -P wreck_render.py -- wreck.glb out_dir     Flat layers of one wreck, on the canvas of sprite_render.py: the hull from four
sides, tracks and what lies about it included, and the turret from straight above as it lies (tipped, but turned back to north: the game turns that layer)."""
import json, math, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); sys.dont_write_bytecode = True
import bpy
import parts as P
from mathutils import Matrix, Vector
GLB, OUT = sys.argv[sys.argv.index('--') + 1:][:2]; os.makedirs(OUT, exist_ok=True); C, UNITS, ELEVATION = 1024, 7.9, 64
state = GLB[:-4].rsplit('_', 1)[1]; rep = json.load(open(GLB[:-4].rsplit('_', 1)[0] + '_wreck.json'))[state]
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=GLB); O = bpy.data.objects; s = bpy.context.scene; bpy.context.view_layer.update()
s.render.engine = 'BLENDER_WORKBENCH'; sh = s.display.shading; sh.light = 'FLAT'; s.view_settings.view_transform = 'Standard'; s.render.film_transparent = True; s.render.dither_intensity = 0
cam = O.new('camera', bpy.data.cameras.new('camera')); s.collection.objects.link(cam); s.camera = cam; cam.data.type = 'ORTHO'; cam.data.clip_end = 500; cam.data.ortho_scale = UNITS; s.render.resolution_x = s.render.resolution_y = 2 * C
turret, hull = [{o for o in O[n].children_recursive if o.type == 'MESH'} for n in ('wreck_turret', 'wreck_hull')]; every = turret | hull
ID = {o.name: i for i, o in enumerate(sorted(every, key=lambda o: o.name))}
for o in every: i = ID[o.name]; o.color = ((i % 16 + 1) / 17, (i // 16 % 16 + 1) / 17, (i // 256 + 1) / 17, 1)
pivot = O['wreck_turret'].matrix_world.translation.copy(); mid = Vector((-.3125, .63, .9)); info = {}; e = math.radians(ELEVATION)        # same middle as the whole vehicle: the pictures can be swapped
def shoot(name, shown, at, right, up):
    r, u = Vector(right), Vector(up); back = r.cross(u); cam.matrix_world = Matrix.Translation(at + back * 100) @ Matrix((r, u, back)).transposed().to_4x4()
    for o in every: o.hide_render = o not in shown
    for kind, colour, aa in (('paint', 'TEXTURE', '8'), ('id', 'OBJECT', 'OFF')): sh.color_type = colour; s.display.render_aa = aa; s.render.filepath = os.path.join(OUT, f'{name}_{kind}.png'); bpy.ops.render.render(write_still=True)
    d = pivot - at; info[name] = [round(C / 2 + d.dot(r) * C / UNITS, 2), round(C / 2 - d.dot(u) * C / UNITS, 2)]
for name, g in {'north': (1, 0, 0), 'east': (0, 1, 0), 'south': (-1, 0, 0), 'west': (0, -1, 0)}.items():      # sprite_render.py: right hand of the picture on the vehicle
    r = Vector(g) if name in ('north', 'south') else Vector((0, 1 if name == 'east' else -1, 0)); up = Vector((0, 0, 1)).cross(r); shoot('hull_' + name, hull, mid, r, up * math.sin(e) + Vector((0, 0, math.cos(e))))
o = O['wreck_turret']; o.matrix_world = Matrix.Translation(pivot) @ Matrix.Rotation(math.radians(-rep['turret_yaw']), 4, 'Z') @ Matrix.Translation(-pivot) @ o.matrix_world; bpy.context.view_layer.update(); shoot('turret', turret, pivot, (1, 0, 0), (0, 1, 0))
json.dump(dict(canvas=C, units=UNITS, elevation=ELEVATION, turret_pivot_pixels={d: info['hull_' + d] for d in ('north', 'east', 'south', 'west')}, rest_degrees=rep['turret_yaw'], parts={}, same_ids=[[ID[n] for n in g] for g in P.same(ID)]), open(os.path.join(OUT, 'layers.json'), 'w'), indent=1)
