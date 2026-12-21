# Operations (Questline) Desk

2×2 sprite-proxy desk for `HD_QuestlineDesk`, built with the Blender 5.1 furniture pipeline. The working side faces -Y (North view). Four sturdy corner legs, perimeter stretchers, a two-drawer cabinet with brass pulls on the front-left, and a rear-right shelf holding rolled maps support the tabletop. The desktop carries a large unfolded tactical map with grid lines, contours, river, route lines, and pushpins; cream and yellow pinned memo notes; a brass compass paperweight; a wooden straightedge ruler with tick marks; a semicircular brass protractor; and a drafting pencil.

This is furniture, so it follows the `ProductionPlanningDesk` / `CollinsRadioDesk` furniture rules: fixed Emission colors, no lights or shadows, restrained face shading (~8 RGB levels between top / ±Y front / ±X side), vanilla `WoodLog` top `(133,97,67)`, and all-black CutoutComplex masks so construction stuff never recolors wood, brass, or paper.

The center anchor is the desktop mesh `01_Desktop` (`ArtSource/BuildingAlignment` rule), so the tabletop sits on the 2×2 footprint center in all four directions. One model unit is one game tile.

Rebuild and publish from the repository root:

```powershell
& 'C:\Program Files\Blender Foundation\Blender 5.1\blender.exe' -b --python-exit-code 1 --python ArtSource/QuestlineDesk/build_questline_desk.py
& 'C:\Program Files\Blender Foundation\Blender 5.1\blender.exe' -b --python-exit-code 1 --python ArtSource/IndustrialMachines/normalize_density.py -- HD_QuestlineDesk
```

Outputs: `Textures/Buildings/HD_QuestlineDesk_{north,east,south,west}.png` with all-black `…m.png` masks, `preview_four_views.png`, `preview_north_east_south.png`, `preview_256px.png`, and `validation.json`.
