"""Draw the M250's parts.

No model of the gun was at hand. The outlines are measured in the U.S. Army's side view of the issued gun
(https://commons.wikimedia.org/wiki/File:M250_Automatic_Rifle.png, public domain), turned by 5.84 degrees so that the bore
lies level and scaled by the pitch of its rail (35.2 photo px per cm). How far each face stands out follows the .338 machine gun
the M250 was derived from: the further in, the darker. The pistol grip, the sight, the flash hider and the
suppressor are the M7's and the AR-15's.

Usage:
    python3 -P ArtSource/M250Vector/extra_art.py [part ...]
"""
import math
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path[:0] = [os.path.join(HERE, "..", "LegacyGraph"), HERE]
from svg_extract import extract_family  # noqa: E402

DX = 160                    # room behind the gun for the drawn-out stock; the shapes below are written without it
CANVAS = (2880, 1000)
BORE = 300
PITCH = 24.05
REAR_TEETH = [(505, 533)] + [(543.7 + PITCH * k, 557.7 + PITCH * k) for k in range(15)]     # receiver rail
COVER_TEETH = [(543.7 + PITCH * k, 557.7 + PITCH * k) for k in range(15, 29)]               # the feed cover's own rail
RISER_TEETH = [(1064 - PITCH * k, 1078 - PITCH * k) for k in range(12, -1, -1)]             # the raised rail on it
FRONT_TEETH = [(1272, 1285.1)] + [(1295.1 + PITCH * k, 1309.1 + PITCH * k) for k in range(13)]
TOOTH_TOP, TOOTH_FOOT = 173.6, 180.9
RISER_TOP, RISER_FOOT = 142.6, 149.9
SHORT = 3 * 2.54 * 24.0459  # the A1's barrel is 13 inches long, not 16
BIPOD_PIVOT = (1784, 455)
SIDE_RAIL = 1530            # rear end of the rail section on the forearm's side
BELT = [(1107, y) for y in (241, 266, 296, 328, 360, 392, 424, 456)]       # middles of the belt's rounds, feed tray first

SAND = ["#3a2d21", "#5e4934", "#80674b", "#9f8262", "#ba9a78", "#d0b190"]       # the M7's ramp, far to near
STEEL = ["#212327", "#2c2f33", "#33363a", "#3e4247", "#4a4e55", "#5b6068"]
CLOTH = ["#54452c", "#6a5839", "#806b46", "#957e54"]
RAIL, RAIL_SHADE, INSIDE, SILVER = "#80674b", "#53412e", "#211c16", "#b9bdc1"


def tone(ramp, t):
    t = max(0, min(t, 1)) * (len(ramp) - 1)
    i = min(int(t), len(ramp) - 2)
    a, b = ([int(c[k:k + 2], 16) for k in (1, 3, 5)] for c in ramp[i:i + 2])
    return "#%02x%02x%02x" % tuple(round(x + (y - x) * (t - i)) for x, y in zip(a, b))


def sand(t):
    return tone(SAND, t)


def ring(points, r=0):
    """A closed ring; ``r`` rounds its corners, or the third number of a point its own."""
    out = []
    for i, p in enumerate(points):
        own = p[2] if len(p) > 2 else r
        ends = []
        for q in (points[i - 1], points[(i + 1) % len(points)]):
            n = math.hypot(q[0] - p[0], q[1] - p[1])
            k = min(own, n / 2) / n
            ends.append((p[0] + (q[0] - p[0]) * k, p[1] + (q[1] - p[1]) * k))
        out.append("%s%.2f,%.2f" % ("L" if i else "M", *ends[0]) + (" Q%.2f,%.2f %.2f,%.2f" % (p[0], p[1], *ends[1]) if own else ""))
    return " ".join(out) + " Z"


def box(x0, y0, x1, y1, r=0):
    return ring([(x0, y0), (x1, y0), (x1, y1), (x0, y1)], r)


def disc(x, y, r):
    return "M%g,%g A%g,%g 0 1 0 %g,%g A%g,%g 0 1 0 %g,%g Z" % (x + r, y, r, r, x - r, y, r, r, x + r, y)


def shape(fill, *rings):
    return '<path fill-rule="evenodd" fill="%s" d="%s"/>' % (fill, " ".join(rings))


def line(color, width, d):
    return '<path fill="none" stroke="%s" stroke-width="%g" stroke-linejoin="round" d="%s"/>' % (color, width, d)


def teeth(spans, top, foot):
    return shape(RAIL, *(box(a, top, b, foot + 1) for a, b in spans))


def rivets(*at):
    return [shape(SILVER, *(disc(x, y, 9) for x, y in at))]


def screw(x, y, r):
    return [shape(STEEL[1], disc(x, y, r)), shape(STEEL[4], disc(x, y, r * 0.45))]


# ---------------------------------------------------------------- receiver with its lower forearm

VENTS = [ring([(1304, 327), (1352, 327), (1328, 350), (1304, 350)], 2.5)] + [
    ring([(1370 + 47.9 * k, 327), (1401 + 47.9 * k, 327), (1366 + 47.9 * k, 350), (1339 + 47.9 * k, 350)], 2.5) for k in range(6)]
SLOTS = [box(x, 289, x + 79, 305, 5) for x in (1487, 1585, 1682)]
PORT = ring([(950, 304), (1205, 304), (1205, 350), (950, 350)], 8)
GUARD = "M655,481 L710,481 C728,481 739,497 739,513 C739,530 726,556 714,559 L650,559 C638,557 635,545 634,530 C633,505 640,481 655,481 Z"


# The lower part (grip frame and the back of the housing) lies on the upper one. Along its edge the upper part steps down to a
# dark ledge that runs on under the lower part, so the two pictures interlock.
JOINT = ("M493,215 L493,288 Q493,293 498,296 L556,331 Q562,335 570,335 L667,335 Q675,335 675,343 L675,383 Q675,388 679,391 L690,399 Q694,402 700,402 "
         "L805,402 L815,407.5 L836,407.5")
PIN, PIN_BOSS = (845, 427), 21      # the pin that joins them, in a round boss of the lower part
LEDGE, UNDER = 4, 14       # how much of the ledge shows, and how far it runs on under both parts
LOWER = JOINT + " L845,427 L845,470 L845,600 L380,600 L380,215 Z"
BACK = 448                  # the back of the receiver, over the frame; the stock's plate or hinge closes it


def stock_rail():
    """The short upright rail on the back of the receiver, seen from its side."""
    return [shape(sand(0.3), box(436, 236, 452, 296)), shape(sand(0.42), ring([(420, 240), (426, 232), (438, 232), (438, 300), (426, 300), (420, 292)]))]


RECEIVER = ring([(BACK, 200), (455, 197), (497, 180), (903, 180), (903, 285), (1222, 285), (1222, 214), (1241, 206), (1252, 180), (1269, 180), (1269, 214), (1311, 214, 8), (1311, 296, 10),
                 (1445, 296, 12), (1475, 273), (1780, 273), (1780, 334, 12), (1740, 343), (1712, 352), (1712, 404, 5), (1660, 428, 14),
                 (885, 428), (868, 428), (861, 438, 10), (808, 474, 14), (772, 481, 14), (754, 500, 10), (728, 562, 14), (606, 562), (606, 506), (540, 506), (472, 447), (437, 421, 8),
                 (417, 417, 6), (413, 350), (BACK, 350)])


def receiver_faces():
    """The faces of both parts, without what lies over them."""
    return [
        # the frame that carries the grip and the trigger; it lies furthest in
        shape(sand(0.44), RECEIVER, GUARD, PORT, *VENTS, *SLOTS),
        # the edge along the bottom, where the rivets hold the inner rails
        shape(sand(0.54), ring([(674, 388), (1712, 388), (1712, 404, 5), (1660, 428, 14), (868, 428), (845, 407), (815, 407), (805, 401), (694, 401)])),
        # the wall over it, with the slot of the charging handle
        shape(sand(0.66), ring([(413, 350), (1712, 350), (1712, 389), (413, 389)])),
        # under the bulge the wall runs in
        shape(sand(0.56), box(BACK, 327, 950, 351)),
        # the bulge around the bolt stands out furthest
        shape(sand(0.8), ring([(BACK, 290), (1311, 290), (1311, 322), (1206, 322), (1206, 303), (949, 303), (949, 328), (BACK, 328)])),
        # it slopes in toward the top
        shape(sand(0.7), ring([(BACK, 262), (836, 262), (858, 291), (BACK, 291)])),
        # the wall beside the bolt's path
        shape(sand(0.6), box(BACK, 214, 903, 263)),
        # the rail's foot with the upper rivets
        shape(sand(0.5), ring([(BACK, 200), (459, 195), (903, 195), (903, 215), (BACK, 215)])),
        shape(sand(0.4), ring([(457, 196), (497, 180), (903, 180), (903, 196)])),
        shape(RAIL_SHADE, box(505, 182.2, 903, 188.7)),
        teeth(REAR_TEETH, TOOTH_TOP, TOOTH_FOOT),
        # the lug behind the feed cover with the rear end of its hinge rod
        shape(sand(0.74), ring([(812, 246, 5), (856, 243, 5), (884, 203, 5), (903, 201), (903, 291), (846, 291, 8)])),
        shape(STEEL[0], box(852, 265, 903, 271.5), disc(852, 268.2, 7)),
        # the lug ahead of it
        shape(sand(0.74), ring([(1222, 214), (1311, 214, 8), (1311, 291), (1206, 291), (1206, 285), (1222, 285)])),
        shape(STEEL[0], box(1222, 265, 1276, 271.5), disc(1278, 268.2, 8)),
        *screw(1244, 236, 11), *screw(1286, 236, 11),
        shape(sand(0.48), box(1222, 181, 1269, 215)),
        # the forearm: its flat side, the slanted cuts under it and the shallow trough below
        shape(sand(0.76), ring([(1311, 290), (1445, 296, 12), (1475, 273), (1780, 273), (1780, 323), (1206, 323), (1206, 290)]), *SLOTS),
        shape(sand(0.62), ring([(1206, 322), (1780, 322), (1780, 334, 12), (1740, 343), (1712, 352), (1206, 352)]), *VENTS),
        shape(sand(0.3), ring([(1675, 330, 3), (1745, 330, 2), (1745, 334, 2), (1700, 342, 3), (1676, 341, 3)])),
        shape(sand(0.56), box(1262, 362, 1626, 388, 13)),
        shape(STEEL[1], *(disc(x, y, 5) for x, y in ((611, 424), (643, 441), (619, 461), (675, 459), (695, 418))), disc(799, 428, 7), disc(769, 462, 6.5)),
        shape(sand(0.7), ring([(1081, 428), (1085, 418, 3), (1151, 418, 3), (1155, 428)])),
        # the faces around the ejection port reach its rounded corners
        shape(sand(0.8), "M948,302 L1207,302 L1207,327 L1205,327 L1205,312 Q1205,304 1197,304 L958,304 Q950,304 950,312 L950,327 L948,327 Z"),
        shape(sand(0.56), "M948,327 L950,327 L950,342 Q950,350 958,350 L958,351 L948,351 Z"), shape(sand(0.62), "M1207,327 L1205,327 L1205,342 Q1205,350 1197,350 L1197,351 L1207,351 Z"),
        # brass deflector
        shape(STEEL[4], ring([(914, 321), (921, 315), (932, 315), (932, 349), (914, 349)])), shape(STEEL[2], ring([(931, 315), (943, 315), (943, 338), (931, 349)])),
    ]


def slot_strip():
    """Closes the charging handle's slot on this side; it runs over both parts."""
    return shape(STEEL[1], ring([(431, 352, 3), (747, 352), (751, 348.5), (809, 348.5), (814, 352), (955, 352), (955, 375), (814, 375), (809, 378.5), (751, 378.5), (747, 375), (431, 375, 3)]))


def receiver_upper():
    """Everything ahead of the joint, with the ledge that lies under the lower part."""
    x, y = PIN
    return ['<clipPath id="outline"><path d="%s"/></clipPath>' % RECEIVER,
            '<mask id="upper" maskUnits="userSpaceOnUse" x="0" y="0" width="{0}" height="{1}"><rect width="{0}" height="{1}" fill="#fff"/>'.format(*CANVAS),
            '<path d="%s"/><path d="%s"/>' % (LOWER.replace("M493,215", "M493,222").replace("L380,215", "L380,222"), disc(x, y, PIN_BOSS + LEDGE)),
            line("#000", 2 * LEDGE, JOINT), "</mask>",
            '<g clip-path="url(#outline)">', line(sand(0.2), 2 * UNDER, JOINT), shape(sand(0.2), disc(x, y, PIN_BOSS + 9)), "</g>",
            '<g mask="url(#upper)">', *receiver_faces(), "</g>", slot_strip(),
            *rivets(*((477 + 72.4 * k, 205) for k in range(6)), *((878 + 96.6 * k, 414) for k in range(9)), (1650, 341))]


def receiver_lower():
    """The grip frame with the back of the housing, laid over the upper part's ledge."""
    return ['<clipPath id="lower"><path d="%s"/></clipPath>' % LOWER, '<g clip-path="url(#lower)">', *receiver_faces(), slot_strip(), "</g>",
            shape(sand(0.56), disc(*PIN, PIN_BOSS)), shape(SILVER, disc(*PIN, 12))]


def dust_cover():
    """The ejection port's cover, swung down on its hinge. The hinge rod with its springs shows between the cover's knuckles."""
    return [shape(STEEL[2], ring([(953, 345), (1204, 345), (1200, 377), (1191, 384), (963, 384), (953, 372)])),
            shape(STEEL[4], ring([(961, 338), (1196, 338), (1193, 359), (966, 359)])), shape(STEEL[3], box(964, 359, 1193, 372)),
            shape(STEEL[4], *(disc(x, 365, 5.5) for x in (987, 1077, 1139))), shape(STEEL[1], box(1101, 357, 1113, 371, 2)),
            shape(STEEL[0], box(944, 338, 967, 346, 3), box(999, 337.5, 1113, 346), box(1174, 338, 1226, 346, 2))]


def selector():
    return [shape(STEEL[1], box(548, 436, 584, 450, 4), disc(585, 443, 13)), shape(STEEL[4], disc(585, 443, 5.5))]


def trigger():
    return [shape(STEEL[2], "M672,468 L692,468 C680,490 675,522 683,550 C684,555 677,558 674,553 C661,530 660,494 672,468 Z")]


def bolt():
    """The bolt with the actuator that drives it, after figure 4 of patents.google.com/patent/US10746493B1 and, where the ejection
    port shows it, the Army's photo. It slides inside the barrel extension."""
    def round_part(x0, x1, r, color):
        return shape(color, box(x0, BORE - r, x1, BORE + r, 2))
    return [
        # the actuator: the roller that drives the feed cam, the rear block, its neck and the six-sided collar
        shape(STEEL[3], box(872, 246, 894, 276)), shape(STEEL[1], box(870, 256, 896, 260), box(870, 264, 896, 268)),
        round_part(862, 906, 27, STEEL[4]), round_part(905, 941, 17, STEEL[2]),
        shape(STEEL[3], box(940, 274, 986, 326, 3)), shape(STEEL[5], box(940, 286, 986, 314)), round_part(985, 1014, 17, STEEL[2]),
        # the bolt's body in two sections; its underside lies further in
        shape(STEEL[1], box(1007, 276, 1210, 328)), shape(STEEL[4], box(1013, 274, 1086, 313), box(1089, 274, 1210, 313)),
        # the cam slot, with the pin that turns the bolt
        shape(INSIDE, "M1101,313 L1106,306 L1130,305 L1152,296 L1163,281 L1177,287 C1168,301 1140,307 1126,320 L1101,320 Z"), shape(STEEL[5], disc(1168, 286, 6)),
        # the pin of the extractor, the neck and the lugs
        shape(STEEL[1], disc(1195, 291, 4.5)),
        round_part(1209, 1231, 15, STEEL[2]), shape(STEEL[0], disc(1219, 300, 3.5)),
        shape(STEEL[1], box(1229, 280, 1249, 320)), shape(STEEL[5], box(1229, 277, 1249, 290, 2), box(1229, 293, 1249, 307, 2), box(1229, 310, 1249, 323, 2)),
        # the rammer that pushes the next round out of the belt
        shape(STEEL[3], ring([(1118, 274), (1124, 267), (1196, 267), (1200, 274)])),
    ]


def barrel_extension():
    """The tube behind the barrel, in which the bolt slides, with the window that lets the cases out. A rim runs round the window
    without a break; its lower edge is worn bright."""
    window = "M1007,274 L1007,315 Q1007,330.5 1022,330.5 L1187,330.5 Q1202,330.5 1202,315 L1202,274"
    return [shape(STEEL[1], box(950, 274, 1246, 350), window + " Z"),
            # the raised rear end and the hollow between it and the window
            shape(STEEL[4], box(950, 274, 983, 317)), shape(STEEL[2], ring([(977, 274), (1008, 274), (1008, 326), (996, 319, 8), (981, 317)])),
            shape(STEEL[3], box(1201, 274, 1246, 334)),
            line(STEEL[4], 7, window), line("#878d95", 7, "M1022,330.5 L1187,330.5")]


# ---------------------------------------------------------------- feed cover

WINDOW = ("M985,213 L1002,213 C1008,213 1009,217 1009,222 C1009,232 1027,232 1027,222 C1027,215 1029,213 1035,213 L1088,213 "
          "C1096,213 1099,217 1099,225 L1099,271 L975,271 L975,224 C975,217 978,213 985,213 Z")


def top_cover():
    return [shape(sand(0.8), ring([(904, 197), (1254, 197), (1236, 204, 6), (1223, 215, 4), (1223, 287), (902, 287)]), WINDOW),
            # two pockets beside the feed mechanism's housing
            shape(sand(0.6), ring([(906, 199), (967, 199), (951, 250, 4), (906, 250)])),
            shape(sand(0.6), ring([(1105, 199), (1250, 199), (1236, 204, 6), (1220, 215, 4), (1220, 252), (1133, 252, 8), (1122, 243, 6)])),
            shape(sand(0.4), box(902, 180, 1254, 198)), shape(STEEL[2], disc(1018, 224.5, 4.5))]


def cover_rail():
    return [shape(RAIL_SHADE, box(904, 182.2, 1254, 188.7)), teeth(COVER_TEETH, TOOTH_TOP, TOOTH_FOOT)]


def cover_riser():
    return [shape(sand(0.7), ring([(757, 164), (1258, 164), (1258, 188), (773, 188), (757, 171)])),
            shape(sand(0.4), ring([(757, 150), (1258, 150), (1258, 166), (757, 166)])),
            shape(RAIL_SHADE, box(763, 151.2, 1080, 157.7)), teeth(RISER_TEETH, RISER_TOP, RISER_FOOT),
            *(s for x in (922, 995, 1165, 1238) for s in screw(x, 177, 6.5))]


# The way of the belt is open to the far side of the gun. The feed slide in the cover bounds it above with its tabs.
FEED_WAY = (ring([(990, 243), (994, 238), (995, 243.5), (1005, 243.5), (1006, 240), (1013, 240), (1014, 238.5), (1027, 238.5), (1028, 241.5), (1054, 241.5),
                  (1055, 240), (1064, 240), (1064, 243.5), (1070, 243.5), (1070, 241), (1080, 241.5), (1082, 247), (1082, 258), (990, 253)])
            + ring([(1097, 224), (1100, 227), (1100, 239.5), (1092, 239.5), (1092, 233), (1097, 233)]))


def feed_tray():
    """What the window in the feed cover shows: above the belt's way the feed slide on its rod, below it the tray with the pawls that hold the belt."""
    pawls = (1013, 248.5), (1040, 251.5), (1067, 252)
    return [shape(INSIDE, box(960, 205, 1115, 284), FEED_WAY),
            # the feed slide in the cover hangs on a rod that runs through from wall to wall
            shape(STEEL[2], box(1000, 219, 1011, 236), box(1068, 219, 1082, 236)), shape(STEEL[1], box(960, 221, 1096, 227.5)),
            shape(STEEL[1], ring([(960, 233), (1092, 233), (1092, 239.5), (1082, 247), (1080, 241.5), (1070, 241), (1070, 243.5), (1064, 243.5), (1064, 240), (1055, 240), (1054, 241.5), (1028, 241.5),
                                  (1027, 238.5), (1014, 238.5), (1013, 240), (1006, 240), (1005, 243.5), (995, 243.5), (994, 238), (990, 243), (960, 243)])),
            shape(STEEL[3], box(1028, 218, 1056, 241.5)), shape(STEEL[0], box(1034, 225, 1050, 236)), shape("#878d95", box(1030, 221, 1035, 224), box(1048, 221.5, 1053, 224.5)),
            # the tray, one plate from wall to wall: its sides, its floor and the lip toward the viewer
            shape(STEEL[2], ring([(960, 250), (990, 250), (990, 253), (1082, 258), (1082, 243), (1115, 243), (1115, 284), (960, 284)])),
            shape(STEEL[5], box(988, 243, 995, 262)), shape("#878d95", ring([(995, 252.5), (1082, 257), (1082, 264.5), (995, 260)])),
            shape(STEEL[5], ring([(960, 264), (1115, 268.5), (1115, 284), (960, 284)])),
            # the pawls with their pins
            shape(STEEL[0], *(box(x, y, x + 11, y + 13, 2) for x, y in pawls), *(box(x + 11, y + 5.5, x + 14, y + 8.5) for x, y in pawls))]


# ---------------------------------------------------------------- upper forearm

def handguard():
    windows = [ring([(x, 206), (x + 33, 206), (x + 72, 231), (x + 39, 231)], 4) for x in (1464, 1540, 1616)]
    windows += [box(a, 239, b, 254, 4) for a, b in ((1483, 1523), (1542, 1620), (1639, 1717))]
    return [shape(sand(0.68), ring([(1272, 196), (1665, 196), (1756, 247), (1777, 261, 6), (1780, 274), (1480, 274, 10), (1467, 262, 8), (1467, 236, 10), (1430, 205, 14), (1318, 205, 8), (1303, 214), (1272, 214)]),
                  *windows),
            shape(sand(0.4), ring([(1272, 180), (1644, 180), (1667, 197), (1272, 197)])),
            shape(RAIL_SHADE, ring([(1272, 182.2), (1640, 182.2), (1650, 188.7), (1272, 188.7)])),
            teeth(FRONT_TEETH, TOOTH_TOP, TOOTH_FOOT), shape(RAIL, ring([(1608, TOOTH_TOP), (1633, TOOTH_TOP), (1645, 181.9), (1608, 181.9)])),
            *screw(1287, 203, 12)]


def side_rail():
    """Eight ribs of rail on the forearm's M-LOK slots, seen from the front of the rail."""
    x = SIDE_RAIL
    return [shape(STEEL[1], box(x, 272, x + 7 * PITCH + 14, 322, 3)),
            *(shape(STEEL[3], box(x + PITCH * k, 272, x + PITCH * k + 14, 322)) for k in range(8))]


def forearm_inner():
    """The far wall of the forearm, seen past the barrel."""
    return [shape("#33291d", ring([(1300, 226), (1462, 203), (1655, 203), (1730, 250), (1730, 340), (1690, 352), (1300, 352)]))]


# ---------------------------------------------------------------- barrel

def barrel(short=False):
    end = 2226 - (SHORT if short else 0)
    front = end - 36
    out = [shape(STEEL[2], box(end - 20, 279, end, 321)),
           shape(STEEL[3], box(1430, 275.5, 2000, 324.5), box(2001, 281 if short else 279, front + 2, 319 if short else 321)),
           shape(STEEL[2], ring([(front, 274), (end - 20, 274), (end - 20, 326), (front, 326)], 3)),
           # the chamber's sleeve and the ring that locks it in the receiver
           shape(STEEL[5], box(1249, 265, 1374, 335)), shape(STEEL[3], ring([(1416, 266), (1448, 275), (1448, 325), (1416, 334)])),
           shape(STEEL[2], box(1372, 261, 1418, 339, 3)),
           shape(STEEL[4], box(1387, 219, 1403, 240)), shape(STEEL[2], box(1371, 237, 1418, 259, 4))]
    return out


def gas_block():
    return [shape(STEEL[2], box(1770, 358.5, 1846, 387.5)),
            shape(STEEL[4], box(1842, 355, 1880, 394)),
            shape(STEEL[2], ring([(1953, 320), (2012, 320), (2008, 352), (1957, 352)])),
            shape(STEEL[3], ring([(1877, 348, 5), (1948, 347), (1953, 350), (2013, 350), (2013, 397), (1953, 397), (1948, 402), (1877, 401, 5)])),
            shape(STEEL[4], ring([(1948, 267, 4), (2017, 267, 4), (2017, 326, 5), (1948, 326, 5)])),
            shape(STEEL[1], disc(1960, 275, 4.5), disc(2005, 275, 4.5)),
            shape(STEEL[2], box(2012, 354, 2040, 390)),
            shape(STEEL[3], box(2034, 352, 2095, 397, 6), disc(2068, 374, 14.5))]


# ---------------------------------------------------------------- stock tube, bipod, belt and pouches

def stock_plate():
    """Closes the back of the receiver and carries the tube."""
    return [shape(sand(0.52), ring([(413, 215), (449, 199.6), (449, 351), (413, 351)])),
            *screw(430, 239, 9.5), *screw(430, 281, 9.5), shape(STEEL[1], disc(430, 318, 16)), shape(STEEL[0], disc(430, 318, 9))]


def stock_tube():
    return [shape(sand(0.46), box(196, 236, 416, 292, 4)), shape(sand(0.3), *(box(214 + 36 * k, 283, 226 + 36 * k, 293, 2) for k in range(5)))]


def stock():
    """The issued stock with its ribbed rubber pad."""
    slot = ring([(119, 332, 7), (135, 332, 7), (138, 399, 5), (122, 399, 5)])
    return [shape(STEEL[2], ring([(70, 210, 10), (90, 208), (118, 467), (96, 466, 10), (76, 425, 14), (62, 260, 30)])),
            shape(sand(0.7), ring([(84, 208, 4), (411, 209, 5), (411, 312), (390, 350, 12), (376, 357, 8), (190, 383, 14), (143, 461, 10), (112, 468, 4), (90, 425)]), slot),
            # the lower half runs in below the cheek rest
            shape(sand(0.6), ring([(92, 278), (352, 278), (411, 252), (411, 312), (390, 350, 12), (376, 357, 8), (190, 383, 14), (143, 461, 10), (112, 468, 4), (90, 425)]), slot),
            shape(sand(0.42), ring([(95, 299, 5), (390, 299, 5), (366, 344, 8), (184, 372, 12), (136, 450, 6), (119, 450, 6), (104, 415)]), slot),
            shape(sand(0.7), ring([(171, 337, 3), (292, 294), (296, 290), (327, 290, 3), (335, 312, 4), (302, 322), (292, 339, 8), (268, 334), (230, 335), (174, 347, 3)]))]


def leg():
    """Folded back along the forearm and seen from the side, where the near leg hides the far one."""
    return [shape(STEEL[1], ring([(1310, 432, 5), (1330, 432, 4), (1352, 443), (1352, 467), (1330, 478, 4), (1310, 478, 5)])),
            shape(STEEL[3], box(1344, 443, 1450, 467)),
            shape(sand(0.66), box(1440, 437, 1748, 473, 3)),
            shape(STEEL[2], box(1428, 433, 1456, 477, 4), box(1738, 441, 1798, 469, 12))]


def bipod_mount():
    """The collar around the gas tube and the arm with the legs' axle."""
    x, y = BIPOD_PIVOT
    return [shape(STEEL[2], ring([(1724, 390), (1770, 390), (1812, 424, 14), (1812, 480, 12), (1760, 480, 10), (1756, 428, 12), (1724, 402)])),
            shape(STEEL[3], box(1716, 344, 1777, 400, 6)), shape(STEEL[4], disc(x, y, 9))]


def links():
    """M13 links: a black steel loop around each case, joined to the next."""
    out = []
    for x, y in BELT:
        out += [shape(STEEL[2], box(x - 20, y - 10, x + 10, y + 10)),
                shape(STEEL[4], box(x - 40, y - 12, x - 14, y + 12, 5), box(x + 4, y - 12, x + 30, y + 12, 5))]
    return out


def pouch(bottom):
    """The clip that hangs it on the receiver, the black plate it is bolted to and the padded cloth case, whose side has
    a strap of webbing down its middle (commons.wikimedia.org/wiki/File:XM250_with_XM157.jpg and File:XM250.jpg)."""
    top, strap = 507, 1096
    out = [shape(STEEL[2], ring([(1000, 497, 4), (1192, 497, 4), (1192, top + 14), (1000, top + 14)])),
           shape(CLOTH[2], box(991, top, 1201, bottom, 20)),
           shape(CLOTH[3], box(strap - 25, top, strap + 25, bottom))]
    tacks = 3 if bottom - top < 250 else 5
    out += [shape(CLOTH[0], *(box(strap - 25, y - 1.5, strap + 25, y + 1.5) for y in (top + (bottom - top) * (k + 0.5) / tacks for k in range(tacks))))]
    # the clip: a block that flares toward the pouch, with its sliding latch
    out += [shape(sand(0.58), ring([(1020, 427), (1214, 427), (1214, 460, 8), (1182, 466, 14), (1150, 500, 10), (1004, 500, 3), (1020, 476, 10)])),
            shape(STEEL[0], box(1059, 443, 1213, 460, 5)), shape(STEEL[3], box(1120, 443, 1196, 460, 3))]
    return out


PARTS = {
    "receiver_inner": lambda: [shape(INSIDE, box(945, 296, 1212, 352))],
    "forearm_inner": forearm_inner, "receiver_upper": receiver_upper, "receiver_lower": receiver_lower, "dust_cover": dust_cover, "selector": selector, "trigger": trigger, "bolt": bolt, "barrel_extension": barrel_extension,
    "feed_tray": feed_tray, "top_cover": top_cover, "cover_rail": cover_rail, "cover_riser": cover_riser, "handguard": handguard, "side_rail": side_rail,
    "barrel_16": barrel, "barrel_13": lambda: barrel(True), "gas_block": gas_block, "stock_tube": stock_tube,
    "stock_plate": stock_plate, "stock": stock, "stock_rail": stock_rail,
    "bipod_mount": bipod_mount, "bipod_leg": leg,
    "links": links, "pouch_100": lambda: pouch(862), "pouch_50": lambda: pouch(702),
}

if __name__ == "__main__":
    only = {"g_m250_" + n for n in sys.argv[1:]}
    svg = os.path.join(HERE, "m250.svg")
    out = ['<?xml version="1.0" encoding="UTF-8"?>', "<!-- Generated by ArtSource/M250Vector/extra_art.py. -->",
           '<svg xmlns="http://www.w3.org/2000/svg" xmlns:inkscape="http://www.inkscape.org/namespaces/inkscape" '
           'width="{0}px" height="{1}px" viewBox="0 0 {0} {1}">'.format(*CANVAS)]
    for name, draw in PARTS.items():
        out += ['<g id="g_m250_{0}" inkscape:groupmode="layer" inkscape:label="g_m250_{0}" transform="translate({1},0)">'.format(name, DX), *draw(), "</g>"]
    with open(svg, "w", encoding="utf-8", newline="\n") as f:
        f.write("\n".join(out + ["</svg>"]) + "\n")
    extract_family("M250", svg_path=svg, only=only or None)
