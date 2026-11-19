"""Outline the 1024 px side render and publish the 256 px item and projectile sprites.

The existing ammo icons carry a thin black outline; it is drawn here as a 16 px disc dilation at 1024 px, which
is 4 px at the 256 px game size, then reduced with linear-light averaging.
"""
import json
from pathlib import Path

import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parent
REPO = ROOT.parents[1]
OUT = ROOT / 'output'
RADIUS = 16

src = np.asarray(Image.open(OUT / 'side_1024.png').convert('RGBA'), dtype=np.float32) / 255
alpha = src[:, :, 3]
h, w = alpha.shape
padded = np.pad(alpha, RADIUS)
grown = np.zeros_like(alpha)
for dy in range(-RADIUS, RADIUS + 1):
    for dx in range(-RADIUS, RADIUS + 1):
        if dx * dx + dy * dy <= RADIUS * RADIUS:
            np.maximum(grown, padded[RADIUS + dy:RADIUS + dy + h, RADIUS + dx:RADIUS + dx + w], out=grown)
ratio = np.divide(alpha, grown, out=np.zeros_like(alpha), where=grown > 0)
out = src.copy()
out[:, :, :3] *= ratio[:, :, None]
out[:, :, 3] = grown

# Linear-light premultiplied 4x reduction.
lin = np.where(out[:, :, :3] <= .04045, out[:, :, :3] / 12.92, ((out[:, :, :3] + .055) / 1.055) ** 2.4)
pre = np.concatenate([lin * out[:, :, 3:4], out[:, :, 3:4]], axis=2)
small = pre.reshape(256, 4, 256, 4, 4).mean(axis=(1, 3))
a = small[:, :, 3:4]
rgb = np.divide(small[:, :, :3], a, out=np.zeros_like(small[:, :, :3]), where=a > 1e-6)
rgb = np.where(rgb <= .0031308, rgb * 12.92, 1.055 * np.power(np.clip(rgb, 0, 1), 1 / 2.4) - .055)
pixels = np.clip(np.rint(np.concatenate([rgb, a], axis=2) * 255), 0, 255).astype(np.uint8)
image = Image.fromarray(pixels, 'RGBA')

targets = {
    'item': REPO / 'Textures/Weapons/ModernWar/Ammo/HD_60mmM720HE.png',
    'projectile': REPO / 'Textures/Weapons/ModernWar/Projectiles/HD_60mmM720HE_proj.png',
}
for path in targets.values():
    path.parent.mkdir(parents=True, exist_ok=True)
    image.save(path)
ys, xs = np.nonzero(pixels[:, :, 3] > 128)
(OUT / 'package.json').write_text(json.dumps({
    'outline_px_at_256': RADIUS / 4, 'size': 256, 'body_rows': [int(ys.min()), int(ys.max())],
    'body_cols': [int(xs.min()), int(xs.max())], 'targets': {k: str(v.relative_to(REPO)) for k, v in targets.items()},
    'in_game_tested': False}, indent=2) + '\n', encoding='utf-8')
print('MORTAR60_PUBLISHED', ys.min(), ys.max(), xs.min(), xs.max())
