"""Identify whole source skin components before assigning flat aircraft paint."""
from pathlib import Path
import json,sys
import numpy as np

ROOT=Path(__file__).resolve().parent
sys.path.insert(0,str(ROOT.parent/'VehiclePipeline'))
from pipeline import read_obj,sha256
profile=json.loads((ROOT/'vehicle.json').read_text(encoding='utf-8'))
source=Path(profile['sources']['obj']['path']);assert sha256(source)==profile['sources']['obj']['sha256']
model=read_obj(source)
style=json.loads((ROOT/'style.json').read_text(encoding='utf-8'))
wing_vertices={v for g in model['groups'] if g['group'] in ('wing_l','wing_r') for fi in g['faces'] for v in model['faces'][fi]['vertices']}
native_span=max(model['vertices'][i][2] for i in wing_vertices)-min(model['vertices'][i][2] for i in wing_vertices)
scale=style['nominal_wingspan_m']/native_span
groups={};controls={'flap_l','flap_r','flap1_l','flap1_r','elevator0','elevator1',
    'aileron_interceptor_l','aileron_interceptor_r','aileron_interceptor1_l','aileron_interceptor1_r'}
for group in model['groups']:
    name=group['group']
    if name not in controls|{'wing_l','wing_r','fuse','tail','stab1','stab2'}:continue
    faces=[model['faces'][fi] for fi in group['faces']]
    ids=sorted({vi for f in faces for vi in f['vertices']});local={vi:i for i,vi in enumerate(ids)}
    coords=np.asarray([(model['vertices'][i][2]*scale,model['vertices'][i][0]*scale,model['vertices'][i][1]*scale) for i in ids],dtype=np.float32)
    _,inv=np.unique(np.round(coords,4),axis=0,return_inverse=True);parent=list(range(int(inv.max())+1))
    def find(n):
        while parent[n]!=n:parent[n]=parent[parent[n]];n=parent[n]
        return n
    for f in faces:
        r=find(int(inv[local[f['vertices'][0]]]))
        for vi in f['vertices'][1:]:parent[find(int(inv[local[vi]]))]=r
    components={}
    for fi,f in zip(group['faces'],faces):components.setdefault(find(int(inv[local[f['vertices'][0]]])),[]).append(fi)
    entries=[]
    for selection in components.values():
        vs=sorted({local[vi] for fi in selection for vi in model['faces'][fi]['vertices']});c=coords[vs]
        area=0
        for fi in selection:
            p=coords[[local[vi] for vi in model['faces'][fi]['vertices']]]
            area+=sum(np.linalg.norm(np.cross(p[i]-p[0],p[i+1]-p[0]))*.5 for i in range(1,len(p)-1))
        entries.append(dict(faces=selection,area=float(area),bounds=[c.min(0).tolist(),c.max(0).tolist()]))
    entries.sort(key=lambda e:-e['area']);main=entries[0]
    record=dict(skin_faces=main['faces'],skin_bounds=main['bounds'])
    if name in ('wing_l','wing_r'):
        engines=[e for e in entries if e['area']>50 and max(abs(e['bounds'][0][0]),abs(e['bounds'][1][0]))<20 and min(abs(e['bounds'][0][0]),abs(e['bounds'][1][0]))>9]
        assert len(engines)==2
        record['engine_faces']=[fi for e in engines for fi in e['faces']]
    if name=='tail':
        fin=[e for e in entries if e['bounds'][0][2]>1.8 and e['bounds'][1][2]>8.8 and e['area']>60]
        assert len(fin)==1
        # Fin fittings and internal ribs use the same flat fin paint; do not let
        # small parts piercing the source skin leave isolated darker patches.
        record['vertical_fin_faces']=[fi for e in entries if e is not main and e['bounds'][1][2]>2.1 for fi in e['faces']]
    if name=='fuse':
        cleanup=style['fuselage_cleanup'];offset=group['faces'][0]
        for config_key,output_key in [('removed_component_local_seeds','removed_fitting_faces'),('antenna_component_local_seeds','antenna_faces'),('wiper_component_local_seeds','wiper_faces')]:
            seeds=set(cleanup[config_key]);selected=[e for e in entries if e['faces'][0]-offset in seeds]
            assert len(selected)==len(seeds),(output_key,len(selected),len(seeds))
            record[output_key]=sorted(fi for e in selected for fi in e['faces'])
        record['flush_cover_faces']=next(e['faces'] for e in entries if e['faces'][0]-offset==8658)
        assert not set(record['removed_fitting_faces']) & set(record['skin_faces'])
        assert not set(record['removed_fitting_faces']) & (set(record['antenna_faces']) | set(record['wiper_faces']))
    groups[name]=record
data=dict(source_sha256=sha256(source),selection='Position-connected source components; no geometry edits',groups=groups)
(ROOT/'surface_paint.json').write_text(json.dumps(data,separators=(',',':'))+'\n',encoding='utf-8')
print('B52 surface paint:',len(groups),'groups; shell/fin/nacelle/control components identified')
