"""Write ArtSource/MP5Vector/wog_map.json (graph part -> model objects, tones) and the canvas in dimensions.json.

The object names are those of prepare_model.py's output folder. Every tone is set by hand: one flat depth step per
object where parts touch, the model's own depth steps on the receiver, grip, stocks and handguards.

    python -I ArtSource/MP5Vector/make_map.py
"""
import json
import os

HERE = os.path.dirname(os.path.abspath(__file__))
G = "g_mp5_"
PARTS = {   # bottom first
    "recoil_spring": ["recoil_spring_guid_rod", "recoil_spring", "recoil_spring_stop_pin", "guide_ring", "rivet", "rivet_2"],
    "receiver_inner": ["receiver_far"],
    "magazine_30": ["magazine", "magazine_floor"],
    "magazine_15": ["magazine_15"],
    "ejector": ["ejector", "ejector_pin", "ejector_spring"],
    "bolt": ["bolt_carrier", "bolt_head", "locking_piece", "firing_pin", "firing_pin_spring", "clamping_sleeve 1",
             "roller_lockers_holder_plate", "pins", "locking_roller", "locking_roller_2", "extractor", "extractor_spring"],
    "hammer": ["hammer", "hammer_guide_pin"],
    "trigger_box": ["trigger_housing", "hammer_spring", "hammer_spring_guide", "hammer_pin", "release_lever", "distance_sleeve",
                    "elbow_spring_with_roller", "elbow_spring_pin", "catch_with_roller", "trigger_spring", "trigger_pin",
                    "sear", "trigger_bolt", "sear_compression_spring", "clamping_sleeve3"],
    "trigger": ["trigger"],
    "charging_handle": ["cocking_lever", "cocking_lever_support", "clamping_sleeve"],
    "barrel": ["barrel"],
    "suppressor": ["custom_suppressor"],
    "cocking_tube": ["cocking_lever_housing", "cap", "cap_pin", "cap_pin_spring"],
    "cocking_tube_sd": ["cocking_lever_housing_sd"],
    "handguard_slim": ["forearm", "forearm_locking_pin"],
    "handguard_light": ["custom_forearm"],
    "front_sight": ["front_sight_tower", "front_sight_tower_pin"],
    "front_sight_sd": ["front_sight_tower_sd"],
    "receiver": ["receiver", "barrel_pin", "magazine_catch", "magazine_compression_spring", "magazine_catch_contact_piece",
                 "magazine_catch_push_button", "clamping_sleeve_2", "magazine_release_lever"],
    "trigger_group": ["grip_housing", "grip_housing_pin", "fire_selector_lever"],
    "rear_sight": ["rear_sight_assembly", "clamping_screw"],
    "stock_a3": ["retractable_buttstock", "back_plate_assembly", "locking_pin"],
    "stock_a2": ["custom_stock"],
    "scope": ["custom_scope", "polySurface4", "polySurface6", "polySurface30"],
}
POLYMER = ["trigger_group", "handguard_slim", "handguard_light", "stock_a2"]
METAL_IN_POLYMER = {"trigger_group": {"grip_housing_pin": "metal", "fire_selector_lever": "metal"},
                    "handguard_slim": {"forearm_locking_pin": "metal"}}
CYLINDER = {"barrel": ["barrel"], "suppressor": ["custom_suppressor"], "cocking_tube": ["cocking_lever_housing", "cap"],
            "cocking_tube_sd": ["cocking_lever_housing_sd"], "scope": [], "bolt": ["firing_pin", "locking_piece"],
            "recoil_spring": ["recoil_spring_guid_rod", "guide_ring", "recoil_spring_stop_pin"]}
FLAT = {"receiver_far": 0, "barrel_pin": 5, "magazine_catch": 1, "magazine_compression_spring": 1, "magazine_catch_contact_piece": 1,
        "magazine_catch_push_button": 5, "clamping_sleeve_2": 1, "magazine_release_lever": 4, "grip_housing_pin": 5,
        "fire_selector_lever": 5, "forearm_locking_pin": 5, "front_sight_tower_pin": 2, "locking_pin": 5, "cap": 2, "cap_pin": 4,
        "clamping_screw": 2, "trigger": 4, "trigger_housing": 2, "hammer": 3, "hammer_pin": 4, "trigger_pin": 4, "release_lever": 3,
        "ejector": 2, "cocking_lever": 4, "cocking_lever_support": 2, "polySurface4": 3, "polySurface6": 2, "polySurface30": 1,
        "magazine_floor": 1, "locking_roller": 5, "extractor": 5, "bolt_head": 4, "recoil_spring": 4, "recoil_spring_guid_rod": 1}
MATERIALS = {
    "metal": ["#1e1f21", "#27282a", "#313335", "#3c3e41", "#484a4e", "#57595d"],
    "polymer": ["#19191a", "#202022", "#28282a", "#313133", "#3a3a3c", "#444447"],
    "brass": ["#7a5c2c", "#886630", "#9a7339", "#ac8242", "#be944f", "#d1a85e"],
    "copper": ["#6e4129", "#7a482d", "#8b5234", "#9c5d3a", "#ad6942", "#bf784d"],
}
WOG = {"method": "W", "notes": "traced from the WOG model"}


def main():
    specs = {}
    for part in PARTS:
        s = {}
        if part in POLYMER:
            s["material"] = "polymer"
            s["objects"] = METAL_IN_POLYMER.get(part, {})
        if CYLINDER.get(part):
            s["cylinder"] = CYLINDER[part]
        if s:
            specs[G + part] = s
    cfg = {
        "model": "mp5",
        "source": "World of Guns mp5, unpacked from the user's WOG-dump folder with wog_extract.py and fitted together by "
                  "prepare_model.py; used only as a measuring reference",
        "root": "mp5",
        "axes": {"forward": "-x", "up": "+y", "toward_viewer": "+z"},
        "units_cm": 1.0,
        "align": {"model": "breech", "canvas": "CHAMBER_X,BORE_Y"},
        "breech": {"part": "barrel", "end": "rear"},
        "bore": {"part": "barrel", "near": "front", "span_cm": 3},
        "map": {G + p: names for p, names in PARTS.items()},
        "trace": {"materials": MATERIALS, "finish": "parkerized", "parts": specs, "fit_arcs": True, "square_muzzle": True,
                  "draw_order": [G + p for p in PARTS], "flat_levels": FLAT},
    }
    with open(os.path.join(HERE, "wog_map.json"), "w", encoding="utf-8", newline="\n") as f:
        json.dump(cfg, f, indent=1)
        f.write("\n")
    path = os.path.join(HERE, "dimensions.json")
    dims = {}
    if os.path.exists(path):
        with open(path, encoding="utf-8") as f:
            dims = json.load(f)
    dims.update({
        "family": "MP5",
        "canvas_px": [2480, 1080],
        "reference": {"overall_length": {"cm": 70.83}, "source": "fixed stock, on the model (published 680 to 700 mm); barrel 22.7 cm on the model, 225 mm published"},
        "datums": {
            "BUTT_X": 100,
            "CHAMBER_X": {"from": "BUTT_X", "cm": 48.10, "source": "WOG model barrel rear end"},
            "MUZZLE_X": {"from": "BUTT_X", "cm": 70.83, "source": "WOG model barrel front end"},
            "BORE_Y": 400,
        },
        "parts": {G + p: WOG for p in PARTS},
    })
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        json.dump(dims, f, indent=2)
        f.write("\n")


if __name__ == "__main__":
    main()
