"""Read / write Krita paint-layer tile streams (VERSION 2, 8-bit RGBA, the layers inside a .kra zip).

Format: text header (VERSION 2 / TILEWIDTH / TILEHEIGHT / PIXELSIZE / DATA n) then per tile 'x,y,LZF,<len>\\n' and <len>
bytes: one flag byte + pixels. Flag 1 = LZF compressed, pixels planar per channel (all B, then G, R, A: Krita
'linearizes' before compressing); flag 0 = raw, pixels interleaved BGRA (Krita copies the tile memory as is).
write() stores tiles raw (flag 0, interleaved), as Krita does when compression does not pay off.
"""
import numpy as np

def lzf_decompress(src,out_len):
    out=bytearray();i=0;n=len(src)
    while i<n:
        ctrl=src[i];i+=1
        if ctrl<32:out+=src[i:i+ctrl+1];i+=ctrl+1
        else:
            ln=ctrl>>5;ref=len(out)-((ctrl&0x1f)<<8)-1
            if ln==7:ln+=src[i];i+=1
            ref-=src[i];i+=1
            for _ in range(ln+2):out.append(out[ref]);ref+=1
    assert len(out)==out_len,(len(out),out_len)
    return bytes(out)

def read(data):
    """bytes -> (header dict, {(x, y): (TH, TW, 4) uint8 BGRA})"""
    hdr={};pos=0
    for _ in range(5):
        e=data.index(b'\n',pos);k,v=data[pos:e].decode().split(' ',1);hdr[k]=v;pos=e+1
    tw,th,ps=int(hdr['TILEWIDTH']),int(hdr['TILEHEIGHT']),int(hdr['PIXELSIZE']);assert ps==4,ps
    tiles={}
    for _ in range(int(hdr['DATA'])):
        e=data.index(b'\n',pos);x,y,kind,ln=data[pos:e].decode().split(',');pos=e+1;ln=int(ln);blob=data[pos:pos+ln];pos+=ln
        size=tw*th*ps
        if blob[0]==1:tiles[(int(x),int(y))]=np.frombuffer(lzf_decompress(blob[1:],size),np.uint8).reshape(ps,th,tw).transpose(1,2,0).copy()
        else:tiles[(int(x),int(y))]=np.frombuffer(blob[1:1+size],np.uint8).reshape(th,tw,ps).copy()
    return hdr,tiles

def write(hdr,tiles):
    out=[f"VERSION {hdr['VERSION']}\nTILEWIDTH {hdr['TILEWIDTH']}\nTILEHEIGHT {hdr['TILEHEIGHT']}\nPIXELSIZE {hdr['PIXELSIZE']}\nDATA {len(tiles)}\n".encode()]
    for (x,y),t in tiles.items():
        body=b'\x00'+np.ascontiguousarray(t).tobytes();out.append(f'{x},{y},LZF,{len(body)}\n'.encode());out.append(body)
    return b''.join(out)
