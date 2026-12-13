#ifndef VRCWATER_CAUSTICS_INCLUDED
#define VRCWATER_CAUSTICS_INCLUDED

#include "VRCWater_Common.cginc"
#include "VRCWater_Interaction.cginc"

// -----------------------------------------------------------------------------
// Photorealistic Dual-Layer Exact Voronoi Prismatic Caustics + Shadow Gating
// - 3D light-aligned water-entry projection (zero stretching on steps/boulders/slopes)
// - Exact perpendicular Voronoi ridge distance (Inigo Quilez metric) + analytical ridge normal
// - Zero-extra-loop directional RGB chromatic dispersion scaled by real vertical water depth
// - Live interactive SWE ripple refraction & crest focusing
// - Distance-adaptive fwidth VR anti-aliasing + Linear-space shadow gating (Pool & Lake!)
// -----------------------------------------------------------------------------

float _CausticsIntensity;
float _CausticsScale;
float _CausticsSpeed;
float _CausticsChromaticSplit;
float _CausticsSharpness;
float _CausticsShallowFade;
float _CausticsDepthFade;
float _CausticsShadowGate;
float _CausticsRippleDistort;
float _CausticsRippleFocus;
float _CausticsConservation;
half4 _CausticsTint;

#if defined(_USE_CAUSTICS_TEXTURE)
    UNITY_DECLARE_TEX2D(_CausticsTex);
#endif

// Reconstruct world-space floor/lakebed normal from quad-coherent screen derivatives
// Oriented strictly toward camera so steep curved boulders & walls never suffer sign discontinuities!
float3 VRCWater_ReconstructBottomNormal(float3 bottomWorldPos)
{
    float3 dpdx = ddx(bottomWorldPos);
    float3 dpdy = ddy(bottomWorldPos);
    float3 n = cross(dpdy, dpdx);
    float lenSq = dot(n, n);
    float3 safeN = (lenSq < 1e-8) ? float3(0.0, 1.0, 0.0) : (n * rsqrt(lenSq));
    float3 toCam = _WorldSpaceCameraPos - bottomWorldPos;
    return (dot(safeN, toCam) < 0.0) ? -safeN : safeN;
}

// Evaluates exact perpendicular Voronoi ridge distance (F1/F2 bisecting plane), analytical ridge normal,
// and flanking dark-trough depletion halo in a SINGLE 3x3 loop.
// Returns float4(brightRGB, flankingTrough).
float4 VRCWater_ExactVoronoiPrismaticAndTrough(
    float2 p,
    float2 splitVec,
    float sharpness,
    float aaWidth)
{
    float2 iCell = floor(p);
    float2 fCell = frac(p);

    float d1 = 8.0;
    float d2 = 8.0;
    float2 r1 = float2(0.0, 0.0);
    float2 r2 = float2(1.0, 0.0);

    [unroll]
    for (int dy = -1; dy <= 1; dy++)
    {
        [unroll]
        for (int dx = -1; dx <= 1; dx++)
        {
            float2 neighbor = float2((float)dx, (float)dy);
            float2 jitter = 0.12 + 0.76 * VRCWater_Hash22(iCell + neighbor);
            float2 rel = neighbor + jitter - fCell;
            float distSq = dot(rel, rel);
            if (distSq < d1)
            {
                d2 = d1;
                r2 = r1;
                d1 = distSq;
                r1 = rel;
            }
            else if (distSq < d2)
            {
                d2 = distSq;
                r2 = rel;
            }
        }
    }

    float2 diff = r2 - r1;
    float invDiffLen = rsqrt(max(dot(diff, diff), 1e-6));
    float2 edgeNormal = diff * invDiffLen;
    float edgeDist = dot(0.5 * (r1 + r2), edgeNormal);

    // Analytical directional RGB dispersion perpendicular to each caustic filament!
    float projSplit = dot(splitVec, edgeNormal);
    const float ridgeBase = 0.135;
    float ridgeWidth = ridgeBase + aaWidth;
    float dR = abs(edgeDist + projSplit);
    float dG = abs(edgeDist);
    float dB = abs(edgeDist - projSplit);

    float3 filament = saturate(float3(
        1.0 - smoothstep(0.0, ridgeWidth, dR),
        1.0 - smoothstep(0.0, ridgeWidth, dG),
        1.0 - smoothstep(0.0, ridgeWidth, dB)));

    // Energy-conserving distance AA + crisp blazing core (DXVK/Vulkan pow(0, non-int) safe!)
    float energyNorm = ridgeBase / ridgeWidth;
    float3 safeFil = max(filament, float3(1e-6, 1e-6, 1e-6));
    float3 filMask = step(float3(1e-5, 1e-5, 1e-5), filament);
    float3 bright = (pow(safeFil, sharpness) * 0.92 + pow(safeFil, sharpness * 0.45) * 0.10) * (filMask * energyNorm);

    // Flanking dark-trough halo (0 on bright ridge, peaks in adjacent depleted trough)
    float ad = abs(edgeDist);
    float trough = smoothstep(0.05, 0.20 + aaWidth * 0.5, ad) * (1.0 - smoothstep(0.22 + aaWidth * 0.5, 0.46 + aaWidth, ad));

    return float4(bright, trough);
}

// Note: Must be called outside divergent pixel branches so ddx/ddy & fwidth stay 100% quad-coherent!
float3 VRCWater_EvaluateCaustics(
    VRCWaterDepthInfo depthInfo,
    float3 refractedBottomColor,
    float3 lightDirWS,
    float3 lightColor,
    float3 waveNormalWS,
    float2 rippleGradXZ,
    float rippleCurvature,
    float time)
{
    #if !defined(_USE_CAUSTICS)
        return float3(0.0, 0.0, 0.0);
    #else
        float vDepth = max(depthInfo.verticalDepth, 0.0);
        float shallowMask = smoothstep(0.015, max(_CausticsShallowFade, 0.03), vDepth);
        float deepMask = exp(-vDepth / max(_CausticsDepthFade, 0.25));
        // Extended smooth range so expansive alpine lakes retain vivid shore caustics without sudden cutoffs
        float distFade = 1.0 - smoothstep(26.0, 92.0, depthInfo.waterEyeDepth);
        float validDepth = depthInfo.depthValid ? 1.0 : 0.0;
        float depthEnvelope = shallowMask * deepMask * distFade * validDepth;

        float3 sunDir = normalize(float3(lightDirWS.x, max(lightDirWS.y, 0.32), lightDirWS.z));
        // Project 3D underwater point back along refracted sunlight ray onto water entry plane
        float2 surfXZ = depthInfo.bottomWorldPos.xz + sunDir.xz * (vDepth / sunDir.y);

        // Quad-coherent screen derivatives computed unconditionally across 2x2 pixel quad!
        float3 bottomN = VRCWater_ReconstructBottomNormal(depthInfo.bottomWorldPos);
        float2 surfDeriv = fwidth(surfXZ);
        float pixelFootprint = max(surfDeriv.x, surfDeriv.y);

        // Skip expensive Voronoi loops safely ONLY AFTER quad-coherent derivatives are evaluated
        // (Single-exit structure avoids FXC warning X4000 on [branch] with early return)
        float3 finalCaustics = float3(0.0, 0.0, 0.0);
        UNITY_BRANCH
        if (depthEnvelope > 1e-4 && _CausticsIntensity > 1e-4 && dot(lightColor, lightColor) > 0.0)
        {
            float t = time * _CausticsSpeed;
            float scale = max(_CausticsScale, 0.1);

            // Sample true sun-entry interactive wave lens directly at surfXZ (eliminates camera-angle parallax sticker drift on ground!)
            float2 sunEntrySlopeXZ;
            float  sunLensCurv;
            float  sunFoamShadow;
            VRCWater_SampleCausticWaveLensAtSunEntry(surfXZ, sunEntrySlopeXZ, sunLensCurv, sunFoamShadow);
            // Fallback to caller-supplied values if outside inner window (e.g. outer cascade)
            if (dot(sunEntrySlopeXZ, sunEntrySlopeXZ) < 1e-8 && abs(sunLensCurv) < 1e-5)
            {
                sunEntrySlopeXZ = rippleGradXZ;
                sunLensCurv = clamp(rippleCurvature, -1.0, 1.0);
            }

            float2 surfSlope = -waveNormalWS.xz / max(waveNormalWS.y, 0.45);
            float2 rippleAdvect = -sunEntrySlopeXZ * (_CausticsRippleDistort * 0.36 * saturate(vDepth * 0.85 + 0.12));
            // Gentle ambient slope warp (0.42 instead of 1.15 -> eliminates rubbery double-warped ground polygons!)
            float2 slopeWarp = surfSlope * (0.42 * saturate(vDepth * 0.65 + 0.10)) + rippleAdvect;
            float posFocus = max(sunLensCurv, 0.0);
            float negTrough = max(-sunLensCurv, 0.0);
            float focusGain = 1.0 + posFocus * (_CausticsRippleFocus * 0.95) * saturate(vDepth * 1.1 + 0.18);

            float3 causticRGB;
            #if defined(_USE_CAUSTICS_TEXTURE)
                float2 baseUV = surfXZ * scale + slopeWarp;
                float split = _CausticsChromaticSplit * saturate(vDepth * 0.85);
                float causticMip = clamp(log2(max(pixelFootprint * scale * 90.0, 1.0)), 0.0, 4.0);
                float cR = UNITY_SAMPLE_TEX2D_LOD(_CausticsTex, baseUV * 0.35 + float2(split, 0.0) + t * 0.03, causticMip).r;
                float cG = UNITY_SAMPLE_TEX2D_LOD(_CausticsTex, baseUV * 0.35 + t * 0.03, causticMip).r;
                float cB = UNITY_SAMPLE_TEX2D_LOD(_CausticsTex, baseUV * 0.35 - float2(split, 0.0) + t * 0.03, causticMip).r;
                float3 texRaw = pow(saturate(float3(cR, cG, cB)), max(_CausticsSharpness, 0.6)) * focusGain;
                float3 texComp = texRaw / (1.0 + texRaw * 0.35);
                causticRGB = lerp(texComp, texComp - 0.18, saturate(_CausticsConservation));
            #else
                // Smooth multi-scale organic wave domain warp + surface slope pull
                float warpA = VRCWater_ValueNoise2DGrad(surfXZ * (scale * 0.85) + float2( 0.24, -0.18) * t).x - 0.5;
                float warpB = VRCWater_ValueNoise2DGrad(surfXZ * (scale * 1.45) + float2(-0.20,  0.25) * t + float2(4.3, 2.1)).x - 0.5;
                float2 waveWarp = float2(warpA, warpB) * (0.46 + 0.22 * saturate(vDepth * 0.6)) + slopeWarp;

                // Fine 1.72x / 2.22x filament layers stretched & pulled by live wave slopes
                float2 pA = surfXZ * (scale * 1.72) + waveWarp + float2(0.16, -0.11) * t;
                const float2x2 goldenRot = float2x2(-0.737369, -0.675490, 0.675490, -0.737369);
                float2 pB = mul(goldenRot, surfXZ * (scale * 2.22) + waveWarp * 1.15) + float2(-0.14, 0.18) * t + float2(3.7, 1.9);

                // Distance-adaptive VR anti-aliasing smoothly widens ridges at far distances (energy-conserving!)
                float aaWidth = clamp(pixelFootprint * scale * 0.42, 0.0, 0.24);
                float sharp = max(_CausticsSharpness * 1.42, 1.0) * lerp(1.0, 0.68, saturate(aaWidth * 3.5));

                float splitAmp = _CausticsChromaticSplit * (1.45 * saturate(vDepth * 0.85));
                float2 splitA = float2( 0.88,  0.47) * splitAmp;
                float2 splitB = float2(-0.62,  0.78) * splitAmp;

                float4 resA = VRCWater_ExactVoronoiPrismaticAndTrough(pA, splitA, sharp, aaWidth);
                float4 resB = VRCWater_ExactVoronoiPrismaticAndTrough(pB, splitB, sharp * 1.07, aaWidth);

                // Wave breakup mask breaks rigid polygons into sparkling broken sunlight filaments
                float breakupN = VRCWater_ValueNoise2DGrad(surfXZ * (scale * 0.95) + slopeWarp * 0.65 + float2(-0.12, 0.15) * t).x;
                float breakupMask = lerp(0.45, 1.05, smoothstep(0.18, 0.82, breakupN));

                float3 rawCaustic = (resA.rgb * 0.46 + resB.rgb * 0.44 + (resA.rgb * resB.rgb) * 1.55) * breakupMask * focusGain;
                float3 rawComp = rawCaustic / (1.0 + rawCaustic * 0.35);

                // Energy-conserving flanking dark-trough halo + Fluid-Flux Interactive Wave-Lens Crest Ring & Trough/Foam Shadow!
                float sharpTroughScale = 1.0 / (1.0 + 0.30 * max(sharp - 1.0, 0.0));
                float troughField = ((resA.w * 0.52 + resB.w * 0.48) * 0.15 + 0.008) * sharpTroughScale;
                // Traveling sunlit golden wave-crest caustic band + subtle concave trough & splash-foam floor shadow!
                float3 waveCrestRing = float3(1.04, 0.98, 0.86) * (posFocus * 0.46 * saturate(_CausticsRippleFocus) * saturate(vDepth * 1.2 + 0.15));
                float  waveFloorShadow = (negTrough * 0.24 * saturate(_CausticsRippleFocus) + sunFoamShadow * 0.32) * saturate(vDepth * 0.9 + 0.15);
                float3 conservedDelta = (rawComp + waveCrestRing) * (1.0 - sunFoamShadow * 0.45) - (troughField + waveFloorShadow).xxx;
                causticRGB = lerp((rawComp + waveCrestRing) * (1.0 - sunFoamShadow * 0.45), conservedDelta, saturate(_CausticsConservation));
            #endif

            // Gently attenuate caustics on steep vertical walls (bottomN.y ~ 0) while preserving curved rocks & steps
            float NdotL = smoothstep(-0.08, 0.50, dot(bottomN, sunDir));
            float floorBias = smoothstep(0.22, 0.72, bottomN.y);

            // Adaptive Linear-Space Sun-Weighted Shadow Gating
            float bottomWarmLuma = dot(refractedBottomColor, float3(0.45, 0.40, 0.15));
            float gate = saturate(_CausticsShadowGate);
            float gateStrength = smoothstep(0.0, 0.18, gate);
            float shadowLo = lerp(0.06, 0.32, gate);
            float shadowHi = lerp(0.14, 0.56, gate);
            float shadowMask = smoothstep(shadowLo, shadowHi, bottomWarmLuma);
            float gatedShadow = lerp(1.0, shadowMask, gateStrength);

            finalCaustics = causticRGB * _CausticsTint.rgb * lightColor * (_CausticsIntensity * depthEnvelope * NdotL * floorBias * gatedShadow);
        }
        return finalCaustics;
    #endif
}

#endif // VRCWATER_CAUSTICS_INCLUDED
