"""Independently reopen the delivered blend and compare every source mesh and UV."""
from pathlib import Path
import json,sys
import bpy
import numpy as np

ROOT=Path(__file__).resolve().parent;OUT=ROOT/'output'
sys.path.insert(0,str(ROOT.parent/'VehiclePipeline'))
from pipeline import read_obj,sha256
profile=json.loads((ROOT/'vehicle.json').read_text(encoding='utf-8'))
report=json.loads((OUT/'model_validation.json').read_text(encoding='utf-8'))
source=Path(profile['sources']['obj']['path']);assert sha256(source)==report['source_sha256']
model=read_obj(source);parts={p['source_group']:p for p in profile['parts']}
scale=report['uniform_source_scale'];checks=[]
for group in model['groups']:
    obj=bpy.data.objects[group['group']];mesh=obj.data;part=parts[group['id']]
    assert obj['source_group']==group['id']
    faces=[model['faces'][fi] for fi in group['faces']]
    ids=sorted({vi for face in faces for vi in face['vertices']});local={vi:i for i,vi in enumerate(ids)}
    expected=np.asarray([(model['vertices'][i][2]*scale,model['vertices'][i][0]*scale,model['vertices'][i][1]*scale) for i in ids],dtype=np.float32)
    actual=np.empty(len(mesh.vertices)*3,dtype=np.float32);mesh.vertices.foreach_get('co',actual)
    assert np.array_equal(expected,actual.reshape(-1,3)),obj.name
    assert len(faces)==len(mesh.polygons),obj.name
    for polygon,face in zip(mesh.polygons,faces):
        assert tuple(polygon.vertices)==tuple(local[vi] for vi in face['vertices'])
        for li,ti in zip(polygon.loop_indices,face['uv']):
            if ti is not None:
                assert np.array_equal(np.asarray(mesh.uv_layers[0].data[li].uv,dtype=np.float32),np.asarray(model['uv'][ti],dtype=np.float32)),(obj.name,li)
    assert obj.hide_render==('archive_reason' in part)
    assert obj.parent.name=='B52_ART_ORIGIN'
    checks.append(dict(id=group['id'],faces=len(faces),position_topology_uv_passed=True))
assert len(checks)==338 and sum(c['faces'] for c in checks)==868808
assert bpy.context.scene.camera.name=='B52 exact top'
assert not any(o.type=='LIGHT' for o in bpy.context.scene.objects)
assert all(not o.modifiers for o in bpy.data.objects if o.type=='MESH')
for mat in bpy.data.materials:
    if not mat.use_nodes:continue
    assert all(n.type in ('OUTPUT_MATERIAL','EMISSION','VERTEX_COLOR') for n in mat.node_tree.nodes),mat.name
for obj in bpy.data.objects:
    if obj.type=='CURVE':assert obj.parent and obj.parent.type=='MESH'
result=dict(passed=True,reopened_file=str(Path(bpy.data.filepath).name),source_sha256=sha256(source),
    source_groups_checked=len(checks),source_faces_checked=sum(c['faces'] for c in checks),
    coordinates_topology_uv_exact_float32=True,visibility_and_parenting_checked=True,
    only_fixed_emission_nodes=True,source_mesh_modifiers=0,lights=0,objects=checks)
(OUT/'reopened_model_validation.json').write_text(json.dumps(result,indent=2)+'\n',encoding='utf-8')
print('B52_REOPENED_MODEL_PASS: all 338 source groups / 868808 faces and UVs preserved')
