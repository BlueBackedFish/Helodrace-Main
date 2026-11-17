"""Read raster layers of an 8-bit RGB(A) PSD (raw or RLE channels) without extra packages.

  layers(path) -> [dict(index, name, rect, visible, opacity, rgba (full-canvas uint8 array or None))]
Used to read hand-made raster layers kept in the PSD export (rotor blur frames 1-4.png of HD_MH60M.psd).
"""
import struct
import numpy as np

def layers(path):
    d=open(path,'rb').read();H,W=struct.unpack_from('>II',d,14);p=26
    def u(fmt):
        nonlocal p;v=struct.unpack_from('>'+fmt,d,p);p+=struct.calcsize('>'+fmt);return v if len(v)>1 else v[0]
    k=u('I');p+=k;k=u('I');p+=k;u('I');u('I');n=abs(u('h'));recs=[]
    for i in range(n):
        t,l,b,r=u('iiii');nch=u('H');ch=[u('hI') for _ in range(nch)];p+=8;op,clip,flags,_=u('BBBB');ex=u('I');end=p+ex
        k=u('I');p+=k;k=u('I');p+=k;nl=d[p];name=d[p+1:p+1+nl].decode('cp949','replace');p+=((nl+1+3)//4)*4
        while p<end:
            key=d[p+4:p+8];p+=8;ln=u('I');blk=d[p:p+ln]
            if key==b'luni':m=struct.unpack_from('>I',blk,0)[0];name=blk[4:4+2*m].decode('utf-16-be')
            p+=ln
        p=end;recs.append(dict(index=i,name=name.rstrip('\x00'),rect=(l,t,r,b),ch=ch,visible=not(flags&2),opacity=op))
    for R in recs:
        l,t,r,b=R['rect'];w,h=r-l,b-t;planes={}
        for cid,ln in R.pop('ch'):
            start=p;comp=u('H')
            if w>0 and h>0:
                if comp==0:planes[cid]=np.frombuffer(d,np.uint8,w*h,p).reshape(h,w)
                elif comp==1:
                    counts=struct.unpack_from('>'+'H'*h,d,p);q=p+2*h;rows=[]
                    for c in counts:
                        row=bytearray();e=q+c
                        while q<e:
                            k=d[q];q+=1
                            if k<128:row+=d[q:q+k+1];q+=k+1
                            elif k>128:row+=bytes([d[q]])*(257-k);q+=1
                        rows.append(np.frombuffer(bytes(row[:w]),np.uint8))
                    planes[cid]=np.stack(rows)
                else:raise ValueError(f'compression {comp}')
            p=start+ln
        R['rgba']=None
        if w>0 and h>0:
            rgba=np.zeros((H,W,4),np.uint8);x0,y0=max(l,0),max(t,0);x1,y1=min(r,W),min(b,H)
            for k_,cid in enumerate((0,1,2,-1)):
                if cid in planes:rgba[y0:y1,x0:x1,k_]=planes[cid][y0-t:y1-t,x0-l:x1-l]
                elif cid==-1:rgba[y0:y1,x0:x1,3]=255
            R['rgba']=rgba
    return recs
