#ifndef LELDOOM_PSX_PINE_WIND_INCLUDED
#define LELDOOM_PSX_PINE_WIND_INCLUDED

#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

// Unified global Wind Fan uniforms driven by PsxPineWindController (PSXTreeWind in scene)
float4 _PSXPine_WindDir;       // xyz = world wind dir, w = smooth damped wind strength
float4 _PSXPine_TrunkParams;   // x = trunkSway, y = trunkSpeed, z = gustIrregularity, w = 1 if active
float4 _PSXPine_BranchParams;  // x = branchSway, y = branchTurbulence, z = branchSpeed, w = gustBurst (0..1)
float4 _PSXPine_PhaseTime;     // x = integrated trunkPhaseTime, y = integrated branchPhaseTime

// Identical UnityPerMaterial CBUFFER across all passes (ForwardLit, ShadowCaster, DepthOnly):
// Keeps Terrain tree batches GPU-instanced while making single-tree & scene draws 100% SRP Batcher compatible!
CBUFFER_START(UnityPerMaterial)
    half4 _BaseColor;
    half _Saturation;
    half _Cutoff;
    half _AmbientScale;
CBUFFER_END

float4 PineSmoothCurve(float4 x)
{
    return x * x * (3.0 - 2.0 * x);
}

float4 PineTriangleWave(float4 x)
{
    return abs(frac(x + 0.5) * 2.0 - 1.0);
}

// Smooth oscillation in [-1, 1]
float4 PineSmoothOsc(float4 x)
{
    return (PineSmoothCurve(PineTriangleWave(x)) - 0.5) * 2.0;
}

// Ultra-fast sin-free 3D->3D ALU hash (replaces 6 expensive SFU sin() calls with 1 vectorized ALU block!)
float3 PineHash33(float3 p3)
{
    p3 = frac(p3 * float3(0.1031, 0.1030, 0.0973));
    p3 += dot(p3, p3.yxz + 33.33);
    return frac((p3.xxy + p3.yxx) * p3.zyx);
}

// True smooth rsqrt limiter (tanh-like): preserves full strength at normal/moderate angles,
// smoothly asymptotes to +-maxAngle in heavy storms without cutting motion in half!
float PineSoftAngle(float angle, float maxAngle)
{
    float x = angle / max(maxAngle, 0.01);
    return angle * rsqrt(1.0 + x * x);
}

// Strict orthogonal Rodrigues 3D rotation matrix (zero stretching / zero branch resizing)
float3x3 PineRotMatrix(float3 axis, float angle)
{
    float s, c;
    sincos(angle, s, c);
    float oc = 1.0 - c;
    return float3x3(
        oc * axis.x * axis.x + c,           oc * axis.x * axis.y - axis.z * s,  oc * axis.z * axis.x + axis.y * s,
        oc * axis.x * axis.y + axis.z * s,  oc * axis.y * axis.y + c,           oc * axis.y * axis.z - axis.x * s,
        oc * axis.z * axis.x - axis.y * s,  oc * axis.y * axis.z + axis.x * s,  oc * axis.z * axis.z + c
    );
}

void ApplyPineWind(
    inout float3 positionOS,
    inout float3 normalOS,
    float4 tangentOS,
    half4 vtxColor)
{
    half tumbleWeight = vtxColor.g;
    half branchRand = vtxColor.b;
    half encodedAxisY = vtxColor.a;

    bool hasFan = _PSXPine_TrunkParams.w > 0.5;

    float3 windDirWS;
    float rawWind;
    float trunkSway;
    float gustIrreg;
    float branchSway;
    float branchTurb;
    float globalBurst;
    float trunkTimeBase;
    float branchTimeBase;

    if (hasFan)
    {
        windDirWS      = dot(_PSXPine_WindDir.xyz, _PSXPine_WindDir.xyz) > 0.0001
                            ? normalize(_PSXPine_WindDir.xyz)
                            : float3(0.0, 0.0, 1.0);
        rawWind        = max(_PSXPine_WindDir.w, 0.0);
        trunkSway      = max(_PSXPine_TrunkParams.x, 0.0);
        gustIrreg      = saturate(_PSXPine_TrunkParams.z);
        branchSway     = max(_PSXPine_BranchParams.x, 0.0);
        branchTurb     = max(_PSXPine_BranchParams.y, 0.0);
        globalBurst    = saturate(_PSXPine_BranchParams.w);
        trunkTimeBase  = _PSXPine_PhaseTime.x;
        branchTimeBase = _PSXPine_PhaseTime.y;
    }
    else
    {
        // Gentle preview fallback when inspecting prefab outside a scene with PSXTreeWind
        windDirWS      = normalize(float3(0.82, 0.0, 0.57));
        rawWind        = 2.85;
        trunkSway      = 1.20;
        gustIrreg      = 0.75;
        branchSway     = 1.38;
        branchTurb     = 1.32;
        globalBurst    = 0.35;
        trunkTimeBase  = _Time.y * 1.5;
        branchTimeBase = _Time.y * 1.0;
    }

    if (rawWind <= 0.0001)
        return;

    // Wide dynamic headroom so Strong Gusty & Heavy Rainstorm feel dramatically stronger than Light Wind!
    float windEff = rawWind / (1.0 + rawWind * 0.06);
    float turbEff = (rawWind * branchTurb) / (1.0 + rawWind * branchTurb * 0.10);

    // Transform world wind direction into EXACT per-instance object space directly from UNITY_MATRIX_M
    float3 col0 = UNITY_MATRIX_M._m00_m10_m20;
    float3 col2 = UNITY_MATRIX_M._m02_m12_m22;
    float scaleX = max(length(col0), 0.001);
    float scaleZ = max(length(col2), 0.001);
    float3 rightWS = col0 / scaleX;
    float3 fwdWS   = col2 / scaleZ;

    float2 windLocalXZ = float2(dot(rightWS, windDirWS) / scaleX, dot(fwdWS, windDirWS) / scaleZ);
    float windLocalLen = length(windLocalXZ);
    float3 windDirOS = windLocalLen > 0.0001
        ? float3(windLocalXZ.x / windLocalLen, 0.0, windLocalXZ.y / windLocalLen)
        : float3(0.0, 0.0, 1.0);
    float3 windCrossOS = float3(-windDirOS.z, 0.0, windDirOS.x);

    // Fast sin-free per-tree 3D hash
    float3 treeOriginWS = UNITY_MATRIX_M._m03_m13_m23;
    float3 treeSeeds = PineHash33(floor(treeOriginWS * 2.0));
    float fObjPhase = treeSeeds.x * 23.1 + treeSeeds.y * 11.7;

    float tTrunk = trunkTimeBase * 0.17 * (0.85 + treeSeeds.y * 0.30);
    float4 trunkOsc = PineSmoothOsc(float4(
        tTrunk + fObjPhase,
        tTrunk * 0.57 + treeSeeds.y * 13.7,
        tTrunk * 1.13 + treeSeeds.z * 9.3,
        tTrunk * 0.27 + treeSeeds.x * 31.1
    ));

    float rawPocket = saturate(0.52 + 0.24 * trunkOsc.w + 0.14 * trunkOsc.y + 0.10 * trunkOsc.x);
    float sqPocket = rawPocket * rawPocket;
    float irregPocket = lerp(rawPocket, 0.28 + 0.72 * sqPocket + globalBurst * 0.34, gustIrreg);
    float gustEnv = clamp(0.52 + 0.56 * irregPocket, 0.48, 1.28);

    bool tangentHasPivot = abs(positionOS.y - tangentOS.y) < 9.5;
    float3 pivotOS = tangentHasPivot ? tangentOS.xyz : float3(0.0, positionOS.y, 0.0);
    float3 localPos = positionOS - pivotOS;

    // -------------------------------------------------------------------------
    // Stage 1: Rigid 3D Pivot Rotation for Branches
    // Skipped in ShadowCaster (keeps trunk sway in shadows while cutting shadow vertex ALU by ~70%!)
    // -------------------------------------------------------------------------
    #if !defined(PINE_SHADOW_PASS)
    if (tumbleWeight > 0.001 && (branchSway > 0.0001 || branchTurb > 0.0001) && tangentHasPivot)
    {
        float axisY = clamp((float)encodedAxisY * 2.0 - 1.0, -1.0, 1.0);
        float horizLen = sqrt(max(1.0 - axisY * axisY, 0.0));
        float sYaw, cYaw;
        sincos(tangentOS.w, sYaw, cYaw);
        float3 axisN = normalize(float3(cYaw * horizLen, axisY, sYaw * horizLen) + float3(0.0, 0.0001, 0.0));

        float horizFactor = saturate(horizLen * 1.6);

        float3 bSeeds = PineHash33(pivotOS * 1.73 + float3(branchRand * 41.7, treeSeeds.x * 17.3, treeSeeds.z * 29.9));
        float tB = branchTimeBase * 0.44 * (0.76 + bSeeds.x * 0.48);

        float4 bOsc = PineSmoothOsc(float4(
            tB + bSeeds.y * 19.7 + fObjPhase * 0.5,
            tB * 0.63 + bSeeds.z * 13.3 + treeSeeds.y * 7.1,
            tB * 1.37 + bSeeds.x * 29.1 + treeSeeds.z * 5.7,
            tB * 0.31 + bSeeds.y * 11.3 + fObjPhase * 0.8
        ));

        float bPocket = saturate(0.5 + 0.5 * bOsc.w);
        float branchGust = clamp(0.50 + 0.38 * gustEnv + 0.22 * lerp(bPocket, bPocket * bPocket, gustIrreg), 0.45, 1.25);

        float facingWind = dot(axisN, windDirOS);
        float crossWind = cross(axisN, windDirOS).y;
        float sideCatch = 1.28 - abs(facingWind) * 0.42;
        float wgt = (float)tumbleWeight;

        // 1A. Wooden Branch Roll / Twist
        float rawTwist = (bOsc.x * 0.58 + bOsc.z * 0.42) * branchGust * wgt * horizFactor * sideCatch * turbEff * 0.11;
        float angleTwist = PineSoftAngle(rawTwist, 0.42);
        float3x3 rotTwist = PineRotMatrix(-axisN, angleTwist);
        localPos = mul(rotTwist, localPos);
        #if !defined(PINE_DEPTH_PASS)
            normalOS = mul(rotTwist, normalOS);
        #endif

        // 1B. Downwind Horizontal Yaw Sweep
        float yawAmp = wgt * horizFactor * branchSway * (windEff * 0.095 + turbEff * 0.035);
        float yawWave = crossWind * (0.60 + 0.40 * branchGust) + (bOsc.y * 0.62 + bOsc.x * 0.38) * 0.52 * branchGust;
        float angleYaw = PineSoftAngle(yawWave * yawAmp, 0.42);
        float3x3 rotYaw = PineRotMatrix(float3(0.0, 1.0, 0.0), angleYaw);
        localPos = mul(rotYaw, localPos);
        #if !defined(PINE_DEPTH_PASS)
            normalOS = mul(rotYaw, normalOS);
        #endif

        // 1C. Downwind Push & Vertical Bob around cross(up, windDirOS)
        float3 tumbleAxis = float3(windDirOS.z, 0.0, -windDirOS.x);
        float tumbleAmp = wgt * (1.22 - facingWind * 0.38) * branchSway * (windEff * 0.09 + turbEff * 0.035);
        float rawTumble = (0.36 * branchGust + (bOsc.x * 0.54 + bOsc.y * 0.46) * 0.56 * branchGust) * tumbleAmp;
        float angleTumble = PineSoftAngle(rawTumble, 0.38);
        float3x3 rotTumble = PineRotMatrix(tumbleAxis, angleTumble);
        localPos = mul(rotTumble, localPos);
        #if !defined(PINE_DEPTH_PASS)
            normalOS = mul(rotTumble, normalOS);
        #endif
    }
    #endif

    // -------------------------------------------------------------------------
    // Stage 2: Expressive Full-Height Downwind Cantilever Trunk Bend (0m -> 28m!)
    // Strong visible trunk bowing in Strong Gusty & Heavy Rainstorm, locked to wind fan!
    // -------------------------------------------------------------------------
    float py = max((tumbleWeight > 0.001 && tangentHasPivot) ? pivotOS.y : positionOS.y, 0.0);
    if (py > 0.001 && trunkSway > 0.0001 && windEff > 0.0001)
    {
        // Dynamic downwind flex (0.40 .. 1.05): visibly bows deeper into gusts & relaxes partway back in lulls!
        float osc01 = 0.5 + 0.5 * (trunkOsc.x * 0.65 + trunkOsc.y * 0.35);
        float trunkPush = (0.42 + 0.58 * osc01) * gustEnv;
        float trunkCross = trunkOsc.z * 0.08 * gustEnv;

        // Reference height 19.5m (unclamped!) so 18m Medium pines bend well AND 27m Tall pines bow majestically!
        float hRatio = py / 19.5;
        float hCurve = hRatio * sqrt(max(hRatio, 0.0001)) * (0.86 + 0.14 * min(hRatio, 1.6));

        float avgScaleXZ = max(0.5 * (scaleX + scaleZ), 0.1);
        float bendAmt = (hCurve * trunkSway * windEff * 0.95) / avgScaleXZ;
        float2 dispXZ = (windDirOS.xz * trunkPush + windCrossOS.xz * trunkCross) * bendAmt;

        float dispLen = length(dispXZ);
        float maxDisp = py * 0.52;
        if (dispLen > maxDisp && dispLen > 0.0001)
        {
            dispXZ *= (maxDisp / dispLen);
            dispLen = maxDisp;
        }

        float dropY = py - sqrt(max(py * py - dispLen * dispLen, 0.18 * py * py));

        if (dispLen > 0.0005)
        {
            float3 bendDir3 = float3(dispXZ.x / dispLen, 0.0, dispXZ.y / dispLen);
            float3 trunkTiltAxis = float3(bendDir3.z, 0.0, -bendDir3.x);
            float tiltAngle = atan2(1.55 * dispLen, max(py, 0.5));
            float3x3 rotTrunk = PineRotMatrix(trunkTiltAxis, tiltAngle);
            localPos = mul(rotTrunk, localPos);
            #if !defined(PINE_DEPTH_PASS) && !defined(PINE_SHADOW_PASS)
                normalOS = mul(rotTrunk, normalOS);
            #endif
        }

        positionOS = pivotOS + float3(dispXZ.x, -dropY, dispXZ.y) + localPos;
    }
    else
    {
        positionOS = pivotOS + localPos;
    }
}

#endif
