"""Build the 2x2 operations (questline) desk scene. Publish afterwards with
IndustrialMachines/normalize_density.py -- HD_QuestlineDesk.

blender -b --python-exit-code 1 --python ArtSource/QuestlineDesk/build_questline_desk.py
"""
import bpy, os, sys, math
OUT = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(OUT, '..', 'IndustrialMachines'))
import sprite_common as s

s.start()
scene = s.scene
scene['design_period'] = 'frontier operations office'
scene['outline_pixels'] = 12
scene['presentation_rule'] = 'one_model_unit_per_game_tile'

def shades(name, top, front, side):
    """Fixed furniture colors: top / front (+-Y) / side (+-X), no construction tint."""
    return [s.mat(name + '_top', top, False), s.mat(name + '_front', front, False), s.mat(name + '_side', side, False)]

# Follow the exact furniture palette from ProductionPlanningDesk / CollinsRadioDesk:
# vanilla WoodLog (133,97,67) on top, darker 217/255 edge ratio on frame/legs, ~8 RGB shading steps.
wood = shades('Desk_wood', (133, 97, 67), (125, 91, 63), (117, 86, 59))
frame = shades('Desk_frame', (113, 83, 57), (105, 77, 53), (99, 72, 50))
drawer = shades('Drawer_front', (121, 88, 61), (121, 88, 61), (110, 80, 55))
brass = shades('Brass', (202, 161, 83), (184, 143, 69), (175, 135, 62))
brass_dark = shades('Brass_dark', (132, 102, 48), (118, 92, 44), (108, 84, 40))
parchment = shades('Map_parchment', (224, 210, 174), (212, 198, 164), (202, 188, 156))
map_grid = shades('Map_grid', (184, 170, 138), (174, 160, 130), (166, 152, 124))
map_contour = shades('Map_contour', (146, 136, 98), (138, 128, 92), (130, 120, 86))
river_blue = shades('River_blue', (84, 130, 164), (76, 118, 150), (70, 108, 138))
route_red = shades('Route_red', (182, 56, 46), (168, 50, 42), (156, 46, 38))
route_blue = shades('Route_blue', (56, 108, 168), (50, 98, 154), (46, 90, 142))
pin_gold = shades('Pin_gold', (218, 172, 58), (202, 158, 52), (188, 148, 48))
memo_cream = shades('Memo_cream', (236, 230, 208), (224, 218, 196), (214, 208, 186))
memo_yellow = shades('Memo_yellow', (232, 208, 116), (218, 195, 108), (206, 184, 102))
ruler_wood = shades('Ruler_wood', (206, 174, 114), (192, 162, 106), (182, 152, 98))
ink = shades('Dark_ink', (54, 46, 38), (48, 40, 34), (42, 36, 30))
pencil_yellow = shades('Pencil_yellow', (218, 174, 62), (204, 162, 56), (192, 152, 52))
eraser_pink = shades('Eraser_pink', (198, 118, 114), (184, 108, 104), (174, 102, 98))
ferrule = shades('Ferrule_metal', (180, 180, 177), (166, 166, 163), (152, 152, 149))
map_roll = shades('Map_roll', (214, 200, 166), (202, 188, 156), (190, 178, 146))
compass_dial = shades('Compass_dial', (234, 228, 210), (222, 216, 198), (212, 206, 190))

parts = {}
def add(group, obj):
    parts.setdefault(group, []).append(obj)
    return obj

# 2 x 2 tile operations desk. Front (working side) faces -Y.
# Anchor mesh 01_Desktop sits at z = 0.77 (top face z = 0.80).
add('01_Desktop', s.cube('Desktop', (0, 0, .77), (1.86, 1.86, .06), wood))

# Sturdy apron frame under desktop
add('02_Apron', s.cube('Apron_front', (0, -.80, .68), (1.68, .05, .12), frame))
add('02_Apron', s.cube('Apron_back', (0, .80, .68), (1.68, .05, .12), frame))
add('02_Apron', s.cube('Apron_left', (-.80, 0, .68), (.05, 1.62, .12), frame))
add('02_Apron', s.cube('Apron_right', (.80, 0, .68), (.05, 1.62, .12), frame))

# Four corner legs
for lx, ly in [(-.82, -.82), (.82, -.82), (-.82, .82), (.82, .82)]:
    add('03_Legs', s.cube('Leg', (lx, ly, .37), (.10, .10, .74), frame))

# Lower perimeter stretchers
add('03_Legs', s.cube('Stretcher_back', (0, .80, .16), (1.58, .06, .06), frame))
add('03_Legs', s.cube('Stretcher_left', (-.80, 0, .16), (.06, 1.58, .06), frame))
add('03_Legs', s.cube('Stretcher_right', (.80, 0, .16), (.06, 1.58, .06), frame))

# Two-drawer cabinet on the front-left side
add('04_Cabinet', s.cube('Drawer_pedestal', (-.52, -.42, .37), (.54, .76, .72), frame))
for i in range(2):
    dz = .24 + i * .26
    add('04_Cabinet', s.cube('Drawer_%d' % i, (-.52, -.805, dz), (.46, .03, .21), drawer))
    add('05_Brass', s.cube('Drawer_pull_%d' % i, (-.52, -.832, dz), (.16, .025, .035), brass))

# Open map-roll shelf at rear-right
add('04_Cabinet', s.cube('Map_shelf', (.46, .48, .28), (.76, .66, .04), frame))
for ry, rz in [(.32, .345), (.48, .345), (.64, .345), (.40, .43)]:
    add('06_Map_rolls', s.rod('Map_roll', (.14, ry, rz), (.78, ry, rz), .045, map_roll))

# Corner brass brackets on the tabletop rim
for bx, by in [(-.89, -.89), (.89, -.89), (-.89, .89), (.89, .89)]:
    add('05_Brass', s.cube('Corner_bracket', (bx, by, .802), (.08, .08, .008), brass_dark))

# 1. Large unfolded tactical parchment map centered on the tabletop
map_z = .805
add('07_Map', s.cube('Map_sheet', (.04, .06, map_z), (1.16, .98, .010), parchment))

# Subtle fold/grid lines on the map
for gx in (-.32, -.08, .16, .40):
    add('08_Map_lines', s.cube('Grid_v', (gx, .06, .811), (.012, .92, .003), map_grid))
for gy in (-.26, -.04, .18, .40):
    add('08_Map_lines', s.cube('Grid_h', (.04, gy, .811), (1.10, .012, .003), map_grid))

# Terrain contour rings
def add_ring(group, cx, cy, z, radius, width, segments, mat):
    for i in range(segments):
        a0 = 2.0 * math.pi * i / segments
        a1 = 2.0 * math.pi * (i + 1) / segments
        p0 = (cx + math.cos(a0) * radius, cy + math.sin(a0) * radius, z)
        p1 = (cx + math.cos(a1) * radius, cy + math.sin(a1) * radius, z)
        add(group, s.rod('Ring', p0, p1, width, mat))

add_ring('08_Map_lines', -.24, .22, .812, .18, .008, 14, map_contour)
add_ring('08_Map_lines', -.24, .22, .812, .11, .007, 12, map_contour)
add_ring('08_Map_lines', .30, -.14, .812, .15, .008, 14, map_contour)

# River segments (blue)
river_pts = [(-.48, -.28, .813), (-.22, -.18, .813), (.02, -.04, .813), (.20, .18, .813), (.44, .30, .813), (.56, .38, .813)]
for i in range(len(river_pts) - 1):
    add('09_Map_routes', s.rod('River', river_pts[i], river_pts[i + 1], .018, river_blue))

# Operational route lines (red & blue)
route_red_pts = [(-.34, .26, .814), (.04, .06, .814), (.38, -.08, .814)]
for i in range(len(route_red_pts) - 1):
    add('09_Map_routes', s.rod('Route_red', route_red_pts[i], route_red_pts[i + 1], .011, route_red))
add('09_Map_routes', s.rod('Route_blue', (.04, .06, .814), (.14, -.28, .814), .010, route_blue))

# Raised colored pushpins at key map nodes
for px, py, pmat in [(-.34, .26, route_red), (.04, .06, pin_gold), (.38, -.08, route_red), (.14, -.28, route_blue)]:
    add('10_Pins', s.cyl('Pin_base', (px, py, .822), .030, .016, ink, vertices=12))
    add('10_Pins', s.cyl('Pin_head', (px, py, .834), .024, .022, pmat, vertices=12))

# 2. Pinned memo notes (cream & yellow) on upper-left (-X, +Y)
memo_a = s.cube('Memo_cream_sheet', (-.62, .52, .810), (.34, .38, .012), memo_cream)
memo_a.rotation_euler[2] = math.radians(8)
add('11_Memos', memo_a)
for i in range(4):
    bar = s.cube('Memo_cream_line', (-.62, .60 - i * .065, .818), (.22, .016, .003), ink)
    bar.rotation_euler[2] = math.radians(8)
    add('12_Memo_ink', bar)
add('10_Pins', s.cyl('Memo_pin_a', (-.63, .67, .824), .022, .018, route_red, vertices=12))

memo_b = s.cube('Memo_yellow_sheet', (-.66, .08, .810), (.30, .30, .012), memo_yellow)
memo_b.rotation_euler[2] = math.radians(-10)
add('11_Memos', memo_b)
for i in range(3):
    bar = s.cube('Memo_yellow_line', (-.66, .14 - i * .065, .818), (.18, .016, .003), ink)
    bar.rotation_euler[2] = math.radians(-10)
    add('12_Memo_ink', bar)
add('10_Pins', s.cyl('Memo_pin_b', (-.65, .19, .824), .020, .018, route_red, vertices=12))

# 3. Brass compass paperweight at lower-left (-X, -Y)
add('05_Brass', s.cyl('Compass_case', (-.62, -.42, .822), .095, .036, brass_dark, vertices=20))
add('13_Compass', s.cyl('Compass_face', (-.62, -.42, .842), .074, .006, compass_dial, vertices=20))
add('10_Pins', s.rod('Compass_north', (-.62, -.42, .847), (-.62, -.36, .847), .010, route_red))
add('12_Memo_ink', s.rod('Compass_south', (-.62, -.42, .847), (-.62, -.48, .847), .010, ink))

# 4. Wooden straightedge ruler along the front (-Y) edge with dark tick marks
ruler = s.cube('Ruler_bar', (.06, -.64, .813), (1.16, .15, .018), ruler_wood)
ruler.rotation_euler[2] = math.radians(2)
add('14_Ruler', ruler)
for i in range(13):
    rx = -.48 + i * .09
    tick_len = .065 if i % 4 == 0 else .038
    tick = s.cube('Ruler_tick_%d' % i, (rx, -.595 + (rx - .06) * math.tan(math.radians(2)), .823), (.012, tick_len, .004), ink)
    tick.rotation_euler[2] = math.radians(2)
    add('12_Memo_ink', tick)

# 5. Semicircular brass protractor on upper-right (+X, +Y)
pcx, pcy, pz = .52, .56, .814
pr = .22
p_rot = math.radians(-22)
def rot_xy(dx, dy):
    return (pcx + dx * math.cos(p_rot) - dy * math.sin(p_rot), pcy + dx * math.sin(p_rot) + dy * math.cos(p_rot))

# Outer semicircle arc & inner arc
segs = 14
for i in range(segs):
    a0 = math.pi * i / segs
    a1 = math.pi * (i + 1) / segs
    p0 = (*rot_xy(math.cos(a0) * pr, math.sin(a0) * pr), pz)
    p1 = (*rot_xy(math.cos(a1) * pr, math.sin(a1) * pr), pz)
    add('05_Brass', s.rod('Protractor_outer', p0, p1, .022, brass))
    q0 = (*rot_xy(math.cos(a0) * .11, math.sin(a0) * .11), pz)
    q1 = (*rot_xy(math.cos(a1) * .11, math.sin(a1) * .11), pz)
    add('05_Brass', s.rod('Protractor_inner', q0, q1, .012, brass_dark))

# Flat base bar + radial tick marks
add('05_Brass', s.rod('Protractor_base', (*rot_xy(-pr, 0), pz), (*rot_xy(pr, 0), pz), .022, brass))
for deg in range(0, 181, 30):
    rad = math.radians(deg)
    t_in = .16 if deg % 90 == 0 else .18
    t0 = (*rot_xy(math.cos(rad) * t_in, math.sin(rad) * t_in), pz + .014)
    t1 = (*rot_xy(math.cos(rad) * pr, math.sin(rad) * pr), pz + .014)
    add('12_Memo_ink', s.rod('Protractor_tick', t0, t1, .006, ink))

# 6. Yellow drafting pencil beside the map/protractor on the right (+X, -Y)
pen_p0 = (.56, -.36, .818)
pen_p1 = (.74, -.10, .818)
add('15_Pencil', s.rod('Pencil_body', pen_p0, pen_p1, .018, pencil_yellow))
add('15_Pencil', s.rod('Pencil_ferrule', (.535, -.396, .818), pen_p0, .019, ferrule))
add('15_Pencil', s.rod('Pencil_eraser', (.510, -.432, .818), (.535, -.396, .818), .019, eraser_pink))
add('12_Memo_ink', s.rod('Pencil_tip', pen_p1, (.768, -.060, .818), .011, ink))

# Join each logical part; 01_Desktop is the center anchor mesh.
for name, objects in parts.items():
    bpy.ops.object.select_all(action='DESELECT')
    for o in objects:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    if len(objects) > 1:
        bpy.ops.object.join()
    bpy.context.object.name = name

bpy.context.preferences.filepaths.save_version = 0
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(OUT, 'questline_desk.blend'))
print('QUESTLINE_DESK_SCENE_SAVED', len(parts))
