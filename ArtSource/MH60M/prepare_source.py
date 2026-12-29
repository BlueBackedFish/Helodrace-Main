"""Extract the clean (unarmed) MH-60M object from the pinned lineup OBJ, keeping UVs, normals and materials."""
from pathlib import Path
import json,hashlib,zipfile,io

ROOT=Path(__file__).resolve().parent;REPO=ROOT.parents[1]
source=json.loads((ROOT/'source.json').read_text(encoding='utf-8'))
digest=lambda b:hashlib.sha256(b).hexdigest()
archive=Path(source['archive']);assert digest(archive.read_bytes())==source['archive_sha256']
out=REPO/source['derived_obj'];out.parent.mkdir(parents=True,exist_ok=True)
lines=[];inside=False;counts=dict(v=0,vt=0,vn=0,f=0);materials={}
with zipfile.ZipFile(archive) as z,z.open(source['obj_member']) as raw:
    for line in io.TextIOWrapper(raw,encoding='utf-8',errors='strict'):
        if line.startswith('o '):
            if inside:break
            inside=line[2:].strip()==source['object']
        if not inside:continue
        tag=line.split(' ',1)[0]
        if tag in counts:counts[tag]+=1
        if tag=='usemtl':current=line[7:].strip();materials.setdefault(current,0)
        if tag=='f':materials[current]+=1
        lines.append(line if line.endswith('\n') else line+'\n')
# The clean object is the first in the file, so its 1-based indices are already local.
for line in lines:
    if line.startswith('f '):
        for token in line.split()[1:]:
            v,t,n=(token.split('/')+['',''])[:3]
            assert 1<=int(v)<=counts['v'] and (not t or 1<=int(t)<=counts['vt']) and (not n or 1<=int(n)<=counts['vn'])
data=''.join(lines).encode('utf-8');out.write_bytes(data)
meta=dict(archive_sha256=source['archive_sha256'],object=source['object'],derived_obj_sha256=digest(data),counts=counts,material_faces=materials)
(REPO/source['metadata']).write_text(json.dumps(meta,indent=2)+'\n',encoding='utf-8')
print('MH60_SOURCE_PASS:',counts,materials)
