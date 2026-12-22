"""Paint the traced M1897 (wog/m1897_traced.svg) by part instead of by depth step.

Run after wog_trace.py and before ``legacy_anim.py art M1897``; running it again changes nothing.

    python3 -P ArtSource/M1897Vector/paint.py
"""
import os
import re
import sys
import xml.etree.ElementTree as ET

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, "..", "LegacyGraph"))
from svg_compose import flat, register  # noqa: E402
from svg_extract import label, q  # noqa: E402

SVG = os.path.join(HERE, "wog", "m1897_traced.svg")
METAL = ["#1a1c1f", "#212428", "#2a2d32", "#34373d", "#3e4249", "#4b5057"]   # wog_map.json, far to near
NEAR = ("0.3..0.7", "0.7..1.1", "1.1..1.5")
LEVELS = {
    # a cylinder is one tone over its whole length
    "barrel": {**{"barrel_trench_gun z " + z: 3 for z in NEAR},
               # the heat shield and the bayonet adapter's web under it
               **{"shroud z " + z: 4 for z in NEAR},
               "ajusting_sleeve2": 4, "barrel_extension": 5, "ajust_sleeve_lock": 4},
    "barrel_inner": {"shroud z -0.9..-0.5": 4, "ring": 5},
    # flat milled walls; the far wall's edge that shows over the near one belongs to the same face
    # the carrier swings out below the receiver, so it is not left in the dark
    "receiver_inner": {"receiver z -1.9..-1.7": 4, "receiver z -1.3..-0.9": 4, "receiver z -1.7..-1.3": 4},
    "receiver": {**{"receiver z 1.1..1.5": 4, "receiver z 1.5..1.9": 4}, "carrier": 2, "shell_guide": 3},
    "trigger_group": {"trigger_guard": 3},
    "forend": {"act_slde_slv_scrw_cap": 4},
    "magazine": {"mag_end_cap": 4},
}
# drawn over an object: shadow behind the shield's holes, and the inside of the receiver behind the ejection port
SHADOWS = [("barrel", "shroud z 0.3..0.7", "holes", "M1717,57.5 H2428 V100 H1717 Z", 1, 0),
           ("receiver_inner", "receiver z -1.7..-1.3", "port", "M1137,57 H1340 V190 H1137 Z", 0, None),
           # the bolt: a round top, and the flat rail under it as bright as the front lug
           ("bolt", "breechbolt", "top", "M1108.50,57.00 L1323.00,57.00 L1326.75,59.00 L1332.25,60.25 L1340.50,60.50 "
            "L1341.50,61.50 L1341.50,79 L1078.12,79 L1078.00,77.00 L1080.75,73.50 L1100.75,61.50 L1104.25,59.75 "
            "L1107.25,59.75 L1107.25,58.25 Z", 3, None),
           # the pin hole in the carrier's front lug is blind
           ("receiver", "carrier", "hole", "M1314,123 H1326 V135 H1314 Z", 1, 0)]
DIMPLE = re.compile(r"M2019\.\d+,7\d\.\d+[^M]*|M20(?:19|2[0-4])\.\d+,7[2-5]\.\d+[^M]*")   # a dent in the shield, not a hole


def main():
    register()
    tree = ET.parse(SVG)
    groups = traced_objects(tree)
    for part, objects in LEVELS.items():
        for name, level in objects.items():
            flat([groups[part, name]], METAL[level])
            for c in groups[part, name].iter(q("circle")):
                c.set("style", re.sub(r"fill:#[0-9a-fA-F]{6}", "fill:" + METAL[level], c.get("style")))
    for path in groups["barrel", "shroud z 0.7..1.1"]:
        path.set("d", DIMPLE.sub("", path.get("d")).strip())
    for part, name, sid, d, level, index in SHADOWS:
        g = groups[part, name]
        sid = "%s_%s" % (g.get("id"), sid)
        for old in [e for e in g if e.get("id") == sid]:
            g.remove(old)
        e = ET.Element(q("path"), {"id": sid, "d": d, "style": "fill:%s;fill-rule:evenodd;stroke:none" % METAL[level]})
        g.insert(len(g) if index is None else index, e)
    ET.indent(tree, space="  ")
    tree.write(SVG, xml_declaration=True, encoding="utf-8")


def traced_objects(tree):
    """{(part, object): element} of the traced drawing."""
    return {(label(p)[len("g_m1897_"):], label(o)): o for p in tree.getroot().iter(q("g"))
            if (label(p) or "").startswith("g_m1897_") for o in p}


if __name__ == "__main__":
    main()
