"""M3A3 Bradley BUSK III + Iron Fist: graft kit parts from the Broken Arrow M3 lineup onto the WT M3A3 OBJ.

No geometry is authored here. The War Thunder M3A3 extract (the same source as ArtSource/M3A3Bradley)
is copied verbatim, so every source face ID stays valid and M3A3 colour exceptions keep working.
Selected lineup objects are appended as new groups after the WT faces, mapped into the WT OBJ's
raw coordinates with the matrices in kit_alignment.json (fitted lineup -> canonical vehicle space).

Run from the repository root:  python ArtSource/M3A3BradleyBUSK/merge_kit.py
Writes the merged OBJ next to the reference models (outside the repository; it is a derived asset of
both sources) and prints its SHA256 for vehicle.json.
"""
from pathlib import Path
import hashlib
import io
import json
import sys
import zipfile

import numpy as np

ROOT = Path(__file__).resolve().parent
sys.path.insert(0, str(ROOT.parent/"VehiclePipeline"))
import pipeline as P

WT_PROFILE = ROOT.parent/"M3A3Bradley"/"vehicle.json"
OUTPUT = Path("C:/Users/human/Documents/GitHub/.texture/derived/m3a3_busk_ironfist.obj")

# (new group name, lineup object name, occurrence of that name in file order, alignment, instance offset)
# Instance offset counts lineup steps from vehicle #7 (Iron Fist): #6 BUSK III is one step before it.
KIT = [
    ("kit_busk_hull", "7_M3A3_Iron_Fist__Brat2", 1, "hull", 0),
    ("kit_busk_turret", "7_M3A3_Iron_Fist__Brat2", 2, "turret", 0),
    ("kit_ironfist", "7_M3A3_Iron_Fist__APS", 1, "turret", 0),
    ("kit_busk3_box", "6_M3A3_BUSK_III__Box", 1, "turret", 1),
]
# Turret BRAT tiles BUSK III carries without Iron Fist: #6's turret armour minus what #7 keeps
# (the commander's ring). Iron Fist launchers take their place on #7.
DIFFERENCE = [("kit_turret_era", ("6_M3A3_BUSK_III__Brat2", 2, 1), ("7_M3A3_Iron_Fist__Brat2", 2, 0), "turret")]


# The lineup drapes camouflage netting over the kit; it is not part of BUSK / Iron Fist.
SKIP_MATERIALS = ("US_M3BradleyNetCamo",)


def lineup_objects(zip_path, member, wanted):
    """Vertices of the whole lineup plus faces (vertex indices, material) of the wanted (name, occurrence)."""
    vertices, faces, seen, key, material = [], {w: [] for w in wanted}, {}, None, None
    with zipfile.ZipFile(zip_path) as archive, archive.open(member) as raw:
        for line in io.TextIOWrapper(raw, encoding="utf-8", errors="replace"):
            if line.startswith("v "):
                vertices.append([float(x) for x in line.split()[1:4]])
            elif line.startswith(("o ", "g ")):
                name = line[2:].strip()
                if key is None or key[0] != name:
                    seen[name] = seen.get(name, 0)+1
                key = (name, seen[name])
            elif line.startswith("usemtl"):
                material = line.split()[1]
            elif line.startswith("f ") and key in faces and not (material or "").startswith(SKIP_MATERIALS):
                faces[key].append(([int(t.split("/")[0])-1 for t in line.split()[1:]], material))
    return np.array(vertices), faces


def main():
    alignment = json.loads((ROOT/"kit_alignment.json").read_text(encoding="utf-8"))
    lineup = alignment["lineup_zip"]
    if P.sha256(lineup["path"]) != lineup["sha256"]:
        raise ValueError("Lineup archive changed; refit kit_alignment.json")
    wt = P.read_json(WT_PROFILE)["sources"]["obj"]
    if P.sha256(wt["path"]) != wt["sha256"]:
        raise ValueError("WT source changed; the M3A3 face selections would no longer match")
    axes = P.read_json(WT_PROFILE)["axes"]
    # canonical = R @ raw (orthonormal); raw = R.T @ canonical
    R = np.array([P.transform(e, axes) for e in np.eye(3)]).T
    wanted = [(k[1], k[2]) for k in KIT] + [d[i][:2] for d in DIFFERENCE for i in (1, 2)]
    vertices, faces = lineup_objects(lineup["path"], lineup["member"], wanted)
    step = np.array(alignment["instance_step"])

    text = Path(wt["path"]).read_text(encoding="utf-8", errors="replace")
    wt_vertex_count = sum(1 for line in text.splitlines() if line.startswith("v "))
    out = [text.rstrip("\n"), "", "# ---- kit grafted by ArtSource/M3A3BradleyBUSK/merge_kit.py ----"]
    offset, report = wt_vertex_count, []
    entries = [(group, name, occurrence, frame, back, faces[(name, occurrence)]) for group, name, occurrence, frame, back in KIT]
    for group, (name, occurrence, back), (other, other_occurrence, other_back), frame in DIFFERENCE:
        def shells(polys, shift):
            parent = {}

            def find(v):
                parent.setdefault(v, v)
                while parent[v] != v:
                    parent[v] = parent[parent[v]]
                    v = parent[v]
                return v
            for f, _ in polys:
                for v in f[1:]:
                    parent[find(v)] = find(f[0])
            out = {}
            for poly in polys:
                out.setdefault(find(poly[0][0]), []).append(poly)
            return [(ps, (vertices[sorted({v for f, _ in ps for v in f})]+step*shift).mean(0)) for ps in out.values()]
        kept = [c for _, c in shells(faces[(other, other_occurrence)], other_back)]
        polys = [poly for ps, c in shells(faces[(name, occurrence)], back)
                 if min(np.linalg.norm(c-k) for k in kept) > .03 for poly in ps]
        entries.append((group, f"{name} minus {other}", occurrence, frame, back, polys))
    for group, name, occurrence, frame, back, polys in entries:
        if not polys:
            raise ValueError(f"Lineup object not found: {name} #{occurrence}")
        M = np.array(alignment[frame])
        used = sorted({i for f, _ in polys for i in f})
        local = {v: k for k, v in enumerate(used)}
        co = vertices[used]+step*back  # move the earlier lineup instance onto #7
        canonical = co @ M[:3, :3].T + M[:3, 3]
        raw = canonical @ R
        out += [f"o {group}", f"g {group}"]
        out += [f"v {x:.6f} {y:.6f} {z:.6f}" for x, y, z in raw]
        material = None
        for f, mat in polys:
            if mat != material:
                out.append(f"usemtl {mat}")
                material = mat
            out.append("f " + " ".join(str(offset+local[i]+1) for i in f))
        offset += len(used)
        report.append({"group": group, "from": f"{name} #{occurrence}", "faces": len(polys), "vertices": len(used),
                       "bounds_canonical": [canonical.min(0).round(3).tolist(), canonical.max(0).round(3).tolist()]})
    OUTPUT.parent.mkdir(parents=True, exist_ok=True)
    OUTPUT.write_text("\n".join(out)+"\n", encoding="utf-8", newline="\n")
    digest = P.sha256(OUTPUT)
    (ROOT/"merge_report.json").write_text(json.dumps({"output": str(OUTPUT), "sha256": digest, "wt_source": wt,
                                                      "kit": report}, indent=1), encoding="utf-8")
    print(OUTPUT, digest)
    for r in report:
        print(f"  {r['group']:18s} {r['faces']:6d} faces  from {r['from']}")


if __name__ == "__main__":
    main()
