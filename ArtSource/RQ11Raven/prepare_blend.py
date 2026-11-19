"""RQ-11 Raven FBX -> low-poly VectorTrace input .blend (UH-60M frame, paint textures matched to the UH-60M paint).

  blender -b --python-exit-code 1 --python ArtSource/RQ11Raven/prepare_blend.py -- <out.blend>

- Source: the pinned FBX (source.json); every mesh's world transform is applied (FBX root scale 0.01).
- Frame: VectorTrace / UH-60M metres: nose -Y, starboard -X, +Z up (the FBX already has nose -Y, Z up), z = 0 at the
  lowest airframe vertex, scaled so the wingspan is style.json span_m.
- Objects per style.json `objects` (source meshes joined), then VectorTrace/mod_mesh.lowpoly.
- Base colours are wired from the textures folder by material name (the FBX carries no image links). Paint textures
  are rescaled so their area-weighted paint mode is 36.5 like the UH-60M (as MQ1Predator/prepare_blend.py does).
"""
from pathlib import Path
import bpy,sys,json,hashlib
import numpy as np
from mathutils import Matrix
ROOT=Path(__file__).resolve().parent;sys.path.insert(0,str(ROOT.parent/'VectorTrace'));import mod_mesh as mm
out=Path(sys.argv[sys.argv.index('--')+1]);out.parent.mkdir(parents=True,exist_ok=True)
style=json.loads((ROOT/'style.json').read_text());source=json.loads((ROOT/'source.json').read_text())
fbx=Path(source['fbx']);assert hashlib.sha256(fbx.read_bytes()).hexdigest()==source['fbx_sha256']
bpy.ops.wm.read_factory_settings(use_empty=True);bpy.ops.import_scene.fbx(filepath=str(fbx));bpy.context.view_layer.update();scene=bpy.context.scene
tex_dir=Path(source['textures'])
for m in bpy.data.materials:
    f=sorted(tex_dir.glob(f'RQ-11_UAV_Raven_Drone_{m.name}_Base*'));assert f,m.name
    b=m.node_tree.nodes['Principled BSDF'];t=m.node_tree.nodes.new('ShaderNodeTexImage');t.image=bpy.data.images.load(str(f[0]));m.node_tree.links.new(t.outputs['Color'],b.inputs['Base Color'])
# bake world transforms into the meshes, unparent
for o in [o for o in bpy.data.objects if o.type=='MESH']:
    me=o.data.copy();me.transform(o.matrix_world);o.data=me;o.parent=None;o.matrix_world=Matrix.Identity(4)
wing=bpy.data.objects['Wings_low'];X=np.array([v.co.x for v in wing.data.vertices]);k=style['span_m']/(X.max()-X.min())
air=[bpy.data.objects[n] for n in style['objects']['Airframe']['sources']];z0=min(v.co.z for o in air for v in o.data.vertices)
S=Matrix.Diagonal((k,k,k,1))@Matrix.Translation((0,0,-z0))
for o in [o for o in bpy.data.objects if o.type=='MESH']:o.data.transform(S)
nose_y=min(v.co.y for o in bpy.data.objects if o.type=='MESH' for v in o.data.vertices)
report={'scale':k,'ground_z_fbx':z0,'nose_y':nose_y,'parts':{}}
used=set()
for name,p in style['objects'].items():
    objs=[bpy.data.objects[n] for n in p['sources']];used|=set(p['sources'])
    with bpy.context.temp_override(active_object=objs[0],selected_editable_objects=objs,selected_objects=objs):bpy.ops.object.join()
    o=objs[0];o.name=name;o.data.name=name
    rs=style.get('reshape')
    if rs:  # real proportions: piecewise-linear Y from the nose (nose is -Y), rigid parts shift by the map at their centre
        st=np.array(rs['stations_from_nose_m']);fmap=lambda d:np.interp(d,st[:,0],st[:,1])
        Y=np.array([v.co.y for v in o.data.vertices]);d=Y-nose_y
        nd=d+(fmap((d.min()+d.max())/2)-(d.min()+d.max())/2) if name in rs['rigid_objects'] else fmap(d)
        for v,y in zip(o.data.vertices,nose_y+nd):v.co.y=float(y)
        o.data.update()
    before,capped=mm.lowpoly(o,p)
    uvd=o.data.uv_layers.active.data;straddle=0  # one UV tile per face (decal cutting needs [0, 1])
    for poly in o.data.polygons:
        q=np.array([uvd[i].uv[:] for i in poly.loop_indices]);sh=np.floor(q.min(0))
        if (q-sh).max()>1+1e-6:straddle+=1
        for i,v in zip(poly.loop_indices,q-sh):uvd[i].uv=v
    report['parts'][name]=dict(source_faces=before,faces=len(o.data.polygons),capped=capped,uv_tile_straddling_faces=straddle)
left=[o.name for o in bpy.data.objects if o.type=='MESH' and o.name not in style['objects']];assert not left,left
for o in [o for o in bpy.data.objects if o.type=='EMPTY']:bpy.data.objects.remove(o)

def lum_image(img):
    w,h=img.size;px=np.empty(w*h*4,np.float32);img.pixels.foreach_get(px);px=px.reshape(h,w,4)
    return px,(0.2126*px[...,0]+0.7152*px[...,1]+0.0722*px[...,2])*255
def face_lums(mat):
    img=[n for n in mat.node_tree.nodes if n.type=='TEX_IMAGE'][0].image;px,L=lum_image(img);h,w=L.shape;vals=[];wts=[]
    for o in [o for o in bpy.data.objects if o.type=='MESH']:
        me=o.data;uv=me.uv_layers.active.data
        for p in me.polygons:
            if me.materials[p.material_index]!=mat:continue
            c=np.mean([uv[i].uv[:] for i in p.loop_indices],0);vals.append(L[int(np.mod(c[1],1)*(h-1)),int(np.mod(c[0],1)*(w-1))]);wts.append(p.area)
    return img,px,np.array(vals),np.array(wts)
scales={}
for mn in style['paint_materials']:
    mat=bpy.data.materials[mn];img,px,v,w=face_lums(mat);hist=np.bincount(np.clip(v,0,255).astype(int),weights=w,minlength=256)
    mode=int(np.convolve(hist,np.ones(3)/3,'same').argmax())+0.5;s=style['uh_paint_lum']/mode;q=px.copy();q[...,:3]=np.clip(q[...,:3]*s,0,1)
    h,wd=px.shape[:2];new=bpy.data.images.new(f'RQ11_{mn}_d',wd,h);new.pixels.foreach_set(q.ravel());path=out.parent/f'RQ11_{mn}_d.png'
    new.filepath_raw=str(path);new.file_format='PNG';new.save()
    for n in mat.node_tree.nodes:
        if n.type=='TEX_IMAGE':n.image=new
    scales[mn]=dict(paint_mode_lum=mode,scale=round(s,5),texture=str(path))
report['texture_scale']=scales
for name in style['equipment_objects']:  # brightness ranges for the job's object_colours ladders
    o=bpy.data.objects[name];vals=[]
    for mat in {o.data.materials[p.material_index] for p in o.data.polygons}:vals+=list(face_lums(mat)[2])
    report['parts'][name]['lum_percentiles']=np.percentile(vals,[5,25,50,75,95]).round(1).tolist()
bpy.ops.file.make_paths_absolute();bpy.ops.wm.save_as_mainfile(filepath=str(out))
B=np.array([v.co[:] for o in bpy.data.objects if o.type=='MESH' for v in o.data.vertices]);report['bounds']=[B.min(0).round(3).tolist(),B.max(0).round(3).tolist()]
(out.parent/'prepare.json').write_text(json.dumps(report,indent=1));print('RQ11_PREPARE',json.dumps(report))
