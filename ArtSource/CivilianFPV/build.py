"""Author a civilian FPV quadcopter. Run with Blender --background --python."""
import json
import math
from pathlib import Path
import sys

import bpy
import bmesh
from mathutils import Vector

ROOT = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT.parent / 'PropAssets'))
from modeling import start, material, box, cylinder, cable, camera, render, save
sys.path.insert(0, str(ROOT.parent / 'Mortar60mm'))
import profile as mortar60

OUT = ROOT / 'output'
OUT.mkdir(exist_ok=True)
scene = start()
scene.cycles.samples = 16
scene.render.threads_mode = 'FIXED'
scene.render.threads = 8
scene.unit_settings.system = 'METRIC'
scene.unit_settings.scale_length = 1
scene.render.fps = 24
scene.frame_end = 25

PALETTE = {
    'carbon_top': [72, 75, 78], 'carbon_edge': [43, 45, 48],
    'deck_top': [119, 122, 125], 'deck_edge': [74, 77, 80],
    'motor_side': [65, 68, 71], 'motor_cap': [133, 136, 139],
    'polymer_top': [62, 65, 68], 'polymer_edge': [37, 40, 43],
    'battery_top': [101, 104, 106], 'battery_edge': [72, 75, 77],
    'rubber': [29, 31, 33], 'lens': [39, 52, 58],
    'lens_inner': [19, 25, 29], 'lens_glint': [109, 128, 135],
    'plug': [160, 143, 87], 'wire_red': [118, 65, 59],
    # Payload modules and the fiber-optic spool (hidden in the review renders; game variants show one at a time).
    # HEAT warhead and mortar round in the missiles' FDE (TOW / Hellfire FDE ladder, top and darkest step).
    'warhead_top': [134, 113, 89], 'warhead_edge': [106, 90, 72],
    'frag_top': [104, 112, 86], 'frag_edge': [76, 82, 62],
    'round_top': [134, 113, 89], 'round_edge': [106, 90, 72], 'round_band': [201, 162, 39],
    'fuze': [150, 146, 128], 'gimbal_top': [100, 103, 106], 'gimbal_edge': [70, 73, 76],
    'spool_top': [168, 170, 166], 'spool_edge': [128, 130, 126], 'spool_cap': [70, 72, 74],
}
M = {key: material(key, rgb) for key, rgb in PALETTE.items()}
# Spinning-rotor discs for the in-flight sprite: fixed Emission mixed with transparency.
DISC_PALETTE = {'rotor_disc': ([62, 65, 68], .30), 'rotor_disc_rim': ([37, 40, 43], .55)}


def translucent(name, rgb, alpha):
    mat = material(name, rgb)
    nodes, links = mat.node_tree.nodes, mat.node_tree.links
    emission = next(n for n in nodes if n.type == 'EMISSION')
    output = next(n for n in nodes if n.type == 'OUTPUT_MATERIAL')
    clear = nodes.new('ShaderNodeBsdfTransparent')
    mix = nodes.new('ShaderNodeMixShader')
    mix.inputs[0].default_value = alpha
    links.new(clear.outputs[0], mix.inputs[1])
    links.new(emission.outputs[0], mix.inputs[2])
    links.new(mix.outputs[0], output.inputs[0])
    mat.blend_method = 'BLEND'
    mat['alpha'] = alpha
    return mat


M.update({key: translucent(key, rgb, alpha) for key, (rgb, alpha) in DISC_PALETTE.items()})
flight_discs = bpy.data.collections.new('Flight_rotor_discs')
scene.collection.children.link(flight_discs)
static_blades = []
root = bpy.data.objects.new('CivilianFPV_1x1', None)
scene.collection.objects.link(root)
root['footprint_cells'] = [1, 1]
root['forward'] = '-Y'
root['rotor_swept_bounds_xy'] = [-0.5, -0.5, 0.5, 0.5]
root['purpose'] = 'Civilian hobby / aerial photography FPV quadcopter'


def attach(obj, parent=root):
    obj.parent = parent
    return obj


def block(name, location, size, top='carbon_top', side='carbon_edge', bevel=0.006):
    return attach(box(name, location, size, M[top], bevel, M[side]))


def tube(name, a, b, radius, side='motor_side', cap=None, segments=24):
    obj = attach(cylinder(name, a, b, radius, M[side], segments))
    if cap:
        obj.data.materials.append(M[cap])
        for face in obj.data.polygons:
            face.material_index = int(abs(face.normal.z) > 0.8)
    return obj


def prism(name, xy, z, thickness, parent):
    n = len(xy)
    verts = [(x, y, z + dz) for dz in (0, thickness) for x, y in xy]
    faces = [tuple(reversed(range(n))), tuple(range(n, n * 2))]
    faces += [(i, (i + 1) % n, (i + 1) % n + n, i + n) for i in range(n)]
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(verts, [], faces)
    mesh.materials.append(M['polymer_edge'])
    mesh.materials.append(M['polymer_top'])
    mesh.polygons[1].material_index = 1
    mesh.update()
    obj = bpy.data.objects.new(name, mesh)
    scene.collection.objects.link(obj)
    attach(obj, parent)
    return obj


# Two carbon sandwich plates, four separate arms and exposed deck standoffs.
block('Lower_carbon_plate', (0, 0, 0.065), (0.23, 0.40, 0.022))
block('Upper_equipment_deck', (0, 0.005, 0.119), (0.225, 0.35, 0.018), 'deck_top', 'deck_edge')
for x in (-0.085, 0.085):
    for y in (-0.125, 0.125):
        tube('Deck_standoff', (x, y, 0.073), (x, y, 0.112), 0.013, 'polymer_edge', 'polymer_top', 12)
        tube('Deck_fastener', (x, y, 0.129), (x, y, 0.133), 0.010, 'motor_side', 'motor_cap', 12)

rotors = []
for index, (sx, sy) in enumerate([(-1, -1), (1, -1), (1, 1), (-1, 1)]):
    x, y = sx * 0.295, sy * 0.295
    start_point = Vector((sx * .07, sy * .09, .061))
    end_point = Vector((x, y, .061))
    arm = block(f'Arm_{index + 1}', (start_point + end_point) / 2,
                (.070, (end_point - start_point).length + .035, .028))
    delta = end_point - start_point
    arm.rotation_euler.z = -math.atan2(delta.x, delta.y)
    tube(f'Motor_base_{index + 1}', (x, y, .055), (x, y, .079), .048, 'carbon_edge', 'carbon_top')
    tube(f'Motor_bell_{index + 1}', (x, y, .079), (x, y, .122), .038, 'motor_side', 'motor_cap')
    tube(f'Motor_crown_{index + 1}', (x, y, .122), (x, y, .132), .031, 'carbon_edge', 'carbon_top')
    block(f'Landing_pad_{index + 1}', (x, y, .026), (.062, .062, .052), 'rubber', 'rubber')
    pivot = bpy.data.objects.new(f'Rotor_{index + 1}_pivot', None)
    scene.collection.objects.link(pivot)
    attach(pivot)
    pivot.location = (x, y, .137)
    pivot['swept_radius'] = .205
    pivot['spin_direction'] = 1 if index % 2 == 0 else -1
    # Broad swept tri-blades: a closed solid per vane, not transparent rotor discs.
    outline = [(.018, -.012), (.058, -.024), (.142, -.040), (.194, -.024),
               (.205, 0), (.193, .018), (.120, .022), (.052, .012)]
    assert max(math.hypot(a, b) for a, b in outline) <= .20501
    for blade in range(3):
        angle = math.radians(blade * 120 + 15 + index * 30)
        xy = [(a * math.cos(angle) - b * math.sin(angle),
               a * math.sin(angle) + b * math.cos(angle)) for a, b in outline]
        static_blades.append(prism(f'Rotor_{index + 1}_blade_{blade + 1}', xy, 0, .006, pivot))
    # In flight the blades are replaced by a translucent swept disc with a denser rim.
    bpy.ops.mesh.primitive_cylinder_add(vertices=48, radius=.205, depth=.004, location=(0, 0, .003))
    disc = bpy.context.object
    disc.name = f'Rotor_{index + 1}_flight_disc'
    disc.data.materials.append(M['rotor_disc'])
    bpy.ops.mesh.primitive_torus_add(major_segments=48, minor_segments=8, major_radius=.199,
                                     minor_radius=.006, location=(0, 0, .003))
    rim = bpy.context.object
    rim.name = f'Rotor_{index + 1}_flight_disc_rim'
    rim.data.materials.append(M['rotor_disc_rim'])
    for obj in (disc, rim):
        obj.parent = pivot
        for collection in list(obj.users_collection):
            collection.objects.unlink(obj)
        flight_discs.objects.link(obj)
        obj.hide_render = True
    hub = tube(f'Rotor_{index + 1}_hub', (0, 0, -.002), (0, 0, .014), .025, 'motor_side', 'motor_cap', 16)
    hub.parent = pivot
    pivot.rotation_euler.z = 0
    pivot.keyframe_insert(data_path='rotation_euler', frame=1)
    pivot.rotation_euler.z = pivot['spin_direction'] * math.tau
    pivot.keyframe_insert(data_path='rotation_euler', frame=25)
    rotors.append(pivot)

# Visible removable battery and two rubber retention straps.
block('Battery_cradle', (0, .025, .137), (.191, .304, .018), 'rubber', 'rubber')
block('Battery_pack', (0, .025, .180), (.174, .280, .075), 'battery_top', 'battery_edge', .014)
for y in (-.047, .096):
    block('Battery_retention_strap', (0, y, .222), (.183, .028, .012), 'rubber', 'rubber', .002)
    for x in (-.091, .091):
        block('Strap_side', (x, y, .180), (.012, .028, .080), 'rubber', 'rubber', .002)
    block('Strap_buckle', (.045, y, .231), (.041, .036, .008), 'motor_cap', 'motor_side', .002)
attach(cable('Battery_power_lead', [(.060, .166, .190), (.095, .200, .166), (.090, .176, .121)], .006, M['wire_red']))
block('Battery_connector', (.090, .172, .130), (.030, .034, .024), 'plug', 'battery_edge')

# Forward-facing FPV camera: suspended between two front mounting cheeks.
for x in (-.074, .074):
    block('Camera_mount_cheek', (x, -.174, .125), (.025, .096, .085), 'polymer_top', 'polymer_edge')
block('FPV_camera_housing', (0, -.195, .128), (.116, .083, .075), 'deck_top', 'deck_edge', .012)
tube('Camera_lens_bezel', (0, -.231, .132), (0, -.255, .132), .038, 'rubber', 'motor_side')
tube('Camera_optical_glass', (0, -.255, .132), (0, -.258, .132), .028, 'lens', 'lens')
tube('Camera_inner_lens', (0, -.258, .132), (0, -.260, .132), .016, 'lens_inner', 'lens_inner')
tube('Camera_fixed_glass_mark', (-.012, -.260, .146), (-.012, -.261, .146), .005, 'lens_glint')

# Payload modules (one per game variant) and the fiber-optic spool accessory. Each is its own collection,
# hidden in the review renders; render_game.py shows the one a variant needs.
module_parts = {}


def module_collection(name):
    collection = bpy.data.collections.new(name)
    scene.collection.children.link(collection)
    module_parts[name] = []
    return collection


def to_module(collection, obj):
    obj.parent = root
    for c in list(obj.users_collection):
        c.objects.unlink(obj)
    collection.objects.link(obj)
    obj.hide_render = True
    module_parts[collection.name].append(obj.name)
    return obj


def cone(name, a, b, r1, r2, top, side=None, segments=24):
    a, b = Vector(a), Vector(b)
    v = b - a
    bpy.ops.mesh.primitive_cone_add(vertices=segments, radius1=r1, radius2=r2, depth=v.length, location=(a + b) / 2)
    obj = bpy.context.object
    obj.name = name
    obj.rotation_euler = v.to_track_quat('Z', 'Y').to_euler()
    obj.data.materials.append(M[top])
    if side:
        obj.data.materials.append(M[side])
        for face in obj.data.polygons:
            face.material_index = 0 if abs(face.normal.z) > .8 else 1
    return obj


def part(collection, obj):
    return to_module(collection, obj)


# HEAT: an anti-tank rocket warhead slung under the frame, nose well ahead of the frame so it reads from above.
heat = module_collection('Module_HEAT')
part(heat, tube('HEAT_warhead_body', (0, .05, .046), (0, -.20, .046), .045, 'warhead_edge', 'warhead_top'))
part(heat, cone('HEAT_ogive', (0, -.20, .046), (0, -.34, .046), .045, .014, 'warhead_top', 'warhead_edge'))
part(heat, tube('HEAT_fuze_probe', (0, -.34, .046), (0, -.40, .046), .011, 'fuze', 'fuze', 12))
part(heat, tube('HEAT_tail_ring', (0, .05, .046), (0, .07, .046), .034, 'warhead_edge', 'warhead_top', 16))
for y in (.02, -.10):
    part(heat, block('HEAT_strap', (0, y, .052), (.100, .016, .070), 'rubber', 'rubber', .002))

# HE: a rectangular block charge about the size of the frame body, strapped flat under the plates and hanging
# a little below the landing pads, with a detonator at the front.
he = module_collection('Module_HE')
part(he, block('HE_block', (0, -.005, .012), (.22, .34, .082), 'frag_top', 'frag_edge', .004))
for y in (-.11, .10):
    part(he, block('HE_strap', (0, y, .016), (.228, .020, .090), 'rubber', 'rubber', .002))
part(he, tube('HE_detonator', (0, -.175, .014), (0, -.205, .014), .012, 'fuze', 'fuze', 12))

# Mortar drop: a servo release under the frame holding one 60 mm mortar round, nose forward. The round is the
# shared 60 mm shape (ArtSource/Mortar60mm/profile.py) at this Archer-size frame's scale (rotor diameter
# 0.41 = 10 in, 1.6 model units per metre).
DROP_SCALE = 1.6
drop = module_collection('Module_MortarDrop')
part(drop, block('Drop_release_servo', (0, -.03, .062), (.050, .070, .016), 'polymer_top', 'polymer_edge', .002))


def drop_material(kind, normal):
    if kind == 'fuze':
        return M['fuze']
    if kind == 'band':
        return M['round_band']
    if kind in ('boom', 'fin'):
        return M['round_edge']
    return M['round_top' if normal.z > .5 else 'round_edge']


drop_round = mortar60.revolve(bpy, 'Drop_round_60mm', DROP_SCALE, drop_material, 24)
drop_round.location = (0, -.30, .040)  # nose (y = 0 of the shape) ahead of the frame, tail behind
part(drop, drop_round)

# Target acquisition: a stabilized camera / laser rangefinder ball hung low under the exact centre of the frame.
acq = module_collection('Module_TargetAcquisition')
part(acq, block('Acq_mount', (0, 0, .052), (.040, .040, .046), 'polymer_top', 'polymer_edge', .002))
bpy.ops.mesh.primitive_uv_sphere_add(segments=24, ring_count=12, radius=.050, location=(0, 0, .018))
ball = bpy.context.object
ball.name = 'Acq_gimbal_ball'
ball.data.materials.append(M['gimbal_top'])
ball.data.materials.append(M['gimbal_edge'])
for face in ball.data.polygons:
    face.material_index = 0 if face.normal.z > .35 else 1
part(acq, ball)
part(acq, tube('Acq_camera_lens', (-.018, -.044, .012), (-.018, -.058, .012), .016, 'lens', 'lens_inner', 16))
part(acq, tube('Acq_laser_lens', (.020, -.042, .012), (.020, -.056, .012), .010, 'lens_inner', 'lens_glint', 12))

# Fiber-optic spool: a canister about the size of the battery pack on top of it, the fiber leaving through a
# rear guide tube.
spool = module_collection('Accessory_FiberSpool')
part(spool, tube('Spool_canister', (0, -.105, .300), (0, .155, .300), .075, 'spool_edge', 'spool_top'))
part(spool, tube('Spool_front_cap', (0, -.115, .300), (0, -.105, .300), .078, 'spool_cap', 'spool_cap'))
part(spool, tube('Spool_rear_cap', (0, .155, .300), (0, .165, .300), .078, 'spool_cap', 'spool_cap'))
part(spool, tube('Spool_fiber_guide', (0, .165, .285), (0, .215, .285), .009, 'spool_cap', 'spool_cap', 12))
part(spool, block('Spool_saddle', (0, .025, .229), (.090, .220, .014), 'rubber', 'rubber', .002))

# Short rear video antenna and receiver.
block('Video_transmitter', (0, .175, .109), (.083, .070, .035), 'deck_top', 'deck_edge')
tube('Antenna_stem', (0, .190, .124), (0, .250, .258), .009, 'rubber', segments=12)
tube('Antenna_cap', (0, .250, .247), (0, .250, .276), .026, 'polymer_edge', 'polymer_top', 16)
scene.frame_set(1)
bpy.context.view_layer.update()

# Validate evaluated solid meshes, static bounds and the full rotor swept footprint.
geometry = [o for o in scene.objects if o.type == 'MESH']
points = [o.matrix_world @ v.co for o in geometry for v in o.data.vertices]
lo = [min(v[i] for v in points) for i in range(3)]
hi = [max(v[i] for v in points) for i in range(3)]
bad = []
for obj in geometry:
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    # Blender's converted capped curves duplicate the cap/ring seam vertices.
    if obj.name == 'Battery_power_lead':
        bmesh.ops.remove_doubles(bm, verts=list(bm.verts), dist=1e-7)
        bm.to_mesh(obj.data)
    if any(not e.is_manifold for e in bm.edges) or any(f.calc_area() < 1e-12 for f in bm.faces):
        bad.append(obj.name)
    bm.free()
assert not bad, bad
assert lo[0] >= -.5 and lo[1] >= -.5 and hi[0] <= .5 and hi[1] <= .5
# The drone itself stands on z = 0; payload modules may hang a little below the landing pads.
module_names = {name for names in module_parts.values() for name in names}
base_low = min((o.matrix_world @ v.co).z for o in geometry if o.name not in module_names for v in o.data.vertices)
assert abs(base_low) < 1e-6, base_low
assert lo[2] >= -.05, lo[2]
for frame in range(1, 26):
    scene.frame_set(frame)
    bpy.context.view_layer.update()
    for rotor in rotors:
        for obj in rotor.children:
            for vertex in obj.data.vertices:
                p = obj.matrix_world @ vertex.co
                assert abs(p.x) <= .50001 and abs(p.y) <= .50001
scene.frame_set(1)

views = {
    'south': (-90, 64), 'east': (0, 64), 'north': (90, 64), 'west': (180, 64),
    'top': (-90, 90), 'iso_front': (-55, 32), 'iso_rear': (125, 32),
}
cameras = {name: camera('Camera_' + name, az, el, 1.28, (0, 0, .11))
           for name, (az, el) in views.items()}
scene.camera = cameras['iso_front']
bpy.ops.object.select_all(action='DESELECT')
root.select_set(True)
bpy.context.view_layer.objects.active = root
save(OUT / 'civilian_fpv.blend')
# Blender 5.1 recognizes a color-to-surface link as KHR_materials_unlit.
# The editable model and raster renders retain their explicit Emission nodes.
export_nodes = []
for mat in (M[key] for key in PALETTE):
    nodes, links = mat.node_tree.nodes, mat.node_tree.links
    emission = next(n for n in nodes if n.type == 'EMISSION')
    output = next(n for n in nodes if n.type == 'OUTPUT_MATERIAL')
    rgb = nodes.new('ShaderNodeRGB')
    rgb.outputs[0].default_value = emission.inputs[0].default_value
    links.new(rgb.outputs[0], output.inputs[0])
    export_nodes.append((mat, rgb, emission, output))
bpy.ops.export_scene.gltf(filepath=str(OUT / 'civilian_fpv.glb'), export_format='GLB',
                          export_cameras=False, export_lights=False, export_animations=True)
for mat, rgb, emission, output in export_nodes:
    mat.node_tree.nodes.remove(rgb)
    mat.node_tree.links.new(emission.outputs[0], output.inputs[0])
for name, cam in cameras.items():
    render(OUT / 'master' / (name + '.png'), cam, 1024)
report = {
    'footprint_cells': [1, 1], 'swept_bounds_xy': [-.5, -.5, .5, .5],
    'mesh_bounds': {'min': lo, 'max': hi}, 'forward': '-Y', 'up': '+Z',
    'mesh_objects': len(geometry), 'faces': sum(len(o.data.polygons) for o in geometry),
    'closed_nondegenerate_meshes': not bad, 'rotor_frames_checked': 25,
    'rotors': [{'name': r.name, 'pivot': list(r.location), 'radius': .205,
                'spin_direction': r['spin_direction']} for r in rotors],
    'palette_srgb': PALETTE, 'fixed_emission': True, 'lights': 0,
    'modules': module_parts,
    'flight_rotor_discs': {'collection': 'Flight_rotor_discs', 'hidden_in_review_renders': True,
                           'radius': .205, 'srgb_alpha': DISC_PALETTE},
    'camera': {'orthographic_scale': 1.28, 'target': [0, 0, .11], 'views': views},
    'suggested_draw_size': [1.28, 1.28],
    'review': {'game_integration': 'not requested; no Def or runtime changes',
               'blueprint': 'not provided; original generic civilian design',
               'rimthunder_same_aircraft': 'not available; no matching reference claimed'},
}
(OUT / 'report.json').write_text(json.dumps(report, indent=2) + '\n', encoding='utf-8')
print('CIVILIAN_FPV_VALIDATED', json.dumps({'meshes': len(geometry), 'bounds': [lo, hi]}))
