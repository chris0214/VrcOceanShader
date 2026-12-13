Shader "VRCWater/UnderwaterBubble"
{
    Properties
    {
        _LiquidTint ("Bubble Rim Tint", Color) = (0.86, 0.96, 1.0, 1.0)
        _FoamRimColor ("Aerated Rim Highlight", Color) = (0.96, 0.99, 1.0, 1.0)
        _FoamRimAmount ("Bubble Rim Opacity Boost", Range(0.0, 1.0)) = 0.34
        _SunGlintIntensity ("Sun Specular Sparkle", Range(0.0, 4.0)) = 1.85
        _SoftParticlesFactor ("Soft Particle Depth Fade (1/m)", Range(0.5, 12.0)) = 4.5
        _WaterLevel ("Fallback Water Level Y", Float) = 0.0
    }

    SubShader
    {
        Tags
        {
            // Renders AFTER VRCWater/Surface (2996) & UnderwaterOverlay (3020) WITHOUT any GrabPass,
            // so bubbles remain crisp & visible underwater in front of both TIR waves (Stencil==64) and deep abyss (Stencil==0),
            // while hardware ZTest LEqual occludes against walls/props and surface clip keeps bubbles strictly submerged!
            "Queue" = "Transparent+22"
            "IgnoreProjector" = "True"
            "RenderType" = "Transparent"
            "PreviewType" = "Plane"
            "ForceNoShadowCasting" = "True"
        }

        Cull Off
        Lighting Off
        ZWrite Off
        ZTest LEqual
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            Name "UNDERWATER_BUBBLE_FORWARD"
            Tags { "LightMode" = "ForwardBase" }

            CGPROGRAM
            #pragma target 4.5
            #pragma vertex vertBubble
            #pragma fragment fragBubble
            #pragma multi_compile_fwdbase
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "../Core/VRCWater_Common.cginc"
            #include "../Core/VRCWater_Optics.cginc"

            half4 _LiquidTint;
            half4 _FoamRimColor;
            float _FoamRimAmount;
            float _SunGlintIntensity;
            float _SoftParticlesFactor;
            float _WaterLevel;
            float _UdonVRCWater_WaterLevel;

            struct appdataBubble
            {
                float4 vertex : POSITION;
                half4 color   : COLOR;
                float4 uv     : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2fBubble
            {
                float4 pos       : SV_POSITION;
                half4 color      : COLOR;
                float2 uv        : TEXCOORD0;
                float3 worldPos  : TEXCOORD1;
                float4 screenPos : TEXCOORD2;
                float  eyeDepth  : TEXCOORD3;
                float3 camRight  : TEXCOORD4;
                float3 camUp     : TEXCOORD5;
                UNITY_FOG_COORDS(6)
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2fBubble vertBubble(appdataBubble v)
            {
                v2fBubble o;
                UNITY_INITIALIZE_OUTPUT(v2fBubble, o);
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_TRANSFER_INSTANCE_ID(v, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                float3 wp = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.color = v.color;
                o.uv = v.uv.xy;
                o.worldPos = wp;
                o.screenPos = ComputeNonStereoScreenPos(o.pos);
                o.eyeDepth = -UnityObjectToViewPos(v.vertex).z;
                o.camRight = UNITY_MATRIX_V[0].xyz;
                o.camUp = UNITY_MATRIX_V[1].xyz;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            half4 fragBubble(v2fBubble i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                float2 p = i.uv * 2.0 - 1.0;
                float r2 = dot(p, p);
                if (r2 > 1.0)
                {
                    discard;
                }

                float waterTop = (abs(_UdonVRCWater_WaterLevel) > 1e-5) ? _UdonVRCWater_WaterLevel : _WaterLevel;
                float submergeDepth = waterTop - i.worldPos.y;
                if (submergeDepth < 0.015)
                {
                    discard;
                }
                float surfaceRoofFade = smoothstep(0.015, 0.12, submergeDepth);

                float r = sqrt(r2);
                float lifeAlpha = saturate(i.color.a);
                float2 baseScreenUV = i.screenPos.xy / max(i.screenPos.w, 1e-5);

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
                float3 ambient = max(float3(0.08, 0.14, 0.20), ShadeSH9(half4(0.0, 1.0, 0.0, 1.0)));

                float zBub = sqrt(max(1.0 - r2, 0.0));
                float3 nVS = float3(p.x, p.y, zBub);
                float3 bubbleNormalWS = normalize(i.camRight * nVS.x + i.camUp * nVS.y + V * nVS.z);

                // Inverted air-in-water bubble TIR rim (thin hollow center, bright silver-aqua TIR shell + dual glint)
                float rim = pow(saturate(r), 2.1);
                float edgeFeather = 1.0 - smoothstep(0.86, 1.0, r);
                float shapeAlpha = edgeFeather * saturate(0.14 + rim * (0.72 + _FoamRimAmount * 0.25)) * lifeAlpha;

                float NdotV = saturate(dot(bubbleNormalWS, V));
                float fresnel = saturate(0.06 + 0.94 * pow(1.0 - NdotV, 3.2));
                float3 reflDir = reflect(-V, bubbleNormalWS);
                float3 envRefl = VRCWater_SampleEnvironmentReflection(i.worldPos, reflDir, 0.08);
                envRefl = envRefl / (1.0 + envRefl * 0.45);

                float3 sunSpec = VRCWater_EvaluateGGXSpecular(bubbleNormalWS, V, L, sunCol, 0.06, 0.04) * _SunGlintIntensity;
                sunSpec = sunSpec / (1.0 + sunSpec * 0.28);

                float3 shellLight = ambient * 0.75 + sunCol * (0.35 + 0.45 * saturate(dot(bubbleNormalWS, L)));
                float3 rimTint = lerp(_LiquidTint.rgb, _FoamRimColor.rgb, rim * 0.65) * (shellLight / (1.0 + shellLight * 0.55));
                float3 finalRGB = lerp(rimTint, envRefl, fresnel * 0.55) + sunSpec;

                float nearCamFade = lerp(0.55, 1.0, smoothstep(0.15, 0.55, i.eyeDepth));
                float specLuma = max(sunSpec.r, max(sunSpec.g, sunSpec.b));
                bool camUnderwater = (_WorldSpaceCameraPos.y < waterTop);
                float mediumVis = camUnderwater ? exp(-0.14 * i.eyeDepth) : (exp(-0.22 * submergeDepth) * 0.68);
                if (camUnderwater)
                {
                    finalRGB = lerp(ambient * float3(0.18, 0.42, 0.55), finalRGB, exp(-0.10 * i.eyeDepth));
                }
                float finalAlpha = saturate((shapeAlpha + saturate(specLuma * 0.50) * edgeFeather * lifeAlpha) * softFade * nearCamFade * surfaceRoofFade * mediumVis);

                half4 outCol = half4(finalRGB, finalAlpha);
                if (!camUnderwater)
                {
                    UNITY_APPLY_FOG(i.fogCoord, outCol);
                }
                return outCol;
            }
            ENDCG
        }
    }
}
