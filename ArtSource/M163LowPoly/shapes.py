"""What the M163 takes over from ../M113A3LowPoly - its parts, modelling kit and paint - and the few shapes and tones that carrier did not need."""
import importlib.util, math, os, sys
sys.dont_write_bytecode = True
HERE = os.path.dirname(os.path.abspath(__file__)); CARRIER = os.path.join(HERE, '..', 'M113A3LowPoly')
if CARRIER not in sys.path: sys.path.append(CARRIER)                               # behind this folder: only geom, style and sprite_view come from there
import numpy as np
import geom, style
from geom import M, loft, prism, box, tube, rod, plate, circle, turned, stack, pipe, newell


def load(name, file):
    s = importlib.util.spec_from_file_location(name, os.path.join(CARRIER, file)); m = importlib.util.module_from_spec(s); s.loader.exec_module(m); return m
A3 = load('m113a3_parts', 'parts.py'); join = A3.join

TAG = {'burnt': 'dark:3', 'metal': 'dark:6', 'steel': 'dark:5', 'soot': 'paint:0', 'brass': 'brass:0'}
ZONES = {'burnt': style.tones((1, .93, .85), 40, 122), 'scorched': style.tones((1, .90, .77), 52, 172)}      # wrecks, as on the M8 and the M2A4: paint burnt through, paint only scorched, and what is not paint
WRECK = dict(zip(('black', 'hole', 'soot', 'burnt', 'rust', 'glass', 'metal'), style.rgb('121212', '121212', '34302c', '3d3731', '6b4e3b', '1c1e1f', '514840')))
def paint(part, tag, p, n):
    """Tone of a face; of a part with a zone, what the fire left of it."""
    z = part.get('zone')
    if z and tag in WRECK and tag != 'metal': return WRECK[tag]
    c = whole(part, tag, p, n)
    if not z: return c
    if c in style.PALETTE['paint']: return ZONES[z][style.PALETTE['paint'].index(c)]
    if c in style.PALETTE['wood'] + style.PALETTE['lamp']: return WRECK['burnt']
    if c in style.PALETTE['glass']: return WRECK['glass']
    return WRECK['metal'] if max(c) >= 70 else tuple(round(max(c) * k) for k in (.84, .80, .76))


def whole(part, tag, p, n):
    """style.paint, and besides: '=5' as a tag is that paint tone whichever way the face looks."""
    if tag[:1] == '=': return style.PALETTE['paint'][int(tag[1:])]
    if tag in TAG: ramp, i = TAG[tag].split(':'); return style.PALETTE[ramp][int(i)]
    return style.paint(part, tag, p, n)
PATTERN = ('slats_x', 'slats_y', 'tread')                                          # tags whose tone changes from texel to texel


def sheet(P, t=.012, tag='burnt', face=None):
    """Bent or torn piece of plate: flat polygon P with thickness t, centred on it. face: tag of its upper side."""
    P = [np.array(p, float) for p in P]; n = newell(P)
    if n[2] < 0: P = P[::-1]; n = -n
    m = loft([[p - n * t / 2 for p in P], [p + n * t / 2 for p in P]], tag)
    if face is not None: m.F = [(f, face if newell([m.V[i] for i in f]).dot(n) > .9 else k) for f, k in m.F]
    return m


def sweep(path, width, thick, side=None, tags=None):
    """Flat band along a path. side: the way its width runs, one vector for all or one per point; without it the width lies level, across the path. tags: one per piece, used in turn."""
    P = [np.array(p, float) for p in path]; R = []
    for i, p in enumerate(P):
        t = P[min(i + 1, len(P) - 1)] - P[max(i - 1, 0)]; t /= np.linalg.norm(t); s = np.cross(t, (0, 0, 1.)) if side is None else np.array(side[i] if np.ndim(side) == 2 else side, float); s = s - t * s.dot(t); s /= np.linalg.norm(s); n = np.cross(s, t)
        R.append([p - s * width / 2 - n * thick / 2, p + s * width / 2 - n * thick / 2, p + s * width / 2 + n * thick / 2, p - s * width / 2 + n * thick / 2])
    m = loft(R)
    if tags: m.F = [(f, tags[(k // 4 if k < 4 * (len(P) - 1) else 0) % len(tags)]) for k, (f, _) in enumerate(m.F)]
    return m


def curve(points, n):
    """n points per stretch on a smooth line through the given ones."""
    P = [np.array(p, float) for p in points]; P = [2 * P[0] - P[1], *P, 2 * P[-1] - P[-2]]; out = []
    for a, b, c, d in zip(P, P[1:], P[2:], P[3:]):
        for k in range(n): t = k / n; out.append(.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t ** 2 + (3 * b - a - 3 * c + d) * t ** 3))
    return out + [P[-2]]


def burst(p0, p1, r, flare, length, n=5, tag='metal', wall=.010):
    """Tube torn open at p1: black inside, petals of its wall bent outward."""
    p0, p1 = np.array(p0, float), np.array(p1, float); d = (p1 - p0) / np.linalg.norm(p1 - p0); u = np.cross((0, 0, 1.) if abs(d[2]) < .9 else (0, 1., 0), d); u /= np.linalg.norm(u); w = np.cross(d, u); on = lambda a, q: q * (math.cos(a) * u + math.sin(a) * w)
    o = [tube(p0, p1, [(0, r), (1, r)], 8, tag), tube(p1, p1 + d * .004, [(0, r * .75), (1, r * .75)], 8, 'black')]
    for k in range(n):
        a = 2 * math.pi * (k + .25) / n; h = math.pi / n * .9; out = flare * (.75 + .5 * (k * 7 % 5) / 4); far = length * (.7 + .6 * (k * 3 % 4) / 3)
        o.append(sheet([p1 + on(a - h, r), p1 + on(a + h, r), p1 + on(a, r + out) + d * far], wall, tag))
    return join(*o)
