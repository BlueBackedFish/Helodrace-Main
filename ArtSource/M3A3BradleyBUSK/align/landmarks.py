import sys, json, numpy as np
sys.path.insert(0, r"C:/Users/human/Documents/GitHub/Helodrace-Main/ArtSource/VehiclePipeline")
import pipeline as P
S = sys.argv[1]
T = np.array(json.load(open(S+"/align.json"))["lineup_to_canonical"])
prof = P.read_json(r"C:/Users/human/Documents/GitHub/Helodrace-Main/ArtSource/M3A3Bradley/vehicle.json")
model = P.read_obj(prof["sources"]["obj"]["path"])
WV = np.array([P.transform(v, prof["axes"]) for v in model["vertices"]])
def faces_wt():
    g = next(g for g in model["groups"] if g["group"] == "@root")
    return [WV[model["faces"][f]["vertices"]] for f in g["faces"]]
V, F, cur = [], [], None
with open(S+"/lineup_src/M3_CFV_Lineup.obj", encoding="utf-8", errors="replace") as fh:
    for line in fh:
        if line.startswith("v "): V.append([float(x) for x in line.split()[1:4]])
        elif line.startswith(("o ", "g ")): cur = line[2:].strip()
        elif line.startswith("f ") and cur == "7_M3A3_Iron_Fist__Chassis": F.append([int(t.split("/")[0])-1 for t in line.split()[1:]])
BV = np.array(V) @ T[:3, :3].T + T[:3, 3]
def stats(polys, name):
    up, side, front, rear = [], [], [], []
    for co in polys:
        n = np.sum(np.cross(co[1:-1]-co[0], co[2:]-co[0]), axis=0); a = np.linalg.norm(n)/2
        if not a: continue
        n = n/(2*a); c = co.mean(0)
        if n[2] > .97 and c[2] > 1.6: up.append((c[2], a))
        if abs(n[0]) > .97 and 1.0 < c[2] < 1.9: side.append((abs(c[0]), a))
        if n[1] < -.5 and c[2] > 1.0: front.append((c[1], a))
        if n[1] > .97 and c[2] > 1.0: rear.append((c[1], a))
    def mode(v, lo, hi, step=.01):
        v = np.array(v); h, e = np.histogram(v[:, 0], bins=np.arange(lo, hi, step), weights=v[:, 1]); return e[h.argmax()]+step/2
    r = {"roof_z": mode(up, 1.6, 2.6), "side_x": mode(side, .8, 1.9), "front_y": np.min([f[0] for f in front]), "rear_y": mode(rear, 2.0, 3.4)}
    print(name, {k: round(float(v), 3) for k, v in r.items()}); return r
w = stats(faces_wt(), "WT"); b = stats([BV[f] for f in F], "BA")
json.dump({"wt": w, "ba": b}, open(S+"/landmarks.json", "w"), indent=1)
