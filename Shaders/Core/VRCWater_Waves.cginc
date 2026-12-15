#ifndef VRCWATER_WAVES_INCLUDED
#define VRCWATER_WAVES_INCLUDED

#include "VRCWater_Common.cginc"
#include "VRCWater_Interaction.cginc"
#include "VRCWater_Weather.cginc"
#include "../Ocean/VRCWater_Ocean.cginc"

// -----------------------------------------------------------------------------
// Two-Tier Physical Liquid Wave Model (Zero "Perlin Orange-Peel" Noise!)
// Tier 1: Dispersive smooth glassy swells (1.5m - 4.2m) bending window
//         reflections & underwater lane lines into smooth liquid S-curves.
// Tier 2: Spatially modulated capillary wave packets (0.18m - 0.55m) creating
//         alternating mirror-smooth patches and sparkling fine ripple clusters.
// Tier 3: Real-time 2D wave-equation CRT ripples from players & floating props.
// -----------------------------------------------------------------------------
struct VRCWaterWaveSample
{
    float3 displacement;     // World-space 3D vertex offset (Choppiness XZ + Height Y)
    float3 worldNormal;      // Final perturbed world-space normal (reflection & specular)
    float3 macroWorldNormal; // Low-frequency macro wave normal for HPWater steep-slope specular self-occlusion
    float3 refractionNormal; // Smooth liquid normal for clean refraction & caustics (no sandpaper jitter!)
    float  distantRoughness; // Distance-filtered sub-pixel normal variance -> silky satin sheen
    float2 totalSlopeXZ;     // Combined surface (dh/dx, dh/dz) for physical caustics
    float2 rippleSlopeXZ;    // Real-time interactive SWE gradient
    float  rippleCurvature;  // Real-time convex wave curvature
    float  foamMask;         // 0..1 flow-advected cellular lace foam mask
    float  foamRoughness;    // Extra roughness on aerated bubble crests
    float  causticBoost;     // Surface curvature modulation
    float  oceanFoamMask;       // 0..1 Open Ocean Jacobian whitecap + directional coastal surf foam
    float  oceanBubblesMask;    // 0..1 Lingering submerged aerated turquoise bubble veil beneath water skin
    float  oceanFoamCloud;      // 0..1 Organic turbulent cloud noise for ragged frothy seafoam edges
    float  oceanCrestSSS;       // 0..1 Thin ocean crest translucency mask for backlit SSS
    float2 oceanSurfFlowXZ;     // Shoreward/seaward shoreline advection offset for fluid sliding foam
    float2 oceanFlowVelXZ;      // Continuous coastal + open-ocean flow velocity for Dual-Phase FlowMap advection
    float  oceanHorizonFactor;  // 0..1 smooth Oceanology horizon correction distance factor
    float  oceanSwashMask;      // 0..1 Thin translucent beach swash veil indicator
    float  oceanBioSurfMask;   // 0..1 Strictly nearshore plunging-crest Blue Tears shear core (0 in deep open sea!)
    float  oceanBioLaceMask;   // 0..1 Strictly nearshore churning lacy trailing foam web (0 in deep open sea!)
    float  oceanBioVolumeMask; // 0..1 Strictly nearshore 3D translucent curling wave-face sapphire volume (0 in deep open sea!)
    float  oceanBioTroughRefl; // 0..1 Strictly nearshore dark-trough mirror reflection of approaching glowing wave (0 in deep sea!)
    float  oceanCoastValid;    // 0..1 Valid baked CoastSDF coverage mask
};

float _WaveTimeScale;
float _SwellAmplitude;
float _SwellScale;
float _SwellSpeed;
float _MicroRippleScale;
float _MicroRippleSpeed;
float _MicroRippleStrength;
float4 _MicroRippleDirection; // xy = subtle circulation drift direction
float _MicroVertexAmplitude;
float _WavePacketContrast;    // 0 = uniform ripples, 1 = strong glassy vs rippled patches
float _LakeWindGustStrength;  // 0 = pool mode, 0.5-0.85 = gliding calm-mirror vs breezy cat's-paw lake patches
float _LakeWindGustScale;     // World frequency of drifting breeze gusts (1/m)
float _ShoreWaveDamping;      // Damps wave slopes smoothly in shallow beach water (< N meters)
float _DetailNormalMicroScale;
float _QualityTier;

#if defined(_USE_DETAIL_NORMAL_MAP)
    UNITY_DECLARE_TEX2D(_DetailNormalMap);
    float _DetailNormalScale;
    float _DetailNormalSpeed;
    float _DetailNormalStrength;
#endif

// Tier 1: Trochoidal Peaked 3D Pool Swells (1.6m - 3.8m wavelength, sculpted Gerstner crests):
// returns float3(heightY, dh/dx, dh/dz)
float3 VRCWater_EvaluatePoolSwellHeightAndGrad(float2 xz, float time)
{
    if (_SwellAmplitude <= 1e-5)
    {
        return float3(0.0, 0.0, 0.0);
    }

    float t = time * _WaveTimeScale * _SwellSpeed;
    float kBase = max(_SwellScale, 0.05);

    const float2 d0 = float2( 0.940,  0.342);
    const float2 d1 = float2(-0.766,  0.643);
    const float2 d2 = float2( 0.259, -0.966);
    const float2 d3 = float2(-0.866, -0.500);

    float k0 = kBase * 0.88;
    float k1 = kBase * 1.22;
    float k2 = kBase * 1.65;
    float k3 = kBase * 2.20;

    float p0 = dot(xz, d0) * k0 + t * 0.95;
    float p1 = dot(xz, d1) * k1 - t * 1.16;
    float p2 = dot(xz, d2) * k2 + t * 1.38;
    float p3 = dot(xz, d3) * k3 - t * 1.62;

    float a0 = _SwellAmplitude * 0.35;
    float a1 = _SwellAmplitude * 0.28;
    float a2 = _SwellAmplitude * 0.21;
    float a3 = _SwellAmplitude * 0.16;

    // Subtle 2nd-order crest shaping (natural liquid crests without stormy ocean steepness!)
    float h0 = sin(p0) + 0.10 * sin(2.0 * p0);
    float h1 = sin(p1) + 0.10 * sin(2.0 * p1);
    float h2 = sin(p2) + 0.09 * sin(2.0 * p2);
    float h3 = sin(p3) + 0.08 * sin(2.0 * p3);
    float h = h0 * a0 + h1 * a1 + h2 * a2 + h3 * a3;

    float g0 = (cos(p0) + 0.20 * cos(2.0 * p0)) * a0 * k0;
    float g1 = (cos(p1) + 0.20 * cos(2.0 * p1)) * a1 * k1;
    float g2 = (cos(p2) + 0.18 * cos(2.0 * p2)) * a2 * k2;
    float g3 = (cos(p3) + 0.16 * cos(2.0 * p3)) * a3 * k3;

    float2 grad = d0 * g0 + d1 * g1 + d2 * g2 + d3 * g3;
    return float3(h, grad.x, grad.y);
}

// Tier 2 + Tier 3: Golden-Angle (2.39996 rad, Unity-SWE) Rotated Anisotropic Facets + Distance-Adaptive Anti-Shimmer!
// Delivers intricate, crisp liquid facets up close while staying silky-smooth & flicker-free across the pool!
// Returns float4(heightVal, slopeX, slopeZ, packetMask) so high-frequency wind detail respects calm mirror lanes.
float4 VRCWater_EvaluateCapillaryWavePackets(float2 xz, float2 swellGrad, float time, float distDetailFade)
{
    float t = time * _WaveTimeScale * _MicroRippleSpeed;
    float kCap = max(_MicroRippleScale, 0.1) * 2.55;
    float2 drift = _MicroRippleDirection.xy * t;
    float2 pos = xz + drift - swellGrad * 0.24;

    // Golden-angle rotation matrix (137.508 deg) breaks all directional periodicity!
    const float2x2 goldenRot = float2x2(-0.737369, -0.675490, 0.675490, -0.737369);

    float envA = sin(dot(xz, float2( 0.42, 0.29)) + t * 0.30);
    float envB = cos(dot(xz, float2(-0.27, 0.44)) - t * 0.24);
    float rawPacket = saturate((envA * envB) * 0.5 + 0.55);
    float packetMask = lerp(1.0, lerp(0.58, 1.0, smoothstep(0.15, 0.85, rawPacket)), saturate(_WavePacketContrast));

    // Natural Lake Wind Gust ("Cat's-Paw") Patches:
    // Creates sweeping mirror-calm reflection lanes alongside shimmering wind-ruffled bays!
    if (_LakeWindGustStrength > 1e-4)
    {
        float gScale = max(_LakeWindGustScale, 0.008);
        float2 windDir = normalize(_MicroRippleDirection.xy + float2(1e-4, 0.0));
        float2 windPerp = float2(-windDir.y, windDir.x);
        float2 gustUV = float2(
            dot(xz, windDir) * gScale - t * 0.075,
            dot(xz, windPerp) * (gScale * 1.65) + t * 0.022);
        float g1 = VRCWater_ValueNoise2DGrad(gustUV).x;
        float g2 = VRCWater_ValueNoise2DGrad(gustUV * 2.25 + float2(3.7, -t * 0.05)).x;
        float gustField = smoothstep(0.24, 0.78, g1 * 0.66 + g2 * 0.34);
        float gustMod = lerp(0.14, 1.18, gustField);
        packetMask *= lerp(1.0, gustMod, saturate(_LakeWindGustStrength));
    }

    // Medium Anisotropic Cross-Chop Band (6 golden-angle rotated directions, 0.48m - 1.05m)
    float2 d0 = float2(0.966, 0.259);
    float2 d1 = mul(goldenRot, d0);
    float2 d2 = mul(goldenRot, d1);
    float2 d3 = mul(goldenRot, d2);
    float2 d4 = mul(goldenRot, d3);
    float2 d5 = mul(goldenRot, d4);

    float q0 = dot(pos, d0) * (kCap * 0.92) + t * 1.38;
    float q1 = dot(pos, d1) * (kCap * 1.18) - t * 1.62;
    float q2 = dot(pos, d2) * (kCap * 1.48) + t * 1.88;
    float q3 = dot(pos, d3) * (kCap * 1.82) - t * 2.16;
    float q4 = dot(pos, d4) * (kCap * 2.18) + t * 2.44;
    float q5 = dot(pos, d5) * (kCap * 2.55) - t * 2.72;

    float2 medSlope = d0 * (cos(q0) * 0.24)
                    + d1 * (cos(q1) * 0.21)
                    + d2 * (cos(q2) * 0.18)
                    + d3 * (cos(q3) * 0.15)
                    + d4 * (cos(q4) * 0.12)
                    + d5 * (cos(q5) * 0.10);

    // Fine Golden-Angle Domain-Warped Crystalline Wavelets (0.20m - 0.35m) — distance-adaptive (crisp near, smooth far!)
    float2 fineSlope = float2(0.0, 0.0);
    float fineVal = 0.0;
    if (distDetailFade > 0.01)
    {
        float2 finePos = pos - medSlope * 0.14;
        float kFine = kCap * 3.50;
        float2 f0 = mul(goldenRot, d5);
        float2 f1 = mul(goldenRot, f0);
        float2 f2 = mul(goldenRot, f1);
        float2 f3 = mul(goldenRot, f2);

        float r0 = dot(finePos, f0) * (kFine * 1.00) - t * 2.85;
        float r1 = dot(finePos, f1) * (kFine * 1.18) + t * 3.18;
        float r2 = dot(finePos, f2) * (kFine * 1.38) - t * 3.48;
        float r3 = dot(finePos, f3) * (kFine * 1.58) + t * 3.80;

        fineSlope = (f0 * cos(r0) * 0.30
                   + f1 * cos(r1) * 0.26
                   + f2 * cos(r2) * 0.23
                   + f3 * cos(r3) * 0.21) * (0.36 * distDetailFade);
        fineVal = (sin(r0) * 0.10 + sin(r1) * 0.08) * distDetailFade;
    }

    float2 totalCapSlope = (medSlope + fineSlope) * packetMask;
    float val = (sin(q0) * 0.26 + sin(q1) * 0.22 + sin(q2) * 0.18 + sin(q3) * 0.16 + fineVal) * packetMask;
    return float4(val, totalCapSlope.x, totalCapSlope.y, packetMask);
}

// -----------------------------------------------------------------------------
// Vertex stage displacement (Gerstner swell pinch + 4-way 3D chop + SWE Flux)
// -----------------------------------------------------------------------------
float3 VRCWater_EvaluateVertexDisplacement(float3 worldPos, float time)
{
    float3 swell = VRCWater_EvaluatePoolSwellHeightAndGrad(worldPos.xz, time);
    float h = swell.x;
    float2 gerstnerXZ = clamp(-swell.yz * 0.12, float2(-0.015, -0.015), float2(0.015, 0.015));

    if (_MicroVertexAmplitude > 1e-5)
    {
        float t = time * _WaveTimeScale * _MicroRippleSpeed;
        float kV = min(max(_MicroRippleScale, 0.1) * 2.4, 6.2);
        float w1 = sin(dot(worldPos.xz, float2( 0.88,  0.47)) * kV + t * 1.45);
        float w2 = cos(dot(worldPos.xz, float2(-0.58,  0.81)) * (kV * 1.28) - t * 1.65);
        float w3 = sin(dot(worldPos.xz, float2( 0.31, -0.95)) * (kV * 1.62) + t * 1.92);
        float w4 = cos(dot(worldPos.xz, float2(-0.82, -0.57)) * (kV * 1.95) - t * 2.15);
        h += (w1 * 0.36 + w2 * 0.28 + w3 * 0.20 + w4 * 0.16) * _MicroVertexAmplitude;
    }

    VRCWaterInteractionSample inter = VRCWater_SampleInteractionVertex(worldPos);
    float3 disp = float3(gerstnerXZ.x + inter.displacementXYZ.x, h + inter.displacementXYZ.y, gerstnerXZ.y + inter.displacementXYZ.z);
    #if defined(_USE_OCEAN_MODE)
        disp += VRCWater_EvaluateOceanVertex(worldPos, time);
    #endif
    return disp;
}

// Exact 3-step Barzilai-Borwein / Secant Quasi-Newton horizontal inverse (superlinear convergence: <1mm even at Q*k*A=0.72!)
// Shared 1:1 between VRCWater_Surface (Pass 1 & Pass 2 topological waterline clip) and VRCWater_UnderwaterOverlay!
float VRCWater_EvaluateWaterlineHeight(float2 xz, float baseY, float time)
{
    float2 r0 = xz;
    float3 d0 = VRCWater_EvaluateVertexDisplacement(float3(r0.x, baseY, r0.y), time);
    float2 e0 = d0.xz;

    float2 r1 = xz - d0.xz;
    float3 d1 = VRCWater_EvaluateVertexDisplacement(float3(r1.x, baseY, r1.y), time);
    float2 e1 = r1 + d1.xz - xz;

    float2 dr1 = r1 - r0;
    float2 de1 = e1 - e0;
    float de1Sq = dot(de1, de1);
    float a1 = (de1Sq > 1e-8) ? clamp(dot(dr1, de1) / de1Sq, 0.40, 3.85) : 1.0;
    float2 r2 = r1 - e1 * a1;
    float3 d2 = VRCWater_EvaluateVertexDisplacement(float3(r2.x, baseY, r2.y), time);
    float2 e2 = r2 + d2.xz - xz;
    if (dot(e2, e2) < 4e-6) return baseY + d2.y;

    float2 dr2 = r2 - r1;
    float2 de2 = e2 - e1;
    float de2Sq = dot(de2, de2);
    float a2 = (de2Sq > 1e-8) ? clamp(dot(dr2, de2) / de2Sq, 0.40, 3.85) : 1.0;
    float2 r3 = r2 - e2 * a2;
    float3 d3 = VRCWater_EvaluateVertexDisplacement(float3(r3.x, baseY, r3.y), time);
    float2 e3 = r3 + d3.xz - xz;

    float2 dr3 = r3 - r2;
    float2 de3 = e3 - e2;
    float de3Sq = dot(de3, de3);
    float a3 = (de3Sq > 1e-8) ? clamp(dot(dr3, de3) / de3Sq, 0.40, 3.85) : 1.0;
    float2 r4 = r3 - e3 * a3;
    float3 d4 = VRCWater_EvaluateVertexDisplacement(float3(r4.x, baseY, r4.y), time);
    return baseY + d4.y;
}

// -----------------------------------------------------------------------------
// Fragment stage normal & wave evaluation (world space, scale-invariant)
// -----------------------------------------------------------------------------
VRCWaterWaveSample VRCWater_EvaluateSurfaceWavesEx(
    float3 worldPos,
    float2 restWorldXZ,
    float3 baseNormalWS,
    float3 baseTangentWS,
    float3 baseBitangentWS,
    float time,
    bool evalFoam)
{
    VRCWaterWaveSample result = (VRCWaterWaveSample)0;
    result.displacement = float3(0.0, 0.0, 0.0);
    result.foamMask = 0.0;

    // 1. Calm swells + golden-angle distance-adaptive liquid facets (extended range for expansive lakes!)
    float camDist = length(worldPos - _WorldSpaceCameraPos);
    float distDetailFade = saturate(1.0 - (camDist - 5.0) / 26.0);
    float3 swell = VRCWater_EvaluatePoolSwellHeightAndGrad(worldPos.xz, time);
    float4 cap   = VRCWater_EvaluateCapillaryWavePackets(worldPos.xz, swell.yz, time, distDetailFade);

    float2 baseSlopeXZ = swell.yz + cap.yz * _MicroRippleStrength;
    float3 smoothRippleTS = normalize(float3(-baseSlopeXZ.x, -baseSlopeXZ.y, 1.0));
    float3 reflRippleTS = smoothRippleTS;
    float3 refrRippleTS = smoothRippleTS;
    float2 detailSlopeXZ = float2(0.0, 0.0);
    float  distantRough = 0.0;

    #if defined(_USE_DETAIL_NORMAL_MAP)
        float t = time * _WaveTimeScale * _DetailNormalSpeed;
        // Scale 0.34 maps 1.0 -> ~2.94m natural wind-wave tile (1024x1024 Phillips capillary-gravity detail, zero sandpaper static!)
        float baseDetailScale = max(_DetailNormalScale, 0.01) * 0.34;
        float microMult = max(_DetailNormalMicroScale, 1.0);
        // Modulate detail ripples by natural wind-gust envelope so calm mirror lanes stay glassy smooth!
        float gustMod = lerp(1.0, lerp(0.22, 1.08, saturate(cap.w)), saturate(_LakeWindGustStrength));

        #if defined(_USE_OCEAN_MODE)
            // Lock capillary sheet to Lagrangian restWorldXZ & downwind direction so fine ripples ride naturally on 3D swells!
            float detWindRad = _OceanWindDirection * 0.01745329252;
            float2 detWindDir = float2(cos(detWindRad), sin(detWindRad));
            float2 detWindPerp = float2(-detWindDir.y, detWindDir.x);
            float2 detPosXZ = restWorldXZ;
            float2 scrollA = (detWindDir * 0.034 + detWindPerp * 0.009) * t;
            float2 scrollB = (detWindDir * 0.028 - detWindPerp * 0.016) * t;
            float fadeA = saturate(1.0 - (camDist - 18.0) / 88.0);
            float fadeB = saturate(1.0 - (camDist - 10.0) / 38.0);
        #else
            float2 detPosXZ = worldPos.xz;
            float2 scrollA = float2(0.032, 0.019) * t;
            float2 scrollB = float2(-0.025, 0.029) * t;
            float fadeA = saturate(1.0 - (camDist - 8.0) / 36.0);
            float fadeB = saturate(1.0 - (camDist - 4.0) / 16.0);
        #endif

        // Band A: broad directional flowing wind ripples with distance AA fade
        float2 uvA = detPosXZ * baseDetailScale + scrollA;
        float3 detailTS = UnpackNormalWithScale(UNITY_SAMPLE_TEX2D(_DetailNormalMap, uvA), _DetailNormalStrength * gustMod * fadeA);

        // Band B: golden-angle rotated secondary cross-wavelets (High quality tier, inverse-rotated back to base tangent space!)
        UNITY_BRANCH
        if (_QualityTier >= 0.5)
        {
            const float2x2 goldenRot = float2x2(-0.737369, -0.675490, 0.675490, -0.737369);
            float2 uvB = mul(goldenRot, detPosXZ) * (baseDetailScale * microMult) + scrollB;
            float3 mapB = UnpackNormalWithScale(UNITY_SAMPLE_TEX2D(_DetailNormalMap, uvB), _DetailNormalStrength * 0.56 * gustMod * fadeB);
            mapB.xy = float2(goldenRot._m00 * mapB.x + goldenRot._m10 * mapB.y,
                             goldenRot._m01 * mapB.x + goldenRot._m11 * mapB.y);
            detailTS = VRCWater_BlendRNM(detailTS, mapB);
        }

        // Convert distance-filtered fine wave energy into silky satin sheen (EasyWaterscape DistantWaterRoughness)
        distantRough = min((1.0 - fadeA) * saturate(_DetailNormalStrength * 0.24) * gustMod, 0.055);
        detailSlopeXZ = -detailTS.xy / max(detailTS.z, 0.25);

        // Full flowing wind detail drives reflection & sun sparkles; refraction stays silky smooth (only 16% detail hint)
        reflRippleTS = VRCWater_BlendRNM(smoothRippleTS, detailTS);
        float3 refrDetailTS = normalize(lerp(float3(0.0, 0.0, 1.0), detailTS, 0.16));
        refrRippleTS = VRCWater_BlendRNM(smoothRippleTS, refrDetailTS);
    #endif

    float3 T = normalize(baseTangentWS);
    float3 B = normalize(baseBitangentWS);
    float3 N = normalize(baseNormalWS);
    float3 finalNormalWS = normalize(T * reflRippleTS.x + B * reflRippleTS.y + N * reflRippleTS.z);
    float3 refrNormalWS  = normalize(T * refrRippleTS.x + B * refrRippleTS.y + N * refrRippleTS.z);

    // 2. Blend real-time interactive 2D wave-equation CRT ripples into BOTH reflection & refraction normals!
    VRCWaterInteractionSample inter = VRCWater_SampleInteractionFragmentEx(worldPos, evalFoam);
    if (inter.windowWeight > 1e-4)
    {
        float3 wakeSlopeVec = float3(-inter.slopeXZ.x, 0.0, -inter.slopeXZ.y);
        finalNormalWS = normalize(finalNormalWS + wakeSlopeVec);
        refrNormalWS  = normalize(refrNormalWS  + wakeSlopeVec);
    }

    // Apply to shading only. Keep buoyancy, waterline, FFT and the interaction simulation unchanged.
    float2 weatherSlope = VRCWater_WeatherSlope(restWorldXZ, time, camDist);
    if (dot(weatherSlope, weatherSlope) > 0.0)
    {
        float3 perturbation = float3(-weatherSlope.x, 0.0, -weatherSlope.y);
        finalNormalWS = normalize(finalNormalWS + perturbation);
        refrNormalWS = normalize(refrNormalWS + perturbation);
    }

    // 3. GT-3 Open Ocean: Hybrid 16-Layer Synced Stokes+Gerstner + 3-Cascade Live TMA/Hasselmann FFT + Cnoidal Surf
    float2 oceanSlopeXZ = float2(0.0, 0.0);
    float3 macroNormalWS = N;
    #if defined(_USE_OCEAN_MODE)
        VRCWaterOceanEval ocean = VRCWater_EvaluateOceanFragment(worldPos, restWorldXZ, time, _QualityTier, evalFoam);
        float2 reflBaseSlope = -finalNormalWS.xz / max(finalNormalWS.y, 0.25);
        float2 refrBaseSlope = -refrNormalWS.xz / max(refrNormalWS.y, 0.25);
        finalNormalWS = normalize(float3(-(reflBaseSlope.x + ocean.slopeXZ.x), 1.0, -(reflBaseSlope.y + ocean.slopeXZ.y)));
        refrNormalWS  = normalize(float3(-(refrBaseSlope.x + ocean.slopeXZ.x * 0.85), 1.0, -(refrBaseSlope.y + ocean.slopeXZ.y * 0.85)));
        macroNormalWS = normalize(float3(-ocean.macroSlopeXZ.x, 1.0, -ocean.macroSlopeXZ.y));
        distantRough  = saturate(distantRough + ocean.distantRough);
        oceanSlopeXZ  = ocean.slopeXZ;
        result.oceanFoamMask = ocean.whitecapFoam;
        result.oceanBubblesMask = ocean.submergedBubbles;
        result.oceanFoamCloud = ocean.foamCloud;
        result.oceanCrestSSS = ocean.crestSSS;
        result.oceanSurfFlowXZ = ocean.surfFlowXZ;
        result.oceanFlowVelXZ = ocean.flowVelXZ;
        result.oceanHorizonFactor = ocean.horizonFactor;
        result.oceanSwashMask = ocean.surfSwashMask;
        result.oceanBioSurfMask = ocean.surfBioMask;
        result.oceanBioLaceMask = ocean.surfBioLace;
        result.oceanBioVolumeMask = ocean.surfBioVolume;
        result.oceanBioTroughRefl = ocean.surfBioTroughRefl;
        result.oceanCoastValid = ocean.coastValid;
    #else
        result.oceanFoamMask = 0.0;
        result.oceanBubblesMask = 0.0;
        result.oceanFoamCloud = 0.5;
        result.oceanCrestSSS = 0.0;
        result.oceanSurfFlowXZ = float2(0.0, 0.0);
        result.oceanFlowVelXZ = float2(0.0, 0.0);
        result.oceanHorizonFactor = 0.0;
        result.oceanSwashMask = 0.0;
        result.oceanBioSurfMask = 0.0;
        result.oceanBioLaceMask = 0.0;
        result.oceanBioVolumeMask = 0.0;
        result.oceanBioTroughRefl = 0.0;
        result.oceanCoastValid = 0.0;
    #endif

    result.worldNormal = finalNormalWS;
    result.macroWorldNormal = macroNormalWS;
    result.refractionNormal = refrNormalWS;
    result.distantRoughness = distantRough;
    result.totalSlopeXZ = baseSlopeXZ + detailSlopeXZ * 0.35 + inter.slopeXZ + oceanSlopeXZ + weatherSlope;
    result.rippleSlopeXZ = inter.slopeXZ;
    result.rippleCurvature = inter.curvature;
    result.foamMask = inter.foamMask;
    result.foamRoughness = inter.foamRoughness;
    result.causticBoost = saturate(cap.x * 1.5 + 0.5);
    return result;
}

VRCWaterWaveSample VRCWater_EvaluateSurfaceWaves(
    float3 worldPos,
    float2 restWorldXZ,
    float3 baseNormalWS,
    float3 baseTangentWS,
    float3 baseBitangentWS,
    float time)
{
    return VRCWater_EvaluateSurfaceWavesEx(worldPos, restWorldXZ, baseNormalWS, baseTangentWS, baseBitangentWS, time, true);
}

#if defined(_USE_OCEAN_MODE)
// Shared 1:1 Ocean Dual-Layer Foam + Submerged Bubbles + Fluid-Flux Dual-Phase FlowMap evaluator
// Called by BOTH ForwardBase (Pass 1) and ForwardAdd DIRECTIONAL_COOKIE (Pass 3) so CloudSky cookies match bit-for-bit!
void VRCWater_EvaluateOceanFoamAndBubbles(
    VRCWaterWaveSample wave,
    float2 restWorldXZ,
    float eyeDepth,
    float shoreDepthMetric,
    float time,
    out float outOceanFoam,
    out float outFrothCore,
    out float outOceanBubbles,
    out float2 outFoamMicroGrad)
{
    outOceanFoam = 0.0;
    outFrothCore = 0.0;
    outOceanBubbles = 0.0;
    outFoamMicroGrad = float2(0.0, 0.0);

    UNITY_BRANCH
    if (wave.oceanFoamMask > 1e-4 || (wave.oceanBubblesMask > 1e-4 && _OceanBubbleStrength > 1e-4))
    {
        float wRad = _OceanWindDirection * 0.01745329252;
        float2 wDir = float2(cos(wRad), sin(wRad));
        float2 wPerp = float2(-wDir.y, wDir.x);
        float fScale = max(_FoamLaceScale, 0.5);
        float oceanFoamMip = clamp(log2(max(eyeDepth * 0.12, 1.0)), 0.0, 3.0);

        // Fluid-Flux Dual-Phase FlowMap Continuous Advection (zero seam, liquid churning & streaming!)
        float flowCycle = time * 0.20;
        float flowP0 = frac(flowCycle);
        float flowP1 = frac(flowCycle + 0.5);
        float flowMix = abs(2.0 * flowP0 - 1.0);
        float2 baseXZ = restWorldXZ - wave.oceanSurfFlowXZ * 0.45;
        float2 warpN = float2(
            VRCWater_ValueNoise2DGrad(baseXZ * 0.44 + float2(time * 0.06, -time * 0.04)).x - 0.5,
            VRCWater_ValueNoise2DGrad(baseXZ * 0.44 + float2(-time * 0.05 + 5.7, time * 0.06 + 2.3)).x - 0.5);
        float2 warpedXZ = baseXZ + warpN * 0.88;
        float2 flowXZ0 = warpedXZ - wave.oceanFlowVelXZ * (flowP0 * 2.35);
        float2 flowXZ1 = warpedXZ - wave.oceanFlowVelXZ * (flowP1 * 2.35) + float2(3.71, 5.19);

        float2 foamCoordA0 = float2(dot(flowXZ0, wDir) * 0.34, dot(flowXZ0, wPerp) * 0.64);
        float2 foamCoordA1 = float2(dot(flowXZ1, wDir) * 0.34, dot(flowXZ1, wPerp) * 0.64);
        float fLaceA = lerp(
            VRCWater_SampleFoamLaceTexLOD(foamCoordA0 * (fScale * 0.55), oceanFoamMip),
            VRCWater_SampleFoamLaceTexLOD(foamCoordA1 * (fScale * 0.55), oceanFoamMip),
            flowMix);
        float fLaceB = lerp(
            VRCWater_SampleFoamLaceTexLOD(flowXZ0 * (0.82 * fScale * 0.55), oceanFoamMip),
            VRCWater_SampleFoamLaceTexLOD(flowXZ1 * (0.82 * fScale * 0.55), oceanFoamMip),
            flowMix);

        float2 streakCoord = float2(
            dot(flowXZ0, wDir) * 0.13 - time * 0.11,
            dot(flowXZ0, wPerp) * 0.88);
        float2 streakCoord1 = float2(
            dot(flowXZ1, wDir) * 0.13 - time * 0.11,
            dot(flowXZ1, wPerp) * 0.88);
        float fStreak = lerp(
            VRCWater_SampleFoamLaceTexLOD(streakCoord * (fScale * 0.55), oceanFoamMip),
            VRCWater_SampleFoamLaceTexLOD(streakCoord1 * (fScale * 0.55), oceanFoamMip),
            flowMix);

        float nearBubbleFade = 1.0 - smoothstep(4.0, 26.0, eyeDepth);
        float fMicroBubble = (nearBubbleFade > 0.01)
            ? lerp(
                VRCWater_SampleFoamLaceTexLOD(flowXZ0 * (1.95 * fScale * 1.35), 0.0),
                VRCWater_SampleFoamLaceTexLOD(flowXZ1 * (1.95 * fScale * 1.35), 0.0),
                flowMix)
            : 0.5;

        // Both phases must fade to zero at their own wrap, including the normals.
        float2 drift = wDir * (time * 0.12);
        float2 grainDrift = float2(time * 0.09, -time * 0.11);
        float3 microBillowG = lerp(VRCWater_ValueNoise2DGrad(flowXZ0 * 1.55 - drift),
            VRCWater_ValueNoise2DGrad(flowXZ1 * 1.55 - drift), flowMix);
        float fineGrain = lerp(VRCWater_ValueNoise2DGrad(flowXZ0 * 3.90 + grainDrift).x,
            VRCWater_ValueNoise2DGrad(flowXZ1 * 3.90 + grainDrift).x, flowMix);
        outFoamMicroGrad    = microBillowG.yz;

        float laceWeb   = saturate(fLaceA * 0.42 + fLaceB * 0.34 + fMicroBubble * (0.30 * nearBubbleFade) + fineGrain * 0.18);
        float crispWeb  = smoothstep(0.18, 0.78, laceWeb);
        float cloudBody = saturate(wave.oceanFoamCloud * 0.50 + microBillowG.x * 0.36 + fineGrain * 0.24);
        float rawF      = wave.oceanFoamMask;
        float swashW    = wave.oceanSwashMask;

        float coreGate  = (1.0 - swashW * 0.76) * smoothstep(0.035, 0.18, shoreDepthMetric);
        float frothCore = smoothstep(0.32, 0.72, rawF) * smoothstep(0.22, 0.62, cloudBody * 0.66 + crispWeb * 0.48) * coreGate;
        float frothLace = smoothstep(0.05, 0.46, rawF) * smoothstep(0.18, 0.68, crispWeb * 0.68 + cloudBody * 0.42);
        float spindrift = smoothstep(0.08, 0.46, rawF) * smoothstep(0.28, 0.76, fStreak * 0.76 + microBillowG.x * 0.32)
                        * (1.0 - swashW * 0.65) * 0.74;

        outFrothCore = frothCore;
        outOceanFoam = saturate(max(max(frothCore * 0.98, frothLace * 0.84), spindrift));

        float bubbleCloudPattern = smoothstep(0.14, 0.78, cloudBody * 0.68 + laceWeb * 0.42);
        outOceanBubbles = saturate(wave.oceanBubblesMask * bubbleCloudPattern * max(_OceanBubbleStrength, 0.0) * (1.0 - swashW * 0.55));
    }
}
#endif

#endif // VRCWATER_WAVES_INCLUDED
