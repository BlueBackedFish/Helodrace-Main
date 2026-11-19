# 60mm mortar round

M720-like 60mm HE mortar bomb (0.34 m long, 60 mm across): ogive FDE body with a yellow HE band, metal fuze,
tail boom and four fins. `profile.py` holds the shape and is shared with the FPV drone's drop round
(`ArtSource/CivilianFPV/build.py`, scaled 1.6 to that model's units).

```powershell
& 'C:/Program Files/Blender Foundation/Blender 5.1/blender.exe' --background --python ArtSource/Mortar60mm/build.py
python ArtSource/Mortar60mm/package.py
```

`build.py` renders an orthographic side view, nose up, at 1024 px with fixed Emission colours (lighter centre,
darker sides) like the existing 81mm shell icons; `package.py` adds a 4 px (at 256 px) black outline and writes
`Textures/Weapons/ModernWar/Ammo/HD_60mmM720HE.png` and `Projectiles/HD_60mmM720HE_proj.png`. No 60mm mortar exists
yet; no in-game check has been made.
