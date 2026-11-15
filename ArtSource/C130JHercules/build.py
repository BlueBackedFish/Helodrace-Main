"""Build a source-preserving, unlit C-130J at the shared aircraft physical scale."""
from pathlib import Path
from collections import Counter,defaultdict
import bpy,json,sys,math,tempfile,os
import numpy as np
from mathutils import Vector,Matrix

ROOT=Path(__file__).resolve().parent;REPO=ROOT.parents[1];OUT=ROOT/'output';OUT.mkdir(exist_ok=True)
sys.path.insert(0,str(ROOT.parent/'VehiclePipeline'));from pipeline import read_obj,sha256
sys.path.insert(0,str(ROOT.parent/'PropAssets'));import modeling as m
style=json.loads((ROOT/'style.json').read_text());source=json.loads((ROOT/'source.json').read_text())
profile=json.loads((ROOT/'vehicle.json').read_text());plan=json.loads((ROOT/'surface_paint.json').read_text())
metadata=json.loads((ROOT/'analysis/source_import.json').read_text());windows=json.loads((ROOT/'windows.json').read_text())
obj_path=REPO/source['derived_obj'];assert sha256(obj_path)==plan['source_sha256']==profile['sources']['obj']['sha256']
assert sha256(source['archive'])==source['archive_sha256'];assert windows['source_fbx_sha256']==source['fbx_sha256']
model=read_obj(obj_path);scene=m.start();scene.cycles.samples=16
palette=dict(style['palette'],propeller=style['propeller_rgb'],fuel_tank=style['palette']['body'])
materials={role:m.material('C130 '+role,rgb) for role,rgb in palette.items()}
origin=bpy.data.objects.new('C130_ART_ORIGIN',None);scene.collection.objects.link(origin)
all_points=np.asarray(model['vertices']);native_lo=all_points.min(0);native_hi=all_points.max(0);native_center=(native_lo+native_hi)/2
scale=style['physical_wingspan_m']/(native_hi[0]-native_lo[0])
# Native nose -Y / up +Z -> physical nose +Y / up +Z, without axis stretching.
transform=Matrix.Diagonal((scale,scale,scale,1))@Matrix.Rotation(math.pi,4,'Z')@Matrix.Translation((-native_center[0],-native_center[1],-native_lo[2]))
origin.matrix_world=transform;bpy.context.view_layer.update()
parts={p['source_group']:p for p in profile['parts']};roles=list(materials);index={role:i for i,role in enumerate(roles)}
face_roles={fi:role for group in plan['groups'].values() for role,faces in group.items() for fi in faces}
assert len(face_roles)==len(model['faces'])

def binary_material(name,kind):
    material=bpy.data.materials.new(name);material.use_nodes=True;nodes=material.node_tree.nodes;nodes.clear();links=material.node_tree.links
    coords=nodes.new('ShaderNodeTexCoord');coords.object=origin
    xyz=nodes.new('ShaderNodeSeparateXYZ');links.new(coords.outputs['Object'],xyz.inputs[0])
    def compare(axis,operation,value):
        node=nodes.new('ShaderNodeMath');node.operation=operation;node.inputs[1].default_value=value;links.new(xyz.outputs[axis],node.inputs[0]);return node.outputs[0]
    if kind=='radome':
        mask=compare('Y','LESS_THAN',-202);lower='body';upper='radome'
    else:
        absolute=nodes.new('ShaderNodeMath');absolute.operation='ABSOLUTE';links.new(xyz.outputs['X'],absolute.inputs[0])
        outside=nodes.new('ShaderNodeMath');outside.operation='GREATER_THAN';outside.inputs[1].default_value=50;links.new(absolute.outputs[0],outside.inputs[0])
        aft=compare('Y','GREATER_THAN',230);upper_skin=compare('Z','GREATER_THAN',82)
        a=nodes.new('ShaderNodeMath');a.operation='MULTIPLY';links.new(outside.outputs[0],a.inputs[0]);links.new(aft,a.inputs[1])
        b=nodes.new('ShaderNodeMath');b.operation='MULTIPLY';links.new(a.outputs[0],b.inputs[0]);links.new(upper_skin,b.inputs[1]);mask=b.outputs[0]
        lower='body';upper='horizontal_tail'
    mix=nodes.new('ShaderNodeMixRGB');mix.inputs[1].default_value=materials[lower].diffuse_color;mix.inputs[2].default_value=materials[upper].diffuse_color;links.new(mask,mix.inputs[0])
    emit=nodes.new('ShaderNodeEmission');out=nodes.new('ShaderNodeOutputMaterial');links.new(mix.outputs[0],emit.inputs[0]);links.new(emit.outputs[0],out.inputs[0])
    return material

body_paint=binary_material('C130 body and straight radome','radome');tail_paint=binary_material('C130 connected tailplane paint','tail')
objects=[];report=[];paint_counts=Counter()
metadata_by_name={entry['name']:entry for entry in metadata['objects']};controllers=[]
for group in model['groups']:
    name=group['object'];faces=[model['faces'][fi] for fi in group['faces']];ids=sorted({vi for face in faces for vi in face['vertices']});local={vi:i for i,vi in enumerate(ids)}
    mesh=bpy.data.meshes.new(name+' original source');mesh.from_pydata([model['vertices'][vi] for vi in ids],[],[[local[vi] for vi in f['vertices']] for f in faces]);mesh.update()
    uv=mesh.uv_layers.new(name='Original FBX UV')
    for polygon,face in zip(mesh.polygons,faces):
        for li,ti in zip(polygon.loop_indices,face['uv']):
            if ti is not None:uv.data[li].uv=model['uv'][ti]
    for material in materials.values():mesh.materials.append(material)
    mesh.materials.append(body_paint);body_slot=len(mesh.materials)-1
    mesh.materials.append(tail_paint);tail_slot=len(mesh.materials)-1
    for polygon,fi in zip(mesh.polygons,group['faces']):
        role=face_roles[fi];paint_counts[role]+=1
        polygon.material_index=body_slot if role=='body' else index[role]
        if name=='model_18':polygon.material_index=tail_slot
    obj=bpy.data.objects.new(name,mesh);scene.collection.objects.link(obj);obj.parent=origin;obj['source_group']=group['id']
    obj['source_original_world_matrix']=json.dumps(metadata_by_name[name]['matrix_world'])
    hidden=name in style['archive_objects'];obj.hide_render=hidden;obj.hide_set(hidden)
    if hidden:obj['archive_reason']=style['archive_objects'][name]
    if name in style['propeller_objects']:
        pivot=Vector(metadata_by_name[name]['origin']);controller=bpy.data.objects.new('CTRL_propeller_'+name,None);scene.collection.objects.link(controller)
        controller.parent=origin;controller.location=pivot;obj.parent=controller;obj.location=-pivot
        controller['rotation_axis']='local Y';controller['pivot_basis']='Original FBX object origin, not bounding-box center'
        controllers.append(dict(object=controller.name,mesh=name,native_pivot=list(pivot),axis='Y'))
    objects.append(obj);report.append(dict(object=name,group=group['id'],source_faces=len(faces),vertices=len(ids),archived=hidden,reason=style['archive_objects'].get(name)))

# Source window openings are capped with fixed glass panes, matching inspected frame loops.
panes=[]
for record in windows['planes']:
    points=[Vector(p)+Vector((windows['native_outward_offset']*(1 if p[0]>0 else -1),-windows['native_outward_offset'],windows['native_outward_offset'])) for p in record['vertices']]
    mesh=bpy.data.meshes.new('Window '+str(record['id']));mesh.from_pydata(points,[],[tuple(range(len(points)))]);mesh.update()
    obj=bpy.data.objects.new('GLASS source window '+str(record['id']),mesh);scene.collection.objects.link(obj);obj.parent=origin;mesh.materials.append(materials['glass'])
    panes.append(dict(object=obj.name,source_boundary_loop=record['id'],vertices=len(points)))

bpy.context.view_layer.update()
visible=[o for o in objects if not o.hide_render]
points=[o.matrix_world@v.co for o in visible for v in o.data.vertices]
lo=Vector([min(p[i] for p in points) for i in range(3)]);hi=Vector([max(p[i] for p in points) for i in range(3)]);center=(lo+hi)/2
reference=json.loads((ROOT.parent/'F22Raptor/output/physical_scale.json').read_text());density=reference['reference_pixels_per_tile'];tiles_per_meter=reference['tiles_per_meter']
span=max(hi.x-lo.x,hi.y-lo.y);padding=style['outline_pixels']+style['transparent_margin_pixels'];resolution=round(span*tiles_per_meter*density+2*padding)
ortho=span/(1-2*padding/resolution);draw_size=ortho*tiles_per_meter
data=bpy.data.cameras.new('C130 exact top');data.type='ORTHO';data.ortho_scale=ortho
camera=bpy.data.objects.new('C130 exact top',data);scene.collection.objects.link(camera);camera.location=(center.x,center.y,hi.z+20);camera.rotation_euler=(0,0,0);scene.camera=camera
m.render(OUT/'top_plain_3072.png',camera,style['master_resolution'])
oblique=m.camera('C130 oblique',-55,35,48,center);oblique.location=center+(oblique.location-center)*10;m.render(OUT/'oblique.png',oblique,1300)
side=m.camera('C130 side',0,0,37,center);side.location=center+(side.location-center)*10;m.render(OUT/'side.png',side,1100)
nose=transform@Vector((-.77,-172,78));detail=m.camera('C130 cockpit',90,50,6.5,nose);detail.location=nose+(detail.location-nose)*10;m.render(OUT/'cockpit_detail.png',detail,1100)
scene.camera=camera;scene.render.resolution_x=scene.render.resolution_y=style['master_resolution']
with tempfile.NamedTemporaryFile(dir=OUT,suffix='.blend',delete=False) as stream:temporary=Path(stream.name)
temporary.unlink();m.save(temporary);os.replace(temporary,OUT/'c130j_hercules.blend')
assert not any(o.type=='LIGHT' for o in scene.objects)
assert sum(row['source_faces'] for row in report)==83994
result=dict(passed=True,archive_sha256=source['archive_sha256'],source_fbx_sha256=source['fbx_sha256'],source_obj_sha256=sha256(obj_path),
    source_groups=len(report),source_faces=83994,source_geometry_and_uv_preserved=True,objects=report,additional_glass_panes=panes,
    source_pose='Static source, no animation',landing_gear='Original model_11 retained hidden for flight sprite',
    uniform_source_scale=float(scale),native_bounds=[native_lo.tolist(),native_hi.tolist()],source_to_physical=[list(row) for row in transform],
    physical_bounds=[list(lo),list(hi)],model_wingspan_m=hi.x-lo.x,model_length_m=hi.y-lo.y,nominal_length_m=style['nominal_length_m'],
    source_units='Unverified source units, uniformly calibrated by published 40.41m span',
    ortho_scale=ortho,camera_center=list(center),delivery_resolution=resolution,draw_size_tiles=[draw_size,draw_size],
    pixels_per_tile=density,tiles_per_meter=tiles_per_meter,outline_pixels=style['outline_pixels'],propeller_controllers=controllers,
    palette_face_counts=dict(paint_counts),lighting='Constant emission only, no lights, AO, shadows, PBR or curvature gradients',
    radome_boundary_native_y=-202,tailplane_native_mask=dict(abs_x_gt=50,y_gt=230,z_gt=82),
    blueprint_validated=False,in_game_tested=False,game_definition_added=False,reference_url=style['reference_url'])
(OUT/'model_validation.json').write_text(json.dumps(result,indent=2)+'\n')
print('C130_MODEL_PASS: 66 original groups / 83994 source faces;',len(panes),'glass panes;',resolution,'px')
