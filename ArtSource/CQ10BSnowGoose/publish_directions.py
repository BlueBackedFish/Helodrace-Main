"""Outline the three-direction renders, build the spinning-rotor frames and install the CQ-10B game textures.

  python ArtSource/CQ10BSnowGoose/publish_directions.py

Inputs: output/directions_raw/ (render_directions.py) and output/game_raw/HD_CQ10B*.png (straight-down renders by
VectorTrace/top_sprite_render.py with game_sprites.json, used only for the ground shadows).
Writes to Textures/Weapons/ModernWar/Drones/CQ10B/, per direction <dir> in east / north / south:
  HD_CQ10B_<dir>          airframe without the rotor, 12 px black outline (Graphic_Multi set for the parked aircraft)
  HD_CQ10B_Rotor_<dir>    rotor standing still (pose 0), outlined
  HD_CQ10B_RotorFly<n>_<dir>  n = 1..4 spinning frames, 30 deg apart over the 120 deg blade period: older poses fade
                          out behind the outlined current pose (the MH-60M fly-frame method, VectorTrace/rotor_blur.py
                          parameters fitted to the hand-made HD_MH60M frames: 25 deg trail, gamma 1.8, opacity 0.6)
and HD_CQ10B_Shadow / HD_CQ10B_RotorShadow (black straight-down silhouettes, turned with the heading in game) and
HD_CQ10B_Icon (east view, cropped).
"""
from pathlib import Path
import json

import numpy as np
from PIL import Image

HERE = Path(__file__).resolve().parent
REPO = HERE.parents[1]
RAW = HERE / 'output' / 'directions_raw'
TOP = HERE / 'output' / 'game_raw'
TEX = REPO / 'Textures/Weapons/ModernWar/Drones/CQ10B'
RADIUS = 12
FRAMES = 4
TRAIL_DEG = 25
GAMMA = 1.8
TRAIL_OPACITY = 0.6

info = json.loads((RAW / 'render_info.json').read_text(encoding='utf-8'))
step, period = info['spin_step_deg'], info['period_deg']
TEX.mkdir(parents=True, exist_ok=True)


def load(path):
    return np.asarray(Image.open(path).convert('RGBA'), dtype=np.float32) / 255


def save(pixels, name):
    Image.fromarray(np.clip(np.rint(pixels * 255), 0, 255).astype(np.uint8), 'RGBA').save(TEX / f'{name}.png')


def outline(pixels):
    """12 px black outline beneath the render (alpha dilation with a disc), as VectorTrace/top_sprite_publish.py."""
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
    """Straight-alpha 'over'."""
    a = top[:, :, 3:4] + bottom[:, :, 3:4] * (1 - top[:, :, 3:4])
    rgb = np.divide(top[:, :, :3] * top[:, :, 3:4] + bottom[:, :, :3] * bottom[:, :, 3:4] * (1 - top[:, :, 3:4]), a,
                    out=np.zeros_like(top[:, :, :3]), where=a > 0)
    return np.concatenate([rgb, a], axis=2)


def margin(pixels):
    y, x = np.nonzero(pixels[:, :, 3] > .5)
    size = pixels.shape[0]
    return int(min(x.min(), y.min(), size - 1 - x.max(), size - 1 - y.max()))


report = {'outline_pixels': RADIUS, **info, 'frames': FRAMES, 'trail_deg': TRAIL_DEG, 'gamma': GAMMA,
          'trail_opacity': TRAIL_OPACITY, 'textures': {}}
for direction in info['directions']:
    d = RAW / direction
    body = outline(load(d / 'body.png'))
    save(body, f'HD_CQ10B_{direction}')
    report['textures'][f'HD_CQ10B_{direction}'] = margin(body)
    poses = {deg: load(d / 'spin' / f'{deg:03d}.png') for deg in range(0, period, step)}
    still = outline(poses[0])
    save(still, f'HD_CQ10B_Rotor_{direction}')
    report['textures'][f'HD_CQ10B_Rotor_{direction}'] = margin(still)
    for n in range(FRAMES):
        lead = n * period // FRAMES
        frame = np.zeros_like(still)
        # Oldest first: the blades rotate counter-clockwise seen from above (positive angle), so older poses are behind.
        for j in range(TRAIL_DEG // step, 0, -1):
            pose = poses[(lead - j * step) % period].copy()
            pose[:, :, 3] *= TRAIL_OPACITY * (1 - j * step / TRAIL_DEG) ** GAMMA
            frame = over(pose, frame)
        frame = over(outline(poses[lead]), frame)
        save(frame, f'HD_CQ10B_RotorFly{n + 1}_{direction}')

for source, name in (('HD_CQ10B.png', 'HD_CQ10B_Shadow'), ('HD_CQ10B_Rotor.png', 'HD_CQ10B_RotorShadow')):
    top = load(TOP / source)
    shadow = np.zeros_like(top)
    shadow[:, :, 3] = top[:, :, 3]
    save(shadow, name)

east = Image.open(TEX / 'HD_CQ10B_east.png').convert('RGBA')
east.alpha_composite(Image.open(TEX / 'HD_CQ10B_Rotor_east.png').convert('RGBA'))
box = east.getbbox()
side = max(box[2] - box[0], box[3] - box[1]) // 2 + 8
cx, cy = (box[0] + box[2]) // 2, (box[1] + box[3]) // 2
east.crop((cx - side, cy - side, cx + side, cy + side)).resize((256, 256), Image.LANCZOS).save(TEX / 'HD_CQ10B_Icon.png')

names = [f'HD_CQ10B_{d}' for d in info['directions']]
cell = 512
sheet = Image.new('RGBA', (cell * 3, cell * 2), (128, 132, 128, 255))
for i, direction in enumerate(info['directions']):
    for row, rotor in enumerate((f'HD_CQ10B_Rotor_{direction}', f'HD_CQ10B_RotorFly1_{direction}')):
        im = Image.open(TEX / f'HD_CQ10B_{direction}.png').convert('RGBA')
        im.alpha_composite(Image.open(TEX / f'{rotor}.png').convert('RGBA'))
        sheet.alpha_composite(im.resize((cell, cell), Image.LANCZOS), (i * cell, row * cell))
sheet.save(HERE / 'output' / 'directions_review.png')
(HERE / 'output' / 'directions_validation.json').write_text(json.dumps({**report, 'in_game_tested': False}, indent=2) + '\n', encoding='utf-8')
print('DIRECTIONS_PUBLISHED', report['textures'])
