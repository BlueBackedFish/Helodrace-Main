"""The M2HB that already exists (../HeavyMachineGuns), without its tripod. Nothing of it is saved in this folder."""
import os
import bpy
SCALE = 1.654 / 1.6365                                    # real length over the length of the model
TRIPOD = ('Tripod_body_001_Low / mount',)


def load():
    """Link the gun meshes into the scene with flat Workbench colours; returns them in the axes of the gun."""
    path = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', 'HeavyMachineGuns', 'output', 'M2HB', 'model.blend')
    with bpy.data.libraries.load(path) as (src, dst): dst.objects = list(src.objects)
    gun = [o for o in dst.objects if o and o.type == 'MESH' and o.name not in TRIPOD]
    for o in gun: bpy.context.scene.collection.objects.link(o)
    bpy.context.view_layer.update()
    for m in bpy.data.materials:
        e = next((n for n in m.node_tree.nodes if n.type == 'EMISSION'), None) if m.node_tree else None
        if e and not m.name.startswith('jltv'):
            i = e.inputs['Color']; m.diffuse_color = i.links[0].from_node.outputs[0].default_value if i.links and i.links[0].from_node.type == 'RGB' else i.default_value
    return gun
