Shader "LELDOOM/PSX Rain"
{
    Properties
    {
        _MainTex ("Particle Texture", 2D) = "white" {}
        _TintColor ("Tint Color", Color) = (1.0, 1.0, 1.0, 1.0)
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
            "PreviewType" = "Plane"
        }

        Pass
        {
            Name "PSXRainForward"
            Tags { "LightMode" = "UniversalForward" }

            // Soft Additive (matches Unity's original built-in fileID:202 Particles/Additive (Soft) 1:1)
            Blend One OneMinusSrcColor
            ColorMask RGB
            Cull Off
            Lighting Off
            ZWrite Off
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _TintColor;
            CBUFFER_END

            // Uploaded as float via Shader.SetGlobalFloat (Unity's SetGlobalInt uploads float bits on DX11!)
            float _RainExclusionCount;
            float4x4 _RainExclusionWorldToLocal[24];

            struct Attributes
            {
                float4 positionOS : POSITION;
                half4 color       : COLOR;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 uv         : TEXCOORD1;
                half4 color       : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes IN)
            {
                Varyings OUT;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);

                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                OUT.positionWS = posWS;
                OUT.positionCS = TransformWorldToHClip(posWS);
                OUT.uv = TRANSFORM_TEX(IN.uv, _MainTex);
                OUT.color = IN.color;
                return OUT;
            }

            half4 Frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);

                // Zero-physics 3D invisible exclusion boxes:
                // Clips rain cleanly inside houses/towers/tunnels while keeping outdoor rain visible through windows!
                int zoneCount = min((int)round(_RainExclusionCount), 24);
                [loop]
                for (int i = 0; i < zoneCount; i++)
                {
                    float3 localP = mul(_RainExclusionWorldToLocal[i], float4(IN.positionWS, 1.0)).xyz;
                    if (all(abs(localP) <= 0.5))
                        discard;
                }

                half4 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv);
                half4 col = IN.color * _TintColor * tex;
                col.rgb *= saturate(col.a);
                return col;
            }
            ENDHLSL
        }
    }
}
