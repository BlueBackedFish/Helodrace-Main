# export the family's groups in four parallel batches and merge the manifests
cd /c/Users/human/Documents/GitHub/Helodrace-Main; export PYTHONUTF8=1
W=.texture/모듈무기/hipower/wog; V=ArtSource/HiPowerVector; T=ArtSource/FullTextures/Weapons/ModularGraph/HiPower; mkdir -p $T
g(){ python -I ArtSource/LegacyGraph/svg_extract.py HiPower --out $W/x$1 --only ${@:2} >/dev/null; }
p=g_hipower_
g 1 ${p}barrel ${p}follower ${p}magazine &
g 2 ${p}grips ${p}hammer ${p}hammer_spring ${p}receiver ${p}receiver_inner &
g 3 ${p}safety ${p}slide ${p}slide_inner ${p}slide_stop &
g 4 ${p}recoil_guide ${p}recoil_spring ${p}trigger ${p}trigger_group & wait
python3 -P - $W $T <<'P'
import json,sys,shutil
w,t=sys.argv[1:]; m=None
for i in '1234':
    d=json.load(open(f'{w}/x{i}/manifest.json',encoding='utf-8'))
    for k,v in d['parts'].items(): shutil.copyfile(f"{w}/x{i}/{v['file']}",f"{t}/{v['file']}")
    if m: m['parts'].update(d['parts'])
    else: m=d
m['parts']=dict(sorted(m['parts'].items())); open(t+'/manifest.json','w',encoding='utf-8',newline='\n').write(json.dumps(m,indent=2,ensure_ascii=False)+'\n'); print(len(m['parts']),'parts')
P
