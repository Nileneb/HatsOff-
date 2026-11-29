// Blickdichte Spielfeld-Platte (Textur × Vertexfarbe, unbeleuchtet).
// Stencil: nicht zeichnen, wo die Hand ausgeschnitten ist (Bit 2) – die echte Hand bleibt über der Platte sichtbar.
// ZWrite Off + früh in der Queue: Gegner, Loch und Effekte zeichnen immer darüber (auch Kletterer an der Seite).
Shader "FunArKiller/Board"
{
    Properties { _MainTex ("Textur", 2D) = "white" {} }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry-20" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            ZWrite Off
            Cull Off
            Stencil { Ref 2 ReadMask 2 Comp NotEqual }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
            float4 _MainTex_ST;
            CBUFFER_END
            struct A { float4 positionOS : POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            struct V { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; half4 color : COLOR; };
            V vert(A i)
            {
                V o;
                o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                o.uv = i.uv;
                o.color = i.color;
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                half3 c = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).rgb * i.color.rgb;
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
