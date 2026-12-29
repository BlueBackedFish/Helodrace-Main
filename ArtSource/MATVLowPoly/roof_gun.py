"""The Mk 19 and the M240B on the pintle of the M-ATV: the guns of the HMMWV through ../JLTVLowPoly/gun.py, so that the three trucks carry the same ones.
This turret is narrower in front than the other two, so the ammunition box is put closer to the gun, and that of the Mk 19 lengthwise. For Blender; gun_check.py proves the fit."""
import importlib.util, math, os
from mathutils import Matrix, Vector
spec = importlib.util.spec_from_file_location('jltv_gun', os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'JLTVLowPoly', 'gun.py')); G = importlib.util.module_from_spec(spec); spec.loader.exec_module(G)
GUNS = ('mk19', 'm240'); PIN = G.PIN
AMMO = {'mk19': (-90, (-.150, -.320)), 'm240': (0, (-.095, -.130))}        # box: degrees turned, then its middle (starboard, forward) in metres from the pintle


def kit(name):
    """{mesh: its matrix in metres from the pintle, muzzle to +Y}"""
    gun = G.kit(name); box = [o for o in gun if 'ammo' in o.name]; q = [gun[o] @ v.co for o in box if 'tray' not in o.name for v in o.data.vertices]
    mid = Vector([(min(p[i] for p in q) + max(p[i] for p in q)) / 2 for i in range(3)]); deg, to = AMMO[name]
    move = Matrix.Translation(Vector((*to, mid.z))) @ Matrix.Rotation(math.radians(deg), 4, 'Z') @ Matrix.Translation(-mid)
    for o in box: gun[o] = move @ gun[o]
    return gun
