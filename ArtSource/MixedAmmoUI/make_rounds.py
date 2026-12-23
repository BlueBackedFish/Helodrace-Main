"""Editor copies of the round textures: cropped to the round, outlined, and centred the same way.

The single-round textures differ in canvas scale, vertical centre (7.62 sits high) and outline (the .50 and
20 mm art is outlined, 5.56, 7.62 and .30-06 are not). The editor needs every round to fill its slot exactly, so
each source is cropped to its alpha bounds, given the same dark outline as the outlined rounds when it has none,
and placed upright and centred on a 256 x 256 canvas at 240 px tall (fill 0.9375, see MixedRoundOption).
The .50 rounds use the current generator art (ArtSource/Ammo127/output), not the older outlined textures.

    python ArtSource/MixedAmmoUI/make_rounds.py
"""
import glob, os
from PIL import Image, ImageFilter

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, "..", ".."))
OUT = os.path.join(ROOT, "Textures", "UI", "MixedAmmo", "Rounds")
LINE = (24, 25, 26, 255)
CANVAS, HEIGHT = 256, 240

SOURCES = (
    glob.glob(os.path.join(ROOT, "ArtSource", "Ammo127", "output", "HD_12X99MM*_a.png"))
    + [os.path.join(ROOT, "Textures", "Weapons", "ColdWar", "Ammo", "20x102mm", f"HD_20X102MM_{n}.png") for n in ("HEI", "HEIT", "API")]
    + glob.glob(os.path.join(ROOT, "Textures", "Weapons", "GreatWar", "Ammo", "3006", "*.png"))
    + glob.glob(os.path.join(ROOT, "Textures", "Weapons", "GreatWar", "Ammo", "11x59mmR", "*.png"))
    + glob.glob(os.path.join(ROOT, "Textures", "Weapons", "Modular", "Ammunition", "HD_Bullet_*.png"))
)


def outlined(im):
    """True when the round's silhouette edge is already dark (an outline is drawn in)."""
    a = im.getchannel("A")
    edge = a.point(lambda v: 255 if v > 128 else 0)
    inner = edge.filter(ImageFilter.MinFilter(5))
    px, ipx, rgb = edge.load(), inner.load(), im.convert("RGB").load()
    dark = total = 0
    for y in range(im.height):
        for x in range(im.width):
            if px[x, y] and not ipx[x, y]:
                total += 1
                if sum(rgb[x, y]) < 150: dark += 1
    return total and dark / total > 0.6


def normalise(path):
    im = Image.open(path).convert("RGBA")
    im = im.crop(im.getchannel("A").getbbox())
    if outlined(im):
        im = im.resize((max(1, round(im.width * HEIGHT / im.height)), HEIGHT), Image.LANCZOS)
    else:
        # Scale first, then outline at the final size: as thick, relative to the round, as the drawn-in outline on
        # the 20 mm art (about an eighth of the round's width, at least 4 px).
        width = im.width * HEIGHT / im.height
        t = max(4, round(width * 0.12))
        inner = HEIGHT - 2 * t
        im = im.resize((max(1, round(im.width * inner / im.height)), inner), Image.LANCZOS)
        pad = Image.new("RGBA", (im.width + 2 * t, HEIGHT))
        pad.alpha_composite(im, (t, t))
        mask = pad.getchannel("A").point(lambda v: 255 if v > 100 else 0).filter(ImageFilter.MaxFilter(2 * t + 1))
        line = Image.new("RGBA", pad.size, LINE)
        line.putalpha(mask)
        line.alpha_composite(pad)
        im = line
    out = Image.new("RGBA", (CANVAS, CANVAS))
    out.alpha_composite(im, ((CANVAS - im.width) // 2, (CANVAS - HEIGHT) // 2))
    return out


def main():
    os.makedirs(OUT, exist_ok=True)
    for f in glob.glob(os.path.join(OUT, "*.png")): os.remove(f)
    for path in SOURCES:
        normalise(path).save(os.path.join(OUT, os.path.basename(path)))
    print(len(SOURCES), "rounds ->", OUT)


if __name__ == "__main__":
    main()
