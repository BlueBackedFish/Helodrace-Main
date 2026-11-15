"""Package the aircraft at the established physical scale, with native-size reviews."""
from pathlib import Path
import json,sys,hashlib,tempfile,os
import numpy as np
from PIL import Image,ImageDraw
ROOT=Path(__file__).resolve().parent;REPO=ROOT.parents[1];OUT=ROOT/'output'
sys.path.insert(0,str(ROOT.parent/'VehiclePipeline'));from images import resize_linear,sheet as make_sheet,font
from outline_review import black_outline
sys.path.insert(0,str(ROOT.parent/'PropAssets'));from image_export import save

def sheet(entries,path,**options):
    with tempfile.NamedTemporaryFile(dir=OUT,suffix='.png',delete=False) as stream:temporary=Path(stream.name)
    make_sheet(entries,temporary,**options);os.replace(temporary,path)

report=json.loads((OUT/'model_validation.json').read_text());size=report['delivery_resolution']
master=Image.open(OUT/'top_plain_3072.png').convert('RGBA');outlined=black_outline(master,report['outline_pixels']*master.width/size)
checks={};images={}
for name,image in [('plain',master),('outlined',outlined)]:
    image=resize_linear(image,size);path=OUT/('HD_C130J_'+name+'.png');save(image,path)
    rgba=np.asarray(image);bbox=image.getbbox();margin=min(bbox[0],bbox[1],size-bbox[2],size-bbox[3])
    assert image.size==(size,size) and image.mode=='RGBA' and margin>=16
    assert image.getchannel('A').getextrema()==(0,255) and not rgba[rgba[:,:,3]==0,:3].any()
    images[name]=image;checks[name]=dict(sha256=hashlib.sha256(path.read_bytes()).hexdigest(),bounds=bbox,minimum_margin_pixels=margin)
target=REPO/'Textures/Effects/Aircraft/C130J';target.mkdir(parents=True,exist_ok=True)
save(images['outlined'],OUT/'HD_C130J.png');save(images['outlined'],target/'HD_C130J.png')
assert (OUT/'HD_C130J.png').read_bytes()==(target/'HD_C130J.png').read_bytes()
backgrounds=[]
for label,color in [('LIGHT',(220,222,225)),('GRAY',(115,122,128)),('DARK',(31,37,44))]:
    bg=Image.new('RGBA',(size,size),color+(255,));bg.alpha_composite(images['outlined']);backgrounds.append((label,bg))
sheet(backgrounds,OUT/'preview.png',columns=3,cell_size=(420,460))
sheet([('EXACT TOP',images['outlined']),('OBLIQUE / UNLIT',Image.open(OUT/'oblique.png')),('SIDE / UNLIT',Image.open(OUT/'side.png'))],OUT/'model_review.png',columns=3,cell_size=(520,560))
review=Image.new('RGB',(850,610),(115,122,128));draw=ImageDraw.Draw(review)
for n,x,y in [(256,20,180),(512,310,60)]:
    image=resize_linear(images['outlined'],n);review.paste(image,(x,y),image);draw.text((x,y-28),str(n)+'px / actual pixels',font=font(16),fill='white')
save(review,OUT/'scale_review.png')
showcase=resize_linear(images['outlined'],1000);bg=Image.new('RGBA',showcase.size,(115,122,128,255));bg.alpha_composite(showcase);save(bg.convert('RGB'),OUT/'showcase.png')
comparison=Image.new('RGB',(1950,800),(115,122,128));draw=ImageDraw.Draw(comparison)
for x,folder,file,label,tiles in [(0,'C17Globemaster','HD_C17.png','C-17 / 19 tiles',19),
    (650,'C130JHercules','HD_C130J.png','C-130J / shared physical scale',report['draw_size_tiles'][0]),
    (1300,'B52Stratofortress','HD_B52.png','B-52H / shared physical scale',json.loads((ROOT.parent/'B52Stratofortress/output/model_validation.json').read_text())['draw_size_tiles'][0])]:
    image=Image.open(ROOT.parent/folder/'output'/file).convert('RGBA');n=round(tiles*30);image=resize_linear(image,n)
    comparison.paste(image,(x+(650-n)//2,90+(650-n)//2),image);draw.text((x+14,30),label,font=font(19),fill='white')
save(comparison,OUT/'aircraft_real_scale.png')
ys,xs=np.where(np.asarray(images['plain'])[:,:,3]>=128);aspect=(xs.max()-xs.min()+1)/(ys.max()-ys.min()+1)
lo,hi=report['physical_bounds'];model_aspect=(hi[0]-lo[0])/(hi[1]-lo[1]);assert abs(aspect/model_aspect-1)<.006
result=dict(passed=True,images=checks,resolution=[size,size],draw_size_tiles=report['draw_size_tiles'],outline_pixels=12,
    pivot_normalized=[.5,.5],nose_up=True,actual_pixels_per_tile=size/report['draw_size_tiles'][0],
    silhouette_aspect_error=float(aspect/model_aspect-1),runtime_export_identical=True,shared_physical_scale=True,
    texture='Textures/Effects/Aircraft/C130J/HD_C130J.png',blueprint_validated=False,in_game_tested=False)
(OUT/'texture_validation.json').write_text(json.dumps(result,indent=2)+'\n')
print('C130_TEXTURE_PASS:',size,'px RGBA;',round(report['draw_size_tiles'][0],4),'tiles; alpha/aspect/margins/runtime copy verified')
