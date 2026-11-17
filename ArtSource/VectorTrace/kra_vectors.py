"""Read Krita (.kra) vector shape layers and rasterise them, keeping which shape owns every pixel.

Krita stores each vector ("shape") layer as an SVG: flat-filled path / rect / ellipse elements with
matrix transforms. This reader supports exactly what the hand-traced sprites use (M L H V C Q Z paths,
rect, ellipse, fill / stroke colours, layer visibility and opacity, nested group layers).
"""
from pathlib import Path
import math,re,zipfile
import numpy as np
from PIL import Image,ImageDraw

def _matrix(tf):
    if not tf:return np.eye(3)
    a,b,c,d,e,f=map(float,re.split(r'[ ,]+',re.match(r'matrix\(([^)]*)\)',tf).group(1).strip()))
    return np.array([[a,c,e],[b,d,f],[0,0,1]])

def _path_polys(d,steps=12):
    toks=re.findall(r'[MLCQZHVmlcqzhv]|-?\d*\.?\d+(?:e-?\d+)?',d);i=0;polys=[];cur=[];pos=np.zeros(2);start=pos;cmd=None
    def num():
        nonlocal i;v=float(toks[i]);i+=1;return v
    while i<len(toks):
        if re.match(r'[A-Za-z]',toks[i]):cmd=toks[i];i+=1
        if cmd in 'Zz':
            if cur:polys.append(cur);cur=[];pos=start
            continue
        if cmd=='M':
            if cur:polys.append(cur)
            pos=np.array([num(),num()]);start=pos;cur=[tuple(pos)];cmd='L'
        elif cmd=='L':pos=np.array([num(),num()]);cur.append(tuple(pos))
        elif cmd=='H':pos=np.array([num(),pos[1]]);cur.append(tuple(pos))
        elif cmd=='V':pos=np.array([pos[0],num()]);cur.append(tuple(pos))
        elif cmd=='C':
            p1,p2,p3=(np.array([num(),num()]) for _ in range(3))
            for s in np.linspace(0,1,steps+1)[1:]:cur.append(tuple((1-s)**3*pos+3*(1-s)**2*s*p1+3*(1-s)*s*s*p2+s**3*p3))
            pos=p3
        elif cmd=='Q':
            p1,p2=(np.array([num(),num()]) for _ in range(2))
            for s in np.linspace(0,1,steps+1)[1:]:cur.append(tuple((1-s)**2*pos+2*(1-s)*s*p1+s*s*p2))
            pos=p2
        else:raise ValueError('unsupported path command '+cmd)
    if cur:polys.append(cur)
    return polys

def parse_svg(text):
    """Shapes in drawing order: dict(id, tag, fill, stroke, stroke_width, polys (canvas px), nodes)."""
    vb=float(re.search(r'viewBox="0 0 ([\d.]+)',text).group(1));out=[]
    for tag,attrs in re.findall(r'<(path|rect|ellipse)\b([^>]*)/?>',text):
        g=lambda k:(re.search(r'(?<![-\w:])'+k+r'="([^"]*)"',attrs) or [None,None])[1]
        M=_matrix(g('transform'));nodes=0
        if tag=='path':polys=_path_polys(g('d'));nodes=len(re.findall(r'[MLCQHV]',g('d')))
        elif tag=='rect':
            x,y,w,h=(float(g(k) or 0) for k in('x','y','width','height'));polys=[[(x,y),(x+w,y),(x+w,y+h),(x,y+h)]];nodes=4
        else:
            cx,cy,rx,ry=(float(g(k) or 0) for k in('cx','cy','rx','ry'));polys=[[(cx+rx*math.cos(a),cy+ry*math.sin(a)) for a in np.linspace(0,2*math.pi,64,endpoint=False)]];nodes=4
        polys=[[tuple((M@np.array([x,y,1]))[:2]) for x,y in p] for p in polys]
        fill=g('fill');stroke=g('stroke') if (g('stroke-opacity') or '1')!='0' else None
        out.append(dict(id=g('id'),tag=tag,fill=None if fill in(None,'none') else fill,stroke=stroke,stroke_width=float(g('stroke-width') or 0),
            polys=polys,nodes=nodes,units_per_px=None))
    return vb,out

def load(kra):
    """Layer tree of a .kra: list of dict(name, kind, visible, opacity, children | shapes, viewbox)."""
    z=zipfile.ZipFile(kra);doc=z.read('maindoc.xml').decode('utf-8');image=re.search(r'<IMAGE [^>]*>',doc).group(0)
    width=int(re.search(r'width="(\d+)"',image).group(1));root=re.search(r'<IMAGE [^>]*name="([^"]*)"',doc).group(1)
    stack=[[]];out=stack[0]
    for m in re.finditer(r'<layer\s([^>]*?)(/?)>|</layers>',doc):
        if m.group(0)=='</layers>':
            if len(stack)>1:stack.pop()
            continue
        a=m.group(1);g=lambda k:(re.search(r'\b'+k+r'="([^"]*)"',a) or [None,None])[1]
        kind=g('nodetype');L=dict(name=g('name'),kind=kind,file=g('filename'),visible=g('visible')=='1',opacity=int(g('opacity') or 255))
        if kind=='shapelayer':
            vb,shapes=parse_svg(z.read(f'{root}/layers/{g("filename")}.shapelayer/content.svg').decode('utf-8'))
            k=width/vb
            for s in shapes:s['polys']=[[(x*k,y*k) for x,y in p] for p in s['polys']]
            L['shapes']=shapes
        stack[-1].append(L)
        if kind=='grouplayer' and m.group(2)!='/':L['children']=[];stack.append(L['children'])
    return dict(width=width,layers=out)

def walk(layers,path=()):
    for L in layers:
        yield path,L
        if 'children' in L:yield from walk(L['children'],path+(L['name'],))

def rasterise(shapes,size,scale=1.0,ss=4):
    """RGBA (anti-aliased) and a shape-label map (-1 = empty; later shapes win) at size*scale."""
    n=int(round(size*scale));big=Image.new('RGBA',(n*ss,n*ss));d=ImageDraw.Draw(big)
    lab=Image.new('I',(n,n),-1);dl=ImageDraw.Draw(lab)
    for i,s in enumerate(shapes):
        for p in s['polys']:
            if len(p)<2:continue
            if s['fill'] and len(p)>2:
                d.polygon([(x*scale*ss,y*scale*ss) for x,y in p],fill=s['fill']);dl.polygon([(x*scale,y*scale) for x,y in p],fill=i)
            elif s['stroke']:
                w=max(1,int(round(s['stroke_width']*scale*ss)));d.line([(x*scale*ss,y*scale*ss) for x,y in p],fill=s['stroke'],width=w)
                dl.line([(x*scale,y*scale) for x,y in p],fill=i,width=max(1,int(round(s['stroke_width']*scale))))
    return big.resize((n,n),Image.LANCZOS),np.asarray(lab,dtype=np.int32)

if __name__=='__main__':
    import sys
    tree=load(sys.argv[1])
    for path,L in walk(tree['layers']):
        print('  '*len(path)+f"{L['kind']} {L['name']!r} file={L['file']} vis={L['visible']} op={L['opacity']}"+(f" shapes={len(L['shapes'])}" if 'shapes' in L else ''))
