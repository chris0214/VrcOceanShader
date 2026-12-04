Shader "VRCWater/CutMask"
{
    // Wave 2 Track 6: Zero-Leak Dry Air Pocket Stencil Volume (Boat Hull Cockpits, Submarine Cabins, Underwater Rooms).
    // Renders at Queue = Transparent-16 (2984) with ColorMask 0 & ZWrite Off, setting Stencil Bit 5 (Ref 32, WriteMask 32)
    // strictly on visible interior hull/cabin surfaces (verified against _CameraDepthTexture in Desktop & VR SPI!)
    // so CoastalWetSand (2988), VRCWater/Surface (2996), and VRCWater/UnderwaterOverlay (3020) hardware-reject dry interiors!
    Properties
    {
        [Enum(Box,0,PointedBoatHull,1,CylinderTunnel,2)] _CutShape ("Dry Volume Shape", Float) = 0
        _ShellMargin ("Hull Wall Depth Tolerance (m)", Range(0.01, 0.50)) = 0.08
        _BowTaper ("Boat Hull Bow Taper (+Z)", Range(0.0, 1.0)) = 0.78
        _BilgeCurve ("Boat Hull Bilge V-Floor Rise", Range(0.0, 1.0)) = 0.42
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent-16"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
            "ForceNoShadowCasting" = "True"
            "DisableBatching" = "True"
        }

        Pass
        {
            Name "CUTMASK_STENCIL_VOLUME"
            Tags { "LightMode" = "ForwardBase" }

            Cull Front
            ZWrite Off
            ZTest Always
            ColorMask 0

            Stencil
            {
                Ref 32
                WriteMask 32
                Comp Always
                Pass Replace
            }

            CGPROGRAM
            #pragma target 4.5
            #pragma vertex vertCutMask
            #pragma fragment fragCutMask
            #pragma multi_compile_instancing

            #include "UnityCG.cginc"

            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);

            float _CutShape;
            float _ShellMargin;
            float _BowTaper;
            float _BilgeCurve;

            struct appdataCut
            {
                float4 vertex : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2fCut
            {
                float4 pos          : SV_POSITION;
                float3 worldRay     : TEXCOORD0;
                float4 screenPos    : TEXCOORD1;
                float  backEyeDepth : TEXCOORD2;
                float3 camLocal     : TEXCOORD3;
                float3 fragLocal    : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2fCut vertCutMask(appdataCut v)
            {
                v2fCut o;
                UNITY_INITIALIZE_OUTPUT(v2fCut, o);
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                float3 worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.worldRay = worldPos - _WorldSpaceCameraPos;
                o.screenPos = ComputeNonStereoScreenPos(o.pos);
                o.backEyeDepth = -UnityObjectToViewPos(v.vertex).z;
                o.camLocal = mul(unity_WorldToObject, float4(_WorldSpaceCameraPos, 1.0)).xyz;
                o.fragLocal = v.vertex.xyz;
                return o;
            }

            // Local convex hull signed distance (<= 0 inside dry interior)
            float EvalCutVolumeLocalSDF(float3 p, float shapeMode)
            {
                if (shapeMode < 0.5)
                {
                    float3 q = abs(p) - 0.5;
                    return max(q.x, max(q.y, q.z));
                }
                else if (shapeMode < 1.5)
                {
                    // Pointed Boat Hull: transom at z = -0.5, tapered parabolic bow toward z = +0.5, curved V-bilge floor
                    float bowU = saturate((p.z + 0.08) / 0.58);
                    float halfW = 0.5 * lerp(1.0, max(1.0 - bowU * bowU * 0.96, 0.04), saturate(_BowTaper));
                    float xNorm = abs(p.x) / max(halfW, 0.03);
                    float floorY = -0.5 + saturate(_BilgeCurve) * (0.16 * min(xNorm * xNorm, 1.5) + 0.14 * bowU * bowU);
                    return max(max(abs(p.x) - halfW, abs(p.z) - 0.5), max(floorY - p.y, p.y - 0.5));
                }
                else
                {
                    // Horizontal Acrylic Tunnel / Submarine Cylinder along local Z
                    return max(length(p.xy) - 0.5, abs(p.z) - 0.5);
                }
            }

            half4 fragCutMask(v2fCut i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                // Ray in unit-cube local space: p(tau) = camLocal + tau * rd, with tau = 0 at eye and tau = 1 at back-face
                float3 rd = i.fragLocal - i.camLocal;
                float3 safeSign = float3(rd.x >= 0.0 ? 1.0 : -1.0, rd.y >= 0.0 ? 1.0 : -1.0, rd.z >= 0.0 ? 1.0 : -1.0);
                float3 invRd = 1.0 / (safeSign * max(abs(rd), 1e-6));

                float3 t0 = (-0.5 - i.camLocal) * invRd;
                float3 t1 = ( 0.5 - i.camLocal) * invRd;
                float3 tMin3 = min(t0, t1);
                float3 tMax3 = max(t0, t1);

                float tEnter = max(0.0, max(tMin3.x, max(tMin3.y, tMin3.z)));
                float tExit  = min(tMax3.x, min(tMax3.y, tMax3.z));
                if (tExit <= tEnter + 1e-5)
                {
                    clip(-1.0);
                }

                // Refine convex entry/exit interval for tapered BoatHull or CylinderTunnel shapes
                if (_CutShape >= 0.5)
                {
                    const int STEPS = 10;
                    float firstIn = 1e6;
                    float lastIn = -1e6;
                    float stepTau = (tExit - tEnter) / float(STEPS);

                    [unroll]
                    for (int k = 0; k <= STEPS; k++)
                    {
                        float tau = tEnter + stepTau * float(k);
                        float sdf = EvalCutVolumeLocalSDF(i.camLocal + rd * tau, _CutShape);
                        if (sdf <= 0.002)
                        {
                            firstIn = min(firstIn, tau);
                            lastIn  = max(lastIn, tau);
                        }
                    }

                    if (lastIn < firstIn)
                    {
                        clip(-1.0);
                    }
                    tEnter = max(tEnter, firstIn - stepTau * 0.75);
                    tExit  = min(tExit,  lastIn  + stepTau * 0.75);
                }

                float2 screenUV = i.screenPos.xy / max(i.screenPos.w, 1e-5);
                float rawDepth = SAMPLE_DEPTH_TEXTURE(_CameraDepthTexture, UnityStereoTransformScreenSpaceTex(screenUV));
                float sceneEyeDepth = LinearEyeDepth(rawDepth);

                float safeBackEye = max(i.backEyeDepth, 1e-4);
                float tauScene = sceneEyeDepth / safeBackEye;

                float rayWorldLen = max(length(i.worldRay), 1e-3);
                float tauMargin = clamp(_ShellMargin, 0.01, 0.50) / rayWorldLen;

                // 1. Reject if an exterior opaque surface (dock, hull exterior, wave rock) occludes the cabin entry
                // 2. Reject if the view ray exits out the open boat top or porthole into exterior ocean/sky (tauScene > tExit + margin)
                if (tauScene < (tEnter - tauMargin) || tauScene > (tExit + tauMargin))
                {
                    clip(-1.0);
                }

                return half4(0.0, 0.0, 0.0, 0.0);
            }
            ENDCG
        }
    }
    FallBack Off
}
