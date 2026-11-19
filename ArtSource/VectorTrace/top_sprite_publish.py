"""Outline top_sprite_render.py layers and install them as game textures.

  python ArtSource/VectorTrace/top_sprite_publish.py <vehicle dir>

12 px black outline beneath the render by alpha dilation with a 12 px disc at final size (the same method as
IndustrialMachines/sprite_common.outline_file), at least 12 px margin, and a black straight-down silhouette
<shadow> texture for the ground shadow. Textures go to game_sprites.json `texture_dir`.
"""
from pathlib import Path
import json, sys

import numpy as np
from PIL import Image

RADIUS = 12
vehicle = Path(sys.argv[1]).resolve()
repo = vehicle.parents[1]
game = json.loads((vehicle / 'game_sprites.json').read_text(encoding='utf-8'))
raw = vehicle / 'output' / 'game_raw'
info = json.loads((raw / 'render_info.json').read_text(encoding='utf-8'))
tex = repo / game['texture_dir']
tex.mkdir(parents=True, exist_ok=True)


def load(name):
    return np.asarray(Image.open(raw / f'{name}.png').convert('RGBA'), dtype=np.float32) / 255


def save(pixels, path):
    Image.fromarray(np.clip(np.rint(pixels * 255), 0, 255).astype(np.uint8), 'RGBA').save(path)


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


def margin(pixels):
    y, x = np.nonzero(pixels[:, :, 3] > .5)
    size = pixels.shape[0]
    return int(min(x.min(), y.min(), size - 1 - x.max(), size - 1 - y.max()))


report = {'outline_pixels': RADIUS, **info, 'textures': {}}
for name in game['variants']:
    pixels = outline(load(name))
    assert margin(pixels) >= RADIUS, (name, margin(pixels))
    save(pixels, tex / f'{name}.png')
    report['textures'][name] = {'margin': margin(pixels), 'size': list(pixels.shape[:2])}

shadow_source = load(game['shadow_from'])
shadow = np.zeros_like(shadow_source)
shadow[:, :, 3] = shadow_source[:, :, 3]
save(shadow, tex / f"{game['shadow']}.png")
report['shadow'] = {'texture': game['shadow'], 'from': game['shadow_from']}

previews = [Image.open(tex / f'{name}.png') for name in game['variants']]
size = previews[0].width
sheet = Image.new('RGBA', (size * len(previews), size), (128, 132, 128, 255))
for i, im in enumerate(previews):
    sheet.alpha_composite(im, (i * size, 0))
sheet.thumbnail((2048, 2048))
sheet.save(vehicle / 'output' / 'game_review.png')
(vehicle / 'output' / 'game_validation.json').write_text(json.dumps({**report, 'in_game_tested': False}, indent=2) + '\n', encoding='utf-8')
print('TOP_SPRITES_PUBLISHED', json.dumps(report['textures']))
