#ifndef VRCWATER_COMMON_INCLUDED
#define VRCWATER_COMMON_INCLUDED

#include "UnityCG.cginc"

// -----------------------------------------------------------------------------
// VR Single Pass Instanced (SPI) safe depth & GrabPass declarations
// -----------------------------------------------------------------------------
// Use an explicit texture object for GetDimensions. In single-pass instanced
// rendering Unity's depth macros already declare an array and select the eye.
#if defined(UNITY_SEPARATE_TEXTURE_SAMPLER) && !defined(UNITY_STEREO_INSTANCING_ENABLED) && !defined(UNITY_STEREO_MULTIVIEW_ENABLED)
    UNITY_DECLARE_TEX2D(_CameraDepthTexture);
    #define VRCWATER_SAMPLE_DEPTH(uv) UNITY_SAMPLE_TEX2D(_CameraDepthTexture, uv).r
#else
    UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
    #define VRCWATER_SAMPLE_DEPTH(uv) SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, uv)
#endif
#if !defined(UNITY_SEPARATE_TEXTURE_SAMPLER)
    float4 _CameraDepthTexture_TexelSize;
#endif

UNITY_DECLARE_SCREENSPACE_TEXTURE(_VRCWaterGrabTex);
float4 _VRCWaterGrabTex_TexelSize;

#ifndef UNITY_SPECCUBE_LOD_STEPS
    #define UNITY_SPECCUBE_LOD_STEPS 6
#endif

// -----------------------------------------------------------------------------
// Depth sampling & linear eye-depth conversion (Perspective + Ortho + VR SPI)
// -----------------------------------------------------------------------------
float VRCWater_RawDepthToLinearEyeDepth(float rawDepth)
{
    // Handle orthographic cameras safely when needed
    if (unity_OrthoParams.w > 0.5)
    {
        #if defined(UNITY_REVERSED_Z)
            rawDepth = 1.0 - rawDepth;
        #endif
        return lerp(_ProjectionParams.y, _ProjectionParams.z, rawDepth);
    }
    return LinearEyeDepth(rawDepth);
}

// Both clip endpoints are unusable as measured scene distances. In particular,
// white is the near plane on reversed Z, not a hit a few cm from the headset.
// Do not discard small *metric* distances: real hands can be very close.
bool VRCWater_IsSkyOrMissingRawDepth(float rawDepth)
{
    // With shadows gone Unity can bind a 16x16 grey texture while reporting
    // the previous camera dimensions in _TexelSize. Its grey is a valid depth
    // value for real foreground objects, so test the bound resource instead.
    #if defined(UNITY_SEPARATE_TEXTURE_SAMPLER)
        uint width, height;
        #if defined(UNITY_STEREO_INSTANCING_ENABLED) || defined(UNITY_STEREO_MULTIVIEW_ENABLED)
            uint layers;
            _CameraDepthTexture.GetDimensions(width, height, layers);
        #else
            _CameraDepthTexture.GetDimensions(width, height);
        #endif
        bool placeholder = max(width, height) <= 16u;
    #else
        float extent = max(_CameraDepthTexture_TexelSize.z, _CameraDepthTexture_TexelSize.w);
        bool placeholder = extent > 0.0 && extent <= 16.0;
    #endif
    return placeholder || !(rawDepth > 1e-6 && rawDepth < (1.0 - 1e-6));
}

float VRCWater_SampleSceneLinearEyeDepth(float2 screenUV, out bool isSkyOrMissing)
{
    float2 stereoUV = UnityStereoTransformScreenSpaceTex(saturate(screenUV));
    float rawDepth = VRCWATER_SAMPLE_DEPTH(stereoUV);
    isSkyOrMissing = VRCWater_IsSkyOrMissingRawDepth(rawDepth);
    // Keep invalid geometry out of derivative/caustic calculations as well.
    return isSkyOrMissing ? _ProjectionParams.z : VRCWater_RawDepthToLinearEyeDepth(rawDepth);
}

// Converts non-stereo depth screen UV (from ComputeNonStereoScreenPos) to GrabPass UV
// Handles DX11 UNITY_UV_STARTS_AT_TOP on both direct backbuffer and HDR/MSAA/VR RTs.
float2 VRCWater_DepthUVToGrabUV(float2 depthUV)
{
    #if defined(UNITY_UV_STARTS_AT_TOP)
        if (_ProjectionParams.x > 0.0)
        {
            depthUV.y = 1.0 - depthUV.y;
        }
    #endif
    return depthUV;
}

float3 VRCWater_SampleGrabColor(float2 depthScreenUV)
{
    float2 grabUV = VRCWater_DepthUVToGrabUV(saturate(depthScreenUV));
    float2 stereoUV = UnityStereoTransformScreenSpaceTex(grabUV);
    return UNITY_SAMPLE_SCREENSPACE_TEXTURE(_VRCWaterGrabTex, stereoUV).rgb;
}

// -----------------------------------------------------------------------------
// Interpolated View-Ray underwater world position reconstruction
// Works identically for Desktop, VR Single Pass Instanced, and oblique Mirrors.
// -----------------------------------------------------------------------------
struct VRCWaterDepthInfo
{
    float sceneEyeDepth;
    float waterEyeDepth;
    float opticalDepth;      // True 3D ray travel distance inside water (meters)
    float verticalDepth;     // True vertical depth below water surface (meters)
    float3 bottomWorldPos;   // Reconstructed underwater floor/wall world position
    bool depthValid;         // Measured camera depth or a valid lake bed intersection
    float lakeBedWeight;     // Nonzero when a static bed contributes to this sample
};

// A visible front face passed ZTest. A depth far in front of it cannot be
// its bed (e.g. stale XR depth, a white default texture or a resolved edge).
// Preserve real shore contact and the small depth error of distant surfaces.
bool VRCWater_UsableBedDepth(float sceneZ, float waterZ)
{
    float tolerance = max(0.01, waterZ * 0.0001);
    return sceneZ > _ProjectionParams.y && sceneZ <= _ProjectionParams.z
        && sceneZ >= waterZ - tolerance;
}

// The lake map is static world geometry shared by both eyes. Each eye traces
// its own ray. A zero inverse span (including all pre-1.0.4 materials) opts out.
sampler2D _LakeBedMap;
float4 _LakeBedMap_TexelSize;
float4 _LakeBedBounds;
float _LakeDepthMode, _LakeDepthQuality;

bool VRCWater_UseLakeBed(bool missing)
{
    #if defined(_USE_OCEAN_MODE)
        return false;
    #else
        return _LakeBedBounds.z > 0.0 && _LakeDepthMode > 0.5 && (missing || _LakeDepthMode > 1.5);
    #endif
}

// R stores signed height relative to water Y. G stores coverage, not wetness.
// Zero RGB in unmeasured cells premultiplies filtered height by coverage, including
// on older maps. Undo that factor so an empty neighbour cannot raise a deep bed.
float2 VRCWater_LakeClearance(float3 pos)
{
    float2 uv = (pos.xz - _LakeBedBounds.xy) * _LakeBedBounds.z;
    float2 bed = tex2Dlod(_LakeBedMap, float4(saturate(uv), 0, 0)).rg;
    float edge = min(min(uv.x, uv.y), min(1.0 - uv.x, 1.0 - uv.y));
    float coverage = bed.g * saturate(edge * _LakeBedMap_TexelSize.z);
    return float2((pos.y - _LakeBedBounds.w) - bed.r / max(bed.g, 1e-5), coverage);
}

// Return a continuous weight for the measured distance. Track only the covered
// segment up to the hit, not the overshoot of the coarse step past a bank.
float VRCWater_TraceLakeBed(float3 start, float3 dir, float limit, bool fromSurface,
    out float distanceWS, out float clearPath)
{
    distanceWS = 0.0;
    clearPath = 0.0;
    float2 origin = VRCWater_LakeClearance(start);
    if (origin.y <= 0.0 || limit <= 0.0) return 0.0;
    if (origin.x <= 0.0)
        return fromSurface ? smoothstep(0.0, 1.0, origin.y) : 0.0;

    bool high = _LakeDepthQuality > 0.5;
    int steps = _LakeDepthQuality > 1.5 ? 64 : (high ? 48 : 24);
    float invSteps = rcp((float)steps);
    float coverage = origin.y;
    float lo = 0.0, hi = 0.0, fLo = origin.x, fHi = 0.0, coverHi = 0.0;
    bool found = false;
    [loop] for (int k = 1; k <= steps; ++k)
    {
        float u = k * invSteps;
        float t = high ? (exp2(u * 6.0) - 1.0) * (1.0 / 63.0) : u * u;
        hi = min(limit, 32.0) * t;
        float2 d = VRCWater_LakeClearance(start + dir * hi);
        if (d.y <= 0.0) break;
        if (d.x <= 0.0) { fHi = d.x; coverHi = d.y; found = true; break; }
        coverage = min(coverage, d.y);
        lo = hi;
        fLo = d.x;
    }
    // Even if the bed is out of reach, the covered segment is water. Preserve
    // that lower bound for absorption without inventing a position for caustics.
    clearPath = lo * smoothstep(0.0, 1.0, coverage);
    if (!found) return 0.0;

    [loop] for (int j = 0; j < 5; ++j)
    {
        float mid = 0.5 * (lo + hi);
        float2 d = VRCWater_LakeClearance(start + dir * mid);
        if (d.y <= 0.0) return 0.0;
        if (d.x > 0.0) { lo = mid; fLo = d.x; coverage = min(coverage, d.y); }
        else { hi = mid; fHi = d.x; coverHi = d.y; }
    }
    distanceWS = lerp(lo, hi, saturate(fLo / max(1e-6, fLo - fHi)));
    float fade = 1.0 - smoothstep(28.0, 32.0, distanceWS);
    return smoothstep(0.0, 1.0, min(coverage, coverHi)) * fade;
}

VRCWaterDepthInfo VRCWater_EvaluateDepthInfo(
    float2 screenUV,
    float3 waterWorldPos,
    float3 worldRay,
    float waterEyeDepth,
    float fallbackDepth,
    float maxDepthClamp,
    bool useSceneDepth)
{
    VRCWaterDepthInfo info = (VRCWaterDepthInfo)0;
    info.waterEyeDepth = max(waterEyeDepth, 1e-4);
    info.depthValid = false;

    float rayLen = length(worldRay);
    float3 rayDir = worldRay / max(rayLen, 1e-5);

    if (useSceneDepth)
    {
        bool isSkyOrMissing = false;
        float sceneEye = VRCWater_SampleSceneLinearEyeDepth(screenUV, isSkyOrMissing);

        if (!isSkyOrMissing && VRCWater_UsableBedDepth(sceneEye, info.waterEyeDepth))
        {
            info.depthValid = true;
            info.sceneEyeDepth = sceneEye;

            float eyeDelta = max(0.0, sceneEye - info.waterEyeDepth);
            float rayScale = sceneEye / info.waterEyeDepth;

            // Perspective-exact 3D reconstruction via similar triangles along camera ray
            info.bottomWorldPos = _WorldSpaceCameraPos + worldRay * rayScale;
            info.opticalDepth = min(rayLen * (eyeDelta / info.waterEyeDepth), maxDepthClamp);
            info.verticalDepth = min(max(0.0, waterWorldPos.y - info.bottomWorldPos.y), maxDepthClamp);
        }
    }

    if (!info.depthValid)
    {
        // Safe fallback when depth buffer is unavailable or viewing open sky/far plane
        float safeFallback = clamp(fallbackDepth, 0.05, maxDepthClamp);
        info.sceneEyeDepth = info.waterEyeDepth + safeFallback;
        info.opticalDepth = safeFallback;
        info.verticalDepth = safeFallback;
        info.bottomWorldPos = waterWorldPos + rayDir * safeFallback;
    }

    UNITY_BRANCH
    if ((useSceneDepth || _LakeDepthMode > 1.5) && VRCWater_UseLakeBed(!info.depthValid))
    {
        float path, clearPath;
        float w = VRCWater_TraceLakeBed(waterWorldPos, rayDir, 32.0, true, path, clearPath);
        if (!info.depthValid && clearPath > 8.0)
        {
            // A long ray must not flip from deep absorption to the shallow near-shore
            // fallback as soon as the last step can no longer reach the floor.
            float lowerBound = min(clearPath, maxDepthClamp);
            float farPath = lerp(info.opticalDepth, max(info.opticalDepth, lowerBound), smoothstep(8.0, 24.0, clearPath));
            info.opticalDepth = farPath;
            info.sceneEyeDepth = info.waterEyeDepth * (1.0 + farPath / max(rayLen, 1e-5));
        }
        if (w > 0.0)
        {
            info.lakeBedWeight = w;
            info.depthValid = true;
            float hitDepth = info.waterEyeDepth * (1.0 + path / max(rayLen, 1e-5));
            info.sceneEyeDepth = lerp(info.sceneEyeDepth, hitDepth, w);
            info.opticalDepth = lerp(info.opticalDepth, min(path, maxDepthClamp), w);
            info.verticalDepth = lerp(info.verticalDepth, min(max(0.0, -rayDir.y * path), maxDepthClamp), w);
            info.bottomWorldPos = lerp(info.bottomWorldPos, waterWorldPos + rayDir * path, w);
        }
    }

    return info;
}

// Computes true physical shoreline-contact proximity (meters) while preventing false
// zero-depth cutouts when a foreground wave occludes higher or distant above-water
// geometry (islands, land platforms, cliffs, docks, ships).
// Along any camera ray: (waterWorldPos.y - bottomWorldPos.y) = -opticalDepth * rayDir.y.
// Whenever looking horizontally or upward across waves (rayDir.y >= 0), verticalDepth
// collapses to 0 even with 30m+ of ocean between the wave and the distant land!
float VRCWater_ComputeShoreContactDepth(VRCWaterDepthInfo depthInfo, float3 waterWorldPos, float vertScale)
{
    if (!depthInfo.depthValid)
    {
        return max(depthInfo.opticalDepth, 1.0);
    }

    float optD  = max(depthInfo.opticalDepth, 0.0);
    float vertD = max(depthInfo.verticalDepth, 0.0);

    float3 rayToWater = waterWorldPos - _WorldSpaceCameraPos;
    float rayLen = max(length(rayToWater), 1e-4);
    float downSlope = saturate(-rayToWater.y / rayLen);

    // Only allow verticalDepth to narrow shoreline proximity below opticalDepth when
    // looking clearly downward into genuinely shallow near-shore water.
    float nearSubmergedWeight = smoothstep(0.04, 0.24, downSlope) * (1.0 - smoothstep(0.85, 2.80, optD));
    float effectiveVertD = lerp(optD, vertD * vertScale, nearSubmergedWeight);
    return min(optD, effectiveVertD);
}

// -----------------------------------------------------------------------------
// Math & Normal blending utilities
// -----------------------------------------------------------------------------
// Reoriented Normal Mapping (RNM) in tangent space (Z-up)
float3 VRCWater_BlendRNM(float3 n1, float3 n2)
{
    float3 t = n1 + float3(0.0, 0.0, 1.0);
    float3 u = n2 * float3(-1.0, -1.0, 1.0);
    return normalize(t * dot(t, u) - u * t.z);
}

// Fast 2D hash returning smooth pseudorandom values in [0, 1)
float VRCWater_Hash21(float2 p)
{
    float3 p3 = frac(float3(p.xyx) * 0.1031);
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.x + p3.y) * p3.z);
}

// Fast polynomial 2D->2D hash returning smooth pseudorandom float2 in [0, 1) (no trig)
float2 VRCWater_Hash22(float2 p)
{
    float3 p3 = frac(float3(p.xyx) * float3(0.1031, 0.1030, 0.0973));
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.xx + p3.yz) * p3.zy);
}

// Quintic value noise with exact analytic derivatives:
// returns float3(value in [0,1], dValue/dx, dValue/dy)
float3 VRCWater_ValueNoise2DGrad(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);

    // Quintic C2 interpolation curve and its derivative
    float2 u  = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
    float2 du = 30.0 * f * f * (f * (f - 2.0) + 1.0);

    float a = VRCWater_Hash21(i + float2(0.0, 0.0));
    float b = VRCWater_Hash21(i + float2(1.0, 0.0));
    float c = VRCWater_Hash21(i + float2(0.0, 1.0));
    float d = VRCWater_Hash21(i + float2(1.0, 1.0));

    float k0 = a;
    float k1 = b - a;
    float k2 = c - a;
    float k3 = a - b - c + d;

    float val = k0 + k1 * u.x + k2 * u.y + k3 * u.x * u.y;
    float2 grad = du * float2(k1 + k3 * u.y, k2 + k3 * u.x);
    return float3(val, grad.x, grad.y);
}

// NaN-safe light direction normalize (guards dark/baked VRChat worlds with no active directional light)
float3 VRCWater_SafeLightDir(float3 rawL)
{
    float lenSq = dot(rawL, rawL);
    return (lenSq > 1e-6) ? (rawL * rsqrt(lenSq)) : float3(0.0, 1.0, 0.0);
}

// Smooth physical sun-horizon elevation gate (zero underside light leaks during 24h night cycles e.g. CloudSkyLite!)
// Stays 1.0 down to +3.5 deg golden sunset, fades smoothly to 0.0 below -1.7 deg midnight.
float VRCWater_SunHorizonGate(float3 lightDirWS)
{
    return smoothstep(-0.03, 0.06, lightDirWS.y);
}

// Shared by the water surface, its underside and the underwater volume.
// Raise indirect scattering only. Direct sunlight, shafts and caustics stay gated.
float _NightAmbientFloor;
float3 VRCWater_NightAmbient(float3 lightDirWS, float3 lightColor)
{
    float peak = max(lightColor.r, max(lightColor.g, lightColor.b));
    float daylight = VRCWater_SunHorizonGate(lightDirWS) * smoothstep(0.0, 0.02, peak);
    return float3(0.53, 0.74, 1.0) * (max(0.0, _NightAmbientFloor) * (1.0 - daylight));
}

// Optional zero-dependency CloudSky global ground cloud-shadow transmission map:
// Automatically evaluates drifting cloud shadows when CloudSkyLiveShadows is active in the scene;
// defaults to 1.0 (0 GPU texture fetches) whenever CloudSky is absent or disabled!
sampler2D _GroundShadowMap;
float4 _GroundShadowBounds;   // (minX, minZ, spanX, spanZ)
float  _GroundShadowStrength; // 0 when unset -> zero overhead!

float VRCWater_EvaluateOptionalCloudGroundShadow(float3 worldPos)
{
    float result = 1.0;
    float str = saturate(_GroundShadowStrength);
    if (str > 1e-4 && _GroundShadowBounds.z > 1.0 && _GroundShadowBounds.w > 1.0)
    {
        float2 gUV = (worldPos.xz - _GroundShadowBounds.xy) / _GroundShadowBounds.zw;
        if (gUV.x > 0.002 && gUV.x < 0.998 && gUV.y > 0.002 && gUV.y < 0.998)
        {
            float gTrans = tex2Dlod(_GroundShadowMap, float4(gUV, 0.0, 0.0)).r;
            result = lerp(1.0, saturate(gTrans), str);
        }
    }
    return result;
}

#endif // VRCWATER_COMMON_INCLUDED
