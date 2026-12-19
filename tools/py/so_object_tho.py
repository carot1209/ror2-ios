"""So byte thô của một loại object giữa hai file serialized định dạng 22 (không type tree). Chỉ đọc.
Gọi: python -I so_object_tho.py <file A> <file B> <classID>...  → hash loại, cỡ, và các chuỗi đọc được trong mỗi bản.
Dùng để quyết định thay nguyên khối PlayerSettings/BuildSettings bằng bản iOS có an toàn không."""
import struct,sys,re
def objs(p):
    f=open(p,'rb').read(); e='<' if f[40]==0 else '>'
    dataoff,=struct.unpack('>Q',f[32:40])
    o=48; o=f.index(b'\0',o)+1; o+=5
    n,=struct.unpack(e+'i',f[o:o+4]); o+=4; types=[]
    for _ in range(n):
        cid,=struct.unpack(e+'i',f[o:o+4]); o+=4+1+2
        if cid==114: o+=16
        types.append((cid,f[o:o+16].hex())); o+=16
    n,=struct.unpack(e+'i',f[o:o+4]); o+=4; r={}
    for _ in range(n):
        o=(o+3)&~3; pid,start,size,ti=struct.unpack(e+'qQIi',f[o:o+24]); o+=24
        r.setdefault(types[ti][0],[]).append((types[ti][1],f[dataoff+start:dataoff+start+size]))
    return r
A,B=objs(sys.argv[1]),objs(sys.argv[2])
for c in map(int,sys.argv[3:]):
    (ha,da),(hb,db)=A[c][0],B[c][0]
    print(f"== class {c}: hash {'GIONG' if ha==hb else 'KHAC'} co {len(da)} / {len(db)}")
    for nm,d in (("A",da),("B",db)):
        print("  ",nm,[s.decode() for s in re.findall(rb'[ -~]{5,}',d)][:40])
