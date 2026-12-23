"""Hotchkiss Mle 1914, 11 mm balloon gun (11x59R), on the Mle 1916 tripod.  Run inside Blender.

    blender -b --factory-startup --python-exit-code 3 -P build.py

All geometry is authored here from measurements; no third-party mesh is copied.
Gun side outlines are written in the 2.5x photo coordinates used while measuring
(see README.md), tripod outlines in the pixels of the Mle 1916 photo.
Model axes: +Y muzzle, +Z up, +X the gun's right side; metres; origin = traverse axis at bore-trunnion height.
"""
import bpy, bmesh, json, math, sys
from pathlib import Path
from mathutils import Vector, Matrix

ROOT = Path(__file__).resolve().parent
OUT = ROOT / "output"
DIM = json.loads((ROOT / "dimensions.json").read_text(encoding="utf-8"))
S = DIM["gun_mm_per_photo_px"] / 1000            # metres per photo pixel
TS = DIM["tripod_mm_per_photo_px"] / 1000
TRUNNION = (666.0, 101.2)                         # photo pixel of the trunnion axis
PIVOT_BACK = DIM["traverse_axis_behind_trunnion_mm"] / 1000
SLOPE, SLOPE_X0 = DIM["barrel_photo_slope"], 700  # the barrel droops in the photo; straightened here

PALETTE = json.loads((ROOT / "paint.json").read_text(encoding="utf-8"))["palette"]
scene = None
MATS = {}


# ---------- coordinates ----------
def L(zx, zy):
    """Left (receiver) enlargement -> model (y, z)."""
    return ((zx / 2.5 - TRUNNION[0]) * S + PIVOT_BACK, (TRUNNION[1] - zy / 2.5) * S)


def Rpx(zx):
    """Right (barrel) enlargement x -> model y."""
    return (740 + zx / 2.5 - TRUNNION[0]) * S + PIVOT_BACK


def Rz(zx, zy):
    px = 740 + zx / 2.5
    return (TRUNNION[1] - ((zy - 740) / 2.5 - (px - SLOPE_X0) * SLOPE)) * S


def T(tx, ty):
    """Tripod photo pixel -> model (y, z); its trunnion is at (290, 25), muzzle to the left."""
    return ((290 - tx) * TS + PIVOT_BACK, (25 - ty) * TS)


R = lambda zoom: zoom / 2.5 * S                   # a radius measured in the enlargement
BORE_Z = L(1800, 211)[1]
GAS_Z = Rz(160, 1085)


# ---------- mesh helpers ----------
def material(name):
    if name not in MATS:
        rgb = [c / 255 for c in PALETTE[name]]
        lin = [c / 12.92 if c <= .04045 else ((c + .055) / 1.055) ** 2.4 for c in rgb]
        m = bpy.data.materials.new(name)
        m.use_nodes = True
        m.node_tree.nodes.clear()
        e = m.node_tree.nodes.new("ShaderNodeEmission")
        e.inputs[0].default_value = (*lin, 1)
        o = m.node_tree.nodes.new("ShaderNodeOutputMaterial")
        m.node_tree.links.new(e.outputs[0], o.inputs[0])
        m.diffuse_color = (*lin, 1)
        MATS[name] = m
    return MATS[name]


def finish(name, bm, mat, layer, group, link=True):
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    me.materials.append(material(mat))
    ob = bpy.data.objects.new(name, me)
    ob["layer"], ob["group"], ob["paint"] = layer, group, mat
    scene.collection.objects.link(ob)
    return ob


def plate(name, yz, x0, x1, mat, layer="gun", group="receiver", bevel=0.0):
    """Side outline extruded across X."""
    bm = bmesh.new()
    a = [bm.verts.new((x0, y, z)) for y, z in yz]
    b = [bm.verts.new((x1, y, z)) for y, z in yz]
    bm.faces.new(a)
    bm.faces.new(b)
    n = len(a)
    for i in range(n):
        bm.faces.new((a[i], a[(i + 1) % n], b[(i + 1) % n], b[i]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    if bevel:
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=2, affect="EDGES", clamp_overlap=True)
    return finish(name, bm, mat, layer, group)


def plan(name, xy, z0, z1, mat, layer="gun", group="receiver", bevel=0.0):
    """Top outline extruded up Z."""
    ob = plate(name, xy, z0, z1, mat, layer, group, bevel)
    for v in ob.data.vertices:
        z, x, y = v.co
        v.co = (x, y, z)
    bm = bmesh.new(); bm.from_mesh(ob.data); bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(ob.data); bm.free()
    return ob


def box(name, x0, x1, y0, y1, z0, z1, mat, layer="gun", group="receiver", bevel=0.0):
    return plate(name, [(y0, z0), (y1, z0), (y1, z1), (y0, z1)], x0, x1, mat, layer, group, bevel)


def rings(name, circles, mat, layer, group, close=False):
    bm = bmesh.new()
    rows = [[bm.verts.new(p) for p in c] for c in circles]
    n = len(rows[0])
    pairs = list(zip(rows, rows[1:])) + ([(rows[-1], rows[0])] if close else [])
    for a, b in pairs:
        for i in range(n):
            bm.faces.new((a[i], a[(i + 1) % n], b[(i + 1) % n], b[i]))
    if not close:
        bm.faces.new(rows[0]); bm.faces.new(rows[-1])
    return finish(name, bm, mat, layer, group)


def lathe(name, profile, z, mat, layer="gun", group="barrel", x=0.0, seg=40):
    """profile: [(y, radius)] turned about an axis parallel to the bore."""
    return rings(name, [[(x + r * math.cos(2 * math.pi * i / seg), y, z + r * math.sin(2 * math.pi * i / seg))
                         for i in range(seg)] for y, r in profile], mat, layer, group)


def rod(name, p, q, r, mat, layer="gun", group="receiver", r2=None, seg=28):
    p, q = Vector(p), Vector(q)
    d = (q - p).normalized()
    u = d.orthogonal().normalized()
    w = d.cross(u)
    c = lambda o, k: [o + k * (math.cos(2 * math.pi * i / seg) * u + math.sin(2 * math.pi * i / seg) * w) for i in range(seg)]
    return rings(name, [c(p, r), c(q, r if r2 is None else r2)], mat, layer, group)


def ball(name, c, r, mat, layer="gun", group="receiver"):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=24, v_segments=14, radius=r, matrix=Matrix.Translation(c))
    return finish(name, bm, mat, layer, group)


def smooth(points, radii, closed, steps=8):
    """Catmull-Rom through the measured centre line."""
    n, out = len(points), []
    get = lambda a, i: a[i % n] if closed else a[max(0, min(n - 1, i))]
    for i in range(n if closed else n - 1):
        for s in range(steps):
            t = s / steps
            w = (-.5*t**3 + t*t - .5*t, 1.5*t**3 - 2.5*t*t + 1, -1.5*t**3 + 2*t*t + .5*t, .5*t**3 - .5*t*t)
            out.append((sum((w[k] * Vector(get(points, i - 1 + k)) for k in range(4)), Vector()),
                        sum(w[k] * get(radii, i - 1 + k) for k in range(4))))
    if not closed:
        out.append((Vector(points[-1]), radii[-1]))
    return out


def sweep(name, yz, radii, mat, layer="gun", group="furniture", closed=False, flat=1.0, seg=18):
    """Round bar in the side plane; flat scales its width across X."""
    if not isinstance(radii, (list, tuple)):
        radii = [radii] * len(yz)
    path = smooth([Vector((0, y, z)) for y, z in yz], list(radii), closed)
    rows, X, n = [], Vector((1, 0, 0)), len(path)
    for i, (p, r) in enumerate(path):
        a = path[(i - 1) % n if closed else max(0, i - 1)][0]
        b = path[(i + 1) % n if closed else min(n - 1, i + 1)][0]
        side = (b - a).normalized().cross(X)
        rows.append([p + r * (flat * math.cos(2 * math.pi * k / seg) * X + math.sin(2 * math.pi * k / seg) * side) for k in range(seg)])
    return rings(name, rows, mat, layer, group, close=closed)


def cut(target, cutters):
    """Exact boolean pockets; cut walls and floors keep the cutter's own colour."""
    bm = bmesh.new()
    bpy.context.view_layer.update()
    for c in cutters:
        bm.from_mesh(c.data)
    joined = finish(target.name + " cutter", bm, cutters[0]["paint"], "none", "none")
    for c in cutters:
        bpy.data.objects.remove(c, do_unlink=True)
    m = target.modifiers.new("cut", "BOOLEAN")
    m.object, m.operation, m.solver = joined, "DIFFERENCE", "EXACT"
    m.material_mode = "TRANSFER"
    m.use_self = True
    dg = bpy.context.evaluated_depsgraph_get()
    me = bpy.data.meshes.new_from_object(target.evaluated_get(dg), depsgraph=dg)
    target.modifiers.clear()
    target.data = me
    bpy.data.objects.remove(joined, do_unlink=True)
    return target


def hole_x(points, r, half, depth=.005, mat="recess"):
    """Blind holes in both side faces, at (y, z) points."""
    return [rod("h", (s * (half - depth), y, z), (s * (half + .02), y, z), r, mat, "none", "none", seg=14)
            for y, z in points for s in (-1, 1)]


# ---------- gun ----------
def gun():
    w = DIM["receiver_half_width_mm"] / 1000
    # Receiver: long steel box, raised front section carrying the ejection window.
    receiver = plate("receiver", [L(*p) for p in [
        (302, 452), (302, 385), (322, 290), (362, 232), (800, 232), (925, 206), (930, 150), (1720, 142),
        (1755, 152), (1755, 390), (1660, 398), (1645, 462)]], -w, w, "receiver", bevel=.0015)
    slot = [box("s", s * w - .003, s * w + .003, L(380, 0)[0], L(780, 0)[0], L(0, 291)[1], L(0, 263)[1], "recess", "none", "none") for s in (-1, 1)]
    y0, y1 = L(1200, 0)[0], L(1535, 0)[0]
    window = box("w", .004, w + .03, y0, y1, L(0, 228)[1], L(0, 176)[1], "recess", "none", "none")
    cut(receiver, slot + [window])
    rod("breech block", (.006, L(1195, 0)[0], L(0, 206)[1]), (.006, L(1335, 0)[0], L(0, 206)[1]), R(19), "bright", group="action")
    # Raised steel top strap and the brass-lined cover edge around the window.
    plate("top strap", [L(*p) for p in [(935, 152), (935, 144), (1050, 150), (1120, 140), (1540, 142), (1540, 152)]], -w * .72, w * .72, "receiver_top", group="receiver")
    plate("window brass shoe", [L(*p) for p in [(1082, 214), (1128, 206), (1128, 244), (1205, 244), (1222, 250), (1222, 264), (1200, 260), (1090, 248)]], w - .002, w + .004, "brass_side", group="furniture")
    rod("cover knob stem", (w - .004, *L(1165, 195)), (w + .010, *L(1165, 195)), R(13), "dark")
    ball("cover knob", (w + .014, *L(1165, 195)), R(30), "dark")
    # Lower side plate, takedown pin, lock lever.
    for s in (-1, 1):
        plate("sear plate", [L(*p) for p in [(490, 447), (578, 335), (680, 338), (680, 447)]], s * w, s * (w + .0025), "receiver_plate")
        rod("takedown pin", (s * w, *L(855, 275)), (s * (w + .004), *L(855, 275)), R(27), "receiver_plate")
        rod("lever pin", (s * w, *L(1618, 345)), (s * (w + .006), *L(1618, 345)), R(17), "receiver_plate")
        plate("barrel lock lever", [L(*p) for p in [(1610, 330), (1722, 268), (1748, 275), (1740, 312), (1640, 352)]], s * w, s * (w + .003), "receiver_plate")
    for p in [(588, 358), (664, 355)]:
        rod("sear pin", (w, *L(*p)), (w + .0035, *L(*p)), R(9), "brass_side")
    # Trunnions, bored through.
    th = DIM["trunnion_half_span_mm"] / 1000
    ty, tz = L(1665, 253)
    for s in (-1, 1):
        rod("trunnion collar", (s * (w - .002), ty, tz), (s * (w + .010), ty, tz), R(60), "receiver_plate")
        trunnion = rod("trunnion", (s * w, ty, tz), (s * th, ty, tz), R(44), "trunnion")
        cut(trunnion, [rod("b", (s * (th - .02), ty, tz), (s * (th + .01), ty, tz), R(22), "recess", "none", "none")])
    # Perforated brass backstrap: the identifying feature of the lightened 11 mm gun.
    cw = DIM["cover_half_width_mm"] / 1000
    cover = plate("brass cover", [L(*p) for p in [
        (196, 288), (215, 262), (346, 143), (935, 147), (935, 206), (800, 236), (355, 236), (325, 300), (318, 345), (225, 345)]], -cw, cw, "brass", group="furniture")
    bm = bmesh.new(); bm.from_mesh(cover.data)
    top = [e for e in bm.edges if all(v.co.z > L(0, 150)[1] for v in e.verts) and abs(e.verts[0].co.x - e.verts[1].co.x) < 1e-6]
    bmesh.ops.bevel(bm, geom=top, offset=R(26), segments=1, affect="EDGES")
    bm.to_mesh(cover.data); bm.free()
    r = R(8.5)
    side = [L(346 + i * 38.4, 192) for i in range(13)] + [L(*p) for p in [(290, 222), (320, 222), (260, 252), (296, 252)]]
    upper = [L(346 + i * 34.3, 160) for i in range(17)]
    cutters = hole_x(side, r, cw)
    for y, z in upper:                              # the upper row sits on the bevelled shoulder
        for s in (-1, 1):
            c = Vector((s * (cw - R(11)), y, z)); n = Vector((s, 0, 1)).normalized()
            cutters.append(rod("h", c - n * .006, c + n * .02, r, "recess", "none", "none", seg=14))
    cut(cover, cutters)
    lower = plate("brass heel", [L(*p) for p in [(203, 384), (322, 384), (322, 452), (240, 432)]], -cw * .8, cw * .8, "brass_side", group="furniture", bevel=.002)
    cut(lower, hole_x([L(256, 402), L(280, 424)], r, cw * .8))
    plate("grip frame", [L(*p) for p in [(304, 450), (770, 450), (764, 474), (312, 466)]], -w * .95, w * .95, "brass_side", group="furniture", bevel=.001)
    # Rear trunnion cheeks and the loop handle.
    for s in (-1, 1):
        plate("rear cheek", [L(*p) for p in [(188, 300), (225, 278), (355, 262), (238, 384), (196, 372), (178, 330)]], s * cw * .9, s * (cw + .004), "receiver_plate", bevel=.001)
        rod("rear pin", (s * cw, *L(228, 328)), (s * (cw + .009), *L(228, 328)), R(24), "trunnion")
    sweep("loop handle", [L(*p) for p in [(212, 212), (150, 168), (92, 182), (60, 250), (62, 340), (92, 425), (150, 470), (212, 428), (222, 330)]], R(23), "brass_top", closed=True)
    # Grip, trigger guard, trigger.
    path = [(552, 470), (548, 515), (526, 575), (508, 635), (505, 682), (505, 700), (505, 709)]
    grip = sweep("pistol grip", [L(*p) for p in path], [R(44), R(34), R(36), R(41), R(37), R(26), R(8)], "brass_side", flat=.85, seg=24)
    cut(grip, hole_x([L(*p) for p in [(535, 488), (560, 488), (590, 488), (545, 508), (572, 508), (533, 534), (558, 536), (520, 560), (548, 562), (510, 586), (536, 588),
                                    (502, 612), (528, 608), (492, 636), (515, 628), (488, 662), (515, 654), (494, 687), (515, 687)]], R(7), R(29), depth=.006))
    sweep("trigger guard", [L(*p) for p in [(598, 478), (582, 530), (612, 570), (668, 575), (722, 548), (738, 480)]], R(8), "brass_side", flat=1.8)
    sweep("trigger", [L(*p) for p in [(642, 470), (640, 515), (660, 546)]], R(8), "receiver_plate", group="action")
    # Elevation lug.
    plate("elevation lug", [L(*p) for p in [(785, 460), (936, 460), (932, 500), (905, 545), (855, 545), (846, 488), (785, 486)]], -w * .62, w * .62, "receiver", bevel=.001)
    rod("elevation pin", (-w, *L(875, 525)), (w, *L(875, 525)), R(33), "trunnion")
    # Rear sight on the trunnion block.
    sight = plate("rear sight base", [L(*p) for p in [(1430, 142), (1430, 105), (1510, 98), (1560, 73), (1610, 64), (1660, 75), (1720, 100), (1720, 144)]], -.013, .013, "sight", group="sights")
    cut(sight, hole_x([L(x, 113) for x in (1527, 1562, 1597, 1632, 1667)] + [L(1577, 92), L(1615, 90)], R(8), .013))
    box("rear sight slide", -.019, .019, L(1420, 0)[0], L(1458, 0)[0], L(0, 118)[1], L(0, 80)[1], "dark", group="sights", bevel=.001)
    plate("rear sight notch", [L(*p) for p in [(1375, 78), (1386, 70), (1410, 98), (1424, 98), (1424, 110), (1398, 108)]], -.009, .009, "dark", group="sights")
    # Cocking handle on the left; position from the Mle 1914 plan, 1.11 larger.
    hy = DIM["cocking_handle_behind_trunnion_mm"] / 1000
    box("cocking slide", -w - .004, -w + .001, PIVOT_BACK - hy - .02, PIVOT_BACK - .02, L(0, 440)[1], L(0, 418)[1], "receiver_plate", group="action")
    box("cocking arm", -w - .009, -w + .001, PIVOT_BACK - hy - .013, PIVOT_BACK - hy + .013, L(0, 430)[1], L(0, 285)[1], "receiver_plate", group="action", bevel=.001)
    rod("cocking handle", (-w - .004, PIVOT_BACK - hy, L(0, 300)[1]), (-w - .044, PIVOT_BACK - hy, L(0, 300)[1]), .0085, "bright", group="action", r2=.011)
    barrel()
    return feed(w)


def barrel():
    y = lambda zx: L(zx, 0)[0]
    collar = [(y(1720), R(57)), (y(1762), R(57)), (y(1768), R(50)), (y(1778), R(39)), (y(1792), R(32))]
    lathe("barrel nut", collar, BORE_Z, "collar")
    lathe("barrel rear", [(y(1755), R(31.5)), (Rpx(560), R(33)), (Rpx(590), R(38)), (Rpx(612), R(49)), (Rpx(636), R(50)), (Rpx(640), R(33)), (Rpx(706), R(33))], BORE_Z, "barrel")
    lathe("gas band", [(Rpx(688), R(58)), (Rpx(705), R(63)), (Rpx(722), R(62)), (Rpx(745), R(56)), (Rpx(775), R(53)), (Rpx(805), R(55)), (Rpx(835), R(62)), (Rpx(840), R(58))], BORE_Z, "collar")
    lathe("barrel nut front", [(Rpx(838), R(38)), (Rpx(880), R(38)), (Rpx(884), R(30))], BORE_Z, "dark")
    front = [(Rpx(880), R(29)), (Rpx(1405), R(27.5)), (Rpx(1430), R(33)), (Rpx(1448), R(47)), (Rpx(1460), R(55)), (Rpx(1494), R(55)),
             (Rpx(1507), R(49)), (Rpx(1532), R(46)), (Rpx(1556), R(29)), (Rpx(1815), R(26)), (Rpx(1862), R(26)), (Rpx(1874), R(20))]
    tube = lathe("barrel front", front, BORE_Z, "barrel")
    cut(tube, [lathe("bore", [(Rpx(1800), .0055), (Rpx(1900), .0055)], BORE_Z, "recess", "none", "none", seg=20)])
    plate("front sight", [(Rpx(zx), Rz(zx, zy)) for zx, zy in [(1455, 965), (1470, 935), (1470, 910), (1482, 900), (1482, 878), (1495, 866), (1517, 866), (1530, 882), (1533, 935), (1558, 965)]], -.0065, .0065, "sight", group="sights")
    # Gas system.
    lathe("piston rod", [(L(1690, 0)[0], R(24)), (Rpx(78), R(24)), (Rpx(80), R(32)), (Rpx(165), R(32))], GAS_Z, "bright", group="gas")
    cyl = lathe("gas cylinder", [(Rpx(158), R(45)), (Rpx(532), R(47))], GAS_Z, "gas", group="gas")
    holes = []
    for k in range(6):                              # three staggered rows on each half, also seen from above
        for j, zx in enumerate(range(195, 440, 58)):
            a = math.radians(60 * k)
            d = Vector((math.cos(a), 0, math.sin(a))); c = Vector((0, Rpx(zx + (0 if k % 2 else 28)), GAS_Z))
            holes.append(rod("h", c + d * R(36), c + d * R(60), R(8.5), "recess", "none", "none", seg=14))
    cut(cyl, holes)
    lathe("gas cylinder head", [(Rpx(522), R(57)), (Rpx(560), R(57)), (Rpx(592), R(60)), (Rpx(600), R(68)), (Rpx(612), R(72)), (Rpx(626), R(70)), (Rpx(630), R(60)), (Rpx(690), R(60))], GAS_Z, "collar", group="gas")
    lathe("gas block", [(Rpx(680), R(68)), (Rpx(692), R(76)), (Rpx(825), R(74)), (Rpx(835), R(66))], GAS_Z, "gas", group="gas")
    box("gas riser", -R(34), R(34), Rpx(705), Rpx(835), GAS_Z + R(40), BORE_Z - R(30), "gas", group="gas", bevel=.001)
    lathe("regulator", [(Rpx(832), R(38)), (Rpx(850), R(38)), (Rpx(852), R(27)), (Rpx(876), R(27))], GAS_Z, "dark", group="gas", seg=6)


def feed(w):
    f = DIM["feed"]
    pitch, half, rounds = f["pitch_mm"] / 1000, f["strip_width_mm"] / 2000, f["rounds"]
    y0, y1 = L(1285, 0)[0], L(1512, 0)[0]
    mid = (y0 + y1) / 2
    zs = L(0, 296)[1]
    left = -w - f["tray_reach_mm"] / 1000
    # Brass tray: long on the feeding (left) side, a short lip on the right.
    box("feed tray", left, w + .010, y0, y1, zs - .010, zs - .003, "brass", group="feed", bevel=.001)
    for y in (y0, y1 - .008):
        box("feed tray wall", left, -w, y, y + .008, zs - .010, zs + .015, "brass_top", group="feed", bevel=.001)
        box("feed tray lip", w, w + .012, y, y + .008, zs - .010, zs + .010, "brass_side", group="feed", bevel=.001)
    box("feed pawl", w + .001, w + .009, mid - .02, mid + .035, zs, zs + .012, "dark", group="feed", bevel=.001)
    rod("tray stop", (w + .006, L(1352, 0)[0], zs - .008), (w + .006, L(1352, 0)[0], zs - .022), .003, "bright", group="feed")
    # Rigid strip; the first round lies on the bore line.
    x_end = -(rounds - 1) * pitch - pitch * .75
    box("strip", x_end, .012, mid - half, mid + half, zs - .003, zs - .0015, "strip", group="strip")
    for y in (mid - half, mid + half - .003):
        box("strip edge", x_end, .012, y, y + .003, zs - .003, zs + .002, "strip_edge", group="strip")
    base, neck = mid - .0357, .0118 / 2
    zc = zs - .0015 + .0084
    for i in range(rounds):
        x = -i * pitch
        lathe(f"case {i+1:02d}", [(base, .00835), (base + .0018, .00835), (base + .0019, .0069), (base + .040, .0067), (base + .0455, neck), (base + .0592, neck)], zc, "case", group="rounds", x=x, seg=18)
        lathe(f"bullet {i+1:02d}", [(base + .058, .0055), (base + .066, .0055), (base + .0715, .0044), (base + .0757, .0020)], zc, "bullet", group="rounds", x=x, seg=18)
        for dy in (-half * .52, half * .30):
            box("clip", x - .0078, x + .0078, mid + dy - .003, mid + dy + .003, zs - .0015, zc + .0074, "strip_edge", group="strip")
    return dict(center_m=[(x_end + .012) / 2, mid], width_m=.60, pitch_m=pitch, rounds=rounds)


# ---------- Mle 1916 tripod ----------
def tripod():
    top, base = "yoke", "mount"
    a = T(290, 25)
    # Fork arms and yoke turn with the gun.
    for s in (-1, 1):
        x0, x1 = s * .050, s * .062
        plate("fork arm", [T(*p) for p in [(280, 30), (301, 30), (303, 92), (300, 112), (275, 112)]], x0, x1, "yoke", top, "yoke", .002)
        head = rod("fork head", (x0, *a), (x1 + s * .002, *a), .030, "yoke", top, "yoke")
        box("cap latch", min(x0, x1), max(x0, x1), a[0] - .014, a[0] + .014, a[1] + .026, a[1] + .036, "yoke_dark", top, "yoke", .001)
    plate("fork bridge", [T(*p) for p in [(274, 90), (304, 90), (306, 118), (274, 118)]], -.062, .062, "yoke", top, "yoke", .004)
    plate("yoke body", [T(*p) for p in [(275, 95), (306, 100), (392, 128), (395, 160), (275, 160)]], -.024, .024, "yoke", top, "yoke", .004)
    for s in (-1, 1):
        plate("elevating arm", [T(*p) for p in [(378, 122), (398, 128), (446, 172), (448, 192), (430, 200), (396, 166), (378, 160)]], s * .018, s * .030, "yoke", top, "yoke", .002)
    c = T(437, 185)
    rod("elevating trunnion", (-.034, *c), (.034, *c), .017, "yoke_dark", top, "elevation")
    rod("elevation lock wheel", (-.040, *c), (-.056, *c), .030, "yoke_dark", top, "elevation")
    rod("elevation lock stem", (-.030, *c), (-.042, *c), .010, "yoke_dark", top, "elevation")
    lug = Vector((0, *L(875, 525))); joint = Vector((0, *c)); d = (lug - joint).normalized()
    rod("elevating screw", joint, lug, .012, "bright", top, "elevation")
    rod("elevating sleeve", joint - d * .055, joint + d * .045, .019, "yoke", top, "elevation")
    hub = joint - d * .075
    rod("handwheel stem", joint - d * .05, hub, .010, "bright", top, "elevation")
    u = d.orthogonal().normalized(); v = d.cross(u)
    ring = [[hub + (.040 + .006 * math.cos(b)) * (math.cos(t) * u + math.sin(t) * v) + .006 * math.sin(b) * d
             for b in [2 * math.pi * k / 10 for k in range(10)]] for t in [2 * math.pi * k / 36 for k in range(36)]]
    rings("handwheel", ring, "yoke_dark", top, "elevation", close=True)
    for k in range(5):
        t = 2 * math.pi * k / 5
        rod("handwheel spoke", hub, hub + .040 * (math.cos(t) * u + math.sin(t) * v), .004, "yoke_dark", top, "elevation", seg=8)
    # Fixed pedestal with the rear-facing traverse arc.
    arc = [(-.115 * math.cos(math.radians(t)), -.115 * math.sin(math.radians(t))) for t in range(-10, 191, 10)]
    z = T(0, 168)[1]
    plan("traverse arc", arc, z - .006, z + .006, "mount_top", base, "pedestal", .001)
    rod("traverse spindle", (0, 0, T(0, 158)[1]), (0, 0, T(0, 178)[1]), .034, "mount_dark", base, "pedestal")
    for s in (-1, 1):
        t = math.radians(35); q = Vector((s * .115 * math.cos(t), -.115 * math.sin(t), z))
        rod("traverse stop", q + Vector((0, 0, -.012)), q + Vector((0, 0, .022)), .011, "mount_dark", base, "pedestal")
    plate("pedestal", [T(*p) for p in [(275, 172), (390, 174), (370, 196), (364, 230), (372, 262), (345, 282), (328, 268), (300, 268), (272, 262)]], -.028, .028, "mount", base, "pedestal", .004)
    rod("clamp lever", (.0, *T(312, 208)), (.0, *T(240, 182)), .008, "mount_dark", base, "pedestal", r2=.011)
    rod("clamp bolt", (-.050, *T(299, 211)), (.050, *T(299, 211)), .016, "mount_dark", base, "pedestal")
    # Trail.
    for s in (-1, 1):
        plate("trail head", [T(*p) for p in [(305, 210), (326, 195), (396, 254), (386, 288), (374, 286)]], s * .029, s * .041, "mount", base, "trail", .002)
    rod("trail bolt", (-.050, *T(380, 268)), (.050, *T(380, 268)), .017, "mount_dark", base, "trail")
    P = lambda x, tx, ty: (x, *T(tx, ty))
    rod("trail socket", P(0, 372, 262), P(0, 446, 292), .027, "mount_dark", base, "trail")
    rod("trail", P(0, 440, 289), P(0, 690, 402), .0185, "mount", base, "trail")
    rod("trail clamp", P(0, 666, 391), P(0, 704, 409), .025, "mount_dark", base, "trail")
    rod("trail extension", P(0, 690, 402), P(0, 850, 487), .0165, "mount", base, "trail")
    rod("trail clamp handle", P(-.012, 684, 420), P(-.030, 728, 490), .006, "mount_dark", base, "trail")
    n = Vector((0, .20, .98)).normalized(); seat = Vector(P(0, 763, 421))
    rod("seat post", seat - n * .05, seat, .012, "mount_dark", base, "trail")
    rod("seat", seat - n * .004, seat + n * .004, .082, "seat", base, "trail", seg=40)
    foot = Vector(P(0, 838, 494)); shoe(foot, Vector((0, -1, -.12)), .058, .092, base, "trail")
    rod("trail spur", foot, foot + Vector((0, 0, -.045)), .010, "mount_dark", base, "trail", r2=.003)
    # Front legs; lateral spread is an estimate, see dimensions.json.
    spread = DIM["front_foot_half_spread_mm"] / 1000
    for s in (-1, 1):
        hip = Vector(P(s * .036, 286, 262)); toe = Vector(P(s * spread, 62, 556))
        k = lambda t: hip.lerp(toe, t)
        rod("leg socket", k(-.03), k(.16), .023, "mount_dark", base, "legs")
        rod("leg", k(.14), k(.97), .0165, "mount", base, "legs")
        rod("leg ferrule", k(.90), k(.985), .022, "mount_dark", base, "legs")
        out = Vector((toe.x - hip.x, toe.y - hip.y, 0)).normalized()
        shoe(toe + Vector((0, 0, -.014)), out, .042, .062, base, "legs")
        rod("leg spur", toe, toe + Vector((0, 0, -.055)), .009, "mount_dark", base, "legs", r2=.003)
    rod("leg axle", (-.052, *T(286, 262)), (.052, *T(286, 262)), .016, "mount_dark", base, "legs")


def shoe(c, direction, half_w, half_l, layer, group):
    f = direction.normalized(); side = Vector((0, 0, 1)).cross(f).normalized(); up = f.cross(side)
    row = lambda h: [c + half_l * math.cos(t) * f + half_w * math.sin(t) * side + h * up for t in [2 * math.pi * k / 32 for k in range(32)]]
    rings("shoe", [row(-.005), row(.005)], "mount_foot", layer, group)


# ---------- output ----------
def setup():
    global scene
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    r = scene.render
    r.engine = "CYCLES"; scene.cycles.samples = 8; scene.cycles.use_denoising = False
    r.film_transparent = True; r.dither_intensity = 0
    r.image_settings.file_format = "PNG"; r.image_settings.color_mode = "RGBA"
    scene.view_settings.view_transform = "Standard"
    bpy.context.preferences.filepaths.save_version = 0
    cam = bpy.data.objects.new("ORTHO", bpy.data.cameras.new("ORTHO")); cam.data.type = "ORTHO"
    scene.collection.objects.link(cam); scene.camera = cam
    return cam


def shoot(cam, path, layers, eye, up, center, scale, size, pick=lambda o: True):
    d = (Vector(center) - Vector(eye)).normalized()
    x = d.cross(Vector(up)).normalized()
    m = Matrix((x, x.cross(d), -d)).transposed().to_4x4(); m.translation = Vector(eye)
    cam.matrix_world = m; cam.data.ortho_scale = scale
    scene.render.resolution_x, scene.render.resolution_y = size
    for o in scene.objects:
        if o.type == "MESH":
            o.hide_render = o["layer"] not in layers or not pick(o)
    scene.render.filepath = str(path)
    bpy.ops.render.render(write_still=True)


def main():
    cam = setup()
    strip = gun(); tripod()
    meshes = [o for o in scene.objects if o.type == "MESH"]
    bpy.context.view_layer.update()
    pts = lambda ls: [v.co for o in meshes if o["layer"] in ls for v in o.data.vertices]
    span = lambda ps, i: (min(p[i] for p in ps), max(p[i] for p in ps))
    weapon = [v.co for o in meshes if o["layer"] == "gun" and o["group"] not in ("strip", "rounds") for v in o.data.vertices]
    length = span(weapon, 1)[1] - span(weapon, 1)[0]
    turning, fixed = pts(["gun", "yoke"]), pts(["mount"])
    gun_scale = max(abs(v[i]) for v in turning for i in (0, 1)) * 2 * 1.10
    mount_scale = max(abs(v[i]) for v in fixed for i in (0, 1)) * 2 * 1.10
    raw = OUT / "raw"; raw.mkdir(parents=True, exist_ok=True)
    top = ((0, 0, 10), (0, 1, 0), (0, 0, 0))
    shoot(cam, raw / "gun.png", ["gun", "yoke"], *top, gun_scale, (2048, 2048))
    shoot(cam, raw / "mount.png", ["mount"], *top, mount_scale, (2048, 2048))
    # Animated top: tray and yoke below, the moving strip between, the receiver above.
    tray = lambda o: o["layer"] == "yoke" or o["group"] == "feed" and not o.name.startswith("feed pawl")
    ammo = lambda o: o["group"] in ("strip", "rounds")
    shoot(cam, raw / "gun_lower.png", ["gun", "yoke"], *top, gun_scale, (2048, 2048), tray)
    shoot(cam, raw / "gun_upper.png", ["gun"], *top, gun_scale, (2048, 2048), lambda o: not tray(o) and not ammo(o))
    # One picture for each number of rounds already taken off the strip, always framed on the strip itself.
    (raw / "strip").mkdir(exist_ok=True)
    cx, cy = strip["center_m"]
    for fired in range(strip["rounds"] + 1):
        left = lambda o: o["group"] == "strip" or o["group"] == "rounds" and int(o.name.split()[1].split(".")[0]) > fired
        shoot(cam, raw / "strip" / f"{fired:02d}.png", ["gun"], (cx, cy, 10), (0, 1, 0), (cx, cy, 0), strip["width_m"], (1024, 256), left)
    # Photo registration: the camera frame equals the 1500x292 photograph.
    pc = Vector((0, (750 - TRUNNION[0]) * S + PIVOT_BACK, (TRUNNION[1] - 146) * S))
    shoot(cam, raw / "side_gun.png", ["gun"], pc + Vector((10, 0, 0)), (0, 0, 1), pc, 1500 * S, (3000, 584))
    # Lit review views use the same model with ordinary shading.
    scene.render.engine = "BLENDER_WORKBENCH"
    sh = scene.display.shading; sh.light = "STUDIO"; sh.color_type = "MATERIAL"; sh.show_cavity = True; sh.show_shadows = False
    scene.display.render_aa = "16"
    c = Vector((0, -.05, -.38))
    every = ["gun", "yoke", "mount"]
    shoot(cam, raw / "review_right.png", every, c + Vector((6, 0, 0)), (0, 0, 1), c, 2.0, (1800, 1150))
    shoot(cam, raw / "review_left.png", every, c + Vector((-6, 0, 0)), (0, 0, 1), c, 2.0, (1800, 1150))
    shoot(cam, raw / "review_persp.png", every, c + Vector((-4, 3.2, 2.6)), (0, 0, 1), c, 1.95, (1800, 1450))
    c = Vector((0, -.18, -.02))
    shoot(cam, raw / "review_close.png", ["gun", "yoke"], c + Vector((3.5, -2.4, 2.6)), (0, 0, 1), c, 1.15, (1800, 1150))
    for o in meshes:
        o.hide_render = False
    scene.render.engine = "CYCLES"
    bpy.ops.wm.save_as_mainfile(filepath=str(OUT / "model.blend"), compress=True)
    bpy.ops.export_scene.gltf(filepath=str(OUT / "model.glb"), export_format="GLB", use_selection=False, export_cameras=False)
    open_edges = {}
    for o in meshes:
        bm = bmesh.new(); bm.from_mesh(o.data)
        n = sum(1 for e in bm.edges if not e.is_manifold)
        if n:
            open_edges[o.name] = n
        bm.free()
    meta = dict(weapon_length_m=round(length, 4), gun_ortho_m=gun_scale, mount_ortho_m=mount_scale, strip=strip,
                objects=len(meshes), triangles=sum(len(p.vertices) - 2 for o in meshes for p in o.data.polygons),
                non_manifold_edges=open_edges, bore_z_m=BORE_Z, gas_z_m=GAS_Z,
                muzzle=[0, span(weapon, 1)[1], BORE_Z], bounds={k: [span(pts([k]), i) for i in range(3)] for k in every},
                axes="+Y muzzle, +Z up, +X right; origin on the traverse axis at trunnion height")
    (OUT / "metadata.json").write_text(json.dumps(meta, indent=2) + "\n")
    print("BUILD_OK", json.dumps({k: meta[k] for k in ("weapon_length_m", "objects", "triangles", "non_manifold_edges")}))


main()
