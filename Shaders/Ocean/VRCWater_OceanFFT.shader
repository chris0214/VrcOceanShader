Shader "VRCWater/Internal/OceanFFT"
{
    Properties
    {
        _MainTex ("Source Texture", 2D) = "black" {}
        _OceanTwiddleTex ("Butterfly Twiddle LUT (N x log2N)", 2D) = "black" {}
        _OceanPrevFoamTex ("Previous Normal+Foam RT", 2D) = "black" {}

        _OceanN ("FFT Resolution N (128 / 256 / 512 / 1024)", Float) = 256.0
        _OceanPatchSize ("Ocean Patch Size (m)", Float) = 53.0
        _OceanWindSpeed ("Wind Speed (m/s)", Range(2.0, 32.0)) = 14.5
        _OceanFetch ("Wind Fetch (m)", Float) = 68000.0
        _OceanGamma ("JONSWAP Peak Gamma", Range(1.0, 7.0)) = 3.3
        _OceanDepthTMA ("TMA Ocean Water Depth (m)", Range(2.0, 500.0)) = 80.0
        _OceanSwellCoherence ("Horvath Swell Directional Coherence", Range(0.0, 1.0)) = 0.38
        _OceanWindAngle ("Wind Angle (deg)", Range(0.0, 360.0)) = 222.0
        _OceanDirectionality ("Wind Directionality", Range(0.0, 1.0)) = 0.84
        _OceanSpreadExp ("Directional Spread Exponent", Range(1.0, 6.0)) = 2.0
        _OceanAmplitude ("Spectrum Amplitude Scale", Range(0.0, 3.0)) = 1.0
        _OceanSuppression ("Short-Wave Suppression (m)", Range(0.0, 0.5)) = 0.035
        _OceanWaveSpeed ("Wave Dispersion Speed", Range(0.0, 3.0)) = 1.0
        _OceanChoppiness ("Horizontal Choppiness", Range(0.0, 2.5)) = 1.65

        // Dual-Cascade spectral band-splitting + Cross-Swell secondary swell train
        _OceanCascadeMinK ("Cascade Min Wavenumber Cutoff (rad/m)", Float) = 0.0
        _OceanCascadeMaxK ("Cascade Max Wavenumber Cutoff (rad/m)", Float) = 1000.0
        _OceanCrossSwellStrength ("Secondary Cross-Swell Strength", Range(0.0, 1.0)) = 0.24
        _OceanCrossSwellAngle ("Secondary Cross-Swell Angle (deg)", Range(0.0, 360.0)) = 158.0
        _OceanSeedOffset ("Cascade Random Phase Seed Offset", Float) = 0.0

        _OceanSimTime ("Simulation Time (s)", Float) = 0.0
        _OceanDeltaTime ("Frame DeltaTime (s)", Float) = 0.01667
        _FFTStage ("Butterfly Stage Index (0..log2N-1)", Float) = 0.0

        _OceanFoamThreshold ("Jacobian Whitecap Threshold", Range(-0.5, 1.5)) = 0.74
        _OceanFoamDecay ("Whitecap Persistence (per 60Hz)", Range(0.80, 0.998)) = 0.968
        _OceanFoamGamma ("Whitecap Contrast Gamma", Range(0.4, 3.0)) = 1.15
    }

    CGINCLUDE
    #include "UnityCG.cginc"

    struct appdata_fft
    {
        float4 vertex : POSITION;
        float2 uv     : TEXCOORD0;
    };

    struct v2f_fft
    {
        float4 pos : SV_POSITION;
        float2 uv  : TEXCOORD0;
    };

    v2f_fft vertFFT(appdata_fft v)
    {
        v2f_fft o;
        UNITY_INITIALIZE_OUTPUT(v2f_fft, o);
        o.pos = UnityObjectToClipPos(v.vertex);
        o.uv = v.uv;
        return o;
    }

    sampler2D _MainTex;
    sampler2D _OceanTwiddleTex;
    sampler2D _OceanPrevFoamTex;

    float _OceanN;
    float _OceanPatchSize;
    float _OceanWindSpeed;
    float _OceanFetch;
    float _OceanGamma;
    float _OceanDepthTMA;
    float _OceanSwellCoherence;
    float _OceanWindAngle;
    float _OceanDirectionality;
    float _OceanSpreadExp;
    float _OceanAmplitude;
    float _OceanSuppression;
    float _OceanWaveSpeed;
    float _OceanChoppiness;

    float _OceanCascadeMinK;
    float _OceanCascadeMaxK;
    float _OceanCrossSwellStrength;
    float _OceanCrossSwellAngle;
    float _OceanSeedOffset;

    float _OceanSimTime;
    float _OceanDeltaTime;
    float _FFTStage;

    float _OceanFoamThreshold;
    float _OceanFoamDecay;
    float _OceanFoamGamma;

    static const float VRCWATER_TWO_PI = 6.28318530718;
    static const float VRCWATER_GRAVITY = 9.81;

    // Deterministic integer-lattice hash -> [0, 1] for Box-Muller complex Gaussian H0(k)
    float2 OceanHash22(float2 p)
    {
        float3 p3 = frac(float3(p.xyx) * float3(0.1031, 0.1030, 0.0973));
        p3 += dot(p3, p3.yzx + 33.33);
        return frac((p3.xx + p3.yz) * p3.zy);
    }

    float2 OceanComplexMul(float2 a, float2 b)
    {
        return float2(a.x * b.x - a.y * b.y, a.x * b.y + a.y * b.x);
    }

    // Energy-conserving smooth spectral band-pass mask across 3 Live Cascades (A=Macro Swell, B=Wind Chop, C=Live Short Waves)
    // Guarantees E_A(k) + E_B(k) + E_C(k) == 1.0 across every wavenumber (zero double-counting, zero spectral gap!)
    float EvaluateCascadeBandEnergy(float kLen)
    {
        float keep = 1.0;
        if (_OceanCascadeMinK > 1e-4)
        {
            keep *= smoothstep(_OceanCascadeMinK * 0.78, _OceanCascadeMinK * 1.22, kLen);
        }
        if (_OceanCascadeMaxK < 500.0)
        {
            keep *= (1.0 - smoothstep(_OceanCascadeMaxK * 0.78, _OceanCascadeMaxK * 1.22, kLen));
        }
        return keep;
    }

    // Finite-depth gravity wave dispersion relation: omega(k, h) = sqrt(g * k * tanh(k * h)) + exact dOmega/dk Jacobian
    float EvaluateOceanDispersion(float kLen, float depthM, out float dOmegaDk)
    {
        float kh = min(kLen * max(depthM, 2.0), 18.0);
        float th = tanh(kh);
        float omega = sqrt(max(VRCWATER_GRAVITY * kLen * th, 1e-8));
        float sech2 = max(1.0 - th * th, 0.0);
        dOmegaDk = VRCWATER_GRAVITY * (th + kh * sech2) / (2.0 * max(omega, 1e-4));
        return omega;
    }

    // Kitaigorodskii / Bouws TMA shallow-water depth attenuation Phi(omega, h) (C1-smooth across wh = 1, 2)
    float EvaluateTmaDepthFactor(float omega, float depthM)
    {
        float wh = omega * sqrt(max(depthM, 2.0) / VRCWATER_GRAVITY);
        if (wh <= 1.0)
        {
            return 0.5 * wh * wh;
        }
        if (wh < 2.0)
        {
            float d = 2.0 - wh;
            return 1.0 - 0.5 * d * d;
        }
        return 1.0;
    }

    // Evaluates TMA-modified JONSWAP directional amplitude sqrt(S(k)) with Hasselmann (1980) / Horvath (2015)
    // frequency-dependent directional spreading + Swell coherence + optional Cross-Swell train (clean-room MIT).
    float EvaluateJonswapSqrtP(float2 k, float dk)
    {
        float kLen = length(k);
        if (kLen < 1e-4)
        {
            return 0.0;
        }

        float bandEnergy = EvaluateCascadeBandEnergy(kLen);
        if (bandEnergy <= 1e-5)
        {
            return 0.0;
        }

        float wind = max(_OceanWindSpeed, 1.5);
        float fetch = max(_OceanFetch, 1000.0);
        float depthM = (_OceanDepthTMA > 0.5) ? clamp(_OceanDepthTMA, 2.0, 500.0) : 80.0;

        float alphaJ = 0.076 * pow((wind * wind) / (fetch * VRCWATER_GRAVITY), 0.22);
        float omegaP = 22.0 * pow((VRCWATER_GRAVITY * VRCWATER_GRAVITY) / (wind * fetch), 0.3333333);

        float dOmegaDk;
        float omega = EvaluateOceanDispersion(kLen, depthM, dOmegaDk);
        float omega2 = omega * omega;
        float omega5 = omega2 * omega2 * omega;

        float ratio = omegaP / max(omega, 1e-4);
        float ratio2 = ratio * ratio;
        float expTerm = exp(-1.25 * ratio2 * ratio2);

        float sigma = (omega <= omegaP) ? 0.07 : 0.09;
        float delta = (omega - omegaP) / max(sigma * omegaP, 1e-4);
        float gammaFac = pow(max(_OceanGamma, 1.0001), exp(-0.5 * delta * delta));

        // TMA shallow-water attenuation (Phi == 1.0 in deep ocean; smoothly trims long waves on shallow shelves!)
        float tmaPhi = EvaluateTmaDepthFactor(omega, depthM);
        float sOmega = (alphaJ * VRCWATER_GRAVITY * VRCWATER_GRAVITY / max(omega5, 1e-10)) * expTerm * gammaFac * tmaPhi;
        float spectrum2D = sOmega * dOmegaDk / (VRCWATER_TWO_PI * kLen) * (dk * dk);

        float2 kHat = k / kLen;
        float rad = _OceanWindAngle * 0.01745329252;
        float2 windDir = float2(cos(rad), sin(rad));
        float kDotW = dot(kHat, windDir);

        // Hasselmann (1980) / Horvath (2015) frequency-dependent directional spreading + Swell elongation:
        // Long spectral-peak swells stay tightly aligned in majestic wave groups while short high-k chop spreads wide!
        float rOmega = omega / max(omegaP, 1e-4);
        float sBase;
        if (rOmega <= 1.0)
        {
            sBase = max(6.97 * pow(max(rOmega, 0.05), 4.06), 1.15);
        }
        else
        {
            float windAge = clamp((wind * omegaP) / VRCWATER_GRAVITY, 0.5, 3.5);
            float decayExp = clamp(-2.33 - 1.45 * (windAge - 1.17), -4.0, -1.2);
            sBase = max(9.77 * pow(rOmega, decayExp), 0.75);
        }
        float swellC = saturate(_OceanSwellCoherence);
        float sSwell = 16.0 * tanh(omegaP / max(omega, 1e-4)) * (swellC * swellC);
        float spreadScale = clamp(_OceanSpreadExp, 1.0, 6.0) * 0.5;
        float sEff = clamp(sBase * spreadScale + sSwell, 0.75, 28.0);

        // Energy-conserving Wallis-Stirling normalized cos^(2s)(theta/2) distribution (integrates to 1 over [-pi, pi])
        float halfCos2 = saturate(0.5 * (1.0 + kDotW));
        float normQ = sqrt(3.14159265 * (sEff + 0.273));
        float dirSpread = normQ * pow(max(halfCos2, 1e-5), sEff);
        float dirMask = saturate(_OceanDirectionality);
        float upwindMin = lerp(1.0, lerp(0.18, 0.52, 1.0 / (1.0 + sEff * 0.25)), dirMask);
        float upwindAtten = lerp(upwindMin, 1.0, smoothstep(-0.35, 0.20, kDotW));
        float spread = lerp(1.0, dirSpread * upwindAtten, dirMask);

        // Optional distant-storm Cross-Swell train (concentrated in long swell wavelengths, realistic intersecting ocean seas!)
        if (_OceanCrossSwellStrength > 1e-3)
        {
            float crossRad = _OceanCrossSwellAngle * 0.01745329252;
            float2 crossDir = float2(cos(crossRad), sin(crossRad));
            float kDotC = dot(kHat, crossDir);
            float crossBand = 1.0 - smoothstep(0.14, 0.48, kLen);
            float crossSpread = pow(max(kDotC, 0.0), 4.0) * 3.2 * crossBand;
            float cStr = saturate(_OceanCrossSwellStrength);
            spread = lerp(spread, spread * 0.84 + crossSpread * 1.15, cStr);
        }

        float supp = max(_OceanSuppression, 0.0);
        float damp = exp(-0.5 * kLen * kLen * supp * supp);

        return sqrt(max(spectrum2D * spread * bandEnergy, 0.0)) * _OceanAmplitude * damp;
    }

    // Evaluates complex Gaussian H0 at signed integer lattice coordinate n
    float2 EvaluateH0AtMode(float2 n, float halfN, float dk)
    {
        // Zero DC and Nyquist borders so packed Dx + i*Dz stays 100% Hermitian-exact!
        if ((abs(n.x) < 0.5 && abs(n.y) < 0.5) || abs(n.x) >= (halfN - 0.5) || abs(n.y) >= (halfN - 0.5))
        {
            return float2(0.0, 0.0);
        }

        float2 k = n * dk;
        float sqrtP = EvaluateJonswapSqrtP(k, dk);
        if (sqrtP <= 1e-8)
        {
            return float2(0.0, 0.0);
        }

        float2 rnd = OceanHash22(n + float2(137.0 + _OceanSeedOffset * 53.0, 293.0 + _OceanSeedOffset * 97.0));
        float u1 = max(rnd.x, 1e-6);
        float u2 = rnd.y;
        float mag = sqrt(-2.0 * log(u1)) * (sqrtP * 0.70710678);
        float ang = u2 * VRCWATER_TWO_PI;
        return float2(cos(ang), sin(ang)) * mag;
    }
    ENDCG

    SubShader
    {
        Lighting Off
        Cull Off
        ZWrite Off
        ZTest Always
        Blend One Zero

        // =====================================================================
        // Pass 0: JONSWAP H0 Initial Spectrum (RG = h0(k), BA = h0(-k))
        // Recomputed ONLY on startup or wind/fetch/patch/cross-swell change!
        // =====================================================================
        Pass
        {
            Name "JONSWAP_H0"
            CGPROGRAM
            #pragma target 4.5
            #pragma vertex vertFFT
            #pragma fragment fragH0

            float4 fragH0(v2f_fft i) : SV_Target
            {
                float N = max(_OceanN, 16.0);
                float halfN = N * 0.5;
                float2 pix = floor(i.uv * N);
                float2 n = float2(
                    (pix.x < halfN) ? pix.x : (pix.x - N),
                    (pix.y < halfN) ? pix.y : (pix.y - N));

                float dk = VRCWATER_TWO_PI / max(_OceanPatchSize, 2.0);
                float2 h0Pos = EvaluateH0AtMode( n, halfN, dk);
                float2 h0Neg = EvaluateH0AtMode(-n, halfN, dk);
                return float4(h0Pos.x, h0Pos.y, h0Neg.x, h0Neg.y);
            }
            ENDCG
        }

        // =====================================================================
        // Pass 1: Dispersion Time Evolution + Complex-Packed Horizontal Chop
        // Reads H0 (_MainTex) -> Outputs RG = h(k,t), BA = Dx(k,t) + i*Dz(k,t)
        // Packs ALL 3 displacement axes into ONE single butterfly ping-pong pair!
        // =====================================================================
        Pass
        {
            Name "TimeEvolve"
            CGPROGRAM
            #pragma target 4.5
            #pragma vertex vertFFT
            #pragma fragment fragTimeEvolve

            float4 fragTimeEvolve(v2f_fft i) : SV_Target
            {
                float N = max(_OceanN, 16.0);
                float halfN = N * 0.5;
                float2 pix = floor(i.uv * N);
                float2 n = float2(
                    (pix.x < halfN) ? pix.x : (pix.x - N),
                    (pix.y < halfN) ? pix.y : (pix.y - N));

                float dk = VRCWATER_TWO_PI / max(_OceanPatchSize, 2.0);
                float2 k = n * dk;
                float kLen = length(k);

                if (kLen < 1e-4 || abs(n.x) >= (halfN - 0.5) || abs(n.y) >= (halfN - 0.5))
                {
                    return float4(0.0, 0.0, 0.0, 0.0);
                }

                float4 h0 = tex2Dlod(_MainTex, float4(i.uv, 0.0, 0.0));
                float depthM = (_OceanDepthTMA > 0.5) ? clamp(_OceanDepthTMA, 2.0, 500.0) : 80.0;
                float unusedDOmega;
                float omega = EvaluateOceanDispersion(kLen, depthM, unusedDOmega);
                float wt = omega * _OceanSimTime * _OceanWaveSpeed;
                float s, c;
                sincos(wt, s, c);

                // h(k,t) = h0(k)*exp(-iwt) + conj(h0(-k))*exp(+iwt)
                // Paired with +i Butterfly IFFT (sum h_hat * exp(+i k.x)) -> cos(k.x - wt),
                // propagating strictly downwind (+windDir) 1:1 with Gerstner swells & coastal surf!
                float2 hPos = OceanComplexMul(h0.xy, float2(c, -s));
                float2 hNeg = OceanComplexMul(float2(h0.z, -h0.w), float2(c, s));
                float2 ht = hPos + hNeg;

                // Dx_hat = -i*(kx/k)*ht, Dz_hat = -i*(kz/k)*ht
                // Packed complex = Dx_hat + i*Dz_hat = ((kz - i*kx) / k) * ht
                float invK = 1.0 / kLen;
                float2 chopFactor = float2(k.y * invK, -k.x * invK);
                float2 dPacked = OceanComplexMul(chopFactor, ht);

                return float4(ht.x, ht.y, dPacked.x, dPacked.y);
            }
            ENDCG
        }

        // =====================================================================
        // Pass 2: Horizontal Radix-2 Cooley-Tukey DIT Butterfly (Rows, log2N stages)
        // =====================================================================
        Pass
        {
            Name "ButterflyH"
            CGPROGRAM
            #pragma target 4.5
            #pragma vertex vertFFT
            #pragma fragment fragButterflyH

            float4 fragButterflyH(v2f_fft i) : SV_Target
            {
                float N = max(_OceanN, 16.0);
                float invN = 1.0 / N;
                float px = floor(i.uv.x * N);
                float stages = max(round(log2(N)), 1.0);
                float lutV = (_FFTStage + 0.5) / stages;
                float4 tw = tex2Dlod(_OceanTwiddleTex, float4((px + 0.5) * invN, lutV, 0.0, 0.0));

                float2 uvEven = float2((tw.z + 0.5) * invN, i.uv.y);
                float2 uvOdd  = float2((tw.w + 0.5) * invN, i.uv.y);

                float4 a = tex2Dlod(_MainTex, float4(uvEven, 0.0, 0.0));
                float4 b = tex2Dlod(_MainTex, float4(uvOdd,  0.0, 0.0));

                float2 hOut = a.xy + OceanComplexMul(tw.xy, b.xy);
                float2 dOut = a.zw + OceanComplexMul(tw.xy, b.zw);
                return float4(hOut.x, hOut.y, dOut.x, dOut.y);
            }
            ENDCG
        }

        // =====================================================================
        // Pass 3: Vertical Radix-2 Cooley-Tukey DIT Butterfly (Columns, log2N stages)
        // =====================================================================
        Pass
        {
            Name "ButterflyV"
            CGPROGRAM
            #pragma target 4.5
            #pragma vertex vertFFT
            #pragma fragment fragButterflyV

            float4 fragButterflyV(v2f_fft i) : SV_Target
            {
                float N = max(_OceanN, 16.0);
                float invN = 1.0 / N;
                float py = floor(i.uv.y * N);
                float stages = max(round(log2(N)), 1.0);
                float lutV = (_FFTStage + 0.5) / stages;
                float4 tw = tex2Dlod(_OceanTwiddleTex, float4((py + 0.5) * invN, lutV, 0.0, 0.0));

                float2 uvEven = float2(i.uv.x, (tw.z + 0.5) * invN);
                float2 uvOdd  = float2(i.uv.x, (tw.w + 0.5) * invN);

                float4 a = tex2Dlod(_MainTex, float4(uvEven, 0.0, 0.0));
                float4 b = tex2Dlod(_MainTex, float4(uvOdd,  0.0, 0.0));

                float2 hOut = a.xy + OceanComplexMul(tw.xy, b.xy);
                float2 dOut = a.zw + OceanComplexMul(tw.xy, b.zw);
                return float4(hOut.x, hOut.y, dOut.x, dOut.y);
            }
            ENDCG
        }

        // =====================================================================
        // Pass 4: Pack 3D World-Meter Displacement (R = -L*Dx, G = H, B = -L*Dz)
        // Negative choppiness pinches wave crests sharply and widens troughs!
        // =====================================================================
        Pass
        {
            Name "PackDisplacement"
            CGPROGRAM
            #pragma target 4.5
            #pragma vertex vertFFT
            #pragma fragment fragPackDisp

            float4 fragPackDisp(v2f_fft i) : SV_Target
            {
                float4 sp = tex2Dlod(_MainTex, float4(i.uv, 0.0, 0.0));
                float chop = _OceanChoppiness;
                float dx = (abs(sp.z) < 1e3) ? (-chop * sp.z) : 0.0;
                float dy = (abs(sp.x) < 1e3) ? sp.x : 0.0;
                float dz = (abs(sp.w) < 1e3) ? (-chop * sp.w) : 0.0;
                return float4(dx, dy, dz, 1.0);
            }
            ENDCG
        }

        // =====================================================================
        // Pass 5: Exact Displaced-Grid Normal + Temporal Jacobian Whitecap Foam
        // Reads _MainTex (RT_OceanDisp) & _OceanPrevFoamTex (Ping-Pong Foam)
        // Outputs RG = normalWS.xz, B = Jacobian J, A = persistent whitecap foam
        // =====================================================================
        Pass
        {
            Name "NormalAndJacobianFoam"
            CGPROGRAM
            #pragma target 4.5
            #pragma vertex vertFFT
            #pragma fragment fragNormalFoam

            float4 fragNormalFoam(v2f_fft i) : SV_Target
            {
                float N = max(_OceanN, 16.0);
                float texel = 1.0 / N;
                float patchSafe = max(_OceanPatchSize, 2.0);
                float inv2dx = 1.0 / (2.0 * texel * patchSafe);

                float3 dC = tex2Dlod(_MainTex, float4(i.uv, 0.0, 0.0)).rgb;
                float3 dR = tex2Dlod(_MainTex, float4(frac(i.uv + float2( texel, 0.0)), 0.0, 0.0)).rgb;
                float3 dL = tex2Dlod(_MainTex, float4(frac(i.uv + float2(-texel, 0.0)), 0.0, 0.0)).rgb;
                float3 dU = tex2Dlod(_MainTex, float4(frac(i.uv + float2(0.0,  texel)), 0.0, 0.0)).rgb;
                float3 dD = tex2Dlod(_MainTex, float4(frac(i.uv + float2(0.0, -texel)), 0.0, 0.0)).rgb;

                // Sharp 1-texel displaced-grid tangent frame for crisp wave-facet normals
                float3 dPdx = (dR - dL) * inv2dx;
                float3 dPdz = (dU - dD) * inv2dx;

                float3 Tx = float3(1.0 + dPdx.x, dPdx.y, dPdx.z);
                float3 Tz = float3(dPdz.x, dPdz.y, 1.0 + dPdz.z);
                float3 rawCross = cross(Tz, Tx);
                float crossLenSq = dot(rawCross, rawCross);
                float3 nrm = (crossLenSq > 1e-8) ? (rawCross * rsqrt(crossLenSq)) : float3(0.0, 1.0, 0.0);
                if (nrm.y < 0.08)
                {
                    nrm = normalize(float3(nrm.x, 0.08, nrm.z));
                }

                // Resolution-invariant physical Jacobian stencil (min 1/256 patch = ~18cm even at 1024^2!) + FoamChoppinessLimiter + Patch-Scaled Crest Gate:
                // Scales crest elevation gate with patchSize so Cascade C (9.3m short waves) nucleates lively crisp whitecaps while deep troughs stay clean!
                float tex2 = max(texel * 2.0, 0.00390625);
                float inv4dx = 1.0 / (2.0 * tex2 * patchSafe);
                float2 dR2 = tex2Dlod(_MainTex, float4(frac(i.uv + float2( tex2, 0.0)), 0.0, 0.0)).rb;
                float2 dL2 = tex2Dlod(_MainTex, float4(frac(i.uv + float2(-tex2, 0.0)), 0.0, 0.0)).rb;
                float2 dU2 = tex2Dlod(_MainTex, float4(frac(i.uv + float2(0.0,  tex2)), 0.0, 0.0)).rb;
                float2 dD2 = tex2Dlod(_MainTex, float4(frac(i.uv + float2(0.0, -tex2)), 0.0, 0.0)).rb;

                float chopLimit = min(1.0, 1.40 / max(_OceanChoppiness, 0.1));
                float2 jDx = (dR2 - dL2) * (inv4dx * chopLimit);
                float2 jDz = (dU2 - dD2) * (inv4dx * chopLimit);
                float J = (1.0 + jDx.x) * (1.0 + jDz.y) - (jDz.x * jDx.y);

                float crestSpan = clamp(patchSafe * 0.0035, 0.03, 0.45);
                float crestGate = smoothstep(-crestSpan * 0.15, crestSpan, dC.y);
                float foamRaw = saturate((_OceanFoamThreshold - J) / 0.36);
                float foamNow = (foamRaw > 1e-5) ? (pow(foamRaw, max(_OceanFoamGamma, 0.50)) * crestGate) : 0.0;

                // Gently advect decaying whitecap persistence trails downwind (+windDir) for authentic wind-streaked foam!
                float wRad = _OceanWindAngle * 0.01745329252;
                float2 wDir = float2(cos(wRad), sin(wRad));
                float dtSafe = clamp(_OceanDeltaTime, 0.001, 0.10);
                float2 prevUV = frac(i.uv - wDir * (max(_OceanWindSpeed, 1.5) * 0.035 * dtSafe / patchSafe));
                float4 prevSample = tex2Dlod(_OceanPrevFoamTex, float4(prevUV, 0.0, 0.0));
                // Reject uninitialized/reimported DX11 cleared (0,0,0,1) RT where B==0, A==1
                float prevFoam = prevSample.a * step(0.05, prevSample.b);
                float dtScale = dtSafe / 0.0166667;
                float decay = (_OceanFoamDecay > 0.01) ? pow(clamp(_OceanFoamDecay, 0.80, 0.998), dtScale) : 0.0;
                float foam = saturate(max(foamNow, prevFoam * decay));

                // Pack crest height into B strictly >= 0.12 (eliminates 3 fragment DispTex samplers & enables hex-bombed crestSSS!)
                // Any uninitialized/reimported DX11 RT cleared to (0,0,0,1) [B==0] is STILL immediately masked to 0!
                float packedCrestH = clamp(dC.y * 0.45 + 0.50, 0.12, 1.0);
                return float4(nrm.x, nrm.z, packedCrestH, foam);
            }
            ENDCG
        }
    }
}
