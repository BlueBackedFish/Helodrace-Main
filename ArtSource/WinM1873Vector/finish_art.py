"""Hand corrections to the traced drawing, then anim_spec.json. Run after each wog_auto.py build.

    python3 -P ArtSource/WinM1873Vector/finish_art.py <build work dir>

- frame: the traced depth layers of its flat side in one tone (they read as contour lines);
- barrel one step under the frame it is screwed into, the magazine tube one step under the barrel;
- buttplate in one tone (its curved face came out in six slivers); pin-hole specks in the side plate filled.
"""
import json
import os
import re
import sys
import xml.etree.ElementTree as ET

HERE = os.path.dirname(os.path.abspath(__file__))
SVG = "http://www.w3.org/2000/svg"
INK = "http://www.inkscape.org/namespaces/inkscape"
LABEL = "{%s}label" % INK
TONES = {   # (group, object) -> flat colour
    ("receiver", "frame z 0.5..0.9"): "#3e4249",
    ("receiver", "frame z 0.9..1.3"): "#3e4249",
    ("barrel", "barrel z 0.7..1.1"): "#34373d",
    ("barrel", "barrel z 0.3..0.7"): "#2a2d32",
    ("magazine", "magazine_tube"): "#212428",
    ("magazine", "magazine_cap"): "#1a1c1f",
    ("magazine", "pCylinder6"): "#1a1c1f",
    ("stock", "buttplate"): "#3e4249",
    ("barrel", "rear"): "#2a2d32",
}
DROP = ("receiver/side_plate_screw", "forend/Mesh53", "receiver_inner/side_plate_screw", "forend/Mesh54")   # screw tips, 3 px dots
PX = 24.04592
BORE_UP, BREECH_F = 19.785, 1.69    # model cm: bore height, barrel's rear end


def boxes(d):
    """Sub-paths of an absolute path with their boxes."""
    for sub in re.findall(r"M[^M]*", d):
        ends = re.sub(r"A[^A-Z]*", lambda m: " " + " ".join(re.findall(r"-?\d*\.?\d+", m.group())[-2:]) + " ", sub)   # an arc counts by its end point
        n = [float(v) for v in re.findall(r"-?\d*\.?\d+", ends)]
        yield sub, (max(n[0::2]) - min(n[0::2]) if len(n) > 3 else 99, max(n[1::2]) - min(n[1::2]) if len(n) > 3 else 99)


def main(work):
    for p, u in (("", SVG), ("inkscape", INK), ("sodipodi", "http://sodipodi.sourceforge.net/DTD/sodipodi-0.dtd")):
        ET.register_namespace(p, u)
    tree = ET.parse(os.path.join(work, "winm1873.svg"))
    groups, n, shapes = {}, 0, {}
    for g in tree.getroot().iter("{%s}g" % SVG):
        lab = g.get(LABEL) or ""
        if not lab.startswith("g_winm1873_"):
            continue
        role = lab[len("g_winm1873_"):]
        for sub in g.findall("{%s}g" % SVG):
            obj = sub.get(LABEL)
            for e in sub:
                if (role, obj) in TONES:
                    e.set("style", re.sub(r"fill:#\w+", "fill:" + TONES[(role, obj)], e.get("style")))
                if e.get("d") and (role, obj) in (("receiver", "side_plate_right"), ("receiver", "frame z 0.9..1.3"), ("forend", "Mesh35")):
                    e.set("d", " ".join(s.strip() for s, (w, h) in boxes(e.get("d")) if w > 7 or h > 7))
            groups.setdefault(role, []).append(n)
            shapes[str(n)] = "%s/%s" % (lab, obj)
            n += 1
    os.makedirs(os.path.join(HERE, "wog"), exist_ok=True)
    tree.write(os.path.join(HERE, "wog", "winm1873_traced.svg"), xml_declaration=True, encoding="utf-8")
    with open(os.path.join(work, "dimensions.json"), encoding="utf-8") as f:
        wd = json.load(f)
    with open(os.path.join(HERE, "wog", "winm1873_traced_dimensions.json"), "w", encoding="utf-8") as f:
        json.dump(wd, f, indent=2)
    bore, length = wd["datums"]["BORE_Y"], wd["datums"]["MUZZLE_X"]["cm"]
    chamber = 100 + wd["datums"]["CHAMBER_X"]["cm"] * PX
    at = lambda fwd, up: [round(chamber + (fwd - BREECH_F) * PX, 1), round(bore - (up - BORE_UP) * PX, 1)]

    moving = {
        "bolt": {"motion": "BoltCarrier"},
        "hammer": {"motion": "Hammer", "pivot_kra": at(-14.765, 16.19)},
        "trigger": {"motion": "Trigger", "pivot_kra": at(-14.435, 14.745)},
        "lever": {"motion": "Lever", "pivot_kra": at(-9.515, 14.55), "swing": -57},
        "magazine": {"fixed": True},
    }
    order = ["magazine", "barrel", "receiver_inner", "forend", "lever", "hammer", "bolt", "trigger", "body"]
    parts = {}
    for name in order[:-1]:
        shp = groups[name] + (groups.get("barrel_inner", []) if name == "barrel" else [])
        parts[name] = dict(moving.get(name, {}), shapes=sorted(shp))
    # the rest (receiver and stock) is the body
    keys = ["g_winm1873_" + p for p in order]
    spec = {
        "family": "WinM1873", "weapon": "HD_Gun_WinM1873_Weapon",
        "def_file": "Defs/WildWest/Items/Weapons_WildWest.xml", "out_dir": "Defs/WildWest/ModularGraph",
        "kind": "rifle", "action": "lever", "open_to_load": False, "burst": 1, "auto_shots": 1, "capacity": 15,
        "mass_kg": 4.1, "magazine_kg": 0.25,
        "travel_cm": 4.7,
        "travel_source": "WOG model links: the rear link (3.22 cm) turned straight down by the lever draws the 3.98 cm front link "
                         "and the bolt back 4.7-5 cm, which clears the carrier block (its rear 4.65 cm behind the bolt face)",
        "gunfire": {"cartridge": "HDG_Cartridge_4440_BlackPowder", "barrelInches": "24", "selfLoading": "false"},
        "rounds": [{"projectile": "HD_Bullet_4440_Proj", "tex": "Weapons/WildWest/Ammo/HD_Bullet_4440"}],
        "text": {
            "weapon_label": "Frontier Arms M1873", "body_label": "Frontier Arms M1873",
            "body_desc": "The Frontier Arms M1873 in its rifle pattern: a steel receiver holding a toggle-link lever action under a "
                         "sliding dust cover, a loading gate in the right side, a 24-inch octagonal barrel, a walnut forend with a "
                         "steel cap and a crescent buttplate.",
            "mag_label": "Frontier Arms M1873 magazine tube",
            "mag_desc": "A fifteen-round tube under the barrel, filled through the gate in the side of the receiver. A brass "
                        "block lifts each round from the tube to the chamber.",
            "ko_weapon_label": "프론티어 암즈 M1873", "ko_body_label": "프론티어 암즈 M1873",
            "ko_body_desc": "소총 사양의 프론티어 암즈 M1873입니다. 미닫이식 먼지 덮개 아래에 토글 링크식 레버 기관을 담은 강철 기관부, 오른쪽 면의 장전구, "
                            "24인치 팔각 총열, 강철 마개를 끼운 호두나무 앞총대, 초승달 모양 개머리판 덮개로 이루어져 있습니다.",
            "ko_mag_label": "프론티어 암즈 M1873 관형 탄창",
            "ko_mag_desc": "총열 아래의 15발 관형 탄창입니다. 기관부 옆면의 장전구로 채우며, 황동 운반 블록이 탄을 한 발씩 약실 높이로 들어 올립니다."},
        "wog": {"svg": "ArtSource/WinM1873Vector/wog/winm1873_traced.svg",
                "dims": "ArtSource/WinM1873Vector/wog/winm1873_traced_dimensions.json", "model": "winchester_1873",
                "note": "traced from the World of Guns model fitted by prep_model.py, then finish_art.py"},
        "length_cm": length, "length_source": "WOG model with a 24-inch barrel and the butt 5 cm shorter, butt to muzzle",
        "span_kra": [100, round(100 + length * PX, 1)], "bore_kra_y": bore,
        "points_kra": {
            "muzzle": [round(100 + length * PX, 1), bore], "ejection_port": at(-1.0, 21.0), "chamber": at(-1.2, BORE_UP),
            "magwell": at(4.0, 18.0), "top_round": at(4.0, 17.97), "firing_hand": [822, 318], "support_hand": [1700, 215],
            "action_hand": [835, 392], "handle": [835, 392], "load": at(-5.6, 17.5)},
        "drop": {k: "screw tip, a 3 px dot" for k, v in shapes.items() if v[len("g_winm1873_"):] in DROP},
        "parts": parts, "order": order,
        "allowGaps": [[a, b] for i, a in enumerate(keys) for b in keys[i + 1:]],
        "allowGaps_note": "traced parts meet edge to edge; the fixed runs are split only to keep the drawing order",
        "auto": {"tool": "finish_art.py", "shapes": shapes},
    }
    with open(os.path.join(HERE, "anim_spec.json"), "w", encoding="utf-8") as f:
        json.dump(spec, f, indent=2, ensure_ascii=False)
        f.write("\n")
    print({k: len(v) for k, v in groups.items()}, spec["points_kra"])


if __name__ == "__main__":
    main(sys.argv[1])
