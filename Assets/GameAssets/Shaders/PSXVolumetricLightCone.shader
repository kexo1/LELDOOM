Shader "LELDOOM/VolumetricLightCone"
{
    Properties
    {
        [HDR] _Color("Beam Color (HDR)", Color) = (1.5, 1.38, 0.82, 0.11)
        _FresnelPower("Edge Softness (Fresnel)", Range(0.5, 6.0)) = 2.4
        _FalloffPower("Length Falloff", Range(0.5, 4.0)) = 1.9
        _TopFade("Top Soft Fade", Range(0.01, 0.35)) = 0.08
        _CameraFadeNear("Camera Fade Near", Range(0.0, 5.0)) = 1.2
        _CameraFadeFar("Camera Fade Far", Range(0.5, 10.0)) = 3.2
        _DustShimmer("Subtle Dust Shimmer", Range(0.0, 0.25)) = 0.06
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "VolumetricCone"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha One
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _FresnelPower;
                half _FalloffPower;
                half _TopFade;
                half _CameraFadeNear;
                half _CameraFadeFar;
                half _DustShimmer;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half2 uv : TEXCOORD2;
                half fogFactor : TEXCOORD3;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

                VertexPositionInputs posInputs = GetVertexPositionInputs(input.positionOS.xyz);
                output.positionCS = posInputs.positionCS;
                output.positionWS = posInputs.positionWS;
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = input.uv;
                output.fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float3 toCam = GetCameraPositionWS() - input.positionWS;
                float camDist = length(toCam);
                half3 viewDirWS = (half3)(toCam * rcp(max(camDist, 1e-4)));
                half3 normalWS = SafeNormalize(input.normalWS);

                // Soft cylindrical silhouette fade so cone edges melt completely into night fog
                half ndotv = saturate(dot(normalWS, viewDirWS));
                half edgeFade = pow(ndotv, _FresnelPower);

                // Smooth bulb-top fade + natural inverse-power beam dissipation
                half along = saturate(input.uv.y);
                half topFade = smoothstep(0.0h, _TopFade, along);
                half lengthFade = pow(saturate(1.0h - along), _FalloffPower);

                // Fade gracefully when walking right up to/inside the light cone
                half camFade = smoothstep(_CameraFadeNear, _CameraFadeFar, (half)camDist);

                // Subtle zero-texture drifting mist variation
                half shimmer = 1.0h + _DustShimmer * sin(input.positionWS.y * 1.9 + input.positionWS.x * 0.7 - _Time.y * 0.85);

                half alpha = saturate(_Color.a * edgeFade * topFade * lengthFade * camFade * shimmer);
                half3 rgb = _Color.rgb;

                // Additive beams attenuate toward black in distance fog
                rgb = MixFogColor(rgb, half3(0.0h, 0.0h, 0.0h), input.fogFactor);
                return half4(rgb, alpha);
            }
            ENDHLSL
        }
    }
}
