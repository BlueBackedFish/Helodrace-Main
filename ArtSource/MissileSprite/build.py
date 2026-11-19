"""Shared missile builder: source model -> painted, unlit role-material model + top-down render layer for sprite.py.

  blender -b --python-exit-code 1 --python ArtSource/MissileSprite/build.py -- <missile dir>

Style of the existing CAS missile sprites (Textures/Effects/CAS/Bombs, hand-traced from models). Per missile folder:
  source.json  model (glb / fbx / obj), model_sha256, format, textures (optional: material -> base colour image to link)
  style.json   prefix, keep_objects (optional), orient, parts, material_roles, texture_roles, band_rules,
               facing_bands, simplify_planar_deg, sprite, palettes, default_palette
Steps:
  1. import, bake transforms, keep `keep_objects` (all meshes when absent)
  2. orient: missile axis -> +Y with the nose at +Y (`orient.axis` source axis, `orient.nose` 'auto' = the end whose
     cross-section is smaller, or '+' / '-'), `orient.roll_deg` about the axis; centred on the axis
  3. join objects into `parts`; each `band_rules` entry finds dense texture-colour clusters along Y on the skin
     (faces of `materials` at least `skin_min_radius` from the axis, normal within `radial_normal_min` of radial when
     set) with a fine barycentric grid and cuts them in as rings (bisect planes) -> its role
  4. roles: material_roles by source material, then texture_roles by the face's texture colour (median of centre
     + midpoints), then rings, else body_1..body_4 by top-down facing (normal z, `facing_bands.nz`), or all body_1
     when `facing_bands.single` is true; `fin_role` first takes faces at least `min_radius` from the axis or facing
     sideways (radial component <= max_radial_normal, axial <= max_axial_normal): wings / fins in their own colour
  5. planar dissolve inside each role, materials '<prefix> <role>' from the palette, exact-colour sprite render
     (nose at sprite.nose_px, tail at sprite.nozzle_px), 1024 iso review render, <prefix>.blend
"""
from pathlib import Path
import bpy,bmesh,json,sys,math,hashlib
import numpy as np
from mathutils import Vector,Matrix
HERE=Path(__file__).resolve().parent;sys.path.insert(0,str(HERE.parent/'PropAssets'));import modeling as m
D=Path(sys.argv[sys.argv.index('--')+1]).resolve();OUT=D/'output';OUT.mkdir(exist_ok=True)
style=json.loads((D/'style.json').read_text(encoding='utf-8'));source=json.loads((D/'source.json').read_text(encoding='utf-8'));PX=style['prefix']
model=Path(source['model']);assert hashlib.sha256(model.read_bytes()).hexdigest()==source['model_sha256']
scene=m.start();fmt=source['format']
if fmt=='glb':bpy.ops.import_scene.gltf(filepath=str(model))
elif fmt=='fbx':bpy.ops.import_scene.fbx(filepath=str(model))
elif fmt=='obj':bpy.ops.wm.obj_import(filepath=str(model))
bpy.context.view_layer.update()
for mn,tp in source.get('textures',{}).items():  # base colours the model file does not link (source.json textures: material -> image)
    mt=bpy.data.materials.get(mn);b=mt.node_tree.nodes.get('Principled BSDF') if mt else None;assert b,mn
    tn=mt.node_tree.nodes.new('ShaderNodeTexImage');tn.image=bpy.data.images.load(tp);mt.node_tree.links.new(tn.outputs['Color'],b.inputs['Base Color'])
for o in [o for o in bpy.data.objects if o.type=='MESH']:
    me=o.data.copy();me.transform(o.matrix_world);o.data=me;o.parent=None;o.matrix_world=Matrix.Identity(4)
for o in [o for o in bpy.data.objects if o.type!='MESH' or (style.get('keep_objects') and o.name not in style['keep_objects'])]:bpy.data.objects.remove(o)
meshes=[o for o in bpy.data.objects if o.type=='MESH'];report={'parts':{}}

# ---- orient: axis -> +Y, nose +Y, centred on the axis
ori=style.get('orient',{'axis':'Y','nose':'+'});ax='XYZ'.index(ori['axis'].lstrip('+-'))
P=np.vstack([[v.co[:] for v in o.data.vertices] for o in meshes]);lo,hi=P[:,ax].min(),P[:,ax].max();L=hi-lo;oth=[i for i in range(3) if i!=ax]
cen=(P.min(0)+P.max(0))/2  # bounding-box centre (fins make the cross-section symmetric)
def end_radius(sel):q=P[sel][:,oth]-cen[oth];return float(np.median(np.hypot(q[:,0],q[:,1])))
nose_sign=ori.get('nose','auto')
if nose_sign=='auto':nose_sign='+' if end_radius(P[:,ax]>=hi-0.03*L)<end_radius(P[:,ax]<=lo+0.03*L) else '-'
R=np.zeros((3,3));R[1,ax]=1 if nose_sign=='+' else -1;R[0,oth[0]]=1;R[2,oth[1]]=1
if np.linalg.det(R)<0:R[0]*=-1
rr=math.radians(ori.get('roll_deg',0));Ry=np.array([[math.cos(rr),0,math.sin(rr)],[0,1,0],[-math.sin(rr),0,math.cos(rr)]]);M=Ry@R
T=Matrix.Identity(4);tr=-M@cen  # new = M (p - centre)
for i in range(3):
    for j in range(3):T[i][j]=M[i,j]
    T[i][3]=tr[i]
for o in meshes:o.data.transform(T)
report['orient']=dict(source_axis=ori['axis'],nose=nose_sign,roll_deg=ori.get('roll_deg',0))

# ---- texture lookup per source material (base colour image)
def base_image(mat):
    if not mat or not mat.use_nodes:return None
    for n in mat.node_tree.nodes:
        if n.type=='BSDF_PRINCIPLED' and n.inputs['Base Color'].is_linked and n.inputs['Base Color'].links[0].from_node.type=='TEX_IMAGE':return n.inputs['Base Color'].links[0].from_node.image
    for n in mat.node_tree.nodes:
        if n.type=='TEX_IMAGE' and n.image and not any(k in n.image.name.lower() for k in ('normal','_n.','_nm','_ao','rough','metal','_s.')):return n.image
    return None
TEXC={}
def tex_of(mat):
    img=base_image(mat)
    if img is None:return None
    if img.name not in TEXC:
        w,h=img.size;px=np.empty(w*h*img.channels,np.float32);img.pixels.foreach_get(px);TEXC[img.name]=px.reshape(h,w,img.channels)[...,:3]*255
    return TEXC[img.name]
def sample(t,U):return t[(np.mod(U[:,1],1)*(t.shape[0]-1)).astype(int),(np.mod(U[:,0],1)*(t.shape[1]-1)).astype(int)]
def colour_test(C,rule):
    C=np.atleast_2d(C);ok=np.ones(len(C),bool)
    if 'min' in rule:ok&=(C>=np.array(rule['min'])).all(1)
    if 'max' in rule:ok&=(C<=np.array(rule['max'])).all(1)
    if 'min_r_minus_b' in rule:ok&=C[:,0]-C[:,2]>=rule['min_r_minus_b']
    if 'min_r_minus_g' in rule:ok&=C[:,0]-C[:,1]>=rule['min_r_minus_g']
    if 'max_lum' in rule:ok&=(0.2126*C[:,0]+0.7152*C[:,1]+0.0722*C[:,2])<=rule['max_lum']
    if 'min_lum' in rule:ok&=(0.2126*C[:,0]+0.7152*C[:,1]+0.0722*C[:,2])>=rule['min_lum']
    if 'max_chroma' in rule:ok&=(C.max(1)-C.min(1))<=rule['max_chroma']
    return ok

ROLES=[k for k in style['palettes'][style['default_palette']] if not k.endswith('basis')]
mats={r:m.material(f'{PX} {r}',(128,128,128)) for r in ROLES};objects={}
for part,names in style['parts'].items():
    free=[o for o in bpy.data.objects if o.type=='MESH' and o not in objects.values()]  # joins remove objects: look up fresh
    objs=[o for o in free if o.name in names] if names!=['*'] else free;assert objs,(part,names)
    with bpy.context.temp_override(active_object=objs[0],selected_editable_objects=objs,selected_objects=objs):bpy.ops.object.join()
    o=objs[0];o.name=f'{PX} {part}';o.data.name=o.name;objects[part]=o;before=len(o.data.polygons);srcm=list(o.data.materials)
    bm=bmesh.new();bm.from_mesh(o.data);bmesh.ops.remove_doubles(bm,verts=bm.verts,dist=1e-5);uvl=bm.loops.layers.uv.active
    rings=[]  # (role, a, b, rule)
    def skin(f,rule):
        if rule.get('materials') and (srcm[f.material_index] is None or srcm[f.material_index].name not in rule['materials']):return False
        c=f.calc_center_median();r=math.hypot(c.x,c.z)
        if r<rule.get('skin_min_radius',0):return False
        if rule.get('radial_normal_min') is not None and r>0 and abs(f.normal.x*c.x/r+f.normal.z*c.z/r)<rule['radial_normal_min']:return False
        return True
    for rule in style.get('band_rules',[]):
        if part not in rule.get('parts',[part]):continue
        n_=rule.get('grid',40);A=np.array([(i/n_,j/n_) for i in range(n_+1) for j in range(n_+1-i)]);Wb=np.c_[1-A.sum(1),A];ys=[]
        for f in bm.faces:
            if not skin(f,rule):continue
            t=tex_of(srcm[f.material_index]);Lp=list(f.loops)
            if t is None:continue
            for k in range(1,len(Lp)-1):
                tri=(Lp[0],Lp[k],Lp[k+1]);U=Wb@np.array([l[uvl].uv[:] for l in tri]);Y=Wb@np.array([l.vert.co.y for l in tri])
                ys+=Y[colour_test(sample(t,U),rule)].tolist()
        ys.sort();cl=[]
        for y in ys:
            if cl and y-cl[-1][1]<=rule['merge_gap_m']:cl[-1][1]=y;cl[-1][2]+=1
            else:cl.append([y,y,1])
        top=max(c[2] for c in cl) if cl else 0;report.setdefault('clusters',{})[rule['role']]=[[round(a,5),round(b,5),n] for a,b,n in sorted(cl,key=lambda x:-x[2])[:8]]
        found=[[a,b] for a,b,c in cl if c>=rule['min_cluster_fraction']*top and b-a>=rule['min_length_m']]
        for a,b in found:
            for y in (a,b):bmesh.ops.bisect_plane(bm,geom=bm.verts[:]+bm.edges[:]+bm.faces[:],plane_co=(0,y,0),plane_no=(0,1,0))
            rings.append((rule['role'],a,b,rule))
        report.setdefault('bands',{}).setdefault(rule['role'],[]).extend([[round(a,4),round(b,4)] for a,b in found])
    bm.faces.ensure_lookup_table();role=[];t_=style['facing_bands']['nz']
    for f in bm.faces:
        s=srcm[f.material_index].name if srcm[f.material_index] else '';c=f.calc_center_median();r=None
        if s in style.get('material_roles',{}):r=style['material_roles'][s]
        if r is None and style.get('texture_roles') and uvl is not None and tex_of(srcm[f.material_index]) is not None:
            q=np.array([l[uvl].uv[:] for l in f.loops]);cc=q.mean(0);C=np.median(sample(tex_of(srcm[f.material_index]),np.vstack([cc,(q+cc)/2])),0)
            for tr in style['texture_roles']:
                if (not tr.get('parts') or part in tr['parts']) and colour_test(C,tr)[0]:r=tr['role'];break
        if r is None:
            for rl,a,b,rule in rings:
                if a-1e-5<=c.y<=b+1e-5 and skin(f,rule):r=rl;break
        fr=style.get('fin_role')
        if r is None and fr and (not fr.get('parts') or part in fr['parts']):  # wings / fins: outside the body, or facing sideways (not radial, not axial)
            rad=math.hypot(c.x,c.z);radial=abs(f.normal.x*c.x/rad+f.normal.z*c.z/rad) if rad>0 else 0
            if rad>=fr['min_radius'] or (radial<=fr['max_radial_normal'] and abs(f.normal.y)<=fr['max_axial_normal']):r=fr['role']
        if r is None and style['facing_bands'].get('single'):r='body_1'  # one body colour, no facing steps
        if r is None:nz=f.normal.z;r='body_1' if nz>t_[0] else 'body_2' if nz>t_[1] else 'body_3' if nz>t_[2] else 'body_4'
        role.append(r)
    o.data.materials.clear()
    for r in ROLES:o.data.materials.append(mats[r])
    for f,r in zip(bm.faces,role):f.material_index=ROLES.index(r)
    bm.to_mesh(o.data);bm.free()
    with bpy.context.temp_override(object=o,active_object=o):
        md=o.modifiers.new('planar','DECIMATE');md.decimate_type='DISSOLVE';md.angle_limit=math.radians(style['simplify_planar_deg']);md.delimit={'MATERIAL'}
        bpy.ops.object.modifier_apply(modifier=md.name)
    report['parts'][part]=dict(source_faces=before,faces=len(o.data.polygons),roles=sorted(set(role)))
for img in list(bpy.data.images):bpy.data.images.remove(img)
for mt in [mt for mt in bpy.data.materials if mt.users==0]:bpy.data.materials.remove(mt)

def set_palette(name):
    pal=style['palettes'][name]
    for r,mt in mats.items():
        hx=pal[r];lin=tuple((lambda c:c/12.92 if c<=.04045 else ((c+.055)/1.055)**2.4)(int(hx[i:i+2],16)/255) for i in (1,3,5))+(1,)
        mt.diffuse_color=lin;mt.node_tree.nodes['Emission'].inputs[0].default_value=lin
    scene['palette']=name

sp=style['sprite'];B=np.array([v.co[:] for o in objects.values() for v in o.data.vertices]);nose,tail=B[:,1].max(),B[:,1].min()
ppm=(sp['nozzle_px']-sp['nose_px'])/(nose-tail);scale=sp['canvas']/ppm;cy=nose-(sp['canvas']/2-sp['nose_px'])/ppm
cd=bpy.data.cameras.new(f'{PX} sprite');cd.type='ORTHO';cd.ortho_scale=scale;cam=bpy.data.objects.new(f'{PX} sprite',cd);scene.collection.objects.link(cam)
cam.location=(0,cy,10);cam.rotation_euler=(0,0,0)  # looks down -Z, image up = +Y (nose)
iso=m.camera(f'{PX} iso',-35,30,1.23*(nose-tail),(0,0,0))
for name in style['palettes']:
    set_palette(name)
    scene.cycles.samples=1;scene.render.filter_size=0.01;m.render(OUT/f'render_{name}.png',cam,sp['canvas']*sp.get('supersample',1))  # exact palette at supersample x canvas; sprite.py averages it down
    scene.cycles.samples=16;scene.render.filter_size=1.5;m.render(OUT/f'iso_{name}.png',iso,1024)
set_palette(style['default_palette']);scene.camera=cam
m.save(OUT/f'{PX.lower()}.blend')
report.update(length_m=round(float(nose-tail),4),max_diameter_m=round(float(2*np.hypot(B[:,0],B[:,2]).max()),4),sprite_ppm=round(ppm,2),
    materials=[f'{PX} {r}' for r in ROLES],palettes=list(style['palettes']),lighting='Constant emission only',in_game_tested=False)
(OUT/'model_validation.json').write_text(json.dumps(report,indent=1)+'\n');print('MISSILE_PASS',PX,json.dumps(report))
