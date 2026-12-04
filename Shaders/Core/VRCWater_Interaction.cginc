#ifndef VRCWATER_INTERACTION_INCLUDED
#define VRCWATER_INTERACTION_INCLUDED

#include "VRCWater_Common.cginc"

// -----------------------------------------------------------------------------
// Fluid-Flux Style Shallow-Water Surface Coupling:
// Reads Coupled SWE State _UdonVRCWater_FluxTex = (velX, velZ, height, foam)
// Optional Tier 2 Dual-Cascade outer layer _UdonVRCWater_OuterFluxTex
// - 3D Choppiness Vertex Displacement (horizontal crest pull + vertical height)
// - Unclamped 3x3 Sobel Isotropic Heightfield Normal Reconstruction
// - Velocity-Aligned Anisotropic Cellular Lace Bubble Foam
// -----------------------------------------------------------------------------

UNITY_DECLARE_TEX2D(_FluxFoamTex);
float _FoamLaceScale;

#if defined(_USE_INTERACTIVE_RIPPLES)
    UNITY_DECLARE_TEX2D(_UdonVRCWater_FluxTex);
    float4 _UdonVRCWater_FluxTex_TexelSize;
    float4 _UdonVRCWater_FluxArea; // xy = centerXZ, z = windowSize (m), w = invWindowSize

    // Share Bilinear/Clamp sampler with _UdonVRCWater_FluxTex (keeps DX11 SamplerState count well under 16!)
    UNITY_DECLARE_TEX2D_NOSAMPLER(_UdonVRCWater_OuterFluxTex);
    float4 _UdonVRCWater_OuterFluxTex_TexelSize;
    float4 _UdonVRCWater_OuterFluxArea; // xy = centerXZ, z = outerWindowSize (m), w = invOuterWindowSize
    float4 _UdonVRCWater_FluxMode;      // x = mode (0=Single SWE, 1=Dual SWE, 2=Pool Hugo-Elias Scalar), y = qualityTier, z = blendWidthFrac, w = simRes

    float _RippleVertexHeight;
    float _InteractChoppiness;
    float _RippleNormalStrength;
    float _RippleFoamStrength;
    half4 _RippleFoamColor;
#endif

// Shared tileable cellular Voronoi foam lace texture sampler (used by wake, shoreline & ocean foam)
float VRCWater_SampleFoamLaceTex(float2 uv)
{
    return UNITY_SAMPLE_TEX2D(_FluxFoamTex, uv).r;
}

float VRCWater_SampleFoamLaceTexLOD(float2 uv, float mip)
{
    return UNITY_SAMPLE_TEX2D_LOD(_FluxFoamTex, uv, mip).r;
}

struct VRCWaterInteractionSample
{
    float3 displacementXYZ; // 3D Choppiness + Height world vertex offset
    float2 velocityXZ;      // Live horizontal water flow velocity (m/s)
    float2 slopeXZ;         // 3x3 Sobel physical surface gradient (dh/dx, dh/dz)
    float curvature;        // Smooth convex crest focus [0, 1]
    float foamMask;         // Cellular lacy bubble foam mask [0, 1]
    float foamRoughness;    // Extra surface roughness on aerated bubble crests
    float windowWeight;     // Smooth window falloff [0, 1]
};

// Smooth connected aerated froth pattern (avoids isolated salt-and-pepper grain specks!)
float VRCWater_ProceduralBubbleLace(float2 p)
{
    float n1 = VRCWater_ValueNoise2DGrad(p * 1.85).x;
    float n2 = VRCWater_ValueNoise2DGrad(p * 3.90 + float2(4.7, 2.3)).x;
    float ridge1 = saturate(1.0 - abs(n1 * 2.0 - 1.0));
    float ridge2 = saturate(1.0 - abs(n2 * 2.0 - 1.0));
    return saturate(smoothstep(0.28, 0.92, ridge1) * 0.64 + smoothstep(0.32, 0.95, ridge2) * 0.36);
}

#if defined(_USE_INTERACTIVE_RIPPLES)
// SilVR two-frame temporal average: 0.5 * (hCurr + hPrev) completely eliminates odd-even frame strobing
// in Pool Hugo-Elias Scalar Wave mode while leaving Lake/Ocean Coupled SWE (state.z) 100% untouched!
float VRCWater_ExtractFluxHeight(float4 state, bool isScalarPool)
{
    return isScalarPool ? (0.5 * (state.z + state.x)) : state.z;
}

VRCWaterInteractionSample VRCWater_BuildVertexSample(
    float4 c,
    float hL,
    float hR,
    float hD,
    float hU,
    float stepUVx,
    float winSize,
    bool isScalarPool)
{
    VRCWaterInteractionSample s = (VRCWaterInteractionSample)0;
    float hC = VRCWater_ExtractFluxHeight(c, isScalarPool);
    float worldSpan = max(stepUVx * winSize * 2.0, 1e-4);
    float2 gradXZ = float2(hR - hL, hU - hD) / worldSpan;

    // Physical 3D crest pinch: gentle <= 2.2cm in Pool scalar mode for crisp close-up liquid volume, <= 4.5cm in SWE mode
    float chopScale = isScalarPool ? (_InteractChoppiness * _RippleVertexHeight * 0.55) : (_InteractChoppiness * _RippleVertexHeight);
    float chopCap = isScalarPool ? 0.022 : 0.045;
    float2 rawChop = -gradXZ * chopScale;
    float chopLen = length(rawChop);
    float2 horizChop = (chopLen > 1e-5)
        ? rawChop * ((chopCap * chopLen / (chopLen + chopCap)) / chopLen)
        : float2(0.0, 0.0);

    float vertY = hC * _RippleVertexHeight;
    s.displacementXYZ = float3(horizChop.x, vertY, horizChop.y);
    s.velocityXZ = isScalarPool ? float2(0.0, 0.0) : c.xy;
    s.windowWeight = 1.0;
    return s;
}

void VRCWater_BuildLayerFragment(
    float4 c,
    float hTL, float hTC, float hTR,
    float hML,            float hMR,
    float hBL, float hBC, float hBR,
    float ox,
    float winSize,
    bool isScalarPool,
    out float outDispY,
    out float2 outVel,
    out float2 outSlope,
    out float outConvex,
    out float outRawFoam)
{
    float hC = VRCWater_ExtractFluxHeight(c, isScalarPool);
    float denom = max(8.0 * ox * winSize, 1e-4);
    float sobelX = ((hTR + 2.0 * hMR + hBR) - (hTL + 2.0 * hML + hBL)) / denom;
    float sobelZ = ((hTL + 2.0 * hTC + hTR) - (hBL + 2.0 * hBC + hBR)) / denom;

    float heightScale = max(_RippleVertexHeight, 0.5);
    float slopeBoost = isScalarPool ? 1.58 : 1.42;
    float2 scaledSlope = float2(sobelX, sobelZ) * (heightScale * _RippleNormalStrength * slopeBoost);
    float slopeLen = length(scaledSlope);
    if (slopeLen > 1e-5)
    {
        float maxSlope = isScalarPool ? 0.62 : 0.56;
        scaledSlope *= (maxSlope * (slopeLen / (slopeLen + maxSlope))) / slopeLen;
    }

    float avgRing = 0.15 * (hTC + hBC + hML + hMR) + 0.10 * (hTL + hTR + hBL + hBR);
    // Signed wave-lens curvature in [-1, +1]: >0 on convex wave crests (focuses sunlight), <0 in concave troughs (casts dark halo)!
    float signedCurv = clamp((hC - avgRing) * 28.0, -1.0, 1.0);

    // Delicate translucent contact micro-foam collar & bow froth (0.00 when resting, airy lacy veins when swimming/diving!)
    float rawFoam = isScalarPool
        ? min(saturate((max(c.w - 0.035, 0.0) * 0.95 + max(signedCurv - 0.40, 0.0) * 0.20) * _RippleFoamStrength), 0.50)
        : min(saturate((max(c.w - 0.065, 0.0) * 0.85 + max(signedCurv - 0.34, 0.0) * 0.22) * _RippleFoamStrength), 0.50);

    outDispY = hC * _RippleVertexHeight;
    outVel = isScalarPool ? float2(0.0, 0.0) : c.xy;
    outSlope = scaledSlope;
    outConvex = signedCurv;
    outRawFoam = rawFoam;
}
#endif

VRCWaterInteractionSample VRCWater_SampleInteractionVertex(float3 worldPos)
{
    VRCWaterInteractionSample s = (VRCWaterInteractionSample)0;
    s.displacementXYZ = float3(0.0, 0.0, 0.0);
    s.velocityXZ = float2(0.0, 0.0);
    s.slopeXZ = float2(0.0, 0.0);
    s.curvature = 0.0;
    s.foamMask = 0.0;
    s.foamRoughness = 0.0;
    s.windowWeight = 0.0;

    #if defined(_USE_INTERACTIVE_RIPPLES)
        float innerW = 0.0;
        VRCWaterInteractionSample innerSample = (VRCWaterInteractionSample)0;

        bool hasInner = (_UdonVRCWater_FluxArea.w > 1e-6)
                     && (_UdonVRCWater_FluxArea.z > 1e-4)
                     && (_UdonVRCWater_FluxTex_TexelSize.z > 32.0);
        if (hasInner)
        {
            float2 uv = (worldPos.xz - _UdonVRCWater_FluxArea.xy) * _UdonVRCWater_FluxArea.w + 0.5;
            if (uv.x > 0.0 && uv.x < 1.0 && uv.y > 0.0 && uv.y < 1.0)
            {
                float2 edge = min(uv, 1.0 - uv);
                float blendFrac = (_UdonVRCWater_FluxMode.z > 0.005)
                    ? clamp(_UdonVRCWater_FluxMode.z, 0.02, 0.25)
                    : 0.07;
                innerW = smoothstep(0.0, blendFrac, min(edge.x, edge.y));

                float2 texel = _UdonVRCWater_FluxTex_TexelSize.xy;
                if (texel.x <= 1e-6) texel = float2(1.0 / 512.0, 1.0 / 512.0);
                bool isScalarPool = (_UdonVRCWater_FluxMode.x > 1.5);

                float4 c = UNITY_SAMPLE_TEX2D_LOD(_UdonVRCWater_FluxTex, uv, 0.0);
                float hL = VRCWater_ExtractFluxHeight(UNITY_SAMPLE_TEX2D_LOD(_UdonVRCWater_FluxTex, uv + float2(-texel.x, 0.0), 0.0), isScalarPool);
                float hR = VRCWater_ExtractFluxHeight(UNITY_SAMPLE_TEX2D_LOD(_UdonVRCWater_FluxTex, uv + float2( texel.x, 0.0), 0.0), isScalarPool);
                float hD = VRCWater_ExtractFluxHeight(UNITY_SAMPLE_TEX2D_LOD(_UdonVRCWater_FluxTex, uv + float2(0.0, -texel.y), 0.0), isScalarPool);
                float hU = VRCWater_ExtractFluxHeight(UNITY_SAMPLE_TEX2D_LOD(_UdonVRCWater_FluxTex, uv + float2(0.0,  texel.y), 0.0), isScalarPool);

                innerSample = VRCWater_BuildVertexSample(c, hL, hR, hD, hU, texel.x, _UdonVRCWater_FluxArea.z, isScalarPool);
            }
        }

        float outerW = 0.0;
        VRCWaterInteractionSample outerSample = (VRCWaterInteractionSample)0;
        bool hasOuter = (_UdonVRCWater_OuterFluxArea.z > 0.001)
                     && (_UdonVRCWater_OuterFluxArea.w > 1e-6)
                     && (_UdonVRCWater_OuterFluxTex_TexelSize.z > 32.0);
        if (hasOuter && innerW < 0.999)
        {
            float2 oUV = (worldPos.xz - _UdonVRCWater_OuterFluxArea.xy) * _UdonVRCWater_OuterFluxArea.w + 0.5;
            if (oUV.x > 0.0 && oUV.x < 1.0 && oUV.y > 0.0 && oUV.y < 1.0)
            {
                float2 oEdge = min(oUV, 1.0 - oUV);
                outerW = smoothstep(0.0, 0.07, min(oEdge.x, oEdge.y));

                float2 oTexel = _UdonVRCWater_OuterFluxTex_TexelSize.xy;
                if (oTexel.x <= 1e-6) oTexel = float2(1.0 / 512.0, 1.0 / 512.0);

                float4 oc = UNITY_SAMPLE_TEX2D_SAMPLER_LOD(_UdonVRCWater_OuterFluxTex, _UdonVRCWater_FluxTex, oUV, 0.0);
                float ohL = UNITY_SAMPLE_TEX2D_SAMPLER_LOD(_UdonVRCWater_OuterFluxTex, _UdonVRCWater_FluxTex, oUV + float2(-oTexel.x, 0.0), 0.0).z;
                float ohR = UNITY_SAMPLE_TEX2D_SAMPLER_LOD(_UdonVRCWater_OuterFluxTex, _UdonVRCWater_FluxTex, oUV + float2( oTexel.x, 0.0), 0.0).z;
                float ohD = UNITY_SAMPLE_TEX2D_SAMPLER_LOD(_UdonVRCWater_OuterFluxTex, _UdonVRCWater_FluxTex, oUV + float2(0.0, -oTexel.y), 0.0).z;
                float ohU = UNITY_SAMPLE_TEX2D_SAMPLER_LOD(_UdonVRCWater_OuterFluxTex, _UdonVRCWater_FluxTex, oUV + float2(0.0,  oTexel.y), 0.0).z;

                outerSample = VRCWater_BuildVertexSample(oc, ohL, ohR, ohD, ohU, oTexel.x, _UdonVRCWater_OuterFluxArea.z, false);
            }
        }

        if (outerW > 1e-4)
        {
            s.displacementXYZ = lerp(outerSample.displacementXYZ * outerW, innerSample.displacementXYZ, innerW);
            s.velocityXZ = lerp(outerSample.velocityXZ * outerW, innerSample.velocityXZ, innerW);
            s.windowWeight = max(innerW, outerW);
        }
        else
        {
            s.displacementXYZ = innerSample.displacementXYZ * innerW;
            s.velocityXZ = innerSample.velocityXZ * innerW;
            s.windowWeight = innerW;
        }
    #endif

    return s;
}

VRCWaterInteractionSample VRCWater_SampleInteractionFragmentEx(float3 worldPos, bool evalFoam)
{
    VRCWaterInteractionSample s = (VRCWaterInteractionSample)0;
    s.displacementXYZ = float3(0.0, 0.0, 0.0);
    s.velocityXZ = float2(0.0, 0.0);
    s.slopeXZ = float2(0.0, 0.0);
    s.curvature = 0.0;
    s.foamMask = 0.0;
    s.foamRoughness = 0.0;
    s.windowWeight = 0.0;

    #if defined(_USE_INTERACTIVE_RIPPLES)
        float innerW = 0.0;
        float innerDispY = 0.0;
        float2 innerVel = float2(0.0, 0.0);
        float2 innerSlope = float2(0.0, 0.0);
        float innerConvex = 0.0;
        float innerRawFoam = 0.0;

        bool hasInner = (_UdonVRCWater_FluxArea.w > 1e-6)
                     && (_UdonVRCWater_FluxArea.z > 1e-4)
                     && (_UdonVRCWater_FluxTex_TexelSize.z > 32.0);
        if (hasInner)
        {
            float2 uv = (worldPos.xz - _UdonVRCWater_FluxArea.xy) * _UdonVRCWater_FluxArea.w + 0.5;
            if (uv.x > 0.0 && uv.x < 1.0 && uv.y > 0.0 && uv.y < 1.0)
            {
                float2 edge = min(uv, 1.0 - uv);
                float blendFrac = (_UdonVRCWater_FluxMode.z > 0.005)
                    ? clamp(_UdonVRCWater_FluxMode.z, 0.02, 0.25)
                    : 0.07;
                innerW = smoothstep(0.0, blendFrac, min(edge.x, edge.y));

                float2 texel = _UdonVRCWater_FluxTex_TexelSize.xy;
                if (texel.x <= 1e-6) texel = float2(1.0 / 512.0, 1.0 / 512.0);
                bool isScalarPool = (_UdonVRCWater_FluxMode.x > 1.5);
                // SilVR Pool mode: crisp yet liquid-glass Sobel over two-frame averaged heights; SWE mode: broad optical filter
                float sobelMul = isScalarPool ? 1.25 : ((_UdonVRCWater_FluxMode.y >= 0.5) ? 1.55 : 1.75);
                float2 o = texel * sobelMul;

                float4 c  = UNITY_SAMPLE_TEX2D_LOD(_UdonVRCWater_FluxTex, uv, 0.0);
                float hTL = VRCWater_ExtractFluxHeight(UNITY_SAMPLE_TEX2D_LOD(_UdonVRCWater_FluxTex, uv + float2(-o.x,  o.y), 0.0), isScalarPool);
                float hTC = VRCWater_ExtractFluxHeight(UNITY_SAMPLE_TEX2D_LOD(_UdonVRCWater_FluxTex, uv + float2( 0.0,  o.y), 0.0), isScalarPool);
                float hTR = VRCWater_ExtractFluxHeight(UNITY_SAMPLE_TEX2D_LOD(_UdonVRCWater_FluxTex, uv + float2( o.x,  o.y), 0.0), isScalarPool);
                float hML = VRCWater_ExtractFluxHeight(UNITY_SAMPLE_TEX2D_LOD(_UdonVRCWater_FluxTex, uv + float2(-o.x,  0.0), 0.0), isScalarPool);
                float hMR = VRCWater_ExtractFluxHeight(UNITY_SAMPLE_TEX2D_LOD(_UdonVRCWater_FluxTex, uv + float2( o.x,  0.0), 0.0), isScalarPool);
                float hBL = VRCWater_ExtractFluxHeight(UNITY_SAMPLE_TEX2D_LOD(_UdonVRCWater_FluxTex, uv + float2(-o.x, -o.y), 0.0), isScalarPool);
                float hBC = VRCWater_ExtractFluxHeight(UNITY_SAMPLE_TEX2D_LOD(_UdonVRCWater_FluxTex, uv + float2( 0.0, -o.y), 0.0), isScalarPool);
                float hBR = VRCWater_ExtractFluxHeight(UNITY_SAMPLE_TEX2D_LOD(_UdonVRCWater_FluxTex, uv + float2( o.x, -o.y), 0.0), isScalarPool);

                VRCWater_BuildLayerFragment(
                    c, hTL, hTC, hTR, hML, hMR, hBL, hBC, hBR, o.x, _UdonVRCWater_FluxArea.z, isScalarPool,
                    innerDispY, innerVel, innerSlope, innerConvex, innerRawFoam);
            }
        }

        float outerW = 0.0;
        float outerDispY = 0.0;
        float2 outerVel = float2(0.0, 0.0);
        float2 outerSlope = float2(0.0, 0.0);
        float outerConvex = 0.0;
        float outerRawFoam = 0.0;

        bool hasOuter = (_UdonVRCWater_OuterFluxArea.z > 0.001)
                     && (_UdonVRCWater_OuterFluxArea.w > 1e-6)
                     && (_UdonVRCWater_OuterFluxTex_TexelSize.z > 32.0);
        if (hasOuter && innerW < 0.999)
        {
            float2 oUV = (worldPos.xz - _UdonVRCWater_OuterFluxArea.xy) * _UdonVRCWater_OuterFluxArea.w + 0.5;
            if (oUV.x > 0.0 && oUV.x < 1.0 && oUV.y > 0.0 && oUV.y < 1.0)
            {
                float2 oEdge = min(oUV, 1.0 - oUV);
                outerW = smoothstep(0.0, 0.07, min(oEdge.x, oEdge.y));

                float2 oTexel = _UdonVRCWater_OuterFluxTex_TexelSize.xy;
                if (oTexel.x <= 1e-6) oTexel = float2(1.0 / 512.0, 1.0 / 512.0);
                float2 oo = oTexel * 1.05;

                float4 oc  = UNITY_SAMPLE_TEX2D_SAMPLER_LOD(_UdonVRCWater_OuterFluxTex, _UdonVRCWater_FluxTex, oUV, 0.0);
                float ohTL = UNITY_SAMPLE_TEX2D_SAMPLER_LOD(_UdonVRCWater_OuterFluxTex, _UdonVRCWater_FluxTex, oUV + float2(-oo.x,  oo.y), 0.0).z;
                float ohTC = UNITY_SAMPLE_TEX2D_SAMPLER_LOD(_UdonVRCWater_OuterFluxTex, _UdonVRCWater_FluxTex, oUV + float2(  0.0,  oo.y), 0.0).z;
                float ohTR = UNITY_SAMPLE_TEX2D_SAMPLER_LOD(_UdonVRCWater_OuterFluxTex, _UdonVRCWater_FluxTex, oUV + float2( oo.x,  oo.y), 0.0).z;
                float ohML = UNITY_SAMPLE_TEX2D_SAMPLER_LOD(_UdonVRCWater_OuterFluxTex, _UdonVRCWater_FluxTex, oUV + float2(-oo.x,   0.0), 0.0).z;
                float ohMR = UNITY_SAMPLE_TEX2D_SAMPLER_LOD(_UdonVRCWater_OuterFluxTex, _UdonVRCWater_FluxTex, oUV + float2( oo.x,   0.0), 0.0).z;
                float ohBL = UNITY_SAMPLE_TEX2D_SAMPLER_LOD(_UdonVRCWater_OuterFluxTex, _UdonVRCWater_FluxTex, oUV + float2(-oo.x, -oo.y), 0.0).z;
                float ohBC = UNITY_SAMPLE_TEX2D_SAMPLER_LOD(_UdonVRCWater_OuterFluxTex, _UdonVRCWater_FluxTex, oUV + float2(  0.0, -oo.y), 0.0).z;
                float ohBR = UNITY_SAMPLE_TEX2D_SAMPLER_LOD(_UdonVRCWater_OuterFluxTex, _UdonVRCWater_FluxTex, oUV + float2( oo.x, -oo.y), 0.0).z;

                VRCWater_BuildLayerFragment(
                    oc, ohTL, ohTC, ohTR, ohML, ohMR, ohBL, ohBC, ohBR, oo.x, _UdonVRCWater_OuterFluxArea.z, false,
                    outerDispY, outerVel, outerSlope, outerConvex, outerRawFoam);
            }
        }

        float w = max(innerW, outerW);
        if (w > 1e-4)
        {
            float dispY;
            float2 vel;
            float2 scaledSlope;
            float convex;
            float rawFoamDensity;

            if (outerW > 1e-4)
            {
                dispY = lerp(outerDispY * outerW, innerDispY, innerW);
                vel = lerp(outerVel * outerW, innerVel, innerW);
                scaledSlope = lerp(outerSlope * outerW, innerSlope, innerW);
                convex = lerp(outerConvex * outerW, innerConvex, innerW);
                rawFoamDensity = lerp(outerRawFoam * outerW, innerRawFoam, innerW);
            }
            else
            {
                dispY = innerDispY * innerW;
                vel = innerVel * innerW;
                scaledSlope = innerSlope * innerW;
                convex = innerConvex * innerW;
                rawFoamDensity = innerRawFoam * innerW;
            }

            float camDist = length(worldPos - _WorldSpaceCameraPos);
            float speedMag = length(vel);

            // Flow-Advected Delicate Aerated Pool Froth (rides the real 3D waves — zero flat white doily stickers!)
            bool isScalarPoolFrag = (_UdonVRCWater_FluxMode.x > 1.5);
            float foamGate = isScalarPoolFrag ? 0.025 : 0.040;
            float lacyFoam = 0.0;
            if (evalFoam && rawFoamDensity > foamGate)
            {
                float phase0 = frac(_Time.y * 0.34);
                float phase1 = frac(_Time.y * 0.34 + 0.5);
                float blendP = abs(phase0 * 2.0 - 1.0);

                float fScale = max(_FoamLaceScale, 0.25) * 0.74;
                float2 baseP = worldPos.xz * fScale;

                float2 flowDir = (speedMag > 1e-4) ? (vel / speedMag) : float2(1.0, 0.0);
                float2 flowPerp = float2(-flowDir.y, flowDir.x);
                float streakAmt = smoothstep(0.12, 2.00, speedMag);
                float alongCompress = 1.0 / (1.0 + streakAmt * 1.15);

                float2 pA = baseP - vel * (phase0 * 0.65);
                float2 pB = baseP * 1.12 + float2(3.1, 1.7) - vel * (phase1 * 0.65);
                float2 uv0 = float2(dot(pA, flowDir) * alongCompress, dot(pA, flowPerp));
                float2 uv1 = float2(dot(pB, flowDir) * alongCompress, dot(pB, flowPerp));

                float foamMip = clamp(log2(max(camDist * 0.22, 1.0)), 0.5, 3.0);
                float tex0 = UNITY_SAMPLE_TEX2D_LOD(_FluxFoamTex, uv0 * 0.38, foamMip).r;
                float tex1 = UNITY_SAMPLE_TEX2D_LOD(_FluxFoamTex, uv1 * 0.38, foamMip).r;
                float proc0 = VRCWater_ProceduralBubbleLace(uv0);
                float proc1 = VRCWater_ProceduralBubbleLace(uv1);

                float texLace = lerp(tex0, tex1, blendP);
                float procLace = lerp(proc0, proc1, blendP);
                float bubbleField = saturate(texLace * 0.62 + procLace * 0.42);

                float erodeBase = isScalarPoolFrag
                    ? (1.0 - rawFoamDensity * 1.15) * 0.56
                    : (1.0 - rawFoamDensity * 0.78) * 0.76;
                float erodeSpan = isScalarPoolFrag ? 0.26 : 0.28;
                lacyFoam = smoothstep(erodeBase, erodeBase + erodeSpan, bubbleField) * smoothstep(foamGate, 0.24, rawFoamDensity) * (isScalarPoolFrag ? 0.72 : 0.76);
            }
            else if (!evalFoam)
            {
                // Fast approximate foam mask for ForwardAdd specular attenuation (0 extra texture/noise cost!)
                lacyFoam = saturate(rawFoamDensity * 0.85);
            }

            s.displacementXYZ = float3(0.0, dispY, 0.0);
            s.velocityXZ = vel;
            s.slopeXZ = scaledSlope;
            s.curvature = convex;
            s.foamMask = lacyFoam;
            s.foamRoughness = lacyFoam * 0.35;
            s.windowWeight = w;
        }
    #endif

    return s;
}

// Lightweight 5-Tap Sun-Entry Wave-Lens Sampler for Floor Caustics (Fluid-Flux MF_CausticsInteraction + MF_CausticsFoamShadow):
// Evaluates interactive 3D water slope, signed convex/concave thin-lens focusing, and overhead foam shadow
// at the EXACT sun-entry point surfXZ above the lakebed/pool floor (0.0mm camera-angle parallax error on ground!)
void VRCWater_SampleCausticWaveLensAtSunEntry(
    float2 surfXZ,
    out float2 outSunSlopeXZ,
    out float  outSignedLensCurv,
    out float  outFoamShadow)
{
    outSunSlopeXZ = float2(0.0, 0.0);
    outSignedLensCurv = 0.0;
    outFoamShadow = 0.0;

    #if defined(_USE_INTERACTIVE_RIPPLES)
        bool hasInner = (_UdonVRCWater_FluxArea.w > 1e-6)
                     && (_UdonVRCWater_FluxArea.z > 1e-4)
                     && (_UdonVRCWater_FluxTex_TexelSize.z > 32.0);
        if (hasInner)
        {
            float2 uv = (surfXZ - _UdonVRCWater_FluxArea.xy) * _UdonVRCWater_FluxArea.w + 0.5;
            if (uv.x > 0.01 && uv.x < 0.99 && uv.y > 0.01 && uv.y < 0.99)
            {
                float2 edge = min(uv, 1.0 - uv);
                float w = smoothstep(0.01, 0.08, min(edge.x, edge.y));
                float2 texel = _UdonVRCWater_FluxTex_TexelSize.xy;
                if (texel.x <= 1e-6) texel = float2(1.0 / 512.0, 1.0 / 512.0);
                float2 stepUV = texel * 2.1;
                bool isScalarPool = (_UdonVRCWater_FluxMode.x > 1.5);

                float4 c  = UNITY_SAMPLE_TEX2D_LOD(_UdonVRCWater_FluxTex, uv, 0.0);
                float hC = VRCWater_ExtractFluxHeight(c, isScalarPool);
                float hL = VRCWater_ExtractFluxHeight(UNITY_SAMPLE_TEX2D_LOD(_UdonVRCWater_FluxTex, uv + float2(-stepUV.x, 0.0), 0.0), isScalarPool);
                float hR = VRCWater_ExtractFluxHeight(UNITY_SAMPLE_TEX2D_LOD(_UdonVRCWater_FluxTex, uv + float2( stepUV.x, 0.0), 0.0), isScalarPool);
                float hD = VRCWater_ExtractFluxHeight(UNITY_SAMPLE_TEX2D_LOD(_UdonVRCWater_FluxTex, uv + float2(0.0, -stepUV.y), 0.0), isScalarPool);
                float hU = VRCWater_ExtractFluxHeight(UNITY_SAMPLE_TEX2D_LOD(_UdonVRCWater_FluxTex, uv + float2(0.0,  stepUV.y), 0.0), isScalarPool);

                float spanM = max(2.0 * stepUV.x * _UdonVRCWater_FluxArea.z, 1e-3);
                float hScale = max(_RippleVertexHeight, 0.5);
                outSunSlopeXZ = (float2(hR - hL, hU - hD) / spanM) * (hScale * _RippleNormalStrength) * w;
                float avg4 = 0.25 * (hL + hR + hD + hU);
                outSignedLensCurv = clamp((hC - avg4) * 38.0 * hScale, -1.0, 1.0) * w;
                outFoamShadow = saturate((c.w - 0.03) * 1.10) * w;
            }
        }
    #endif
}

#endif // VRCWATER_INTERACTION_INCLUDED
