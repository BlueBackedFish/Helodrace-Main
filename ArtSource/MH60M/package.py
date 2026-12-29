"""Turn the 2048 master layers and rotor sub-frames into the 1024 runtime sprite set, plus review sheets.

Writes output/textures/HD_MH60M_*.png with the same names, canvas and anchors as the existing runtime set.
Copies to Textures/Effects/Aircraft/MH60M only with --install.
"""
from pathlib import Path
import json,sys,shutil
import numpy as np
from PIL import Image,ImageDraw
from scipy import ndimage
ROOT=Path(__file__).resolve().parent;REPO=ROOT.parents[1];OUT=ROOT/'output';TEX=OUT/'textures';TEX.mkdir(parents=True,exist_ok=True)
sys.path.insert(0,str(ROOT.parent/'VehiclePipeline'));from images import resize_linear,composite_linear,font
from outline_review import black_outline
sys.path.insert(0,str(ROOT.parent/'PropAssets'));from image_export import save
style=json.loads((ROOT/'style.json').read_text());report=json.loads((OUT/'model_validation.json').read_text());view=report['view']
existing=REPO/json.loads((ROOT/'source.json').read_text())['existing_textures'];N=view['canvas'];W=view['outline_pixels_1024']
layer=lambda n:Image.open(OUT/'layers'/(n+'.png')).convert('RGBA')
outlined=lambda im:resize_linear(black_outline(im,W*im.width/N),N)
plain=lambda im:resize_linear(im,N)

def premul(im):
    a=np.asarray(im).astype(np.float32)/255;return np.dstack([a[:,:,:3]*a[:,:,3:4],a[:,:,3:4]])
def unpremul(p):
    a=np.clip(p[:,:,3:4],0,1);rgb=np.where(a>1e-6,p[:,:,:3]/np.maximum(a,1e-6),0)
    return Image.fromarray(np.round(np.dstack([np.clip(rgb,0,1),a])*255).astype(np.uint8),'RGBA')
def over(dst,src,opacity):
    s=src*opacity;return s+dst*(1-s[:,:,3:4])

frames=lambda kind:{int(p.stem.split('_')[1]):premul(Image.open(p).convert('RGBA')) for p in sorted((OUT/'frames').glob(kind+'_*.png'))}
blur=style['rotor_blur'];step=view['blur_step_deg']
main=frames('main');tail=frames('tail')
def streak(src,lead,trail_deg,lead_opacity,trail_opacity):
    acc=np.zeros_like(next(iter(src.values())))
    for j in range(trail_deg//step,0,-1):  # oldest first, the leading pose ends on top
        acc=over(acc,src[(lead-j*step)%90],trail_opacity*(1-j*step/trail_deg))
    return over(acc,src[lead%90],lead_opacity)
outputs={}
for k in range(4):
    lead=(view['parked_rotor_yaw_deg']+k*blur['frame_step_deg'])//step*step
    # Two exposures like the existing frames: four dark leading blades and four lighter ghosts between them.
    ghost=streak(main,lead+blur['ghost_offset_deg'],blur['trail_deg'],blur['lead_opacity'],blur['trail_opacity'])
    outputs[f'{k+1}Fly']=unpremul(over(ghost*blur['ghost_opacity'],streak(main,lead,blur['trail_deg'],blur['lead_opacity'],blur['trail_opacity']),1))
mean=sum(tail.values())/len(tail);mean[:,:,:]*=min(1/max(mean[:,:,3].max(),1e-6),blur['tail_alpha_gain'])
disc=ndimage.binary_fill_holes(mean[:,:,3]>.02);rim=disc&~ndimage.binary_erosion(disc,iterations=blur['tail_rim_px'])
ring=np.zeros_like(mean);ring[rim,:3]=np.array(blur['tail_rim_rgb'])/255*blur['tail_rim_opacity'];ring[rim,3]=blur['tail_rim_opacity']
outputs['WingFly']=unpremul(over(mean,ring,1))

base=layer('base');door=layer('door_front');closed=layer('door_closed');park=layer('wing_park')
outputs['Base']=outlined(base)
outputs['DoorFront']=plain(door)
d=np.asarray(door)[:,:,3]>127;r=W*2;yy,xx=np.mgrid[-r:r+1,-r:r+1];grown=ndimage.binary_dilation(d,xx**2+yy**2<=r*r)
outline=np.zeros(d.shape+(4,),np.uint8);outline[:,:,3]=grown*255;outputs['DoorOutline']=plain(Image.fromarray(outline,'RGBA'))
outputs['WingPark']=outlined(park)
ui=Image.new('RGBA',(N,N));ui.alpha_composite(outputs['Base']);ui.alpha_composite(plain(closed));ui.alpha_composite(outputs['WingPark']);outputs['UI']=ui
for name,im in outputs.items():
    assert im.size==(N,N);save(im,TEX/f'HD_MH60M_{name}.png')

# Reviews: old vs new per layer, and the in-game flight stack (door closed / open).
def on(im,bg):
    b=Image.new('RGBA',im.size,bg+(255,));b.alpha_composite(im);return b
def stack(get,door_shift):
    shift=round(view['door_slide_cells']*N/view['draw_size_cells'])*door_shift;c=Image.new('RGBA',(N,N))
    dl=Image.new('RGBA',(N,N));dl.paste(get('DoorOutline'),(shift,0));df=Image.new('RGBA',(N,N));df.paste(get('DoorFront'),(shift,0))
    for im in (dl,get('Base'),df,get('1Fly'),get('WingFly')):c.alpha_composite(im)
    return c
old=lambda n:Image.open(existing/f'HD_MH60M_{n}.png').convert('RGBA');new=lambda n:outputs[n]
names=['Base','DoorFront','DoorOutline','WingPark','UI','1Fly','2Fly','3Fly','4Fly','WingFly']
cell=420;sheet=Image.new('RGB',(cell*4,cell*(len(names)//2+2)+40),(70,74,78));draw=ImageDraw.Draw(sheet)
for x,t in enumerate(['EXISTING','NEW','EXISTING','NEW']):draw.text((x*cell+10,8),t,font=font(20),fill='white')
for i,n in enumerate(names):
    row,col=divmod(i,2);bg=(200,200,200) if n not in('DoorOutline',) else (120,140,110)
    for j,im in enumerate((old(n),new(n))):
        sheet.paste(on(im,bg).resize((cell-6,cell-6),Image.LANCZOS),(col*2*cell+j*cell+3,40+row*cell+3));draw.text((col*2*cell+j*cell+10,44+row*cell),n,font=font(16),fill='black')
row=len(names)//2
for j,(label,get,shift) in enumerate([('existing closed',old,1),('new closed',new,1),('existing open',old,0),('new open',new,0)]):
    sheet.paste(on(stack(get,shift),(120,140,110)).resize((cell-6,cell-6),Image.LANCZOS),(j*cell+3,40+row*cell+3));draw.text((j*cell+10,44+row*cell),'in-game stack, '+label,font=font(16),fill='white')
save(sheet,OUT/'compare_existing.png')
big=Image.new('RGB',(2*N,N),(120,140,110))
for j,get in enumerate((old,new)):big.paste(on(stack(get,1),(120,140,110)).convert('RGB'),(j*N,0))
save(big,OUT/'compare_stack_1024.png')
small=Image.new('RGB',(2*256+30,256),(120,140,110))
for j,get in enumerate((old,new)):im=resize_linear(stack(get,1),256);small.paste(im,(j*286,0),im)
save(small,OUT/'compare_stack_256.png')
if '--install' in sys.argv:
    for name in outputs:shutil.copyfile(TEX/f'HD_MH60M_{name}.png',existing/f'HD_MH60M_{name}.png')
print('MH60_PACKAGE_PASS',sorted(outputs),'installed' if '--install' in sys.argv else 'not installed')
