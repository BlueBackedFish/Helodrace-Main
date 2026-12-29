"""Build the source-preserving, unlit MH-60M and render the in-game sprite layers.

Usage (repository root):
  blender -b --python-exit-code 1 --python ArtSource/MH60M/build.py -- [--layers-only]
Meshes use the reshaped canonical vertices from configure.py (shape_fit.py), with source faces and UVs.
"""
from pathlib import Path
import bpy,json,sys,math,os,tempfile
from mathutils import Vector,Matrix
ROOT=Path(__file__).resolve().parent;REPO=ROOT.parents[1];OUT=ROOT/'output';OUT.mkdir(exist_ok=True)
sys.path.insert(0,str(ROOT.parent/'VehiclePipeline'));from pipeline import read_obj,sha256
sys.path.insert(0,str(ROOT.parent/'PropAssets'));import modeling as m
sys.path.insert(0,str(ROOT));from canonical import MATRIX
import numpy as np,hashlib
args=sys.argv[sys.argv.index('--')+1:] if '--' in sys.argv else []
style=json.loads((ROOT/'style.json').read_text());source=json.loads((ROOT/'source.json').read_text());plan=json.loads((ROOT/'parts.json').read_text())
view=dict(style['view'])
obj_path=REPO/source['derived_obj'];assert sha256(obj_path)==plan['source_obj_sha256']
model=read_obj(obj_path);reshaped=np.load(REPO/'.temp/MH60MSource/reshaped_vertices.npy');assert hashlib.sha256(reshaped.astype('<f8').tobytes()).hexdigest()==plan['reshaped_vertices_sha256'];scene=m.start();scene.cycles.samples=16
materials={c:m.material('MH60 '+c,rgb) for c,rgb in plan['palette'].items()};slot={c:i for i,c in enumerate(materials)}
face_paint={fi:c for c,fs in plan['paint'].items() for fi in fs};assert len(face_paint)==plan['faces']==len(model['faces'])
source_matrix=Matrix.Identity(4)  # vertices are already canonical (reshaped); MATRIX kept in the report

def mesh_object(name,face_ids):
    faces=[model['faces'][fi] for fi in face_ids];ids=sorted({vi for f in faces for vi in f['vertices']});local={vi:i for i,vi in enumerate(ids)}
    mesh=bpy.data.meshes.new(name);mesh.from_pydata([tuple(reshaped[vi]) for vi in ids],[],[[local[vi] for vi in f['vertices']] for f in faces]);mesh.update()
    uv=mesh.uv_layers.new(name='Original source UV')
    for polygon,f in zip(mesh.polygons,faces):
        for li,ti in zip(polygon.loop_indices,f['uv']):
            if ti is not None:uv.data[li].uv=model['uv'][ti]
    for mat in materials.values():mesh.materials.append(mat)
    for polygon,fi in zip(mesh.polygons,face_ids):polygon.material_index=slot[face_paint[fi]]
    obj=bpy.data.objects.new(name,mesh);scene.collection.objects.link(obj);obj['source_face_count']=len(face_ids);return obj

origin=bpy.data.objects.new('MH60_ART_ORIGIN',None);scene.collection.objects.link(origin)
objects={};controllers={}
for part,face_ids in plan['parts'].items():
    obj=mesh_object('MH60 '+part,face_ids);objects[part]=obj
    if part=='omitted':obj.hide_render=True;obj.hide_set(True);obj['reason']='Wires and sub-pixel rods omitted from the sprite (ART_BRIEF.md section 2)'
    pivot=plan['pivots'].get(part)
    if pivot is None:
        obj.parent=origin;obj.matrix_world=source_matrix;continue
    ctrl=bpy.data.objects.new('CTRL_'+part,None);scene.collection.objects.link(ctrl);ctrl.parent=origin;ctrl.empty_display_size=.5
    if 'axis' in pivot:
        axis=Vector(pivot['axis']).normalized();ctrl.location=Vector(pivot['point']);ctrl.rotation_mode='QUATERNION';ctrl.rotation_quaternion=axis.to_track_quat('Z','Y')
        ctrl['rotation_axis']='local Z';ctrl['pivot_basis']=pivot['basis']
    else:
        ctrl.location=Vector((0,0,0));ctrl['slide_axis']=str(pivot['slide']);ctrl['pivot_basis']=pivot['basis']
    bpy.context.view_layer.update();obj.parent=ctrl;obj.matrix_world=source_matrix;controllers[part]=ctrl
bpy.context.view_layer.update()
# Simplification (user request): merge near-coplanar faces of the same colour; curved small parts may collapse.
simplified={}
for part,obj in objects.items():
    rule=style['simplify'].get(part)
    if not rule:continue
    before=len(obj.data.polygons);bpy.context.view_layer.objects.active=obj
    if rule.get('collapse_ratio',1)<1:
        mod=obj.modifiers.new('collapse','DECIMATE');mod.decimate_type='COLLAPSE';mod.ratio=rule['collapse_ratio'];mod.use_collapse_triangulate=False
        with bpy.context.temp_override(object=obj,active_object=obj):bpy.ops.object.modifier_apply(modifier=mod.name)
    mod=obj.modifiers.new('planar','DECIMATE');mod.decimate_type='DISSOLVE';mod.angle_limit=math.radians(rule['planar_angle']);mod.delimit={'MATERIAL'}
    with bpy.context.temp_override(object=obj,active_object=obj):bpy.ops.object.modifier_apply(modifier=mod.name)
    simplified[part]=dict(source_faces=before,faces=len(obj.data.polygons))
bpy.context.view_layer.update()

def show(*parts):
    for p,o in objects.items():o.hide_render=p not in parts or p=='omitted'

def spin(part,degrees):
    ctrl=controllers[part];axis=Vector(plan['pivots'][part]['axis']).normalized()
    ctrl.rotation_quaternion=axis.to_track_quat('Z','Y')@Matrix.Rotation(math.radians(degrees),4,'Z').to_quaternion()

def slide(part,metres):
    controllers[part].location=Vector(plan['pivots'][part]['slide'])*metres

def make_camera(elevation,ppm,hub_pixel,canvas):
    e=math.radians(elevation);forward=Vector((-math.cos(e),0,-math.sin(e)));rot=forward.to_track_quat('-Z','Y')
    right=rot@Vector((1,0,0));up=rot@Vector((0,1,0));hub=Vector(plan['pivots']['main_rotor']['point'])
    data=bpy.data.cameras.new('MH60 east');data.type='ORTHO';data.ortho_scale=canvas/ppm;data.clip_end=500
    cam=bpy.data.objects.new('MH60 east',data);scene.collection.objects.link(cam)
    cam.location=hub-forward*60-right*((hub_pixel[0]-canvas/2)/ppm)+up*((hub_pixel[1]-canvas/2)/ppm);cam.rotation_mode='QUATERNION';cam.rotation_quaternion=rot
    return cam

canvas=view['canvas'];master=canvas*2;ppm=view['pixels_per_meter'];cells_per_meter=ppm/(canvas/view['draw_size_cells'])
cam=make_camera(view['elevation_deg'],ppm*2,[c*2 for c in view['hub_pixel']],master)
door_open=view['door_slide_cells']/cells_per_meter
layers=OUT/'layers';frames=OUT/'frames'
show('fuselage','door_left');m.render(layers/'base.png',cam,master)
show('door_right');slide('door_right',door_open);m.render(layers/'door_front.png',cam,master);slide('door_right',0)
m.render(layers/'door_closed.png',cam,master)
show('main_rotor','tail_rotor');spin('main_rotor',view['parked_rotor_yaw_deg']);spin('tail_rotor',view['parked_tail_deg']);m.render(layers/'wing_park.png',cam,master)
show('fuselage','door_left','door_right','main_rotor','tail_rotor');m.render(layers/'ui_full.png',cam,master)
if '--layers-only' in args:print('MH60_LAYERS_ONLY');sys.exit(0)
# Motion-blur source frames: one quarter turn covers every pose of a four-bladed rotor.
cam_small=make_camera(view['elevation_deg'],ppm,view['hub_pixel'],canvas)
show('main_rotor')
for a in range(0,90,view['blur_step_deg']):spin('main_rotor',a);m.render(frames/f'main_{a:02d}.png',cam_small,canvas)
spin('main_rotor',view['parked_rotor_yaw_deg']);show('tail_rotor')
for a in range(0,90,view['blur_step_deg']):spin('tail_rotor',a);m.render(frames/f'tail_{a:02d}.png',cam_small,canvas)
spin('tail_rotor',view['parked_tail_deg'])
show('fuselage','door_left','door_right','main_rotor','tail_rotor')
for name,az,el in (('iso_front',40,30),('iso_rear',220,30),('side',0,0)):
    c=m.camera('MH60 '+name,az,el,22,(0,-3,2));c.location=Vector((0,-3,2))+(c.location-Vector((0,-3,2)))*8;c.data.clip_end=500;m.render(OUT/(name+'.png'),c,1200)
scene.camera=cam;scene.render.resolution_x=scene.render.resolution_y=master
with tempfile.NamedTemporaryFile(dir=OUT,suffix='.blend',delete=False) as stream:temporary=Path(stream.name)
temporary.unlink();m.save(temporary);os.replace(temporary,OUT/'mh60m.blend')
assert not any(o.type=='LIGHT' for o in scene.objects)
assert sum(o['source_face_count'] for o in objects.values())==len(model['faces'])
report=dict(passed=True,archive_sha256=source['archive_sha256'],source_object=source['object'],source_obj_sha256=plan['source_obj_sha256'],
    source_faces=len(model['faces']),simplified=simplified,shape_fit='analysis/shape_fit.json (reshaped to existing HD_MH60M_Base at 64 deg)',part_faces={p:o['source_face_count'] for p,o in objects.items()},source_to_canonical=MATRIX,
    pivots=plan['pivots'],view=view,door_open_metres=door_open,cells_per_meter=cells_per_meter,
    lighting='Constant emission only, no lights, AO, shadows or PBR',units='Source metres (rotor radius 8.03 m)',in_game_tested=False)
(OUT/'model_validation.json').write_text(json.dumps(report,indent=2)+'\n')
print('MH60_MODEL_PASS',report['part_faces'])
