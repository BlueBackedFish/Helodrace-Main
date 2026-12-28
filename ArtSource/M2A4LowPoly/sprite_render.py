"""blender -b --factory-startup -P sprite_render.py -- glb out_dir [--game]     Flat RimWorld layers of one variant: the bare hull from four sides at 64
degrees and everything the game can break, open or lose on it (running gear, skirts, engine deck, ramp, hatches, headlights, each reactive armour module),
the turret from straight above (the game turns that layer), each part of the turret that moves on its own about its own axis, and an id image of each.
layers.json says which picture holds which part in which state, and in which order the parts go over the hull. check_* are pictures in one piece for verify_layers.py.
--game: what the game can fit and lose one by one as well, for game_export.py: cooling unit, blocks, Iron Fist and reactive armour of the turret apart from the bare
turret, and the skirts of the plain variant in the seven plates a side that the game counts."""
import json, math, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__))); sys.dont_write_bytecode = True
import bmesh, bpy
import parts as P
from mathutils import Matrix, Vector
GLB, OUT = sys.argv[sys.argv.index('--') + 1:][:2]; GAME = '--game' in sys.argv; FULL = GLB.endswith('_full.glb'); os.makedirs(OUT, exist_ok=True); DAMAGE = GLB.replace('_full', '').replace('.glb', '_damage.glb')
C, UNITS, ELEVATION = 1024, 7.9, 64            # canvas in pixels, canvas in model units, degrees above the horizon (as VehiclePipeline)
bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=GLB); bpy.ops.import_scene.gltf(filepath=DAMAGE); O = bpy.data.objects
if GAME and FULL: bpy.ops.import_scene.gltf(filepath=DAMAGE.replace('_damage', '_brat_turret'))
s = bpy.context.scene; s.frame_set(0); bpy.context.view_layer.update()
s.render.engine = 'BLENDER_WORKBENCH'; sh = s.display.shading; sh.light = 'FLAT'; s.view_settings.view_transform = 'Standard'; s.render.film_transparent = True; s.render.dither_intensity = 0; s.render.image_settings.compression = 25
cam = O.new('camera', bpy.data.cameras.new('camera')); s.collection.objects.link(cam); s.camera = cam; cam.data.type = 'ORTHO'; cam.data.clip_end = 500; cam.data.ortho_scale = UNITS
s.render.resolution_x = s.render.resolution_y = 2 * C
for o in O: o.animation_data_clear()
def below(n): return {o for o in O[n].children_recursive if o.type == 'MESH'} | ({O[n]} if O[n].type == 'MESH' else set())
turret = below('turret'); hull = {o for o in O if o.type == 'MESH'} - turret; broken = {o for o in hull if o.name.endswith('_broken')}; worn = {o for o in hull if o.name.startswith('BRAT_T_')}; hull -= broken | worn
V = [o.matrix_world @ Vector(c) for o in hull for c in o.bound_box]; mid = Vector(((min(v.x for v in V) + max(v.x for v in V)) / 2, .63, .9))
HALVES = [f'{a}_{b}' for a in ('left', 'right') for b in ('front', 'rear')]; TILES = {n: O[n] for n in P.TILES if n in O}
intact = lambda k: set().union(*(below(n) for n in P.DAMAGE[k + '_broken'] if n in O and n not in TILES)); states = lambda k: (intact(k), {O[k + '_broken']})
GEAR = {k + '_' + h: states(k + '_' + h) for k in ('track', 'suspension') for h in HALVES}; SKIRT = {k: states(k) for k in ('skirt_' + h for h in HALVES)}; DECK = {'engine': states('engine_deck')}
FIT = {k: states(k) for k in ('ramp', 'roof_hatch', 'driver_hatch', 'headlight_left', 'headlight_right')}; RAISED = {k: states(k) for k in ('brat_headlight_left', 'brat_headlight_right') if intact(k)}      # raised: over the reactive armour
for h in HALVES:                                                   # wheels that nothing knocks off still belong to the picture of the tracks
    for m in GEAR['suspension_' + h]: m |= {O[f'{t}_{h.split("_")[0]}_{i}'] for t in ('wheel', 'wheel_inner', 'arm') for i in ((1, 2) if h.endswith('front') else (6,))}
every_part = {**GEAR, **SKIRT, **DECK, **FIT, **RAISED}; hull -= set(TILES.values()).union(*(m[0] for m in every_part.values()))
layer = lambda D, b, k='': set().union(*(m[b] for n, m in D.items() if n.startswith(k)))
skip = {o for o in turret | hull if o.name in ('antenna_left', 'antenna_right', 'rear_antenna_whip')}; hull -= skip      # wires thinner than a pixel only swell the outline
SMOKE = [m & turret | (m & broken) for m in states('smoke_launchers')]
# layers of the turret that move on their own: meshes, node they turn about, and how that node is turned for the picture (always pointing north)
MOVING = {'gun': (below('gun_barrel'), 'gun', ()), 'civ': (below('civ'), 'civ', ()), 'tow_stowed': (below('tow_launcher'), 'tow_launcher', ()), 'tow_deployed': (below('tow_launcher'), 'tow_launcher', ('Y', 90))}
for k, rest in (('ifl_launcher_r', 0), ('ifl_launcher_l', 180)):
    if k in O: MOVING[k] = ({o for o in below(k) if not o.name.endswith('_turntable')}, k, ('Z', rest))
SIGHT = Vector((-.7505, .5, 2.3)); MOVING['gunner_sight'] = (below('gunner_sight') | below('base_130') | below('base_135'), SIGHT, ()); MOVING['gunner_sight_broken'] = ({O['gunner_sight_broken']}, SIGHT, ())      # does not turn: centred on itself
MOVING['gun_broken'] = ({O['gun_broken']}, 'gun', ()); MOVING['tow_broken'] = ({O['tow_broken']}, 'tow_launcher', ())
for k in ('ifl_launcher_r', 'ifl_launcher_l'):
    if k in O: MOVING[k + '_broken'] = ({O[k + '_broken']}, k, MOVING[k][2])
COOLING = below('kit_cooling_unit') if GAME and FULL else set(); hull -= COOLING; PLATES = {}
if GAME and not FULL:                                              # the long front plate is two of the game's
    for q in ('left', 'right'):
        o = O[f'skirt_{q}_front_1']; row = []
        for ahead in (True, False):
            c = o.copy(); c.data = o.data.copy(); s.collection.objects.link(c); c.name = f'{o.name}_{"a" if ahead else "b"}'; w = o.matrix_world.inverted(); bm = bmesh.new(); bm.from_mesh(c.data)
            bmesh.ops.bisect_plane(bm, geom=[*bm.verts, *bm.edges, *bm.faces], plane_co=w @ Vector((0, 2.875, 0)), plane_no=(o.matrix_world.to_3x3().transposed() @ Vector((0, 1, 0))).normalized(), clear_inner=ahead, clear_outer=not ahead); bm.to_mesh(c.data); bm.free(); row.append(c)
        bpy.context.view_layer.update()
        for i, c in enumerate([*row, *(O[f'skirt_{q}_{e}'] for e in ('front_2', 'front_3', 'rear_1', 'rear_2', 'rear_3'))], 1): PLATES[f'SKIRT_{q[0].upper()}_{i:02}'] = c
fixed = turret - skip - SMOKE[0] - set().union(*(m for m, _, _ in MOVING.values()))
KIT = {k: below('kit_' + k) & fixed for k in ('turret_blocks', 'iron_fist')} if GAME and FULL else {}; fixed -= set().union(*KIT.values())
every = {o for o in O if o.type == 'MESH'}; ID = {}
for i, o in enumerate(sorted(every, key=lambda o: o.name)): ID[o.name] = i; o.color = ((i % 16 + 1) / 17, (i // 16 % 16 + 1) / 17, (i // 256 + 1) / 17, 1)
pivot = O['turret'].matrix_world.translation.copy()
e = math.radians(ELEVATION); info = {}
def shoot(name, shown, at, right, up, kinds=('paint', 'id')):
    r, u = Vector(right), Vector(up); back = r.cross(u); cam.matrix_world = Matrix.Translation(at + back * 100) @ Matrix((r, u, back)).transposed().to_4x4()
    for o in every: o.hide_render = o not in shown
    for kind, colour, aa in (('paint', 'TEXTURE', '8'), ('id', 'OBJECT', 'OFF')):
        if kind not in kinds: continue
        sh.color_type = colour; s.display.render_aa = aa; s.render.filepath = os.path.join(OUT, f'{name}_{kind}.png'); bpy.ops.render.render(write_still=True)
    d = pivot - at; info[name] = [round(C / 2 + d.dot(r) * C / UNITS, 2), round(C / 2 - d.dot(u) * C / UNITS, 2)]
def turned(node, axis=None, angle=0):
    o = O[node]; o.matrix_world = PLACE[node] @ Matrix.Rotation(math.radians(angle), 4, axis) if axis else PLACE[node]; bpy.context.view_layer.update()
PLACE = {k: O[k].matrix_world.copy() for k in ('ramp', 'roof_hatch_hinge', *(n for _, n, _ in MOVING.values() if isinstance(n, str)))}
ids = lambda m: sorted(ID[o.name] for o in m); pics, order, check = {}, {}, {}
for h in HALVES: pics['track_' + h] = {f'{t}{w}': (f'gear{t}{w}', ids(GEAR['track_' + h][t] | GEAR['suspension_' + h][w])) for t in (0, 1) for w in (0, 1)}      # state: track broken, suspension broken
for D, p in ((SKIRT, 'skirt'), (DECK, 'engine'), (FIT, 'fit'), (RAISED, 'raised')): pics |= {k: {str(b): (f'{p}{b}', ids(m[b])) for b in (0, 1)} for k, m in D.items()}
for k in ('ramp', 'roof_hatch'): pics[k]['open'] = ('fit_open', ids(FIT[k][0]))
BATCH = {}; UNDER = {TILES[n] for v in P.BREAKS.values() for n in v if n in TILES}      # the feet of the raised headlights stand in the gaps of these
for n, (row, col) in P.TILES.items():                              # neighbours in different pictures, so that none hides a part of another
    if n in TILES: BATCH.setdefault(f'tile{row}{col % 2}', set()).add(TILES[n]); pics[n] = {'0': (f'tile{row}{col % 2}', [ID[n]])}
for i, (n, o) in enumerate(PLATES.items()): BATCH.setdefault(f'plate{i % 2}', set()).add(o); pics[n] = {'0': (f'plate{i % 2}', [ID[o.name]])}
if COOLING: BATCH['cooling'] = COOLING; pics['cooling_unit'] = {'0': ('cooling', ids(COOLING))}
def swing(on): turned('roof_hatch_hinge', 'X', 100 * on); turned('ramp', 'X', 90 * on)
rest = {k: next(iter(p)) for k, p in pics.items() if k not in PLATES and k != 'cooling_unit'}; hit = {k: '1' for k in (*FIT, *RAISED, 'engine')} | {k: '11' for k in rest if k.startswith('track')}; lost = {n: None for i, n in enumerate(sorted(TILES)) if i % 3 == 0}
REMOVES = {'skirt_' + h: [n for n in P.DAMAGE[f'skirt_{h}_broken'] if n in TILES] for h in HALVES}
CHECK = {'whole': rest, 'struck': rest | hit | lost, 'bare': rest | {k: '1' for k in SKIRT} | {n: None for v in REMOVES.values() for n in v}}
mesh = lambda k, b: ({TILES[k]} if k in TILES else GEAR[k][int(b[0])] | GEAR[k.replace('track', 'suspension')][int(b[1])] if k.startswith('track') else every_part[k][int(b)]) if b else set()
for d, (fx, fy) in {'north': (0, 1), 'east': (1, 0), 'south': (0, -1), 'west': (-1, 0)}.items():
    # screen direction (fx, fy) is where the nose points; the camera stands to the south of the map
    ground_up = Vector((-1, 0, 0)) if fx == 1 else Vector((1, 0, 0)) if fx == -1 else Vector((0, fy, 0)); right = ground_up.cross(Vector((0, 0, 1))); up = ground_up * math.sin(e) + Vector((0, 0, math.cos(e))); back = right.cross(up)
    snap = lambda name, extra, **k: shoot(f'{name}_{d}', hull | extra, mid, right, up, **k); snap('hull', set())
    for t in (0, 1):
        for w in (0, 1): snap(f'gear{t}{w}', layer(GEAR, t, 'track') | layer(GEAR, w, 'suspension'))
        for D, p in ((SKIRT, 'skirt'), (DECK, 'engine'), (FIT, 'fit'), (RAISED, 'raised')):
            if D: snap(f'{p}{t}', layer(D, t) | (UNDER if D is RAISED else set()))
    swing(1); snap('fit_open', layer(FIT, 0)); swing(0)
    for p, m in BATCH.items(): snap(p, m)
    for k, c in CHECK.items(): snap('check_' + k, set().union(*(mesh(n, b) for n, b in c.items())), kinds=('id',))
    # farthest first. Modules on the side turned away lie behind the hull's other parts, those on the near side in front of them
    away = {'north': ('BRAT_F_',), 'east': ('BRAT_L_', 'BRAT_LL_'), 'south': (), 'west': ('BRAT_R_', 'BRAT_RL_')}[d]; depth = lambda n: sum((TILES[n].matrix_world @ Vector(c)).dot(back) for c in TILES[n].bound_box); tiles = sorted(TILES, key=depth); far = 'left' if d == 'east' else 'right'
    sides = [[f'{k}_{q}_{h}' for k in ('track', 'skirt') for h in ('front', 'rear')] for q in (far, 'left' if far == 'right' else 'right')]
    back_ = [n for n in tiles if away and n.startswith(away)]; order[d] = back_ * (d != 'north') + sides[0] + ['ramp'] + sides[1] + ['headlight_left', 'headlight_right'] + back_ * (d == 'north') + ['engine', 'roof_hatch', 'driver_hatch'] + [n for n in tiles if not (away and n.startswith(away))] + list(RAISED)
modules = {}
for n, o in (*TILES.items(), *PLATES.items(), *((o.name, o) for o in worn)):                                         # where a module sits on the vehicle (+Y nose, +X right, +Z up, middle of the hull 0) and which way it faces
    W = [o.matrix_world @ v.co for v in o.data.vertices]; lo, hi = [Vector([f(v[i] for v in W) for i in range(3)]) for f in (min, max)]; away = (lo + hi) / 2 - Vector((P.CX, .5, 1)); g = max(o.data.polygons, key=lambda f: (round(f.area, 4), (o.matrix_world.to_3x3() @ f.normal).dot(away)))
    face = sum((o.matrix_world.to_3x3() @ f.normal * f.area for f in o.data.polygons if f.normal.dot(g.normal) > .99), Vector()).normalized(); modules[n] = dict(centre=[round(v, 4) for v in (lo + hi) / 2 - Vector((P.CX, 0, 0))], normal=[round(v, 4) for v in face])
top = ((1, 0, 0), (0, 1, 0)); shoot('turret', fixed, pivot, *top); parts = {}; turret_ids = {}
for b, k in enumerate(('smoke_launchers', 'smoke_launchers_broken')): shoot(k, fixed | SMOKE[b], pivot, *top); turret_ids[k] = ids(SMOKE[b]); parts[k] = dict(offset_pixels=[0, 0], rest_degrees=0)      # lies half under the turret: only what shows of it
if KIT: shoot('turret_kits', fixed.union(*KIT.values()), pivot, *top); shoot('turret_tiles', fixed | worn, pivot, *top); turret_ids |= {k: ids(m) for k, m in KIT.items()} | {o.name: [ID[o.name]] for o in worn}
turned('tow_launcher', 'Y', 90); W = [o.matrix_world @ v.co for n in ('tow_tube_upper', 'tow_tube_lower') for o in [O[n]] for v in o.data.vertices]; F = [o.matrix_world @ v.co for o in [O['tow_box']] for v in o.data.vertices]
muzzle = Vector(((min(v.x for v in W) + max(v.x for v in W)) / 2, max(v.y for v in F), 0)) - pivot; turned('tow_launcher'); G = [o.matrix_world @ v.co for o in [O['gun_barrel']] for v in o.data.vertices]
for k, (m, node, turn) in MOVING.items():
    if isinstance(node, str): at = PLACE[node].translation; turned(node, *turn); extra = {o: o.matrix_world.copy() for o in m & broken}
    else: at, extra = node, {}
    for o in extra:
        if turn: o.matrix_world = Matrix.Translation(at) @ Matrix.Rotation(math.radians(turn[1]), 4, turn[0]) @ Matrix.Translation(-at) @ extra[o]
    shoot(k, m, at, *top)
    for o, w in extra.items(): o.matrix_world = w
    if isinstance(node, str): turned(node)
    d = at - pivot; parts[k] = dict(offset_pixels=[round(d.x * C / UNITS, 2), round(-d.y * C / UNITS, 2)], rest_degrees=turn[1] if turn and turn[0] == 'Z' else 0)
json.dump(dict(canvas=C, units=UNITS, elevation=ELEVATION, turret_pivot_pixels={d: info['hull_' + d] for d in order}, parts=parts, order=order, removes={k: v for k, v in REMOVES.items() if v}, breaks={n: k for k, v in P.BREAKS.items() for n in v if n in TILES}, modules=modules, tow_muzzle=[round(muzzle.x, 4), round(muzzle.y, 4)], gun_muzzle=[round((min(v.x for v in G) + max(v.x for v in G)) / 2 - pivot.x, 4), round(max(v.y for v in G) - pivot.y, 4)], pivot=[round(pivot.x - P.CX, 4), round(pivot.y, 4), round(pivot.z, 4)], middle=[round(mid.x - P.CX, 4), mid.y, mid.z], pictures=pics, turret_ids=turret_ids,
               check=CHECK, hull_ids=ids(hull), same_ids=[[ID[n] for n in g] for g in P.same(ID)]), open(os.path.join(OUT, 'layers.json'), 'w'))
