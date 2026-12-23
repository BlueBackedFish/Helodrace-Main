"""Outlined 1024 px sprites and review sheets from output/raw (Python with Pillow, numpy and scipy).

Same conventions as ../HeavyMachineGuns/package.py: one world outline width, gun layers and tripod art
facing north (Helodrace.CompFeedStripTurret draws lower, strip, upper), UI icon outlined in icon pixels.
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


raw = {k: Image.open(OUT / "raw" / (k + ".png")).convert("RGBA") for k in ("gun", "mount", "gun_lower", "gun_upper")}
gun = outline(raw["gun"], world / gun_draw * 2048)
mount = outline(raw["mount"], world / mount_draw * 2048)
RUN = OUT / "Runtime"
RUN.mkdir(exist_ok=True)
lower, upper = (outline(raw[k], world / gun_draw * 2048) for k in ("gun_lower", "gun_upper"))
sprites = {"HD_M1914Hotchkiss_Lower": resize_linear(lower, 1024), "HD_M1914Hotchkiss_Upper": resize_linear(upper, 1024),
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

# Feed strip pictures 00..24: rounds already fired from the strip.
strip = meta["strip"]
strip_draw = strip["width_m"] * TILES
(RUN / "Strip").mkdir(exist_ok=True)
frames = []
for n in range(strip["rounds"] + 1):
    im = outline(Image.open(OUT / "raw/strip" / f"{n:02d}.png").convert("RGBA"), world / strip_draw * 1024)
    x0, y0, x1, y1 = im.getchannel("A").getbbox()
    assert min(x0, y0, 1024 - x1, 256 - y1) >= 4, (n, x0, y0, x1, y1)
    im = resize_linear(im, 384) if im.width == im.height else im.convert("RGBa").resize((384, 96), Image.LANCZOS).convert("RGBA")
    im.save(RUN / "Strip" / f"HD_M1914Hotchkiss_Strip{n:02d}.png")
    frames.append(im)

# Ammunition item: one, two and three full strips.
rows = Image.open(OUT / "raw/strip/00.png").convert("RGBA").resize((940, 235), Image.LANCZOS)
rows = outline(rows, 14)
for suffix, count in (("a", 1), ("b", 2), ("c", 3)):
    im = Image.new("RGBA", (1024, 1024))
    for i in range(count):
        im.alpha_composite(rows, (42 + (i % 2) * 30 - 15 * (count > 1), 512 - 118 + round((i - (count - 1) / 2) * 180)))
    x0, y0, x1, y1 = im.getchannel("A").getbbox()
    assert min(x0, y0, 1024 - x1, 1024 - y1) >= 8, (suffix, x0, y0, x1, y1)
    resize_linear(im, 256).save(RUN / f"HD_11x59R_Strip_{suffix}.png")

# Review of the moving strip: the turning layers with 0, 8, 16 and 24 rounds fired.
px = 1024 / gun_draw
feed = Image.new("RGB", (4 * 560, 560), (65, 70, 73))
for i, n in enumerate((0, 8, 16, 24)):
    im = sprites["HD_M1914Hotchkiss_Lower"].copy()
    s = frames[n].resize((round(strip_draw * px), round(strip_draw * px / 4)), Image.LANCZOS)
    x = 512 + (strip["center_m"][0] + n * strip["pitch_m"]) * TILES * px - s.width / 2
    y = 512 - strip["center_m"][1] * TILES * px - s.height / 2
    im.alpha_composite(s, (round(x), round(y)))
    im.alpha_composite(sprites["HD_M1914Hotchkiss_Upper"])
    im = im.crop((232, 232, 792, 792))
    feed.paste(im, (560 * i, 0), im)
feed.save(OUT / "feed_preview.png")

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
                strip_draw_tiles=[strip_draw, strip_draw / 4], strip_center_tiles=[v * TILES for v in strip["center_m"]],
                strip_pitch_tiles=strip["pitch_m"] * TILES, strip_rounds=strip["rounds"],
                axes="every picture faces north; image centre = traverse axis, except the strip (strip_center_tiles, right and forward)")
(OUT / "manifest.json").write_text(json.dumps(manifest, indent=2) + "\n")
print("SPRITES_OK", {k: round(v, 4) for k, v in manifest.items() if isinstance(v, float)})
