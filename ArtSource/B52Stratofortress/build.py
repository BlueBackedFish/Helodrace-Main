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
# A binary physical plane keeps the radome seam straight across long triangles.
radome=bpy.data.materials.new('B52 straight radome paint');radome.use_nodes=True
nodes=radome.node_tree.nodes;nodes.clear();links=radome.node_tree.links
position=nodes.new('ShaderNodeNewGeometry');xyz=nodes.new('ShaderNodeSeparateXYZ')
links.new(position.outputs['Position'],xyz.inputs[0])
mask=nodes.new('ShaderNodeMath');mask.operation='GREATER_THAN'
mask.inputs[1].default_value=style['radome_boundary_y_m'];links.new(xyz.outputs['Y'],mask.inputs[0])
mix=nodes.new('ShaderNodeMixRGB');mix.blend_type='MIX'
mix.inputs[1].default_value=materials['body'].diffuse_color
mix.inputs[2].default_value=materials['radome'].diffuse_color
links.new(mask.outputs[0],mix.inputs[0])
emission=nodes.new('ShaderNodeEmission');output=nodes.new('ShaderNodeOutputMaterial')
links.new(mix.outputs[0],emission.inputs[0]);links.new(emission.outputs[0],output.inputs[0])
materials['fuselage_paint']=radome
origin=bpy.data.objects.new('B52_ART_ORIGIN',None);scene.collection.objects.link(origin)
active=bpy.data.collections.new('B52 aircraft');scene.collection.children.link(active)
archive=bpy.data.collections.new('SOURCE archive - options and effects');scene.collection.children.link(archive)
roles=list(materials); role_index={role:i for i,role in enumerate(roles)}
parts={p['source_group']:p for p in profile['parts']}
paint_plan=json.loads((ROOT/'surface_paint.json').read_text(encoding='utf-8'))
assert paint_plan['source_sha256']==style['source_sha256']
surfaces={name:{key:set(value) for key,value in spec.items() if key.endswith('_faces')} for name,spec in paint_plan['groups'].items()}
# Native span is already in metres. Calibrate uniformly to the published span.
wing_vertices={v for g in model['groups'] if g['group'] in ('wing_l','wing_r') for fi in g['faces'] for v in model['faces'][fi]['vertices']}
native_span=max(model['vertices'][i][2] for i in wing_vertices)-min(model['vertices'][i][2] for i in wing_vertices)
scale=style['nominal_wingspan_m']/native_span
report=[]; visible=[]; color_counts=Counter()

def face_role(name, base, face, polygon, source_face):
    x,y,z=polygon.center
    surface=surfaces.get(name,{})
    if source_face in surface.get('wiper_faces',set()):return 'wiper'
    if name.startswith('antenna_') or source_face in surface.get('antenna_faces',set()):return 'antenna'
    if name in ('wing_l','wing_r'):
        return 'engine' if source_face in surface['engine_faces'] else 'wing'
    if name=='tail':
        return 'vertical_tail' if source_face in surface['vertical_fin_faces'] else 'body'
    if name=='rudder':return 'vertical_tail'
    if name in ('stab1','stab2'):return 'horizontal_tail'
    if name.startswith(('flap','aileron_interceptor','elevator')):
        background='horizontal_tail' if name.startswith('elevator') else 'wing'
        return 'control' if source_face in surface.get('skin_faces',set()) else background
    if face['material']=='dynamic_glass_chrome':
        return 'glass' if name in ('fuse','blister1','blister2') and y>15 else base
    if any(t in face['material'] for t in ('inside','interior','seat','bomb_bay')):return 'interior'
    if name=='fuse':return 'fuselage_paint'
    return base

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
    for polygon,face,source_face in zip(mesh.polygons,faces,group['faces']):
        role=face_role(name,part['role'],face,polygon,source_face);polygon.material_index=role_index[role];color_counts[role]+=1
    hidden='archive_reason' in part;obj.hide_render=hidden;obj.hide_set(hidden)
    removed=surfaces.get(name,{}).get('removed_fitting_faces',set())
    if removed:
        original=bpy.data.objects.new('SOURCE_ORIGINAL_'+name,mesh)
        archive.objects.link(original);original.parent=origin;original.hide_render=True;original.hide_set(True)
        original['source_group']=group['id'];original['archive_reason']=style['fuselage_cleanup']['reason']
        kept=[fi for fi in group['faces'] if fi not in removed]
        kept_faces=[model['faces'][fi] for fi in kept]
        kept_ids=sorted({vi for f in kept_faces for vi in f['vertices']});kept_local={vi:i for i,vi in enumerate(kept_ids)}
        clean=bpy.data.meshes.new(name+' flush skin without minor fittings')
        clean.from_pydata([(model['vertices'][vi][2]*scale,model['vertices'][vi][0]*scale,model['vertices'][vi][1]*scale) for vi in kept_ids],[],
            [[kept_local[vi] for vi in f['vertices']] for f in kept_faces]);clean.update()
        clean_uv=clean.uv_layers.new(name='Original OBJ UV')
        for mat in materials.values():clean.materials.append(mat)
        for polygon,face,fi in zip(clean.polygons,kept_faces,kept):
            for li,ti in zip(polygon.loop_indices,face['uv']):
                if ti is not None:clean_uv.data[li].uv=model['uv'][ti]
            polygon.material_index=role_index[face_role(name,part['role'],face,polygon,fi)]
        obj.data=clean;obj['source_face_ids']=kept;obj['omitted_source_faces']=len(removed)
        obj['cleanup_reason']=style['fuselage_cleanup']['reason']
    if hidden:obj['archive_reason']=part['archive_reason']
    else:
        visible.append(obj)
    report.append(dict(id=group['id'],object=name,source_faces=len(faces),vertices=len(coords),archived=hidden,reason=part.get('archive_reason'),coordinates_topology_uv_checked=True,
        visible_fitting_faces_removed=len(removed),original_archive='SOURCE_ORIGINAL_'+name if removed else None))
    if len(report)%50==0:print('B52 imported',len(report),'groups',flush=True)

def fuselage_hatches(obj):
    """Keep real hatch footprints flush with the smooth skin; omit stray rib lines."""
    from mathutils.geometry import convex_hull_2d
    from mathutils.bvhtree import BVHTree
    retained=list(obj['source_face_ids']);skin=surfaces['fuse']['skin_faces']
    shell=[list(p.vertices) for p,fi in zip(obj.data.polygons,retained) if fi in skin]
    vertices=[v.co.copy() for v in obj.data.vertices]
    for name in ('blister3','blister4'):
        cover=bpy.data.objects[name].data;offset=len(vertices)
        vertices.extend(v.co.copy() for v in cover.vertices)
        shell.extend([[offset+vi for vi in p.vertices] for p in cover.polygons])
    bvh=BVHTree.FromPolygons(vertices,shell,all_triangles=False)
    selections=[('dorsal flush cover',surfaces['fuse']['flush_cover_faces'])]
    for name in ('blister3','blister4'):
        group=next(g for g in model['groups'] if g['group']==name)
        selections.append((name,{fi for fi in group['faces'] if model['faces'][fi]['material']=='b_52h_aircraft_normal_detail_lo'}))
    data=bpy.data.curves.new('Fuselage flush hatch footprints','CURVE');data.dimensions='3D'
    data.resolution_u=1;data.bevel_depth=style['joint_diameter_m']['fuselage']/2;data.bevel_resolution=1
    footprints=[]
    for label,face_ids in selections:
        ids={vi for fi in face_ids for vi in model['faces'][fi]['vertices']}
        xy=sorted({(round(model['vertices'][i][2]*scale,5),round(model['vertices'][i][0]*scale,5)) for i in ids})
        perimeter=[xy[i] for i in convex_hull_2d([Vector(p) for p in xy])]
        sampled=[]
        for a,b in zip(perimeter,perimeter[1:]+perimeter[:1]):
            count=max(1,math.ceil(math.dist(a,b)/.03))
            sampled.extend((a[0]+(b[0]-a[0])*i/count,a[1]+(b[1]-a[1])*i/count) for i in range(count))
        points=[]
        for x,y in sampled:
            point,normal,index,distance=bvh.ray_cast(Vector((x,y,10)),Vector((0,0,-1)))
            assert point is not None,(label,x,y)
            points.append((x,y,point.z+.004,1))
        # Keep the ink footprint in one plane above the local hatch; source
        # hinge openings must not pull its closing edge down inside the shell.
        plane=max(point[2] for point in points)
        points=[(x,y,plane,w) for x,y,z,w in points]
        spline=data.splines.new('POLY');spline.points.add(len(points)-1);spline.use_cyclic_u=True
        for point,co in zip(spline.points,points):point.co=co
        footprints.append(dict(source=label,segments=len(points),projection='Source footprint at ray-sampled local maximum; closed planar line'))
    line=bpy.data.objects.new('DETAIL joints fuse',data);active.objects.link(line);line.parent=obj
    data.materials.append(materials['joint'])
    return dict(object='fuse',segments=sum(p['segments'] for p in footprints),diameter_m=style['joint_diameter_m']['fuselage'],
        source='Closed source hatch footprints only; internal rib and dangling traces removed',flush_hatches=footprints)

def upper_joints(obj):
    """Trace actual long upper-skin boundaries/creases, never triangle tessellation."""
    if obj.name=='fuse':return fuselage_hatches(obj)
    records={};mesh=obj.data
    source_group=next(g for g in model['groups'] if g['id']==obj['source_group'])
    retained=list(obj.get('source_face_ids',source_group['faces']))
    skin=surfaces[obj.name]['skin_faces'] | surfaces[obj.name].get('vertical_fin_faces',set())
    for face,source_face in zip(mesh.polygons,retained):
        if source_face not in skin:continue
        indices=list(face.vertices)
        for a,b in zip(indices,indices[1:]+indices[:1]):
            pa,pb=mesh.vertices[a].co,mesh.vertices[b].co
            if (pa-pb).length<.03:continue
            key=tuple(sorted((tuple(round(v,4) for v in pa),tuple(round(v,4) for v in pb))))
            item=records.setdefault(key,dict(points=(pa.copy(),pb.copy()),normals=[]))
            item['normals'].append(face.normal.copy())
    segments=[]
    for item in records.values():
        ns=item['normals']
        if not any(n.z>.65 for n in ns):continue
        if len(ns)==1 or any(a.dot(b)<math.cos(math.radians(38)) for a in ns for b in ns):segments.append(item['points'])
    # Remove dangling rib/triangle traces; keep closed exterior-panel networks.
    adjacency={};degree=Counter()
    for index,(pa,pb) in enumerate(segments):
        for point in (pa,pb):
            key=tuple(round(v,4) for v in point)
            adjacency.setdefault(key,[]).append(index);degree[key]+=1
    queue=[key for key,n in degree.items() if n==1];removed=set()
    while queue:
        key=queue.pop()
        for index in adjacency[key]:
            if index in removed:continue
            removed.add(index)
            for point in segments[index]:
                other=tuple(round(v,4) for v in point);degree[other]-=1
                if degree[other]==1:queue.append(other)
    segments=[points for index,points in enumerate(segments) if index not in removed]
    diameter=style['joint_diameter_m']['other']
    data=bpy.data.curves.new('Upper skin joints '+obj.name,'CURVE');data.dimensions='3D'
    data.resolution_u=1;data.bevel_depth=diameter/2;data.bevel_resolution=1;data.use_fill_caps=True
    for pa,pb in segments:
        spline=data.splines.new('POLY');spline.points.add(1)
        for point,co in zip(spline.points,(pa,pb)):point.co=(*tuple(co+Vector((0,0,.004))),1)
    line=bpy.data.objects.new('DETAIL joints '+obj.name,data);active.objects.link(line);line.parent=obj
    data.materials.append(materials['joint'])
    return dict(object=obj.name,segments=len(segments),diameter_m=diameter,minimum_edge_m=.03,dihedral_degrees=38,dangling_segments_removed=len(removed),source='Exterior skin components only; dangling traces pruned')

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
cockpit=m.camera('B52 windshield inspection',90,40,4,(0,18.5,1.4))
m.render(OUT/'cockpit_detail.png',cockpit,1100)
scene.camera=camera;scene.render.resolution_x=scene.render.resolution_y=style['master_resolution']
with tempfile.NamedTemporaryFile(dir=OUT,suffix='.blend',delete=False) as stream:temporary=Path(stream.name)
temporary.unlink();m.save(temporary);os.replace(temporary,OUT/'b52h_stratofortress.blend')
assert sum(r['source_faces'] for r in report)==len(model['faces'])
assert not any(o.type=='LIGHT' for o in scene.objects)
assert sha256(source)==style['source_sha256']
result=dict(passed=True,source_sha256=style['source_sha256'],source_groups=len(report),source_faces=len(model['faces']),
    retained_source_faces=sum(r['source_faces'] for r in report),archived_faces=sum(r['source_faces'] for r in report if r['archived']),
    original_topology_uv_preserved_in_source_archive=True,
    visible_fitting_faces_removed=sum(r['visible_fitting_faces_removed'] for r in report),
    radome_paint_boundary=dict(axis='world Y',position_m=style['radome_boundary_y_m'],method='Binary coordinate plane; independent of triangle centers'),
    uniform_source_scale=scale,source_forward='+X',source_up='+Y',
    physical_bounds=[list(lo),list(hi)],model_wingspan_m=hi.x-lo.x,model_length_including_tail_gun_m=hi.y-lo.y,
    nominal_length_m=48.5,nominal_wingspan_m=56.4,reference_url=style['reference_url'],
    ortho_scale=ortho,camera_center=list(center),delivery_resolution=size,draw_size_tiles=[draw_size,draw_size],
    tiles_per_meter=tiles_per_meter,pixels_per_tile=density,outline_pixels=style['outline_pixels'],
    palette_face_counts=dict(color_counts),objects=report,panel_joints=joints,lighting='Constant RGB emission by whole source skin component; no curvature gradient, lights, AO, shadows or PBR',
    blueprint_validated=False,in_game_tested=False,game_definition_added=False,articulation='Original separate control meshes retained; no animation added')
(OUT/'model_validation.json').write_text(json.dumps(result,indent=2)+'\n',encoding='utf-8')
print('B52_MODEL_PASS',len(report),'groups;',len(model['faces']),'faces;',size,'px',flush=True)
