"""Publish the shared cargo parachute canopy and the general cargo bundle sprite.

The canopy is the HELLVADS round cargo canopy (one of the four registered renders), so vehicle
and general cargo drops use the same art. The bundle is a soft cargo bag on a plywood skid with
cross webbing, drawn with fixed colours and the project's black outline.

    python ArtSource/ParachuteCargo/build.py
"""
from pathlib import Path
import json
from PIL import Image, ImageDraw, ImageFilter

HERE = Path(__file__).resolve().parent
MAIN = HERE.parent.parent
OUT = MAIN / 'Textures/Items/Airdrop'
PIXELS_PER_TILE = 170.6667

# --- canopy: top-left canopy of the registered HELLVADS render (already outlined at 12 px).
source = Image.open(HERE.parent / 'HeavyAirdrop/output/m8/Textures/canopy_east.png').convert('RGBA')
w, h = source.size
box = source.getchannel('A').crop((0, 0, w // 2, h // 2)).getbbox()
box = (max(0, box[0] - 4), max(0, box[1] - 4), box[2] + 4, box[3] + 4)
canopy = source.crop(box)
OUT.mkdir(parents=True, exist_ok=True)
canopy.save(OUT / 'Canopy.png')

# --- cargo bundle: drawn at 4x, reduced to 256 px (1.5 tiles at runtime).
S = 1024
bag = Image.new('RGBA', (S, S))
d = ImageDraw.Draw(bag)
olive_top, olive_front, olive_dark = (104, 116, 74), (82, 92, 58), (62, 70, 44)
web, web_dark = (177, 173, 144), (140, 136, 110)
ply, ply_dark = (176, 138, 90), (132, 100, 62)
left, right = 150, 874
top, top_front, front_bottom, skid_bottom = 170, 640, 790, 860
# Plywood skid board, front edge visible below the bag.
d.rounded_rectangle((left - 30, front_bottom - 40, right + 30, skid_bottom), 18, fill=ply)
d.rectangle((left - 30, front_bottom + 20, right + 30, skid_bottom - 10), fill=ply_dark)
# Bag front face and top face (soft, slightly bulged corners).
d.rounded_rectangle((left, top_front - 60, right, front_bottom), 40, fill=olive_front)
d.rounded_rectangle((left, top, right, top_front), 70, fill=olive_top)
# Gathered top closure.
d.ellipse((S // 2 - 90, (top + top_front) // 2 - 60, S // 2 + 90, (top + top_front) // 2 + 60), fill=olive_dark)
# Cross webbing over the top and down the front face.
for x in (S // 2 - 170, S // 2 + 130):
    d.rectangle((x, top - 8, x + 40, front_bottom), fill=web)
    d.rectangle((x, top_front - 4, x + 40, front_bottom), fill=web_dark)
for y in ((top + top_front) // 2 - 130, (top + top_front) // 2 + 100):
    d.rectangle((left - 8, y, right + 8, y + 40), fill=web)
# Four corner suspension rings where the slings attach.
corners = [(left + 70, top + 60), (right - 70, top + 60), (left + 70, top_front - 70), (right - 70, top_front - 70)]
for cx, cy in corners:
    d.ellipse((cx - 30, cy - 30, cx + 30, cy + 30), outline=(40, 40, 36), width=14)

alpha = bag.getchannel('A')
outline = alpha.filter(ImageFilter.MaxFilter(25))
result = Image.new('RGBA', (S, S), (0, 0, 0, 0))
result.paste((0, 0, 0, 255), (0, 0), outline)
result.alpha_composite(bag)
crop = result.getchannel('A').getbbox()
crop = (crop[0] - 8, crop[1] - 8, crop[2] + 8, crop[3] + 8)
result = result.crop(crop)
scale = 256 / max(result.size)
bundle = result.resize((round(result.width * scale), round(result.height * scale)), Image.Resampling.LANCZOS)
bundle.save(OUT / 'CargoBundle.png')

# Registration data for ParachuteCanopyDef / ParachuteCargo: fractions of each sprite.
def frac(point):
    return [round((point[0] - crop[0]) / result.width - .5, 4), round(.5 - (point[1] - crop[1]) / result.height, 4)]
report = dict(
    canopy=dict(pixels=list(canopy.size), tiles=[round(canopy.width / PIXELS_PER_TILE, 4), round(canopy.height / PIXELS_PER_TILE, 4)],
                skirt_center=[0, 0], skirt_radius=[.42, .42]),
    bundle=dict(pixels=list(bundle.size), aspect=round(bundle.height / bundle.width, 4), hang_points=[frac(c) for c in corners]))
(HERE / 'registration.json').write_text(json.dumps(report, indent=2) + '\n')
print('PARACHUTE_CARGO_ART_PASS:', json.dumps(report))
