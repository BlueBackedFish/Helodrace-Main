"""Preserve the supplied B-52H geometry/UVs and render fixed-emission aircraft art."""
from pathlib import Path
from collections import Counter
import hashlib, json, sys, math, tempfile, os
import bpy
import numpy as np
from mathutils import Vector

ROOT=Path(__file__).resolve().parent; OUT=ROOT/'output'; OUT.mkdir(exist_ok=True)
sys.path.insert(0,str(ROOT.parent/'VehiclePipeline'))
from pipeline import read_obj, sha256
sys.path.insert(0,str(ROOT.parent/'PropAssets'))
import modeling as m
profile=json.loads((ROOT/'vehicle.json').read_text(encoding='utf-8'))
style=json.loads((ROOT/'style.json').read_text(encoding='utf-8'))
source=Path(profile['sources']['obj']['path'])
assert sha256(source)==style['source_sha256']==profile['sources']['obj']['sha256']
model=read_obj(source)
scene=m.start(); scene.cycles.samples=16
materials={k:m.material('B52 '+k,v) for k,v in style['palette'].items()}
origin=bpy.data.objects.new('B52_ART_ORIGIN',None);scene.collection.objects.link(origin)
active=bpy.data.collections.new('B52 aircraft');scene.collection.children.link(active)
archive=bpy.data.collections.new('SOURCE archive - options and effects');scene.collection.children.link(archive)
roles=list(materials); role_index={role:i for i,role in enumerate(roles)}
parts={p['source_group']:p for p in profile['parts']}
# Native span is already in metres. Calibrate uniformly to the published span.
wing_vertices={v for g in model['groups'] if g['group'] in ('wing_l','wing_r') for fi in g['faces'] for v in model['faces'][fi]['vertices']}
native_span=max(model['vertices'][i][2] for i in wing_vertices)-min(model['vertices'][i][2] for i in wing_vertices)
scale=style['nominal_wingspan_m']/native_span
report=[]; visible=[]; color_counts=Counter()

def face_role(name, base, face, polygon):
    x,y,z=polygon.center; n=polygon.normal
    if face['material']=='dynamic_glass_chrome':
        return 'glass' if name in ('fuse','blister1','blister2') and y>15 else base
    if any(t in face['material'] for t in ('inside','interior','seat','bomb_bay')): return 'interior'
    if name in ('wing_l','wing_r'):
        # Nacelles are part of the source wing groups. These spatial selections
        # follow the inspected four paired pods, not wing-wide normal shading.
        pod=None
        for a,b,front,rear in [(9.0,12.2,8.2,3.6),(16.7,19.9,2.3,-2.5)]:
            if a<abs(x)<b and rear<y<front and z<.7:
                pod=(front,rear)
        if pod:
            front,rear=pod
            if y>front-.5 and n.y>.35:return 'engine_inside'
            if y<rear+.55:return 'exhaust'
            if y>front-.45:return 'engine_lip'
            return 'engine'
        return 'wing'
    if name=='fuse' and y>19.0:return 'radome'
    if name in ('tail','stab1','stab2'):return 'tail'
    return base

def baked_curves(obj):
    """Fixed broad curvature for body paint only, without light or camera inputs."""
    mesh=obj.data
    # Area-weighted normals are merged at coincident source positions, including UV seams.
    coords=np.empty(len(mesh.vertices)*3,dtype=np.float32);mesh.vertices.foreach_get('co',coords)
    coords=coords.reshape(-1,3); _,inverse=np.unique(np.round(coords,4),axis=0,return_inverse=True)
    sums=np.zeros((inverse.max()+1,3),dtype=np.float64)
    for p in mesh.polygons:
        if roles[p.material_index] not in ('body','engine','radome'):continue
        for vi in p.vertices:sums[inverse[vi]]+=np.asarray(p.normal)*p.area
    length=np.linalg.norm(sums,axis=1);sums/=np.maximum(length[:,None],1e-10)
    attr=mesh.color_attributes.new('Fixed surface color','FLOAT_COLOR','CORNER')
    colors=np.empty((len(mesh.loops),4),dtype=np.float32);colors[:,3]=1
    for p in mesh.polygons:
        role=roles[p.material_index];rgb=np.array(style['palette'][role],dtype=float)
        for li in p.loop_indices:
            if role in ('body','engine','radome'):
                nz=max(0,float(sums[inverse[mesh.loops[li].vertex_index],2]))
                c=np.maximum(0,rgb-32*(1-nz))
            else:c=rgb
            c=c/255;colors[li,:3]=np.where(c<=.04045,c/12.92,((c+.055)/1.055)**2.4)
    attr.data.foreach_set('color',colors.ravel())
    material=bpy.data.materials.new(obj.name+' fixed baked colors');material.use_nodes=True
    nodes=material.node_tree.nodes;nodes.clear();v=nodes.new('ShaderNodeVertexColor');v.layer_name=attr.name
    emission=nodes.new('ShaderNodeEmission');out=nodes.new('ShaderNodeOutputMaterial')
    material.node_tree.links.new(v.outputs['Color'],emission.inputs[0]);material.node_tree.links.new(emission.outputs[0],out.inputs[0])
    mesh.materials.clear();mesh.materials.append(material)
    for p in mesh.polygons:p.material_index=0

for group in model['groups']:
    part=parts[group['id']];name=group['group'];faces=[model['faces'][fi] for fi in group['faces']]
    ids=sorted({vi for face in faces for vi in face['vertices']});local={vi:i for i,vi in enumerate(ids)}
    # Proper rotation: native +X nose, +Y up -> +Y nose, +Z up.
    coords=[(model['vertices'][i][2]*scale,model['vertices'][i][0]*scale,model['vertices'][i][1]*scale) for i in ids]
    mesh=bpy.data.meshes.new(name+' original source topology');mesh.from_pydata(coords,[],[[local[v] for v in f['vertices']] for f in faces]);mesh.update()
    uv=mesh.uv_layers.new(name='Original OBJ UV')
    for p,face in zip(mesh.polygons,faces):
        assert tuple(p.vertices)==tuple(local[v] for v in face['vertices'])
        for li,ti in zip(p.loop_indices,face['uv']):
            if ti is not None:uv.data[li].uv=model['uv'][ti]
    actual=np.empty(len(coords)*3,dtype=np.float32);mesh.vertices.foreach_get('co',actual)
    assert np.array_equal(actual.reshape(-1,3),np.asarray(coords,dtype=np.float32))
    obj=bpy.data.objects.new(name,mesh);(archive if 'archive_reason' in part else active).objects.link(obj);obj.parent=origin
    obj['source_group']=group['id'];obj['source_face_range']=str([min(group['faces']),max(group['faces'])])
    for mat in materials.values():mesh.materials.append(mat)
    for polygon,face in zip(mesh.polygons,faces):
        role=face_role(name,part['role'],face,polygon);polygon.material_index=role_index[role];color_counts[role]+=1
    hidden='archive_reason' in part;obj.hide_render=hidden;obj.hide_set(hidden)
    if hidden:obj['archive_reason']=part['archive_reason']
    else:
        visible.append(obj)
        if name in ('fuse','wing_l','wing_r'):baked_curves(obj)
    report.append(dict(id=group['id'],object=name,source_faces=len(faces),vertices=len(coords),archived=hidden,reason=part.get('archive_reason'),coordinates_topology_uv_checked=True))
    if len(report)%50==0:print('B52 imported',len(report),'groups',flush=True)

def upper_joints(obj):
    """Trace actual long upper-skin boundaries/creases, never triangle tessellation."""
    records={};mesh=obj.data
    for face in mesh.polygons:
        indices=list(face.vertices)
        for a,b in zip(indices,indices[1:]+indices[:1]):
            pa,pb=mesh.vertices[a].co,mesh.vertices[b].co
            if (pa-pb).length<.45:continue
            key=tuple(sorted((tuple(round(v,4) for v in pa),tuple(round(v,4) for v in pb))))
            item=records.setdefault(key,dict(points=(pa.copy(),pb.copy()),normals=[]))
            item['normals'].append(face.normal.copy())
    segments=[]
    for item in records.values():
        ns=item['normals']
        if not any(n.z>.65 for n in ns):continue
        if len(ns)==1 or any(a.dot(b)<math.cos(math.radians(38)) for a in ns for b in ns):segments.append(item['points'])
    data=bpy.data.curves.new('Upper skin joints '+obj.name,'CURVE');data.dimensions='3D'
    data.resolution_u=1;data.bevel_depth=.0175;data.bevel_resolution=1;data.use_fill_caps=True
    for pa,pb in segments:
        spline=data.splines.new('POLY');spline.points.add(1)
        for point,co in zip(spline.points,(pa,pb)):point.co=(*tuple(co+Vector((0,0,.004))),1)
    line=bpy.data.objects.new('DETAIL joints '+obj.name,data);active.objects.link(line);line.parent=obj
    data.materials.append(materials['joint'])
    return dict(object=obj.name,segments=len(segments),diameter_m=.035,minimum_edge_m=.45,dihedral_degrees=38)

joints=[upper_joints(obj) for obj in visible if obj.name in ('fuse','wing_l','wing_r','tail','stab1','stab2','flap_l','flap_r','flap1_l','flap1_r','elevator0','elevator1')]
points=[v.co for obj in visible for v in obj.data.vertices]
lo=Vector([min(v[i] for v in points) for i in range(3)]);hi=Vector([max(v[i] for v in points) for i in range(3)])
center=(lo+hi)/2
reference=json.loads((ROOT.parent/'F22Raptor/output/physical_scale.json').read_text(encoding='utf-8'))
tiles_per_meter=reference['tiles_per_meter'];density=reference['reference_pixels_per_tile']
span=max(hi.x-lo.x,hi.y-lo.y);padding=style['outline_pixels']+style['transparent_margin_pixels']
size=round(span*tiles_per_meter*density+2*padding);ortho=span/(1-2*padding/size)
draw_size=ortho*tiles_per_meter
camera_data=bpy.data.cameras.new('B52 exact top');camera_data.type='ORTHO';camera_data.ortho_scale=ortho
camera=bpy.data.objects.new('B52 exact top',camera_data);scene.collection.objects.link(camera)
camera.location=(center.x,center.y,hi.z+10);camera.rotation_euler=(0,0,0);scene.camera=camera
origin['nominal_wingspan_m']=56.4;origin['uniform_source_scale']=scale
origin['note']='Original source parts retained, no invented animation hinges. Source options/effects archived.'
m.render(OUT/'top_plain_4096.png',camera,style['master_resolution'])
oblique=m.camera('B52 oblique inspection',-55,35,66,center)
oblique.location=center+(oblique.location-center)*10;m.render(OUT/'oblique.png',oblique,1400)
side=m.camera('B52 side inspection',0,0,60,center)
side.location=center+(side.location-center)*10;m.render(OUT/'side.png',side,1200)
scene.camera=camera;scene.render.resolution_x=scene.render.resolution_y=style['master_resolution']
with tempfile.NamedTemporaryFile(dir=OUT,suffix='.blend',delete=False) as stream:temporary=Path(stream.name)
temporary.unlink();m.save(temporary);os.replace(temporary,OUT/'b52h_stratofortress.blend')
assert sum(r['source_faces'] for r in report)==len(model['faces'])
assert not any(o.type=='LIGHT' for o in scene.objects)
assert sha256(source)==style['source_sha256']
result=dict(passed=True,source_sha256=style['source_sha256'],source_groups=len(report),source_faces=len(model['faces']),
    retained_source_faces=sum(r['source_faces'] for r in report),archived_faces=sum(r['source_faces'] for r in report if r['archived']),
    original_topology_uv_preserved=True,uniform_source_scale=scale,source_forward='+X',source_up='+Y',
    physical_bounds=[list(lo),list(hi)],model_wingspan_m=hi.x-lo.x,model_length_including_tail_gun_m=hi.y-lo.y,
    nominal_length_m=48.5,nominal_wingspan_m=56.4,reference_url=style['reference_url'],
    ortho_scale=ortho,camera_center=list(center),delivery_resolution=size,draw_size_tiles=[draw_size,draw_size],
    tiles_per_meter=tiles_per_meter,pixels_per_tile=density,outline_pixels=style['outline_pixels'],
    palette_face_counts=dict(color_counts),objects=report,panel_joints=joints,lighting='Fixed emission only; broad baked vertex colors on body and nacelles; no lights/AO/shadows/PBR',
    blueprint_validated=False,in_game_tested=False,game_definition_added=False,articulation='Original separate control meshes retained; no animation added')
(OUT/'model_validation.json').write_text(json.dumps(result,indent=2)+'\n',encoding='utf-8')
print('B52_MODEL_PASS',len(report),'groups;',len(model['faces']),'faces;',size,'px',flush=True)
