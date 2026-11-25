"""Compose output/views/*.png into output/review_sheet.png on a light grey background."""
from pathlib import Path
from PIL import Image, ImageDraw
V = Path(__file__).resolve().parent/"output"/"views"
names = ["iso_front", "iso_rear", "game_east54", "side", "front", "top"]
cell = 512
sheet = Image.new("RGB", (cell*3, cell*2 + 40), (200, 202, 204))
d = ImageDraw.Draw(sheet)
for i, n in enumerate(names):
    im = Image.open(V/f"{n}.png").convert("RGBA").resize((cell, cell), Image.LANCZOS)
    x, y = (i % 3)*cell, (i//3)*(cell + 20)
    sheet.paste(im, (x, y + 20), im)
    d.text((x + 8, y + 4), n, fill=(20, 20, 20))
sheet.save(V.parent/"review_sheet.png")
