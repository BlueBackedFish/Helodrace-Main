import json,sys,os
from PIL import Image,ImageDraw
W=os.path.dirname(os.path.abspath(__file__)); K=W+'/work'
m=json.load(open('ArtSource/FullTextures/Weapons/ModularGraph/HiPower/manifest.json',encoding='utf-8')); c=json.load(open(K+'/wog_map.json',encoding='utf-8'))
cw,ch=m['canvas_px']; order=c['trace']['draw_order']; print(order)
def comp(ids,mv={}):
    im=Image.new('RGBA',(cw,ch),(150,155,150,255))
    for i in ids:
        p=m['parts'].get(i)
        if not p: continue
        t=Image.open('ArtSource/FullTextures/Weapons/ModularGraph/HiPower/'+p['file']).convert('RGBA'); dx,dy=mv.get(i,(0,0))
        l=Image.new('RGBA',(cw,ch)); l.paste(t,(round(p['x'])+dx,round(p['y'])+dy)); im=Image.alpha_composite(im,l)
    return im
full=comp(order)
sl=[i for i in order if i.rsplit('_',1)[-1] in('slide',) or i.endswith('slide_inner')]
back=comp(order,{i:(-101,0) for i in sl})
z=2; out=[full.resize((cw*z,ch*z),0),back.resize((cw*z,ch*z),0)]
S=Image.new('RGBA',(cw*z*2,ch*z)); S.paste(out[0],(0,0)); S.paste(out[1],(cw*z,0)); S.save(W+'/asm.png')
P=Image.new('RGBA',(cw*4,ch*((len(order)+3)//4)),(150,155,150,255)); d=ImageDraw.Draw(P)
for n,i in enumerate(order):
    x,y=(n%4)*cw,(n//4)*ch; P.paste(comp([i]),(x,y)); d.text((x+8,y+6),i,fill='yellow')
P.save(W+'/parts.png'); print(P.size)
