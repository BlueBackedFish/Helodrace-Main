"""Outlined 1024 px sprites and review sheets from output/raw (Python with Pillow, numpy and scipy).

Same conventions as ../HeavyMachineGuns/package.py: one world outline width, gun top art facing +X
for the vanilla turret top, tripod art facing north, UI icon outlined in icon pixels.
Writes to output/Runtime only; nothing under Textures/ or Defs/ is touched.
"""
from pathlib import Path
import json, math, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy.ndimage import distance_transform_edt

ROOT = Path(__file__).resolve().parent
OUT = ROOT / "output"
HMG = ROOT.parent / "HeavyMachineGuns"
sys.path.insert(0, str(ROOT.parent / "VehiclePipeline"))
from images import resize_linear  # noqa: E402

meta = json.loads((OUT / "metadata.json").read_text())
style = json.loads((HMG / "art_style.json").read_text())
scale = json.loads((HMG / "scale_reference.json").read_text())
TILES = scale["baseline_m2_visible_length_tiles"] / scale["weapon_length_m"]["M2HB"]   # tiles per metre
gun_draw, mount_draw = meta["gun_ortho_m"] * TILES, meta["mount_ortho_m"] * TILES
world = style["outline_world_tiles"]


def outline(image, radius):
    a = np.asarray(image.getchannel("A")).astype(float) / 255
    d = distance_transform_edt(a < .5)
    back = Image.new("RGBA", image.size)
    back.putalpha(Image.fromarray((np.maximum(np.clip(radius + .5 - d, 0, 1), a) * 255).round().astype("uint8")))
    return Image.alpha_composite(back, image)


def placed(image, draw, size):
    n = round(image.width * draw / size)
    canvas = Image.new("RGBA", image.size)
    layer = resize_linear(image, n)
    canvas.alpha_composite(layer, ((image.width - n) // 2,) * 2)
    return canvas


raw = {k: Image.open(OUT / "raw" / (k + ".png")).convert("RGBA") for k in ("gun", "mount")}
gun = outline(raw["gun"], world / gun_draw * 2048)
mount = outline(raw["mount"], world / mount_draw * 2048)
RUN = OUT / "Runtime"
RUN.mkdir(exist_ok=True)
sprites = {"HD_M1914Hotchkiss_Top": resize_linear(gun, 1024).transpose(Image.Transpose.ROTATE_270),
           "HD_M1914Hotchkiss_Tripod": resize_linear(mount, 1024)}

size = max(gun_draw, mount_draw)
layers = [placed(raw["mount"], mount_draw, size), placed(raw["gun"], gun_draw, size)]
b = Image.alpha_composite(*layers).getchannel("A").getbbox()
side = math.ceil(max(b[2] - b[0], b[3] - b[1]) * 1024 / 928)
icon = Image.new("RGBA", (2048, 2048))
for layer in layers:
    sq = Image.new("RGBA", (side, side))
    sq.alpha_composite(layer.crop(b), ((side - b[2] + b[0]) // 2, (side - b[3] + b[1]) // 2))
    icon = Image.alpha_composite(icon, outline(resize_linear(sq, 2048), style["icon_outline_pixels"] * 2))
sprites["HD_M1914Hotchkiss_UI"] = resize_linear(icon, 1024)
bounds = {}
for name, im in sprites.items():
    x0, y0, x1, y1 = bounds[name] = im.getchannel("A").getbbox()
    assert min(x0, y0, 1024 - x1, 1024 - y1) >= 8, (name, bounds[name])
    im.save(RUN / (name + ".png"))

# Same-scale review beside the two deployed heavy machine guns.
entries = [("Hotchkiss M1914 11 mm", gun, mount, gun_draw, mount_draw)]
for kind, top, turn in (("M2HB", None, 0), ("M1917", "HD_m1917HMG_Top", 90)):
    m = json.loads((HMG / "output" / kind / "metadata.json").read_text())
    r = HMG / "output/Runtime"
    if top:
        g = Image.open(r / (top + ".png")).convert("RGBA").rotate(turn)
    else:
        g = Image.alpha_composite(Image.open(r / "HD_M2HB_Barrel.png").convert("RGBA"), Image.open(r / "HD_M2HB_Body.png").convert("RGBA"))
    entries.append((kind, g, Image.open(r / f"HD_{kind}_Tripod.png").convert("RGBA"), m["gun_draw_tiles"], m["mount_draw_tiles"]))
frame = max(max(e[3], e[4]) for e in entries)
sheet = Image.new("RGB", (620 * 3, 660), (65, 70, 73))
draw = ImageDraw.Draw(sheet)
font = ImageFont.truetype("C:/Windows/Fonts/arial.ttf", 20)
for i, (label, g, m, gd, md) in enumerate(entries):
    im = Image.new("RGBA", (620, 620))
    for layer, d in ((m, md), (g, gd)):
        n = round(620 * d / frame)
        im.alpha_composite(resize_linear(layer, n), ((620 - n) // 2,) * 2)
    sheet.paste(im, (620 * i, 40), im)
    draw.text((620 * i + 15, 10), label, font=font, fill="white")
sheet.save(OUT / "preview.png")
manifest = dict(gun_draw_tiles=gun_draw, mount_draw_tiles=mount_draw, visible_gun_length_tiles=meta["weapon_length_m"] * TILES,
                muzzle_forward_tiles=meta["muzzle"][1] * TILES, outline_world_tiles=world, bounds=bounds,
                axes="Top faces +X (vanilla turret top); tripod and UI face north; image centre = traverse axis")
(OUT / "manifest.json").write_text(json.dumps(manifest, indent=2) + "\n")
print("SPRITES_OK", {k: round(v, 4) for k, v in manifest.items() if isinstance(v, float)})
