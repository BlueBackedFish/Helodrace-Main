"""python verify_wreck.py     The wrecks: every part closed, nothing under the ground or hanging in the air, no colour of the living vehicle left, the turret lying on the hull with its weight over it, and no hole one can look through."""
import sys
sys.dont_write_bytecode = True
import numpy as np
import parts as P, parts_wreck as W, raster as R, shapes
from sprite_view import VIEWS


def check(s):
    out = []; say = lambda ok, *t: out.append((bool(ok), ' '.join(map(str, (s, *t))))); ps, _ = W.wreck(s); hull, turret = ([p for p in ps if p['turret'] == t] for t in (False, True)); wrong = []
    for p in ps:
        m = p['mesh']; e = {}
        for f, _ in m.F:
            for a, b in zip(f, f[1:] + f[:1]): e[a, b] = e.get((a, b), 0) + 1
        holes = sum((b, a) not in e or c > 1 for (a, b), c in e.items()); big = sum(len(f) - 2 for f, _ in m.F) > 400
        if holes or big: wrong.append((p['name'], holes, big))
    say(not wrong, len(ps), 'parts closed, none over 400 triangles', wrong)
    ground = min(v[2] for p in ps for v in p['mesh'].V); loose = {p['name']: min(v[2] for v in p['mesh'].V) for p in ps if p['name'] in ('blown_lid', 'blown_plate', 'blown_foam', 'blown_scrap')}; say(ground > -.05 and all(-.03 < z < .06 for z in loose.values()), f'lowest point {ground:.3f} m, on the ground:', sorted(loose))
    alive = set(shapes.style.PALETTE['paint'] + shapes.style.PALETTE['glass'] + shapes.style.PALETTE['lamp'] + shapes.style.PALETTE['wood']); left = {p['name'] for p in ps for c in map(tuple, R.bake([p])[1].tolist()) if c in alive}; say(not left, 'all burnt', left)
    top, under = W.height(hull, True), W.height([p for p in turret if p['name'] not in ('turret_basket', 'ammo_drum', 'ammo_drum_bands', 'seat_post')], False);      # those hang inside the hull
    q = np.where((under < 9) & (top > -9), under - top, 9); say(-.16 < q.min() < .01, f'turret meets the hull, deepest {-q.min() * 100:.1f} cm'); c = np.mean([v for p in turret if p['name'] == 'turret_shell' for v in p['mesh'].V], 0); say(abs(c[0]) < .9 and -1.9 < c[1] < .9, f'its weight is over the hull, x {c[0]:.2f} y {c[1]:.2f}')
    B, k = 100, np.array((0, -.2, P.ROOF))                                                # the patch of roof round the hole must be filled from everywhere
    for d, v in [('above', np.eye(3)), *((d, R.axes(v)) for d, v in VIEWS.items())]: _, who, _ = R.draw(R.bake(hull), v, (90 - k @ v[0] * B, 90 + k @ v[1] * B), B, 180, 180); say((who >= 0).all(), 'no see-through from', d, int((who < 0).sum()))
    return out


if __name__ == '__main__':
    from concurrent.futures import ProcessPoolExecutor
    with ProcessPoolExecutor(2) as pool: res = [r for o in pool.map(check, W.STATES) for r in o]
    for ok, t in res: print('ok ' if ok else 'BAD', t)
    bad = [t for ok, t in res if not ok]; print('FAIL' if bad else 'PASS'); sys.exit(bool(bad))
