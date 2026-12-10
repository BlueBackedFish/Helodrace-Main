"""Compose a missile projectile sprite like the existing CAS missiles (HD_Maverick_proj.png and family).

  python ArtSource/MissileSprite/sprite.py <missile dir>
For each palette: <dir>/output/render_<palette>.png (build.py, exact-colour top-down render at sprite.supersample x
the 512 canvas, nose up, nose at y 16, tail at y 286) + 3 px black outline (grown at the supersampled size) -> box-
averaged down to the canvas (anti-aliased edges, user request 2026-11-19), drawn over the shared exhaust flame stamp
taken from the Maverick sprite (its flame-coloured pixels from y 286 down) like the references.
Writes output/HD_<prefix>_proj_<palette>.png (motor burning), output/HD_<prefix>_proj_<palette>_off.png (motor off, same
missile without the flame, user request 2026-11-19; not written when sprite.flame is false: submunitions) and output/review_sprite.png (references beside the new sprites, 2x).
"""
from pathlib import Path
import json,sys
import numpy as np
from PIL import Image
from scipy.ndimage import distance_transform_edt
REPO=Path(__file__).resolve().parents[2];D=Path(sys.argv[1]).resolve();OUT=D/'output'
style=json.loads((D/'style.json').read_text(encoding='utf-8'));sp=style['sprite'];N=sp['canvas'];PX=style['prefix']
FLAME=sp.get('flame',True)  # false: no motor (submunitions), only HD_<prefix>_proj_<palette>.png without flame
if FLAME:
    ref=np.array(Image.open(REPO/sp['flame_source']).convert('RGBA'))
    # flame = every visible pixel below the nozzle inside the flame columns, except the Maverick's own black outline/fins
    x0,x1=sp['flame_x'];flame=(ref[...,3]>0)&(ref[...,:3].max(-1)>=96);flame[:sp['nozzle_px']]=False;flame[:,:x0]=False;flame[:,x1+1:]=False
else:ref=np.zeros((N,N,4),np.uint8);flame=np.zeros((N,N),bool)
outs=[]
for name in style['palettes']:
    ss=sp.get('supersample',1);r=np.array(Image.open(OUT/f'render_{name}.png').convert('RGBA'));assert r.shape[0]==N*ss,r.shape;body=r[...,3]>=128
    grown=distance_transform_edt(~body)<=sp['outline_px']*ss+0.5*ss  # round outline grown at the supersampled size
    A=grown.astype(np.float32);C=np.zeros((N*ss,N*ss,3),np.float32);C[body]=r[body,:3]  # black outline, body colours
    Alo=A.reshape(N,ss,N,ss).mean((1,3));Clo=(C*A[...,None]).reshape(N,ss,N,ss,3).mean((1,3))/np.maximum(Alo,1e-6)[...,None]
    F=np.zeros((N,N,4),np.float32);F[flame]=ref[flame]/255.0  # missile over the flame stamp
    a=Alo+F[...,3]*(1-Alo);rgb=(Clo/255*Alo[...,None]+F[...,:3]*F[...,3:4]*(1-Alo[...,None]))/np.maximum(a,1e-6)[...,None]
    img=np.dstack([np.clip(rgb*255+0.5,0,255),np.clip(a*255+0.5,0,255)]).astype(np.uint8);img[a<=0]=0;body=Alo>=0.5
    Image.fromarray(img).save(OUT/f'HD_{PX}_proj_{name}.png');outs.append(img)
    off=np.dstack([np.clip(Clo+0.5,0,255),np.clip(Alo*255+0.5,0,255)]).astype(np.uint8);off[Alo<=0]=0  # motor off: same missile, no flame
    if FLAME:Image.fromarray(off).save(OUT/f'HD_{PX}_proj_{name}_off.png')
    ys,xs=np.nonzero(body);print('SPRITE',name,'body y',ys.min(),ys.max(),'x',xs.min(),xs.max())
refs=[np.array(Image.open(REPO/f'Textures/Effects/CAS/Bombs/{n}.png').convert('RGBA')) for n in ('HD_Maverick_proj','HD_AGR20A_proj','HD_Hydra70_proj')]
tiles=[]
for t in refs+outs:
    if t.shape[0]!=N:t=np.array(Image.fromarray(t).resize((N,N),Image.NEAREST))  # references are 512
    c=Image.fromarray(t).crop((N//2-60,0,N//2+60,N));bg=Image.new('RGBA',c.size,(200,200,200,255));bg.alpha_composite(c);tiles.append(bg.convert('RGB').resize((240,2*N),Image.NEAREST))
W=Image.new('RGB',(len(tiles)*250,2*N+10),(90,90,90))
for i,t in enumerate(tiles):W.paste(t,(i*250+5,5))
W.save(OUT/'review_sprite.png');print('REVIEW',OUT/'review_sprite.png')
