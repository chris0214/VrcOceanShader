Shader "VRCWater/HotWaterSteam"
{
    Properties
    {
        [Header(3D Seamless Perlin Worley Curl Volume)]
        [NoScaleOffset] _SteamNoise3D ("3D Steam Volume (R=FBM, G=Worley, BA=CurlXZ)", 3D) = "white" {}

        [Header(Water Level and Volume Bounds)]
        _WaterLevel ("Water Surface World Y", Float) = 0.0
        _UseGlobalWaterLevel ("Use _UdonVRCWater_WaterLevel Global", Float) = 0.0
        _PoolBounds ("Pool Interior XZ Bounds (minX, minZ, maxX, maxZ)", Vector) = (-8.22, -5.22, 8.22, 5.22)
        _EdgeSpill ("Coping Edge Spill Width (m)", Range(0.0, 2.0)) = 0.58
        _SteamHeight ("Max Steam Plume Height (m)", Range(0.6, 4.0)) = 2.35

        [Header(Two Layer Thermal Steam Density)]
        _SteamDensity ("Overall Steam Density", Range(0.0, 2.5)) = 1.05
        _SurfaceBlanketDensity ("Water-Hugging Vapor Blanket", Range(0.0, 2.0)) = 0.95
        _PlumeDensity ("Rising Convective Plumes & Wisps", Range(0.0, 2.0)) = 1.10
        _MacroPatchScale ("Macro Mist Patch Frequency", Range(0.02, 0.25)) = 0.065
        _MacroPatchContrast ("Negative Space Patch Contrast", Range(0.0, 1.0)) = 0.68
        _NoiseScale ("3D Vapor Billow Scale", Range(0.06, 0.60)) = 0.19
        _CurlStrength ("3D Divergence-Free Curl Swirl", Range(0.0, 1.8)) = 0.78
        _RiseSpeed ("Thermal Upward Rise Speed (m/s)", Range(0.05, 1.50)) = 0.34
        _WindDriftXZ ("Gentle Indoor Draft Velocity (m/s XZ)", Vector) = (0.22, 0.11, 0.0, 0.0)

        [Header(Volumetric Lighting Self Shadow and Comfort)]
        _SteamColor ("Sunlit Warm Steam Albedo", Color) = (0.98, 0.97, 0.94, 1.0)
        _SteamShadowTint ("Self-Shadowed Mist Belly Tint", Color) = (0.68, 0.79, 0.89, 1.0)
        _WaterBounceColor ("Upward Hot-Water Bounce Tint", Color) = (0.48, 0.86, 0.82, 1.0)
        _BacklightScatter ("Sun Mie Forward-Scatter Glow", Range(0.0, 2.5)) = 1.25
        _SelfShadowStrength ("Directional Volumetric Self-Shadow", Range(0.0, 3.0)) = 1.35
        _NearCameraFade ("Near Camera Comfort Fade (m)", Range(0.25, 3.0)) = 1.05
        _WakeDriftStrength ("Live SWE Wake Steam Parting & Swirl", Range(0.0, 2.0)) = 0.95

        [HideInInspector] _EditorTimeOverride ("Editor Live Preview Time", Float) = 0.0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent+15"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "ForceNoShadowCasting" = "True"
        }

        // Inverted bounding box + Premultiplied Alpha Beer-Lambert integration:
        // Works seamlessly outside the pool AND while soaking neck-deep inside the hot spring (Desktop & VR SPI)!
        Cull Front
        ZWrite Off
        ZTest Always
        Blend One OneMinusSrcAlpha

        Pass
        {
            Name "HOT_WATER_VOLUMETRIC_STEAM"
            Tags { "LightMode" = "ForwardBase" }

            CGPROGRAM
            #pragma target 4.5
            #pragma vertex vertSteamVol
            #pragma fragment fragSteamVol
            #pragma multi_compile_fwdbase
            #pragma multi_compile_instancing

            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "../Core/VRCWater_Common.cginc"

            UNITY_DECLARE_TEX3D(_SteamNoise3D);
            UNITY_DECLARE_TEX2D(_UdonVRCWater_FluxTex);
            float4 _UdonVRCWater_FluxTex_TexelSize;
            float4 _UdonVRCWater_FluxArea;
            float4 _UdonVRCWater_FluxMode;
            float _UdonVRCWater_WaterLevel;

            float _WaterLevel;
            float _UseGlobalWaterLevel;
            float4 _PoolBounds;
            float _EdgeSpill;
            float _SteamHeight;

            float _SteamDensity;
            float _SurfaceBlanketDensity;
            float _PlumeDensity;
            float _MacroPatchScale;
            float _MacroPatchContrast;
            float _NoiseScale;
            float _CurlStrength;
            float _RiseSpeed;
            float4 _WindDriftXZ;

            half4 _SteamColor;
            half4 _SteamShadowTint;
            half4 _WaterBounceColor;
            float _BacklightScatter;
            float _SelfShadowStrength;
            float _NearCameraFade;
            float _WakeDriftStrength;
            float _EditorTimeOverride;

            struct appdataSteamVol
            {
                float4 vertex : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2fSteamVol
            {
                float4 pos         : SV_POSITION;
                float3 worldRay    : TEXCOORD0;
                float4 screenPos   : TEXCOORD1;
                float  boxEyeDepth : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2fSteamVol vertSteamVol(appdataSteamVol v)
            {
                v2fSteamVol o;
                UNITY_INITIALIZE_OUTPUT(v2fSteamVol, o);
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                float3 wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.worldRay = wp - _WorldSpaceCameraPos;
                o.screenPos = ComputeNonStereoScreenPos(o.pos);
                o.boxEyeDepth = -UnityObjectToViewPos(v.vertex).z;
                return o;
            }

            // Interleaved Gradient Noise breaks discrete raymarch steps into silky continuous vapor
            float EvaluateSteamIGN(float2 pixelPos)
            {
                return frac(52.9829189 * frac(dot(pixelPos, float2(0.06711056, 0.00583715))));
            }

            // Dual-lobe Henyey-Greenstein Mie scattering phase (water mist 2-10um droplets)
            float EvaluateSteamMiePhase(float cosTheta)
            {
                // Strong forward silver-lining toward sunlit windows
                const float gFwd = 0.66;
                float g2f = gFwd * gFwd;
                float dFwd = max(1.0 + g2f - 2.0 * gFwd * cosTheta, 0.05);
                float pFwd = (1.0 - g2f) * rsqrt(dFwd * dFwd * dFwd) * 0.25;

                // Soft back/isotropic scatter so vapor reads cleanly against darker pool tiles
                const float gBack = -0.22;
                float g2b = gBack * gBack;
                float dBack = max(1.0 + g2b - 2.0 * gBack * cosTheta, 0.15);
                float pBack = (1.0 - g2b) * rsqrt(dBack * dBack * dBack) * 0.25;

                return lerp(pBack, pFwd, 0.72);
            }

            // Samples live Shallow-Water simulation for wave height & player wake velocity
            float3 SampleWakeVelocityAndWaveH(float2 xz)
            {
                float invWin = _UdonVRCWater_FluxArea.w;
                if (invWin <= 1e-6 || _UdonVRCWater_FluxTex_TexelSize.z <= 32.0)
                {
                    return float3(0.0, 0.0, 0.0);
                }
                float2 fuv = (xz - _UdonVRCWater_FluxArea.xy) * invWin + 0.5;
                if (fuv.x <= 0.01 || fuv.x >= 0.99 || fuv.y <= 0.01 || fuv.y >= 0.99)
                {
                    return float3(0.0, 0.0, 0.0);
                }
                float4 f = UNITY_SAMPLE_TEX2D_LOD(_UdonVRCWater_FluxTex, fuv, 0.0);
                if (_UdonVRCWater_FluxMode.x > 1.5)
                {
                    return float3(0.0, 0.0, 0.5 * (f.z + f.x) * 0.25);
                }
                return float3(f.x, f.y, f.z * 0.10);
            }

            // Computes organic signed interior weight over the pool with soft coping-edge spill
            float EvaluatePoolFootprintMask(float2 xz, float heightNorm, float edgeNoise)
            {
                float spill = max(_EdgeSpill, 0.05) * (1.0 - heightNorm * 0.42) + (edgeNoise - 0.5) * 0.38;
                float dLeft   = xz.x - (_PoolBounds.x - spill);
                float dRight  = (_PoolBounds.z + spill) - xz.x;
                float dBack   = xz.y - (_PoolBounds.y - spill);
                float dFront  = (_PoolBounds.w + spill) - xz.y;
                float minEdge = min(min(dLeft, dRight), min(dBack, dFront));
                return smoothstep(0.0, 0.78 + heightNorm * 0.45, minEdge);
            }

            // Full two-layer 3D volumetric hot-spring steam density:
            //   Layer 1: Creeping water-hugging vapor blanket (0 ~ 0.48m)
            //   Layer 2: Buoyant sinuous curling thermal plumes & lacy filaments (0.10 ~ _SteamHeight)
            float EvaluateSteamDensity(
                float3 wp,
                float waterY,
                float animTime,
                bool sampleWake,
                out float outHeightNorm,
                out float outDetail)
            {
                outHeightNorm = 0.0;
                outDetail = 0.5;

                float3 wakeInfo = sampleWake ? SampleWakeVelocityAndWaveH(wp.xz) : float3(0.0, 0.0, 0.0);
                float h = wp.y - (waterY + wakeInfo.z);
                float maxH = max(_SteamHeight, 0.4);
                if (h <= -0.03 || h >= maxH)
                {
                    return 0.0;
                }

                float heightNorm = saturate(h / maxH);
                outHeightNorm = heightNorm;

                // Top evaporation envelope guarantees steam dissolves organically well before the box ceiling
                float topFade = 1.0 - smoothstep(0.68, 1.0, heightNorm);
                if (topFade <= 1e-4)
                {
                    return 0.0;
                }

                // Wake parting + vortex drag right above disturbed water
                float lowWakeW = exp(-max(h, 0.0) * 1.45) * _WakeDriftStrength;
                float2 wakeVel = wakeInfo.xy;
                float wakeSpeed = length(wakeVel);
                float2 advectedXZ = wp.xz - wakeVel * (0.28 * lowWakeW);
                // Moving swimmers carve a gentle transient air wake while kicking curls up at the wake rim
                float wakeCarve = 1.0 - saturate(wakeSpeed * 0.42 * lowWakeW) * 0.68;

                // Subtle indoor breeze in real meters increases smoothly with height (tilts rising steam wisps realistically)
                float2 draftShift = _WindDriftXZ.xy * animTime + _WindDriftXZ.xy * (h * 0.45);

                // Macro convection cell mask creates essential negative space (breathing room over clear water!)
                float3 macroCoord = float3(
                    (advectedXZ.x - draftShift.x * 0.45) * _MacroPatchScale,
                    (h - animTime * (_RiseSpeed * 0.28)) * (_MacroPatchScale * 0.65),
                    (advectedXZ.y - draftShift.y * 0.45) * _MacroPatchScale);
                float4 macroTex = UNITY_SAMPLE_TEX3D_LOD(_SteamNoise3D, macroCoord, 0.0);
                float macroRaw = macroTex.r;
                float edgeNoise = macroTex.g;

                float poolMask = EvaluatePoolFootprintMask(wp.xz, heightNorm, edgeNoise);
                if (poolMask <= 1e-4)
                {
                    return 0.0;
                }

                float macroPatch = lerp(1.0, smoothstep(0.18, 0.82, macroRaw), _MacroPatchContrast);

                // 3D divergence-free curl warp twists rising plumes into graceful helical wisps
                float3 curlCoord = float3(
                    (advectedXZ.x - draftShift.x * 0.72) * (_NoiseScale * 0.58),
                    (h - animTime * (_RiseSpeed * 0.65)) * (_NoiseScale * 0.45),
                    (advectedXZ.y - draftShift.y * 0.72) * (_NoiseScale * 0.58));
                float2 curlXZ = UNITY_SAMPLE_TEX3D_LOD(_SteamNoise3D, curlCoord, 0.0).ba * 2.0 - 1.0;
                float curlAmp = _CurlStrength * (0.14 + heightNorm * 0.34);

                // ----- Layer 1: Low Water-Hugging Vapor Blanket (horizontally flowing, silky creeping mist) -----
                float blanketEnv = smoothstep(-0.02, 0.08, h) * exp(-max(h, 0.0) * 3.15);
                float blanketDens = 0.0;
                if (blanketEnv > 0.004 && _SurfaceBlanketDensity > 1e-4)
                {
                    float2 bXZ = (advectedXZ - draftShift * 0.55) * (_NoiseScale * 0.82) + curlXZ * (curlAmp * 0.55);
                    float3 bCoord = float3(bXZ.x, (h - animTime * (_RiseSpeed * 0.45)) * (_NoiseScale * 1.15), bXZ.y);
                    float4 bSamp = UNITY_SAMPLE_TEX3D_LOD(_SteamNoise3D, bCoord, 0.0);
                    float bShape = saturate(bSamp.r - (1.0 - bSamp.g) * 0.28);
                    blanketDens = smoothstep(0.24, 0.78, bShape) * blanketEnv * _SurfaceBlanketDensity;
                }

                // ----- Layer 2: Rising Buoyant Convective Plumes & Filaments (vertically stretched + curling) -----
                float plumeEnv = smoothstep(0.02, 0.24, h) * topFade;
                float plumeDens = 0.0;
                if (plumeEnv > 0.004 && _PlumeDensity > 1e-4)
                {
                    // Vertical stretching decreases Y frequency so plumes form elongated rising silk ribbons
                    float2 pXZ = (advectedXZ - draftShift) * _NoiseScale + curlXZ * curlAmp;
                    float3 pCoord = float3(pXZ.x, (h - animTime * _RiseSpeed) * (_NoiseScale * 0.48), pXZ.y);
                    float4 pSamp = UNITY_SAMPLE_TEX3D_LOD(_SteamNoise3D, pCoord, 0.0);

                    // Secondary finer curling detail octave carves feathery wisps as steam climbs & thins
                    float2 dXZ = (advectedXZ - draftShift * 1.15) * (_NoiseScale * 2.05) + curlXZ * (curlAmp * 1.45) + float2(0.37, 0.71);
                    float3 dCoord = float3(dXZ.x, (h - animTime * (_RiseSpeed * 1.25)) * (_NoiseScale * 1.05), dXZ.y);
                    float4 dSamp = UNITY_SAMPLE_TEX3D_LOD(_SteamNoise3D, dCoord, 0.0);

                    // Erode more strongly with height -> lush billowing base transitioning into delicate gossamer tendrils!
                    float baseBillow = pSamp.r * 0.70 + dSamp.r * 0.30;
                    float worleyCarve = (1.0 - pSamp.g) * 0.55 + (1.0 - dSamp.g) * 0.45;
                    float eroded = baseBillow - worleyCarve * lerp(0.22, 0.56, heightNorm);

                    float loThresh = lerp(0.22, 0.46, pow(heightNorm, 0.80));
                    float hiThresh = lerp(0.76, 0.86, heightNorm);
                    plumeDens = smoothstep(loThresh, hiThresh, eroded) * plumeEnv * _PlumeDensity;
                    outDetail = saturate(dSamp.g);
                }

                float totalDens = (blanketDens * 0.92 + plumeDens * 0.94)
                                * poolMask
                                * (0.24 + 0.76 * macroPatch)
                                * wakeCarve
                                * _SteamDensity;
                return max(totalDens, 0.0);
            }

            // Fast 1-tap directional self-shadow density probe along sunlight vector
            float EvaluateShadowProbe(float3 wp, float waterY, float animTime)
            {
                float h = wp.y - waterY;
                float maxH = max(_SteamHeight, 0.4);
                if (h <= 0.0 || h >= maxH) return 0.0;
                float heightNorm = saturate(h / maxH);
                float2 draftShift = _WindDriftXZ.xy * animTime + _WindDriftXZ.xy * (h * 0.45);
                float2 sXZ = (wp.xz - draftShift) * _NoiseScale;
                float3 pCoord = float3(sXZ.x, (h - animTime * _RiseSpeed) * (_NoiseScale * 0.48), sXZ.y);
                float4 s = UNITY_SAMPLE_TEX3D_LOD(_SteamNoise3D, pCoord, 0.0);
                float env = smoothstep(0.0, 0.14, h) * (1.0 - smoothstep(0.65, 1.0, heightNorm));
                return saturate(s.r - (1.0 - s.g) * 0.25) * env * _SteamDensity;
            }

            half4 fragSteamVol(v2fSteamVol i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                if (_SteamDensity <= 1e-4)
                {
                    discard;
                }

                bool hasLiveGlobalY = (_UseGlobalWaterLevel > 0.5)
                    && (_UdonVRCWater_FluxArea.w > 1e-6 || abs(_UdonVRCWater_WaterLevel) > 1e-5);
                float waterY = hasLiveGlobalY ? _UdonVRCWater_WaterLevel : _WaterLevel;

                // Smoothly hide above-water steam when the player dives beneath the water surface
                float3 camPos = _WorldSpaceCameraPos;
                float aboveWaterMask = smoothstep(waterY - 0.14, waterY + 0.04, camPos.y);
                if (aboveWaterMask <= 1e-3)
                {
                    discard;
                }

                float rayLen = length(i.worldRay);
                float3 rayDir = i.worldRay / max(rayLen, 1e-5);

                // Reconstruct exact world-space distance to opaque scene geometry (pool coping, walls, wooden crates, avatars)
                float2 screenUV = i.screenPos.xy / max(i.screenPos.w, 1e-5);
                bool isSky = false;
                float sceneEyeZ = VRCWater_SampleSceneLinearEyeDepth(screenUV, isSky);
                float eyeToWorld = rayLen / max(i.boxEyeDepth, 1e-4);
                float sceneWorldDist = isSky ? 1e5 : (sceneEyeZ * eyeToWorld);

                // Analytical Ray-AABB intersection for the hot-spring steam volume
                float spillPad = max(_EdgeSpill, 0.05) + 0.35;
                float3 boxMin = float3(_PoolBounds.x - spillPad, waterY - 0.06, _PoolBounds.y - spillPad);
                float3 boxMax = float3(_PoolBounds.z + spillPad, waterY + max(_SteamHeight, 0.4) + 0.05, _PoolBounds.w + spillPad);

                float3 safeDir = float3(
                    abs(rayDir.x) < 1e-5 ? (rayDir.x >= 0.0 ? 1e-5 : -1e-5) : rayDir.x,
                    abs(rayDir.y) < 1e-5 ? (rayDir.y >= 0.0 ? 1e-5 : -1e-5) : rayDir.y,
                    abs(rayDir.z) < 1e-5 ? (rayDir.z >= 0.0 ? 1e-5 : -1e-5) : rayDir.z);
                float3 invDir = 1.0 / safeDir;

                float3 t0 = (boxMin - camPos) * invDir;
                float3 t1 = (boxMax - camPos) * invDir;
                float3 tSmall = min(t0, t1);
                float3 tBig   = max(t0, t1);

                float tNear = max(max(tSmall.x, tSmall.y), tSmall.z);
                float tFar  = min(min(tBig.x,   tBig.y),   tBig.z);

                float tStart = max(tNear, 0.0);
                float tEnd   = min(tFar, sceneWorldDist);

                // Stop raymarch cleanly at the water surface plane so ZTest Always never x-rays through foreground water!
                if (camPos.y > waterY && rayDir.y < -1e-4)
                {
                    float tWaterPlane = (waterY + 0.02 - camPos.y) / rayDir.y;
                    if (tWaterPlane > 0.0)
                    {
                        tEnd = min(tEnd, tWaterPlane);
                    }
                }

                float marchSpan = tEnd - tStart;
                if (marchSpan <= 0.02)
                {
                    discard;
                }

                // Cap maximum ray travel inside gigantic pools while keeping all near/mid detail super crisp
                marchSpan = min(marchSpan, 18.0);
                tEnd = tStart + marchSpan;

                float animTime = (_EditorTimeOverride > 0.0001) ? _EditorTimeOverride : _Time.y;

                // Precompute lighting constants once per pixel
                float3 sunDir = VRCWater_SafeLightDir(_WorldSpaceLightPos0.xyz);
                float3 sunCol = _LightColor0.rgb * VRCWater_SunHorizonGate(sunDir);
                float3 skyAmbient = max(float3(0.20, 0.25, 0.32), ShadeSH9(half4(0.0, 1.0, 0.0, 1.0)));

                float cosTheta = dot(rayDir, sunDir);
                float miePhase = EvaluateSteamMiePhase(cosTheta);
                float forwardGlow = saturate(miePhase) * _BacklightScatter;

                // Per-pixel IGN jitter + mild exponential spacing (dense ~8cm steps near camera/crates, silky far across pool!)
                float jitter = EvaluateSteamIGN(i.pos.xy);
                const int STEPS = 32;
                const float expK = 2.6;
                float invExpNorm = 1.0 / (expK - 1.0);

                float3 accumLight = float3(0.0, 0.0, 0.0);
                float transmittance = 1.0;
                float prevF = 0.0;

                [loop]
                for (int s = 0; s < STEPS; s++)
                {
                    float uNext = (float(s) + 1.0) / float(STEPS);
                    float nextF = (pow(expK, uNext) - 1.0) * invExpNorm;
                    float segLen = (nextF - prevF) * marchSpan;
                    float d = tStart + lerp(prevF, nextF, jitter) * marchSpan;
                    prevF = nextF;

                    if (d >= tEnd) break;

                    float3 wp = camPos + rayDir * d;

                    float heightNorm;
                    float wispDetail;
                    float dens = EvaluateSteamDensity(wp, waterY, animTime, true, heightNorm, wispDetail);
                    if (dens <= 0.0015) continue;

                    // Soft comfort fade right near the camera (VR-friendly!) + soft occlusion near crates/walls
                    float nearFade = smoothstep(0.20, max(_NearCameraFade, 0.35), d);
                    float geomFade = isSky ? 1.0 : smoothstep(0.0, 0.24, sceneWorldDist - d);
                    dens *= nearFade * geomFade;
                    if (dens <= 0.0015) continue;

                    // 1-tap directional self-shadowing along sun vector + Beer-Powder silver rim
                    float shadowProbe = EvaluateShadowProbe(wp + sunDir * 0.42, waterY, animTime);
                    float sunTrans = exp(-shadowProbe * _SelfShadowStrength * 2.35);
                    float powder = 0.42 + 0.58 * (1.0 - exp(-dens * 3.2));

                    // Top skylight + subtle warm-aqua bounce from the sunlit hot-spring water below
                    float waterBounceW = exp(-heightNorm * 2.9) * 0.38;
                    float3 ambientLight = lerp(
                        skyAmbient * _SteamShadowTint.rgb,
                        skyAmbient * _SteamColor.rgb,
                        saturate(heightNorm * 0.55 + 0.30))
                        + _WaterBounceColor.rgb * (waterBounceW * (0.45 + 0.55 * sunCol));

                    // Direct sunlight illumination with sculptural self-shadow + Mie silver-lining
                    float3 directLight = sunCol * (sunTrans * powder * (0.42 + forwardGlow * 0.95));

                    // Slight density-core cool shadow contrast gives puffs unmistakable 3D volume
                    float3 rawRadiance = _SteamColor.rgb * (ambientLight * (0.85 + 0.15 * wispDetail) + directLight);
                    // Soft Reinhard highlight shoulder keeps backlit steam luminous without blinding white clipping
                    float3 stepRadiance = rawRadiance / (1.0 + rawRadiance * 0.58);

                    // Energy-conserving Beer-Lambert step integration (Frostbite / Hillaire)
                    float sigma = dens * 0.85;
                    float stepTrans = exp(-sigma * segLen);
                    float3 stepScatter = stepRadiance * (1.0 - stepTrans);

                    accumLight += transmittance * stepScatter;
                    transmittance *= stepTrans;

                    if (transmittance < 0.03)
                    {
                        break;
                    }
                }

                float finalAlpha = saturate((1.0 - transmittance) * aboveWaterMask);
                if (finalAlpha <= 1e-3)
                {
                    discard;
                }

                accumLight *= aboveWaterMask;
                return half4(accumLight, finalAlpha);
            }
            ENDCG
        }
    }
}
