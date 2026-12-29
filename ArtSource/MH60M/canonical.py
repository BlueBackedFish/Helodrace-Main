"""Source (Y-up, lineup heading 55 deg) -> canonical metres: +X right, +Y nose, +Z up, origin under main-rotor axis at source ground."""
import numpy as np
HEADING_DEG=55.0;HUB_XZ=(-41.3827,-8.715)
_t=np.radians(HEADING_DEG);_c,_s=np.cos(_t),np.sin(_t)
def to_canonical(P):
    P=np.asarray(P,dtype=float);x=P[...,0]-HUB_XZ[0];z=P[...,2]-HUB_XZ[1]
    return np.stack([-_s*x+_c*z,_c*x+_s*z,P[...,1]],-1)
# 4x4 row-major for Blender: canonical = M @ [X,Y,Z,1]
MATRIX=[[-_s,0,_c,_s*HUB_XZ[0]-_c*HUB_XZ[1]],[_c,0,_s,-_c*HUB_XZ[0]-_s*HUB_XZ[1]],[0,1,0,0],[0,0,0,1]]
