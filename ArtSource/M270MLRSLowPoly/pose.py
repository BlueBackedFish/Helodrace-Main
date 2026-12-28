"""Pose an imported or built M270: turn and raise the launcher, keep the elevating jacks on their mounts. Same functions as the HIMARS."""
import math, os, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import numpy as np
import parts as P


def jack(elevation):
    """(pitch of the jack from its stowed line in degrees, how far the rod is out in metres) at this elevation."""
    f, h, c = (np.array(v[1:], float) for v in (P.STRUT_FOOT, P.STRUT_HEAD, P.HINGE)); a = math.radians(elevation)
    d = h - c; r = c + (d[0] * math.cos(a) - d[1] * math.sin(a), d[0] * math.sin(a) + d[1] * math.cos(a))
    u, v = h - f, r - f; ang = math.degrees(math.atan2(v[1], v[0]) - math.atan2(u[1], u[0]))
    return (ang + 180) % 360 - 180, float(np.linalg.norm(v) - np.linalg.norm(u)), u / np.linalg.norm(u)


def pose(objects, yaw=0, elevation=0, scale=None):
    """yaw: degrees to the left, elevation: degrees up. objects: bpy.data.objects."""
    from mathutils import Euler
    from style import SCALE
    k = SCALE if scale is None else scale
    def rot(n, x=0, z=0): o = objects[n]; o.rotation_mode = 'XYZ'; o.rotation_euler = Euler((math.radians(x), 0, math.radians(z)))
    rot('launcher_yaw', z=yaw); rot('launcher_pitch', x=elevation); ang, out, u = jack(elevation)
    for s in 'lr': rot('jack_' + s, x=ang); objects['jack_rod_' + s].location = (0, float(u[0]) * out * k, float(u[1]) * out * k)
