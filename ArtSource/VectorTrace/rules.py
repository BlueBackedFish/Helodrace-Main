"""Colour rules measured from the hand-traced HD_MH60M (see README.md). Pure numpy: used by the 2D tracer
(trace.py) and inside Blender by the 3D painter (paint_model.py).

Input per region: median albedo luminance (sRGB 0-255, unlit base colour), median height (m), area, and
the region adjacency (pairs + shared border length). Output: one hex fill per region.
"""
import numpy as np

DEFAULTS=dict(
    glass_below=8,paint_tolerance=7,light_tolerance=15,glass='#1c1c1c',grey='#5e5e5e',grey_light='#7f7f7f',
    # tan brightness vs height / roof height (isotonic fit of the hand trace), stepwise
    tone_by_roof=[[0.0,95.9],[0.45,103.3],[0.65,111.4],[0.82,117.8],[1.0,118.9],[1.017,124.5],[1.045,126.7]],
    # the hand trace's tan fills: the palette the tone snaps to
    tan_palette=['#685c50','#6b5e52','#716356','#736557','#736558','#796a5c','#7a6b5c','#7f6f60','#807061','#827262',
        '#847364','#867462','#867563','#867564','#877665','#8c7a68','#8e7c6a','#917e6b','#96826e'],
    min_contrast=3.0)

def hex_lum(h):return 0.2126*int(h[1:3],16)+0.7152*int(h[3:5],16)+0.0722*int(h[5:7],16)

def paint_albedo(albedo_lum,weights=None):
    """The paint is the most common albedo (area weighted)."""
    h,e=np.histogram(albedo_lum,bins=128,range=(0,128),weights=weights);return float((e[h.argmax()]+e[h.argmax()+1])/2)

def roof_height(heights,normal_z,weights,percentile=80):
    """Roof = area-weighted 80th percentile height of up-facing visible surface (a histogram peak is fooled by
    one big flat plate such as a stabilator; the curved deck spreads over several heights)."""
    up=(normal_z>0.9)&(weights>0);z=heights[up];w=weights[up];o=np.argsort(z);c=np.cumsum(w[o])
    return float(z[o][np.searchsorted(c,c[-1]*percentile/100)])

def colour_regions(ids,albedo,height,area,pairs,shared,roof,paint,params=None):
    """ids/albedo/height/area: per region arrays. pairs: (M,2) touching region ids, shared: (M,) border weight."""
    t={**DEFAULTS,**(params or {})}
    pal=sorted(t['tan_palette'],key=hex_lum);pal_l=np.array([hex_lum(h) for h in pal]);tone=np.array(t['tone_by_roof'])
    colour={};tan_idx={};area_of=dict(zip(map(int,ids),area))
    for i,a,h in zip(ids,albedo,height):
        i=int(i)
        if a<t['glass_below']:c=t['glass']
        elif a<paint-t['paint_tolerance']:c=t['grey']
        elif a>paint+t['light_tolerance']:c=t['grey_light']
        else:
            target=tone[max(0,int(np.searchsorted(tone[:,0],h/roof,side='right'))-1),1];j=int(np.abs(pal_l-target).argmin());tan_idx[i]=j;c=pal[j]
        colour[i]=c
    # touching tan regions must differ by min_contrast: the smaller one steps away from its neighbour
    order=np.argsort(-np.asarray(shared))
    for _ in range(4):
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
