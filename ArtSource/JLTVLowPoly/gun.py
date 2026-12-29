"""The guns of the roof turret. Nothing of them is saved in this folder: the M2HB is the existing model in ../HeavyMachineGuns without its tripod,
the Mk 19 and the M240B are the ones of the HMMWV (../HMMWVLowPoly), so that both trucks carry the same guns."""
import os
import bpy
import numpy as np
from mathutils import Matrix, Vector
SCALE = 1.654 / 1.6365                                    # M2HB: real length over the length of the model
TRIPOD = ('Tripod_body_001_Low / mount',)
GUNS = ('m2', 'mk19', 'm240')
PIN = {'m2': Vector((0, 0, .06 * SCALE)), 'mk19': Vector((0, -.045, 0))}                 # axis the gun is raised about, from its origin in metres; the origin itself for the others
BACK = {'mk19': .045}                                      # metres the gun sits behind gun_mount: the pintle is 3 cm further forward than on the HMMWV, and the ammunition box would go through the shield
LIFT = 42                                                 # the turret is open down to a black well here, on the HMMWV it is paint: the gunmetal of the HMMWV's guns goes this many of 255 lighter, all tones alike
ART = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..')


def load():
    """Link the M2HB meshes into the scene with flat Workbench colours; returns them in the axes of the gun."""
    path = os.path.join(ART, 'HeavyMachineGuns', 'output', 'M2HB', 'model.blend')
    with bpy.data.libraries.load(path) as (src, dst): dst.objects = list(src.objects)
    gun = [o for o in dst.objects if o and o.type == 'MESH' and o.name not in TRIPOD]
    for o in gun: bpy.context.scene.collection.objects.link(o)
    bpy.context.view_layer.update()
    for m in bpy.data.materials:
        e = next((n for n in m.node_tree.nodes if n.type == 'EMISSION'), None) if m.node_tree else None
        if e and not m.name.startswith('jltv'):
            i = e.inputs['Color']; m.diffuse_color = i.links[0].from_node.outputs[0].default_value if i.links and i.links[0].from_node.type == 'RGB' else i.default_value
    return gun


def kit(name):
    """Add one gun to the scene: {mesh: its matrix in metres from the pintle, muzzle to +Y}."""
    if name == 'm2': return {o: Matrix.Scale(SCALE, 4) @ o.matrix_world for o in load()}
    old = set(bpy.data.objects); bpy.ops.import_scene.gltf(filepath=os.path.join(ART, 'HMMWVLowPoly', 'model', f'hmmwv_m1151_{name}_tan.glb')); bpy.context.view_layer.update()
    new = [o for o in bpy.data.objects if o not in old]; to = Matrix.Translation((0, -BACK.get(name, 0), 0)) @ Matrix.Scale(1 / .875, 4) @ next(o for o in new if o.name.split('.')[0] == 'gun').matrix_world.inverted()
    gun = {o: to @ o.matrix_world for o in new if o.type == 'MESH' and o.name.startswith(name + '_')}
    for o in gun: o.parent = None
    for o in new:
        if o not in gun: bpy.data.objects.remove(o)
    assert gun, name
    for m in {s.material for o in gun for s in o.material_slots}:
        for n in m.node_tree.nodes:
            if n.type != 'TEX_IMAGE': continue
            n.image = n.image.copy(); q = np.array(n.image.pixels[:]).reshape(-1, 4); c = q[:, :3]; metal = (np.ptp(c, 1) < .02) & (c.max(1) < .42); c[metal] += LIFT / 255; n.image.pixels[:] = q.ravel(); n.image.update()
    return gun
