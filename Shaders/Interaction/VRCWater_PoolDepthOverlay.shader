Shader "VRCWater/Internal/PoolDepthOverlay"
{
    Properties
    {
        _FallbackCamPos ("Fallback Underwater Cam Pos (x, y, z, span)", Vector) = (0, -2.6, 0, 18)
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Overlay"
            "IgnoreProjector" = "True"
            "ForceNoShadowCasting" = "True"
            "RenderType" = "Transparent"
            "DisableBatching" = "True"
        }

        Cull Off
        ZWrite Off
        ZTest Always
        ColorMask A
        Blend Off

        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
            float4 _UdonVRCWater_DepthCamPos; // xyz = live underwater ortho cam pos, w = ortho span (>0 when Udon active)
            float4 _FallbackCamPos;           // xyz = edit-mode fallback underwater ortho cam pos

            struct appdata
            {
                float4 vertex : POSITION;
            };

            struct v2f
            {
                float4 pos       : SV_POSITION;
                float4 screenPos : TEXCOORD0;
            };

            v2f vert(appdata v)
            {
                v2f o;
                // Strict multi-pool-safe triple guard: render ONLY inside THIS quad's parent bottom-up ortho depth camera.
                // Quad sits at local (0, 0, 0.10) directly in front of its parent camera, so distance to parent camera is ~0.10m.
                // MainCam, VR Stereo HMD, Planar Mirrors, SceneView & other pools collapse to (0,0,0,0) -> 0 fragments!
                float3 quadCenterWS = float3(unity_ObjectToWorld[0].w, unity_ObjectToWorld[1].w, unity_ObjectToWorld[2].w);
                bool isOrtho = (unity_OrthoParams.w > 0.5);
                bool isLookingUp = (UNITY_MATRIX_V[2].y < -0.95);
                bool isOwnDepthCam = (length(_WorldSpaceCameraPos - quadCenterWS) < 0.35);

                if (!isOrtho || !isLookingUp || !isOwnDepthCam)
                {
                    o.pos = float4(0.0, 0.0, 0.0, 0.0);
                    o.screenPos = float4(0.0, 0.0, 0.0, 1.0);
                    return o;
                }

                o.pos = UnityObjectToClipPos(v.vertex);
                o.screenPos = ComputeScreenPos(o.pos);
                return o;
            }

            float4 frag(v2f i) : SV_Target
            {
                float rawDepth = SAMPLE_DEPTH_TEXTURE_PROJ(_CameraDepthTexture, UNITY_PROJ_COORD(i.screenPos));
                #if defined(UNITY_REVERSED_Z)
                    // DX11 reversed-Z: near (deepest submerged, waterY - 2.55m) = 1.0, far (exact waterY) = 0.0
                    float subNorm = saturate(rawDepth);
                #else
                    // OpenGL/GLES standard-Z: near = 0.0, far = 1.0
                    float subNorm = saturate(1.0 - rawDepth);
                #endif
                // Writes exact continuous linear submerged depth [0..1] into Alpha ONLY (RGB silhouette untouched)
                return float4(0.0, 0.0, 0.0, subNorm);
            }
            ENDCG
        }
    }
}
