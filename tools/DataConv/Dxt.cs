// Giải DXT1/DXT5 thành RGBA32. Chép nguyên từ BundleConv (đã kiểm trên iPhone 13/12/2026), không sửa.
static class Dxt{ public static byte[] Decode(byte[] s,ref int p,int w,int h,bool five){ var o=new byte[w*h*4]; var c=new int[4,4]; var al=new int[8];
 for(int y=0;y<h;y+=4)for(int x=0;x<w;x+=4){ ulong ab=0; if(five){ al[0]=s[p];al[1]=s[p+1]; for(int q=0;q<6;q++)ab|=(ulong)s[p+2+q]<<(8*q); if(al[0]>al[1])for(int q=1;q<7;q++)al[q+1]=((7-q)*al[0]+q*al[1])/7; else{ for(int q=1;q<5;q++)al[q+1]=((5-q)*al[0]+q*al[1])/5; al[6]=0;al[7]=255;} p+=8; }
  int a=s[p]|s[p+1]<<8,b=s[p+2]|s[p+3]<<8; uint bits=BitConverter.ToUInt32(s,p+4); p+=8;
  for(int e=0;e<2;e++){int v=e==0?a:b; int r=v>>11&31,g=v>>5&63,bl=v&31; c[e,0]=r<<3|r>>2;c[e,1]=g<<2|g>>4;c[e,2]=bl<<3|bl>>2;c[e,3]=255;}
  bool four=five||a>b; for(int ch=0;ch<3;ch++){ c[2,ch]=four?(2*c[0,ch]+c[1,ch])/3:(c[0,ch]+c[1,ch])/2; c[3,ch]=four?(c[0,ch]+2*c[1,ch])/3:0; } c[2,3]=255;c[3,3]=four?255:0;
  for(int q=0;q<16;q++){ int px=x+(q&3),py=y+(q>>2); if(px>=w||py>=h)continue; int ix=(int)(bits>>(2*q)&3),d=(py*w+px)*4; o[d]=(byte)c[ix,0];o[d+1]=(byte)c[ix,1];o[d+2]=(byte)c[ix,2];o[d+3]=five?(byte)al[(int)(ab>>(3*q)&7)]:(byte)c[ix,3]; } }
 return o; } }
