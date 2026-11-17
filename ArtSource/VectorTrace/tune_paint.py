"""Grid-search the 3D painter's settings against the hand trace and store the best in the job's `paint`.

  python ArtSource/VectorTrace/tune_paint.py <job.json> <work_dir>
Each candidate: paint_model.py in Blender (flat render) -> validate score. Objective: boundary_f1 - 0.01*lum_mae.
"""
from pathlib import Path
import json,sys,itertools,subprocess,tempfile
import numpy as np
from PIL import Image
HERE=Path(__file__).resolve().parent;sys.path.insert(0,str(HERE));import validate as va
BLENDER='C:/Program Files/Blender Foundation/Blender 5.1/blender.exe'
jp=Path(sys.argv[1]).resolve();job=json.loads(jp.read_text(encoding='utf-8'));work=Path(sys.argv[2]).resolve();work.mkdir(parents=True,exist_ok=True)
ref_rgba,ref_lab,_=va.reference(job);N=ref_rgba.shape[0]
grid=job.get('paint_grid',dict(crease_deg=[10,15,25],texture_step=[6,10,16],min_area_px=[15,30,60],paint_tolerance=[5,7,10]))
rows=[]
for vals in itertools.product(*grid.values()):
    p=dict(zip(grid.keys(),vals));j=dict(job,paint={**job.get('paint',{}),**p});tj=work/'job.json';tj.write_text(json.dumps(j),encoding='utf-8')
    r=subprocess.run([BLENDER,'-b',job['blend'],'--python-exit-code','1','--python',str(HERE/'paint_model.py'),'--',str(tj),str(work/'run')],capture_output=True,text=True)
    if r.returncode:print('FAILED',p,r.stdout[-400:]);continue
    img=np.asarray(Image.open(work/'run/paint_flat.png').convert('RGBA'));s,_,_,_=va.score(j,None,ref_rgba,ref_lab,N,image=img)
    rows.append(dict(params=p,**s));print(p,{k:round(v,3) for k,v in s.items() if isinstance(v,float)},s['shapes'],flush=True)
best=max(rows,key=lambda r:r['boundary_f1']-0.01*r['lum_mae'])
job.setdefault('paint',{}).update(best['params']);job['paint_tuning']=dict(objective='boundary_f1 - 0.01*lum_mae',best=best,rows=rows)
jp.write_text(json.dumps(job,indent=1,ensure_ascii=False),encoding='utf-8');print('PAINT_TUNED',best)
