"""Write anim_spec.json of the M1941 from the traced drawing (wog/m1941_traced.svg): which traced groups make which
layer, the pivots and the hand points. Run before legacy_anim.py.   python -P ArtSource/M1941Vector/build_spec.py"""
import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, os.path.join(REPO, "ArtSource", "LegacyGraph"))
import legacy_anim as la  # noqa: E402

WOG = {"svg": "ArtSource/M1941Vector/wog/m1941_traced.svg", "dims": "ArtSource/M1941Vector/wog/m1941_traced_dimensions.json",
       "model": "johnson_m1941", "note": "drawing traced from the World of Guns model (wog_auto.py build)"}
# layer -> traced groups, bottom first
LAYERS = [
    ("fixed_1", ["receiver_inner", "ejector"]),
    ("bolt", ["bolt"]),
    ("fixed_2", ["barrel"]),
    ("sling_loop_front", ["sling_loop_front"]),
    ("sling_loop_rear", ["sling_loop_rear"]),
    ("fixed_3", ["sling_mounts", "rear_sight"]),
    ("trigger", ["trigger"]),
    ("fixed_4", ["trigger_group", "well", "receiver"]),
    ("bolt_handle", ["bolt_handle"]),
    ("body", ["stock", "forend"]),
    ("magazine", ["port_cover"]),
    ("fixed_5", ["magazine_body"]),
]
EXTRA = {   # motion, pivot (canvas of the traced drawing; pins of the model) and shapes added by hand
    "bolt": {"motion": "BoltCarrier"},
    "bolt_handle": {"motion": "BoltCarrier"},
    "sling_loop_front": {"motion": "SlingSwivel", "pivot_kra": [2031.0, 259.3]},
    "sling_loop_rear": {"motion": "SlingSwivel", "pivot_kra": [310.4, 474.1]},
    "trigger": {"motion": "Trigger", "pivot_kra": [888.3, 263.2], "note": "the trigger pin on the model"},
    "magazine": {"fixed": True, "note": "the spring-loaded cover of the loading port; the magazine itself is fixed_5"},
    "fixed_1": {"draw_kra": [{"rect": [1545, 141, 490, 12], "fill": "#1e1f21"}, {"rect": [1058, 169, 150, 18], "fill": "#1e1f21"}],
                "note": "dark strips: the inside of the jacket behind its top row of holes, and of the receiver behind the handle slot"},
    "fixed_5": {"draw_kra": [{"rect": [1448.5, 193, 20, 5.5], "fill": "#3c3e41"}, {"rect": [1443.5, 244, 14.5, 16], "fill": "#3c3e41"},
                             {"circle": [1839.3, 238.6, 7.2], "fill": "#313335"}],
                "note": "the forend bracket closed where slivers of wood showed; the plug of the forend's cross hole"},
}


def main():
    with open(os.path.join(REPO, WOG["dims"]), encoding="utf-8") as f:
        wd = json.load(f)
    cm, bore = wd["datums"]["MUZZLE_X"]["cm"], wd["datums"]["BORE_Y"]
    end = round(100 + cm * la.PX_PER_CM, 1)
    raw = {
        "family": "M1941", "weapon": "HD_Gun_M1941_Weapon", "def_file": "Defs/GreatWar/ModularGraph/GraphWeapons_M1941.xml",
        "out_dir": "Defs/GreatWar/ModularGraph", "kind": "rifle", "travel_cm": 14.3,
        "travel_source": "from the closed handle to the rear end of the handle slot on the model (no published bolt travel found)",
        "action": "gas", "burst": 1, "auto_shots": 1, "capacity": 10, "mass_kg": 4.31, "magazine_kg": 0.1,
        "action_note": "really short recoil; the engine has no recoiling barrel, and only a gas-driven part holds the bolt open on an empty magazine",
        "gunfire": {"cartridge": "HDG_Cartridge_3006_M2Ball", "casingMoteDef": "HD_Mote_Shell3006_Mote", "barrelInches": "22", "roundsPerMinute": "600"},
        "text": {
            "weapon_label": "M1941 rifle",
            "body_label": "M1941 rifle",
            "body_desc": "A recoil-operated semi-automatic rifle with an eight-lug rotating bolt. The 22-inch barrel slides back a short way inside a perforated jacket to unlock it. The action is parkerized, the bolt is polished steel, and the stock and forend are walnut.",
            "mag_label": "M1941 rotary magazine",
            "mag_desc": "Fixed ten-round rotary magazine in a rounded housing ahead of the trigger. A spring-loaded cover closes its loading port on the right side, where lips cut in the receiver take the five-round clip of the M1903.",
            "ko_weapon_label": "M1941 소총",
            "ko_body_label": "M1941 소총",
            "ko_body_desc": "폐쇄돌기 여덟 개짜리 회전 노리쇠를 쓰는 반동식 반자동 소총입니다. 22인치 총열이 구멍 뚫린 덮개 안에서 조금 물러나며 노리쇠를 풉니다. 기관부는 파커라이징 처리했고 노리쇠는 연마한 강철이며, 개머리판과 앞총대는 호두나무입니다.",
            "ko_mag_label": "M1941 회전식 탄창",
            "ko_mag_desc": "방아쇠 앞쪽의 둥근 몸체에 고정된 10발들이 회전식 탄창입니다. 오른쪽 장전구는 용수철 덮개가 막고 있으며, 기관부에 깎아 낸 홈에 M1903용 5발 클립을 끼웁니다."},
        "points_source": "canvas points of the traced drawing",
        "wog": WOG, "length_cm": cm, "length_source": "WOG model scaled to the published 22-inch barrel, butt to muzzle (published 116.5 cm)",
        "span_kra": [100, end], "bore_kra_y": bore,
        "points_kra": {"muzzle": [end, bore], "ejection_port": [1350, 172], "chamber": [1440, bore], "magwell": [1338, 235],
                       "firing_hand": [735, 290], "support_hand": [1690, 262], "handle": [1430, 190], "load": [1338, 235]},
    }
    spec = la.Spec.__new__(la.Spec)
    spec.raw = raw
    groups = {}
    for n, (gid, _, el, _) in enumerate(la.source_shapes(spec)):
        groups.setdefault(gid[len("g_m1941_"):], []).append(n)
    parts = {}
    for name, gs in LAYERS:
        shapes = [n for g in gs for n in groups.pop(g)]
        if name != "body":
            parts[name] = dict({"shapes": shapes}, **EXTRA.get(name, {}))
    assert not groups, groups
    raw["parts"], raw["order"] = parts, [n for n, _ in LAYERS]
    names = ["g_m1941_" + n for n in raw["order"]]
    raw["allowGaps"] = [[a, b] for i, a in enumerate(names) for b in names[i + 1:]]
    raw["allowGaps_note"] = "layers of one drawing: they touch or not as on the model"
    with open(os.path.join(HERE, "anim_spec.json"), "w", encoding="utf-8") as f:
        json.dump(raw, f, indent=2, ensure_ascii=False)
        f.write("\n")


if __name__ == "__main__":
    main()
