"""blender -b --factory-startup -P check_motion.py [-- job ...]    Turns every moving node through its range and looks for contact with the rest.
Jobs: rotor, tail, gun, sensors (default: all). Hellfires are stood in for by boxes of 1.63 x 0.33 x 0.33 m on every rail."""
import os, sys
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE); sys.dont_write_bytecode = True
import numpy as np
from mathutils import Matrix, Vector
from mathutils.bvhtree import BVHTree
import parts as P, arms
from geom import box
JOBS = sys.argv[sys.argv.index('--') + 1:] if '--' in sys.argv else ['rotor', 'tail', 'gun', 'sensors']


def tree(meshes, T=None):
    V, F = [], []
    for m in meshes:
        k = len(V); V += [Vector(v) for v in m.V]; F += [tuple(i + k for i in f) for f, _ in m.F]
    return BVHTree.FromPolygons([T @ v for v in V] if T else V, F)


def about(node, axis, deg): p = Vector(P.PIVOT[node]); return Matrix.Translation(p) @ Matrix.Rotation(np.radians(deg), 4, axis) @ Matrix.Translation(-p)
def of(*nodes): return [p['mesh'] for p in P.PARTS if p['node'] in nodes]
def rest(*skip, names=()): return [p for p in P.PARTS if p['node'] not in skip and not p['name'].startswith(names or ('\0',))]


missiles = [box(-.165, .165, -.815, .815, -.165, .165).move((s * (P.STATION[st] + p[0]), p[1], p[2])) for s in (1, -1) for _, st, _, p in arms.MOUNTS]
bad = 0
def report(what, n, hits):
    global bad; bad += bool(hits); print(f'{"HIT" if hits else "ok "} {what}: {n} poses', sorted(hits)[:12] if hits else '')


def sweep(what, moving, still, poses):
    trees = [(p['name'], tree([p['mesh']])) for p in still] + ([('missile', tree(missiles))] if what.startswith('gun') else []); hits = {}
    for name, T in poses:
        a = tree(moving, T)
        for n, b in trees:
            if a.overlap(b): hits.setdefault(n, name)
    report(what, len(poses), hits.items())


if 'rotor' in JOBS:          # the mast runs through the hub on purpose
    sweep('main rotor, full turn', of('main_rotor'), rest('main_rotor', 'tail_rotor', names=('mast', 'rotor_well')), [(a, about('main_rotor', 'Z', a)) for a in range(0, 360, 3)])
    tip = max(np.hypot(v[0], v[1]) for m in of('main_rotor') for v in m.V); c = P.PIVOT['tail_rotor']; r = max(np.hypot(v[1] - c[1], v[2] - c[2]) for m in of('tail_rotor') for v in m.V)
    print(f'main rotor radius {tip:.3f} m, gap to the tail rotor circle {abs(c[1]) - r - tip:.3f} m'); bad += abs(c[1]) - r - tip <= 0
if 'tail' in JOBS: sweep('tail rotor, full turn', of('tail_rotor'), rest('tail_rotor', 'main_rotor', names=('tail_rotor_mount', 'whip')), [(a, about('tail_rotor', 'X', a)) for a in range(0, 360, 3)])
if 'gun' in JOBS:
    yaws = range(-90, 91, 6); sweep('gun yoke, 90 degrees to each side', of('gun'), rest('gun', 'gun_pitch', 'main_rotor', names=('gun_ring',)), [(a, about('gun', 'Z', a)) for a in yaws])
    sweep('gun cradle, 11 up to 60 down', of('gun_pitch'), rest('gun', 'gun_pitch', 'main_rotor'), [((a, e), about('gun', 'Z', a) @ about('gun_pitch', 'X', e)) for a in yaws for e in (-60, -45, -30, -15, 0, 11)])
    # the feed chute is a flexible belt that ends on the receiver, so only the rigid yoke counts
    sweep('gun cradle in its yoke', of('gun_pitch'), [p for p in P.PARTS if p['name'] == 'gun_yoke'], [(e, about('gun_pitch', 'X', e)) for e in (-60, -45, -30, -15, 0, 11)])
if 'sensors' in JOBS:
    sweep('TADS, 120 degrees to each side', of('tads'), rest('tads'), [(a, about('tads', 'Z', a)) for a in range(-120, 121, 5)])
    sweep('PNVS, 90 degrees to each side', of('pnvs'), rest('pnvs', names=('sensor_shelf',)), [(a, about('pnvs', 'Z', a)) for a in range(-90, 91, 5)])
print('MOTION', 'FAILED' if bad else 'clear'); sys.stdout.flush(); os._exit(bool(bad))
