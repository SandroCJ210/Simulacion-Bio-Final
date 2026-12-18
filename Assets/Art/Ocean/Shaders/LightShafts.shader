// Rayos de sol submarinos baratos: todos los rayos están en una sola malla (LightShaftField),
// un quad por rayo. El vértice orienta cada quad hacia la cámara girando alrededor del eje del
// rayo (billboard cilíndrico). Aditivo, sin escritura de profundidad, atenuado por la niebla.
//   POSITION  = punto superior del rayo (espacio objeto)
//   TEXCOORD0 = (lado -1..1, v 0..1 de arriba a abajo)
//   TEXCOORD1 = (ancho arriba, ancho abajo, longitud, fase)
//   COLOR.a   = intensidad relativa del rayo
Shader "Cardumen/LightShafts"
{
    Properties
    {
        [HDR] _Color ("Color", Color) = (0.55, 0.9, 1.0, 1)
        _Intensity ("Intensity", Range(0, 2)) = 0.18
        _ShaftDirection ("Shaft Direction (downwards)", Vector) = (0.25, -1, 0.15, 0)
        _FlickerSpeed ("Flicker Speed", Range(0, 4)) = 0.6
        _FlickerAmount ("Flicker Amount", Range(0, 1)) = 0.35
        _NearFade ("Near Fade Start, Range", Vector) = (2, 10, 0, 0)
        _EdgeSoftness ("Edge Softness", Range(0.5, 6)) = 2
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" "RenderPipeline" = "UniversalPipeline" }
        Blend One One
        ZWrite Off
        Cull Off

        Pass
        {
            Name "LightShafts"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Intensity;
                float4 _ShaftDirection;
                half _FlickerSpeed;
                half _FlickerAmount;
                float4 _NearFade;
                half _EdgeSoftness;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                float4 shaft : TEXCOORD1;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half intensity : TEXCOORD1;
                float fogFactor : TEXCOORD2;
            };

            Varyings vert(Attributes input)
            {
                Varyings o;
                float3 axis = normalize(_ShaftDirection.xyz);
                float3 top = TransformObjectToWorld(input.positionOS.xyz);
                float3 p = top + axis * (input.uv.y * input.shaft.z);
                float3 toCamera = _WorldSpaceCameraPos - p;
                float3 side = cross(axis, toCamera);
                float sideLen = length(side);
                side = sideLen > 1e-4 ? side / sideLen : float3(1, 0, 0);
                float width = lerp(input.shaft.x, input.shaft.y, input.uv.y);
                p += side * (input.uv.x * width * 0.5);

                float3 viewDir = normalize(_WorldSpaceCameraPos - p);
                float distCam = length(_WorldSpaceCameraPos - p);
                half alongAxis = abs(dot(viewDir, axis));
                half viewFade = 1.0 - alongAxis * alongAxis * alongAxis * alongAxis;
                half nearFade = saturate((distCam - _NearFade.x) / max(_NearFade.y, 0.01));
                half flicker = 1.0 - _FlickerAmount * (0.5 + 0.5 * sin(_Time.y * _FlickerSpeed + input.shaft.w * 6.2831853));

                o.positionCS = TransformWorldToHClip(p);
                o.uv = input.uv;
                o.intensity = input.color.a * viewFade * nearFade * flicker;
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings input) : SV_Target
            {
                half edge = saturate(1.0 - input.uv.x * input.uv.x);
                edge = pow(edge, _EdgeSoftness);
                half v = input.uv.y;
                half vertical = smoothstep(0.0, 0.12, v) * pow(saturate(1.0 - v), 1.6);
                half3 col = _Color.rgb * (_Intensity * edge * vertical * input.intensity);
                col = MixFogColor(col, half3(0, 0, 0), input.fogFactor);
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
