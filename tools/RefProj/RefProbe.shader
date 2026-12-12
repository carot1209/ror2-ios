Shader "Spike/RefProbe" {
  Properties { _MainTex ("Tex", 2D) = "white" {} _MaskTex ("Mask", 2D) = "white" {} _Tint ("Tint", Color) = (1,1,1,1) }
  SubShader { Tags { "Queue"="Transparent" } Pass { Blend SrcAlpha OneMinusSrcAlpha ZWrite Off
    CGPROGRAM
    #pragma vertex vert
    #pragma fragment frag
    #pragma multi_compile_fog
    #include "UnityCG.cginc"
    sampler2D _MainTex, _MaskTex; float4 _MainTex_ST; float4 _Tint;
    struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; UNITY_FOG_COORDS(1) };
    v2f vert(appdata_base v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = TRANSFORM_TEX(v.texcoord, _MainTex); UNITY_TRANSFER_FOG(o, o.pos); return o; }
    fixed4 frag(v2f i) : SV_Target { fixed4 c = tex2D(_MainTex, i.uv) * tex2D(_MaskTex, i.uv).a * _Tint; UNITY_APPLY_FOG(i.fogCoord, c); return c; }
    ENDCG } } }
