"""Cut MH-60M parts out of the MH-60M DAP model, aligned onto the UH-60M low-poly (VectorTrace modification step 1).

  blender -b <UH60M.blend> --python-exit-code 1 --python ArtSource/VectorTrace/mod_extract.py -- <mod.json> <out parts.blend>

Alignment: ArtSource/MH60M/canonical.py frame (+X right, +Y nose, +Z up, origin under the main rotor), mirrored to the
UH-60M frame (nose -Y, starboard -X), hub moved to y=hub_y (+shift_y), ground to z=ground_z, then scaled per axis about the hub foot. `scale` [x, y, z] and
`shift_y` come from a grid search maximising the share of MH body vertices within 4 cm of the UH-60M skin: the UH
low-poly is about 8% narrower and 5% shorter than the MH-60M model at the same height (the rotor blades are not used).
A connected piece of the MH mesh belongs to a part when it lies fully inside the part box, its median distance to the
UH-60M skin is at least `min_dist` (pieces lying on the skin are the MH copy of panels the UH already has), and the
optional filters pass: `min_abs_x` (piece reaches that far sideways: stub wings, not cabin panels), `axis` [x, z, r]
(piece within r of a line along Y: the probe tube and its fittings). Each part becomes object 'Mod <name>'.
"""
import bpy,bmesh,sys,json
from pathlib import Path
import numpy as np
from mathutils import Matrix,Vector
from mathutils.bvhtree import BVHTree
args=sys.argv[sys.argv.index('--')+1:];cfg=json.loads(Path(args[0]).read_text(encoding='utf-8'));out=Path(args[1])
R=Path(__file__).resolve().parents[1];sys.path.insert(0,str(R/'MH60M'));import canonical as cn
A=cfg['align']
uh=[bpy.data.objects[n] for n in A['skin_objects']]
bpy.ops.wm.obj_import(filepath=cfg['mh_obj']);mh=bpy.context.selected_objects[0];mh.matrix_world=Matrix.Identity(4)
B=np.array([v.co[:] for v in mh.data.vertices]);C=cn.to_canonical(B)  # importer keeps the file's raw coordinates
S=np.broadcast_to(np.array(A.get('scale',1.0),float),(3,));Wd=np.stack([-C[:,0]*S[0],-C[:,1]*S[1]+A['hub_y']+A.get('shift_y',0),C[:,2]*S[2]+A['ground_z']],-1)
for v,c in zip(mh.data.vertices,Wd):v.co=c
def bvh(o):
    bm=bmesh.new();bm.from_mesh(o.data);bm.transform(o.matrix_world);return BVHTree.FromBMesh(bm)
T=[bvh(o) for o in uh]
bm=bmesh.new();bm.from_mesh(mh.data);bm.faces.ensure_lookup_table();seen=set();pick={k:[] for k in cfg['parts']}
for f in bm.faces:
    if f.index in seen:continue
    st=[f];seen.add(f.index);ids=[]
    while st:
        g=st.pop();ids.append(g.index)
        for e in g.edges:
            for h in e.link_faces:
                if h.index not in seen:seen.add(h.index);st.append(h)
    V=np.array([v.co[:] for i in ids for v in bm.faces[i].verts]);lo,hi=V.min(0),V.max(0)
    for k,b in cfg['parts'].items():
        if not(np.all(lo>=np.array(b['box'][0])) and np.all(hi<=np.array(b['box'][1]))):continue
        d=np.median([min(t.find_nearest(Vector(p))[3] for t in T) for p in V[::max(1,len(V)//30)]])
        if d>=b.get('min_dist',0.04) and np.abs(V[:,0]).max()>=b.get('min_abs_x',0) and \
           ('axis' not in b or np.hypot(V[:,0]-b['axis'][0],V[:,2]-b['axis'][1]).max()<=b['axis'][2]):pick[k]+=ids
        break
res={}
# contact points: part vertices that touched the rest of the MH mesh (brace ends on the MH skin). mod_parts.py `snap`
# pulls them onto the narrower UH skin, so the braces reach it.
rest=bmesh.new();rest.from_mesh(mh.data);rest.faces.ensure_lookup_table();used=set(i for ids in pick.values() for i in ids)
bmesh.ops.delete(rest,geom=[f for f in rest.faces if f.index in used],context='FACES');TR=BVHTree.FromBMesh(rest)
for k,ids in pick.items():
    o=mh.copy();o.data=mh.data.copy();o.name='Mod '+k;bpy.context.scene.collection.objects.link(o)
    b2=bmesh.new();b2.from_mesh(o.data);b2.faces.ensure_lookup_table();keep=set(ids)
    bmesh.ops.delete(b2,geom=[f for f in b2.faces if f.index not in keep],context='FACES');b2.to_mesh(o.data);b2.free()
    V=np.array([v.co[:] for v in o.data.vertices]);res[k]=dict(faces=len(o.data.polygons),lo=V.min(0).round(3).tolist(),hi=V.max(0).round(3).tolist())
    cd=cfg['parts'][k].get('contact_dist',0.03);CP=[p for p in V if TR.find_nearest(Vector(p),cd)[0] is not None]
    o['mh_contact']=np.array(CP).ravel().tolist();res[k]['contact_points']=len(CP)
bpy.data.objects.remove(mh)
bpy.ops.file.make_paths_absolute();bpy.ops.wm.save_as_mainfile(filepath=str(out))
print('MOD_EXTRACT',json.dumps(res))
