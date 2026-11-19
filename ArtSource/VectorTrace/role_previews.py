"""Render review previews of a role-material vehicle .blend for each palette preset (or the ones given).

  blender -b <vehicle>/<blend> --python-exit-code 1 --python ArtSource/VectorTrace/role_previews.py -- <vehicle dir> [preset ...]
Writes <blend dir>/preview_<preset>_<camera>.png (1024) and sheet_<preset>.png (2x2 on grey: job view, top, iso front,
iso rear). The .blend is not saved.
"""
from pathlib import Path
import bpy,sys
import numpy as np
VT=Path(__file__).resolve().parent
sys.path.insert(0,str(VT));import role_palette
sys.path.insert(0,str(VT.parent/'PropAssets'));import modeling as m
a=sys.argv[sys.argv.index('--')+1:];vehicle=Path(a[0]);cfg,pal=role_palette.load(vehicle);PX=cfg['prefix'];OUT=(vehicle/cfg['blend']).parent
presets=a[1:] or list(pal['presets'])
cams=sorted([o for o in bpy.data.objects if o.type=='CAMERA' and o.get('preview')],key=lambda o:o['preview'])  # job view, top, iso front, iso rear
for preset in presets:
    role_palette.set_palette(pal,preset,PX);bpy.context.view_layer.update();tiles=[]
    for cam in cams:
        path=OUT/f'preview_{preset}_{cam.name[len(PX)+1:]}.png';m.render(path,cam,1024)
        img=bpy.data.images.load(str(path));px=np.empty(1024*1024*4,np.float32);img.pixels.foreach_get(px);bpy.data.images.remove(img)
        tiles.append(px.reshape(1024,1024,4))
    bg=np.array([.78,.78,.78]);sheet=np.zeros((2048,2048,4),np.float32);sheet[...,3]=1
    for i,t in enumerate(tiles[:4]):
        r,c=divmod(i,2);al=t[...,3:4];sheet[(1-r)*1024:(2-r)*1024,c*1024:(c+1)*1024,:3]=t[...,:3]*al+bg*(1-al)  # Blender rows start at the bottom
    out=bpy.data.images.new('sheet',2048,2048,alpha=True);out.pixels.foreach_set(sheet.ravel());out.filepath_raw=str(OUT/f'sheet_{preset}.png');out.file_format='PNG';out.save();bpy.data.images.remove(out)
print('ROLE_PREVIEWS',PX,presets)
