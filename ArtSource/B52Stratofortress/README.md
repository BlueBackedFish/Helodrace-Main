# B-52H Stratofortress

The supplied OBJ is retained as an editable Blender aircraft, with separate original control meshes and UVs. Whole source skin components receive constant emission paint: flat fuselage/nacelles, slightly darker main wings, bright vertical tail and darker horizontal tail. No curvature gradient, lights, shadows, AO, gloss, weathering or source PBR textures are used.

- Editable model: `output/b52h_stratofortress.blend`.
- Transparent top sprite: `output/HD_B52.png`; runtime copy: `Textures/Effects/Aircraft/B52/HD_B52.png` from the repository root.
- Unoutlined master: `output/top_plain_4096.png`; delivery-size unoutlined/outlined images are also retained.
- Reviews: `output/model_review.png`, `preview.png`, `scale_review.png`, `C17_B52_real_scale.png`.
- Paint revision: `output/paint_review.png` compares the original `771fe5de` artwork with the flat finish.
- Current cleanup: `output/cleanup_review.png` and `cleanup_detail_review.png` compare against `13fef628`.
- Checks: `output/model_validation.json`, `reopened_model_validation.json`, `texture_validation.json`, `visual_review.json`.

All 338 groups / 868,808 original faces remain available, including the hidden `SOURCE_ORIGINAL_fuse` before cleanup. The visible fuselage omits 4,224 faces in 27 inspected small fitting components: latch rings, handles, dorsal cover and its raised pedestal. These are disconnected from the primary skin, which remains unchanged. Small dorsal/crossbar antennas and named antenna groups remain, painted slightly darker. Flame/muzzle-flash/fan billboards, six overlapping alternative weapon pylons and the source's detached `gun1_cover` are hidden in a named archive collection, with individual reasons in `vehicle.json`. Physical fan meshes, source retracted landing gear, bay interiors, original tail gun and sensors remain. The source's asymmetric spoiler pose is preserved; no invented mechanical hinges or animation limits are added.

`surface_paint.json` pins exterior skin, nacelle, control-panel, fin, retained antenna and removed fitting selections to the source hash. Connected components keep color boundaries off arbitrary triangle centroids. The radome/body boundary is a binary world-Y plane at 19m in the emission material; it cuts straight across source triangles. Wing/tail joint curves follow exterior skins; dangling rib traces are pruned. Fuselage lines are now three closed source hatch footprints laid flat just above their source skin/cover surfaces, with the requested 0.0525m diameter. This removes the remaining internal-rib strokes and protruding fitting outlines. Palette RGB: body 160/169/174, wings 145/155/162, vertical tail 183/191/196, horizontal tail 132/143/151, engines 117/129/139, antennas 137/147/154. Source geometry and UVs remain exact in the original archive; the retained visible fuselage subset is checked independently.

Native +X nose / +Y up rotates to +Y nose / +Z up. One uniform factor calibrates the original 56.3644m span to 56.4m; length including the original tail gun is measured separately. The published 48.5m length is a reference, not a reason to stretch the model independently. Dimension source: [USAF B-52 fact sheet](https://www.afgsc.af.mil/About/Fact-Sheets/Article/630716/b-52-stratofortress/).

Output uses the shared C-17/F-22 physical scale, the existing 170.6667px/tile density, a 12px outside outline and at least 20px nominal transparent margin. Actual dimensions, margins, camera framing and draw size are generated into the validation files. No aircraft Def or gameplay controller is added; in-game verification and blueprint comparison remain unperformed.

## Regenerate

From the repository root, use Python 3.11+ with numpy, Pillow and scipy, plus Blender 5.1:

```powershell
# Initial intake was created with VehiclePipeline/pipeline.py prepare, then configure.py.
python ArtSource/B52Stratofortress/prepare_paint.py
& 'C:/Program Files/Blender Foundation/Blender 5.1/blender.exe' -b -t 6 --python-exit-code 1 --python ArtSource/B52Stratofortress/build.py
& 'C:/Program Files/Blender Foundation/Blender 5.1/blender.exe' -b ArtSource/B52Stratofortress/output/b52h_stratofortress.blend --python-exit-code 1 --python ArtSource/B52Stratofortress/verify_model.py
python ArtSource/B52Stratofortress/package.py
```

The original OBJ/MTL/textures remain read-only outside the repository. Source hashes are pinned. `inventory.json` records inclusive source-face ranges instead of repeating every face number; source geometry is read through the common `VehiclePipeline.read_obj` parser. Joint overlays are separate curves parented to their source meshes; the unoutlined master remains separate from outline postprocessing.
