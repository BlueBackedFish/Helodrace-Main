"""16 px per unit, no filtering. A curved or folded surface is never toned facet by facet: all faces of one strip (geom.M.S) share the
tone picked from the strip's own direction, parts are a step apart by role. The three schemes share geometry, UVs and tone numbers."""
import math
SCALE = .875                     # units per metre, as in ../LowPolyPipeline/spec.json
PX = 1 / 16 / SCALE              # one texel in metres
def rgb(*h): return [tuple(int(q[i:i + 2], 16) for i in (0, 2, 4)) for q in h]


def tones(hue, lo, hi, n=10):
    """Dark to light; darker paint is also greyer."""
    out = []
    for k in range(n):
        v = lo + (hi - lo) * k / (n - 1); f = .55 + .45 * k / (n - 1)
        out.append(tuple(round(v * (1 - (1 - h) * f)) for h in hue))
    return out


COMMON = {'dark': rgb('161616', '1f1f1f', '2b2b2b', '383838', '4a4a4a', '5c5c5c'), 'glass': rgb('33424a'), 'lamp': rgb('8d3a30', 'a87a44', 'b9b7ae'), 'blue': rgb('3c5878'), 'metal': rgb('8b8c89')}
SCHEMES = {
    'tan': dict(COMMON, paint=tones((1, .862, .668), 58, 222), grip=rgb('6b6153')),             # the FDE of ../MH60MLowPoly
    'black': dict(COMMON, paint=tones((.93, .965, 1), 34, 112), grip=rgb('2a2c2f'), metal=rgb('6d7072')),
    'olive': dict(COMMON, paint=tones((.965, 1, .74), 42, 148), grip=rgb('3b3e34')),
}
DEFAULT = 'black'             # the user's choice, 2026-12-28; the .obj and .blend open with it
FLUSH = ('port_', 'window_', 'hinge_', 'door_', 'fuel_door', 'side_handrail', 'back_flash')         # lie on a wall: no bright top edge, it would be a stub from above
ROLE = (-2, -1, 0, 1, 1, 2)                                                 # paint:N -> steps off the strip's tone
TAG = {'glass': 'glass:0', 'wall': 'dark:1', 'hole': 'dark:1', 'black': 'dark:0', 'cabin': 'dark:3', 'floor': 'dark:4', 'bench': 'dark:4', 'jamb': 'dark:1', 'edge': 'dark:1',
       'well': 'dark:0', 'under': 'dark:1', 'mesh': 'dark:1', 'tire': 'dark:2', 'rim': 'dark:1', 'disc': 'paint:1', 'hub': 'paint:3'}


def paint(part, tag, p, n, s):
    """(ramp, step) of one texel. p = position in metres, n = face normal, s = direction of the strip the face belongs to."""
    base = part['name'][:-2] if part['name'][-2:] in ('_l', '_r') else part['name']
    ramp, i = (TAG.get(tag) or part['tone']).split(':'); i = int(i)
    if base == 'hood_bulge' and tag == '' and n[1] < -.4 and abs(p[0]) < .62: return ('dark', 1 if math.floor(p[0] / PX) % 2 else 2)     # louvres
    if ramp != 'paint': return ramp, i
    if tag == 'disc': return ramp, 3
    lit = 6 if s[2] > .85 else 5 if s[2] > .60 else 4 if s[2] > .25 else 3 if s[2] > -.25 else 1
    if tag == 'tuck': lit = 2
    if base.startswith(FLUSH): lit = 3
    return ramp, min(9, max(0, lit + ROLE[i]))
