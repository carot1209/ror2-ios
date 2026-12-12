Shader "Spike/RefFull" {
  Properties { _MainTex ("Tex", 2D) = "white" {} _Cube ("Cube", Cube) = "" {} _Vol ("Vol", 3D) = "" {} _Tint ("Tint", Color) = (1,1,1,1) }
  SubShader { Pass { Tags { "LightMode"="ForwardBase" }
    CGPROGRAM
    #pragma vertex vert
    #pragma fragment frag
    #pragma target 3.5
    #pragma multi_compile_fog
    #pragma multi_compile _ SPIKE_ALT
    #include "UnityCG.cginc"
    sampler2D _MainTex; samplerCUBE _Cube; sampler3D _Vol; Texture2D _Plain; SamplerState linear_clamp_sampler; UNITY_DECLARE_SHADOWMAP(_SpikeShadow);
    float4 _MainTex_ST, _Tint, _Arr[5]; float4x4 _Mats[2]; float _F; int _I;
    CBUFFER_START(SpikeBlock) float4 _BlockA; float3 _BlockB; float _BlockC; CBUFFER_END
    struct appdata { float4 vertex:POSITION; float3 normal:NORMAL; float4 tangent:TANGENT; float4 color:COLOR; float2 uv0:TEXCOORD0; float2 uv1:TEXCOORD1; float4 uv2:TEXCOORD2; };
    struct v2f { float4 pos:SV_POSITION; float4 uv:TEXCOORD0; float3 n:TEXCOORD1; float4 c:COLOR; UNITY_FOG_COORDS(2) float4 w:TEXCOORD3; };
    v2f vert(appdata v) { v2f o; float4 w = mul(unity_ObjectToWorld, v.vertex); w = mul(_Mats[_I], w); o.pos = mul(UNITY_MATRIX_VP, w); o.w = w; o.n = UnityObjectToWorldNormal(v.normal) + v.tangent.xyz * v.tangent.w;
      o.uv = float4(TRANSFORM_TEX(v.uv0,_MainTex), v.uv1) + v.uv2; o.c = v.color * _Arr[_I]; UNITY_TRANSFER_FOG(o,o.pos); return o; }
    void frag(v2f i, out float4 c0:SV_Target0, out float4 c1:SV_Target1) { float4 c = tex2D(_MainTex,i.uv.xy)*_Tint*i.c + texCUBE(_Cube,i.n)*_F + tex3D(_Vol,i.w.xyz);
      c += _Plain.Sample(linear_clamp_sampler,i.uv.zw); c *= UNITY_SAMPLE_SHADOW(_SpikeShadow,i.w.xyz); c += _BlockA*_BlockC; c.xyz += _BlockB;
      #ifdef SPIKE_ALT
      c = c.bgra;
      #endif
      UNITY_APPLY_FOG(i.fogCoord,c); c0=c; c1=float4(i.n,1); }
    ENDCG } } }
