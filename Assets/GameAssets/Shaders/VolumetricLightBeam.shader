Shader "LELDOOM/Volumetric Light Beam"
{
    Properties
    {
        [HDR] _BeamColor ("Beam Color", Color) = (1.0, 0.92, 0.58, 0.32)
        _Intensity ("Intensity", Range(0.0, 3.0)) = 0.85
        _FresnelPower ("Edge Softness", Range(0.5, 6.0)) = 2.4
        _DistanceFade ("Distance Falloff", Range(0.5, 4.0)) = 1.65
        _SoftFadeDistance ("Ground Soft Fade", Range(0.05, 5.0)) = 1.5
        _CameraFadeDistance ("Camera Fade Distance", Range(0.1, 4.0)) = 1.2
        _NoiseStrength ("Fog Wisp Strength", Range(0.0, 0.8)) = 0.32
        _NoiseScale ("Fog Wisp Scale", Range(0.1, 2.0)) = 0.45
        _NoiseSpeed ("Fog Drift Speed", Range(0.0, 2.0)) = 0.35
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+50"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "VolumetricBeam"
            Blend SrcAlpha One
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BeamColor;
                half _Intensity;
                half _FresnelPower;
                half _DistanceFade;
                half _SoftFadeDistance;
                half _CameraFadeDistance;
                half _NoiseStrength;
                half _NoiseScale;
                half _NoiseSpeed;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS    : TEXCOORD1;
                float2 uv         : TEXCOORD2;
                float4 screenPos  : TEXCOORD3;
            };

            // Fast lightweight 3D fog-wisp noise (zero texture lookups)
            half FogNoise(float3 p)
            {
                float3 i = floor(p);
                float3 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);

                float n = i.x + i.y * 57.0 + 113.0 * i.z;
                float a = frac(sin(n) * 43758.5453);
                float b = frac(sin(n + 1.0) * 43758.5453);
                float c = frac(sin(n + 57.0) * 43758.5453);
                float d = frac(sin(n + 58.0) * 43758.5453);
                float e = frac(sin(n + 113.0) * 43758.5453);
                float f1 = frac(sin(n + 114.0) * 43758.5453);
                float g = frac(sin(n + 170.0) * 43758.5453);
                float h = frac(sin(n + 171.0) * 43758.5453);

                float x0 = lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
                float x1 = lerp(lerp(e, f1, f.x), lerp(g, h, f.x), f.y);
                return (half)lerp(x0, x1, f.z);
            }

            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS = (half3)TransformObjectToWorldNormal(IN.normalOS);
                OUT.uv = IN.uv;
                OUT.screenPos = ComputeScreenPos(posInputs.positionCS);
                return OUT;
            }

            half4 Frag(Varyings IN) : SV_Target
            {
                float3 camVec = GetCameraPositionWS() - IN.positionWS;
                float camDist = length(camVec);
                half3 viewDirWS = (half3)(camVec / max(camDist, 0.0001));
                half3 normalWS = normalize(IN.normalWS);

                // Soft hazy cone edges via view-angle Fresnel
                half ndotv = abs(dot(normalWS, viewDirWS));
                half edgeFade = pow(saturate(ndotv), _FresnelPower);

                // Longitudinal fade: bright core near lens, dissolves smoothly into fog
                half nearCap = smoothstep(0.0h, 0.06h, (half)IN.uv.y);
                half farFade = pow(saturate(1.0h - (half)IN.uv.y), _DistanceFade);

                // Fade gently when walking right up to the beam
                half camFade = saturate((half)(camDist / max(_CameraFadeDistance, 0.05h)));

                // Soft intersection against ground/grass/van using scene depth
                float2 screenUV = IN.screenPos.xy / max(IN.screenPos.w, 0.0001);
                float rawDepth = SampleSceneDepth(screenUV);
                float sceneEyeZ = LinearEyeDepth(rawDepth, _ZBufferParams);
                float beamEyeZ = IN.screenPos.w;
                half depthFade = saturate((half)((sceneEyeZ - beamEyeZ) / max(_SoftFadeDistance, 0.05h)));

                // Animated drifting fog wisps inside the beam
                float t = _Time.y * _NoiseSpeed;
                float3 np = IN.positionWS * _NoiseScale + float3(t * 0.6, t * 0.2, -t * 0.45);
                half wisp = FogNoise(np) * 0.65h + FogNoise(np * 2.1 + 7.3) * 0.35h;
                half fogMod = lerp(1.0h, 0.55h + wisp * 0.9h, _NoiseStrength);

                half alpha = _BeamColor.a * _Intensity * edgeFade * nearCap * farFade * camFade * depthFade * fogMod;
                return half4(_BeamColor.rgb, saturate(alpha));
            }
            ENDHLSL
        }
    }
}
