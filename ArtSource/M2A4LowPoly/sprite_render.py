"""blender -b --factory-startup -P sprite_render.py -- glb out_dir     Flat RimWorld layers of one variant: the hull from four sides at
64 degrees, the turret from straight above (the game turns that layer), and an id image of each for the lines between parts."""
import colorsys, math, os, sys
import bpy
from mathutils import Matrix, Vector
GLB, OUT = sys.argv[sys.argv.index('--') + 1:][:2]; os.makedirs(OUT, exist_ok=True)
C, UNITS, ELEVATION = 1024, 7.9, 64            # canvas in pixels, canvas in model units, degrees above the horizon (as VehiclePipeline)
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=GLB); O = bpy.data.objects; s = bpy.context.scene; s.frame_set(0); bpy.context.view_layer.update()
s.render.engine = 'BLENDER_WORKBENCH'; sh = s.display.shading; sh.light = 'FLAT'; s.view_settings.view_transform = 'Standard'; s.render.film_transparent = True; s.render.dither_intensity = 0
cam = O.new('camera', bpy.data.cameras.new('camera')); s.collection.objects.link(cam); s.camera = cam; cam.data.type = 'ORTHO'; cam.data.clip_end = 500; cam.data.ortho_scale = UNITS
s.render.resolution_x = s.render.resolution_y = 2 * C
turret = {o for o in O['turret'].children_recursive if o.type == 'MESH'}; hull = {o for o in O if o.type == 'MESH'} - turret
skip = {o for o in turret | hull if o.name in ('antenna_left', 'antenna_right', 'rear_antenna_whip')}                  # wires thinner than a pixel only swell the outline
for i, o in enumerate(sorted(turret | hull, key=lambda o: o.name)): o.color = (*(((i * k) % 97 + 1) / 98 for k in (1, 23, 61)), 1)
pivot = O['turret'].matrix_world.translation.copy()
V = [o.matrix_world @ Vector(c) for o in hull for c in o.bound_box]; mid = Vector(((min(v.x for v in V) + max(v.x for v in V)) / 2, .63, .9))
e = math.radians(ELEVATION); info = {}
def shoot(name, shown, at, right, up):
    r, u = Vector(right), Vector(up); back = r.cross(u); cam.matrix_world = Matrix.Translation(at + back * 100) @ Matrix((r, u, back)).transposed().to_4x4()
    for o in turret | hull: o.hide_render = o not in shown
    for kind, colour, aa in (('paint', 'TEXTURE', '8'), ('id', 'OBJECT', 'OFF')):
        sh.color_type = colour; s.display.render_aa = aa; s.render.filepath = os.path.join(OUT, f'{name}_{kind}.png'); bpy.ops.render.render(write_still=True)
    d = pivot - at; info[name] = [round(C / 2 + d.dot(r) * C / UNITS, 2), round(C / 2 - d.dot(u) * C / UNITS, 2)]
for name, (fx, fy) in {'north': (0, 1), 'east': (1, 0), 'south': (0, -1), 'west': (-1, 0)}.items():
    # screen direction (fx, fy) is where the nose points; the camera stands to the south of the map
    ground_up = Vector((fx * -1, fy, 0)) if fx else Vector((0, fy, 0)); ground_up = Vector((-1, 0, 0)) if fx == 1 else Vector((1, 0, 0)) if fx == -1 else Vector((0, fy, 0))
    right = ground_up.cross(Vector((0, 0, 1))); shoot('hull_' + name, hull - skip, mid, right, ground_up * math.sin(e) + Vector((0, 0, math.cos(e))))
shoot('turret_north', turret - skip, pivot, (1, 0, 0), (0, 1, 0))
import json; json.dump(dict(canvas=C, units=UNITS, elevation=ELEVATION, turret_pivot_pixels={k[5:]: v for k, v in info.items() if k.startswith('hull')}), open(os.path.join(OUT, 'layers.json'), 'w'), indent=1)
