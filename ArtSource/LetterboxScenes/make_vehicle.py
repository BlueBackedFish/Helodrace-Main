"""One flat picture of the M3A3 facing east for the letterbox scenes: hull, turret and gun of
ArtSource/M3A3Bradley/output with the usual black outlines (8 px at 1024, as the runtime vehicle has).

    python ArtSource/LetterboxScenes/make_vehicle.py
"""
from pathlib import Path
import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parents[2]


def black_outline(layer, radius):
    """The layer on its own silhouette grown by a round pen."""
    alpha = np.pad(np.asarray(layer)[..., 3], radius).astype(float)
    grown = np.zeros_like(alpha)
    for y in range(-radius, radius + 1):
        for x in range(-radius, radius + 1):
            cover = min(1.0, radius + 0.5 - (x * x + y * y) ** 0.5)
            if cover > 0:
                np.maximum(grown, np.roll(alpha, (y, x), (0, 1)) * cover, out=grown)
    ink = np.zeros((*layer.size[::-1], 4), np.uint8)
    ink[..., 3] = grown[radius:-radius, radius:-radius].round()
    picture = Image.fromarray(ink, "RGBA")
    picture.alpha_composite(layer)
    return picture


parts = [Image.open(ROOT / f"ArtSource/M3A3Bradley/output/{name}_east.png").convert("RGBA") for name in ("hull", "turret", "barrel")]
picture = Image.new("RGBA", (1024, 1024))
layers = [part.resize((1024, 1024), Image.LANCZOS) for part in parts]
# The outlines of turret and gun lie below both, so that none cuts across the gun.
for outlined, plain in ((layers[:1], []), (layers[1:], layers[1:])):
    for layer in outlined:
        picture.alpha_composite(black_outline(layer, 8))
    for layer in plain:
        picture.alpha_composite(layer)
picture.save(ROOT / "Textures/UI/Letterbox/HD_M3A3_East.png", optimize=True)
