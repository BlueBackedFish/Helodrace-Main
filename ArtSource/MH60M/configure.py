"""Assign every clean MH-60M source face to a moving part and a paint class.

Parts: fuselage (static), main_rotor (yaw about the vertical mast), tail_rotor (spins about the canted
tail-rotor axis), door_right / door_left (cabin doors that slide aft). Paint classes are decided from the
source albedo luminance only to separate paint / dark detail / bare metal; the delivered colours are the
existing in-game MH-60M sprite palette (style.json), not the source's black scheme.
"""
from pathlib import Path
import json,sys
import numpy as np
from PIL import Image
ROOT=Path(__file__).resolve().parent;REPO=ROOT.parents[1]
sys.path.insert(0,str(ROOT.parent/'VehiclePipeline'));from pipeline import read_obj,sha256
sys.path.insert(0,str(ROOT));from canonical import to_canonical
source=json.loads((ROOT/'source.json').read_text());style=json.loads((ROOT/'style.json').read_text())
obj=REPO/source['derived_obj'];meta=json.loads((REPO/source['metadata']).read_text());assert sha256(obj)==meta['derived_obj_sha256']
model=read_obj(obj);V=to_canonical(model['vertices']);faces=model['faces'];F=len(faces)
rows=json.loads((ROOT/'analysis/components.json').read_text())
assert sum(r['faces'] for r in rows)==F

def bounds(r):
    ids=sorted({vi for fi in r['face_ids'] for vi in faces[fi]['vertices']});P=V[ids];return P.min(0),P.max(0),P.mean(0)

part=np.full(F,'fuselage',dtype=object);comp_part=[]
rules=style['parts']
# Tail-rotor plane from its four blades (long thin components around the tail hub).
tail_hub=np.array(rules['tail_rotor']['hub_search']);blades=[]
for r in rows:
    lo,hi,c=bounds(r);r['lo'],r['hi'],r['c']=lo,hi,c
for i,r in enumerate(rows):
    lo,hi,c=r['lo'],r['hi'],r['c'];span=hi-lo;far=np.linalg.norm(np.maximum(abs(lo-tail_hub),abs(hi-tail_hub)))
    r_axis=np.hypot(np.maximum(abs(lo[0]),abs(hi[0])),np.maximum(abs(lo[1]),abs(hi[1])))
    name='fuselage'
    if (lo[2]>=rules['main_rotor']['blade_min_z'] and r_axis<=rules['main_rotor']['radius']) or (lo[2]>=rules['main_rotor']['hub_min_z'] and r_axis<=rules['main_rotor']['hub_radius']):
        name='main_rotor'
    elif far<=rules['tail_rotor']['radius'] and (c[0]>rules['tail_rotor']['min_centroid_x'] or (max(span)>1.0 and c[0]>-0.1)):
        name='tail_rotor'
        if max(span)>1.0:blades.append(i)
    else:
        for door,side in (('door_right',1),('door_left',-1)):
            d=rules[door];dlo,dhi=np.array(d['box'][0]),np.array(d['box'][1])
            if (lo>=dlo).all() and (hi<=dhi).all():name=door
    comp_part.append(name)
    for fi in r['face_ids']:part[fi]=name
assert len(blades)==4,blades
# Wires and sub-pixel rods are omitted from the sprite (ART_BRIEF.md section 2): long fuselage components whose
# surface area / length gives an effective diameter below the limit. They stay in the .blend, hidden.
omit=style['omit_thin'];omitted=[]
for i,r in enumerate(rows):
    if comp_part[i]!='fuselage':continue
    span=float(np.linalg.norm(r['hi']-r['lo']))
    if span<omit['min_length_m']:continue
    A=0.0
    for fi in r['face_ids']:
        p=V[faces[fi]['vertices']];n=np.zeros(3)
        for k in range(1,len(p)-1):n+=np.cross(p[k]-p[0],p[k+1]-p[0])
        A+=np.linalg.norm(n)/2
    if A/span/np.pi<omit['max_diameter_m']:
        omitted.append(i);comp_part[i]='omitted'
        for fi in r['face_ids']:part[fi]='omitted'
P=np.vstack([V[sorted({vi for fi in rows[i]['face_ids'] for vi in faces[fi]['vertices']})] for i in blades])
centre=P.mean(0);_,_,vt=np.linalg.svd(P-centre);axis=vt[2]*np.sign(vt[2][0])
tail_pivot=centre

# Reshape to the existing sprite (shape_fit.py); colours and normals are computed on the reshaped surface.
from shape_fit import warp_model,warp
hub0=np.array([0,0,rules['main_rotor']['hub_z']]);source_pivots={'main_rotor':hub0,'tail_rotor':tail_pivot}
from shape_fit import rigid_groups
rigid=rigid_groups(style,rows,faces,V)
V=warp_model(V,faces,list(part),source_pivots,rigid)
hub_w=warp(hub0[None],'main_rotor',pivot=hub0)[0];tail_w=warp(tail_pivot[None],'tail_rotor',pivot=tail_pivot)[0]
# Paint class per face: albedo luminance from the source atlas (UV centroid + midpoints).
tex=np.asarray(Image.open(style['source_albedo']).convert('RGB')).astype(np.float32);H=tex.shape[0];UV=np.asarray(model['uv'])
lum=np.zeros(F);area=np.zeros(F);normal=np.zeros((F,3));centroid=np.zeros((F,3))
for fi,f in enumerate(faces):
    p=V[f['vertices']];n=np.zeros(3)
    for k in range(1,len(p)-1):n+=np.cross(p[k]-p[0],p[k+1]-p[0])
    area[fi]=np.linalg.norm(n)/2;normal[fi]=n/(np.linalg.norm(n)+1e-12);centroid[fi]=p.mean(0)
    t=[i for i in f['uv'] if i is not None]
    if t:
        uv=UV[t];pts=np.vstack([uv.mean(0),(uv+uv.mean(0))/2]);px=(np.clip(pts[:,0]%1,0,1)*(H-1)).astype(int);py=((1-np.clip(pts[:,1]%1,0,1))*(H-1)).astype(int)
        lum[fi]=np.median(tex[py,px].mean(1))
cls=np.where(lum>=style['metal_luminance'],'metal',np.where(lum<style['dark_luminance'],'dark','paint')).astype(object)
# Majority smoothing over shared edges so texture noise does not become triangle speckle.
key=np.unique(np.round(V,4),axis=0,return_inverse=True)[1].ravel();edges={}
for fi,f in enumerate(faces):
    w=[key[v] for v in f['vertices']]
    for a,b in zip(w,w[1:]+w[:1]):edges.setdefault((min(a,b),max(a,b)),[]).append(fi)
nbr=[[] for _ in range(F)]
for fs in edges.values():
    for a in fs:
        for b in fs:
            if a!=b:nbr[a].append(b)
for _ in range(style['smoothing_iterations']):
    new=cls.copy()
    for fi in range(F):
        votes={cls[fi]:area[fi]}
        for b in nbr[fi]:votes[cls[b]]=votes.get(cls[b],0)+area[b]
        new[fi]=max(votes,key=votes.get)
    cls=new
for fi,f in enumerate(faces):
    if f['material']=='US_MH60M_Glass':cls[fi]='glass'
for i in style['rubber_components']:
    for fi in rows[i]['face_ids']:cls[fi]='rubber'
for i,name in enumerate(comp_part):
    if name in('main_rotor','tail_rotor'):
        for fi in rows[i]['face_ids']:
            if cls[fi]=='paint':cls[fi]='blade'
# Body paint (ART_BRIEF.md section 2): one colour per near-planar surface patch, chosen from the 8-step tan
# ladder of the existing vector sprite by the patch's facing (area-weighted normal z) and height in its section.
body=style['body_paint'];palette={k:list(v) for k,v in style['palette'].items()}
ladder=body['ladder'];rule=body['rule']
for i,hexc in enumerate(ladder):palette[f'tan{i+1}']=[int(hexc[j:j+2],16) for j in (1,3,5)]
paintable=np.isin(part,['fuselage','door_left','door_right'])&(cls=='paint')
patch=np.full(F,-1);cos_limit=np.cos(np.radians(body['patch_angle_deg']));count=0
for seed in np.argsort(-area):
    if not paintable[seed] or patch[seed]>=0:continue
    patch[seed]=count;queue=[seed];n0=normal[seed]
    while queue:
        fi=queue.pop()
        for b2 in nbr[fi]:
            if patch[b2]<0 and paintable[b2] and part[b2]==part[seed] and normal[b2]@n0>=cos_limit:patch[b2]=count;queue.append(b2)
    count+=1
# Section mid height along the (reshaped) fuselage, from the main body shell.
shell=V[sorted({vi for i in style['shape_fit']['body_components'] for fi in rows[i]['face_ids'] for vi in faces[fi]['vertices']})]
bins=np.arange(shell[:,1].min(),shell[:,1].max()+rule['station_m'],rule['station_m']);mid=[]
for y in bins:
    q=shell[np.abs(shell[:,1]-y)<=rule['station_m']];mid.append((q[:,2].max()+q[:,2].min())/2 if len(q) else np.nan)
mid=np.array(mid);ok=~np.isnan(mid);mid=np.interp(bins,bins[ok],mid[ok])
plate=np.zeros(F,bool)
for i in rule['plate_components']:plate[rows[i]['face_ids']]=True
def step(n,c,a,is_plate):
    nz=n[2];upper=c[2]>=np.interp(c[1],bins,mid)
    if nz<-rule['side_nz']:return 8 if c[1]>=rule['nose_underside_y'] else 7
    if is_plate:return 4
    if nz>rule['top_nz']:return 1 if a<=rule['raised_max_area_m2'] and c[2]>=np.interp(c[1],bins,mid)+rule['raised_above_mid_m'] else 2
    if nz>rule['side_nz']:return 3
    return 5 if upper else 6
patch_report=[]
for pid in range(count):
    members=np.where(patch==pid)[0];w=area[members];n=(normal[members]*w[:,None]).sum(0);n=n/(np.linalg.norm(n)+1e-12)
    c=(centroid[members]*w[:,None]).sum(0)/w.sum();k=step(n,c,w.sum(),plate[members].mean()>0.5)
    cls[members]=f'tan{k}';patch_report.append(dict(patch=int(pid),faces=int(len(members)),area=float(w.sum()),normal_z=float(n[2]),centroid=c.round(3).tolist(),step=k))
(ROOT/'analysis/patches.json').write_text(json.dumps(dict(patches=count,ladder=ladder,rule=rule,rows=patch_report))+chr(10),encoding='utf-8')
cls[cls=='paint']='tan6'  # only hidden (omitted) faces reach here
assert not ((cls=='tan6')&(part!='omitted')&~(patch>=0)).any()
# Blade tip / root bands seen in the existing sprite.
for name,rr in (('main_rotor',np.hypot(centroid[:,0],centroid[:,1])),):
    for lo,hi in style['blade_yellow_radius']:
        sel=(part==name)&(cls=='blade')&(rr>=lo)&(rr<hi);cls[sel]='yellow'

counts={p:int((part==p).sum()) for p in sorted(set(part))};paint={c:int((cls==c).sum()) for c in sorted(set(cls))}
np.save(REPO/'.temp/MH60MSource/reshaped_vertices.npy',V)
plan=dict(source_obj_sha256=sha256(obj),faces=F,reshaped_vertices_sha256=__import__('hashlib').sha256(V.astype('<f8').tobytes()).hexdigest(),parts={p:[int(i) for i in np.where(part==p)[0]] for p in counts},
    paint={c:[int(i) for i in np.where(cls==c)[0]] for c in paint},palette={c:palette[c] for c in paint},
    pivots=dict(main_rotor=dict(point=hub_w.round(5).tolist(),axis=[0,0,1],basis='Hub components centred on canonical origin (lineup heading 55 deg, mirror-symmetry fit), moved rigidly by shape_fit'),
        tail_rotor=dict(point=tail_w.round(5).tolist(),axis=axis.round(5).tolist(),basis='Centroid and plane normal of the four tail-rotor blades, moved rigidly by shape_fit'),
        door_right=dict(slide=[0,-1,0],basis='Cabin door slides aft along the fuselage'),door_left=dict(slide=[0,-1,0],basis='Cabin door slides aft along the fuselage')))
(ROOT/'parts.json').write_text(json.dumps(plan)+'\n',encoding='utf-8')
summary=dict(omitted_components=omitted,part_faces=counts,paint_faces=paint,tail_rotor_blades=blades,tail_axis=axis.round(4).tolist(),tail_pivot=tail_pivot.round(4).tolist(),
    components_by_part={p:[i for i,n in enumerate(comp_part) if n==p][:200] for p in counts if p!='fuselage'})
(ROOT/'analysis/parts_summary.json').write_text(json.dumps(summary,indent=1)+'\n',encoding='utf-8')
print('MH60_CONFIG_PASS',counts,paint,'tail axis',axis.round(3),'pivot',tail_pivot.round(3))
