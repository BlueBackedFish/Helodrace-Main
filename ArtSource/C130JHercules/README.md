# C-130J Super Hercules

Editable C-130J artwork from the supplied FBX archive. The short-body source proportions, four six-bladed propellers, two external fuel tanks and all 66 original meshes are retained. Flat light blue-gray emission uses the C-17 palette requested in this chat: body, wings, controls, engines and glazing reuse C17Globemaster/style.json colors. The vertical tail uses fin_detail, horizontal tail uses rudder, and radome is body +3 RGB. Propellers remain dark and wipers black. No lights, AO, shadows, source weathering or PBR textures are used.

- Model: `output/c130j_hercules.blend`.
- Transparent sprite: `output/HD_C130J.png`, **2494×2494 RGBA**, one **12px outside outline**.
- Runtime copy: `Textures/Effects/Aircraft/C130J/HD_C130J.png` from the repository root.
- Reviews: `output/model_review.png`, `preview.png`, `scale_review.png`, `cockpit_detail.png`, `aircraft_real_scale.png`.
- Verification: `output/model_validation.json`, `reopened_model_validation.json`, `texture_validation.json`, `visual_review.json`.

The original 83,994 faces and their UVs remain unchanged. `model_11` is the source landing-gear assembly and is retained hidden for the flight sprite. No gear-folding animation or invented closure is added. The 21 opaque glass panes follow inspected closed source window-frame loops in `windows.json`; the source frames and cockpit interior remain intact. Review renders with original texture colors are evidence only, not the final material treatment.

Four `CTRL_propeller_*` objects use the original FBX object origins. Their local Y axis rotates each six-bladed assembly independently. The source has no animation; the saved model is neutral, with no invented operating range. Original object transforms are retained in `analysis/source_import.json` and Blender object properties. Other flight-control hinges are not inferred from texture groups.

Native -Y forward / +Z up rotates uniformly to +Y forward / +Z up. The 40.41m nominal wingspan calibrates one scale factor; inferred length is recorded separately rather than stretching the axes. Source proportions fit the short C-130J more closely than the 34.37m C-130J-30. Dimension reference: [Lockheed Martin C-130J Fast Facts, April 2025](https://www.lockheedmartin.com/content/dam/lockheed-martin/aero/documents/C-130FastFacts/April%202025%20C-130J%20Fast%20Facts.pdf).

`output/aircraft_real_scale.png` uses the shared C-17/F-22/B-52 physical scale, not normalized spans. Resolution and drawSize include transparent padding and the 12px outline; use the generated `draw_size_tiles` in `output/model_validation.json` without another scale multiplier. No aircraft Def, flight code or in-game verification is included. No blueprint was supplied, and no matched C-130 RimThunder comparison is claimed.

## Regenerate

From the repository root, with Blender 5.1, 7-Zip and Python 3.11+ containing numpy, Pillow and scipy:

```powershell
& 'C:/Program Files/Blender Foundation/Blender 5.1/blender.exe' -b --python-exit-code 1 --python ArtSource/C130JHercules/prepare_source.py
python ArtSource/C130JHercules/configure.py
& 'C:/Program Files/Blender Foundation/Blender 5.1/blender.exe' -b -t 6 --python-exit-code 1 --python ArtSource/C130JHercules/build.py
& 'C:/Program Files/Blender Foundation/Blender 5.1/blender.exe' -b ArtSource/C130JHercules/output/c130j_hercules.blend --python-exit-code 1 --python ArtSource/C130JHercules/verify_model.py
python ArtSource/C130JHercules/package.py
```

`source.json` pins the read-only RAR and FBX hashes. Extraction and the deterministic OBJ intermediate stay under the ignored repository `.temp` directory. Source transforms are baked into the intermediate; coordinates, topology and UVs are checked independently in the reopened delivery. Common `VehiclePipeline` intake, part atlases, source parser, linear-alpha resizing and outline tooling are reused. Vehicle-specific role selections and native-coordinate paint boundaries remain inside this project.
