"""python compare.py     sprite/preview_beside_mh60m.png: this aircraft beside the MH-60M of the game at the same scale, drawn from the finished textures."""
import os
from PIL import Image
HERE = os.path.dirname(os.path.abspath(__file__)); A = os.path.join(HERE, 'sprite'); B = os.path.join(HERE, '..', '..', 'Textures', 'Effects', 'CAS', 'MH60M')
def stack(folder, pre, names):
    f = Image.new('RGBA', (1024, 1024))
    for n in names: f.alpha_composite(Image.open(os.path.join(folder, f'{pre}{n}.png')).convert('RGBA'))
    return f


bg = (138, 143, 128, 255); g = Image.new('RGBA', (2048, 1620), bg)
for row, (y, crop, a, b) in enumerate(((0, (0, 60, 1024, 1060), ['Outline', 'Body'], ['Outline', 'Body']), (1000, (0, 190, 1024, 810), ['EastOutline', 'EastBody', 'EastNearInner', 'EastNearOuter'], ['EastOutline', 'EastBody', 'EastNear']))):
    g.alpha_composite(stack(B, 'HD_MH60M_DAP_', b).crop(crop), (0, y)); im = stack(A, 'HD_AH64E_Hellfire_', a)
    im.alpha_composite(Image.open(os.path.join(A, 'HD_AH64E_Radar.png' if not row else 'HD_AH64E_EastRadar.png')).convert('RGBA')); g.alpha_composite(im.crop(crop), (1024, y))
g.convert('RGB').save(os.path.join(A, 'preview_beside_mh60m.png'))
