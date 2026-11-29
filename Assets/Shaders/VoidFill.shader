// Vollbild-Quad: Leere überall, wo kein Fenster (Stencil == 0) ist.
Shader "FunArKiller/VoidFill"
{
    Properties
    {
        _TopColor ("Oben", Color) = (0.10, 0.05, 0.20, 1)
        _BottomColor ("Unten", Color) = (0.01, 0.01, 0.04, 1)
        _Stars ("Sterne", Float) = 1
        _ScreenSpace ("Screen Space", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry-25" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            ZWrite Off
            ZTest Always
            Cull Off
            
            Stencil { Ref 0 Comp Equal }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "VoidCommon.hlsl"
            struct A { float4 positionOS : POSITION; half4 color : COLOR; };
            struct V { float4 positionCS : SV_POSITION; half alpha : COLOR; float4 screenPos : TEXCOORD0; };
            V vert(A i)
            {
                V o;
                o.positionCS = VoidClipPos(i.positionOS.xyz);
                o.alpha = i.color.a;
                o.screenPos = ComputeScreenPos(o.positionCS);
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                return half4(VoidColor(i.screenPos.xy / i.screenPos.w), 1);
            }
            ENDHLSL
        }
    }
}
