"""Render review previews of output/mq1.blend for each palette preset (or the ones given).

  blender -b ArtSource/MQ1Predator/output/mq1.blend --python-exit-code 1 --python ArtSource/MQ1Predator/render_previews.py -- [preset ...]
Writes output/preview_<preset>_<camera>.png (1024) and output/sheet_<preset>.png (2x2 on grey). The .blend is not saved.
"""
from pathlib import Path
import bpy,sys
import numpy as np
ROOT=Path(__file__).resolve().parent;OUT=ROOT/'output'
sys.path.insert(0,str(ROOT));from apply_palette import set_palette,PALETTES
sys.path.insert(0,str(ROOT.parent/'PropAssets'));import modeling as m
args=sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else []
presets=args or list(PALETTES['presets'])
cams=[o for o in bpy.data.objects if o.type=='CAMERA' and o.name.startswith('MQ1 ')]
order=['east54','top','iso_front','iso_rear'];cams.sort(key=lambda c:order.index(c.name[4:]))
for preset in presets:
    set_palette(preset);bpy.context.view_layer.update();tiles=[]
    for cam in cams:
        path=OUT/f'preview_{preset}_{cam.name[4:]}.png';m.render(path,cam,1024)
        img=bpy.data.images.load(str(path));px=np.empty(1024*1024*4,np.float32);img.pixels.foreach_get(px);bpy.data.images.remove(img)
        tiles.append(px.reshape(1024,1024,4))
    bg=np.array([.78,.78,.78]);sheet=np.zeros((2048,2048,4),np.float32);sheet[...,3]=1
    for i,t in enumerate(tiles):
        r,c=divmod(i,2);a=t[...,3:4];blk=t[...,:3]*a+bg*(1-a)
        sheet[(1-r)*1024:(2-r)*1024,c*1024:(c+1)*1024,:3]=blk  # Blender pixel rows start at the bottom
    out=bpy.data.images.new('sheet',2048,2048,alpha=True);out.pixels.foreach_set(sheet.ravel());out.filepath_raw=str(OUT/f'sheet_{preset}.png');out.file_format='PNG';out.save();bpy.data.images.remove(out)
print('MQ1_PREVIEWS',presets)
