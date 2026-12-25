//Stylized Grass Shader
//Staggart Creations (http://staggart.xyz)
//Copyright protected under Unity Asset Store EULA

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"
#ifndef UNIVERSAL_INPUT_SURFACE_DEPRECATED_INCLUDED
#define UNIVERSAL_INPUT_SURFACE_DEPRECATED_INCLUDED
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceData.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/DebugMipmapStreamingMacros.hlsl"

TEXTURE2D(_BaseMap);
SAMPLER(sampler_BaseMap);
UNITY_TEXTURE_STREAMING_DEBUG_VARS_FOR_TEX(_BaseMap);
TEXTURE2D(_BumpMap);
SAMPLER(sampler_BumpMap);
TEXTURE2D(_EmissionMap);
SAMPLER(sampler_EmissionMap);

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceInputFunctions.deprecated.hlsl"
#endif

CBUFFER_START(UnityPerMaterial)
float4 _BaseColor;
float4 _BaseMap_ST;
float4 _BumpMap_ST;
float4 _HueVariation;
float4 _BendTint;
float4 _EmissionColor;
half4 _WindDirection;
half _ColorMapStrength;
half _ColorMapHeight;
half4 _ScalemapInfluence;
half _Cutoff;
half _DetailScale;
half _Smoothness;
half _TranslucencyDirect;
half _TranslucencyIndirect;
half _TranslucencyOffset;
half _TranslucencyFalloff;
half _OcclusionStrength;
half _VertexDarkening;
half _BumpScale;

half _NormalFlattening;
half _NormalSpherify;
half _NormalSpherifyMask;
half _NormalFlattenDepthNormals;
//X: Spherify
//Y: Spherify tip mask
//Z: Flatten bottom
//W:

bool _FadingOn;
half4 _FadeFar;
half4 _FadeNear;
half _FadeAngleThreshold;

//Bending
half _BendPushStrength;
half _BendMode;
half _BendFlattenStrength;
half _PerspectiveCorrection;

//Wind
half _WindAmbientStrength;
half _WindSpeed;
half _WindVertexRand;
half _WindObjectRand;
half _WindRandStrength;
half _WindSwinging;
half _WindGustStrength;
half _WindGustFreq;
half _WindGustTint;

half4 _LODDebugColor;

CBUFFER_END

#if defined(UNITY_DOTS_INSTANCING_ENABLED)
UNITY_DOTS_INSTANCING_START(MaterialPropertyMetadata)
    UNITY_DOTS_INSTANCED_PROP(float4, _BaseColor)
UNITY_DOTS_INSTANCING_END(MaterialPropertyMetadata)

#define _BaseColor UNITY_ACCESS_DOTS_INSTANCED_PROP(float4, _BaseColor)
#endif