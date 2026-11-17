"""Quantify how a hand vector trace relates to the model it was traced from.

  python ArtSource/VectorTrace/measure.py <job.json> <pass_dir> <out_dir>
Needs render_passes.py `passes` at the fitted camera, rendered at 2x the .kra canvas.
Writes <out_dir>/measure.json and review images:
  boundaries.png  vector edges over the lit render: green = on a model crease, blue = on a texture edge,
                  red = neither (artist's own line); yellow = strong creases the artist did not trace
"""
from pathlib import Path
import json,sys,math
import numpy as np
from PIL import Image,ImageDraw
from scipy import ndimage,stats
sys.path.insert(0,str(Path(__file__).resolve().parent));import kra_vectors as kv

job=json.loads(Path(sys.argv[1]).read_text(encoding='utf-8'));P=Path(sys.argv[2]);O=Path(sys.argv[3]);O.mkdir(parents=True,exist_ok=True)
cam=json.loads((P/'camera.json').read_text());face_id=np.load(P/'face_id.npy');normal=np.load(P/'normal.npy');albedo=np.load(P/'albedo.npy')
F=np.load(P/'faces.npz');lit=np.asarray(Image.open(P/'lit.png').convert('RGBA')).astype(np.float32)
R=face_id.shape[0];tree=kv.load(job['kra']);N=tree['width'];scale=R/N;TOL=2.0*scale/2  # 1 kra px
layers=[L for _,L in kv.walk(tree['layers']) if L.get('file') in job['target_layers']]
shapes=[];owner=[]
for L in reversed(layers):  # Krita lists the top layer first; paint bottom-up
    for s in L['shapes']:shapes.append(s);owner.append(L['file'])
_,label=kv.rasterise(shapes,N,scale=scale,ss=1)
srgb=lambda c:np.where(c<=0.0031308,12.92*c,1.055*np.clip(c,0,None)**(1/2.4)-0.055)
lum=lambda rgb:0.2126*rgb[...,0]+0.7152*rgb[...,1]+0.0722*rgb[...,2]
alb_l=lum(srgb(np.clip(albedo,0,1)))*255;lit_l=lum(lit[...,:3])
model=face_id>=0;vec=label>=0

# --- pixel edge maps (between horizontal / vertical neighbours, marked on both pixels) ---
def edge_map(a,b_cond):
    e=np.zeros(a.shape[:2],bool)
    for ax in (0,1):
        sl0=[slice(None)]*2;sl1=[slice(None)]*2;sl0[ax]=slice(0,-1);sl1[ax]=slice(1,None);m=b_cond(tuple(sl0),tuple(sl1))
        e[tuple(sl0)]|=m;e[tuple(sl1)]|=m
    return e
vec_edge=edge_map(label,lambda a,b:(label[a]!=label[b])&(label[a]>=0)&(label[b]>=0))
vec_sil=edge_map(label,lambda a,b:(label[a]>=0)!=(label[b]>=0))
cos=np.clip((normal[:-1,:]*normal[1:,:]).sum(-1),-1,1),np.clip((normal[:,:-1]*normal[:,1:]).sum(-1),-1,1)
def crease(theta):
    c=math.cos(math.radians(theta));e=np.zeros(model.shape,bool)
    m=(face_id[:-1]!=face_id[1:])&model[:-1]&model[1:]&(cos[0]<c);e[:-1]|=m;e[1:]|=m
    m=(face_id[:,:-1]!=face_id[:,1:])&model[:,:-1]&model[:,1:]&(cos[1]<c);e[:,:-1]|=m;e[:,1:]|=m
    return e
def texture(tau):
    e=np.zeros(model.shape,bool)
    m=(np.abs(alb_l[:-1]-alb_l[1:])>tau)&model[:-1]&model[1:];e[:-1]|=m;e[1:]|=m
    m=(np.abs(alb_l[:,:-1]-alb_l[:,1:])>tau)&model[:,:-1]&model[:,1:];e[:,:-1]|=m;e[:,1:]|=m
    return e
dist=lambda e:ndimage.distance_transform_edt(~e)
thetas=[5,10,20,30,45,60];taus=[8,16,32,64]
D_crease={t:dist(crease(t)) for t in thetas};D_tex={t:dist(texture(t)) for t in taus};D_vec=dist(vec_edge|vec_sil)
inner=vec_edge&model
explain={f'crease>={t}deg':float((D_crease[t][inner]<=TOL).mean()) for t in thetas}
explain.update({f'texture>{t}':float((D_tex[t][inner]<=TOL).mean()) for t in taus})
geo=D_crease[20][inner]<=TOL;tex=D_tex[16][inner]<=TOL
explain_split=dict(crease20_only=float((geo&~tex).mean()),texture16_only=float((tex&~geo).mean()),both=float((geo&tex).mean()),neither=float((~geo&~tex).mean()))
# recall: model creases / texture edges of each strength that the artist traced (inside the traced silhouette)
inside=ndimage.binary_erosion(vec,iterations=int(3*scale))
recall={}
for lo,hi in ((5,10),(10,20),(20,30),(30,45),(45,60),(60,181)):
    band=crease(lo)&~crease(hi)&inside if hi<181 else crease(lo)&inside
    recall[f'crease {lo}-{hi}deg']=dict(pixels=int(band.sum()),traced=float((D_vec[band]<=TOL).mean()) if band.any() else None)
for lo,hi in ((8,16),(16,32),(32,64),(64,256)):
    band=texture(lo)&~texture(hi)&inside
    recall[f'texture {lo}-{hi}']=dict(pixels=int(band.sum()),traced=float((D_vec[band]<=TOL).mean()) if band.any() else None)
# boundary deviation: traced inner edges vs nearest model edge of any kind (crease>=10 or texture>16)
anyedge=np.minimum(D_crease[10],D_tex[16])[inner]
deviation=dict(median_px_kra=float(np.median(anyedge)/scale),p90_px_kra=float(np.percentile(anyedge,90)/scale))
sil_iou=float((vec&model).sum()/(vec|model).sum())

# --- per shape features ---
cent=F['centroid'];fnorm=F['normal'];view=-np.array(cam['forward']);rows=[]
for i,s in enumerate(shapes):
    m=(label==i)&model
    area=int((label==i).sum())
    if area==0:rows.append(dict(i=i,id=s['id'],layer=owner[i],fill=s['fill'],area_px_kra=0,hidden=True));continue
    fids=face_id[m];n=normal[m] if m.any() else np.zeros((1,3))
    nm=n.mean(0);nm=nm/(np.linalg.norm(nm)+1e-9)
    z=cent[fids,2] if len(fids) else np.array([np.nan])
    per=int(((label==i)&(vec_edge|vec_sil)).sum())
    rows.append(dict(i=i,id=s['id'],layer=owner[i],tag=s['tag'],fill=s['fill'],nodes=s['nodes'],area_px_kra=area/scale**2,perimeter_px_kra=per/scale,
        model_coverage=float(m.sum()/area),normal=nm.round(3).tolist(),normal_z=float(nm[2]),facing=float(nm@view),height_m=float(np.nanmedian(z)),
        albedo_lum=float(np.median(alb_l[m])) if m.any() else None,lit_lum=float(np.median(lit_l[m])) if m.any() else None,
        faces=int(len(np.unique(fids))),dominant_face_share=float(np.bincount(np.unique(fids,return_inverse=True)[1]).max()/max(len(fids),1)) if len(fids) else 0))
# colour classes from the fills
def hexrgb(h):return np.array([int(h[j:j+2],16) for j in (1,3,5)])
for r in rows:
    if not r.get('fill'):r['class']='stroke';continue
    c=hexrgb(r['fill']);l=float(lum(c[None].astype(float))[0]);r['fill_lum']=l
    r['class']='glass' if l<40 else 'tan' if c[0]-c[2]>=8 else 'grey'
tan=[r for r in rows if r.get('class')=='tan' and r.get('albedo_lum') is not None]
corr={k:float(stats.spearmanr([r['fill_lum'] for r in tan],[r[k] for r in tan]).statistic) for k in ('normal_z','facing','height_m','albedo_lum','lit_lum')}
# small regression tree: which features predict the fill brightness (leave-one-out mean abs error, lum units)
from sklearn.tree import DecisionTreeRegressor,export_text
from sklearn.model_selection import cross_val_predict,LeaveOneOut
fills=sorted({r['fill'] for r in tan},key=lambda h:-float(lum(hexrgb(h)[None].astype(float))[0]))
names_=['normal_z','facing','height_m','albedo_lum','lit_lum','log_area']
X=np.array([[r['normal_z'],r['facing'],r['height_m'],r['albedo_lum'],r['lit_lum'],math.log(r['area_px_kra']+1)] for r in tan]);y=np.array([r['fill_lum'] for r in tan])
tree_txt=None;loo=None;base_mae=float(np.abs(y-np.median(y)).mean())
if len(tan)>4:
    clf=DecisionTreeRegressor(max_depth=3,min_samples_leaf=2,random_state=0).fit(X,y);tree_txt=export_text(clf,feature_names=names_,decimals=2)
    pred=cross_val_predict(DecisionTreeRegressor(max_depth=3,min_samples_leaf=2,random_state=0),X,y,cv=LeaveOneOut());loo=dict(mae=float(np.abs(pred-y).mean()),baseline_mae=base_mae)
    single={k:float(np.abs(cross_val_predict(DecisionTreeRegressor(max_depth=2,min_samples_leaf=2,random_state=0),X[:,[j]],y,cv=LeaveOneOut())-y).mean()) for j,k in enumerate(names_)}
    loo['single_feature_mae']=single
cls_rows=[r for r in rows if r.get('albedo_lum') is not None and r.get('class') in('tan','grey','glass')]
class_by_albedo={c:[round(r['albedo_lum'],1) for r in cls_rows if r['class']==c] for c in ('tan','grey','glass')}
small=sorted([r for r in rows if r.get('area_px_kra',0)>0],key=lambda r:r['area_px_kra'])[:5]
result=dict(job=job['name'],camera=cam,silhouette_iou=sil_iou,tolerance_px_kra=TOL/scale,shapes=len(shapes),
    boundary_explained_by=explain,boundary_split=explain_split,model_edge_recall=recall,boundary_deviation=deviation,
    colour=dict(tan_fills_light_to_dark=fills,spearman_fill_vs=corr,tree=tree_txt,tree_leave_one_out=loo,class_albedo_lum=class_by_albedo),
    smallest_shapes=[dict(id=r['id'],area_px_kra=round(r['area_px_kra'],1),fill=r['fill']) for r in small],
    nodes=dict(median=float(np.median([r['nodes'] for r in rows if r.get('nodes')])),max=int(max(r.get('nodes',0) for r in rows))),rows=rows)
(O/'measure.json').write_text(json.dumps(result,indent=1,ensure_ascii=False),encoding='utf-8')
# review image
base=lit.copy();base[~model]=(200,200,200,255);img=base[...,:3].astype(np.uint8).copy()
missed=crease(30)&inside&(D_vec>TOL*2)
img[missed]=(255,220,0)
G=inner&(D_crease[20]<=TOL);T=inner&(D_tex[16]<=TOL)
img[G]=(0,200,0);img[T&~G]=(40,120,255);img[inner&~G&~T]=(255,0,0)
Image.fromarray(img).save(O/'boundaries.png')
print('TRACE_MEASURE',json.dumps({k:result[k] for k in ('silhouette_iou','boundary_explained_by','boundary_split','boundary_deviation')},indent=0))
print(json.dumps(recall,indent=0));print(json.dumps(result['colour'],indent=0,ensure_ascii=False))
