"""Export outlined RGBA artwork and record actual texture/scale checks."""
from pathlib import Path
import json,sys,hashlib,tempfile,os
import numpy as np
from PIL import Image,ImageDraw

ROOT=Path(__file__).resolve().parent;OUT=ROOT/'output';REPO=ROOT.parents[1]
sys.path.insert(0,str(ROOT.parent/'VehiclePipeline'))
from images import resize_linear,sheet as make_sheet,font
sys.path.insert(0,str(ROOT.parent/'PropAssets'))
from image_export import save as save_image

def sheet(entries,target,**options):
    # The desktop can keep a displayed image open; publish a complete replacement.
    with tempfile.NamedTemporaryFile(dir=Path(target).parent,suffix='.png',delete=False) as stream:temporary=Path(stream.name)
    try:
        make_sheet(entries,temporary,**options);os.replace(temporary,target)
    finally:
        if temporary.exists():temporary.unlink()
from outline_review import black_outline
report=json.loads((OUT/'model_validation.json').read_text(encoding='utf-8'))
style=json.loads((ROOT/'style.json').read_text(encoding='utf-8'))
size=report['delivery_resolution'];master=Image.open(OUT/'top_plain_4096.png').convert('RGBA')
paint_samples={}
for role,y in [('body',0),('radome',19.8)]:
    center=report['camera_center'];ortho=report['ortho_scale']
    pixel=(round((.5-center[0]/ortho)*master.width),round((.5-(y-center[1])/ortho)*master.height))
    value=master.getpixel(pixel);assert value[3]==255
    assert all(abs(a-b)<=1 for a,b in zip(value[:3],style['palette'][role])),(role,value)
    paint_samples[role]=dict(pixel=pixel,rendered_srgb=value[:3],expected_srgb=style['palette'][role])
outlined=black_outline(master,report['outline_pixels']*master.width/size)
images={};checks={}
for label,im in [('plain',master),('outlined',outlined)]:
    image=resize_linear(im,size);path=OUT/('HD_B52_'+label+'.png');save_image(image,path)
    a=np.asarray(image);bbox=image.getbbox();margin=min(bbox[0],bbox[1],size-bbox[2],size-bbox[3])
    assert image.size==(size,size) and image.mode=='RGBA' and margin>=16
    assert image.getchannel('A').getextrema()==(0,255)
    assert not a[a[:,:,3]==0,:3].any()
    images[label]=image;checks[label]=dict(sha256=hashlib.sha256(path.read_bytes()).hexdigest(),bounds=bbox,minimum_margin_pixels=margin)
save_image(images['outlined'],OUT/'HD_B52.png')
showcase=resize_linear(images['outlined'],1000)
background=Image.new('RGBA',showcase.size,(74,82,88,255));background.alpha_composite(showcase)
save_image(background.convert('RGB'),OUT/'showcase.png')
target=REPO/'Textures/Effects/Aircraft/B52';target.mkdir(parents=True,exist_ok=True)
save_image(images['outlined'],target/'HD_B52.png')
assert (OUT/'HD_B52.png').read_bytes()==(target/'HD_B52.png').read_bytes()
entries=[]
for label,color in [('LIGHT',(220,222,225)),('GRAY',(91,97,104)),('DARK',(31,37,44))]:
    bg=Image.new('RGBA',(size,size),color+(255,));bg.alpha_composite(images['outlined']);entries.append((label,bg))
sheet(entries,OUT/'preview.png',columns=3,cell_size=(420,460))
sheet([('EXACT TOP',images['outlined']),('OBLIQUE / EMISSION',Image.open(OUT/'oblique.png')),
    ('SIDE / EMISSION',Image.open(OUT/'side.png'))],OUT/'model_review.png',columns=3,cell_size=(520,560))
review=Image.new('RGB',(850,610),(91,97,104));draw=ImageDraw.Draw(review)
for n,x,y in [(256,20,180),(512,310,60)]:
    small=resize_linear(images['outlined'],n);review.paste(small,(x,y),small)
    draw.text((x,y-28),str(n)+'px / actual pixels',font=font(16),fill='white')
save_image(review,OUT/'scale_review.png')
# Equal physical scale: C17's 19-tile square is not normalized to the B52 span.
comparison=Image.new('RGB',(1400,800),(74,82,88));draw=ImageDraw.Draw(comparison)
for folder,file,label,x in [('C17Globemaster','HD_C17.png','C-17 / 19 tiles',30),('B52Stratofortress','HD_B52.png','B-52H / shared physical scale',720)]:
    image=Image.open(ROOT.parent/folder/'output'/file).convert('RGBA')
    tiles=19 if folder=='C17Globemaster' else report['draw_size_tiles'][0]
    n=round(tiles*32);image=resize_linear(image,n)
    comparison.paste(image,(x+(660-n)//2,90+(660-n)//2),image)
    draw.text((x+12,30),label,font=font(20),fill='white')
save_image(comparison,OUT/'C17_B52_real_scale.png')
y,x=np.where(np.asarray(images['plain'])[:,:,3]>=128)
pixel_aspect=(x.max()-x.min()+1)/(y.max()-y.min()+1)
lo,hi=report['physical_bounds'];model_aspect=(hi[0]-lo[0])/(hi[1]-lo[1])
assert abs(pixel_aspect/model_aspect-1)<.006
validation=dict(passed=True,images=checks,resolution=[size,size],outline_pixels=report['outline_pixels'],
    rendered_paint_samples=paint_samples,
    draw_size_tiles=report['draw_size_tiles'],pixels_per_tile=size/report['draw_size_tiles'][0],
    pivot_normalized=[.5,.5],nose_up=True,uniform_scale=True,plain_silhouette_aspect_error=float(pixel_aspect/model_aspect-1),
    runtime_export_identical=True,in_game_tested=False,blueprint_validated=False,
    texture='Textures/Effects/Aircraft/B52/HD_B52.png')
(OUT/'texture_validation.json').write_text(json.dumps(validation,indent=2)+'\n',encoding='utf-8')
print('B52_TEXTURE_PASS',size,'px RGBA;',round(report['draw_size_tiles'][0],3),'tiles; alpha/margins/aspect/export checked')
