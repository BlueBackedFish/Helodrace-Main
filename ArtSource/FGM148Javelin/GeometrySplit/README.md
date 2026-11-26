# FGM-148 launcher tube and sight split

This split uses the original user-provided `javelin.blend` from `C:/Users/human/Documents/GitHub/.texture/ref/javelin tube/`.
The source file remains untouched. The output keeps the original mesh coordinates, object transform, and source materials; it does not recolour the model.

The source mesh has many disconnected shells but distinct face material assignments. A neutral diagnostic render of the original material groups identified material slot 1 as the long launcher tube, slot 2 as its grey end cap, and slot 0 as the attached sight/handling assembly. The output has exactly two mesh objects:

- `Javelin Launcher Tube` — source material slots 1 and 2 (5,388 faces)
- `Javelin Sight` — source material slot 0 (6,399 faces)

All 11,787 source faces are accounted for. The split preserves the original materials and world-space placement. It keeps the source camera and light, and removes the unrelated default `Cube`.

Rebuild from the repository root:

```powershell
& 'C:/Program Files/Blender Foundation/Blender 5.1/blender.exe' -b 'C:/Users/human/Documents/GitHub/.texture/ref/javelin tube/javelin.blend' --python-exit-code 1 --python ArtSource/FGM148Javelin/GeometrySplit/split_model.py -- ArtSource/FGM148Javelin/GeometrySplit/output
```

Outputs are `output/javelin_tube_and_sight.blend` and `output/split_report.json`.
