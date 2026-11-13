"""Fit Broken Arrow lineup vehicle #7 chassis onto the WT M3A3 hull (canonical: forward -Y, up +Z)."""
import sys, json, numpy as np
from scipy.spatial import cKDTree
sys.path.insert(0, r"C:/Users/human/Documents/GitHub/Helodrace-Main/ArtSource/VehiclePipeline")
import pipeline as P
S = sys.argv[1]
prof = P.read_json(r"C:/Users/human/Documents/GitHub/Helodrace-Main/ArtSource/M3A3Bradley/vehicle.json")
model = P.read_obj(prof["sources"]["obj"]["path"])
WV = np.array([P.transform(v, prof["axes"]) for v in model["vertices"]])
groups = {g["group"]: g for g in model["groups"]}
wt_ids = sorted({v for f in groups["@root"]["faces"] for v in model["faces"][f]["vertices"]})
W = WV[wt_ids]
# Broken Arrow chassis vertices
V, cur, use = [], None, set()
with open(S+"/lineup_src/M3_CFV_Lineup.obj", encoding="utf-8", errors="replace") as fh:
    for line in fh:
        if line.startswith("v "): V.append([float(x) for x in line.split()[1:4]])
        elif line.startswith(("o ", "g ")): cur = line[2:].strip()
        elif line.startswith("f ") and cur == "7_M3A3_Iron_Fist__Chassis":
            use.update(int(t.split("/")[0])-1 for t in line.split()[1:])
B = np.array(V)[sorted(use)]
B = np.c_[B[:, 0], -B[:, 2], B[:, 1]]  # Y-up -> Z-up (right-handed)
def pca_frame(X):
    c = X[:, :2].mean(0); _, _, vt = np.linalg.svd(X[:, :2]-c, full_matrices=False); return c, vt[0]
cw, aw = pca_frame(W); cb, ab = pca_frame(B)
best = None
for flip in (1, -1):
    ang = np.arctan2(aw[1], aw[0]) - np.arctan2(flip*ab[1], flip*ab[0])
    R = np.array([[np.cos(ang), -np.sin(ang), 0], [np.sin(ang), np.cos(ang), 0], [0, 0, 1]])
    X = (B-np.r_[cb, 0]) @ R.T
    s = np.ptp(W[:, 0:2] @ np.r_[aw], 0)/np.ptp(X[:, 0:2] @ np.r_[aw], 0)
    X = X*s
    X += np.r_[cw, 0] - np.r_[X[:, :2].mean(0), 0]
    X[:, 2] += W[:, 2].min()-X[:, 2].min()
    tree = cKDTree(W)
    T = np.eye(4); T[:3, :3] = R*s; T[:3, 3] = X.mean(0) - (B @ (R*s).T).mean(0)
    for it in range(40):  # similarity ICP (trimmed)
        Y = B @ T[:3, :3].T + T[:3, 3]
        d, k = tree.query(Y); keep = d < np.percentile(d, 70)
        P_, Q = Y[keep], W[k[keep]]
        mp, mq = P_.mean(0), Q.mean(0); H = (P_-mp).T @ (Q-mq)
        U, Sg, Vt = np.linalg.svd(H); D = np.diag([1, 1, np.sign(np.linalg.det(Vt.T @ U.T))])
        Rr = Vt.T @ D @ U.T; sc = (Sg*np.diag(D)).sum()/((P_-mp)**2).sum()
        T2 = np.eye(4); T2[:3, :3] = sc*Rr; T2[:3, 3] = mq - sc*Rr @ mp
        T = T2 @ T
    Y = B @ T[:3, :3].T + T[:3, 3]; d, _ = tree.query(Y)
    res = (np.median(d), np.percentile(d, 90), flip)
    print("flip", flip, "median %.3f p90 %.3f" % res[:2], "scale %.4f" % np.cbrt(np.linalg.det(T[:3, :3])))
    if best is None or res[0] < best[0][0]: best = (res, T)
(res, T) = best
# compose with the Y-up -> Z-up swap so T maps raw lineup coords -> WT canonical
Swap = np.eye(4); Swap[:3, :3] = [[1, 0, 0], [0, 0, -1], [0, 1, 0]]
M = T @ Swap
json.dump({"lineup_to_canonical": M.tolist(), "median_m": res[0], "p90_m": res[1]}, open(S+"/align.json", "w"), indent=1)
Y = B @ T[:3, :3].T + T[:3, 3]
print("WT hull bounds", W.min(0).round(2), W.max(0).round(2)); print("BA chassis mapped", Y.min(0).round(2), Y.max(0).round(2))
