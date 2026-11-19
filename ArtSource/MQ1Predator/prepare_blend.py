"""MQ-1 source OBJ -> low-poly VectorTrace input .blend (UH-60M frame, textures matched to the UH-60M paint).

  blender -b --python-exit-code 1 --python ArtSource/MQ1Predator/prepare_blend.py -- <out.blend>

- Frame: VectorTrace / UH-60M coordinates, metres: nose -Y, starboard -X, +Z up, z = 0 at the lowest airframe
  vertex (gear retracted, so the inverted-V tail tips). Source (Y-up, nose +Z, left wing +X): X = x, Y = -z, Z = y.
- One object per part (style.json `vt_parts`): VectorTrace/mod_mesh.lowpoly (weld, collapse to `faces`, planar
  dissolve, crumbs, small open cut ends capped).
- Paint textures (airframe, pylon) are rescaled so their area-weighted paint mode equals the UH-60M paint lum 36.5:
  VectorTrace's glass / grey-decal / tan rules read texture brightness against that paint (as mod_parts.py does for
  the MH-60M parts). Equipment textures (propeller, Hellfire) keep their own brightness; jobs/mq1.json colours them
  with object_colours ladders. Transparent source materials (lens, navigation lights) get a black base colour.
"""
from pathlib import Path
import bpy,bmesh,sys,json,hashlib
import numpy as np
ROOT=Path(__file__).resolve().parent;sys.path.insert(0,str(ROOT.parent/'VectorTrace'));import mod_mesh as mm
args=sys.argv[sys.argv.index('--')+1:];out=Path(args[0]);out.parent.mkdir(parents=True,exist_ok=True)
style=json.loads((ROOT/'style.json').read_text());source=json.loads((ROOT/'source.json').read_text())
obj_path=Path(source['obj']);assert hashlib.sha256(obj_path.read_bytes()).hexdigest()==source['obj_sha256']
VT=style['vt_parts']

V=[];UVs=[];faces=[];group='default';mat=''
for line in open(obj_path,encoding='utf-8'):
    t=line.split()
    if not t:continue
    if t[0]=='v':V.append([float(x) for x in t[1:4]])
    elif t[0]=='vt':UVs.append([float(x) for x in t[1:3]])
    elif t[0]=='g':group=' '.join(t[1:])
    elif t[0]=='usemtl':mat=t[1]
    elif t[0]=='f':
        c=[k.split('/') for k in t[1:]];faces.append((group,mat,[int(k[0])-1 for k in c],[int(k[1])-1 if len(k)>1 and k[1] else None for k in c]))
V=np.array(V);V=np.stack([V[:,0],-V[:,2],V[:,1]],1)
textures={};cur=None
for line in open(obj_path.with_name(source['mtl']),encoding='utf-8'):
    t=line.split()
    if t and t[0]=='newmtl':cur=t[1]
    elif t and t[0]=='map_Kd':textures[cur]=obj_path.parent/Path(t[1]).name
def part_of(g):
    for name,p in VT['objects'].items():
        if any(g.startswith(x) for x in p['groups']):return name
    raise ValueError(g)
air=[i for i,f in enumerate(faces) if part_of(f[0])=='Airframe'];ground=float(V[sorted({v for i in air for v in faces[i][2]})][:,2].min());V[:,2]-=ground

bpy.ops.wm.read_factory_settings(use_empty=True);scene=bpy.context.scene
# materials: one per source material; paint textures rescaled later (factor needs the low-poly faces)
images={};mats={}
for mt in sorted({f[1] for f in faces}):
    m=bpy.data.materials.new(mt[:8]);m.use_nodes=True;b=m.node_tree.nodes['Principled BSDF']
    if mt in textures:
        img=bpy.data.images.load(str(textures[mt]));images[mt]=img;tn=m.node_tree.nodes.new('ShaderNodeTexImage');tn.image=img
        m.node_tree.links.new(tn.outputs['Color'],b.inputs['Base Color'])
    else:b.inputs['Base Color'].default_value=(0,0,0,1)  # transparent black lens / light glass in the source
    mats[mt]=m
objects={};report={'ground_z_source':ground,'parts':{}}
for name,p in VT['objects'].items():
    ids=[i for i,f in enumerate(faces) if part_of(f[0])==name];vids=sorted({v for i in ids for v in faces[i][2]});loc={v:k for k,v in enumerate(vids)}
    me=bpy.data.meshes.new(name);me.from_pydata([tuple(V[v]) for v in vids],[],[[loc[v] for v in faces[i][2]] for i in ids]);me.update()
    uv=me.uv_layers.new(name='UVMap');used=sorted({faces[i][1] for i in ids})
    for m_ in used:me.materials.append(mats[m_])
    for poly,i in zip(me.polygons,ids):
        poly.material_index=used.index(faces[i][1])
        for li,ti in zip(poly.loop_indices,faces[i][3]):
            if ti is not None:uv.data[li].uv=UVs[ti]
    o=bpy.data.objects.new(name,me);scene.collection.objects.link(o);objects[name]=o
    before,capped=mm.lowpoly(o,p)
    # The export stores V in [-1, 0] and some faces tile past 1. VectorTrace samples with mod 1 (unchanged), but cuts
    # decals only where a face's UVs lie inside [0, 1]: shift each face by whole tiles so it sits in one tile.
    uvd=me.uv_layers.active.data;straddle=0
    for poly in me.polygons:
        q=np.array([uvd[i].uv[:] for i in poly.loop_indices]);sh=np.floor(q.min(0))
        if (q-sh).max()>1+1e-6:straddle+=1
        for i,v in zip(poly.loop_indices,q-sh):uvd[i].uv=v
    report['parts'][name]=dict(source_faces=before,faces=len(me.polygons),capped=capped,uv_tile_straddling_faces=straddle)

def lum_image(img):
    w,h=img.size;px=np.empty(w*h*4,np.float32);img.pixels.foreach_get(px);px=px.reshape(h,w,4)
    return px,(0.2126*px[...,0]+0.7152*px[...,1]+0.0722*px[...,2])*255
scales={}
for mt in VT['paint_materials']:
    img=images[mt];px,L=lum_image(img);h,w=L.shape;vals=[];wts=[]
    for o in objects.values():
        me=o.data;uv=me.uv_layers.active.data
        for p in me.polygons:
            if me.materials[p.material_index].name!=mt[:8]:continue
            c=np.mean([uv[i].uv[:] for i in p.loop_indices],0);vals.append(L[int(np.mod(c[1],1)*(h-1)),int(np.mod(c[0],1)*(w-1))]);wts.append(p.area)
    hist=np.bincount(np.clip(vals,0,255).astype(int),weights=wts,minlength=256);mode=int(np.convolve(hist,np.ones(3)/3,'same').argmax())+0.5
    k=VT['uh_paint_lum']/mode;q=px.copy();q[...,:3]=np.clip(q[...,:3]*k,0,1)
    new=bpy.data.images.new(f'MQ1_{mt[:8]}_d',w,h);new.pixels.foreach_set(q.ravel());path=out.parent/f'MQ1_{mt[:8]}_d.png';new.filepath_raw=str(path);new.file_format='PNG';new.save()
    for n in mats[mt].node_tree.nodes:
        if n.type=='TEX_IMAGE':n.image=new
    scales[mt[:8]]=dict(paint_mode_lum=mode,scale=round(k,5),texture=str(path))
report['texture_scale']=scales
# equipment brightness ranges (for the object_colours ladders in jobs/mq1.json)
for name in VT['equipment_objects']:
    me=objects[name].data;uv=me.uv_layers.active.data;vals=[]
    for p in me.polygons:
        n=me.materials[p.material_index].node_tree.nodes;tn=[x for x in n if x.type=='TEX_IMAGE']
        if not tn:vals.append(0.0);continue
        _,L=lum_image(tn[0].image);h,w=L.shape;c=np.mean([uv[i].uv[:] for i in p.loop_indices],0);vals.append(float(L[int(np.mod(c[1],1)*(h-1)),int(np.mod(c[0],1)*(w-1))]))
    report['parts'][name]['lum_percentiles']=np.percentile(vals,[5,25,50,75,95]).round(1).tolist()
bpy.ops.file.make_paths_absolute();bpy.ops.wm.save_as_mainfile(filepath=str(out))
B=np.array([v.co[:] for o in objects.values() for v in o.data.vertices]);report['bounds']=[B.min(0).round(3).tolist(),B.max(0).round(3).tolist()]
(out.parent/'prepare.json').write_text(json.dumps(report,indent=1));print('MQ1_PREPARE',json.dumps(report))
