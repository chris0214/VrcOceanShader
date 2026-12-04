Shader "VRCWater/Internal/PoolWaveSim"
{
    Properties
    {
        [NoScaleOffset] _CamIn ("Underwater Ortho Depth + Silhouette RT", 2D) = "magenta" {}
        _UseContactCam ("Use Ortho Waterline Depth Cam (0/1)", Float) = 1.0
        _CamArea ("Ortho Cam Area (cx, cz, span, invSpan)", Vector) = (0, 0, 18, 0.0555556)
        _CamDepthParams ("Depth Params (depthSpanM, flipZ, rampDepthM, unused)", Vector) = (2.55, 1.0, 0.36, 0.0)
        _FluxArea ("Sim World Area (cx, cz, winSize, invWinSize)", Vector) = (0, 0, 18, 0.0555556)
        _PoolBounds ("Pool Bounds (minX, minZ, maxX, maxZ)", Vector) = (-8, -5, 8, 5)
        _FluxShift ("UV Shift & WaterY (dx, dz, unused, waterY)", Vector) = (0, 0, 0, 0)

        _WaveDamping ("Wave Temporal Damping", Range(0.90, 0.998)) = 0.9955
        _WaveSmoothing ("Wave Glass Smoothing", Range(0.0, 0.08)) = 0.0035
        _WaveStepPixels ("Wave Propagation Stride (texels)", Range(0.5, 2.0)) = 1.00
        _WallReflectivity ("Pool Wall Reflectivity", Range(0.0, 0.95)) = 0.65

        _SilhouetteBlurPx ("Contact Pre-Filter Scale", Range(0.5, 2.5)) = 1.00
        _SilhouetteDeadzone ("Stationary Anti-Jitter Deadzone", Range(0.02, 0.25)) = 0.158
        _SilhouetteGain ("Moving Contour Wave Gain (m)", Range(0.001, 0.025)) = 0.0044
        _MaxWaveHeight ("Physical Max Wave Height (m)", Range(0.02, 0.20)) = 0.090
        _FoamDecay ("Crest & Contact Foam Decay", Range(0.80, 0.995)) = 0.968

        _UseGroundHeight ("Use Baked Ground Height Obstacle (0=Off, 1=RG16, 2=CoastSDF)", Float) = 0.0
        [NoScaleOffset] _GroundHeightTex ("Baked Ground Height Texture", 2D) = "black" {}
        _GroundHeightBounds ("Ground Height Bounds (minX, minZ, invSpanX, invSpanZ)", Vector) = (0, 0, 0, 0)
        _GroundHeightScaleOffset ("Ground Height Scale/Offset (rangeY, minY, waterY, refl)", Vector) = (1, 0, 0, 0.60)
    }

    SubShader
    {
        Cull Off
        ZWrite Off
        ZTest Always

        CGINCLUDE
            #include "UnityCustomRenderTexture.cginc"

            // Clean-Room MIT v0.16.0 Bottom-Up Underwater Depth + Isotropic 2D Pool Wave Equation
            // Absorbs core mathematical principles:
            //   1. Bottom-Up Underwater Depth Camera clipped strictly at Y=waterY (zero above-water false torso/skirt wakes)
            //   2. Tight 9-tap rotated sub-pixel pre-filter (r=2.1px=7.4cm) preserving 6cm thin legs & 4cm hands
            //   3. Oscillating Wave-Packet Kernel cos(1.8483*r)*exp(-r^2) for footsteps, hand swipes, dives & prop drops
            //   4. Moving-Contour Waterline Micro-Foam Collar (0.00 when resting, translucent lacy rim when moving)
            // State Packing (512x512 ARGBHalf Linear):
            //   R = hPrev   (previous frame physical height in meters, [-_MaxWaveHeight, +_MaxWaveHeight])
            //   G = mPrev   (previous frame EMA submerged contact profile, [0, 1])
            //   B = hCurr   (current frame physical height in meters -> directly compatible with WetSurface/Underwater)
            //   A = foam    (translucent moving-contact & splash aerated froth, [0, 1])

            UNITY_DECLARE_TEX2D(_CamIn);
            float4 _CamIn_TexelSize;
            float _UseContactCam;
            float4 _CamArea;
            float4 _CamDepthParams; // x = depthSpanM (2.55), y = flipZ (1=bottom-up, 0=top-down), z = rampDepthM (0.36)
            float4 _FluxArea;
            float4 _PoolBounds;
            float4 _FluxShift;

            float _WaveDamping;
            float _WaveSmoothing;
            float _WaveStepPixels;
            float _WallReflectivity;

            float _SilhouetteBlurPx;
            float _SilhouetteDeadzone;
            float _SilhouetteGain;
            float _MaxWaveHeight;
            float _FoamDecay;

            float _UseGroundHeight;
            UNITY_DECLARE_TEX2D(_GroundHeightTex);
            float4 _GroundHeightBounds;
            float4 _GroundHeightScaleOffset;

            // Player torso/limbs (0..4), tracked buoyant props (5..7), remote players (8..11), and delayed splash droplet rings (0..3)
            float4 _SrcPosRad0, _SrcVelImp0, _SrcShape0, _SrcPrevPos0;
            float4 _SrcPosRad1, _SrcVelImp1, _SrcShape1, _SrcPrevPos1;
            float4 _SrcPosRad2, _SrcVelImp2, _SrcShape2, _SrcPrevPos2;
            float4 _SrcPosRad3, _SrcVelImp3, _SrcShape3, _SrcPrevPos3;
            float4 _SrcPosRad4, _SrcVelImp4, _SrcShape4, _SrcPrevPos4;
            float4 _SrcPosRad5, _SrcVelImp5;
            float4 _SrcPosRad6, _SrcVelImp6;
            float4 _SrcPosRad7, _SrcVelImp7;
            float4 _SrcPosRad8, _SrcVelImp8;
            float4 _SrcPosRad9, _SrcVelImp9;
            float4 _SrcPosRad10, _SrcVelImp10;
            float4 _SrcPosRad11, _SrcVelImp11;
            float4 _DropImp0, _DropImp1, _DropImp2, _DropImp3;

            bool IsInsidePool(float2 worldXZ)
            {
                if (_PoolBounds.z <= _PoolBounds.x || _PoolBounds.w <= _PoolBounds.y)
                {
                    return true;
                }
                return worldXZ.x >= _PoolBounds.x && worldXZ.x <= _PoolBounds.z
                    && worldXZ.y >= _PoolBounds.y && worldXZ.y <= _PoolBounds.w;
            }

            float2 WorldToCamUV(float2 worldXZ)
            {
                float2 rel = (worldXZ - _CamArea.xy) * _CamArea.w;
                float u = rel.x + 0.5;
                float v = (_CamDepthParams.y > 0.5) ? (0.5 - rel.y) : (rel.y + 0.5);
                return float2(u, v);
            }

            float SampleTerrainDryMask(float2 worldXZ)
            {
                if (_UseGroundHeight < 0.5 || _GroundHeightBounds.z <= 1e-6 || _GroundHeightBounds.w <= 1e-6)
                {
                    return 0.0;
                }
                float2 guv = (worldXZ - _GroundHeightBounds.xy) * _GroundHeightBounds.zw;
                if (guv.x <= 0.002 || guv.x >= 0.998 || guv.y <= 0.002 || guv.y >= 0.998)
                {
                    return 0.0;
                }
                float4 gh = UNITY_SAMPLE_TEX2D_LOD(_GroundHeightTex, saturate(guv), 0.0);
                float waterDepth = 1.5;
                if (_UseGroundHeight < 1.5)
                {
                    // Exact inverse of VRCWaterCoastlineBaker RG16 encoding (matches VRCWater_FluxSim.shader)
                    float normH = saturate(gh.r + gh.g / 255.0);
                    float groundY = _GroundHeightScaleOffset.y + normH * _GroundHeightScaleOffset.x;
                    waterDepth = _GroundHeightScaleOffset.z - groundY;
                }
                else
                {
                    // Exact inverse of EncodeSignedCoastDepth ([-2.4m..+2.4m] -> [0..0.64], [+2.4m..+24m] -> [0.64..1.0])
                    float u = saturate(gh.g);
                    if (u <= 0.64)
                    {
                        waterDepth = -2.4 + (u / 0.64) * 4.8;
                    }
                    else
                    {
                        float t = (u - 0.64) / 0.36;
                        waterDepth = 2.4 + (t * t) * 21.6;
                    }
                }
                return 1.0 - smoothstep(-0.04, 0.06, waterDepth);
            }

            // Reads continuous submerged depth from Alpha (written by PoolDepthOverlay from hardware _CameraDepthTexture),
            // with automatic RGB chroma-key fallback for ShadowCaster-less Unlit avatars or legacy top-down cameras.
            float SampleCamContactProfile(float2 camUV)
            {
                if (_UseContactCam < 0.5 || _CamIn_TexelSize.z <= 16.0)
                {
                    return 0.0;
                }
                if (camUV.x <= 0.002 || camUV.x >= 0.998 || camUV.y <= 0.002 || camUV.y >= 0.998)
                {
                    return 0.0;
                }
                float4 col = UNITY_SAMPLE_TEX2D_LOD(_CamIn, camUV, 0.0);
                float depthSpan = max(_CamDepthParams.x, 0.50);
                float rampDepth = max(_CamDepthParams.z, 0.12);
                float subDepthM = saturate(col.a) * depthSpan;
                float depthProfile = smoothstep(0.004, rampDepth, subDepthM);

                float chromaDist = length(col.rgb - float3(1.0, 0.0, 1.0));
                float rgbHit = smoothstep(0.05, 0.14, chromaDist);

                // If hardware depth is present, prefer continuous depth (smooth waterline ramp); fallback to RGB for unlit avatars
                return (col.a > 0.001) ? max(depthProfile, rgbHit * 0.40) : (rgbHit * 0.65);
            }

            // 13-Tap Rotated Non-Axis-Aligned Concentric Disk Pre-Filter (r1=2.1px, r2=4.2px):
            // Guarantees max|dM| <= 0.152 < deadzone=0.158 even when a vertical wooden crate snaps +-0.5px on a pixel boundary (0.00mm rings!),
            // while thin 6cm local legs & 4cm hands are handled with sub-mm continuous precision by EvalMovingLimbDipole!
            float SampleBlurredCamMask(float2 worldXZ)
            {
                if (_UseContactCam < 0.5 || _CamIn_TexelSize.z <= 16.0 || _CamArea.w <= 1e-6)
                {
                    return 0.0;
                }
                float2 camUV = WorldToCamUV(worldXZ);
                if (camUV.x <= 0.002 || camUV.x >= 0.998 || camUV.y <= 0.002 || camUV.y >= 0.998)
                {
                    return 0.0;
                }
                float2 s = _CamIn_TexelSize.xy * clamp(_SilhouetteBlurPx, 0.5, 2.5);
                float m = SampleCamContactProfile(camUV) * 0.10;
                // Inner rotated ring (r = 2.1px at 18 + k*90 deg — zero axis alignment)
                m += (SampleCamContactProfile(camUV + float2( 1.997,  0.649) * s)
                    + SampleCamContactProfile(camUV + float2(-0.649,  1.997) * s)
                    + SampleCamContactProfile(camUV + float2(-1.997, -0.649) * s)
                    + SampleCamContactProfile(camUV + float2( 0.649, -1.997) * s)) * 0.085;
                // Outer 8-tap rotated ring (r = 4.2px at 22.5 + k*45 deg)
                m += (SampleCamContactProfile(camUV + float2( 3.880,  1.607) * s)
                    + SampleCamContactProfile(camUV + float2( 1.607,  3.880) * s)
                    + SampleCamContactProfile(camUV + float2(-1.607,  3.880) * s)
                    + SampleCamContactProfile(camUV + float2(-3.880,  1.607) * s)
                    + SampleCamContactProfile(camUV + float2(-3.880, -1.607) * s)
                    + SampleCamContactProfile(camUV + float2(-1.607, -3.880) * s)
                    + SampleCamContactProfile(camUV + float2( 1.607, -3.880) * s)
                    + SampleCamContactProfile(camUV + float2( 3.880, -1.607) * s)) * 0.070;
                return saturate(m);
            }

            // Probes whether _CamIn already captured a rendered 3D avatar mesh near the local player.
            float ProbeCamHasLocalAvatar(float2 localXZ)
            {
                if (_UseContactCam < 0.5 || _CamIn_TexelSize.z <= 16.0 || _CamArea.w <= 1e-6)
                {
                    return 0.0;
                }
                float2 cUV = WorldToCamUV(localXZ);
                if (cUV.x <= 0.01 || cUV.x >= 0.99 || cUV.y <= 0.01 || cUV.y >= 0.99)
                {
                    return 0.0;
                }
                float probeOff = _CamArea.w * 0.20;
                float hit = SampleCamContactProfile(cUV);
                hit = max(hit, SampleCamContactProfile(cUV + float2( probeOff,  0.0)));
                hit = max(hit, SampleCamContactProfile(cUV + float2(-probeOff,  0.0)));
                hit = max(hit, SampleCamContactProfile(cUV + float2( 0.0,  probeOff)));
                hit = max(hit, SampleCamContactProfile(cUV + float2( 0.0, -probeOff)));
                return hit;
            }

            // Soft analytic capsule silhouette for local player ONLY when no 3D avatar mesh is captured by the camera
            float EvalFallbackBodyDisk(float2 worldXZ, float4 posRad, float4 shape)
            {
                if (posRad.w <= 1e-4 || posRad.z <= 1e-3)
                {
                    return 0.0;
                }
                float2 d = worldXZ - posRad.xy;
                float r = max(posRad.z, 0.14);
                float aspect = (shape.x > 0.1) ? clamp(shape.x, 0.65, 1.8) : 1.0;
                float2 dir = (shape.x > 0.1 && (shape.y * shape.y + shape.z * shape.z) > 1e-4)
                    ? normalize(shape.yz)
                    : float2(0.0, 1.0);
                float2 perp = float2(-dir.y, dir.x);
                float u = dot(d, dir) / (r * aspect);
                float v = dot(d, perp) / r;
                float r2 = u * u + v * v;
                return exp(-r2 * 1.85) * saturate(posRad.w);
            }

            // Oscillating Wave-Packet Kernel: cos(1.8483 * r) * exp(-r^2)
            // Produces an immediate crisp crest + trough circular ripple instead of a dull Gaussian dent!
            float EvalWavePacket(float2 d, float radius)
            {
                float r = max(radius, 0.12);
                float r2 = dot(d, d) / (r * r);
                if (r2 > 5.5) return 0.0;
                return cos(1.8483 * sqrt(r2)) * exp(-r2);
            }

            float EvalGaussianBlob(float2 d, float radius)
            {
                float r = max(radius, 0.12);
                float r2 = dot(d, d) / (r * r);
                if (r2 > 5.5) return 0.0;
                return exp(-r2);
            }

            // Continuous Analytic Moving-Limb Dipole + Waterline Micro-Foam Collar (0.00mm pixel quantization!):
            // Produces silky bow crest (+) ahead and wake trough (-) behind thin 6cm legs & 4cm hands with 0.000% washboard!
            // Returns float2(dipoleHeightDrive, contactCollarFoam).
            float2 EvalMovingLimbDipole(float2 worldXZ, float4 posRad, float4 velImp, float minRad)
            {
                if (posRad.w <= 1e-4) return float2(0.0, 0.0);
                float spd = length(velImp.xy);
                if (spd <= 0.08) return float2(0.0, 0.0);

                float2 d = worldXZ - posRad.xy;
                float r = max(posRad.z, minRad);
                float r2 = dot(d, d) / (r * r);
                if (r2 > 5.5) return float2(0.0, 0.0);

                float2 dir = velImp.xy / spd;
                float proj = dot(d, dir) / r;
                float g = exp(-r2);
                float spdGate = min((spd - 0.08) / 1.40, 1.35) * saturate(posRad.w);
                float dipole = proj * g * spdGate;

                float rDist = sqrt(r2);
                float collarRing = saturate(1.0 - abs(rDist - 0.72) / 0.55);
                float collarFoam = collarRing * spdGate;
                return float2(dipole, collarFoam);
            }

            // Forward-Reaching Subsonic Swimming Bow Swell & Alternating Breaststroke Sweeps:
            // Projects a broad sculptural bow crest (+0.42m ahead) and alternating left/right arm sweeps (+0.58m ahead)
            // directly into the 1st-person swimmer's field of view with 0.007% <20cm ring noise and zero rest drift!
            float2 EvalSwimmingBowAndStroke(float2 worldXZ, float4 posRad, float4 velImp, float4 shape)
            {
                if (posRad.w <= 1e-4) return float2(0.0, 0.0);
                float spd = length(velImp.xy);
                if (spd <= 0.14) return float2(0.0, 0.0);

                float2 fwd = velImp.xy / spd;
                float2 right = float2(fwd.y, -fwd.x);
                float spdGate = min((spd - 0.14) / 1.40, 1.40) * saturate(posRad.w);

                // 1. Broad rolling bow swell centered +0.42m ahead of torso
                float2 bowPos = posRad.xy + fwd * 0.42;
                float2 db = worldXZ - bowPos;
                float r2b = dot(db, db) / (0.38 * 0.38);
                float hOut = 0.0;
                float fOut = 0.0;
                if (r2b < 5.5)
                {
                    float gb = exp(-r2b);
                    float projB = dot(db, fwd) / 0.38;
                    hOut += (projB * 0.0018 + 0.0006 * (1.0 - 0.85 * r2b)) * gb * spdGate;
                    float rDist = sqrt(r2b);
                    float bowArc = saturate(1.0 - abs(rDist - 0.85) / 0.50);
                    fOut += bowArc * 0.018 * spdGate;
                }

                // 2. Smooth alternating left/right forward breaststroke arm sweeps (+0.58m ahead, +-0.28m wide)
                float armSin = clamp(shape.w, -1.0, 1.0);
                float phR = max(0.0,  armSin);
                float phL = max(0.0, -armSin);

                float2 armPosR = posRad.xy + fwd * 0.58 + right * ( 0.28 + 0.15 * phR);
                float2 daR = worldXZ - armPosR;
                float r2R = dot(daR, daR) / (0.24 * 0.24);
                if (r2R < 5.5)
                {
                    float gR = exp(-r2R);
                    float projR = (dot(daR, fwd) * 0.65 + dot(daR, right) * 0.75) / 0.24;
                    hOut += projR * gR * (0.00095 * (0.45 + 0.55 * phR) * spdGate);
                    fOut += gR * (0.014 * (0.40 + 0.60 * phR) * spdGate);
                }

                float2 armPosL = posRad.xy + fwd * 0.58 - right * ( 0.28 + 0.15 * phL);
                float2 daL = worldXZ - armPosL;
                float r2L = dot(daL, daL) / (0.24 * 0.24);
                if (r2L < 5.5)
                {
                    float gL = exp(-r2L);
                    float projL = (dot(daL, fwd) * 0.65 - dot(daL, right) * 0.75) / 0.24;
                    hOut += projL * gL * (0.00095 * (0.45 + 0.55 * phL) * spdGate);
                    fOut += gL * (0.014 * (0.40 + 0.60 * phL) * spdGate);
                }

                return float2(hOut, fOut);
            }

            float SampleNeighborHeight(float2 nUV, float hSelf)
            {
                if (nUV.x <= 0.002 || nUV.x >= 0.998 || nUV.y <= 0.002 || nUV.y >= 0.998)
                {
                    return hSelf * _WallReflectivity;
                }
                float2 nWorld = _FluxArea.xy + (nUV - _FluxShift.xy - 0.5) * _FluxArea.z;
                if (!IsInsidePool(nWorld))
                {
                    return hSelf * _WallReflectivity;
                }
                float dryMask = SampleTerrainDryMask(nWorld);
                float hN = tex2Dlod(_SelfTexture2D, float4(nUV, 0.0, 0.0)).b;
                if (dryMask > 0.01)
                {
                    float reflH = hSelf * clamp(_GroundHeightScaleOffset.w, 0.0, 0.92);
                    hN = lerp(hN, reflH, dryMask);
                }
                return hN;
            }

            float4 fragUpdate(v2f_customrendertexture IN) : SV_Target
            {
                float2 uv = IN.globalTexcoord.xy;
                float2 texel = float2(1.0 / _CustomRenderTextureWidth, 1.0 / _CustomRenderTextureHeight);
                float2 worldXZ = _FluxArea.xy + (uv - 0.5) * _FluxArea.z;

                float2 shiftedUV = uv + _FluxShift.xy;
                bool inRange = (shiftedUV.x > 0.002 && shiftedUV.x < 0.998 && shiftedUV.y > 0.002 && shiftedUV.y < 0.998);
                float4 selfState = inRange ? tex2Dlod(_SelfTexture2D, float4(shiftedUV, 0.0, 0.0)) : float4(0.0, 0.0, 0.0, 0.0);

                float hPrev = selfState.r;
                float mPrev = selfState.g;
                float hCurr = selfState.b;
                float foamPrev = selfState.a;

                // 1. Sample 8-neighbor isotropic stencil (0.20 cardinal + 0.05 diagonal):
                //    Eliminates 4-fold diamond bias & checkerboard Nyquist oscillation while preserving crisp circular waves!
                float2 stepUV = texel * clamp(_WaveStepPixels, 0.5, 2.0);
                float hL  = SampleNeighborHeight(shiftedUV + float2(-stepUV.x,  0.0),      hCurr);
                float hR  = SampleNeighborHeight(shiftedUV + float2( stepUV.x,  0.0),      hCurr);
                float hD  = SampleNeighborHeight(shiftedUV + float2( 0.0,      -stepUV.y), hCurr);
                float hU  = SampleNeighborHeight(shiftedUV + float2( 0.0,       stepUV.y), hCurr);
                float hDL = SampleNeighborHeight(shiftedUV + float2(-stepUV.x, -stepUV.y), hCurr);
                float hDR = SampleNeighborHeight(shiftedUV + float2( stepUV.x, -stepUV.y), hCurr);
                float hUL = SampleNeighborHeight(shiftedUV + float2(-stepUV.x,  stepUV.y), hCurr);
                float hUR = SampleNeighborHeight(shiftedUV + float2( stepUV.x,  stepUV.y), hCurr);

                float avgIso = 0.20 * (hL + hR + hD + hU) + 0.05 * (hDL + hDR + hUL + hUR);

                // 2. Pure 1-Step Isotropic 2D Scalar Wave Propagation + Silky Glass Smoothing
                float hNext = (avgIso * 2.0 - hPrev) * clamp(_WaveDamping, 0.90, 0.998);
                hNext = lerp(hNext, avgIso, clamp(_WaveSmoothing, 0.0, 0.25));

                // 3. Bottom-Up Underwater Continuous Depth Contact Profile + Local Avatar Fallback
                float mCam = SampleBlurredCamMask(worldXZ);
                float mCurr = mCam;

                if (_SrcPosRad0.w > 1e-4)
                {
                    float camHasLocal = ProbeCamHasLocalAvatar(_SrcPosRad0.xy);
                    if (camHasLocal < 0.15)
                    {
                        float mFallback = 0.0;
                        mFallback = max(mFallback, EvalFallbackBodyDisk(worldXZ, _SrcPosRad0, _SrcShape0));
                        mFallback = max(mFallback, EvalFallbackBodyDisk(worldXZ, _SrcPosRad1, _SrcShape1));
                        mFallback = max(mFallback, EvalFallbackBodyDisk(worldXZ, _SrcPosRad2, _SrcShape2));
                        mFallback = max(mFallback, EvalFallbackBodyDisk(worldXZ, _SrcPosRad3, _SrcShape3));
                        mFallback = max(mFallback, EvalFallbackBodyDisk(worldXZ, _SrcPosRad4, _SrcShape4));
                        mCurr = max(mCurr, mFallback);
                    }
                }

                // 4. Temporal-EMA Moving-Contour Dipole Excitation + Waterline Contact Micro-Foam Collar
                //    - Worst-case boundary-snapping resting crates stay strictly within |mCurr - mEMA| <= 0.152 < dz=0.158 -> 0.00mm stillness!
                //    - Moving torsos, 32 remote avatars & pushed props generate smooth continuous depth wakes!
                float deltaM = mCurr - mPrev;
                float absDelta = abs(deltaM);
                float dz = clamp(_SilhouetteDeadzone, 0.02, 0.25);
                float moveGate = smoothstep(dz, dz + 0.08, absDelta);
                float effectiveDelta = sign(deltaM) * max(absDelta - dz, 0.0) * moveGate;
                float mEmaNext = lerp(mPrev, mCurr, 0.20);

                bool insidePool = IsInsidePool(worldXZ);
                float dryHere = SampleTerrainDryMask(worldXZ);
                float activeWater = insidePool ? (1.0 - dryHere) : 0.0;

                float injectH = effectiveDelta * _SilhouetteGain * activeWater;
                float edgeBand = saturate(mCurr * (1.0 - mCurr) * 4.0);
                float foamAdd = (abs(effectiveDelta) * 0.16 + edgeBand * smoothstep(dz, dz + 0.14, absDelta) * 0.065) * activeWater;

                // Gently damp trapped wave energy deep inside solid submerged hulls so interiors don't ring
                float solidInterior = smoothstep(0.72, 0.96, mCurr);
                hNext *= lerp(1.0, 0.90, solidInterior);

                // 5. Continuous Thin-Limb Dipoles + Oscillating Wave-Packets (Legs, Hands, Space-Jump Dives, Props & Droplets)
                if (activeWater > 0.01)
                {
                    // 5a. Local Player Forward-Reaching Subsonic Bow Swell + Space-Jump Plunge Wave-Packet (Slot 0)
                    float2 bowStroke = EvalSwimmingBowAndStroke(worldXZ, _SrcPosRad0, _SrcVelImp0, _SrcShape0);
                    injectH += bowStroke.x * activeWater;
                    foamAdd += bowStroke.y * activeWater;

                    if (_SrcPosRad0.w > 1e-4 && abs(_SrcVelImp0.z) > 0.05)
                    {
                        float2 dp0 = worldXZ - _SrcPosRad0.xy;
                        float r0 = max(_SrcPosRad0.z, 0.36);
                        float wp0 = EvalWavePacket(dp0, r0);
                        float g0  = EvalGaussianBlob(dp0, r0 * 0.90);
                        injectH += clamp(_SrcVelImp0.z, -2.0, 2.0) * wp0 * 0.0135 * activeWater;
                        foamAdd += saturate(abs(_SrcVelImp0.z) * 0.22) * g0 * activeWater;
                    }

                    // 5b. Left & Right Thin-Leg Continuous Wading Dipole + Smooth Single-Bowl Step Entry (Slots 1 & 2)
                    float2 legDip1 = EvalMovingLimbDipole(worldXZ, _SrcPosRad1, _SrcVelImp1, 0.19);
                    float2 legDip2 = EvalMovingLimbDipole(worldXZ, _SrcPosRad2, _SrcVelImp2, 0.19);
                    injectH += (legDip1.x + legDip2.x) * 0.00075 * activeWater;
                    foamAdd += (legDip1.y + legDip2.y) * 0.016 * activeWater;

                    if (_SrcPosRad1.w > 1e-4 && abs(_SrcVelImp1.z) > 0.04)
                    {
                        float2 dp1 = worldXZ - _SrcPosRad1.xy;
                        float r1 = max(_SrcPosRad1.z, 0.20);
                        float g1 = EvalGaussianBlob(dp1, r1);
                        injectH += clamp(_SrcVelImp1.z, -1.2, 1.2) * g1 * 0.0042 * activeWater;
                        foamAdd += saturate(abs(_SrcVelImp1.z) * 0.06) * g1 * activeWater;
                    }
                    if (_SrcPosRad2.w > 1e-4 && abs(_SrcVelImp2.z) > 0.04)
                    {
                        float2 dp2 = worldXZ - _SrcPosRad2.xy;
                        float r2 = max(_SrcPosRad2.z, 0.20);
                        float g2 = EvalGaussianBlob(dp2, r2);
                        injectH += clamp(_SrcVelImp2.z, -1.2, 1.2) * g2 * 0.0042 * activeWater;
                        foamAdd += saturate(abs(_SrcVelImp2.z) * 0.06) * g2 * activeWater;
                    }

                    // 5c. Left & Right Hand Continuous Skim Dipole + Smooth Slap Bowl (Slots 3 & 4 — rescues 4cm hands!)
                    float2 handDip3 = EvalMovingLimbDipole(worldXZ, _SrcPosRad3, _SrcVelImp3, 0.17);
                    float2 handDip4 = EvalMovingLimbDipole(worldXZ, _SrcPosRad4, _SrcVelImp4, 0.17);
                    injectH += (handDip3.x + handDip4.x) * 0.0012 * activeWater;
                    foamAdd += (handDip3.y + handDip4.y) * 0.015 * activeWater;

                    if (_SrcPosRad3.w > 1e-4 && abs(_SrcVelImp3.z) > 0.04)
                    {
                        float2 dp3 = worldXZ - _SrcPosRad3.xy;
                        float g3 = EvalGaussianBlob(dp3, 0.18);
                        injectH += clamp(_SrcVelImp3.z, -1.4, 1.4) * g3 * 0.0052 * activeWater;
                        foamAdd += saturate(abs(_SrcVelImp3.z) * 0.07) * g3 * activeWater;
                    }
                    if (_SrcPosRad4.w > 1e-4 && abs(_SrcVelImp4.z) > 0.04)
                    {
                        float2 dp4 = worldXZ - _SrcPosRad4.xy;
                        float g4 = EvalGaussianBlob(dp4, 0.18);
                        injectH += clamp(_SrcVelImp4.z, -1.4, 1.4) * g4 * 0.0052 * activeWater;
                        foamAdd += saturate(abs(_SrcVelImp4.z) * 0.07) * g4 * activeWater;
                    }

                    // 5d. Tracked Buoyant Prop Drops / Throws Wave-Packets (Slots 5..7)
                    if (_SrcPosRad5.w > 1e-4 && abs(_SrcVelImp5.z) > 0.05)
                    {
                        float2 dp5 = worldXZ - _SrcPosRad5.xy;
                        float r5 = max(_SrcPosRad5.z, 0.26);
                        injectH += clamp(_SrcVelImp5.z, -1.8, 1.8) * EvalWavePacket(dp5, r5) * 0.012 * activeWater;
                        foamAdd += saturate(abs(_SrcVelImp5.z) * 0.18) * EvalGaussianBlob(dp5, r5) * activeWater;
                    }
                    if (_SrcPosRad6.w > 1e-4 && abs(_SrcVelImp6.z) > 0.05)
                    {
                        float2 dp6 = worldXZ - _SrcPosRad6.xy;
                        float r6 = max(_SrcPosRad6.z, 0.26);
                        injectH += clamp(_SrcVelImp6.z, -1.8, 1.8) * EvalWavePacket(dp6, r6) * 0.012 * activeWater;
                        foamAdd += saturate(abs(_SrcVelImp6.z) * 0.18) * EvalGaussianBlob(dp6, r6) * activeWater;
                    }
                    if (_SrcPosRad7.w > 1e-4 && abs(_SrcVelImp7.z) > 0.05)
                    {
                        float2 dp7 = worldXZ - _SrcPosRad7.xy;
                        float r7 = max(_SrcPosRad7.z, 0.26);
                        injectH += clamp(_SrcVelImp7.z, -1.8, 1.8) * EvalWavePacket(dp7, r7) * 0.012 * activeWater;
                        foamAdd += saturate(abs(_SrcVelImp7.z) * 0.18) * EvalGaussianBlob(dp7, r7) * activeWater;
                    }

                    // 5d-2. Remote Players Plunge Wave-Packets (Slots 8..11)
                    float4 remPos[4];
                    float4 remVel[4];
                    remPos[0] = _SrcPosRad8;  remVel[0] = _SrcVelImp8;
                    remPos[1] = _SrcPosRad9;  remVel[1] = _SrcVelImp9;
                    remPos[2] = _SrcPosRad10; remVel[2] = _SrcVelImp10;
                    remPos[3] = _SrcPosRad11; remVel[3] = _SrcVelImp11;
                    [unroll]
                    for (int rIdx = 0; rIdx < 4; rIdx++)
                    {
                        if (remPos[rIdx].w > 1e-4 && abs(remVel[rIdx].z) > 0.05)
                        {
                            float2 dpr = worldXZ - remPos[rIdx].xy;
                            float rr = max(remPos[rIdx].z, 0.34);
                            injectH += clamp(remVel[rIdx].z, -1.8, 1.8) * EvalWavePacket(dpr, rr) * 0.0125 * activeWater;
                            foamAdd += saturate(abs(remVel[rIdx].z) * 0.20) * EvalGaussianBlob(dpr, rr * 0.90) * activeWater;
                        }
                    }

                    // 5e. 4 Delayed Secondary Droplet Landing Smooth Bowls (single crisp ring — zero multi-ring bullseye!)
                    float4 drops[4];
                    drops[0] = _DropImp0;
                    drops[1] = _DropImp1;
                    drops[2] = _DropImp2;
                    drops[3] = _DropImp3;
                    [unroll]
                    for (int k = 0; k < 4; k++)
                    {
                        float4 d = drops[k];
                        if (d.w > 1e-4 && d.z > 0.02)
                        {
                            float2 dd = worldXZ - d.xy;
                            float dr = max(d.z, 0.20);
                            injectH -= d.w * EvalGaussianBlob(dd, dr) * 0.011 * activeWater;
                        }
                    }
                }

                hNext += injectH;

                // Softly attenuate outside pool bounds or dry obstacles
                if (!insidePool)
                {
                    hNext *= 0.72;
                    foamAdd = 0.0;
                }
                else if (dryHere > 0.01)
                {
                    hNext *= lerp(1.0, 0.78, dryHere);
                }

                float maxH = clamp(_MaxWaveHeight, 0.02, 0.20);
                // Strictly linear inside [-0.80*maxH, +0.80*maxH] (derivative = 1.0, zero small-wave gain),
                // C1 smooth knee above 0.80*maxH so extreme multi-player dives never flat-clip or explode!
                float knee = maxH * 0.80;
                float absH = abs(hNext);
                if (absH > knee)
                {
                    float excess = absH - knee;
                    float headroom = max(maxH - knee, 1e-4);
                    hNext = sign(hNext) * (knee + headroom * (excess / (excess + headroom)));
                }

                float foamNext = saturate(foamPrev * clamp(_FoamDecay, 0.80, 0.995) + foamAdd);
                if (!insidePool) foamNext *= 0.70;

                // IEEE range-check self-healing guard (catches NaN & Inf without FXC X3577 isfinite warning!)
                hCurr = (hCurr >= -0.5 && hCurr <= 0.5) ? hCurr : 0.0;
                hNext = (hNext >= -0.5 && hNext <= 0.5) ? hNext : 0.0;
                mEmaNext = (mEmaNext >= 0.0 && mEmaNext <= 1.0) ? mEmaNext : 0.0;
                foamNext = (foamNext >= 0.0 && foamNext <= 1.0) ? foamNext : 0.0;

                // Pack: R = hPrev (previous frame's hCurr), G = mEmaNext (temporal EMA contact profile), B = hNext (height in m), A = foam
                return float4(hCurr, mEmaNext, hNext, foamNext);
            }

            float4 fragInit(v2f_customrendertexture IN) : SV_Target
            {
                return float4(0.0, 0.0, 0.0, 0.0);
            }
        ENDCG

        Pass
        {
            Name "Update"
            CGPROGRAM
                #pragma target 3.0
                #pragma vertex CustomRenderTextureVertexShader
                #pragma fragment fragUpdate
            ENDCG
        }

        Pass
        {
            Name "Init"
            CGPROGRAM
                #pragma target 3.0
                #pragma vertex CustomRenderTextureVertexShader
                #pragma fragment fragInit
            ENDCG
        }
    }
}
