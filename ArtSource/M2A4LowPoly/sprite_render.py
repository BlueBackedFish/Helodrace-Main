"""blender -b --factory-startup -P sprite_render.py -- glb out_dir     Flat RimWorld layers of one variant: the hull from four sides at
64 degrees with the roof hatch and the ramp shut and open, the turret from straight above (the game turns that layer), each part of the turret
that moves on its own about its own axis, the running gear (half tracks with their road wheels), the skirts and the engine deck whole and broken, and an id image of each for the lines between parts."""
import colorsys, math, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); sys.dont_write_bytecode = True
import bpy
import parts as P
from mathutils import Matrix, Vector
GLB, OUT = sys.argv[sys.argv.index('--') + 1:][:2]; os.makedirs(OUT, exist_ok=True); DAMAGE = GLB.replace('_full', '').replace('.glb', '_damage.glb')
C, UNITS, ELEVATION = 1024, 7.9, 64            # canvas in pixels, canvas in model units, degrees above the horizon (as VehiclePipeline)
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=GLB); bpy.ops.import_scene.gltf(filepath=DAMAGE); O = bpy.data.objects; s = bpy.context.scene; s.frame_set(0); bpy.context.view_layer.update()
s.render.engine = 'BLENDER_WORKBENCH'; sh = s.display.shading; sh.light = 'FLAT'; s.view_settings.view_transform = 'Standard'; s.render.film_transparent = True; s.render.dither_intensity = 0
cam = O.new('camera', bpy.data.cameras.new('camera')); s.collection.objects.link(cam); s.camera = cam; cam.data.type = 'ORTHO'; cam.data.clip_end = 500; cam.data.ortho_scale = UNITS
s.render.resolution_x = s.render.resolution_y = 2 * C
for o in O: o.animation_data_clear()
def below(n): return {o for o in O[n].children_recursive if o.type == 'MESH'} | ({O[n]} if O[n].type == 'MESH' else set())
turret = below('turret'); hull = {o for o in O if o.type == 'MESH'} - turret
broken = {o for o in hull if o.name.endswith('_broken')}; wrecks = {o for o in broken if not o.name.startswith(('track', 'skirt', 'suspension', 'engine'))}; broken -= wrecks
# layers over the hull, by what the game can break: whole and broken meshes of the tracks, the road wheels and the skirts of each half of each side
SIDE = {(k, h, b): ({O[f'{k}_{h}_broken']} if b else {O[n] for n in P.DAMAGE[f'{k}_{h}_broken'] if n in O}) for k in ('track', 'suspension', 'skirt') for h in ('left_front', 'left_rear', 'right_front', 'right_rear') for b in (0, 1)}
ENGINE = [{O[n] for n in P.DAMAGE['engine_deck_broken']}, {O['engine_deck_broken']}]
for (k, h, b), m in SIDE.items():                                  # wheels that nothing knocks off still belong to the picture of the tracks
    if k == 'suspension': m |= {O[f'{t}_{h.split("_")[0]}_{i}'] for t in ('wheel', 'wheel_inner', 'arm') for i in ((1, 2) if h.endswith('front') else (6,))}
layer = lambda k, b: set().union(*(m for (q, _, c), m in SIDE.items() if q == k and c == b)); whole = layer('track', 0) | layer('suspension', 0) | layer('skirt', 0) | ENGINE[0]; hull -= broken | whole | wrecks
skip = {o for o in turret | hull if o.name in ('antenna_left', 'antenna_right', 'rear_antenna_whip')}      # wires thinner than a pixel only swell the outline
# layers of the turret that move on their own: meshes, node they turn about, and how that node is turned for the picture (always pointing north)
MOVING = {'gun': (below('gun_barrel'), 'gun', ()), 'civ': (below('civ'), 'civ', ()), 'tow_stowed': (below('tow_launcher'), 'tow_launcher', ()), 'tow_deployed': (below('tow_launcher'), 'tow_launcher', ('Y', 90))}
for k, rest in (('ifl_launcher_r', 0), ('ifl_launcher_l', 180)):
    if k in O: MOVING[k] = ({o for o in below(k) if not o.name.endswith('_turntable')}, k, ('Z', rest))
SIGHT = Vector((-.7505, .5, 2.3)); MOVING['gunner_sight'] = (below('gunner_sight') | below('base_130') | below('base_135'), SIGHT, ()); MOVING['gunner_sight_broken'] = ({O['gunner_sight_broken']}, SIGHT, ())      # does not turn: centred on itself
MOVING['gun_broken'] = ({O['gun_broken']}, 'gun', ()); MOVING['tow_broken'] = ({O['tow_broken']}, 'tow_launcher', ())
for k in ('ifl_launcher_r', 'ifl_launcher_l'):
    if k in O: MOVING[k + '_broken'] = ({O[k + '_broken']}, k, MOVING[k][2])
fixed = turret - skip - set().union(*(m for m, _, _ in MOVING.values()))
every = turret | hull | broken | whole | wrecks; ID = {}
for i, o in enumerate(sorted(every, key=lambda o: o.name)): ID[o.name] = i; o.color = ((i % 16 + 1) / 17, (i // 16 % 16 + 1) / 17, (i // 256 + 1) / 17, 1)
pivot = O['turret'].matrix_world.translation.copy()
V = [o.matrix_world @ Vector(c) for o in hull | whole for c in o.bound_box]; mid = Vector(((min(v.x for v in V) + max(v.x for v in V)) / 2, .63, .9))
e = math.radians(ELEVATION); info = {}
def shoot(name, shown, at, right, up):
    r, u = Vector(right), Vector(up); back = r.cross(u); cam.matrix_world = Matrix.Translation(at + back * 100) @ Matrix((r, u, back)).transposed().to_4x4()
    for o in every: o.hide_render = o not in shown
    for kind, colour, aa in (('paint', 'TEXTURE', '8'), ('id', 'OBJECT', 'OFF')):
        sh.color_type = colour; s.display.render_aa = aa; s.render.filepath = os.path.join(OUT, f'{name}_{kind}.png'); bpy.ops.render.render(write_still=True)
    d = pivot - at; info[name] = [round(C / 2 + d.dot(r) * C / UNITS, 2), round(C / 2 - d.dot(u) * C / UNITS, 2)]
def turned(node, axis=None, angle=0):
    o = O[node]; o.matrix_world = PLACE[node] @ Matrix.Rotation(math.radians(angle), 4, axis) if axis else PLACE[node]; bpy.context.view_layer.update()
PLACE = {k: O[k].matrix_world.copy() for k in ('ramp', 'roof_hatch_hinge', *(n for _, n, _ in MOVING.values() if isinstance(n, str)))}
for state, (roof, ramp) in {'': (0, 0), 'roof_open_': (100, 0), 'ramp_open_': (0, 90), 'roof_open_ramp_open_': (100, 90)}.items():
    turned('roof_hatch_hinge', 'X', roof); turned('ramp', 'X', ramp)
    for name, (fx, fy) in {'north': (0, 1), 'east': (1, 0), 'south': (0, -1), 'west': (-1, 0)}.items():
        # screen direction (fx, fy) is where the nose points; the camera stands to the south of the map
        ground_up = Vector((-1, 0, 0)) if fx == 1 else Vector((1, 0, 0)) if fx == -1 else Vector((0, fy, 0))
        right = ground_up.cross(Vector((0, 0, 1))); shoot('hull_' + state + name, hull - skip, mid, right, ground_up * math.sin(e) + Vector((0, 0, math.cos(e))))
        if not state:                                              # drawn over the hull, so only what the hull leaves visible of them is kept (see sprite_compose.py)
            up = ground_up * math.sin(e) + Vector((0, 0, math.cos(e)))
            for t in (0, 1):
                for w in (0, 1): shoot(f'gear{t}{w}_{name}', hull - skip | ENGINE[0] | layer('track', t) | layer('suspension', w), mid, right, up)
                shoot(f'skirt{t}_{name}', hull - skip | ENGINE[0] | layer('skirt', t), mid, right, up); shoot(f'engine{t}_{name}', hull - skip | layer('skirt', 0) | ENGINE[t], mid, right, up)
top = ((1, 0, 0), (0, 1, 0)); shoot('turret', fixed, pivot, *top); parts = {}
for k, (m, node, turn) in MOVING.items():
    if isinstance(node, str): at = PLACE[node].translation; turned(node, *turn); extra = {o: o.matrix_world.copy() for o in m & wrecks}
    else: at, extra = node, {}
    for o in extra:
        if turn: o.matrix_world = Matrix.Translation(at) @ Matrix.Rotation(math.radians(turn[1]), 4, turn[0]) @ Matrix.Translation(-at) @ extra[o]
    shoot(k, m, at, *top)
    for o, w in extra.items(): o.matrix_world = w
    if isinstance(node, str): turned(node)
    d = at - pivot; parts[k] = dict(offset_pixels=[round(d.x * C / UNITS, 2), round(-d.y * C / UNITS, 2)], rest_degrees=turn[1] if turn and turn[0] == 'Z' else 0)
import json; json.dump(dict(canvas=C, units=UNITS, elevation=ELEVATION, turret_pivot_pixels={d: info['hull_' + d] for d in ('north', 'east', 'south', 'west')}, parts=parts, side_ids={f'{k}_{h}_{b}': sorted(ID[o.name] for o in m) for (k, h, b), m in SIDE.items()} | {f'engine_{b}': sorted(ID[o.name] for o in m) for b, m in enumerate(ENGINE)}, same_ids=[ID[n] for n in ('hull', 'engine_deck', 'engine_deck_broken')]), open(os.path.join(OUT, 'layers.json'), 'w'), indent=1)
