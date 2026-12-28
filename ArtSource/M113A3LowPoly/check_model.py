"""blender -b --factory-startup -P check_model.py -- mesh                              Reopens the exported GLBs: mesh health and every pivot
blender -b --factory-startup -P check_model.py -- outline reference.obj work_dir     Outline match with the reference, which is only measured here, never copied
Writes model/check_<name>.json. The two can run side by side."""
import json, math, os, sys
import bpy, bmesh
import numpy as np
from mathutils import Matrix, Quaternion, Vector
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE); sys.dont_write_bytecode = True
import parts as P, style
WHAT, REF, TMP = (sys.argv[sys.argv.index('--') + 1:] + ['', ''])[:3]; S = style.SCALE; MODEL = os.path.join(HERE, 'model'); res = {}
AX = {'x': (1, 0, 0), 'y': (0, 1, 0), 'z': (0, 0, 1)}


def turn(k, deg):
    o = bpy.data.objects[k]; o.rotation_mode = 'QUATERNION'; o.rotation_quaternion = o.rotation_quaternion @ Quaternion(AX[P.NODE[k][3]], math.radians(deg)); bpy.context.view_layer.update()


def under(o, k):
    while o:
        if o.name == k: return True
        o = o.parent
    return False


def verts():
    out = {}
    for o in bpy.data.objects:
        if o.type != 'MESH': continue
        a = np.empty(3 * len(o.data.vertices)); o.data.vertices.foreach_get('co', a); w = np.array(o.matrix_world); out[o.name] = (a.reshape(-1, 3) @ w[:3, :3].T + w[:3, 3]) / S
    return out


for f in ('m113a3', 'm113a3_no_m2') if WHAT == 'mesh' else ():
    bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=os.path.join(MODEL, f + '.glb')); r = res[f] = {}
    meshes = [o for o in bpy.data.objects if o.type == 'MESH']; r['meshes'] = len(meshes); r['materials'] = len(bpy.data.materials); r['triangles'] = sum(len(o.data.polygons) for o in meshes); r['open_edges'] = r['inside_out_shells'] = 0
    for o in meshes:                                  # the exporter splits vertices by face; weld before testing
        b = bmesh.new(); b.from_mesh(o.data); bmesh.ops.remove_doubles(b, verts=b.verts, dist=1e-6); bad = sum(1 for e in b.edges if len(e.link_faces) % 2); r['open_edges'] += bad; bad and print('OPEN', o.name, bad, [[tuple(round(c / S, 4) for c in o.matrix_world @ v.co) for v in e.verts] for e in b.edges if len(e.link_faces) % 2]); r['inside_out_shells'] += b.calc_volume(signed=True) <= 0; b.free()
    r['m2_nodes'] = [o.name for o in bpy.data.objects if o.name.startswith('m2_') and o.type == 'EMPTY']
    if f == 'm113a3':                                 # each group turns about its own hinge and nothing else moves
        rest = verts(); r['pivots'] = {}
        for k, (parent, p, frame, ax) in P.NODE.items():
            if not ax: continue
            before = bpy.data.objects[k].rotation_quaternion.copy() if bpy.data.objects[k].rotation_mode == 'QUATERNION' else bpy.data.objects[k].rotation_euler.to_quaternion(); turn(k, 30); now = verts()
            axis = np.array((Matrix.Rotation(math.radians(frame[1]), 3, frame[0].upper()) if frame else Matrix.Identity(3)) @ Vector(AX[ax])); err = stray = 0; moved = 0
            for n, a in rest.items():
                b = now[n]; o = bpy.data.objects[n]
                if under(o, k):
                    R = np.array(Matrix.Rotation(math.radians(30), 3, Vector(axis))); err = max(err, np.abs((a - p) @ R.T + p - b).max()); moved += 1
                else: stray = max(stray, np.abs(a - b).max())
            assert err < 1e-4 and stray < 1e-6 and moved, (k, err, stray, moved); r['pivots'][k] = f'{moved} meshes about {ax}'
            bpy.data.objects[k].rotation_quaternion = before; bpy.context.view_layer.update()

# --- outlines: same orthographic camera on both, whip aerials left out, our cupola turned to where the reference parks it
VIEWS = {'side': ((0, 1, 0), (0, 0, 1)), 'top': ((0, 1, 0), (-1, 0, 0)), 'front': ((-1, 0, 0), (0, 0, 1))}; mask = {}


def shoot(tag, hide):
    s = bpy.context.scene; s.render.engine = 'BLENDER_WORKBENCH'; s.render.film_transparent = True; s.display.render_aa = 'OFF'; s.display.shading.light = 'FLAT'
    cam = bpy.data.objects.new('cam', bpy.data.cameras.new('cam')); s.collection.objects.link(cam); s.camera = cam; cam.data.type = 'ORTHO'; cam.data.ortho_scale = 6; cam.data.clip_end = 300; s.render.resolution_x, s.render.resolution_y = 1800, 1200
    for o in bpy.data.objects:
        if o.type == 'MESH': o.hide_render = hide(o)
    for v, (r, u) in VIEWS.items():
        r, u = Vector(r), Vector(u); b = r.cross(u); cam.matrix_world = Matrix.Translation(Vector((0, -.2, 1.2)) + b * 60) @ Matrix((r, u, b)).transposed().to_4x4()
        s.render.filepath = os.path.join(TMP, f'{tag}_{v}.png'); bpy.ops.render.render(write_still=True); im = bpy.data.images.load(s.render.filepath); mask[tag, v] = np.array(im.pixels[:]).reshape(1200, 1800, 4)[::-1, :, 3] > .5


GUN = lambda o: o.name.startswith(('m2_', 'bone_mg'))
for only in ('all', 'no_gun') if WHAT == 'outline' else ():
    bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.import_scene.gltf(filepath=os.path.join(MODEL, 'm113a3.glb')); bpy.data.objects['m113a3'].scale = (1 / S,) * 3
    turn('cupola', -P.SWING); turn('m2_pintle', P.SWING); shoot('ours_' + only, lambda o: o.name.startswith('aerial_') and 'base' not in o.name or only == 'no_gun' and GUN(o))
    bpy.ops.wm.read_factory_settings(use_empty=True); bpy.ops.wm.obj_import(filepath=REF, forward_axis='Z', up_axis='Y', use_split_objects=True); shoot('ref_' + only, lambda o: o.name.startswith('antenna') or only == 'no_gun' and GUN(o))
if WHAT == 'outline': res['outline_iou'] = {f'{v}{"" if only == "all" else " without the gun"}': round(float((mask['ours_' + only, v] & mask['ref_' + only, v]).sum() / (mask['ours_' + only, v] | mask['ref_' + only, v]).sum()), 3) for only in ('all', 'no_gun') for v in VIEWS}
json.dump(res, open(os.path.join(MODEL, f'check_{WHAT}.json'), 'w'), indent=1)
print('CHECK', json.dumps({k: v for k, v in res.items()}))
