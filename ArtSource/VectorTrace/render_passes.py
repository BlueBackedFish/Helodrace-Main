"""Blender side of the vector tracer: render analysis passes of a model for one orthographic camera.

  blender -b <model.blend> --python-exit-code 1 --python ArtSource/VectorTrace/render_passes.py -- <job.json> <out_dir> [masks|passes]

job.json:
  objects       mesh objects to include (modifiers are applied on copies, so face ids are stable)
  camera        {elevation_deg, azimuth_deg, ortho_scale, centre:[x,y,z], resolution}
                azimuth 0 = camera on the -X side looking +X (screen right = -Y), as the UH-60M trace
  fit           {elevations:[...], ortho_scale, centre, resolution} for `masks`
masks : silhouette PNG per elevation (fit_camera.py)
passes: face_id.npy (int32, -1 empty), normal.npy (world, per face, flat), uv.npy (active UV per pixel, -1 empty), albedo.npy (linear RGB of the
        material base colour, unlit), lit.png (the file's own lights/materials), faces.npz
        (per-face object, area, centroid, normal, mean UV albedo) and camera.json
"""
from pathlib import Path
import bpy,bmesh,json,math,sys,os
import numpy as np
from mathutils import Vector

args=sys.argv[sys.argv.index('--')+1:];job=json.loads(Path(args[0]).read_text(encoding='utf-8'));out=Path(args[1]);out.mkdir(parents=True,exist_ok=True)
mode=args[2] if len(args)>2 else 'passes'
scene=bpy.context.scene

def make_camera(cam):
    e=math.radians(cam['elevation_deg']);a=math.radians(cam.get('azimuth_deg',0))
    # azimuth 0: camera on -X looking toward +X and down
    d=Vector((math.cos(e)*math.cos(a),math.cos(e)*math.sin(a),-math.sin(e)))
    data=bpy.data.cameras.new('trace');data.type='ORTHO';data.ortho_scale=cam['ortho_scale'];data.clip_end=1000
    o=bpy.data.objects.new('trace',data);scene.collection.objects.link(o)
    o.location=Vector(cam['centre'])-d*200;o.rotation_mode='QUATERNION';o.rotation_quaternion=d.to_track_quat('-Z','Y');scene.camera=o
    scene.render.resolution_x=scene.render.resolution_y=cam['resolution'];scene.render.resolution_percentage=100
    bpy.context.view_layer.update();return o

wanted=set(job['objects'])
for o in bpy.data.objects:
    if o.type in('MESH','CURVE'):o.hide_render=o.name not in wanted

if mode=='masks':
    scene.render.engine='BLENDER_WORKBENCH';scene.render.film_transparent=True;scene.display.shading.light='FLAT';scene.display.shading.color_type='SINGLE'
    fit=job['fit']
    for e in fit['elevations']:
        c=make_camera(dict(elevation_deg=e,azimuth_deg=job['camera'].get('azimuth_deg',0),ortho_scale=fit['ortho_scale'],centre=fit['centre'],resolution=fit['resolution']))
        scene.render.filepath=str(out/f'mask_{e:05.1f}.png');bpy.ops.render.render(write_still=True);bpy.data.objects.remove(c)
    print('TRACE_MASKS',fit['elevations']);sys.exit(0)

cam=make_camera(job['camera'])
# Lit reference as the artist saw it (file's own engine, lights and view transform).
scene.render.film_transparent=True;scene.render.image_settings.file_format='PNG';scene.render.image_settings.color_mode='RGBA'
scene.render.filepath=str(out/'lit.png');bpy.ops.render.render(write_still=True)

# Analysis copies: modifiers applied, one mesh per source object.
dg=bpy.context.evaluated_depsgraph_get();copies=[];offset=0;faces=dict(object=[],area=[],centroid=[],normal=[],uv_albedo=[],material=[])
names=[];bases={}
def base_colour_image(mat):
    if not mat or not mat.use_nodes:return None
    for n in mat.node_tree.nodes:
        if n.type=='BSDF_PRINCIPLED' and n.inputs['Base Color'].is_linked:
            src=n.inputs['Base Color'].links[0].from_node
            if src.type=='TEX_IMAGE':return src
    return None
for o in [o for o in bpy.data.objects if o.name in wanted]:
    me=bpy.data.meshes.new_from_object(o.evaluated_get(dg),preserve_all_data_layers=True,depsgraph=dg);me.transform(o.matrix_world)
    c=bpy.data.objects.new('TRACE_'+o.name,me);scene.collection.objects.link(c);o.hide_render=True
    bases[o.name]=offset;names.append(o.name);n=len(me.polygons)
    ids=np.arange(offset,offset+n);offset+=n
    attr=me.attributes.new('trace_id','FLOAT_COLOR','FACE');nrm=me.attributes.new('trace_normal','FLOAT_COLOR','FACE')
    for p,i in zip(me.polygons,ids):
        attr.data[p.index].color=((i+1)%4096/4096.0,((i+1)//4096)/4096.0,0,1)
        nn=p.normal;nrm.data[p.index].color=(0.5+0.5*nn.x,0.5+0.5*nn.y,0.5+0.5*nn.z,1)  # encoded: negatives would be clamped
        faces['object'].append(len(names)-1);faces['area'].append(p.area);faces['centroid'].append(tuple(p.center));faces['normal'].append(tuple(nn))
        mat=me.materials[p.material_index] if p.material_index<len(me.materials) else None;faces['material'].append(mat.name if mat else '')
    # mean albedo per face from the base-colour image at the face's loop UVs (unlit, linear)
    uv=me.uv_layers.active;cache={}
    for p in me.polygons:
        mat=me.materials[p.material_index] if p.material_index<len(me.materials) else None;tex=base_colour_image(mat);val=(1,1,1)
        if tex and uv and tex.image:
            img=tex.image
            if img.name not in cache:
                px=np.array(img.pixels[:],dtype=np.float32).reshape(img.size[1],img.size[0],img.channels);cache[img.name]=px
            px=cache[img.name];h,w=px.shape[:2]
            uvs=np.array([uv.data[li].uv for li in p.loop_indices]);pts=np.vstack([uvs.mean(0),(uvs+uvs.mean(0))/2])
            xs=(np.mod(pts[:,0],1)*(w-1)).astype(int);ys=(np.mod(pts[:,1],1)*(h-1)).astype(int);val=tuple(np.median(px[ys,xs,:3],0))  # byte images: stored sRGB values
        faces['uv_albedo'].append(val)
    copies.append(c)

def emission_material(name,build):
    m=bpy.data.materials.new(name);m.use_nodes=True;t=m.node_tree;t.nodes.clear()
    em=t.nodes.new('ShaderNodeEmission');out_=t.nodes.new('ShaderNodeOutputMaterial');t.links.new(em.outputs[0],out_.inputs[0]);build(t,em);return m
def attr_mat(attr):
    def b(t,em):
        a=t.nodes.new('ShaderNodeAttribute');a.attribute_name=attr;a.attribute_type='GEOMETRY';t.links.new(a.outputs['Color'],em.inputs['Color'])
    return emission_material('TRACE '+attr,b)

# Exact float passes through Cycles (1 centre sample, no pixel filter, raw view), saved as EXR then .npy.
scene.render.engine='CYCLES';scene.cycles.samples=1;scene.cycles.use_denoising=False;scene.render.filter_size=0.01
scene.view_settings.view_transform='Raw' if 'Raw' in [i.identifier for i in scene.view_settings.bl_rna.properties['view_transform'].enum_items] else 'Standard'
scene.view_settings.look='None';scene.view_settings.exposure=0;scene.view_settings.gamma=1
scene.render.image_settings.file_format='OPEN_EXR';scene.render.image_settings.color_depth='32';scene.render.image_settings.color_mode='RGBA'
scene.view_layers[0].use_pass_z=True
def render_exr(name,material):
    for c in copies:
        c.data.materials.clear();c.data.materials.append(material)
    scene.render.filepath=str(out/(name+'.exr'));bpy.ops.render.render(write_still=True)
    img=bpy.data.images.load(str(out/(name+'.exr')));px=np.array(img.pixels[:],dtype=np.float32).reshape(img.size[1],img.size[0],4)[::-1];bpy.data.images.remove(img)
    os.remove(out/(name+'.exr'));return px
ids=render_exr('face_id',attr_mat('trace_id'))
face_id=np.where(ids[:,:,3]>0.5,np.round(ids[:,:,0]*4096).astype(np.int64)+np.round(ids[:,:,1]*4096).astype(np.int64)*4096-1,-1).astype(np.int32)
np.save(out/'face_id.npy',face_id)
nrm=render_exr('normal',attr_mat('trace_normal'));nv=nrm[:,:,:3]*2-1;nv/=np.maximum(np.linalg.norm(nv,axis=2,keepdims=True),1e-9);nv[face_id<0]=0;np.save(out/'normal.npy',nv.astype(np.float32))
# texture coordinates per pixel (active UV map): where on the texture each visible pixel samples
def uv_mat():
    def b_(t,em):
        u=t.nodes.new('ShaderNodeUVMap');t.links.new(u.outputs['UV'],em.inputs['Color'])
    return emission_material('TRACE uv',b_)
uvp=render_exr('uv',uv_mat());uvp=uvp[:,:,:2].copy();uvp[face_id<0]=-1;np.save(out/'uv.npy',uvp.astype(np.float32))
# Unlit albedo: each copy keeps its own material slots, with base colour routed to emission.
alb_mats={}
for c,name in zip(copies,names):
    src=bpy.data.objects[name];c.data.materials.clear()
    for slot in src.material_slots:
        mat=slot.material
        if mat and mat.name not in alb_mats:
            tex=base_colour_image(mat)
            def b(t,em,tex=tex,mat=mat):
                if tex and tex.image:
                    n=t.nodes.new('ShaderNodeTexImage');n.image=tex.image;n.interpolation='Closest';t.links.new(n.outputs['Color'],em.inputs['Color'])
                else:
                    bc=[n for n in mat.node_tree.nodes if n.type=='BSDF_PRINCIPLED'] if mat and mat.use_nodes else []
                    em.inputs['Color'].default_value=bc[0].inputs['Base Color'].default_value if bc else (0.8,0.8,0.8,1)
            alb_mats[mat.name]=emission_material('TRACE albedo '+mat.name,b)
        c.data.materials.append(alb_mats[mat.name] if mat else attr_mat('trace_normal'))
scene.render.filepath=str(out/'albedo.exr');bpy.ops.render.render(write_still=True)
img=bpy.data.images.load(str(out/'albedo.exr'));px=np.array(img.pixels[:],dtype=np.float32).reshape(img.size[1],img.size[0],4)[::-1];bpy.data.images.remove(img);os.remove(out/'albedo.exr')
np.save(out/'albedo.npy',px[:,:,:3])
np.savez_compressed(out/'faces.npz',**{k:np.asarray(v) for k,v in faces.items()},objects=np.asarray(names))
r=cam.rotation_quaternion;right=r@Vector((1,0,0));up=r@Vector((0,1,0));fwd=r@Vector((0,0,-1))
(out/'camera.json').write_text(json.dumps(dict(job['camera'],right=list(right),up=list(up),forward=list(fwd),objects=names,face_offsets=bases,faces=offset),indent=1))
print('TRACE_PASSES',offset,'faces;',int((face_id>=0).sum()),'covered px')
