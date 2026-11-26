"""Split the supplied Javelin launcher mesh into tube and sight objects.

Usage:
  blender -b <source.blend> --python-exit-code 1 --python ArtSource/FGM148Javelin/GeometrySplit/split_model.py -- <output-dir>
"""
from pathlib import Path
import bpy
import bmesh
import json
import sys

OUT = Path(sys.argv[sys.argv.index("--") + 1]).resolve()
OUT.mkdir(parents=True, exist_ok=True)
source = next(o for o in bpy.data.objects if o.type == "MESH" and o.name.startswith("javelin:"))
source_matrix = source.matrix_world.copy()
source_face_count = len(source.data.polygons)
families = {
    "Javelin Launcher Tube": {1, 2},
    "Javelin Sight": {0},
}
counts = {}

for name, material_indices in families.items():
    bm = bmesh.new()
    bm.from_mesh(source.data)
    bm.faces.ensure_lookup_table()
    kept = [f for f in bm.faces if f.material_index in material_indices]
    removed = [f for f in bm.faces if f.material_index not in material_indices]
    counts[name] = len(kept)
    bmesh.ops.delete(bm, geom=removed, context="FACES_ONLY")
    loose_edges = [e for e in bm.edges if not e.link_faces]
    if loose_edges:
        bmesh.ops.delete(bm, geom=loose_edges, context="EDGES")
    loose_verts = [v for v in bm.verts if not v.link_edges]
    if loose_verts:
        bmesh.ops.delete(bm, geom=loose_verts, context="VERTS")
    bm.verts.ensure_lookup_table()
    mesh = bpy.data.meshes.new(name + " Mesh")
    bm.to_mesh(mesh)
    bm.free()
    for material in source.data.materials:
        mesh.materials.append(material)
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    obj.matrix_world = source_matrix

bpy.data.objects.remove(source, do_unlink=True)
for obj in list(bpy.data.objects):
    if obj.type == "MESH" and obj.name == "Cube":
        bpy.data.objects.remove(obj, do_unlink=True)
assert sum(counts.values()) == source_face_count, counts
assert len([o for o in bpy.data.objects if o.type == "MESH"]) == 2

report = {
    "source_object": "javelin:javelin_ncl1_1__ncl1_4",
    "source_faces": source_face_count,
    "split_objects": counts,
    "basis": "Material slot 1 is the launcher tube body; slots 1 and 2 are assigned to the tube. Slot 0 is the sight assembly.",
    "materials_preserved": True,
    "source_geometry_modified": False,
}
(OUT / "split_report.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
bpy.ops.wm.save_as_mainfile(filepath=str(OUT / "javelin_tube_and_sight.blend"))
print("SPLIT_REPORT", json.dumps(report))
