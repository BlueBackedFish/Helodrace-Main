"""Henry rifle drawn from the M1873: the 1873 is a Henry with a steel frame, a loading gate, a dust cover and a wooden forend.

    PYTHONUTF8=1 python3 -P ArtSource/HenryVector/make_henry.py      # wog/henry_traced.svg + anim_spec.json
    PYTHONUTF8=1 python3 -P ArtSource/LegacyGraph/legacy_anim.py art Henry
    PYTHONUTF8=1 python3 -P ArtSource/HenryVector/build_defs.py

From the finished M1873 drawing (ArtSource/WinM1873Vector/wog/winm1873_traced.svg):
- the gate, dust cover, forend, its cap and the magazine band are left out, and the side plate runs on over the gate's place;
- the side plate reaches forward to the barrel; frame, plates and buttplate are brass, barrel and tube browned, and lever,
  hammer and bolt stay dark steel;
- everything behind the frame's front end is 0.951 as large, for the Henry's 110.5 cm with the same 24-inch barrel;
- the loading sleeve at the muzzle and the follower's brass tab under the tube are added.
"""
import copy
import json
import os
import re
import xml.etree.ElementTree as ET

HERE = os.path.dirname(os.path.abspath(__file__))
SRC = os.path.join(HERE, "..", "WinM1873Vector")
SVG, INK = "http://www.w3.org/2000/svg", "http://www.inkscape.org/namespaces/inkscape"
LABEL = "{%s}label" % INK
PX = 24.04592
LENGTH = 110.5          # cm, 43.5 in
BORE, FRONT = 161.0, 1407.0
OLD = 113.14
SHIFT = (OLD - LENGTH) * PX
SCALE = (FRONT - 100 - SHIFT) / (FRONT - 100)
MUZZLE = 100 + LENGTH * PX
SLEEVE = MUZZLE - 5 * 2.54 * PX

# browned steel, from the earlier Henry drawing: barrel side, its edge facets and the sights, tube, seams
BROWN, BROWN_EDGE, BROWN_TUBE, SEAM = "#4b2d1a", "#3a2214", "#271308", "#150a04"
# the plate over the M1873's gate and on to the frame's front end, a border's width inside the frame's lower edge
PLATE = [(1068, 188), (1235, 188), (1235, 150), (1404, 150), (1404, 156.5), (1407, 157.5), (1407, 229), (1377, 231), (1358, 239),
         (1342, 254.5), (1200, 254.5), (1200, 242), (1068, 242)]
LIGHT, MID, DARK = "#e2a656", "#c5905a", "#a57547"
DROP = {
    "barrel_inner": {"magazine_band", "magazine_tube_bearing_pin", "protection_running_bearing"},
    "barrel": {"magazine_band", "magazine_tube_bearing_pin", "protection_running_bearing"},
    "magazine": {"magazine_cap", "pCylinder6"},
    "receiver_inner": {"protection_running", "Mesh74", "protection_running_screw", "side_plate_screw"},
    "receiver": {"protection_running", "Mesh73", "Mesh43", "sprin_cover1", "side_plate_screw"},
}
FRONT_ROLES = ("barrel_inner", "barrel", "magazine")
FILL = {("receiver", "side_plate_right"): LIGHT, ("receiver", "lower_tang"): DARK, ("stock", "buttplate"): MID}


def place(x, y, front):
    return (x - SHIFT, y) if front else (FRONT - SHIFT + (x - FRONT) * SCALE, BORE + (y - BORE) * SCALE)


def move_path(d, front):
    k = 1 if front else SCALE
    out = []
    for cmd, args in re.findall(r"([A-Za-z])([^A-Za-z]*)", d):
        v = [float(n) for n in re.findall(r"-?\d*\.?\d+", args)]
        if cmd in "ML":
            out.append(cmd + "%.2f,%.2f" % place(v[0], v[1], front))
        elif cmd == "A":
            out.append("A%.2f,%.2f 0 %d %d %.2f,%.2f" % ((v[0] * k, v[1] * k, v[3], v[4]) + place(v[5], v[6], front)))
        elif cmd == "Z":
            out.append("Z")
        else:
            raise ValueError(cmd)
    return " ".join(out)


def rect(x0, y0, x1, y1):
    return "M%.2f,%.2f L%.2f,%.2f L%.2f,%.2f L%.2f,%.2f Z" % (x0, y0, x1, y0, x1, y1, x0, y1)


def main():
    for p, u in (("", SVG), ("inkscape", INK), ("sodipodi", "http://sodipodi.sourceforge.net/DTD/sodipodi-0.dtd")):
        ET.register_namespace(p, u)
    tree = ET.parse(os.path.join(SRC, "wog", "winm1873_traced.svg"))
    root = tree.getroot()
    for ln in root.iter("{%s}line" % SVG):
        x = {"CHAMBER_X": 1354.72 - SHIFT, "MUZZLE_X": MUZZLE}.get(ln.get(LABEL))
        if x:
            ln.set("x1", "%.2f" % x), ln.set("x2", "%.2f" % x)
    groups, shapes, n = {}, {}, 0
    parents = {c: q for q in root.iter() for c in q}
    for g in list(parents):
        lab = g.get(LABEL) or ""
        if not lab.startswith("g_winm1873_"):
            continue
        role = lab[len("g_winm1873_"):]
        if role == "forend":
            parents[g].remove(g)
            continue
        g.set(LABEL, "g_henry_" + role), g.set("id", "g_henry_" + role)
        for sub in list(g):
            obj = sub.get(LABEL)
            if obj in DROP.get(role, ()):
                g.remove(sub)
                continue
            sub.set("id", sub.get("id").replace("winm1873", "henry"))
            front = role in FRONT_ROLES
            for e in sub:
                e.set("id", e.get("id").replace("winm1873", "henry"))
                if e.get("d"):
                    e.set("d", move_path(e.get("d"), front))
                else:
                    x, y = place(float(e.get("cx")), float(e.get("cy")), front)
                    e.set("cx", "%.2f" % x), e.set("cy", "%.2f" % y)
                    e.set("r", "%.2f" % (float(e.get("r")) * (1 if front else SCALE)))
                fill = FILL.get((role, obj))
                if role == "receiver" and obj.startswith("frame"):
                    fill = MID
                elif role == "receiver" and obj in ("finger_lever_screw", "Mesh60"):
                    fill = DARK
                elif role == "receiver_inner" and not obj.startswith("liver_latch"):
                    fill = MID          # a sliver of the far wall must not read as a dark line
                elif front:
                    fill = BROWN if obj == "barrel z 0.7..1.1" else BROWN_TUBE if role == "magazine" else BROWN_EDGE
                if fill:
                    e.set("style", re.sub(r"fill:#\w+", "fill:" + fill, e.get("style")))
        extra = {"magazine": [("sleeve_tube", rect(SLEEVE, 184, MUZZLE - 3, 223.5), BROWN_EDGE),
                              ("sleeve_seam", rect(SLEEVE - 4, 184, SLEEVE, 223.5), SEAM),
                              ("follower_tab", rect(SLEEVE - 62, 216, SLEEVE - 40, 236), MID)],
                 "barrel_inner": [("tube_seam", rect(1354 - SHIFT, 176, MUZZLE - 3, 192), BROWN_EDGE)],
                 "receiver": [("side_plate_front", move_path("M" + " L".join("%g,%g" % p for p in PLATE) + " Z", False), LIGHT)],
                 "barrel": [("sleeve_seam", rect(SLEEVE - 4, 134.5, SLEEVE, 187), SEAM)]}.get(role, [])
        for name, d, fill in extra:
            sub = ET.SubElement(g, "{%s}g" % SVG, {"id": "henry_%s__%s" % (role, name), LABEL: name})
            ET.SubElement(sub, "{%s}path" % SVG, {"id": "henry_%s__%s_0" % (role, name), "d": d,
                                                  "style": "fill:%s;fill-rule:evenodd;stroke:none" % fill})
        for sub in g:
            groups.setdefault(role, []).append(n)
            shapes[str(n)] = "g_henry_%s/%s" % (role, sub.get(LABEL))
            n += 1
    os.makedirs(os.path.join(HERE, "wog"), exist_ok=True)
    tree.write(os.path.join(HERE, "wog", "henry_traced.svg"), xml_declaration=True, encoding="utf-8")

    with open(os.path.join(SRC, "wog", "winm1873_traced_dimensions.json"), encoding="utf-8") as f:
        dims = json.loads(f.read().replace("winm1873", "henry"))
    dims["family"] = "Henry"
    dims["datums"]["MUZZLE_X"]["cm"] = LENGTH
    dims["datums"]["CHAMBER_X"]["cm"] = round((1354.72 - SHIFT - 100) / PX, 2)
    with open(os.path.join(HERE, "wog", "henry_traced_dimensions.json"), "w", encoding="utf-8") as f:
        json.dump(dims, f, indent=2)

    with open(os.path.join(SRC, "anim_spec.json"), encoding="utf-8") as f:
        base = json.load(f)
    with open(os.path.join(HERE, "anim_spec.json"), encoding="utf-8") as f:
        old = json.load(f)
    spec = copy.deepcopy(base)
    for k in ("family", "weapon", "def_file", "out_dir", "mass_kg", "magazine_kg", "gunfire", "text", "rounds"):
        spec[k] = old[k]
    spec["travel_cm"] = round(base["travel_cm"] * SCALE, 2)
    spec["travel_source"] = "the M1873 drawing's run at the Henry's scale"
    spec["wog"] = {"svg": "ArtSource/HenryVector/wog/henry_traced.svg", "dims": "ArtSource/HenryVector/wog/henry_traced_dimensions.json",
                   "model": base["wog"]["model"], "note": "the M1873 drawing changed by make_henry.py"}
    spec["length_cm"], spec["length_source"] = LENGTH, "Henry rifle of 1860 published overall length, 43.5 in"
    spec["span_kra"] = [100, round(MUZZLE, 1)]
    at = lambda p, front=False: [round(v, 1) for v in place(p[0], p[1], front)]
    spec["points_kra"] = {k: at(v) for k, v in base["points_kra"].items()}
    spec["points_kra"].update(muzzle=[round(MUZZLE, 1), BORE], magwell=at([1410, 204], True), top_round=at([1410, 204], True),
                              support_hand=[1826, 200], load=[2621.6, 204])
    # draw order keeps the frame's chamberLayer and loadRoundLayer (2.5) behind bolt, tube and frame
    spec["order"] = ["receiver_inner", "hammer", "bolt", "trigger", "lever", "barrel", "magazine", "body"]
    spec["parts"] = {}
    for name in spec["order"][:-1]:
        p = copy.deepcopy(base["parts"][name])
        p["shapes"] = sorted(groups[name] + (groups["barrel_inner"] if name == "barrel" else []))
        if "pivot_kra" in p:
            p["pivot_kra"] = at(p["pivot_kra"])
        spec["parts"][name] = p
    keys = ["g_henry_" + p for p in spec["order"]]
    spec["allowGaps"] = [[a, b] for i, a in enumerate(keys) for b in keys[i + 1:]]
    spec["drop"] = {}
    spec["auto"] = {"tool": "make_henry.py", "shapes": shapes}
    with open(os.path.join(HERE, "anim_spec.json"), "w", encoding="utf-8", newline="\n") as f:
        json.dump(spec, f, indent=2, ensure_ascii=False)
        f.write("\n")
    print("scale %.4f" % SCALE, spec["points_kra"])


if __name__ == "__main__":
    main()
