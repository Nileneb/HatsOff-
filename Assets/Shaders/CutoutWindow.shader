// Markiert "Fenster" im Stencil-Buffer (Bit 1 = Feld, Bit 2 = Hand): dort bleibt das echte Kamerabild sichtbar.
// Die Platte (Board) spart Bit 2 aus, damit die echte Hand über ihr sichtbar bleibt.
// _ScreenSpace = 1: Vertex-Positionen sind bereits Clip-Koordinaten (Hand-Umriss, auf der CPU berechnet).
Shader "FunArKiller/CutoutWindow"
{
    Properties { _ScreenSpace ("Screen Space", Float) = 0 _StencilRef ("Stencil Bit (1 = Feld, 2 = Hand)", Float) = 1 }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry-30" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            ColorMask 0
            ZWrite Off
            ZTest Always
            Cull Off
            Stencil { Ref [_StencilRef] WriteMask [_StencilRef] Comp Always Pass Replace }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial)
            float _ScreenSpace;
            CBUFFER_END
            struct A { float4 positionOS : POSITION; };
            struct V { float4 positionCS : SV_POSITION; };
            V vert(A i)
            {
                V o;
                if (_ScreenSpace > 0.5)
                    o.positionCS = float4(i.positionOS.x, i.positionOS.y * _ProjectionParams.x, 0.5, 1);
                else
                    o.positionCS = TransformObjectToHClip(i.positionOS.xyz);
                return o;
            }
            half4 frag(V i) : SV_Target { return 0; }
            ENDHLSL
        }
    }
}
