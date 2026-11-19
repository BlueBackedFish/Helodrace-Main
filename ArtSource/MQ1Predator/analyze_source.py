"""Per-(group, material) face counts and bounds of the MQ-1 source OBJ. Group names contain '#', so parse raw."""
from pathlib import Path
import sys,json,numpy as np
ROOT=Path(__file__).resolve().parent
def read(path):
    V=[];faces=[];g='default';mat=''
    for line in open(path,encoding='utf-8'):
        t=line.split()
        if not t:continue
        if t[0]=='v':V.append([float(x) for x in t[1:4]])
        elif t[0]=='g':g=' '.join(t[1:])
        elif t[0]=='usemtl':mat=t[1]
        elif t[0]=='f':faces.append((g,mat,[int(c.split('/')[0])-1 for c in t[1:]]))
    return np.array(V),faces
if __name__=='__main__':
    V,F=read(sys.argv[1]);rows={}
    for i,(g,m,_) in enumerate(F):rows.setdefault((g,m[:8]),[]).append(i)
    out=[]
    for (g,m),ids in sorted(rows.items()):
        P=V[sorted({v for i in ids for v in F[i][2]})]
        out.append(dict(group=g,material=m,faces=len(ids),lo=P.min(0).round(3).tolist(),hi=P.max(0).round(3).tolist()))
        print(f"{g:30s} {m} {len(ids):6d} {P.min(0).round(2)} {P.max(0).round(2)}")
    (ROOT/'analysis/source_groups.json').write_text(json.dumps(out,indent=1))
