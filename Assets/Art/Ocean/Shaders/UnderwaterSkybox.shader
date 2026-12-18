// Fondo submarino: degradado vertical (turquesa claro arriba, azul profundo abajo) con un
// resplandor suave en la dirección del sol. UnderwaterAtmosphere publica como variables globales
// el color del horizonte (= color de la niebla, para que los peces lejanos se fundan con el fondo)
// y la dirección del sol; sin ese componente se usan los valores por defecto del shader.
Shader "Cardumen/UnderwaterSkybox"
{
    Properties
    {
        [HDR] _TopColor ("Top Color", Color) = (0.45, 0.88, 0.92, 1)
        _BottomColor ("Bottom Color", Color) = (0.005, 0.03, 0.08, 1)
        _TopExponent ("Top Exponent", Range(0.1, 8)) = 1.4
        _BottomExponent ("Bottom Exponent", Range(0.1, 8)) = 0.6
        [HDR] _SunColor ("Sun Glow Color", Color) = (1.3, 1.35, 1.2, 1)
        _SunPower ("Sun Glow Power", Range(1, 400)) = 40
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _TopColor;
                half4 _BottomColor;
                half _TopExponent;
                half _BottomExponent;
                half4 _SunColor;
                half _SunPower;
            CBUFFER_END

            // Globales de UnderwaterAtmosphere.
            half4 _CardumenHorizonColor;
            float4 _CardumenSunDirection;

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 direction : TEXCOORD0; };

            Varyings vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.direction = input.positionOS.xyz;
                return o;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 d = normalize(input.direction);
                half up = pow(saturate(d.y), _TopExponent);
                half down = pow(saturate(-d.y), _BottomExponent);
                half3 horizon = _CardumenHorizonColor.a > 0 ? _CardumenHorizonColor.rgb : half3(0.05, 0.38, 0.52);
                float3 sunDir = dot(_CardumenSunDirection.xyz, _CardumenSunDirection.xyz) > 0 ? _CardumenSunDirection.xyz : float3(0.3, 1, 0.2);
                half3 col = lerp(horizon, _TopColor.rgb, up);
                col = lerp(col, _BottomColor.rgb, down);
                half sun = pow(saturate(dot(d, normalize(sunDir))), _SunPower);
                col += _SunColor.rgb * sun * saturate(d.y * 4.0);
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
