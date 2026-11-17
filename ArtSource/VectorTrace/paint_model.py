"""3D route of the trace style: colour the model's own faces with flat emission, simplify, render.

  python ArtSource/VectorTrace/decals.py <job.json> <pass_dir> <decals.json>
  blender -b <model.blend> --python-exit-code 1 --python ArtSource/VectorTrace/paint_model.py -- <job.json> <out_dir> [decals.json]

1. Paint albedo and roof height from the camera-visible faces (rules.py).
2. Decals (decals.py, `decals` true): panel decals found in the base-colour texture are cut into the mesh in
   UV space (triangulate, clip each triangle by the decal's convex pieces, weld). Cut faces carry a `decal`
   flag and are the only grey faces (user rule: top panels and exhaust grille follow the model's decals).
3. Face patches: faces joined across edges bending less than crease_deg whose albedo (unlit base colour,
   sRGB lum at the face's UVs) differs by at most texture_step, never across a decal outline. Patches smaller
   than min_area_px (canvas px^2 at the job camera's scale) merge into the neighbour with the longest edge.
4. Colours: rules.colour_regions (height tone, neighbour harmonisation, no vertical sandwich).
5. Planar decimation inside each colour (simplify_deg) when > 0.
Writes paint.png (anti-aliased, 2x canvas), paint_flat.png (canvas size, 1 centre sample: exact palette
colours for scoring), patches.json and painted.blend.
"""
from pathlib import Path
import bpy,bmesh,json,math,sys
import numpy as np
from mathutils import Vector
HERE=Path(__file__).resolve().parent;sys.path.insert(0,str(HERE));import rules,decals as dc

args=sys.argv[sys.argv.index('--')+1:];job=json.loads(Path(args[0]).read_text(encoding='utf-8'));out=Path(args[1]);out.mkdir(parents=True,exist_ok=True)
# decal pieces per texture file, from `python decals.py` (Blender's Python has no scipy/contourpy)
DECALS=json.loads(Path(args[2]).read_text(encoding='utf-8'))['textures'] if len(args)>2 else {}
P={**rules.DEFAULTS,**dc.DEFAULTS,'crease_deg':15,'texture_step':10,'min_area_px':30,'simplify_deg':0,'decals':True,**job.get('paint',{})}
scene=bpy.context.scene;cam=job['camera'];N=job.get('canvas',1024);ppm=N/cam['ortho_scale']
wanted=set(job['objects'])
for o in bpy.data.objects:
    if o.type in('MESH','CURVE'):o.hide_render=True

def srgb(c):return np.where(c<=0.0031308,12.92*c,1.055*np.clip(c,0,None)**(1/2.4)-0.055)
def base_image(mat):
    if not mat or not mat.use_nodes:return None
    for n_ in mat.node_tree.nodes:
        if n_.type=='BSDF_PRINCIPLED' and n_.inputs['Base Color'].is_linked and n_.inputs['Base Color'].links[0].from_node.type=='TEX_IMAGE':
            return n_.inputs['Base Color'].links[0].from_node.image
    return None
cache={}
def pixels(img):
    if img.name not in cache:cache[img.name]=np.array(img.pixels[:],dtype=np.float32).reshape(img.size[1],img.size[0],img.channels)
    return cache[img.name]
def image_lum(img):
    px=pixels(img);v=px[...,:3] if not img.is_float else srgb(px[...,:3])  # byte images: pixels are the stored sRGB values
    return (0.2126*v[...,0]+0.7152*v[...,1]+0.0722*v[...,2])*255
def lum_at(img,uvs):
    L=image_lum(img) if img.name+'#L' not in cache else cache[img.name+'#L'];cache[img.name+'#L']=L
    h,w=L.shape;pts=np.vstack([uvs.mean(0),(uvs+uvs.mean(0))/2])
    xs=(np.mod(pts[:,0],1)*(w-1)).astype(int);ys=(np.mod(pts[:,1],1)*(h-1)).astype(int);return float(np.median(L[ys,xs]))

def face_table(meshes):
    F=dict(obj=[],area=[],z=[],nz=[],alb=[],decal=[],region=[],centre=[]);edges=[];offset=0
    for k_,c in enumerate(meshes):
        me=c.data;bm=bmesh.new();bm.from_mesh(me);bm.faces.ensure_lookup_table();uv=bm.loops.layers.uv.active;dl=bm.faces.layers.int.get('decal')
        for f in bm.faces:
            mat=me.materials[f.material_index] if f.material_index<len(me.materials) else None;img=base_image(mat);a=255.0
            if img is not None and uv is not None:a=lum_at(img,np.array([l[uv].uv[:] for l in f.loops]))
            elif mat is not None and mat.use_nodes:
                b=[n_ for n_ in mat.node_tree.nodes if n_.type=='BSDF_PRINCIPLED']
                if b:col=np.array(b[0].inputs['Base Color'].default_value[:3]);a=float((0.2126*srgb(col[0])+0.7152*srgb(col[1])+0.0722*srgb(col[2]))*255)
            F['obj'].append(k_);F['area'].append(f.calc_area());F['z'].append(f.calc_center_median().z);F['nz'].append(f.normal.z);F['alb'].append(a)
            F['decal'].append(bool(f[dl]) if dl is not None else False);F['region'].append(int(f[dl])-1 if dl is not None else -1);F['centre'].append(tuple(f.calc_center_median()))
        for e_ in bm.edges:
            if len(e_.link_faces)==2:
                f0,f1=e_.link_faces;edges.append((offset+f0.index,offset+f1.index,f0.normal.angle(f1.normal,0.0),e_.calc_length()))
        offset+=len(bm.faces);bm.free()
    return {k:np.asarray(v) for k,v in F.items()},(np.array(edges) if edges else np.zeros((0,4))),offset

def view_vector():
    e_=math.radians(cam['elevation_deg']);az=math.radians(cam.get('azimuth_deg',0))
    return Vector((math.cos(e_)*math.cos(az),math.cos(e_)*math.sin(az),-math.sin(e_)))

def visible_area(meshes,n):
    """area x facing for faces whose centre sees the camera (only the painted copies occlude)."""
    view=-view_vector()
    for c in meshes:c.hide_render=False;c.hide_viewport=False
    for o in bpy.data.objects:
        if o not in meshes:o.hide_viewport=True
    bpy.context.view_layer.update();dg2=bpy.context.evaluated_depsgraph_get();vis=np.zeros(n);k=0
    for c in meshes:
        for p_ in c.data.polygons:
            facing=p_.normal.dot(view)
            if facing>0:
                hit,*_=scene.ray_cast(dg2,p_.center+p_.normal*1e-3,view)
                if not hit:vis[k]=p_.area*facing
            k+=1
    return vis

def cut_decals(c,paint):
    """Cut the mesh along texture decal outlines (UV space). Returns the number of triangles cut."""
    me=c.data;src=bmesh.new();src.from_mesh(me);bmesh.ops.triangulate(src,faces=src.faces[:]);uv=src.loops.layers.uv.active
    if uv is None:src.free();return 0
    regs={}
    for mat in me.materials:
        img=base_image(mat)
        if img is not None and img.name not in regs:
            d_=DECALS.get(Path(bpy.path.abspath(img.filepath)).name,{});regs[img.name]=([np.array(pc) for pc in d_.get('pieces',[])],[r+1 for r in d_.get('piece_region',[])])
    out=bmesh.new();ouv=out.loops.layers.uv.new('UVMap');odl=out.faces.layers.int.new('decal');cut=0
    for f in src.faces:
        loops=list(f.loops);P3=np.array([l.vert.co[:] for l in loops]);UV=np.array([l[uv].uv[:] for l in loops])
        mat=me.materials[f.material_index] if f.material_index<len(me.materials) else None;img=base_image(mat)
        pieces,plab=regs.get(img.name,([],[])) if img is not None else ([],[])
        det=(UV[1,0]-UV[0,0])*(UV[2,1]-UV[0,1])-(UV[1,1]-UV[0,1])*(UV[2,0]-UV[0,0])
        if pieces and abs(det)>1e-12 and UV.min()>=0 and UV.max()<=1:
            if det<0:UV=UV[::-1].copy();P3=P3[::-1].copy()
            parts=dc.split_polygon(UV,pieces,labels=plab)
            if any(d for _,d in parts):cut+=1
            Ai=np.linalg.inv(np.array([[UV[0,0],UV[1,0],UV[2,0]],[UV[0,1],UV[1,1],UV[2,1]],[1,1,1]]))
            polys=[([Vector((Ai@np.array([q[0],q[1],1.0]))@P3) for q in poly],poly,dec) for poly,dec in parts]
        else:
            polys=[([Vector(p) for p in P3],[tuple(q) for q in UV],False)]
        for pts,uvs,dec in polys:
            if len(pts)<3:continue
            try:nf=out.faces.new([out.verts.new(p) for p in pts])
            except ValueError:continue
            nf.material_index=f.material_index;nf[odl]=int(dec) if dec else 0  # decal region id + 1
            for l,q in zip(nf.loops,uvs):l[ouv].uv=q
            nf.normal_update()
            if nf.normal.dot(f.normal)<0:nf.normal_flip()
    bmesh.ops.remove_doubles(out,verts=out.verts[:],dist=1e-5)
    out.to_mesh(me);me.update();out.free();src.free();return cut

dg=bpy.context.evaluated_depsgraph_get();meshes=[]
for o in [o for o in bpy.data.objects if o.name in wanted]:
    me=bpy.data.meshes.new_from_object(o.evaluated_get(dg),preserve_all_data_layers=True,depsgraph=dg);me.transform(o.matrix_world)
    c=bpy.data.objects.new('PAINT_'+o.name,me);scene.collection.objects.link(c);meshes.append(c)
F,E,n=face_table(meshes)
vis=visible_area(meshes,n)
roof=rules.roof_height(F['z'],F['nz'],vis);paint=rules.paint_albedo(F['alb'],vis)
cut_faces=0
if P['decals'] and DECALS:
    cut_faces=sum(cut_decals(c,paint) for c in meshes);F,E,n=face_table(meshes)

parent=np.arange(n)
def find(i):
    while parent[i]!=i:parent[i]=parent[parent[i]];i=parent[i]
    return i
i0,i1=E[:,0].astype(int),E[:,1].astype(int)
ok=(E[:,2]<math.radians(P['crease_deg']))&(np.abs(F['alb'][i0]-F['alb'][i1])<=P['texture_step'])&(F['region'][i0]==F['region'][i1])
for a,b in E[ok][:,:2].astype(int):
    ra,rb=find(a),find(b)
    if ra!=rb:parent[ra]=rb
def labels():return np.array([find(i) for i in range(n)])
min_area=P['min_area_px']/ppm**2
for _ in range(20):  # merge small patches into the neighbour with the longest shared edge (same decal region)
    lab=labels();area=np.bincount(lab,weights=F['area'],minlength=n);dflag=np.full(n,-2);dflag[lab]=F['region']  # every face of a patch shares one decal region (-1 = none)
    la,lb=lab[i0],lab[i1];m=la!=lb
    best={}
    for a,b,L in zip(la[m],lb[m],E[m,3]):
        for s,o in ((a,b),(b,a)):
            if area[s]<min_area and dflag[s]==dflag[o]:best.setdefault(s,{});best[s][o]=best[s].get(o,0)+L
    if not best:break
    for s,nb in sorted(best.items(),key=lambda kv:area[kv[0]]):
        o=max(nb,key=nb.get);rs,ro=find(s),find(o)
        if rs!=ro:parent[rs]=ro
lab=labels();ids,inv=np.unique(lab,return_inverse=True)
w=F['area']
def wmedian(v):
    out_=np.zeros(len(ids))
    for k in range(len(ids)):
        sel=inv==k;vv=v[sel];ww=w[sel];o=np.argsort(vv);c=np.cumsum(ww[o]);out_[k]=vv[o][np.searchsorted(c,c[-1]/2)]
    return out_
alb=wmedian(F['alb']);hz=wmedian(F['z']);parea=np.bincount(inv,weights=w)
pdecal=np.bincount(inv,weights=F['decal']*w)>0.5*parea
# decal colour per patch from its region's darkness band (bright band -> grey_decal_light)
band_full={}
for name_,d_ in DECALS.items():
    for k_,bd in enumerate(d_.get('bands',[])):band_full[k_]=bd
def decal_colour(bd):
    """decal band -> colour: tone level / slat / grille / vent opening (very dark) / bright panel / grey panel"""
    if bd is None:return P['grey']
    lo_,hi_=bd
    if lo_=='tone':return P['tones'][min(int(hi_),len(P['tones'])-1)]
    if lo_=='slat':return P['slat']
    if lo_=='grille':return P['grille']
    if lo_>=paint:return P['grey_decal_light']
    if hi_ is not None and hi_<=15:return P['vent']
    return P['grey']
pcolour=[False]*len(ids)
for k_ in np.flatnonzero(pdecal):
    regs_=F['region'][inv==k_];regs_=regs_[regs_>=0];r_=int(np.bincount(regs_).argmax()) if len(regs_) else -1
    pcolour[k_]=decal_colour(band_full.get(r_))
la,lb=inv[i0],inv[i1];m=la!=lb
pairs=np.sort(np.stack([la[m],lb[m]],1),1);u,idx=np.unique(pairs,axis=0,return_inverse=True);shared=np.bincount(idx,weights=E[m,3])
# where each decal region shows on the canvas (for numbered review images)
regions_px={}
if P['decals'] and DECALS:
    vis2=visible_area(meshes,n);q_=view_vector().to_track_quat('-Z','Y');right=q_@Vector((1,0,0));up=q_@Vector((0,1,0))
    for r in sorted(set(F['region'].tolist())-{-1}):
        sel=(F['region']==r)&(vis2>0)
        if not sel.any():continue
        C=np.average(F['centre'][sel],axis=0,weights=vis2[sel]);q=Vector(C)-Vector(cam['centre'])
        regions_px[int(r)]=dict(x=float(N/2+q.dot(right)*ppm),y=float(N/2-q.dot(up)*ppm),visible_m2=float(vis2[sel].sum()))
colour=rules.colour_regions(np.arange(len(ids)),alb,hz,parea,u,shared,roof,paint,P,decal=pcolour if (P['decals'] and DECALS) else None)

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
        bd=band_full.get(int(F['region'][start+i])) if F['region'][start+i]>=0 else None
        if not (bd and bd[0]=='tone'):
            cc=F['centre'][start+i]
            for bx in P.get('colour_boxes',[]):
                if all(bx['box'][0][a_]<=cc[a_]<=bx['box'][1][a_] for a_ in range(3)):
                    # rubber etc.: faces clearly darker than the paint keep a dark colour inside the box
                    hexc=bx['dark'] if ('dark' in bx and F['alb'][start+i]<paint-P['paint_tolerance']) else bx['colour']
        if hexc not in slots:slots[hexc]=len(me.materials);me.materials.append(emission(hexc))
        p.material_index=slots[hexc]
    start+=len(me.polygons)
    if P['simplify_deg']>0:
        mod=c.modifiers.new('planar','DECIMATE');mod.decimate_type='DISSOLVE';mod.angle_limit=math.radians(P['simplify_deg']);mod.delimit={'MATERIAL'}
        with bpy.context.temp_override(object=c,active_object=c):bpy.ops.object.modifier_apply(modifier=mod.name)
for l in [o for o in bpy.data.objects if o.type=='LIGHT']:l.hide_render=True
d=view_vector()
cd=bpy.data.cameras.new('paint');cd.type='ORTHO';cd.ortho_scale=cam['ortho_scale'];cd.clip_end=1000;co=bpy.data.objects.new('paint',cd);scene.collection.objects.link(co)
co.location=Vector(cam['centre'])-d*200;co.rotation_mode='QUATERNION';co.rotation_quaternion=d.to_track_quat('-Z','Y');scene.camera=co
scene.render.engine='CYCLES';scene.cycles.use_denoising=False;scene.render.film_transparent=True
scene.view_settings.view_transform='Standard';scene.view_settings.look='None';scene.view_settings.exposure=0;scene.view_settings.gamma=1
scene.render.image_settings.file_format='PNG';scene.render.image_settings.color_mode='RGBA';scene.render.image_settings.color_depth='8';scene.render.dither_intensity=0
scene.render.resolution_percentage=100
for name,res,samples,filt in (('paint.png',2*N,16,1.5),('paint_flat.png',N,1,0.01)):
    scene.cycles.samples=samples;scene.render.filter_size=filt;scene.render.resolution_x=scene.render.resolution_y=res
    scene.render.filepath=str(out/name);bpy.ops.render.render(write_still=True)
if P.get('debug_regions'):  # decal regions in distinct colours (exact flat render) for numbered review images
    import colorsys
    for c,(s0,s1) in zip(meshes,[(0,0)]*len(meshes)):pass
    reg_mats={}
    def reg_mat(r):
        if r not in reg_mats:
            if r<0:col='#d8d8d8'
            else:
                rr,gg,bb=colorsys.hsv_to_rgb(((r*0.618034)%1),0.85,0.95);col='#%02x%02x%02x'%(int(rr*255),int(gg*255),int(bb*255))
            reg_mats[r]=emission(col)
        return reg_mats[r]
    bm_regions=[]
    for c in meshes:
        dl=c.data.attributes.get('decal');vals=[0]*len(c.data.polygons)
        if dl is not None:dl.data.foreach_get('value',vals)
        me=c.data;me.materials.clear();slots={}
        for p_,v in zip(me.polygons,vals):
            r=int(v)-1
            if r not in slots:slots[r]=len(me.materials);me.materials.append(reg_mat(r))
            p_.material_index=slots[r]
    scene.cycles.samples=1;scene.render.filter_size=0.01;scene.render.resolution_x=scene.render.resolution_y=N
    scene.render.filepath=str(out/'decal_ids.png');bpy.ops.render.render(write_still=True)
    (out/'decal_ids.json').write_text(json.dumps({str(r):'#%02x%02x%02x'%tuple(int(round(((x/12.92 if False else x)**(1/2.4)*1.055-0.055 if x>0.0031308 else 12.92*x)*255)) for x in m.node_tree.nodes['Emission'].inputs[0].default_value[:3]) for r,m in reg_mats.items()}))
faces_after=sum(len(c.data.polygons) for c in meshes)
(out/'patches.json').write_text(json.dumps(dict(params=P,decal_regions_px=regions_px,decal_cut_triangles=int(cut_faces),decal_patches=int(pdecal.sum()),visible_faces=int((vis>0).sum()),
    faces=int(n),faces_after_simplify=int(faces_after),patches=int(len(ids)),roof_m=roof,paint_albedo_lum=paint,
    colours={h:int(sum(1 for v in colour.values() if v==h)) for h in sorted(set(colour.values()))}),indent=1))
bpy.ops.wm.save_as_mainfile(filepath=str(out/'painted.blend'),compress=True)
print('PAINT_DONE',n,'faces',len(ids),'patches',faces_after,'after simplify; roof',round(roof,3),'paint',round(paint,1),'decal tris',cut_faces)
