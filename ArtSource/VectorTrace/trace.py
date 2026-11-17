"""Automatic flat-panel vector trace of a model render (the hand-trace rules measured by measure.py).

  python ArtSource/VectorTrace/trace.py <job.json> <pass_dir> <out_dir>

Rules (job.json `trace`, defaults measured on the UH-60M -> HD_MH60M answer key):
  regions   pixels are cut along model creases >= crease_deg and albedo edges > texture_step (sRGB lum),
            then regions smaller than min_area_px (kra px^2) or thinner than min_width_px (2*area/perimeter)
            merge into the neighbour sharing most border
  colour    paint albedo = the model's most common albedo lum. albedo < glass_below -> glass; darker than paint
            by more than paint_tolerance -> grey panel; brighter by more than light_tolerance -> light grey; else tan:
            brightness from height / roof height (roof = height with the most up-facing visible area) via the
            tone_by_roof table, snapped to the hand trace's tan palette; touching tan panels closer than
            min_contrast are stepped apart (smaller panel moves), so every panel edge stays readable
  polygons  region outlines, Douglas-Peucker simplified to simplify_px (kra px), smaller pieces dropped
Writes trace.svg (one flat-filled path per shape, canvas = .kra size), trace.png, labels.npy, shapes.json.
"""
from pathlib import Path
import json,sys,math
import numpy as np
from PIL import Image
from scipy import ndimage
import contourpy
sys.path.insert(0,str(Path(__file__).resolve().parent));import kra_vectors as kv,rules

DEFAULTS=dict(crease_deg=15,texture_step=10,min_area_px=30,min_width_px=0,simplify_px=0.8,min_piece_px=6,merge_same_colour=False)

def tr_lum(h):return 0.2126*int(h[1:3],16)+0.7152*int(h[3:5],16)+0.0722*int(h[5:7],16)

def srgb(c):return np.where(c<=0.0031308,12.92*c,1.055*np.clip(c,0,None)**(1/2.4)-0.055)
def lum(rgb):return 0.2126*rgb[...,0]+0.7152*rgb[...,1]+0.0722*rgb[...,2]

def cut_regions(face_id,normal,alb_l,crease_deg,texture_step):
    model=face_id>=0;c=math.cos(math.radians(crease_deg));barrier=np.zeros(model.shape,bool)
    for a,b in (((slice(0,-1),slice(None)),(slice(1,None),slice(None))),((slice(None),slice(0,-1)),(slice(None),slice(1,None)))):
        cut=model[a]&model[b]&(((face_id[a]!=face_id[b])&((normal[a]*normal[b]).sum(-1)<c))|(np.abs(alb_l[a]-alb_l[b])>texture_step))
        barrier[a]|=cut  # one-pixel barrier on the first side keeps both regions' areas nearly intact
    lab,n=ndimage.label(model&~barrier)
    # barrier pixels join the nearest region
    idx=ndimage.distance_transform_edt(lab==0,return_distances=False,return_indices=True)
    lab=np.where(model,lab[idx[0],idx[1]],0);return lab

def adjacency(lab):
    pairs=[]
    for a,b in (((slice(0,-1),slice(None)),(slice(1,None),slice(None))),((slice(None),slice(0,-1)),(slice(None),slice(1,None)))):
        m=(lab[a]!=lab[b])&(lab[a]>0)&(lab[b]>0);pairs.append(np.stack([lab[a][m],lab[b][m]],1))
    p=np.vstack(pairs);p.sort(1);u,cnt=np.unique(p,axis=0,return_counts=True);return u,cnt

def thickness(lab):
    """2*area/perimeter per label (pixel units): a sliver's width."""
    area=np.bincount(lab.ravel()).astype(float);per=np.zeros_like(area)
    for a,b in (((slice(0,-1),slice(None)),(slice(1,None),slice(None))),((slice(None),slice(0,-1)),(slice(None),slice(1,None)))):
        m=lab[a]!=lab[b];per+=np.bincount(lab[a][m],minlength=len(area))+np.bincount(lab[b][m],minlength=len(area))
    return 2*area/np.maximum(per,1)

def merge_small(lab,min_area,min_width=0):
    while True:
        area=np.bincount(lab.ravel());thin=thickness(lab)<min_width if min_width>0 else np.zeros(len(area),bool)
        small=[i for i in np.nonzero((area>0)&((area<min_area)|thin))[0] if i>0]
        if not small:return lab
        small_set=set(small);u,cnt=adjacency(lab);best={}
        for (a,b),c in zip(u,cnt):
            for s,o in ((a,b),(b,a)):
                if s in small_set and (s not in best or c>best[s][1] or (c==best[s][1] and area[o]>area[best[s][0]])):best[s]=(o,c)
        if not best:return lab
        remap=np.arange(len(area))
        for s in sorted(best,key=lambda s:area[s]):  # smallest first; chains resolve through remap
            t=best[s][0]
            while remap[t]!=t:t=remap[t]
            if t!=s:remap[s]=t
        for i in range(len(remap)):
            t=i
            while remap[t]!=t:t=remap[t]
            remap[i]=t
        new=remap[lab]
        if (new==lab).all():return lab
        lab=new

def dp(points,tol):
    """Douglas-Peucker on a closed ring."""
    pts=np.asarray(points)
    if len(pts)<4:return pts
    def rec(p):
        if len(p)<3:return p
        a,b=p[0],p[-1];ab=b-a;L=np.hypot(*ab)
        q=p-a;d=np.abs(ab[0]*q[:,1]-ab[1]*q[:,0])/L if L>0 else np.hypot(*q.T)
        i=int(np.argmax(d))
        return np.vstack([rec(p[:i+1])[:-1],rec(p[i:])]) if d[i]>tol else np.vstack([a,b])
    far=int(np.argmax(np.hypot(*(pts-pts[0]).T)))
    return np.vstack([rec(pts[:far+1])[:-1],rec(np.vstack([pts[far:],pts[:1]]))[:-1]])

def ring_area(p):x,y=np.asarray(p).T;return 0.5*abs(np.dot(x,np.roll(y,1))-np.dot(y,np.roll(x,1)))

def run(job,P,O,params=None,write=True):
    t={**rules.DEFAULTS,**DEFAULTS,**job.get('trace',{}),**(params or {})}
    face_id=np.load(P/'face_id.npy');normal=np.load(P/'normal.npy');albedo=np.load(P/'albedo.npy');F=np.load(P/'faces.npz')
    R=face_id.shape[0];N=job.get('canvas',1024);k=R/N
    alb_l=lum(srgb(np.clip(albedo,0,1)))*255
    lab=cut_regions(face_id,normal,alb_l,t['crease_deg'],t['texture_step'])
    lab=merge_small(lab,t['min_area_px']*k*k,t['min_width_px']*k)
    # colour per region
    z=np.where(face_id>=0,F['centroid'][np.clip(face_id,0,None),2],np.nan)
    m_=face_id>=0;roof=rules.roof_height(z[m_],normal[...,2][m_],np.ones(m_.sum()))
    ids=np.unique(lab[lab>0]);area=np.bincount(lab.ravel())
    paint=rules.paint_albedo(alb_l[face_id>=0])
    al=np.asarray(ndimage.median(alb_l,lab,ids));hz=np.asarray(ndimage.median(z,lab,ids))
    u,cnt=adjacency(lab)
    colour=rules.colour_regions(ids,al,hz,area[ids],u,cnt,roof,paint,t)
    parent={i:i for i in colour}
    def find(i):
        while parent[i]!=i:parent[i]=parent[parent[i]];i=parent[i]
        return i
    if t['merge_same_colour']:
        for a_,b_ in u:
            if colour[int(a_)]==colour[int(b_)]:parent[find(int(a_))]=find(int(b_))
    remap=np.zeros(lab.max()+1,dtype=np.int32)
    for i in colour:remap[i]=find(i)
    lab=remap[lab];lab[face_id<0]=0
    # polygons
    shapes=[];order=sorted(np.unique(lab[lab>0]),key=lambda i:-(lab==i).sum())
    for i in order:
        m=(lab==i).astype(np.float32);gen=contourpy.contour_generator(z=np.pad(m,1),line_type='Separate')
        rings=[(np.asarray(r)-1)/k for r in gen.lines(0.5)]  # back to kra px, pixel-centre coordinates
        polys=[]
        for r in rings:
            r=r+0.5/k;s=dp(r,t['simplify_px'])
            if len(s)>=3 and ring_area(s)>=t['min_piece_px']:polys.append([tuple(map(float,q)) for q in s])
        if polys:shapes.append(dict(id=f'auto{int(i)}',tag='path',fill=colour[int(i)] if int(i) in colour else colour[[c for c in colour if find(c)==i][0]],stroke=None,stroke_width=0,
            polys=polys,nodes=sum(len(p) for p in polys)))
    result=dict(params=t,roof_m=roof,paint_albedo_lum=paint,shapes=len(shapes),nodes=int(sum(s['nodes'] for s in shapes)))
    if write:
        O.mkdir(parents=True,exist_ok=True);np.save(O/'labels.npy',lab)
        svg=[f'<svg xmlns="http://www.w3.org/2000/svg" width="{N}" height="{N}" viewBox="0 0 {N} {N}">']
        for s in shapes:
            d=' '.join('M'+' L'.join(f'{x:.2f} {y:.2f}' for x,y in p)+' Z' for p in s['polys'])
            svg.append(f'<path id="{s["id"]}" fill="{s["fill"]}" fill-rule="nonzero" d="{d}"/>')
        svg.append('</svg>');(O/'trace.svg').write_text('\n'.join(svg),encoding='utf-8')
        rgba,_=kv.rasterise(shapes,N);rgba.save(O/'trace.png')
        (O/'shapes.json').write_text(json.dumps(dict(result,shape_list=[dict(id=s['id'],fill=s['fill'],nodes=s['nodes']) for s in shapes]),indent=1))
    return shapes,result

if __name__=='__main__':
    job=json.loads(Path(sys.argv[1]).read_text(encoding='utf-8'))
    shapes,res=run(job,Path(sys.argv[2]),Path(sys.argv[3]));print('TRACE_DONE',res)
