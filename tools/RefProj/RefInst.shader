Shader "Spike/RefInst" {
  Properties { _MainTex ("Tex", 2D) = "white" {} _Color ("Color", Color) = (1,1,1,1) }
  SubShader { Pass {
    CGPROGRAM
    #pragma vertex vert
    #pragma fragment frag
    #pragma target 3.5
    #pragma multi_compile_instancing
    #include "UnityCG.cginc"
    sampler2D _MainTex; float4 _MainTex_ST; float _Glob;
    UNITY_INSTANCING_BUFFER_START(Props)
      UNITY_DEFINE_INSTANCED_PROP(float4, _Color)
      UNITY_DEFINE_INSTANCED_PROP(float, _Cut)
      UNITY_DEFINE_INSTANCED_PROP(float3, _Off)
    UNITY_INSTANCING_BUFFER_END(Props)
    struct appdata { float4 vertex:POSITION; float3 normal:NORMAL; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
    struct v2f { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float3 n:TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };
    v2f vert(appdata v) { v2f o; UNITY_SETUP_INSTANCE_ID(v); UNITY_TRANSFER_INSTANCE_ID(v, o);
      float3 off = UNITY_ACCESS_INSTANCED_PROP(Props, _Off);
      o.pos = UnityObjectToClipPos(v.vertex + float4(off,0)); o.n = UnityObjectToWorldNormal(v.normal); o.uv = TRANSFORM_TEX(v.uv, _MainTex); return o; }
    float4 frag(v2f i) : SV_Target { UNITY_SETUP_INSTANCE_ID(i);
      float4 c = tex2D(_MainTex, i.uv) * UNITY_ACCESS_INSTANCED_PROP(Props, _Color);
      clip(c.a - UNITY_ACCESS_INSTANCED_PROP(Props, _Cut)); return c + _Glob + float4(i.n,0); }
    ENDCG } } }
