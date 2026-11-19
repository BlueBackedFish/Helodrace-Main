"""Compose a missile projectile sprite like the existing CAS missiles (HD_Maverick_proj.png and family).

  python ArtSource/MissileSprite/sprite.py <missile dir>
For each palette: <dir>/output/render_<palette>.png (build.py, exact-colour top-down render at sprite.supersample x
the 512 canvas, nose up, nose at y 16, tail at y 286) + 3 px black outline (grown at the supersampled size) -> box-
averaged down to the canvas (anti-aliased edges, user request 2026-11-19), drawn over the shared exhaust flame stamp
taken from the Maverick sprite (its flame-coloured pixels from y 286 down) like the references, or over the missile's
own plume when sprite.flame_shape is set (nested layers in the stamp's flat colours; the Javelin, 2026-11-19).
Writes output/HD_<prefix>_proj_<palette>.png and output/review_sprite.png (references beside the new sprites, 2x).
"""
from pathlib import Path
import json,sys
import numpy as np
from PIL import Image
from scipy.ndimage import distance_transform_edt
REPO=Path(__file__).resolve().parents[2];D=Path(sys.argv[1]).resolve();OUT=D/'output'
style=json.loads((D/'style.json').read_text(encoding='utf-8'));sp=style['sprite'];N=sp['canvas'];PX=style['prefix']
ref=np.array(Image.open(REPO/sp['flame_source']).convert('RGBA'))
# flame = every visible pixel below the nozzle inside the flame columns, except the Maverick's own black outline/fins
x0,x1=sp['flame_x'];flame=(ref[...,3]>0)&(ref[...,:3].max(-1)>=96);flame[:sp['nozzle_px']]=False;flame[:,:x0]=False;flame[:,x1+1:]=False
FLAME=np.zeros((N,N,4),np.float32);FLAME[flame]=ref[flame]/255.0
fs=sp.get('flame_shape')
if fs:
    # own plume (e.g. the Javelin's single small flight-motor nozzle): nested layers in the stamp's flat colours, each a
    # profile along the exhaust: nozzle width -> widest at `peak` of the length -> pointed tip; drawn at 8x, averaged down
    k=8;H=W_=N*k;yy,xx=np.mgrid[0:H,0:W_];cx=(N/2)*k;y0=fs.get('top_px',sp['nozzle_px'])*k;FLAME=np.zeros((N,N,4),np.float32)
    for lay in fs['layers']:  # outer first
        L=fs['length_px']*lay['length']*k;w0=fs['nozzle_width_px']*lay['width']*k;wm=fs['max_width_px']*lay['width']*k;pk=fs['peak']
        t=(yy-y0)/L;half=np.where(t<pk,(w0+(wm-w0)*np.sin(np.pi/2*np.clip(t/pk,0,1)))/2,wm/2*np.clip(1-(t-pk)/(1-pk),0,1)**fs['taper'])
        m=((t>=0)&(t<=1)&(np.abs(xx+0.5-cx)<=half)).astype(np.float32).reshape(N,k,N,k).mean((1,3))
        col=np.array([int(lay['colour'][i:i+2],16) for i in (1,3,5)],np.float32)/255
        FLAME[...,:3]=col*m[...,None]+FLAME[...,:3]*(1-m[...,None]);FLAME[...,3]=m+FLAME[...,3]*(1-m)
    FLAME[...,:3]=np.where(FLAME[...,3:4]>0,FLAME[...,:3]/np.maximum(FLAME[...,3:4],1e-6),0)  # premultiplied -> straight
outs=[]
for name in style['palettes']:
    ss=sp.get('supersample',1);r=np.array(Image.open(OUT/f'render_{name}.png').convert('RGBA'));assert r.shape[0]==N*ss,r.shape;body=r[...,3]>=128
    grown=distance_transform_edt(~body)<=sp['outline_px']*ss+0.5*ss  # round outline grown at the supersampled size
    A=grown.astype(np.float32);C=np.zeros((N*ss,N*ss,3),np.float32);C[body]=r[body,:3]  # black outline, body colours
    Alo=A.reshape(N,ss,N,ss).mean((1,3));Clo=(C*A[...,None]).reshape(N,ss,N,ss,3).mean((1,3))/np.maximum(Alo,1e-6)[...,None]
    F=FLAME  # missile over the flame (shared stamp, or the missile's own flame_shape)
    a=Alo+F[...,3]*(1-Alo);rgb=(Clo/255*Alo[...,None]+F[...,:3]*F[...,3:4]*(1-Alo[...,None]))/np.maximum(a,1e-6)[...,None]
    img=np.dstack([np.clip(rgb*255+0.5,0,255),np.clip(a*255+0.5,0,255)]).astype(np.uint8);img[a<=0]=0;body=Alo>=0.5
    Image.fromarray(img).save(OUT/f'HD_{PX}_proj_{name}.png');outs.append(img)
    ys,xs=np.nonzero(body);print('SPRITE',name,'body y',ys.min(),ys.max(),'x',xs.min(),xs.max())
refs=[np.array(Image.open(REPO/f'Textures/Effects/CAS/Bombs/{n}.png').convert('RGBA')) for n in ('HD_Maverick_proj','HD_AGR20A_proj','HD_Hydra70_proj')]
tiles=[]
for t in refs+outs:
    c=Image.fromarray(t).crop((N//2-60,0,N//2+60,N));bg=Image.new('RGBA',c.size,(200,200,200,255));bg.alpha_composite(c);tiles.append(bg.convert('RGB').resize((240,2*N),Image.NEAREST))
W=Image.new('RGB',(len(tiles)*250,2*N+10),(90,90,90))
for i,t in enumerate(tiles):W.paste(t,(i*250+5,5))
W.save(OUT/'review_sprite.png');print('REVIEW',OUT/'review_sprite.png')
