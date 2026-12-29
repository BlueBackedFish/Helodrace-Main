"""16 px per unit, no filtering. A curved or folded surface is never toned facet by facet: all faces of one strip (geom.M.S) share the
tone picked from the strip's own direction, parts are a step apart by role. The three schemes share geometry, UVs and tone numbers."""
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


COMMON = {'dark': rgb('161616', '1f1f1f', '2b2b2b', '383838', '4a4a4a', '5c5c5c'), 'glass': rgb('33424a'), 'lamp': rgb('8d3a30', 'a87a44', 'b9b7ae'),
          'canister': rgb('5c6346')}                                                           # olive LOSAT II tube, the colour of ../MGM166LosatII
FDE, OLIVE = tones((1, .862, .668), 58, 222), tones((.965, 1, .74), 42, 148)                         # FDE of ../MH60MLowPoly, olive of ../BearCatG3LowPoly
OLIVE_CANVAS = tones((.985, 1, .77), 38, 134)
SCHEMES = {                                                                                          # canvas = soft top and doors, a shade duller than the paint
    'tan': dict(COMMON, paint=FDE, canvas=tones((1, .875, .705), 54, 200), seat=rgb('3f3a31', '4d473c')),
    'olive': dict(COMMON, paint=OLIVE, canvas=OLIVE_CANVAS, seat=rgb('2c2f28', '383b32')),
    'mixed': dict(COMMON, paint=FDE, canvas=OLIVE_CANVAS, seat=rgb('2c2f28', '383b32')),
}
DEFAULT = 'tan'               # the user's choice, 2026-12-28; the .obj and .blend open with it
FLUSH = ('hinge_', 'tailgate_hinge', 'door_', 'rigid_', 'armour_front', 'armour_back', 'armour_hinge', 'crew_back_hinge')                             # lie on a wall: no bright top edge, it would be a stub from above
ROLE = (-2, -1, 0, 1, 1, 2)                                                # paint:N -> steps off the strip's tone
TAG = {'glass': 'glass:0', 'wall': 'dark:1', 'cabin': 'dark:3', 'edge': 'dark:1', 'under': 'dark:1', 'bay': 'dark:2', 'tire': 'dark:2', 'rim': 'dark:1', 'disc': 'paint:1', 'hub': 'paint:3', 'inside': 'paint:2', 'well': 'paint:0'}


def paint(part, tag, p, n, s):
    """(ramp, step) of one texel. p = position in metres, n = face normal, s = direction of the strip the face belongs to."""
    base = part['name'][:-2] if part['name'][-2:] in ('_l', '_r') else part['name']
    ramp, i = (TAG.get(tag) or part['tone']).split(':'); i = int(i)
    if ramp not in ('paint', 'canvas'): return ramp, i
    if tag == 'disc': return ramp, 3
    if tag == 'well': return ramp, 3                                      # gunner's stand under the ring: light enough for a dark gun to show
    if tag == 'inside': return ramp, 4                                    # back of the LOSAT flap, which looks up once it is folded down, and inside of the gunner's walls
    lit = 6 if s[2] > .85 else 5 if s[2] > .60 else 4 if s[2] > .25 else 3 if s[2] > -.25 else 1
    if base.startswith(FLUSH): lit = 3
    if base == 'lift_eye': lit = 6                                         # the tone of the hood under it: in the round only, a stub from above
    return ramp, min(9, max(0, lit + ROLE[i]))
