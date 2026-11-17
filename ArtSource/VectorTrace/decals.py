"""Panel decals from the base-colour texture, as straight-edged UV polygons the mesh can be cut along.

User rule (2026-11-17): the hand trace drew the grey top panels and the exhaust grille by following the
model's decals; the model has no geometry there, so the mesh is cut along the decal outlines and only those
cut faces are grey. Pure numpy (+ contourpy, scipy): used inside Blender by paint_model.py.

regions(lum, paint, params) -> list of dict(polygon (UV, CCW), pieces [convex UV polygons], area_px)   [scipy, contourpy]
split_polygon(poly_uv, pieces) -> [(polygon_uv, is_decal)]                                     [numpy only: Blender]

  python ArtSource/VectorTrace/decals.py <job.json> <pass_dir> <out decals.json>
writes the decal pieces per texture file (paint albedo from the visible pixels of the albedo pass).
"""
import numpy as np

DEFAULTS=dict(decal_tolerance=7,decal_close_px=0,decal_open_px=1,decal_min_area_px=300,decal_min_thickness_px=5,
    decal_min_solidity=0.6,decal_simplify_px=1.5,decal_convex_solidity=0.9,glass_below=8,
    # light gaps <= decal_gap_px are filled only inside stripe patterns (a neighbouring dark run <= decal_stripe_px):
    # grilles become one area, seams between solid panels stay open (UH-60M: seam L2-D1-L2 between 100 px panels,
    # grille L2/D3 repeating)
    decal_gap_px=2,decal_stripe_px=5,
    # darkness bands are separate regions (very dark vent opening vs grey panel); upper bound None = paint - tolerance
    decal_bands=[[8,15],[15,None],['light',256]],decal_light_tolerance=12,
    # slats: inside bright decal panels, thin repeating lines of another level (<= slat_max_px wide, differing by
    # > slat_step) are cut as separate dark slats, grown by slat_grow_px (hand louvre: #464646 bars on #6d6d6d)
    slat_bands=['light'],slat_max_px=3,slat_step=6,slat_grow_px=1,slat_min_area_px=60,slat_min_length_px=12,
    # grilles: where stripe gaps were filled densely (colour texture) or where the normal map has dense relief
    # stripes (UH-60M exhaust louvres exist only in the normal map) -> own regions, band 'grille'
    grille_zone_close=3,normal_relief=24,normal_gap_px=6,normal_stripe_px=6,normal_open_px=2,
    # 'as': 'tones' override: split the region into `levels` texture tone levels (wheel: tyre / rim / hub)
    tone_min_area_px=40,tone_min_thickness_px=2,tone_smooth_px=5,
    # 'light' = brighter than paint + decal_light_tolerance (UH-60M cabin louvre panel, lum 51/64 stripes)
    # per-model exceptions: [{"uv":[u,v],"as":"paint","reason":...}] turns the region under the UV point back to paint
    decal_overrides=[])

def _fill_stripe_gaps(m,gap,stripe):
    """Fill short light runs that sit inside a stripe pattern, row-wise and column-wise."""
    out=m.copy()
    for arr,res in ((m,out),(m.T,out.T)):
        for r in range(arr.shape[0]):
            line=arr[r];idx=np.flatnonzero(np.diff(line.astype(np.int8)))+1;starts=np.r_[0,idx];ends=np.r_[idx,len(line)]
            vals=line[starts];lens=ends-starts
            for k in range(1,len(starts)-1):
                if not vals[k] and lens[k]<=gap and vals[k-1] and vals[k+1] and min(lens[k-1],lens[k+1])<=stripe:res[r,starts[k]:ends[k]]=True
    return out

def _area(p):
    x,y=np.asarray(p).T;return 0.5*(np.dot(x,np.roll(y,-1))-np.dot(y,np.roll(x,-1)))

def _dp(points,tol):
    pts=np.asarray(points,float)
    if len(pts)<4:return pts
    def rec(p):
        if len(p)<3:return p
        a,b=p[0],p[-1];ab=b-a;L=np.hypot(*ab);q=p-a
        d=np.abs(ab[0]*q[:,1]-ab[1]*q[:,0])/L if L>0 else np.hypot(*q.T)
        i=int(np.argmax(d))
        return np.vstack([rec(p[:i+1])[:-1],rec(p[i:])]) if d[i]>tol else np.vstack([a,b])
    far=int(np.argmax(np.hypot(*(pts-pts[0]).T)))
    return np.vstack([rec(pts[:far+1])[:-1],rec(np.vstack([pts[far:],pts[:1]]))[:-1]])

def _hull(p):
    p=sorted(map(tuple,np.asarray(p)));
    def half(pts):
        h=[]
        for q in pts:
            while len(h)>=2 and (h[-1][0]-h[-2][0])*(q[1]-h[-2][1])-(h[-1][1]-h[-2][1])*(q[0]-h[-2][0])<=0:h.pop()
            h.append(q)
        return h
    lo=half(p);hi=half(p[::-1]);return np.array(lo[:-1]+hi[:-1])

def _ear_clip(poly):
    """Triangulate a simple CCW polygon."""
    v=[tuple(q) for q in poly];tris=[];guard=0
    def inside(p,a,b,c):
        d=lambda u,w,x:(w[0]-u[0])*(x[1]-u[1])-(w[1]-u[1])*(x[0]-u[0])
        return d(a,b,p)>=0 and d(b,c,p)>=0 and d(c,a,p)>=0
    while len(v)>3 and guard<10000:
        guard+=1;n=len(v);done=False
        for i in range(n):
            a,b,c=v[i-1],v[i],v[(i+1)%n]
            if (b[0]-a[0])*(c[1]-a[1])-(b[1]-a[1])*(c[0]-a[0])<=1e-12:continue
            if any(inside(p,a,b,c) for p in v if p not in(a,b,c)):continue
            tris.append(np.array([a,b,c]));del v[i];done=True;break
        if not done:break
    if len(v)==3:tris.append(np.array(v))
    return tris

def regions(lum,paint,params=None,normal=None):
    """lum: texture luminance (rows bottom-up as Blender stores pixels, 0-255). normal: optional normal map RGB
    (same orientation) for relief-only grilles. Earlier regions win where they overlap (grilles first)."""
    import contourpy
    from scipy import ndimage
    t={**DEFAULTS,**(params or {})};h,w=lum.shape;out=[];keep=np.zeros(lum.shape,bool)
    if normal is not None:
        r=normal.astype(float);relief=(np.abs(r[...,0]-128)>t['normal_relief'])|(np.abs(r[...,1]-128)>t['normal_relief'])
        g=_fill_stripe_gaps(relief,t['normal_gap_px'],t['normal_stripe_px'])
        g=ndimage.binary_opening(g,iterations=t['normal_open_px'])  # single seam lines vanish, filled stripe fields stay
        out+=_band_regions(g,t,h,w,keep,('grille',None))
    for lo,hi in t['decal_bands']:
        if lo=='light':lo=paint+t['decal_light_tolerance']
        else:hi=paint-t['decal_tolerance'] if hi is None else min(hi,paint-t['decal_tolerance'])
        raw=(lum>=lo)&(lum<hi);m=raw
        if t['decal_gap_px']:
            m=_fill_stripe_gaps(raw,t['decal_gap_px'],t['decal_stripe_px'])
            zone=ndimage.binary_closing(m&~raw,iterations=t['grille_zone_close'])&m
            zone=ndimage.binary_opening(zone,iterations=1)
            out+=_band_regions(zone,t,h,w,keep,('grille',None));m=m&~zone
        if t['decal_close_px']:m=ndimage.binary_closing(m,iterations=t['decal_close_px'])
        if t['decal_open_px']:m=ndimage.binary_opening(m,iterations=t['decal_open_px'])
        found=_band_regions(m,t,h,w,keep,(lo,hi))
        if 'light' in t['slat_bands'] and lo==paint+t['decal_light_tolerance']:
            for r in found:out+=_slats(lum,r,t,h,w)
        out+=found
    return out,keep

def _slats(lum,region,t,h,w):
    """Thin repeating lines of another level inside a bright decal panel, as separate 'slat' regions."""
    from scipy import ndimage
    import contourpy
    (y0,x0),inside=region['mask'];sub=lum[y0:y0+inside.shape[0],x0:x0+inside.shape[1]]
    if inside.sum()<50:return []
    level=np.median(sub[inside]);other=inside&(np.abs(sub-level)>t['slat_step'])
    best=None
    for axis in (0,1):  # slats run along one direction: long along it, thin across it (dividers dropped)
        along=np.ones((1,t['slat_min_length_px'])) if axis==1 else np.ones((t['slat_min_length_px'],1))
        across=np.ones((t['slat_max_px']+1,1)) if axis==1 else np.ones((1,t['slat_max_px']+1))
        lines=ndimage.binary_opening(other,structure=along)&~ndimage.binary_opening(other,structure=across)
        if best is None or lines.sum()>best[1].sum():best=(axis,lines)
    axis,thin=best
    if t['slat_grow_px']:
        grow=np.ones((2*t['slat_grow_px']+1,1)) if axis==1 else np.ones((1,2*t['slat_grow_px']+1))
        thin=ndimage.binary_dilation(thin,structure=grow)&inside
    lab,n=ndimage.label(thin);out=[]
    for i in range(1,n+1):
        r=lab==i
        if r.sum()<t['slat_min_area_px']:continue
        gen=contourpy.contour_generator(z=np.pad(r.astype(float),1),line_type='Separate')
        rings=sorted(gen.lines(0.5),key=lambda q:-abs(_area(q)))
        if not rings:continue
        ring=_dp(np.asarray(rings[0])-1+np.array([x0,y0]),t['decal_simplify_px'])
        if len(ring)<3:continue
        if _area(ring)<0:ring=ring[::-1]
        uv=lambda p:np.stack([(p[:,0]+0.5)/w,(p[:,1]+0.5)/h],1)
        hull=_hull(ring);sol=_area(ring)/max(_area(hull),1e-9)
        pieces=[uv(hull)] if sol>=t['decal_convex_solidity'] else [uv(tri) for tri in _ear_clip(ring)]
        out.append(dict(polygon=uv(ring),pieces=pieces,area_px=int(r.sum()),solidity=float(sol),band=['slat',None]))
    return out

def mark_region(rgb,uv,colour,tol,t,h,w,window=60):
    """Small texture mark under a UV point (pixels within tol of its colour, connected), as a fixed-colour region."""
    from scipy import ndimage
    x=int(uv[0]*w);y=int(uv[1]*h);x0,y0=max(0,x-window),max(0,y-window);sub=rgb[y0:y+window,x0:x+window].astype(float)
    ref=rgb[y,x].astype(float);m=np.abs(sub-ref).max(2)<=tol;lab,_=ndimage.label(m);k=lab[y-y0,x-x0]
    if k==0:return []
    full=np.zeros((h,w),bool);full[y0:y0+sub.shape[0],x0:x0+sub.shape[1]]=lab==k
    tt={**t,'decal_min_area_px':1,'decal_min_thickness_px':0,'decal_min_solidity':0.0,'decal_simplify_px':0.5}
    return _band_regions(full,tt,h,w,np.zeros((h,w),bool),('colour',colour))

def box_marks(lum,box,paint,colour,t,h,w,grow=1,max_area=400):
    """All small dark marks inside a texture box (top-down px) as fixed-colour regions (door window corners)."""
    from scipy import ndimage
    x0,y0t,x1,y1t=box;y0,y1=h-y1t,h-y0t  # to bottom-up rows
    m=np.zeros((h,w),bool);sub=lum[y0:y1,x0:x1];m[y0:y1,x0:x1]=(sub<paint-t['decal_tolerance'])&(sub>=t['glass_below'])
    lab,n=ndimage.label(m);area=np.bincount(lab.ravel());keep=np.isin(lab,[i for i in range(1,n+1) if area[i]<=max_area])
    if grow:keep=ndimage.binary_dilation(keep,iterations=grow)
    tt={**t,'decal_min_area_px':2,'decal_min_thickness_px':0,'decal_min_solidity':0.0,'decal_simplify_px':0.5}
    return _band_regions(keep,tt,h,w,np.zeros((h,w),bool),('colour',colour))

def hue_marks(rgb,box,colour,t,h,w,min_warm=12,min_lum=60,grow=0):
    """Warm (yellow/olive) thin marks inside a texture box (top-down px) as fixed-colour regions (blade stripes)."""
    from scipy import ndimage
    x0,y0t,x1,y1t=box;y0,y1=h-y1t,h-y0t
    sub=rgb[y0:y1,x0:x1].astype(float);lum=0.2126*sub[...,0]+0.7152*sub[...,1]+0.0722*sub[...,2]
    m=np.zeros((h,w),bool);m[y0:y1,x0:x1]=((sub[...,0]-sub[...,2])>=min_warm)&(lum>=min_lum)
    if grow:m=ndimage.binary_dilation(m,iterations=grow)
    tt={**t,'decal_min_area_px':2,'decal_min_thickness_px':0,'decal_min_solidity':0.0,'decal_simplify_px':0.5}
    return _band_regions(m,tt,h,w,np.zeros((h,w),bool),('colour',colour))

def tone_regions(lum,region,levels,t,h,w):
    """Split one decal region into texture tone levels (darkest = level 0)."""
    from scipy import ndimage
    (y0,x0),inside=region['mask'];sub=ndimage.median_filter(lum[y0:y0+inside.shape[0],x0:x0+inside.shape[1]],size=t['tone_smooth_px']);v=sub[inside]
    c=np.quantile(v,np.linspace(0,1,levels+2)[1:-1])
    for _ in range(20):
        lab=np.abs(v[:,None]-c[None]).argmin(1);c=np.array([v[lab==k].mean() if (lab==k).any() else c[k] for k in range(levels)])
    order=np.argsort(c);level=np.full(sub.shape,-1);level[inside]=np.argsort(order)[np.abs(v[:,None]-c[None]).argmin(1)]
    tt={**t,'decal_min_area_px':t['tone_min_area_px'],'decal_min_thickness_px':t['tone_min_thickness_px'],'decal_min_solidity':0.0}
    out=[]
    for k in range(levels-1,-1,-1):  # lighter (inner hub) levels claim first
        m=np.zeros(lum.shape,bool);m[y0:y0+inside.shape[0],x0:x0+inside.shape[1]]=ndimage.binary_opening(level==k,iterations=1)
        out+=_band_regions(m,tt,h,w,np.zeros(lum.shape,bool),('tone',k))
    return out+[dict(region,band=['tone',0])]  # the whole region underneath: leftovers read as the darkest tone

def _band_regions(m,t,h,w,keep,band):
    import contourpy
    from scipy import ndimage
    lab,n=ndimage.label(m);out=[]
    area=np.bincount(lab.ravel())
    for i in range(1,n+1):
        if area[i]<t['decal_min_area_px']:continue
        r=lab==i;sl=ndimage.find_objects((lab==i).astype(int))[0];sub=r[sl]
        per=(sub[:-1]!=sub[1:]).sum()+(sub[:,:-1]!=sub[:,1:]).sum()+2*sub[0].sum()+2*sub[:,0].sum()
        if 2*area[i]/max(per,1)<t['decal_min_thickness_px']:continue
        gen=contourpy.contour_generator(z=np.pad(sub.astype(float),1),line_type='Separate')
        rings=sorted(gen.lines(0.5),key=lambda q:-abs(_area(q)))
        if not rings:continue
        ring=np.asarray(rings[0])-1+np.array([sl[1].start,sl[0].start])  # (x=col,y=row) in texture px
        ring=_dp(ring,t['decal_simplify_px'])
        if len(ring)<3:continue
        if _area(ring)<0:ring=ring[::-1]
        hull=_hull(ring);solidity=_area(ring)/max(_area(hull),1e-9)
        if solidity<t['decal_min_solidity']:continue
        uv=lambda p:np.stack([(p[:,0]+0.5)/w,(p[:,1]+0.5)/h],1)
        pieces=[uv(hull)] if solidity>=t['decal_convex_solidity'] else [uv(tri) for tri in _ear_clip(ring)]
        out.append(dict(polygon=uv(ring),pieces=pieces,area_px=int(area[i]),solidity=float(solidity),band=list(band),mask=((sl[0].start,sl[1].start),sub)));keep|=r
    return out

def _inside(pt,poly):
    x,y=pt;c=False;p=np.asarray(poly)
    for (x1,y1),(x2,y2) in zip(p,np.roll(p,-1,0)):
        if (y1>y)!=(y2>y) and x<(x2-x1)*(y-y1)/(y2-y1)+x1:c=not c
    return c

def _clip(poly,a,b):
    """Keep the part of poly left of the directed line a->b (Sutherland-Hodgman step)."""
    out=[];n=len(poly)
    if n==0:return out
    side=lambda p:(b[0]-a[0])*(p[1]-a[1])-(b[1]-a[1])*(p[0]-a[0])
    for i in range(n):
        p,q=poly[i],poly[(i+1)%n];sp,sq=side(p),side(q)
        if sp>=0:out.append(p)
        if (sp>=0)!=(sq>=0):
            s=sp/(sp-sq);out.append((p[0]+s*(q[0]-p[0]),p[1]+s*(q[1]-p[1])))
    return out

def _bbox(p):a=np.asarray(p);return a.min(0),a.max(0)

def split_polygon(poly,pieces,eps=1e-12,labels=None):
    """Split a CCW UV polygon by convex CCW pieces: [(part, label)] covering the polygon exactly.
    label is False outside every piece, else True (or labels[k] of the piece when labels is given)."""
    parts=[([tuple(q) for q in poly],False)];lo0,hi0=_bbox(poly)
    for k_,piece in enumerate(pieces):
        lo,hi=_bbox(piece)
        if (lo>hi0).any() or (hi<lo0).any():continue
        nxt=[]
        for p,dec in parts:
            if dec:nxt.append((p,dec));continue
            rem=p;outs=[]
            for k in range(len(piece)):
                a,b=tuple(piece[k]),tuple(piece[(k+1)%len(piece)])
                o=_clip(rem,b,a)
                if len(o)>=3 and abs(_area(o))>eps:outs.append(o)
                rem=_clip(rem,a,b)
                if len(rem)<3:break
            if len(rem)>=3 and abs(_area(rem))>eps:
                nxt+= [(o,False) for o in outs]+[(rem,True if labels is None else labels[k_])]
            else:nxt.append((p,False))
        parts=nxt
    return parts

if __name__=='__main__':
    import sys,json
    from pathlib import Path
    from PIL import Image
    sys.path.insert(0,str(Path(__file__).resolve().parent));import rules
    job=json.loads(Path(sys.argv[1]).read_text(encoding='utf-8'));P=Path(sys.argv[2])
    fid=np.load(P/'face_id.npy');alb=np.load(P/'albedo.npy')
    srgb=lambda c:np.where(c<=0.0031308,12.92*c,1.055*np.clip(c,0,None)**(1/2.4)-0.055)
    al=(0.2126*srgb(alb[...,0])+0.7152*srgb(alb[...,1])+0.0722*srgb(alb[...,2]))*255
    paint=rules.paint_albedo(al[fid>=0]);params={**job.get('paint',{})};out={}
    for path in job.get('decal_textures',[]):
        im=np.asarray(Image.open(path).convert('RGB')).astype(float)[::-1]  # bottom-up like Blender pixels
        L=0.2126*im[...,0]+0.7152*im[...,1]+0.0722*im[...,2]
        npath=job.get('decal_normals',{}).get(Path(path).name);nrm=np.asarray(Image.open(npath).convert('RGB'))[::-1] if npath else None
        regs,_=regions(L,paint,params,normal=nrm);dropped=[];tones=[];tt={**DEFAULTS,**params}
        for ov in tt['decal_overrides']:
            if ov.get('as') not in ('paint','tones'):continue
            hit=[k for k,r in enumerate(regs) if _inside(ov['uv'],r['polygon']) and r['band'][0]!='grille']
            if ov.get('as')=='paint':dropped+=[dict(ov,region_area_px=regs[k]['area_px']) for k in hit];regs=[r for k,r in enumerate(regs) if k not in hit]
            elif ov.get('as')=='tones':
                for k in hit:tones+=tone_regions(L,regs[k],ov.get('levels',3),tt,*L.shape)
                dropped+=[dict(ov,region_area_px=regs[k]['area_px']) for k in hit];regs=[r for k,r in enumerate(regs) if k not in hit]
        marks=[]
        apath=job.get('decal_alpha',{}).get(Path(path).name)
        if apath:  # alpha cut-outs (material alpha = colour > 0.5): the hand trace drew these holes as dark squares
            A=np.asarray(Image.open(apath['texture']).convert('RGB')).astype(float)[::-1].mean(2)
            at={**tt,'decal_min_area_px':apath.get('min_area_px',20),'decal_min_thickness_px':0,'decal_min_solidity':0.0,'decal_simplify_px':0.5}
            marks+=_band_regions(A<128,at,*L.shape,np.zeros(L.shape,bool),('colour',apath['colour']))
        for ov in tt['decal_overrides']:
            if ov.get('as')=='colour':marks+=mark_region(im,ov['uv'],ov['colour'],ov.get('tolerance',24),tt,*L.shape)
            if ov.get('as')=='hue_marks':marks+=hue_marks(im,ov['box'],ov['colour'],tt,*L.shape,min_warm=ov.get('min_warm',12),min_lum=ov.get('min_lum',60),grow=ov.get('grow_px',0))
            if ov.get('as')=='marks':marks+=box_marks(L,ov['box'],paint,ov['colour'],tt,*L.shape,grow=ov.get('grow_px',1),max_area=ov.get('max_area_px',400))
        regs=marks+tones+regs  # marks and tone levels claim their area first
        out[Path(path).name]=dict(regions=len(regs),pieces=[np.asarray(pc).round(6).tolist() for r in regs for pc in r['pieces']],
            piece_region=[i for i,r in enumerate(regs) for _ in r['pieces']],
            polygons=[np.asarray(r['polygon']).round(6).tolist() for r in regs],bands=[r['band'] for r in regs],overridden=dropped)
    Path(sys.argv[3]).write_text(json.dumps(dict(paint_albedo_lum=paint,params={k:params.get(k,v) for k,v in DEFAULTS.items()},textures=out)),encoding='utf-8')
    print('DECALS',{k:v['regions'] for k,v in out.items()},'paint',paint)
