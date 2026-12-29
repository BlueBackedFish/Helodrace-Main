"""Cameras of the sprites. Aircraft axes in metres: x starboard, y nose, z up. Canvas, scale and outline are the ones of the MH-60M."""
import json, math, os
v = json.load(open(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'MH60M', 'style.json')))['view']
C, PPM, CELLS, LINE = v['canvas'], v['pixels_per_meter'], v['draw_size_cells'], v['outline_pixels_1024']
INNER_LINE = 5                        # outline of what is drawn over the aircraft (radar), thinner than the one round it
CENTRE_Y, CENTRE_Z = -1.4, 1.8        # aircraft point in the middle of every sprite; the rotor axis is at y = 0
HUB_SPAN = 4                          # metres across the picture of the rotor head
GUN_SPAN = 4                          # metres across the picture of the gun, centred on its pivot
SIDE_ELEVATION = 45                   # degrees above the horizon for the side views
s, c = math.sin(math.radians(SIDE_ELEVATION)), math.cos(math.radians(SIDE_ELEVATION))
# name: (screen right, screen up, side of the aircraft that faces the camera)
VIEWS = {'top': ((1, 0, 0), (0, 1, 0), None), 'east': ((0, 1, 0), (-s, 0, c), 'r'), 'west': ((0, -1, 0), (s, 0, c), 'l')}
# on the near side of a side view the missiles hang between these: inner station first, then the outer one with the wing above both
NEAR = {'inner': ('pylon_inner', 'ejector_inner', 'hp_inner'), 'outer': ('wing', 'tip_light', 'pylon_outer', 'ejector_outer', 'hp_outer', 'hp_tip')}
def project(p, view):
    """Metres to the right of and above the middle of the sprite."""
    q = (p[0], p[1] - CENTRE_Y, p[2] - CENTRE_Z); r, u, _ = VIEWS[view]
    return sum(a * b for a, b in zip(q, r)), sum(a * b for a, b in zip(q, u))
