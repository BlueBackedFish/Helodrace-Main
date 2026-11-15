"""Reopen the delivery and compare every source face, coordinate and UV."""
from pathlib import Path
import bpy,json,sys,math
import numpy as np
from mathutils import Vector,Matrix
ROOT=Path(__file__).resolve().parent;REPO=ROOT.parents[1];OUT=ROOT/'output'
sys.path.insert(0,str(ROOT.parent/'VehiclePipeline'));from pipeline import read_obj,sha256
source=json.loads((ROOT/'source.json').read_text());profile=json.loads((ROOT/'vehicle.json').read_text());style=json.loads((ROOT/'style.json').read_text())
report=json.loads((OUT/'model_validation.json').read_text());model=read_obj(REPO/source['derived_obj'])
assert sha256(source['archive'])==source['archive_sha256'];assert sha256(REPO/source['derived_obj'])==report['source_obj_sha256']
origin=bpy.data.objects['C130_ART_ORIGIN'];matrix=Matrix(report['source_to_physical']);checks=[]
for group in model['groups']:
    obj=bpy.data.objects[group['object']];mesh=obj.data;faces=[model['faces'][fi] for fi in group['faces']]
    ids=sorted({vi for face in faces for vi in face['vertices']});local={vi:i for i,vi in enumerate(ids)}
    expected=np.asarray([model['vertices'][vi] for vi in ids],dtype=np.float32);actual=np.empty(len(mesh.vertices)*3,dtype=np.float32);mesh.vertices.foreach_get('co',actual)
    assert np.array_equal(expected,actual.reshape(-1,3)),obj.name
    assert len(mesh.polygons)==len(faces),obj.name
    for polygon,face in zip(mesh.polygons,faces):
        assert tuple(polygon.vertices)==tuple(local[vi] for vi in face['vertices'])
        for li,ti in zip(polygon.loop_indices,face['uv']):
            if ti is not None:assert np.array_equal(np.asarray(mesh.uv_layers[0].data[li].uv,dtype=np.float32),np.asarray(model['uv'][ti],dtype=np.float32))
    assert max(abs(obj.matrix_world[i][j]-matrix[i][j]) for i in range(4) for j in range(4))<1e-4
    assert obj.hide_render==(obj.name in style['archive_objects'])
    checks.append(dict(object=obj.name,faces=len(faces),coordinates_topology_uv_exact=True))
assert sum(row['faces'] for row in checks)==83994 and len(checks)==66
assert len([o for o in bpy.data.objects if o.name.startswith('GLASS source window ')])==21
assert len(report['propeller_controllers'])==4
# Moving one original propeller pivot must not move any other source object.
for control in report['propeller_controllers']:
    controller=bpy.data.objects[control['object']];prop=bpy.data.objects[control['mesh']]
    previous={g['object']:bpy.data.objects[g['object']].matrix_world.copy() for g in model['groups']}
    controller.rotation_euler.y=math.radians(20);bpy.context.view_layer.update()
    assert prop.matrix_world!=previous[prop.name]
    assert all(bpy.data.objects[name].matrix_world==world for name,world in previous.items() if name!=prop.name)
    controller.rotation_euler.y=0;bpy.context.view_layer.update()
assert bpy.context.scene.camera.name=='C130 exact top'
assert not any(o.type=='LIGHT' for o in bpy.data.objects)
allowed={'EMISSION','OUTPUT_MATERIAL','TEX_COORD','SEPXYZ','MATH','MIX_RGB'}
for material in bpy.data.materials:
    assert material.use_nodes and all(node.type in allowed for node in material.node_tree.nodes),material.name
assert abs(report['model_wingspan_m']-40.41)<1e-4
assert abs(report['model_length_m']/29.79-1)<.03
assert all(not o.modifiers for o in bpy.data.objects if o.type=='MESH')
result=dict(passed=True,source_objects=66,source_faces=83994,source_coordinates_topology_uv_exact_float32=True,
    world_transform_uniform=True,source_archive_sha256=source['archive_sha256'],original_pivots_verified=4,
    propellers_move_independently=True,additional_glass_panes=21,landing_gear_archived=True,
    material_nodes='Fixed emission colors and binary native-coordinate boundaries only; no image textures/lights',objects=checks,in_game_tested=False)
(OUT/'reopened_model_validation.json').write_text(json.dumps(result,indent=2)+'\n')
print('C130_REOPEN_PASS: all 66 source meshes / 83994 faces and UVs; 4 independent propellers')
