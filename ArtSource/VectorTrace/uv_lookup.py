"""Where on the texture is this part of the picture? Screen boxes -> visible faces -> UV bounding boxes.

  blender -b <model.blend> --python-exit-code 1 --python ArtSource/VectorTrace/uv_lookup.py -- <job.json> <pass_dir> <boxes.json> <out.json>
boxes.json: {"name": [x0,y0,x1,y1] in canvas px (job canvas, e.g. 1024)}. Uses face_id.npy from render_passes.py
(same object order and modifier evaluation), prints per box the UV bbox (texture px) and the face ids.
"""
from pathlib import Path
import bpy,json,sys
import numpy as np
args=sys.argv[sys.argv.index('--')+1:];job=json.loads(Path(args[0]).read_text(encoding='utf-8'));P=Path(args[1])
boxes=json.loads(Path(args[2]).read_text());fid=np.load(P/'face_id.npy');k=fid.shape[0]/job.get('canvas',1024)
dg=bpy.context.evaluated_depsgraph_get();faces=[]
for o in [o for o in bpy.data.objects if o.name in set(job['objects'])]:
    me=bpy.data.meshes.new_from_object(o.evaluated_get(dg),preserve_all_data_layers=True,depsgraph=dg);uv=me.uv_layers.active
    img=None
    for m in me.materials:
        for n in (m.node_tree.nodes if m and m.use_nodes else []):
            if n.type=='TEX_IMAGE' and n.outputs['Color'].is_linked and any(l.to_socket.name=='Base Color' for l in n.outputs['Color'].links):img=n.image
    for p in me.polygons:faces.append((o.name,[tuple(uv.data[li].uv) for li in p.loop_indices] if uv else [],img.size[:] if img else (1,1)))
out={}
for name,(x0,y0,x1,y1) in boxes.items():
    ids=np.unique(fid[int(y0*k):int(y1*k),int(x0*k):int(x1*k)]);ids=ids[ids>=0]
    pts=np.array([q for i in ids for q in faces[i][1]]) if len(ids) else np.zeros((0,2));w,h=faces[ids[0]][2] if len(ids) else (1,1)
    out[name]=dict(faces=ids.tolist()[:400],uv_bbox_px=[float(pts[:,0].min()*w),float((1-pts[:,1].max())*h),float(pts[:,0].max()*w),float((1-pts[:,1].min())*h)] if len(pts) else None)
    print('UVLOOKUP',name,len(ids),'faces; texture px box (x0,y0,x1,y1 top-down)',[round(v) for v in out[name]['uv_bbox_px']] if out[name]['uv_bbox_px'] else None)
Path(args[3]).write_text(json.dumps(out))
