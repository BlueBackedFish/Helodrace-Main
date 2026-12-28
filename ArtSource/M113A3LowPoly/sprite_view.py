"""Cameras and scale of the M113A3 sprites. Vehicle axes in metres: x right, y nose, z up."""
import math
CANVAS, PPM = 1024, 150                # pixels, pixels per metre
CELLS_PER_M = 50.25 / 64               # world scale of the MH-60M sprites (16 cells for 1024 px at 50.25 px per metre)
DRAW_SIZE = CANVAS / PPM * CELLS_PER_M # map cells the canvas covers at that scale
CENTRE = (0, -.2, .95)                 # vehicle point in the middle of every hull sprite
ELEVATION = 64                         # degrees above the horizon, same as the other vehicle hulls
s, c = math.sin(math.radians(ELEVATION)), math.cos(math.radians(ELEVATION))
# name: (screen right, screen up); named after the way the nose points
VIEWS = {'north': ((1, 0, 0), (0, s, c)), 'east': ((0, 1, 0), (-s, 0, c)), 'south': ((-1, 0, 0), (0, -s, c)), 'west': ((0, -1, 0), (s, 0, c))}
TOP = ((1, 0, 0), (0, 1, 0))           # straight down, nose up, centred on the cupola axis: for a cupola the game turns itself
def project(p, view):
    """Metres to the right of and above the middle of the sprite."""
    q = [a - b for a, b in zip(p, CENTRE)]; r, u = VIEWS[view]; return sum(a * b for a, b in zip(q, r)), sum(a * b for a, b in zip(q, u))
