"""Liệt kê object trong một file serialized Unity (định dạng 22, không type tree). Chỉ đọc.
Gọi: python -I liet_ke_object.py <file> [<file>...]  → mỗi file: số object theo classID, danh sách externals.
Dùng để so file dữ liệu của bản PC với bản iOS do Unity dựng, trước khi quyết định chép object nào."""
import struct,sys,collections
NAMES={1:'GameObject',4:'Transform',11:'AudioManager',12:'ParticleAnimator?',13:'InputManager',19:'Physics2DSettings',20:'Camera',21:'Material',23:'MeshRenderer',28:'Texture2D',30:'GraphicsSettings',33:'MeshFilter',43:'Mesh',47:'QualitySettings',48:'Shader',49:'TextAsset',55:'PhysicsManager',78:'TagManager',83:'AudioClip',84:'RenderTexture',115:'MonoScript',114:'MonoBehaviour',128:'Font',129:'PlayerSettings',141:'BuildSettings',142:'AssetBundle',147:'ResourceManager',150:'PreloadData',157:'LightmapSettings',196:'NavMeshSettings',213:'Sprite',290:'AssetBundleManifest?',5:'TimeManager',6:'GlobalGameManager?',104:'RenderSettings',126:'NavMeshProjectSettings',159:'EditorSettings?',189:'MonoManager?',94:'ShaderVariantCollection?',687078895:'SpriteAtlas',1045:'?',3:'LevelGameManager?',2:'?'}
def read(p):
    f=open(p,'rb').read()
    assert struct.unpack('>I',f[8:12])[0]==22, 'chi doc dinh dang 22'
    e='<' if f[40]==0 else '>'
    o=48; s=f.index(b'\0',o); ver=f[o:s].decode(); o=s+1
    plat,=struct.unpack(e+'i',f[o:o+4]); tt=f[o+4]; o+=5
    assert tt==0, 'file co type tree, script nay chua ho tro'
    n,=struct.unpack(e+'i',f[o:o+4]); o+=4; types=[]
    for _ in range(n):
        cid,=struct.unpack(e+'i',f[o:o+4]); o+=4+1+2
        if cid==114: o+=16
        o+=16; types.append(cid)
    n,=struct.unpack(e+'i',f[o:o+4]); o+=4; objs=[]
    for _ in range(n):
        o=(o+3)&~3; pid,start,size,ti=struct.unpack(e+'qQIi',f[o:o+24]); o+=24; objs.append((pid,types[ti],size))
    n,=struct.unpack(e+'i',f[o:o+4]); o+=4+n*12  # script types: (i32 file, align, i64 id)
    n,=struct.unpack(e+'i',f[o:o+4]); o+=4; ext=[]
    for _ in range(n):
        s=f.index(b'\0',o); o=s+1+16+4; s2=f.index(b'\0',o); ext.append(f[o:s2].decode()); o=s2+1
    return ver,plat,objs,ext
for p in sys.argv[1:]:
    ver,plat,objs,ext=read(p)
    c=collections.Counter(t for _,t,_ in objs); sz=collections.Counter()
    for _,t,s in objs: sz[t]+=s
    print('==',p,'platform',plat,'objects',len(objs))
    print('  ', ', '.join(f"{NAMES.get(t,t)}:{c[t]}({sz[t]//1024}K)" for t in sorted(c)))
    print('   externals:',ext)
