// Dịch một file DXBC (đã có RDEF) sang Metal bằng HLSLcc.  hlslcc_cli <vào.dxbc> <ra.metal>
#include "hlslcc.h"
#include <cstdio>
#include <string>
#include <vector>
static FILE* gOut=nullptr;
struct R : HLSLccReflection {
  void OnDiagnostics(const std::string& e,int l,bool err) override { fprintf(stderr,"%s: %s (%d)\n",err?"LOI":"canh bao",e.c_str(),l); }
  void OnConstantBufferBinding(const std::string& n,int i) override { if(gOut)fprintf(gOut,"cb %s %d\n",n.c_str(),i); }
  void OnTextureBinding(const std::string& n,int i,int s,bool,HLSLCC_TEX_DIMENSION d,bool) override { if(gOut)fprintf(gOut,"tex %s %d %d dim=%d\n",n.c_str(),i,s,(int)d); }
  void OnBufferBinding(const std::string& n,int i,bool u) override { if(gOut)fprintf(gOut,"buf %s %d %d\n",n.c_str(),i,(int)u); }
  void OnInputBinding(const std::string& n,int i) override { if(gOut)fprintf(gOut,"in %s %d\n",n.c_str(),i); }
};

static bool one(const std::string& in,const std::string& out){ FILE* f=fopen(in.c_str(),"rb"); if(!f) return false; fseek(f,0,SEEK_END); std::vector<char> b(ftell(f)); rewind(f); fread(b.data(),1,b.size(),f); fclose(f);
  GlExtensions ext={}; GLSLCrossDependencyData dep; HLSLccSamplerPrecisionInfo sp; R r; GLSLShader o; gOut=fopen((out+".bind").c_str(),"wb");
  unsigned fl=HLSLCC_FLAG_UNIFORM_BUFFER_OBJECT|HLSLCC_FLAG_TRANSLATE_MATRICES|HLSLCC_FLAG_REMOVE_UNUSED_GLOBALS|HLSLCC_FLAG_METAL_SHADOW_SAMPLER_LINEAR|HLSLCC_FLAG_MOBILE_TARGET;
  int ok=0; try{ ok=TranslateHLSLFromMem(b.data(),fl,LANG_METAL,&ext,&dep,sp,r,&o); }catch(...){ ok=0; } fclose(gOut); gOut=nullptr; if(!ok||o.sourceCode.empty()) return false;
  f=fopen(out.c_str(),"wb"); fwrite(o.sourceCode.data(),1,o.sourceCode.size(),f); fclose(f); return true; }
// hlslcc_cli <danh sách> <thư mục vào> <thư mục ra>: mỗi dòng một tên; in OK/FAIL từng dòng
int main(int c,char** v){ if(c<4) return 2; FILE* l=fopen(v[1],"rb"); if(!l) return 2; char n[300]; while(fscanf(l,"%299s",n)==1){ printf("BEGIN %s\n",n); fflush(stdout); bool ok=one(std::string(v[2])+"/"+n+".dxbc",std::string(v[3])+"/"+n+".metal"); printf("%s %s\n",ok?"OK":"FAIL",n); fflush(stdout);} return 0; }
