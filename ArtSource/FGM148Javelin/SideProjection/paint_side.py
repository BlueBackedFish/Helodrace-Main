"""Paint the supplied Javelin tube using camera-side depth as height.

Run from the repository root:
  blender -b <source.blend> --python-exit-code 1 --python ArtSource/FGM148Javelin/SideProjection/paint_side.py -- <output-dir>
"""
from pathlib import Path
import bpy
import math
import sys
from mathutils import Vector

OUT = Path(sys.argv[sys.argv.index("--") + 1]).resolve()
OUT.mkdir(parents=True, exist_ok=True)
SRC = next(o for o in bpy.data.objects if o.type == "MESH" and o.name.startswith("javelin:"))
SCENE = bpy.context.scene

# The supplied mesh uses slots 0 and 1 for the painted body and slot 2 for
# the small default-material regions, which are treated as unpainted grey.
def srgb_to_linear(v):
    v /= 255.0
    return v / 12.92 if v <= 0.04045 else ((v + 0.055) / 1.055) ** 2.4

def emission(name, hex_colour):
    rgb = tuple(int(hex_colour[i:i+2], 16) for i in (1, 3, 5))
    mat = bpy.data.materials.new(name)
    mat.diffuse_color = (*[srgb_to_linear(x) for x in rgb], 1)
    mat.use_nodes = True
    nt = mat.node_tree
    nt.nodes.clear()
    out = nt.nodes.new("ShaderNodeOutputMaterial")
    em = nt.nodes.new("ShaderNodeEmission")
    em.inputs["Color"].default_value = mat.diffuse_color
    nt.links.new(em.outputs["Emission"], out.inputs["Surface"])
    return mat

palette = {
    "paint_far": emission("SidePaint olive far", "#58613b"),
    "paint_mid": emission("SidePaint olive mid", "#687447"),
    "paint_near": emission("SidePaint olive near", "#79864f"),
    "paint_closest": emission("SidePaint olive closest", "#8b995d"),
    "grey_far": emission("SidePaint unpainted grey far", "#505257"),
    "grey_mid": emission("SidePaint unpainted grey mid", "#62666a"),
    "grey_near": emission("SidePaint unpainted grey near", "#74797c"),
    "grey_closest": emission("SidePaint unpainted grey closest", "#858b8e"),
}

# Camera is on +X. Split the depth into four stable bands so nearest surfaces
# become brighter while preserving large, readable colour regions.
xs = [SRC.matrix_world @ v.co for v in SRC.data.vertices]
xmin, xmax = min(v.x for v in xs), max(v.x for v in xs)
cuts = [xmin + (xmax - xmin) * q for q in (0.25, 0.50, 0.75)]
slot_to_family = {0: "paint", 1: "paint", 2: "grey"}
ordered = [palette[k] for k in ("paint_far", "paint_mid", "paint_near", "paint_closest",
                                  "grey_far", "grey_mid", "grey_near", "grey_closest")]
for mat in ordered:
    SRC.data.materials.append(mat)
paint_counts = {"paint": 0, "grey": 0}
band_counts = {"paint": [0, 0, 0, 0], "grey": [0, 0, 0, 0]}
for poly in SRC.data.polygons:
    family = slot_to_family.get(poly.material_index, "grey")
    x = (SRC.matrix_world @ poly.center).x
    band = 0 if x < cuts[0] else 1 if x < cuts[1] else 2 if x < cuts[2] else 3
    poly.material_index = 3 + band if family == "paint" else 7 + band
    paint_counts[family] += 1
    band_counts[family][band] += 1

# Render a clean orthographic side view: Z runs along the tube, Y is vertical.
try:
    SCENE.render.engine = "BLENDER_EEVEE_NEXT"
except Exception:
    SCENE.render.engine = "CYCLES"
SCENE.render.resolution_x = 1024
SCENE.render.resolution_y = 1024
SCENE.render.resolution_percentage = 100
SCENE.render.image_settings.file_format = "PNG"
SCENE.render.image_settings.color_mode = "RGBA"
SCENE.render.film_transparent = True
SCENE.view_settings.view_transform = "Standard"
SCENE.view_settings.look = "None"
SCENE.view_settings.exposure = 0
SCENE.view_settings.gamma = 1
SCENE.render.image_settings.color_depth = "8"
SCENE.render.filepath = str(OUT / "javelin_side.png")

for obj in bpy.data.objects:
    if obj != SRC:
        obj.hide_render = True
mins = Vector((min(v.x for v in xs), min(v.y for v in xs), min(v.z for v in xs)))
maxs = Vector((max(v.x for v in xs), max(v.y for v in xs), max(v.z for v in xs)))
centre = (mins + maxs) * 0.5
cam_data = bpy.data.cameras.new("Side projection camera")
cam = bpy.data.objects.new("Side projection camera", cam_data)
SCENE.collection.objects.link(cam)
cam.location = centre + Vector((100, 0, 0))
cam.rotation_euler = (centre - cam.location).to_track_quat("-Z", "Y").to_euler()
cam_data.type = "ORTHO"
cam_data.ortho_scale = max(maxs.y - mins.y, maxs.z - mins.z) * 1.15
SCENE.camera = cam
bpy.ops.render.render(write_still=True)

blend_path = OUT / "javelin_side_painted.blend"
bpy.ops.wm.save_as_mainfile(filepath=str(blend_path))
(OUT / "paint_report.txt").write_text(
    "Input: user-provided javelin.blend\n"
    "Side view: camera at +X; camera-nearer X bands receive brighter colours.\n"
    "Material slots 0 and 1: olive painted surfaces. Slot 2 / other slots: grey unpainted surfaces.\n"
    f"Faces: {len(SRC.data.polygons)}; olive: {paint_counts['paint']}; grey: {paint_counts['grey']}\n"
    f"Bands far-to-near (olive): {band_counts['paint']}\n"
    f"Bands far-to-near (grey): {band_counts['grey']}\n"
    f"Depth X range: {xmin:.4f} .. {xmax:.4f}; bands: {cuts[0]:.4f}, {cuts[1]:.4f}, {cuts[2]:.4f}\n",
    encoding="utf-8")
print("PAINT_REPORT", paint_counts, band_counts, "x", xmin, xmax, "bands", cuts)
