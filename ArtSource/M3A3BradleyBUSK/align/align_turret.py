import sys, json, numpy as np
from scipy.spatial import cKDTree
sys.path.insert(0, r"C:/Users/human/Documents/GitHub/Helodrace-Main/ArtSource/VehiclePipeline")
import pipeline as P
S = sys.argv[1]
T = np.array(json.load(open(S+"/align.json"))["lineup_to_canonical"])
prof = P.read_json(r"C:/Users/human/Documents/GitHub/Helodrace-Main/ArtSource/M3A3Bradley/vehicle.json")
model = P.read_obj(prof["sources"]["obj"]["path"])
WV = np.array([P.transform(v, prof["axes"]) for v in model["vertices"]])
ids = sorted({v for g in model["groups"] if g["group"] == "bone_turret" for f in g["faces"] for v in model["faces"][f]["vertices"]})
W = WV[ids]
V, cur, use = [], None, set()
with open(S+"/lineup_src/M3_CFV_Lineup.obj", encoding="utf-8", errors="replace") as fh:
    for line in fh:
        if line.startswith("v "): V.append([float(x) for x in line.split()[1:4]])
        elif line.startswith(("o ", "g ")): cur = line[2:].strip()
        elif line.startswith("f ") and cur == "7_M3A3_Iron_Fist__Turret": use.update(int(t.split("/")[0])-1 for t in line.split()[1:])
B0 = np.array(V)[sorted(use)]
tree = cKDTree(W); Tt = T.copy()
def ap(M, X): return X @ M[:3, :3].T + M[:3, 3]
d, _ = tree.query(ap(Tt, B0)); print("start median %.3f" % np.median(d))
for it in range(60):
    Y = ap(Tt, B0); d, k = tree.query(Y); keep = d < max(.02, np.percentile(d, 75))
    P_, Q = Y[keep], W[k[keep]]; mp, mq = P_.mean(0), Q.mean(0)
    U, Sg, Vt = np.linalg.svd((P_-mp).T @ (Q-mq)); D = np.diag([1, 1, np.sign(np.linalg.det(Vt.T @ U.T))])
    R = Vt.T @ D @ U.T
    # keep the turret upright: only yaw + translation + uniform scale
    yaw = np.arctan2(R[1, 0], R[0, 0]); R = np.array([[np.cos(yaw), -np.sin(yaw), 0], [np.sin(yaw), np.cos(yaw), 0], [0, 0, 1]])
    sc = np.clip((Sg*np.diag(D)).sum()/((P_-mp)**2).sum(), .9, 1.1)
    T2 = np.eye(4); T2[:3, :3] = sc*R; T2[:3, 3] = mq - sc*R @ mp; Tt = T2 @ Tt
d, _ = tree.query(ap(Tt, B0))
print("turret median %.3f p75 %.3f" % (np.median(d), np.percentile(d, 75)))
delta = Tt @ np.linalg.inv(T)
print("turret correction vs hull: shift", delta[:3, 3].round(3), "yaw %.2f deg" % np.degrees(np.arctan2(delta[1, 0], delta[0, 0])), "scale %.3f" % np.cbrt(np.linalg.det(delta[:3, :3])))
j = json.load(open(S+"/align.json")); j["turret_lineup_to_canonical"] = Tt.tolist(); json.dump(j, open(S+"/align.json", "w"), indent=1)
