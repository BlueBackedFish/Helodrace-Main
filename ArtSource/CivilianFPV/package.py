"""Produce native-size sprites and review images with shared vehicle art helpers."""
import hashlib
import json
from pathlib import Path
import struct
import sys

from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT.parent / 'VehiclePipeline'))
from images import resize_linear, check_margin, font
from outline_review import black_outline

OUT = ROOT / 'output'
report = json.loads((OUT / 'report.json').read_text(encoding='utf-8'))
bounds = {}
for path in sorted((OUT / 'master').glob('*.png')):
    before = hashlib.sha256(path.read_bytes()).hexdigest()
    source = Image.open(path).convert('RGBA')
    # One hull layer: no turret or separately composited weapons on this civilian drone.
    outlined = black_outline(source, 8)
    for size in (256, 512):
        directory = OUT / str(size)
        directory.mkdir(exist_ok=True)
        image = resize_linear(source, size)
        bounds[f'{size}/{path.stem}'] = check_margin(image, path.stem)
        image.save(directory / path.name)
        directory = OUT / 'OutlinedReview' / str(size)
        directory.mkdir(parents=True, exist_ok=True)
        review = resize_linear(outlined, size)
        check_margin(review, path.stem)
        review.save(directory / path.name)
    assert before == hashlib.sha256(path.read_bytes()).hexdigest()

board = Image.new('RGB', (1100, 1070), (49, 54, 60))
draw = ImageDraw.Draw(board)
draw.text((28, 18), 'CIVILIAN FPV  /  1 x 1 CELL', font=font(25), fill=(232, 237, 239))
draw.text((28, 56), 'Original quadcopter | 4 independent rotor pivots | fixed emission', font=font(16), fill=(167, 186, 190))
for name, x, y in [('iso_front', 20, 98), ('top', 568, 98)]:
    source = Image.open(OUT / 'OutlinedReview' / '512' / (name + '.png'))
    board.paste(source, (x, y), source)
    draw.text((x + 12, y + 490), name.replace('_', ' ').upper() + ' / 512 px', font=font(16), fill=(221, 227, 230))
for i, name in enumerate(['south', 'east', 'north', 'west']):
    source = Image.open(OUT / 'OutlinedReview' / '256' / (name + '.png'))
    x, y = 15 + i * 272, 650
    board.paste(source, (x, y), source)
    draw.text((x + 12, y + 244), name.upper() + ' / 256 px', font=font(15), fill=(221, 227, 230))
draw.text((28, 963), 'Rotor swept footprint: 1.000 x 1.000 | +Z up / -Y forward', font=font(18), fill=(221, 227, 230))
draw.text((28, 998), 'Preview outlines only. Game definition / in-game verification pending.', font=font(16), fill=(167, 186, 190))
board.save(OUT / 'review_sheet.png')
backgrounds = Image.new('RGB', (768, 286))
draw = ImageDraw.Draw(backgrounds)
sprite = Image.open(OUT / 'OutlinedReview' / '256' / 'iso_front.png')
for i, color in enumerate([(245, 245, 245), (122, 122, 122), (28, 31, 35)]):
    backgrounds.paste(color, (i * 256, 0, (i + 1) * 256, 286))
    backgrounds.paste(sprite, (i * 256, 0), sprite)
    draw.text((i * 256 + 15, 261), ['LIGHT', 'MID GRAY', 'DARK'][i], font=font(14),
              fill=(25, 30, 35) if i < 2 else (230, 230, 230))
backgrounds.save(OUT / 'alpha_backgrounds.png')

# Check the exchange model contains real meshes, preserved animation and unlit materials.
glb = (OUT / 'civilian_fpv.glb').read_bytes()
magic, version, length = struct.unpack_from('<4sII', glb)
assert magic == b'glTF' and version == 2 and length == len(glb)
json_length, chunk_type = struct.unpack_from('<II', glb, 12)
assert chunk_type == 0x4e4f534a
gltf = json.loads(glb[20:20 + json_length])
assert len(gltf['meshes']) == report['mesh_objects']
assert gltf.get('animations')
assert all('KHR_materials_unlit' in m.get('extensions', {}) for m in gltf['materials'])
report['postprocess'] = {'native_sprite_bounds': bounds, 'master_pixels_unchanged': True,
                         'review_outline_width_256': 2, 'linear_premultiplied_resize': True,
                         'glb_meshes': len(gltf['meshes']), 'glb_animation': True,
                         'glb_all_materials_unlit': True}
(OUT / 'report.json').write_text(json.dumps(report, indent=2) + '\n', encoding='utf-8')
print('CIVILIAN_FPV_PACKAGE_VALIDATED', len(bounds), 'sprites')
