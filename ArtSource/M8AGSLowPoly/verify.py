"""python verify.py     The mesh itself: every part closed, edges run both ways, outward, no zero faces; then the turret swung all the way round over the hull with the gun level and at both stops."""
import sys
sys.dont_write_bytecode = True
import numpy as np
import geom, parts as P, parts_damage as D
bad = 0; tri = {}
for p in P.PARTS + D.BROKEN:
    m = p['mesh']; e = {}; V = [tuple(np.round(v, 5)) for v in m.V]; k = {}
    ids = [k.setdefault(v, len(k)) for v in V]; n = []
    for f, _ in m.F:
        for a, b in zip(f, f[1:] + f[:1]): e[a, b] = e.get((a, b), 0) + 1
        if np.linalg.norm(sum(np.cross(m.V[f[i]] - m.V[f[0]], m.V[f[i + 1]] - m.V[f[0]]) for i in range(1, len(f) - 1))) < 2e-7: n.append(f)
    holes = sum(1 for (a, b), c in e.items() if c > 1 or (b, a) not in e); inside = m.volume() <= 0; tri[p['kit']] = tri.get(p['kit'], 0) + sum(len(f) - 2 for f, _ in m.F)
    if holes or inside or n: bad += 1; print('BAD', p['name'], 'open edges', holes, 'inside out', inside, 'zero faces', len(n))
print(len(P.PARTS + D.BROKEN), 'parts,', bad, 'bad; triangles', tri)

# the sweep: everything that can stand on the hull (all levels, whole and broken) against the lowest surface of everything on the turret, in polar cells round the turret axis
import raster as R
for i, p in enumerate(P.PARTS + D.BROKEN): p['id'] = i
EX, EY, EZ = np.eye(3); STEP, REACH = .5, 3.8; AXIS = np.array(P.NODE['turret'][0]); G = np.array(P.NODE['gun'][0]); RACE = ('turret_race',); names = [p['name'] for p in P.PARTS + D.BROKEN]
B = 100; W = int(2 * REACH * B); TH = np.arange(0, 360, STEP); RR = np.arange(.02, REACH - .05, .01); th, rr = np.meshgrid(np.radians(TH), RR, indexing='ij')
def heights(parts, above, gun=0):
    """Highest (above) or lowest surface over each cell, and whose it is."""
    q = [dict(p, mesh=p['mesh'].copy().rot('x', gun, G)) if gun and p['node'] == 'gun' else p for p in parts]
    pic = R.draw(R.bake(q), (EX, EY, EZ) if above else (-EX, EY, -EZ), (AXIS[0], AXIS[1], 0), B, W, W); x = rr * np.sin(th) * (1 if above else -1); y = rr * np.cos(th); i, j = (W / 2 - y * B).astype(int), (W / 2 + x * B).astype(int); z, who = pic.z[i, j], pic.id[i, j]
    return np.where(who < 0, -9 if above else 9, z if above else -z), who
ALL = P.PARTS + D.BROKEN; hull = [p for p in ALL if p['node'] in ('root', 'driver_hatch')]; top = [p for p in ALL if p not in hull and not p['wire']]; hz, hw = heights([p for p in hull if p['name'] not in RACE], True)
def sweep(gun, parts=top):
    tz, tw = heights(parts, False, gun); out = []
    for k in range(len(TH)): g = np.roll(tz, k, 0) - hz; c = np.unravel_index(g.argmin(), g.shape); out.append((g[c], names[np.roll(tw, k, 0)[c]], names[hw[c]]))
    return out
s = sweep(0); k = min(range(len(s)), key=lambda k: s[k][0]); print(f'turret all the way round, gun level: least gap {s[k][0] * 100:.1f} cm at {TH[k]:.0f} deg between {s[k][1]} and {s[k][2]}'); bad += s[k][0] <= 0
s = sweep(0, [p for p in top if 'broken' not in p['name']]); k = min(range(len(s)), key=lambda k: s[k][0]); print(f'the same with the turret intact: {s[k][0] * 100:.1f} cm at {TH[k]:.0f} deg between {s[k][1]} and {s[k][2]}')
for g in (-10, 20):
    s = sweep(g, [p for p in top if p['node'] == 'gun' and 'broken' not in p['name']]); hit = [a for a, q in zip(TH, s) if q[0] <= 0]; mid = [a if a < 180 else a - 360 for a in hit]
    print(f'gun at {g:+} deg: ' + ('clear all the way round' if not hit else f'would touch the hull from {min(a for a in TH if a in hit):.0f} to {max(hit):.0f} deg (nose = 0)')); 
    if g > 0: bad += bool(hit)
    else: bad += any(abs(a) < 60 for a in mid)
print('PASS' if not bad else 'FAIL'); sys.exit(bool(bad))
