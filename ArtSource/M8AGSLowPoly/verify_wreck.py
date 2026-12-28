"""python verify_wreck.py     The wrecks: every part closed except the two meshes whose roof is torn out, nothing under the ground or hanging in the air, no colour of the living vehicle left,
no hole in the hull one can look through, the turret of the blown one lying on the hull with its weight over it."""
import sys
sys.dont_write_bytecode = True
import numpy as np
import parts as P, parts_wreck as W, raster as R, style
bad = 0
def say(ok, *t): global bad; bad += not ok; print('ok ' if ok else 'BAD', *t)
for l in P.LEVELS:
    for s in W.STATES:
        ps, info = W.wreck(l, s); n = f'{l} {s}'; hull, turret = [p for p in ps if not p['turret']], [p for p in ps if p['turret']]; wrong = []
        for p in ps:
            m = p['mesh']; e = {}
            for f, _ in m.F:
                for a, b in zip(f, f[1:] + f[:1]): e[a, b] = e.get((a, b), 0) + 1
            holes = sum((b, a) not in e or c > 1 for (a, b), c in e.items()); want = 4 if s == 'blown' and p['name'] in ('hull', 'hull_lower') else 0
            if holes != want or not want and m.volume() <= 0: wrong.append((p['name'], holes))
        say(not wrong, n, len(ps), 'parts closed', wrong)
        low = {p['name']: min(v[2] for v in p['mesh'].V) for p in ps}; ground = min(low.values()); loose = {q['name'] for q in W.PARTS[s] if q['name'].startswith('blown_') and max(v[2] for v in q['mesh'].V) < .6}; say(ground > -.03 and all(low[q] < .06 for q in loose & set(low)), n, f'lowest point {ground:.3f} m, on the ground:', sorted(loose & set(low)))
        left = {p['name'] for p in ps if set(style.paint(p)) & (set(style.TAN) | {style.rgb(style.FIXED[k]) for k in ('glass', 'red', 'lamp')})}; say(not left, n, 'all burnt', left)
        top, under = W.height(hull, True), W.height(turret, False); gap = float((under - top)[(under < 9) & (top > -9)].min()); c = np.mean([v for p in turret if p['name'] == 'turret_shell' for v in p['mesh'].V], 0); say(-.12 < gap < .01, n, f'turret meets the hull (deepest {-gap * 100:.1f} cm), its middle at x {c[0]:.2f}, y {c[1]:.2f}'); say(abs(c[0]) < 1.1 and -2.8 < c[1] < 1.0, n, 'its weight is over the hull')
        for i, p in enumerate(hull): p['id'] = i
        if s == 'blown':                                          # straight down and from the four sides the well must be filled: a gap in it would be a hole in the picture
            x0, x1, y0, y1, z = W.ROOF; B = 100
            for view, v in [('above', np.eye(3))] + [(d, R.axes(a, 64)) for d, a in (('north', 180), ('east', 90), ('south', 0), ('west', 270))]:
                q = R.draw(R.bake([dict(p, id=0) for p in hull]), v, (0, (y0 + y1) / 2, z), B, 160, 160); say((q.id >= 0).all(), n, 'no see-through from', view, int((q.id < 0).sum()))
print('PASS' if not bad else 'FAIL'); sys.exit(bool(bad))
