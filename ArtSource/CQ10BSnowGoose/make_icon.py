"""UI / world-map icon: the published body and rotor textures laid together and cropped to the aircraft.

  python ArtSource/CQ10BSnowGoose/make_icon.py

Reads Textures/Weapons/ModernWar/Drones/HD_CQ10B.png and HD_CQ10B_Rotor.png (top_sprite_publish.py output, both
centred on the rotor hub), writes HD_CQ10B_Icon.png (256 px, square, transparent margin).
"""
from pathlib import Path

from PIL import Image

REPO = Path(__file__).resolve().parents[2]
TEX = REPO / "Textures/Weapons/ModernWar/Drones"
SIZE = 256

body = Image.open(TEX / "HD_CQ10B.png").convert("RGBA")
rotor = Image.open(TEX / "HD_CQ10B_Rotor.png").convert("RGBA")
icon = body.copy()
icon.alpha_composite(rotor)
box = icon.getbbox()
side = max(box[2] - box[0], box[3] - box[1])
cx, cy = (box[0] + box[2]) // 2, (box[1] + box[3]) // 2
half = side // 2 + 8
icon = icon.crop((cx - half, cy - half, cx + half, cy + half)).resize((SIZE, SIZE), Image.LANCZOS)
icon.save(TEX / "HD_CQ10B_Icon.png")
print("ICON", box, side)
