"""Cameras and scale of the sprites. Aircraft axes in metres: x starboard, y nose, z up. Scale, outline and side angle are the MH-60M DAP's."""
import math
CANVAS, CELLS, PPM, OUTLINE = 1024, 16, 50.25, 13      # pixels, map cells across the canvas, pixels per metre, outline in pixels
OVER = 4                                               # layers are rendered this many times larger, without smoothing, so that they can be compared exactly
CENTRE_Y, CENTRE_Z = -1.2, .6                          # aircraft point in the middle of every sprite; the rotor axis is at y = 0
SIDE_ELEVATION = 45
s, c = math.sin(math.radians(SIDE_ELEVATION)), math.cos(math.radians(SIDE_ELEVATION))
# name: (screen right, screen up, side of the aircraft that faces the camera)
VIEWS = {'top': ((1, 0, 0), (0, 1, 0), None), 'east': ((0, 1, 0), (-s, 0, c), 'r'), 'west': ((0, -1, 0), (s, 0, c), 'l')}


def project(p, view):
    """Metres to the right of and above the middle of the sprite."""
    q = (p[0], p[1] - CENTRE_Y, p[2] - CENTRE_Z); r, u, _ = VIEWS[view]
    return sum(a * b for a, b in zip(q, r)), sum(a * b for a, b in zip(q, u))


def order(view, wings, doors):
    """Layers back to front. 'bay_r' and 'wing_r' stand for the missiles there, everything else is a picture."""
    near = VIEWS[view][2]; body = 'body_open' if doors and near else 'body'
    side = lambda k: ([f'bay_{k}', f'door_{k}'] if doors else []) + ([f'missiles_{k}', f'wing_{k}'] if wings else [])
    if near: far = 'l' if near == 'r' else 'r'; return side(far) + [body] + side(near)
    under = [q for k in 'lr' for q in side(k)]; return [q for q in under if not q.startswith('wing')] + [body] + [q for q in under if q.startswith('wing')]
