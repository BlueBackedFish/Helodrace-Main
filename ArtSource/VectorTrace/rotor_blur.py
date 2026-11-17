"""Spinning-rotor frames from the painted rotor (motion blur like the hand-made HD_MH60M 1-4Fly frames).

  python ArtSource/VectorTrace/rotor_blur.py <job.json> <spin_dir> <out_dir> [--fit]

<spin_dir> holds paint_model.py `spin` renders (one PNG per degree over one blade period). A frame for lead
angle a: older poses a - dir*j (j = 1..trail_deg) laid oldest first with opacity trail_opacity*(1-j/trail)^gamma,
the pose at a on top with lead_opacity, and a ghost exposure (same streak at a + ghost_offset_deg) under it with
ghost_opacity. --fit searches direction, lead angles, trail, gamma and opacities against the hand frames
(job `blur_reference`: PSD path + layer names) and stores them in the job's `blur`.
Writes frame_1..N.png (canvas size RGBA), blur.json and compare.png.
"""
from pathlib import Path
import json,sys,itertools
import numpy as np
from PIL import Image
sys.path.insert(0,str(Path(__file__).resolve().parent))

def load_spin(d,scale=1):
    meta=json.loads((d/'spin.json').read_text());fr={}
    for f in sorted(d.glob('[0-9][0-9][0-9].png')):
        im=Image.open(f).convert('RGBA')
        if scale!=1:im=im.resize((im.width//scale,im.height//scale),Image.LANCZOS)
        a=np.asarray(im).astype(np.float32)/255;fr[int(f.stem)]=np.dstack([a[...,:3]*a[...,3:],a[...,3:]])
    return meta,fr

def compose(fr,period,lead,p):
    keys=sorted(fr);step=keys[1]-keys[0]
    def pose(a):return fr[int(round(a/step))*step%period]
    def streak(a):
        acc=np.zeros_like(next(iter(fr.values())))
        for j in range(int(p['trail_deg']),0,-step):
            s=pose(a-p['dir']*j)*(p['trail_opacity']*(1-j/p['trail_deg'])**p['gamma']);acc=s+acc*(1-s[...,3:])
        s=pose(a)*p['lead_opacity'];return s+acc*(1-s[...,3:])
    g=streak(lead+p['dir']*p['ghost_offset_deg'])*p['ghost_opacity'];m=streak(lead)
    return m+g*(1-m[...,3:])

def to_image(pm):
    a=np.clip(pm[...,3:],0,1);rgb=np.where(a>1e-6,pm[...,:3]/np.maximum(a,1e-6),0)
    return Image.fromarray(np.round(np.dstack([np.clip(rgb,0,1),a])*255).astype(np.uint8),'RGBA')

def error(pm,ref):
    """mean |alpha| + alpha-weighted mean |rgb| (0..1) between a composite and a reference (premultiplied)."""
    da=np.abs(pm[...,3]-ref[...,3]).mean();w=np.maximum(pm[...,3],ref[...,3])
    a1=np.maximum(pm[...,3:],1e-6);a2=np.maximum(ref[...,3:],1e-6)
    dc=(np.abs(pm[...,:3]/a1-ref[...,:3]/a2).mean(-1)*w).sum()/max(w.sum(),1e-6);return float(da+dc)

if __name__=='__main__':
    jp=Path(sys.argv[1]);job=json.loads(jp.read_text(encoding='utf-8'));sd=Path(sys.argv[2]);O=Path(sys.argv[3]);O.mkdir(parents=True,exist_ok=True)
    meta,full=load_spin(sd);period=meta['range_deg']
    B={'dir':1,'trail_deg':40,'gamma':1.0,'trail_opacity':0.8,'lead_opacity':1.0,'ghost_offset_deg':45,'ghost_opacity':0.5,'leads':[0,22,45,67],**job.get('blur',{})}
    refs=[]
    if 'blur_reference' in job:
        import psd_layers as pl
        R=job['blur_reference'];L={x['name']:x for x in pl.layers(R['psd'])}
        for n in R['layers']:
            a=L[n]['rgba'].astype(np.float32)/255;refs.append(np.dstack([a[...,:3]*a[...,3:],a[...,3:]]))
    if '--fit' in sys.argv and refs:
        _,small=load_spin(sd,4);rs=[np.asarray(Image.fromarray(np.round(r*255).astype(np.uint8)).resize((r.shape[1]//4,r.shape[0]//4),Image.LANCZOS)).astype(np.float32)/255 for r in refs]
        def fit_leads(p):
            leads=[];tot=0
            for r in rs:
                best=min(((error(compose(small,period,a,p),r),a) for a in range(0,period,3)));
                best=min([best]+[(error(compose(small,period,a,p),r),a) for a in range(best[1]-2,best[1]+3)]);leads.append(best[1]%period);tot+=best[0]
            return tot/len(rs),leads
        rows=[]
        for d_ in (1,-1):
            p={**B,'dir':d_};e,leads=fit_leads(p);rows.append((e,d_));print('dir',d_,'err',round(e,4),'leads',leads,flush=True)
        B['dir']=min(rows)[1]
        grid=dict(trail_deg=[25,40,55],gamma=[0.6,1.0,1.8],trail_opacity=[0.6,0.9],ghost_opacity=[0.35,0.55,0.75])
        best=None
        for vals in itertools.product(*grid.values()):
            p={**B,**dict(zip(grid,vals))};e,leads=fit_leads(p)
            if best is None or e<best[0]:best=(e,p,leads);print('better',round(e,4),dict(zip(grid,vals)),leads,flush=True)
        B={**best[1],'leads':best[2]};job['blur']=B;job['blur_fit']=dict(error=best[0],method='1/4 scale, leads per frame, grid over trail/gamma/opacities')
        jp.write_text(json.dumps(job,indent=1,ensure_ascii=False),encoding='utf-8')
    frames=[compose(full,period,a,B) for a in B['leads']];scores=[]
    for k,f in enumerate(frames):
        to_image(f).save(O/f'frame_{k+1}.png')
        if refs:scores.append(error(f,refs[k]))
    (O/'blur.json').write_text(json.dumps(dict(params=B,errors=scores),indent=1))
    if refs:
        W=Image.new('RGBA',(4*420,2*380+20),(120,140,110,255))
        for k in range(4):
            for r_,src in enumerate((refs[k],frames[k])):
                im=to_image(src).crop((180,90,1020,800)).resize((400,338));W.alpha_composite(im,(k*420+10,r_*380+20))
        W.save(O/'compare.png')
    print('BLUR_DONE',B,'errors',[round(s,4) for s in scores])
