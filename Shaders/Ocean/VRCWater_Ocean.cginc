#ifndef VRCWATER_OCEAN_INCLUDED
#define VRCWATER_OCEAN_INCLUDED

#include "../Core/VRCWater_Common.cginc"

// -----------------------------------------------------------------------------
// Wave 1 Upgraded Open Ocean Module (Dual-Cascade Band-Split JONSWAP FFT +
// Wind-Consistent Hex Cell-Bombing Anti-Tiling + Macro Sea-Current Slicks +
// True Cnoidal Pre-Breaker Trough Drawdown, Peeling Sets & Beach Swash Memory)
// Clean-room MIT implementation for Unity BIRP + VRChat PCVR (VR SPI safe).
// -----------------------------------------------------------------------------

// Shared Piecewise-Linear Signed Bathymetry & Inland Beach Elevation Decoder (Clean-Room MIT)
// Encoded by VRCWaterCoastlineBaker:
//   g in [0.00 .. 0.64] -> signedDepthM in [-2.4m (inland +2.4m elev) .. +2.4m (shallow seabed)] (~2.9cm/step, <0.8cm bilinear!)
//   g in [0.64 .. 1.00] -> signedDepthM in [+2.4m .. +24.0m (deep ocean)]; unbound white 1.0 -> +24.0m!
float VRCWater_DecodeSignedCoastDepth(float gEnc)
{
    return (gEnc <= 0.64)
        ? (gEnc * (4.8 / 0.64) - 2.4)
        : (2.4 + (gEnc - 0.64) * (21.6 / 0.36));
}

// Polynomial C2 Smooth Maximum for seamless offshore-to-beach climbing swash (ZERO hinge/crease at distM == 0!)
float VRCWater_SmoothMax(float a, float b, float k)
{
    float h = max(k - abs(a - b), 0.0) / max(k, 1e-5);
    return max(a, b) + h * h * k * 0.25;
}

// Smooth derivative weight of SmoothMax(a, b, k) with respect to b (0 when a>>b, 1 when b>>a, smooth C1 across a==b!)
float VRCWater_SmoothMaxWeightB(float a, float b, float k)
{
    return smoothstep(-k, k, b - a);
}

// Verifies that inland slope probes at +0.90m and +2.20m actually land on gentle dry beach (<0 signedDist),
// rejecting narrow piers, thin breakwaters, pilings, and submerged sandbars where probes overshoot into water!
float VRCWater_VerifyInlandBeachSlope(float distNear, float signedDpNear, float distFar, float signedDpFar)
{
    float elevNear = max(-signedDpNear, 0.0);
    float elevFar  = max(-signedDpFar,  0.0);
    float rawSlope = max(elevNear / 0.90, elevFar / 2.20);
    float waterOvershoot = max(smoothstep(-0.32, 0.04, distNear), smoothstep(-0.60, -0.04, distFar));
    return rawSlope + waterOvershoot * 1.50;
}

// Shared Coastal Swash Cycle & 4-8s Receding Wet-Sand Memory Helper (Wave 1B + RF-W1-06 Corner-Safe Swash!)
// Driven by ONE brisk coupled surf frequency (0.215 Hz ~ 4.65s period) so incoming breaking bores seamlessly
// accelerate into fast, physical climbing swash sheets up sloping beaches and smoothly slide back down!
// Returns float4(swashEdgeDistM, wetMemory01, activeSwashReachM, swashFlowVelocitySign) + outShorePhase for 1:1 bore lock!
float4 VRCWater_EvaluateCoastalSwashWithSlope(
    float2 xz,
    float  signedDistM,
    float  signedDepthM,
    float  inlandSlope,
    float2 shoreN,
    float  windAngleDeg,
    float  swashRunupMeters,
    float  surfIntensity,
    float  time,
    out float outShorePhase)
{
    outShorePhase = 0.0;
    if (surfIntensity <= 1e-4)
    {
        return float4(0.0, 0.0, 0.0, 0.0);
    }

    float windRad = windAngleDeg * 0.01745329252;
    float2 incomingDir = float2(cos(windRad), sin(windRad));
    float dirDot = dot(shoreN, incomingDir);
    float exposure = 0.22 + 0.78 * smoothstep(-0.25, 0.65, dirDot);

    // Fluid-Flux Landward-Probed Beach vs Cliff Gate:
    // Driven by true 2.0m-inland beach slope (ray-invariant across [-6m inland .. +28m offshore]!),
    // so offshore lagoon depth NEVER falsely classifies a gentle sandy beach as a cliff,
    // while vertical seawalls (+2.4m) & rocky spires (+7m) stay strictly 0.0!
    float beachElevM  = max(-signedDepthM, 0.0);
    float gentleBeach = (1.0 - smoothstep(0.28, 0.58, inlandSlope))
                      * (1.0 - smoothstep(1.55, 2.35, beachElevM));

    // Smooth 2D world-space traveling peel noise (C-infinity continuous around 90-deg breakwater corners — ZERO radial spokes or 8-min fmod snap!)
    float2 driftTime = incomingDir * time;
    float nPeel = VRCWater_ValueNoise2DGrad(xz * 0.019 + driftTime * 0.020).x;
    float nMed  = VRCWater_ValueNoise2DGrad(xz * 0.056 + driftTime * 0.036).x;
    float nEdge = VRCWater_ValueNoise2DGrad(xz * 0.20  + driftTime * 0.050).x;

    // Unified oblique arrival phase at the shoreline (distM == 0): shared 1:1 with offshore breaking wave phase!
    float obliquePhase = dot(xz, -incomingDir) * 0.026 + (nPeel - 0.5) * 0.72 + (nMed - 0.5) * 0.22;
    float shorePhase = time * 0.215 + obliquePhase;
    outShorePhase = shorePhase;

    // Aligned exactly to breaking bore arrival (uPeak = 0.145 at distM == 0 -> f = 0.00 launches swash run-up!)
    float f = frac(shorePhase - 0.145);

    // Energetic fluid beach swash kinematics (DXVK/Vulkan pow(0, non-int) safe!)
    float su = smoothstep(0.0, 0.24, f);
    float dd = smoothstep(0.26, 0.92, f);
    float surgeUp   = (su > 1e-5) ? pow(su, 0.72) : 0.0;
    float drainDown = 1.0 - ((dd > 1e-5) ? pow(dd, 1.32) : 0.0);
    float swashInst = surgeUp * drainDown;

    // Instantaneous flow velocity sign (+1.0 shoreward surge -> -0.85 seaward backwash) for real foam advection!
    float surgeVel = smoothstep(0.0, 0.06, f) * (1.0 - smoothstep(0.18, 0.30, f));
    float drainVel = smoothstep(0.28, 0.44, f) * (1.0 - smoothstep(0.84, 0.96, f));
    float flowSign = surgeVel - drainVel * 0.85;

    // Natural 3-wave set amplitude envelope (~19s wave-set cycle) so bigger sets push higher & leave glistening receding wet bands
    float setMod = 0.58 + 0.42 * (0.5 + 0.5 * sin(time * 0.32 + nPeel * 4.8));
    float maxReach = clamp(swashRunupMeters, 0.5, 10.0) * (0.44 + 0.56 * exposure) * gentleBeach * saturate(surfIntensity * 0.85 + 0.15);
    float currentReach = maxReach * (0.14 + 0.86 * swashInst * setMod);

    // Delicate organic scalloped water tongue edge (gentle natural scallops, not jagged spikes)
    float raggedOff = (nEdge - 0.5) * 0.95 + (nMed - 0.5) * 0.78;
    float swashEdgeDistM = -currentReach + raggedOff;

    // 4-8s Receding Wet-Sand Memory:
    // Any sand point between shoreline (0m) and max high-water mark (-maxReach) turns 100% wet instantly when covered,
    // then dries progressively from the upper reach downward over ~6 seconds!
    float inlandDist = -(signedDistM - raggedOff * 0.65);
    float underCurrentWater = 1.0 - smoothstep(-0.30, 0.22, inlandDist - currentReach);

    float ageSincePeak = frac(f - 0.24);
    float upperDryBias = saturate(inlandDist / max(maxReach, 0.35));
    float dryingDecay = exp(-ageSincePeak * lerp(0.50, 2.25, upperDryBias));
    float highWaterZone = (1.0 - smoothstep(maxReach * 0.74, maxReach * 1.08 + 0.30, inlandDist))
                        * smoothstep(-1.6, -0.05, inlandDist);
    float memoryWet = saturate(max(underCurrentWater, highWaterZone * dryingDecay));

    return float4(swashEdgeDistM, memoryWet, maxReach, flowSign);
}

float4 VRCWater_EvaluateCoastalSwashEx(
    float2 xz,
    float  signedDistM,
    float  signedDepthM,
    float2 shoreN,
    float  windAngleDeg,
    float  swashRunupMeters,
    float  surfIntensity,
    float  time,
    out float outShorePhase)
{
    float fallbackInlandSlope = (signedDistM < -0.25)
        ? (max(-signedDepthM, 0.0) / max(-signedDistM, 0.65))
        : 0.12;
    return VRCWater_EvaluateCoastalSwashWithSlope(
        xz, signedDistM, signedDepthM, fallbackInlandSlope, shoreN, windAngleDeg, swashRunupMeters, surfIntensity, time, outShorePhase);
}

float3 VRCWater_EvaluateCoastalSwashMemory(
    float2 xz,
    float  signedDistM,
    float  signedDepthM,
    float2 shoreN,
    float  windAngleDeg,
    float  swashRunupMeters,
    float  surfIntensity,
    float  time)
{
    float unusedPhase;
    return VRCWater_EvaluateCoastalSwashEx(
        xz, signedDistM, signedDepthM, shoreN, windAngleDeg, swashRunupMeters, surfIntensity, time, unusedPhase).xyz;
}

float3 VRCWater_EvaluateCoastalSwashMemoryWithSlope(
    float2 xz,
    float  signedDistM,
    float  signedDepthM,
    float  inlandSlope,
    float2 shoreN,
    float  windAngleDeg,
    float  swashRunupMeters,
    float  surfIntensity,
    float  time)
{
    float unusedPhase;
    return VRCWater_EvaluateCoastalSwashWithSlope(
        xz, signedDistM, signedDepthM, inlandSlope, shoreN, windAngleDeg, swashRunupMeters, surfIntensity, time, unusedPhase).xyz;
}

// Dual-Scale Flow-Advected Noctiluca Scintillans Plankton Starfield Sparkles (Clean-Room MIT)
// Uses jittered O(1) cellular point kernels with asynchronous biological twinkle pulses.
// Point center is bounded in [0.22..0.78] while kernel radius <= 0.19 -> mathematically 0.000 at every cell boundary (zero tile seams!).
float VRCWater_BioPointSparkleLayer(float2 uv, float time, float speedMin, float speedSpan, float radius, float densityGate)
{
    float2 cell = floor(uv);
    float2 f    = frac(uv);
    float4 p4 = frac(float4(cell.xyxy) * float4(0.1031, 0.1030, 0.0973, 0.1099));
    p4 += dot(p4, p4.wzxy + 33.33);
    float4 h = frac((p4.xxyz + p4.yzzw) * p4.zywx);

    float2 pt = 0.22 + 0.56 * h.xy;
    float d = length(f - pt);
    float kernel = smoothstep(radius, radius * 0.12, d);

    float present = step(densityGate, h.z);
    float phase = time * (speedMin + h.w * speedSpan) + (h.x * 19.7 + h.y * 31.3);
    float flash = pow(0.5 + 0.5 * sin(phase), 10.0);
    float shimmer = 0.03 + 0.97 * flash;
    return kernel * present * shimmer;
}

float VRCWater_EvaluatePlanktonSparkles(float2 worldXZ, float time, float camDist)
{
    float fadeHero = 1.0 - smoothstep(14.0, 46.0, camDist);
    float fadeFine = 1.0 - smoothstep(4.5, 20.0, camDist);
    float s = 0.0;
    if (fadeHero > 0.01)
    {
        const float2x2 rotA = float2x2(0.8910, -0.4540, 0.4540, 0.8910);
        float2 uvA = mul(rotA, worldXZ) * 3.8;
        s += VRCWater_BioPointSparkleLayer(uvA, time, 1.8, 3.2, 0.16, 0.78) * fadeHero * 1.00;

        const float2x2 rotB = float2x2(0.6018,  0.7986, -0.7986, 0.6018);
        float2 uvB = mul(rotB, worldXZ) * 7.6 + float2(7.3, -4.1);
        s += VRCWater_BioPointSparkleLayer(uvB, time, 2.5, 4.0, 0.15, 0.82) * fadeHero * 0.82;
    }
    if (fadeFine > 0.01)
    {
        const float2x2 rotC = float2x2(-0.7374, -0.6755, 0.6755, -0.7374);
        float2 uvC = mul(rotC, worldXZ) * 16.5 + float2(-11.4, 6.2);
        s += VRCWater_BioPointSparkleLayer(uvC, time, 3.1, 4.8, 0.14, 0.86) * fadeFine * 0.85;
    }
    return saturate(s);
}

// Shared Wet-Sand Bioluminescent Surf Mirror Helper ("平潭天空之镜" Wet-Sand Reflection of Glowing Breaking Waves)
// Evaluates synchronized nearshore breaking-wave glow directly seaward of a receding wet beach sand pixel,
// modulated by smooth micro-film ripple shimmer & along-shore peeling pockets (0 on dry sand / far inland!).
float VRCWater_EvaluateWetSandBioMirror(
    float2 worldXZ,
    float  signedDistM,
    float2 shoreN,
    float  wetMask,
    float  fresnel,
    float  time)
{
    // Strongest right behind the receding swash edge (-4.5m..0m), fading gracefully higher up the damp beach
    float beachBand = smoothstep(-5.8, -0.6, signedDistM) * (1.0 - smoothstep(0.15, 1.4, signedDistM));
    float filmMirror = smoothstep(0.16, 0.86, wetMask) * beachBand;
    if (filmMirror <= 1e-4)
    {
        return 0.0;
    }
    float2 shoreTan = float2(-shoreN.y, shoreN.x);
    float alongPos = dot(worldXZ, shoreTan);
    // Synchronized with nearshore outer/inner breaker peeling pockets + gentle wave-arrival pulse
    float peel = VRCWater_ValueNoise2DGrad(float2(alongPos * 0.052 + time * 0.080, signedDistM * 0.08 - time * 0.04)).x;
    float shimmer = VRCWater_ValueNoise2DGrad(float2(alongPos * 0.24 - time * 0.12, signedDistM * 0.65 + time * 0.16)).x;
    float surgePulse = 0.62 + 0.38 * sin(time * 1.35 + alongPos * 0.09 + peel * 3.2);
    float mirrorCatch = lerp(0.18, 1.0, smoothstep(0.18, 0.78, peel)) * lerp(0.58, 1.15, shimmer) * surgePulse;
    // Grazing-angle Fresnel mirror law (low camera angle over wet sand reveals vivid blue sky-mirror reflection!)
    float angleBoost = 0.26 + 0.94 * saturate(fresnel * 1.35);
    return saturate(filmMirror * mirrorCatch * angleBoost);
}

#if defined(_USE_OCEAN_MODE)

// Shared conservative storm+swash waterline height band across Pass 1, Pass 2 & UnderwaterOverlay (covers 16-layer Super Storm & climbing swash!)
#define VRCWATER_OCEAN_MAX_WAVE_BAND (_OceanSwellAmplitude * 3.85 + 2.65)

// Cascade B: Wind Chop & Medium Waves (512^2 / 1024^2, L_B ~ 46m) — Primary sampler owner for all 3 FFT cascades!
UNITY_DECLARE_TEX2D(_UdonVRCWater_OceanDispTex);
float4 _UdonVRCWater_OceanDispTex_TexelSize;

UNITY_DECLARE_TEX2D(_UdonVRCWater_OceanNormalFoamTex);
float4 _UdonVRCWater_OceanNormalFoamTex_TexelSize;

float4 _UdonVRCWater_OceanParams; // x = patchSizeB, y = choppiness, z = active(1/0), w = windAngleRad

// Cascade A: Macro Open-Ocean Swells (128^2, L_A ~ 237m) — shares DX11 SamplerStates with Cascade B (keeps total samplers well <= 10!)
UNITY_DECLARE_TEX2D_NOSAMPLER(_UdonVRCWater_OceanMacroDispTex);
float4 _UdonVRCWater_OceanMacroDispTex_TexelSize;

UNITY_DECLARE_TEX2D_NOSAMPLER(_UdonVRCWater_OceanMacroNormTex);
float4 _UdonVRCWater_OceanMacroNormTex_TexelSize;

float4 _UdonVRCWater_OceanMacroParams; // x = patchSizeA, y = choppiness, z = active(1/0), w = crossSwellAngleRad

// Cascade C: Live Short-Wave & Capillary-Gravity Detail (128^2, L_C ~ 9.3m) — shares DX11 SamplerStates with Cascade B!
UNITY_DECLARE_TEX2D_NOSAMPLER(_UdonVRCWater_OceanDetailDispTex);
float4 _UdonVRCWater_OceanDetailDispTex_TexelSize;

UNITY_DECLARE_TEX2D_NOSAMPLER(_UdonVRCWater_OceanDetailNormTex);
float4 _UdonVRCWater_OceanDetailNormTex_TexelSize;

float4 _UdonVRCWater_OceanDetailParams; // x = patchSizeC, y = choppiness, z = active(1/0), w = windAngleRad

UNITY_DECLARE_TEX2D(_OceanCoastSDFTex);
float4 _OceanCoastSDFTex_TexelSize;
float4 _OceanCoastBounds; // xy = minXZ, zw = invSpanXZ

float _OceanPatchSize;
float _OceanMacroPatchSize;
float _OceanDetailPatchSize;
float _OceanDetailPatchRatio;
float _OceanMicroCrispness;
float _OceanFFTBlend;
float _OceanTileBreakStart;
float _OceanTileBreakRange;
float _OceanTileBreakStrength;
float _OceanSlickStrength;
float _OceanCrossSwellStrength;
float _OceanCrossSwellAngle;
float _OceanSwellAmplitude;
float _OceanSwellLength;
float _OceanSwellSteepness;
float _OceanSwellSpeed;
float _OceanPhaseOffset;
float _OceanWaveLayers;
float _OceanCrestSharpness;
float _OceanWindDirection;
float _OceanWhitecapIntensity;
float _OceanBubbleStrength;
half4 _OceanBubbleColor;
float _OceanFoamRoughness;
float _OceanFoamScatter;
float _OceanSurfIntensity;
float _OceanSurfWidth;
float _OceanSurfTroughDepth;
float _OceanSwashRunup;
float _OceanHorizonFadeDist;
float _OceanHorizonSoftness;
float _OceanTopDownDarken;
float _OceanBioluminescence;
float _OceanFollowCameraXZ;
float _OceanCameraSnapStep;

struct VRCWaterOceanCoastSample
{
    float  distToShore;   // Signed meters from shoreline (<0 = inland beach, 0 = shoreline, >0 = offshore ocean)
    float  seabedDepth;   // Seabed depth from bathymetry (m, 0 on dry land)
    float2 shoreNormalXZ; // Unit vector pointing inward toward dry beach
    float  shoalDamp;     // 0..1 deep-wave vertex damping factor near beaches
    float  shoalNormDamp; // 0..1 surface-normal damping (keeps organic FFT ripples alive near shore)
    float3 surfDisp;      // 3D Cnoidal breaking surf displacement (depth-clamped trough + shoreward curling crest!)
    float2 surfSlopeXZ;   // Steep asymmetric surf wave slope for sunlit wave-face specular & shadow contrast
    float  surfFoam;      // Breaking whitewater crest + trailing lacy sheet + beach swash + rock splash [0, 1]
    float  surfBubbles;   // Lingering submerged aerated turquoise bubble plume beneath breaking surf [0, 1]
    float  surfCrestSSS;  // Translucent emerald backlit wave-face mask [0, 1]
    float  foamCloud;     // Organic turbulent cloud modulation [0, 1]
    float2 surfFlowXZ;    // Shoreward surge / seaward backwash advection offset for liquid-sliding foam!
    float2 surfFlowVelXZ; // Continuous velocity vector (bore + swash + littoral drift) for Dual-Phase FlowMap!
    float  surfSwashMask; // 0..1 thin translucent beach swash zone (suppresses thick opaque toothpaste blobs!)
    float  surfBioMask;       // 0..1 Pingtan nearshore plunging-crest & swash-rim shear ignition core (0 in deep open sea!)
    float  surfBioLace;       // 0..1 Pingtan nearshore churning trailing cellular foam web & detached swash lace (0 in deep sea!)
    float  surfBioVolume;     // 0..1 Pingtan nearshore 3D translucent neon-glass curling wave-face sapphire volume (0 in deep sea!)
    float  surfBioTroughRefl; // 0..1 Mirror bounce of looming glowing wave crest across dark glossy forward trough (0 in deep sea!)
    float  valid;             // 1 if inside baked coast SDF bounds, 0 in open ocean
};

struct VRCWaterOceanEval
{
    float3 displacement;      // World-space 3D vertex offset (Gerstner + 3-Cascade FFT + Surf)
    float2 slopeXZ;           // Combined ocean surface slope (dh/dx, dh/dz)
    float2 macroSlopeXZ;      // Low-frequency macro wave slope for HPWater steep-crest specular self-occlusion
    float  whitecapFoam;      // Persistent Jacobian whitecaps + coastline surf foam [0, 1]
    float  submergedBubbles;  // Lingering underwater aerated turquoise bubble cloud beneath water skin [0, 1]
    float  foamCloud;         // Turbulent cloud noise for ragged coastal whitewater edges [0, 1]
    float  crestSSS;          // Thin wave crest height mask for backlit emerald SSS [0, 1]
    float  distantRough;      // Distance, horizon-softness & wind-slick satin roughness toward ocean horizon
    float  horizonFactor;     // 0..1 smooth Oceanology horizon correction blend
    float  shoalDamp;         // Coastline damping factor
    float2 surfFlowXZ;        // Shoreward/seaward shoreline advection offset for sliding liquid foam!
    float2 flowVelXZ;         // Continuous coastal + open-ocean orbital velocity vector for Dual-Phase FlowMap!
    float  surfSwashMask;     // 0..1 thin translucent beach swash veil indicator
    float  surfBioMask;       // 0..1 Strictly nearshore plunging-crest Blue Tears shear core (ZERO deep-ocean glow!)
    float  surfBioLace;       // 0..1 Strictly nearshore churning lacy trailing foam web (ZERO deep-ocean glow!)
    float  surfBioVolume;     // 0..1 Strictly nearshore 3D translucent curling wave-face sapphire glow (ZERO deep-ocean glow!)
    float  surfBioTroughRefl; // 0..1 Strictly nearshore dark-trough mirror reflection of looming glowing breaker (ZERO deep-ocean!)
    float  coastValid;        // 0..1 Whether valid baked CoastSDF covers this pixel
};

// Deterministic 4-channel hash per hexagonal/triangular cell vertex
float4 VRCWater_OceanCellHash4(float2 p)
{
    float4 p4 = frac(float4(p.xyxy) * float4(0.1031, 0.1030, 0.0973, 0.1099));
    p4 += dot(p4, p4.wzxy + 33.33);
    return frac((p4.xxyz + p4.yzzw) * p4.zywx);
}

// Wind-Consistent Variance-Preserving 3-Tap Simplex/Hex Cell-Bombing Sampler with Hardware 8x Anisotropic SampleGrad!
// Eliminates ALL periodic FFT tile repetition out to 6+ km AND aligns hex-bombed crest height (packed in B) 1:1 with normals!
void VRCWater_SampleOceanNormHexBombed(
    bool   isMacroCascade,
    float2 restWorldXZ,
    float  patchSize,
    float  cellScale,
    float  mipLevel,
    float2 dBaseUVdx,
    float2 dBaseUVdy,
    out float2 outSlopeXZ,
    out float  outFoam,
    out float  outCrestH)
{
    float2 p = restWorldXZ / max(cellScale, 8.0);
    float2 s = p + (p.x + p.y) * 0.366025404; // (sqrt(3) - 1) / 2
    float2 i0 = floor(s);
    float2 f = s - i0;
    float2 i1 = i0 + ((f.x > f.y) ? float2(1.0, 0.0) : float2(0.0, 1.0));
    float2 i2 = i0 + float2(1.0, 1.0);

    float w1 = abs(f.x - f.y);
    float w2 = min(f.x, f.y);
    float w0 = max(1.0 - w1 - w2, 0.0);
    float3 w = float3(w0, w1, w2);
    w = w * w * w;
    float wSum = max(w.x + w.y + w.z, 1e-5);
    w /= wSum;
    // Exact variance-preserving compensation so wave contrast NEVER blurs out across cell transitions!
    float varNorm = rsqrt(max(dot(w, w), 0.34));

    float2 baseUV = restWorldXZ / max(patchSize, 4.0);
    float2 ids[3] = { i0, i1, i2 };
    float  wts[3] = { w.x, w.y, w.z };
    float2 seedBias = isMacroCascade ? float2(17.3, 41.9) : float2(73.1, 19.7);

    float2 accSlope = float2(0.0, 0.0);
    float  accFoam = 0.0;
    float  accCrestH = 0.0;

    [unroll]
    for (int k = 0; k < 3; k++)
    {
        float4 h = VRCWater_OceanCellHash4(ids[k] + seedBias);
        // Mild wind-consistent angle jitter (+-12.6 deg, NEVER 137.5 deg cross-hatch!) + mild scale jitter (0.86..1.16)
        float ang = (h.z - 0.5) * 0.44;
        float sc = lerp(0.86, 1.16, h.w);
        float sa, ca;
        sincos(ang, sa, ca);
        float2 uvR = float2(baseUV.x * ca - baseUV.y * sa, baseUV.x * sa + baseUV.y * ca) * sc + h.xy;
        float2 dxR = float2(dBaseUVdx.x * ca - dBaseUVdx.y * sa, dBaseUVdx.x * sa + dBaseUVdx.y * ca) * sc;
        float2 dyR = float2(dBaseUVdy.x * ca - dBaseUVdy.y * sa, dBaseUVdy.x * sa + dBaseUVdy.y * ca) * sc;

        #if defined(SHADER_API_D3D11) || defined(SHADER_API_VULKAN) || defined(SHADER_API_GLCORE) || defined(SHADER_API_METAL)
            float4 nf = isMacroCascade
                ? _UdonVRCWater_OceanMacroNormTex.SampleGrad(sampler_UdonVRCWater_OceanNormalFoamTex, uvR, dxR, dyR)
                : _UdonVRCWater_OceanNormalFoamTex.SampleGrad(sampler_UdonVRCWater_OceanNormalFoamTex, uvR, dxR, dyR);
        #else
            float4 nf = isMacroCascade
                ? UNITY_SAMPLE_TEX2D_SAMPLER_LOD(_UdonVRCWater_OceanMacroNormTex, _UdonVRCWater_OceanNormalFoamTex, uvR, mipLevel)
                : UNITY_SAMPLE_TEX2D_LOD(_UdonVRCWater_OceanNormalFoamTex, uvR, mipLevel);
        #endif
        // Validity sentinel: real Pass 5 always writes B >= 0.12; cleared/reimported DX11 RTs have (0,0,0,1) [B==0, A==1]!
        float validPix = step(0.05, nf.b);
        float ny = sqrt(saturate(1.0 - dot(nf.xy, nf.xy)));
        float2 sl = (-nf.xy / max(ny, 0.22)) * validPix;
        // Inverse-rotate sampled slope back into exact world space
        float2 slW = float2(sl.x * ca + sl.y * sa, -sl.x * sa + sl.y * ca);
        accSlope  += slW * wts[k];
        accFoam   += (nf.a * validPix) * wts[k];
        accCrestH += (((nf.b - 0.50) * 2.2222222) * validPix) * wts[k];
    }

    outSlopeXZ = accSlope * varNorm;
    outFoam    = saturate(accFoam);
    outCrestH  = accCrestH * varNorm;
}

// 1. Synchronized 16-Layer Customizable Sharp Trochoidal + 2nd-Order Stokes Ocean Wave Bank
// Matches VRCWaterZone.cs (waterMode == 3) bit-for-bit across any creator-selected layer count (2..16)!
// - Layers  0..3:  Primary wind-aligned energy-carrying swells (preserve exact base tokens)
// - Layers  4..7:  Macro storm rollers + oblique cross-sea trains
// - Layers  8..11: Mid-frequency intersecting pyramidal chop ridges (razor-sharp triangular storm peaks!)
// - Layers 12..15: High-frequency crisp chop wavelets + extra long groundswell (sculpted storm walls!)
// - Exact 2nd-order Stokes crest sharpening (_OceanCrestSharpness): lifts & pinches knife-edge crests (+68% curvature)
//   while widening deep concave troughs (zero mean sea-level drift, guaranteed mathematically loop-free!).
void VRCWater_EvaluateOceanGerstner(
    float2 xz,
    float time,
    float shoalDamp,
    out float3 outDisp,
    out float2 outSlopeXZ,
    out float  outCrest01)
{
    outDisp = float3(0.0, 0.0, 0.0);
    outSlopeXZ = float2(0.0, 0.0);
    outCrest01 = 0.0;

    float baseAmp = max(_OceanSwellAmplitude, 0.0) * shoalDamp;
    if (baseAmp <= 1e-4)
    {
        return;
    }

    static const float lenMult[16] = {
        1.00, 0.80, 0.66, 0.52,
        1.72, 1.34, 0.37, 0.26,
        0.42, 0.31, 0.22, 0.16,
        1.85, 0.25, 0.14, 0.105
    };
    static const float ampMult[16] = {
        0.42 * 1.45, 0.28 * 1.45, 0.18 * 1.45, 0.12 * 1.45,
        0.36, 0.26, 0.14, 0.10,
        0.18, 0.135, 0.095, 0.068,
        0.22, 0.082, 0.055, 0.040
    };
    static const float dirOff[16] = {
        0.00,  0.28, -0.41,  0.68,
       -0.17, -0.82,  0.19, -0.58,
        0.94, -1.12,  0.47, -0.76,
        0.39,  1.28, -0.34,  0.86
    };
    // Steepness share weights (sum across 16 layers = 1.00): focuses crisp trochoidal pinch onto primary & intersecting chop ridges
    static const float steepShare[16] = {
        0.135, 0.110, 0.090, 0.075,
        0.070, 0.065, 0.065, 0.055,
        0.060, 0.052, 0.045, 0.038,
        0.035, 0.040, 0.035, 0.030
    };

    int activeLayers = (_OceanWaveLayers >= 1.5) ? clamp((int)round(_OceanWaveLayers), 2, 16) : 12;
    float sharp = (_OceanWaveLayers >= 1.5) ? saturate(_OceanCrestSharpness) : 0.58;

    float baseLen = max(_OceanSwellLength, 4.0);
    float baseSteep = clamp(_OceanSwellSteepness, 0.0, 0.82);
    float windRad = _OceanWindDirection * 0.01745329252;
    float t = time * _OceanSwellSpeed + _OceanPhaseOffset;

    float shareSum = 0.0;
    [unroll]
    for (int j = 0; j < 16; j++)
    {
        if (j < activeLayers) shareSum += steepShare[j];
    }
    float invShareSum = 1.0 / max(shareSum, 0.10);
    // Total horizontal Jacobian sum(k*Q*A) <= steepBudget <= 0.72 * 1.22 = 0.8784 < 1.0 (strictly loop-free at every layer count!)
    float steepBudget = min(baseSteep, 0.72) * (1.0 + 0.22 * sharp);
    float stokesAlpha = 0.42 * sharp;
    float chopBoost = lerp(0.45, 1.48, sharp);

    float3 disp = float3(0.0, 0.0, 0.0);
    float2 slope = float2(0.0, 0.0);
    float totalAmp = 0.0;

    [loop]
    for (int w = 0; w < activeLayers; w++)
    {
        float layerScale = (w >= 8) ? chopBoost : 1.0;
        float A = baseAmp * ampMult[w] * layerScale;
        float L = baseLen * lenMult[w];
        float k = 6.28318530718 / L;
        float omega = sqrt(9.81 * k);
        float ang = windRad + dirOff[w];
        float2 dir = float2(cos(ang), sin(ang));

        float waveSteep = steepBudget * (steepShare[w] * invShareSum);
        float Q = min(waveSteep / max(k * A, 1e-4), 2.10);
        float phase = dot(dir, xz) * k - omega * t;
        float s, c;
        sincos(phase, s, c);

        // Exact 2nd-order Stokes vertical crest sharpening + trochoidal horizontal pinch:
        // y(p) = A * (sin(p) + 0.5*alpha*(1 - 2*cos^2(p))), exact dy/dp = A * cos(p) * (1 + 2*alpha*sin(p))
        // alpha <= 0.42 -> 1 + 2*alpha*s >= 0.16 > 0 everywhere (100% monotonic, zero trough humps, +84% sharper ridge curvature!)
        float stokesY = A * (s + (0.5 * stokesAlpha) * (1.0 - 2.0 * c * c));
        disp.x += dir.x * (Q * A * c);
        disp.y += stokesY;
        disp.z += dir.y * (Q * A * c);

        float denom = max(1.0 - Q * k * A * s * 0.88, 0.20);
        float kAc = (k * A * c * (1.0 + 2.0 * stokesAlpha * s)) / denom;
        slope += dir * kAc;
        totalAmp += A;
    }

    outDisp = disp;
    outSlopeXZ = slope;
    float normH = disp.y / max(totalAmp * 0.58, 0.08);
    float slopeMag = length(slope);
    // Razor-sharp crest signal: deep dark troughs stay near 0.0 while steep pinched peaks glow brightly [0.6..1.0]!
    outCrest01 = saturate(smoothstep(-0.18, 0.82, normH) * (0.72 + 0.28 * saturate(slopeMag * 1.15)));
}

// 2. Fluid-Flux Inspired 3-Zone Progressive Shoaling, ForwardUpward Breaking Surf & Glassy Thin Parabolic Swash
// Zone 1 (28m -> 8m): Deep-ocean chaotic wind-chop & swells smoothly decay while shore-parallel shoaling rollers rise.
// Zone 2 (10m -> 2.5m): Asymmetric ForwardUpward breaker steepens, curls emerald-jade & collapses vertically into a thin bore.
// Zone 3 (+4m -> -5m inland): Crystal-clear glassy parabolic water film (0.035 residual chop!) glides up sand & drains back!
VRCWaterOceanCoastSample VRCWater_EvaluateOceanCoastline(float2 xz, float time, float camDist, bool isFragment, bool evalFoam)
{
    VRCWaterOceanCoastSample c = (VRCWaterOceanCoastSample)0;
    c.distToShore = 64.0;
    c.seabedDepth = 24.0;
    c.shoreNormalXZ = float2(0.0, 1.0);
    c.shoalDamp = 1.0;
    c.shoalNormDamp = 1.0;
    c.surfDisp = float3(0.0, 0.0, 0.0);
    c.surfSlopeXZ = float2(0.0, 0.0);
    c.surfFoam = 0.0;
    c.surfCrestSSS = 0.0;
    c.foamCloud = 0.5;
    c.surfFlowXZ = float2(0.0, 0.0);
    c.surfSwashMask = 0.0;
    c.surfBioMask = 0.0;
    c.valid = 0.0;

    if (_OceanCoastBounds.z > 1e-6 && _OceanCoastBounds.w > 1e-6 && _OceanCoastSDFTex_TexelSize.z > 16.0)
    {
        float2 uv = (xz - _OceanCoastBounds.xy) * _OceanCoastBounds.zw;
        if (uv.x > 0.005 && uv.x < 0.995 && uv.y > 0.005 && uv.y < 0.995)
        {
            float2 edge = min(uv, 1.0 - uv);
            float boundsMask = smoothstep(0.008, 0.085, min(edge.x, edge.y));
            float4 sdf = UNITY_SAMPLE_TEX2D_LOD(_OceanCoastSDFTex, uv, 0.0);

            // Signed distance encoding: sdf.r in [0..1] -> [-8m inland .. +64m offshore]; unbound white (1.0) -> +64m!
            // Edge-corrected signed depth: sdf.g decodes [-2.4m inland beach elev .. +24.0m deep seabed]; white 1.0 -> +24.0m!
            float distM = sdf.r * 72.0 - 8.0;
            float signedDepthM = VRCWater_DecodeSignedCoastDepth(sdf.g);
            float depthM = max(signedDepthM, 0.0);
            float beachElevM = max(-signedDepthM, 0.0);
            float2 shoreN = sdf.ba * 2.0 - 1.0;
            float nLen = length(shoreN);
            shoreN = (nLen > 1e-3) ? (shoreN / nLen) : float2(-0.7071, -0.7071);

            c.distToShore = distM;
            c.seabedDepth = depthM;
            c.shoreNormalXZ = shoreN;
            c.valid = boundsMask;

            float surfW = max(_OceanSurfWidth, 14.0);
            // Continuous Deep-to-Shallow Coastal Energy Handoff (Zero Dead-Flat Pond Gap!):
            // - shoalVert matches VRCWaterCoastlineBaker's 64x64 CPU shoal LUT 1:1 (zero scene re-bake needed!)
            // - shoalNorm keeps crisp ocean wind-ripples alive (0.34..1.0) across the outer & mid surf shelf between breakers,
            //   only relaxing to a silky 0.045 glassy mirror film on the final thin sand-climbing swash sheet (< 3.0m)!
            float shoalVert = smoothstep(2.8, max(surfW * 1.10, 24.0), distM) * smoothstep(0.40, 5.8, depthM);
            float surfShelfRipple = lerp(0.34, 1.0, smoothstep(3.5, max(surfW * 0.90, 20.0), distM) * smoothstep(0.65, 4.4, depthM));
            float swashGlassGate = smoothstep(-0.2, 3.2, distM) * smoothstep(0.08, 0.65, depthM);
            float shoalNorm = lerp(0.045, surfShelfRipple, swashGlassGate);
            c.shoalDamp = lerp(1.0, shoalVert, boundsMask);
            c.shoalNormDamp = lerp(1.0, shoalNorm, boundsMask);

            if (_OceanSurfIntensity > 1e-4 && distM < surfW * 1.80 && distM > -10.5)
            {
                // 2-Point Land-Verified Inland Beach vs Seawall/Breakwater Probe:
                // Only needed near shoreline (<16m frag / <11m vert); skips 6 SDF fetches offshore where inlandSlope is mathematically unused!
                float inlandSlope = 0.12;
                UNITY_BRANCH
                if (distM < (isFragment ? 16.0 : 11.0))
                {
                    float2 dUVx = float2(_OceanCoastSDFTex_TexelSize.x * 1.5, 0.0);
                    float2 dUVy = float2(0.0, _OceanCoastSDFTex_TexelSize.y * 1.5);
                    float sdRx = UNITY_SAMPLE_TEX2D_LOD(_OceanCoastSDFTex, saturate(uv + dUVx), 0.0).r
                               - UNITY_SAMPLE_TEX2D_LOD(_OceanCoastSDFTex, saturate(uv - dUVx), 0.0).r;
                    float sdRy = UNITY_SAMPLE_TEX2D_LOD(_OceanCoastSDFTex, saturate(uv + dUVy), 0.0).r
                               - UNITY_SAMPLE_TEX2D_LOD(_OceanCoastSDFTex, saturate(uv - dUVy), 0.0).r;
                    float2 localGrad = float2(sdRx, sdRy);
                    float lgLen = length(localGrad);
                    float2 localShoreN = (lgLen > 1e-4) ? (-localGrad / lgLen) : shoreN;
                    float nearWallBlend = (1.0 - smoothstep(1.0, 8.5, abs(distM))) * 0.65;
                    float2 rawProbeDir = lerp(shoreN, localShoreN, nearWallBlend);
                    float probeLen = length(rawProbeDir);
                    float2 probeDir = (probeLen > 1e-4) ? (rawProbeDir / probeLen) : shoreN;

                    float2 probeNearXZ = xz + probeDir * clamp(distM + 0.90, -6.0, 32.0);
                    float2 probeFarXZ  = xz + probeDir * clamp(distM + 2.20, -6.0, 32.0);
                    float2 uvNear = clamp((probeNearXZ - _OceanCoastBounds.xy) * _OceanCoastBounds.zw, 0.005, 0.995);
                    float2 uvFar  = clamp((probeFarXZ  - _OceanCoastBounds.xy) * _OceanCoastBounds.zw, 0.005, 0.995);
                    float4 sdfNear = UNITY_SAMPLE_TEX2D_LOD(_OceanCoastSDFTex, uvNear, 0.0);
                    float4 sdfFar  = UNITY_SAMPLE_TEX2D_LOD(_OceanCoastSDFTex, uvFar,  0.0);
                    inlandSlope = VRCWater_VerifyInlandBeachSlope(
                        sdfNear.r * 72.0 - 8.0, VRCWater_DecodeSignedCoastDepth(sdfNear.g),
                        sdfFar.r  * 72.0 - 8.0, VRCWater_DecodeSignedCoastDepth(sdfFar.g));
                }

                float windRad = _OceanWindDirection * 0.01745329252;
                float2 incomingDir = float2(cos(windRad), sin(windRad));
                float dirDot = dot(shoreN, incomingDir);
                float exposure = 0.18 + 0.82 * smoothstep(-0.28, 0.62, dirDot);

                float shorePhase = 0.0;
                float4 swashState = VRCWater_EvaluateCoastalSwashWithSlope(
                    xz, distM, signedDepthM, inlandSlope, shoreN, _OceanWindDirection, _OceanSwashRunup, _OceanSurfIntensity, time, shorePhase);
                float swashEdgeM    = swashState.x;
                float swashFlowSign = swashState.w;

                // Multi-scale flowing coastal turbulence advected along spatially uniform incomingDir (ZERO corner radial shearing or fmod snap!)
                float2 tDrift = incomingDir * time;
                float nMacro = VRCWater_ValueNoise2DGrad(xz * 0.024 + tDrift * 0.042).x;
                float nMed   = VRCWater_ValueNoise2DGrad(xz * 0.068 + tDrift * 0.070).x;
                float nFine  = VRCWater_ValueNoise2DGrad(xz * 0.185 + float2(3.1, -2.4) + tDrift * 0.105).x;
                float nCloud = saturate(
                    VRCWater_ValueNoise2DGrad(xz * 0.22 + tDrift * 0.115 + float2((nMed - 0.5) * 1.1, (nMacro - 0.5) * 1.0)).x * 0.62
                  + nFine * 0.38);
                c.foamCloud = nCloud;

                float nGrp = VRCWater_ValueNoise2DGrad(xz * 0.022 + float2(7.3, -4.1) + tDrift * 0.048).x;
                float waveSetCycle = 0.5 + 0.5 * sin(sqrt(max(distM + 4.0, 0.0) * 8.5) * 0.24 + time * 0.32 + nMacro * 3.0);
                float waveGroup = (0.28 + 0.72 * smoothstep(0.20, 0.80, nGrp * 0.65 + nMed * 0.35)) * lerp(0.62, 1.15, waveSetCycle);

                // Seamless Multi-Zone Coastal Surf Envelopes (overlapping handoff from open ocean -> outer shoaling -> 2-3 sculpted breakers -> beach swash!)
                float outerShoalEnv      = (1.0 - smoothstep(5.5, 12.5, depthM)) * (1.0 - smoothstep(surfW * 0.85, surfW * 1.68, distM));
                float breakerZone        = (1.0 - smoothstep(2.2, 5.4, depthM)) * (1.0 - smoothstep(surfW * 0.55, surfW * 1.18, distM));
                float innerReformingZone = (1.0 - smoothstep(1.1, 2.8, depthM)) * (1.0 - smoothstep(surfW * 0.28, surfW * 0.66, distM))
                                         * smoothstep(0.6, 3.2, distM);

                // Nonlinear shallow-water shoaling coordinate (2-3 concurrent shore-refracted rollers marching shoreward, locked 1:1 at distM=0!)
                // sqrt(10.5 * 16.5) = 13.162447 -> phase(distM=0) == shorePhase identically!
                float2 shoreTan = float2(-shoreN.y, shoreN.x);
                float alongPos = dot(xz, shoreTan);
                float shoalDist = distM + (nMed - 0.5) * 2.1 + (nMacro - 0.5) * 1.4;
                float shoalCoord = sqrt(max(shoalDist + 10.5, 0.25) * 16.5);
                float phase = ((shoalCoord - 13.162447) / 6.8) + shorePhase;
                float u = frac(phase);

                // Staggered secondary reforming wave train with organic along-shore peel modulation (creates 2-3 successive curling breakers!)
                float nPeelWave = VRCWater_ValueNoise2DGrad(float2(alongPos * 0.045 + time * 0.055, distM * 0.055 - time * 0.032)).x;
                float phase2 = phase * 1.38 + 0.48 + (nPeelWave - 0.5) * 0.52;
                float u2 = frac(phase2);

                const float uPeak = 0.145;
                float sBore = u / uPeak;
                float expBore = 1.32 * exp(2.0 - 2.0 * sBore);
                float oneMinusU = 1.0 - u;
                float tailFade = oneMinusU * oneMinusU;
                float crestProfile = (sBore * sBore) * expBore * tailFade;
                float crestDeriv = 2.0 * sBore * expBore * oneMinusU * (((1.0 - sBore) * oneMinusU / uPeak) - sBore);

                float sBore2 = u2 / uPeak;
                float expBore2 = 1.24 * exp(2.0 - 2.0 * sBore2);
                float oneMinusU2 = 1.0 - u2;
                float crestProfile2 = (sBore2 * sBore2) * expBore2 * (oneMinusU2 * oneMinusU2);
                float crestDeriv2 = 2.0 * sBore2 * expBore2 * oneMinusU2 * (((1.0 - sBore2) * oneMinusU2 / uPeak) - sBore2);

                float troughArg = (u - 0.88) * 6.2831853;
                float troughCos = cos(troughArg);
                float troughGate = saturate(troughCos * 1.45 - 0.45);
                float troughDepthGate = smoothstep(0.85, 2.35, depthM) * smoothstep(2.4, 6.8, distM);
                float rawTroughCoeff = troughGate * troughGate * clamp(_OceanSurfTroughDepth, 0.0, 0.85) * troughDepthGate;
                float rawTroughDeriv = 2.0 * troughGate * sin(troughArg) * 6.2831853 * 1.45 * clamp(_OceanSurfTroughDepth, 0.0, 0.85) * troughDepthGate;

                float curlLean  = smoothstep(0.04, 0.14, u)  * (1.0 - smoothstep(0.14, 0.34, u))  * breakerZone * smoothstep(0.2, 3.2, distM);
                float curlLean2 = smoothstep(0.05, 0.14, u2) * (1.0 - smoothstep(0.14, 0.32, u2)) * innerReformingZone;
                float dCoordDDist = 8.25 / max(shoalCoord, 2.5);

                // Progressive Bore Collapse: tall sculpted 3D breakers peak across [4m..22m],
                // then smoothly shed height across [5.8m -> -0.4m] into a fast horizontal climbing swash sheet!
                float distInsideSwash = distM - swashEdgeM;
                float boreCollapse = lerp(0.16, 1.0, smoothstep(-0.4, 5.8, distM));
                float surfZoneEnv  = outerShoalEnv * smoothstep(-0.6, 2.4, distInsideSwash) * boreCollapse * exposure * waveGroup * boundsMask;
                float ampSurf      = 0.72 * _OceanSurfIntensity * surfZoneEnv;
                float ampSurf2     = 0.34 * _OceanSurfIntensity * innerReformingZone * boreCollapse * exposure * waveGroup * boundsMask;

                float maxSafeTrough = max(depthM - 0.16, 0.0) * 0.36;
                float safeTroughMeters = min(rawTroughCoeff * ampSurf, maxSafeTrough);
                float safeTroughScale = (rawTroughCoeff * ampSurf > 1e-5) ? (safeTroughMeters / (rawTroughCoeff * ampSurf)) : 0.0;

                // Anti-Sawtooth Fold-Free Vertex Geometry vs Razor-Sharp Per-Pixel Fragment Shading:
                // - Fragment keeps crisp asymmetric cnoidal slopes (waveSlopeXZ) & glowing emerald wave face (surfCrestSSS) at pixel resolution!
                // - Vertex uses a C-infinity smooth, peak-aligned skewed roller (exact peak at u == 0.145, >= 3.5m rise width)
                //   with soft-saturated storm height & strictly fold-free horizontal lean (d(lean)/d(dist) <= 0.18 << 1.0),
                //   eliminating 100% of diagonal mesh triangle sawteeth & self-intersection even in Super Storm!
                float vertSurfInt   = 1.05 * tanh(_OceanSurfIntensity * 0.78);
                float midVertGuard  = 1.0 - smoothstep(10.0, 38.0, camDist) * 0.62;
                float ampSurfVert   = 0.56 * vertSurfInt * surfZoneEnv;
                float ampSurfVert2  = 0.22 * vertSurfInt * innerReformingZone * boreCollapse * exposure * waveGroup * boundsMask * midVertGuard;
                float thetaV1       = (u  - 0.145) * 6.2831853;
                float thetaV2       = (u2 - 0.145) * 6.2831853;
                float vcBase1       = saturate(0.5 + 0.5 * cos(thetaV1 - 0.28 * sin(thetaV1)));
                float vcBase2       = saturate(0.5 + 0.5 * cos(thetaV2 - 0.22 * sin(thetaV2)));
                float vertCrest1    = (vcBase1 > 1e-5) ? pow(vcBase1, 1.55) : 0.0;
                float vertCrest2    = (vcBase2 > 1e-5) ? pow(vcBase2, 1.45) : 0.0;
                float safeVertTrough = min(rawTroughCoeff * ampSurfVert * 0.85, maxSafeTrough);

                float waveY = isFragment
                    ? (crestProfile * ampSurf - safeTroughMeters + crestProfile2 * ampSurf2)
                    : (vertCrest1 * ampSurfVert - safeVertTrough + vertCrest2 * ampSurfVert2);
                float cnoidalDeriv = (crestDeriv + rawTroughDeriv * safeTroughScale) * ampSurf
                                   + crestDeriv2 * (1.38 * ampSurf2);
                float2 waveSlopeXZ = -shoreN * clamp(cnoidalDeriv * (dCoordDDist / 6.8) * 1.32, -1.05, 1.05);

                // Zone 3: Fluid-Flux Glassy Parabolic Thin Swash Sheet on Edge-Corrected Sand Floor
                float maxNaturalSandY = 0.24 + max(0.0, -distM) * 0.42;
                float sandY = min(-signedDepthM, maxNaturalSandY);
                float cliffWallReject = 1.0 - smoothstep(maxNaturalSandY, maxNaturalSandY + 0.35, -signedDepthM);
                float gentleSwashMask = (1.0 - smoothstep(0.28, 0.58, inlandSlope))
                                      * (1.0 - smoothstep(1.55, 2.35, beachElevM))
                                      * cliffWallReject
                                      * boundsMask;
                float surgeThicknessMod = lerp(0.45, 1.0, saturate(swashFlowSign * 0.75 + 0.35));

                // Parabolic glassy water wedge (DXVK/Vulkan pow(0, non-int) safe!)
                float tongueT = saturate(distInsideSwash / 3.8);
                float swashSheetH = (0.032 + (0.048 + 0.055 * surgeThicknessMod) * ((tongueT > 1e-5) ? pow(tongueT, 0.65) : 0.0))
                                  * saturate(_OceanSurfIntensity * 0.65 + 0.35);
                float drySandTuck = -0.22 * (1.0 - smoothstep(-0.52, 0.05, distInsideSwash));
                float swashPlaneY = sandY + swashSheetH + drySandTuck;

                float inActiveTongue = smoothstep(-0.28, 0.42, distInsideSwash);
                float filletedY      = VRCWater_SmoothMax(waveY, swashPlaneY, 0.22);
                float beachClimbY    = lerp(swashPlaneY, filletedY, inActiveTongue);
                float swashZoneBlend = gentleSwashMask * (1.0 - smoothstep(3.5, 10.5, distM));
                float totalSurfY     = lerp(waveY, beachClimbY, swashZoneBlend);

                float swashWeight = VRCWater_SmoothMaxWeightB(waveY, swashPlaneY, 0.22) * inActiveTongue * swashZoneBlend;
                float noseLipSlope = smoothstep(-0.04, 0.30, distInsideSwash) * (1.0 - smoothstep(0.30, 0.95, distInsideSwash))
                                   * (0.05 + 0.08 * surgeThicknessMod);
                float2 swashSlopeXZ = shoreN * (min(inlandSlope, 0.26) - noseLipSlope);

                // Distant Camera Vertex LOD Stabilization + Strictly Fold-Free Horizontal Lean:
                // Caps forward vertex lean <= 0.30m (Jacobian <= 0.18 << 1.0) so diagonal mesh triangles NEVER fold or spike!
                float coastVertLOD = isFragment ? 1.0 : (1.0 - smoothstep(38.0, 110.0, camDist));
                float safeLean1 = min(vertCrest1 * ampSurfVert * 0.50, 0.28) * breakerZone * smoothstep(0.6, 3.6, distM);
                float safeLean2 = min(vertCrest2 * ampSurfVert2 * 0.42, 0.14) * innerReformingZone;
                float2 leanXZ = shoreN * ((safeLean1 + safeLean2) * midVertGuard * coastVertLOD);
                c.surfDisp = float3(leanXZ.x, totalSurfY * coastVertLOD, leanXZ.y);
                c.surfSlopeXZ = lerp(waveSlopeXZ, swashSlopeXZ, swashWeight);
                c.surfCrestSSS = saturate((crestProfile * 1.42 + curlLean * 0.85) * surfZoneEnv * (0.50 + 0.50 * breakerZone)
                                        + (crestProfile2 * 0.85 + curlLean2 * 0.55) * innerReformingZone * exposure * boundsMask);

                float boreRush = max(
                    smoothstep(0.05, 0.18, u) * (1.0 - smoothstep(0.24, 0.58, u)) * breakerZone,
                    smoothstep(0.05, 0.18, u2) * (1.0 - smoothstep(0.24, 0.56, u2)) * innerReformingZone * 0.85);
                float swashZoneW = (1.0 - smoothstep(-0.5, 5.2, distM)) * gentleSwashMask;
                float activeShoreSpeed = lerp(boreRush * 1.05, swashFlowSign * 1.00, swashZoneW);
                c.surfFlowXZ = shoreN * (activeShoreSpeed * 0.82) * boundsMask;
                c.surfSwashMask = saturate(swashZoneW * (1.0 - smoothstep(0.35, 1.15, depthM)));

                if (isFragment && evalFoam)
                {
                    // Distance-adaptive anti-aliasing width prevents sub-pixel shoreline foam shimmer from high aerial views!
                    float distAA = clamp((camDist - 25.0) * 0.012, 0.0, 2.0);
                    float aaPhase = clamp((camDist - 25.0) * 0.00035, 0.0, 0.045);
                    float cloudBreak = lerp(smoothstep(0.20, 0.72, nCloud), 0.58, saturate(distAA * 0.42));

                    // Organic turbulent curl noise breaks ruler-straight foam tubes into jagged billowing crests & marbled surf webs!
                    float nBillow = VRCWater_ValueNoise2DGrad(xz * 0.28 - tDrift * 0.15 + float2((nMed - 0.5) * 1.35, (nFine - 0.5) * 1.35)).x;
                    float nEddy   = VRCWater_ValueNoise2DGrad(xz * 0.58 + tDrift * 0.20 + float2((nBillow - 0.5) * 1.50, (nCloud - 0.5) * 1.50)).x;
                    float uBreak1 = frac(phase  + (nBillow - 0.5) * 0.135 + (nFine - 0.5) * 0.045);
                    float uBreak2 = frac(phase2 + (nEddy   - 0.5) * 0.145 + (nCloud - 0.5) * 0.050);

                    // 1a. Outer Shoaling Swell Feathering Tips (seamless visual bridge from open ocean whitecaps into coastal breakers!)
                    float outerFeatherZone = outerShoalEnv * (1.0 - breakerZone * 0.50) * smoothstep(6.0, 18.0, distM);
                    float outerFeatherLip  = smoothstep(0.08 - aaPhase, 0.145, uBreak1) * (1.0 - smoothstep(0.155, 0.25 + aaPhase, uBreak1));
                    float outerFeatherFoam = outerFeatherLip * smoothstep(0.30, 0.80, nBillow * 0.56 + nCloud * 0.44)
                                           * outerFeatherZone * exposure * waveGroup * 0.72;

                    // 1b. Main Plunging Breaker Jagged Lip + Persistent Marbled Cellular Trailing Wash Sheet
                    float lipWidth1  = lerp(0.25, 0.38, smoothstep(0.20, 0.78, nBillow));
                    float crestLip   = smoothstep(0.050 - aaPhase, 0.138, uBreak1) * (1.0 - smoothstep(0.148, lipWidth1 + aaPhase, uBreak1));
                    float trailSheet = smoothstep(0.090 - aaPhase, 0.172, uBreak1) * exp(-max(uBreak1 - 0.145, 0.0) * 1.75);
                    float surfExGrp  = (0.55 + 0.45 * exposure) * (0.58 + 0.42 * waveGroup);
                    float crestFoam  = crestLip * (0.82 + 0.56 * cloudBreak) * breakerZone * smoothstep(0.35, 3.2, distM) * surfExGrp * 1.18;
                    float trailFoam  = trailSheet * lerp(smoothstep(0.18, 0.74, nEddy * 0.50 + nCloud * 0.50), 0.58, saturate(distAA * 0.4))
                                     * breakerZone * smoothstep(0.2, 2.6, distM) * surfExGrp * 0.92;

                    // 1c. Secondary Reforming Inner Breaker + Inter-Wave Marbled Foam Wash Bridge (connects Breaker 1 -> Breaker 2 -> Beach!)
                    float crestLip2   = smoothstep(0.050 - aaPhase, 0.138, uBreak2) * (1.0 - smoothstep(0.150, 0.34 + aaPhase, uBreak2));
                    float trailSheet2 = smoothstep(0.090 - aaPhase, 0.178, uBreak2) * exp(-max(uBreak2 - 0.145, 0.0) * 1.85);
                    float innerBreakerFoam = max(
                        crestLip2 * (0.76 + 0.56 * cloudBreak),
                        trailSheet2 * lerp(smoothstep(0.20, 0.74, nEddy * 0.52 + nBillow * 0.48), 0.54, saturate(distAA * 0.4)) * 0.86
                    ) * innerReformingZone * surfExGrp * 1.08;

                    float surfWashEnv = (1.0 - smoothstep(0.85, 3.6, depthM)) * (1.0 - smoothstep(surfW * 0.42, surfW * 0.88, distM))
                                      * smoothstep(-0.2, 2.2, distInsideSwash) * (0.50 + 0.50 * exposure);
                    float marbledWashWeb = smoothstep(0.28, 0.78, nEddy * 0.54 + nCloud * 0.46)
                                         * smoothstep(0.16, 0.72, nBillow) * surfWashEnv * 0.62;

                    // 2. Multi-Arc Overlapping Scalloped Swash Leading Rim + Secondary Receding Lace Arc onto Wet Sand!
                    float swashActive = smoothstep(-0.08 - distAA * 0.35, 0.22 + distAA * 0.35, distInsideSwash) * (1.0 - smoothstep(3.0, 7.2, distInsideSwash));
                    float surgeFrothBoost = lerp(0.48, 1.00, saturate(swashFlowSign * 0.75 + 0.35));
                    float swashLeadingFringe = smoothstep(-0.05 - distAA * 0.30, 0.16 + distAA * 0.25, distInsideSwash)
                                             * (1.0 - smoothstep(0.28, 1.12 + distAA * 0.75, distInsideSwash)) * surgeFrothBoost;
                    float swashSecondArc     = smoothstep(0.95 - distAA * 0.25, 1.40 + distAA * 0.25, distInsideSwash)
                                             * (1.0 - smoothstep(1.65, 2.85 + distAA * 0.60, distInsideSwash))
                                             * smoothstep(0.22, 0.74, nEddy * 0.52 + nBillow * 0.48) * 0.70;
                    float swashThinLace = swashActive * smoothstep(0.26, 0.76, nCloud * 0.56 + nEddy * 0.44) * 0.46;
                    float swashFoam = (max(swashLeadingFringe * (0.76 + 0.34 * cloudBreak), swashSecondArc) + swashThinLace)
                                    * gentleSwashMask * (0.52 + 0.48 * exposure);

                    // 3. Steep Seawall / Cliff / Sea-Stack Splash Collar (active strictly where inlandSlope is steep!)
                    float steepCliffMask = max(smoothstep(0.32, 0.65, inlandSlope), smoothstep(2.0, 4.5, depthM)) * (1.0 - smoothstep(0.0, 5.5, distM));
                    float rockCollarD = distM + (nCloud - 0.5) * 1.8;
                    float rockCollar = (1.0 - smoothstep(0.05, 1.5 + 2.6 * exposure * waveGroup + distAA, rockCollarD))
                                     * smoothstep(-0.30 - distAA * 0.35, 0.14 + distAA * 0.25, distM);
                    float rockSplash = rockCollar * lerp(smoothstep(0.22, 0.70, nCloud), 0.55, saturate(distAA * 0.45))
                                     * (0.34 + 0.66 * exposure) * steepCliffMask * 0.92;

                    float breakerTotal = max(max(crestFoam * 0.98, trailFoam), max(innerBreakerFoam, outerFeatherFoam));
                    float surfTotal = max(max(breakerTotal, marbledWashWeb), max(swashFoam, rockSplash));
                    c.surfFoam = saturate(surfTotal * _OceanSurfIntensity * boundsMask);

                    // 3b. Submerged Aerated Turquoise Bubble Plume (Oceanology/Fluid Flux Layer 2):
                    // Underwater entrained air clouds trail 1.6x longer behind plunging breakers than surface white froth!
                    float bubbleTrail1 = smoothstep(0.08 - aaPhase, 0.165, uBreak1) * exp(-max(uBreak1 - 0.145, 0.0) * 1.05);
                    float bubbleTrail2 = smoothstep(0.08 - aaPhase, 0.165, uBreak2) * exp(-max(uBreak2 - 0.145, 0.0) * 1.12);
                    float bubblePlume  = max(bubbleTrail1 * breakerZone, bubbleTrail2 * innerReformingZone * 0.92)
                                       * lerp(smoothstep(0.14, 0.72, nCloud * 0.55 + nBillow * 0.45), 0.62, saturate(distAA * 0.4))
                                       * surfExGrp;
                    float bubbleWash   = smoothstep(0.18, 0.76, nCloud * 0.58 + nEddy * 0.42) * surfWashEnv * 0.78;
                    c.surfBubbles = saturate(max(bubblePlume * 1.15, max(bubbleWash, rockSplash * 0.72)) * _OceanSurfIntensity * boundsMask);

                    // Continuous coastal flow velocity vector for Fluid-Flux Dual-Phase FlowMap advection!
                    float littoralSign = (dot(shoreTan, incomingDir) >= 0.0) ? 1.0 : -1.0;
                    float boreVel      = smoothstep(0.05, 0.16, uBreak1) * exp(-max(uBreak1 - 0.145, 0.0) * 2.2) * breakerZone;
                    float swashVelMag  = swashFlowSign * (0.55 + 0.45 * gentleSwashMask)
                                       * smoothstep(-5.5, 4.0, distInsideSwash) * (1.0 - smoothstep(4.5, 16.0, distM));
                    c.surfFlowVelXZ = (shoreN * (boreVel * 0.95 + swashVelMag * 0.85)
                                     + shoreTan * (littoralSign * 0.22 * (0.4 + 0.6 * exposure))) * boundsMask;

                    // 4. Photorealistic Pingtan / San Diego Nearshore Blue Tears ("平潭近岸蓝眼泪"):
                    // Strictly gated behind _OceanBioluminescence > 1e-4 (0 ALU cost on daytime oceans & ForwardAdd/Backface!)
                    UNITY_BRANCH
                    if (_OceanBioluminescence > 1e-4)
                    {
                    float nearShoreShelf = (1.0 - smoothstep(2.0, 3.8, depthM))
                                         * (1.0 - smoothstep(min(surfW * 0.68, 17.5), min(surfW * 0.98, 25.5), distM))
                                         * smoothstep(-6.5, -0.35, distM);
                    float innerSurfShelf = (1.0 - smoothstep(0.95, 2.25, depthM))
                                         * (1.0 - smoothstep(min(surfW * 0.34, 9.5), min(surfW * 0.58, 16.0), distM))
                                         * smoothstep(0.55, 2.6, distM);

                    // Multi-scale staggered along-shore peeling pockets & swirling eddies (reuses shoreTan/alongPos/nBillow/nEddy above!)
                    float nPeelA  = VRCWater_ValueNoise2DGrad(float2(alongPos * 0.052 + time * 0.080, distM * 0.065 - time * 0.040)).x;
                    float nPeelB  = VRCWater_ValueNoise2DGrad(float2(alongPos * 0.145 - time * 0.125, distM * 0.120 + time * 0.065) + float2(5.2, -3.7)).x;
                    float nSubPkt = VRCWater_ValueNoise2DGrad(float2(alongPos * 0.28 + time * 0.16, distM * 0.22 - time * 0.09) + float2(-8.4, 4.9)).x;

                    // Sharp hydrodynamic shear threshold: unpeeled wave segments stay dark glass, peeling segments erupt into broad foaming plumes!
                    float peelOuter = smoothstep(0.28, 0.74, nPeelA * 0.56 + nPeelB * 0.28 + nSubPkt * 0.16);
                    float peelInner = smoothstep(0.25, 0.76, (1.0 - nPeelA) * 0.46 + nPeelB * 0.34 + (1.0 - nSubPkt) * 0.20);
                    float billowBreakOuter = smoothstep(0.16, 0.78, nCloud * 0.50 + nBillow * 0.50);
                    float billowBreakInner = smoothstep(0.16, 0.80, nBillow * 0.50 + nEddy * 0.50);

                    // Allow genuine dark unbroken quiet gaps (0.015 floor up close!) next to wide billowing plunging plumes
                    float aaPocketFloor = lerp(0.015, 0.18, saturate(distAA * 0.45));
                    float outerPocket = lerp(aaPocketFloor, 1.0, peelOuter) * lerp(0.38, 1.18, billowBreakOuter);
                    float innerPocket = lerp(aaPocketFloor * 0.85, 1.0, peelInner) * lerp(0.34, 1.18, billowBreakInner);

                    // Single wrap-safe warped phase per wave train (ZERO frac() wrap puddles!),
                    // with independent organic leading/trailing width modulation safely bounded inside [0.05..0.38]!
                    float uOuter = frac(phase + (nBillow - 0.5) * 0.125 + (nSubPkt - 0.5) * 0.048);
                    float uInner = frac(phase * 1.82 + 0.43 + (nPeelA - 0.5) * 0.42 + (nEddy - 0.5) * 0.130 + (nCloud - 0.5) * 0.055);

                    float oLead0  = 0.078 + (nSubPkt - 0.5) * 0.032;
                    float oPeak   = 0.140 + (nBillow - 0.5) * 0.018;
                    float oTrail1 = lerp(0.205, 0.305, peelOuter) + (nEddy - 0.5) * 0.055;

                    float iLead0  = 0.074 + (nSubPkt - 0.5) * 0.032;
                    float iPeak   = 0.138 + (nEddy - 0.5) * 0.018;
                    float iTrail1 = lerp(0.200, 0.310, peelInner) + (nCloud - 0.5) * 0.055;

                    // Channel A: Turbulent plunging-crest & scalloped swash-rim ignition cores
                    float bioRollerLip = smoothstep(oLead0 - aaPhase, oPeak, uOuter)
                                       * (1.0 - smoothstep(oPeak + 0.014, oTrail1 + aaPhase, uOuter));
                    float bioInnerLip  = smoothstep(iLead0 - aaPhase, iPeak, uInner)
                                       * (1.0 - smoothstep(iPeak + 0.014, iTrail1 + aaPhase, uInner));

                    float bioExpoGroup = (0.48 + 0.52 * exposure) * (0.48 + 0.52 * waveGroup);
                    float bioSurfScale = saturate(_OceanSurfIntensity * 0.85 + 0.15) * boundsMask;

                    float bioOuterBurst = bioRollerLip * outerPocket * nearShoreShelf * smoothstep(0.30, 2.4, distM) * bioExpoGroup;
                    float bioInnerBurst = bioInnerLip  * innerPocket * innerSurfShelf * bioExpoGroup * 0.94;
                    // Delicate scalloped swash leading rim (thin sparkling cyan-blue foam edge with irregular gaps!)
                    float swashCuspMod  = lerp(0.14, 1.15, smoothstep(0.20, 0.80, nBillow * 0.55 + nSubPkt * 0.45));
                    float bioSwashBurst = swashLeadingFringe * swashCuspMod * gentleSwashMask * (0.50 + 0.50 * exposure) * 0.92;
                    // Dramatic reef/boulder/sea-stack blue splash eruptions when surf slams into rocks!
                    float bioRockHit    = rockSplash * lerp(0.38, 1.25, smoothstep(0.15, 0.82, nBillow * 0.6 + nEddy * 0.4)) * 1.05;

                    c.surfBioMask = saturate(max(max(bioOuterBurst * 1.26, bioInnerBurst * 1.18), max(bioSwashBurst, bioRockHit)) * bioSurfScale);

                    // Channel B: Shear-stretched trailing cellular foam filaments & detached lacy clouds (biological exponential decay!)
                    float outerTrailEnv = smoothstep(oPeak - 0.022 - aaPhase, oPeak + 0.032, uOuter)
                                        * exp(-max(uOuter - oPeak, 0.0) * lerp(8.6, 5.6, peelOuter))
                                        * (1.0 - smoothstep(0.38, 0.52, uOuter));
                    float innerTrailEnv = smoothstep(iPeak - 0.022 - aaPhase, iPeak + 0.032, uInner)
                                        * exp(-max(uInner - iPeak, 0.0) * lerp(8.8, 5.8, peelInner))
                                        * (1.0 - smoothstep(0.36, 0.50, uInner));
                    float bioOuterLace  = outerTrailEnv * lerp(0.06, 1.0, peelOuter) * smoothstep(0.24, 0.80, nCloud * 0.48 + nEddy * 0.52)
                                        * nearShoreShelf * smoothstep(0.30, 2.4, distM) * bioExpoGroup * 1.00;
                    float bioInnerLace  = innerTrailEnv * lerp(0.05, 1.0, peelInner) * smoothstep(0.24, 0.80, nBillow * 0.46 + nEddy * 0.54)
                                        * innerSurfShelf * bioExpoGroup * 0.92;
                    float swashLaceZone = smoothstep(-0.04, 0.18, distInsideSwash) * (1.0 - smoothstep(0.85, 2.25, distInsideSwash));
                    float bioSwashLace  = swashLaceZone * smoothstep(0.26, 0.82, nCloud * 0.52 + nEddy * 0.48)
                                        * gentleSwashMask * (0.48 + 0.52 * exposure) * lerp(0.34, 0.92, surgeFrothBoost) * 0.70;
                    c.surfBioLace = saturate(max(max(bioOuterLace, bioInnerLace), max(bioSwashLace, bioRockHit * 0.65)) * bioSurfScale);

                    // Channel C: Translucent 3D liquid neon-glass curling wave face (lights up INSIDE the steep rising barrel before break!)
                    float outerFaceVol = smoothstep(0.022, oPeak - 0.008, uOuter) * (1.0 - smoothstep(oPeak + 0.020, oTrail1 + 0.045, uOuter))
                                       * lerp(0.18, 1.0, peelOuter) * nearShoreShelf * smoothstep(0.35, 2.6, distM) * bioExpoGroup;
                    float innerFaceVol = smoothstep(0.020, iPeak - 0.008, uInner) * (1.0 - smoothstep(iPeak + 0.020, iTrail1 + 0.045, uInner))
                                       * lerp(0.15, 1.0, peelInner) * innerSurfShelf * bioExpoGroup * 0.86;
                    float swashBodyVol = swashLaceZone * (1.0 - smoothstep(0.50, 1.65, distInsideSwash))
                                       * gentleSwashMask * (0.45 + 0.55 * exposure) * 0.42;
                    c.surfBioVolume = saturate(max(max(outerFaceVol * 1.04, innerFaceVol), swashBodyVol) * bioSurfScale);

                    // Channel D: Forward dark-trough mirror reflection of the looming glowing wave crest!
                    // Peaks smoothly on the glossy dark trough immediately shoreward of an approaching glowing wave face (0 in deep open ocean!)
                    float aheadOuter = frac(oPeak - uOuter);
                    float aheadInner = frac(iPeak - uInner);
                    float reflOuter  = smoothstep(0.018, 0.072, aheadOuter) * exp(-aheadOuter * 7.8) * (1.0 - smoothstep(0.28, 0.46, aheadOuter))
                                     * lerp(0.06, 1.0, peelOuter) * nearShoreShelf * smoothstep(0.35, 2.2, distM) * bioExpoGroup;
                    float reflInner  = smoothstep(0.018, 0.072, aheadInner) * exp(-aheadInner * 8.2) * (1.0 - smoothstep(0.26, 0.44, aheadInner))
                                     * lerp(0.05, 1.0, peelInner) * innerSurfShelf * bioExpoGroup * 0.85;
                    c.surfBioTroughRefl = saturate(max(reflOuter, reflInner) * bioSurfScale);
                    } // end _OceanBioluminescence > 1e-4
                }
            }
        }
    }

    return c;
}

// 3. Vertex-Stage Hybrid Ocean Evaluation (16-Layer Synced Gerstner + 3-Cascade Band-Split FFT + Fold-Free Surf)
float3 VRCWater_EvaluateOceanVertex(float3 restWorldPos, float time)
{
    float camDist = length(restWorldPos - _WorldSpaceCameraPos);
    VRCWaterOceanCoastSample coast = VRCWater_EvaluateOceanCoastline(restWorldPos.xz, time, camDist, false, false);
    float horDist = max(_OceanHorizonFadeDist, 180.0);
    float distWaveFade = 1.0 - smoothstep(horDist * 0.30, horDist, camDist);

    float3 gDisp;
    float2 gSlope;
    float gCrest;
    VRCWater_EvaluateOceanGerstner(restWorldPos.xz, time, coast.shoalDamp * distWaveFade, gDisp, gSlope, gCrest);

    float3 fftDisp = float3(0.0, 0.0, 0.0);
    if (_OceanFFTBlend > 1e-4)
    {
        float3 dMacro = float3(0.0, 0.0, 0.0);
        float3 dChop  = float3(0.0, 0.0, 0.0);

        // Cascade A: Macro Open-Ocean Swells (128^2, L_A ~ 237m; shares sampler with Cascade B!)
        if (_UdonVRCWater_OceanMacroDispTex_TexelSize.z > 16.0 && _UdonVRCWater_OceanMacroParams.z > 0.5)
        {
            float patchA = max((_UdonVRCWater_OceanMacroParams.x > 1.0) ? _UdonVRCWater_OceanMacroParams.x : _OceanMacroPatchSize, 40.0);
            dMacro = UNITY_SAMPLE_TEX2D_SAMPLER_LOD(_UdonVRCWater_OceanMacroDispTex, _UdonVRCWater_OceanDispTex, restWorldPos.xz / patchA, 0.0).xyz;
        }

        // Cascade B: Medium/Short Wind Chop (512^2 / 1024^2, L_B ~ 46m; explicit active-flag guard!)
        if (_UdonVRCWater_OceanDispTex_TexelSize.z > 16.0 && _UdonVRCWater_OceanParams.z > 0.5)
        {
            float patchB = max((_UdonVRCWater_OceanParams.x > 1.0) ? _UdonVRCWater_OceanParams.x : _OceanPatchSize, 8.0);
            float chopFade = 1.0 - smoothstep(horDist * 0.14, horDist * 0.55, camDist);
            dChop = UNITY_SAMPLE_TEX2D_LOD(_UdonVRCWater_OceanDispTex, restWorldPos.xz / patchB, 0.0).xyz * chopFade;
        }

        // Buoyancy-Locked Hybrid Ocean Vertex Coupling:
        // Dominant 1-6m sharp 3D wave elevation is carried 1:1 by the CPU+GPU synchronized 16-layer Stokes+Gerstner bank (gDisp),
        // so floating players & buoyancy props ride EVERY visible sharp crest & trough without ever getting buried!
        // Right around the player (<14m), BOTH vertical (<= +-5.5cm) AND horizontal (<= +-13cm) unsynced GPU FFT vertex shifts stay bounded,
        // while midground/far seas (14m -> 56m) unlock bold sharp 3D FFT choppy relief for fierce stormy silhouettes!
        float farRelief = smoothstep(14.0, 56.0, camDist);
        float fftScale = _OceanFFTBlend * coast.shoalDamp * distWaveFade;
        float3 macroVert = float3(
            dMacro.x * lerp(0.02, 0.42, farRelief),
            dMacro.y * lerp(0.02, 0.28, farRelief),
            dMacro.z * lerp(0.02, 0.42, farRelief));
        float3 chopVert = float3(
            dChop.x * lerp(0.11, 0.62, farRelief),
            dChop.y * lerp(0.15, 0.44, farRelief),
            dChop.z * lerp(0.11, 0.62, farRelief));
        fftDisp = (macroVert + chopVert) * fftScale;

        float maxUnsyncedXZ = lerp(0.13, 1.32, farRelief);
        float maxUnsyncedY  = lerp(0.055, 0.52, farRelief);
        fftDisp.x = maxUnsyncedXZ * tanh(fftDisp.x / max(maxUnsyncedXZ, 1e-3));
        fftDisp.z = maxUnsyncedXZ * tanh(fftDisp.z / max(maxUnsyncedXZ, 1e-3));
        fftDisp.y = maxUnsyncedY  * tanh(fftDisp.y / max(maxUnsyncedY,  1e-3));
    }

    return gDisp + fftDisp + coast.surfDisp;
}

// 4. Fragment-Stage Hybrid Ocean Evaluation (3-Cascade TMA/Hasselmann FFT + 8x Aniso Hex Cell-Bombing + Packed Crest Height)
VRCWaterOceanEval VRCWater_EvaluateOceanFragment(float3 displacedWorldPos, float2 restWorldXZ, float time, float qualityTier, bool evalFoam)
{
    VRCWaterOceanEval o = (VRCWaterOceanEval)0;
    float camDist = length(displacedWorldPos - _WorldSpaceCameraPos);
    VRCWaterOceanCoastSample coast = VRCWater_EvaluateOceanCoastline(restWorldXZ, time, camDist, true, evalFoam);
    o.shoalDamp = coast.shoalDamp;

    // Precompute continuous world-space UV derivatives OUTSIDE any divergent branch for 8x Hardware Anisotropic SampleGrad!
    float2 dRestDX = ddx(restWorldXZ);
    float2 dRestDY = ddy(restWorldXZ);

    float horDist = max(_OceanHorizonFadeDist, 180.0);
    float distWaveFade = 1.0 - smoothstep(horDist * 0.34, horDist, camDist);
    float distChopFade = 1.0 - smoothstep(horDist * 0.11, horDist * 0.54, camDist);
    float distFineFade = 1.0 - smoothstep(horDist * 0.035, horDist * 0.24, camDist);
    float distMicroFade = 1.0 - smoothstep(10.0, 58.0, camDist);

    float3 gDisp;
    float2 gSlope;
    float gCrest;
    VRCWater_EvaluateOceanGerstner(restWorldXZ, time, coast.shoalDamp * distWaveFade, gDisp, gSlope, gCrest);
    float sharp = (_OceanWaveLayers >= 1.5) ? saturate(_OceanCrestSharpness) : 0.58;
    // Dynamic ridge-crest micro-facet sharpening: wave ridges & steep storm flanks get crisp glossy creases while deep troughs stay darker & sleeker!
    float ridgeFacetBoost = lerp(0.90, 1.42, gCrest * (0.45 + 0.55 * sharp));

    // Macro Sea-Current & Langmuir Wind-Slick Modulation (170m + 410m wind-elongated bands break uniform far horizon!)
    float windRad = _OceanWindDirection * 0.01745329252;
    float2 windDir = float2(cos(windRad), sin(windRad));
    float2 windPerp = float2(-windDir.y, windDir.x);
    float2 slickCoord = float2(dot(restWorldXZ, windDir) * 0.0024 - time * 0.0025, dot(restWorldXZ, windPerp) * 0.0062);
    float slickN1 = VRCWater_ValueNoise2DGrad(slickCoord).x;
    float slickN2 = VRCWater_ValueNoise2DGrad(slickCoord * 2.35 + float2(4.7, -time * 0.004)).x;
    float slickField = smoothstep(0.18, 0.84, slickN1 * 0.65 + slickN2 * 0.35);
    float slickStr = saturate(_OceanSlickStrength);
    float slickSlopeMod = lerp(1.0, lerp(0.76, 1.22, slickField), slickStr);
    float slickRoughDelta = lerp(-0.024, 0.042, slickField) * slickStr;

    // Distance ramp for Hex Cell-Bombing Anti-Tiling (0 near camera -> 1 across mid/far ocean up to 6+ km!)
    float tbStart = max(_OceanTileBreakStart, 8.0);
    float tbRange = max(_OceanTileBreakRange, 16.0);
    float tileBreakBlend = smoothstep(tbStart, tbStart + tbRange, camDist) * saturate(_OceanTileBreakStrength);

    float2 fftSlope = float2(0.0, 0.0);
    float2 macroFftSlope = float2(0.0, 0.0);
    float fftFoam = 0.0;
    float fftRawCap = 0.0;
    float fftCrest = 0.0;

    if (_OceanFFTBlend > 1e-4)
    {
        bool hasMacro  = (_UdonVRCWater_OceanMacroNormTex_TexelSize.z > 16.0 && _UdonVRCWater_OceanMacroParams.z > 0.5);
        bool hasChop   = (_UdonVRCWater_OceanNormalFoamTex_TexelSize.z > 16.0 && _UdonVRCWater_OceanParams.z > 0.5);
        bool hasDetail = (_UdonVRCWater_OceanDetailNormTex_TexelSize.z > 16.0 && _UdonVRCWater_OceanDetailParams.z > 0.5);

        float2 slopeA = float2(0.0, 0.0);
        float  foamA  = 0.0;
        float  hMacro = 0.0;

        // Cascade A: Macro Open-Ocean Swells (128^2, L_A ~ 237m; shared sampler + 8x aniso + packed crest height in B!)
        if (hasMacro)
        {
            float patchA = max((_UdonVRCWater_OceanMacroParams.x > 1.0) ? _UdonVRCWater_OceanMacroParams.x : _OceanMacroPatchSize, 40.0);
            float invPatchA = 1.0 / patchA;
            float2 uvA = restWorldXZ * invPatchA;
            float2 dxA = dRestDX * invPatchA;
            float2 dyA = dRestDY * invPatchA;
            float mipA = clamp(log2(max(camDist * 0.010, 1.0)), 0.0, 3.0);

            #if defined(SHADER_API_D3D11) || defined(SHADER_API_VULKAN) || defined(SHADER_API_GLCORE) || defined(SHADER_API_METAL)
                float4 nfA = _UdonVRCWater_OceanMacroNormTex.SampleGrad(sampler_UdonVRCWater_OceanNormalFoamTex, uvA, dxA, dyA);
            #else
                float4 nfA = UNITY_SAMPLE_TEX2D_SAMPLER(_UdonVRCWater_OceanMacroNormTex, _UdonVRCWater_OceanNormalFoamTex, uvA);
            #endif
            float validA = step(0.05, nfA.b);
            float nyA = sqrt(saturate(1.0 - dot(nfA.xy, nfA.xy)));
            float2 rawSlopeA = (-nfA.xy / max(nyA, 0.22)) * validA;
            float  rawFoamA  = nfA.a * validA;
            float  rawCrestA = ((nfA.b - 0.50) * 2.2222222) * validA;

            UNITY_BRANCH
            if (tileBreakBlend > 0.01)
            {
                float2 bombSlopeA;
                float  bombFoamA;
                float  bombCrestA;
                VRCWater_SampleOceanNormHexBombed(
                    true,
                    restWorldXZ, patchA, patchA * 0.82, mipA, dxA, dyA, bombSlopeA, bombFoamA, bombCrestA);
                slopeA = lerp(rawSlopeA, bombSlopeA, tileBreakBlend);
                foamA  = lerp(rawFoamA, bombFoamA, tileBreakBlend);
                hMacro = lerp(rawCrestA, bombCrestA, tileBreakBlend);
            }
            else
            {
                slopeA = rawSlopeA;
                foamA  = rawFoamA;
                hMacro = rawCrestA;
            }
        }

        // Cascade B: Wind Chop & Medium Waves (512^2 / 1024^2, L_B ~ 46m; packed crest height in B eliminates DispTex frag fetch!)
        float2 slopeB = float2(0.0, 0.0);
        float  foamB  = 0.0;
        float2 slopeFine = float2(0.0, 0.0);
        float2 slopeMicro = float2(0.0, 0.0);
        float  fineCap = 0.0;
        float  hChop = 0.0;
        float  rawSlopeBMag = 0.0;

        if (hasChop)
        {
            float patchB = max((_UdonVRCWater_OceanParams.x > 1.0) ? _UdonVRCWater_OceanParams.x : _OceanPatchSize, 8.0);
            float invPatchB = 1.0 / patchB;
            float2 uvB = restWorldXZ * invPatchB;
            float2 dxB = dRestDX * invPatchB;
            float2 dyB = dRestDY * invPatchB;
            float mipB = clamp(log2(max(camDist * 0.042, 1.0)), 0.0, 4.0);

            #if defined(SHADER_API_D3D11) || defined(SHADER_API_VULKAN) || defined(SHADER_API_GLCORE) || defined(SHADER_API_METAL)
                float4 nfB = _UdonVRCWater_OceanNormalFoamTex.SampleGrad(sampler_UdonVRCWater_OceanNormalFoamTex, uvB, dxB, dyB);
            #else
                float4 nfB = UNITY_SAMPLE_TEX2D(_UdonVRCWater_OceanNormalFoamTex, uvB);
            #endif
            float validB = step(0.05, nfB.b);
            float nyB = sqrt(saturate(1.0 - dot(nfB.xy, nfB.xy)));
            float2 rawSlopeB = (-nfB.xy / max(nyB, 0.22)) * validB;
            float  rawFoamB  = nfB.a * validB;
            float  rawCrestB = ((nfB.b - 0.50) * 2.2222222) * validB;
            rawSlopeBMag = length(rawSlopeB);

            UNITY_BRANCH
            if (tileBreakBlend > 0.01)
            {
                float2 bombSlopeB;
                float  bombFoamB;
                float  bombCrestB;
                VRCWater_SampleOceanNormHexBombed(
                    false,
                    restWorldXZ, patchB, patchB * 1.18, mipB, dxB, dyB, bombSlopeB, bombFoamB, bombCrestB);
                slopeB = lerp(rawSlopeB, bombSlopeB, tileBreakBlend);
                foamB  = lerp(rawFoamB, bombFoamB, tileBreakBlend);
                hChop  = lerp(rawCrestB, bombCrestB, tileBreakBlend) * (0.65 * distChopFade);
            }
            else
            {
                slopeB = rawSlopeB;
                foamB  = rawFoamB;
                hChop  = rawCrestB * (0.65 * distChopFade);
            }

            // Keep chop wavelets crisp at mid-distance & boost facet contrast on sharp storm seas!
            float chopWeight = (hasMacro ? lerp(0.56, 1.0, distChopFade) : 1.0) * lerp(1.0, 1.24, sharp);
            slopeB *= chopWeight;
            foamB  *= lerp(0.45, 1.0, distChopFade);
        }

        // Cascade C (True 3rd Live FFT Cascade, 128^2 @ ~9.3m, physical finite-depth dispersion + 8x aniso SampleGrad!):
        // Replaces dispersion-mismatched B2 scaling whenever Cascade C RTs are active; gracefully falls back to B2/B3 on legacy scenes!
        UNITY_BRANCH
        if (qualityTier >= 0.5 && distFineFade > 0.01)
        {
            float microCrisp = max(_OceanMicroCrispness, 0.0);
            if (hasDetail)
            {
                float patchC = max((_UdonVRCWater_OceanDetailParams.x > 1.0) ? _UdonVRCWater_OceanDetailParams.x
                    : ((_OceanDetailPatchSize > 1.0) ? _OceanDetailPatchSize : 9.3), 3.0);
                float invPatchC = 1.0 / patchC;
                float2 uvC = restWorldXZ * invPatchC;
                float2 dxC = dRestDX * invPatchC;
                float2 dyC = dRestDY * invPatchC;
                float mipC = clamp(log2(max(camDist * 0.16, 1.0)), 0.0, 4.0);
                #if defined(SHADER_API_D3D11) || defined(SHADER_API_VULKAN) || defined(SHADER_API_GLCORE) || defined(SHADER_API_METAL)
                    float4 nfC = _UdonVRCWater_OceanDetailNormTex.SampleGrad(sampler_UdonVRCWater_OceanNormalFoamTex, uvC, dxC, dyC);
                #else
                    float4 nfC = UNITY_SAMPLE_TEX2D_SAMPLER_LOD(_UdonVRCWater_OceanDetailNormTex, _UdonVRCWater_OceanNormalFoamTex, uvC, mipC);
                #endif
                float validC = step(0.05, nfC.b);
                float nyC = sqrt(saturate(1.0 - dot(nfC.xy, nfC.xy)));
                float2 rawSlopeC = (-nfC.xy / max(nyC, 0.24)) * validC;
                slopeFine = rawSlopeC * ((0.76 + 0.24 * microCrisp) * ridgeFacetBoost * distFineFade);
                fineCap   = nfC.a * (0.42 * distFineFade * validC);
                hChop    += (((nfC.b - 0.50) * 2.2222222) * validC) * (0.42 * distFineFade);

                // Sub-decimeter live micro-glitter facets sampled from fast-dispersing Cascade C (~2.9m patch)
                if (microCrisp > 1e-3 && distMicroFade > 0.01)
                {
                    float patchMicro = max(patchC * 0.31, 2.4);
                    float invPatchM = 1.0 / patchMicro;
                    const float2x2 microRot    = float2x2(0.917060,  0.398749, -0.398749, 0.917060);
                    const float2x2 microRotInv = float2x2(0.917060, -0.398749,  0.398749, 0.917060);
                    float2 uvMicro = mul(microRot, restWorldXZ) * invPatchM + float2(0.73, 0.19);
                    float2 dxM = mul(microRot, dRestDX) * invPatchM;
                    float2 dyM = mul(microRot, dRestDY) * invPatchM;
                    float mipMicro = clamp(log2(max(camDist * 0.36, 1.0)), 0.0, 4.0);
                    #if defined(SHADER_API_D3D11) || defined(SHADER_API_VULKAN) || defined(SHADER_API_GLCORE) || defined(SHADER_API_METAL)
                        float4 nfM = _UdonVRCWater_OceanDetailNormTex.SampleGrad(sampler_UdonVRCWater_OceanNormalFoamTex, uvMicro, dxM, dyM);
                    #else
                        float4 nfM = UNITY_SAMPLE_TEX2D_SAMPLER_LOD(_UdonVRCWater_OceanDetailNormTex, _UdonVRCWater_OceanNormalFoamTex, uvMicro, mipMicro);
                    #endif
                    float validM = step(0.05, nfM.b);
                    float nyM = sqrt(saturate(1.0 - dot(nfM.xy, nfM.xy)));
                    float crestSparkle = lerp(0.70, 1.34, saturate(rawSlopeBMag * 1.40 + gCrest * 0.45));
                    slopeMicro = mul(microRotInv, -nfM.xy / max(nyM, 0.28)) * (0.30 * microCrisp * crestSparkle * distMicroFade * validM);
                }
            }
            else if (hasChop)
            {
                float patchB = max((_UdonVRCWater_OceanParams.x > 1.0) ? _UdonVRCWater_OceanParams.x : _OceanPatchSize, 8.0);
                float patchFine = max(patchB * clamp(_OceanDetailPatchRatio, 0.16, 0.55), 5.0);
                const float2x2 fineRot    = float2x2(0.979925, -0.199368,  0.199368, 0.979925);
                const float2x2 fineRotInv = float2x2(0.979925,  0.199368, -0.199368, 0.979925);
                float2 uvFine = mul(fineRot, restWorldXZ) / patchFine + float2(0.37, 0.61);
                float mipFine = clamp(log2(max(camDist * 0.14, 1.0)), 0.0, 4.0);
                float4 nfF = UNITY_SAMPLE_TEX2D_LOD(_UdonVRCWater_OceanNormalFoamTex, uvFine, mipFine);
                float validF = step(0.05, nfF.b);
                float nyF = sqrt(saturate(1.0 - dot(nfF.xy, nfF.xy)));
                slopeFine = mul(fineRotInv, -nfF.xy / max(nyF, 0.24)) * ((0.48 + 0.18 * microCrisp) * ridgeFacetBoost * distFineFade * validF);
                fineCap = nfF.a * (0.30 * distFineFade * validF);

                if (microCrisp > 1e-3 && distMicroFade > 0.01)
                {
                    float patchMicro = max(patchFine * 0.27, 2.6);
                    const float2x2 microRot    = float2x2(0.917060,  0.398749, -0.398749, 0.917060);
                    const float2x2 microRotInv = float2x2(0.917060, -0.398749,  0.398749, 0.917060);
                    float2 uvMicro = mul(microRot, restWorldXZ) / patchMicro + float2(0.73, 0.19);
                    float mipMicro = clamp(log2(max(camDist * 0.36, 1.0)), 0.0, 4.0);
                    float4 nfM = UNITY_SAMPLE_TEX2D_LOD(_UdonVRCWater_OceanNormalFoamTex, uvMicro, mipMicro);
                    float validM = step(0.05, nfM.b);
                    float nyM = sqrt(saturate(1.0 - dot(nfM.xy, nfM.xy)));
                    float crestSparkle = lerp(0.68, 1.32, saturate(rawSlopeBMag * 1.40 + gCrest * 0.45));
                    slopeMicro = mul(microRotInv, -nfM.xy / max(nyM, 0.28)) * (0.28 * microCrisp * crestSparkle * distMicroFade * validM);
                }
            }
        }

        float scaleFFT = _OceanFFTBlend * coast.shoalNormDamp * distWaveFade * slickSlopeMod;
        fftSlope = (slopeA + slopeB + slopeFine + slopeMicro) * scaleFFT;
        macroFftSlope = (slopeA + slopeB * 0.28) * scaleFFT;

        fftRawCap = saturate(max(foamA * 0.78, foamB) + min(foamA, foamB) * 0.16 + fineCap * 0.55);
        fftFoam = fftRawCap * lerp(0.32, 1.0, coast.shoalDamp) * _OceanWhitecapIntensity * lerp(0.84, 1.16, slickField);
        fftCrest = saturate((hMacro + hChop) * 0.92 + 0.06) * coast.shoalNormDamp;
    }

    float gerstnerCrestFoam = 0.0;
    float openCloud = 0.5;
    float openBubbles = 0.0;
    if (evalFoam)
    {
        // Geometry-Locked Sharp-Peak Breaking Whitecaps & Wind-Torn Storm Spindrift Veins:
        // Crowns the actual sharpest 3D Stokes+Gerstner ridges with crisp whitecaps & wispy wind-streaked foam lanes (0 on calm seas!)
        float gSlopeMag = length(gSlope);
        float steepTrigger = smoothstep(lerp(0.56, 0.24, sharp), lerp(1.18, 0.64, sharp), gSlopeMag);
        float peakTrigger  = smoothstep(lerp(0.68, 0.42, sharp), 0.92, gCrest);
        float windStreakN  = VRCWater_ValueNoise2DGrad(float2(dot(restWorldXZ, windDir) * 0.068 - time * 0.13, dot(restWorldXZ, windPerp) * 0.42)).x;
        float ridgeBreakN  = VRCWater_ValueNoise2DGrad(restWorldXZ * 0.29 - windDir * (time * 0.15)).x;
        float peakCrown    = peakTrigger * steepTrigger * smoothstep(0.22, 0.76, ridgeBreakN * 0.62 + windStreakN * 0.38);
        float slopeVein    = smoothstep(0.26, 0.84, gCrest) * smoothstep(0.30, 0.80, gSlopeMag)
                           * smoothstep(0.44, 0.86, windStreakN * 0.74 + ridgeBreakN * 0.26) * (0.38 * sharp);
        gerstnerCrestFoam = saturate(max(peakCrown * 1.18, slopeVein))
                          * saturate(_OceanWhitecapIntensity * 0.86) * lerp(0.24, 1.0, coast.shoalDamp) * distWaveFade;

        openCloud = VRCWater_ValueNoise2DGrad(restWorldXZ * 0.24 + float2(time * 0.04, -time * 0.03)).x;

        // Layer 2: Open-Ocean + Coastal Submerged Aerated Turquoise Bubble Cloud (lingers beneath glossy water skin!)
        // Strictly gated to actively breaking crests & scaled by whitecap energy so Glassy Calm stays 100% bubble-free!
        float wcapGate = saturate(_OceanWhitecapIntensity * 0.90);
        float openCapBubble   = smoothstep(0.06, 0.54, fftRawCap) * lerp(0.45, 1.10, openCloud)
                              * lerp(0.32, 1.0, coast.shoalDamp) * wcapGate;
        float openCrestBubble = smoothstep(0.44, 0.84, gCrest) * smoothstep(0.36, 0.82, gSlopeMag)
                              * smoothstep(0.24, 0.78, ridgeBreakN * 0.55 + openCloud * 0.45) * (0.48 + 0.34 * sharp)
                              * lerp(0.28, 1.0, coast.shoalDamp) * wcapGate;
        openBubbles = saturate(max(openCapBubble * 0.86, openCrestBubble)) * distWaveFade;
    }
    o.submergedBubbles = saturate(max(openBubbles * 0.82, coast.surfBubbles));

    // Oceanology-inspired Horizon Correction: smoothly flattens distant wave normals & widens horizon roughness!
    float horizonSoft = saturate(_OceanHorizonSoftness);
    float horizonFactor = smoothstep(horDist * 0.22, horDist * 0.92, camDist);
    float horizonNormFlatten = lerp(1.0, lerp(1.0, 0.22, horizonFactor), horizonSoft);

    float2 openFlowVel = windDir * (0.28 + 0.42 * gCrest) + gSlope * 0.18;

    o.displacement = gDisp + coast.surfDisp;
    o.slopeXZ = (gSlope + fftSlope + coast.surfSlopeXZ) * horizonNormFlatten;
    o.macroSlopeXZ = (gSlope + macroFftSlope + coast.surfSlopeXZ) * horizonNormFlatten;
    o.whitecapFoam = saturate(max(max(fftFoam, gerstnerCrestFoam), coast.surfFoam));
    o.foamCloud = lerp(openCloud, coast.foamCloud, coast.valid);
    o.crestSSS = saturate(max(max(gCrest, fftCrest), coast.surfCrestSSS));
    o.distantRough = saturate(
        smoothstep(horDist * 0.08, horDist * 0.80, camDist) * lerp(0.11, 0.24, horizonSoft)
        + horizonFactor * horizonSoft * 0.08
        + max(slickRoughDelta, 0.0));
    o.horizonFactor = horizonFactor;
    o.surfFlowXZ = coast.surfFlowXZ;
    o.flowVelXZ = lerp(openFlowVel, coast.surfFlowVelXZ + openFlowVel * 0.25, coast.valid);
    o.surfSwashMask = coast.surfSwashMask;
    o.surfBioMask = coast.surfBioMask;
    o.surfBioLace = coast.surfBioLace;
    o.surfBioVolume = coast.surfBioVolume;
    o.surfBioTroughRefl = coast.surfBioTroughRefl;
    o.coastValid = coast.valid;
    return o;
}

#endif // _USE_OCEAN_MODE
#endif // VRCWATER_OCEAN_INCLUDED
