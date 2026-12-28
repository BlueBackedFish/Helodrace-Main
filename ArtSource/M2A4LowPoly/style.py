"""Colours. 'base' keeps the texture of the base model and paints the new parts from its own greens; 'tan' repaints everything
in flat warm tan, on the ramp of ../MH60MLowPoly: one tone per continuous surface, never facet by facet."""
def rgb(h): return tuple(int(h[i:i + 2], 16) for i in (0, 2, 4))


def tones(hue, lo, hi, n=10):
    """Dark to light; darker paint is also greyer (same ramp as the MH-60M)."""
    out = []
    for k in range(n):
        v = lo + (hi - lo) * k / (n - 1); f = .55 + .45 * k / (n - 1)
        out.append(tuple(round(v * (1 - (1 - h) * f)) for h in hue))
    return out


TAN = tones((1, .88, .70), 62, 238)
GREEN = [rgb(h) for h in ('252525', '313733', '363d39', '393f3b', '3f4742', '434945', '484e4a', '4c534e', '536257', '606e64')]     # all found in the base textures
FIXED = {'glass': '33424a', 'black': '1a1b1b', 'dark': '2b2b2b', 'plate': '4c534e', 'metal': '4a4a48', 'shoe': '5c5b57', 'soot': '6a6055', 'burnt': '4a443d', 'barrel': '383838', 'cap': '2b2b2b', 'red': '8d3a30', 'amber': 'a88a50', 'lamp': 'b9b7ae'}


def swatch(colour, key, level):
    if key == '': return (TAN if colour == 'tan' else GREEN)[max(0, min(9, level))]
    if key == 'gap': return TAN[1] if colour == 'tan' else GREEN[1]
    if key == 'plate': return TAN[3] if colour == 'tan' else GREEN[4]
    return rgb(FIXED[key])


def lit(nz, colour='tan'):
    """Tone of a surface from its own mean normal: roof, slope, wall, underside."""
    if colour == 'base': return 5 if nz > -.5 else 4             # the base model does not shade by direction
    return 7 if nz > .92 else 6 if nz > .30 else 4 if nz > -.30 else 2


GLASS, LAMPS = (3, 13), (10, 11)                                 # materials of the base model
RUBBER = {rgb('282828'): rgb('2b2b2b'), rgb('323734'): rgb('383838'), rgb('4f5551'): rgb('4a4a48')}


def recolour(c, material, level, track):
    """One texel of the base texture in tan."""
    if material in GLASS: return rgb(FIXED['glass'])
    if material in LAMPS and max(c) - min(c) > 60: return rgb(FIXED['red' if c[1] < 60 else 'amber'])
    if material in LAMPS and min(c) > 100: return rgb(FIXED['lamp'])
    if track: return RUBBER.get(c, rgb('2b2b2b'))
    if max(c) - min(c) > 45: return rgb('2b2b2b')                # Blockbench's marker colours for faces nobody painted: all hidden
    if max(c) < 56 and not (c[1] > c[0] + 2 and c[1] > c[2]): return tuple(max(26, v) for v in (c[0],) * 3)
    return TAN[max(0, min(9, level))]


# tones lighter (+) or darker (-) than a plain surface, by base node: separate things that lie on each other
STEP = {88: 1, 76: 1, 77: 0, 66: -1, 71: -1, 49: -1, 172: 1, 124: 1, 118: 1, 128: 1, 129: 2, 131: 1, 101: 1, 103: 2, 255: 1, 256: 1, 205: 1, 187: 0, 178: 1, 182: 1, 160: 1, 164: 1,
        **{k: 1 for k in range(92, 98)}, **{k: -1 for k in range(223, 235)}, 209: 1, 210: 1, 188: 1, 193: 1}
SLOPES = (48,)                                                   # hull: every face that looks up at all is one slope, or slivers of wall tone stay on the shoulders
NAMES = {169: 'turret', 163: 'gun', 168: 'coax', 154: 'tow_launcher', 158: 'tow_doors', 23: 'track_right', 47: 'track_left', 191: 'ramp_plate', 194: 'ramp_door', 48: 'hull', 88: 'turret_shell',
         161: 'gun_barrel', 101: 'civ_mount', 103: 'civ_head', 129: 'gunner_sight', 0: 'track_belt_right', 24: 'track_belt_left', 221: 'side_plate_right', 222: 'side_plate_left',
         **{n: f'skirt_{s}_{e}_{i}' for s, e, l in (('right', 'front', (224, 223, 231)), ('right', 'rear', (232, 233, 234)), ('left', 'front', (225, 226, 227)), ('left', 'rear', (228, 229, 230))) for i, n in enumerate(l, 1)},
         **{n: f'{k}_{s}_{i}' for s, k, l in (('right', 'wheel', (1, 3, 4, 5, 6, 7)), ('right', 'wheel_inner', (12, 14, 15, 16, 17, 18)), ('right', 'arm', (51, 52, 53, 55, 54, 56)),
                                              ('left', 'wheel', (25, 26, 27, 32, 29, 28)), ('left', 'wheel_inner', (36, 37, 38, 43, 40, 39)), ('left', 'arm', (62, 60, 61, 59, 58, 57))) for i, n in enumerate(l, 1)},      # road wheels from the front
         113: 'antenna_right', 140: 'antenna_left', 143: 'antenna_stub', 77: 'bustle_basket', 172: 'exhaust_cover', 67: 'driver_hatch', 115: 'commander_hatch', 124: 'gunner_hatch'}

# wrecks: paint burnt through, paint only scorched, and what is not paint
BURNT, SCORCHED = tones((1, .93, .85), 40, 122), tones((1, .90, .77), 52, 172)
ZONES = {'burnt': BURNT, 'scorched': SCORCHED}
WRECK = {'black': '121212', 'soot': '34302c', 'rust': '6b4e3b', 'metal': '514840', 'burnt': '3d3731', 'glass': '1c1e1f'}
def burn(c, zone):
    """One texel of the finished tan texture after the fire."""
    if c == (0, 0, 0): return c
    k = min(range(10), key=lambda i: max(abs(a - b) for a, b in zip(c, TAN[i])))
    if max(abs(a - b) for a, b in zip(c, TAN[k])) < 3: return ZONES[zone][k]
    if c == rgb(FIXED['glass']): return rgb(WRECK['glass'])
    if c == rgb(FIXED['burnt']): return rgb(WRECK['burnt'])
    if c == rgb(FIXED['soot']): return rgb(WRECK['soot'])
    if max(c) >= 70: return rgb(WRECK['metal'])                  # track shoes, bare metal, lamps: rusty
    v = max(c); return (round(v * .84), round(v * .80), round(v * .76))      # rubber, black paint
def wreck(key, level): return rgb(WRECK[key]) if key else BURNT[max(0, min(9, level))]
