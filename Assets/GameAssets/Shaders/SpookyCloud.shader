Shader "LELDOOM/Spooky Cloud"
{
    Properties
    {
        _CoreColor ("Storm Belly Color", Color) = (0.04, 0.05, 0.08, 1.0)
        _MidColor ("Cloud Midtone Color", Color) = (0.16, 0.19, 0.25, 1.0)
        _RimColor ("Moonlit Edge Color", Color) = (0.48, 0.56, 0.68, 1.0)
        _Coverage ("Cloud Coverage", Range(0.0, 1.0)) = 0.54
        _Density ("Cloud Opacity", Range(0.0, 1.5)) = 0.92
        _CloudScale ("Cloud Scale", Range(0.5, 6.0)) = 2.4
        _WindSpeed ("Wind Speed", Range(0.0, 1.0)) = 0.12
        _WindDir ("Wind Direction (XZ)", Vector) = (1.0, 0.35, 0, 0)
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent-100"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "SpookyCloudDome"
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            // Global smooth-integrated cloud drift driven by PsxPineWindController (PSXTreeWind)
            float4 _PSXPine_CloudWind; // xy = integrated XZ scroll offset, z = 1 if active, w = live wind strength

            CBUFFER_START(UnityPerMaterial)
                half4 _CoreColor;
                half4 _MidColor;
                half4 _RimColor;
                half _Coverage;
                half _Density;
                half _CloudScale;
                half _WindSpeed;
                float4 _WindDir;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
            };

            half Hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.53);
                return (half)frac(p.x * p.y);
            }

            half ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                half a = Hash21(i);
                half b = Hash21(i + float2(1.0, 0.0));
                half c = Hash21(i + float2(0.0, 1.0));
                half d = Hash21(i + float2(1.0, 1.0));
                return lerp(lerp(a, b, (half)f.x), lerp(c, d, (half)f.x), (half)f.y);
            }

            half FBM2(float2 p)
            {
                const float2x2 rot = float2x2(0.8, -0.6, 0.6, 0.8);
                half v = ValueNoise(p) * 0.65h;
                p = mul(rot, p) * 2.04 + float2(11.7, 5.3);
                v += ValueNoise(p) * 0.35h;
                return v;
            }

            half FBM3(float2 p)
            {
                const float2x2 rot = float2x2(0.8, -0.6, 0.6, 0.8);
                half v = ValueNoise(p) * 0.54h;
                p = mul(rot, p) * 2.04 + float2(11.7, 5.3);
                v += ValueNoise(p) * 0.29h;
                p = mul(rot, p) * 2.04 + float2(11.7, 5.3);
                v += ValueNoise(p) * 0.17h;
                return v;
            }

            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                return OUT;
            }

            half4 Frag(Varyings IN) : SV_Target
            {
                // Project view ray onto curved upper sky plane for natural perspective & infinite horizon
                float3 viewDir = normalize(IN.positionWS - GetCameraPositionWS());
                if (viewDir.y <= 0.01) discard;

                // Soft fade near horizon so clouds blend seamlessly behind distant trees & mountains
                half horizonFade = smoothstep(0.03h, 0.28h, (half)viewDir.y);

                float2 skyUV = viewDir.xz / (viewDir.y + 0.22);
                float2 wind = (_PSXPine_CloudWind.z > 0.5)
                    ? _PSXPine_CloudWind.xy
                    : normalize(_WindDir.xy + float2(0.0001, 0.0)) * (_Time.y * _WindSpeed);

                // Domain-warped 2-layer scrolling storm deck (9 octaves total instead of 20 -> ~2.6x faster GPU!)
                float2 uv1 = skyUV * _CloudScale - wind;
                half warp = FBM2(uv1 * 0.75 + wind * 0.35);
                float2 warpedUV1 = uv1 + float2(warp * 0.85, -warp * 0.55);
                half deck = FBM3(warpedUV1);
                half wisps = FBM2(skyUV * (_CloudScale * 1.9) - wind * 1.55 + float2(deck * 0.5, 0.0));

                half combined = deck * 0.72h + wisps * 0.28h;

                // Shape clear spooky breaks where stars & aurora shine through
                half threshold = 1.0h - _Coverage;
                half cloudMask = smoothstep(threshold - 0.14h, threshold + 0.28h, combined);

                // Early-out clear night sky pixels before computing moonlight billow shading!
                half alpha = saturate(cloudMask * _Density * horizonFade);
                if (alpha <= 0.004h) discard;

                // Directional moonlight lighting across cloud billows + silver lining near the moon
                float2 lightOffset = normalize(_MainLightPosition.xz + float2(0.001, 0.001)) * 0.16;
                half deckLit = FBM2(warpedUV1 + lightOffset);
                half billowLight = saturate((deck - deckLit) * 2.8h + 0.35h);

                // Moon forward-scatter silver lining on thinner cloud edges
                half moonDot = saturate((half)dot(viewDir, normalize(_MainLightPosition.xyz)));
                half silverLining = pow(moonDot, 5.0h) * (1.0h - cloudMask * 0.55h) * 0.75h;

                // Thick storm bellies stay dark charcoal (blocking stars), edges & billows catch cold moonlight
                half thickness = smoothstep(0.15h, 0.9h, cloudMask);
                half3 col = lerp(_MidColor.rgb, _CoreColor.rgb, thickness * 0.82h);
                col = lerp(col, _RimColor.rgb, saturate(billowLight * (1.0h - thickness * 0.55h) + silverLining));

                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
