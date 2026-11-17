"""3D route of the trace style: colour the model's own faces with flat emission, simplify, render.

  blender -b <model.blend> --python-exit-code 1 --python ArtSource/VectorTrace/paint_model.py -- <job.json> <out_dir>

Face patches: faces joined across edges bending less than crease_deg whose albedo (unlit base colour, sRGB
lum at the face's UVs) differs by at most texture_step. Patches smaller than min_area_px (canvas px^2 at the
job camera's scale) merge into the neighbour with the longest shared edge. Colours: rules.colour_regions
(the hand-trace rules). Planar decimation inside each colour (simplify_deg) when > 0.
Writes paint.png (anti-aliased, 2x canvas), paint_flat.png (canvas size, 1 centre sample: exact palette
colours for scoring), patches.json and painted.blend.
"""
from pathlib import Path
import bpy,bmesh,json,math,sys
import numpy as np
from mathutils import Vector
HERE=Path(__file__).resolve().parent;sys.path.insert(0,str(HERE));import rules

args=sys.argv[sys.argv.index('--')+1:];job=json.loads(Path(args[0]).read_text(encoding='utf-8'));out=Path(args[1]);out.mkdir(parents=True,exist_ok=True)
P={**rules.DEFAULTS,'crease_deg':15,'texture_step':10,'min_area_px':30,'simplify_deg':0,**job.get('paint',{})}
scene=bpy.context.scene;cam=job['camera'];N=job.get('canvas',1024);ppm=N/cam['ortho_scale']
wanted=set(job['objects'])
for o in bpy.data.objects:
    if o.type in('MESH','CURVE'):o.hide_render=True

def srgb(c):return np.where(c<=0.0031308,12.92*c,1.055*np.clip(c,0,None)**(1/2.4)-0.055)
def base_image(mat):
    if not mat or not mat.use_nodes:return None
    for n in mat.node_tree.nodes:
        if n.type=='BSDF_PRINCIPLED' and n.inputs['Base Color'].is_linked and n.inputs['Base Color'].links[0].from_node.type=='TEX_IMAGE':
            return n.inputs['Base Color'].links[0].from_node.image
    return None
cache={}
def pixels(img):
    if img.name not in cache:cache[img.name]=np.array(img.pixels[:],dtype=np.float32).reshape(img.size[1],img.size[0],img.channels)
    return cache[img.name]

dg=bpy.context.evaluated_depsgraph_get();meshes=[]
F=dict(obj=[],area=[],z=[],nz=[],alb=[]);edges=[];offset=0
for o in [o for o in bpy.data.objects if o.name in wanted]:
    me=bpy.data.meshes.new_from_object(o.evaluated_get(dg),preserve_all_data_layers=True,depsgraph=dg);me.transform(o.matrix_world)
    c=bpy.data.objects.new('PAINT_'+o.name,me);scene.collection.objects.link(c);meshes.append(c)
    bm=bmesh.new();bm.from_mesh(me);bm.faces.ensure_lookup_table();uv=bm.loops.layers.uv.active
    for f in bm.faces:
        mat=me.materials[f.material_index] if f.material_index<len(me.materials) else None;img=base_image(mat);a=255.0
        if img is not None and uv is not None:
            px=pixels(img);h,w=px.shape[:2];uvs=np.array([l[uv].uv for l in f.loops]);pts=np.vstack([uvs.mean(0),(uvs+uvs.mean(0))/2])
            xs=(np.mod(pts[:,0],1)*(w-1)).astype(int);ys=(np.mod(pts[:,1],1)*(h-1)).astype(int)
            v=px[ys,xs,:3] if not img.is_float else srgb(px[ys,xs,:3])  # byte images: pixels are already the stored sRGB values
            a=float(np.median(0.2126*v[:,0]+0.7152*v[:,1]+0.0722*v[:,2])*255)
        elif mat is not None and mat.use_nodes:
            b=[n for n in mat.node_tree.nodes if n.type=='BSDF_PRINCIPLED']
            if b:col=np.array(b[0].inputs['Base Color'].default_value[:3]);a=float((0.2126*srgb(col[0])+0.7152*srgb(col[1])+0.0722*srgb(col[2]))*255)
        F['obj'].append(len(meshes)-1);F['area'].append(f.calc_area());F['z'].append(f.calc_center_median().z);F['nz'].append(f.normal.z);F['alb'].append(a)
    for e in bm.edges:
        if len(e.link_faces)==2:
            f0,f1=e.link_faces;edges.append((offset+f0.index,offset+f1.index,f0.normal.angle(f1.normal,0.0),e.calc_length()))
    offset+=len(bm.faces);bm.free()
F={k:np.asarray(v) for k,v in F.items()};E=np.array(edges) if edges else np.zeros((0,4))
n=offset;parent=np.arange(n)
def find(i):
    while parent[i]!=i:parent[i]=parent[parent[i]];i=parent[i]
    return i
ok=(E[:,2]<math.radians(P['crease_deg']))&(np.abs(F['alb'][E[:,0].astype(int)]-F['alb'][E[:,1].astype(int)])<=P['texture_step'])
for a,b in E[ok][:,:2].astype(int):
    ra,rb=find(a),find(b)
    if ra!=rb:parent[ra]=rb
def labels():return np.array([find(i) for i in range(n)])
min_area=P['min_area_px']/ppm**2
for _ in range(20):  # merge small patches into the neighbour with the longest shared edge
    lab=labels();area=np.bincount(lab,weights=F['area'],minlength=n)
    la,lb=lab[E[:,0].astype(int)],lab[E[:,1].astype(int)];m=la!=lb
    best={}
    for a,b,L in zip(la[m],lb[m],E[m,3]):
        for s,o in ((a,b),(b,a)):
            if area[s]<min_area:best.setdefault(s,{});best[s][o]=best[s].get(o,0)+L
    if not best:break
    for s,nb in sorted(best.items(),key=lambda kv:area[kv[0]]):
        o=max(nb,key=nb.get);rs,ro=find(s),find(o)
        if rs!=ro:parent[rs]=ro
lab=labels();ids,inv=np.unique(lab,return_inverse=True)
w=F['area']
def wmedian(v,g):
    out=np.zeros(len(ids))
    for k in range(len(ids)):
        sel=inv==k;vv=v[sel];ww=w[sel];o=np.argsort(vv);c=np.cumsum(ww[o]);out[k]=vv[o][np.searchsorted(c,c[-1]/2)]
    return out
alb=wmedian(F['alb'],inv);hz=wmedian(F['z'],inv);parea=np.bincount(inv,weights=w)
la,lb=inv[E[:,0].astype(int)],inv[E[:,1].astype(int)];m=la!=lb
pairs=np.sort(np.stack([la[m],lb[m]],1),1);u,idx=np.unique(pairs,axis=0,return_inverse=True);shared=np.bincount(idx,weights=E[m,3])
# roof / paint are judged on what the camera sees: area x facing, for faces whose centre is not occluded
e_=math.radians(cam['elevation_deg']);az=math.radians(cam.get('azimuth_deg',0));view=-Vector((math.cos(e_)*math.cos(az),math.cos(e_)*math.sin(az),-math.sin(e_)))
for c in meshes:c.hide_render=False
for o in bpy.data.objects:
    if o not in meshes:o.hide_viewport=True  # ray_cast sees viewport objects: only the painted copies may occlude
bpy.context.view_layer.update();dg2=bpy.context.evaluated_depsgraph_get();vis=np.zeros(n);k=0
for c in meshes:
    for p_ in c.data.polygons:
        facing=p_.normal.dot(view)
        if facing>0:
            hit,*_=scene.ray_cast(dg2,p_.center+p_.normal*1e-3,view)
            if not hit:vis[k]=p_.area*facing
        k+=1
roof=rules.roof_height(F['z'],F['nz'],vis);paint=rules.paint_albedo(F['alb'],vis)
colour=rules.colour_regions(np.arange(len(ids)),alb,hz,parea,u,shared,roof,paint,P)

def emission(hexc):
    name='PAINT '+hexc
    if name in bpy.data.materials:return bpy.data.materials[name]
    lin=lambda c:c/255/12.92 if c/255<=.04045 else ((c/255+.055)/1.055)**2.4
    mat=bpy.data.materials.new(name);mat.use_nodes=True;t=mat.node_tree;t.nodes.clear();e=t.nodes.new('ShaderNodeEmission');o=t.nodes.new('ShaderNodeOutputMaterial')
    e.inputs[0].default_value=tuple(lin(int(hexc[j:j+2],16)) for j in (1,3,5))+(1,);t.links.new(e.outputs[0],o.inputs[0]);return mat
start=0
for c in meshes:
    me=c.data;me.materials.clear();slots={}
    for i,p in enumerate(me.polygons):
        hexc=colour[int(inv[start+i])]
        if hexc not in slots:slots[hexc]=len(me.materials);me.materials.append(emission(hexc))
        p.material_index=slots[hexc]
    start+=len(me.polygons)
    if P['simplify_deg']>0:
        mod=c.modifiers.new('planar','DECIMATE');mod.decimate_type='DISSOLVE';mod.angle_limit=math.radians(P['simplify_deg']);mod.delimit={'MATERIAL'}
        with bpy.context.temp_override(object=c,active_object=c):bpy.ops.object.modifier_apply(modifier=mod.name)
for l in [o for o in bpy.data.objects if o.type=='LIGHT']:l.hide_render=True
# camera (same convention as render_passes.py)
e_=math.radians(cam['elevation_deg']);az=math.radians(cam.get('azimuth_deg',0));d=Vector((math.cos(e_)*math.cos(az),math.cos(e_)*math.sin(az),-math.sin(e_)))
cd=bpy.data.cameras.new('paint');cd.type='ORTHO';cd.ortho_scale=cam['ortho_scale'];cd.clip_end=1000;co=bpy.data.objects.new('paint',cd);scene.collection.objects.link(co)
co.location=Vector(cam['centre'])-d*200;co.rotation_mode='QUATERNION';co.rotation_quaternion=d.to_track_quat('-Z','Y');scene.camera=co
scene.render.engine='CYCLES';scene.cycles.use_denoising=False;scene.render.film_transparent=True
scene.view_settings.view_transform='Standard';scene.view_settings.look='None';scene.view_settings.exposure=0;scene.view_settings.gamma=1
scene.render.image_settings.file_format='PNG';scene.render.image_settings.color_mode='RGBA';scene.render.image_settings.color_depth='8';scene.render.dither_intensity=0
scene.render.resolution_percentage=100
for name,res,samples,filt in (('paint.png',2*N,16,1.5),('paint_flat.png',N,1,0.01)):
    scene.cycles.samples=samples;scene.render.filter_size=filt;scene.render.resolution_x=scene.render.resolution_y=res
    scene.render.filepath=str(out/name);bpy.ops.render.render(write_still=True)
faces_after=sum(len(c.data.polygons) for c in meshes)
(out/'patches.json').write_text(json.dumps(dict(params=P,visible_faces=int((vis>0).sum()),faces=int(n),faces_after_simplify=int(faces_after),patches=int(len(ids)),roof_m=roof,paint_albedo_lum=paint,
    colours={h:int(sum(1 for v in colour.values() if v==h)) for h in sorted(set(colour.values()))}),indent=1))
bpy.ops.wm.save_as_mainfile(filepath=str(out/'painted.blend'),compress=True)
print('PAINT_DONE',n,'faces',len(ids),'patches',faces_after,'after simplify; roof',round(roof,3),'paint',round(paint,1))
