"""Catalog and paint whole source components without triangle-centroid seams."""
from pathlib import Path
from collections import Counter
import json,sys
import numpy as np

ROOT=Path(__file__).resolve().parent;REPO=ROOT.parents[1]
sys.path.insert(0,str(ROOT.parent/'VehiclePipeline'))
from pipeline import read_obj,inventory,sha256
from images import parts_atlas
source=json.loads((ROOT/'source.json').read_text());style=json.loads((ROOT/'style.json').read_text())
obj=REPO/source['derived_obj'];metadata=json.loads((REPO/source['metadata']).read_text());model=read_obj(obj)
assert sha256(obj)==metadata['derived_obj_sha256']
axes=dict(forward='-y',up='z',scale=1,confirmed=True)
catalog=inventory(model,axes);parts_atlas(model,axes,ROOT/'analysis')
parts=[];surface_groups={};summary=[]
for group in model['groups']:
    name=group['object'];face_ids=group['faces']
    ids=sorted({vi for fi in face_ids for vi in model['faces'][fi]['vertices']});local={vi:i for i,vi in enumerate(ids)}
    coords=np.asarray([model['vertices'][i] for i in ids],dtype=np.float32)
    _,inv=np.unique(np.round(coords,3),axis=0,return_inverse=True);parent=list(range(int(inv.max())+1))
    def find(n):
        while parent[n]!=n:parent[n]=parent[parent[n]];n=parent[n]
        return n
    for fi in face_ids:
        face=model['faces'][fi];r=find(int(inv[local[face['vertices'][0]]]))
        for vi in face['vertices'][1:]:parent[find(int(inv[local[vi]]))]=r
    components={}
    for fi in face_ids:components.setdefault(find(int(inv[local[model['faces'][fi]['vertices'][0]]])),[]).append(fi)
    assignments={};entries=[]
    for faces in components.values():
        points=coords[sorted({local[vi] for fi in faces for vi in model['faces'][fi]['vertices']})]
        lo,hi=points.min(0),points.max(0);span=hi-lo;center=(lo+hi)/2;radius=max(abs(lo[0]),abs(hi[0]))
        role='body'
        if name in style['propeller_objects']:role='propeller'
        elif name=='model_11':role='rubber'
        elif name in ('model_59','model_61'):role='interior'
        elif hi[2]>120 and abs(center[0])<30 and lo[1]>100:role='vertical_tail'
        elif lo[1]>260 and radius>38 and hi[2]<120:role='horizontal_tail'
        elif 120<abs(center[0])<180 and lo[1]<-20 and hi[1]<135 and span[0]<40 and hi[2]<90:role='fuel_tank'
        elif 70<abs(center[0])<235 and lo[1]<-20 and hi[1]<135 and span[0]<65 and hi[2]<125:role='engine'
        elif radius>65 and lo[1]>-25 and hi[1]<145 and lo[2]>65:role='wing'
        elif max(span)<18 and lo[2]>98:role='antenna'
        if name=='model_17' and role=='wing':role='control'
        if name in ('model_0','model_43','model_57') and lo[1]>-190 and hi[1]<-175 and lo[2]>68 and hi[2]<85 and span[0]<10:role='wiper'
        assignments.setdefault(role,[]).extend(faces)
        entries.append(dict(seed=faces[0],faces=len(faces),bounds=[lo.tolist(),hi.tolist()],role=role))
    surface_groups[name]=assignments
    parts.append(dict(id=group['id'],source_group=group['id'],label=name,role='component paint',layer='hull',confirmed=True,
        archive_reason=style['archive_objects'].get(name)))
    summary.append(dict(name=name,components=entries))
profile=dict(name='C-130J Super Hercules',schema=1,sources=dict(obj=dict(path=str(obj.resolve()),sha256=sha256(obj)),archive=source['archive']),
    axes=axes,style='style.json',parts=parts,rigs=[],contacts=[],blueprint_views={},
    variant_notes='Short-body source proportions; static source pose, flight export hides original landing-gear assembly',
    review=dict(blueprint=False,style_reference=False,native_size=False,geometry=False,game=False))
for path,data in [('vehicle.json',profile),('inventory.json',catalog),('surface_paint.json',dict(source_sha256=sha256(obj),groups=surface_groups)),('analysis/components.json',summary),('analysis/source_import.json',metadata)]:
    (ROOT/path).write_text(json.dumps(data,indent=2)+'\n',encoding='utf-8')
print('C130_CONFIG_PASS:',len(parts),'source groups; whole-component roles')
