Shader "VRCWater/AquariumSide"
{
    // Wave 2 Track 6 (v0.9.8 RF-W2-01): Glass Aquarium Side-Wall & Submerged Underwater Observation Window Shader.
    // Two-Pass Hardware Stencil Architecture at Queue = Transparent-6 (2994):
    //   - Pass 0 (AQUARIUM_SUBMERGED_CROSS_SECTION): Clips strictly at the live 3D wave waterline (signedBelow < -2mm)
    //     and writes Stencil Bit 4 (Ref 16, WriteMask 16) ONLY on submerged glass! Thus VRCWater/Surface (2996) renders
    //     100% of the top water surface behind the dry upper half of the glass right down to the exact 3D meniscus line
    //     with ZERO missing-water cutout and ZERO severed underwater pillar parallax! Also intersects upward view rays
    //     with the underside of the water surface (Snell's Window + shimmering Total Internal Reflection ceiling).
    //   - Pass 1 (AQUARIUM_DRY_UPPER_GLASS): Renders subtle architectural glass Fresnel & sun glints above the waterline
    //     WITHOUT writing Stencil Bit 4 (16), keeping the water surface behind the upper glass completely intact.
    Properties
    {
        [Header(Waterline Level and Tank Bounds)]
        _WaterLevel ("Fallback Water Surface World Y", Float) = 0.0
        [Toggle] _UseGlobalWaterLevel ("Sync Water Level with Udon Flux", Float) = 1
        _MaxTankDepth ("Max Interior Water Optical Path (m)", Range(0.5, 80.0)) = 18.0
        _FallbackTankDepth ("Open Abyss Fallback Distance (m)", Range(2.0, 60.0)) = 16.0

        [Header(Architectural Glass and Capillary Meniscus)]
        _GlassTint ("Dry Architectural Glass Tint", Color) = (0.94, 0.98, 1.00, 1.0)
        _GlassReflectivity ("Glass Fresnel Reflectivity", Range(0.0, 1.0)) = 0.34
        _GlassRefraction ("Submerged Glass IOR Refraction", Range(0.0, 0.08)) = 0.012
        _MeniscusThickness ("Side-Glass Meniscus Band Height (m)", Range(0.004, 0.045)) = 0.016
        _MeniscusColor ("Capillary Meniscus Rim Color", Color) = (0.80, 0.96, 1.0, 1.0)

        [Header(Underwater Optical Medium and God Rays)]
        _UnderwaterAbsorptionColor ("Beer-Lambert Absorption Tint", Color) = (0.46, 0.85, 0.94, 1.0)
        _UnderwaterAbsorptionDensity ("Absorption Density", Range(0.01, 1.5)) = 0.38
        _UnderwaterScatterColor ("In-Scattering Veil Color", Color) = (0.055, 0.28, 0.40, 1.0)
        _UnderwaterScatterIntensity ("In-Scattering Intensity", Range(0.0, 1.5)) = 0.42
        _GodRaysIntensity ("Volumetric God Rays Intensity", Range(0.0, 2.5)) = 0.85
        _GodRaysScale ("God Rays Curtain Scale", Range(0.2, 4.0)) = 0.55
        _UnderwaterDustIntensity ("Suspended Marine Dust Motes", Range(0.0, 2.0)) = 0.48
        _UnderwaterDustScale ("Marine Dust Spatial Scale", Range(0.3, 4.0)) = 1.05

        [Header(Submerged 3D Caustics)]
        [Toggle(_USE_CAUSTICS)] _UseCaustics ("Enable Interior 3D Sun Caustics", Float) = 1
        [Toggle(_USE_CAUSTICS_TEXTURE)] _UseCausticsTexture ("Use Custom Caustics Texture", Float) = 0
        [NoScaleOffset] _CausticsTex ("Custom Caustics Texture", 2D) = "black" {}
        _CausticsTint ("Caustics Tint", Color) = (1.0, 0.91, 0.76, 1.0)
        _CausticsIntensity ("Caustics Intensity", Range(0.0, 4.0)) = 0.45
        _CausticsConservation ("Caustics Energy Conservation", Range(0.0, 1.0)) = 1.0
        _CausticsScale ("Caustics Spatial Scale", Range(0.1, 6.0)) = 1.15
        _CausticsSpeed ("Caustics Evolution Speed", Range(0.0, 4.0)) = 0.68
        _CausticsSharpness ("Caustics Filament Sharpness", Range(0.5, 4.0)) = 1.55
        _CausticsChromaticSplit ("Caustics RGB Dispersion", Range(0.0, 0.15)) = 0.024
        _CausticsShallowFade ("Caustics Shallow Ramp (m)", Range(0.01, 0.8)) = 0.12
        _CausticsDepthFade ("Caustics Extinction Depth (m)", Range(0.5, 25.0)) = 8.5
        _CausticsShadowGate ("Suppress Caustics in Shadows", Range(0.0, 1.0)) = 0.78
        _CausticsRippleDistort ("Ripple Caustics Refraction", Range(0.0, 4.0)) = 0.85
        _CausticsRippleFocus ("Ripple Crest Caustics Focus", Range(0.0, 4.0)) = 0.95

        [Header(Wave and SWE Flux Waterline Sync)]
        _SwellAmplitude ("Pool/Lake Swell Amplitude (m)", Range(0.0, 0.25)) = 0.018
        _SwellScale ("Pool/Lake Swell Scale", Range(0.2, 6.0)) = 1.65
        _SwellSpeed ("Pool/Lake Swell Speed", Range(0.0, 4.0)) = 1.05
        _MicroVertexAmplitude ("Micro Wave Amplitude (m)", Range(0.0, 0.06)) = 0.004
        _MicroRippleScale ("Micro Ripple Scale", Range(0.5, 10.0)) = 2.15
        _MicroRippleSpeed ("Micro Ripple Speed", Range(0.0, 4.0)) = 1.00
        _WaveTimeScale ("Global Wave Time Scale", Range(0.0, 3.0)) = 1.0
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
            "Queue" = "Transparent-6"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
            "ForceNoShadowCasting" = "True"
        }

        GrabPass { "_VRCWaterAquariumGrabTex" }

        CGINCLUDE
        #include "UnityCG.cginc"
        #include "Lighting.cginc"
        #include "../Core/VRCWater_Common.cginc"
        #include "../Core/VRCWater_Interaction.cginc"
        #include "../Core/VRCWater_Caustics.cginc"
        #include "../Core/VRCWater_UnderwaterMedium.cginc"
        #include "../Ocean/VRCWater_Ocean.cginc"

        UNITY_DECLARE_SCREENSPACE_TEXTURE(_VRCWaterAquariumGrabTex);

        float _WaterLevel;
        float _UseGlobalWaterLevel;
        float _UdonVRCWater_WaterLevel;
        float _MaxTankDepth;
        float _FallbackTankDepth;

        half4 _GlassTint;
        float _GlassReflectivity;
        float _GlassRefraction;
        float _MeniscusThickness;
        half4 _MeniscusColor;

        half4 _UnderwaterAbsorptionColor;
        float _UnderwaterAbsorptionDensity;
        half4 _UnderwaterScatterColor;
        float _UnderwaterScatterIntensity;
        float _GodRaysIntensity;
        float _GodRaysScale;
        float _UnderwaterDustIntensity;
        float _UnderwaterDustScale;

        float _SwellAmplitude;
        float _SwellScale;
        float _SwellSpeed;
        float _MicroVertexAmplitude;
        float _MicroRippleScale;
        float _MicroRippleSpeed;
        float _WaveTimeScale;

        struct appdataAq
        {
            float4 vertex : POSITION;
            float3 normal : NORMAL;
            float2 uv     : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct v2fAq
        {
            float4 pos           : SV_POSITION;
            float3 worldPos      : TEXCOORD0;
            float3 worldRay      : TEXCOORD1;
            float4 screenPos     : TEXCOORD2;
            float  glassEyeDepth : TEXCOORD3;
            float3 worldNormal   : TEXCOORD4;
            float2 quadUV        : TEXCOORD5;
            UNITY_FOG_COORDS(6)
            UNITY_VERTEX_INPUT_INSTANCE_ID
            UNITY_VERTEX_OUTPUT_STEREO
        };

        v2fAq vertAquarium(appdataAq v)
        {
            v2fAq o;
            UNITY_INITIALIZE_OUTPUT(v2fAq, o);
            UNITY_SETUP_INSTANCE_ID(v);
            UNITY_TRANSFER_INSTANCE_ID(v, o);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

            float3 worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
            o.pos = UnityObjectToClipPos(v.vertex);
            o.worldPos = worldPos;
            o.worldRay = worldPos - _WorldSpaceCameraPos;
            o.screenPos = ComputeNonStereoScreenPos(o.pos);
            o.glassEyeDepth = -UnityObjectToViewPos(v.vertex).z;
            o.worldNormal = UnityObjectToWorldNormal(v.normal);
            o.quadUV = v.uv;
            UNITY_TRANSFER_FOG(o, o.pos);
            return o;
        }

        float EvaluateBaseLevelAq()
        {
            #if defined(_USE_INTERACTIVE_RIPPLES)
                bool hasGlobal = (_UseGlobalWaterLevel > 0.5) && (_UdonVRCWater_FluxArea.z > 0.001);
                return hasGlobal ? _UdonVRCWater_WaterLevel : _WaterLevel;
            #else
                bool hasGlobal = (_UseGlobalWaterLevel > 0.5) && (abs(_UdonVRCWater_WaterLevel) > 1e-5);
                return hasGlobal ? _UdonVRCWater_WaterLevel : _WaterLevel;
            #endif
        }

        float3 EvaluatePoolSwellAq(float2 xz, float time)
        {
            if (_SwellAmplitude <= 1e-5) return float3(0.0, 0.0, 0.0);
            float t = time * _WaveTimeScale * _SwellSpeed;
            float k = max(_SwellScale, 0.05);
            const float2 d0 = float2( 0.940,  0.342);
            const float2 d1 = float2(-0.766,  0.643);
            const float2 d2 = float2( 0.259, -0.966);
            const float2 d3 = float2(-0.866, -0.500);
            float k0 = k * 0.88, k1 = k * 1.22, k2 = k * 1.65, k3 = k * 2.20;
            float p0 = dot(xz, d0) * k0 + t * 0.95;
            float p1 = dot(xz, d1) * k1 - t * 1.16;
            float p2 = dot(xz, d2) * k2 + t * 1.38;
            float p3 = dot(xz, d3) * k3 - t * 1.62;
            float a0 = _SwellAmplitude * 0.35, a1 = _SwellAmplitude * 0.28;
            float a2 = _SwellAmplitude * 0.21, a3 = _SwellAmplitude * 0.16;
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

        float EvaluateMicroHeightAq(float2 xz, float time)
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

        float3 EvaluateTotalDispAq(float2 xz, float baseY, float time)
        {
            float3 sw = EvaluatePoolSwellAq(xz, time);
            float h = sw.x + EvaluateMicroHeightAq(xz, time);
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

        // Exact 3-step Barzilai-Borwein horizontal inverse matching VRCWater_Surface & UnderwaterOverlay (<1mm seam!)
        float EvaluateAquariumSurfaceY(float2 xz)
        {
            float baseY = EvaluateBaseLevelAq();
            float2 r0 = xz;
            float3 d0 = EvaluateTotalDispAq(r0, baseY, _Time.y);
            float2 e0 = d0.xz;

            float2 r1 = xz - d0.xz;
            float3 d1 = EvaluateTotalDispAq(r1, baseY, _Time.y);
            float2 e1 = r1 + d1.xz - xz;

            float2 dr1 = r1 - r0;
            float2 de1 = e1 - e0;
            float de1Sq = dot(de1, de1);
            float a1 = (de1Sq > 1e-8) ? clamp(dot(dr1, de1) / de1Sq, 0.40, 3.85) : 1.0;
            float2 r2 = r1 - e1 * a1;
            float3 d2 = EvaluateTotalDispAq(r2, baseY, _Time.y);
            float2 e2 = r2 + d2.xz - xz;
            if (dot(e2, e2) < 4e-6) return baseY + d2.y;

            float2 dr2 = r2 - r1;
            float2 de2 = e2 - e1;
            float de2Sq = dot(de2, de2);
            float a2 = (de2Sq > 1e-8) ? clamp(dot(dr2, de2) / de2Sq, 0.40, 3.85) : 1.0;
            float2 r3 = r2 - e2 * a2;
            float3 d3 = EvaluateTotalDispAq(r3, baseY, _Time.y);
            float2 e3 = r3 + d3.xz - xz;

            float2 dr3 = r3 - r2;
            float2 de3 = e3 - e2;
            float de3Sq = dot(de3, de3);
            float a3 = (de3Sq > 1e-8) ? clamp(dot(dr3, de3) / de3Sq, 0.40, 3.85) : 1.0;
            float2 r4 = r3 - e3 * a3;
            float3 d4 = EvaluateTotalDispAq(r4, baseY, _Time.y);
            return baseY + d4.y;
        }

        float3 SampleAquariumGrab(float2 nonStereoUV)
        {
            float2 grabUV = VRCWater_DepthUVToGrabUV(clamp(nonStereoUV, 0.001, 0.999));
            float2 stereoUV = UnityStereoTransformScreenSpaceTex(grabUV);
            return UNITY_SAMPLE_SCREENSPACE_TEXTURE(_VRCWaterAquariumGrabTex, stereoUV).rgb;
        }

        void EvaluateOuterGlassSheen(
            float3 N,
            float3 V,
            float3 L,
            out float glassFresnel,
            out float specGlass,
            out float3 outerSheen)
        {
            float NdotV = saturate(dot(N, V));
            glassFresnel = (0.03 + 0.97 * pow(1.0 - NdotV, 5.0)) * saturate(_GlassReflectivity);
            float3 reflDir = reflect(-V, N);
            half4 envSample = UNITY_SAMPLE_TEXCUBE_LOD(unity_SpecCube0, reflDir, 0.5);
            float3 glassReflRGB = DecodeHDR(envSample, unity_SpecCube0_HDR);

            float3 hSum = L + V;
            float hLenSq = dot(hSum, hSum);
            float sunGate = VRCWater_SunHorizonGate(L);
            specGlass = (hLenSq > 1e-6) ? (pow(saturate(dot(N, hSum * rsqrt(hLenSq))), 240.0) * 0.55 * sunGate) : 0.0;
            outerSheen = glassReflRGB * glassFresnel + _LightColor0.rgb * specGlass;
        }
        ENDCG

        // -------------------------------------------------------------------------
        // Pass 0: Submerged Water Cross-Section + Capillary Meniscus ONLY.
        // Clips strictly at the live 3D waterline (signedBelow < -2mm) BEFORE writing
        // Stencil Bit 4 (16) so VRCWater/Surface (2996) draws 100% of the top water surface
        // behind the upper dry half of the glass with ZERO cutout gap!
        // -------------------------------------------------------------------------
        Pass
        {
            Name "AQUARIUM_SUBMERGED_CROSS_SECTION"
            Tags { "LightMode" = "ForwardBase" }

            Cull Back
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha

            // Tag Bit 4 (16) for submerged aquarium glass — separate from CutMask Bit 5 (32) so UnderwaterSpotlight remains visible through glass!
            Stencil
            {
                Ref 16
                WriteMask 16
                Comp Always
                Pass Replace
            }

            CGPROGRAM
            #pragma target 4.5
            #pragma vertex vertAquarium
            #pragma fragment fragAquariumSubmerged
            #pragma multi_compile_fwdbase
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma shader_feature_local _USE_CAUSTICS
            #pragma shader_feature_local _USE_CAUSTICS_TEXTURE
            #pragma shader_feature_local _USE_INTERACTIVE_RIPPLES
            #pragma shader_feature_local _USE_OCEAN_MODE

            half4 fragAquariumSubmerged(v2fAq i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                // Exact live 3D wave + SWE waterline with +2mm hydrophilic glass contact lip
                float surfY = EvaluateAquariumSurfaceY(i.worldPos.xz) + 0.002;
                float signedBelow = surfY - i.worldPos.y;

                // CRITICAL: Discard dry upper glass pixels BEFORE writing Stencil Bit 4 (16)!
                // Keeps VRCWater/Surface (2996) 100% intact right behind the upper glass down to the exact waterline!
                if (signedBelow < -0.0015)
                {
                    clip(-1.0);
                }

                float3 N = normalize(i.worldNormal);
                float3 V = normalize(_WorldSpaceCameraPos - i.worldPos);
                float3 L = VRCWater_SafeLightDir(_WorldSpaceLightPos0.xyz);
                float3 gatedSunCol = _LightColor0.rgb * VRCWater_SunHorizonGate(L);
                float3 ambientSH = max(float3(0.0, 0.0, 0.0), ShadeSH9(half4(0, 1, 0, 1)));
                float2 baseScreenUV = i.screenPos.xy / max(i.screenPos.w, 1e-5);
                float t = _Time.y * _WaveTimeScale;

                float glassFresnel, specGlass;
                float3 outerGlassSheen;
                EvaluateOuterGlassSheen(N, V, L, glassFresnel, specGlass, outerGlassSheen);

                float menHalf = max(_MeniscusThickness, 0.006);
                float menU = clamp((signedBelow - menHalf * 0.45) / menHalf, -1.2, 1.2);
                float menBell = (abs(menU) < 1.0) ? (0.5 + 0.5 * cos(menU * 3.14159265)) : 0.0;

                // Reconstruct submerged interior world ray behind the glass pane (VR SPI safe!)
                float safeGlassEye = max(i.glassEyeDepth, 1e-4);
                float3 rayPerUnitZ = i.worldRay / safeGlassEye;
                float3 rayDir = normalize(i.worldRay);

                bool isSkyOrMissing = false;
                float rawSceneEye = VRCWater_SampleSceneLinearEyeDepth(baseScreenUV, isSkyOrMissing);
                bool validHit = !isSkyOrMissing;
                float sceneEyeDepth = validHit ? rawSceneEye : (safeGlassEye + _FallbackTankDepth);
                float eyePathInWater = clamp(max(sceneEyeDepth - safeGlassEye, 0.0), 0.0, _MaxTankDepth);
                float rayScale = length(rayPerUnitZ);
                float travelDist = eyePathInWater * rayScale;

                // Check if upward-looking ray from a sunken room hits the UNDERSIDE of the water surface (Snell's Window + TIR)!
                bool hitsWaterCeiling = false;
                float distToCeiling = 1e6;
                if (rayDir.y > 0.001 && signedBelow > 0.002)
                {
                    float d0 = max(surfY - i.worldPos.y, 0.0) / rayDir.y;
                    if (d0 < travelDist + 0.5)
                    {
                        float2 ceilXZ = i.worldPos.xz + rayDir.xz * d0;
                        float ceilSurfY = EvaluateAquariumSurfaceY(ceilXZ);
                        distToCeiling = max(ceilSurfY - i.worldPos.y, 0.0) / rayDir.y;
                        if (distToCeiling < travelDist)
                        {
                            hitsWaterCeiling = true;
                            travelDist = min(distToCeiling, _MaxTankDepth);
                        }
                    }
                }

                // Seamless Waterline-Continuous Liquid Refraction:
                // Zero offset at signedBelow == 0 so underwater pillars/tiles align 1:1 with VRCWater/Surface across the meniscus,
                // ramping smoothly with depth & frame-edge safety so dark window mullions are NEVER pulled into the glass!
                float depthRamp = smoothstep(0.002, 0.32, signedBelow);
                float quadEdgeX = smoothstep(0.0, 0.09, min(i.quadUV.x, 1.0 - i.quadUV.x));
                float quadEdgeY = smoothstep(0.0, 0.09, min(i.quadUV.y, 1.0 - i.quadUV.y));
                float scrEdgeX  = saturate(baseScreenUV.x * 10.0) * saturate((1.0 - baseScreenUV.x) * 10.0);
                float scrEdgeY  = saturate(baseScreenUV.y * 10.0) * saturate((1.0 - baseScreenUV.y) * 10.0);
                float edgeGuard = quadEdgeX * quadEdgeY * sqrt(scrEdgeX * scrEdgeY);

                float3 probePos = i.worldPos + rayDir * min(travelDist, 2.2);
                float2 waveGrad = EvaluatePoolSwellAq(probePos.xz, _Time.y).yz;
                #if defined(_USE_INTERACTIVE_RIPPLES)
                    VRCWaterInteractionSample interRefr = VRCWater_SampleInteractionFragmentEx(float3(probePos.x, surfY, probePos.z), false);
                    waveGrad += interRefr.slopeXZ * 0.45;
                #endif

                float2 viewNormXY = mul((float3x3)UNITY_MATRIX_V, N).xy;
                float2 wavyShift = clamp(waveGrad * 0.045, float2(-0.014, -0.014), float2(0.014, 0.014));
                float2 bevelShift = -viewNormXY * (_GlassRefraction * 0.28 * saturate(travelDist * 0.45));
                float2 refractOffset = (wavyShift + bevelShift) * (depthRamp * edgeGuard);

                float2 refrUV = clamp(baseScreenUV + refractOffset, 0.001, 0.999);
                bool refrSky = false;
                float refrEyeDepth = VRCWater_SampleSceneLinearEyeDepth(refrUV, refrSky);
                bool usedRefrUV = true;
                // Reject shifted UV if it lands on window frame mullions or foreground occluders near/in front of the glass!
                if (!refrSky && refrEyeDepth < safeGlassEye + 0.06)
                {
                    refrUV = baseScreenUV;
                    usedRefrUV = false;
                }

                float3 interiorRGB = float3(0.0, 0.0, 0.0);
                if (hitsWaterCeiling)
                {
                    // Shade shimmering underside of the live water surface: Snell's Window sky refraction + Total Internal Reflection!
                    float2 ceilXZ = i.worldPos.xz + rayDir.xz * travelDist;
                    float2 cGrad = EvaluatePoolSwellAq(ceilXZ, _Time.y).yz;
                    #if defined(_USE_INTERACTIVE_RIPPLES)
                        VRCWaterInteractionSample interCeil = VRCWater_SampleInteractionFragmentEx(float3(ceilXZ.x, surfY, ceilXZ.y), false);
                        cGrad += interCeil.slopeXZ * 0.85;
                    #endif
                    float3 N_down = normalize(float3(cGrad.x, -1.0, cGrad.y));
                    float cosInc = saturate(dot(N_down, -rayDir));
                    float tirMask = 1.0 - smoothstep(0.60, 0.72, cosInc);

                    float3 skyExitDir = refract(rayDir, N_down, 1.333);
                    if (dot(skyExitDir, skyExitDir) < 1e-4) skyExitDir = float3(rayDir.x * 0.3, 0.95, rayDir.z * 0.3);
                    skyExitDir = normalize(float3(skyExitDir.x, max(skyExitDir.y, 0.05), skyExitDir.z));
                    half4 skyEnv = UNITY_SAMPLE_TEXCUBE_LOD(unity_SpecCube0, skyExitDir, 0.25);
                    float3 snellSkyRGB = DecodeHDR(skyEnv, unity_SpecCube0_HDR)
                                       + gatedSunCol * pow(saturate(dot(skyExitDir, L)), 96.0) * 1.4;

                    float3 tirReflDir = reflect(rayDir, N_down);
                    half4 tirEnv = UNITY_SAMPLE_TEXCUBE_LOD(unity_SpecCube0, float3(tirReflDir.x, abs(tirReflDir.y) * 0.35 + 0.08, tirReflDir.z), 1.5);
                    float3 tirFloorGlow = (_UnderwaterAbsorptionColor.rgb * 0.42 + _UnderwaterScatterColor.rgb * 0.85)
                                        * (ambientSH + gatedSunCol * 0.55)
                                        + DecodeHDR(tirEnv, unity_SpecCube0_HDR) * 0.28;
                    float snellD = (cosInc - 0.66) * 14.0;
                    float snellRim = exp(-(snellD * snellD)) * 0.32;
                    interiorRGB = (lerp(snellSkyRGB, tirFloorGlow, tirMask) + _MeniscusColor.rgb * snellRim) * _GlassTint.rgb;
                }
                else
                {
                    interiorRGB = SampleAquariumGrab(refrUV) * _GlassTint.rgb;
                }

                // Quad-coherent 3D sunlit caustics (hoisted out of divergent pixel branches for exact ddx/ddy/fwidth!)
                #if defined(_USE_CAUSTICS)
                {
                    bool useRefrDepth = usedRefrUV && !refrSky && (refrEyeDepth > safeGlassEye + 0.02);
                    float cEyeDepth = useRefrDepth ? refrEyeDepth : sceneEyeDepth;
                    float2 deltaRefrUV = useRefrDepth ? (refrUV - baseScreenUV) : float2(0.0, 0.0);
                    float3 cRayPerZ = rayPerUnitZ
                        + UNITY_MATRIX_V[0].xyz * (deltaRefrUV.x * (2.0 / max(abs(UNITY_MATRIX_P[0][0]), 0.5)))
                        + UNITY_MATRIX_V[1].xyz * (deltaRefrUV.y * (2.0 / max(abs(UNITY_MATRIX_P[1][1]), 0.5)));
                    float3 hitWorldPos = _WorldSpaceCameraPos + cRayPerZ * cEyeDepth;
                    float hitSubDepth = surfY - hitWorldPos.y;
                    bool causticsValid = (!hitsWaterCeiling) && (useRefrDepth || validHit) && (cEyeDepth > safeGlassEye + 0.02) && (hitSubDepth > 0.005);

                    VRCWaterDepthInfo dInfo = (VRCWaterDepthInfo)0;
                    dInfo.depthValid = causticsValid;
                    dInfo.sceneEyeDepth = cEyeDepth;
                    dInfo.waterEyeDepth = safeGlassEye;
                    dInfo.bottomWorldPos = hitWorldPos;
                    dInfo.verticalDepth = max(hitSubDepth, 0.0);
                    dInfo.opticalDepth = travelDist;

                    float2 rSlope = float2(0.0, 0.0);
                    float rCurv = 0.0;
                    float3 swellNormalWS = float3(0.0, 1.0, 0.0);
                    if (causticsValid)
                    {
                        #if defined(_USE_INTERACTIVE_RIPPLES)
                            VRCWaterInteractionSample inter = VRCWater_SampleInteractionFragmentEx(float3(hitWorldPos.x, surfY, hitWorldPos.z), false);
                            rSlope = inter.slopeXZ;
                            rCurv = inter.curvature;
                        #endif
                        float2 swellGrad = EvaluatePoolSwellAq(hitWorldPos.xz, _Time.y).yz;
                        swellNormalWS = normalize(float3(-swellGrad.x, 1.0, -swellGrad.y));
                    }

                    float3 caustics = VRCWater_EvaluateCaustics(
                        dInfo, interiorRGB, L, gatedSunCol, swellNormalWS, rSlope, rCurv, t);
                    if (causticsValid)
                    {
                        interiorRGB = max(interiorRGB * 0.24, interiorRGB + caustics * (0.18 + 0.82 * saturate(interiorRGB * 1.45)));
                    }
                }
                #endif

                // Evaluate unified Beer-Lambert underwater medium + Shadowed God Rays + Marine Dust starting AT the glass pane!
                // Use stable mean base water level so god-ray ceiling matches Surface Pass 2 & UnderwaterOverlay!
                float baseWaterY = EvaluateBaseLevelAq();
                float3 waterCol = VRCWater_EvaluateUnderwaterMediumWithDust(
                    interiorRGB,
                    travelDist,
                    i.pos.xy,
                    i.worldPos,
                    rayDir,
                    baseWaterY,
                    L,
                    _LightColor0.rgb,
                    ambientSH,
                    _UnderwaterAbsorptionColor.rgb,
                    _UnderwaterAbsorptionDensity,
                    _UnderwaterScatterColor.rgb,
                    _UnderwaterScatterIntensity,
                    _GodRaysIntensity,
                    _GodRaysScale,
                    _UnderwaterDustIntensity,
                    _UnderwaterDustScale,
                    t);

                // Luminous capillary meniscus contact rim where live waves wet the vertical glass wall
                float3 meniscusGlow = _MeniscusColor.rgb * (ambientSH * 0.50 + gatedSunCol * 0.68) * (menBell * 0.58);
                float3 finalRGB = waterCol + meniscusGlow + outerGlassSheen * 0.85;

                half4 outCol = half4(finalRGB, 1.0);
                UNITY_APPLY_FOG(i.fogCoord, outCol);
                return outCol;
            }
            ENDCG
        }

        // -------------------------------------------------------------------------
        // Pass 1: Clean Architectural Dry Upper Glass (above live 3D waterline).
        // NO Stencil write -> VRCWater/Surface (2996) renders behind the upper glass
        // with 100% continuity right down to the meniscus!
        // -------------------------------------------------------------------------
        Pass
        {
            Name "AQUARIUM_DRY_UPPER_GLASS"
            Tags { "LightMode" = "ForwardBase" }

            Cull Back
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha

            CGPROGRAM
            #pragma target 4.5
            #pragma vertex vertAquarium
            #pragma fragment fragAquariumDryUpper
            #pragma multi_compile_fwdbase
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma shader_feature_local _USE_INTERACTIVE_RIPPLES
            #pragma shader_feature_local _USE_OCEAN_MODE

            half4 fragAquariumDryUpper(v2fAq i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                float surfY = EvaluateAquariumSurfaceY(i.worldPos.xz) + 0.002;
                float signedBelow = surfY - i.worldPos.y;
                if (signedBelow >= -0.0015)
                {
                    clip(-1.0);
                }

                float3 N = normalize(i.worldNormal);
                float3 V = normalize(_WorldSpaceCameraPos - i.worldPos);
                float3 L = VRCWater_SafeLightDir(_WorldSpaceLightPos0.xyz);

                float glassFresnel, specGlass;
                float3 outerGlassSheen;
                EvaluateOuterGlassSheen(N, V, L, glassFresnel, specGlass, outerGlassSheen);

                float dryAlpha = saturate(0.04 + glassFresnel * 0.72 + specGlass * 0.45);
                half4 dryCol = half4(_GlassTint.rgb * 0.05 + outerGlassSheen, dryAlpha);
                UNITY_APPLY_FOG(i.fogCoord, dryCol);
                return dryCol;
            }
            ENDCG
        }
    }
    FallBack Off
}
