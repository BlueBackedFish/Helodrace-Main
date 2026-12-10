"""MLRS / ATACMS munitions: procedural source models for the shared ArtSource/MissileSprite tools.

  python ArtSource/MLRSMunitions/make_models.py
No downloadable 3D model was used (user request 2026-12-11: build them in the AMRAAM / Javelin style, references
searched on the internet). Each munition is modelled here from published dimensions and reference photos (README.md),
written as an OBJ with one flat-colour material per paint region (like the Javelin source: material_roles map the
materials to roles), plus source.json (sha256) and style.json in ArtSource/<folder>. Then, per folder:
  blender -b --python-exit-code 1 --python ArtSource/MissileSprite/build.py -- <abs folder>
  python ArtSource/MissileSprite/sprite.py ArtSource/<folder>
Axis +Y, nose at +Y, tail at y 0, metres.
"""
from pathlib import Path
import json,math,hashlib
import numpy as np
ART=Path(__file__).resolve().parents[1];SEG=48

class Mesh:
    def __init__(s):s.v=[];s.f=[]  # f: (material, [vertex indices 0-based])
    def add(s,p):s.v.append(tuple(float(x) for x in p));return len(s.v)-1
    def face(s,mat,idx):s.f.append((mat,list(idx)))
    def write(s,path,colours):
        path.parent.mkdir(parents=True,exist_ok=True);mtl=path.with_suffix('.mtl')
        mtl.write_text(''.join(f'newmtl {m}\nKd {c[0]/255:.4f} {c[1]/255:.4f} {c[2]/255:.4f}\n\n' for m,c in colours.items()),encoding='ascii')
        L=[f'mtllib {mtl.name}','o Missile']+[f'v {x:.5f} {y:.5f} {z:.5f}' for x,y,z in s.v];cur=None
        for m,idx in s.f:
            if m!=cur:L.append(f'usemtl {m}');cur=m
            L.append('f '+' '.join(str(i+1) for i in idx))
        path.write_text('\n'.join(L)+'\n',encoding='ascii')

def ring(r,y,n=SEG,phase=0.0):return [(r*math.cos(phase+2*math.pi*k/n),y,r*math.sin(phase+2*math.pi*k/n)) for k in range(n)]
def revolve(M,profile,mat_of):
    """profile: [(y, r)] from the nose tip (r 0 allowed) to the tail; mat_of(y_mid) -> material of each band of faces"""
    rings=[]
    for y,r in profile:rings.append([M.add((0,y,0))] if r<=1e-6 else [M.add(p) for p in ring(r,y)])
    for (ya,_),(yb,_),A,B in zip(profile,profile[1:],rings,rings[1:]):
        m=mat_of((ya+yb)/2)
        for k in range(SEG):
            a0,a1=A[k%len(A)],A[(k+1)%len(A)];b0,b1=B[k%len(B)],B[(k+1)%len(B)]
            if len(A)==1:M.face(m,[a0,b1,b0])
            elif len(B)==1:M.face(m,[a0,a1,b0])
            else:M.face(m,[a0,a1,b1,b0])
def ogive(y_tip,length,R,tip_r,n=14):
    """tangent ogive from the tip (y_tip) back to its shoulder (y_tip - length); returns [(y, r)] starting at the tip"""
    rho=(R*R+length*length)/(2*R);out=[]
    for k in range(n+1):
        x=length*(1-math.cos(math.pi/2*k/n))  # denser near the tip
        r=math.sqrt(max(rho*rho-(length-x)**2,0))+R-rho;out.append((y_tip-x,max(r,tip_r)))
    return [(y_tip,0.0)]+out
def slab(M,mat,top,offset):
    """thin plate: top[i][j] grid of points (i span, j chord), bottom = top + offset; closed with side walls"""
    top=np.asarray(top,float);bot=top+np.asarray(offset,float);ni,nj=top.shape[:2]
    T=[[M.add(top[i,j]) for j in range(nj)] for i in range(ni)];B=[[M.add(bot[i,j]) for j in range(nj)] for i in range(ni)]
    for i in range(ni-1):
        for j in range(nj-1):M.face(mat,[T[i][j],T[i+1][j],T[i+1][j+1],T[i][j+1]]);M.face(mat,[B[i][j],B[i][j+1],B[i+1][j+1],B[i+1][j]])
    edge=[(i,0) for i in range(ni)]+[(ni-1,j) for j in range(1,nj)]+[(i,nj-1) for i in range(ni-2,-1,-1)]+[(0,j) for j in range(nj-2,0,-1)]
    for (i0,j0),(i1,j1) in zip(edge,edge[1:]+edge[:1]):M.face(mat,[T[i0][j0],B[i0][j0],B[i1][j1],T[i1][j1]])
def flat_fin(M,mat,phi,r_root,span,y_root_le,y_root_te,y_tip_le,y_tip_te,t):
    """trapezoid fin in the plane at angle phi about Y (root at r_root, tip at r_root + span)"""
    u=np.array([math.cos(phi),0,math.sin(phi)]);n=np.array([-math.sin(phi),0,math.cos(phi)]);Y=np.array([0,1,0])
    top=[[u*r_root+Y*y_root_te+n*t/2,u*r_root+Y*y_root_le+n*t/2],[u*(r_root+span)+Y*y_tip_te+n*t/2,u*(r_root+span)+Y*y_tip_le+n*t/2]]
    slab(M,mat,top,-n*t)
def wrap_fin(M,mat,phi,R,span,y0,y1,t,n=8):
    """wrap-around fin (MLRS): deployed, curved with the body radius, root on the skin at angle phi"""
    u=np.array([math.cos(phi),0,math.sin(phi)]);v=np.array([-math.sin(phi),0,math.cos(phi)]);top=[]
    for k in range(n+1):
        s=span*k/n;p=u*(R-0.004+R*math.sin(s/R))+v*(R*(1-math.cos(s/R)))  # radial out, curling towards +v like the folded fin
        top.append([p+np.array([0,y0,0]),p+np.array([0,y1,0])])
    tang=lambda s:u*math.cos(s/R)+v*math.sin(s/R)
    thick=np.cross(tang(span/2),[0,1,0]);thick=thick/np.linalg.norm(thick)*t
    slab(M,mat,top,thick)
def sections(spans,default):
    """spans: [(y_lo, y_hi, material)] first match wins"""
    def f(y):
        for a,b,m in spans:
            if a<=y<=b:return m
        return default
    return f
# ---------------------------------------------------------------- ATACMS (MGM-140A / MGM-140B / MGM-168)
def atacms():
    L,R=3.98,0.305;M=Mesh()
    Ln=1.30;band=(L-0.66,L-0.58)  # yellow band on the ogive, ~0.6 m behind the tip (M57A1 photo)
    rho=(R*R+Ln*Ln)/(2*R);og=lambda y:math.sqrt(rho*rho-(Ln-(L-y))**2)+R-rho
    head=[p for p in ogive(L,Ln,R,0.02)[1:]]+[(y,og(y)) for y in band]  # exact ogive radius at the band edges
    head=sorted(head,key=lambda p:-p[0])
    prof=[(L,0.0)]+head+[(0.10,R),(0.04,R),(0.04,0.20),(0.0,0.20),(0.0,0.0)]  # short skirt, nozzle exit (dark)
    joint=(L-Ln-0.03,L-Ln)  # metal joint ring where the nose cone meets the body (ATACMS_Recertification.jpg)
    prof=sorted(prof[:-4]+[(joint[0],R)],key=lambda p:-p[0])+prof[-4:]
    revolve(M,prof,sections([(band[0],band[1],'band'),(joint[1]+1e-6,L,'nose'),(joint[0],joint[1]+1e-6,'metal'),(-1,0.0401,'dark')],'body'))
    for k in range(4):flat_fin(M,'fin',math.pi/4+k*math.pi/2,R-0.01,0.71-R+0.01,0.46,0.03,0.22,0.06,0.022)
    return M,dict(length=L,diameter=2*R,fin_span=1.42,nose_ogive=1.30,band=band,nose_joint=tuple(round(x,3) for x in joint))

# ---------------------------------------------------------------- MLRS 227 mm rockets (M31A1 GMLRS, XM135)
def m31a1():
    L,R=3.96,0.1135;M=Mesh()
    prof=[(L,0.0),(L-0.005,0.008),(L-0.42,0.092),(L-0.47,0.100),(L-0.48,R),(L-1.22,R),(L-1.30,R),(L-1.50,R),(0.03,R),(0.03,0.075),(0.0,0.075),(0.0,0.0)]
    revolve(M,prof,sections([(L-0.48,L,'nose'),(L-1.30,L-1.22,'band'),(L-1.50,L-0.48,'section'),(-1,0.0301,'dark')],'body'))
    for k in range(4):flat_fin(M,'fin',math.pi/4+k*math.pi/2,R-0.005,0.085,L-0.50,L-0.62,L-0.56,L-0.61,0.010)  # nose canards
    for k in range(4):wrap_fin(M,'fin',math.pi/4+k*math.pi/2,R,0.165,0.03,0.235,0.006)
    return M,dict(length=L,diameter=2*R)
def xm135():
    L,R=3.94,0.1135;M=Mesh()
    nose=ogive(L,0.62,R,0.012)
    pts=nose+[(L-0.62,R),(L-0.90,R),(L-0.96,R),(L-1.06,R),(L-1.12,R),(L-1.86,R),(0.03,R),(0.03,0.075),(0.0,0.075),(0.0,0.0)]
    prof=[]
    for p in pts:
        if not prof or abs(prof[-1][0]-p[0])>1e-9:prof.append(p)
    revolve(M,prof,sections([(L-0.07,L,'metal'),(L-0.96,L-0.90,'band'),(L-1.12,L-1.06,'band'),(L-1.86,L,'section'),(-1,0.0301,'dark')],'body'))
    for k in range(4):wrap_fin(M,'fin',math.pi/4+k*math.pi/2,R,0.165,0.03,0.235,0.006)
    return M,dict(length=L,diameter=2*R)

# ---------------------------------------------------------------- M74 APAM submunition
def m74():
    R=0.0295;M=Mesh();n=24
    prof=[(R,0.0)]+[(R*math.cos(math.pi*k/n),R*math.sin(math.pi*k/n)) for k in range(1,n)]+[(-R,0.0)]
    # equatorial seam ring (the two halves of the steel skin): a raised collar
    eq=[(0.0025,R+0.0015),(-0.0025,R+0.0015)];prof=sorted([p for p in prof if abs(p[0])>0.003 or p[1]==0]+[(0.003,R*math.cos(math.asin(0.003/R))),(-0.003,R*math.cos(math.asin(0.003/R)))]+eq,key=lambda p:-p[0])
    revolve(M,prof,sections([(-0.0026,0.0026,'band')],'body'))
    for k in range(4):  # four curved flutes on the upper half (CAT-UXO photo, TM drawing 'Flutes (4)')
        top=[]
        for i in range(9):
            lat=math.radians(78-60*i/8);lon=k*math.pi/2+math.radians(55*i/8);rr=R+0.0002
            p=np.array([rr*math.cos(lat)*math.cos(lon),rr*math.sin(lat),rr*math.cos(lat)*math.sin(lon)]);out=p/np.linalg.norm(p)
            top.append([p,p+out*0.0035])
        tang=np.array(top[5][0])-np.array(top[3][0]);w=np.cross(tang,top[4][1]-top[4][0]);w=w/np.linalg.norm(w)*0.0018
        slab(M,'fin',top,w)
    revolve(M,[(R+0.0035,0.0),(R+0.0035,0.0055),(R-0.002,0.0055)],lambda y:'metal')  # fuze boss at the top pole
    return M,dict(diameter=2*R,mass_kg=0.59)

# ---------------------------------------------------------------- M85 DPICM grenade (M77 family, self-destruct fuze)
def m85():
    R=0.0195;M=Mesh();top=0.081
    prof=[(top,0.0),(top,0.0085),(0.072,0.0085),(0.072,0.0125),(0.064,0.0125),(0.064,R-0.002),(0.061,R),(0.0015,R),(0.0,R-0.0015),(0.0,0.014),(0.0,0.0)]
    revolve(M,prof,sections([(0.0639,1,'metal'),(-1,0.0001,'dark')],'body'))  # fuze and collar bare metal, shaped-charge base dark
    a,h,w,t=0.006,0.032,0.005,0.0007;grid=[];off=[]  # nylon drag / arming ribbon loop over the fuze
    for i in range(13):
        # loop arches towards the camera (+Z) so its flat face shows from above as a strip over the fuze
        th=math.pi*i/12;c=np.array([0.0,top+h*math.sin(th),a*math.cos(th)]);n=np.array([0.0,math.sin(th)/h,math.cos(th)/a]);n=n/np.linalg.norm(n)
        grid.append([c+np.array([-w,0,0]),c+np.array([w,0,0])]);off.append([n*t,n*t])
    slab(M,'ribbon',grid,off)
    return M,dict(diameter=2*R,body_length=0.064,length_with_fuze=top,length_with_ribbon=round(top+h+t,4))

# ---------------------------------------------------------------- folders, palettes, styles
SRC_COLOURS={'body':(110,114,90),'section':(160,162,158),'nose':(190,192,196),'band':(201,162,39),'fin':(130,134,100),'metal':(94,94,94),'dark':(46,46,46),'ribbon':(207,198,173)}
def pal(basis,body,fin,section=None,nose=None,band='#c9a227',metal='#5e5e5e',dark='#2e2e2e',ribbon='#cfc6ad'):
    return dict(basis=basis,body_1=body,section=section or body,nose=nose or body,band=band,fin=fin,metal=metal,dark=dark,ribbon=ribbon)
FDE=dict(body='#867159',fin='#9a8468',dark_step='#6a5a48')  # missile FDE of the Hellfire / Javelin (ArtSource/MissileFDE): body_1, fin, body_4
FDE_BASIS='Existing missile FDE (user request 2026-12-11): body #867159 and fins #9a8468 like the Hellfire / Javelin / AIM-120C fde'
OLIVE=dict(body='#6b6f3e',fin='#7f8350')  # Javelin olive drab (ArtSource/FGM148Javelin)
SPRITE=dict(canvas=512,nose_px=16,nozzle_px=286,outline_px=3,flame_x=[233,278],flame_source='Textures/Effects/CAS/Bombs/HD_Maverick_proj.png',supersample=4,
            basis='Same layout as the CAS missiles, Hellfire, AIM-9X, AIM-120C, Stinger and Javelin (4x supersampled, anti-aliased)')
TWO_TONE='; nose cone a ladder step darker than the body: the separate nose-cone skin reads as a second colour on the real missile (user 2026-12-11; ATACMSMay2006.jpg dark nose over a light body, ATACMS_Recertification.jpg separate nose cone and joint ring)'
ATACMS_FDE=pal(FDE_BASIS+', fins lighter, yellow HE band'+TWO_TONE,FDE['body'],FDE['fin'],nose=FDE['dark_step'])
ATACMS_OLIVE=pal('Block I / IA olive drab (Atacms_mlrs_01.jpg, MGM-140 ATACMS WSMR.jpg launch pod rounds), yellow HE band, fins lighter than the body (AIM-120C / Javelin rule)'+TWO_TONE,
                 '#6e7258','#848868',nose='#585c46')
ATACMS_WHITE=pal('Light production finish of the M57A1 / Block IVA (M57A1 Army Tactical Missile System missile.jpg): off-white body, yellow band; fins a step lighter'+TWO_TONE,
                 '#cfcdc2','#e2e0d6',nose='#b4b2a6')
ATACMS_SAND=pal('Recent HIMARS launches (HIMARS Support Operation Epic Fury (9564986).jpg): sand-olive finish'+TWO_TONE,
                '#8a8462','#9e9878',nose='#736d50')
DRAW_PER_M=1.4  # in-game drawSize per metre of missile: FGM-148 1.14 m -> 1.59, AGM-114 1.63 m -> 2.28 (Defs)
def scaled_outline(length_m,ref_draw=2.28,ref_px=3):
    """outline px on the 512 canvas so the drawn outline matches the Hellfire's (3 px at drawSize 2.28); sprite.py grows px + 0.5"""
    return round((ref_px+0.5)*ref_draw/(DRAW_PER_M*length_m)-0.5,2)
SPRITE_ATACMS=dict(SPRITE,outline_px=scaled_outline(3.98),
                   basis='CAS missile layout; outline scaled to the missile size (user 2026-12-11): at ~1.4 drawSize per metre the 3.98 m ATACMS draws at ~5.57, so the outline is thinned to match the Hellfire (3 px at 2.28)')
def sprite_mlrs(length_m):
    return dict(SPRITE,outline_px=scaled_outline(length_m),
                basis=f'CAS missile layout; outline scaled to the missile size like the ATACMS (user 2026-12-11): {length_m} m draws at ~{DRAW_PER_M*length_m:.2f}, thinned to match the Hellfire (3 px at 2.28)')
SUB_OUTLINE=2  # submunitions: thicker than the first 1 px (user 2026-12-11)
MUNITIONS={
 'MGM140A':dict(make=atacms,prefix='MGM140A',title='MGM-140A ATACMS Block I (M39)',default='fde',palettes={'fde':ATACMS_FDE,'olive':ATACMS_OLIVE,'white':ATACMS_WHITE,'sand':ATACMS_SAND},sprite=SPRITE_ATACMS,
                payload='950 x M74 APAM'),
 'MGM140B':dict(make=atacms,prefix='MGM140B',title='MGM-140B ATACMS Block IA (M39A1)',default='fde',palettes={'fde':ATACMS_FDE,'olive':ATACMS_OLIVE,'white':ATACMS_WHITE,'sand':ATACMS_SAND},sprite=SPRITE_ATACMS,
                payload='275-300 x M74 APAM, GPS/INS'),
 'MGM168':dict(make=atacms,prefix='MGM168',title='MGM-168 ATACMS Block IVA (M57 / M57A1)',default='fde',palettes={'fde':ATACMS_FDE,'white':ATACMS_WHITE,'olive':ATACMS_OLIVE,'sand':ATACMS_SAND},sprite=SPRITE_ATACMS,
               payload='WDU-18/B 500 lb unitary'),
 'M31A1GMLRS':dict(make=m31a1,prefix='M31A1',title='M31A1 GMLRS Unitary',default='fde',sprite=sprite_mlrs(3.96),
                   palettes={'fde':pal(FDE_BASIS+'; bare-metal nose cone kept (unpainted), yellow HE band','#867159','#9a8468',nose='#c4c7ca'),
                             'std':pal('GMLRS_rounds.jpg (production rounds): bare-metal nose cone, light grey guidance / warhead section, yellow HE band, yellow-olive motor case; fins = motor colour a step lighter',
                                       '#9a9a62','#acac78',section='#a6a8a4',nose='#c4c7ca'),
                             'olive':pal('All olive drab (pod / field finish), bare-metal nose cone kept','#6b6f3e','#7f8350',nose='#c4c7ca')}),
 'XM135':dict(make=xm135,prefix='XM135',title='XM135 MLRS binary chemical rocket (M26 airframe)',default='fde',sprite=sprite_mlrs(3.94),
              palettes={'fde':pal(FDE_BASIS+'; dark green chemical bands (MIL-STD-709) kept on the warhead section, fuze tip bare metal','#867159','#9a8468',band='#3d6b3a'),
                        'chem':pal('No photo of the XM135 found: M26 airframe (MLRS family drawing) with the chemical-munition marking of MIL-STD-709 (grey body, dark green bands) on the warhead section; olive motor; fins a step lighter',
                                   '#6b6f3e','#7f8350',section='#8e9191',band='#3d6b3a'),
                        'olive':pal('M26-style olive drab all over (Lockheed MLRS family drawing), dark green chemical bands kept','#6b6f3e','#7f8350',band='#3d6b3a')}),
 'M74APAM':dict(make=m74,prefix='M74',title='M74 APAM submunition',default='fde',
                palettes={'fde':pal(FDE_BASIS+'; equatorial seam a ladder step darker, flutes lighter','#867159','#9a8468',band='#6a5a48'),
                          'olive':pal('CAT-UXO / TM photos: olive steel skin, darker equatorial seam (band role), flutes a step lighter','#66643a','#7c7a4c',band='#4e4c2c'),
                          'brass':pal('Weathered olive-brass skin seen on recovered rounds (Defense Express photos)','#7a6c3e','#8e8052',band='#5a4f2c')},
                sprite=dict(canvas=128,nose_px=34,nozzle_px=94,outline_px=SUB_OUTLINE,supersample=4,flame=False,
                            basis='Submunition, no motor: 128 canvas, 60 px across, no flame (sprite.flame false); 2 px outline (thicker, user 2026-12-11)')),
 'M85DPICM':dict(make=m85,prefix='M85',title='M85 DPICM grenade (MLRS M26A1 / M30)',default='fde',
                 palettes={'fde':pal(FDE_BASIS+'; bare-metal self-destruct fuze, dark shaped-charge base, light nylon ribbon','#867159','#9a8468'),
                           'olive':pal('Olive drab grenade body (M77 family photos)','#66643a','#7c7a4c')},
                 sprite=dict(canvas=128,nose_px=9,nozzle_px=118,outline_px=SUB_OUTLINE,supersample=4,flame=False,
                             basis='Submunition, no motor: same scale as the M74 sprite (~958 px/m, ribbon tip to base 109 px), no flame; 2 px outline (thicker, user 2026-12-11)')),
}
def main():
    for folder,c in MUNITIONS.items():
        D=ART/folder;M,dims=c['make']();obj=D/'source'/f"{c['prefix'].lower()}.obj";M.write(obj,SRC_COLOURS)
        used=sorted({m for m,_ in M.f})
        src=dict(model=str(obj).replace('\\','/'),model_sha256=hashlib.sha256(obj.read_bytes()).hexdigest(),format='obj',
                 origin=f"Procedural model from ArtSource/MLRSMunitions/make_models.py ({len(M.f)} faces, flat-colour materials {', '.join(used)}): no downloadable model used; dimensions and paint from the references in ArtSource/MLRSMunitions/README.md",
                 dimensions=dims)
        (D/'source.json').write_text(json.dumps(src,indent=1)+'\n',encoding='utf-8')
        roles={'body':'body_1','section':'section','nose':'nose','band':'band','fin':'fin','metal':'metal','dark':'dark','ribbon':'ribbon'}
        style=dict(note=f"{c['title']}: procedural model (ArtSource/MLRSMunitions/make_models.py) built by the shared ArtSource/MissileSprite tools, user request 2026-12-11 (AMRAAM / Javelin style).",
                   prefix=c['prefix'],orient=dict(axis="Z",nose="+"),parts=dict(Missile=['*']),
                   material_roles={m:roles[m] for m in used},
                   material_roles_basis='Procedural source: one flat material per paint region (body, section, nose, band, fin, metal, dark, ribbon)',
                   facing_bands=dict(single=True,nz=[0.85,0.5,0.15],basis='One body colour (user 2026-11-19, AIM-9X / AIM-120C rule kept for the new missiles)'),
                   simplify_planar_deg=1,simplify_basis='Clean procedural mesh: 1 deg keeps the ogive curved (5 deg, used for the scanned sources, flattened the ATACMS ogive into a cone)',sprite=c.get('sprite',SPRITE),default_palette=c['default'],palettes=c['palettes'])
        (D/'style.json').write_text(json.dumps(style,indent=1,ensure_ascii=False)+'\n',encoding='utf-8')
        print('MODEL',folder,len(M.v),'verts',len(M.f),'faces',dims)
if __name__=='__main__':main()
