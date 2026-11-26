# Javelin side projection paint study

Separate paint study of `C:/Users/human/Documents/GitHub/.texture/ref/javelin tube/javelin.blend`.
The source file is not modified. The side camera looks from +X; face-centre X is split into four bands,
with brighter olive/grey values for bands closer to the camera. Source material slots 0 and 1 are treated
as painted olive surfaces; slot 2 and any other slots are treated as unpainted grey surfaces. The slot-2
classification is a practical interpretation of the source material split because the file has no linked
base-colour textures and all three slots have default white display colours.

Run from the repository root:

```powershell
& 'C:/Program Files/Blender Foundation/Blender 5.1/blender.exe' -b 'C:/Users/human/Documents/GitHub/.texture/ref/javelin tube/javelin.blend' --python-exit-code 1 --python ArtSource/FGM148Javelin/SideProjection/paint_side.py -- ArtSource/FGM148Javelin/SideProjection/output
```

Outputs: `output/javelin_side.png`, `output/javelin_side_painted.blend`, and `output/paint_report.txt`.
The render is a transparent orthographic side view with fixed emission colours and no lighting/shadows.
