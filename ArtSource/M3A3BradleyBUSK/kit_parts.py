"""Classify kit faces into colour categories (used by configure_vehicle.py and the review renders).

Rules use the lineup's own materials and shell shapes in canonical space (forward -Y, up +Z, m).
"""
import numpy as np

CATEGORIES = {
    "brat_tile": "BRAT reactive tile (armour material, box-like)",
    "rail": "Tile mounting rail / strap (long thin armour shell)",
    "lamp_body": "Raised headlamp body and bracket",
    "lamp_lens": "Headlamp lens (thin front-facing shell)",
    "hull_fitting": "Other metal fittings of the hull kit",
    "ring_armor": "BUSK III armour ring around the commander's viewer",
    "ring_glass": "Vision blocks in the ring",
    "ironfist_launcher": "Iron Fist launcher (large twin-tube boxes)",
    "ironfist_sensor": "Iron Fist sensors and mounts",
    "bustle_bin": "BUSK III turret bustle bin (large box shells)",
    "mast": "Antenna masts and bases",
    "box_fitting": "Other turret box fittings",
    "turret_tile": "BUSK III turret BRAT tiles (fitted only without Iron Fist)",
}


def classify(model, vertices, groups, components):
    """{category: [face ids]} for the kit_* groups."""
    out = {k: [] for k in CATEGORIES}
    out["turret_tile"] = list(groups["kit_turret_era"]["faces"])
    for name in ("kit_busk_hull", "kit_busk_turret", "kit_ironfist", "kit_busk3_box"):
        group = groups[name]
        for comp in components(model, group["faces"], 1e-6):
            co = vertices[[v for f in comp for v in model["faces"][f]["vertices"]]]
            lo, hi = co.min(0), co.max(0)
            size = np.sort(hi-lo)[::-1]
            material = max({model["faces"][f]["material"] for f in comp},
                           key=lambda m: sum(model["faces"][f]["material"] == m for f in comp))
            centre = (lo+hi)/2
            if name == "kit_busk_hull":
                front_lamp = centre[1] < -2.85 and abs(centre[0]) > 1.0 and centre[2] > 1.3 and material == "US_M3Bradley"
                if front_lamp:
                    flat_front = size[2] <= .021 and hi[1] < -3.09
                    key = "lamp_lens" if flat_front else "lamp_body"
                elif material == "US_M3BradleyArmor":
                    key = "rail" if size[1] < .1 else "brat_tile"
                else:
                    key = "hull_fitting"
            elif name == "kit_busk_turret":
                key = "ring_glass" if material == "US_M3BradleyGlass" else "ring_armor"
            elif name == "kit_ironfist":
                key = "ironfist_launcher" if len(comp) >= 150 else "ironfist_sensor"
            else:
                if size[0] > 1.0 and size[1] > .5:
                    key = "bustle_bin"
                elif size[0] > .4 and size[1] < .15 or (size[1] < .1 and size[2] < .1):
                    key = "mast"
                else:
                    key = "box_fitting"
            out[key] += list(comp)
    return out


def tiles(model, vertices, faces, components, overlap=.01):
    """Group BRAT tile shells into physical tiles.

    Side tiles: shells whose bounding boxes interpenetrate by more than `overlap` on every axis.
    Front (glacis) tiles touch their row neighbours, so a shell joins another only when its centre
    lies inside that shell's box (26 front tiles = M3 18 + M4 8). Ordered left side, right side,
    then front; each front-to-back / top-to-bottom.
    """
    shells = components(model, faces, 1e-6)
    info = []
    for s in shells:
        co = vertices[[v for f in s for v in model["faces"][f]["vertices"]]]
        info.append((co.min(0), co.max(0), co.mean(0)))
    parent = list(range(len(shells)))

    def find(i):
        while parent[i] != i:
            parent[i] = parent[parent[i]]
            i = parent[i]
        return i
    front = [abs(c[0]) <= 1.4 for _, _, c in info]
    for i in range(len(shells)):
        for j in range(i+1, len(shells)):
            if front[i] != front[j]:
                continue
            if front[i]:
                inside = any(np.all(info[b][2] > info[a][0]+.005) and np.all(info[b][2] < info[a][1]-.005) for a, b in ((i, j), (j, i)))
                if inside:
                    parent[find(i)] = find(j)
            elif np.all(np.minimum(info[i][1], info[j][1])-np.maximum(info[i][0], info[j][0]) > overlap):
                parent[find(i)] = find(j)
    groups = {}
    for i, s in enumerate(shells):
        groups.setdefault(find(i), []).extend(s)
    return sorted(groups.values(), key=lambda t: order_key(model, vertices, t))


def turret_tiles(model, vertices, faces, components):
    """Turret tiles are open quads; merging coincident positions closes each tile's box (15)."""
    return sorted(components(model, faces, 1e-4), key=lambda t: order_key(model, vertices, t))


def order_key(model, vertices, tile):
    c = vertices[[v for f in tile for v in model["faces"][f]["vertices"]]].mean(0)
    side = 0 if c[0] > 1.4 else 1 if c[0] < -1.4 else 2
    return (side, round(c[1], 1), -round(c[2], 1), c[0])
