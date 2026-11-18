"""Cut weapons out of the MH-60M DAP lineup model as separate attachable objects on the modified UH-60M.

  blender -b <UH60M_mod.blend> --python-exit-code 1 --python ArtSource/VectorTrace/mod_weapons.py -- <mod.json> <out.blend>

The lineup OBJ (`lineup_obj`) holds six MH-60Ms side by side, each with its own weapon set (2: M230, 3: Hydra M261/M260,
5: Hellfire + Stinger ATAS, ...). A weapon object is moved from its aircraft to aircraft 1 by the difference of the two
'MH_60M_BASE' bodies (same mesh, lineup is a pure translation; checked: extents equal), then mapped to UH-60M coordinates
exactly like mod_extract.py (canonical.py, mirror, `align` scale/shift_y), then moved sideways like the stub wings
(mod_parts.json `attach.stub_wings`, minus that part's `overlap`) so it stays on its pylon. Each weapon (`weapons`:
name -> objects, faces, ...) becomes object 'Weapon <name>' with its own base-colour texture, low-polied by
mod_mesh.lowpoly. The weapons are not merged into the body: paint_model.py `layers` renders each one as its own sprite.
"""
import bpy,sys,json
from pathlib import Path
import numpy as np
HERE=Path(__file__).resolve().parent;sys.path.insert(0,str(HERE));import mod_mesh as mm
sys.path.insert(0,str(HERE.parent/'MH60M'));import canonical as cn
args=sys.argv[sys.argv.index('--')+1:];cfg=json.loads(Path(args[0]).read_text(encoding='utf-8'));out=Path(args[1])
A=cfg['align'];WP=cfg['weapons']
for o in [o for o in bpy.data.objects if o.name.startswith('Weapon ')]:bpy.data.objects.remove(o)  # re-run safe
before=set(bpy.data.objects)
bpy.ops.wm.obj_import(filepath=cfg['lineup_obj'])
imp=[o for o in bpy.data.objects if o not in before]
def raw(o):return np.array([v.co[:] for v in o.data.vertices])
byname={o.name:o for o in imp}
ref=raw(byname[cfg['lineup_reference_base']])
side_report=json.loads((out.parent/'mod_parts.json').read_text())['attach']['stub_wings'] if (out.parent/'mod_parts.json').exists() else [0,0]
ov=cfg['parts']['stub_wings'].get('attach',{}).get('overlap',0.01)
S=np.broadcast_to(np.array(A.get('scale',1.0),float),(3,))
report={}
for name,w in WP.items():
    base=raw(byname[w['base']]);off=base.mean(0)-ref.mean(0)
    ext=np.abs((base.max(0)-base.min(0))-(ref.max(0)-ref.min(0))).max()
    objs=[]
    for n in w['objects']:  # copies: the join below deletes its inputs, and two weapons may share a source object
        c=byname[n].copy();c.data=byname[n].data.copy();bpy.context.scene.collection.objects.link(c);objs.append(c)
    for o in objs:o.select_set(False)
    keep=objs[0]
    if len(objs)>1:  # one object per weapon (both sides)
        with bpy.context.temp_override(active_object=keep,selected_editable_objects=objs,selected_objects=objs):bpy.ops.object.join()
    keep.matrix_world.identity();P=raw(keep)-off;C=cn.to_canonical(P)
    Wd=np.stack([-C[:,0]*S[0],-C[:,1]*S[1]+A['hub_y']+A.get('shift_y',0),C[:,2]*S[2]+A['ground_z']],-1)
    for k_,sgn in ((0,-1),(1,1)):  # stub wing attach moved each side inward by (gap - overlap): starboard (-x) first
        m=np.sign(Wd[:,0])==sgn;Wd[m,0]-=sgn*max(0.0,side_report[k_]-ov)
    for v,c in zip(keep.data.vertices,Wd):v.co=c
    keep.data.update();keep.name='Weapon '+name
    b4,cap=mm.lowpoly(keep,w)
    V=raw(keep);report[name]=dict(lineup_offset=off.round(3).tolist(),base_extent_diff=round(float(ext),4),faces_before=b4,faces_after=len(keep.data.polygons),
        capped_faces=cap,lo=V.min(0).round(3).tolist(),hi=V.max(0).round(3).tolist(),materials=[m_.name for m_ in keep.data.materials])
for o in imp:bpy.data.objects.remove(o)
bpy.ops.outliner.orphans_purge(do_recursive=True)
bpy.ops.file.make_paths_absolute();bpy.ops.wm.save_as_mainfile(filepath=str(out))
print('MOD_WEAPONS',json.dumps(report));(out.parent/'mod_weapons.json').write_text(json.dumps(report,indent=1))
