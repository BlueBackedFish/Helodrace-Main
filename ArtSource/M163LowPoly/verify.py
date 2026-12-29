"""python verify.py     Three checks side by side. mesh: every part closed, edges run both ways, every shell outward, no zero faces. sweep: the turret swung all the way round over and inside the hull, gun level and at its stops.
carrier: this renderer draws the M113A3 the way its own pictures show it, so colours, scale and camera are the same."""
import os, sys
sys.dont_write_bytecode = True
import numpy as np
import parts as P, damage as D, raster as R
from shapes import A3, CARRIER
ALL = P.PARTS + D.BROKEN
for i, p in enumerate(ALL): p['id'] = i
def turret(p):
    n = p['node']
    while n and n != 'turret': n = P.NODE[n][0]
    return bool(n)


def mesh():
    out = []; bad = 0; tri = {}; most = (0, '')
    for p in ALL:
        m = p['mesh']; e = {}; flat = 0; up = list(range(len(m.V)))
        def find(i):
            while up[i] != i: up[i] = up[up[i]]; i = up[i]
            return i
        for f, _ in m.F:
            for a, b in zip(f, f[1:] + f[:1]): e[a, b] = e.get((a, b), 0) + 1; up[find(a)] = find(b)
            flat += np.linalg.norm(sum(np.cross(m.V[f[i]] - m.V[f[0]], m.V[f[i + 1]] - m.V[f[0]]) for i in range(1, len(f) - 1))) < 2e-7
        vol = {}
        for f, _ in m.F:
            for i in range(1, len(f) - 1): k = find(f[0]); vol[k] = vol.get(k, 0) + np.dot(m.V[f[0]], np.cross(m.V[f[i]], m.V[f[i + 1]]))
        holes = sum(1 for (a, b), c in e.items() if c > 1 or (b, a) not in e); inside = sum(v <= 0 for v in vol.values()); t = sum(len(f) - 2 for f, _ in m.F); tri[p['kit']] = tri.get(p['kit'], 0) + t; most = max(most, (t, p['name']))
        if t > 400: bad += 1; out.append(f"BAD {p['name']}: {t} triangles")
        if holes or inside or flat: bad += 1; out.append(f"BAD {p['name']}: open edges {holes}, shells inside out {inside}, zero faces {flat}")
    return bad, out + [f"mesh: {len(ALL)} parts, {bad} bad; triangles {tri[None]} intact, {tri['damage']} broken parts, largest {most}"]


def sweep(gun, broken=True):
    """Lowest surface of the turret against the highest of the hull in polar cells round the axis; whole and broken parts alike."""
    B, REACH, STEP = 100, 2.6, .5; W = int(2 * REACH * B); AX = np.array(P.AXIS); names = [p['name'] for p in ALL]; TH = np.arange(0, 360, STEP); th, rr = np.meshgrid(np.radians(TH), np.arange(.60, REACH - .05, .01), indexing='ij')
    def heights(ps, above):
        view = np.array(((1, 0, 0), (0, 1, 0), (0, 0, 1)) if above else ((-1, 0, 0), (0, 1, 0), (0, 0, -1)), float); s = 1 if above else -1; z, who, _ = R.draw(R.bake(ps), view, (W / 2 - s * AX[0] * B, W / 2 + AX[1] * B), B, W, W); i, j = (W / 2 - rr * np.cos(th) * B).astype(int), (W / 2 + s * rr * np.sin(th) * B).astype(int); return np.where(who[i, j] < 0, -9 if above else 9, z[i, j] * s), who[i, j]
    use = ALL if broken else P.PARTS
    below = ('turret_basket', 'ammo_drum', 'ammo_drum_bands', 'seat_post', 'seat'); turn = lambda p: dict(p, mesh=p['mesh'].copy().rot('x', gun, P.NODE['gun'][1])) if gun and p['node'] in ('gun', 'barrels') else p
    hz, hw = heights([p for p in use if not turret(p)], True); tz, tw = heights([turn(p) for p in use if turret(p) and p['name'] not in (*below, *P.WIRES)], False); g = []
    for k in range(len(TH)): q = np.roll(tz, k, 0) - hz; c = np.unravel_index(q.argmin(), q.shape); g.append((q[c], names[np.roll(tw, k, 0)[c]], names[hw[c]]))
    k = min(range(len(g)), key=lambda k: g[k][0]); hit = [TH[i] for i, q in enumerate(g) if q[0] <= 0]; line = f'sweep: gun at {gun:+} deg, {"whole and broken" if broken else "whole"}, least gap {g[k][0] * 100:.1f} cm at {TH[k]:.0f} deg between {g[k][1]} and {g[k][2]}' + (f', touches at {len(hit)} of {len(TH)} headings' if hit else ', clear all the way round'); return bool(hit), [line]


def inside():
    """What hangs below the roof: its widest circle, height by height, against the nearest thing in the hull."""
    def pts(ps):
        o = []
        for p in ps:
            for t in R.bake([p])[0]:
                n = max(2, int(max(np.linalg.norm(t[1] - t[0]), np.linalg.norm(t[2] - t[0]), np.linalg.norm(t[2] - t[1])) / .02) + 1); a, b = np.meshgrid(np.linspace(0, 1, n), np.linspace(0, 1, n)); m = a + b <= 1 + 1e-9; o.append(t[0] + a[m][:, None] * (t[1] - t[0]) + b[m][:, None] * (t[2] - t[0]))
        q = np.concatenate(o); return np.hypot(q[:, 0] - P.AXIS[0], q[:, 1] - P.AXIS[1]), q[:, 2]
    r0, z0 = pts([p for p in ALL if turret(p) and p['name'] not in P.WIRES and min(v[2] for v in p['mesh'].V) < 1.89]); r1, z1 = pts([p for p in P.PARTS if not turret(p) and not p['name'].startswith(('track', 'road', 'swing', 'skirt'))]); gap = 9; at = 0
    for z in np.arange(.60, 1.885, .02):
        a, b = r0[abs(z0 - z) < .011], r1[abs(z1 - z) < .011]
        if len(a) and len(b) and b.min() - a.max() < gap: gap, at = b.min() - a.max(), z
    return gap <= 0, [f'sweep: basket, drum and feed below the roof, least gap {gap * 100:.1f} cm at height {at:.2f} m']


def carrier(d):
    from PIL import Image
    from sprite_view import CANVAS, CENTRE, PPM, VIEWS
    ps = [dict(p, id=i) for i, p in enumerate(A3.PARTS) if not p['kit'] and not p['node'].startswith('cupola') and p['name'] not in ('aerial_l', 'aerial_r', 'aerial_guard_l', 'aerial_guard_r')]; view = R.axes(VIEWS[d]); c = np.array(CENTRE); n = CANVAS; _, who, rgb = R.draw(R.bake(ps), view, (n / 2 - c @ view[0] * PPM, n / 2 + c @ view[1] * PPM), PPM, n, n)
    ref = np.array(Image.open(os.path.join(CARRIER, 'sprite', 'raw', f'HD_M113A3_Hull_{d}.png')).convert('RGBA')).astype(int); a, b = who >= 0, ref[..., 3] > 127; flat = np.ones_like(b)                # leave out the blended pixels along edges
    for dy, dx in ((0, 1), (1, 0), (1, 1), (1, -1)):
        for k in (1, -1): flat &= np.abs(ref - np.roll(ref, (k * dy, k * dx), (0, 1))).max(2) <= 2
    same = a & b & flat; diff = np.abs(rgb.astype(int) - ref[..., :3]).max(2)[same]; share = float((diff <= 3).mean()); iou = (a & b).sum() / (a | b).sum(); return iou < .995 or share < .99, [f'carrier: M113A3 {d}, outline agrees {iou:.4f}, colour within 3 of 255 on {share:.2%} of {same.sum()} pixels away from edges']


if __name__ == '__main__':
    from concurrent.futures import ProcessPoolExecutor
    with ProcessPoolExecutor(6) as pool: jobs = [pool.submit(mesh), pool.submit(inside), *(pool.submit(sweep, *g) for g in ((0,), (-5, False), (80,))), *(pool.submit(carrier, d) for d in ('north', 'east'))]; res = [j.result() for j in jobs]
    for b, lines in res: print('\n'.join(lines))
    print('FAIL' if any(b for b, _ in res) else 'PASS'); sys.exit(any(b for b, _ in res))
