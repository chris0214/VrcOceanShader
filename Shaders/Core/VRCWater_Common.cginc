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
    bool depthValid;         // False if depth texture is missing or hits skybox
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
