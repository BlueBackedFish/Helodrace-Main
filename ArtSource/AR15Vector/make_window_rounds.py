"""Round bands seen through the PMAG side window (GraphMagazineWindowUtility).

Each band is one round's brass case seen side-on through the slot: the bands of the cartridge
image (HDG_AR15_Round_*: dark rim, base brass, lighter middle) squeezed to one round's share of
the stack. The left column lies behind the right one when the rifle is seen from its right side,
so its band is a little darker.

Size matches the window def (GraphParts_AR15.xml magazineWindow): width 18, roundPitch 13, at
canvas scale (one texture pixel per canvas pixel).

Run: python -I ArtSource/AR15Vector/make_window_rounds.py
"""

import os

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "..", "..", "Textures", "Weapons", "ModularGraph", "AR15")
WIDTH, PITCH = 18, 13

RIM = (170, 132, 17)
BASE = (213, 165, 21)
LIGHT = (217, 173, 42)
# Top to bottom across one case, from the cartridge image's profile.
PROFILE = [RIM, BASE, BASE, LIGHT, LIGHT, LIGHT, LIGHT, LIGHT, BASE, BASE, BASE, (179, 139, 18), RIM]
FAR_SHADE = 0.8       # the far column: a little darker
FAR_DESATURATE = 0.15  # and slightly greyer, as shade does


def shade(colour, factor, desaturate):
    grey = sum(colour) / 3.0
    mixed = [c + (grey - c) * desaturate for c in colour]
    return tuple(int(round(max(0, min(255, c * factor)))) for c in mixed)


def band(far):
    assert len(PROFILE) == PITCH
    image = Image.new("RGBA", (WIDTH, PITCH))
    for y, colour in enumerate(PROFILE):
        if far:
            colour = shade(colour, FAR_SHADE, FAR_DESATURATE)
        for x in range(WIDTH):
            image.putpixel((x, y), colour + (255,))
    return image


def main():
    for name, far in (("HDG_AR15_MagWindowRound_Near", False), ("HDG_AR15_MagWindowRound_Far", True)):
        path = os.path.abspath(os.path.join(OUT, name + ".png"))
        band(far).save(path)
        print("wrote", path)


if __name__ == "__main__":
    main()
