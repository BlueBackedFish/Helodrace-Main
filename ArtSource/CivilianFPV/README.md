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
is added by the review outputs above. In-game scale and projection remain unverified.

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

## Game textures

`HD_FPVDrone` (building) and `HD_FPVDrone_Flying` use the fixed building tile density from
`ArtSource/IndustrialMachines/PRESENTATION_CALIBRATION.md`: 256px canvas, orthographic scale and
drawSize 1.5, 64-degree cameras aimed at the ground origin, 12px external outline, >=12px margin.
Game camera azimuths point the nose (-Y) to each direction: north 90, south -90, east 180 (the review
`east.png` above is named by camera position and shows the nose to the west).

The `Flight_rotor_discs` collection (translucent swept discs with a denser rim, hidden in review
renders) replaces the blades in flight. The flight sprite outlines the bladeless body and lays the disc
layer, rendered with the body as holdout, over it without its own outline. The shadow is a straight-down
silhouette of the flying model.

```powershell
& 'C:/Program Files/Blender Foundation/Blender 5.1/blender.exe' --background --threads 8 --python ArtSource/CivilianFPV/build.py
& 'C:/Program Files/Blender Foundation/Blender 5.1/blender.exe' --background --threads 8 --python ArtSource/CivilianFPV/render_game.py
python ArtSource/CivilianFPV/publish_game.py
```

`output/game_review.png` shows ground (top row), flight (bottom row) and the shadow; checks are in
`output/game_validation.json`. No in-game verification has been performed.

## Payload modules and fiber spool

`build.py` also authors hidden collections `Module_HEAT` (rocket warhead slung under the frame, nose well
forward), `Module_HE` (banded fragmentation canister across the top of the battery), `Module_MortarDrop`
(servo release bar with two finned rounds outboard of the plates), `Module_TargetAcquisition` (camera / laser
ball on an arm ahead of the nose) and `Accessory_FiberSpool` (canister on top of the battery, rear fiber guide).
They are placed where the 64-degree game camera sees them. `render_game.py` renders every module state (none,
HEAT, HE, drop with 2/1/0 rounds, acquisition) with and without the spool, plus module item icons;
`publish_game.py` writes `HD_FPVDrone{module}{_Fiber}_{dir}`, the flying set, shadows and `HD_FPVModule_*`.
