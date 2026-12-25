"""Draw the M700's replacement parts. Most are traced from models (gltf_map.json, traced.json; see gltf_parts.py), the rest by hand.

Usage:
    python3 -P ArtSource/M700Vector/extra_art.py
"""
import json
import os
import sys

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "LegacyGraph"))
from extra_parts import POLYMER, STEEL, box, dot, export, inside, line, poly, recolor  # noqa: E402

OLIVE, OLIVE_DARK = "#5a5d43", "#454733"                    # painted fiberglass
FDE = ["#4f412d", "#6b583d", "#7a6446", "#8a7250", "#957c58"]       # flat dark earth nylon
CAN = ["#19191a", "#202122", "#28292a", "#303133"]          # the suppressors of the AR-15
GLASS = ["#161617", "#1e1e1f", "#282829", "#2a2a2b", "#333333", "#6e6e6c"]      # the Vudu's body, turrets and turret scale


def ai_magazine(bottom):
    """Accuracy International's magazine: a box of folded sheet steel with a long bead pressed into each side and a flat floorplate."""
    rear, front = bottom + 3, bottom - 5
    return [poly(STEEL[2], [(1040, 290), (1246, 290), (1246, front - 8), (1040, rear - 8)]),
            box(STEEL[1], 1040, 290, 1050, rear - 8), box(STEEL[1], 1228, 290, 1246, front - 8),
            box(STEEL[1], 1180, 290, 1204, bottom - 32, 11), box(STEEL[3], 1187, 290, 1197, bottom - 39, 5),
            poly(STEEL[1], [(1034, rear - 15), (1253, front - 14), (1253, front - 3), (1249, front), (1038, rear), (1034, rear - 4)]),
            box(STEEL[0], 1062, bottom - 30, 1078, bottom - 22, 3)]


def screw(x, y, r, ring, hole):
    return [dot(ring, x, y, r), poly(hole, [(x + r * 0.45 * a, y + r * 0.45 * b) for a, b in ((1, 0), (.5, .87), (-.5, .87), (-1, 0), (-.5, -.87), (.5, -.87))])]


def pocket(fill, x, y, w, h):
    """A cut around a tube, seen ever flatter toward its edges."""
    return box(fill, x, y, x + w, y + h, min(h / 2, 9))


AICS = [
    # Rubber butt pad and two spacers behind the folding butt.
    box(POLYMER[2], 0, 200, 122, 620), box(POLYMER[1], 122, 200, 147, 620), box(POLYMER[2], 147, 200, 173, 620), box(FDE[0], 172, 200, 176, 620),
    line(POLYMER[0], "122,200 122,620", 3), line(POLYMER[0], "147,200 147,620", 3),
    # Cheekpiece on its two posts.
    box(FDE[4], 178, 200, 520, 275), box(FDE[0], 176, 274, 520, 278), box(FDE[1], 240, 248, 291, 275, 5), box(FDE[1], 480, 248, 520, 275, 5),
    # Catch plate, stiffening groove, hinge.
    box(FDE[1], 176, 283, 247, 356, 9), box(FDE[2], 176, 291, 238, 348, 6), *screw(196, 318, 11, STEEL[1], STEEL[0]),
    box(FDE[1], 256, 344, 471, 385, 20), box(FDE[2], 262, 352, 465, 385, 17),
    line(FDE[0], "666,270 666,362", 4), *screw(642, 317, 11, STEEL[2], STEEL[0]),
    # The receiver's aluminum spine above the side panels and the notch for the bolt handle.
    poly(STEEL[1], "772,262 1322,262 1300,284 772,284"), poly(STEEL[0], "912,262 962,262 962,300 912,300"),
    # Edge of the rear panel around the grip.
    line(FDE[1], "770,284 905,300 1004,318 1024,330 1030,345 1022,361 1002,368 806,368", 5),
    # Trigger guard, magazine well edge and catch.
    poly(STEEL[2], "806,430 988,418 988,480 806,480"), box(STEEL[2], 1004, 432, 1032, 492),
    # Slots of the fore-end; the plug at its tip.
    *(x for a, b in ((1458, 1586), (1642, 1819), (1867, 1960)) for x in (box(FDE[0], a, 302, b, 323, 10), box(FDE[1], a + 6, 310, b - 6, 323, 6))),
    *screw(1975, 312, 11, STEEL[2], STEEL[0]), box(STEEL[2], 2003, 332, 2030, 366), dot(STEEL[2], 1990, 372, 13),
]

P7 = ["#1b1c1d", "#262728", "#303133", "#3c3e41", "#46484b"]
PRO700 = [
    # Rubber pad, butt body, its lower beam.
    box(P7[1], 60, 230, 168, 600), line(P7[0], "168,230 168,600", 4),
    poly(P7[2], "170,512 480,486 480,520 170,560"), poly(P7[2], "470,520 480,480 548,352 576,352 492,490"),
    # Cheekpiece and its screws.
    box(P7[4], 238, 230, 566, 283), line(P7[1], "238,284 566,284", 4), *screw(336, 264, 9, P7[2], P7[0]), *screw(470, 264, 9, P7[2], P7[0]),
    # The far half seen through the opening, the opening's edge, the hinge.
    line(P7[1], "352,398 352,336 370,301 472,301 487,326 487,400 456,457 380,457 352,398", 14),
    poly(P7[0], "362,306 480,306 480,342 362,342"),
    # Thumbwheels for height and length.
    *(x for y in range(280, 362, 14) for x in (box(P7[1], 207, y, 231, y + 14), box(P7[2], 209, y + 3, 229, y + 9, 2))),
    *(x for x0 in range(247, 331, 14) for x in (box(P7[1], x0, 416, x0 + 14, 440), box(P7[2], x0 + 3, 418, x0 + 9, 438, 2))),
    *screw(446, 477, 10, P7[1], P7[0]), *screw(221, 505, 10, P7[1], P7[0]), *screw(552, 316, 10, P7[1], P7[0]),
    # Hinge between the folding butt and the chassis.
    line(P7[0], "655,280 655,356", 4),
    # Grip: a separate piece with a stippled panel.
    poly(P7[1], "700,357 832,357 832,452 814,462 806,640 680,640 720,440 700,390"), poly(P7[2], "738,470 798,462 790,600 722,600"),
    # Aluminum trigger housing and magazine well below the shell.
    poly(P7[1], "832,357 1260,357 1260,470 832,470"), line(P7[0], "1022,366 1022,428", 4), poly(P7[3], "1008,408 1018,413 996,462 978,458"),
    # The shell: its side and the face that turns under.
    poly(P7[3], "655,352 712,346 800,280 860,262 2140,262 2140,350 1252,350 1200,337 740,337"),
    poly(P7[2], "672,358 734,334 1204,334 1256,348 2112,346 2108,380 1246,380 1196,358"),
    # Notch for the bolt handle, shell screws, M-LOK slots.
    poly(P7[0], "919,262 971,262 971,322 919,322"),
    *(x for sx in (778, 905, 986, 1394) for x in screw(sx, 306, 10, P7[1], P7[0])),
    *(x for sx in range(1470, 2000, 128) for x in (box(P7[0], sx, 298, sx + 77, 315, 8), box(P7[1], sx + 5, 304, sx + 72, 315, 5))),
]

ARCH = ["#17181a", "#1f2022", "#282a2c", "#333538", "#3b3d40"]
ARCHANGEL = [
    # Rubber pad, sliding butt, cheekpiece.
    box(ARCH[1], 20, 230, 72, 640), line(ARCH[0], "72,230 72,640", 4),
    poly(ARCH[2], "72,506 210,506 224,520 246,520 262,506 330,506 300,620 72,620"), line(ARCH[1], "72,504 210,504 222,519 248,519 262,504 610,504", 4),
    poly(ARCH[4], "262,270 660,270 600,340 556,400 462,400 386,457 222,457 222,408 140,408 140,300 250,300"),
    line(ARCH[1], "140,300 140,408 222,408 222,457 386,457 462,400 556,400", 4),
    # Thumbwheels for height and length.
    *(x for y in range(394, 478, 14) for x in (box(ARCH[0], 136, y, 160, y + 14), box(ARCH[2], 139, y + 3, 157, y + 9, 2))),
    *(x for x0 in range(385, 468, 14) for x in (box(ARCH[0], x0, 502, x0 + 14, 526), box(ARCH[2], x0 + 3, 504, x0 + 9, 524, 2))),
    # The hollow for the thumb, the grip cap.
    poly(ARCH[2], "566,352 582,398 612,434 646,446 680,430 716,386 752,346 776,352 762,400 738,444 700,486 650,508 606,508 578,474 556,410"),
    poly(ARCH[2], "540,560 748,588 780,600 780,640 540,602"), line(ARCH[1], "540,560 748,588", 4),
    # Trigger guard and magazine well.
    poly(ARCH[2], "895,376 1322,376 1322,480 895,480"), poly(ARCH[1], "1042,376 1060,376 1060,480 1042,480"), box(ARCH[1], 1060, 440, 1322, 446),
    # Fore-end: the raised side panel and the ledge the hand rests on.
    poly(ARCH[4], "826,322 960,276 2114,284 2132,314 1470,322 1424,362 880,364 828,338"),
    line(ARCH[2], "2132,314 1470,322 1424,362 880,364 828,338 826,322 960,276 2114,284", 4),
    # Cuts for the bolt handle and the ejection port.
    box(ARCH[0], 962, 230, 1010, 308, 8), box(ARCH[0], 1104, 230, 1285, 264, 5),
]

# The machined mount: base bar, two rings of a 30 mm tube with their caps and screws.
RING = lambda x: [box(STEEL[3], x - 60, 90, x + 60, 126), line(STEEL[0], "%d,126 %d,126" % (x - 60, x + 60), 3), *screw(x, 112, 7, STEEL[1], STEEL[0])]
MOUNT = [box(STEEL[3], 960, 194, 1360, 218), box(STEEL[1], 960, 218, 1360, 230), *RING(1032), *RING(1287), *screw(985, 206, 7, STEEL[1], STEEL[0]),
         *screw(1334, 206, 7, STEEL[1], STEEL[0])]
INLINE = [box(STEEL[2], 1670, 180, 2140, 211), line(STEEL[1], "1670,211 2140,211", 3), box(STEEL[2], 1700, 269, 2140, 290),
          *(x for sx in (1812, 1909, 2006) for x in (box(STEEL[1], sx - 34, 232, sx + 34, 254, 11), box(STEEL[2], sx - 28, 239, sx + 28, 254, 8)))]

# Leupold Mark 4 6.5-20x50 in the manner of the Vudu: one tone per turned section.
RIDGE = lambda y, h: poly(GLASS[1], [(758, y + h / 2), (782, y + h * .12), (804, y), (804, y + h)])
SCOPE = [
    box(GLASS[2], 748, 87, 757, 185, 2), box(GLASS[1], 756, 90, 762, 182), box(GLASS[3], 761, 87, 806, 185), *(RIDGE(y, h) for y, h in
        ((90, 7), (103, 11), (120, 14), (140, 14), (159, 11), (174, 7))),
    poly(GLASS[2], "806,87 864,94 864,178 806,185"), box(GLASS[3], 863, 91, 873, 181, 1), box(GLASS[1], 872, 99, 881, 173),
    # Power ring with its fin and numbers.
    poly(GLASS[3], "879,98 884,95 919,95 924,98 924,174 919,177 884,177 879,174"), box(GLASS[4], 890, 82, 914, 97, 2),
    *(box(GLASS[1], 882, y, 921, y + h) for y, h in ((102, 4), (112, 6), (124, 7), (149, 7), (162, 6), (170, 3))), box(GLASS[5], 899, 134, 902, 144),
    # Tube, turret housing.
    box(GLASS[3], 924, 99, 1387, 173), box(GLASS[1], 924, 99, 928, 173),
    poly(GLASS[2], "1097,99 1106,90 1190,90 1199,99 1199,170 1194,176 1102,176 1097,170"),
    # Elevation turret: skirt with the scale, neck, fluted cap.
    poly(GLASS[3], "1111,60 1184,60 1187,91 1108,91"), *(box(GLASS[5], x, 80 - (6 if k % 4 == 0 else 0), x + 2, 88) for k, x in enumerate(range(1114, 1182, 8))),
    box(GLASS[1], 1115, 37, 1181, 61), poly(GLASS[3], "1106,22 1110,17 1186,17 1190,22 1190,34 1186,38 1110,38 1106,34"),
    *(poly(GLASS[1], [(x, 37), (x + 2, 28), (x + 8, 20), (x + 9, 37)]) for x in (1110, 1123, 1137, 1151, 1165, 1177)),
    # Side focus and windage knob facing the viewer.
    dot(GLASS[4], 1148, 134, 41), dot(GLASS[2], 1148, 134, 32), line(GLASS[0], "1137,143 1159,125", 7),
    # Objective bell and its lens ring.
    poly(GLASS[2], "1386,99 1590,66 1590,206 1386,173"), box(GLASS[3], 1590, 66, 1691, 206, 2), box(GLASS[1], 1666, 66, 1671, 206),
]

# KAC PRS QDC 7.62: locking collar with cut pockets, tube, chamfered cap. Drawn 300 px behind its place.
SUPPRESSOR = [
    poly(CAN[1], "2214,214 2222,206 2222,292 2214,284"), box(CAN[3], 2221, 196, 2300, 302, 3),
    *(pocket(CAN[1], 2236, y, 50, h) for y, h in ((199, 7), (212, 23), (242, 29), (277, 14), (295, 4))),
    box(CAN[1], 2299, 206, 2347, 292), box(CAN[0], 2299, 206, 2304, 292), box(CAN[2], 2345, 204, 2747, 294, 2),
    # Weld seams of the tube, wrench cuts at the front.
    box(CAN[1], 2372, 204, 2376, 294), box(CAN[1], 2700, 204, 2704, 294), *(pocket(CAN[0], 2714, y, 22, h) for y, h in ((208, 9), (232, 14), (258, 14), (281, 9))),
    poly(CAN[1], "2746,204 2756,208 2768,224 2774,240 2774,258 2768,274 2756,290 2746,294"),
]
FLASH_HIDER = [
    box(STEEL[1], 2494, 215, 2520, 283, 2), box(STEEL[2], 2515, 212, 2548, 286, 3), box(STEEL[1], 2524, 207, 2532, 214, 2),
    *(box(STEEL[1], 2518, y, 2545, y + h, 3) for y, h in ((219, 9), (242, 14), (269, 9))), poly(STEEL[2], "2547,218 2644,219 2678,221 2678,277 2644,279 2547,280"),
    *(poly(STEEL[0], [(2562, y + h / 2), (2572, y), (2678, y), (2678, y + h), (2572, y + h)]) for y, h in ((229, 7), (246, 9), (265, 7))),
]

# Harris S-BRM 6-9 in. bipod, folded forward. The near leg and its spring turn on their own pivots (build_defs.py); each is one picture.
# Behind the leg: cradle that clamps to the sling stud, cant block, tension knob.
BIPOD_FAR = [
    box(STEEL[1], 1742, 362, 1757, 371, 2), box(STEEL[1], 1838, 362, 1853, 371, 2), poly(STEEL[2], "1694,375 1700,369 1871,369 1878,375 1878,387 1694,387"),
    poly(STEEL[1], "1706,387 1712,381 1740,376 1826,376 1858,381 1866,387"),
    box(STEEL[1], 1768, 386, 1789, 396), poly(STEEL[1], "1682,391 1688,388 1856,394 1857,413 1840,424 1700,424 1682,410"), poly(STEEL[2], "1682,391 1688,388 1856,394 1856,403 1682,399"),
    box(STEEL[0], 1690, 420, 1797, 446, 4), poly(STEEL[1], "1764,429 1797,434 1797,446 1764,446"),
    # Tension knob under the block.
    poly(STEEL[0], "1812,424 1826,424 1816,490 1804,488"), poly(STEEL[2], "1790,481 1832,487 1831,498 1789,492"),
    *(line(STEEL[0], "%d,%.1f %d,%.1f" % (x, 484 + (x - 1790) * .143, x - 1, 490 + (x - 1790) * .143), 2.5) for x in range(1796, 1831, 7)),
]
# The leg: pivot sleeve, tube with the notched extension inside it, release button, rubber foot, strap for the spring.
BIPOD_LEG = [
    box(STEEL[3], 1986, 445, 2014, 476), *(box(STEEL[1], x, 445, x + 5, 452) for x in (1990, 2001)),
    box(STEEL[3], 1792, 444, 1945, 476), box(STEEL[2], 1792, 468, 1945, 476), box(STEEL[1], 1812, 454, 1862, 462, 4), box(STEEL[1], 1906, 454, 1932, 462, 4),
    box(STEEL[2], 1694, 440, 1796, 477, 5), box(STEEL[1], 1790, 440, 1796, 477),
    # Extension catch.
    line(STEEL[3], "1945,428 1945,417 1962,417 1962,428", 5), box(STEEL[1], 1944, 425, 1986, 446, 3), box(STEEL[2], 1950, 430, 1978, 440, 3),
    box(STEEL[2], 1944, 441, 1989, 480, 2), box(STEEL[1], 1940, 420, 1945, 486, 1), *screw(1966, 461, 7, STEEL[1], STEEL[0]),
    # Rubber foot.
    box(POLYMER[1], 2010, 436, 2062, 489, 3), *(box(POLYMER[0], x, 436, x + 5, 489) for x in (2020, 2033, 2046)),
    poly(POLYMER[2], "2059,430 2065,423 2084,448 2084,478 2065,503 2059,496"), poly(POLYMER[1], "2059,430 2065,423 2065,503 2059,496"),
    # Strap the spring hooks into.
    poly(STEEL[4], "1872,424 1876,419 1884,420 1888,428 1900,479 1896,485 1890,481 1877,432"), dot(STEEL[1], 1880, 427, 3.5),
]
# In front of the leg's root: the pressed side plate the leg turns in, with its hinge bolt, the horn that carries the spring, the cant lever.
BIPOD_PLATE = [
    poly(STEEL[3], "1618,402 1622,394 1636,398 1650,412 1676,420 1676,470 1661,461 1638,444 1625,428"), line(STEEL[1], "1622,408 1629,428 1641,443 1664,460", 3),
    box(STEEL[2], 1647, 486, 1670, 505, 3), dot(STEEL[0], 1656, 495, 5),
    poly(STEEL[4], "1674,422 1764,428 1764,440 1761,456 1754,472 1741,484 1724,493 1690,497 1674,502"),
    poly(STEEL[2], "1664,421 1676,421 1676,500 1674,515 1666,515 1664,500"),
    line(STEEL[3], "1679,500 1680,510 1686,516 1711,517", 5), dot(STEEL[2], 1706.5, 446.5, 13), *screw(1706.5, 446.5, 9.5, STEEL[4], STEEL[0]),
    dot(STEEL[2], 1744, 446, 4), dot(STEEL[2], 1690, 482, 4),
]
# Coil spring from the horn to the strap: wound tightly, an eye at each end.
AXIS = lambda t, off: (1650 + 210 * t - 0.066 * off, 411.5 + 14 * t + off)
BIPOD_SPRING = [
    line(STEEL[4], "1629,399 1640,408 1653,412", 5), line(STEEL[4], "1858,424 1868,432 1878,431 1881,425", 5),
    poly(STEEL[1], [AXIS(0, -10), AXIS(1, -10), AXIS(1, 10), AXIS(0, 10)]),
    *(poly(STEEL[4], [AXIS(k / 21, -11), AXIS((k + .55) / 21, -11), AXIS((k + .95) / 21, 11), AXIS((k + .4) / 21, 11)]) for k in range(21)),
    dot(STEEL[4], 1627.5, 398.5, 9), dot(STEEL[1], 1627.5, 398.5, 4.5),
]

PARTS = {
    "brake": [poly(STEEL[2], "2497,221 2512,215 2616,215 2622,221 2622,277 2616,283 2512,283 2497,277"),
              *(box(STEEL[0], x, 225, x + 15, 273, 4) for x in (2530, 2560, 2590)), box(STEEL[1], 2497, 221, 2512, 277)],
    "flash_hider": FLASH_HIDER,
    "suppressor": SUPPRESSOR,
    "scope_65_20": SCOPE,
    "bipod_far": BIPOD_FAR, "bipod_leg": BIPOD_LEG, "bipod_plate": BIPOD_PLATE, "bipod_spring": BIPOD_SPRING,
    # Steel well around the box magazine and the lever that lets it go.
    "magazine_well": [box(STEEL[1], 1022, 330, 1264, 386, 3), box(STEEL[2], 1022, 330, 1264, 340), poly(STEEL[3], "1004,376 1022,372 1022,402 1010,410 1002,400")],
    "magazine_ai_5": ai_magazine(446),
    "magazine_ai_10": ai_magazine(566),
    "bolt_knob": [poly(STEEL[2], "914,296 940,296 948,310 950,352 940,372 914,372 904,352 906,310"), box(STEEL[1], 906, 322, 949, 328),
                  box(STEEL[1], 905, 336, 950, 342), box(STEEL[1], 906, 350, 949, 356)],
    "bolt_knob_lifted": [poly(STEEL[2], "922,82 948,82 958,102 956,144 948,158 922,158 914,144 912,102"), box(STEEL[1], 913, 98, 957, 104),
                         box(STEEL[1], 913, 112, 957, 118), box(STEEL[1], 914, 126, 956, 132)],
}
FACES = {"stock_aics": AICS, "stock_pro700": PRO700, "stock_archangel": ARCHANGEL, "scope_mount": MOUNT, "inline_mount": INLINE}

if __name__ == "__main__":
    with open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "traced.json"), encoding="utf-8") as f:
        traced = json.load(f)
    # The thread protector stays on the short barrel until a muzzle device covers it.
    traced["barrel_20"] += traced.pop("thread_protector")
    for name, faces in FACES.items():
        outline, = traced[name]
        traced[name] = inside(name, outline, faces)
    export("M700", {**PARTS, **traced})
    wood = {"#683f2e": OLIVE_DARK, "#925e48": OLIVE, "#3c3e41": POLYMER[2], "#313335": POLYMER[1]}
    recolor("M700", "stock", "stock_fiberglass", wood)
    recolor("M700", "stock_far", "stock_fiberglass_far", {"#683f2e": "#3b3d2b", "#764a37": OLIVE_DARK, "#5c3a29": "#30321f", "#845440": "#4f523b"})
    recolor("M700", "trigger", "trigger_adjustable", {"#27282a": "#6b7077"})
