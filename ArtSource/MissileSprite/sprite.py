"""Compose a missile projectile sprite like the existing CAS missiles (HD_Maverick_proj.png and family).

  python ArtSource/MissileSprite/sprite.py <missile dir>
For each palette: <dir>/output/render_<palette>.png (build.py, exact-colour top-down render, nose up, nose at y 16,
tail at y 286 on the 512 canvas) + 3 px black outline + the shared exhaust flame stamp taken from the Maverick sprite
(its flame-coloured pixels from y 286 down), drawn under the missile like the references.
Writes output/HD_<prefix>_proj_<palette>.png and output/review_sprite.png (references beside the new sprites, 2x).
"""
from pathlib import Path
import json,sys
import numpy as np
from PIL import Image
REPO=Path(__file__).resolve().parents[2];D=Path(sys.argv[1]).resolve();OUT=D/'output'
style=json.loads((D/'style.json').read_text(encoding='utf-8'));sp=style['sprite'];N=sp['canvas'];PX=style['prefix']
ref=np.array(Image.open(REPO/sp['flame_source']).convert('RGBA'))
# flame = every visible pixel below the nozzle inside the flame columns, except the Maverick's own black outline/fins
x0,x1=sp['flame_x'];flame=(ref[...,3]>0)&(ref[...,:3].max(-1)>=96);flame[:sp['nozzle_px']]=False;flame[:,:x0]=False;flame[:,x1+1:]=False
outs=[]
for name in style['palettes']:
    r=np.array(Image.open(OUT/f'render_{name}.png').convert('RGBA'));body=r[...,3]>=128
    R_=sp['outline_px'];grown=body.copy()  # round outline: dilate by a disc of radius outline_px
    for dy in range(-R_,R_+1):
        for dx in range(-R_,R_+1):
            if dx*dx+dy*dy<=R_*R_+R_:grown|=np.roll(np.roll(body,dy,0),dx,1)
    img=np.zeros((N,N,4),np.uint8);img[flame]=ref[flame]
    img[grown]=(0,0,0,255);img[body,:3]=r[body,:3];img[body,3]=255
    Image.fromarray(img).save(OUT/f'HD_{PX}_proj_{name}.png');outs.append(img)
    ys,xs=np.nonzero(body);print('SPRITE',name,'body y',ys.min(),ys.max(),'x',xs.min(),xs.max())
refs=[np.array(Image.open(REPO/f'Textures/Effects/CAS/Bombs/{n}.png').convert('RGBA')) for n in ('HD_Maverick_proj','HD_AGR20A_proj','HD_Hydra70_proj')]
tiles=[]
for t in refs+outs:
    c=Image.fromarray(t).crop((N//2-60,0,N//2+60,N));bg=Image.new('RGBA',c.size,(200,200,200,255));bg.alpha_composite(c);tiles.append(bg.convert('RGB').resize((240,2*N),Image.NEAREST))
W=Image.new('RGB',(len(tiles)*250,2*N+10),(90,90,90))
for i,t in enumerate(tiles):W.paste(t,(i*250+5,5))
W.save(OUT/'review_sprite.png');print('REVIEW',OUT/'review_sprite.png')
