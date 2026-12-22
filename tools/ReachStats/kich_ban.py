"""Sinh kịch bản nội dung cho ReachStats từ catalog.json (nhãn Addressables x gói nội dung). Chỉ đọc catalog.
Gọi: python -I kich_ban.py <catalog.json> <thư mục ra, phải có sẵn>. Ghi thêm nhan.tsv ở thư mục cha."""
import base64, json, struct, sys, collections
j = json.load(open(sys.argv[1], encoding="utf-8"))
kd = base64.b64decode(j["m_KeyDataString"]); bd = base64.b64decode(j["m_BucketDataString"]); ed = base64.b64decode(j["m_EntryDataString"])
def key_at(off):
    t = kd[off]; off += 1
    if t in (0, 1):
        n = struct.unpack_from("<i", kd, off)[0]; s = kd[off+4:off+4+n]
        return s.decode("ascii" if t == 0 else "utf-16-le", "replace")
    if t == 4: return struct.unpack_from("<i", kd, off)[0]
    if t == 3: return struct.unpack_from("<I", kd, off)[0]
    if t == 2: return struct.unpack_from("<H", kd, off)[0]
    return ("t%d" % t, off)
nb = struct.unpack_from("<i", bd, 0)[0]; p = 4; buckets = []
for _ in range(nb):
    off, ne = struct.unpack_from("<ii", bd, p); p += 8
    ents = struct.unpack_from("<%di" % ne, bd, p); p += 4 * ne
    buckets.append((key_at(off), ents))
ne = struct.unpack_from("<i", ed, 0)[0]
E = [struct.unpack_from("<7i", ed, 4 + 28 * i) for i in range(ne)]
ids = j["m_InternalIds"]

import os
out=sys.argv[2]
B={k:set(e) for k,e in buckets if isinstance(k,str)}
L="CharacterBody CharacterMaster Projectile GameMode NetworkedObject SkillFamily SkillDef UnlockableDef SurfaceDef SceneDef NetworkSoundEventDef MusicTrackDef GameEndingDef ItemDef ItemTierDef ItemRelationshipProvider ItemRelationshipType EquipmentDef MiscPickupDef BuffDef EliteDef SurvivorDef ArtifactDef EntityStateConfiguration ExpansionDef EntitlementDef DroneDef CraftableDef KeyItemDef ItemGroupProvider ItemGroupType CursedBookSpellDef".split()
J=["ItemDef","EquipmentDef","BuffDef","EliteDef"]
D=J+["ItemTierDef","ItemRelationshipProvider","ItemRelationshipType","ArtifactDef","ExpansionDef","EntitlementDef","MiscPickupDef","KeyItemDef","ItemGroupProvider","ItemGroupType","CursedBookSpellDef","GameEndingDef","UnlockableDef","SurfaceDef","NetworkSoundEventDef"]
def pick(pk,labs):
    r=set()
    for l in labs: r|=B.get(l,set())&B["ContentPack:RoR2."+pk]
    return r
def save(n,es):
    with open(os.path.join(out,n+".txt"),"w",encoding="utf8",newline="\n") as f:
        for t in sorted({(ids[E[buckets[E[e][2]][1][0]][0]].replace("\\","/").split("/")[-1], ids[E[e][0]].split("[")[0]) for e in es if E[e][2]>=0}): f.write("\t".join(t)+"\n")
dl=["DLC1","DLC2","DLC3","DLC4"]
base=pick("BaseContent",L)|pick("CU8",L)|pick("Junk",J)
def U(labs): 
    r=set()
    for d in dl: r|=pick(d,labs)
    return r
A=set(LL for LL in L)
st=B["StaticByProxy"]|B["StaticByProxyExternal"]

b4=base|U(D)
save("0_nen",b4); save("0_tat_ca+legacy",base|U(L)|B["StaticByProxy"])
for l in L:
    if l not in D and U([l]): save("d_"+l,b4|U([l]))
with open(sys.argv[2]+"/../nhan.tsv","w",encoding="utf8",newline="\n") as f:
    for l in L:
        for p in ["BaseContent","CU8","Junk"]+dl:
            for e in B.get(l,set())&B["ContentPack:RoR2."+p]:
                x=E[e]
                if x[2]>=0: f.write("\t".join([l,p,ids[E[buckets[x[2]][1][0]][0]].replace("\\","/").split("/")[-1], ids[x[0]].split("[")[0]])+"\n")
