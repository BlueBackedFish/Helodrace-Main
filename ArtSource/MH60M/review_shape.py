"""Base layer review: existing vs new (outlined, 1024) and the existing silhouette edge drawn over the new one."""
from pathlib import Path
import json,sys
import numpy as np
from PIL import Image,ImageDraw
from scipy import ndimage
ROOT=Path(__file__).resolve().parent;REPO=ROOT.parents[1]
sys.path.insert(0,str(ROOT.parent/'VehiclePipeline'));from images import resize_linear,font
from outline_review import black_outline
style=json.loads((ROOT/'style.json').read_text());N=style['view']['canvas'];W=style['view']['outline_pixels_1024']
existing=REPO/json.loads((ROOT/'source.json').read_text())['existing_textures']
old=Image.open(existing/'HD_MH60M_Base.png').convert('RGBA');master=Image.open(ROOT/'output/layers/base.png')
new=resize_linear(black_outline(master,W*master.width/N),N)
def on(im):
    b=Image.new('RGBA',im.size,(200,200,200,255));b.alpha_composite(im);return b
o=np.asarray(old)[:,:,3]>128;edge=o&~ndimage.binary_erosion(o,iterations=2)
ov=np.asarray(on(new)).copy();ov[edge]=(255,0,0,255)
crop=(30,330,850,670);out=Image.new('RGB',(1640,770),(70,74,78));d=ImageDraw.Draw(out)
out.paste(on(old).convert('RGB').crop(crop),(0,30));out.paste(on(new).convert('RGB').crop(crop),(820,30));out.paste(Image.fromarray(ov).convert('RGB').crop(crop),(410,400))
for x,y,t in ((8,6,'existing'),(828,6,'new'),(418,376,'red = existing silhouette edge over new')):d.text((x,y),t,font=font(18),fill='white')
out.save(ROOT/'output/review_shape.png');print('MH60_REVIEW_SHAPE')
