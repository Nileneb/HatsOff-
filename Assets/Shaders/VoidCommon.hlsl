// Gemeinsame Farbe der "Leere" (Hintergrund außerhalb von Spielfeld und Hand).
#ifndef FUNARKILLER_VOID_COMMON
#define FUNARKILLER_VOID_COMMON
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

CBUFFER_START(UnityPerMaterial)
half4 _TopColor;
half4 _BottomColor;
float _Stars;
float _ScreenSpace;
CBUFFER_END

float VoidHash21(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }

half3 VoidColor(float2 screenUV)
{
    half3 c = lerp(_BottomColor.rgb, _TopColor.rgb, saturate(screenUV.y));
    // Sterne: Raster-Hash, langsames Funkeln.
    float2 grid = screenUV * float2(_ScreenParams.x / _ScreenParams.y, 1) * 90.0;
    float h = VoidHash21(floor(grid));
    float2 f = frac(grid) - 0.5;
    float star = step(0.985, h) * smoothstep(0.12, 0.0, length(f)) * (0.6 + 0.4 * sin(_Time.y * (1.0 + h * 3.0) + h * 40.0));
    return c + star * _Stars * half3(0.8, 0.85, 1.0);
}

// _ScreenSpace = 1: Positionen sind Clip-Koordinaten (auf der CPU berechnet).
float4 VoidClipPos(float3 positionOS)
{
    if (_ScreenSpace > 0.5)
        return float4(positionOS.x, positionOS.y * _ProjectionParams.x, 0.5, 1);
    return TransformObjectToHClip(positionOS);
}
#endif
