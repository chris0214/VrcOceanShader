Shader "VRCWater/CoastalWetSand"
{
    // Plan A Universal Coastal Receding Wet-Sand Overlay (Zero GrabPass, Queue = Transparent-12 = 2988)
    // Works automatically on BOTH Unity Terrain AND arbitrary Blender/Scene Meshes without modifying their shaders!
    // Renders strictly BEFORE VRCWater/Surface (2996) so thin translucent swash water refracts over darkened wet sand!
    Properties
    {
        _WaterLevel ("Ocean Mean Water Level Y (m)", Float) = 0.0
        _WetDarkeningTint ("Porous Wet Sand Darkening Tint (Linear)", Color) = (0.48, 0.45, 0.41, 1)
        _WetDarkeningStrength ("Wet Porosity Darkening Strength", Range(0.0, 1.0)) = 0.86
        _WetGlossStrength ("Wet Mirror Sky Reflection & Sun Sheen", Range(0.0, 1.8)) = 0.88
        _WetSmoothness ("Wet Sand Film Smoothness", Range(0.55, 0.98)) = 0.91
        _WetMaxElevation ("Max Swash Wetness Height Above Sea Level (m)", Range(0.25, 4.0)) = 1.65

        [NoScaleOffset] _OceanCoastSDFTex ("Ocean Coastline SDF & Bathymetry", 2D) = "white" {}
        _OceanCoastBounds ("Ocean Coast SDF Bounds (MinXZ, InvSpanXZ)", Vector) = (0, 0, 0, 0)
        _OceanWindDirection ("Ocean Wind & Swell Direction (deg)", Range(0.0, 360.0)) = 222.0
        _OceanSurfIntensity ("Ocean Coastal Breaking Surf Intensity", Range(0.0, 2.0)) = 1.15
        _OceanSwashRunup ("Ocean Coastal Swash Run-Up Reach (m)", Range(0.5, 10.0)) = 4.6
        _WaveTimeScale ("Time Scale", Range(0.0, 3.0)) = 1.0
        _OceanBioluminescence ("Stranded Wet-Sand Blue Tears Intensity", Range(0.0, 3.0)) = 0.0
        [HDR] _OceanBioColor ("Stranded Wet-Sand Blue Tears Color", Color) = (0.05, 0.72, 1.55, 1)
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent-12"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
            "ForceNoShadowCasting" = "True"
        }

        CGINCLUDE
        #include "UnityCG.cginc"
        #include "Lighting.cginc"
        #include "../Core/VRCWater_Common.cginc"
        #include "VRCWater_Ocean.cginc"

        float _WaterLevel;
        half4 _WetDarkeningTint;
        float _WetDarkeningStrength;
        float _WetGlossStrength;
        float _WetSmoothness;
        float _WetMaxElevation;

        UNITY_DECLARE_TEX2D(_OceanCoastSDFTex);
        float4 _OceanCoastSDFTex_TexelSize;
        float4 _OceanCoastBounds;
        float _OceanWindDirection;
        float _OceanSurfIntensity;
        float _OceanSwashRunup;
        float _WaveTimeScale;
        float _OceanBioluminescence;
        half4 _OceanBioColor;

        struct appdataWetSand
        {
            float4 vertex : POSITION;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct v2fWetSand
        {
            float4 pos         : SV_POSITION;
            float3 worldRay    : TEXCOORD0;
            float4 screenPos   : TEXCOORD1;
            float  boxEyeDepth : TEXCOORD2;
            UNITY_VERTEX_INPUT_INSTANCE_ID
            UNITY_VERTEX_OUTPUT_STEREO
        };

        v2fWetSand vertWetSand(appdataWetSand v)
        {
            v2fWetSand o;
            UNITY_INITIALIZE_OUTPUT(v2fWetSand, o);
            UNITY_SETUP_INSTANCE_ID(v);
            UNITY_TRANSFER_INSTANCE_ID(v, o);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

            float3 worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
            o.pos = UnityObjectToClipPos(v.vertex);
            o.worldRay = worldPos - _WorldSpaceCameraPos;
            o.screenPos = ComputeNonStereoScreenPos(o.pos);
            o.boxEyeDepth = -UnityObjectToViewPos(v.vertex).z;
            return o;
        }

        // Evaluates exact world position, reconstructed surface normal, 4-8s receding wet-sand memory [0..1],
        // and signed coastline distance / shore normal for synchronized Pingtan wet-sand Blue Tears mirror reflections!
        void EvaluateCoastalWetSandSample(
            v2fWetSand i,
            out float3 outHitPos,
            out float3 outHitNormal,
            out float  outWetMask,
            out float  outEdgeFade,
            out float  outSignedDistM,
            out float2 outShoreN)
        {
            outHitPos = float3(0.0, 0.0, 0.0);
            outHitNormal = float3(0.0, 1.0, 0.0);
            outWetMask = 0.0;
            outEdgeFade = 0.0;
            outSignedDistM = 10.0;
            outShoreN = float2(-0.7071, -0.7071);

            float2 screenUV = i.screenPos.xy / max(i.screenPos.w, 1e-5);
            bool isSky = false;
            float sceneEyeDepth = VRCWater_SampleSceneLinearEyeDepth(screenUV, isSky);
            float safeBoxZ = max(i.boxEyeDepth, 1e-4);
            float3 rayPerUnitZ = i.worldRay / safeBoxZ;
            float3 hitPos = _WorldSpaceCameraPos + rayPerUnitZ * sceneEyeDepth;

            // Quad-coherent screen-space surface normal (always evaluated unconditionally before early-outs!)
            float3 dpdx = ddx(hitPos);
            float3 dpdy = ddy(hitPos);
            float3 rawN = cross(dpdy, dpdx);
            float nLenSq = dot(rawN, rawN);
            float3 hitN = (nLenSq > 1e-10) ? (rawN * rsqrt(nLenSq)) : float3(0.0, 1.0, 0.0);
            if (dot(hitN, -rayPerUnitZ) < 0.0)
            {
                hitN = -hitN;
            }

            outHitPos = hitPos;
            outHitNormal = hitN;

            if (isSky || _OceanCoastBounds.z <= 1e-6 || _OceanCoastBounds.w <= 1e-6 || _OceanCoastSDFTex_TexelSize.z <= 16.0)
            {
                return;
            }

            // Distance fade so distant mountain horizons skip unnecessary reflection
            float camDist = length(hitPos - _WorldSpaceCameraPos);
            float distFade = 1.0 - smoothstep(140.0, 260.0, camDist);
            if (distFade <= 1e-3)
            {
                return;
            }

            float2 uv = (hitPos.xz - _OceanCoastBounds.xy) * _OceanCoastBounds.zw;
            if (uv.x <= 0.005 || uv.x >= 0.995 || uv.y <= 0.005 || uv.y >= 0.995)
            {
                return;
            }

            // Reject pixels below immediate shallow waterline (-0.60m) or high up on dry dunes/trees
            float hAbove = hitPos.y - _WaterLevel;
            float maxElev = max(_WetMaxElevation, 0.25);
            if (hAbove < -0.60 || hAbove > maxElev + 0.25)
            {
                return;
            }

            // Restrict glossy sand film strictly to gentle beach slopes (zero darkening on vertical concrete seawalls/rocks!)
            float slopeKeep = smoothstep(0.55, 0.82, hitN.y);
            if (slopeKeep <= 1e-3)
            {
                return;
            }

            float4 sdf = UNITY_SAMPLE_TEX2D_LOD(_OceanCoastSDFTex, uv, 0.0);
            float signedDistM = sdf.r * 72.0 - 8.0;
            if (signedDistM > 4.5)
            {
                return;
            }
            float signedDepthM = VRCWater_DecodeSignedCoastDepth(sdf.g);
            // Reject overhanging piers, floating hulls & avatars above the baked beach elevation!
            float onBeachGate = 1.0 - smoothstep(0.28, 0.72, abs(hitPos.y - (_WaterLevel - signedDepthM)));
            if (onBeachGate <= 1e-3)
            {
                return;
            }
            float2 shoreN = sdf.ba * 2.0 - 1.0;
            float snLen = length(shoreN);
            shoreN = (snLen > 1e-3) ? (shoreN / snLen) : float2(-0.7071, -0.7071);

            float t = _Time.y;
            // Exact same 2-point land-verified beach slope probe as VRCWater_Ocean.cginc -> 1:1 wet-sand & water-tongue lock!
            float2 dUVx = float2(_OceanCoastSDFTex_TexelSize.x * 1.5, 0.0);
            float2 dUVy = float2(0.0, _OceanCoastSDFTex_TexelSize.y * 1.5);
            float sdRx = UNITY_SAMPLE_TEX2D_LOD(_OceanCoastSDFTex, saturate(uv + dUVx), 0.0).r
                       - UNITY_SAMPLE_TEX2D_LOD(_OceanCoastSDFTex, saturate(uv - dUVx), 0.0).r;
            float sdRy = UNITY_SAMPLE_TEX2D_LOD(_OceanCoastSDFTex, saturate(uv + dUVy), 0.0).r
                       - UNITY_SAMPLE_TEX2D_LOD(_OceanCoastSDFTex, saturate(uv - dUVy), 0.0).r;
            float2 localGrad = float2(sdRx, sdRy);
            float lgLen = length(localGrad);
            float2 localShoreN = (lgLen > 1e-4) ? (-localGrad / lgLen) : shoreN;
            float nearWallBlend = (1.0 - smoothstep(1.0, 8.5, abs(signedDistM))) * 0.65;
            float2 rawProbeDir = lerp(shoreN, localShoreN, nearWallBlend);
            float probeLen = length(rawProbeDir);
            float2 probeDir = (probeLen > 1e-4) ? (rawProbeDir / probeLen) : shoreN;

            float2 probeNearXZ = hitPos.xz + probeDir * clamp(signedDistM + 0.90, -6.0, 32.0);
            float2 probeFarXZ  = hitPos.xz + probeDir * clamp(signedDistM + 2.20, -6.0, 32.0);
            float2 uvNear = clamp((probeNearXZ - _OceanCoastBounds.xy) * _OceanCoastBounds.zw, 0.005, 0.995);
            float2 uvFar  = clamp((probeFarXZ  - _OceanCoastBounds.xy) * _OceanCoastBounds.zw, 0.005, 0.995);
            float4 sdfNear = UNITY_SAMPLE_TEX2D_LOD(_OceanCoastSDFTex, uvNear, 0.0);
            float4 sdfFar  = UNITY_SAMPLE_TEX2D_LOD(_OceanCoastSDFTex, uvFar,  0.0);
            float inlandSlope = VRCWater_VerifyInlandBeachSlope(
                sdfNear.r * 72.0 - 8.0, VRCWater_DecodeSignedCoastDepth(sdfNear.g),
                sdfFar.r  * 72.0 - 8.0, VRCWater_DecodeSignedCoastDepth(sdfFar.g));

            float3 swashMem = VRCWater_EvaluateCoastalSwashMemoryWithSlope(
                hitPos.xz, signedDistM, signedDepthM, inlandSlope, shoreN, _OceanWindDirection, _OceanSwashRunup, _OceanSurfIntensity, t);
            float wetMemory = swashMem.y;

            // Smoothly bridge only the immediate shallow waterline (-0.48m .. 0m .. +maxElev) without staining offshore turquoise lagoon!
            float nGrain = VRCWater_ValueNoise2DGrad(hitPos.xz * 2.8).x;
            float shallowSubmergedFade = smoothstep(-0.48, -0.02, hAbove) * (1.0 - smoothstep(1.2, 4.2, signedDistM));
            float capBand = (1.0 - smoothstep(0.06, 0.34 + (nGrain - 0.5) * 0.08, hAbove))
                          * shallowSubmergedFade
                          * (1.0 - smoothstep(0.28, 0.58, inlandSlope));
            float elevGate = (1.0 - smoothstep(maxElev * 0.65, maxElev, hAbove)) * shallowSubmergedFade;

            float combinedWet = saturate(max(wetMemory * elevGate, capBand * (1.0 - smoothstep(2.0, 5.0, abs(signedDistM)))));
            float2 edge = min(uv, 1.0 - uv);
            float boundsMask = smoothstep(0.01, 0.10, min(edge.x, edge.y));

            outWetMask = combinedWet * slopeKeep * onBeachGate * boundsMask * distFade;
            // Expose mirror sky gloss strictly above shallow waterline so submerged seabed stays natural refracted sand
            outEdgeFade = smoothstep(-0.04, 0.10, hAbove) * onBeachGate * boundsMask * distFade;
            outSignedDistM = signedDistM;
            outShoreN = shoreN;
        }
        ENDCG

        // =====================================================================
        // PASS 0: Physical Porosity Albedo Darkening (Multiplicative: DstColor * SrcColor)
        // Zero GrabPass required — darkens ANY Terrain or Blender Mesh automatically!
        // =====================================================================
        Pass
        {
            Name "COASTAL_WETSAND_DARKEN"
            Tags { "LightMode" = "ForwardBase" }

            Cull Front
            ZWrite Off
            ZTest Always
            Blend DstColor Zero

            Stencil
            {
                Ref 0
                ReadMask 48
                Comp Equal
            }

            CGPROGRAM
            #pragma target 4.5
            #pragma vertex vertWetSand
            #pragma fragment fragWetSandDarken
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            half4 fragWetSandDarken(v2fWetSand i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                float3 hitPos, hitN;
                float wetMask, edgeFade, signedDistM;
                float2 shoreN;
                EvaluateCoastalWetSandSample(i, hitPos, hitN, wetMask, edgeFade, signedDistM, shoreN);

                float darkenW = saturate(wetMask * _WetDarkeningStrength);
                if (darkenW <= 1e-4)
                {
                    clip(-1.0);
                }
                half4 multCol = half4(lerp(float3(1.0, 1.0, 1.0), _WetDarkeningTint.rgb, darkenW), 1.0);
                #if defined(FOG_LINEAR) || defined(FOG_EXP) || defined(FOG_EXP2)
                    float4 hitClip = UnityWorldToClipPos(hitPos);
                    UNITY_APPLY_FOG_COLOR(hitClip.zzzz, multCol, fixed4(1.0, 1.0, 1.0, 1.0));
                #endif
                return multCol;
            }
            ENDCG
        }

        // =====================================================================
        // PASS 1: Mirror-Glossy Thin Water-Film Fresnel Sky Reflection + Sun Glint
        // (Additive: One One — makes receding wet sand gleam like real wet beach!)
        // =====================================================================
        Pass
        {
            Name "COASTAL_WETSAND_GLOSS"
            Tags { "LightMode" = "ForwardBase" }

            Cull Front
            ZWrite Off
            ZTest Always
            Blend One One

            Stencil
            {
                Ref 0
                ReadMask 48
                Comp Equal
            }

            CGPROGRAM
            #pragma target 4.5
            #pragma vertex vertWetSand
            #pragma fragment fragWetSandGloss
            #pragma multi_compile_fwdbase
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            half4 fragWetSandGloss(v2fWetSand i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                float3 hitPos, hitN;
                float wetMask, edgeFade, signedDistM;
                float2 shoreN;
                EvaluateCoastalWetSandSample(i, hitPos, hitN, wetMask, edgeFade, signedDistM, shoreN);

                // Gloss evaporates slightly faster than dark subsurface moisture & applies strictly above waterline!
                float filmGloss = smoothstep(0.22, 0.88, wetMask) * edgeFade * max(_WetGlossStrength, 0.0);
                float bioActive = (_OceanBioluminescence > 1e-4) ? (smoothstep(0.08, 0.55, wetMask) * edgeFade) : 0.0;
                if (filmGloss <= 1e-4 && bioActive <= 1e-4)
                {
                    clip(-1.0);
                }

                // Shared view/normal/Fresnel for both sky gloss and Pingtan wet-sand bioluminescent mirror reflection!
                float3 ng = VRCWater_ValueNoise2DGrad(hitPos.xz * 7.5);
                float3 N = normalize(hitN + float3(-ng.y, 0.0, -ng.z) * 0.025);
                float3 V = normalize(_WorldSpaceCameraPos - hitPos);
                float NdotV = saturate(dot(N, V));
                float fresnel = 0.028 + 0.972 * pow(1.0 - NdotV, 5.0);

                float3 glossCol = float3(0.0, 0.0, 0.0);
                if (filmGloss > 1e-4)
                {
                    float3 L = VRCWater_SafeLightDir(_WorldSpaceLightPos0.xyz);
                    float NdotL = saturate(dot(N, L));

                    float smoothness = clamp(_WetSmoothness, 0.55, 0.98);
                    float pr = saturate(1.0 - smoothness);
                    float mip = pr * (1.7 - 0.7 * pr) * 6.0;
                    float3 reflDir = reflect(-V, N);
                    reflDir.y = max(reflDir.y, 0.03);
                    half4 envSample = UNITY_SAMPLE_TEXCUBE_LOD(unity_SpecCube0, reflDir, mip);
                    float3 envCol = DecodeHDR(envSample, unity_SpecCube0_HDR);

                    // Crisp sunlit specular sheen on receding wet sand (respects sun horizon & optional CloudSky ground cloud shadows)
                    float3 directSpec = float3(0.0, 0.0, 0.0);
                    float3 hSum = L + V;
                    float hLenSq = dot(hSum, hSum);
                    float wetSunAtten = VRCWater_SunHorizonGate(L) * VRCWater_EvaluateOptionalCloudGroundShadow(hitPos);
                    if (NdotL > 1e-4 && hLenSq > 1e-6 && wetSunAtten > 1e-4)
                    {
                        float3 H = hSum * rsqrt(hLenSq);
                        float NdotH = saturate(dot(N, H));
                        float a = max(pr * pr, 0.008);
                        float a2 = a * a;
                        float3 NxH = cross(N, H);
                        float denom = dot(NxH, NxH) + (NdotH * NdotH) * a2;
                        float D = a2 / max(UNITY_PI * denom * denom, 1e-12);
                        float3 rawS = (_LightColor0.rgb * wetSunAtten) * (D * fresnel * NdotL * 0.22);
                        directSpec = rawS / (1.0 + rawS * 0.35);
                    }
                    glossCol = (envCol * (fresnel * 0.72) + directSpec) * filmGloss;
                }

                // Authentic Pingtan "Sky Mirror" Wet-Sand Reflection of Glowing Surf + Stranded Twinkling Blue Plankton Stars!
                float3 wetBioCol = float3(0.0, 0.0, 0.0);
                UNITY_BRANCH
                if (bioActive > 1e-4)
                {
                    float camDist = length(hitPos - _WorldSpaceCameraPos);
                    float tBio = _Time.y;
                    float sandStars = VRCWater_EvaluatePlanktonSparkles(hitPos.xz, tBio * 0.85, camDist);
                    float patchMask = smoothstep(0.28, 0.82, VRCWater_ValueNoise2DGrad(hitPos.xz * 0.55).x);
                    float surfMirror = VRCWater_EvaluateWetSandBioMirror(hitPos.xz, signedDistM, shoreN, wetMask, fresnel, tBio);
                    // Micro film-ripple specular break across the wet sand mirror
                    float mirrorRipple = 0.72 + 0.28 * saturate(ng.x * 1.4);
                    float3 starTint   = _OceanBioColor.rgb * 0.86 + float3(0.32, 0.65, 0.94);
                    float3 mirrorTint = lerp(float3(0.004, 0.11, 0.94), _OceanBioColor.rgb, saturate(surfMirror * 0.65));
                    wetBioCol = (starTint * (sandStars * (0.38 + 0.62 * patchMask) * 0.74)
                               + mirrorTint * (surfMirror * mirrorRipple * 0.34))
                              * (bioActive * _OceanBioluminescence * 0.86);
                }

                // Distance fog attenuation evaluated at reconstructed beach hitPos (NOT 424m+ back-face box!)
                half4 addLight = half4(glossCol + wetBioCol, 0.0);
                #if defined(FOG_LINEAR) || defined(FOG_EXP) || defined(FOG_EXP2)
                    float4 hitClip = UnityWorldToClipPos(hitPos);
                    UNITY_APPLY_FOG_COLOR(hitClip.zzzz, addLight, fixed4(0.0, 0.0, 0.0, 0.0));
                #endif
                return addLight;
            }
            ENDCG
        }

        // =====================================================================
        // PASS 2: ForwardAdd Direct Sun / Cloud-Shadow Cookie Wet-Sand Glint
        // Zero overhead when sun has no cookie; automatically restores cloud-shadowed
        // wet-sand sun sheen when CloudSky / CloudSkyLite Directional Cookie is active!
        // =====================================================================
        Pass
        {
            Name "COASTAL_WETSAND_GLOSS_ADD"
            Tags { "LightMode" = "ForwardAdd" }

            Cull Front
            ZWrite Off
            ZTest Always
            Blend One One

            Stencil
            {
                Ref 0
                ReadMask 48
                Comp Equal
            }

            CGPROGRAM
            #pragma target 4.5
            #pragma vertex vertWetSand
            #pragma fragment fragWetSandGlossAdd
            #pragma multi_compile_fwdadd
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "AutoLight.cginc"

            half4 fragWetSandGlossAdd(v2fWetSand i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                float3 hitPos, hitN;
                float wetMask, edgeFade, signedDistM;
                float2 shoreN;
                EvaluateCoastalWetSandSample(i, hitPos, hitN, wetMask, edgeFade, signedDistM, shoreN);

                float filmGloss = smoothstep(0.22, 0.88, wetMask) * edgeFade * max(_WetGlossStrength, 0.0);
                if (filmGloss <= 1e-4)
                {
                    clip(-1.0);
                }

                float3 ng = VRCWater_ValueNoise2DGrad(hitPos.xz * 7.5);
                float3 N = normalize(hitN + float3(-ng.y, 0.0, -ng.z) * 0.025);
                float3 V = normalize(_WorldSpaceCameraPos - hitPos);
                float3 L = VRCWater_SafeLightDir(UnityWorldSpaceLightDir(hitPos));

                UNITY_LIGHT_ATTENUATION(atten, i, hitPos);
                #if defined(DIRECTIONAL) || defined(DIRECTIONAL_COOKIE)
                    atten *= VRCWater_SunHorizonGate(L);
                #endif

                float NdotV = saturate(dot(N, V));
                float NdotL = saturate(dot(N, L));
                float fresnel = 0.028 + 0.972 * pow(1.0 - NdotV, 5.0);
                float smoothness = clamp(_WetSmoothness, 0.55, 0.98);
                float pr = saturate(1.0 - smoothness);

                float3 directSpec = float3(0.0, 0.0, 0.0);
                float3 hSum = L + V;
                float hLenSq = dot(hSum, hSum);
                if (NdotL > 1e-4 && hLenSq > 1e-6 && atten > 1e-4)
                {
                    float3 H = hSum * rsqrt(hLenSq);
                    float NdotH = saturate(dot(N, H));
                    float a = max(pr * pr, 0.008);
                    float a2 = a * a;
                    float3 NxH = cross(N, H);
                    float denom = dot(NxH, NxH) + (NdotH * NdotH) * a2;
                    float D = a2 / max(UNITY_PI * denom * denom, 1e-12);
                    float3 rawS = (_LightColor0.rgb * atten) * (D * fresnel * NdotL * 0.22);
                    directSpec = rawS / (1.0 + rawS * 0.35);
                }

                half4 addLight = half4(directSpec * filmGloss, 0.0);
                #if defined(FOG_LINEAR) || defined(FOG_EXP) || defined(FOG_EXP2)
                    float4 hitClip = UnityWorldToClipPos(hitPos);
                    UNITY_APPLY_FOG_COLOR(hitClip.zzzz, addLight, fixed4(0.0, 0.0, 0.0, 0.0));
                #endif
                return addLight;
            }
            ENDCG
        }
    }
}
