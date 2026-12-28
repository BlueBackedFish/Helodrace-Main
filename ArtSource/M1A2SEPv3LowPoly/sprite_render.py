"""blender -b --factory-startup -P sprite_render.py -- out_dir north|east|south|west|top     Flat layers of one view: the hull from that side at 64 degrees and
everything on it that can break or open, or (top) the turret from straight above and each part of it about its own axis; every picture as paint and as part
numbers. layers_<view>.json says which picture holds which part in which state. check_* are pictures in one piece for verify_layers.py."""
import json, math, os, sys
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE); sys.dont_write_bytecode = True
import bpy
import parts as P
from mathutils import Matrix, Vector
OUT, VIEW = sys.argv[sys.argv.index('--') + 1:][:2]; OUT = os.path.abspath(OUT); os.makedirs(OUT, exist_ok=True); TOP = VIEW == 'top'
PPM, CELLS, ELEVATION = 1024 / 8.71, 6.5, 64      # pixels per metre: 1024 px are 6.5 cells of 1.34 m, as for the M2A4
C = 1536 if TOP else 1024; UNITS = C / PPM; MID = Vector((0, .30, .9))
bpy.ops.wm.read_factory_settings(use_empty=True); O = bpy.data.objects
for f in ('m1a2', 'm1a2_damage'): bpy.ops.import_scene.gltf(filepath=os.path.join(HERE, 'model', f + '.glb'))
home = {}
for q in P.PARTS:                                                  # the second file brings no nodes: hang its parts on those of the first
    o = O[q['name']]
    if q['kit'] == 'damage' and q['node'] != 'root': w = o.matrix_world.copy(); o.parent = O[q['node']]; bpy.context.view_layer.update(); o.matrix_world = w
bpy.context.view_layer.update()
s = bpy.context.scene; s.render.engine = 'BLENDER_WORKBENCH'; sh = s.display.shading; sh.light = 'FLAT'; s.view_settings.view_transform = 'Standard'; s.render.film_transparent = True; s.render.dither_intensity = 0; s.render.image_settings.compression = 10
cam = O.new('camera', bpy.data.cameras.new('camera')); s.collection.objects.link(cam); s.camera = cam; cam.data.type = 'ORTHO'; cam.data.clip_end = 500; cam.data.ortho_scale = UNITS; s.render.resolution_x = s.render.resolution_y = 2 * C
every = {o for o in O if o.type == 'MESH'}; ID = {o.name: i for i, o in enumerate(sorted(every, key=lambda o: o.name))}
for n, i in ID.items(): O[n].color = ((i % 16 + 1) / 17, (i // 16 % 16 + 1) / 17, (i // 256 + 1) / 17, 1)
turns = {k for k, (_, by) in P.PIVOT.items() if by == 'turret'} | {'turret'}; group = lambda want: {q['name'] for q in P.PARTS if (q['node'] in turns) == want and q['kit'] is None and q['name'] not in P.NO_PICTURE}
HULL, TURRET = group(False), group(True); part = {k: (set(P.COMPONENT_NODES[k]), set(P.BROKEN[k])) for k in P.COMPONENT}; ids = lambda names: sorted(ID[n] for n in names)
right, up = Vector((1, 0, 0)), Vector((0, 1, 0)); e = math.radians(ELEVATION); pivot = Vector(P.PIVOT['turret'][0])
if not TOP:                                                        # the nose points north, east, south or west on the map; the camera stands to the south of it
    ahead = {'north': (0, 1, 0), 'east': (-1, 0, 0), 'south': (0, -1, 0), 'west': (1, 0, 0)}[VIEW]; ground = Vector(ahead); right = ground.cross(Vector((0, 0, 1))); up = ground * math.sin(e) + Vector((0, 0, math.cos(e)))
def shoot(name, shown, at, kinds=('paint', 'id')):
    back = right.cross(up); cam.matrix_world = Matrix.Translation(at + back * 100) @ Matrix((right, up, back)).transposed().to_4x4()
    for o in every: o.hide_render = o.name not in shown
    for kind in kinds: sh.color_type, s.display.render_aa = ('TEXTURE', '8') if kind == 'paint' else ('OBJECT', 'OFF'); s.render.filepath = os.path.join(OUT, f'{name}_{VIEW}_{kind}.png'); bpy.ops.render.render(write_still=True)
def spot(p, at): d = Vector(p) - at; return [round(C / 2 + d.dot(right) * PPM, 2), round(C / 2 - d.dot(up) * PPM, 2)]
REST = {k: O[k].matrix_world.copy() for k in P.SWING}
def swing(on):
    for k, (axis, deg, *lift) in P.SWING.items(): O[k].matrix_world = Matrix.Translation((0, 0, sum(lift))) @ REST[k] @ Matrix.Rotation(math.radians(deg), 4, axis) if on else REST[k]
    bpy.context.view_layer.update()
pics, order, info = {}, [], {}
if not TOP:
    loose = set().union(*(part[k][0] for k in part), *P.GEAR.values()); hull = HULL - loose; shoot('hull', hull, MID); halves = [(a, b) for a in P.SIDES for b in P.HALVES]; gear = lambda a, b, t, w: part[f'track_{a}_{b}'][t] | part[f'suspension_{a}_{b}'][w] | set(P.GEAR[f'{a}_{b}'])
    for b in P.HALVES:
        for t in (0, 1):
            for w in (0, 1):
                n = f'gear_{b}{t}{w}'; shoot(n, hull.union(*(gear(a, b, t, w) for a in P.SIDES)), MID)
                for a in P.SIDES: pics.setdefault(f'track_{a}_{b}', {})[f'{t}{w}'] = (n, ids(gear(a, b, t, w)))
            n = f'skirt_{b}{t}'; shoot(n, hull.union(*(part[f'skirt_{a}_{b}'][t] for a in P.SIDES)), MID)
            for a in P.SIDES: pics.setdefault(f'skirt_{a}_{b}', {})[str(t)] = (n, ids(part[f'skirt_{a}_{b}'][t]))
    for st in ('0', '1', 'open'):
        swing(st == 'open'); shown = {k: part[k][st == '1'] for k in P.HULL_FIT if st != 'open' or k in P.SWING}; n = f'fit_{st}'; shoot(n, hull.union(*shown.values()), MID)
        for k, m in shown.items(): pics.setdefault(k, {})[st] = (n, ids(m))
    swing(False); far = 'left' if VIEW == 'east' else 'right'; near = 'right' if far == 'left' else 'left'; along = P.HALVES if VIEW != 'south' else P.HALVES[::-1]      # farthest first
    lights = ['headlight_left', 'headlight_right']; order = lights * (VIEW == 'north') + [f'{k}_{a}_{b}' for a in (far, near) for k in ('track', 'skirt') for b in along] + ['engine_deck', 'driver_hatch'] + lights * (VIEW != 'north')
    zero = {k: next(iter(v)) for k, v in pics.items()}; mixed = {**zero, 'track_left_front': '10', 'track_right_rear': '11', 'track_right_front': '01', 'skirt_left_front': '1', 'skirt_right_rear': '1', 'headlight_left': '1', 'engine_deck': '1', 'driver_hatch': 'open'}
    CHECK = {'whole': zero, 'mixed': mixed, 'struck': {k: '11' if k.startswith('track') else '1' for k in pics}}
    for c, st in CHECK.items():
        swing('open' in st.values()); shown = set(hull)
        for k, b in st.items(): shown |= gear(*k.split('_')[1:], int(b[0]), int(b[1])) if k.startswith('track') else part[k][b == '1']
        shoot('check_' + c, shown, MID, ('id',))
    swing(False); info = dict(hull_ids=ids(hull), turret_pivot_pixels=spot(pivot, MID))
else:
    loose = set().union(*(part[k][0] for k in part), *P.HATCHES.values()); fixed = TURRET - loose; at = Vector((*pivot.xy, 0)); shoot('turret', fixed, at); pics['turret'] = {'0': ('turret', ids(fixed))}; info = dict(parts={}); still = ('smoke_launchers', 'blowout_panels', 'gunner_sight')
    for k in [n for n in P.TURRET_ORDER if n != 'turret']:
        own = k in P.PIVOT and k not in P.HATCHES and k != 'gun'; c = Vector((*P.PIVOT[k][0][:2], 0)) if own else at      # what turns by itself has its axis in the middle of its picture
        sets = {'0': set(P.HATCHES[k]), 'open': set(P.HATCHES[k])} if k in P.HATCHES else dict(zip('01', part[k]))
        for st, m in sets.items(): swing(st == 'open'); n = f'{k}_{st}'; shoot(n, m if own or k == 'gun' else m | fixed, c); pics.setdefault(k, {})[st] = (n, ids(m))
        swing(False); d = c - at; info['parts'][k] = dict(offset_pixels=[round(d.x * PPM, 2), round(-d.y * PPM, 2)], turns=own)
    order = P.TURRET_ORDER; zero = {k: '0' for k in order}; CHECK = {'whole': zero, 'struck': {k: 'open' if 'open' in pics[k] else '1' if '1' in pics[k] else '0' for k in order}}
    for c, st in CHECK.items(): swing('open' in st.values()); shoot('check_' + c, fixed.union(*(set(P.HATCHES[k]) if k in P.HATCHES else part[k][b == '1'] for k, b in st.items() if k != 'turret')), at, ('id',))
    swing(False); y = max((O['gun_barrel'].matrix_world @ v.co).y for v in O['gun_barrel'].data.vertices); info['gun_muzzle_metres'] = [0, round(y - pivot.y, 3)]
json.dump(dict(canvas=C, pixels_per_metre=round(PPM, 4), cells_per_1024=CELLS, elevation=ELEVATION, pictures=pics, order=order, check=CHECK, names={i: n for n, i in ID.items()}, **info), open(os.path.join(OUT, f'layers_{VIEW}.json'), 'w'))
