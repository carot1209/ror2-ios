// Chuyển bundle Windows (đã cài) sang iOS: đổi nền tảng đích 19 -> 9, giải nén DXT1/DXT5 thành RGBA32.
// Phép thử nạp: shader CHƯA dịch. Không bao giờ ghi vào thư mục game.
// Dùng: BundleConv <bundle vào> <bundle ra> [target, mặc định 9 = iOS; 19 = giữ Windows để đối chứng riêng bước texture]
using AssetsTools.NET; using AssetsTools.NET.Extra;
string src=Path.GetFullPath(args[0]),dst=Path.GetFullPath(args[1]);
if(dst.Contains("Epic Games",StringComparison.OrdinalIgnoreCase)||src==dst){Console.Error.WriteLine("Từ chối ghi vào thư mục game");return 2;}
var am=new AssetsManager(); var b=am.LoadBundleFile(src,true); var dirs=b.file.BlockAndDirInfo.DirectoryInfos;
for(int k=0;k<dirs.Count;k++){ if(!b.file.IsAssetsFile(k))continue; var i=am.LoadAssetsFileFromBundle(b,k,false);
 Console.WriteLine($"{dirs[k].Name}: target={i.file.Metadata.TargetPlatform} unity={i.file.Metadata.UnityVersion} typetree={i.file.Metadata.TypeTreeEnabled} assets={i.file.AssetInfos.Count}");
 i.file.Metadata.TargetPlatform=args.Length>2?uint.Parse(args[2]):9;
 foreach(var a in i.file.GetAssetsOfType(28)){ var f=am.GetBaseField(i,a); int fmt=f["m_TextureFormat"].AsInt,w=f["m_Width"].AsInt,h=f["m_Height"].AsInt,mips=f["m_MipCount"].AsInt,imgs=Math.Max(1,f["m_ImageCount"].AsInt);
  string n=f["m_Name"].AsString; if(fmt is not(10 or 12)){Console.WriteLine($"  giu {n} fmt={fmt}");continue;}
  var data=f["image data"].AsByteArray; var sd=f["m_StreamData"]; long size=sd["size"].AsLong;
  if(size>0){ var rn=Path.GetFileName(sd["path"].AsString); int ri=dirs.FindIndex(d=>d.Name==rn); if(ri<0)throw new Exception("thieu "+rn); b.file.GetFileRange(ri,out long o,out _); var s=b.file.DataReader.BaseStream; data=new byte[size]; s.Position=o+sd["offset"].AsLong; s.ReadExactly(data); }
  var outp=new MemoryStream(); int pos=0; for(int im=0;im<imgs;im++)for(int m=0;m<mips;m++){ int mw=Math.Max(1,w>>m),mh=Math.Max(1,h>>m); outp.Write(Dxt.Decode(data,ref pos,mw,mh,fmt==12)); }
  if(pos!=data.Length)throw new Exception($"{n}: doc {pos}/{data.Length}");
  var r=outp.ToArray(); f["m_TextureFormat"].AsInt=4; f["image data"].AsByteArray=r; f["m_CompleteImageSize"].AsLong=r.Length/imgs; sd["offset"].AsLong=0; sd["size"].AsLong=0; sd["path"].AsString="";
  a.SetNewData(f); Console.WriteLine($"  {n} {w}x{h} mip={mips} DXT{(fmt==12?5:1)} {data.Length} -> RGBA32 {r.Length}"); }
 dirs[k].SetNewData(i.file); }
Directory.CreateDirectory(Path.GetDirectoryName(dst)); using(var w=new AssetsFileWriter(dst)) b.file.Write(w); am.UnloadAll(true); return 0;
static class Dxt{ public static byte[] Decode(byte[] s,ref int p,int w,int h,bool five){ var o=new byte[w*h*4]; var c=new int[4,4]; var al=new int[8];
 for(int y=0;y<h;y+=4)for(int x=0;x<w;x+=4){ ulong ab=0; if(five){ al[0]=s[p];al[1]=s[p+1]; for(int q=0;q<6;q++)ab|=(ulong)s[p+2+q]<<(8*q); if(al[0]>al[1])for(int q=1;q<7;q++)al[q+1]=((7-q)*al[0]+q*al[1])/7; else{ for(int q=1;q<5;q++)al[q+1]=((5-q)*al[0]+q*al[1])/5; al[6]=0;al[7]=255;} p+=8; }
  int a=s[p]|s[p+1]<<8,b=s[p+2]|s[p+3]<<8; uint bits=BitConverter.ToUInt32(s,p+4); p+=8;
  for(int e=0;e<2;e++){int v=e==0?a:b; int r=v>>11&31,g=v>>5&63,bl=v&31; c[e,0]=r<<3|r>>2;c[e,1]=g<<2|g>>4;c[e,2]=bl<<3|bl>>2;c[e,3]=255;}
  bool four=five||a>b; for(int ch=0;ch<3;ch++){ c[2,ch]=four?(2*c[0,ch]+c[1,ch])/3:(c[0,ch]+c[1,ch])/2; c[3,ch]=four?(c[0,ch]+2*c[1,ch])/3:0; } c[2,3]=255;c[3,3]=four?255:0;
  for(int q=0;q<16;q++){ int px=x+(q&3),py=y+(q>>2); if(px>=w||py>=h)continue; int ix=(int)(bits>>(2*q)&3),d=(py*w+px)*4; o[d]=(byte)c[ix,0];o[d+1]=(byte)c[ix,1];o[d+2]=(byte)c[ix,2];o[d+3]=five?(byte)al[(int)(ab>>(3*q)&7)]:(byte)c[ix,3]; } }
 return o; } }
