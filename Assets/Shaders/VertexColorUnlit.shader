// Unbeleuchtet, Farbe = Vertexfarbe × _Color (Loch-Innenwände, glühender Rand).
Shader "FunArKiller/VertexColorUnlit"
{
    Properties { _Color ("Tint", Color) = (1,1,1,1) }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
        half4 _Color;
        CBUFFER_END
        struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; };
        struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; };
        Varyings vert(Attributes i) { Varyings o; o.positionCS = TransformObjectToHClip(i.positionOS.xyz); o.color = i.color * _Color; return o; }
        half4 frag(Varyings i) : SV_Target { return half4(i.color.rgb, 1); }
        ENDHLSL
        Pass
        {
            Name "Unlit"
            Tags { "LightMode"="UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask R
            Cull Off
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            ENDHLSL
        }
    }
}
