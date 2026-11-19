"""Lighten the too-dark FDE brown of the CAS missile art (user request 2026-11-19).

  python ArtSource/MissileFDE/recolour.py [--apply]
Apply once: the result is still in the brown family, so a second run would lighten it again.
Without --apply: dry run, prints the colours each file would change. With --apply: backs every touched file up to
.texture/_backup_fde_20261119/ (once) and rewrites it.

Target: the TOW's FDE already in the game (#867159, HD_BGM71A / HDA_TOW2A). The dark FDE family of the CAS missiles
(#695a4d #615347 #5a4e43 #53483e, from HD_Maverick) is scaled per channel by #867159 / #695a4d, so the step gaps between
the browns stay. A pixel belongs to the family when its HLS hue, saturation and lightness fall in `FAMILY` (greys,
the orange / gold bands and the black outline are outside). Anti-aliased brown-to-black edge pixels are scaled too.
Touched: every paint layer, vector (SVG) fill/stroke, mergedimage.png and preview.png of the .kra sources, and the
exported sprites in .texture/ and Textures/Effects/CAS/Bombs/.
"""
from pathlib import Path
import sys,io,zipfile,re,shutil,colorsys,json
import numpy as np
from PIL import Image
HERE=Path(__file__).resolve().parent;REPO=HERE.parents[1];TEX=REPO.parent/'.texture';sys.path.insert(0,str(HERE));import kra_tiles as kt
cfg=json.loads((HERE/'fde.json').read_text(encoding='utf-8'))
src=np.array([int(cfg['from'][i:i+2],16) for i in (1,3,5)],float);dst=np.array([int(cfg['to'][i:i+2],16) for i in (1,3,5)],float);RATIO=dst/src
F=cfg['family']
def family(rgb):
    """rgb (...,3) uint8 -> bool mask of the dark FDE family"""
    c=rgb.astype(float)/255;np.seterr(divide="ignore",invalid="ignore");mx=c.max(-1);mn=c.min(-1);l=(mx+mn)/2;d=mx-mn
    s=np.where(d==0,0,d/np.where(l<0.5,mx+mn,2-mx-mn+1e-9))
    r,g,b=c[...,0],c[...,1],c[...,2];h=np.zeros_like(l);dd=np.where(d==0,1,d)
    h=np.where(mx==r,((g-b)/dd)%6,np.where(mx==g,(b-r)/dd+2,(r-g)/dd+4))/6
    return (d>0)&(h>=F['hue'][0])&(h<=F['hue'][1])&(s>=F['sat'][0])&(s<=F['sat'][1])&(l>=F['light'][0])&(l<=F['light'][1])
def remap_rgba(a,changes):
    """a (...,4) uint8 RGBA in place"""
    m=family(a[...,:3])&(a[...,3]>0)
    if m.any():
        old=a[m][:,:3];new=np.clip(np.round(old*RATIO),0,255).astype(np.uint8)
        for o,n in zip(map(tuple,old),map(tuple,new)):changes[o]=n
        a[...,:3][m]=new
    return int(m.sum())
def remap_hex(hx,changes):
    rgb=np.array([[int(hx[i:i+2],16) for i in (1,3,5)]],np.uint8)
    if family(rgb)[0]:n=np.clip(np.round(rgb[0]*RATIO),0,255).astype(int);changes[tuple(rgb[0])]=tuple(n);return '#%02x%02x%02x'%tuple(n)
    return hx

apply='--apply' in sys.argv;backup=TEX/cfg['backup_dir'];report={}
def save_backup(p):
    b=backup/p.relative_to(REPO.parent);b.parent.mkdir(parents=True,exist_ok=True)
    if not b.exists():shutil.copy2(p,b)
for name in cfg['kra']:
    p=TEX/f'{name}.kra';zin=zipfile.ZipFile(p);items=[];changes={};px=0
    for info in zin.infolist():
        data=zin.read(info.filename)
        if re.search(r'/layers/layer\d+$',info.filename) and data.startswith(b'VERSION'):
            hdr,tiles=kt.read(data);n=0
            for k,t in tiles.items():
                rgba=t[...,[2,1,0,3]].copy();n+=remap_rgba(rgba,changes);t[...]=rgba[...,[2,1,0,3]]
            if n:data=kt.write(hdr,tiles);px+=n
        elif info.filename.endswith('.svg'):
            txt=data.decode('utf-8');new=re.sub(r'#[0-9a-fA-F]{6}\b',lambda mo:remap_hex(mo.group(0),changes),txt)
            if new!=txt:data=new.encode('utf-8')
        elif info.filename in ('mergedimage.png','preview.png'):
            im=Image.open(io.BytesIO(data));mode=im.mode;a=np.array(im.convert('RGBA'));n=remap_rgba(a,changes)
            if n:b=io.BytesIO();Image.fromarray(a).convert(mode).save(b,'PNG');data=b.getvalue()
        items.append((info,data))
    zin.close();report[f'{name}.kra']=dict(layer_px=px,colours={'#%02x%02x%02x'%o:'#%02x%02x%02x'%n for o,n in sorted(changes.items(),key=lambda kv:-sum(map(int,kv[0])))[:12]},changed=len(changes))
    if apply and changes:
        save_backup(p);tmp=p.with_suffix('.kra.tmp')
        with zipfile.ZipFile(tmp,'w') as zout:
            for info,data in items:  # mimetype first and stored, as Krita writes it
                zout.writestr(info,data,compress_type=zipfile.ZIP_STORED if info.filename=='mimetype' else zipfile.ZIP_DEFLATED)
        tmp.replace(p)
for rel in cfg['png']:
    p=REPO.parent/rel;a=np.array(Image.open(p).convert('RGBA'));changes={};n=remap_rgba(a,changes)
    report[rel]=dict(px=n,changed=len(changes),colours={'#%02x%02x%02x'%o:'#%02x%02x%02x'%m for o,m in sorted(changes.items(),key=lambda kv:-sum(map(int,kv[0])))[:6]})
    if apply and n:save_backup(p);Image.fromarray(a).save(p)
print(json.dumps(report,indent=1,ensure_ascii=False));print('APPLIED' if apply else 'DRY RUN')
