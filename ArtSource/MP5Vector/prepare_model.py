"""Set the World of Guns MP5 up for tracing: only the parts the graph gun draws, each in its fitted place.

The unpacked model holds disassembled copies, floating extras and one gun with the retractable stock pushed in. This
writes a small copy of it (outside the repository) that wog_trace.py reads with ArtSource/MP5Vector/wog_map.json:

* fixed stock, light handguard, suppressor and scope moved from beside the gun onto it;
* retractable stock drawn out by 15 cm (550 mm folded, 700 mm drawn out, published);
* cocking lever turned to 45 degrees above the far side (operator's manual), where its knob shows over the tube;
* receiver cut on the bore plane into a near and a far half, so the bolt lies between them;
* cocking tube and front sight tower a second time without the barrel lug and ring, for the SD set;
* a 15-round magazine: the model's straight 30-round one shortened to the gun's published height of 210 mm.

    python3 -P ArtSource/MP5Vector/prepare_model.py <unpacked mp5> <output folder>
"""
import json
import os
import sys

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, "..", "LegacyGraph"))
from wog_sheet import split_at  # noqa: E402

# gun coordinates: forward, up, toward the viewer, cm (model x runs backward)
STOCK_SHIFT = 28.63          # its cross-pin hole onto the receiver's
A3_DRAWN_OUT = 15.0
LIGHT_GUARD_UP = 10.03       # its pin hole onto the slim handguard's
SUPPRESSOR_SHIFT = -25.55    # its rear end against the front sight, over the three lugs
SCOPE_SHIFT = (2.6, -6.7)    # its claws into the receiver's side notches
TUBE_AXIS = (21.21, 0.06)    # up, toward viewer
LEVER_DEG = 45.0
SHORT_BY = 8.55              # cm along the straight magazine
MAG_AXIS = np.array([0.1895, -0.9819])   # its lean: forward, up, going down
DROP = ("_cut", "fire_muzzle", "lazer_beam", "lighter_cone", "custom_bullets", "top_bullets")


def main(src, out):
    with open(os.path.join(src, "parts.json"), encoding="utf-8") as f:
        parts = json.load(f)["parts"]
    z = np.load(os.path.join(src, "meshes.npz"))
    obj = {}
    for p in parts:
        name = p["name"]
        if not p["path"].startswith("mp5_hd/receiver") or p["path"].startswith("mp5_hd/receiver_"):
            continue
        if p["verts"] <= 4 or any(d in name for d in DROP) or name.startswith(("case_", "as", "bullet_")):
            continue
        if "custom_forearm_1" in p["path"]:
            continue
        v = z[p["key"] + "_v"].astype(float)
        obj[name] = (np.c_[-v[:, 0], v[:, 1], v[:, 2]], z[p["key"] + "_f"])

    def move(names, fwd=0.0, up=0.0):
        for n in names:
            v, f = obj[n]
            obj[n] = (v + np.array([fwd, up, 0.0]), f)

    def part_of(name, axis, level, above):
        """The part of a mesh beyond a plane, cut straight on it."""
        v, f = split_at(obj[name][0], obj[name][1], axis, level)
        c = v[f].mean(axis=1)[:, axis]
        f = f[c > level] if above else f[c < level]
        used, inv = np.unique(f, return_inverse=True)
        return v[used], inv.reshape(f.shape)

    move(["custom_stock"], STOCK_SHIFT)
    move(["retractable_buttstock"], -A3_DRAWN_OUT)
    move(["custom_forearm"], 0, LIGHT_GUARD_UP)
    move(["custom_suppressor"], SUPPRESSOR_SHIFT)
    move(["custom_scope", "polySurface6", "polySurface4", "polySurface30"], *SCOPE_SHIFT)

    for n in ("cocking_lever", "clamping_sleeve"):
        v, f = obj[n]
        a = np.radians(LEVER_DEG)
        du, dz = v[:, 1] - TUBE_AXIS[0], v[:, 2] - TUBE_AXIS[1]
        obj[n] = (np.c_[v[:, 0], TUBE_AXIS[0] + du * np.cos(a) - dz * np.sin(a),
                        TUBE_AXIS[1] + dz * np.cos(a) + du * np.sin(a)], f)

    obj["cocking_lever_housing_sd"] = part_of("cocking_lever_housing", 1, 20.50, True)
    obj["front_sight_tower_sd"] = part_of("front_sight_tower", 1, 20.45, True)
    obj["receiver_far"] = part_of("receiver", 2, 0.0, False)
    obj["receiver"] = part_of("receiver", 2, 0.0, True)

    v, f = obj["custom_magazine_30"]
    along = (v[:, :2] - np.array([12.4, 17.8])) @ MAG_AXIS
    cut = along > 0.60 * along.max()
    v = v.copy()
    v[cut, :2] -= MAG_AXIS * SHORT_BY
    obj["magazine_15"] = (v, f)
    print("15-round magazine floor at up %.2f cm (sight top %.2f)" % (v[:, 1].min(), obj["front_sight_tower"][0][:, 1].max()))

    os.makedirs(out, exist_ok=True)
    rows, arrays = [], {}
    for i, (name, (v, f)) in enumerate(sorted(obj.items())):
        key = "p%04d" % i
        m = np.c_[-v[:, 0], v[:, 1], v[:, 2]]
        arrays[key + "_v"], arrays[key + "_f"] = m.astype(np.float32), f
        rows.append({"key": key, "name": name, "path": "mp5/" + name, "verts": len(m), "tris": len(f),
                     "min": m.min(0).round(4).tolist(), "max": m.max(0).round(4).tolist(), "origin": m.mean(0).round(4).tolist()})
    np.savez(os.path.join(out, "meshes.npz"), **arrays)
    with open(os.path.join(out, "parts.json"), "w", encoding="utf-8") as fh:
        json.dump({"model": "mp5", "parts": rows}, fh)
    for r in rows:
        print("%-32s fwd %7.2f..%6.2f up %6.2f..%6.2f z %5.2f..%5.2f" % (
            r["name"], -r["max"][0], -r["min"][0], r["min"][1], r["max"][1], r["min"][2], r["max"][2]))


if __name__ == "__main__":
    main(*sys.argv[1:3])
