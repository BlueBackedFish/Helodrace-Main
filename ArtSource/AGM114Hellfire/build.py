"""AGM-114 Hellfire: GLB -> painted, unlit role-material model + top-down render layer for sprite.py.

  blender -b --python-exit-code 1 --python ArtSource/AGM114Hellfire/build.py
Model: the pinned GLB (source.json), metres, nose +Y, up +Z (1.63 m, the real length). Parts per style.json.
Paint (style of the existing CAS missile sprites, hand-traced from models):
  - yellow texture bands become rings cut into the body with bisect planes -> 'band'
  - source HF_dark -> 'dark', HF_metal -> 'metal', HF_glass -> 'dome'
  - everything else steps by top-down facing (normal z) -> body_1..body_4 (centre stripe lightest)
Materials 'AGM114 <role>' take palette colours from style.json (switch with --palette <name>).
Writes output/agm114.blend and output/render_<palette>.png (RGBA, sprite camera, no outline / flame).
"""
from pathlib import Path
import bpy,bmesh,json,sys,math,hashlib
import numpy as np
from mathutils import Vector,Matrix
ROOT=Path(__file__).resolve().parent;OUT=ROOT/'output';OUT.mkdir(exist_ok=True)
sys.path.insert(0,str(ROOT.parent/'PropAssets'));import modeling as m
style=json.loads((ROOT/'style.json').read_text());source=json.loads((ROOT/'source.json').read_text())
glb=Path(source['glb']);assert hashlib.sha256(glb.read_bytes()).hexdigest()==source['glb_sha256']
scene=m.start();bpy.ops.import_scene.gltf(filepath=str(glb));bpy.context.view_layer.update()
for o in [o for o in bpy.data.objects if o.type=='MESH']:
    me=o.data.copy();me.transform(o.matrix_world);o.data=me;o.parent=None;o.matrix_world=Matrix.Identity(4)
for o in [o for o in bpy.data.objects if o.type!='MESH']:bpy.data.objects.remove(o)
tex=None
for img in bpy.data.images:
    if 'detail' in img.name:tex=img
w,h=tex.size;px=np.empty(w*h*4,np.float32);tex.pixels.foreach_get(px);TEX=px.reshape(h,w,4)[...,:3]*255
ROLES=['body_1','body_2','body_3','body_4','band','metal','dark','dome']
mats={r:m.material('AGM114 '+r,(128,128,128)) for r in ROLES}
bd=style['band_detect'];objects={};report={'parts':{}}

def uv_rgb(f,uvl):
    q=np.array([l[uvl].uv[:] for l in f.loops]);c=q.mean(0);pts=np.vstack([c,(q+c)/2])
    xs=(np.mod(pts[:,0],1)*(w-1)).astype(int);ys=(np.mod(pts[:,1],1)*(h-1)).astype(int);return np.median(TEX[ys,xs],0)
def yellow(c):return c[0]>=bd['min_r'] and c[1]>=bd['min_g'] and c[2]<=bd['max_b'] and c[0]-c[2]>=bd['min_r_minus_b']

for part,names in style['parts'].items():
    objs=[bpy.data.objects[n] for n in names]
    with bpy.context.temp_override(active_object=objs[0],selected_editable_objects=objs,selected_objects=objs):bpy.ops.object.join()
    o=objs[0];o.name='AGM114 '+part;o.data.name=o.name;objects[part]=o;before=len(o.data.polygons)
    src=[mt.name for mt in o.data.materials]
    bm=bmesh.new();bm.from_mesh(o.data);bmesh.ops.remove_doubles(bm,verts=bm.verts,dist=1e-5);uvl=bm.loops.layers.uv.active
    rings=[]
    if part=='Body':
        # yellow warhead / motor bands are painted inside long skin panels: sample a fine barycentric grid (40 steps)
        # over every skin triangle, keep clusters of yellow hits along Y that are dense (a full ring, not warning
        # text or specks), and cut the body there with bisect planes
        n_=bd['grid'];A=np.array([(i/n_,j/n_) for i in range(n_+1) for j in range(n_+1-i)]);Wb=np.c_[1-A.sum(1),A];ys=[]
        for f in bm.faces:
            if src[f.material_index]!='HF_body' or math.hypot(f.calc_center_median().x,f.calc_center_median().z)<0.08:continue
            L=list(f.loops)
            for k in range(1,len(L)-1):
                tri=(L[0],L[k],L[k+1]);U=Wb@np.array([l[uvl].uv[:] for l in tri]);Y=Wb@np.array([l.vert.co.y for l in tri])
                C=TEX[(np.mod(U[:,1],1)*(h-1)).astype(int),(np.mod(U[:,0],1)*(w-1)).astype(int)]
                m_=(C[:,0]>=bd['min_r'])&(C[:,1]>=bd['min_g'])&(C[:,2]<=bd['max_b'])&(C[:,0]-C[:,2]>=bd['min_r_minus_b']);ys+=Y[m_].tolist()
        ys.sort();cl=[]
        for y in ys:
            if cl and y-cl[-1][1]<=bd['merge_gap_m']:cl[-1][1]=y;cl[-1][2]+=1
            else:cl.append([y,y,1])
        top=max(c[2] for c in cl) if cl else 0
        rings=[[a,b] for a,b,c in cl if c>=bd['min_cluster_fraction']*top and b-a>=bd['min_length_m']]
        for a,b in rings:
            for y in (a,b):
                geom=bm.verts[:]+bm.edges[:]+bm.faces[:];bmesh.ops.bisect_plane(bm,geom=geom,plane_co=(0,y,0),plane_no=(0,1,0))
        report['bands_y_m']=[[round(a,4),round(b,4)] for a,b in rings];report['yellow_clusters']=[[round(a,3),round(b,3),c] for a,b,c in cl]
    bm.faces.ensure_lookup_table();role=[]
    for f in bm.faces:
        s=src[f.material_index];c=f.calc_center_median();nz=f.normal.z
        if s=='HF_glass':r='dome'
        elif s=='HF_dark':r='dark'
        elif s=='HF_metal':r='metal'
        elif part=='Body' and any(a-1e-5<=c.y<=b+1e-5 for a,b in rings) and math.hypot(c.x,c.z)>=0.08:r='band'
        else:t=style['facing_bands']['nz'];r='body_1' if nz>t[0] else 'body_2' if nz>t[1] else 'body_3' if nz>t[2] else 'body_4'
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

# sprite camera: top-down, nose up; nose at nose_px, nozzle (body tail end) at nozzle_px on the 512 canvas
sp=style['sprite'];B=np.array([v.co[:] for o in objects.values() for v in o.data.vertices]);nose,tail=B[:,1].max(),B[:,1].min()
ppm=(sp['nozzle_px']-sp['nose_px'])/(nose-tail);scale=sp['canvas']/ppm;cy=nose-(sp['canvas']/2-sp['nose_px'])/ppm
cd=bpy.data.cameras.new('AGM114 sprite');cd.type='ORTHO';cd.ortho_scale=scale;cam=bpy.data.objects.new('AGM114 sprite',cd);scene.collection.objects.link(cam)
cam.location=(0,cy,10);cam.rotation_euler=(0,0,0)  # looks down -Z, image up = +Y (nose)
iso=m.camera('AGM114 iso',-35,30,2.0,(0,0,0))
for name in style['palettes']:
    set_palette(name)
    scene.cycles.samples=1;scene.render.filter_size=0.01;m.render(OUT/f'render_{name}.png',cam,sp['canvas'])  # exact palette like the crisp CAS sprites
    scene.cycles.samples=16;scene.render.filter_size=1.5;m.render(OUT/f'iso_{name}.png',iso,1024)
set_palette(style['default_palette']);scene.camera=cam
m.save(OUT/'agm114.blend')
report.update(length_m=round(float(nose-tail),4),max_diameter_m=round(float(2*np.hypot(B[:,0],B[:,2]).max()),4),sprite_ppm=round(ppm,2),
    materials=['AGM114 '+r for r in ROLES],palettes=list(style['palettes']),lighting='Constant emission only',in_game_tested=False)
(OUT/'model_validation.json').write_text(json.dumps(report,indent=1)+'\n');print('AGM114_PASS',json.dumps(report))
