Shader "VRCWater/Internal/CoastBakeHeight"
{
    // Editor-only orthographic terrain & mesh scanner for VRCWaterCoastlineBaker.
    // Outputs exact world-space elevation Y in R, surface upward normal in G, and hit validity = 1.0 in A.
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        Cull Off
        ZWrite On
        ZTest LEqual
        Blend One Zero

        Pass
        {
            CGPROGRAM
            #pragma target 4.5
            #pragma vertex vertBake
            #pragma fragment fragBake
            #include "UnityCG.cginc"

            struct appdataBake
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
            };

            struct v2fBake
            {
                float4 pos      : SV_POSITION;
                float3 worldPos : TEXCOORD0;
                float3 worldNrm : TEXCOORD1;
            };

            v2fBake vertBake(appdataBake v)
            {
                v2fBake o;
                UNITY_INITIALIZE_OUTPUT(v2fBake, o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.worldNrm = UnityObjectToWorldNormal(v.normal);
                return o;
            }

            float4 fragBake(v2fBake i) : SV_Target
            {
                float3 n = normalize(i.worldNrm);
                return float4(i.worldPos.y, saturate(n.y), 0.0, 1.0);
            }
            ENDCG
        }
    }
}
