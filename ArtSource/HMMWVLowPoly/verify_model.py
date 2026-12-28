"""blender -b --factory-startup -P verify_model.py [-- model_dir]     Opens every GLB again: triangles, material, kits, and that each moving group turns its parts about its pivot."""
import glob, json, math, os, sys
import bpy
import numpy as np
from mathutils import Matrix
HERE = os.path.dirname(os.path.abspath(__file__)); D = sys.argv[sys.argv.index('--') + 1] if '--' in sys.argv else os.path.join(HERE, 'model')
sys.path.insert(0, HERE); sys.dont_write_bytecode = True
import parts as P
rep = json.load(open(os.path.join(D, 'report.json'))); bad = list(rep['warnings']); AXIS = {'wheel': 'X', 'hood': 'X', 'tailgate': 'X', 'launcher': 'X', 'flap': 'X', 'gun': 'X', 'crowsgun': 'X'}; n = 0
for f in sorted(glob.glob(os.path.join(D, 'hmmwv_*.glb'))):
    bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=f); O = bpy.data.objects; name = os.path.basename(f)[:-4]; variant = name[6:].rsplit('_', 1)[0]; n += 1
    M = [o for o in O if o.type == 'MESH']; t = sum(len(p.vertices) - 2 for o in M for p in o.data.polygons)
    if t != rep['triangles_by_variant'][variant]: bad.append(f'{name}: {t} triangles')
    if len({m.name for o in M for m in o.data.materials}) != 1: bad.append(f'{name}: materials')
    if {o.name for o in M} != {p['name'] for p in P.PARTS if p['kit'] in (None, *rep['kits_by_variant'][variant])}: bad.append(f'{name}: parts of another kit')
    used = {k for k in rep['pivots_m'] if any(p['node'] == k and p['kit'] in (None, *rep['kits_by_variant'][variant]) for p in P.PARTS)} | {f'steer_{s}' for s in 'lr'}
    world = lambda o: np.array([(o.matrix_world @ v.co)[:] for v in o.data.vertices])
    for k, p in rep['pivots_m'].items():
        if k == 'hull': continue
        if k not in used:
            if k in O: bad.append(f'{name}: {k} is empty')
            continue
        e = O[k]; inside = [o for o in M if o in e.children_recursive]; bpy.context.view_layer.update()
        if not inside: bad.append(f'{name}: {k} moves nothing'); continue
        at = np.array(e.matrix_world.translation) / .875
        if abs(at - p).max() > 1e-4: bad.append(f'{name}: {k} pivot {at}')
        other = [o for o in M if o not in inside]; a, b = [world(o) for o in inside], [world(o) for o in other]; keep = e.matrix_world.copy()
        turn = Matrix.Translation(keep.translation) @ Matrix.Rotation(math.radians(30), 4, AXIS.get(k.split('_')[0], 'Z')) @ Matrix.Translation(-keep.translation)
        e.matrix_world = turn @ keep; bpy.context.view_layer.update()
        want = [(np.c_[v, np.ones(len(v))] @ np.array(turn).T)[:, :3] for v in a]
        if max(abs(world(o) - w).max() for o, w in zip(inside, want)) > 1e-4 or any(abs(world(o) - v).max() > 1e-6 for o, v in zip(other, b)): bad.append(f'{name}: {k} does not turn cleanly')
        e.matrix_world = keep; bpy.context.view_layer.update()
print('VERIFIED', n, 'files,', len(rep['pivots_m']) - 1, 'pivots, problems:', bad)
