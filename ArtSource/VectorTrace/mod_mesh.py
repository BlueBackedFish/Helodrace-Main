"""Low-poly a part cut out of a detailed model (shared by mod_parts.py and mod_weapons.py; runs inside Blender).

lowpoly(o, p): weld by distance (`weld`), collapse-decimate to `faces`, planar-dissolve at `planar_deg` (UV delimit),
drop loose pieces smaller than `min_piece_m2` or lying inside `|x| < inside_abs_x` (an M230 ammo box in the cabin), then (`cap_holes`, default on) close every open boundary loop: cut ends
(the FLIR mount on the centre axis, stub wing roots, weapon pylon stubs) otherwise show the part's inside. Simple loops
use holes_fill; loops it refuses (not simple) are fanned to their centre when no wider than `cap_fan_max_m`. Cap faces take the UVs of the neighbouring
faces, so texture-brightness colour rules read the surrounding texture. Returns (faces before, cap faces).
"""
import bpy,bmesh,math
import numpy as np
from mathutils import Vector

def _boundary_groups(bm):
    seen=set();out=[]
    for e in [e for e in bm.edges if e.is_boundary]:
        if e in seen or not e.is_valid:continue
        st=[e];seen.add(e);grp=[]
        while st:
            g=st.pop();grp.append(g)
            for v in g.verts:
                for h in v.link_edges:
                    if h.is_boundary and h not in seen:seen.add(h);st.append(h)
        out.append(grp)
    return out

def lowpoly(o,p):
    before=len(o.data.polygons)
    bm=bmesh.new();bm.from_mesh(o.data);bmesh.ops.remove_doubles(bm,verts=bm.verts,dist=p.get('weld',0.002));bm.to_mesh(o.data);bm.free()
    with bpy.context.temp_override(object=o,active_object=o,selected_objects=[o]):
        m=o.modifiers.new('c','DECIMATE');m.decimate_type='COLLAPSE';m.ratio=min(1,p['faces']/max(1,len(o.data.polygons)));m.use_collapse_triangulate=False
        bpy.ops.object.modifier_apply(modifier=m.name)
        m=o.modifiers.new('p','DECIMATE');m.decimate_type='DISSOLVE';m.angle_limit=math.radians(p.get('planar_deg',5));m.delimit={'UV'}
        bpy.ops.object.modifier_apply(modifier=m.name)
    bm=bmesh.new();bm.from_mesh(o.data);bm.faces.ensure_lookup_table();seen=set();drop=[]  # loose crumbs left by the collapse
    for f in bm.faces:
        if f in seen:continue
        st=[f];seen.add(f);grp=[]
        while st:
            g=st.pop();grp.append(g)
            for e in g.edges:
                for h in e.link_faces:
                    if h not in seen:seen.add(h);st.append(h)
        X=[abs(v.co.x) for g in grp for v in g.verts]
        if sum(g.calc_area() for g in grp)<p.get('min_piece_m2',0) or max(X)<p.get('inside_abs_x',0):drop+=grp
    bmesh.ops.delete(bm,geom=drop,context='FACES')
    capped=0
    if p.get('cap_holes',True):
        uvl=bm.loops.layers.uv.active;vuv={}
        if uvl is not None:
            for f in bm.faces:
                for l in f.loops:vuv.setdefault(l.vert,l[uvl].uv.copy())
        old=set(bm.faces);r=bmesh.ops.holes_fill(bm,edges=[e for e in bm.edges if e.is_boundary],sides=0)
        new=[f for f in r['faces'] if f not in old];capped=len(new)
        if new:bmesh.ops.triangulate(bm,faces=new)
        fmax=p.get('cap_fan_max_m',1e9)  # weapons: only small openings (a fan over a spread-out loop makes giant sheets)
        for grp in _boundary_groups(bm):
            vs=list({v for g in grp for v in g.verts});cv=np.mean([v.co[:] for v in vs],0)
            if np.linalg.norm(np.array([v.co[:] for v in vs])-cv,axis=1).max()>fmax:continue
            c=bm.verts.new(Vector(cv))
            if uvl is not None and any(v in vuv for v in vs):vuv[c]=Vector(np.mean([vuv[v][:] for v in vs if v in vuv],0))
            for g in grp:
                try:bm.faces.new((g.verts[0],g.verts[1],c));capped+=1
                except ValueError:pass
        for f in bm.faces:
            if f in old:continue
            for l in f.loops:
                if uvl is not None and l.vert in vuv:l[uvl].uv=vuv[l.vert]
        bmesh.ops.recalc_face_normals(bm,faces=bm.faces[:])
    bm.to_mesh(o.data);bm.free()
    return before,capped
