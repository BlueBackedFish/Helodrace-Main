import sys, json, numpy as np
from scipy.spatial import cKDTree
sys.path.insert(0, r"C:/Users/human/Documents/GitHub/Helodrace-Main/ArtSource/VehiclePipeline")
import pipeline as P
S = sys.argv[1]
M = np.array(json.load(open(S+"/align.json"))["lineup_to_canonical"])
prof = P.read_json(r"C:/Users/human/Documents/GitHub/Helodrace-Main/ArtSource/M3A3Bradley/vehicle.json")
model = P.read_obj(prof["sources"]["obj"]["path"])
WV = np.array([P.transform(v, prof["axes"]) for v in model["vertices"]])
def wt(prefixes):
    ids = sorted({v for g in model["groups"] if g["group"].startswith(prefixes) for f in g["faces"] for v in model["faces"][f]["vertices"]})
    return WV[ids]
Wwheel = wt(("wheel_",)); Whull = wt(("@root",))
V, cur, use = [], None, set()
with open(S+"/lineup_src/M3_CFV_Lineup.obj", encoding="utf-8", errors="replace") as fh:
    for line in fh:
        if line.startswith("v "): V.append([float(x) for x in line.split()[1:4]])
        elif line.startswith(("o ", "g ")): cur = line[2:].strip()
        elif line.startswith("f ") and cur == "7_M3A3_Iron_Fist__Chassis": use.update(int(t.split("/")[0])-1 for t in line.split()[1:])
B0 = np.array(V)[sorted(use)]
def apply(T, X): return X @ T[:3, :3].T + T[:3, 3]
T = M.copy()
Bc = apply(T, B0); wheels = Bc[:, 2] < .72  # running gear band after the coarse fit
tree = cKDTree(Wwheel)
for it in range(60):
    Y = apply(T, B0[wheels]); d, k = tree.query(Y); keep = d < max(.02, np.percentile(d, 80))
    P_, Q = Y[keep], Wwheel[k[keep]]; mp, mq = P_.mean(0), Q.mean(0)
    U, Sg, Vt = np.linalg.svd((P_-mp).T @ (Q-mq)); D = np.diag([1, 1, np.sign(np.linalg.det(Vt.T @ U.T))])
    R = Vt.T @ D @ U.T; sc = (Sg*np.diag(D)).sum()/((P_-mp)**2).sum()
    T2 = np.eye(4); T2[:3, :3] = sc*R; T2[:3, 3] = mq - sc*R @ mp; T = T2 @ T
for name, W, mask in (("wheels", Wwheel, wheels), ("hull", Whull, ~wheels)):
    d, _ = cKDTree(W).query(apply(T, B0[mask])); print(name, "median %.3f p75 %.3f" % (np.median(d), np.percentile(d, 75)))
print("scale %.4f" % np.cbrt(np.linalg.det(T[:3, :3])))
json.dump({"lineup_to_canonical": T.tolist()}, open(S+"/align.json", "w"), indent=1)
