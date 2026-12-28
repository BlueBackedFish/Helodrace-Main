"""Cameras of the close air support sprite. Aircraft axes in metres: x starboard, y nose, z up."""
import math
CENTRE_Y, CENTRE_Z = -2.0, 1.8        # aircraft point in the middle of every sprite; the rotor axis is at y = 0
HUB_SPAN = 4                          # metres across the picture of the rotor head
SIDE_ELEVATION = 45                   # degrees above the horizon for the side views
s, c = math.sin(math.radians(SIDE_ELEVATION)), math.cos(math.radians(SIDE_ELEVATION))
# name: (screen right, screen up, side of the aircraft that faces the camera)
VIEWS = {'top': ((1, 0, 0), (0, 1, 0), None), 'east': ((0, 1, 0), (-s, 0, c), 'r'), 'west': ((0, -1, 0), (s, 0, c), 'l')}
NEAR = ('wing_', 'pylon_', 'ejector_rack', 'tip_light', 'm299', 'm310')     # parts in front of the missiles on the near side
def project(p, view):
    """Metres to the right of and above the middle of the sprite."""
    q = (p[0], p[1] - CENTRE_Y, p[2] - CENTRE_Z); r, u, _ = VIEWS[view]
    return sum(a * b for a, b in zip(q, r)), sum(a * b for a, b in zip(q, u))
