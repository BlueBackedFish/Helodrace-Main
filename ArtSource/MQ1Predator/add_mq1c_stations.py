"""Give the painted MQ-1 two outboard Hellfire stations, the MQ-1C Gray Eagle's four-hardpoint layout.

  blender -b ArtSource/MQ1Predator/output/mq1.blend --python-exit-code 1 --python ArtSource/MQ1Predator/add_mq1c_stations.py

The MQ-1C carries one Hellfire on each of four underwing hardpoints, an inboard and an outboard pair. The source
model only has the Predator's inboard pair, so the outboard pair copies the painted inboard pylons and Hellfire rails
(same role materials, no repaint) and moves them outboard along the wing:

  inboard pylon centre |x| 1.75 m (measured from `MQ1 Pylons`)
  outboard pylon centre |x| 3.15 m (+1.40 m; the Gray Eagle's outer station sits about a fifth of the semi-span
      further out than the inner one, and 3.15 m keeps the rail clear of the aileron, which starts near |x| 4 m)
  leading edge at |x| 3.15 m is 0.15 m further aft and the wing underside 0.025 m higher than at |x| 1.75 m
      (measured on `MQ1 Wings`), so the copies move by the same amount and stay seated under the wing.

The result is saved next to the source as output/mq1c.blend, which game_sprites.json renders.
"""
from pathlib import Path

import bpy
from mathutils import Vector

OUT = Path(__file__).resolve().parent / 'output' / 'mq1c.blend'
OUTBOARD_SHIFT = 1.40  # spanwise, away from the centre line
CHORD_SHIFT = 0.15     # aft (+Y), following the leading edge
HEIGHT_SHIFT = 0.025   # up (+Z), following the wing underside


def copy(name, new_name, side=None):
    """Copy object `name`; side None moves each vertex outboard on its own side (the two-pylon mesh)."""
    source = bpy.data.objects[name]
    target = source.copy()
    target.data = source.data.copy()
    target.name = target.data.name = new_name
    for collection in source.users_collection:
        collection.objects.link(target)
    world = source.matrix_world
    inverse = world.inverted()
    for vertex in target.data.vertices:
        point = world @ vertex.co
        sign = side if side is not None else (1 if point.x > 0 else -1)
        point += Vector((sign * OUTBOARD_SHIFT, CHORD_SHIFT, HEIGHT_SHIFT))
        vertex.co = inverse @ point
    target.data.update()
    return target


assert 'MQ1 Pylons outboard' not in bpy.data.objects, 'already has the outboard stations'
copy('MQ1 Pylons', 'MQ1 Pylons outboard')
copy('MQ1 Weapon hellfire_left', 'MQ1 Weapon hellfire_left_outboard', side=1)    # left wing is +X
copy('MQ1 Weapon hellfire_right', 'MQ1 Weapon hellfire_right_outboard', side=-1)
bpy.ops.wm.save_as_mainfile(filepath=str(OUT))
print('saved', OUT)
