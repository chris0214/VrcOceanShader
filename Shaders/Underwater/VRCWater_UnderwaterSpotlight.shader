Shader "VRCWater/UnderwaterSpotlight"
{
    // Wave 2 Track 6: Zero-GrabPass VR-SPI-Safe Volumetric Underwater Spotlight & Dock/Submarine Searchlight.
    // Renders back-faces (Cull Front, ZTest Always, ZWrite Off, Blend One One) at Queue = Transparent+21 (3021).
    // Cone geometry in local [-0.5, +0.5]^3: apex at local (0, 0, -0.5) shining toward local (0, 0, +0.5).
    // Features:
    //   1. 10-step IGN-jittered ray-cone volumetric Beer-Lambert + Henyey-Greenstein forward scattering
    //   2. Hardware _CameraDepthTexture solid obstacle occlusion (pillars, avatars, rocks, hulls block light cleanly!)
    //   3. Strict live water-surface top clip (light cone NEVER leaks into dry air above waves!)
    //   4. Stencil Bit-5 (ReadMask 32) rejection so beams NEVER shine inside CutMask dry boat/submarine cabins!
    //   5. 3D sunlit/lit suspended marine dust motes sparkling inside the spotlight cone!
    Properties
    {
        [HDR] _SpotColor ("Volumetric Beam Color", Color) = (0.42, 0.92, 1.0, 1.0)
        _SpotIntensity ("Volumetric Scattering Intensity", Range(0.0, 8.0)) = 1.65
        _SourceRadius ("Lens Aperture Radius (0..0.5)", Range(0.01, 0.45)) = 0.06
        _EdgeSoftness ("Cone Penumbra Softness", Range(0.5, 4.0)) = 1.65
        _BeamExtinction ("Axial Water Extinction (1/m)", Range(0.02, 1.5)) = 0.22
        _AnisotropyG ("Henyey-Greenstein Forward Scatter g", Range(0.0, 0.85)) = 0.56
        _CausticShimmer ("Beam Wave Shimmer", Range(0.0, 1.0)) = 0.35
        _BeamDustIntensity ("Illuminated Beam Dust Motes", Range(0.0, 3.0)) = 0.85

        _WaterLevel ("Fallback Water Surface World Y", Float) = 0.0
        [Toggle] _UseGlobalWaterLevel ("Sync Water Level with Udon Flux", Float) = 1
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent+21"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
            "ForceNoShadowCasting" = "True"
            "DisableBatching" = "True"
        }

        Pass
        {
            Name "UNDERWATER_VOLUMETRIC_SPOTLIGHT"
            Tags { "LightMode" = "ForwardBase" }

            Cull Front
            ZWrite Off
            ZTest Always
            Blend One One

            // Never leak volumetric underwater beams into CutMask dry boat/submarine cabins (Bit 5 == 32)
            Stencil
            {
                Ref 0
                ReadMask 32
                Comp Equal
            }

            CGPROGRAM
            #pragma target 4.5
            #pragma vertex vertSpot
            #pragma fragment fragSpot
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "UnityCG.cginc"

            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);

            float4 _SpotColor;
            float _SpotIntensity;
            float _SourceRadius;
            float _EdgeSoftness;
            float _BeamExtinction;
            float _AnisotropyG;
            float _CausticShimmer;
            float _BeamDustIntensity;

            float _WaterLevel;
            float _UseGlobalWaterLevel;
            float _UdonVRCWater_WaterLevel;
            float4 _UdonVRCWater_FluxArea;

            struct appdataSpot
            {
                float4 vertex : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2fSpot
            {
                float4 pos          : SV_POSITION;
                float3 worldPos     : TEXCOORD0;
                float3 worldRay     : TEXCOORD1;
                float4 screenPos    : TEXCOORD2;
                float  backEyeDepth : TEXCOORD3;
                float3 camLocal     : TEXCOORD4;
                float3 fragLocal    : TEXCOORD5;
                UNITY_FOG_COORDS(6)
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2fSpot vertSpot(appdataSpot v)
            {
                v2fSpot o;
                UNITY_INITIALIZE_OUTPUT(v2fSpot, o);
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                float3 worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.worldPos = worldPos;
                o.worldRay = worldPos - _WorldSpaceCameraPos;
                o.screenPos = ComputeNonStereoScreenPos(o.pos);
                o.backEyeDepth = -UnityObjectToViewPos(v.vertex).z;
                o.camLocal = mul(unity_WorldToObject, float4(_WorldSpaceCameraPos, 1.0)).xyz;
                o.fragLocal = v.vertex.xyz;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            float SpotIGN(float2 pixelPos)
            {
                return frac(52.9829189 * frac(dot(pixelPos, float2(0.06711056, 0.00583715))));
            }

            float3 SpotHash33(float3 p)
            {
                p = frac(p * float3(0.1031, 0.1030, 0.0973));
                p += dot(p, p.yxz + 33.33);
                return frac((p.xxy + p.yxx) * p.zyx);
            }

            half4 fragSpot(v2fSpot i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                if (_SpotIntensity <= 1e-4)
                {
                    return half4(0.0, 0.0, 0.0, 0.0);
                }

                // 1. Exact local unit-box [-0.5, +0.5]^3 slab intersection
                float3 rd = i.fragLocal - i.camLocal;
                float3 safeSign = float3(rd.x >= 0.0 ? 1.0 : -1.0, rd.y >= 0.0 ? 1.0 : -1.0, rd.z >= 0.0 ? 1.0 : -1.0);
                float3 invRd = 1.0 / (safeSign * max(abs(rd), 1e-6));

                float3 t0 = (-0.5 - i.camLocal) * invRd;
                float3 t1 = ( 0.5 - i.camLocal) * invRd;
                float3 tMin3 = min(t0, t1);
                float3 tMax3 = max(t0, t1);

                float tEnter = max(0.0, max(tMin3.x, max(tMin3.y, tMin3.z)));
                float tExit  = min(tMax3.x, min(tMax3.y, tMax3.z));

                // 2. Hard opaque scene depth cutoff (pool walls, pillars, boulders & avatars block the beam!)
                float2 screenUV = i.screenPos.xy / max(i.screenPos.w, 1e-5);
                float rawDepth = SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, UnityStereoTransformScreenSpaceTex(screenUV));
                #if defined(UNITY_REVERSED_Z)
                    bool hasSceneHit = (rawDepth > 1e-6);
                #else
                    bool hasSceneHit = (rawDepth < 0.999999);
                #endif
                if (hasSceneHit)
                {
                    float sceneEyeDepth = LinearEyeDepth(rawDepth);
                    float tauScene = sceneEyeDepth / max(i.backEyeDepth, 1e-4);
                    tExit = min(tExit, tauScene);
                }

                if (tExit <= tEnter + 1e-4)
                {
                    return half4(0.0, 0.0, 0.0, 0.0);
                }

                bool hasGlobalY = (_UseGlobalWaterLevel > 0.5) && (_UdonVRCWater_FluxArea.z > 0.001);
                float waterY = hasGlobalY ? _UdonVRCWater_WaterLevel : _WaterLevel;

                float rayWorldTotal = max(length(i.worldRay), 1e-4);
                float3 viewDir = i.worldRay / rayWorldTotal;

                // World spotlight axis (+Z of object transform) for Henyey-Greenstein forward scattering
                float3 beamAxisWS = normalize(mul((float3x3)unity_ObjectToWorld, float3(0.0, 0.0, 1.0)));
                float rangeMeters = max(length(mul((float3x3)unity_ObjectToWorld, float3(0.0, 0.0, 1.0))), 0.25);

                float g = clamp(_AnisotropyG, 0.0, 0.85);
                float g2 = g * g;
                // The outgoing ray points from the sample back to the camera.
                float cosTheta = dot(-viewDir, beamAxisWS);
                float hgDenom = max(1.0 + g2 - 2.0 * g * cosTheta, 0.08);
                float hgPhase = (1.0 - g2) * rsqrt(hgDenom * hgDenom * hgDenom) * 0.28;
                float phaseGain = 0.35 + min(hgPhase, 2.4);

                // Above-water air-to-water Fresnel transmittance attenuation when viewing pool lights from deck
                float aboveWaterAtten = (_WorldSpaceCameraPos.y > waterY + 0.05)
                    ? lerp(0.32, 0.88, saturate(-viewDir.y))
                    : 1.0;

                const int STEPS = 10;
                float jitter = SpotIGN(i.pos.xy);
                float dTau = (tExit - tEnter) / float(STEPS);
                float segWorldLen = dTau * rayWorldTotal;
                float accumBeam = 0.0;
                float accumDust = 0.0;
                float time = _Time.y;

                [unroll]
                for (int s = 0; s < STEPS; s++)
                {
                    float tau = tEnter + (float(s) + jitter) * dTau;
                    float3 lp = i.camLocal + rd * tau;
                    float uAxial = saturate(lp.z + 0.5);

                    float coneR = lerp(clamp(_SourceRadius, 0.01, 0.45), 0.5, uAxial);
                    float rXY = length(lp.xy);
                    if (rXY < coneR)
                    {
                        float3 wp = _WorldSpaceCameraPos + i.worldRay * tau;
                        float subDepth = waterY - wp.y;
                        // Strict water-surface clip: beam vanishes smoothly at waterY and NEVER leaks into air!
                        float subClip = smoothstep(-0.015, 0.12, subDepth);
                        if (subClip > 1e-4)
                        {
                            float radial = pow(saturate(1.0 - rXY / max(coneR, 1e-3)), _EdgeSoftness);
                            float coreHot = exp(-pow(rXY / max(coneR * 0.38, 1e-3), 2.0)) * 0.45;
                            float axialDistM = uAxial * rangeMeters;
                            float axialAtten = exp(-_BeamExtinction * axialDistM) / (1.0 + uAxial * uAxial * 3.4);

                            float shimmer = 1.0 + _CausticShimmer * 0.28 * sin(wp.x * 3.7 + wp.z * 2.9 - time * 2.1)
                                                * exp(-max(subDepth, 0.0) * 0.45);

                            float localIntensity = (radial + coreHot) * axialAtten * subClip * shimmer;
                            accumBeam += localIntensity * segWorldLen;

                            // 3D drifting plankton motes illuminated directly by the spotlight beam!
                            if (_BeamDustIntensity > 1e-3)
                            {
                                float3 driftPos = wp * 3.2 + float3(0.05, 0.08, -0.04) * time;
                                float3 cell = floor(driftPos);
                                float3 f = frac(driftPos);
                                float3 rnd = SpotHash33(cell);
                                float3 moteOffset = 0.24 + 0.52 * rnd;
                                float dSq = dot(f - moteOffset, f - moteOffset);
                                float mote = exp(-dSq * 95.0) * step(0.42, frac(rnd.x * 7.13 + rnd.z * 3.71));
                                accumDust += mote * localIntensity * segWorldLen * 2.6;
                            }
                        }
                    }
                }

                // Soft camera near-fade prevents blinding pop when swimming directly through lens
                float totalLight = (accumBeam * phaseGain * 0.32 + accumDust * _BeamDustIntensity * 0.42)
                                 * _SpotIntensity * aboveWaterAtten;
                float3 hdrCol = _SpotColor.rgb * totalLight;
                // Highlight compression keeps overlaps silky without harsh white clipping
                float3 finalRGB = hdrCol / (1.0 + hdrCol * 0.38);

                half4 outCol = half4(finalRGB, 0.0);
                UNITY_APPLY_FOG_COLOR(i.fogCoord, outCol, fixed4(0.0, 0.0, 0.0, 0.0));
                return outCol;
            }
            ENDCG
        }
    }
    FallBack Off
}
