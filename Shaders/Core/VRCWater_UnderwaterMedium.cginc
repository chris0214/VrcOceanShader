#ifndef VRCWATER_UNDERWATER_MEDIUM_INCLUDED
#define VRCWATER_UNDERWATER_MEDIUM_INCLUDED

#include "VRCWater_Common.cginc"

// -----------------------------------------------------------------------------
// Unified Underwater Optical Medium & GoPro-Dome Waterline Meniscus
// Shared 1:1 between VRCWater_Surface.shader (Pass 2: FORWARD_BACK) and
// VRCWater_UnderwaterOverlay.shader (Pass 0/1/2) so wave undersides and
// submerged seabed/abyss use the EXACT SAME Beer-Lambert absorption, volume
// scatter, 14-step God Rays, and single glass-refracting waterline meniscus!
// -----------------------------------------------------------------------------

float VRCWater_EvaluateIGN(float2 pixelPos)
{
    return frac(52.9829189 * frac(dot(pixelPos, float2(0.06711056, 0.00583715))));
}

// Wave 2 Track 6: Up to 4 Overhead Floating Hull / Pier / Bridge OBB Shadow Casters pushed by VRCWaterFluxController
// _UdonVRCWater_ShadowHullK = (centerX, centerZ, halfWidthX, halfLengthZ)
// _UdonVRCWater_ShadowRotK  = (cosYaw, sinYaw, casterY, shadowOpacity)
float4 _UdonVRCWater_ShadowHull0, _UdonVRCWater_ShadowRot0;
float4 _UdonVRCWater_ShadowHull1, _UdonVRCWater_ShadowRot1;
float4 _UdonVRCWater_ShadowHull2, _UdonVRCWater_ShadowRot2;
float4 _UdonVRCWater_ShadowHull3, _UdonVRCWater_ShadowRot3;

float VRCWater_EvalSingleHullShadowTrans(float2 surfXZ, float penumbra, float4 hull, float4 rot)
{
    if (hull.z <= 0.02 || hull.w <= 0.02 || rot.w <= 0.01)
    {
        return 1.0;
    }
    float2 rel = surfXZ - hull.xy;
    // Transform into hull local XZ (right = (cosY, -sinY), forward = (sinY, cosY))
    float2 localXZ = float2(
        rel.x * rot.x - rel.y * rot.y,
        rel.x * rot.y + rel.y * rot.x);
    float2 q = abs(localXZ) - hull.zw;
    float boxSdf = length(max(q, 0.0)) + min(max(q.x, q.y), 0.0);
    float occ = (1.0 - smoothstep(-penumbra * 0.45, penumbra, boxSdf)) * saturate(rot.w);
    return 1.0 - occ;
}

float VRCWater_EvaluateOverheadHullTransmittance(float2 surfXZ, float depthBelow)
{
    float penumbra = 0.16 + 0.085 * max(depthBelow, 0.0);
    float trans = 1.0;
    trans *= VRCWater_EvalSingleHullShadowTrans(surfXZ, penumbra, _UdonVRCWater_ShadowHull0, _UdonVRCWater_ShadowRot0);
    trans *= VRCWater_EvalSingleHullShadowTrans(surfXZ, penumbra, _UdonVRCWater_ShadowHull1, _UdonVRCWater_ShadowRot1);
    trans *= VRCWater_EvalSingleHullShadowTrans(surfXZ, penumbra, _UdonVRCWater_ShadowHull2, _UdonVRCWater_ShadowRot2);
    trans *= VRCWater_EvalSingleHullShadowTrans(surfXZ, penumbra, _UdonVRCWater_ShadowHull3, _UdonVRCWater_ShadowRot3);
    return trans;
}

float3 VRCWater_UnderwaterHash33(float3 p)
{
    p = frac(p * float3(0.1031, 0.1030, 0.0973));
    p += dot(p, p.yxz + 33.33);
    return frac((p.xxy + p.yxx) * p.zyx);
}

// 14-Step IGN-Jittered Exponential Volumetric Underwater Tyndall Curtains (Snell-Aligned + Caustic-Driven)
float3 VRCWater_EvaluateUnderwaterGodRays(
    float2 screenPixelPos,
    float3 camPos,
    float3 rayDir,
    float maxDist,
    float surfaceY,
    float3 sunDir,
    float3 sunCol,
    float3 extinction,
    float godRaysIntensity,
    float godRaysScale,
    float time)
{
    if (godRaysIntensity <= 1e-4 || dot(sunCol, sunCol) == 0.0)
    {
        return float3(0.0, 0.0, 0.0);
    }

    float marchDist = min(maxDist, 14.0);
    if (marchDist <= 0.22)
    {
        return float3(0.0, 0.0, 0.0);
    }

    float3 safeSun = normalize(float3(sunDir.x, max(sunDir.y, 0.32), sunDir.z));
    float3 downRay = refract(-safeSun, float3(0.0, 1.0, 0.0), 0.75);
    if (dot(downRay, downRay) < 0.01)
    {
        downRay = -safeSun;
    }
    float invDownY = 1.0 / max(-downRay.y, 0.28);

    float cosTheta = dot(rayDir, -downRay);
    const float g = 0.60;
    float g2 = g * g;
    float hgDenom = max(1.0 + g2 - 2.0 * g * cosTheta, 0.06);
    float hgPhase = (1.0 - g2) * rsqrt(hgDenom * hgDenom * hgDenom) * 0.25;
    float scatterPhase = 0.24 + saturate(hgPhase) * 1.15;

    float jitter = VRCWater_EvaluateIGN(screenPixelPos);
    const int STEPS = 14;
    const float expK = 4.2;
    float invExpNorm = 1.0 / (expK - 1.0);
    float tStart = 0.20;
    float span = max(marchDist - tStart, 0.05);

    float3 accumRGB = float3(0.0, 0.0, 0.0);
    float prevF = 0.0;
    float sc = max(godRaysScale, 0.15);

    [loop]
    for (int s = 0; s < STEPS; s++)
    {
        float uNext = (float(s) + 1.0) / float(STEPS);
        float nextF = (pow(expK, uNext) - 1.0) * invExpNorm;
        float segLen = (nextF - prevF) * span;
        float d = tStart + lerp(prevF, nextF, jitter) * span;
        prevF = nextF;

        float3 p = camPos + rayDir * d;
        float depthBelow = surfaceY - p.y;
        float subFade = smoothstep(0.0, 0.35, depthBelow);
        if (subFade <= 1e-4)
        {
            continue;
        }

        float sunPathLen = max(depthBelow, 0.01) * invDownY;
        float2 surfXZ = p.xz - downRay.xz * sunPathLen;
        float surfaceFoamShadow = 1.0;

        #if defined(_USE_INTERACTIVE_RIPPLES) && defined(VRCWATER_INTERACTION_INCLUDED)
            float invWin = _UdonVRCWater_FluxArea.w;
            if (invWin > 1e-6 && _UdonVRCWater_FluxTex_TexelSize.z > 32.0)
            {
                float2 fuv = (surfXZ - _UdonVRCWater_FluxArea.xy) * invWin + 0.5;
                if (fuv.x > 0.01 && fuv.x < 0.99 && fuv.y > 0.01 && fuv.y < 0.99)
                {
                    float4 fState = UNITY_SAMPLE_TEX2D_LOD(_UdonVRCWater_FluxTex, fuv, 0.0);
                    bool isScalarPool = (_UdonVRCWater_FluxMode.x > 1.5);
                    float2 flowShift = isScalarPool ? float2(fState.z - fState.x, fState.z) * 2.2 : fState.xy;
                    surfXZ += flowShift * (0.14 * saturate(depthBelow * 0.6));
                    surfaceFoamShadow = 1.0 - saturate(fState.w * 0.68);
                }
            }
        #endif

        // Volumetric dark shadow shafts cast by boats, wooden piers, rafts, crates & surface foam!
        float hullShadowTrans = VRCWater_EvaluateOverheadHullTransmittance(surfXZ, depthBelow) * surfaceFoamShadow;
        if (hullShadowTrans <= 0.01)
        {
            continue;
        }

        float2 q = surfXZ * sc;
        float warpA = VRCWater_ValueNoise2DGrad(q * 0.85 + float2(0.18, -0.14) * time).x;
        float warpB = VRCWater_ValueNoise2DGrad(q * 1.65 + float2(-0.22, 0.19) * time + float2(3.7, 1.9)).x;
        float2 wq = q + float2(warpA - 0.5, warpB - 0.5) * 0.65;

        float rib1 = 1.0 - abs(sin(wq.x * 3.1 + wq.y * 1.2 + time * 0.62));
        float rib2 = 1.0 - abs(sin(wq.x * 1.4 - wq.y * 3.4 - time * 0.54));
        float causticCurtain = pow(saturate(rib1 * rib2), 2.6);

        float skylightBeam = smoothstep(0.28, 0.82, warpA * 0.65 + warpB * 0.35);
        float shaftDensity = skylightBeam * (0.28 + 1.35 * causticCurtain);

        float3 dualTrans = exp(-extinction * (sunPathLen * 0.72 + d * 0.58));
        float nearSoft = smoothstep(0.20, 1.15, d);

        accumRGB += dualTrans * (shaftDensity * hullShadowTrans * nearSoft * subFade * segLen);
    }

    float3 rawRays = sunCol * accumRGB * (0.26 * scatterPhase * godRaysIntensity);
    return rawRays / (1.0 + rawRays * 0.65);
}

// Wave 2 Track 6: World-Space Phase-Locked 3D Suspended Plankton / Marine Dust Motes (Zero Draw Calls, 100% VR SPI Stereo Exact!).
// Evaluates true 3D ray-to-mote closest-point projection inside world-stationary voxels so motes NEVER swim with camera
// translation, exhibit natural close-up optical bokeh + binocular parallax, clip cleanly against walls & water surface,
// and dim realistically inside overhead boat/pier shadow shafts!
float3 VRCWater_EvaluateUnderwaterMarineDust(
    float3 camPos,
    float3 rayDir,
    float  maxDist,
    float  surfaceY,
    float3 sunDir,
    float3 sunCol,
    float3 ambientSH,
    float3 scatterColor,
    float3 extinction,
    float  dustIntensity,
    float  dustScale,
    float  time)
{
    if (dustIntensity <= 1e-4 || maxDist <= 0.32)
    {
        return float3(0.0, 0.0, 0.0);
    }

    float cellSize = clamp(0.68 / max(dustScale, 0.25), 0.22, 1.80);
    float3 driftOffset = float3(0.028, 0.019, -0.023) * time;
    float3 shiftedCam = camPos + driftOffset;

    float3 safeSun = normalize(float3(sunDir.x, max(sunDir.y, 0.32), sunDir.z));
    float3 downRay = refract(-safeSun, float3(0.0, 1.0, 0.0), 0.75);
    if (dot(downRay, downRay) < 0.01) downRay = -safeSun;
    float invDownY = 1.0 / max(-downRay.y, 0.28);

    // Phase-lock ray steps to world planes dot(p, rayDir) = m * stepS -> 0 swimming under camera translation!
    float stepS = cellSize * 0.72;
    float camProj = dot(shiftedCam, rayDir);
    float baseIndex = floor((camProj + 0.30) / stepS);

    float3 dustAccum = float3(0.0, 0.0, 0.0);
    const int SHELLS = 6;

    [unroll]
    for (int k = 0; k < SHELLS; k++)
    {
        float tProbe = (baseIndex + float(k)) * stepS - camProj;
        if (tProbe > 0.25 && tProbe < min(maxDist, 4.60))
        {
            float3 sampleGridPos = shiftedCam + rayDir * tProbe;
            float3 cellIdx = floor(sampleGridPos / cellSize);
            float3 rnd = VRCWater_UnderwaterHash33(cellIdx);

            // Keep ~65% of cells populated and keep mote center inside [0.22..0.78]^3 to prevent voxel-border clipping!
            if (rnd.z > 0.34)
            {
                float3 gentleSwirl = float3(
                    sin(time * 0.75 + rnd.x * 6.283),
                    cos(time * 0.58 + rnd.y * 6.283),
                    sin(time * 0.66 + rnd.z * 6.283)) * (cellSize * 0.06);
                float3 moteWorldPos = (cellIdx + 0.24 + 0.52 * rnd) * cellSize - driftOffset + gentleSwirl;

                float3 toMote = moteWorldPos - camPos;
                float tClosest = dot(toMote, rayDir);
                float depthBelow = surfaceY - moteWorldPos.y;

                if (tClosest > 0.26 && tClosest < (maxDist - 0.04) && depthBelow > 0.05)
                {
                    float3 perp = toMote - rayDir * tClosest;
                    float distSq = dot(perp, perp);

                    // Optical circle-of-confusion: soft macro bokeh disc when <0.75m, crisp sunlit speck at 1.2..3.5m
                    float nearBokeh = 0.0055 * saturate(1.0 - tClosest / 0.85);
                    float moteRadius = (0.0034 + nearBokeh + 0.0014 * tClosest) / max(dustScale, 0.4);
                    float rNormSq = distSq / max(moteRadius * moteRadius, 1e-7);

                    if (rNormSq < 1.0)
                    {
                        float disc = (1.0 - rNormSq) * (1.0 - rNormSq);
                        float distFade = smoothstep(0.26, 0.62, tClosest) * (1.0 - smoothstep(2.80, 4.55, tClosest));
                        float bokehDim = lerp(1.0, 0.32, saturate(nearBokeh * 140.0));

                        float2 surfXZ = moteWorldPos.xz - downRay.xz * (depthBelow * invDownY);
                        float hullTrans = VRCWater_EvaluateOverheadHullTransmittance(surfXZ, depthBelow);
                        float3 sunTrans = exp(-extinction * (depthBelow * invDownY * 0.65 + tClosest * 0.75));

                        float3 moteLight = ambientSH * (scatterColor * 1.4 + 0.18)
                                         + sunCol * sunTrans * hullTrans * 0.85;
                        dustAccum += moteLight * (disc * distFade * bokehDim * (0.55 + 0.45 * rnd.x));
                    }
                }
            }
        }
    }

    float3 rawDust = dustAccum * (0.42 * dustIntensity);
    return rawDust / (1.0 + rawDust * 0.75);
}

// Treat the night control as an indirect-light floor in the medium's tint.
// Dark linear scatter colours would otherwise multiply a small floor back to
// near-black. Cap the gain at 8x so very dark tints still fade smoothly to zero.
float3 VRCWater_UnderwaterAmbient(float3 ambient, float3 lightDir, float3 lightColor, float3 tint)
{
    float peak = max(tint.r, max(tint.g, tint.b));
    float3 floorLight = VRCWater_NightAmbient(lightDir, lightColor) / clamp(peak, 0.125, 1.0);
    return max(ambient, floorLight);
}

float3 VRCWater_EvaluateUnderwaterMediumWithDust(
    float3 backgroundRGB,
    float  travelDist,
    float2 screenPixelPos,
    float3 camPos,
    float3 rayDir,
    float  surfaceY,
    float3 sunDir,
    float3 sunCol,
    float3 ambientSH,
    float3 absorptionColor,
    float  absorptionDensity,
    float3 scatterColor,
    float  scatterIntensity,
    float  godRaysIntensity,
    float  godRaysScale,
    float  dustIntensity,
    float  dustScale,
    float  time)
{
    float safeDist = max(travelDist, 0.0);
    float3 extinction = -log(max(absorptionColor, float3(1e-3, 1e-3, 1e-3))) * max(absorptionDensity, 0.0);
    float3 transmittance = exp(-extinction * safeDist);

    // Smoothly extinguish underwater sun shafts & direct scatter when sun sets below horizon (e.g. 24h CloudSkyLite night)
    float3 effectiveSunCol = sunCol * VRCWater_SunHorizonGate(sunDir);

    float upGlow = 0.65 + 0.35 * saturate(rayDir.y * 0.5 + 0.5);
    float3 scatterLight = (ambientSH + effectiveSunCol * 0.65) * scatterColor * (max(scatterIntensity, 0.0) * upGlow);

    float3 godRays = VRCWater_EvaluateUnderwaterGodRays(
        screenPixelPos, camPos, rayDir, safeDist, surfaceY,
        sunDir, effectiveSunCol, extinction, godRaysIntensity, godRaysScale, time);

    float3 marineDust = VRCWater_EvaluateUnderwaterMarineDust(
        camPos, rayDir, safeDist, surfaceY, sunDir, effectiveSunCol, ambientSH,
        scatterColor, extinction, dustIntensity, dustScale, time);

    return backgroundRGB * transmittance + scatterLight * (1.0 - transmittance) + godRays + marineDust;
}

// Single Source of Truth for Underwater Medium Attenuation + Volume In-Scatter + God Rays.
// Calling this in BOTH VRCWater_Surface Pass 2 (with exact waterEyeDepth) and
// VRCWater_UnderwaterOverlay Pass 2 (with exact sceneEyeDepth) guarantees 0.000 discontinuity!
float3 VRCWater_EvaluateUnderwaterMedium(
    float3 backgroundRGB,
    float  travelDist,
    float2 screenPixelPos,
    float3 camPos,
    float3 rayDir,
    float  surfaceY,
    float3 sunDir,
    float3 sunCol,
    float3 ambientSH,
    float3 absorptionColor,
    float  absorptionDensity,
    float3 scatterColor,
    float  scatterIntensity,
    float  godRaysIntensity,
    float  godRaysScale,
    float  time)
{
    return VRCWater_EvaluateUnderwaterMediumWithDust(
        backgroundRGB, travelDist, screenPixelPos, camPos, rayDir, surfaceY,
        sunDir, sunCol, ambientSH, absorptionColor, absorptionDensity,
        scatterColor, scatterIntensity, godRaysIntensity, godRaysScale,
        0.0, 1.0, time);
}

// Unified Oceanology-Inspired GoPro-Dome Glass-Refracting Waterline Meniscus Profile (centered at signedBelowNear == 0).
// Evaluated identically across Stencil 128 (Front), Stencil 64 (Back), and Stencil 0 (Open) ->
// ONE continuous curved optical meniscus band with liquid refraction fill, TIR underside crease & bright upper sky lip!
struct VRCWaterDomeMeniscusSample
{
    float bandMask;     // 0 outside lens lip, smooth bell peaking at 1.0 on signedBelowNear == 0
    float uvShiftY;     // Vertical glass-lens capillary refraction bend
    float waterFill;    // Translucent liquid meniscus glass-contact tint sealing any sub-mm mesh raster edge
    float darkBelly;    // Thin dark TIR refraction crease along lower half of meniscus
    float specRim;      // Crisp bright skylight & sun lip on upper concave half
};

VRCWaterDomeMeniscusSample VRCWater_EvaluateDomeMeniscus(
    float signedBelowNear,
    float nearPlaneHalfH,
    float thicknessScale,
    float screenX,
    float time)
{
    VRCWaterDomeMeniscusSample m = (VRCWaterDomeMeniscusSample)0;
    float halfBand = max(nearPlaneHalfH * clamp(thicknessScale * 1.15, 0.006, 0.048), 1e-5);
    // Subtle organic surface-tension undulation along the lens glass (~1mm)
    float capillaryRipple = (sin(screenX * 19.0 + time * 1.9) * 0.6 + cos(screenX * 37.0 - time * 2.4) * 0.4)
                          * (halfBand * 0.12);
    float u = (signedBelowNear + capillaryRipple) / halfBand;
    if (abs(u) >= 1.0)
    {
        return m;
    }

    float c = cos(u * 1.5707963);
    float bell = c * c;
    m.bandMask = bell;
    // Concave capillary lens refracts air & water organically across the meniscus contact thickness
    m.uvShiftY  = -0.0115 * sin(u * 3.14159265) * bell;
    // Translucent liquid contact body centered on the waterline (explicit squaring for cross-API GLSL/Vulkan safety)
    float dFill  = (u - 0.04) / 0.46;
    float dBelly = (u - 0.20) / 0.34;
    float dRim   = (u + 0.36) / 0.25;
    m.waterFill = exp(-(dFill * dFill)) * 0.42 * bell;
    // Lower TIR refraction crease (u ~ +0.20) + upper translucent concave sky highlight lip (u ~ -0.36)
    m.darkBelly = exp(-(dBelly * dBelly)) * 0.48 * bell;
    m.specRim   = exp(-(dRim * dRim)) * 0.62 * bell;
    return m;
}

#endif // VRCWATER_UNDERWATER_MEDIUM_INCLUDED
