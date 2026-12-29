"""Reshape the canonical MH-60M so its 64-degree east view follows the existing HD_MH60M_Base silhouette.

User decision (2026-11-17): simplify and change the model itself to the existing sprite's shape, camera 64 deg.
The existing sprite shows much more side wall than a true 64-degree view, so the fit keeps the width
(x scale `sx`, default 1) and stretches the height. Fields along the fuselage station y:
  1. fore-aft remap, piecewise linear through tail stabilator -> rotor hub -> nose tip landmarks;
  2. per station, a height scale sz(y) about the section's mid height zc(y) and a vertical shift dz(y),
     solved so the section's projected top/bottom edges land on the existing sprite edges.
The model stays mirror-symmetric. The main rotor stays fixed (fit targets are measured from its hub, which sits on the existing
rotor centre); the tail rotor moves rigidly with its pivot. Rotor sizes are unchanged. Small rigid assemblies (wheels, stub wings with pylons, refuelling probe) move
rigidly with their attachment point (style.shape_fit.rigid[].anchor) instead of being stretched.
Run directly to (re)compute analysis/shape_fit.json and analysis/shape_fit_profile.png.
"""
from pathlib import Path
import json,sys
import numpy as np
ROOT=Path(__file__).resolve().parent;REPO=ROOT.parents[1]
FIT=ROOT/'analysis/shape_fit.json'

def camera():
    view=json.loads((ROOT/'style.json').read_text())['view'];e=np.radians(view['elevation_deg'])
    return view,e,np.array([0,1.0,0]),np.array([-np.sin(e),0,np.cos(e)])

def _remap_y(y,fit):
    sy,ty=fit['landmarks']['source_y'],fit['landmarks']['target_y'];out=np.interp(y,sy,ty)
    lo=y<sy[0];hi=y>sy[-1]
    out[lo]=ty[0]+(y[lo]-sy[0])*(ty[1]-ty[0])/(sy[1]-sy[0]);out[hi]=ty[-1]+(y[hi]-sy[-1])*(ty[-1]-ty[-2])/(sy[-1]-sy[-2])
    return out

def warp(P,part='fuselage',fit=None,pivot=None):
    """Warp canonical points (N,3). Rotor parts move rigidly with their (unwarped) hub/pivot point."""
    fit=fit or json.loads(FIT.read_text());P=np.asarray(P,dtype=float)
    if part=='main_rotor':return P.copy()  # targets are measured from the fixed hub, so the rotor stays put
    if part=='tail_rotor':
        pivot=np.asarray(pivot,dtype=float);return P+(warp(pivot[None],'fuselage',fit)[0]-pivot)
    st=np.array(fit['stations']);f=lambda k:np.interp(P[:,1],st,fit[k])
    zc=f('zc');return np.stack([P[:,0]*f('sx'),_remap_y(P[:,1],fit),zc+(P[:,2]-zc)*f('sz')+f('dz')],-1)

def warp_model(V,faces,face_part,pivots,rigid_groups=(),fit=None):
    """Warp every vertex with the field of the part that owns it; rigid groups move with their centroid."""
    fit=fit or json.loads(FIT.read_text());W=np.array(V,dtype=float);owner={}
    for f,p in zip(faces,face_part):
        for vi in f['vertices']:
            assert owner.setdefault(vi,p)==p,'vertex shared between parts'
    for p in set(owner.values()):
        ids=np.array([vi for vi,q in owner.items() if q==p]);W[ids]=warp(W[ids],p,fit,pivots.get(p))
    for g in rigid_groups:
        ids=np.asarray(g['vertices']);P=np.asarray(V,dtype=float)[ids];c=anchor_point(P,g.get('anchor','centroid'))
        W[ids]=P+(warp(c[None],'fuselage',fit)[0]-c)
    return W

def anchor_point(P,mode):
    """Where a rigid assembly attaches to the stretched body: it moves with the field at this point."""
    if mode=='top':return np.array([*P[:,:2].mean(0),P[:,2].max()])
    if mode=='inner':return P[np.abs(P[:,0])<=np.abs(P[:,0]).min()+0.05].mean(0)
    if mode=='rear':return P[P[:,1]<=P[:,1].min()+0.1].mean(0)
    return P.mean(0)

def rigid_groups(style,rows,faces,V):
    """Vertex-id groups for the rigid assemblies named in style.shape_fit.rigid (component ids or boxes)."""
    groups=[]
    for rule in style['shape_fit']['rigid']:
        comps=list(rule.get('components',[]))
        if 'box' in rule:
            lo,hi=np.array(rule['box'][0]),np.array(rule['box'][1])
            comps+=[i for i,r in enumerate(rows) if (np.array(r['clo'])>=lo).all() and (np.array(r['chi'])<=hi).all()
                and abs(r['clo'][0]+r['chi'][0])/2>=rule.get('min_abs_centroid_x',0)]
        groups.append(dict(label=rule['label'],anchor=rule.get('anchor','centroid'),components=sorted(set(comps)),vertices=sorted({vi for i in set(comps) for fi in rows[i]['face_ids'] for vi in faces[fi]['vertices']})))
    return groups

if __name__=='__main__':
    from PIL import Image,ImageDraw
    from scipy import ndimage
    sys.path.insert(0,str(ROOT.parent/'VehiclePipeline'));from pipeline import read_obj
    sys.path.insert(0,str(ROOT));from canonical import to_canonical
    source=json.loads((ROOT/'source.json').read_text());style=json.loads((ROOT/'style.json').read_text());cfg=style['shape_fit']
    view,e,right,up=camera();ppm=view['pixels_per_meter'];hx,hy=view['hub_pixel'];hub=np.array([0,0,style['parts']['main_rotor']['hub_z']])
    model=read_obj(REPO/source['derived_obj']);V=to_canonical(model['vertices'])
    rows=json.loads((ROOT/'analysis/components.json').read_text())
    body=V[sorted({vi for i in cfg['body_components'] for fi in rows[i]['face_ids'] for vi in model['faces'][fi]['vertices']})]
    stab=rows[cfg['stabilator_component']];stab_y=(stab['clo'][1]+stab['chi'][1])/2
    # Existing sprite: inner (non-outline) mask, per-column top/bottom, gear bumps removed by a running median.
    a=np.asarray(Image.open(REPO/source['existing_textures']/'HD_MH60M_Base.png').convert('RGBA'))
    inner=(a[:,:,3]>128)&(a[:,:,:3].max(2)>cfg['outline_max'])
    cols=np.nonzero(inner.any(0))[0];top=np.full(a.shape[1],np.nan);bot=np.full(a.shape[1],np.nan)
    for x in cols:
        c=np.nonzero(inner[:,x])[0];top[x]=c.min();bot[x]=c.max()
    k=cfg['median_px'];valid=~np.isnan(top)
    topm=ndimage.median_filter(np.where(valid,top,np.nanmedian(top)),k);botm=ndimage.median_filter(np.where(valid,bot,np.nanmedian(bot)),k)
    nose_x=float(cols.max());stab_x=float(cfg['existing_stabilator_x'])
    src_y=[stab_y,0.0,float(body[:,1].max())];tgt_y=[(stab_x-hx)/ppm,0.0,(nose_x-hx)/ppm]
    fit=dict(landmarks=dict(source_y=src_y,target_y=tgt_y))
    st=np.arange(body[:,1].min(),body[:,1].max()+1e-9,cfg['station_m']);hub_u=hub@up;sx=cfg['width_scale']
    SZ=[];DZ=[];ZC=[];samples=[]
    for y in st:
        q=body[np.abs(body[:,1]-y)<=cfg['station_m']]
        if len(q)<6:SZ.append(np.nan);DZ.append(np.nan);ZC.append(np.nan);continue
        zc=(q[:,2].max()+q[:,2].min())/2;ZC.append(zc)
        x=int(round(hx+np.interp(y,src_y,tgt_y)*ppm))
        if not(0<=x<a.shape[1]) or not valid[x] or y<stab_y+cfg['stabilator_hold_m'] or y>src_y[-1]-cfg['nose_hold_m']:
            SZ.append(np.nan);DZ.append(np.nan);continue
        Te=hub_u+(hy-topm[x])/ppm;Be=hub_u+(hy-botm[x])/ppm
        # projected extremes of the section after (sx, sz) scaling about (0, zc): search sz numerically
        xs,zs=q[:,0]*sx,q[:,2]-zc
        def extent(sz):u=-xs*np.sin(e)+(zc+zs*sz)*np.cos(e);return u.max(),u.min()
        cand=np.linspace(*cfg['height_scale_limits'],141);err=[abs((lambda t:t[0]-t[1])(extent(s))-(Te-Be)) for s in cand];sz=float(cand[int(np.argmin(err))])
        T,B=extent(sz);dz=((Te+Be)/2-(T+B)/2)/np.cos(e)
        SZ.append(sz);DZ.append(float(dz));samples.append(dict(y=float(y),x=x,existing=[float(Te),float(Be)],sz=sz,dz=float(dz)))
    SZ,DZ,ZC=[np.array(v,float) for v in (SZ,DZ,ZC)]
    for arr in (SZ,DZ,ZC):  # hold the nearest solved value over the stabilator and the nose cap
        idx=np.nonzero(~np.isnan(arr))[0];arr[:]=np.interp(np.arange(len(arr)),idx,arr[idx])
    sig=cfg['smooth_m']/cfg['station_m'];SZ,DZ,ZC=[ndimage.gaussian_filter1d(v,sig,mode='nearest') for v in (SZ,DZ,ZC)]
    fit.update(stations=st.tolist(),sx=[sx]*len(st),sz=SZ.tolist(),dz=DZ.tolist(),zc=ZC.tolist(),samples=samples,
        basis=dict(camera_elevation_deg=view['elevation_deg'],pixels_per_meter=ppm,hub_pixel=[hx,hy],existing='HD_MH60M_Base inner mask',
            body_components=cfg['body_components'],stabilator_y=stab_y,existing_stabilator_x=stab_x,existing_nose_x=nose_x,width_scale=sx))
    FIT.write_text(json.dumps(fit)+'\n',encoding='utf-8')
    # Profile plot: existing sprite with our section edges before (blue) / after (red).
    img=Image.fromarray(a).convert('RGBA');bg=Image.new('RGBA',img.size,(235,235,235,255));bg.alpha_composite(img);d=ImageDraw.Draw(bg)
    for pts,col in ((body,(0,90,255,255)),(warp(body,'fuselage',fit),(230,30,30,255))):
        hub_w=hub_u
        for y in np.arange(pts[:,1].min(),pts[:,1].max(),0.04):
            q=pts[np.abs(pts[:,1]-y)<=0.04]
            if len(q)<3:continue
            u=q@up;x=hx+y*ppm
            for v in (u.max(),u.min()):d.ellipse((x-1.5,hy-(v-hub_w)*ppm-1.5,x+1.5,hy-(v-hub_w)*ppm+1.5),fill=col)
    bg.crop((20,300,860,700)).resize((1680,800)).save(ROOT/'analysis/shape_fit_profile.png')
    print('MH60_SHAPE_FIT',dict(landmarks=fit['landmarks'],sz=[round(float(SZ.min()),3),round(float(SZ.max()),3)],dz=[round(float(DZ.min()),3),round(float(DZ.max()),3)]))
