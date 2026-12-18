#ifndef VRCWATER_OPTICS_INCLUDED
#define VRCWATER_OPTICS_INCLUDED

#include "UnityCG.cginc"
#include "Lighting.cginc"
#include "VRCWater_Common.cginc"

// -----------------------------------------------------------------------------
// Photorealistic Pool & Water Optics:
// - True 3D Snell's Law ray deflection scaled by real optical water depth
// - Pure H2O spectral Beer-Lambert absorption (red fast, green medium, blue slow)
// - Box-Projected Probe0/Probe1 IBL + VR Specular AA + GGX
// - Underwater Backface: 100% Pure Mirror Total Internal Reflection (1-Tap SSR +
//   Probe fallback) + liquid-refracted Snell's Window
// -----------------------------------------------------------------------------
half4 _AbsorptionColor;
float _AbsorptionDensity;
half4 _ScatterColor;
float _ScatterIntensity;
half4 _SubsurfaceColor;
float _SubsurfaceIntensity;

float _RefractionStrength;
float _RefractionEdgeFade;
float _ChromaticAberration;

float _Smoothness;
float _SpecularAntiAliasing;
float _FresnelF0;
float _FresnelPower;
float _ReflectionIntensity;
float _DirectSpecularIntensity;

float _EdgeFadeDistance;
float _FallbackDepth;
float _NearFallbackDepth;
float _MaxDepthClamp;

half4 _UnderwaterTint;
float _SnellCriticalCos;
float _SnellWindowSoftness;

// Lake Extensions: Native VR Stereo Planar Reflection (VRCMirrorReflection) + Shallow Mineral Tint + Shoreline Lap Foam
#if defined(_USE_PLANAR_REFLECTION)
    UNITY_DECLARE_TEX2D(_ReflectionTex0);
    float4 _ReflectionTex0_TexelSize;
    float4 _ReflectionTex1_TexelSize;
    UNITY_DECLARE_TEX2D_NOSAMPLER(_ReflectionTex1);
#endif
float _PlanarReflectionBlend;
float _PlanarReflectionDistortion;

half4 _ShallowTintColor;
float _ShallowTintDepth;
float _ShoreFoamIntensity;
float _ShoreFoamWidth;
half4 _ShoreFoamColor;

float _ToneConvergence;

float3 VRCWater_BoxProjectDir(float3 worldRefl, float3 worldPos, float4 probePos, float4 boxMin, float4 boxMax)
{
    float3 result = worldRefl;
    UNITY_BRANCH
    if (probePos.w > 0.0)
    {
        float3 nrdir = normalize(worldRefl);
        float3 safeDir = float3(
            abs(nrdir.x) < 1e-5 ? 1e-5 : nrdir.x,
            abs(nrdir.y) < 1e-5 ? 1e-5 : nrdir.y,
            abs(nrdir.z) < 1e-5 ? 1e-5 : nrdir.z);

        float3 rbmax = (boxMax.xyz - worldPos) / safeDir;
        float3 rbmin = (boxMin.xyz - worldPos) / safeDir;
        float3 rbminmax = (safeDir > 0.0) ? rbmax : rbmin;
        float fa = min(min(rbminmax.x, rbminmax.y), rbminmax.z);

        float3 localPos = worldPos - probePos.xyz;
        result = localPos + nrdir * fa;
    }
    return result;
}

float3 VRCWater_SampleEnvironmentReflection(float3 worldPos, float3 reflDir, float perceptualRoughness)
{
    float mip = perceptualRoughness * (1.7 - 0.7 * perceptualRoughness) * UNITY_SPECCUBE_LOD_STEPS;

    float3 dir0 = VRCWater_BoxProjectDir(
        reflDir, worldPos, unity_SpecCube0_ProbePosition, unity_SpecCube0_BoxMin, unity_SpecCube0_BoxMax);
    half4 env0 = UNITY_SAMPLE_TEXCUBE_LOD(unity_SpecCube0, dir0, mip);
    float3 col0 = DecodeHDR(env0, unity_SpecCube0_HDR);

    float3 finalEnv = col0;
    #if defined(UNITY_SPECCUBE_BLENDING)
        float blend = unity_SpecCube0_BoxMin.w;
        UNITY_BRANCH
        if (blend < 0.99999)
        {
            float3 dir1 = VRCWater_BoxProjectDir(
                reflDir, worldPos, unity_SpecCube1_ProbePosition, unity_SpecCube1_BoxMin, unity_SpecCube1_BoxMax);
            half4 env1 = UNITY_SAMPLE_TEXCUBE_SAMPLER_LOD(unity_SpecCube1, unity_SpecCube0, dir1, mip);
            float3 col1 = DecodeHDR(env1, unity_SpecCube1_HDR);
            finalEnv = lerp(col1, col0, blend);
        }
    #endif

    return finalEnv;
}

// True VR Stereo Planar Reflection (driven natively by VRCMirrorReflection -> _ReflectionTex0 / _ReflectionTex1)
// Automatically falls back to Box-Projected Probe reflection when no mirror texture is bound!
float3 VRCWater_EvaluateCombinedReflection(
    float3 worldPos,
    float2 baseScreenUV,
    float3 N,
    float3 baseN,
    float3 reflDir,
    float perceptualRoughness)
{
    // Prevent steep wave micro-facets from reflecting dark underground ground color (HPWater multi-bounce guard)
    float3 safeReflDir = normalize(float3(reflDir.x, abs(reflDir.y) + 0.06, reflDir.z));
    float3 probeRefl = VRCWater_SampleEnvironmentReflection(worldPos, safeReflDir, perceptualRoughness);
    float3 finalRefl = probeRefl;

    #if defined(_USE_PLANAR_REFLECTION)
        float2 eyeSize = (unity_StereoEyeIndex == 0)
            ? _ReflectionTex0_TexelSize.zw : _ReflectionTex1_TexelSize.zw;
        if (_PlanarReflectionBlend > 1e-4 && min(eyeSize.x, eyeSize.y) > 16.0)
        {
            // Normal deviation from flat plane: zero on calm mirror lanes -> crystal-clear mountain mirror!
            float3 deltaN = N - baseN;
            float3 viewDeltaN = mul((float3x3)UNITY_MATRIX_V, deltaN);

            float safeX = saturate(baseScreenUV.x * 10.0) * saturate((1.0 - baseScreenUV.x) * 10.0);
            float safeY = saturate(baseScreenUV.y * 10.0) * saturate((1.0 - baseScreenUV.y) * 10.0);
            float edgeGuard = sqrt(safeX * safeY);

            float2 offsetUV = float2(viewDeltaN.x, viewDeltaN.y * 1.45)
                            * (_PlanarReflectionDistortion * edgeGuard);
            offsetUV = clamp(offsetUV, float2(-0.085, -0.085), float2(0.085, 0.085));
            float2 planarUV = saturate(baseScreenUV + offsetUV);

            // Works identically on Desktop (eye=0), Multi-Pass VR (eye=0/1), and Single-Pass Instanced VR (eye=0/1)
            half4 planarRaw = (unity_StereoEyeIndex == 0)
                ? UNITY_SAMPLE_TEX2D_LOD(_ReflectionTex0, planarUV, 0.0)
                : UNITY_SAMPLE_TEX2D_SAMPLER_LOD(_ReflectionTex1, _ReflectionTex0, planarUV, 0.0);

            // Rough wind gusts gently soften sharp mirror reflection toward glossy probe skylight
            float roughFade = saturate(1.0 - perceptualRoughness * 0.55);
            float weight = saturate(_PlanarReflectionBlend) * roughFade;
            finalRefl = lerp(probeRefl, planarRaw.rgb, weight);
        }
    #endif

    return finalRefl;
}

// Photorealistic Natural Shoreline Foam:
// Quiet, sparse, feathery translucent micro-froth kissing damp sand, wet boulders & pier pilings
float VRCWater_EvaluateShorelineLapFoam(float3 worldPos, VRCWaterDepthInfo depthInfo, float time)
{
    if (_ShoreFoamIntensity <= 1e-4 || !depthInfo.depthValid)
    {
        return 0.0;
    }

    float shoreD = min(VRCWater_ComputeShoreContactDepth(depthInfo, worldPos, 1.0), max(depthInfo.opticalDepth, 0.0) * 0.88);
    float bandWidth = max(_ShoreFoamWidth, 0.04);
    UNITY_BRANCH
    if (shoreD >= bandWidth * 1.65)
    {
        return 0.0;
    }

    float normD = shoreD / bandWidth;

    // Smooth broad coastal variation (no noisy gravel speckles)
    float macroN = VRCWater_ValueNoise2DGrad(worldPos.xz * 0.26 + float2(time * 0.018, -time * 0.014)).x;
    float medN   = VRCWater_ValueNoise2DGrad(worldPos.xz * 0.92 + float2(-time * 0.028, time * 0.024) + macroN * 0.45).x;
    float warpD  = normD + (macroN - 0.5) * 0.22 + (medN - 0.5) * 0.08;

    // Calm natural lakeside pockets: ~60% of the beach remains crystal-clear water kissing wet sand,
    // while windward coves, half-submerged boulders & pier pilings gather soft feathery micro-froth!
    float calmPocket = smoothstep(0.26, 0.84, macroN * 0.68 + medN * 0.32);

    // 1. Ultra-soft tight meniscus lip right at the lapping edge (0 ~ 28% of band)
    float softLip = smoothstep(0.015, 0.085, normD) * (1.0 - smoothstep(0.07, 0.34, warpD));

    // 2. Single gentle breathing translucent swash mist (FMA/DXVK NaN-safe pow!)
    float swashPhase = saturate(sin(warpD * 4.2 + time * 1.05 + macroN * 2.4) * 0.5 + 0.5);
    float gentleSwash = (swashPhase > 1e-5 ? pow(swashPhase, 2.4) : 0.0) * smoothstep(0.06, 0.22, normD) * (1.0 - smoothstep(0.32, 0.96, warpD));

    // Fine millimeter-scale soft micro-bubble texture, sampled with explicit distance LOD (safe inside UNITY_BRANCH!)
    float microGrain = 0.65;
    #if defined(VRCWATER_INTERACTION_INCLUDED)
        float fineScale = max(_FoamLaceScale, 0.5) * 0.68;
        float shoreMip = clamp(log2(max(depthInfo.waterEyeDepth * 0.14, 1.0)), 0.0, 3.0);
        float2 uvA = worldPos.xz * fineScale + float2(time * 0.014, -time * 0.011);
        float2 uvB = worldPos.xz * (fineScale * 1.55) + float2(-time * 0.018, time * 0.015) + float2(0.41, 0.73);
        float tA = VRCWater_SampleFoamLaceTexLOD(uvA, shoreMip);
        float tB = VRCWater_SampleFoamLaceTexLOD(uvB, shoreMip);
        microGrain = smoothstep(0.08, 0.88, tA * 0.58 + tB * 0.42);
    #else
        float fn = VRCWater_ValueNoise2DGrad(worldPos.xz * 7.5 + float2(time * 0.03, -time * 0.02)).x;
        microGrain = smoothstep(0.18, 0.85, fn);
    #endif

    float lipFroth = softLip * (0.28 + 0.72 * calmPocket) * (0.42 + 0.58 * microGrain);
    float swashMist = gentleSwash * calmPocket * (0.22 + 0.52 * microGrain) * 0.55;

    return saturate((lipFroth * 0.72 + swashMist) * _ShoreFoamIntensity);
}

float VRCWater_FilterPerceptualRoughness(float3 worldNormal, float baseRoughness, float aaStrength)
{
    float3 dndu = ddx(worldNormal);
    float3 dndv = ddy(worldNormal);
    float variance = aaStrength * (dot(dndu, dndu) + dot(dndv, dndv));
    float kernelRoughness2 = min(2.0 * variance, 0.25);
    return sqrt(saturate(baseRoughness * baseRoughness + kernelRoughness2));
}

float VRCWater_FresnelSchlick(float NdotV, float f0, float power)
{
    float oneMinusNdotV = saturate(1.0 - NdotV);
    return saturate(f0 + (1.0 - f0) * (oneMinusNdotV > 1e-5 ? pow(oneMinusNdotV, max(power, 1.0)) : 0.0));
}

// HPWater-inspired macroscopic wave-slope specular self-occlusion:
// Prevents micro-facet sun sparks from bleeding artificially onto shadowed back faces of steep storm crests!
float VRCWater_EvaluateMacroSpecSelfOcclusion(float3 macroN, float3 L)
{
    return saturate(dot(macroN, L) * 4.5 + 0.14);
}

float3 VRCWater_EvaluateGGXSpecular(
    float3 N,
    float3 V,
    float3 L,
    float3 lightColor,
    float perceptualRoughness,
    float f0)
{
    float NdotL = saturate(dot(N, L));
    float NdotV = max(dot(N, V), 1e-4);
    if (NdotL <= 1e-4)
    {
        return float3(0.0, 0.0, 0.0);
    }

    float3 hSum = L + V;
    float hLenSq = dot(hSum, hSum);
    if (hLenSq <= 1e-6)
    {
        return float3(0.0, 0.0, 0.0);
    }
    float3 H = hSum * rsqrt(hLenSq);
    float NdotH = saturate(dot(N, H));
    float LdotH = saturate(dot(L, H));

    float roughness = max(perceptualRoughness * perceptualRoughness, 0.002);
    float a2 = roughness * roughness;

    // Cancellation-free Lagrange GGX denominator (|N x H|^2 + (N.H)^2 * a^2 >= a^2 >= 4e-6)
    // Avoids FP32 cancellation near NdotH -> 1 and never crushes smooth water / splash bead glints!
    float3 NxH = cross(N, H);
    float dDenom = dot(NxH, NxH) + (NdotH * NdotH) * a2;
    float D = a2 / max(UNITY_PI * dDenom * dDenom, 1e-12);

    float visV = NdotL * sqrt(NdotV * NdotV * (1.0 - a2) + a2);
    float visL = NdotV * sqrt(NdotL * NdotL * (1.0 - a2) + a2);
    float Vis = 0.5 / max(visV + visL, 1e-5);

    float F = f0 + (1.0 - f0) * pow(1.0 - LdotH, 5.0);
    float3 rawGlint = lightColor * (D * Vis * F * NdotL * UNITY_PI);
    // Gentle HDR highlight shoulder keeps diamond sun glints crisp and luminous without flat white blobs
    return rawGlint / (1.0 + rawGlint * 0.08);
}

// Secondary sun-aligned capillary glitter path (strictly around sun reflection vector, NEVER milky overhead haze!):
// Recreates the iconic shimmering sun glitter track stretching across open oceans & breezy lakes.
float3 VRCWater_EvaluateSunGlitterLobe(
    float3 N,
    float3 V,
    float3 L,
    float3 lightColor,
    float perceptualRoughness,
    float f0)
{
    float NdotL = saturate(dot(N, L));
    if (NdotL <= 1e-4)
    {
        return float3(0.0, 0.0, 0.0);
    }

    float3 hSum = L + V;
    float hLenSq = dot(hSum, hSum);
    if (hLenSq <= 1e-6)
    {
        return float3(0.0, 0.0, 0.0);
    }
    float3 H = hSum * rsqrt(hLenSq);
    float NdotH = saturate(dot(N, H));
    float LdotH = saturate(dot(L, H));

    // Only energize along the real macroscopic sun-reflection corridor (zero plastic haze on off-sun waves!)
    float3 macroRefl = reflect(-V, float3(0.0, 1.0, 0.0));
    float sunTrackGate = pow(saturate(dot(macroRefl, L) * 0.65 + 0.35), 3.0);
    if (sunTrackGate <= 1e-3)
    {
        return float3(0.0, 0.0, 0.0);
    }

    float glitterPR = clamp(max(perceptualRoughness * 2.1, 0.13), 0.13, 0.36);
    float a2 = glitterPR * glitterPR * glitterPR * glitterPR;
    float3 NxH = cross(N, H);
    float dDenom = dot(NxH, NxH) + (NdotH * NdotH) * a2;
    #if defined(_USE_OCEAN_MODE) && defined(VRCWATER_OCEAN_INCLUDED)
        // Cox-Munk wind-aligned subtle anisotropic glitter highway: stretches sun sparkle slightly along dominant wind wave slopes!
        float gWindRad = _OceanWindDirection * 0.01745329252;
        float3 gT = float3(cos(gWindRad), 0.0, sin(gWindRad));
        gT = normalize(gT - N * dot(gT, N));
        float3 gB = cross(N, gT);
        float TdotH = dot(gT, H);
        float BdotH = dot(gB, H);
        float ax = max(glitterPR * glitterPR * 1.28, 0.012);
        float ay = max(glitterPR * glitterPR * 0.80, 0.008);
        float anisoDen = (TdotH * TdotH) / (ax * ax) + (BdotH * BdotH) / (ay * ay) + (NdotH * NdotH);
        float D = 1.0 / max(UNITY_PI * ax * ay * anisoDen * anisoDen, 1e-12);
    #else
        float D = a2 / max(UNITY_PI * dDenom * dDenom, 1e-12);
    #endif
    float F = f0 + (1.0 - f0) * pow(1.0 - LdotH, 5.0);
    float3 glitter = lightColor * (D * F * NdotL * 0.085 * sunTrackGate);
    return glitter / (1.0 + glitter * 0.25);
}

// Broad overhead skylight / area-light wave-crest sheen (Indoor pools ONLY, gated out on outdoor lakes/oceans!):
// Real indoor natatorium skylights span 30-60 degrees; outdoor skies are already handled cleanly by IBL + GGX.
float3 VRCWater_EvaluateOverheadAreaSheen(
    float3 N,
    float3 V,
    float3 L,
    float3 lightColor)
{
    float NdotL = saturate(dot(N, L));
    if (NdotL <= 1e-4)
    {
        return float3(0.0, 0.0, 0.0);
    }

    float3 skyLightDir = normalize(float3(L.x * 0.35, max(L.y, 0.65), L.z * 0.35) + float3(0.0, 0.85, 0.0));
    float3 hSum = skyLightDir + V;
    float hLenSq = dot(hSum, hSum);
    if (hLenSq <= 1e-6)
    {
        return float3(0.0, 0.0, 0.0);
    }
    float3 H_sky = hSum * rsqrt(hLenSq);
    float NdotH_sky = saturate(dot(N, H_sky));
    float skyRough = 0.24;
    float skyA2 = skyRough * skyRough;
    float skyDenom = (NdotH_sky * NdotH_sky) * (skyA2 - 1.0) + 1.0;
    float skyD = skyA2 / max(UNITY_PI * skyDenom * skyDenom, 1e-5);
    float waveTiltContrast = saturate((NdotH_sky - saturate(dot(float3(0.0, 1.0, 0.0), H_sky))) * 6.5 + 0.24);
    return lightColor * (skyD * 0.022 * waveTiltContrast);
}

// -----------------------------------------------------------------------------
// True 3D Snell's Law Ray Refraction × Optical Water Depth
// Makes shallow steps razor-sharp while deep lane lines bend like real liquid!
// -----------------------------------------------------------------------------
struct VRCWaterRefractionResult
{
    float3 color;
    float2 refractedUV;
    float validMask;
    VRCWaterDepthInfo depthInfo;
};

// A missing camera texture provides no bed geometry. Limit attenuation in
// the foreground of finite water bodies, then ease back into the authored
// distance. Manual depth-off mode and the open ocean keep their own settings.
float VRCWater_SurfaceFallback(float3 worldRay, bool useSceneDepth)
{
    #if !defined(_USE_OCEAN_MODE)
        if (useSceneDepth && _NearFallbackDepth > 0.0)
        {
            float nearPath = min(_FallbackDepth, _NearFallbackDepth);
            return lerp(nearPath, _FallbackDepth, smoothstep(8.0, 40.0, length(worldRay)));
        }
    #endif
    return _FallbackDepth;
}

VRCWaterRefractionResult VRCWater_SampleRefraction(
    float2 baseScreenUV,
    float3 waterWorldPos,
    float3 worldRay,
    float waterEyeDepth,
    float3 worldNormal,
    float3 baseNormalWS,
    bool isFrontFace,
    bool useSceneDepth)
{
    VRCWaterRefractionResult res = (VRCWaterRefractionResult)0;

    VRCWaterDepthInfo baseDepth = (VRCWaterDepthInfo)0;
    if (isFrontFace)
    {
        baseDepth = VRCWater_EvaluateDepthInfo(
            baseScreenUV, waterWorldPos, worldRay, waterEyeDepth,
            VRCWater_SurfaceFallback(worldRay, useSceneDepth), _MaxDepthClamp, useSceneDepth);
    }

    // Exact 3D Snell deflection between wavy normal and flat water normal
    // Air -> Water: eta = 1.0 / 1.333 = 0.75; Water -> Air (Snell's Window): eta = 1.333 (TIR-guarded)
    float3 incidentWS = normalize(waterWorldPos - _WorldSpaceCameraPos);
    float eta = isFrontFace ? 0.75 : 1.333;
    float3 refrFlat = refract(incidentWS, baseNormalWS, eta);
    float3 refrWavy = refract(incidentWS, worldNormal, eta);
    float3 deltaRayWS = (dot(refrWavy, refrWavy) > 0.01 && dot(refrFlat, refrFlat) > 0.01)
        ? (refrWavy - refrFlat)
        : (worldNormal - baseNormalWS) * (isFrontFace ? -0.25 : 0.25);

    // Physical lever arm: ray shift on pool floor grows linearly with underwater travel distance!
    float leverMeters = isFrontFace
        ? (baseDepth.depthValid ? min(baseDepth.opticalDepth, 3.8) : clamp(baseDepth.opticalDepth, 0.2, 3.0))
        : 1.6;

    float edgeFade = (isFrontFace && baseDepth.depthValid)
        ? saturate(baseDepth.opticalDepth / max(_RefractionEdgeFade, 1e-3))
        : 1.0;

    float3 shiftWS = deltaRayWS * (leverMeters * edgeFade * _RefractionStrength);

    // Smooth hyperbolic saturation in world meters: lets underwater lane lines sway by 5-12cm
    // in liquid S-curves while preventing extreme splash spikes from tearing into long streaks!
    float shiftLen = length(shiftWS);
    if (shiftLen > 1e-5)
    {
        float maxShiftMeters = 0.28;
        shiftWS *= (maxShiftMeters * (shiftLen / (shiftLen + maxShiftMeters))) / shiftLen;
    }

    // Perspective-exact projection of world-space shift into screen UV [0, 1] (VR SPI safe!)
    float3 camRightWS = UNITY_MATRIX_V[0].xyz;
    float3 camUpWS    = UNITY_MATRIX_V[1].xyz;
    float2 shiftVS    = float2(dot(shiftWS, camRightWS), dot(shiftWS, camUpWS));

    float projX = max(abs(UNITY_MATRIX_P[0][0]), 0.5);
    float projY = max(abs(UNITY_MATRIX_P[1][1]), 0.5);
    float refEyeZ = isFrontFace ? max(baseDepth.sceneEyeDepth, max(waterEyeDepth, 0.4)) : max(waterEyeDepth + 1.5, 0.8);
    float invDenom = 0.5 / refEyeZ;

    // Note: baseScreenUV.y from ComputeNonStereoScreenPos is ALWAYS +Y UP regardless of _ProjectionParams.x!
    float2 rawOffset = float2(
        shiftVS.x * projX * invDenom,
        shiftVS.y * projY * invDenom);

    // HPWater-inspired screen-edge safe attenuation prevents border stretching artifacts
    float safeBoundX = saturate(baseScreenUV.x * 8.0) * saturate((1.0 - baseScreenUV.x) * 8.0);
    float safeBoundY = saturate(baseScreenUV.y * 8.0) * saturate((1.0 - baseScreenUV.y) * 8.0);
    rawOffset *= sqrt(safeBoundX * safeBoundY);

    rawOffset = clamp(rawOffset, float2(-0.085, -0.085), float2(0.085, 0.085));
    float2 candUV = saturate(baseScreenUV + rawOffset);
    float2 dUV = candUV - baseScreenUV;

    // Perspective-exact shifted ray & water plane depth at candUV (eliminates false shallow-floor snaps & far-sand bleed!)
    float safeWaterEyeZ = max(waterEyeDepth, 1e-4);
    float3 baseRayPerZ = worldRay / safeWaterEyeZ;
    float3 candRayPerZ = baseRayPerZ
        + camRightWS * (dUV.x * (2.0 / projX))
        + camUpWS    * (dUV.y * (2.0 / projY));

    float camToWaterY = waterWorldPos.y - _WorldSpaceCameraPos.y;
    float candWaterEyeZ = (abs(candRayPerZ.y) > 0.025 && (camToWaterY * candRayPerZ.y) > 0.0)
        ? clamp(camToWaterY / candRayPerZ.y, safeWaterEyeZ * 0.25, safeWaterEyeZ * 4.0)
        : safeWaterEyeZ;

    float validMask = 1.0;
    VRCWaterDepthInfo finalDepth = baseDepth;

    // Keep the lake intersection and its refraction offset together.
    if (useSceneDepth && baseDepth.lakeBedWeight <= 0.0)
    {
        bool candSky = false;
        float candEyeDepth = VRCWater_SampleSceneLinearEyeDepth(candUV, candSky);

        if (isFrontFace)
        {
            if (candSky)
            {
                if (baseDepth.depthValid)
                {
                    validMask = 0.0;
                    candUV = baseScreenUV;
                }
            }
            else if (!VRCWater_UsableBedDepth(candEyeDepth, candWaterEyeZ))
            {
                validMask = 0.0;
                candUV = baseScreenUV;
            }
            else
            {
                float3 candBottomWS = _WorldSpaceCameraPos + candRayPerZ * candEyeDepth;
                if (candBottomWS.y > (waterWorldPos.y + 0.025))
                {
                    validMask = 0.0;
                    candUV = baseScreenUV;
                }
                else
                {
                    float eyeDelta = max(0.0, candEyeDepth - candWaterEyeZ);
                    finalDepth.depthValid = true;
                    finalDepth.waterEyeDepth = safeWaterEyeZ;
                    finalDepth.sceneEyeDepth = candEyeDepth;
                    finalDepth.bottomWorldPos = candBottomWS;
                    finalDepth.opticalDepth = min(length(candRayPerZ) * eyeDelta, _MaxDepthClamp);
                    finalDepth.verticalDepth = min(max(0.0, waterWorldPos.y - candBottomWS.y), _MaxDepthClamp);
                }
            }
        }
        else
        {
            // Backface Snell's Window: prevent foreground submerged props from smearing into the air window
            if (!candSky && candEyeDepth < (safeWaterEyeZ - 0.02))
            {
                validMask = 0.0;
                candUV = baseScreenUV;
            }
        }
    }

    float2 finalOffset = (candUV - baseScreenUV);
    res.refractedUV = candUV;
    res.validMask = validMask;
    res.depthInfo = finalDepth;

    #if defined(_USE_CHROMATIC_ABERRATION)
        float ca = _ChromaticAberration * validMask;
        if (ca > 1e-4)
        {
            float2 uvR = saturate(baseScreenUV + finalOffset * (1.0 + ca));
            float2 uvG = candUV;
            float2 uvB = saturate(baseScreenUV + finalOffset * (1.0 - ca));

            if (useSceneDepth)
            {
                bool skyR = false, skyB = false;
                float depthR = VRCWater_SampleSceneLinearEyeDepth(uvR, skyR);
                float depthB = VRCWater_SampleSceneLinearEyeDepth(uvB, skyB);
                float minAllowZ = (isFrontFace ? candWaterEyeZ : safeWaterEyeZ) - 0.03;
                if ((!skyR && depthR < minAllowZ) || (isFrontFace && skyR && baseDepth.depthValid)) uvR = candUV;
                if ((!skyB && depthB < minAllowZ) || (isFrontFace && skyB && baseDepth.depthValid)) uvB = candUV;
            }

            res.color = float3(
                VRCWater_SampleGrabColor(uvR).r,
                VRCWater_SampleGrabColor(uvG).g,
                VRCWater_SampleGrabColor(uvB).b);
        }
        else
        {
            res.color = VRCWater_SampleGrabColor(candUV);
        }
    #else
        res.color = VRCWater_SampleGrabColor(candUV);
    #endif

    return res;
}

float3 VRCWater_ComputeExtinction()
{
    float3 sigmaA = -log(max(_AbsorptionColor.rgb, float3(2e-3, 2e-3, 2e-3))) * max(_AbsorptionDensity, 0.0);
    float3 sigmaS = max(_ScatterColor.rgb, float3(0.0, 0.0, 0.0)) * max(_ScatterIntensity, 0.0);
    return sigmaA + sigmaS;
}

// Direct-sun linear volume in-scattering + thin-layer wave-crest backlit SSS (shared 1:1 between ForwardBase and ForwardAdd DIRECTIONAL_COOKIE!)
// Supports Oceanology-style dual-phase HG asymmetry (deep bulk PhaseG=0.42 vs thin backlit crest PhaseG=0.76) + top-down deep abyssal contrast!
float3 VRCWater_EvaluateDirectVolumeAndSSSEx(
    float opticalDepth,
    float3 N,
    float3 V,
    float3 L,
    float3 lightColor,
    float crestSSSBoost,
    float topDownDarken)
{
    if (dot(lightColor, lightColor) <= 1e-8)
    {
        return float3(0.0, 0.0, 0.0);
    }

    float d = max(opticalDepth, 0.0);
    float3 sigmaA = -log(max(_AbsorptionColor.rgb, float3(2e-3, 2e-3, 2e-3))) * max(_AbsorptionDensity, 0.0);
    float3 sigmaS = max(_ScatterColor.rgb, float3(0.0, 0.0, 0.0)) * max(_ScatterIntensity, 0.0);
    float3 sigmaT = sigmaA + sigmaS;

    float3 transmittance = exp(-sigmaT * d);
    float3 safeSigmaT = max(sigmaT, float3(1e-4, 1e-4, 1e-4));

    // Physical entry Fresnel & front-slope projection (diffR dominates sunlit slopes, drops cleanly in troughs!)
    float NdotL = dot(N, L);
    float G_entry = saturate(NdotL);
    float T_entry = 1.0 - VRCWater_FresnelSchlick(G_entry, _FresnelF0, _FresnelPower);

    // Exact analytical two-stream depth integral for sunlit water column (no artificial 1m clamp!):
    // Integral_0^d sigma_s * exp(-sigma_t * (1 + cosV/cosL) * s) ds
    float cosView = max(abs(V.y), 0.16);
    float cosSun  = max(L.y, 0.28);
    float pathFactor = 1.0 + clamp(cosView / cosSun, 0.25, 2.2);
    float3 sigmaEff = safeSigmaT * pathFactor;
    float3 directIntegral = (sigmaS / sigmaEff) * (1.0 - exp(-sigmaEff * d));

    // Dual-Phase Rayleigh 1/lambda^4 + Mie HG phase (Oceanology PhaseGHigh=0.42 deep bulk vs PhaseGLow=0.76 thin backlit crest!)
    float crestFactor = saturate(crestSSSBoost);
    float cosTheta = dot(-V, L);
    float rayleighP = 0.75 * (1.0 + cosTheta * cosTheta);
    static const float3 betaRayleigh = float3(0.24, 0.56, 1.00);
    float phaseG = lerp(0.42, 0.76, crestFactor);
    float g2 = phaseG * phaseG;
    float hgDenom = max(1.0 + g2 - 2.0 * phaseG * cosTheta, 0.08);
    float mieP = min((1.0 - g2) * rsqrt(hgDenom * hgDenom * hgDenom), 2.8);
    float3 singlePhase = lerp(betaRayleigh * rayleighP, mieP.xxx, 0.72);

    // Smooth isotropization in deep multiple-scattering water while preserving spectral depth shift
    float multiWeight = saturate(1.0 - dot(transmittance, float3(0.299, 0.587, 0.114)));
    float3 effectivePhase = lerp(singlePhase, float3(0.86, 0.94, 1.04), multiWeight * 0.58);

    // Oceanology Top-Down Deep Abyssal Contrast: looking straight down into deep water stays rich abyssal navy,
    // while shallow reefs (<1.8m) & grazing views stay luminous!
    float deepMask = smoothstep(1.8, 7.5, d);
    float absVy = saturate(abs(V.y));
    float topDownView = (absVy > 1e-5) ? pow(absVy, 1.35) : 0.0;
    float topDownAtten = lerp(1.0, lerp(1.06, 0.52, topDownView), saturate(topDownDarken) * deepMask);

    float3 directInScatter = lightColor * (T_entry * (0.14 + 0.86 * G_entry) * topDownAtten) * effectivePhase * directIntegral * 1.45;

    // Part 2 & 3 (HPWater diffT): Thin-Layer Wave-Crest SSS + Backlit Translucent Crest Transmission
    // Naturally separated from diffR via G_sss = 1 - G_entry and forward Mie alignment with -L!
    float G_sss = 1.0 - G_entry * 0.65;
    float G_backlit = saturate(-NdotL * 0.75 + 0.25);
    float3 H_sss = normalize(L + N * 0.38);
    float backlitAlign = saturate(dot(V, -H_sss));
    float forwardMie = (backlitAlign > 1e-5) ? pow(backlitAlign, 3.2) : 0.0;
    float broadCrestGlow = pow(saturate(dot(V, -L) * 0.5 + 0.5), 2.0);

    // Physical spectral transmission through thin wave crests (blocks red, passes vivid emerald-turquoise!)
    float thinWaveMeters = lerp(2.2, 0.42, crestFactor);
    float3 thinSpectralTrans = exp(-sigmaT * thinWaveMeters);
    float sssDepthMask = saturate(d * 0.65);

    float thinEnergy = (forwardMie * (0.45 + 0.55 * G_backlit) * 0.95 + crestFactor * broadCrestGlow * G_sss * 0.52) * sssDepthMask;
    float3 sssSpectralTint = lerp(_SubsurfaceColor.rgb, _SubsurfaceColor.rgb * (0.45 + 0.95 * thinSpectralTrans), 0.55);
    float3 sssRadiance = sssSpectralTint * (_SubsurfaceIntensity * thinEnergy) * lightColor;

    return directInScatter + sssRadiance;
}

float3 VRCWater_EvaluateDirectVolumeAndSSS(
    float opticalDepth,
    float3 N,
    float3 V,
    float3 L,
    float3 lightColor,
    float crestSSSBoost)
{
    return VRCWater_EvaluateDirectVolumeAndSSSEx(opticalDepth, N, V, L, lightColor, crestSSSBoost, 0.0);
}

float3 VRCWater_ApplyAbsorptionAndScatteringEx(
    float3 refractedBackground,
    float opticalDepth,
    float3 N,
    float3 V,
    float3 L,
    float3 lightColor,
    float3 skyAmbientTop,
    float crestSSSBoost,
    float topDownDarken)
{
    // Physical 3-Lobe Water Volume BSDF (clean-room aligned with HPWater BSDF & SingleLayerWater):
    //   1. Exact Beer-Lambert floor transmittance: T = exp(-sigma_t * d)
    //   2. Analytical two-path depth-integrated macro volume scattering (diffR, driven by G_entry * T_entry)
    //      with Rayleigh 1/lambda^4 + Dual-Phase Mie HG & Oceanology top-down deep abyssal contrast!
    //   3. Physically separated thin-layer wave-crest SSS + backlit transmission (diffT, G_sss = 1 - G_entry)
    //      making thin sunlit crests glow luminous translucent jade-emerald without washing out front slopes!
    float d = max(opticalDepth, 0.0);
    float3 sigmaA = -log(max(_AbsorptionColor.rgb, float3(2e-3, 2e-3, 2e-3))) * max(_AbsorptionDensity, 0.0);
    float3 sigmaS = max(_ScatterColor.rgb, float3(0.0, 0.0, 0.0)) * max(_ScatterIntensity, 0.0);
    float3 sigmaT = sigmaA + sigmaS;

    float3 transmittance = exp(-sigmaT * d);
    float3 safeSigmaT = max(sigmaT, float3(1e-4, 1e-4, 1e-4));
    float3 scatteringAlbedo = sigmaS / safeSigmaT;

    // Wave-trough ambient self-occlusion + Oceanology top-down abyssal darkening in deep open ocean
    float crestFactor = saturate(crestSSSBoost);
    float deepMask = smoothstep(1.8, 7.5, d);
    float absVy = saturate(abs(V.y));
    float topDownView = (absVy > 1e-5) ? pow(absVy, 1.35) : 0.0;
    float topDownAtten = lerp(1.0, lerp(1.05, 0.50, topDownView), saturate(topDownDarken) * deepMask);
    float troughAO = lerp(0.54, 1.04, saturate(N.y * 0.52 + crestFactor * 0.48)) * topDownAtten;
    float3 ambientInScatter = scatteringAlbedo * (skyAmbientTop * (0.58 * troughAO)) * (1.0 - transmittance);

    // Subtle shallow mineral / sand floor tint
    float shallowFactor = exp(-d / max(_ShallowTintDepth, 0.15));
    float3 shallowBed = refractedBackground * lerp(float3(1.0, 1.0, 1.0), _ShallowTintColor.rgb, shallowFactor * 0.48);

    float3 directAndSSS = VRCWater_EvaluateDirectVolumeAndSSSEx(d, N, V, L, lightColor, crestSSSBoost, topDownDarken);
    return shallowBed * transmittance + ambientInScatter + directAndSSS;
}

float3 VRCWater_ApplyAbsorptionAndScattering(
    float3 refractedBackground,
    float opticalDepth,
    float3 N,
    float3 V,
    float3 L,
    float3 lightColor,
    float3 skyAmbientTop,
    float crestSSSBoost)
{
    return VRCWater_ApplyAbsorptionAndScatteringEx(
        refractedBackground, opticalDepth, N, V, L, lightColor, skyAmbientTop, crestSSSBoost, 0.0);
}

// Hue-preserving C1-continuous Linear-space soft-shoulder tone convergence for Unity BIRP (no ACES Filmic):
// Preserves vivid turquoise/sapphire hue saturation (ZERO milky grey washout!) while gently taming >0.85 HDR spikes.
float3 VRCWater_ApplyTonalConvergence(float3 col, float amount)
{
    float amt = saturate(amount);
    if (amt <= 1e-4)
    {
        return col;
    }

    // Per-channel soft knee above 0.72 preserves rich blue/teal chroma without desaturating midtones to grey!
    float knee = 0.72;
    float3 excess = max(col - knee, float3(0.0, 0.0, 0.0));
    float3 compressed = min(col, knee) + excess / (1.0 + excess * 0.62);
    return lerp(col, compressed, amt);
}

// -----------------------------------------------------------------------------
// Underwater Backface — 100% Pure Liquid Mirror TIR + Refracted Snell's Window
// Uses 1-Tap Screen-Space Underwater Reflection on _VRCWaterGrabTex so the wavy
// underside of the water surface mirrors the live sunlit pool walls & lane lines!
// -----------------------------------------------------------------------------
float3 VRCWater_EvaluateBackfaceSnell(
    float3 refractedAboveColor,
    float3 worldPos,
    float2 baseScreenUV,
    float3 baseRayPerZ,
    float3 N_under,
    float3 V,
    float perceptualRoughness,
    float3 ambientSH,
    float3 mainLightCol)
{
    float NdotV = saturate(dot(N_under, V));
    float softness = max(_SnellWindowSoftness, 0.01);
    // Physically gate Snell's window to upward-looking rays (-V.y = rayDir.y > 0) and non-silhouette grazing angles
    // so horizontal/downward wave-trough silhouettes NEVER flash a bright 1px white skybox rim underwater!
    float upLookGate  = smoothstep(-0.02, 0.16, -V.y);
    float grazingGate = smoothstep(0.02, 0.18, NdotV);
    float windowMask  = smoothstep(_SnellCriticalCos - softness, _SnellCriticalCos + softness, NdotV) * upLookGate * grazingGate;

    // Reflect underwater view ray downward/across into the pool interior
    float3 reflDir = reflect(-V, N_under);
    reflDir.y = min(reflDir.y, -0.02);

    // 1. Probe fallback reflection
    float3 envRefl = VRCWater_SampleEnvironmentReflection(worldPos, reflDir, perceptualRoughness * 0.5);

    // 2. Live 1-tap Screen-Space Reflection of the underwater walls, floor & lane lines!
    // Rejects un-absorbed skybox & above-water cliffs, and scales path extinction by actual underwater distance!
    float3 extinction = VRCWater_ComputeExtinction();
    float3 approxHitWS = worldPos + reflDir * 3.8;
    float4 hitClip = mul(UNITY_MATRIX_VP, float4(approxHitWS, 1.0));
    float3 tirMirror = envRefl;
    float tirPathMeters = 1.35;

    if (hitClip.w > 0.1)
    {
        float4 hitScreen = ComputeNonStereoScreenPos(hitClip);
        float2 ssrUV = hitScreen.xy / hitScreen.w;
        float2 border = min(ssrUV, 1.0 - ssrUV);
        float ssrWeight = smoothstep(0.01, 0.14, min(border.x, border.y));

        if (ssrWeight > 1e-3)
        {
            float2 clampedSSR = saturate(ssrUV);
            bool ssrSky = false;
            float ssrEyeZ = VRCWater_SampleSceneLinearEyeDepth(clampedSSR, ssrSky);
            if (!ssrSky && ssrEyeZ > 0.05)
            {
                // Differential view-ray reconstruction from baseRayPerZ (exact under VR SPI asymmetric canted frustums!)
                float3 camRightWS = UNITY_MATRIX_V[0].xyz;
                float3 camUpWS    = UNITY_MATRIX_V[1].xyz;
                float projX = max(abs(UNITY_MATRIX_P[0][0]), 0.5);
                float projY = max(abs(UNITY_MATRIX_P[1][1]), 0.5);
                float2 deltaUV = clampedSSR - baseScreenUV;
                float3 ssrRayPerZ = baseRayPerZ
                    + camRightWS * (deltaUV.x * (2.0 / projX))
                    + camUpWS    * (deltaUV.y * (2.0 / projY));
                float3 ssrHitWS = _WorldSpaceCameraPos + ssrRayPerZ * ssrEyeZ;
                float submergedGate = 1.0 - smoothstep(worldPos.y - 0.05, worldPos.y + 0.20, ssrHitWS.y);
                ssrWeight *= submergedGate;
                tirPathMeters = lerp(1.35, clamp(length(ssrHitWS - worldPos) + 0.65, 1.0, 14.0), ssrWeight);

                if (ssrWeight > 1e-3)
                {
                    float3 ssrCol = VRCWater_SampleGrabColor(clampedSSR);
                    tirMirror = lerp(envRefl, ssrCol, ssrWeight * 0.88);
                }
            }
        }
    }

    // Apply physical pure-water path absorption + scene-lit deep scatter equilibrium (prevents night/bioluminescent self-glow!)
    float3 tirTransmittance = exp(-extinction * tirPathMeters) * _UnderwaterTint.rgb;
    float3 sceneLight = max(ambientSH + mainLightCol * 0.50, float3(0.0, 0.0, 0.0));
    float3 deepScatterEq = max(_ScatterColor.rgb, float3(0.0, 0.0, 0.0)) * (_ScatterIntensity * 0.32) * _UnderwaterTint.rgb * sceneLight;
    float3 tirColor = tirMirror * tirTransmittance + deepScatterEq * (1.0 - exp(-extinction * (tirPathMeters * 0.65)));
    tirColor = lerp(deepScatterEq, tirColor, smoothstep(0.0, 0.10, NdotV));

    // Inside Snell's Window: clear view of ceiling/sky above with natural grazing Fresnel transition
    float fresnelInside = VRCWater_FresnelSchlick(NdotV, _FresnelF0, _FresnelPower);
    float3 windowColor = lerp(refractedAboveColor, tirColor, fresnelInside * 0.55);

    return lerp(tirColor, windowColor, windowMask);
}

#endif // VRCWATER_OPTICS_INCLUDED
