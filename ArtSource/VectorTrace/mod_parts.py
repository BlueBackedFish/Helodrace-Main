"""Low-poly MH-60M parts and attach them to the UH-60M low-poly model (VectorTrace modification step).

  blender -b <parts.blend> --python-exit-code 1 --python ArtSource/VectorTrace/mod_parts.py -- <mod.json> <out.blend>

<parts.blend> comes from mod_extract.py (UH-60M objects plus 'Mod <part>' objects aligned to UH-60M coordinates).
Per part (mod.json `parts`): mod_mesh.lowpoly (weld, collapse to `faces`, planar dissolve, drop crumbs, cap open cut
ends), then optional `attach`. The MH texture is rescaled so
its paint brightness equals the UH-60M paint (VectorTrace grey/tan rules read texture brightness against that paint).
"""
import bpy,bmesh,sys,json,math
from pathlib import Path
import numpy as np
from mathutils import Vector
sys.path.insert(0,str(Path(__file__).resolve().parent));import mod_mesh as mm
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
    o=bpy.data.objects['Mod '+name];before,capped=mm.lowpoly(o,p)
    at=p.get('attach')
    if at:  # close the gap left by the body shape difference: move the part (each side on its own) along `dir` onto the skin
        from mathutils import Vector
        from mathutils.bvhtree import BVHTree
        sk=bmesh.new()
        for n_ in at.get('skin',['Fuselage']):
            so=bpy.data.objects[n_];tmp=bmesh.new();tmp.from_mesh(so.data);tmp.transform(so.matrix_world);me_=bpy.data.meshes.new('t');tmp.to_mesh(me_);sk.from_mesh(me_);tmp.free()
        T=BVHTree.FromBMesh(sk);V=np.array([v.co[:] for v in o.data.vertices]);moved=[]
        CP=np.array(o.get('mh_contact',[]),float).reshape(-1,3)
        for side in ((-1,1) if at.get('per_side') else (0,)):
            sel=np.flatnonzero(np.sign(V[:,0])==side) if side else np.arange(len(V))
            d=np.array(at['dir'],float)*(-side if side else 1)  # per_side: dir is the inward direction for the starboard (-x) half mirrored
            if at.get('per_side'):d=np.array([-side*abs(at['dir'][0]),at['dir'][1],at['dir'][2]],float)
            hits=[T.ray_cast(Vector(V[i]),Vector(d),at.get('max_shift',0.5))[3] for i in sel];hits=[h for h in hits if h is not None]
            g=min(hits) if hits else 0.0
            if g>at.get('min_gap',0.01):
                sh=d/np.linalg.norm(d)*(g-at.get('overlap',0.01))
                for i in sel:o.data.vertices[i].co=Vector(V[i]+sh)
                if len(CP):CP[(np.sign(CP[:,0])==side) if side else slice(None)]+=sh
            moved.append(round(float(g),3))
        report.setdefault('attach',{})[name]=moved
        sn=at.get('snap')
        if sn and len(CP):  # brace ends that sat on the MH skin stop short of the narrower UH skin: pull them on, stretch nearby
            V=np.array([v.co[:] for v in o.data.vertices])
            dc=np.array([np.min(np.linalg.norm(CP-v,axis=1)) for v in V]);cont=np.flatnonzero(dc<=sn.get('match_m',0.05))
            disp={}
            for i in cont:
                q,nrm,_,dist=T.find_nearest(Vector(V[i]),sn.get('max_m',0.4))
                if q is None or (Vector(V[i])-q).dot(nrm)<=0:continue  # out of reach, or already inside the skin
                u=np.array(q-Vector(V[i]));disp[i]=u+u/max(np.linalg.norm(u),1e-9)*sn.get('overlap',0.01)
            if disp:
                ci=np.array(list(disp));D=np.array([disp[i] for i in ci]);fo=sn.get('falloff_m',0.4)
                for j in range(len(V)):
                    r=np.linalg.norm(V[ci]-V[j],axis=1);k=max(0.0,1-r.min()/fo)
                    if k<=0:continue
                    wgt=1/(r+1e-4)**2;o.data.vertices[j].co=Vector(V[j]+k*(wgt[:,None]*D).sum(0)/wgt.sum())
            report.setdefault('snap',{})[name]=dict(contacts=int(len(cont)),moved=len(disp),max_m=round(float(max((np.linalg.norm(x) for x in disp.values()),default=0)),3))
    v,w=face_lum(o)
    if name in cfg.get('paint_ref_parts',cfg['parts']):allv.append(v);allw.append(w)  # painted parts set the brightness match (not the bare-metal probe)
    report[name]=dict(faces_before=before,faces_after=len(o.data.polygons),capped_faces=capped)
v=np.concatenate(allv);w=np.concatenate(allw);h=np.bincount(np.clip(v,0,255).astype(int),weights=w,minlength=256)
mode=int(np.convolve(h,np.ones(3)/3,'same').argmax())+0.5;k=cfg['uh_paint_lum']/mode
img=bpy.data.images.new('MH60M_mod_d',W,H);q=px.copy();q[...,:3]=np.clip(q[...,:3]*k,0,1);img.pixels[:]=q.ravel()
tex=out.parent/'MH60M_mod_d.png';img.filepath_raw=str(tex);img.file_format='PNG';img.save()
mat=bpy.data.materials.new('MH60M_mod');mat.use_nodes=True;nt=mat.node_tree;b=nt.nodes['Principled BSDF']
t=nt.nodes.new('ShaderNodeTexImage');t.image=img;nt.links.new(t.outputs['Color'],b.inputs['Base Color'])
flat=None
for name,p in cfg['parts'].items():
    o=bpy.data.objects['Mod '+name];o.data.materials.clear();o.hide_render=False;o.hide_viewport=False
    if p.get('flat_paint'):  # painted airframe part: texture panel lines/stains ignored, so the tan height rules colour it whole
        if flat is None:
            fi=bpy.data.images.new('MH60M_mod_paint',4,4);g=cfg['uh_paint_lum']/255;fi.pixels[:]=[g,g,g,1.0]*16
            fp=out.parent/'MH60M_mod_paint.png';fi.filepath_raw=str(fp);fi.file_format='PNG';fi.save()
            flat=bpy.data.materials.new('MH60M_mod_paint');flat.use_nodes=True;ft=flat.node_tree;tn=ft.nodes.new('ShaderNodeTexImage');tn.image=fi
            ft.links.new(tn.outputs['Color'],ft.nodes['Principled BSDF'].inputs['Base Color'])
        o.data.materials.append(flat)
    else:o.data.materials.append(mat)
bpy.ops.file.make_paths_absolute()
bpy.ops.wm.save_as_mainfile(filepath=str(out))
report.update(mh_paint_lum=mode,scale=k,texture=str(tex));print('MOD_PARTS',json.dumps(report))
(out.parent/'mod_parts.json').write_text(json.dumps(report,indent=1))
