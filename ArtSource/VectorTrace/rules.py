"""Colour rules measured from the hand-traced HD_MH60M (see README.md). Pure numpy: used by the 2D tracer
(trace.py) and inside Blender by the 3D painter (paint_model.py).

Input per region: median albedo luminance (sRGB 0-255, unlit base colour), median height (m), area, and
the region adjacency (pairs + shared border length). Output: one hex fill per region.
"""
import numpy as np

DEFAULTS=dict(
    glass_below=8,paint_tolerance=7,light_tolerance=15,glass='#1c1c1c',grey='#5e5e5e',grey_light='#7f7f7f',
    grey_decal_light='#6d6d6d',  # bright decals (louvre panel), the hand trace's louvre grey
    slat='#464646',  # louvre slats inside bright decals
    # decal colours by type (user 2026-11-17: not every decal the same grey); hand-trace fills
    vent='#353535',grille='#756e68',tones=['#353535','#4f4f4f','#474747'],
    # touching decals that end up the same colour step apart along this grey ladder (hand-trace greys)
    grey_palette=['#353535','#3c3c3c','#464646','#4f4f4f','#585858','#5e5e5e','#676767','#6d6d6d','#757575','#7f7f7f'],
    decal_contrast=True,
    # tan brightness vs height / roof height (isotonic fit of the hand trace), stepwise
    tone_by_roof=[[0.0,95.9],[0.45,103.3],[0.65,111.4],[0.82,117.8],[1.0,118.9],[1.017,124.5],[1.045,126.7]],
    # the hand trace's tan fills: the palette the tone snaps to
    tan_palette=['#685c50','#6b5e52','#716356','#736557','#736558','#796a5c','#7a6b5c','#7f6f60','#807061','#827262',
        '#847364','#867462','#867563','#867564','#877665','#8c7a68','#8e7c6a','#917e6b','#96826e'],
    min_contrast=0.0,
    # user rule 2026-11-17: grey only where a decal was cut into the mesh (top panels, exhaust grille);
    # a face whose texture is merely darker than the paint stays tan
    grey_only_decals=True,
    # user rule 2026-11-17: match the surrounding faces first. Each tan region's tone is pulled toward its
    # neighbours' tones (weight harmonise of the neighbour mean), then a band lighter or darker than both the
    # region above and the region below takes their tone (no dark-light-dark stacks on one wall)
    harmonise=0.5,harmonise_iterations=8,sandwich_gap_m=0.05,sandwich_min_step=2.0)

def hex_lum(h):return 0.2126*int(h[1:3],16)+0.7152*int(h[3:5],16)+0.0722*int(h[5:7],16)

def paint_albedo(albedo_lum,weights=None):
    """The paint is the most common albedo (area weighted)."""
    h,e=np.histogram(albedo_lum,bins=128,range=(0,128),weights=weights);return float((e[h.argmax()]+e[h.argmax()+1])/2)

def roof_height(heights,normal_z,weights,percentile=80):
    """Roof = area-weighted 80th percentile height of up-facing visible surface (a histogram peak is fooled by
    one big flat plate such as a stabilator; the curved deck spreads over several heights)."""
    up=(normal_z>0.9)&(weights>0);z=heights[up];w=weights[up];o=np.argsort(z);c=np.cumsum(w[o])
    return float(z[o][np.searchsorted(c,c[-1]*percentile/100)])

def colour_regions(ids,albedo,height,area,pairs,shared,roof,paint,params=None,decal=None):
    """ids/albedo/height/area: per region arrays. pairs: (M,2) touching region ids, shared: (M,) border weight.
    decal: per region False / True (grey) / hex colour, for cut decal faces when the 3D route cut them."""
    t={**DEFAULTS,**(params or {})}
    pal=sorted(t['tan_palette'],key=hex_lum);pal_l=np.array([hex_lum(h) for h in pal]);tone=np.array(t['tone_by_roof'])
    colour={};tan_idx={};area_of=dict(zip(map(int,ids),area));target={};h_of=dict(zip(map(int,ids),height))
    dec=dict(zip(map(int,ids),decal)) if decal is not None else {}
    if t.get('colour_mode')=='albedo':  # parts without paint (rotors): colour straight from texture brightness
        lad=sorted(t['albedo_ladder'],key=lambda x:x[0])
        for i,a in zip(ids,albedo):
            i=int(i);colour[i]=dec[i] if isinstance(dec.get(i),str) else next((c for m_,c in lad if a<m_),lad[-1][1])
        return colour
    for i,a,h in zip(ids,albedo,height):
        i=int(i)
        if dec.get(i):c=dec[i] if isinstance(dec[i],str) else t['grey']
        elif a<t['glass_below']:c=t['glass']
        elif a>paint+t['light_tolerance']:c=t['grey_light']
        elif a<paint-t['paint_tolerance'] and not (t['grey_only_decals'] and decal is not None):c=t['grey']
        else:
            target[i]=tone[max(0,int(np.searchsorted(tone[:,0],h/roof,side='right'))-1),1];c=None
        colour[i]=c
    # neighbour graph between tan regions
    nb={i:{} for i in target}
    for (a_,b_),s in zip(pairs,shared):
        a_,b_=int(a_),int(b_)
        if a_ in target and b_ in target:nb[a_][b_]=nb[a_].get(b_,0)+s;nb[b_][a_]=nb[b_].get(a_,0)+s
    level=dict(target)
    for _ in range(t['harmonise_iterations'] if t['harmonise']>0 else 0):
        new={}
        for i in target:
            if nb[i]:
                m=sum(level[j]*s for j,s in nb[i].items())/sum(nb[i].values());new[i]=(1-t['harmonise'])*target[i]+t['harmonise']*m
            else:new[i]=target[i]
        level=new
    for i in target:  # vertical sandwich: lighter / darker than both the region above and the region below
        up_=[(j,s) for j,s in nb[i].items() if h_of[j]>h_of[i]+t['sandwich_gap_m']];dn=[(j,s) for j,s in nb[i].items() if h_of[j]<h_of[i]-t['sandwich_gap_m']]
        if up_ and dn:
            lu=sum(level[j]*s for j,s in up_)/sum(s for _,s in up_);ld=sum(level[j]*s for j,s in dn)/sum(s for _,s in dn)
            if (level[i]-max(lu,ld)>=t['sandwich_min_step']) or (min(lu,ld)-level[i]>=t['sandwich_min_step']):level[i]=(lu+ld)/2
    for i in target:
        j=int(np.abs(pal_l-level[i]).argmin());tan_idx[i]=j;colour[i]=pal[j]
    # touching decal regions of the same colour: the smaller one steps one grey away (lighter if possible)
    if t['decal_contrast'] and dec:
        gp=[g for g in t['grey_palette']]
        for k in np.argsort(-np.asarray(shared)):
            a_,b_=int(pairs[k][0]),int(pairs[k][1])
            if dec.get(a_) and dec.get(b_) and colour[a_]==colour[b_] and colour[a_] in gp:
                s,o=(a_,b_) if area_of[a_]<area_of[b_] else (b_,a_);j=gp.index(colour[s])
                colour[s]=gp[j+1] if j+1<len(gp) else gp[j-1]
    # optional: touching tan regions closer than min_contrast step apart (hand-trace panel separation)
    order=np.argsort(-np.asarray(shared))
    for _ in range(4 if t['min_contrast']>0 else 0):
        changed=False
        for k in order:
            a_,b_=int(pairs[k][0]),int(pairs[k][1])
            if a_ in tan_idx and b_ in tan_idx and abs(pal_l[tan_idx[a_]]-pal_l[tan_idx[b_]])<t['min_contrast']:
                s,o=(a_,b_) if area_of[a_]<area_of[b_] else (b_,a_);up_=pal_l[tan_idx[s]]>=pal_l[tan_idx[o]]
                for direction in ((1 if up_ else -1),(-1 if up_ else 1)):
                    j=tan_idx[s]
                    while 0<=j<len(pal) and abs(pal_l[j]-pal_l[tan_idx[o]])<t['min_contrast']:j+=direction
                    if 0<=j<len(pal):break
                if 0<=j<len(pal) and j!=tan_idx[s]:tan_idx[s]=j;colour[s]=pal[j];changed=True
        if not changed:break
    return colour
