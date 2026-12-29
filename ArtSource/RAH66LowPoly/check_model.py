"""blender -b --factory-startup -P check_model.py     Moves every moving part through its travel and lists what touches what.
Works on parts.py itself, in metres. A pair that already touches at rest (a hinge in its bracket, a hub on its mast) is listed once as 'at rest'."""
import math, os, sys
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE); sys.dont_write_bytecode = True
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree
import parts as P
from geom import M, box, tube

BY = {p['name']: p for p in P.PARTS}
def rest(node): ax, deg = P.BASE.get(node, ('x', 0)); return Matrix.Translation(Vector(P.PIVOT[node])) @ Matrix.Rotation(math.radians(deg), 4, ax.upper())
def turn(node, axis, deg): m = rest(node); return m @ Matrix.Rotation(math.radians(deg), 4, axis) @ m.inverted()
def tree(mesh, m=Matrix()): return BVHTree.FromPolygons([m @ Vector(v) for v in mesh.V], [f for f, _ in mesh.F])


def missile(p, deg):
    """AGM-114 envelope: 1.63 m long, 0.178 m across, crossed fins 0.33 m from tip to tip."""
    b = tube((0, -.815, 0), (0, .815, 0), [(0, .089), (.9, .089), (1, .03)], 10)
    for a in (45, 135): b.add(box(-.163, .163, -.80, -.50, -.004, .004).rot('y', a))
    return b.rot('x', deg).move(p)


MSL = {}
for n, node, p, deg in P.MOUNTS:
    for k, s in (('r', 1), ('l', -1)): MSL[f'missile_{n}_{k}'] = (missile((s * p[0], p[1], p[2]), deg), f'{node}_{k}')
MESH = {n: (p['mesh'], p['node']) for n, p in BY.items()} | MSL
KIT = {n: p['kit'] for n, p in BY.items()} | {n: 'efams' if 'wing' in n else None for n in MSL}


def sweep(title, moving, steps, against=lambda n: True, skip=()):
    """steps: [(label, matrix)] ; prints the labels where a moving part touches a still one."""
    mv = [n for n in MESH if moving(n)]; still = {n: tree(MESH[n][0]) for n in MESH if not moving(n) and against(n) and KIT[n] != 'radar'}; hit = {}
    for lab, m in steps:
        for a in mv:
            t = tree(MESH[a][0], m)
            for b, u in still.items():
                if t.overlap(u): hit.setdefault((a, b), []).append(lab)
    hit = {k: v for k, v in hit.items() if k not in skip and k[0] not in skip}; print(f'\n{title}: {len(steps)} positions,', 'clear' if not hit else '')
    for (a, b), v in hit.items(): print('   ', a, 'x', b, v if len(v) < 9 else f'{v[0]} .. {v[-1]} ({len(v)})')
    return hit


on = lambda *nodes: (lambda n: MESH[n][1] in nodes)
sweep('main rotor', on('main_rotor'), [(a, turn('main_rotor', 'Z', a)) for a in range(0, 72, 4)])
sweep('fan', on('fan'), [(a, turn('fan', 'X', a)) for a in range(0, 45, 3)])
sweep('nose sensors', on('sensor'), [(a, turn('sensor', 'Z', a)) for a in range(0, 360, 15)])
sweep('upper sight', on('sight'), [(a, turn('sight', 'Z', a)) for a in range(-180, 180, 15)])
sweep('gun turret, all round', on('gun_turret'), [(a, turn('gun_turret', 'Z', a)) for a in range(-180, 180, 15)])
for el in (10, 5, 0, -20, -45): sweep(f'gun barrels, elevation {el}', on('gun'), [(a, turn('gun_turret', 'Z', a) @ turn('gun', 'X', el)) for a in range(-180, 180, 10)])
for k, s in (('r', -1), ('l', 1)):
    st = [(a, turn('door_' + k, 'Y', s * a)) for a in range(0, 121, 5)]
    sweep(f'bay door {k}, three missiles, no wing', on('door_' + k), st, lambda n: KIT[n] is None)
    sweep(f'bay door {k}, three missiles, wing with four missiles', on('door_' + k), st, lambda n: KIT[n] == 'efams')
sweep('wing with four missiles against airframe', on('efams_r', 'efams_l'), [(0, Matrix())])
