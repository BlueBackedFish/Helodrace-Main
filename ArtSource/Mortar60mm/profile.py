"""Shared 60 mm mortar round shape (M720-like proportions), used by the item / projectile sprites
(ArtSource/Mortar60mm/build.py) and the FPV drop round (ArtSource/CivilianFPV/build.py).

Units are metres along the round's axis from the fuze tip (0) to the tail (LENGTH). Each profile entry is
(axial position, radius, part) where part names the surface between this entry and the next.
"""
import math

LENGTH = 0.34
MAX_DIAMETER = 0.060

PROFILE = [
    (0.000, 0.000, 'fuze'),
    (0.004, 0.008, 'fuze'),
    (0.030, 0.013, 'fuze'),
    (0.050, 0.014, 'fuze'),
    (0.050, 0.020, 'body'),
    (0.070, 0.025, 'body'),
    (0.090, 0.028, 'body'),
    (0.110, 0.030, 'body'),
    (0.140, 0.030, 'band'),
    (0.148, 0.030, 'body'),
    (0.180, 0.029, 'body'),
    (0.205, 0.025, 'body'),
    (0.225, 0.018, 'body'),
    (0.235, 0.013, 'boom'),
    (0.235, 0.0105, 'boom'),
    (0.290, 0.0105, 'boom'),
    (0.290, 0.012, 'boom'),
    (0.340, 0.012, 'boom'),
    (0.340, 0.000, 'boom'),
]

# Four tail fins: axial span, radial span, thickness.
FIN_START, FIN_END = 0.285, 0.340
FIN_INNER, FIN_OUTER = 0.011, 0.029
FIN_THICKNESS = 0.002


def revolve(bpy, name, scale, material_for, segments=32):
    """Mesh of the round along +Y (fuze tip at y=0), scaled by `scale`. material_for(part, normal) -> material."""
    import bmesh
    from mathutils import Vector

    mesh = bpy.data.meshes.new(name)
    bm = bmesh.new()
    rings = []
    for y, r, _ in PROFILE:
        if r == 0:
            rings.append([bm.verts.new((0, y * scale, 0))])
        else:
            rings.append([bm.verts.new((math.cos(a) * r * scale, y * scale, math.sin(a) * r * scale))
                          for a in (2 * math.pi * i / segments for i in range(segments))])
    parts = []
    for k in range(len(rings) - 1):
        a, b = rings[k], rings[k + 1]
        part = PROFILE[k][2]
        for i in range(segments):
            j = (i + 1) % segments
            if len(a) == 1:
                face = bm.faces.new((a[0], b[j], b[i]))
            elif len(b) == 1:
                face = bm.faces.new((a[i], a[j], b[0]))
            else:
                face = bm.faces.new((a[i], a[j], b[j], b[i]))
            parts.append((face, part))
    # Fins as closed boxes.
    for f in range(4):
        angle = math.pi / 4 + f * math.pi / 2
        radial = Vector((math.cos(angle), 0, math.sin(angle)))
        side = Vector((-math.sin(angle), 0, math.cos(angle))) * FIN_THICKNESS / 2
        corners = []
        for y in (FIN_START, FIN_END):
            for r in (FIN_INNER, FIN_OUTER):
                for s in (-1, 1):
                    p = radial * r + side * s + Vector((0, y, 0))
                    corners.append(bm.verts.new(p * scale))
        c = corners
        for quad in ((0, 1, 3, 2), (4, 6, 7, 5), (0, 2, 6, 4), (1, 5, 7, 3), (0, 4, 5, 1), (2, 3, 7, 6)):
            parts.append((bm.faces.new([c[q] for q in quad]), 'fin'))
    bm.normal_update()
    materials = []
    for face, part in parts:
        mat = material_for(part, face.normal.copy())
        if mat.name not in [m.name for m in materials]:
            materials.append(mat)
        face.material_index = [m.name for m in materials].index(mat.name)
    bm.to_mesh(mesh)
    bm.free()
    for mat in materials:
        mesh.materials.append(mat)
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    return obj
