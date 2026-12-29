"""blender -b --factory-startup -P check_model.py     Reopens the exported GLBs: mesh health, and every node turned about its own pivot. Writes model/check.json. After ../M113A3LowPoly/check_model.py."""
import json, math, os, sys
import bpy, bmesh
import numpy as np
from mathutils import Matrix, Quaternion, Vector
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE); sys.dont_write_bytecode = True
import parts as P
from shapes import style
S = style.SCALE; MODEL = os.path.join(HERE, 'model'); res = {}; AX = {'x': (1, 0, 0), 'y': (0, 1, 0), 'z': (0, 0, 1)}


def under(o, k):
    while o:
        if o.name == k: return True
        o = o.parent
    return False


def verts():
    out = {}
    for o in bpy.data.objects:
        if o.type == 'MESH': a = np.empty(3 * len(o.data.vertices)); o.data.vertices.foreach_get('co', a); w = np.array(o.matrix_world); out[o.name] = (a.reshape(-1, 3) @ w[:3, :3].T + w[:3, 3]) / S
    return out


for f in ('m163', 'm163_damage'):
    bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=os.path.join(MODEL, f + '.glb')); r = res[f] = {}
    meshes = [o for o in bpy.data.objects if o.type == 'MESH']; r['meshes'] = len(meshes); r['materials'] = len(bpy.data.materials); r['triangles'] = sum(len(o.data.polygons) for o in meshes); r['open_edges'] = r['inside_out_parts'] = 0
    for o in meshes: b = bmesh.new(); b.from_mesh(o.data); bmesh.ops.remove_doubles(b, verts=b.verts, dist=1e-6); r['open_edges'] += sum(len(e.link_faces) % 2 for e in b.edges); r['inside_out_parts'] += b.calc_volume(signed=True) <= 0; b.free()          # the exporter splits vertices by face; weld before testing
    if f == 'm163':                                                               # each group turns about its own hinge and nothing else moves
        rest = verts(); r['pivots'] = {}
        for k, (parent, p, frame, ax) in P.NODE.items():
            if not ax: continue
            o = bpy.data.objects[k]; o.rotation_mode = 'QUATERNION'; before = o.rotation_quaternion.copy(); o.rotation_quaternion = before @ Quaternion(AX[ax], math.radians(30)); bpy.context.view_layer.update(); now = verts()
            axis = np.array((Matrix.Rotation(math.radians(frame[1]), 3, frame[0].upper()) if frame else Matrix.Identity(3)) @ Vector(AX[ax])); err = stray = moved = 0; R = np.array(Matrix.Rotation(math.radians(30), 3, Vector(axis)))
            for n, a in rest.items():
                if under(bpy.data.objects[n], k): err = max(err, np.abs((a - p) @ R.T + p - now[n]).max()); moved += 1
                else: stray = max(stray, np.abs(a - now[n]).max())
            assert err < 1e-4 and stray < 1e-6 and moved, (k, err, stray, moved); r['pivots'][k] = f'{moved} meshes about {ax}'; o.rotation_quaternion = before; bpy.context.view_layer.update()
json.dump(res, open(os.path.join(MODEL, 'check.json'), 'w'), indent=1); print('CHECK', json.dumps(res)); assert not any(r['open_edges'] or r['inside_out_parts'] for r in res.values())
