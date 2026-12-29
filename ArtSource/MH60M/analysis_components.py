"""Catalog welded connected components of the clean MH-60M (bounds, faces, material, UV centre)."""
from pathlib import Path
import json,sys
import numpy as np
ROOT=Path(__file__).resolve().parent;REPO=ROOT.parents[1]
sys.path.insert(0,str(ROOT.parent/'VehiclePipeline'));from pipeline import read_obj
source=json.loads((ROOT/'source.json').read_text())
model=read_obj(REPO/source['derived_obj'])
V=np.asarray(model['vertices']);_,inv=np.unique(np.round(V,4),axis=0,return_inverse=True);inv=inv.ravel()
parent=np.arange(inv.max()+1)
def find(n):
    while parent[n]!=n:parent[n]=parent[parent[n]];n=parent[n]
    return n
for f in model['faces']:
    r=find(inv[f['vertices'][0]])
    for vi in f['vertices'][1:]:
        o=find(inv[vi])
        if o!=r:parent[o]=r
comp={}
for fi,f in enumerate(model['faces']):comp.setdefault(find(inv[f['vertices'][0]]),[]).append(fi)
rows=[]
for faces in sorted(comp.values(),key=len,reverse=True):
    ids=sorted({vi for fi in faces for vi in model['faces'][fi]['vertices']});P=V[ids];lo,hi=P.min(0),P.max(0)
    mats={}
    for fi in faces:mats[model['faces'][fi].get('material')]=mats.get(model['faces'][fi].get('material'),0)+1
    uvs=[model['uv'][t] for fi in faces for t in model['faces'][fi]['uv'] if t is not None]
    rows.append(dict(seed=faces[0],faces=len(faces),lo=lo.round(3).tolist(),hi=hi.round(3).tolist(),materials=mats,uv_center=np.mean(uvs,0).round(3).tolist() if uvs else None,face_ids=faces))
(ROOT/'analysis/components.json').write_text(json.dumps(rows)+'\n')
print('bounds',V.min(0),V.max(0),'components',len(rows))
for i,r in enumerate(rows[:60]):print(i,r['seed'],r['faces'],r['lo'],r['hi'],r['materials'])
