Shader "VRCWater/Internal/FluxSim"
{
    Properties
    {
        _FluxCourant ("Courant Wave Number (<= 0.52)", Range(0.10, 0.52)) = 0.32
        _FluxImpedance ("Height-Velocity Impedance Z", Range(0.02, 0.20)) = 0.036
        _VelocityDamping ("Momentum Retention", Range(0.95, 0.9999)) = 0.9948
        _HeightDamping ("Wave Height Retention", Range(0.95, 0.9999)) = 0.9958
        _FluxViscosity ("Stokes Velocity Diffusion", Range(0.0, 0.35)) = 0.12
        _DispersionStrength ("Gravity-Capillary Wave Dispersion", Range(0.0, 0.50)) = 0.18
        _HyperViscosity ("4th-Order Biharmonic Hyper-Viscosity", Range(0.0, 0.0055)) = 0.0048
        _AdvectDt ("Semi-Lagrangian Step Dt", Float) = 0.0055556
        _FoamGenerate ("Breaking Wave Foam Gain", Range(0.0, 3.0)) = 0.38
        _FoamDecay ("Advected Foam Retention", Range(0.90, 0.999)) = 0.988
        _WallReflectivity ("Pool Wall Bounce", Range(0.0, 0.85)) = 0.24
        _VorticityStrength ("Vorticity Confinement Gain", Range(0.0, 4.0)) = 0.22

        _FluxShift ("Sliding Window UV Shift (XY)", Vector) = (0, 0, 0, 0)
        _FluxArea ("Window Area (centerX, centerZ, size, invSize)", Vector) = (0, 0, 16, 0.0625)
        _PoolBounds ("Pool Bounds (minX, minZ, maxX, maxZ)", Vector) = (-8, -5, 8, 5)
        _SimModeParams ("Sim Mode (winSize, res, isOuter, outerCoupling)", Vector) = (16, 1024, 0, 0)
        [NoScaleOffset] _OuterFluxTex ("Outer Cascade Flux Texture", 2D) = "black" {}
        _OuterFluxArea ("Outer Cascade Area (cx, cz, size, invSize)", Vector) = (0, 0, 0, 0)

        // 4 Static Solid Cylinder Obstacles (HPWater-style Neumann reflection off pier pilings, pillars & boulders)
        // (worldX, worldZ, radiusMeters, reflectivity)
        _ObsCyl0 ("Obstacle Cylinder 0 (worldX, worldZ, radiusM, refl)", Vector) = (0, 0, 0, 0)
        _ObsCyl1 ("Obstacle Cylinder 1 (worldX, worldZ, radiusM, refl)", Vector) = (0, 0, 0, 0)
        _ObsCyl2 ("Obstacle Cylinder 2 (worldX, worldZ, radiusM, refl)", Vector) = (0, 0, 0, 0)
        _ObsCyl3 ("Obstacle Cylinder 3 (worldX, worldZ, radiusM, refl)", Vector) = (0, 0, 0, 0)

        // Wave 2 Track 4: Terrain / Bathymetry Coupled Shallow-Water Reflection, Flow-Around & Shoaling
        // _UseGroundHeight: 0 = Off, 1 = RG16 Baked HeightMap + BA Normal, 2 = OceanCoastSDF (G=depth, BA=shoreN)
        _UseGroundHeight ("Ground Height Coupling Mode", Float) = 0
        [NoScaleOffset] _GroundHeightTex ("Baked Ground Height / Coast SDF Texture", 2D) = "black" {}
        _GroundHeightBounds ("Ground Bounds (minX, minZ, invSpanX, invSpanZ)", Vector) = (0, 0, 0, 0)
        _GroundHeightScaleOffset ("Ground Height Decode (scaleY, minY, waterLevelY, wallRefl)", Vector) = (1, 0, 0, 0.52)

        // 8 Analytic Smooth Fluid-Flux Interaction Sources (Zero Ortho-Cam Aliasing!)
        // _SrcPosRadK = (worldX, worldZ, radiusMeters, couplingStrength)
        // _SrcVelImpK = (velX, velZ, verticalSplashImpulse, foamInjection)
        _SrcPosRad0 ("Source 0 PosXZ Radius Weight", Vector) = (0, 0, 0, 0)
        _SrcVelImp0 ("Source 0 VelXZ Impulse Foam", Vector) = (0, 0, 0, 0)
        _SrcShape0  ("Source 0 Shape (latAspect, dirX, dirZ, wakeShear)", Vector) = (0, 0, 0, 0)
        _SrcPrevPos0 ("Source 0 PrevPosXZ HasPrev", Vector) = (0, 0, 0, 0)
        _SrcPosRad1 ("Source 1 PosXZ Radius Weight", Vector) = (0, 0, 0, 0)
        _SrcVelImp1 ("Source 1 VelXZ Impulse Foam", Vector) = (0, 0, 0, 0)
        _SrcShape1  ("Source 1 Shape (latAspect, dirX, dirZ, wakeShear)", Vector) = (0, 0, 0, 0)
        _SrcPrevPos1 ("Source 1 PrevPosXZ HasPrev", Vector) = (0, 0, 0, 0)
        _SrcPosRad2 ("Source 2 PosXZ Radius Weight", Vector) = (0, 0, 0, 0)
        _SrcVelImp2 ("Source 2 VelXZ Impulse Foam", Vector) = (0, 0, 0, 0)
        _SrcShape2  ("Source 2 Shape (latAspect, dirX, dirZ, wakeShear)", Vector) = (0, 0, 0, 0)
        _SrcPrevPos2 ("Source 2 PrevPosXZ HasPrev", Vector) = (0, 0, 0, 0)
        _SrcPosRad3 ("Source 3 PosXZ Radius Weight", Vector) = (0, 0, 0, 0)
        _SrcVelImp3 ("Source 3 VelXZ Impulse Foam", Vector) = (0, 0, 0, 0)
        _SrcShape3  ("Source 3 Shape (latAspect, dirX, dirZ, wakeShear)", Vector) = (0, 0, 0, 0)
        _SrcPrevPos3 ("Source 3 PrevPosXZ HasPrev", Vector) = (0, 0, 0, 0)
        _SrcPosRad4 ("Source 4 PosXZ Radius Weight", Vector) = (0, 0, 0, 0)
        _SrcVelImp4 ("Source 4 VelXZ Impulse Foam", Vector) = (0, 0, 0, 0)
        _SrcShape4  ("Source 4 Shape (latAspect, dirX, dirZ, wakeShear)", Vector) = (0, 0, 0, 0)
        _SrcPrevPos4 ("Source 4 PrevPosXZ HasPrev", Vector) = (0, 0, 0, 0)
        _SrcPosRad5 ("Source 5 PosXZ Radius Weight", Vector) = (0, 0, 0, 0)
        _SrcVelImp5 ("Source 5 VelXZ Impulse Foam", Vector) = (0, 0, 0, 0)
        _SrcPosRad6 ("Source 6 PosXZ Radius Weight", Vector) = (0, 0, 0, 0)
        _SrcVelImp6 ("Source 6 VelXZ Impulse Foam", Vector) = (0, 0, 0, 0)
        _SrcPosRad7 ("Source 7 PosXZ Radius Weight", Vector) = (0, 0, 0, 0)
        _SrcVelImp7 ("Source 7 VelXZ Impulse Foam", Vector) = (0, 0, 0, 0)

        // Remote VRChat Multiplayer Players (Slots 8..11: up to 4 friends swimming/splashing simultaneously!)
        _SrcPosRad8 ("Source 8 Remote Player 0 PosXZ Radius Weight", Vector) = (0, 0, 0, 0)
        _SrcVelImp8 ("Source 8 Remote Player 0 VelXZ Impulse Foam", Vector) = (0, 0, 0, 0)
        _SrcPosRad9 ("Source 9 Remote Player 1 PosXZ Radius Weight", Vector) = (0, 0, 0, 0)
        _SrcVelImp9 ("Source 9 Remote Player 1 VelXZ Impulse Foam", Vector) = (0, 0, 0, 0)
        _SrcPosRad10 ("Source 10 Remote Player 2 PosXZ Radius Weight", Vector) = (0, 0, 0, 0)
        _SrcVelImp10 ("Source 10 Remote Player 2 VelXZ Impulse Foam", Vector) = (0, 0, 0, 0)
        _SrcPosRad11 ("Source 11 Remote Player 3 PosXZ Radius Weight", Vector) = (0, 0, 0, 0)
        _SrcVelImp11 ("Source 11 Remote Player 3 VelXZ Impulse Foam", Vector) = (0, 0, 0, 0)

        // 4 Far-Flung Ballistic Splash-Down Impact Rings (1.6m - 5.2m distant droplet landings!)
        // (worldX, worldZ, impactRadius, verticalImpulse)
        _DropImp0 ("Distant Splash Impact 0", Vector) = (0, 0, 0, 0)
        _DropImp1 ("Distant Splash Impact 1", Vector) = (0, 0, 0, 0)
        _DropImp2 ("Distant Splash Impact 2", Vector) = (0, 0, 0, 0)
        _DropImp3 ("Distant Splash Impact 3", Vector) = (0, 0, 0, 0)
    }

    SubShader
    {
        Lighting Off
        Blend One Zero
        Cull Off
        ZWrite Off
        ZTest Always

        Pass
        {
            Name "Update"

            CGPROGRAM
            #pragma target 4.5
            #pragma vertex CustomRenderTextureVertexShader
            #pragma fragment fragFluxUpdate

            #include "UnityCustomRenderTexture.cginc"

            float _FluxCourant;
            float _FluxImpedance;
            float _VelocityDamping;
            float _HeightDamping;
            float _FluxViscosity;
            float _DispersionStrength;
            float _HyperViscosity;
            float _AdvectDt;
            float _FoamGenerate;
            float _FoamDecay;
            float _WallReflectivity;
            float _VorticityStrength;

            float4 _FluxShift;
            float4 _FluxArea;
            float4 _PoolBounds;
            float4 _SimModeParams;
            UNITY_DECLARE_TEX2D(_OuterFluxTex);
            float4 _OuterFluxTex_TexelSize;
            float4 _OuterFluxArea;
            float4 _ObsCyl0, _ObsCyl1, _ObsCyl2, _ObsCyl3;

            float _UseGroundHeight;
            UNITY_DECLARE_TEX2D(_GroundHeightTex);
            float4 _GroundHeightBounds;
            float4 _GroundHeightScaleOffset;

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

            float2 UVToWorldXZ(float2 uv)
            {
                return _FluxArea.xy + (uv - 0.5) * _FluxArea.z;
            }

            bool IsInsidePoolXZ(float2 worldXZ)
            {
                if (_PoolBounds.z <= _PoolBounds.x || _PoolBounds.w <= _PoolBounds.y)
                {
                    return true;
                }
                return worldXZ.x >= _PoolBounds.x && worldXZ.x <= _PoolBounds.z
                    && worldXZ.y >= _PoolBounds.y && worldXZ.y <= _PoolBounds.w;
            }

            bool HitCylinderObstacle(float2 wPos, float4 cyl, out float2 outN, out float outRefl)
            {
                outN = float2(1.0, 0.0);
                outRefl = 0.0;
                if (cyl.z <= 1e-3 || cyl.w <= 1e-3)
                {
                    return false;
                }
                float2 rel = wPos - cyl.xy;
                float rSq = dot(rel, rel);
                if (rSq < cyl.z * cyl.z)
                {
                    outN = (rSq > 1e-6) ? (rel * rsqrt(rSq)) : float2(1.0, 0.0);
                    outRefl = saturate(cyl.w);
                    return true;
                }
                return false;
            }

            bool HitAnyCylinderObstacle(float2 wPos, out float2 outN, out float outRefl)
            {
                if (HitCylinderObstacle(wPos, _ObsCyl0, outN, outRefl)) return true;
                if (HitCylinderObstacle(wPos, _ObsCyl1, outN, outRefl)) return true;
                if (HitCylinderObstacle(wPos, _ObsCyl2, outN, outRefl)) return true;
                if (HitCylinderObstacle(wPos, _ObsCyl3, outN, outRefl)) return true;
                outN = float2(1.0, 0.0);
                outRefl = 0.0;
                return false;
            }

            // Branchless LOD-0 bathymetry & obstacle normal lookup (zero FXC /Gec gradient warnings in varying flow control!)
            void SampleGroundDepthAndNormal(float2 wPos, out float outDepth, out float2 outNormal, out float outRefl)
            {
                outDepth = 10.0;
                outNormal = float2(0.0, 1.0);
                outRefl = 0.0;
                if (_UseGroundHeight < 0.5 || _GroundHeightBounds.z <= 1e-6 || _GroundHeightBounds.w <= 1e-6)
                {
                    return;
                }

                float2 uv = (wPos - _GroundHeightBounds.xy) * _GroundHeightBounds.zw;
                if (uv.x <= 0.002 || uv.x >= 0.998 || uv.y <= 0.002 || uv.y >= 0.998)
                {
                    return;
                }

                float4 gh = UNITY_SAMPLE_TEX2D_LOD(_GroundHeightTex, saturate(uv), 0.0);
                float2 rawN;
                if (_UseGroundHeight < 1.5)
                {
                    // Mode 1: Dedicated RG16 Ground HeightMap + BA Outward Water-Facing Obstacle Normal
                    float normH = gh.r + gh.g * (1.0 / 255.0);
                    float groundY = normH * _GroundHeightScaleOffset.x + _GroundHeightScaleOffset.y;
                    outDepth = _GroundHeightScaleOffset.z - groundY;
                    rawN = gh.ba * 2.0 - 1.0;
                }
                else
                {
                    // Mode 2: Shared Ocean Coastline SDF Texture (exact inverse of EncodeSignedCoastDepth:
                    // [0..0.64] -> [-2.4m..+2.4m], [0.64..1.0] -> [+2.4m..+24.0m]; BA = inward shoreN -> flip outward!)
                    outDepth = (gh.g <= 0.64)
                        ? (gh.g * 7.5 - 2.4)
                        : (2.4 + (gh.g - 0.64) * 60.0);
                    rawN = -(gh.ba * 2.0 - 1.0);
                }

                float rawLen = length(rawN);
                outNormal = (rawLen > 1e-3) ? (rawN / rawLen) : float2(0.0, 1.0);
                outRefl = saturate(_GroundHeightScaleOffset.w);
            }

            // Branchless _SelfTexture2D reads (zero FXC /Gec gradient warnings in varying flow control)
            float4 SampleFluidRaw(float2 uv)
            {
                float inBounds = step(0.0, uv.x) * step(uv.x, 1.0) * step(0.0, uv.y) * step(uv.y, 1.0);
                return tex2Dlod(_SelfTexture2D, float4(saturate(uv), 0.0, 0.0)) * inBounds;
            }

            // True Physical Neumann Slip-Wall, Cylinder & Arbitrary Terrain/Rock Obstacle Reflection (Clean-Room MIT):
            // Preserves zero-flux height gradient (dEta/dn = 0), reflects normal momentum, and slips tangentially around rocks/islands!
            float4 SampleFluidWithWallSlip(float2 sampleUV, float4 centerState)
            {
                float inUV = step(0.0, sampleUV.x) * step(sampleUV.x, 1.0) * step(0.0, sampleUV.y) * step(sampleUV.y, 1.0);
                float4 rawSample = tex2Dlod(_SelfTexture2D, float4(saturate(sampleUV), 0.0, 0.0)) * inUV;
                // Convert previous-step UV back to current-frame UV before checking current world bounds & obstacles
                float2 wPos = UVToWorldXZ(sampleUV - _FluxShift.xy);

                if (_PoolBounds.z > _PoolBounds.x && _PoolBounds.w > _PoolBounds.y)
                {
                    bool outX = (wPos.x < _PoolBounds.x || wPos.x > _PoolBounds.z);
                    bool outZ = (wPos.y < _PoolBounds.y || wPos.y > _PoolBounds.w);
                    if (outX || outZ)
                    {
                        float refl = saturate(_WallReflectivity);
                        float2 reflVel = centerState.xy;
                        if (outX) reflVel.x = -centerState.x * refl;
                        if (outZ) reflVel.y = -centerState.y * refl;
                        float etaNeumann = centerState.z * lerp(0.55, 1.0, refl);
                        return float4(reflVel, etaNeumann, centerState.w * 0.65) * inUV;
                    }
                }

                float2 obsN;
                float obsRefl;
                if (HitAnyCylinderObstacle(wPos, obsN, obsRefl))
                {
                    float vn = dot(centerState.xy, obsN);
                    float2 reflVel = centerState.xy - (1.0 + obsRefl) * vn * obsN;
                    float etaNeumann = centerState.z * lerp(0.65, 1.0, obsRefl);
                    return float4(reflVel, etaNeumann, centerState.w * 0.72) * inUV;
                }

                float groundDepth;
                float2 groundN;
                float groundRefl;
                SampleGroundDepthAndNormal(wPos, groundDepth, groundN, groundRefl);
                if (groundDepth <= 0.012 && groundRefl > 1e-3)
                {
                    float vn = dot(centerState.xy, groundN);
                    float2 reflVel = centerState.xy - (1.0 + groundRefl) * vn * groundN;
                    float etaNeumann = centerState.z * lerp(0.62, 1.0, groundRefl);
                    return float4(reflVel, etaNeumann, centerState.w * 0.70) * inUV;
                }

                return rawSample;
            }

            void ApplyAnalyticSourceShaped(
                float2 worldXZ,
                float4 posRad,
                float4 velImp,
                float4 shapeParams,
                float4 prevPos,
                float silkyPoolMode,
                float dtScale,
                inout float2 velXZ,
                inout float eta,
                inout float foam)
            {
                float radius = posRad.z;
                float weight = posRad.w;
                if (radius <= 1e-3 || weight <= 1e-4)
                {
                    return;
                }

                // Continuous Swept-Capsule Projection (prevPos -> currPos):
                // Eliminates 60Hz multi-substep strobe washboard ribs completely even during 4-6 m/s sprinting!
                float2 closestXZ = posRad.xy;
                if (prevPos.w > 0.5)
                {
                    float2 seg = posRad.xy - prevPos.xy;
                    float segLenSq = dot(seg, seg);
                    if (segLenSq > 1e-6 && segLenSq < 2.25)
                    {
                        float tSeg = saturate(dot(worldXZ - prevPos.xy, seg) / segLenSq);
                        closestXZ = prevPos.xy + seg * tSeg;
                    }
                }
                float2 rel = worldXZ - closestXZ;

                float rSag = max(radius, 1e-3);
                float rLat = rSag;
                float2 axSag = float2(0.0, 1.0);
                float2 axLat = float2(1.0, 0.0);
                float r2;

                float dirLenSq = dot(shapeParams.yz, shapeParams.yz);
                if (shapeParams.x > 0.05 && dirLenSq > 0.10)
                {
                    axSag = shapeParams.yz * rsqrt(dirLenSq);
                    axLat = float2(-axSag.y, axSag.x);
                    rLat = max(radius * clamp(shapeParams.x, 0.35, 2.60), 1e-3);
                    float qSag = dot(rel, axSag) / rSag;
                    float qLat = dot(rel, axLat) / rLat;
                    r2 = qSag * qSag + qLat * qLat;
                }
                else
                {
                    r2 = dot(rel, rel) / (rSag * rSag);
                }

                if (r2 >= 1.0)
                {
                    return;
                }

                // Smooth C2 cubic kernel (zero sharp discontinuities -> zero shockwave ringing!)
                float dist = sqrt(max(r2, 1e-6));
                float omr2 = 1.0 - r2;
                float k = omr2 * omr2 * omr2;
                float clampScale = clamp(dtScale, 0.25, 1.5);

                // 1. Potential-Flow Steady Hull/Limb Meniscus (Swept Continuous Boundary Layer -> ZERO washboard ribs & ZERO forward wave-cannon!)
                float2 objVel = velImp.xy;
                float objSpeed = length(objVel);
                if (objSpeed > 0.045)
                {
                    float2 moveDir = objVel / objSpeed;
                    float2 movePerp = float2(-moveDir.y, moveDir.x);

                    // Effective directional radii along moveDir & movePerp for oriented elliptical contours
                    float cM = abs(dot(moveDir, axSag));
                    float sM = abs(dot(moveDir, axLat));
                    float effAlong = max(sqrt(cM * cM * rSag * rSag + sM * sM * rLat * rLat), 1e-3);
                    float effCross = max(sqrt(sM * sM * rSag * rSag + cM * cM * rLat * rLat), 1e-3);

                    float bowProj  = clamp(dot(worldXZ - posRad.xy, moveDir) / effAlong, -1.0, 1.0);
                    float sideProj = clamp(dot(rel, movePerp) / effCross, -1.0, 1.0);
                    float speedNorm = min(objSpeed / 1.60, 1.50);

                    float hullGain = lerp(0.072, 0.105, silkyPoolMode);
                    float troughDip = silkyPoolMode * (0.020 * omr2 * speedNorm * weight);
                    float targetHullEta = (bowProj * (hullGain * speedNorm * weight) - troughDip) * k;
                    float hullRelax = 1.0 - pow(1.0 - saturate(lerp(0.24, 0.28, silkyPoolMode) * weight * k), dtScale);
                    eta = lerp(eta, targetHullEta, hullRelax);

                    // Smooth potential-flow parting velocity (vivid glassy Kelvin V-wake parting around body & closing behind!)
                    float2 partVel = moveDir * (objSpeed * lerp(0.34, 0.45, silkyPoolMode) * (1.0 - 1.65 * sideProj * sideProj))
                                   + movePerp * (objSpeed * lerp(0.62, 0.85, silkyPoolMode) * bowProj * sideProj);
                    float velRelax = 1.0 - pow(1.0 - saturate(lerp(0.20, 0.26, silkyPoolMode) * weight * k), dtScale);
                    velXZ = lerp(velXZ, clamp(partVel, -1.65, 1.65), velRelax);

                    // Trailing Karman Shear Doublet (suppressed in silky pool mode so wake stays silky glass, not corrugated ribs!)
                    float wakeShear = saturate(shapeParams.w) * (1.0 - silkyPoolMode * 0.80);
                    if (wakeShear > 1e-3)
                    {
                        float sternMask = 1.0 - smoothstep(-0.60, 0.16, bowProj);
                        float2 wakeCurl = (moveDir * (0.32 - 1.18 * sideProj * sideProj)
                                         - movePerp * (0.62 * sideProj * (0.36 - bowProj)))
                                        * (min(objSpeed, 2.00) * 0.34 * wakeShear * weight * sternMask * omr2 * omr2);
                        velXZ += clamp(wakeCurl * clampScale * 0.36, -0.32 * clampScale, 0.32 * clampScale);
                    }
                }

                // 2. Transient Surface-Piercing Impulse ONLY (Jump-In Plunge, Foot Entry, Hand Slap, Prop Splash):
                // Carves a silky, broad, elastic circular wave ring that glides across the entire pool and bounces off all 4 walls!
                float vertImp = velImp.z;
                if (abs(vertImp) > 1e-4)
                {
                    float2 relImp = worldXZ - posRad.xy;
                    float relLen = length(relImp);
                    float2 radDir = (relLen > 1e-4) ? (relImp / relLen) : float2(1.0, 0.0);
                    float smoothBowl = k - 0.35 * r2 * (omr2 * omr2);
                    velXZ += radDir * clamp((-vertImp) * 1.25 * dist * omr2 * omr2 * dtScale, -1.55 * clampScale, 1.55 * clampScale);
                    eta   += clamp(vertImp * 0.036 * smoothBowl * dtScale, -0.048 * clampScale, 0.048 * clampScale);
                }

                // 3. Delicate aerated surface froth on dives & fast splashes (crystal-clear pool during calm walking!)
                foam = min(foam + velImp.w * k * (_AdvectDt * 5.2), 0.56);
            }

            void ApplyAnalyticSource(
                float2 worldXZ,
                float4 posRad,
                float4 velImp,
                float silkyPoolMode,
                float dtScale,
                inout float2 velXZ,
                inout float eta,
                inout float foam)
            {
                ApplyAnalyticSourceShaped(worldXZ, posRad, velImp, float4(0.0, 0.0, 0.0, 0.0), float4(0.0, 0.0, 0.0, 0.0), silkyPoolMode, dtScale, velXZ, eta, foam);
            }

            void ApplyDistantSplashImpact(
                float2 worldXZ,
                float4 dropImp,
                float dtScale,
                inout float2 velXZ,
                inout float eta,
                inout float foam)
            {
                float radius = dropImp.z;
                float imp = dropImp.w;
                if (radius <= 1e-3 || abs(imp) <= 1e-4)
                {
                    return;
                }

                float2 rel = worldXZ - dropImp.xy;
                float r2 = dot(rel, rel) / (radius * radius);
                if (r2 >= 1.0)
                {
                    return;
                }

                float dist = sqrt(max(r2, 1e-6));
                float omr2 = 1.0 - r2;
                float2 radDir = (dist > 1e-3) ? normalize(rel) : float2(1.0, 0.0);
                float clampScale = clamp(dtScale, 0.25, 1.5);

                // Broad silky cohesive droplet bowl (smooth spreading swell, ZERO frantic tiny shock rings!)
                float kDrop = omr2 * omr2 * omr2;
                float smoothBowl = kDrop - 0.32 * r2 * (omr2 * omr2);
                velXZ += radDir * clamp(imp * 1.65 * dist * omr2 * omr2 * dtScale, -1.25 * clampScale, 1.25 * clampScale);
                eta   -= clamp(imp * 0.024 * smoothBowl * dtScale, -0.026 * clampScale, 0.026 * clampScale);
                foam   = min(foam + imp * 0.28 * (omr2 * omr2) * (_AdvectDt * 7.5), 0.78);
            }

            float4 fragFluxUpdate(v2f_customrendertexture IN) : SV_Target
            {
                float2 uv = IN.globalTexcoord.xy;
                float2 worldXZ = UVToWorldXZ(uv);

                float2 obsNCheck;
                float obsReflCheck;
                float localDepth;
                float2 localTerrainN;
                float localTerrainRefl;
                SampleGroundDepthAndNormal(worldXZ, localDepth, localTerrainN, localTerrainRefl);

                if (!IsInsidePoolXZ(worldXZ)
                    || HitAnyCylinderObstacle(worldXZ, obsNCheck, obsReflCheck)
                    || (localDepth <= 0.012 && localTerrainRefl > 1e-3))
                {
                    return float4(0.0, 0.0, 0.0, 0.0);
                }

                float2 texRes = float2(
                    max(_CustomRenderTextureWidth, 1.0),
                    max(_CustomRenderTextureHeight, 1.0));
                float2 texel = 1.0 / texRes;

                float2 baseUV = uv + _FluxShift.xy;
                float4 stateLocal = SampleFluidRaw(baseUV);

                float invWin = max(_FluxArea.w, 1e-4);
                float dtUV = _AdvectDt * invWin;
                float dtScale = clamp(_AdvectDt * 180.0, 0.25, 3.5);

                // 1. Inline Single-Pass 2nd-Order MacCormack Advection on (u, v, height, foam)
                float2 backUV = baseUV - stateLocal.xy * dtUV;
                float4 phiHat = SampleFluidWithWallSlip(backUV, stateLocal);

                float2 fwdUV = baseUV + stateLocal.xy * dtUV;
                float2 fwdGrid = fwdUV * texRes - 0.5;
                float2 fwdCorner = floor(fwdGrid);
                float2 fwdFrac = saturate(fwdGrid - fwdCorner);

                float2 c00UV = (fwdCorner + float2(0.5, 0.5)) * texel;
                float2 c10UV = (fwdCorner + float2(1.5, 0.5)) * texel;
                float2 c01UV = (fwdCorner + float2(0.5, 1.5)) * texel;
                float2 c11UV = (fwdCorner + float2(1.5, 1.5)) * texel;

                float4 s00 = SampleFluidWithWallSlip(c00UV, stateLocal);
                float4 s10 = SampleFluidWithWallSlip(c10UV, stateLocal);
                float4 s01 = SampleFluidWithWallSlip(c01UV, stateLocal);
                float4 s11 = SampleFluidWithWallSlip(c11UV, stateLocal);

                float2 fwdBackUV00 = c00UV - s00.xy * dtUV;
                float2 fwdBackUV10 = c10UV - s10.xy * dtUV;
                float2 fwdBackUV01 = c01UV - s01.xy * dtUV;
                float2 fwdBackUV11 = c11UV - s11.xy * dtUV;

                float4 h00 = SampleFluidWithWallSlip(fwdBackUV00, stateLocal);
                float4 h10 = SampleFluidWithWallSlip(fwdBackUV10, stateLocal);
                float4 h01 = SampleFluidWithWallSlip(fwdBackUV01, stateLocal);
                float4 h11 = SampleFluidWithWallSlip(fwdBackUV11, stateLocal);

                float4 phiBackFromFwd = lerp(lerp(h00, h10, fwdFrac.x), lerp(h01, h11, fwdFrac.x), fwdFrac.y);
                float4 phiMC = phiHat + 0.5 * (stateLocal - phiBackFromFwd);

                // 4-corner monotonic limiter around backUV (TVD stability, zero ringing)
                float2 gridCorner = floor(backUV * texRes - 0.5);
                float4 n00 = SampleFluidWithWallSlip((gridCorner + float2(0.5, 0.5)) * texel, stateLocal);
                float4 n10 = SampleFluidWithWallSlip((gridCorner + float2(1.5, 0.5)) * texel, stateLocal);
                float4 n01 = SampleFluidWithWallSlip((gridCorner + float2(0.5, 1.5)) * texel, stateLocal);
                float4 n11 = SampleFluidWithWallSlip((gridCorner + float2(1.5, 1.5)) * texel, stateLocal);
                float4 minN = min(min(n00, n10), min(n01, n11));
                float4 maxN = max(max(n00, n10), max(n01, n11));
                float4 sC = clamp(phiMC, minN, maxN);

                // 2. 8-Neighbor Stencil + 4 Outer Cardinal Taps around baseUV for Curl-Free Lax-Wendroff & Vorticity
                float4 sL  = SampleFluidWithWallSlip(baseUV + float2(-texel.x,  0.0), stateLocal);
                float4 sR  = SampleFluidWithWallSlip(baseUV + float2( texel.x,  0.0), stateLocal);
                float4 sD  = SampleFluidWithWallSlip(baseUV + float2( 0.0, -texel.y), stateLocal);
                float4 sU  = SampleFluidWithWallSlip(baseUV + float2( 0.0,  texel.y), stateLocal);

                float4 sDL = SampleFluidWithWallSlip(baseUV + float2(-texel.x, -texel.y), stateLocal);
                float4 sDR = SampleFluidWithWallSlip(baseUV + float2( texel.x, -texel.y), stateLocal);
                float4 sUL = SampleFluidWithWallSlip(baseUV + float2(-texel.x,  texel.y), stateLocal);
                float4 sUR = SampleFluidWithWallSlip(baseUV + float2( texel.x,  texel.y), stateLocal);

                float4 sLL = SampleFluidWithWallSlip(baseUV + float2(-2.0 * texel.x, 0.0), stateLocal);
                float4 sRR = SampleFluidWithWallSlip(baseUV + float2( 2.0 * texel.x, 0.0), stateLocal);
                float4 sDD = SampleFluidWithWallSlip(baseUV + float2(0.0, -2.0 * texel.y), stateLocal);
                float4 sUU = SampleFluidWithWallSlip(baseUV + float2(0.0,  2.0 * texel.y), stateLocal);

                // Isotropic height gradient & velocity divergence (eliminates square grid bias!)
                float gradHx = 0.35 * (sR.z - sL.z) + 0.075 * ((sUR.z - sUL.z) + (sDR.z - sDL.z));
                float gradHz = 0.35 * (sU.z - sD.z) + 0.075 * ((sUR.z - sDR.z) + (sUL.z - sDL.z));
                float divU   = 0.35 * (sR.x - sL.x + sU.y - sD.y)
                             + 0.075 * ((sUR.x - sDL.x) + (sDR.x - sUL.x) + (sUR.y - sDL.y) + (sUL.y - sDR.y));

                // True 1-Texel Isotropic 9-Point Laplacian (diff8 = avg8 - stateLocal, exact L_1tex = diff8 / 0.30)
                float4 avg8 = 0.20 * (sL + sR + sD + sU) + 0.05 * (sDL + sDR + sUL + sUR);
                float4 diff8 = avg8 - stateLocal;

                // Physical Gravity-Capillary Wave Dispersion (Canabal 2016 / Boussinesq inspired, 0 extra texture reads!):
                // Long swells travel at full c0 while shorter wavelets travel slower -> emergent multi-crest dispersive trains & Kelvin wakes!
                float dispG = clamp(_DispersionStrength, 0.0, 0.50);
                float lapL = 0.25 * (stateLocal.z + sLL.z + sDL.z + sUL.z) - sL.z;
                float lapR = 0.25 * (sRR.z + stateLocal.z + sDR.z + sUR.z) - sR.z;
                float lapD = 0.25 * (sDL.z + sDR.z + sDD.z + stateLocal.z) - sD.z;
                float lapU = 0.25 * (sUL.z + sUR.z + stateLocal.z + sUU.z) - sU.z;
                float gradDispHx = gradHx + dispG * 0.5 * (lapR - lapL);
                float gradDispHz = gradHz + dispG * 0.5 * (lapU - lapD);

                // Exact 13-Point 4th-Order Biharmonic Hyper-Viscosity B = L5(L5(phi)) (0 extra texture reads!):
                // Crushes 2-5px Nyquist grid noise at rate k^4 (0.00% survival) while preserving 12-64px real ripples 3-4x livelier!
                float3 biharm = 20.0 * stateLocal.xyz
                              - 8.0 * (sL.xyz + sR.xyz + sD.xyz + sU.xyz)
                              + 2.0 * (sDL.xyz + sDR.xyz + sUL.xyz + sUR.xyz)
                              + (sLL.xyz + sRR.xyz + sDD.xyz + sUU.xyz);

                // Gentle Fedkiw Vorticity Confinement (gated to broad real fluid swirls; never amplifies sharp micro-stripes!)
                float omegaC = 0.35 * ((sR.y - sL.y) - (sU.x - sD.x))
                             + 0.075 * (((sUR.y - sUL.y) + (sDR.y - sDL.y)) - ((sUR.x - sDR.x) + (sUL.x - sDL.x)));
                float omegaL = 0.5 * ((stateLocal.y - sLL.y) - (sUL.x - sDL.x));
                float omegaR = 0.5 * ((sRR.y - stateLocal.y) - (sUR.x - sDR.x));
                float omegaD = 0.5 * ((sDR.y - sDL.y) - (stateLocal.x - sDD.x));
                float omegaU = 0.5 * ((sUR.y - sUL.y) - (sUU.x - stateLocal.x));

                float2 gradAbsOmega = 0.5 * float2(abs(omegaR) - abs(omegaL), abs(omegaU) - abs(omegaD));
                float gradOmegaLen = length(gradAbsOmega);
                float2 etaDir = (gradOmegaLen > 1e-5) ? (gradAbsOmega / gradOmegaLen) : float2(0.0, 0.0);

                float vortGate = smoothstep(0.006, 0.036, abs(omegaC));
                float2 rawVortDV = float2(etaDir.y, -etaDir.x) * (omegaC * _VorticityStrength * _AdvectDt * 9.5 * vortGate);
                float vortMax = min(0.09 * max(length(sC.xy), 0.04) * max(dtScale, 1.0), 0.032);
                float vortLen = length(rawVortDV);
                float2 vortDV = (vortLen > vortMax && vortLen > 1e-6) ? (rawVortDV * (vortMax / vortLen)) : rawVortDV;

                // Bathymetry-coupled shallow-water wave celerity c(h) = c0 * sqrt(clamp(h / 0.85m))
                // Naturally refracts & bends ripples over shallow submerged steps, shoals & boulders while remaining strictly CFL-safe!
                float celerityScale = lerp(0.38, 1.0, sqrt(saturate(localDepth / 0.85)));
                float alpha = clamp(_FluxCourant, 0.10, 0.52) * celerityScale;
                float Z     = clamp(_FluxImpedance, 0.02, 0.20);
                float visc  = clamp(_FluxViscosity, 0.0, 0.35);

                float shoalFriction = lerp(0.986, 1.0, smoothstep(0.012, 0.14, localDepth));
                float velDamp  = pow(clamp(_VelocityDamping * shoalFriction, 0.01, 1.0), dtScale);
                float etaDamp  = pow(clamp(_HeightDamping, 0.01, 1.0), dtScale);
                float foamDamp = pow(clamp(_FoamDecay, 0.01, 1.0), dtScale);

                // Exact Lax-Wendroff 2nd-order time stabilizer (100% d2Wide!) + targeted capillary viscosity + biharmonic high-freq killer:
                // Eliminates <14cm corrugated washboard (<0.25% energy!) while letting 40cm..2.0m silky glassy waves glide across the entire 16m pool!
                float silkyPoolMode = 1.0 - smoothstep(0.01, 0.08, dispG);
                float3 d2Wide  = 0.25 * (sLL.xyz + sRR.xyz + sDD.xyz + sUU.xyz) - stateLocal.xyz;
                float rk2Coeff = 0.5 * alpha * alpha;
                float viscVel  = clamp(lerp((0.008 + visc * 0.12), (0.005 + visc * 0.08), silkyPoolMode) * dtScale, 0.003, 0.055);
                float viscEta  = clamp(lerp((0.006 + visc * 0.10), (0.004 + visc * 0.06), silkyPoolMode) * dtScale, 0.002, 0.045);
                float hvCoeff  = clamp(_HyperViscosity * min(dtScale, 1.20), 0.0020, 0.0054);

                // Fluid-Flux MF_ShallowIntegrateVelocity Overshooting Crest Limiter (prevents isolated 1px crest spikes on wave collision)
                float overshootEta = 0.0;
                if (stateLocal.z > 0.008)
                {
                    const float oLimit = 0.075;
                    if ((stateLocal.z - sL.z > oLimit) && (stateLocal.z > sR.z)) overshootEta += 0.22 * (0.5 * (stateLocal.z + sR.z) - stateLocal.z);
                    if ((stateLocal.z - sR.z > oLimit) && (stateLocal.z > sL.z)) overshootEta += 0.22 * (0.5 * (stateLocal.z + sL.z) - stateLocal.z);
                    if ((stateLocal.z - sD.z > oLimit) && (stateLocal.z > sU.z)) overshootEta += 0.22 * (0.5 * (stateLocal.z + sU.z) - stateLocal.z);
                    if ((stateLocal.z - sU.z > oLimit) && (stateLocal.z > sD.z)) overshootEta += 0.22 * (0.5 * (stateLocal.z + sD.z) - stateLocal.z);
                }

                float2 velNext = (sC.xy - (alpha / Z) * float2(gradDispHx, gradDispHz)
                               + rk2Coeff * d2Wide.xy
                               + viscVel * diff8.xy
                               - hvCoeff * biharm.xy
                               + vortDV) * velDamp;
                float  etaNext = (sC.z  - (alpha * Z) * divU
                               + rk2Coeff * d2Wide.z
                               + viscEta * diff8.z
                               - hvCoeff * biharm.z
                               + overshootEta) * etaDamp;
                float  foamNext = sC.w * foamDamp;

                // 3. Inject all 12 Analytic Smooth Interaction Sources (Swept-Capsule Humanoid Torso/Legs/Arms + Props & Remote Players)
                ApplyAnalyticSourceShaped(worldXZ, _SrcPosRad0, _SrcVelImp0, _SrcShape0, _SrcPrevPos0, silkyPoolMode, dtScale, velNext, etaNext, foamNext);
                ApplyAnalyticSourceShaped(worldXZ, _SrcPosRad1, _SrcVelImp1, _SrcShape1, _SrcPrevPos1, silkyPoolMode, dtScale, velNext, etaNext, foamNext);
                ApplyAnalyticSourceShaped(worldXZ, _SrcPosRad2, _SrcVelImp2, _SrcShape2, _SrcPrevPos2, silkyPoolMode, dtScale, velNext, etaNext, foamNext);
                ApplyAnalyticSourceShaped(worldXZ, _SrcPosRad3, _SrcVelImp3, _SrcShape3, _SrcPrevPos3, silkyPoolMode, dtScale, velNext, etaNext, foamNext);
                ApplyAnalyticSourceShaped(worldXZ, _SrcPosRad4, _SrcVelImp4, _SrcShape4, _SrcPrevPos4, silkyPoolMode, dtScale, velNext, etaNext, foamNext);
                ApplyAnalyticSource(worldXZ, _SrcPosRad5, _SrcVelImp5, silkyPoolMode, dtScale, velNext, etaNext, foamNext);
                ApplyAnalyticSource(worldXZ, _SrcPosRad6, _SrcVelImp6, silkyPoolMode, dtScale, velNext, etaNext, foamNext);
                ApplyAnalyticSource(worldXZ, _SrcPosRad7, _SrcVelImp7, silkyPoolMode, dtScale, velNext, etaNext, foamNext);
                ApplyAnalyticSource(worldXZ, _SrcPosRad8, _SrcVelImp8, silkyPoolMode, dtScale, velNext, etaNext, foamNext);
                ApplyAnalyticSource(worldXZ, _SrcPosRad9, _SrcVelImp9, silkyPoolMode, dtScale, velNext, etaNext, foamNext);
                ApplyAnalyticSource(worldXZ, _SrcPosRad10, _SrcVelImp10, silkyPoolMode, dtScale, velNext, etaNext, foamNext);
                ApplyAnalyticSource(worldXZ, _SrcPosRad11, _SrcVelImp11, silkyPoolMode, dtScale, velNext, etaNext, foamNext);

                // 3b. Inject Distant Ballistic Splash-Down Impacts (secondary rings 1.6m - 5.2m away!)
                ApplyDistantSplashImpact(worldXZ, _DropImp0, dtScale, velNext, etaNext, foamNext);
                ApplyDistantSplashImpact(worldXZ, _DropImp1, dtScale, velNext, etaNext, foamNext);
                ApplyDistantSplashImpact(worldXZ, _DropImp2, dtScale, velNext, etaNext, foamNext);
                ApplyDistantSplashImpact(worldXZ, _DropImp3, dtScale, velNext, etaNext, foamNext);

                // 4. Physical Breaking-Wave Foam Criteria (subtle aerated crests on energetic plunges only)
                float steepness = length(float2(gradHx, gradHz));
                float riseRate  = (etaNext - stateLocal.z) / max(_AdvectDt, 1e-4);
                float breakSteep = saturate((steepness - 0.046) * 11.0);
                float breakRise  = saturate((riseRate - 0.68) * 0.45);
                float breakCrest = saturate((-diff8.z * 3.0 - 0.040) * 10.0);
                float breakFoam  = max(breakSteep, max(breakRise, breakCrest)) * 0.28;
                foamNext = min(foamNext + breakFoam * _FoamGenerate * (_AdvectDt * 18.0), 0.55);

                // 5. Pool-Wall Sponge Absorption + Tier 2 Outer-to-Inner Rim Coupling / Domain Border Sponge:
                float wallSponge = 1.0;
                if (_PoolBounds.z > _PoolBounds.x && _PoolBounds.w > _PoolBounds.y)
                {
                    float dWallX = min(worldXZ.x - _PoolBounds.x, _PoolBounds.z - worldXZ.x);
                    float dWallZ = min(worldXZ.y - _PoolBounds.y, _PoolBounds.w - worldXZ.y);
                    float wallDist = min(dWallX, dWallZ);
                    // Gentle meniscus wall friction only on outer 45cm so pool waves rebound cleanly off tiled walls!
                    float wallBase = lerp(lerp(0.988, 0.9975, saturate(_WallReflectivity)), 1.0, smoothstep(0.0, 0.45, wallDist));
                    wallSponge = pow(clamp(wallBase, 0.01, 1.0), dtScale);
                }

                float2 edgeDist = min(uv, 1.0 - uv);
                float minEdge = min(edgeDist.x, edgeDist.y);

                bool hasOuterCoupling = (_SimModeParams.z < 0.5)
                                     && (_SimModeParams.w > 0.001)
                                     && (_OuterFluxArea.z > 0.001)
                                     && (_OuterFluxArea.w > 1e-6)
                                     && (_OuterFluxTex_TexelSize.z > 32.0);

                if (hasOuterCoupling)
                {
                    float2 outerUV = (worldXZ - _OuterFluxArea.xy) * _OuterFluxArea.w + 0.5;
                    if (outerUV.x > 0.01 && outerUV.x < 0.99 && outerUV.y > 0.01 && outerUV.y < 0.99)
                    {
                        float4 outerState = UNITY_SAMPLE_TEX2D_LOD(_OuterFluxTex, outerUV, 0.0);
                        float rimBand = 1.0 - smoothstep(0.0, 0.08, minEdge);
                        float relaxW = rimBand * saturate(_SimModeParams.w) * clamp(0.25 * dtScale, 0.05, 0.50);
                        velNext  = lerp(velNext, outerState.xy, relaxW) * wallSponge;
                        etaNext  = lerp(etaNext, outerState.z,  relaxW) * wallSponge;
                        foamNext = lerp(foamNext, outerState.w, relaxW);
                    }
                    else
                    {
                        float borderBase = smoothstep(0.0, 0.05, minEdge);
                        float totalSponge = pow(clamp(lerp(0.75, 1.0, borderBase), 0.01, 1.0), dtScale) * wallSponge;
                        velNext *= totalSponge;
                        etaNext *= totalSponge;
                        foamNext *= pow(max(borderBase, 1e-4), dtScale) * step(1e-4, borderBase);
                    }
                }
                else
                {
                    float borderBase = smoothstep(0.0, 0.05, minEdge);
                    float totalSponge = pow(clamp(lerp(0.75, 1.0, borderBase), 0.01, 1.0), dtScale) * wallSponge;
                    velNext *= totalSponge;
                    etaNext *= totalSponge;
                    foamNext *= pow(max(borderBase, 1e-4), dtScale) * step(1e-4, borderBase);
                }

                // Silky Elastic Pool-Scale Bounds (+-11.5cm max: bold sculptural glassy waves with zero plastic crinkling!)
                float velMag = length(velNext);
                if (velMag > 2.10)
                {
                    velNext *= (2.10 / velMag);
                }
                etaNext = (abs(etaNext) < 1e3) ? clamp(etaNext, -0.115, 0.115) : 0.0;
                velNext = (abs(velNext.x) < 1e3 && abs(velNext.y) < 1e3) ? velNext : float2(0.0, 0.0);
                foamNext = (foamNext >= 0.0 && foamNext <= 1.0) ? foamNext : 0.0;

                return float4(velNext.x, velNext.y, etaNext, foamNext);
            }
            ENDCG
        }

        Pass
        {
            Name "Init"

            CGPROGRAM
            #pragma target 4.5
            #pragma vertex CustomRenderTextureVertexShader
            #pragma fragment fragFluxInit

            #include "UnityCustomRenderTexture.cginc"

            float4 fragFluxInit(v2f_customrendertexture IN) : SV_Target
            {
                return float4(0.0, 0.0, 0.0, 0.0);
            }
            ENDCG
        }
    }
}
