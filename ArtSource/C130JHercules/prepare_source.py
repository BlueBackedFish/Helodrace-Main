"""Read the pinned FBX archive and export a deterministic, UV-preserving OBJ intake."""
from pathlib import Path
import bpy,sys,json,subprocess,hashlib

ROOT=Path(__file__).resolve().parent;REPO=ROOT.parents[1]
source=json.loads((ROOT/'source.json').read_text(encoding='utf-8'))
digest=lambda p:hashlib.sha256(Path(p).read_bytes()).hexdigest()
archive=Path(source['archive']);assert digest(archive)==source['archive_sha256']
cache=REPO/'.temp/C130JHerculesSource';cache.mkdir(parents=True,exist_ok=True)
subprocess.run([source['seven_zip'],'x',str(archive),source['fbx_member'],'-o'+str(cache),'-y'],check=True,stdout=subprocess.DEVNULL)
fbx=cache/source['fbx_member'];assert digest(fbx)==source['fbx_sha256']
bpy.ops.wm.read_factory_settings(use_empty=True);bpy.ops.import_scene.fbx(filepath=str(fbx))
assert len(bpy.data.actions)==0,'Review source pose if an animation appears'
objects=[o for o in bpy.context.scene.objects if o.type=='MESH']
metadata=[];output=REPO/source['derived_obj'];output.parent.mkdir(exist_ok=True)
with output.open('w',encoding='utf-8',newline='\n') as stream:
    offset=0;uv_offset=0
    for obj in objects:
        mesh=obj.data;stream.write('o '+obj.name+'\ng '+obj.name+'\n')
        for vertex in mesh.vertices:
            p=obj.matrix_world@vertex.co;stream.write('v '+' '.join(format(c,'.9g') for c in p)+'\n')
        uv=mesh.uv_layers.active
        if uv:
            for point in uv.data:stream.write('vt '+' '.join(format(c,'.9g') for c in point.uv)+'\n')
        material=None
        for polygon in mesh.polygons:
            slot=polygon.material_index
            name=mesh.materials[slot].name if slot<len(mesh.materials) and mesh.materials[slot] else 'UNASSIGNED'
            if name!=material:stream.write('usemtl '+name+'\n');material=name
            stream.write('f '+' '.join(str(offset+vi+1)+(('/'+str(uv_offset+li+1)) if uv else '') for vi,li in zip(polygon.vertices,polygon.loop_indices))+'\n')
        metadata.append(dict(name=obj.name,origin=list(obj.matrix_world.translation),matrix_world=[list(row) for row in obj.matrix_world],
            vertices=len(mesh.vertices),faces=len(mesh.polygons),uv_layers=[layer.name for layer in mesh.uv_layers],parent=obj.parent.name if obj.parent else None))
        offset+=len(mesh.vertices);uv_offset+=len(mesh.loops) if uv else 0
report=dict(archive_sha256=digest(archive),fbx_sha256=digest(fbx),derived_obj_sha256=digest(output),objects=metadata,
    mesh_count=len(objects),faces=sum(item['faces'] for item in metadata),native_up='+Z',native_forward='-Y',source_actions=0)
(REPO/source['metadata']).write_text(json.dumps(report,indent=2)+'\n',encoding='utf-8')
assert len(objects)==66 and report['faces']==83994
print('C130_SOURCE_PASS: 66 meshes / 83994 faces; source transforms baked, UVs retained')
