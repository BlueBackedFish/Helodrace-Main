"""Cameras and layers of the game sprites. Truck axes in metres: x right, y front, z up."""
import math
CANVAS, DRAW_CELLS = 1024, 8                   # one texture and its size on the map
PPM = 100.5                                    # canvas pixels per metre: twice the MH-60M sprite at half its draw size, so the same scale on the map
OUTLINE = 8                                    # black edge at 1024 px, 2 px at 256 px
ELEVATION = 64                                 # hulls are seen from 64 degrees above the horizon, turrets from straight above
CENTRE = (0, 0, 1.2)                           # point in the middle of the four-way sprites
RAISED = 45                                    # launcher elevation of the raised layers
s, c = math.sin(math.radians(ELEVATION)), math.cos(math.radians(ELEVATION))
# name: (screen right, screen up). The name is where the truck faces.
VIEWS = {'north': ((1, 0, 0), (0, s, c)), 'south': ((-1, 0, 0), (0, -s, c)), 'east': ((0, 1, 0), (-s, 0, c)), 'west': ((0, -1, 0), (s, 0, c))}
TOP = ((1, 0, 0), (0, 1, 0))                   # nose up, centred on the turntable axis or on the pod
HIDDEN = ('antenna_r', 'antenna_l', 'wiper_r', 'wiper_l', 'grab_rail_r', 'grab_rail_l')    # thinner than a pixel in the game: they would only swell the outline or scratch the paint


def project(p, view, centre=CENTRE):
    """Canvas pixel of a point given in metres."""
    q = [a - b for a, b in zip(p, centre)]; r, u = view
    return round(CANVAS / 2 + PPM * sum(a * b for a, b in zip(q, r)), 1), round(CANVAS / 2 - PPM * sum(a * b for a, b in zip(q, u)), 1)
