"""The hand corrections that turn wog_auto.py's draft map into the M1873's map.

    python3 -P ArtSource/WinM1873Vector/make_map.py <draft.json> <map.json>
"""
import json
import sys

P = "g_winm1873_"
HIDDEN = [   # inside the closed receiver, tube or wood, or cutaway leftovers: nothing of them shows
    "case_%d" % i for i in range(1, 16)] + [
    "bullet_1", "magazine_spring", "magazine_follower", "mainspring", "mainspring3", "mainspring_screw", "stirrup",
    "Mesh14", "Mesh18", "Mesh17", "trigger_spring", "trigger_spring1", "safety_catch_spring", "safety_catch_spring1",
    "safety_catch_spring_screw", "safetiy_catch_pin", "safetiy_catch", "carrier_lever", "carrier_lever_spring",
    "carrier_lever_spring1", "finger_lever_spring", "finger_lever_spring1", "Mesh71", "Mesh72", "Mesh59", "Mesh57", "Mesh58",
    "link_assembly_right", "link_assembly_left", "right_front_link", "left_front_link", "extractor_pin", "extractor_pin 1",
    "polySurface2", "rear_link_pin", "sprin_cover", "spring_cover_screw", "lever_latch_spring", "Mesh7",
    "carrier_block",                                 # brass, but between the frame walls even when raised (21.08 against 21.26 cm)
    "recoil_pad_screws_1", "recoil_pad_screws_2"]    # their heads stood out of the buttplate's edge
MAP = {
    "barrel": ["barrel", "front_sight", "rear", "rear_sight", "rear1", "magazine_band", "magazine_tube_bearing_pin",
               "protection_running_bearing"],
    "magazine": ["magazine_tube", "magazine_cap", "pCylinder6"],
    "forend": ["fore_end", "Mesh35", "Mesh53", "Mesh54"],
    "bolt": ["polySurface3", "firing_pin", "extractor"],
    "hammer": ["hammer"],
    "trigger": ["trigger", "trigger_upper_portion"],
    "lever": ["finger_liver"],
    "receiver": ["frame", "side_plate_left", "side_plate_right", "side_plate_screw", "sprin_cover1", "lower_tang", "tang_screw",
                 "lover_tang_screw", "liver_latch", "liver_latch_pin", "finger_lever_screw", "protection_running",
                 "protection_running_screw", "Mesh73", "Mesh74", "Mesh43", "Mesh60", "Mesh61"],
    "stock": ["stock", "buttplate"],
}


def main(src, dst):
    with open(src, encoding="utf-8") as f:
        m = json.load(f)
    m["exclude_exact"] = sorted(set(m["exclude_exact"]) | set(HIDDEN))
    m["map"] = {P + k: v for k, v in MAP.items()}
    m["stretches"] = [{"objects": ["barrel", "front_sight", "magazine_tube", "magazine_cap", "pCylinder6"],
                       "axis": "forward", "above_cm": 40, "by_cm": 5.73}]
    m["moves"] = {"_note": "the dust cover slid back, as the bolt leaves it: it opens with the first throw of the lever and is "
                           "only closed by hand",
                  "protection_running": [-4.6, 0, 0], "Mesh73": [-4.6, 0, 0], "Mesh74": [-4.6, 0, 0],
                  "magazine_band": [5.73, 0, 0], "magazine_tube_bearing_pin": [5.73, 0, 0]}
    # two tones on the wood instead of the traced depth steps: the border runs about 42% down, softened (canvas px)
    paint = lambda pts: {"inside": pts + [[pts[-1][0], 0], [pts[0][0], 0]], "levels": [4, 1]}
    butt = paint([[60, 455], [200, 424], [330, 393], [430, 370], [520, 352], [580, 344], [640, 334], [700, 317], [780, 291], [900, 249]])
    fore = paint([[1380, 192], [2000, 190]])
    m["hand_levels"] = {"hammer": 1, "finger_liver": 2, "trigger": 1, "liver_latch": 1}
    # the lever is not among the pivots here: its screw is finger_lever_screw
    m["pivots"] = {"lever": "finger_lever_screw"}
    t = m["trace"]
    t["parts"] = {
        P + "receiver": {"round_columns": []},
        P + "barrel": {"cylinder": ["barrel"]},
        P + "magazine": {"cylinder": ["magazine_tube", "magazine_cap"]},
        P + "bolt": {"cylinder": ["polySurface3", "firing_pin"]},
        P + "forend": {"material": "wood", "objects": {"Mesh35": "metal", "Mesh53": "metal", "Mesh54": "metal"},
                        "paint": {"fore_end": fore}},
        P + "stock": {"material": "wood", "objects": {"buttplate": "metal"}, "paint": {"stock": butt}},
    }
    m["auto"] = {"unnamed": {}, "review": [], "hand": [
        "parts grouped by hand; inner springs, links, pins, rounds and follower left out: nothing of them shows from the side",
        "barrel, tube, cap and front sight carried 5.73 cm forward: 24-inch barrel (the model's shows 21.7 inches)",
        "butt shortened 5 cm and hammer turned to the game's drawing position by prep_model.py",
        "dust cover drawn slid back"]}
    with open(dst, "w", encoding="utf-8") as f:
        json.dump(m, f, indent=1, ensure_ascii=False)


if __name__ == "__main__":
    main(*sys.argv[1:3])
