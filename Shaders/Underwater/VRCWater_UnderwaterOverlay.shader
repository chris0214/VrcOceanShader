Shader "VRCWater/UnderwaterOverlay"
{
    Properties
    {
        [HideInInspector] [NoScaleOffset] _LakeBedMap ("Lake Bed (relative Y, coverage)", 2D) = "black" {}
        [HideInInspector] _LakeBedBounds ("Lake Bed (min XZ, inverse span, reference Y)", Vector) = (0,0,0,0)
        [HideInInspector] _LakeDepthMode ("Lake Depth (Off, Auto, Prefer Bed)", Float) = 1
        [HideInInspector] _LakeDepthQuality ("Lake Depth (Standard, High, Ultra)", Float) = 1
        [HideInInspector] _LakeBedSigned ("Lake Bed Includes Dry Banks", Float) = 0
        [Header(Waterline and Pool Bounds)]
        _WaterLevel ("Water Surface World Y", Float) = 0.0
        _UseGlobalWaterLevel ("Use _UdonVRCWater_WaterLevel Global", Float) = 1.0
        _PoolBounds ("Pool Interior XZ Bounds (minX, minZ, maxX, maxZ)", Vector) = (-8.22, -5.22, 8.22, 5.22)
        _WaterlineThickness ("Waterline Meniscus Thickness (screen scale)", Range(0.003, 0.06)) = 0.022
        _WaterlineColor ("Waterline Meniscus Highlight", Color) = (0.78, 0.95, 1.0, 1)
        _WaterlineRippleAmp ("Waterline Ripple Curve Multiplier", Range(0.0, 2.5)) = 1.0
        _SwellAmplitude ("Glassy Swell Sync Amplitude (m)", Range(0.0, 0.25)) = 0.018
        _SwellScale ("Glassy Swell Sync Frequency", Range(0.2, 8.0)) = 1.65
        _SwellSpeed ("Glassy Swell Sync Speed", Range(0.0, 4.0)) = 1.05
        _MicroVertexAmplitude ("Micro Vertex Wave Sync Amplitude (m)", Range(0.0, 0.05)) = 0.004
        _MicroRippleScale ("Micro Vertex Wave Sync Scale", Range(0.2, 12.0)) = 2.15
        _MicroRippleSpeed ("Micro Vertex Wave Sync Speed", Range(0.0, 4.0)) = 1.00
        _WaveTimeScale ("Time Scale", Range(0.0, 3.0)) = 1.0

        [Header(Underwater God Rays and Post Surface Wet Glass Droplets)]
        _GodRaysIntensity ("Underwater Volumetric God Rays", Range(0.0, 1.5)) = 0.42
        _GodRaysScale ("God Rays Beam Scale", Range(0.15, 2.5)) = 0.58
        _UnderwaterDustIntensity ("Underwater 3D Marine Dust Motes", Range(0.0, 2.0)) = 0.36
        _UnderwaterDustScale ("Underwater Marine Dust Scale", Range(0.25, 4.0)) = 1.00
        _LensDropletStrength ("Post-Surface Wet Glass & Droplet Strength", Range(0.0, 1.5)) = 0.95
        _LensDropletSize ("Lens Droplet Size Scale Ratio", Range(0.35, 1.80)) = 0.66
        _LensDropletScale ("Lens Droplet Density Scale", Range(4.0, 18.0)) = 9.5
        _LensFogStrength ("Post-Surface Wet Glass Bokeh Mist", Range(0.0, 1.5)) = 0.85
        _LensTrailPersistence ("Droplet Wiped-Trail Clarity", Range(0.0, 1.5)) = 1.0

        [Header(Pure H2O Multiplicative Underwater Absorption)]
        _UnderwaterAbsorptionColor ("1m Pure Water Transmittance", Color) = (0.66, 0.89, 0.985, 1)
        _UnderwaterAbsorptionDensity ("Underwater Absorption Density", Range(0.05, 3.0)) = 0.48
        _UnderwaterScatterColor ("Deep In-Scatter Azure Color", Color) = (0.06, 0.30, 0.44, 1)
        _UnderwaterScatterIntensity ("Underwater In-Scatter Intensity", Range(0.0, 1.5)) = 0.44
        _UnderwaterDistortion ("Underwater Liquid Lens Waver", Range(0.0, 0.02)) = 0.0022
        _NightAmbientFloor ("Minimum Night Ambient (Linear)", Range(0, 0.08)) = 0.012
        [ToggleUI] _UnderwaterDepthDebug ("Show Underwater Depth Source", Float) = 0
        _FallbackUnderwaterDist ("Fallback Distance (No DepthTex, m)", Range(1.0, 65.0)) = 18.0

        [Header(Underwater Floor Caustics)]
        [Toggle(_USE_CAUSTICS)] _UseCaustics ("Enable Underwater Caustics", Float) = 1
        [Toggle(_USE_CAUSTICS_TEXTURE)] _UseCausticsTexture ("Use Custom Caustics Texture", Float) = 0
        [NoScaleOffset] _CausticsTex ("Custom Caustics Texture", 2D) = "black" {}
        _CausticsTint ("Caustics Tint", Color) = (1.0, 0.91, 0.76, 1)
        _CausticsIntensity ("Underwater Caustics Intensity", Range(0.0, 4.0)) = 0.42
        _CausticsConservation ("Caustics Energy Conservation", Range(0.0, 1.0)) = 1.0
        _CausticsScale ("Caustics Wave Scale (1/m)", Range(0.1, 6.0)) = 1.05
        _CausticsSpeed ("Caustics Animation Speed", Range(0.0, 4.0)) = 0.62
        _CausticsSharpness ("Caustics Filament Sharpness", Range(0.5, 4.0)) = 1.55
        _CausticsChromaticSplit ("Caustics RGB Dispersion", Range(0.0, 0.15)) = 0.024
        _CausticsShallowFade ("Caustics Shallow Fade-In (m)", Range(0.01, 0.8)) = 0.14
        _CausticsDepthFade ("Caustics Deep Attenuation (m)", Range(0.5, 25.0)) = 6.5
        _CausticsShadowGate ("Suppress Caustics in Shadows", Range(0.0, 1.0)) = 0.78
        _CausticsRippleDistort ("Ripple Caustics Refraction", Range(0.0, 4.0)) = 0.85
        _CausticsRippleFocus ("Ripple Crest Caustics Focus", Range(0.0, 4.0)) = 0.95

        [Header(Interactive Shallow Water Sync)]
        [Toggle(_USE_INTERACTIVE_RIPPLES)] _UseInteractiveRipples ("Sync Live SWE Flux", Float) = 1
        [NoScaleOffset] _FluxFoamTex ("Unused Foam Tex", 2D) = "white" {}
        _RippleVertexHeight ("Flux Height Scale", Range(0.0, 3.0)) = 1.00
        _InteractChoppiness ("Choppiness Sync", Range(0.0, 1.0)) = 0.24
        _RippleNormalStrength ("Flux Sobel Normal Strength", Range(0.0, 4.0)) = 1.45
        _RippleFoamStrength ("Ripple Foam Strength (unused)", Float) = 0.0
        _FoamLaceScale ("Foam Scale (unused)", Float) = 1.0
        _RippleFoamColor ("Ripple Foam Color (unused)", Color) = (1, 1, 1, 1)

        [Header(Open Ocean Waterline Sync)]
        [Toggle(_USE_OCEAN_MODE)] _UseOceanMode ("Sync Ocean Dual FFT & Gerstner Waterline", Float) = 0
        _OceanPatchSize ("Ocean Wind-Chop FFT Patch Size (m)", Range(16.0, 256.0)) = 53.0
        _OceanMacroPatchSize ("Ocean Macro Swell Cascade Patch Size (m)", Range(80.0, 480.0)) = 237.0
        _OceanDetailPatchRatio ("Ocean Detail Octave Ratio", Range(0.15, 0.75)) = 0.28
        _OceanFFTBlend ("Ocean Real-Time FFT Wave Blend", Range(0.0, 2.0)) = 1.15
        _OceanSwellAmplitude ("Ocean Synced Swell Amplitude (m)", Range(0.0, 2.5)) = 0.46
        _OceanSwellLength ("Ocean Synced Swell Wavelength (m)", Range(8.0, 120.0)) = 36.0
        _OceanSwellSteepness ("Ocean Swell Crest Pinch Steepness", Range(0.0, 0.80)) = 0.48
        _OceanSwellSpeed ("Ocean Swell Dispersion Speed", Range(0.0, 2.5)) = 1.0
        _OceanWaveLayers ("Ocean Synced Wave Layer Count (2-16)", Range(2, 16)) = 12
        _OceanCrestSharpness ("Ocean Trochoidal Crest Sharpness", Range(0.0, 1.0)) = 0.58
        _OceanWindDirection ("Ocean Wind & Swell Direction (deg)", Range(0.0, 360.0)) = 222.0
        [NoScaleOffset] _OceanCoastSDFTex ("Ocean Coastline SDF & Bathymetry", 2D) = "white" {}
        _OceanCoastBounds ("Ocean Coast SDF Bounds (MinXZ, InvSpanXZ)", Vector) = (0, 0, 0, 0)
        _OceanSurfIntensity ("Ocean Coastal Breaking Surf Intensity", Range(0.0, 2.0)) = 1.15
        _OceanSurfWidth ("Ocean Surf & Swash Zone Width (m)", Range(4.0, 48.0)) = 28.0
        _OceanSurfTroughDepth ("Ocean Cnoidal Pre-Breaker Trough Drawdown", Range(0.0, 0.8)) = 0.34
        _OceanSwashRunup ("Ocean Coastal Swash Run-Up Reach (m)", Range(0.5, 10.0)) = 4.6
        _OceanHorizonFadeDist ("Ocean Horizon Wave Anti-Alias Distance (m)", Range(120.0, 3600.0)) = 1400.0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent+20"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
            "ForceNoShadowCasting" = "True"
            "DisableBatching" = "True"
        }

        // Single shared GrabPass for all 3 Stencil-routed passes (FrontFace / BackFace / Open)
        GrabPass { "_VRCWaterUnderwaterGrabTex" }

        CGINCLUDE
        #include "UnityCG.cginc"
        #include "Lighting.cginc"
        #include "../Core/VRCWater_Common.cginc"
        #include "../Core/VRCWater_Interaction.cginc"
        #include "../Core/VRCWater_Caustics.cginc"
        #include "../Core/VRCWater_UnderwaterMedium.cginc"
        #include "../Ocean/VRCWater_Ocean.cginc"

        UNITY_DECLARE_SCREENSPACE_TEXTURE(_VRCWaterUnderwaterGrabTex);

        float _WaterLevel;
        float _UseGlobalWaterLevel;
        float _UdonVRCWater_WaterLevel;
        float _UdonVRCWater_LensWetness;
        float4 _PoolBounds;
        float _WaterlineThickness;
        half4 _WaterlineColor;
        float _WaterlineRippleAmp;
        float _SwellAmplitude;
        float _SwellScale;
        float _SwellSpeed;
        float _MicroVertexAmplitude;
        float _MicroRippleScale;
        float _MicroRippleSpeed;
        float _WaveTimeScale;

        float _GodRaysIntensity;
        float _GodRaysScale;
        float _UnderwaterDustIntensity;
        float _UnderwaterDustScale;
        float _LensDropletStrength;
        float _LensDropletSize;
        float _LensDropletScale;
        float _LensFogStrength;
        float _LensTrailPersistence;

        half4 _UnderwaterAbsorptionColor;
        float _UnderwaterAbsorptionDensity;
        half4 _UnderwaterScatterColor;
        float _UnderwaterScatterIntensity;
        float _UnderwaterDistortion;
        float _FallbackUnderwaterDist;
        float _UnderwaterDepthDebug;

        struct appdataUnder
        {
            float4 vertex : POSITION;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct v2fUnder
        {
            float4 pos         : SV_POSITION;
            float3 worldRay    : TEXCOORD0;
            float4 screenPos   : TEXCOORD1;
            float  boxEyeDepth : TEXCOORD2;
            float3 camLocalPos : TEXCOORD3;
            UNITY_VERTEX_INPUT_INSTANCE_ID
            UNITY_VERTEX_OUTPUT_STEREO
        };

        v2fUnder vertUnder(appdataUnder v)
        {
            v2fUnder o;
            UNITY_INITIALIZE_OUTPUT(v2fUnder, o);
            UNITY_SETUP_INSTANCE_ID(v);
            UNITY_TRANSFER_INSTANCE_ID(v, o);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

            float3 worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
            o.pos = UnityObjectToClipPos(v.vertex);
            o.worldRay = worldPos - _WorldSpaceCameraPos;
            o.screenPos = ComputeNonStereoScreenPos(o.pos);
            o.boxEyeDepth = -UnityObjectToViewPos(v.vertex).z;
            o.camLocalPos = mul(unity_WorldToObject, float4(_WorldSpaceCameraPos, 1.0)).xyz;
            return o;
        }

        float3 SampleUnderwaterGrab(float2 depthUV)
        {
            float2 clampedUV = clamp(depthUV, float2(0.002, 0.002), float2(0.998, 0.998));
            float2 grabUV = VRCWater_DepthUVToGrabUV(clampedUV);
            float2 stereoUV = UnityStereoTransformScreenSpaceTex(grabUV);
            return UNITY_SAMPLE_SCREENSPACE_TEXTURE(_VRCWaterUnderwaterGrabTex, stereoUV).rgb;
        }

        float EvaluateBaseWaterLevel()
        {
            #if defined(_USE_INTERACTIVE_RIPPLES)
                bool hasLiveGlobalY = (_UseGlobalWaterLevel > 0.5)
                    && (_UdonVRCWater_FluxArea.w > 1e-6 || abs(_UdonVRCWater_WaterLevel) > 1e-5);
            #else
                bool hasLiveGlobalY = (_UseGlobalWaterLevel > 0.5) && (abs(_UdonVRCWater_WaterLevel) > 1e-5);
            #endif
            return hasLiveGlobalY ? _UdonVRCWater_WaterLevel : _WaterLevel;
        }

        float3 EvaluatePoolSwellHeightAndGradUnder(float2 xz, float time)
        {
            if (_SwellAmplitude <= 1e-5) return float3(0.0, 0.0, 0.0);
            float t = time * _WaveTimeScale * _SwellSpeed;
            float k = max(_SwellScale, 0.05);
            const float2 d0 = float2( 0.940,  0.342);
            const float2 d1 = float2(-0.766,  0.643);
            const float2 d2 = float2( 0.259, -0.966);
            const float2 d3 = float2(-0.866, -0.500);
            float k0 = k * 0.88;
            float k1 = k * 1.22;
            float k2 = k * 1.65;
            float k3 = k * 2.20;
            float p0 = dot(xz, d0) * k0 + t * 0.95;
            float p1 = dot(xz, d1) * k1 - t * 1.16;
            float p2 = dot(xz, d2) * k2 + t * 1.38;
            float p3 = dot(xz, d3) * k3 - t * 1.62;
            float a0 = _SwellAmplitude * 0.35;
            float a1 = _SwellAmplitude * 0.28;
            float a2 = _SwellAmplitude * 0.21;
            float a3 = _SwellAmplitude * 0.16;
            float h = (sin(p0) + 0.10 * sin(2.0 * p0)) * a0
                    + (sin(p1) + 0.10 * sin(2.0 * p1)) * a1
                    + (sin(p2) + 0.09 * sin(2.0 * p2)) * a2
                    + (sin(p3) + 0.08 * sin(2.0 * p3)) * a3;
            float g0 = (cos(p0) + 0.20 * cos(2.0 * p0)) * a0 * k0;
            float g1 = (cos(p1) + 0.20 * cos(2.0 * p1)) * a1 * k1;
            float g2 = (cos(p2) + 0.18 * cos(2.0 * p2)) * a2 * k2;
            float g3 = (cos(p3) + 0.16 * cos(2.0 * p3)) * a3 * k3;
            float2 grad = d0 * g0 + d1 * g1 + d2 * g2 + d3 * g3;
            return float3(h, grad.x, grad.y);
        }

        float EvaluateMicroVertexHeightUnder(float2 xz, float time)
        {
            if (_MicroVertexAmplitude <= 1e-5) return 0.0;
            float t = time * _WaveTimeScale * _MicroRippleSpeed;
            float kV = min(max(_MicroRippleScale, 0.1) * 2.4, 6.2);
            float w1 = sin(dot(xz, float2( 0.88,  0.47)) * kV + t * 1.45);
            float w2 = cos(dot(xz, float2(-0.58,  0.81)) * (kV * 1.28) - t * 1.65);
            float w3 = sin(dot(xz, float2( 0.31, -0.95)) * (kV * 1.62) + t * 1.92);
            float w4 = cos(dot(xz, float2(-0.82, -0.57)) * (kV * 1.95) - t * 2.15);
            return (w1 * 0.36 + w2 * 0.28 + w3 * 0.20 + w4 * 0.16) * _MicroVertexAmplitude;
        }

        float3 EvaluateTotalVertexDispUnder(float2 xz, float baseY, float time)
        {
            float3 sw = EvaluatePoolSwellHeightAndGradUnder(xz, time);
            float h = sw.x + EvaluateMicroVertexHeightUnder(xz, time);
            float2 gXZ = clamp(-sw.yz * 0.12, float2(-0.015, -0.015), float2(0.015, 0.015));

            float3 interDisp = float3(0.0, 0.0, 0.0);
            #if defined(_USE_INTERACTIVE_RIPPLES)
                VRCWaterInteractionSample inter = VRCWater_SampleInteractionVertex(float3(xz.x, baseY, xz.y));
                interDisp = inter.displacementXYZ;
            #endif

            float3 disp = float3(gXZ.x + interDisp.x, h + interDisp.y, gXZ.y + interDisp.z);
            #if defined(_USE_OCEAN_MODE)
                disp += VRCWater_EvaluateOceanVertex(float3(xz.x, baseY, xz.y), time);
            #endif
            return disp;
        }

        // Exact 3-step Barzilai-Borwein / Secant Quasi-Newton horizontal inverse matching VRCWater_Waves.cginc 1:1 (<1mm error!)
        float EvaluateLiveSurfaceHeight(float2 xz)
        {
            float baseY = EvaluateBaseWaterLevel();
            float2 r0 = xz;
            float3 d0 = EvaluateTotalVertexDispUnder(r0, baseY, _Time.y);
            float2 e0 = d0.xz;

            float2 r1 = xz - d0.xz;
            float3 d1 = EvaluateTotalVertexDispUnder(r1, baseY, _Time.y);
            float2 e1 = r1 + d1.xz - xz;

            float2 dr1 = r1 - r0;
            float2 de1 = e1 - e0;
            float de1Sq = dot(de1, de1);
            float a1 = (de1Sq > 1e-8) ? clamp(dot(dr1, de1) / de1Sq, 0.40, 3.85) : 1.0;
            float2 r2 = r1 - e1 * a1;
            float3 d2 = EvaluateTotalVertexDispUnder(r2, baseY, _Time.y);
            float2 e2 = r2 + d2.xz - xz;
            if (dot(e2, e2) < 4e-6) return baseY + d2.y;

            float2 dr2 = r2 - r1;
            float2 de2 = e2 - e1;
            float de2Sq = dot(de2, de2);
            float a2 = (de2Sq > 1e-8) ? clamp(dot(dr2, de2) / de2Sq, 0.40, 3.85) : 1.0;
            float2 r3 = r2 - e2 * a2;
            float3 d3 = EvaluateTotalVertexDispUnder(r3, baseY, _Time.y);
            float2 e3 = r3 + d3.xz - xz;

            float2 dr3 = r3 - r2;
            float2 de3 = e3 - e2;
            float de3Sq = dot(de3, de3);
            float a3 = (de3Sq > 1e-8) ? clamp(dot(dr3, de3) / de3Sq, 0.40, 3.85) : 1.0;
            float2 r4 = r3 - e3 * a3;
            float3 d4 = EvaluateTotalVertexDispUnder(r4, baseY, _Time.y);
            return baseY + d4.y;
        }

        float3 ApplyUnifiedDomeMeniscus(
            float3 baseColor,
            float2 baseScreenUV,
            VRCWaterDomeMeniscusSample meniscus,
            float3 skyAmbient,
            float3 mainLightCol)
        {
            if (meniscus.bandMask <= 1e-4)
            {
                return baseColor;
            }
            float2 refrUV = saturate(baseScreenUV + float2(0.0, meniscus.uvShiftY));
            float3 refrCol = SampleUnderwaterGrab(refrUV);
            // Physical translucent liquid meniscus body tinted by synced underwater scatter + sky ambient
            float3 liquidTint = _UnderwaterScatterColor.rgb * (skyAmbient + mainLightCol * 0.55 + float3(0.18, 0.24, 0.28)) * 1.45;
            float3 glassBlend = lerp(baseColor, refrCol, meniscus.bandMask * 0.76);
            glassBlend = lerp(glassBlend, glassBlend * _UnderwaterAbsorptionColor.rgb * 0.85 + liquidTint, meniscus.waterFill);
            float3 rimTint = _WaterlineColor.rgb * (skyAmbient * 0.68 + mainLightCol * 0.46 + float3(0.16, 0.22, 0.26));
            return glassBlend * (1.0 - meniscus.darkBelly) + rimTint * meniscus.specRim;
        }

        // =========================================================================
        // POST-SURFACING WET GLASS + SLIDING WATER DROPLETS (Clean-Room MIT Optics)
        // =========================================================================
        struct VRCWaterGlassDropResult
        {
            float2 grad;
            float  height;
            float  mask;
            float  trailClear;
        };

        float EvaluateGlassTrackWiggle(float yCoord, float colSeed)
        {
            float wBase = sin(yCoord) * 0.55 + sin(yCoord * 2.15 + colSeed * 5.0) * 0.45;
            float wEnv = sin(yCoord * 0.50 + colSeed * 3.1);
            return wBase * (0.35 + 0.65 * wEnv * wEnv) * 0.44;
        }

        VRCWaterGlassDropResult EvaluateStaticCondensationLayer(float2 glassUV, float scale, float wetness, float seedOff)
        {
            VRCWaterGlassDropResult res = (VRCWaterGlassDropResult)0;
            float2 st = glassUV * scale + float2(seedOff, -seedOff * 0.6);
            float2 id = floor(st);
            float2 gv = frac(st) - 0.5;

            float h1 = VRCWater_Hash21(id + float2(11.7 + seedOff, 31.3));
            float h2 = VRCWater_Hash21(id + float2(59.1, 17.9 + seedOff));
            float h3 = VRCWater_Hash21(id + float2(83.7, 71.1));

            float2 center = float2(h1 - 0.5, h2 - 0.5) * 0.56;
            float2 delta = gv - center;

            float present = smoothstep(0.18, 0.74, h3 * (0.48 + 0.85 * wetness)) * smoothstep(0.03, 0.34, wetness);
            if (present <= 1e-3) return res;

            float rad = (0.064 + 0.145 * h1 * h1) * (0.48 + 0.52 * present);
            float invR = 1.0 / max(rad, 1e-4);
            float u2 = dot(delta, delta) * (invR * invR);
            if (u2 >= 1.0) return res;

            float u = sqrt(u2);
            float dome = sqrt(max(1.0 - u2, 0.0));
            float mask = (1.0 - smoothstep(0.72, 1.0, u)) * present;

            res.grad = (-delta * invR) * (mask * 0.74);
            res.height = dome * mask * 0.76;
            res.mask = mask * 0.86;
            return res;
        }

        VRCWaterGlassDropResult EvaluateSlidingDropLayer(
            float2 glassUV,
            float scale,
            float speed,
            float layerSeed,
            float wetness,
            float time)
        {
            VRCWaterGlassDropResult res = (VRCWaterGlassDropResult)0;

            float2 grid = float2(scale, scale * 0.28);
            float cellAspect = grid.x / grid.y;

            float colIdx = floor(glassUV.x * grid.x);
            float colSeed = VRCWater_Hash21(float2(colIdx + layerSeed * 13.7, layerSeed * 7.3));

            float t = time * speed + colSeed * 6.2831853;
            float2 st = float2(glassUV.x * grid.x, glassUV.y * grid.y + t * 0.25 + colSeed * 19.3);
            float2 baseCell = floor(st);
            float2 baseGv = frac(st) - 0.5;
            float wiggleFreq = scale * 2.30;

            [unroll]
            for (int yOff = 0; yOff >= -1; yOff--)
            {
                float2 cellId = baseCell + float2(0.0, (float)yOff);
                float2 gv = baseGv - float2(0.0, (float)yOff);

                float n1 = VRCWater_Hash21(cellId + float2(layerSeed * 37.1, layerSeed * 91.7));
                float n2 = VRCWater_Hash21(cellId + float2(layerSeed * 53.3, layerSeed * 19.1));

                float activeProb = smoothstep(0.22, 0.46, n2 + (wetness - 0.50) * 0.32) * smoothstep(0.02, 0.28, wetness);
                if (activeProb <= 1e-3) continue;

                float tCell = t + n1 * 6.2831853;
                float dropY = -0.36 * sin(tCell + sin(tCell + 0.5 * sin(tCell)));

                float baseX = (n1 - 0.5) * 0.26;
                float room = 0.26 - abs(baseX);
                float trackXHere = baseX + room * EvaluateGlassTrackWiggle(glassUV.y * wiggleFreq + colSeed * 17.0, colSeed);

                float sizeScale = (0.72 + 0.46 * n2) * smoothstep(0.0, 0.34, wetness);
                float radMain = 0.140 * sizeScale;
                float invR = 1.0 / max(radMain, 1e-4);

                float hMain = 0.0;
                float maskMain = 0.0;
                float2 gradMain = float2(0.0, 0.0);
                if (yOff == 0)
                {
                    float gyAtDrop = glassUV.y + (dropY - gv.y) / grid.y;
                    float dropX = baseX + room * EvaluateGlassTrackWiggle(gyAtDrop * wiggleFreq + colSeed * 17.0, colSeed);
                    float dxMain = gv.x - dropX;
                    float dyMain = (gv.y - dropY) * cellAspect;
                    float nyM = dyMain * invR;
                    float2 tdDelta = float2(
                        dxMain * (1.0 + 0.36 * saturate(nyM) - 0.14 * saturate(-nyM)),
                        dyMain * 0.72);

                    float u2Main = dot(tdDelta, tdDelta) * (invR * invR);
                    if (u2Main < 1.0)
                    {
                        float uM = sqrt(u2Main);
                        float domeM = sqrt(max(1.0 - u2Main, 0.0));
                        maskMain = (1.0 - smoothstep(0.76, 1.0, uM)) * activeProb;
                        hMain = domeM * maskMain;
                        gradMain = (-tdDelta * invR) * maskMain;
                    }
                }

                float trailDist = gv.y - dropY;
                float trailAge = saturate(trailDist / 0.96);
                float aboveDrop = smoothstep(0.015, 0.055, trailDist) * (1.0 - smoothstep(0.38, 0.96, trailAge)) * activeProb;

                float hSub = 0.0;
                float maskSub = 0.0;
                float2 gradSub = float2(0.0, 0.0);
                if (aboveDrop > 1e-3)
                {
                    const float subFreq = 8.2;
                    float subYCoord = glassUV.y * (grid.y * subFreq) + colSeed * 11.3;
                    float subId = floor(subYCoord);
                    float subFy = frac(subYCoord) - 0.5;
                    float subH = VRCWater_Hash21(float2(cellId.x * 3.1 + subId, subId * 1.7 + layerSeed * 29.0));

                    float2 subDelta = float2(
                        gv.x - trackXHere + (subH - 0.5) * 0.045,
                        subFy * (cellAspect / subFreq));
                    float radSub = (0.036 + 0.040 * subH) * (1.0 - 0.52 * trailAge) * sizeScale;
                    float invRs = 1.0 / max(radSub, 1e-4);
                    float u2Sub = dot(subDelta, subDelta) * (invRs * invRs);
                    if (u2Sub < 1.0)
                    {
                        float uS = sqrt(u2Sub);
                        float subKeep = smoothstep(0.24, 0.56, subH) * aboveDrop;
                        maskSub = (1.0 - smoothstep(0.74, 1.0, uS)) * subKeep;
                        hSub = sqrt(max(1.0 - u2Sub, 0.0)) * (maskSub * 0.78);
                        gradSub = (-subDelta * invRs) * (maskSub * 0.85);
                    }
                }

                float trailHalfW = radMain * (0.90 - 0.56 * trailAge);
                float dxTrack = abs(gv.x - trackXHere);
                float rawTrail = (1.0 - smoothstep(trailHalfW * 0.14, trailHalfW * 1.42, dxTrack))
                               * smoothstep(-0.01, 0.04, trailDist)
                               * (1.0 - smoothstep(0.28, 0.98, trailAge))
                               * activeProb;
                float fogTrail = max(rawTrail, maskMain);

                float hCell = hMain + hSub * (1.0 - hMain);
                float2 gCell = gradMain * (1.0 - hSub) + gradSub * (1.0 - hMain);
                float mCell = saturate(maskMain + maskSub * (1.0 - maskMain));

                res.grad = res.grad * (1.0 - hCell) + gCell * (1.0 - res.height);
                res.height = res.height + hCell * (1.0 - res.height);
                res.mask = saturate(res.mask + mCell * (1.0 - res.mask));
                res.trailClear = max(res.trailClear, saturate(fogTrail));
            }

            return res;
        }

        // Stereo-shared head-locked diving visor UV (placed 0.48m in front of cyclopean head center):
        // Eliminates ~15-deg divergent wall-eyed disparity on canted VR headsets (Index/Quest3/Pimax)
        // while remaining 100% identical to screen UV on Desktop!
        float2 EvaluateStereoSharedVisorUV(float3 worldRay, float2 fallbackScreenUV)
        {
            #if defined(USING_STEREO_MATRICES)
                float3 headPos = 0.5 * (unity_StereoWorldSpaceCameraPos[0] + unity_StereoWorldSpaceCameraPos[1]);
                float3 headRight = normalize(unity_StereoMatrixV[0][0].xyz + unity_StereoMatrixV[1][0].xyz);
                float3 headUp    = normalize(unity_StereoMatrixV[0][1].xyz + unity_StereoMatrixV[1][1].xyz);
                float3 headFwd   = -normalize(unity_StereoMatrixV[0][2].xyz + unity_StereoMatrixV[1][2].xyz);
                float3 rayDir = normalize(worldRay);
                float3 eyeOff = _WorldSpaceCameraPos - headPos;
                float rayFwd = max(dot(rayDir, headFwd), 0.15);
                float tPlane = max(0.48 - dot(eyeOff, headFwd), 0.15) / rayFwd;
                float3 pVisor = eyeOff + rayDir * tPlane;
                float vz = max(dot(pVisor, headFwd), 0.15);
                float projScale = clamp(abs(UNITY_MATRIX_P[1][1]), 0.5, 2.5);
                float aspect = clamp(abs(UNITY_MATRIX_P[1][1]) / max(abs(UNITY_MATRIX_P[0][0]), 1e-4), 0.5, 3.0);
                return float2(
                    0.5 + 0.5 * (dot(pVisor, headRight) / vz) * (projScale / aspect),
                    0.5 + 0.5 * (dot(pVisor, headUp)    / vz) * projScale);
            #else
                return fallbackScreenUV;
            #endif
        }

        float4 EvaluatePostSurfaceWetGlass(
            float2 baseScreenUV,
            float2 visorUV,
            float2 screenPixelPos,
            float lensWet,
            float time,
            float3 sunDirWS,
            float3 sunCol,
            float3 ambientSH)
        {
            float aspect = clamp(abs(UNITY_MATRIX_P[1][1]) / max(abs(UNITY_MATRIX_P[0][0]), 1e-4), 0.5, 3.0);
            float sizeRatio = clamp((_LensDropletSize > 1e-3) ? _LensDropletSize : 0.66, 0.35, 1.80);
            float2 glassUV = (visorUV - 0.5) * float2(aspect, 1.0) / sizeRatio;
            float baseScale = clamp(_LensDropletScale, 2.5, 18.0) * 0.64;

            VRCWaterGlassDropResult dStatFine = EvaluateStaticCondensationLayer(glassUV, baseScale * 4.8, lensWet, 0.13);
            VRCWaterGlassDropResult dStatMed  = EvaluateStaticCondensationLayer(glassUV, baseScale * 2.6, lensWet, 2.41);
            float stH = dStatFine.height + dStatMed.height * (1.0 - dStatFine.height);
            float2 stG = dStatFine.grad * (1.0 - dStatMed.height) + dStatMed.grad * (1.0 - dStatFine.height);
            float stM = saturate(dStatFine.mask + dStatMed.mask * (1.0 - dStatFine.mask));

            VRCWaterGlassDropResult dMed = EvaluateSlidingDropLayer(
                glassUV + float2(0.37, 0.21), baseScale * 1.48, 0.66, 1.0, lensWet, time);
            VRCWaterGlassDropResult dHero = EvaluateSlidingDropLayer(
                glassUV, baseScale * 0.96, 0.86, 2.0, lensWet, time);

            float trailClear = saturate(max(dHero.trailClear, dMed.trailClear * 0.88) * _LensTrailPersistence);
            float staticKeep = 1.0 - trailClear * 0.94;
            stH *= staticKeep;
            stM *= staticKeep;
            stG *= staticKeep;

            float h01 = stH + dMed.height * (1.0 - stH);
            float2 g01 = stG * (1.0 - dMed.height) + dMed.grad * (1.0 - stH);
            float m01 = saturate(stM + dMed.mask * (1.0 - stM));

            float hTot = h01 + dHero.height * (1.0 - h01);
            float2 gTot = g01 * (1.0 - dHero.height) + dHero.grad * (1.0 - h01);
            float mTot = saturate(m01 + dHero.mask * (1.0 - m01));

            float mistLevel = smoothstep(0.10, 0.88, lensWet) * saturate(_LensFogStrength);
            float blurAmount = mistLevel * (1.0 - trailClear * 0.96) * (1.0 - mTot * 0.98);

            float sheetDrain = smoothstep(0.66, 1.0, lensWet);
            float2 sheetWaver = float2(0.0, 0.0);
            if (sheetDrain > 1e-3)
            {
                float w1 = VRCWater_ValueNoise2DGrad(float2(glassUV.x * 4.5, glassUV.y * 2.0 + time * 2.2)).x - 0.5;
                float w2 = VRCWater_ValueNoise2DGrad(float2(glassUV.x * 4.5 + 7.1, glassUV.y * 2.0 + time * 2.2)).x - 0.5;
                sheetWaver = float2(w1 * (0.005 / aspect), w2 * 0.007) * sheetDrain;
            }

            float3 wetGlassCol;
            float blurRad = blurAmount * 0.0185;
            if (blurRad > 0.0004)
            {
                float ign = VRCWater_EvaluateIGN(screenPixelPos);
                float baseAng = ign * 6.2831853;
                const float goldenAng = 2.39996323;
                float invAspect = 1.0 / max(aspect, 0.25);

                float3 accum = float3(0.0, 0.0, 0.0);
                [unroll]
                for (int k = 0; k < 16; k++)
                {
                    float fk = ((float)k + 0.5) / 16.0;
                    float rk = sqrt(fk) * blurRad;
                    float ang = (float)k * goldenAng + baseAng;
                    float2 offset = float2(cos(ang) * invAspect, sin(ang)) * rk;
                    accum += SampleUnderwaterGrab(baseScreenUV + offset + sheetWaver);
                }
                wetGlassCol = accum * (1.0 / 16.0);
            }
            else
            {
                wetGlassCol = SampleUnderwaterGrab(baseScreenUV + sheetWaver);
            }

            float mistVeil = blurAmount * 0.016;
            wetGlassCol = wetGlassCol * (1.0 - mistVeil * 0.14) + (ambientSH + sunCol * 0.25) * (mistVeil * 0.42);

            float3 finalCol = wetGlassCol;
            if (mTot > 0.004)
            {
                float refrScale = 0.056 * (0.50 + 0.50 * lensWet) * lerp(0.55, 1.25, saturate((sizeRatio - 0.35) / 1.45));
                float2 refrOffset = float2(gTot.x * (refrScale / max(aspect, 0.25)), gTot.y * refrScale);

                const float ca = 0.040;
                float3 dropRefr = float3(
                    SampleUnderwaterGrab(baseScreenUV + refrOffset * (1.0 + ca)).r,
                    SampleUnderwaterGrab(baseScreenUV + refrOffset).g,
                    SampleUnderwaterGrab(baseScreenUV + refrOffset * (1.0 - ca)).b);

                float2 nXY = -gTot * 0.88;
                float nZ = sqrt(max(1.0 - min(dot(nXY, nXY), 0.985), 0.015));
                float3 nDrop = normalize(float3(nXY.x, nXY.y, nZ));

                float3 sunVS = mul((float3x3)UNITY_MATRIX_V, sunDirWS);
                float3 lightVS = normalize(lerp(float3(-0.24, 0.84, 0.49), normalize(float3(sunVS.x, max(sunVS.y, 0.35), max(sunVS.z, 0.35))), 0.55));
                float3 halfVS = normalize(lightVS + float3(0.0, 0.0, 1.0));

                float NdotH = saturate(dot(nDrop, halfVS));
                float specGlint = (pow(NdotH, 110.0) * 1.65 + pow(NdotH, 16.0) * 0.14) * mTot;

                float edgeRim = smoothstep(0.24, 0.90, 1.0 - nDrop.z);
                float upperBias = 0.65 + 0.35 * saturate(nDrop.y * 0.80 + 0.25);
                float meniscusDarken = 1.0 - smoothstep(0.45, 0.92, 1.0 - nDrop.z) * (0.32 * upperBias) * mTot;
                float bottomCausticBase = saturate(-nDrop.y * 0.92 + 0.14);
                float bottomCaustic = (bottomCausticBase > 1e-5 ? pow(bottomCausticBase, 2.6) : 0.0) * edgeRim * 0.36 * mTot;

                float3 lightTint = saturate(sunCol * 0.65 + ambientSH * 0.45 + float3(0.24, 0.26, 0.28));
                float3 dropShaded = dropRefr * (meniscusDarken * float3(0.970, 0.992, 1.0))
                                  + lightTint * (specGlint + bottomCaustic);

                finalCol = lerp(wetGlassCol, dropShaded, mTot);
            }

            float glassAlpha = saturate(max(smoothstep(0.0, 0.18, lensWet) * saturate(blurAmount * 2.2 + sheetDrain * 0.8), mTot));
            return float4(finalCol, glassAlpha);
        }

        float EvaluateBoxContainFade(float3 camLocalPos)
        {
            float maxCamOS = max(abs(camLocalPos.x), max(abs(camLocalPos.y), abs(camLocalPos.z)));
            return 1.0 - smoothstep(0.455, 0.495, maxCamOS);
        }

        bool IsInsidePoolBoundsXZ(float2 xz)
        {
            if (_PoolBounds.z > _PoolBounds.x && _PoolBounds.w > _PoolBounds.y)
            {
                if (xz.x < _PoolBounds.x || xz.x > _PoolBounds.z || xz.y < _PoolBounds.y || xz.y > _PoolBounds.w)
                {
                    return false;
                }
            }
            return true;
        }
        ENDCG

        // =========================================================================
        // PASS 0: Water Surface FRONT FACE pixels (Stencil == 128) -> ALWAYS DRY AIR!
        // Draws ONLY the upper half of the unified GoPro-dome meniscus right along
        // signedBelowNear == 0 and post-surfacing wet-glass droplets while drying!
        // =========================================================================
        Pass
        {
            Name "UNDERWATER_FRONTFACE_WETGLASS"
            Tags { "LightMode" = "ForwardBase" }

            Cull Front
            ZWrite Off
            ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha

            // ReadMask 240 (192 | 32 | 16) skips BOTH CutMask dry boat hulls (32) AND AquariumSide submerged glass (16) in hardware!
            Stencil
            {
                Ref 128
                ReadMask 240
                Comp Equal
            }

            CGPROGRAM
            #pragma target 4.5
            #pragma vertex vertUnder
            #pragma fragment fragFrontWetGlass
            #pragma multi_compile_fwdbase
            #pragma multi_compile_instancing
            #pragma shader_feature_local _USE_INTERACTIVE_RIPPLES
            #pragma shader_feature_local _USE_OCEAN_MODE

            half4 fragFrontWetGlass(v2fUnder i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                float boxContainFade = EvaluateBoxContainFade(i.camLocalPos);
                if (boxContainFade <= 1e-4)
                {
                    return half4(0.0, 0.0, 0.0, 0.0);
                }

                float2 baseScreenUV = i.screenPos.xy / max(i.screenPos.w, 1e-5);
                float2 visorUV = EvaluateStereoSharedVisorUV(i.worldRay, baseScreenUV);
                float lensWet = saturate(_UdonVRCWater_LensWetness) * saturate(_LensDropletStrength) * boxContainFade;

                float baseY = EvaluateBaseWaterLevel();
                #if defined(_USE_OCEAN_MODE)
                    float maxWaveBand = VRCWATER_OCEAN_MAX_WAVE_BAND;
                #else
                    float maxWaveBand = _SwellAmplitude * 1.60 + 0.30;
                #endif

                VRCWaterDomeMeniscusSample meniscus = (VRCWaterDomeMeniscusSample)0;
                UNITY_BRANCH
                if (abs(_WorldSpaceCameraPos.y - baseY) < maxWaveBand + 0.35)
                {
                    float safeEyeDepth = max(i.boxEyeDepth, 1e-4);
                    float3 rayPerUnitZ = i.worldRay / safeEyeDepth;
                    float3 nearWorldPos = _WorldSpaceCameraPos + rayPerUnitZ * _ProjectionParams.y;
                    if (IsInsidePoolBoundsXZ(nearWorldPos.xz))
                    {
                        float surfaceY = EvaluateLiveSurfaceHeight(nearWorldPos.xz);
                        float signedBelow = surfaceY - nearWorldPos.y;
                        float nearPlaneHalfH = _ProjectionParams.y / max(abs(UNITY_MATRIX_P[1][1]), 0.1);
                        meniscus = VRCWater_EvaluateDomeMeniscus(
                            signedBelow, nearPlaneHalfH, _WaterlineThickness, visorUV.x, _Time.y * _WaveTimeScale);
                    }
                }

                if (lensWet <= 0.004 && meniscus.bandMask <= 1e-4)
                {
                    return half4(0.0, 0.0, 0.0, 0.0);
                }

                float3 L = VRCWater_SafeLightDir(_WorldSpaceLightPos0.xyz);
                float3 sunCol = _LightColor0.rgb * VRCWater_SunHorizonGate(L);
                float3 ambientSH = max(VRCWater_NightAmbient(L, _LightColor0.rgb), ShadeSH9(half4(0, 1, 0, 1)));

                float3 baseCol = SampleUnderwaterGrab(baseScreenUV);
                float outAlpha = 0.0;
                if (lensWet > 0.004)
                {
                    float4 glassRes = EvaluatePostSurfaceWetGlass(baseScreenUV, visorUV, i.pos.xy, lensWet, _Time.y, L, sunCol, ambientSH);
                    baseCol = lerp(baseCol, glassRes.rgb, glassRes.a);
                    outAlpha = glassRes.a;
                }

                if (meniscus.bandMask > 1e-4)
                {
                    baseCol = ApplyUnifiedDomeMeniscus(baseCol, baseScreenUV, meniscus, ambientSH, sunCol);
                    outAlpha = max(outAlpha, meniscus.bandMask * boxContainFade);
                }
                return half4(baseCol, saturate(outAlpha));
            }
            ENDCG
        }

        // =========================================================================
        // PASS 1: Water Surface BACK FACE pixels (Stencil == 64) -> ALREADY SHADED!
        // VRCWater_Surface Pass 2 already applied exact millimeter-accurate
        // VRCWater_EvaluateUnderwaterMedium + 14-step God Rays at exact waterEyeDepth!
        // So Pass 1 applies ZERO double-fogging — ONLY gentle underwater lens waver
        // + the lower half of the unified GoPro-dome meniscus right along signedBelowNear == 0!
        // =========================================================================
        Pass
        {
            Name "UNDERWATER_BACKFACE_SUBMERGED"
            Tags { "LightMode" = "ForwardBase" }

            Cull Front
            ZWrite Off
            ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha

            Stencil
            {
                Ref 64
                ReadMask 240
                Comp Equal
            }

            CGPROGRAM
            #pragma target 4.5
            #pragma vertex vertUnder
            #pragma fragment fragBackUnderwater
            #pragma multi_compile_fwdbase
            #pragma multi_compile_instancing
            #pragma shader_feature_local _USE_INTERACTIVE_RIPPLES
            #pragma shader_feature_local _USE_OCEAN_MODE

            half4 fragBackUnderwater(v2fUnder i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                float boxContainFade = EvaluateBoxContainFade(i.camLocalPos);
                if (boxContainFade <= 1e-4)
                {
                    return half4(0.0, 0.0, 0.0, 0.0);
                }

                float baseY = EvaluateBaseWaterLevel();
                #if defined(_USE_OCEAN_MODE)
                    float maxWaveBand = VRCWATER_OCEAN_MAX_WAVE_BAND;
                #else
                    float maxWaveBand = _SwellAmplitude * 1.60 + 0.30;
                #endif
                // Deep underwater fast-path: Pass 1 ONLY renders the near-plane meniscus — skip 5-iter solver when far from surface!
                if (abs(_WorldSpaceCameraPos.y - baseY) >= maxWaveBand + 0.35)
                {
                    return half4(0.0, 0.0, 0.0, 0.0);
                }

                float safeEyeDepth = max(i.boxEyeDepth, 1e-4);
                float3 rayPerUnitZ = i.worldRay / safeEyeDepth;
                float3 nearWorldPos = _WorldSpaceCameraPos + rayPerUnitZ * _ProjectionParams.y;
                float2 baseScreenUV = i.screenPos.xy / max(i.screenPos.w, 1e-5);
                float2 visorUV = EvaluateStereoSharedVisorUV(i.worldRay, baseScreenUV);
                float t = _Time.y * _WaveTimeScale;

                float surfaceY = EvaluateLiveSurfaceHeight(nearWorldPos.xz);
                float signedBelow = surfaceY - nearWorldPos.y;
                float nearPlaneHalfH = _ProjectionParams.y / max(abs(UNITY_MATRIX_P[1][1]), 0.1);

                VRCWaterDomeMeniscusSample meniscus = (VRCWaterDomeMeniscusSample)0;
                if (IsInsidePoolBoundsXZ(nearWorldPos.xz))
                {
                    meniscus = VRCWater_EvaluateDomeMeniscus(
                        signedBelow, nearPlaneHalfH, _WaterlineThickness, visorUV.x, t);
                }

                // Surface Pass 2 (Stencil == 64) ALREADY shaded exact underwater medium + God Rays directly into MSAA subsamples!
                // Never sample _VRCWaterUnderwaterGrabTex via liquidWaver here: shifting UV down across the 6000m horizon edge
                // reads raw un-shaded bright Skybox from Stencil==0 pixels and creates a 1px pale-blue dashed horizon line!
                // Draw ONLY the unified GoPro-dome waterline meniscus right at the camera lens (meniscus.bandMask > 1e-4).
                if (meniscus.bandMask <= 1e-4)
                {
                    return half4(0.0, 0.0, 0.0, 0.0);
                }

                float3 col = SampleUnderwaterGrab(baseScreenUV);
                float3 L = VRCWater_SafeLightDir(_WorldSpaceLightPos0.xyz);
                float3 sunCol = _LightColor0.rgb * VRCWater_SunHorizonGate(L);
                float3 ambientSH = max(VRCWater_NightAmbient(L, _LightColor0.rgb), ShadeSH9(half4(0, 1, 0, 1)));
                col = ApplyUnifiedDomeMeniscus(col, baseScreenUV, meniscus, ambientSH, sunCol);
                float alpha = saturate(meniscus.bandMask * boxContainFade);
                return half4(col, alpha);
            }
            ENDCG
        }

        // =========================================================================
        // PASS 2: Open pixels with NO water surface mesh (Stencil == 0)
        // Uses EXACT SAME signedBelowNear == 0 split & VRCWater_EvaluateUnderwaterMedium
        // as VRCWater_Surface Pass 1/2 -> 0.0px seam & 0.000 underwater color jump!
        // =========================================================================
        Pass
        {
            Name "UNDERWATER_OPEN_NO_SURFACE"
            Tags { "LightMode" = "ForwardBase" }

            Cull Front
            ZWrite Off
            ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha

            Stencil
            {
                Ref 0
                ReadMask 240
                Comp Equal
            }

            CGPROGRAM
            #pragma target 4.5
            #pragma vertex vertUnder
            #pragma fragment fragUnder
            #pragma multi_compile_fwdbase
            #pragma multi_compile_instancing
            #pragma shader_feature_local _USE_CAUSTICS
            #pragma shader_feature_local _USE_CAUSTICS_TEXTURE
            #pragma shader_feature_local _USE_INTERACTIVE_RIPPLES
            #pragma shader_feature_local _USE_OCEAN_MODE

            half4 fragUnder(v2fUnder i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                float boxContainFade = EvaluateBoxContainFade(i.camLocalPos);
                if (boxContainFade <= 1e-4)
                {
                    return half4(0.0, 0.0, 0.0, 0.0);
                }

                float baseY = EvaluateBaseWaterLevel();
                #if defined(_USE_OCEAN_MODE)
                    float maxWaveBand = VRCWATER_OCEAN_MAX_WAVE_BAND;
                #else
                    float maxWaveBand = _SwellAmplitude * 1.60 + 0.30;
                #endif
                float lensWetRaw = saturate(_UdonVRCWater_LensWetness) * saturate(_LensDropletStrength) * boxContainFade;
                if (_WorldSpaceCameraPos.y > baseY + maxWaveBand + 0.35 && lensWetRaw <= 0.004)
                {
                    return half4(0.0, 0.0, 0.0, 0.0);
                }

                float safeEyeDepth = max(i.boxEyeDepth, 1e-4);
                float3 rayPerUnitZ = i.worldRay / safeEyeDepth;
                float rayUnitLen = length(rayPerUnitZ);
                float3 rayDir = rayPerUnitZ / max(rayUnitLen, 1e-5);

                float3 nearWorldPos = _WorldSpaceCameraPos + rayPerUnitZ * _ProjectionParams.y;
                bool insideBounds = IsInsidePoolBoundsXZ(nearWorldPos.xz);

                // Fast-path skip 5-iter waterline solver when camera is well below or well above the wave envelope
                float surfaceY = (abs(_WorldSpaceCameraPos.y - baseY) < maxWaveBand + 0.35)
                    ? EvaluateLiveSurfaceHeight(nearWorldPos.xz)
                    : baseY;
                float signedBelow = surfaceY - nearWorldPos.y;
                float nearPlaneHalfH = _ProjectionParams.y / max(abs(UNITY_MATRIX_P[1][1]), 0.1);
                float2 baseScreenUV = i.screenPos.xy / max(i.screenPos.w, 1e-5);
                float2 visorUV = EvaluateStereoSharedVisorUV(i.worldRay, baseScreenUV);
                float t = _Time.y * _WaveTimeScale;

                // Pixel-exact anti-aliased split locked 1:1 with VRCWater_Surface Pass 1/2 clip(signedBelow == 0)!
                float aaSpan = max(fwidth(signedBelow) * 0.75, nearPlaneHalfH * 0.0018);
                float underwaterMask = smoothstep(-aaSpan, aaSpan, signedBelow) * (insideBounds ? 1.0 : 0.0) * boxContainFade;

                VRCWaterDomeMeniscusSample meniscus = (VRCWaterDomeMeniscusSample)0;
                if (insideBounds && boxContainFade > 1e-4)
                {
                    meniscus = VRCWater_EvaluateDomeMeniscus(
                        signedBelow, nearPlaneHalfH, _WaterlineThickness, visorUV.x, t);
                }

                bool isSkyRaw = false;
                float sceneEyeDepthRaw = VRCWater_SampleSceneLinearEyeDepth(baseScreenUV, isSkyRaw);

                float waverSafe = smoothstep(0.0, max(nearPlaneHalfH * 0.16, 0.008), signedBelow);
                float2 liquidWaver = float2(
                    sin(baseScreenUV.y * 14.0 + t * 1.45) + 0.5 * cos(baseScreenUV.x * 9.0 - t * 1.1),
                    cos(baseScreenUV.x * 12.0 - t * 1.30) + 0.5 * sin(baseScreenUV.y * 11.0 + t * 1.2))
                    * (_UnderwaterDistortion * underwaterMask * waverSafe);
                if (waverSafe < 0.99)
                {
                    liquidWaver.y = min(liquidWaver.y, 0.0);
                }

                float2 distortedUV = saturate(baseScreenUV + liquidWaver);
                bool isSkyOrMissing = isSkyRaw;
                float sceneEyeDepth = sceneEyeDepthRaw;
                if (dot(liquidWaver, liquidWaver) > 1e-10)
                {
                    sceneEyeDepth = VRCWater_SampleSceneLinearEyeDepth(distortedUV, isSkyOrMissing);
                    // A distortion tap can cross the silhouette of a nearby object.
                    // Retain its real colour and distance instead of fogging it as sky.
                    if (isSkyOrMissing && !isSkyRaw)
                    {
                        distortedUV = baseScreenUV;
                        sceneEyeDepth = sceneEyeDepthRaw;
                        isSkyOrMissing = false;
                    }
                }
                float3 sceneBg = SampleUnderwaterGrab(distortedUV);

                // Exact travel distance:
                // - Opaque seabed/walls/pier: exact sceneEyeDepth * rayUnitLen
                // - Open-ocean abyss or far-clipped sky while submerged (signedBelow > 0):
                //   C0-continuous analytic ray-to-surface exit distance (ZERO hard step at rayDir.y == 0.02!)
                // The ray cannot stay underwater beyond the enclosing volume.
                float maxAbyss = min(max(_FallbackUnderwaterDist, 1.0), length(i.worldRay));
                float estAbyssDist = (rayDir.y > 1e-4)
                    ? clamp(max(signedBelow, 0.015) / rayDir.y, _ProjectionParams.y, maxAbyss)
                    : maxAbyss;
                float travelDist = isSkyOrMissing ? estAbyssDist : (sceneEyeDepth * rayUnitLen);

                float bedWeight = 0.0;
                UNITY_BRANCH
                if (underwaterMask > 0.0 && VRCWater_UseLakeBed(isSkyOrMissing))
                {
                    float limit = length(i.worldRay);
                    if (rayDir.y > 1e-4)
                        limit = min(limit, max(0.0, surfaceY - _WorldSpaceCameraPos.y) / rayDir.y);
                    float bedT, clearPath;
                    bedWeight = VRCWater_TraceLakeBed(_WorldSpaceCameraPos, rayDir, limit, false, bedT, clearPath);
                    if (bedWeight > 0.0)
                    {
                        travelDist = lerp(travelDist, bedT, bedWeight);
                        sceneEyeDepthRaw = travelDist / max(rayUnitLen, 1e-5);
                        isSkyRaw = false;
                    }
                }

                if (_UnderwaterDepthDebug > 0.5 && underwaterMask > 0.0)
                {
                    float intensity = 0.25 + 0.75 * saturate(travelDist / 20.0);
                    float3 marker = isSkyOrMissing ? float3(1.0, 0.16, 0.0) : float3(0.0, 0.85, 1.0);
                    marker = lerp(marker, float3(0.0, 1.0, 0.18), bedWeight);
                    return half4(marker * intensity, underwaterMask);
                }

                float3 L = VRCWater_SafeLightDir(_WorldSpaceLightPos0.xyz);
                float3 gatedSunCol = _LightColor0.rgb * VRCWater_SunHorizonGate(L);
                float3 ambientSH = max(VRCWater_NightAmbient(L, _LightColor0.rgb), ShadeSH9(half4(0, 1, 0, 1)));

                // Quad-coherent underwater floor caustics (paired with undistorted sceneEyeDepthRaw matching rayPerUnitZ!)
                float3 hitPos = _WorldSpaceCameraPos + rayPerUnitZ * sceneEyeDepthRaw;
                VRCWaterDepthInfo dInfo = (VRCWaterDepthInfo)0;
                dInfo.depthValid = (underwaterMask > 1e-4) && !isSkyRaw && (hitPos.y < surfaceY + 0.08);
                dInfo.sceneEyeDepth = sceneEyeDepthRaw;
                dInfo.waterEyeDepth = sceneEyeDepthRaw;
                dInfo.bottomWorldPos = hitPos;
                dInfo.verticalDepth = max(0.0, surfaceY - hitPos.y);
                dInfo.opticalDepth = dInfo.verticalDepth;

                float2 rippleSlope = float2(0.0, 0.0);
                float rippleCurv = 0.0;
                float3 swellNormalWS = float3(0.0, 1.0, 0.0);
                if (dInfo.depthValid)
                {
                    VRCWaterInteractionSample inter = VRCWater_SampleInteractionFragmentEx(float3(hitPos.x, surfaceY, hitPos.z), false);
                    rippleSlope = inter.slopeXZ;
                    rippleCurv = inter.curvature;
                    float2 swellGrad = EvaluatePoolSwellHeightAndGradUnder(hitPos.xz, _Time.y).yz;
                    swellNormalWS = normalize(float3(-swellGrad.x, 1.0, -swellGrad.y));
                }
                float3 underwaterCaustics = VRCWater_EvaluateCaustics(
                    dInfo,
                    sceneBg,
                    L,
                    gatedSunCol,
                    swellNormalWS,
                    rippleSlope,
                    rippleCurv,
                    t);

                if (isSkyOrMissing) underwaterCaustics *= bedWeight;
                float lensWet = lensWetRaw * (1.0 - underwaterMask);

                // Early-out AFTER quad-coherent derivatives if pixel is pure dry air
                if (underwaterMask <= 1e-4 && meniscus.bandMask <= 1e-4 && lensWet <= 0.004)
                {
                    return half4(0.0, 0.0, 0.0, 0.0);
                }

                float4 glassRes = float4(sceneBg, 0.0);
                if (lensWet > 0.004)
                {
                    glassRes = EvaluatePostSurfaceWetGlass(baseScreenUV, visorUV, i.pos.xy, lensWet, _Time.y, L, gatedSunCol, ambientSH);
                }

                // Pass exact mean water level (baseY) matching VRCWater_Surface Pass 2 (i.restWorldPos.y) bit-for-bit!
                float3 litSubmergedBg = max(sceneBg * 0.24, sceneBg + underwaterCaustics * (0.18 + 0.82 * saturate(sceneBg * 1.45)));
                float3 absorbedUnderwater = VRCWater_EvaluateUnderwaterMediumWithDust(
                    litSubmergedBg,
                    travelDist,
                    i.pos.xy,
                    _WorldSpaceCameraPos,
                    rayDir,
                    baseY,
                    L,
                    _LightColor0.rgb,
                    VRCWater_UnderwaterAmbient(ambientSH, L, _LightColor0.rgb, _UnderwaterScatterColor.rgb),
                    _UnderwaterAbsorptionColor.rgb,
                    _UnderwaterAbsorptionDensity,
                    _UnderwaterScatterColor.rgb,
                    _UnderwaterScatterIntensity,
                    _GodRaysIntensity,
                    _GodRaysScale,
                    _UnderwaterDustIntensity,
                    _UnderwaterDustScale,
                    t);

                float3 bodyCol = lerp(glassRes.rgb, absorbedUnderwater, underwaterMask);
                float3 finalColor = ApplyUnifiedDomeMeniscus(bodyCol, baseScreenUV, meniscus, ambientSH, gatedSunCol);
                float finalAlpha = saturate(max(max(underwaterMask, meniscus.bandMask * boxContainFade), glassRes.a * (1.0 - underwaterMask)));
                return half4(finalColor, finalAlpha);
            }
            ENDCG
        }
    }
}
