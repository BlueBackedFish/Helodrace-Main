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
style=json.loads((ROOT/'style.json').read_text(encoding='utf-8'))
paint=json.loads((ROOT/'surface_paint.json').read_text(encoding='utf-8'))
source=Path(profile['sources']['obj']['path']);assert sha256(source)==report['source_sha256']
model=read_obj(source);parts={p['source_group']:p for p in profile['parts']}
scale=report['uniform_source_scale'];checks=[]
for group in model['groups']:
    obj=bpy.data.objects.get('SOURCE_ORIGINAL_'+group['group']) or bpy.data.objects[group['group']];mesh=obj.data;part=parts[group['id']]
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
    assert obj.hide_render==(obj.name.startswith('SOURCE_ORIGINAL_') or 'archive_reason' in part)
    assert obj.parent.name=='B52_ART_ORIGIN'
    checks.append(dict(id=group['id'],faces=len(faces),position_topology_uv_passed=True))
assert len(checks)==338 and sum(c['faces'] for c in checks)==868808
assert bpy.context.scene.camera.name=='B52 exact top'
assert not any(o.type=='LIGHT' for o in bpy.context.scene.objects)
assert all(not o.modifiers for o in bpy.data.objects if o.type=='MESH')
for mat in bpy.data.materials:
    if not mat.use_nodes:continue
    allowed=('OUTPUT_MATERIAL','EMISSION','NEW_GEOMETRY','SEPXYZ','MATH','MIX_RGB') if mat.name=='B52 straight radome paint' else ('OUTPUT_MATERIAL','EMISSION')
    assert all(n.type in allowed for n in mat.node_tree.nodes),mat.name
assert all(len(obj.data.color_attributes)==0 for obj in bpy.data.objects if obj.type=='MESH')
# Check the requested separation on the saved, whole-component paint selections.
for name,selection,role in [('fuse','skin_faces','straight radome paint'),('tail','vertical_fin_faces','vertical_tail'),
        ('stab1','skin_faces','horizontal_tail'),('stab2','skin_faces','horizontal_tail')]:
    obj=bpy.data.objects[name]
    group=next(g for g in model['groups'] if g['group']==name)
    chosen=set(paint['groups'][name][selection]);count=0
    retained=list(obj.get('source_face_ids',group['faces']))
    for polygon,fi in zip(obj.data.polygons,retained):
        if fi not in chosen:continue
        material=obj.data.materials[polygon.material_index]
        if name=='fuse' and (model['faces'][fi]['material']!='b_52h_aircraft_normal_detail_lo'):continue
        assert material.name=='B52 '+role,(name,fi,material.name)
        count+=1
    assert count>100
# Compare the edited runtime mesh to the explicit remaining source subset.
removed=set(paint['groups']['fuse']['removed_fitting_faces']);antennas=set(paint['groups']['fuse']['antenna_faces'])
wipers=set(paint['groups']['fuse']['wiper_faces'])
fuse=bpy.data.objects['fuse'];source_group=next(g for g in model['groups'] if g['group']=='fuse')
retained=list(fuse['source_face_ids']);assert set(retained)==set(source_group['faces'])-removed
assert wipers <= set(retained) and not wipers & removed
assert not removed & set(paint['groups']['fuse']['skin_faces'])
ids=sorted({vi for fi in retained for vi in model['faces'][fi]['vertices']});local={vi:i for i,vi in enumerate(ids)}
expected=np.asarray([(model['vertices'][i][2]*scale,model['vertices'][i][0]*scale,model['vertices'][i][1]*scale) for i in ids],dtype=np.float32)
actual=np.empty(len(fuse.data.vertices)*3,dtype=np.float32);fuse.data.vertices.foreach_get('co',actual)
assert np.array_equal(expected,actual.reshape(-1,3))
for p,fi in zip(fuse.data.polygons,retained):
    face=model['faces'][fi];assert tuple(p.vertices)==tuple(local[vi] for vi in face['vertices'])
    for li,ti in zip(p.loop_indices,face['uv']):
        if ti is not None:assert np.array_equal(np.asarray(fuse.data.uv_layers[0].data[li].uv,dtype=np.float32),np.asarray(model['uv'][ti],dtype=np.float32))
    if fi in antennas:assert fuse.data.materials[p.material_index].name=='B52 antenna'
    if fi in wipers:assert fuse.data.materials[p.material_index].name=='B52 wiper'
assert len(removed)==report['visible_fitting_faces_removed'] and len(removed)>0
radome=bpy.data.materials['B52 straight radome paint']
math_nodes=[n for n in radome.node_tree.nodes if n.type=='MATH']
assert len(math_nodes)==1 and math_nodes[0].operation=='GREATER_THAN'
assert math_nodes[0].inputs[1].default_value==style['radome_boundary_y_m']
def linear(c):
    c=c/255
    return c/12.92 if c<=.04045 else ((c+.055)/1.055)**2.4
for role,rgb in style['palette'].items():
    material=bpy.data.materials['B52 '+role]
    emission=next(n for n in material.node_tree.nodes if n.type=='EMISSION')
    assert all(abs(a-linear(b))<1e-6 for a,b in zip(emission.inputs[0].default_value,rgb)),role
assert style['palette']['wiper']==[0,0,0]
assert style['palette']['radome']==[v+3 for v in style['palette']['body']]
assert all(style['palette']['engine'][i]<style['palette']['wing'][i] for i in range(3))
assert all(style['palette']['antenna'][i]<style['palette']['body'][i] for i in range(3))
assert all(style['palette']['vertical_tail'][i]>style['palette']['body'][i]>style['palette']['wing'][i]>style['palette']['horizontal_tail'][i] for i in range(3))
assert abs(bpy.data.objects['DETAIL joints fuse'].data.bevel_depth-.02625)<1e-6
assert len(bpy.data.objects['DETAIL joints fuse'].data.splines)>0
assert all(spline.use_cyclic_u for spline in bpy.data.objects['DETAIL joints fuse'].data.splines)
assert all(max(p.co.z for p in spline.points)-min(p.co.z for p in spline.points)<1e-5 for spline in bpy.data.objects['DETAIL joints fuse'].data.splines)
for obj in bpy.data.objects:
    if obj.type=='CURVE':assert obj.parent and obj.parent.type=='MESH'
result=dict(passed=True,reopened_file=str(Path(bpy.data.filepath).name),source_sha256=sha256(source),
    source_groups_checked=len(checks),source_faces_checked=sum(c['faces'] for c in checks),
    original_source_coordinates_topology_uv_exact_float32=True,runtime_retained_faces_uv_exact_float32=True,
    visible_fitting_faces_removed=len(removed),original_edited_group_archived=True,straight_radome_binary_plane_checked=True,
    final_hatch_curves_closed_and_planar=True,
    black_wiper_faces=len(wipers),complete_wipers_retained=True,saved_emission_palette_verified=True,
    body_srgb=style['palette']['body'],radome_srgb=style['palette']['radome'],
    visibility_and_parenting_checked=True,
    only_fixed_emission_nodes=True,constant_surface_paint=True,requested_tail_wing_brightness_checked=True,
    fuselage_joint_diameter_m=.0525,source_mesh_modifiers=0,lights=0,objects=checks)
(OUT/'reopened_model_validation.json').write_text(json.dumps(result,indent=2)+'\n',encoding='utf-8')
print('B52_REOPENED_MODEL_PASS: 338 source groups archived/preserved; runtime fittings removed; straight radome and flat paint verified')
