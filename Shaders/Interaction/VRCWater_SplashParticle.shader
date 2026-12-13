Shader "VRCWater/SplashParticle"
{
    Properties
    {
        [NoScaleOffset] _SplashSDFTex ("Liquid Sheet SDF & Breakup Texture (R=SDF, GB=Deriv, A=Cells)", 2D) = "gray" {}
        [NoScaleOffset] _SplashCrownAtlasA ("64-Frame Crown Atlas A (R=Alpha, G=Thick, B=Froth, A=Crisp)", 2D) = "white" {}
        [NoScaleOffset] _SplashCrownAtlasN ("64-Frame Crown Atlas Normal (RG=NormalXY, B=NormalZ)", 2D) = "bump" {}
        [NoScaleOffset] _SplashFoamRingTex ("Horizontal Surface Foam Ring Texture", 2D) = "white" {}
        _LiquidTint ("Liquid Transmission Tint", Color) = (0.86, 0.96, 1.0, 1.0)
        _SplashSSSColor ("Backlit Turquoise Liquid SSS Color", Color) = (0.18, 0.78, 0.88, 1.0)
        _SplashSSSStrength ("Backlit Liquid SSS Intensity", Range(0.0, 2.0)) = 0.58
        _FoamRimColor ("Aerated Rim Foam Color", Color) = (0.98, 0.995, 1.0, 1.0)
        _RefractionDistort ("Liquid Refraction Distortion", Range(0.0, 0.15)) = 0.055
        _FoamRimAmount ("Aerated Rim & Tip Froth", Range(0.0, 1.5)) = 0.62
        _SunGlintIntensity ("Sun Specular Sparkle", Range(0.0, 5.0)) = 2.40
        _SoftParticlesFactor ("Soft Particle Depth Fade (1/m)", Range(0.5, 12.0)) = 4.5
        [KeywordEnum(LiquidSheet, CrystalBead, UnderwaterBubble, CrownFlipbook, SurfaceFoam)] _SplashMode ("Liquid Particle Mode", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent+12"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
            "ForceNoShadowCasting" = "True"
        }

        // Captures the already-rendered pool water surface & environment behind airborne splashes
        // so splashes are transparent refractive liquid glass (Fluid Flux RM_PixelNormalOffset), NEVER white smoke!
        GrabPass { "_VRCWaterSplashGrabTex" }

        Cull Off
        Lighting Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            Name "SPLASH_REFRACTIVE"
            Tags { "LightMode" = "ForwardBase" }

            CGPROGRAM
            #pragma target 4.5
            #pragma vertex vertSplash
            #pragma fragment fragSplash
            #pragma multi_compile_fwdbase
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma shader_feature_local _SPLASHMODE_LIQUIDSHEET _SPLASHMODE_CRYSTALBEAD _SPLASHMODE_UNDERWATERBUBBLE _SPLASHMODE_CROWNFLIPBOOK _SPLASHMODE_SURFACEFOAM

            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "../Core/VRCWater_Common.cginc"
            #include "../Core/VRCWater_Optics.cginc"

            UNITY_DECLARE_SCREENSPACE_TEXTURE(_VRCWaterSplashGrabTex);
            UNITY_DECLARE_TEX2D(_SplashSDFTex);
            UNITY_DECLARE_TEX2D(_SplashCrownAtlasA);
            UNITY_DECLARE_TEX2D(_SplashCrownAtlasN);
            UNITY_DECLARE_TEX2D(_SplashFoamRingTex);

            half4 _LiquidTint;
            half4 _SplashSSSColor;
            float _SplashSSSStrength;
            half4 _FoamRimColor;
            float _RefractionDistort;
            float _FoamRimAmount;
            float _SunGlintIntensity;
            float _SoftParticlesFactor;

            struct appdataSplash
            {
                float4 vertex : POSITION;
                half4 color   : COLOR;
                float4 uv     : TEXCOORD0; // Standard: xy=uv, z=seed | CrownFlipbook: xy=uvA, zw=uvB
                float2 uv1    : TEXCOORD1; // CrownFlipbook: x=animBlend, y=seed
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2fSplash
            {
                float4 pos       : SV_POSITION;
                half4 color      : COLOR;
                float4 uv0       : TEXCOORD0;
                float2 uv1       : TEXCOORD1;
                float3 worldPos  : TEXCOORD2;
                float4 screenPos : TEXCOORD3;
                float  eyeDepth  : TEXCOORD4;
                float3 camRight  : TEXCOORD5;
                float3 camUp     : TEXCOORD6;
                UNITY_FOG_COORDS(7)
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2fSplash vertSplash(appdataSplash v)
            {
                v2fSplash o;
                UNITY_INITIALIZE_OUTPUT(v2fSplash, o);
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                float3 wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.color = v.color;
                o.uv0 = v.uv;
                o.uv1 = v.uv1;
                o.worldPos = wp;
                o.screenPos = ComputeNonStereoScreenPos(o.pos);
                o.eyeDepth = -UnityObjectToViewPos(v.vertex).z;
                o.camRight = UNITY_MATRIX_V[0].xyz;
                o.camUp = UNITY_MATRIX_V[1].xyz;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            float3 SampleSplashGrab(float2 depthUV)
            {
                float2 grabUV = VRCWater_DepthUVToGrabUV(saturate(depthUV));
                float2 stereoUV = UnityStereoTransformScreenSpaceTex(grabUV);
                return UNITY_SAMPLE_SCREENSPACE_TEXTURE(_VRCWaterSplashGrabTex, stereoUV).rgb;
            }

            half4 fragSplash(v2fSplash i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                float2 uv = i.uv0.xy;
                float seed = i.uv0.z;
                float lifeAlpha = saturate(i.color.a);
                float2 baseScreenUV = i.screenPos.xy / max(i.screenPos.w, 1e-5);

                // Soft-particle depth fade against stairs/walls
                bool isSky = false;
                float sceneZ = VRCWater_SampleSceneLinearEyeDepth(baseScreenUV, isSky);
                float softFade = isSky ? 1.0 : saturate((sceneZ - i.eyeDepth) * _SoftParticlesFactor);
                if (softFade <= 1e-3)
                {
                    discard;
                }

                float3 V = normalize(_WorldSpaceCameraPos - i.worldPos);
                float3 L = VRCWater_SafeLightDir(UnityWorldSpaceLightDir(i.worldPos));
                float3 sunCol = _LightColor0.rgb * VRCWater_SunHorizonGate(L);
                float3 ambient = max(float3(0.10, 0.14, 0.20), ShadeSH9(half4(0.0, 1.0, 0.0, 1.0)));

                #if defined(_SPLASHMODE_SURFACEFOAM)
                    // Horizontal Expanding Surface Whitewater Impact Collar (erodes from solid whitewater -> lacy Voronoi web!)
                    float4 ring = UNITY_SAMPLE_TEX2D(_SplashFoamRingTex, uv);
                    float erodeThresh = lerp(0.86, 0.08, lifeAlpha);
                    float foamBody = smoothstep(erodeThresh, erodeThresh + 0.20, ring.g);
                    float denseBoost = ring.r * smoothstep(0.35, 0.95, lifeAlpha);
                    float foamAlpha = saturate((foamBody * 0.88 + denseBoost * 0.55) * ring.a * smoothstep(0.0, 0.25, lifeAlpha));
                    if (foamAlpha <= 0.01)
                    {
                        discard;
                    }
                    float rawLuma = saturate(dot(float3(0.0, 1.0, 0.0), L)) * 0.72 + 0.35;
                    float3 lit = ambient + sunCol * rawLuma;
                    float3 foamCol = _FoamRimColor.rgb * (lit / (1.0 + lit * 0.52));
                    float3 finalFoam = lerp(foamCol * float3(0.86, 0.96, 1.0), foamCol, saturate(denseBoost + 0.35));
                    UNITY_APPLY_FOG(i.fogCoord, finalFoam);
                    return half4(finalFoam, saturate(foamAlpha * softFade * 0.26));
                #else

                float shapeAlpha = 0.0;
                float2 refractOffsetVS = float2(0.0, 0.0);
                float3 liquidNormalWS = V;
                float foamEdgeMask = 0.0;
                float sssMask = 0.0;

                #if defined(_SPLASHMODE_CROWNFLIPBOOK)
                    // 64-Frame (8x8 SubUV) Smooth-Blended Liquid Eruption Hero Crown & Rebound Jet!
                    float2 uvA = i.uv0.xy;
                    float2 uvB = i.uv0.zw;
                    float blendF = saturate(i.uv1.x);

                    float4 a0 = UNITY_SAMPLE_TEX2D(_SplashCrownAtlasA, uvA);
                    float4 a1 = UNITY_SAMPLE_TEX2D(_SplashCrownAtlasA, uvB);
                    float4 crownA = lerp(a0, a1, blendF);

                    float3 n0 = UNITY_SAMPLE_TEX2D(_SplashCrownAtlasN, uvA).rgb * 2.0 - 1.0;
                    float3 n1 = UNITY_SAMPLE_TEX2D(_SplashCrownAtlasN, uvB).rgb * 2.0 - 1.0;
                    float3 nBlend = lerp(n0, n1, blendF);
                    float nLenSq = dot(nBlend, nBlend);
                    float3 nVS = (nLenSq > 1e-5) ? (nBlend * rsqrt(nLenSq)) : float3(0.0, 0.0, 1.0);

                    shapeAlpha = saturate(crownA.r * smoothstep(0.0, 0.12, lifeAlpha) * lifeAlpha);
                    if (shapeAlpha <= 0.015)
                    {
                        discard;
                    }

                    liquidNormalWS = normalize(i.camRight * nVS.x + i.camUp * nVS.y + V * max(nVS.z, 0.35));
                    // Delicate crystal shimmer only (0.28x) — never smears dark window bars across bright water spray!
                    refractOffsetVS = -nVS.xy * (_RefractionDistort * 0.28 * (0.45 + 0.55 * crownA.g));
                    // Airy sunlit aerated whitewater spray mist & fine liquid arcs
                    foamEdgeMask = saturate(0.28 + crownA.b * _FoamRimAmount * 1.10 + (1.0 - crownA.g) * 0.18);
                    // Backlit sunlit aqua-white liquid glow
                    float backLight = pow(saturate(dot(-V, L) * 0.5 + 0.5), 2.0);
                    sssMask = saturate(crownA.g * (0.45 + 0.55 * backLight) * _SplashSSSStrength);

                #elif defined(_SPLASHMODE_CRYSTALBEAD)
                    float2 p = uv * 2.0 - 1.0;
                    float r2 = dot(p, p);
                    if (r2 > 1.0) discard;
                    float r = sqrt(r2);

                    // Crisp tiny sunlit water droplet (subtle refraction — zero black-striped glass marbles!)
                    float zSphere = sqrt(max(1.0 - r2, 0.0));
                    float3 nVS = float3(p.x, p.y, zSphere);
                    liquidNormalWS = normalize(i.camRight * nVS.x + i.camUp * nVS.y + V * nVS.z);

                    shapeAlpha = (1.0 - smoothstep(0.68, 1.0, r)) * smoothstep(0.0, 0.14, lifeAlpha);
                    refractOffsetVS = -p * (_RefractionDistort * 0.22 * zSphere);
                    foamEdgeMask = saturate(0.36 + pow(saturate(r), 1.6) * (_FoamRimAmount * 0.95));
                    sssMask = 0.28 * zSphere;

                #elif defined(_SPLASHMODE_UNDERWATERBUBBLE)
                    float2 p = uv * 2.0 - 1.0;
                    float r2 = dot(p, p);
                    if (r2 > 1.0) discard;
                    float r = sqrt(r2);

                    float zBub = sqrt(max(1.0 - r2, 0.0));
                    float3 nVS = float3(p.x, p.y, zBub);
                    liquidNormalWS = normalize(i.camRight * nVS.x + i.camUp * nVS.y + V * nVS.z);

                    float rim = pow(saturate(r), 2.2);
                    shapeAlpha = (1.0 - smoothstep(0.86, 1.0, r)) * saturate(0.28 + rim * 0.68) * lifeAlpha;
                    refractOffsetVS = p * (_RefractionDistort * 0.85 * zBub);
                    foamEdgeMask = rim * 0.22;

                #else
                    float2 p = uv * 2.0 - 1.0;
                    float r2 = dot(p, p);
                    if (r2 > 1.0) discard;
                    float r = sqrt(r2);

                    // _SPLASHMODE_LIQUIDSHEET: Distance-Field Liquid Crown Web + Normal Refraction
                    float2 sdfUV = uv * 1.05 + float2(frac(seed * 3.71), frac(seed * 7.13));
                    float4 sdfSample = UNITY_SAMPLE_TEX2D(_SplashSDFTex, sdfUV);

                    float radialEnvelope = (1.0 - smoothstep(0.16, 0.97, r));
                    float sdfField = radialEnvelope * (0.34 + 0.66 * sdfSample.r);
                    float erodeThreshold = lerp(0.64, 0.15, lifeAlpha);
                    shapeAlpha = smoothstep(erodeThreshold, erodeThreshold + 0.12, sdfField);
                    if (shapeAlpha <= 0.01)
                    {
                        discard;
                    }

                    float2 sdfGrad = (sdfSample.gb * 2.0 - 1.0) * 1.55;
                    float3 nVS = normalize(float3(p.x * 0.60 + sdfGrad.x, p.y * 0.60 + sdfGrad.y, 0.78));
                    liquidNormalWS = normalize(i.camRight * nVS.x + i.camUp * nVS.y + V * nVS.z);

                    refractOffsetVS = -nVS.xy * (_RefractionDistort * 1.25 * shapeAlpha);
                    float thinRim = 1.0 - smoothstep(erodeThreshold + 0.015, erodeThreshold + 0.24, sdfField);
                    foamEdgeMask = saturate(thinRim * (0.45 + 0.95 * sdfSample.a)) * _FoamRimAmount;
                #endif

                // Distance-scaled screen-space liquid refraction with soft HDR highlight protection
                float distScale = clamp(2.2 / max(i.eyeDepth, 0.45), 0.22, 1.35);
                float2 refrUV = saturate(baseScreenUV + refractOffsetVS * distScale);
                float3 rawGrab = SampleSplashGrab(refrUV);
                rawGrab = rawGrab / (1.0 + max(rawGrab - float3(0.82, 0.82, 0.82), float3(0.0, 0.0, 0.0)) * 0.58);

                float NdotV = saturate(dot(liquidNormalWS, V));
                // Keep airy spray luminous and clean (avoid muddy grey rim darkening on bright splashes!)
                #if defined(_SPLASHMODE_CROWNFLIPBOOK) || defined(_SPLASHMODE_CRYSTALBEAD)
                    float rimDarken = lerp(0.94, 1.0, pow(NdotV, 0.45));
                #else
                    float rimDarken = lerp(0.78, 1.0, pow(NdotV, 0.52));
                #endif
                float3 refractedBg = rawGrab * _LiquidTint.rgb * rimDarken;

                // Sky reflection + crisp GGX sunlight sparkle + backlit turquoise SSS on flying liquid walls
                float fresnel = saturate(0.05 + 0.95 * pow(1.0 - NdotV, 3.4));
                float3 reflDir = reflect(-V, liquidNormalWS);
                float3 skyRefl = VRCWater_SampleEnvironmentReflection(i.worldPos, reflDir, 0.07);
                skyRefl = skyRefl / (1.0 + skyRefl * 0.42);
                float3 sunSpec = VRCWater_EvaluateGGXSpecular(liquidNormalWS, V, L, sunCol, 0.055, 0.036) * _SunGlintIntensity;
                sunSpec = sunSpec / (1.0 + sunSpec * 0.24);

                float3 clearLiquid = lerp(refractedBg, skyRefl, fresnel * 0.58) + _SplashSSSColor.rgb * (sunCol + ambient * 0.55) * (sssMask * 0.28);
                float3 rawFoamLight = ambient * 1.20 + sunCol * (0.55 + 0.45 * saturate(dot(liquidNormalWS, L) * 0.65 + 0.35));
                float3 foamLit = _FoamRimColor.rgb * (rawFoamLight / (1.0 + rawFoamLight * 0.48));
                float3 finalRGB = lerp(clearLiquid, foamLit, saturate(foamEdgeMask)) + sunSpec;

                // Clean, airy, non-intrusive splash presence (THE Swimming Pool aesthetic — never opaque gelatin walls!)
                #if defined(_SPLASHMODE_CROWNFLIPBOOK)
                    float baseOpac = lerp(0.22, 0.54, saturate(fresnel * 0.70 + foamEdgeMask * 0.85));
                    float nearCamFade = smoothstep(0.45, 1.15, i.eyeDepth);
                #elif defined(_SPLASHMODE_CRYSTALBEAD)
                    float baseOpac = lerp(0.32, 0.74, saturate(fresnel * 0.85 + foamEdgeMask * 0.85));
                    float nearCamFade = smoothstep(0.38, 0.90, i.eyeDepth);
                #elif defined(_SPLASHMODE_UNDERWATERBUBBLE)
                    float baseOpac = 0.68;
                    float nearCamFade = smoothstep(0.18, 0.48, i.eyeDepth);
                #else
                    float baseOpac = lerp(0.28, 0.58, saturate(fresnel * 0.85 + foamEdgeMask * 1.05));
                    float nearCamFade = smoothstep(0.42, 1.00, i.eyeDepth);
                #endif

                float specLuma = max(sunSpec.r, max(sunSpec.g, sunSpec.b));
                float finalAlpha = saturate((shapeAlpha * baseOpac + saturate(specLuma * 0.42) * shapeAlpha) * softFade * nearCamFade);

                UNITY_APPLY_FOG(i.fogCoord, finalRGB);
                return half4(finalRGB, finalAlpha);
                #endif
            }
            ENDCG
        }
    }
}
