"""Compose the FPV game textures from render_game.py layers.

- Ground (building) and flight body: 12px black outline beneath the render, by alpha dilation with a
  12px disc at final size, exactly like IndustrialMachines/sprite_common.outline_file.
- Flight: translucent rotor-disc layer laid over the outlined body, without its own outline.
- Shadow: straight-down silhouette of the flying drone (rotor discs at their own opacity), black.
"""
import json
from pathlib import Path

import numpy as np
from PIL import Image

ROOT = Path(__file__).resolve().parent
REPO = ROOT.parent.parent
RAW = ROOT / 'output' / 'game_raw'
TEX = REPO / 'Textures' / 'Weapons' / 'ModernWar' / 'Drones'
info = json.loads((RAW / 'render_info.json').read_text(encoding='utf-8'))
RADIUS = info['outline_pixels']
SIZE = info['resolution']


def load(name):
    return np.asarray(Image.open(RAW / name).convert('RGBA'), dtype=np.float32) / 255


def save(pixels, name):
    TEX.mkdir(parents=True, exist_ok=True)
    Image.fromarray(np.clip(np.rint(pixels * 255), 0, 255).astype(np.uint8), 'RGBA').save(TEX / name)


def outline(pixels):
    alpha = pixels[:, :, 3]
    h, w = alpha.shape
    padded = np.pad(alpha, RADIUS)
    grown = np.zeros_like(alpha)
    for dy in range(-RADIUS, RADIUS + 1):
        for dx in range(-RADIUS, RADIUS + 1):
            if dx * dx + dy * dy <= RADIUS * RADIUS:
                np.maximum(grown, padded[RADIUS + dy:RADIUS + dy + h, RADIUS + dx:RADIUS + dx + w], out=grown)
    ratio = np.divide(alpha, grown, out=np.zeros_like(alpha), where=grown > 0)
    result = pixels.copy()
    result[:, :, :3] *= ratio[:, :, None]
    result[:, :, 3] = grown
    return result


def over(top, bottom):
    a = top[:, :, 3:4] + bottom[:, :, 3:4] * (1 - top[:, :, 3:4])
    rgb = top[:, :, :3] * top[:, :, 3:4] + bottom[:, :, :3] * bottom[:, :, 3:4] * (1 - top[:, :, 3:4])
    rgb = np.divide(rgb, a, out=np.zeros_like(rgb), where=a > 0)
    return np.concatenate([rgb, a], axis=2)


def margin(pixels):
    y, x = np.nonzero(pixels[:, :, 3] > .5)
    return int(min(x.min(), y.min(), SIZE - 1 - x.max(), SIZE - 1 - y.max()))


def lens_x(pixels):
    """Mean x of the bluish lens glass; None when the lens faces away."""
    r, g, b, a = (pixels[:, :, i] for i in range(4))
    ys, xs = np.nonzero((a > .8) & (b - r > .045))
    return float(xs.mean()) if len(xs) >= 3 else None


report = {'outline_pixels': RADIUS, 'resolution': SIZE, 'textures': {}}
for direction in ('north', 'south', 'east'):
    ground = outline(load(f'ground_{direction}.png'))
    body = outline(load(f'flight_body_{direction}.png'))
    flight = over(load(f'flight_discs_{direction}.png'), body)
    save(ground, f'HD_FPVDrone_{direction}.png')
    save(flight, f'HD_FPVDrone_Flying_{direction}.png')
    for name, pixels in (('ground', ground), ('flight', flight)):
        assert pixels.shape[:2] == (SIZE, SIZE)
        assert margin(pixels) >= RADIUS, (name, direction, margin(pixels))
    report['textures'][direction] = {'ground_margin': margin(ground), 'flight_margin': margin(flight),
                                     'lens_x': lens_x(load(f'flight_body_{direction}.png'))}

# Nose direction check: the east sprite shows the lens right of centre, south shows it, north hides it.
east_lens = report['textures']['east']['lens_x']
assert east_lens is not None and east_lens > SIZE / 2, east_lens
assert report['textures']['south']['lens_x'] is not None

shadow_alpha = load('flight_shadow_top.png')[:, :, 3]
shadow = np.zeros((SIZE, SIZE, 4), np.float32)
shadow[:, :, 3] = shadow_alpha
save(shadow, 'HD_FPVDrone_Shadow.png')
report['shadow'] = {'top_down': True, 'nose_up': True, 'max_alpha': float(shadow_alpha.max())}

# Review sheet at native size on a mid-grey ground: ground row, flight row, shadow.
sheet = Image.new('RGBA', (SIZE * 4, SIZE * 2), (128, 132, 128, 255))
for column, direction in enumerate(('north', 'south', 'east')):
    for row, prefix in enumerate(('HD_FPVDrone_', 'HD_FPVDrone_Flying_')):
        sheet.alpha_composite(Image.open(TEX / f'{prefix}{direction}.png'), (column * SIZE, row * SIZE))
shadow_preview = Image.open(TEX / 'HD_FPVDrone_Shadow.png')
sheet.alpha_composite(shadow_preview, (3 * SIZE, 0))
sheet.save(ROOT / 'output' / 'game_review.png')
(ROOT / 'output' / 'game_validation.json').write_text(json.dumps({**info, **report, 'in_game_tested': False}, indent=2) + '\n', encoding='utf-8')
print('FPV_GAME_PUBLISHED', json.dumps(report))
