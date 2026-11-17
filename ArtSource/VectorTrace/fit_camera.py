"""Fit the orthographic camera (elevation, scale, centre) that the hand trace was drawn from.

  python ArtSource/VectorTrace/fit_camera.py <job.json> <mask_dir>
Target: union of the job's `target_layers` (kra file ids) rasterised from the .kra. Candidate: model silhouettes
rendered by render_passes.py `masks` (fit.ortho_scale, fit.centre). For every elevation a similarity
transform (scale + shift) is searched coarse-to-fine; the best one is turned back into camera parameters and
written into the job's `camera`, with the IoU table in `camera_fit`.
"""
from pathlib import Path
import json,math,sys
import numpy as np
from PIL import Image
from scipy import ndimage
sys.path.insert(0,str(Path(__file__).resolve().parent));import kra_vectors as kv

job_path=Path(sys.argv[1]);mask_dir=Path(sys.argv[2]);job=json.loads(job_path.read_text(encoding='utf-8'))
tree=kv.load(job['kra']);N=tree['width'];fit=job['fit']
shapes=[s for _,L in kv.walk(tree['layers']) if L.get('file') in job['target_layers'] for s in L['shapes']]
rgba,_=kv.rasterise(shapes,N);target=np.asarray(rgba)[:,:,3]>127

def score(src,s,tx,ty,f):
    n=N//f;T=target if f==1 else np.asarray(Image.fromarray(target.astype(np.uint8)*255).resize((n,n),Image.BILINEAR))>127
    k=s/f;o=ndimage.affine_transform(src,[1/k,1/k],offset=[N/2-(n/2+ty/f)/k,N/2-(n/2+tx/f)/k],output_shape=(n,n),order=0)>.5
    return float((o&T).sum()/max((o|T).sum(),1))

rows=[]
for e in fit['elevations']:
    src=(np.asarray(Image.open(mask_dir/f'mask_{e:05.1f}.png'))[:,:,3]>127).astype(np.float32)
    best=max((score(src,s,tx,ty,8),s,tx,ty) for s in np.arange(*fit['scale_range'],0.03) for tx in range(-200,201,16) for ty in range(-200,201,16))
    for ds,dt,f in ((0.015,8,4),(0.01,4,2),(0.005,2,1),(0.0025,1,1),(0.0025,1,1)):
        _,s,tx,ty=best;best=max([(score(src,s,tx,ty,f),s,tx,ty)]+[(score(src,s+a*ds,tx+b*dt,ty+c*dt,f),s+a*ds,tx+b*dt,ty+c*dt) for a in(-1,0,1) for b in(-1,0,1) for c in(-1,0,1)])
    rows.append(dict(elevation_deg=e,iou=round(best[0],4),scale=round(best[1],4),shift_px=[best[2],best[3]]));print(rows[-1],flush=True)
b=max(rows,key=lambda r:r['iou']);e=math.radians(b['elevation_deg']);a=math.radians(job['camera'].get('azimuth_deg',0))
d=np.array([math.cos(e)*math.cos(a),math.cos(e)*math.sin(a),-math.sin(e)])
# camera basis matching render_passes (track -Z, up Y): right = d x Z_world normalised, up = right x d
right=np.cross(d,[0,0,1]);right/=np.linalg.norm(right);up=np.cross(right,d)
px=fit['ortho_scale']/fit['resolution'];s=b['scale'];tx,ty=[v*fit['resolution']/N for v in b['shift_px']]
centre=np.array(fit['centre'])-right*tx*px/s+up*ty*px/s
job['camera'].update(elevation_deg=b['elevation_deg'],ortho_scale=fit['ortho_scale']/s*N/fit['resolution']*fit['resolution']/N,centre=centre.round(5).tolist())
job['camera_fit']=dict(target_layers=job['target_layers'],rows=rows,best=b,pixels_per_meter=N*s/fit['ortho_scale']*fit['resolution']/N)
job_path.write_text(json.dumps(job,indent=1,ensure_ascii=False),encoding='utf-8')
print('TRACE_CAMERA_FIT',b,'px/m',round(job['camera_fit']['pixels_per_meter'],3),'centre',centre.round(3))
