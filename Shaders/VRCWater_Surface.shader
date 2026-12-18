Shader "VRCWater/Surface"
{
    Properties
    {
        [HideInInspector] [NoScaleOffset] _LakeBedMap ("Lake Bed (relative Y, coverage)", 2D) = "black" {}
        [HideInInspector] _LakeBedBounds ("Lake Bed (min XZ, inverse span, reference Y)", Vector) = (0,0,0,0)
        [HideInInspector] _LakeDepthMode ("Lake Depth (Off, Auto, Prefer Bed)", Float) = 1
        [HideInInspector] _LakeDepthQuality ("Lake Depth (Standard, High, Ultra)", Float) = 1
        [HideInInspector] _LakeBedSigned ("Lake Bed Includes Dry Banks", Float) = 0
        [Header(Depth and Pure H2O Beer Lambert Optics)]
        [Toggle(_USE_SCENE_DEPTH)] _UseSceneDepth ("Use Scene Depth Texture", Float) = 1
        _AbsorptionColor ("Pure Water 1m Transmittance", Color) = (0.38, 0.75, 0.83, 1)
        _AbsorptionDensity ("Absorption Density", Range(0.0, 5.0)) = 0.56
        _ScatterColor ("In-Scatter Color", Color) = (0.055, 0.28, 0.35, 1)
        _ScatterIntensity ("Scatter Intensity (Pool = Low)", Range(0.0, 2.0)) = 0.46
        _SubsurfaceColor ("Subsurface Glow Color", Color) = (0.07, 0.44, 0.48, 1)
        _SubsurfaceIntensity ("Subsurface Intensity", Range(0.0, 2.0)) = 0.34
        _EdgeFadeDistance ("Shore / Tile Edge Soft Fade (m)", Range(0.001, 0.5)) = 0.020
        _NearFallbackDepth ("Near Fallback Limit (m, 0 = Off)", Range(0, 2)) = 0.35
        _FallbackDepth ("Fallback Depth (No DepthTex, m)", Range(0.1, 20.0)) = 2.0
        _MaxDepthClamp ("Max Optical Depth Clamp (m)", Range(1.0, 100.0)) = 30.0
        _ToneConvergence ("BIRP Linear Tone Convergence", Range(0.0, 1.0)) = 0.26

        [Header(True Snells Law Refraction and Dispersion)]
        _RefractionStrength ("Snell Ray Refraction Scale", Range(0.0, 3.5)) = 2.10
        _RefractionEdgeFade ("Refraction Edge Fade Depth (m)", Range(0.01, 1.5)) = 0.10
        [Toggle(_USE_CHROMATIC_ABERRATION)] _UseChromaticAberration ("Enable RGB Dispersion", Float) = 1
        _ChromaticAberration ("Chromatic Dispersion", Range(0.0, 0.35)) = 0.042

        [Header(Reflection and Specular)]
        _Smoothness ("Surface Smoothness", Range(0.0, 1.0)) = 0.962
        _SpecularAntiAliasing ("VR Specular Anti-Aliasing", Range(0.0, 2.0)) = 0.45
        _FresnelF0 ("Fresnel F0 (Water = 0.02)", Range(0.0, 0.2)) = 0.02
        _FresnelPower ("Fresnel Power", Range(1.0, 8.0)) = 5.0
        _NightAmbientFloor ("Minimum Night Ambient (Linear)", Range(0, 0.08)) = 0.012
        _ReflectionIntensity ("Environment Reflection Intensity", Range(0.0, 3.0)) = 1.40
        _DirectSpecularIntensity ("Direct Light Specular Intensity", Range(0.0, 3.0)) = 1.45

        [Header(Glassy Swells and Wave Packets)]
        _WaveTimeScale ("Time Scale", Range(0.0, 3.0)) = 1.0
        _SwellAmplitude ("Glassy Swell Amplitude (m)", Range(0.0, 0.25)) = 0.018
        _SwellScale ("Glassy Swell Spatial Frequency", Range(0.2, 8.0)) = 1.65
        _SwellSpeed ("Glassy Swell Speed", Range(0.0, 4.0)) = 1.05
        _WavePacketContrast ("Glassy vs Rippled Patch Contrast", Range(0.0, 1.0)) = 0.35
        _MicroRippleScale ("Capillary Ripple Scale", Range(0.2, 12.0)) = 2.15
        _MicroRippleSpeed ("Capillary Ripple Speed", Range(0.0, 4.0)) = 1.00
        _MicroRippleStrength ("Capillary Ripple Normal Strength", Range(0.0, 0.6)) = 0.128
        _MicroRippleDirection ("Subtle Drift Direction (XY)", Vector) = (0.14, 0.08, 0, 0)
        [ToggleUI] _LinkVRCWeather ("Follow XinYu / LinDong", Float) = 0
        _WeatherRainStrength ("Rain Impact Strength", Range(0, 2)) = 1
        _WeatherWindStrength ("Wind Ripple Strength", Range(0, 2)) = 1
        _MicroVertexAmplitude ("Fine Chop Vertex Amplitude (m)", Range(0.0, 0.05)) = 0.004

        [Toggle(_USE_DETAIL_NORMAL_MAP)] _UseDetailNormalMap ("Use Custom Detail Normal Map", Float) = 1
        [NoScaleOffset] _DetailNormalMap ("Detail Normal Map", 2D) = "bump" {}
        _DetailNormalScale ("Detail Normal World Scale", Range(0.05, 8.0)) = 1.0
        _DetailNormalMicroScale ("Capillary Micro-Band Tiling Multiplier", Range(1.0, 8.0)) = 1.65
        _DetailNormalSpeed ("Detail Normal Speed", Range(0.0, 4.0)) = 0.42
        _DetailNormalStrength ("Detail Normal Strength", Range(0.0, 1.0)) = 0.14

        [Header(Underwater Backface Mirror TIR Snells Window and Unified Medium)]
        [Toggle(_USE_BACKFACE_SNELL)] _UseBackfaceSnell ("Enable Backface Mirror TIR & Snells Window", Float) = 1
        _UnderwaterTint ("Underwater Mirror Path Tint", Color) = (0.78, 0.93, 1.0, 1)
        _SnellCriticalCos ("Snell Critical Cos (0.661)", Range(0.2, 0.9)) = 0.661
        _SnellWindowSoftness ("Snell Window Edge Softness", Range(0.01, 0.25)) = 0.05
        _UnderwaterAbsorptionColor ("Underwater Volume 1m Transmittance (Synced)", Color) = (0.38, 0.75, 0.83, 1)
        _UnderwaterAbsorptionDensity ("Underwater Volume Absorption Density (Synced)", Range(0.05, 3.0)) = 0.50
        _UnderwaterScatterColor ("Underwater Volume In-Scatter Color (Synced)", Color) = (0.055, 0.28, 0.38, 1)
        _UnderwaterScatterIntensity ("Underwater Volume In-Scatter Intensity (Synced)", Range(0.0, 1.5)) = 0.48
        _GodRaysIntensity ("Underwater Volumetric God Rays (Synced)", Range(0.0, 1.5)) = 0.42
        _GodRaysScale ("Underwater God Rays Beam Scale (Synced)", Range(0.15, 2.5)) = 0.58
        _UnderwaterDustIntensity ("Underwater 3D Marine Dust Motes (Synced)", Range(0.0, 2.0)) = 0.36
        _UnderwaterDustScale ("Underwater Marine Dust Scale (Synced)", Range(0.25, 4.0)) = 1.00

        [Header(Physical Jacobian Caustics and Shadow Gating)]
        [Toggle(_USE_CAUSTICS)] _UseCaustics ("Enable Underwater Caustics", Float) = 1
        [Toggle(_USE_CAUSTICS_TEXTURE)] _UseCausticsTexture ("Use Custom Caustics Texture", Float) = 0
        [NoScaleOffset] _CausticsTex ("Custom Caustics Texture (Optional)", 2D) = "black" {}
        _CausticsTint ("Caustics Tint", Color) = (1.0, 0.91, 0.76, 1)
        _CausticsIntensity ("Caustics Intensity", Range(0.0, 4.0)) = 0.40
        _CausticsConservation ("Caustics Energy Conservation", Range(0.0, 1.0)) = 1.0
        _CausticsScale ("Caustics Wave Scale (1/m)", Range(0.1, 6.0)) = 1.15
        _CausticsSpeed ("Caustics Animation Speed", Range(0.0, 4.0)) = 0.70
        _CausticsSharpness ("Caustics Filament Sharpness", Range(0.5, 4.0)) = 1.60
        _CausticsChromaticSplit ("Caustics RGB Dispersion", Range(0.0, 0.15)) = 0.022
        _CausticsShallowFade ("Caustics Shallow Fade-In (m)", Range(0.01, 0.8)) = 0.18
        _CausticsDepthFade ("Caustics Deep Attenuation (m)", Range(0.5, 25.0)) = 6.5
        _CausticsShadowGate ("Suppress Caustics in Shadows", Range(0.0, 1.0)) = 0.92
        _CausticsRippleDistort ("Ripple Caustics Refraction", Range(0.0, 4.0)) = 0.95
        _CausticsRippleFocus ("Ripple Crest Caustics Focus", Range(0.0, 4.0)) = 1.05

        [Header(Fluid Flux Shallow Water Interaction and Lace Foam)]
        [Toggle(_USE_INTERACTIVE_RIPPLES)] _UseInteractiveRipples ("Enable Coupled Shallow-Water Flux", Float) = 1
        [NoScaleOffset] _FluxFoamTex ("Cellular Lace Foam Texture", 2D) = "white" {}
        _RippleVertexHeight ("Flux Wave Height Scale", Range(0.0, 3.0)) = 1.00
        _InteractChoppiness ("3D Wave Choppiness (Peak Pull)", Range(0.0, 1.2)) = 0.24
        _RippleNormalStrength ("Flux Sobel Normal Strength", Range(0.0, 4.0)) = 1.45
        _RippleFoamColor ("Aerated Bubble Foam Color", Color) = (0.86, 0.94, 0.99, 1)
        _RippleFoamStrength ("Cellular Lace Foam Intensity", Range(0.0, 3.0)) = 0.78
        _FoamLaceScale ("Foam Bubble World Scale", Range(0.2, 6.0)) = 1.85

        [Header(Lake Extensions Planar Mirror Wind Gusts and Shore Foam)]
        [Toggle(_USE_PLANAR_REFLECTION)] _UsePlanarReflection ("Enable VR Planar Reflection (VRCMirror)", Float) = 0
        [HideInInspector] _ReflectionTex0 ("Planar Reflection Left/Desktop", 2D) = "black" {}
        [HideInInspector] _ReflectionTex1 ("Planar Reflection Right (VR SPI)", 2D) = "black" {}
        _PlanarReflectionBlend ("Planar vs Probe Reflection Blend", Range(0.0, 1.0)) = 0.92
        _PlanarReflectionDistortion ("Planar Reflection Wave Rippling", Range(0.0, 0.25)) = 0.055
        _LakeWindGustStrength ("Lake Wind Gust Cat's-Paw Contrast", Range(0.0, 1.0)) = 0.0
        _LakeWindGustScale ("Wind Gust Patch World Scale (1/m)", Range(0.01, 0.30)) = 0.065
        _ShoreWaveDamping ("Shallow Shoreline Wave Damping (m)", Range(0.0, 2.0)) = 0.0
        _ShallowTintColor ("Shallow Mineral / Sand Glow Tint", Color) = (0.95, 0.97, 0.95, 1)
        _ShallowTintDepth ("Shallow Mineral Transition Depth (m)", Range(0.1, 6.0)) = 1.6
        _ShoreFoamIntensity ("Shoreline Lap Foam Intensity", Range(0.0, 2.0)) = 0.0
        _ShoreFoamWidth ("Shoreline Foam Band Depth (m)", Range(0.02, 1.2)) = 0.28
        _ShoreFoamColor ("Shoreline Foam Color", Color) = (0.90, 0.95, 0.97, 1)

        [Header(Open Ocean 3 Cascade HD FFT Anti Tiling Styles and Cnoidal Surf)]
        [Toggle(_USE_OCEAN_MODE)] _UseOceanMode ("Enable Open Ocean Mode (3-Cascade HD FFT + 16-Layer Gerstner + Surf)", Float) = 0
        _OceanPatchSize ("Ocean Wind-Chop FFT Patch Size (m)", Range(16.0, 256.0)) = 46.0
        _OceanMacroPatchSize ("Ocean Macro Swell Cascade Patch Size (m)", Range(80.0, 480.0)) = 237.0
        _OceanDetailPatchSize ("Ocean Live Detail Cascade C Patch Size (m)", Range(3.0, 24.0)) = 9.3
        _OceanDetailPatchRatio ("Ocean Fine Facet Scale Ratio", Range(0.15, 0.75)) = 0.26
        _OceanMicroCrispness ("Ocean HD Capillary Micro-Facet Crispness", Range(0.0, 2.0)) = 1.20
        _OceanFFTBlend ("Ocean Real-Time FFT Wave Blend", Range(0.0, 2.0)) = 1.15
        _OceanTileBreakStart ("Ocean Anti-Tiling Hex Cell-Bomb Start (m)", Range(8.0, 180.0)) = 28.0
        _OceanTileBreakRange ("Ocean Anti-Tiling Hex Cell-Bomb Fade Range (m)", Range(16.0, 400.0)) = 110.0
        _OceanTileBreakStrength ("Ocean Anti-Tiling Cell-Bombing Strength", Range(0.0, 1.0)) = 0.92
        _OceanSlickStrength ("Ocean Macro Wind-Slick & Current Contrast", Range(0.0, 1.0)) = 0.45
        _OceanCrossSwellStrength ("Ocean Secondary Cross-Swell Blend", Range(0.0, 1.0)) = 0.24
        _OceanCrossSwellAngle ("Ocean Secondary Cross-Swell Angle (deg)", Range(0.0, 360.0)) = 158.0
        _OceanSwellAmplitude ("Ocean Synced Swell Amplitude (m)", Range(0.0, 2.5)) = 0.46
        _OceanSwellLength ("Ocean Synced Swell Wavelength (m)", Range(8.0, 120.0)) = 36.0
        _OceanSwellSteepness ("Ocean Swell Crest Pinch Steepness", Range(0.0, 0.80)) = 0.48
        _OceanSwellSpeed ("Ocean Swell Dispersion Speed", Range(0.0, 2.5)) = 1.0
        _OceanWaveLayers ("Ocean Synced Wave Layer Count (2-16)", Range(2, 16)) = 12
        _OceanCrestSharpness ("Ocean Trochoidal Crest Sharpness", Range(0.0, 1.0)) = 0.58
        _OceanWindDirection ("Ocean Wind & Swell Direction (deg)", Range(0.0, 360.0)) = 222.0
        _OceanWhitecapIntensity ("Ocean Jacobian Whitecap Foam Intensity", Range(0.0, 2.5)) = 1.15
        _OceanBubbleStrength ("Ocean Submerged Aerated Bubble Intensity", Range(0.0, 2.0)) = 0.85
        _OceanBubbleColor ("Ocean Submerged Bubble Cloud Tint", Color) = (0.36, 0.78, 0.82, 1)
        _OceanFoamRoughness ("Ocean Surface Foam Roughness", Range(0.15, 0.95)) = 0.58
        _OceanFoamScatter ("Ocean Foam Backlit Subsurface Glow", Range(0.0, 1.5)) = 0.55
        [NoScaleOffset] _OceanCoastSDFTex ("Ocean Coastline SDF & Bathymetry", 2D) = "white" {}
        _OceanCoastBounds ("Ocean Coast SDF Bounds (MinXZ, InvSpanXZ)", Vector) = (0, 0, 0, 0)
        _OceanSurfIntensity ("Ocean Coastal Breaking Surf Intensity", Range(0.0, 2.0)) = 1.15
        _OceanSurfWidth ("Ocean Surf & Swash Zone Width (m)", Range(4.0, 48.0)) = 28.0
        _OceanSurfTroughDepth ("Ocean Cnoidal Pre-Breaker Trough Drawdown", Range(0.0, 0.8)) = 0.34
        _OceanSwashRunup ("Ocean Coastal Swash Run-Up Reach (m)", Range(0.5, 10.0)) = 4.6
        _OceanHorizonFadeDist ("Ocean Horizon Wave Anti-Alias Distance (m)", Range(120.0, 3600.0)) = 1400.0
        _OceanHorizonSoftness ("Ocean Horizon & Grazing Softness", Range(0.0, 1.0)) = 0.55
        _OceanTopDownDarken ("Ocean Top-Down Deep Abyssal Contrast", Range(0.0, 1.0)) = 0.42
        _OceanBioluminescence ("Ocean Night Bioluminescence Glow Intensity", Range(0.0, 3.0)) = 0.0
        [HDR] _OceanBioColor ("Ocean Bioluminescence Emission Color", Color) = (0.06, 0.82, 1.0, 1.0)
        [ToggleUI] _OceanFollowCameraXZ ("Ocean GPU Camera-Locked Near Core (Scene & Play)", Float) = 0
        _OceanCameraSnapStep ("Ocean GPU Snap Grid Step (m)", Range(0.04, 0.50)) = 0.05

        [Header(Quality Tier)]
        [Enum(Performance, 0, High, 1)] _QualityTier ("Quality Tier (Performance / High)", Float) = 1

        [Header(Debug View)]
        [KeywordEnum(None, OpticalDepth, BottomWorldPos, WorldNormal, RefractionMask, Fresnel, Caustics, Interaction)] _DebugView ("Debug Visualization", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent-4"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
            "ForceNoShadowCasting" = "True"
        }

        GrabPass { "_VRCWaterGrabTex" }

        CGINCLUDE
        #include "UnityCG.cginc"

        void VRCWater_BuildWorldTBN(
            float3 normalOS,
            float4 tangentOS,
            out float3 outNormalWS,
            out float3 outTangentWS,
            out float3 outBitangentWS)
        {
            float3 nWS = UnityObjectToWorldNormal(normalOS);
            float3 tWS;
            if (dot(tangentOS.xyz, tangentOS.xyz) > 1e-5)
            {
                tWS = UnityObjectToWorldDir(tangentOS.xyz);
                tWS = tWS - nWS * dot(tWS, nWS);
                float tLenSq = dot(tWS, tWS);
                tWS = (tLenSq > 1e-5)
                    ? (tWS * rsqrt(tLenSq))
                    : normalize(cross(abs(nWS.y) > 0.99 ? float3(0, 0, 1) : float3(0, 1, 0), nWS));
            }
            else
            {
                tWS = normalize(cross(abs(nWS.y) > 0.99 ? float3(0, 0, 1) : float3(0, 1, 0), nWS));
            }
            float tangentSign = (tangentOS.w == 0.0) ? 1.0 : (tangentOS.w * unity_WorldTransformParams.w);
            outNormalWS = nWS;
            outTangentWS = tWS;
            outBitangentWS = normalize(cross(nWS, tWS) * tangentSign);
        }

        // Stereo-shared cyclopean head XZ prevents Left & Right VR eyes (IPD ~6.4cm > 6.0cm snapStep)
        // from snapping the camera-locked ocean mesh onto two different grid cells simultaneously!
        float2 VRCWater_SnapOceanCameraXZ(float snapStep)
        {
            #if defined(USING_STEREO_MATRICES)
                float2 headXZ = 0.5 * (unity_StereoWorldSpaceCameraPos[0].xz + unity_StereoWorldSpaceCameraPos[1].xz);
            #else
                float2 headXZ = _WorldSpaceCameraPos.xz;
            #endif
            return floor(headXZ / snapStep + 0.5) * snapStep;
        }
        ENDCG

        // =========================================================================
        // PASS 1: Closest Visible Front Face (Above-Water Surface) -> Stencil 128
        // ZWrite Off at Queue = Transparent-4 (2996) keeps ALL VRChat Transparent (3000+)
        // avatar hair/clothes & airborne splashes 100% unclipped!
        // Exact topological split at signedBelowNear == 0 locks flush with Pass 2 & UnderwaterOverlay!
        // =========================================================================
        Pass
        {
            Name "FORWARD_FRONT"
            Tags { "LightMode" = "ForwardBase" }

            Cull Back
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha

            // Tag bits 7..6 = 10 (128) ONLY where CutMask Bit 5 (32) AND AquariumSide Bit 4 (16) are both 0 (ReadMask 48 = 32|16)
            Stencil
            {
                Ref 128
                ReadMask 48
                WriteMask 192
                Comp Equal
                Pass Replace
            }

            CGPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fwdbase
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #pragma shader_feature_local _USE_SCENE_DEPTH
            #pragma shader_feature_local _USE_CHROMATIC_ABERRATION
            #pragma shader_feature_local _USE_DETAIL_NORMAL_MAP
            #pragma shader_feature_local _USE_CAUSTICS
            #pragma shader_feature_local _USE_CAUSTICS_TEXTURE
            #pragma shader_feature_local _USE_INTERACTIVE_RIPPLES
            #pragma shader_feature_local _USE_PLANAR_REFLECTION
            #pragma shader_feature_local _USE_OCEAN_MODE
            #pragma shader_feature_local _DEBUGVIEW_NONE _DEBUGVIEW_OPTICALDEPTH _DEBUGVIEW_BOTTOMWORLDPOS _DEBUGVIEW_WORLDNORMAL _DEBUGVIEW_REFRACTIONMASK _DEBUGVIEW_FRESNEL _DEBUGVIEW_CAUSTICS _DEBUGVIEW_INTERACTION

            #include "Core/VRCWater_Common.cginc"
            #include "Core/VRCWater_Waves.cginc"
            #include "Core/VRCWater_Optics.cginc"
            #include "Core/VRCWater_Caustics.cginc"

            half4 _OceanBioColor;

            struct appdata
            {
                float4 vertex  : POSITION;
                float3 normal  : NORMAL;
                float4 tangent : TANGENT;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos            : SV_POSITION;
                float3 worldPos       : TEXCOORD0;
                float3 worldRay       : TEXCOORD1;
                float4 screenPos      : TEXCOORD2;
                float  waterEyeDepth  : TEXCOORD3;
                float3 worldNormal    : TEXCOORD4;
                float3 worldTangent   : TEXCOORD5;
                float3 worldBitangent : TEXCOORD6;
                UNITY_FOG_COORDS(7)
                float3 restWorldPos   : TEXCOORD8;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert(appdata v)
            {
                v2f o;
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                float3 restWorldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                #if defined(_USE_OCEAN_MODE)
                    if (_OceanFollowCameraXZ > 0.5)
                    {
                        float snapStep = max(_OceanCameraSnapStep, 0.04);
                        float2 objOriginXZ = float2(unity_ObjectToWorld._m03, unity_ObjectToWorld._m23);
                        float2 camSnapXZ = VRCWater_SnapOceanCameraXZ(snapStep);
                        restWorldPos.xz = (restWorldPos.xz - objOriginXZ) + camSnapXZ;
                    }
                #endif
                float3 worldPos = restWorldPos + VRCWater_EvaluateVertexDisplacement(restWorldPos, _Time.y);

                o.pos = UnityWorldToClipPos(worldPos);
                o.worldPos = worldPos;
                o.restWorldPos = restWorldPos;
                o.worldRay = worldPos - _WorldSpaceCameraPos;
                o.screenPos = ComputeNonStereoScreenPos(o.pos);
                o.waterEyeDepth = -mul(UNITY_MATRIX_V, float4(worldPos, 1.0)).z;

                VRCWater_BuildWorldTBN(v.normal, v.tangent, o.worldNormal, o.worldTangent, o.worldBitangent);
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            half4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                // Exact Topological Air/Water Split (bit-for-bit aligned with Pass 2 & UnderwaterOverlay!):
                // Zero extra ALU on normal above-water frames (_WorldSpaceCameraPos.y > restY + maxWaveBand)!
                #if defined(_USE_OCEAN_MODE)
                    float maxWaveBand = VRCWATER_OCEAN_MAX_WAVE_BAND;
                #else
                    float maxWaveBand = _SwellAmplitude * 1.60 + 0.30;
                #endif
                UNITY_BRANCH
                if (_WorldSpaceCameraPos.y < i.restWorldPos.y + maxWaveBand)
                {
                    if (_WorldSpaceCameraPos.y < i.restWorldPos.y - maxWaveBand - 0.25)
                    {
                        clip(-1.0);
                    }
                    else
                    {
                        float3 nearPos = _WorldSpaceCameraPos + (i.worldRay / max(i.waterEyeDepth, 1e-4)) * _ProjectionParams.y;
                        float nearSurfY = VRCWater_EvaluateWaterlineHeight(nearPos.xz, i.restWorldPos.y, _Time.y);
                        // Strictly clip FrontFace wherever camera near-plane pixel starts underwater!
                        if ((nearSurfY - nearPos.y) > 0.0)
                        {
                            clip(-1.0);
                        }
                    }
                }

                float2 screenUV = i.screenPos.xy / max(i.screenPos.w, 1e-5);
                float3 V = normalize(_WorldSpaceCameraPos - i.worldPos);

                // 1. Evaluate two-tier physical liquid waves + live CRT ripples + Dual-Cascade Ocean FFT
                VRCWaterWaveSample wave = VRCWater_EvaluateSurfaceWaves(
                    i.worldPos, i.restWorldPos.xz, i.worldNormal, i.worldTangent, i.worldBitangent, _Time.y);

                float3 baseN = normalize(i.worldNormal);
                float3 N = wave.worldNormal;
                float3 refrN = wave.refractionNormal;

                // 2. True 3D Snell's Law refraction scaled by optical water depth
                #if defined(_USE_SCENE_DEPTH)
                    const bool useDepth = true;
                #else
                    const bool useDepth = false;
                #endif

                VRCWaterRefractionResult refr = VRCWater_SampleRefraction(
                    screenUV, i.worldPos, i.worldRay, i.waterEyeDepth, refrN, baseN, true, useDepth);

                float shoreContactVertD = VRCWater_ComputeShoreContactDepth(refr.depthInfo, i.worldPos, 1.0);
                if (_ShoreWaveDamping > 1e-4 && refr.depthInfo.depthValid)
                {
                    float shoreCalm = saturate(shoreContactVertD / _ShoreWaveDamping);
                    N = normalize(lerp(baseN, N, lerp(0.18, 1.0, shoreCalm)));
                    refrN = normalize(lerp(baseN, refrN, lerp(0.18, 1.0, shoreCalm)));
                }

                // 3. VR Specular AA roughness filtering (+ distant wave variance + Oceanology grazing softness + aerated foam roughness)
                float baseRoughness = saturate(1.0 - _Smoothness + wave.distantRoughness + wave.foamRoughness + VRCWater_RainRoughness());
                #if defined(_USE_OCEAN_MODE)
                    float grazingDist = smoothstep(35.0, 280.0, i.waterEyeDepth);
                    float grazingTerm = saturate(1.0 - saturate(dot(N, V)));
                    float grazingRough = (grazingTerm > 1e-5 ? pow(grazingTerm, 3.2) : 0.0) * (0.11 * saturate(_OceanHorizonSoftness) * grazingDist);
                    baseRoughness = saturate(baseRoughness + grazingRough);
                #endif
                float perceptualRoughness = VRCWater_FilterPerceptualRoughness(N, baseRoughness, _SpecularAntiAliasing);

                // 4. Lighting (zero-dependency CloudSky ground shadow map + 24h sun-horizon elevation gate)
                float3 L = VRCWater_SafeLightDir(UnityWorldSpaceLightDir(i.worldPos));
                float sunBaseAtten = VRCWater_SunHorizonGate(L) * VRCWater_EvaluateOptionalCloudGroundShadow(i.worldPos);
                float3 mainLightCol = _LightColor0.rgb * sunBaseAtten;
                float3 skyAmbientTop = max(float3(0.0, 0.0, 0.0), ShadeSH9(half4(0.0, 1.0, 0.0, 1.0)));
                float3 ambientSH = max(float3(0.0, 0.0, 0.0), ShadeSH9(half4(N, 1.0)));
                // Indirect twilight only. Never relight sunlight, glints or caustics below the horizon.
                float3 nightSky = VRCWater_NightAmbient(L, _LightColor0.rgb);
                skyAmbientTop = max(skyAmbientTop, nightSky);
                ambientSH = max(ambientSH, nightSky);

                float NdotV = saturate(dot(N, V));
                float fresnel = VRCWater_FresnelSchlick(NdotV, _FresnelF0, _FresnelPower);

                // 5. Evaluate quad-coherent physical Voronoi + Sun-Projected Wave-Lens Caustics
                // Pass gently filtered macro refraction normal so ambient floor caustics never suffer double-refraction rubberiness!
                float3 causticMacroN = normalize(lerp(baseN, refrN, 0.42));
                float3 causticsRGB = VRCWater_EvaluateCaustics(
                    refr.depthInfo,
                    refr.color,
                    L,
                    mainLightCol,
                    causticMacroN,
                    wave.rippleSlopeXZ,
                    wave.causticBoost * 0.12 + wave.rippleCurvature,
                    _Time.y * _WaveTimeScale);

                #if defined(_DEBUGVIEW_OPTICALDEPTH)
                    float dVis = saturate(refr.depthInfo.opticalDepth / 5.0);
                    return half4(dVis, refr.depthInfo.depthValid ? dVis : 0.0, refr.depthInfo.depthValid ? 1.0 - dVis : 0.0, 1.0);
                #elif defined(_DEBUGVIEW_BOTTOMWORLDPOS)
                    return half4(frac(refr.depthInfo.bottomWorldPos * 0.5), 1.0);
                #elif defined(_DEBUGVIEW_WORLDNORMAL)
                    return half4(N * 0.5 + 0.5, 1.0);
                #elif defined(_DEBUGVIEW_REFRACTIONMASK)
                    return half4(refr.validMask, 1.0 - refr.validMask, 0.0, 1.0);
                #elif defined(_DEBUGVIEW_FRESNEL)
                    return half4(fresnel.xxx, 1.0);
                #elif defined(_DEBUGVIEW_CAUSTICS)
                    return half4(causticsRGB, 1.0);
                #elif defined(_DEBUGVIEW_INTERACTION)
                    return half4(wave.rippleSlopeXZ * 0.5 + 0.5, wave.foamMask, 1.0);
                #endif

                float shoreDepthMetric = refr.depthInfo.depthValid
                    ? VRCWater_ComputeShoreContactDepth(refr.depthInfo, i.worldPos, 1.45)
                    : 1.0;

                float shoreFoam = 0.0;
                float oceanFoam = 0.0;
                float oceanFrothCore = 0.0;
                float oceanBubbles = 0.0;
                float2 foamMicroGrad = float2(0.0, 0.0);

                float3 bedBase = refr.color;
                if (_EdgeFadeDistance > 0.04 && refr.depthInfo.depthValid)
                {
                    float wetD = shoreContactVertD;
                    float wetMargin = smoothstep(0.0, 0.06, wetD) * (1.0 - smoothstep(0.14, 0.55, wetD));
                    bedBase *= (1.0 - wetMargin * 0.18);
                }

                float3 litBottom = max(bedBase * 0.56, bedBase + causticsRGB * (0.18 + 0.82 * saturate(bedBase * 1.45)));
                #if defined(_USE_OCEAN_MODE)
                    float topDownDarkenVal = saturate(_OceanTopDownDarken);
                #else
                    float topDownDarkenVal = 0.0;
                #endif
                float3 underwaterBody = VRCWater_ApplyAbsorptionAndScatteringEx(
                    litBottom,
                    refr.depthInfo.opticalDepth,
                    N, V, L, mainLightCol, skyAmbientTop,
                    wave.oceanCrestSSS,
                    topDownDarkenVal);

                shoreFoam = VRCWater_EvaluateShorelineLapFoam(i.worldPos, refr.depthInfo, _Time.y * _WaveTimeScale);
                #if defined(_USE_OCEAN_MODE)
                    float3 safeBubbleCol = (dot(_OceanBubbleColor.rgb, float3(1.0, 1.0, 1.0)) > 1e-3)
                        ? _OceanBubbleColor.rgb
                        : float3(0.36, 0.78, 0.82);
                    VRCWater_EvaluateOceanFoamAndBubbles(
                        wave, i.restWorldPos.xz, i.waterEyeDepth, shoreDepthMetric, _Time.y,
                        oceanFoam, oceanFrothCore, oceanBubbles, foamMicroGrad);
                    if (oceanBubbles > 1e-4)
                    {
                        float bubbleIrr = 0.34 + 0.66 * saturate(dot(wave.macroWorldNormal, L));
                        float bBackBase = saturate(dot(V, -L) * 0.5 + 0.5);
                        float bubbleBacklit = (bBackBase > 1e-5 ? pow(bBackBase, 2.4) : 0.0) * (0.28 + 0.72 * wave.oceanCrestSSS);
                        float3 bubbleLit = safeBubbleCol * (skyAmbientTop * 0.82 + mainLightCol * (bubbleIrr * 0.78 + bubbleBacklit * 0.55));
                        bubbleLit = bubbleLit / (1.0 + bubbleLit * 0.32);
                        float bubbleDepthGate = smoothstep(0.025, 0.24, shoreDepthMetric);
                        float bubbleVis = saturate(oceanBubbles * bubbleDepthGate * 0.74);
                        underwaterBody = lerp(underwaterBody, max(underwaterBody * 0.92, bubbleLit), bubbleVis);
                    }
                #endif

                float combinedSurfaceFoam = saturate(max(shoreFoam, oceanFoam));
                #if defined(_USE_OCEAN_MODE)
                    float foamRoughVal = (_OceanFoamRoughness > 0.01) ? clamp(_OceanFoamRoughness, 0.15, 0.95) : 0.58;
                    float effRoughness = saturate(perceptualRoughness + combinedSurfaceFoam * foamRoughVal);
                    float specFoamDamp = saturate(foamRoughVal * 1.15 + 0.14);
                    float effReflIntensity = lerp(_ReflectionIntensity, min(_ReflectionIntensity, 1.0), wave.oceanHorizonFactor * saturate(_OceanHorizonSoftness));
                #else
                    float effRoughness = saturate(perceptualRoughness + combinedSurfaceFoam * 0.46);
                    float specFoamDamp = 0.78;
                    float effReflIntensity = _ReflectionIntensity;
                #endif

                float3 reflDir = reflect(-V, N);
                float3 envReflection = VRCWater_EvaluateCombinedReflection(
                    i.worldPos, screenUV, N, baseN, reflDir, effRoughness) * effReflIntensity;

                float3 sunSpecCore = VRCWater_EvaluateGGXSpecular(N, V, L, mainLightCol, effRoughness, _FresnelF0);
                float3 sunGlitter  = VRCWater_EvaluateSunGlitterLobe(N, V, L, mainLightCol, effRoughness, _FresnelF0);
                #if defined(_USE_OCEAN_MODE)
                    float indoorSkylightW = 0.0;
                    float macroSpecOccl = VRCWater_EvaluateMacroSpecSelfOcclusion(wave.macroWorldNormal, L);
                #else
                    float indoorSkylightW = saturate(1.0 - _LakeWindGustStrength * 20.0);
                    float macroSpecOccl = 1.0;
                #endif
                float3 indoorSheen = (indoorSkylightW > 1e-3)
                    ? (VRCWater_EvaluateOverheadAreaSheen(N, V, L, mainLightCol) * indoorSkylightW)
                    : float3(0.0, 0.0, 0.0);

                float3 directSpec = ((sunSpecCore + sunGlitter) * macroSpecOccl + indoorSheen)
                    * (_DirectSpecularIntensity * (1.0 - combinedSurfaceFoam * specFoamDamp));

                float3 finalColor = lerp(underwaterBody, envReflection, fresnel * (1.0 - combinedSurfaceFoam * 0.60)) + directSpec;

                if (shoreFoam > 1e-4)
                {
                    float3 rawShoreIrr = skyAmbientTop * 0.72 + mainLightCol * (0.34 + 0.66 * saturate(dot(N, L)));
                    float3 shoreLit = _ShoreFoamColor.rgb * (rawShoreIrr / (1.0 + rawShoreIrr * 0.34));
                    finalColor = lerp(finalColor, shoreLit, saturate(shoreFoam * 0.54));
                }

                #if defined(_USE_OCEAN_MODE)
                    if (oceanFoam > 1e-4)
                    {
                        // Sculpted 3D foam micro-normal relief + Oceanology backlit foam subsurface scattering!
                        float3 foamN = normalize(N + float3(-foamMicroGrad.x, 0.0, -foamMicroGrad.y) * (oceanFoam * 0.44));
                        float3 rawOceanFoamIrr = skyAmbientTop * 0.68 + mainLightCol * (0.30 + 0.70 * saturate(dot(foamN, L)));
                        float coreMask = saturate(oceanFrothCore * 1.35);
                        float foamBackBase = saturate(dot(V, -normalize(L + foamN * 0.28)));
                        float foamBacklit = (foamBackBase > 1e-5 ? pow(foamBackBase, 2.6) : 0.0)
                                          * (0.32 + 0.68 * wave.oceanCrestSSS) * max(_OceanFoamScatter, 0.0);
                        float3 foamSSS = lerp(_SubsurfaceColor.rgb, safeBubbleCol, 0.48) * mainLightCol * (foamBacklit * (1.0 - coreMask * 0.35));
                        float3 crestWhite = _ShoreFoamColor.rgb * (rawOceanFoamIrr / (1.0 + rawOceanFoamIrr * 0.34)) + foamSSS * 0.62;
                        float3 submergedTint = lerp(underwaterBody * 1.35 + safeBubbleCol * (skyAmbientTop * 0.48), crestWhite, 0.56);
                        float3 oceanFoamLit = lerp(submergedTint, crestWhite, coreMask);
                        finalColor = lerp(finalColor, oceanFoamLit, saturate(oceanFoam * lerp(0.60, 0.88, coreMask)));
                    }
                #endif

                #if defined(_USE_INTERACTIVE_RIPPLES)
                    if (wave.foamMask > 1e-4)
                    {
                        float3 rawFoamIrr = ambientSH + mainLightCol * (0.36 + 0.50 * saturate(dot(N, L)));
                        float3 foamLit = _RippleFoamColor.rgb * (rawFoamIrr / (1.0 + rawFoamIrr * 0.72));
                        finalColor = lerp(finalColor, foamLit, saturate(wave.foamMask * 0.76));
                    }
                #endif

                // Distance-adaptive shoreline depth feathering:
                // - Up close: glassy transparent water wedge (7..14cm) fades seamlessly onto wet sand with zero hard blue step!
                // - Far aerial views (80..300m): expands smoothly (+0.38% of eye depth) to eliminate 24-bit depth quantization & LOD sawtooth shimmer!
                float distEdgePad = min(max(i.waterEyeDepth - 18.0, 0.0) * 0.0038, 1.8);
                float edgeFadeSpan = lerp(max(_EdgeFadeDistance, 0.05) * 1.35, max(_EdgeFadeDistance, 0.075) * 2.10, wave.oceanSwashMask) + distEdgePad;
                float edgeAlpha = refr.depthInfo.depthValid
                    ? smoothstep(0.0, edgeFadeSpan, shoreDepthMetric)
                    : 1.0;

                float swashAlphaDamp = 1.0 - wave.oceanSwashMask * 0.34;
                float foamDepthGate = smoothstep(0.008, 0.075 + distEdgePad * 0.35, shoreDepthMetric);
                float shoreAlphaBoost = max(shoreFoam, oceanFoam * swashAlphaDamp) * foamDepthGate * 0.68;
                float alpha = saturate(max(edgeAlpha, shoreAlphaBoost));

                #if defined(_USE_OCEAN_MODE)
                    // Photorealistic 4-Tier Pingtan Nearshore Blue Tears ("平潭近岸蓝眼泪"):
                    //   1. 3D Translucent Wave-Face Sapphire Volume Glow (deep 468nm indigo-sapphire inside rising wave walls)
                    //   2. Reticulated Cellular Lacy Glowing Foam Web (real 512^2 Voronoi bubble lace + dark water cavities)
                    //   3. Turbulent Plunging-Crest & Swash-Rim Froth Bursts (intermittent peeling pockets + foam micro-relief!)
                    //   4. Flow-Advected Twinkling Plankton Starfield Sparkles + Active Player Wading Footstep Splash Rings!
                    // Deep open ocean swells & offshore FFT whitecaps stay 100% pitch-dark / natural (ZERO whole-ocean glow!).
                    UNITY_BRANCH
                    if (_OceanBioluminescence > 1e-4)
                    {
                        float bioShallowFallback = (1.0 - wave.oceanCoastValid) * shoreFoam
                            * (refr.depthInfo.depthValid ? (1.0 - smoothstep(0.5, 2.0, shoreContactVertD)) : 0.0);

                        // Active player/prop wading footsteps & splash ring (0 when water is undisturbed!)
                        float wakeRippleEnergy = saturate(abs(wave.rippleCurvature) * 1.55 + length(wave.rippleSlopeXZ) * 0.78);
                        float bioWakeRaw = saturate(max(wave.foamMask * 1.40, wakeRippleEnergy * 0.95))
                            * smoothstep(0.008, 0.12, shoreDepthMetric);

                        float bioAnyEnergy = max(max(wave.oceanBioSurfMask, wave.oceanBioLaceMask),
                                                 max(max(wave.oceanBioVolumeMask, wave.oceanBioTroughRefl), max(bioShallowFallback, bioWakeRaw)));

                        UNITY_BRANCH
                        if (bioAnyEnergy > 1e-4)
                        {
                            float bwRad = _OceanWindDirection * 0.01745329252;
                            float2 bwDir = float2(cos(bwRad), sin(bwRad));
                            float2 bwPerp = float2(-bwDir.y, bwDir.x);
                            float bScale = max(_FoamLaceScale, 0.5);
                            float bioMip = clamp(log2(max(i.waterEyeDepth * 0.11, 1.0)), 0.0, 3.0);

                            // Advect bioluminescent plankton & foam web smoothly with shoreward bore & seaward backwash!
                            float2 bioAdvXZ = i.restWorldPos.xz - wave.oceanSurfFlowXZ * 1.15;
                            float2 bioSwirl = float2(
                                VRCWater_ValueNoise2DGrad(bioAdvXZ * 0.52 + float2(_Time.y * 0.09, -_Time.y * 0.07)).x - 0.5,
                                VRCWater_ValueNoise2DGrad(bioAdvXZ * 0.52 + float2(-_Time.y * 0.08 + 7.1, _Time.y * 0.09 + 3.4)).x - 0.5);
                            float2 bioWarpXZ = bioAdvXZ + bioSwirl * 1.15;

                            // Real multi-scale cellular Voronoi bubble lace (T_VRCWater_FoamLace) carving bold lacy foam spiderwebs!
                            float2 bCoordA = float2(
                                dot(bioWarpXZ, bwDir) * 0.25 - _Time.y * 0.09,
                                dot(bioWarpXZ, bwPerp) * 0.46 + _Time.y * 0.02);
                            float2 bCoordB = bioWarpXZ * 0.62 - bwDir * (_Time.y * 0.13);
                            float bLaceA = VRCWater_SampleFoamLaceTexLOD(bCoordA * (bScale * 0.52), bioMip);
                            float bLaceB = VRCWater_SampleFoamLaceTexLOD(bCoordB * (bScale * 0.54), bioMip);

                            float bNearFade = 1.0 - smoothstep(4.0, 22.0, i.waterEyeDepth);
                            float bMicroLace = (bNearFade > 0.01)
                                ? VRCWater_SampleFoamLaceTexLOD((bioWarpXZ * 1.45 + float2(_Time.y * 0.05, -_Time.y * 0.05)) * (bScale * 0.95), 0.0)
                                : 0.5;

                            // Smooth cohesive billowing fluid curls (ZERO grainy TV-static stipple!)
                            float3 bBillowG = VRCWater_ValueNoise2DGrad(bioWarpXZ * 0.90 - bwDir * (_Time.y * 0.16));
                            float  bDetail  = VRCWater_ValueNoise2DGrad(bioWarpXZ * 2.05 + float2(_Time.y * 0.11, -_Time.y * 0.09)).x;
                            float  bCloud   = saturate(wave.oceanFoamCloud * 0.54 + bBillowG.x * 0.36 + bDetail * 0.10);

                            float bDistSoft = saturate((i.waterEyeDepth - 24.0) / 70.0);
                            float rawWeb    = saturate(bLaceA * 0.52 + bLaceB * 0.34 + bMicroLace * (0.20 * bNearFade));
                            // Bold lacy spiderweb veins with clean dark water cavities between bright cyan threads!
                            float carvedWeb = lerp(smoothstep(0.32, 0.74, rawWeb * 0.84 + bCloud * 0.28), rawWeb, bDistSoft * 0.45);
                            // Creamy cohesive billowing aerated crest foam coupled to real ocean foam density!
                            float foamScatter = 0.72 + 0.48 * saturate(oceanFoam * 1.15 + oceanFrothCore * 0.55);
                            float frothyBurst = lerp(smoothstep(0.20, 0.74, bCloud * 0.72 + rawWeb * 0.36), bCloud, bDistSoft * 0.40);

                            // Tier 1: Silky 3D Translucent Liquid Neon-Glass Curling Wave Belly (glows INSIDE steep curved wave wall!)
                            float waveSlopeBoost = 0.60 + 0.40 * saturate(length(wave.totalSlopeXZ) * 1.85 + wave.oceanCrestSSS * 0.65);
                            float viewTransmit   = lerp(1.0, 0.54, fresnel);
                            float bioSubsurface  = saturate(wave.oceanBioVolumeMask) * lerp(0.76, 1.18, bBillowG.x)
                                                 * waveSlopeBoost * viewTransmit * foamDepthGate;

                            // Tier 2: Reticulated Cellular Lacy Glowing Foam Web (bold glowing filaments over dark water cavities!)
                            float bioLacyWeb = saturate(max(wave.oceanBioLaceMask, bioShallowFallback * 0.75))
                                             * carvedWeb * (0.58 + 0.62 * bCloud) * foamDepthGate;

                            // Tier 3: Cohesive Billowing White-Blue Aerated Crash Cores (3D foam micro-relief + real foam scatter!)
                            float3 bioFoamN  = normalize(float3(-bBillowG.y, 1.0, -bBillowG.z));
                            float foamRelief = 0.76 + 0.24 * saturate(dot(bioFoamN, normalize(V + float3(0.0, 0.55, 0.0))));
                            float bioCrestBurst = saturate(max(wave.oceanBioSurfMask, bioShallowFallback * 0.85))
                                                * lerp(0.28, 1.16, frothyBurst) * foamRelief * foamScatter * foamDepthGate;

                            // Tier 4: Glossy Obsidian Forward-Trough Mirror Reflection (shimmering blue streaks reflected from looming crest!)
                            float3 crestGlowDir = normalize(float3(-bwDir.x * 0.55, 0.62, -bwDir.y * 0.55));
                            float rippleGlint   = 0.36 + 0.64 * pow(saturate(dot(N, normalize(V + crestGlowDir))), 6.0);
                            float troughFresnel = 0.14 + 0.86 * saturate(fresnel * 1.35);
                            float bioTroughMirror = saturate(wave.oceanBioTroughRefl) * troughFresnel * rippleGlint
                                                  * (1.0 - saturate(bioCrestBurst * 0.85)) * foamDepthGate;

                            // Tier 5: Active Player/Prop Wading Footstep Vortex & Splash Ring!
                            float bioWakeRing = bioWakeRaw * lerp(0.62, 1.18, rawWeb * 0.52 + bCloud * 0.48) * foamDepthGate;

                            // Tier 6: Sparse Jewel-Like Twinkling Plankton Starfield Diamonds!
                            float planktonStars = VRCWater_EvaluatePlanktonSparkles(bioAdvXZ, _Time.y, i.waterEyeDepth);
                            float starCarrier   = saturate(bioCrestBurst * 1.12 + bioLacyWeb * 1.35 + bioSubsurface * 0.42 + bioWakeRing * 1.65);
                            float bioStarfield  = planktonStars * starCarrier;

                            // Auto-adapt contrast across daytime preview vs dusk/night (e.g. CloudSkyLite 24h cycle)
                            float sceneLuma   = dot(mainLightCol + skyAmbientTop, float3(0.2126, 0.7152, 0.0722));
                            float nightFactor = 1.0 - smoothstep(0.08, 1.25, sceneLuma);
                            float bioExposure = lerp(0.62, 1.46, nightFactor);

                            // Physically calibrated Noctiluca scintillans 460-480nm cooling emission spectrum:
                            //   Wave-Face Neon Glass -> deep velvety 462nm royal sapphire -> translucent electric aqua in thin curl
                            //   Lacy Decaying Web    -> cool 468nm indigo-cobalt spiderweb veins
                            //   Trough Mirror Glint  -> glossy royal-to-electric blue rippled reflection
                            //   Plunging Crash Core  -> vivid 475nm Pingtan cyan-blue -> incandescent frosted white-cyan shear peaks
                            //   Plankton Diamonds    -> sparse razor-crisp sparkling electric-cyan pinpoints
                            float  thinCurlT    = saturate(wave.oceanCrestSSS * 0.75 + bioSubsurface * 0.35);
                            float3 colSapphire  = lerp(float3(0.003, 0.058, 0.94), float3(0.008, 0.28, 1.12), thinCurlT * 0.55);
                            float3 colCobaltWeb = lerp(float3(0.006, 0.16, 1.02), _OceanBioColor.rgb, saturate(bioLacyWeb * 0.85 + 0.22));
                            float3 colMirrorRef = lerp(float3(0.004, 0.12, 0.96), _OceanBioColor.rgb, saturate(rippleGlint * 0.70));
                            float  hotTip       = smoothstep(0.42, 0.94, max(bioCrestBurst, bioWakeRing));
                            float3 colBurstCore = lerp(_OceanBioColor.rgb, _OceanBioColor.rgb * 1.14 + float3(0.32, 0.60, 0.74), hotTip * 0.82);
                            float3 colStarPin   = _OceanBioColor.rgb * 0.88 + float3(0.45, 0.82, 1.08);

                            float bioBurstPeak = max(bioCrestBurst, bioWakeRing);
                            float3 bioEmission = colSapphire  * ((bioSubsurface   > 1e-5 ? pow(bioSubsurface,   1.12) : 0.0) * 0.84)
                                               + colCobaltWeb * ((bioLacyWeb      > 1e-5 ? pow(bioLacyWeb,      1.08) : 0.0) * 1.06)
                                               + colMirrorRef * ((bioTroughMirror > 1e-5 ? pow(bioTroughMirror, 1.10) : 0.0) * 0.58)
                                               + colBurstCore * ((bioBurstPeak    > 1e-5 ? pow(bioBurstPeak,    1.18) : 0.0) * 1.48)
                                               + colStarPin   * (bioStarfield * 1.18);

                            finalColor += bioEmission * (_OceanBioluminescence * bioExposure);

                            float bioOpacityMask = saturate(max(max(bioCrestBurst * 0.92, bioLacyWeb * 0.72), max(bioWakeRing * 0.95, bioStarfield * 0.65)));
                            alpha = saturate(max(alpha, bioOpacityMask * saturate(_OceanBioluminescence * 0.52)));
                        }
                    }
                #endif

                finalColor = VRCWater_ApplyTonalConvergence(finalColor, _ToneConvergence);
                UNITY_APPLY_FOG(i.fogCoord, finalColor);
                return half4(finalColor, alpha);
            }
            ENDCG
        }

        // =========================================================================
        // PASS 2: Closest Visible Back Face (Underwater Underside TIR & Snell's Window)
        // Applies EXACT millimeter-accurate VRCWater_EvaluateUnderwaterMedium using
        // real world-space travelDist = length(i.worldPos - _WorldSpaceCameraPos)!
        // Eliminates ALL 3.4m/8.0m distance cliff seams against UnderwaterOverlay!
        // =========================================================================
        Pass
        {
            Name "FORWARD_BACK"
            Tags { "LightMode" = "ForwardBase" }

            Cull Front
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha

            // Only draw where Front Face (128), CutMask (32), AND AquariumSide (16) are all 0 (ReadMask 176 = 128|32|16), then tag 64
            Stencil
            {
                Ref 64
                ReadMask 176
                WriteMask 192
                Comp Equal
                Pass Replace
            }

            CGPROGRAM
            #pragma target 4.5
            #pragma vertex vertBack
            #pragma fragment fragBack
            #pragma multi_compile_fwdbase
            #pragma multi_compile_instancing

            #pragma shader_feature_local _USE_SCENE_DEPTH
            #pragma shader_feature_local _USE_CHROMATIC_ABERRATION
            #pragma shader_feature_local _USE_DETAIL_NORMAL_MAP
            #pragma shader_feature_local _USE_BACKFACE_SNELL
            #pragma shader_feature_local _USE_INTERACTIVE_RIPPLES
            #pragma shader_feature_local _USE_OCEAN_MODE

            #include "Core/VRCWater_Common.cginc"
            #include "Core/VRCWater_Waves.cginc"
            #include "Core/VRCWater_Optics.cginc"
            #include "Core/VRCWater_UnderwaterMedium.cginc"

            half4 _UnderwaterAbsorptionColor;
            float _UnderwaterAbsorptionDensity;
            half4 _UnderwaterScatterColor;
            float _UnderwaterScatterIntensity;
            float _GodRaysIntensity;
            float _GodRaysScale;
            float _UnderwaterDustIntensity;
            float _UnderwaterDustScale;

            struct appdataBack
            {
                float4 vertex  : POSITION;
                float3 normal  : NORMAL;
                float4 tangent : TANGENT;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2fBack
            {
                float4 pos            : SV_POSITION;
                float3 worldPos       : TEXCOORD0;
                float3 worldRay       : TEXCOORD1;
                float4 screenPos      : TEXCOORD2;
                float  waterEyeDepth  : TEXCOORD3;
                float3 worldNormal    : TEXCOORD4;
                float3 worldTangent   : TEXCOORD5;
                float3 worldBitangent : TEXCOORD6;
                float3 restWorldPos   : TEXCOORD7;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2fBack vertBack(appdataBack v)
            {
                v2fBack o;
                UNITY_INITIALIZE_OUTPUT(v2fBack, o);
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                float3 restWorldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                #if defined(_USE_OCEAN_MODE)
                    if (_OceanFollowCameraXZ > 0.5)
                    {
                        float snapStep = max(_OceanCameraSnapStep, 0.04);
                        float2 objOriginXZ = float2(unity_ObjectToWorld._m03, unity_ObjectToWorld._m23);
                        float2 camSnapXZ = VRCWater_SnapOceanCameraXZ(snapStep);
                        restWorldPos.xz = (restWorldPos.xz - objOriginXZ) + camSnapXZ;
                    }
                #endif
                float3 worldPos = restWorldPos + VRCWater_EvaluateVertexDisplacement(restWorldPos, _Time.y);

                o.pos = UnityWorldToClipPos(worldPos);
                o.worldPos = worldPos;
                o.restWorldPos = restWorldPos;
                o.worldRay = worldPos - _WorldSpaceCameraPos;
                o.screenPos = ComputeNonStereoScreenPos(o.pos);
                o.waterEyeDepth = -mul(UNITY_MATRIX_V, float4(worldPos, 1.0)).z;

                VRCWater_BuildWorldTBN(v.normal, v.tangent, o.worldNormal, o.worldTangent, o.worldBitangent);
                return o;
            }

            half4 fragBack(v2fBack i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                // Mirror-image exact topological split: clip BackFace wherever camera near-plane pixel is in dry air!
                #if defined(_USE_OCEAN_MODE)
                    float maxWaveBand = VRCWATER_OCEAN_MAX_WAVE_BAND;
                #else
                    float maxWaveBand = _SwellAmplitude * 1.60 + 0.30;
                #endif
                UNITY_BRANCH
                if (_WorldSpaceCameraPos.y > i.restWorldPos.y - maxWaveBand)
                {
                    if (_WorldSpaceCameraPos.y > i.restWorldPos.y + maxWaveBand + 0.25)
                    {
                        clip(-1.0);
                    }
                    else
                    {
                        float3 nearPos = _WorldSpaceCameraPos + (i.worldRay / max(i.waterEyeDepth, 1e-4)) * _ProjectionParams.y;
                        float nearSurfY = VRCWater_EvaluateWaterlineHeight(nearPos.xz, i.restWorldPos.y, _Time.y);
                        if ((nearSurfY - nearPos.y) < 0.0)
                        {
                            clip(-1.0);
                        }
                    }
                }

                float2 screenUV = i.screenPos.xy / max(i.screenPos.w, 1e-5);
                float3 V = normalize(_WorldSpaceCameraPos - i.worldPos);

                VRCWaterWaveSample wave = VRCWater_EvaluateSurfaceWavesEx(
                    i.worldPos, i.restWorldPos.xz, i.worldNormal, i.worldTangent, i.worldBitangent, _Time.y, false);

                float3 baseN = -normalize(i.worldNormal);
                float3 N = -wave.worldNormal;
                float3 refrN = -wave.refractionNormal;

                #if defined(_USE_SCENE_DEPTH)
                    const bool useDepth = true;
                #else
                    const bool useDepth = false;
                #endif

                VRCWaterRefractionResult refr = VRCWater_SampleRefraction(
                    screenUV, i.worldPos, i.worldRay, i.waterEyeDepth, refrN, baseN, false, useDepth);

                float baseRoughness = saturate(1.0 - _Smoothness + wave.distantRoughness);
                float perceptualRoughness = VRCWater_FilterPerceptualRoughness(N, baseRoughness, _SpecularAntiAliasing);

                float3 L = VRCWater_SafeLightDir(_WorldSpaceLightPos0.xyz);
                float3 backLightCol = _LightColor0.rgb * VRCWater_SunHorizonGate(L);
                float3 ambientSH = max(VRCWater_NightAmbient(L, _LightColor0.rgb), ShadeSH9(half4(0.0, 1.0, 0.0, 1.0)));

                #if defined(_USE_BACKFACE_SNELL)
                    float3 surfaceCol = VRCWater_EvaluateBackfaceSnell(
                        refr.color, i.worldPos, screenUV, i.worldRay / max(i.waterEyeDepth, 1e-4), N, V, perceptualRoughness, ambientSH, backLightCol);
                #else
                    float3 surfaceCol = refr.color * _UnderwaterTint.rgb;
                #endif

                // Apply tone convergence BEFORE underwater medium so deep-water scatter matches UnderwaterOverlay 1:1!
                surfaceCol = VRCWater_ApplyTonalConvergence(surfaceCol, _ToneConvergence);

                float travelDist = length(i.worldRay);
                float3 rayDir = i.worldRay / max(travelDist, 1e-4);

                // Pass exact mean water level (i.restWorldPos.y) — NEVER fluctuating wave-trough i.worldPos.y —
                // so god-ray ceiling matches UnderwaterOverlay Pass 2 bit-for-bit across the entire underwater horizon!
                float3 finalColor = VRCWater_EvaluateUnderwaterMediumWithDust(
                    surfaceCol,
                    travelDist,
                    i.pos.xy,
                    _WorldSpaceCameraPos,
                    rayDir,
                    i.restWorldPos.y,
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
                    _Time.y * _WaveTimeScale);

                return half4(finalColor, 1.0);
            }
            ENDCG
        }

        // =========================================================================
        // PASS 3: ForwardAdd Point / Spot Specular + Directional Cookie Cloud Shadows
        // (Zero overhead when sun has no cookie; automatically restores FULL direct
        //  water optics — sun glitter, wave-crest SSS, caustics & sunlit foam —
        //  modulated by live drifting CloudSky / CloudSkyLite cloud shadow cookies!)
        // =========================================================================
        Pass
        {
            Name "FORWARD_ADD"
            Tags { "LightMode" = "ForwardAdd" }

            Cull Back
            ZWrite Off
            ZTest LEqual
            Blend One One

            // Restrict above-water point/spot specular strictly to above-water surface pixels outside CutMask (32) & AquariumSide (16) (ReadMask 240)
            Stencil
            {
                Ref 128
                ReadMask 240
                Comp Equal
            }

            CGPROGRAM
            #pragma target 4.5
            #pragma vertex vertAdd
            #pragma fragment fragAdd
            #pragma multi_compile_fwdadd
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #pragma shader_feature_local _USE_SCENE_DEPTH
            #pragma shader_feature_local _USE_DETAIL_NORMAL_MAP
            #pragma shader_feature_local _USE_CAUSTICS
            #pragma shader_feature_local _USE_CAUSTICS_TEXTURE
            #pragma shader_feature_local _USE_INTERACTIVE_RIPPLES
            #pragma shader_feature_local _USE_OCEAN_MODE

            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "AutoLight.cginc"
            #include "Core/VRCWater_Common.cginc"
            #include "Core/VRCWater_Waves.cginc"
            #include "Core/VRCWater_Optics.cginc"
            #include "Core/VRCWater_Caustics.cginc"

            struct appdataAdd
            {
                float4 vertex  : POSITION;
                float3 normal  : NORMAL;
                float4 tangent : TANGENT;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2fAdd
            {
                float4 pos              : SV_POSITION;
                float3 worldPos         : TEXCOORD0;
                float3 worldNormal      : TEXCOORD1;
                float3 worldTangent     : TEXCOORD2;
                float3 worldBitangent   : TEXCOORD3;
                UNITY_LIGHTING_COORDS(4, 5)
                UNITY_FOG_COORDS(6)
                float3 restWorldXZ_EyeZ : TEXCOORD7;
                float4 screenPos        : TEXCOORD8;
                float3 worldRay         : TEXCOORD9;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2fAdd vertAdd(appdataAdd v)
            {
                v2fAdd o;
                UNITY_INITIALIZE_OUTPUT(v2fAdd, o);
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                float3 restWorldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                #if defined(_USE_OCEAN_MODE)
                    if (_OceanFollowCameraXZ > 0.5)
                    {
                        float snapStep = max(_OceanCameraSnapStep, 0.04);
                        float2 objOriginXZ = float2(unity_ObjectToWorld._m03, unity_ObjectToWorld._m23);
                        float2 camSnapXZ = VRCWater_SnapOceanCameraXZ(snapStep);
                        restWorldPos.xz = (restWorldPos.xz - objOriginXZ) + camSnapXZ;
                    }
                #endif
                float3 worldPos = restWorldPos + VRCWater_EvaluateVertexDisplacement(restWorldPos, _Time.y);
                v.vertex = mul(unity_WorldToObject, float4(worldPos, 1.0));

                o.pos = UnityObjectToClipPos(v.vertex);
                o.worldPos = worldPos;
                o.worldRay = worldPos - _WorldSpaceCameraPos;
                o.restWorldXZ_EyeZ = float3(restWorldPos.xz, -UnityObjectToViewPos(v.vertex).z);
                o.screenPos = ComputeNonStereoScreenPos(o.pos);

                VRCWater_BuildWorldTBN(v.normal, v.tangent, o.worldNormal, o.worldTangent, o.worldBitangent);
                UNITY_TRANSFER_LIGHTING(o, float2(0, 0));
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            half4 fragAdd(v2fAdd i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                #if defined(DIRECTIONAL) || defined(DIRECTIONAL_COOKIE)
                    const bool evalFoamAdd = true;
                #else
                    const bool evalFoamAdd = false;
                #endif

                VRCWaterWaveSample wave = VRCWater_EvaluateSurfaceWavesEx(
                    i.worldPos, i.restWorldXZ_EyeZ.xy, i.worldNormal, i.worldTangent, i.worldBitangent, _Time.y, evalFoamAdd);

                float3 baseN = normalize(i.worldNormal);
                float3 N = wave.worldNormal;
                float3 refrN = wave.refractionNormal;
                float3 V = normalize(_WorldSpaceCameraPos - i.worldPos);
                float3 L = VRCWater_SafeLightDir(UnityWorldSpaceLightDir(i.worldPos));

                UNITY_LIGHT_ATTENUATION(atten, i, i.worldPos);

                float2 screenUV = i.screenPos.xy / max(i.screenPos.w, 1e-5);
                float waterEyeZ = max(i.restWorldXZ_EyeZ.z, 1e-4);

                #if defined(DIRECTIONAL) || defined(DIRECTIONAL_COOKIE)
                    // Full direct-sun optical response for Directional Light Cookies (CloudSky / CloudSkyLite cloud shadows)
                    // and secondary directional lights (e.g. Moon), 1:1 aligned with Pass 1 ForwardBase!
                    float dirAtten = atten * VRCWater_SunHorizonGate(L);
                    float3 dirLightCol = _LightColor0.rgb * dirAtten;

                    #if defined(_USE_SCENE_DEPTH)
                        const bool useDepthAdd = true;
                    #else
                        const bool useDepthAdd = false;
                    #endif

                    VRCWaterDepthInfo depthInfo = VRCWater_EvaluateDepthInfo(
                        screenUV, i.worldPos, i.worldRay, waterEyeZ, VRCWater_SurfaceFallback(i.worldRay, useDepthAdd), _MaxDepthClamp, useDepthAdd);

                    float shoreContactVertDAdd = VRCWater_ComputeShoreContactDepth(depthInfo, i.worldPos, 1.0);
                    if (_ShoreWaveDamping > 1e-4 && depthInfo.depthValid)
                    {
                        float shoreCalm = saturate(shoreContactVertDAdd / _ShoreWaveDamping);
                        N = normalize(lerp(baseN, N, lerp(0.18, 1.0, shoreCalm)));
                        refrN = normalize(lerp(baseN, refrN, lerp(0.18, 1.0, shoreCalm)));
                    }

                    // Quad-coherent caustics evaluated unconditionally before pixel-divergent branches
                    float3 grabBed = VRCWater_SampleGrabColor(screenUV);
                    float3 causticMacroN = normalize(lerp(baseN, refrN, 0.42));
                    float3 causticsRGB = VRCWater_EvaluateCaustics(
                        depthInfo, grabBed, L, dirLightCol, causticMacroN,
                        wave.rippleSlopeXZ, wave.causticBoost * 0.12 + wave.rippleCurvature, _Time.y * _WaveTimeScale);

                    float shoreDepthMetric = depthInfo.depthValid
                        ? VRCWater_ComputeShoreContactDepth(depthInfo, i.worldPos, 1.45)
                        : 1.0;

                    float shoreFoam = VRCWater_EvaluateShorelineLapFoam(i.worldPos, depthInfo, _Time.y * _WaveTimeScale);
                    float oceanFoam = 0.0;
                    float oceanFrothCore = 0.0;
                    float oceanBubblesAdd = 0.0;
                    float2 foamMicroGradAdd = float2(0.0, 0.0);
                    #if defined(_USE_OCEAN_MODE)
                        float3 safeBubbleColAdd = (dot(_OceanBubbleColor.rgb, float3(1.0, 1.0, 1.0)) > 1e-3)
                            ? _OceanBubbleColor.rgb
                            : float3(0.36, 0.78, 0.82);
                        VRCWater_EvaluateOceanFoamAndBubbles(
                            wave, i.restWorldXZ_EyeZ.xy, waterEyeZ, shoreDepthMetric, _Time.y,
                            oceanFoam, oceanFrothCore, oceanBubblesAdd, foamMicroGradAdd);
                    #endif

                    float combinedSurfaceFoam = saturate(max(shoreFoam, oceanFoam));
                    float baseRoughness = saturate(1.0 - _Smoothness + wave.distantRoughness + wave.foamRoughness + VRCWater_RainRoughness());
                    #if defined(_USE_OCEAN_MODE)
                        float grazingDistAdd = smoothstep(35.0, 280.0, waterEyeZ);
                        float grazingTermAdd = saturate(1.0 - saturate(dot(N, V)));
                        baseRoughness = saturate(baseRoughness + (grazingTermAdd > 1e-5 ? pow(grazingTermAdd, 3.2) : 0.0) * (0.11 * saturate(_OceanHorizonSoftness) * grazingDistAdd));
                        float foamRoughAdd = (_OceanFoamRoughness > 0.01) ? clamp(_OceanFoamRoughness, 0.15, 0.95) : 0.58;
                        float specFoamDampAdd = saturate(foamRoughAdd * 1.15 + 0.14);
                        float topDownAdd = saturate(_OceanTopDownDarken);
                    #else
                        float foamRoughAdd = 0.46;
                        float specFoamDampAdd = 0.78;
                        float topDownAdd = 0.0;
                    #endif
                    float perceptualRoughness = VRCWater_FilterPerceptualRoughness(N, baseRoughness, _SpecularAntiAliasing);
                    float effRoughness = saturate(perceptualRoughness + combinedSurfaceFoam * foamRoughAdd);

                    float NdotV = saturate(dot(N, V));
                    float fresnel = VRCWater_FresnelSchlick(NdotV, _FresnelF0, _FresnelPower);
                    float bodyWeight = 1.0 - fresnel * (1.0 - combinedSurfaceFoam * 0.60);

                    // 1. Cloud-shadowed underwater caustics + direct volume in-scatter + backlit wave-crest SSS + submerged bubbles
                    float3 transmittance = exp(-VRCWater_ComputeExtinction() * depthInfo.opticalDepth);
                    float3 causticsBody = max(causticsRGB, float3(0.0, 0.0, 0.0)) * (0.18 + 0.82 * saturate(grabBed * 1.45)) * transmittance;
                    float3 directVolAndSSS = VRCWater_EvaluateDirectVolumeAndSSSEx(
                        depthInfo.opticalDepth, N, V, L, dirLightCol, wave.oceanCrestSSS, topDownAdd);
                    #if defined(_USE_OCEAN_MODE)
                        if (oceanBubblesAdd > 1e-4)
                        {
                            float bIrr = 0.34 + 0.66 * saturate(dot(wave.macroWorldNormal, L));
                            float bBackBaseAdd = saturate(dot(V, -L) * 0.5 + 0.5);
                            float bBack = (bBackBaseAdd > 1e-5 ? pow(bBackBaseAdd, 2.4) : 0.0) * (0.28 + 0.72 * wave.oceanCrestSSS);
                            float3 bDirLit = safeBubbleColAdd * dirLightCol * (bIrr * 0.78 + bBack * 0.55);
                            bDirLit = bDirLit / (1.0 + bDirLit * 0.32);
                            float bVis = saturate(oceanBubblesAdd * smoothstep(0.025, 0.24, shoreDepthMetric) * 0.74);
                            causticsBody *= (1.0 - bVis);
                            directVolAndSSS = lerp(directVolAndSSS, max(directVolAndSSS * 0.92, bDirLit), bVis);
                        }
                    #endif

                    // 2. Cloud-shadowed GGX sun specular core + shimmering sun glitter highway (with HPWater macro self-occlusion!)
                    float3 sunSpecCore = VRCWater_EvaluateGGXSpecular(N, V, L, dirLightCol, effRoughness, _FresnelF0);
                    float3 sunGlitter  = VRCWater_EvaluateSunGlitterLobe(N, V, L, dirLightCol, effRoughness, _FresnelF0);
                    #if defined(_USE_OCEAN_MODE)
                        float indoorSkylightW = 0.0;
                        float macroSpecOcclAdd = VRCWater_EvaluateMacroSpecSelfOcclusion(wave.macroWorldNormal, L);
                    #else
                        float indoorSkylightW = saturate(1.0 - _LakeWindGustStrength * 20.0);
                        float macroSpecOcclAdd = 1.0;
                    #endif
                    float3 indoorSheen = (indoorSkylightW > 1e-3)
                        ? (VRCWater_EvaluateOverheadAreaSheen(N, V, L, dirLightCol) * indoorSkylightW)
                        : float3(0.0, 0.0, 0.0);
                    float3 directSpec = ((sunSpecCore + sunGlitter) * macroSpecOcclAdd + indoorSheen)
                        * (_DirectSpecularIntensity * (1.0 - combinedSurfaceFoam * specFoamDampAdd));

                    float3 addTotal = (causticsBody + directVolAndSSS) * bodyWeight + directSpec;

                    // 3. Cloud-shadowed direct sunlight on shoreline foam, ocean whitecaps/surf & wake foam (1:1 aligned with Pass 1!)
                    float NdotL = saturate(dot(N, L));
                    if (shoreFoam > 1e-4)
                    {
                        float3 rawS = dirLightCol * (0.34 + 0.66 * NdotL);
                        float3 shoreDirLit = _ShoreFoamColor.rgb * (rawS / (1.0 + rawS * 0.34));
                        float sW = saturate(shoreFoam * 0.54);
                        addTotal = addTotal * (1.0 - sW) + shoreDirLit * sW;
                    }
                    #if defined(_USE_OCEAN_MODE)
                        if (oceanFoam > 1e-4)
                        {
                            float3 foamNAdd = normalize(N + float3(-foamMicroGradAdd.x, 0.0, -foamMicroGradAdd.y) * (oceanFoam * 0.44));
                            float3 rawO = dirLightCol * (0.30 + 0.70 * saturate(dot(foamNAdd, L)));
                            float coreMask = saturate(oceanFrothCore * 1.35);
                            float foamBackBaseAdd = saturate(dot(V, -normalize(L + foamNAdd * 0.28)));
                            float foamBacklitAdd = (foamBackBaseAdd > 1e-5 ? pow(foamBackBaseAdd, 2.6) : 0.0)
                                                 * (0.32 + 0.68 * wave.oceanCrestSSS) * max(_OceanFoamScatter, 0.0);
                            float3 foamSSSAdd = lerp(_SubsurfaceColor.rgb, safeBubbleColAdd, 0.48) * dirLightCol * (foamBacklitAdd * (1.0 - coreMask * 0.35));
                            float3 crestDirLit = _ShoreFoamColor.rgb * (rawO / (1.0 + rawO * 0.34)) + foamSSSAdd * 0.62;
                            float oW = saturate(oceanFoam * lerp(0.60, 0.88, coreMask));
                            float3 foamDirCol = lerp(crestDirLit * 0.56, crestDirLit, coreMask);
                            addTotal = addTotal * (1.0 - oW) + foamDirCol * oW;
                        }
                    #endif
                    #if defined(_USE_INTERACTIVE_RIPPLES)
                        if (wave.foamMask > 1e-4)
                        {
                            float3 rawR = dirLightCol * (0.36 + 0.50 * NdotL);
                            float3 ripDirLit = _RippleFoamColor.rgb * (rawR / (1.0 + rawR * 0.72));
                            float rW = saturate(wave.foamMask * 0.76);
                            addTotal = addTotal * (1.0 - rW) + ripDirLit * rW;
                        }
                    #endif

                    // Match Pass 1 shoreline feathering & tonal convergence
                    float distEdgePadAdd = min(max(waterEyeZ - 18.0, 0.0) * 0.0038, 1.8);
                    float edgeFadeSpanAdd = lerp(max(_EdgeFadeDistance, 0.05) * 1.35, max(_EdgeFadeDistance, 0.075) * 2.10, wave.oceanSwashMask) + distEdgePadAdd;
                    float edgeAlphaAdd = depthInfo.depthValid ? smoothstep(0.0, edgeFadeSpanAdd, shoreDepthMetric) : 1.0;
                    float foamDepthGateAdd = smoothstep(0.008, 0.075 + distEdgePadAdd * 0.35, shoreDepthMetric);
                    float alphaAdd = saturate(max(edgeAlphaAdd, max(shoreFoam, oceanFoam * (1.0 - wave.oceanSwashMask * 0.34)) * foamDepthGateAdd * 0.68));

                    addTotal = VRCWater_ApplyTonalConvergence(addTotal, _ToneConvergence) * alphaAdd;
                    UNITY_APPLY_FOG_COLOR(i.fogCoord, addTotal, fixed4(0, 0, 0, 0));
                    return half4(addTotal, 0.0);
                #else
                    // Point / spot highlights obey the same depth switch as the base pass.
                    float edgeAlphaAdd = 1.0;
                    #if defined(_USE_SCENE_DEPTH)
                    bool isSkyAdd = false;
                    float sceneEyeZ = VRCWater_SampleSceneLinearEyeDepth(screenUV, isSkyAdd);
                    if (!isSkyAdd && VRCWater_UsableBedDepth(sceneEyeZ, waterEyeZ))
                    {
                        float distEdgePadAdd = min(max(waterEyeZ - 18.0, 0.0) * 0.0038, 1.8);
                        float edgeFadeSpanAdd = max(_EdgeFadeDistance, 0.05) * 1.35 + distEdgePadAdd;
                        edgeAlphaAdd = smoothstep(0.0, edgeFadeSpanAdd, max(sceneEyeZ - waterEyeZ, 0.0));
                    }
                    #endif

                    float baseRoughness = saturate(1.0 - _Smoothness + wave.distantRoughness + wave.foamRoughness);
                    float perceptualRoughness = VRCWater_FilterPerceptualRoughness(N, baseRoughness, _SpecularAntiAliasing);

                    float3 addSpec = VRCWater_EvaluateGGXSpecular(
                        N, V, L, _LightColor0.rgb * atten, perceptualRoughness, _FresnelF0)
                        * (_DirectSpecularIntensity * edgeAlphaAdd * (1.0 - max(wave.foamMask, wave.oceanFoamMask) * 0.65));

                    UNITY_APPLY_FOG_COLOR(i.fogCoord, addSpec, fixed4(0, 0, 0, 0));
                    return half4(addSpec, 0.0);
                #endif
            }
            ENDCG
        }
    }

    CustomEditor "VRCWater.Editor.VRCWaterSurfaceGUI"
}
