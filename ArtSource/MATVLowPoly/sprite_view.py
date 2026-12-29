"""Cameras and scale of the game sprites. Vehicle axes in metres: x starboard, y nose, z up."""
import math
ELEVATION = 64                        # degrees above the horizon: vehicle hulls in ../VEHICLE_ART_STYLE.md, transport MH-60M
CANVAS, CELLS = 1024, 8               # master size in pixels, and how many map cells it spans
PPM = CANVAS / CELLS * 50.25 / 64     # pixels per metre: the map scale of the MH-60M sprites (0.785 cells per metre)
CENTRE = (0, .05, 1.25)               # vehicle point in the middle of every sprite
TURRET, GUN = (0, -.38, 2.60), (0, .18, 2.98)       # parts.PIVOT: turret axis and gun pintle (turret facing the nose)
CROWS = (0, .10, 2.70)                # parts.PIVOT['crows_mount']: axis of the CROWS on its wedge
s, c = math.sin(math.radians(ELEVATION)), math.cos(math.radians(ELEVATION))
# direction the nose points on the map: (screen right, screen up)
VIEWS = {'east': ((0, 1, 0), (-s, 0, c)), 'west': ((0, -1, 0), (s, 0, c)), 'north': ((1, 0, 0), (0, s, c)), 'south': ((-1, 0, 0), (0, -s, c)),
         'top': ((1, 0, 0), (0, 1, 0))}                                    # straight down, for a turret layer that turns freely
def project(p, view):
    """Pixels right of and above the middle of the master."""
    q = [a - b for a, b in zip(p, CENTRE)]; r, u = VIEWS[view]
    return sum(a * b for a, b in zip(q, r)) * PPM, sum(a * b for a, b in zip(q, u)) * PPM
