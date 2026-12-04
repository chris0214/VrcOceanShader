Shader "VRCWater/EnvironmentWetSurface"
{
    Properties
    {
        _Color ("Albedo Color", Color) = (1, 1, 1, 1)
        _MainTex ("Albedo Texture", 2D) = "white" {}
        [Normal] _BumpMap ("Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Scale", Float) = 1.0
        _Glossiness ("Dry Smoothness", Range(0.0, 1.0)) = 0.42
        _Metallic ("Metallic", Range(0.0, 1.0)) = 0.0
        _DetailNormalScale ("Procedural Micro-Detail Scale (1/m)", Range(0.5, 24.0)) = 5.5
        _DetailNormalStrength ("Procedural Micro-Detail Normal", Range(0.0, 1.5)) = 0.28
        _DetailAlbedoStrength ("Procedural Micro-Detail Contrast", Range(0.0, 0.5)) = 0.14

        [Header(Dynamic Waterline Wetness)]
        _WaterLevel ("Fallback Water Level Y", Float) = 0.0
        _UseGlobalWaterLevel ("Use _UdonVRCWater_WaterLevel", Float) = 0.0
        _WetBandHeight ("Capillary & Splash Wet Band Height (m)", Range(0.02, 2.50)) = 0.16
        _WetDarkening ("Porosity Wet Albedo Multiplier (Wood~0.55, Tile~0.80)", Range(0.35, 1.0)) = 0.78
        _WetSmoothness ("Wet Gloss Smoothness", Range(0.5, 0.98)) = 0.91
        _WetWaveBoost ("Live Flux Wave Splash Height Multiplier", Range(0.0, 2.5)) = 1.35
        _OceanWetSwellAmplitude ("Ocean Synced Swell Amplitude (m, 0=Off)", Range(0.0, 2.5)) = 0.0
        _OceanWetSwellLength ("Ocean Synced Swell Wavelength (m)", Range(8.0, 120.0)) = 36.0
        _OceanWetSwellSpeed ("Ocean Swell Dispersion Speed", Range(0.0, 2.5)) = 1.0
        _OceanWetWindDirection ("Ocean Wind Direction (deg)", Range(0.0, 360.0)) = 222.0
        [NoScaleOffset] _OceanCoastSDFTex ("Coastal Swash Memory SDF (Optional)", 2D) = "white" {}
        _OceanCoastBounds ("Coastal Swash SDF Bounds (MinXZ, InvSpanXZ)", Vector) = (0, 0, 0, 0)
        _OceanSurfIntensity ("Coastal Swash Wave Intensity", Range(0.0, 2.0)) = 1.15
        _OceanSwashRunup ("Coastal Swash Run-Up Reach (m)", Range(0.5, 10.0)) = 4.6
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }

        CGINCLUDE
        #include "UnityCG.cginc"
        #include "Lighting.cginc"
        #include "AutoLight.cginc"
        #include "VRCWater_Common.cginc"
        #include "../Ocean/VRCWater_Ocean.cginc"

        UNITY_DECLARE_TEX2D(_MainTex);
        float4 _MainTex_ST;
        UNITY_DECLARE_TEX2D(_BumpMap);
        float _BumpScale;
        half4 _Color;
        float _Glossiness;
        float _Metallic;
        float _DetailNormalScale;
        float _DetailNormalStrength;
        float _DetailAlbedoStrength;

        float _WaterLevel;
        float _UseGlobalWaterLevel;
        float _UdonVRCWater_WaterLevel;
        float _WetBandHeight;
        float _WetDarkening;
        float _WetSmoothness;
        float _WetWaveBoost;
        float _OceanWetSwellAmplitude;
        float _OceanWetSwellLength;
        float _OceanWetSwellSpeed;
        float _OceanWetWindDirection;
        UNITY_DECLARE_TEX2D(_OceanCoastSDFTex);
        float4 _OceanCoastSDFTex_TexelSize;
        float4 _OceanCoastBounds;
        float _OceanSurfIntensity;
        float _OceanSwashRunup;

        UNITY_DECLARE_TEX2D(_UdonVRCWater_FluxTex);
        float4 _UdonVRCWater_FluxTex_TexelSize;
        float4 _UdonVRCWater_FluxArea;
        UNITY_DECLARE_TEX2D(_UdonVRCWater_OuterFluxTex);
        float4 _UdonVRCWater_OuterFluxTex_TexelSize;
        float4 _UdonVRCWater_OuterFluxArea;
        float4 _UdonVRCWater_FluxMode;

        struct appdataWet
        {
            float4 vertex  : POSITION;
            float3 normal  : NORMAL;
            float4 tangent : TANGENT;
            float2 uv      : TEXCOORD0;
            float2 uv1     : TEXCOORD1;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        void ComputeWetTangentFrame(float3 normalOS, float4 tangentOS, out float3 wN, out float3 wT, out float3 wB)
        {
            wN = UnityObjectToWorldNormal(normalOS);
            float tLenSq = dot(tangentOS.xyz, tangentOS.xyz);
            if (tLenSq > 1e-5)
            {
                wT = UnityObjectToWorldDir(tangentOS.xyz);
                float tSign = (abs(tangentOS.w) > 0.5 ? tangentOS.w : 1.0) * unity_WorldTransformParams.w;
                wB = normalize(cross(wN, wT)) * tSign;
            }
            else
            {
                float3 upAxis = (abs(wN.y) < 0.99) ? float3(0.0, 1.0, 0.0) : float3(1.0, 0.0, 0.0);
                wT = normalize(cross(upAxis, wN));
                wB = cross(wN, wT);
            }
        }

        float4 SampleWetFluxState(float2 worldXZ)
        {
            float invSize = _UdonVRCWater_FluxArea.w;
            bool hasInner = (invSize > 1e-6 && _UdonVRCWater_FluxTex_TexelSize.z > 32.0);
            float4 innerState = float4(0.0, 0.0, 0.0, 0.0);
            float innerW = 0.0;

            if (hasInner)
            {
                float2 iuv = (worldXZ - _UdonVRCWater_FluxArea.xy) * invSize + 0.5;
                if (iuv.x > 0.002 && iuv.x < 0.998 && iuv.y > 0.002 && iuv.y < 0.998)
                {
                    innerState = UNITY_SAMPLE_TEX2D_LOD(_UdonVRCWater_FluxTex, iuv, 0.0);
                    float2 edgeDist = min(iuv, 1.0 - iuv);
                    float minEdge = min(edgeDist.x, edgeDist.y);
                    float blendFrac = (_UdonVRCWater_FluxMode.z > 0.005) ? clamp(_UdonVRCWater_FluxMode.z, 0.02, 0.25) : 0.07;
                    innerW = smoothstep(0.0, blendFrac, minEdge);
                }
            }

            if (innerW >= 0.999)
            {
                return innerState;
            }

            float outerInv = _UdonVRCWater_OuterFluxArea.w;
            bool hasOuter = (_UdonVRCWater_OuterFluxArea.z > 0.001 && outerInv > 1e-6 && _UdonVRCWater_OuterFluxTex_TexelSize.z > 32.0);
            if (!hasOuter)
            {
                return innerState * innerW;
            }

            float4 outerState = float4(0.0, 0.0, 0.0, 0.0);
            float2 ouv = (worldXZ - _UdonVRCWater_OuterFluxArea.xy) * outerInv + 0.5;
            if (ouv.x > 0.002 && ouv.x < 0.998 && ouv.y > 0.002 && ouv.y < 0.998)
            {
                outerState = UNITY_SAMPLE_TEX2D_LOD(_UdonVRCWater_OuterFluxTex, ouv, 0.0);
                float2 oEdge = min(ouv, 1.0 - ouv);
                float outerW = smoothstep(0.0, 0.07, min(oEdge.x, oEdge.y));
                outerState *= outerW;
            }

            return lerp(outerState, innerState, innerW);
        }

        float EvaluateOceanWetHeight(float2 xz)
        {
            if (_OceanWetSwellAmplitude <= 1e-3) return 0.0;
            static const float lenMult[4] = { 1.00, 0.80, 0.66, 0.52 };
            static const float ampMult[4] = { 0.42, 0.28, 0.18, 0.12 };
            static const float dirOff[4]  = { 0.00, 0.28, -0.41, 0.68 };

            float baseLen = max(_OceanWetSwellLength, 4.0);
            float windRad = _OceanWetWindDirection * 0.01745329252;
            float t = _Time.y * _OceanWetSwellSpeed;
            float swellY = 0.0;
            [unroll]
            for (int w = 0; w < 4; w++)
            {
                float A = _OceanWetSwellAmplitude * ampMult[w];
                float k = 6.28318530718 / (baseLen * lenMult[w]);
                float omega = sqrt(9.81 * k);
                float ang = windRad + dirOff[w];
                float2 dir = float2(cos(ang), sin(ang));
                swellY += A * sin(dot(dir, xz) * k - omega * t);
            }
            // High-water wash retention: rises immediately with crests and keeps rocks/hulls damp as troughs recede!
            return max(swellY, _OceanWetSwellAmplitude * 0.38);
        }

        float EvaluateWetMask(float3 worldPos)
        {
            // Per-material _WaterLevel by default (_UseGlobalWaterLevel = 0) prevents multi-zone clobber!
            bool hasLiveGlobalY = (_UseGlobalWaterLevel > 0.5)
                && (_UdonVRCWater_FluxArea.w > 1e-6 || abs(_UdonVRCWater_WaterLevel) > 1e-5);
            float baseY = (hasLiveGlobalY ? _UdonVRCWater_WaterLevel : _WaterLevel) + EvaluateOceanWetHeight(worldPos.xz);

            float4 fState = SampleWetFluxState(worldPos.xz);
            float fWaveH = (_UdonVRCWater_FluxMode.x > 1.5) ? (0.5 * (fState.z + fState.x)) : fState.z;
            float liveWaveH = max(0.0, fWaveH) * _WetWaveBoost + fState.w * 0.05;

            float n = VRCWater_ValueNoise2DGrad(worldPos.xz * 3.8 + worldPos.yy * 2.1).x;
            float dynamicBand = _WetBandHeight + liveWaveH + (n - 0.5) * 0.032;

            float heightAbove = worldPos.y - baseY;
            float baseWet = 1.0 - smoothstep(0.0, max(dynamicBand, 0.02), heightAbove);

            // Plan A Coastal Receding Swash-Memory Sync for beach rocks, piers & sea-stack meshes!
            float coastSwashWet = 0.0;
            if (_OceanCoastBounds.z > 1e-6 && _OceanCoastBounds.w > 1e-6 && _OceanCoastSDFTex_TexelSize.z > 16.0 && heightAbove < 1.85)
            {
                float2 cuv = (worldPos.xz - _OceanCoastBounds.xy) * _OceanCoastBounds.zw;
                if (cuv.x > 0.005 && cuv.x < 0.995 && cuv.y > 0.005 && cuv.y < 0.995)
                {
                    float4 csdf = UNITY_SAMPLE_TEX2D_LOD(_OceanCoastSDFTex, cuv, 0.0);
                    float cDistM = csdf.r * 72.0 - 8.0;
                    float cSignedDepthM = VRCWater_DecodeSignedCoastDepth(csdf.g);
                    float2 cShoreN = csdf.ba * 2.0 - 1.0;
                    float cnLen = length(cShoreN);
                    cShoreN = (cnLen > 1e-3) ? (cShoreN / cnLen) : float2(-0.7071, -0.7071);
                    float3 swMem = VRCWater_EvaluateCoastalSwashMemory(
                        worldPos.xz, cDistM, cSignedDepthM, cShoreN, _OceanWetWindDirection, _OceanSwashRunup, _OceanSurfIntensity, _Time.y);
                    float elevGate = 1.0 - smoothstep(0.85, 1.75, heightAbove);
                    coastSwashWet = swMem.y * elevGate;
                }
            }

            return saturate(max(baseWet, coastSwashWet));
        }

        void EvaluateWetMicroDetail(float3 worldPos, float3 geomN, float detailFactor, out float outAlbedoMod, out float3 outPerturbW)
        {
            float3 wTri = abs(geomN);
            wTri = pow(max(wTri, 1e-4), 4.0);
            wTri /= max(wTri.x + wTri.y + wTri.z, 1e-4);

            float s1 = _DetailNormalScale;
            float s2 = _DetailNormalScale * 2.17;
            float3 gXZ = VRCWater_ValueNoise2DGrad(worldPos.xz * s1) * 0.65 + VRCWater_ValueNoise2DGrad(worldPos.xz * s2 + 13.7) * 0.35;
            float3 gXY = VRCWater_ValueNoise2DGrad(worldPos.xy * s1 + 5.1) * 0.65 + VRCWater_ValueNoise2DGrad(worldPos.xy * s2 + 21.3) * 0.35;
            float3 gYZ = VRCWater_ValueNoise2DGrad(worldPos.yz * s1 + 9.4) * 0.65 + VRCWater_ValueNoise2DGrad(worldPos.yz * s2 + 31.9) * 0.35;

            float detailVal = gXZ.x * wTri.y + gXY.x * wTri.z + gYZ.x * wTri.x;
            outAlbedoMod = 1.0 + (detailVal - 0.5) * 2.0 * _DetailAlbedoStrength;

            float3 pertXZ = float3(-gXZ.y, 0.0, -gXZ.z);
            float3 pertXY = float3(-gXY.y, -gXY.z, 0.0);
            float3 pertYZ = float3(0.0, -gYZ.y, -gYZ.z);
            float3 pertW = pertXZ * wTri.y + pertXY * wTri.z + pertYZ * wTri.x;
            outPerturbW = pertW * (_DetailNormalStrength * detailFactor);
        }

        float3 EvaluateWetGGXSpecular(float3 N, float3 V, float3 L, float3 F0, float roughness, float3 lightColAtten)
        {
            float NdotL = saturate(dot(N, L));
            float NdotV = max(dot(N, V), 1e-4);
            float3 hSum = L + V;
            float hLenSq = dot(hSum, hSum);
            if (NdotL <= 1e-4 || hLenSq <= 1e-6)
            {
                return float3(0.0, 0.0, 0.0);
            }

            float3 H = hSum * rsqrt(hLenSq);
            float NdotH = saturate(dot(N, H));
            float LdotH = saturate(dot(L, H));

            float a2 = max(roughness * roughness, 1e-4);
            float3 NxH = cross(N, H);
            float denom = dot(NxH, NxH) + (NdotH * NdotH) * a2;
            float D = a2 / max(UNITY_PI * denom * denom, 1e-12);
            float visV = NdotL * sqrt(NdotV * NdotV * (1.0 - a2) + a2);
            float visL = NdotV * sqrt(NdotL * NdotL * (1.0 - a2) + a2);
            float Vis = 0.5 / max(visV + visL, 1e-5);
            float3 F = F0 + (1.0 - F0) * pow(1.0 - LdotH, 5.0);

            float3 rawSpec = (D * Vis * F) * lightColAtten * (NdotL * UNITY_PI);
            return rawSpec / (1.0 + rawSpec * 0.22);
        }

        float3 BoxProjectSpec(float3 reflDir, float3 worldPos)
        {
            #if UNITY_SPECCUBE_BOX_PROJECTION
                if (unity_SpecCube0_ProbePosition.w > 0.0)
                {
                    float3 nrdir = normalize(reflDir);
                    float3 safeDir = float3(
                        abs(nrdir.x) < 1e-5 ? 1e-5 : nrdir.x,
                        abs(nrdir.y) < 1e-5 ? 1e-5 : nrdir.y,
                        abs(nrdir.z) < 1e-5 ? 1e-5 : nrdir.z);
                    float3 rbmax = (unity_SpecCube0_BoxMax.xyz - worldPos) / safeDir;
                    float3 rbmin = (unity_SpecCube0_BoxMin.xyz - worldPos) / safeDir;
                    float3 rbminmax = (safeDir > 0.0) ? rbmax : rbmin;
                    float fa = min(min(rbminmax.x, rbminmax.y), rbminmax.z);
                    return (worldPos + nrdir * fa) - unity_SpecCube0_ProbePosition.xyz;
                }
            #endif
            return reflDir;
        }
        ENDCG

        Pass
        {
            Name "FORWARD"
            Tags { "LightMode" = "ForwardBase" }

            CGPROGRAM
            #pragma target 4.5
            #pragma vertex vertWet
            #pragma fragment fragWet
            #pragma multi_compile_fwdbase
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            struct v2fWet
            {
                float4 pos            : SV_POSITION;
                float2 uv             : TEXCOORD0;
                float3 worldPos       : TEXCOORD1;
                float3 worldNormal    : TEXCOORD2;
                float3 worldTangent   : TEXCOORD3;
                float3 worldBitangent : TEXCOORD4;
                UNITY_SHADOW_COORDS(5)
                UNITY_FOG_COORDS(6)
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2fWet vertWet(appdataWet v)
            {
                v2fWet o;
                UNITY_INITIALIZE_OUTPUT(v2fWet, o);
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                ComputeWetTangentFrame(v.normal, v.tangent, o.worldNormal, o.worldTangent, o.worldBitangent);

                UNITY_TRANSFER_SHADOW(o, v.uv1);
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            half4 fragWet(v2fWet i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                float3 albedo = UNITY_SAMPLE_TEX2D(_MainTex, i.uv).rgb * _Color.rgb;
                float wetMask = EvaluateWetMask(i.worldPos);

                float3 geomN = normalize(i.worldNormal);
                float3 tW = normalize(i.worldTangent);
                float3 bW = normalize(i.worldBitangent);
                float3 tn = UnpackNormalWithScale(UNITY_SAMPLE_TEX2D(_BumpMap, i.uv), _BumpScale);
                float3 baseN = normalize(tW * tn.x + bW * tn.y + geomN * tn.z);

                float detailAlbedoMod;
                float3 detailPerturbW;
                EvaluateWetMicroDetail(i.worldPos, geomN, lerp(1.0, 0.55, wetMask), detailAlbedoMod, detailPerturbW);
                albedo *= detailAlbedoMod * lerp(1.0, _WetDarkening, wetMask);

                float smoothness = lerp(_Glossiness, _WetSmoothness, wetMask);
                float perceptualRoughness = clamp(1.0 - smoothness, 0.04, 1.0);
                float roughness = perceptualRoughness * perceptualRoughness;

                float3 N = normalize(baseN + detailPerturbW);
                float3 V = normalize(_WorldSpaceCameraPos - i.worldPos);
                float3 L = VRCWater_SafeLightDir(_WorldSpaceLightPos0.xyz);
                float NdotL = saturate(dot(N, L));
                float NdotV = max(dot(N, V), 1e-4);

                UNITY_LIGHT_ATTENUATION(atten, i, i.worldPos);

                float3 F0 = lerp(float3(0.04, 0.04, 0.04), albedo, _Metallic);
                float3 diffColor = albedo * (1.0 - _Metallic);

                float3 lightAtten = _LightColor0.rgb * atten;
                float3 directSpec = EvaluateWetGGXSpecular(N, V, L, F0, roughness, lightAtten);
                float3 directDiff = diffColor * lightAtten * NdotL;

                float3 ambient = max(float3(0.0, 0.0, 0.0), ShadeSH9(half4(N, 1.0))) * diffColor;
                float3 reflDir = BoxProjectSpec(reflect(-V, N), i.worldPos);
                float mip = perceptualRoughness * (1.7 - 0.7 * perceptualRoughness) * 6.0;
                half4 envSample = UNITY_SAMPLE_TEXCUBE_LOD(unity_SpecCube0, reflDir, mip);
                float3 envCol = DecodeHDR(envSample, unity_SpecCube0_HDR);

                float grazing = saturate(smoothness + (1.0 - _Metallic) * 0.04);
                float3 envF = F0 + (max(grazing.xxx, F0) - F0) * pow(saturate(1.0 - NdotV), 4.5);
                float3 indirectSpec = envCol * envF * (1.0 / (roughness * roughness + 1.0));

                float3 finalCol = directDiff + directSpec + ambient + indirectSpec;
                UNITY_APPLY_FOG(i.fogCoord, finalCol);
                return half4(finalCol, 1.0);
            }
            ENDCG
        }

        Pass
        {
            Name "FORWARD_ADD"
            Tags { "LightMode" = "ForwardAdd" }
            Blend One One
            ZWrite Off

            CGPROGRAM
            #pragma target 4.5
            #pragma vertex vertWetAdd
            #pragma fragment fragWetAdd
            #pragma multi_compile_fwdadd_fullshadows
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            struct v2fWetAdd
            {
                float4 pos            : SV_POSITION;
                float2 uv             : TEXCOORD0;
                float3 worldPos       : TEXCOORD1;
                float3 worldNormal    : TEXCOORD2;
                float3 worldTangent   : TEXCOORD3;
                float3 worldBitangent : TEXCOORD4;
                UNITY_LIGHTING_COORDS(5, 6)
                UNITY_FOG_COORDS(7)
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2fWetAdd vertWetAdd(appdataWet v)
            {
                v2fWetAdd o;
                UNITY_INITIALIZE_OUTPUT(v2fWetAdd, o);
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                ComputeWetTangentFrame(v.normal, v.tangent, o.worldNormal, o.worldTangent, o.worldBitangent);

                UNITY_TRANSFER_LIGHTING(o, v.uv1);
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            half4 fragWetAdd(v2fWetAdd i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                float wetMask = EvaluateWetMask(i.worldPos);
                float3 geomN = normalize(i.worldNormal);
                float3 tW = normalize(i.worldTangent);
                float3 bW = normalize(i.worldBitangent);
                float3 tn = UnpackNormalWithScale(UNITY_SAMPLE_TEX2D(_BumpMap, i.uv), _BumpScale);
                float3 baseN = normalize(tW * tn.x + bW * tn.y + geomN * tn.z);

                float detailAlbedoMod;
                float3 detailPerturbW;
                EvaluateWetMicroDetail(i.worldPos, geomN, lerp(1.0, 0.55, wetMask), detailAlbedoMod, detailPerturbW);

                float3 albedo = UNITY_SAMPLE_TEX2D(_MainTex, i.uv).rgb * _Color.rgb * detailAlbedoMod * lerp(1.0, _WetDarkening, wetMask);
                float smoothness = lerp(_Glossiness, _WetSmoothness, wetMask);
                float perceptualRoughness = clamp(1.0 - smoothness, 0.04, 1.0);
                float roughness = perceptualRoughness * perceptualRoughness;

                float3 N = normalize(baseN + detailPerturbW);
                float3 V = normalize(_WorldSpaceCameraPos - i.worldPos);
                float3 L = VRCWater_SafeLightDir(UnityWorldSpaceLightDir(i.worldPos));
                float NdotL = saturate(dot(N, L));

                UNITY_LIGHT_ATTENUATION(atten, i, i.worldPos);

                float3 F0 = lerp(float3(0.04, 0.04, 0.04), albedo, _Metallic);
                float3 diffColor = albedo * (1.0 - _Metallic);
                float3 lightAtten = _LightColor0.rgb * atten;
                float3 directDiff = diffColor * lightAtten * NdotL;
                float3 directSpec = EvaluateWetGGXSpecular(N, V, L, F0, roughness, lightAtten);

                float3 col = directDiff + directSpec;
                UNITY_APPLY_FOG_COLOR(i.fogCoord, col, half4(0, 0, 0, 0));
                return half4(col, 1.0);
            }
            ENDCG
        }

        UsePass "Standard/SHADOWCASTER"
    }
    Fallback "Standard"
}
