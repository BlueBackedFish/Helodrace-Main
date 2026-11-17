"""Low-poly MH-60M parts and attach them to the UH-60M low-poly model (VectorTrace modification step).

  blender -b <parts.blend> --python-exit-code 1 --python ArtSource/VectorTrace/mod_parts.py -- <mod.json> <out.blend>

<parts.blend> comes from mod_extract.py (UH-60M objects plus 'Mod <part>' objects aligned to UH-60M coordinates).
Per part (mod.json `parts`): weld by distance, collapse-decimate to `faces`, planar-dissolve at `planar_deg`, drop loose
pieces smaller than `min_piece_m2`. The MH texture is rescaled so
its paint brightness equals the UH-60M paint (VectorTrace grey/tan rules read texture brightness against that paint).
"""
import bpy,bmesh,sys,json,math
from pathlib import Path
import numpy as np
args=sys.argv[sys.argv.index('--')+1:];cfg=json.loads(Path(args[0]).read_text(encoding='utf-8'));out=Path(args[1])
src=bpy.data.images.load(cfg['mh_texture']);W,H=src.size;px=np.array(src.pixels[:],dtype=np.float32).reshape(H,W,4)
L=(0.2126*px[...,0]+0.7152*px[...,1]+0.0722*px[...,2])*255
report={}
def face_lum(o):
    me=o.data;uv=me.uv_layers.active.data;vals=[];w=[]
    for p in me.polygons:
        c=np.mean([uv[i].uv[:] for i in p.loop_indices],0);x=int(np.mod(c[0],1)*(W-1));y=int(np.mod(c[1],1)*(H-1));vals.append(L[y,x]);w.append(p.area)
    return np.array(vals),np.array(w)
allv=[];allw=[]
for name,p in cfg['parts'].items():
    o=bpy.data.objects['Mod '+name];before=len(o.data.polygons)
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
        if sum(g.calc_area() for g in grp)<p.get('min_piece_m2',0):drop+=grp
    bmesh.ops.delete(bm,geom=drop,context='FACES');bm.to_mesh(o.data);bm.free()
    v,w=face_lum(o);allv.append(v);allw.append(w)
    report[name]=dict(faces_before=before,faces_after=len(o.data.polygons))
v=np.concatenate(allv);w=np.concatenate(allw);h=np.bincount(np.clip(v,0,255).astype(int),weights=w,minlength=256)
mode=int(np.convolve(h,np.ones(3)/3,'same').argmax())+0.5;k=cfg['uh_paint_lum']/mode
img=bpy.data.images.new('MH60M_mod_d',W,H);q=px.copy();q[...,:3]=np.clip(q[...,:3]*k,0,1);img.pixels[:]=q.ravel()
tex=out.parent/'MH60M_mod_d.png';img.filepath_raw=str(tex);img.file_format='PNG';img.save()
mat=bpy.data.materials.new('MH60M_mod');mat.use_nodes=True;nt=mat.node_tree;b=nt.nodes['Principled BSDF']
t=nt.nodes.new('ShaderNodeTexImage');t.image=img;nt.links.new(t.outputs['Color'],b.inputs['Base Color'])
for name in cfg['parts']:
    o=bpy.data.objects['Mod '+name];o.data.materials.clear();o.data.materials.append(mat);o.hide_render=False;o.hide_viewport=False
bpy.ops.file.make_paths_absolute()
bpy.ops.wm.save_as_mainfile(filepath=str(out))
report.update(mh_paint_lum=mode,scale=k,texture=str(tex));print('MOD_PARTS',json.dumps(report))
(out.parent/'mod_parts.json').write_text(json.dumps(report,indent=1))
