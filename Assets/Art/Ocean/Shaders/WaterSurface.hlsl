// Funciones del Shader Graph WaterSurface (nodos Custom Function, modo File).
// Superficie del agua vista sobre todo desde abajo: olas suaves en el vértice,
// ventana de Snell (zona clara) y reflexión interna total (zona oscura) en el fragmento.
#ifndef CARDUMEN_WATER_SURFACE_INCLUDED
#define CARDUMEN_WATER_SURFACE_INCLUDED

// Globales publicadas por UnderwaterAtmosphere: color de niebla y (densidad, exp², activa, -).
half4 _CardumenHorizonColor;
float4 _CardumenWaterFog;

// Suma de cuatro ondas direccionales. Devuelve la altura en [-1, 1] aprox. y su gradiente.
float CardumenWaves(float2 p, float t, float wavelength, out float2 grad)
{
    float k = 6.2831853 / max(wavelength, 0.01);
    float2 d0 = normalize(float2(1.0, 0.35));
    float2 d1 = normalize(float2(-0.55, 1.0));
    float2 d2 = normalize(float2(0.8, -0.65));
    float2 d3 = normalize(float2(-0.25, -1.0));
    float a0 = 0.45, a1 = 0.30, a2 = 0.15, a3 = 0.10;
    float k0 = k, k1 = k * 1.37, k2 = k * 2.11, k3 = k * 2.93;
    float s0 = dot(d0, p) * k0 + t * 1.00;
    float s1 = dot(d1, p) * k1 + t * 1.21;
    float s2 = dot(d2, p) * k2 + t * 1.63;
    float s3 = dot(d3, p) * k3 + t * 1.97;
    grad = d0 * (a0 * k0 * cos(s0)) + d1 * (a1 * k1 * cos(s1)) + d2 * (a2 * k2 * cos(s2)) + d3 * (a3 * k3 * cos(s3));
    return a0 * sin(s0) + a1 * sin(s1) + a2 * sin(s2) + a3 * sin(s3);
}

void WaterVertex_float(float3 PositionOS, float Amplitude, float Wavelength, float Speed, out float3 OutPositionOS)
{
    float3 positionWS = TransformObjectToWorld(PositionOS);
    float2 grad;
    positionWS.y += CardumenWaves(positionWS.xz, _Time.y * Speed, Wavelength, grad) * Amplitude;
    OutPositionOS = TransformWorldToObject(positionWS);
}

void WaterSurface_float(float3 PositionWS, float4 ShallowColor, float4 DeepColor, float4 HighlightColor,
                        float Amplitude, float Wavelength, float Speed, float NormalStrength, float Opacity,
                        out float3 Color, out float Alpha)
{
    float t = _Time.y * Speed;
    float2 gBig, gSmall;
    CardumenWaves(PositionWS.xz, t, Wavelength, gBig);
    float ripple = CardumenWaves(PositionWS.xz * 2.7 + float2(13.1, 7.7), t * 1.8, Wavelength, gSmall);
    float2 grad = (gBig + gSmall * 0.45) * Amplitude * NormalStrength;
    float3 n = normalize(float3(-grad.x, 1.0, -grad.y));

    float3 toCamera = normalize(_WorldSpaceCameraPos - PositionWS);
    float below = step(_WorldSpaceCameraPos.y, PositionWS.y);
    float3 facing = below > 0.5 ? -n : n;
    float cosV = saturate(dot(toCamera, facing));

    // Desde abajo: ventana de Snell (~48.6° respecto a la vertical, cos ≈ 0.66).
    float window = smoothstep(0.58, 0.74, cosV);
    float3 underCol = lerp(DeepColor.rgb, ShallowColor.rgb, window);
    float sparkle = pow(cosV, 18.0) * (0.55 + 0.45 * ripple);
    underCol += HighlightColor.rgb * sparkle;

    // Desde arriba (poco habitual en la demo): Fresnel simple.
    float fresnel = pow(1.0 - cosV, 4.0);
    float3 overCol = lerp(DeepColor.rgb, ShallowColor.rgb * 0.6, fresnel) + HighlightColor.rgb * pow(cosV, 60.0) * 0.3;

    Color = lerp(overCol, underCol, below);

    // Niebla submarina: la superficie lejana se funde con el horizonte del agua.
    if (_CardumenWaterFog.z > 0.5)
    {
        float fd = _CardumenWaterFog.x * distance(_WorldSpaceCameraPos, PositionWS);
        float f = _CardumenWaterFog.y > 0.5 ? exp(-fd * fd) : exp(-fd);
        Color = lerp(_CardumenHorizonColor.rgb, Color, f);
    }
    Alpha = saturate(Opacity * lerp(0.85, 1.0, below));
}

#endif
