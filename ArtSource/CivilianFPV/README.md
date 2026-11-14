# Civilian FPV quadcopter

Original civilian hobby / aerial photography model. One model unit represents one
map cell. Four motor centers at `(±0.295, ±0.295)` and rotor radius `0.205` give an
exact **1 × 1 swept footprint**, including all rotor positions. Height: 0.276.
Forward: **−Y**, up: **+Z**, ground at Z=0; root pivot at the footprint center.

Material colors use dark carbon gray, black polymer propellers and mounts,
graphite battery wrap and neutral metal fittings. Muted color remains only on
the small power connector, lead and optical glass.

- `output/civilian_fpv.blend`: editable parts, cameras and four rotor pivots.
- `output/civilian_fpv.glb`: exchange model with unlit materials and rotor animation.
- `output/256`, `output/512`: transparent direction sprites, top and two inspection views.
- `output/OutlinedReview`: review copies with black silhouette outlines.
- `output/review_sheet.png`: native-size visual review.
- `output/report.json`: dimensions, palette, cameras, pivots and validation.

The 1.28-unit orthographic canvas includes transparent padding. Suggested square
sprite drawSize is `(1.28, 1.28)` to retain the 1 × 1 world footprint; the canvas
size must not be confused with the occupied size. No game Def or runtime feature
is added by this art-only asset. In-game scale and projection remain unverified.

## Rebuild

```powershell
& 'C:/Program Files/Blender Foundation/Blender 5.1/blender.exe' --background --threads 8 --python ArtSource/CivilianFPV/build.py
python ArtSource/CivilianFPV/package.py
```

Packaging requires Pillow, numpy and scipy, like the shared vehicle review tool.
It reuses `VehiclePipeline/images.py` and `outline_review.black_outline`; the
authored model reuses `PropAssets/modeling.py`. This is a new procedural model,
so the OBJ+blueprint import pipeline is not used. No source model or blueprint
was supplied, and no particular real-world brand/model is reproduced.
