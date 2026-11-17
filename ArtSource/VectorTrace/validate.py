"""Score an automatic trace against the hand-traced .kra answer key, and tune trace parameters.

  python ArtSource/VectorTrace/validate.py <job.json> <pass_dir> <out_dir>            score the job's trace settings
  python ArtSource/VectorTrace/validate.py <job.json> <pass_dir> <out_dir> --tune     grid search, writes best to job
  python ArtSource/VectorTrace/validate.py <job.json> - <out_dir> --image flat.png [--display aa.png]   score a flat render
Metrics at the .kra canvas size: silhouette IoU, inner boundary precision / recall / F1 (1 px tolerance),
mean |luminance| error and colour-class agreement (glass / grey / tan) on pixels covered by both.
"""
from pathlib import Path
import json,sys,itertools
import numpy as np
from PIL import Image,ImageDraw
from scipy import ndimage
sys.path.insert(0,str(Path(__file__).resolve().parent));import kra_vectors as kv,trace as tr

def boundaries(label):
    e=np.zeros(label.shape,bool)
    for a,b in (((slice(0,-1),slice(None)),(slice(1,None),slice(None))),((slice(None),slice(0,-1)),(slice(None),slice(1,None)))):
        m=(label[a]!=label[b])&(label[a]>=0)&(label[b]>=0);e[a]|=m;e[b]|=m
    return e

def colour_class(rgb):
    l=tr.lum(rgb.astype(float));warm=rgb[...,0].astype(int)-rgb[...,2].astype(int)
    return np.where(l<40,0,np.where(warm>=8,2,1))  # 0 glass/dark, 1 grey, 2 tan

def reference(job):
    tree=kv.load(job['kra']);layers=[L for _,L in kv.walk(tree['layers']) if L.get('file') in job['target_layers']]
    shapes=[s for L in reversed(layers) for s in L['shapes']]
    rgba,lab=kv.rasterise(shapes,tree['width']);return np.asarray(rgba),lab,shapes

def labels_from_colours(rgba):
    """Label map of an exact flat-colour image: connected runs of one colour (empty = -1)."""
    a=rgba[...,3]>127;key=(rgba[...,0].astype(np.int64)<<16)|(rgba[...,1].astype(np.int64)<<8)|rgba[...,2];key[~a]=-1
    lab=np.full(key.shape,-1,np.int64);nxt=0
    for k in np.unique(key[a]):
        l,n=ndimage.label(key==k);lab[l>0]=l[l>0]-1+nxt;nxt+=n
    return lab

def score(job,shapes,ref_rgba,ref_lab,N,image=None):
    if image is None:rgba,lab=kv.rasterise(shapes,N);rgba=np.asarray(rgba)
    else:rgba=image;lab=labels_from_colours(rgba);shapes=range(int(lab.max()+1))
    A=ref_rgba[...,3]>127;B=rgba[...,3]>127;both=A&B
    eA=boundaries(ref_lab)&A;eB=boundaries(lab)&B
    inner=ndimage.binary_erosion(A&B,iterations=2)
    eA&=inner;eB&=inner
    dA=ndimage.distance_transform_edt(~eA);dB=ndimage.distance_transform_edt(~eB)
    prec=float((dA[eB]<=1.0).mean()) if eB.any() else 0.0;rec=float((dB[eA]<=1.0).mean()) if eA.any() else 0.0
    f1=2*prec*rec/max(prec+rec,1e-9)
    la=tr.lum(ref_rgba[...,:3].astype(float));lb=tr.lum(rgba[...,:3].astype(float))
    return dict(silhouette_iou=float((A&B).sum()/(A|B).sum()),boundary_precision=prec,boundary_recall=rec,boundary_f1=f1,
        lum_mae=float(np.abs(la-lb)[both].mean()),class_agreement=float((colour_class(ref_rgba[...,:3])==colour_class(rgba[...,:3]))[both].mean()),
        shapes=len(shapes)),rgba,eA,eB

def review(ref_rgba,rgba,eA,eB,path,title):
    from images import font
    crop=(40,370,840,640);W=Image.new('RGB',(1640,620),(70,74,78));d=ImageDraw.Draw(W)
    for j,(t,im) in enumerate((('hand trace (.kra)',ref_rgba),('automatic trace',rgba))):
        b=Image.new('RGBA',(im.shape[1],im.shape[0]),(200,200,200,255));b.alpha_composite(Image.fromarray(im));W.paste(b.convert('RGB').crop(crop),(j*820,30));d.text((j*820+6,6),t,font=font(16),fill='white')
    ov=np.full(ref_rgba.shape[:2]+(3,),200,np.uint8);ov[ref_rgba[...,3]>127]=(150,150,150)
    ov[eA]=(0,170,0);ov[eB]=(255,0,0);ov[eA&eB]=(0,0,0)
    W.paste(Image.fromarray(ov).crop(crop),(410,330));d.text((416,306),'edges: green = hand only, red = auto only, black = both',font=font(16),fill='white')
    d.text((8,330),title,font=font(15),fill='white');W.save(path)

if __name__=='__main__':
    sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'VehiclePipeline'))
    jp=Path(sys.argv[1]);job=json.loads(jp.read_text(encoding='utf-8'));P=Path(sys.argv[2]);O=Path(sys.argv[3]);O.mkdir(parents=True,exist_ok=True)
    ref_rgba,ref_lab,_=reference(job);N=ref_rgba.shape[0]
    if '--image' in sys.argv:
        img=np.asarray(Image.open(sys.argv[sys.argv.index('--image')+1]).convert('RGBA'))
        s,rgba,eA,eB=score(job,None,ref_rgba,ref_lab,N,image=img)
        if '--display' in sys.argv:rgba=np.asarray(Image.open(sys.argv[sys.argv.index('--display')+1]).convert('RGBA').resize((N,N),Image.LANCZOS))
        (O/'validation.json').write_text(json.dumps(dict(image=sys.argv[sys.argv.index('--image')+1],score=s),indent=1))
        review(ref_rgba,rgba,eA,eB,O/'review.png',' '.join(f'{k}={v:.3f}' if isinstance(v,float) else f'{k}={v}' for k,v in s.items()));print('TRACE_SCORE',s);sys.exit(0)
    if '--tune' in sys.argv:
        grid=job.get('tune_grid',dict(crease_deg=[20,30,45],texture_step=[12,16,24],min_area_px=[20,40,80,160]))
        rows=[]
        for vals in itertools.product(*grid.values()):
            p=dict(zip(grid.keys(),vals));shapes,_=tr.run(job,P,O,p,write=False);s,_,_,_=score(job,shapes,ref_rgba,ref_lab,N)
            rows.append(dict(params=p,**s));print(p,{k:round(v,3) for k,v in s.items() if isinstance(v,float)},s['shapes'],flush=True)
        best=max(rows,key=lambda r:r['boundary_f1']-0.01*r['lum_mae'])
        job.setdefault('trace',{}).update(best['params']);job['tuning']=dict(objective='boundary_f1 - 0.01*lum_mae',best=best,rows=rows)
        jp.write_text(json.dumps(job,indent=1,ensure_ascii=False),encoding='utf-8');print('TRACE_TUNED',best)
    shapes,res=tr.run(job,P,O);s,rgba,eA,eB=score(job,shapes,ref_rgba,ref_lab,N)
    (O/'validation.json').write_text(json.dumps(dict(trace=res,score=s,hand_shapes=int(ref_lab.max()+1)),indent=1))
    review(ref_rgba,rgba,eA,eB,O/'review.png',' '.join(f'{k}={v:.3f}' if isinstance(v,float) else f'{k}={v}' for k,v in s.items()))
    print('TRACE_SCORE',s)
