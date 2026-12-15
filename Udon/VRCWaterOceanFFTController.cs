using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace VRCWater.Udon
{
    /// <summary>
    /// Dual-Cascade Pure Pixel-Shader Real-Time JONSWAP FFT Ocean Controller for VRChat (UdonSharp / Zero Compute Shaders).
    /// - Cascade A (Macro Swell, 128x128, L_A ~ 237m, 7 stages): sweeping long open-ocean swells (<0.08ms)
    /// - Cascade B (Wind Chop, selectable 128/256/512, L_B ~ 53m, 7..9 stages): crisp breaking wind waves & Jacobian whitecaps
    /// - Energy-conserving band-split (wA^2 + wB^2 = 1) + Cross-Swell + Beaufort 0-9 smooth runtime weather morphing
    /// - Snaps BOTH the graded infinite ocean mesh AND OceanUnderwaterVolume to local player head XZ!
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class VRCWaterOceanFFTController : UdonSharpBehaviour
    {
        [Header("Cascade B (Wind Chop 128/256/512/1024) FFT & Pre-Allocated RTs")]
        public Material oceanFftMaterial;
        public Texture2D twiddleLUT;
        public RenderTexture rtH0;
        public RenderTexture rtPingA;
        public RenderTexture rtPingB;
        public RenderTexture rtDisp;
        public RenderTexture rtNormalFoamA;
        public RenderTexture rtNormalFoamB;

        [Header("Cascade A (Macro Swell 128x128, Anti-Tiling) Pre-Allocated RTs")]
        public Texture2D macroTwiddleLUT;
        public RenderTexture rtMacroH0;
        public RenderTexture rtMacroPingA;
        public RenderTexture rtMacroPingB;
        public RenderTexture rtMacroDisp;
        public RenderTexture rtMacroNormA;
        public RenderTexture rtMacroNormB;

        [Header("Cascade C (Live Short-Wave Detail 128x128, Physical Dispersion) Pre-Allocated RTs")]
        public Texture2D detailTwiddleLUT;
        public RenderTexture rtDetailH0;
        public RenderTexture rtDetailPingA;
        public RenderTexture rtDetailPingB;
        public RenderTexture rtDetailDisp;
        public RenderTexture rtDetailNormA;
        public RenderTexture rtDetailNormB;

        [Header("Infinite Ocean GridSnap, Underwater Lock & Buoyancy Coupling")]
        public Transform oceanSurfaceTransform;
        public Transform oceanUnderwaterVolumeTransform;
        public Material oceanSurfaceMaterial;
        public Material oceanUnderwaterMaterial;
        public VRCWaterZone waterZone;
        public bool followCameraXZ = true;
        [Tooltip("Must match the inner near-lens uniform step of the infinite ocean mesh (meters)")]
        public float gridSnapStep = 0.06f;
        public bool enableCenterClamp = false;
        public Vector2 clampCenterMinXZ = new Vector2(-120.0f, -120.0f);
        public Vector2 clampCenterMaxXZ = new Vector2(120.0f, 120.0f);

        [Header("3-Cascade TMA+Hasselmann Wave Spectrum Parameters")]
        public float patchSize = 53.0f;
        public float macroPatchSize = 237.0f;
        public float detailPatchSize = 9.3f;
        [Tooltip("Wavelength (m) separating Cascade A (long swell) and Cascade B (wind chop)")]
        public float cascadeSplitWavelength = 18.0f;
        [Tooltip("Wavelength (m) separating Cascade B (mid chop) and Cascade C (live short waves)")]
        public float detailSplitWavelength = 4.2f;
        [Tooltip("TMA finite ocean depth (m): 80m+ = deep open ocean, 6-20m = shallow continental shelf")]
        [Range(2.0f, 500.0f)]
        public float oceanDepth = 80.0f;
        [Tooltip("Horvath swell directional coherence (0 = chaotic wind sea, 1 = sleek long swells)")]
        [Range(0.0f, 1.0f)]
        public float swellCoherence = 0.38f;
        [Range(0, 10)]
        public int beaufortScale = 5;
        [Range(0, 7)]
        public int seaStatePresetIndex = 3;
        [Range(2.0f, 32.0f)]
        public float windSpeed = 14.5f;
        public float fetch = 68000.0f;
        [Range(1.0f, 7.0f)]
        public float gamma = 3.3f;
        [Range(0.0f, 360.0f)]
        public float windAngle = 222.0f;
        [Range(0.0f, 1.0f)]
        public float directionality = 0.84f;
        [Range(1.0f, 6.0f)]
        public float spreadExp = 2.0f;
        [Range(0.0f, 3.0f)]
        public float amplitude = 1.0f;
        [Range(0.0f, 0.5f)]
        public float suppression = 0.035f;

        [Header("Secondary Cross-Swell Train")]
        [Range(0.0f, 1.0f)]
        public float crossSwellStrength = 0.24f;
        [Range(0.0f, 360.0f)]
        public float crossSwellAngle = 158.0f;

        [Header("Dynamic Evolution & Jacobian Whitecaps")]
        [Range(0.0f, 3.0f)]
        public float waveSpeed = 1.0f;
        [Range(0.0f, 2.5f)]
        public float choppiness = 1.65f;
        [Range(-0.5f, 1.5f)]
        public float foamThreshold = 0.78f;
        [Range(0.80f, 0.998f)]
        public float foamDecay = 0.946f;
        [Range(0.4f, 3.0f)]
        public float foamGamma = 1.32f;

        [Header("Runtime Control")]
        public bool autoUpdate = true;

        private int _idGlobalDispTex;
        private int _idGlobalNormalFoamTex;
        private int _idGlobalParams;
        private int _idGlobalMacroDispTex;
        private int _idGlobalMacroNormTex;
        private int _idGlobalMacroParams;
        private int _idGlobalDetailDispTex;
        private int _idGlobalDetailNormTex;
        private int _idGlobalDetailParams;

        private int _idOceanN;
        private int _idOceanPatchSize;
        private int _idOceanTwiddleTex;
        private int _idOceanWindSpeed;
        private int _idOceanFetch;
        private int _idOceanGamma;
        private int _idOceanDepthTMA;
        private int _idOceanSwellCoherence;
        private int _idOceanWindAngle;
        private int _idOceanDirectionality;
        private int _idOceanSpreadExp;
        private int _idOceanAmplitude;
        private int _idOceanSuppression;
        private int _idOceanWaveSpeed;
        private int _idOceanChoppiness;
        private int _idOceanCascadeMinK;
        private int _idOceanCascadeMaxK;
        private int _idOceanCrossSwellStrength;
        private int _idOceanCrossSwellAngle;
        private int _idOceanSeedOffset;
        private int _idOceanSimTime;
        private int _idOceanDeltaTime;
        private int _idOceanFoamThreshold;
        private int _idOceanFoamDecay;
        private int _idOceanFoamGamma;
        private int _idFFTStage;
        private int _idOceanPrevFoamTex;
        private int _idMatSwellAmp;
        private int _idMatSwellLen;
        private int _idMatSwellSteep;
        private int _idMatSwellSpeed;
        private int _idPhaseOffset;
        private float _phaseOffset;
        private int _idMatCrestSharp;
        private int _idMatFftBlend;
        private int _idMatWhitecap;
        private int _idMatSurfInt;
        private int _idMatSurfTrough;
        private int _idMatSwashRunup;
        private int _idMatCrossStr;
        private int _idMatSlickStr;
        private int _idMatWaveLayers;
        private int _idMatWindDir;
        private int _idMatBubbleStr;

        private bool _idsInitialized;
        private bool _oceanDisabled;
        private int _idWeatherPlane;
        private bool _publishedWeatherPlane;
        private bool _h0Built;
        private bool _foamCleared;
        private bool _foamToggle;
        private bool _macroFoamCleared;
        private bool _macroFoamToggle;
        private bool _detailFoamCleared;
        private bool _detailFoamToggle;
        private int _lastSteppedFrame = -1;

        private float _lastPatchSize;
        private float _lastMacroPatchSize;
        private float _lastDetailPatchSize;
        private float _lastSplitWave;
        private float _lastDetailSplitWave;
        private float _lastOceanDepth;
        private float _lastSwellCoherence;
        private float _lastWindSpeed;
        private float _lastFetch;
        private float _lastGamma;
        private float _lastWindAngle;
        private float _lastDirectionality;
        private float _lastSpreadExp;
        private float _lastAmplitude;
        private float _lastSuppression;
        private float _lastCrossStr;
        private float _lastCrossAng;

        // Smooth Runtime Weather & Sea-State Morphing state (zero GC!)
        private bool _morphActive;
        private float _morphElapsed;
        private float _morphDuration;
        private float _morphRebuildCooldown;
        private float _mStartWind, _mTargetWind;
        private float _mStartFetch, _mTargetFetch;
        private float _mStartChop, _mTargetChop;
        private float _mStartFoamT, _mTargetFoamT;
        private float _mStartCross, _mTargetCross;
        private float _mStartCoherence, _mTargetCoherence;
        private float _mStartBubble, _mTargetBubble;
        private float _mStartSwellA, _mTargetSwellA;
        private float _mStartSwellL, _mTargetSwellL;
        private float _mStartSwellSteep, _mTargetSwellSteep;
        private float _mStartSwellSpd, _mTargetSwellSpd;
        private float _mStartSharp, _mTargetSharp;
        private float _mStartFftBlend, _mTargetFftBlend;
        private float _mStartWhitecap, _mTargetWhitecap;
        private float _mStartSurfInt, _mTargetSurfInt;
        private float _mStartSurfTrough, _mTargetSurfTrough;
        private float _mStartSwash, _mTargetSwash;
        private float _mStartSlick, _mTargetSlick;

        private void EnsurePropertyIds()
        {
            if (_idsInitialized) return;
            _idWeatherPlane = VRCShader.PropertyToID("_UdonVRCWater_WeatherPlane");
            _idGlobalDispTex = VRCShader.PropertyToID("_UdonVRCWater_OceanDispTex");
            _idGlobalNormalFoamTex = VRCShader.PropertyToID("_UdonVRCWater_OceanNormalFoamTex");
            _idGlobalParams = VRCShader.PropertyToID("_UdonVRCWater_OceanParams");
            _idGlobalMacroDispTex = VRCShader.PropertyToID("_UdonVRCWater_OceanMacroDispTex");
            _idGlobalMacroNormTex = VRCShader.PropertyToID("_UdonVRCWater_OceanMacroNormTex");
            _idGlobalMacroParams = VRCShader.PropertyToID("_UdonVRCWater_OceanMacroParams");
            _idGlobalDetailDispTex = VRCShader.PropertyToID("_UdonVRCWater_OceanDetailDispTex");
            _idGlobalDetailNormTex = VRCShader.PropertyToID("_UdonVRCWater_OceanDetailNormTex");
            _idGlobalDetailParams = VRCShader.PropertyToID("_UdonVRCWater_OceanDetailParams");

            _idOceanN = VRCShader.PropertyToID("_OceanN");
            _idOceanPatchSize = VRCShader.PropertyToID("_OceanPatchSize");
            _idOceanTwiddleTex = VRCShader.PropertyToID("_OceanTwiddleTex");
            _idOceanWindSpeed = VRCShader.PropertyToID("_OceanWindSpeed");
            _idOceanFetch = VRCShader.PropertyToID("_OceanFetch");
            _idOceanGamma = VRCShader.PropertyToID("_OceanGamma");
            _idOceanDepthTMA = VRCShader.PropertyToID("_OceanDepthTMA");
            _idOceanSwellCoherence = VRCShader.PropertyToID("_OceanSwellCoherence");
            _idOceanWindAngle = VRCShader.PropertyToID("_OceanWindAngle");
            _idOceanDirectionality = VRCShader.PropertyToID("_OceanDirectionality");
            _idOceanSpreadExp = VRCShader.PropertyToID("_OceanSpreadExp");
            _idOceanAmplitude = VRCShader.PropertyToID("_OceanAmplitude");
            _idOceanSuppression = VRCShader.PropertyToID("_OceanSuppression");
            _idOceanWaveSpeed = VRCShader.PropertyToID("_OceanWaveSpeed");
            _idOceanChoppiness = VRCShader.PropertyToID("_OceanChoppiness");
            _idOceanCascadeMinK = VRCShader.PropertyToID("_OceanCascadeMinK");
            _idOceanCascadeMaxK = VRCShader.PropertyToID("_OceanCascadeMaxK");
            _idOceanCrossSwellStrength = VRCShader.PropertyToID("_OceanCrossSwellStrength");
            _idOceanCrossSwellAngle = VRCShader.PropertyToID("_OceanCrossSwellAngle");
            _idOceanSeedOffset = VRCShader.PropertyToID("_OceanSeedOffset");
            _idOceanSimTime = VRCShader.PropertyToID("_OceanSimTime");
            _idOceanDeltaTime = VRCShader.PropertyToID("_OceanDeltaTime");
            _idOceanFoamThreshold = VRCShader.PropertyToID("_OceanFoamThreshold");
            _idOceanFoamDecay = VRCShader.PropertyToID("_OceanFoamDecay");
            _idOceanFoamGamma = VRCShader.PropertyToID("_OceanFoamGamma");
            _idFFTStage = VRCShader.PropertyToID("_FFTStage");
            _idOceanPrevFoamTex = VRCShader.PropertyToID("_OceanPrevFoamTex");
            _idMatSwellAmp = VRCShader.PropertyToID("_OceanSwellAmplitude");
            _idMatSwellLen = VRCShader.PropertyToID("_OceanSwellLength");
            _idMatSwellSteep = VRCShader.PropertyToID("_OceanSwellSteepness");
            _idPhaseOffset = VRCShader.PropertyToID("_OceanPhaseOffset");
            _idMatSwellSpeed = VRCShader.PropertyToID("_OceanSwellSpeed");
            _idMatCrestSharp = VRCShader.PropertyToID("_OceanCrestSharpness");
            _idMatFftBlend = VRCShader.PropertyToID("_OceanFFTBlend");
            _idMatWhitecap = VRCShader.PropertyToID("_OceanWhitecapIntensity");
            _idMatSurfInt = VRCShader.PropertyToID("_OceanSurfIntensity");
            _idMatSurfTrough = VRCShader.PropertyToID("_OceanSurfTroughDepth");
            _idMatSwashRunup = VRCShader.PropertyToID("_OceanSwashRunup");
            _idMatCrossStr = VRCShader.PropertyToID("_OceanCrossSwellStrength");
            _idMatSlickStr = VRCShader.PropertyToID("_OceanSlickStrength");
            _idMatWaveLayers = VRCShader.PropertyToID("_OceanWaveLayers");
            _idMatWindDir = VRCShader.PropertyToID("_OceanWindDirection");
            _idMatBubbleStr = VRCShader.PropertyToID("_OceanBubbleStrength");
            _idsInitialized = true;
        }

        private void EnsureLegacyDefaults()
        {
            if (oceanDepth <= 0.5f)
            {
                oceanDepth = 80.0f;
                swellCoherence = 0.38f;
            }
            if (detailPatchSize <= 1.0f)
            {
                detailPatchSize = 9.3f;
            }
            if (detailSplitWavelength <= 0.5f)
            {
                detailSplitWavelength = 4.2f;
            }
        }

        private void ReconcileInitialZoneAndMaterial()
        {
            if (oceanSurfaceMaterial == null) return;
            if (waterZone != null)
            {
                if (oceanSurfaceMaterial.HasProperty(_idMatWaveLayers))
                {
                    int matLayers = Mathf.RoundToInt(oceanSurfaceMaterial.GetFloat(_idMatWaveLayers));
                    if (matLayers >= 2) waterZone.oceanWaveLayers = Mathf.Clamp(matLayers, 2, 16);
                }
                if (oceanSurfaceMaterial.HasProperty(_idMatSwellAmp))
                    waterZone.oceanSwellAmplitude = oceanSurfaceMaterial.GetFloat(_idMatSwellAmp);
                if (oceanSurfaceMaterial.HasProperty(_idMatSwellLen))
                    waterZone.oceanSwellLength = oceanSurfaceMaterial.GetFloat(_idMatSwellLen);
                if (oceanSurfaceMaterial.HasProperty(_idMatSwellSteep))
                    waterZone.oceanSwellSteepness = oceanSurfaceMaterial.GetFloat(_idMatSwellSteep);
                if (oceanSurfaceMaterial.HasProperty(_idMatSwellSpeed))
                    waterZone.oceanSwellSpeed = oceanSurfaceMaterial.GetFloat(_idMatSwellSpeed);
                if (oceanSurfaceMaterial.HasProperty(_idMatCrestSharp))
                    waterZone.oceanCrestSharpness = oceanSurfaceMaterial.GetFloat(_idMatCrestSharp);
                waterZone.oceanWindDirection = windAngle;
            }
            SyncWindAngleToTargets();
        }

        private void SyncWindAngleToTargets()
        {
            if (waterZone != null)
            {
                waterZone.oceanWindDirection = windAngle;
            }
            if (oceanSurfaceMaterial != null && oceanSurfaceMaterial.HasProperty(_idMatWindDir))
            {
                oceanSurfaceMaterial.SetFloat(_idMatWindDir, windAngle);
            }
            if (oceanUnderwaterMaterial != null && oceanUnderwaterMaterial.HasProperty(_idMatWindDir))
            {
                oceanUnderwaterMaterial.SetFloat(_idMatWindDir, windAngle);
            }
        }

        private void Start()
        {
            EnsurePropertyIds();
            EnsureLegacyDefaults();
            ReconcileInitialZoneAndMaterial();
            SetPhaseOffset(0f);
            _h0Built = false;
            _foamCleared = false;
            _foamToggle = false;
            _macroFoamCleared = false;
            _macroFoamToggle = false;
            _detailFoamCleared = false;
            _detailFoamToggle = false;
            _morphActive = false;

            if (autoUpdate)
            {
                _lastSteppedFrame = Time.frameCount;
                StepOceanSimulation(0.01667f, Time.timeSinceLevelLoad);
            }
        }

        public void MarkSpectrumDirty()
        {
            _h0Built = false;
        }

        public void CancelWeatherMorph()
        {
            _morphActive = false;
        }

        // Parameterless Udon UI button entrypoints for Beaufort 0..10 sea-state morphing (4.0s smooth transition)
        public void SetBeaufort0() { ApplyBeaufortScale(0, 4.0f); }
        public void SetBeaufort1() { ApplyBeaufortScale(1, 4.0f); }
        public void SetBeaufort2() { ApplyBeaufortScale(2, 4.0f); }
        public void SetBeaufort3() { ApplyBeaufortScale(3, 4.0f); }
        public void SetBeaufort4() { ApplyBeaufortScale(4, 4.0f); }
        public void SetBeaufort5() { ApplyBeaufortScale(5, 4.0f); }
        public void SetBeaufort6() { ApplyBeaufortScale(6, 4.0f); }
        public void SetBeaufort7() { ApplyBeaufortScale(7, 4.0f); }
        public void SetBeaufort8() { ApplyBeaufortScale(8, 4.0f); }
        public void SetBeaufort9() { ApplyBeaufortScale(9, 4.0f); }
        public void SetBeaufort10() { ApplyBeaufortScale(10, 4.0f); }

        // Parameterless Udon UI button entrypoints for 8 Named Ocean Wave Presets (3.0s smooth wave morph, zero light/color mutation!)
        public void SetSeaStateCalm()        { ApplySeaStatePreset(0, 3.0f); }
        public void SetSeaStateBreeze()      { ApplySeaStatePreset(1, 3.0f); }
        public void SetSeaStateGentle()      { ApplySeaStatePreset(2, 3.0f); }
        public void SetSeaStateModerate()    { ApplySeaStatePreset(3, 3.0f); }
        public void SetSeaStateLongSwell()   { ApplySeaStatePreset(4, 3.0f); }
        public void SetSeaStateRoughGale()   { ApplySeaStatePreset(5, 3.0f); }
        public void SetSeaStateSevereStorm() { ApplySeaStatePreset(6, 3.0f); }
        public void SetSeaStateSuperStorm()  { ApplySeaStatePreset(7, 3.0f); }

        /// <summary>
        /// Applies one of 8 creator-facing Ocean Wave / Sea-State Presets (0=Glassy Calm .. 7=Super Typhoon 5-6m monster waves).
        /// Morphs FFT spectrum, 8-wave synced Gerstner buoyancy, whitecaps & coastal surf while preserving water color, Blue Tears & scene lighting!
        /// </summary>
        public void ApplySeaStatePreset(int presetIndex, float morphDurationSec)
        {
            int idx = Mathf.Clamp(presetIndex, 0, 7);
            seaStatePresetIndex = idx;

            float tWind = 14.5f, tFetch = 68000.0f, tChop = 1.68f, tFoam = 0.78f, tCross = 0.24f;
            float tSwA = 0.46f, tSwL = 36.0f, tSwSt = 0.48f, tSwSpd = 1.00f, tSharp = 0.58f;
            float tFft = 1.18f, tWcap = 1.12f, tSurf = 1.15f, tTrough = 0.32f, tSwash = 4.6f, tSlick = 0.45f;
            float tCoh = 0.38f, tBub = 0.78f;
            int b = 5;

            if (idx == 0)
            {
                // 0. Glassy Calm (镜面静海 — keep tSwSpd=1.0 so runtime morphs never trigger phase rewind!)
                b = 0; tWind = 2.0f; tFetch = 8000.0f; tChop = 0.30f; tFoam = 0.42f; tCross = 0.05f;
                tSwA = 0.03f; tSwL = 18.0f; tSwSt = 0.14f; tSwSpd = 1.00f; tSharp = 0.14f;
                tFft = 0.35f; tWcap = 0.04f; tSurf = 0.18f; tTrough = 0.06f; tSwash = 1.8f; tSlick = 0.25f;
                tCoh = 0.45f; tBub = 0.00f;
            }
            else if (idx == 1)
            {
                // 1. Light Breeze (微风轻涟)
                b = 2; tWind = 5.8f; tFetch = 24000.0f; tChop = 0.92f; tFoam = 0.64f; tCross = 0.12f;
                tSwA = 0.14f; tSwL = 24.0f; tSwSt = 0.28f; tSwSpd = 1.00f; tSharp = 0.30f;
                tFft = 0.72f; tWcap = 0.24f; tSurf = 0.58f; tTrough = 0.14f; tSwash = 3.0f; tSlick = 0.35f;
                tCoh = 0.42f; tBub = 0.15f;
            }
            else if (idx == 2)
            {
                // 2. Gentle Swell (和风柔涌)
                b = 4; tWind = 11.5f; tFetch = 50000.0f; tChop = 1.42f; tFoam = 0.74f; tCross = 0.20f;
                tSwA = 0.34f; tSwL = 33.0f; tSwSt = 0.40f; tSwSpd = 1.00f; tSharp = 0.44f;
                tFft = 1.02f; tWcap = 0.72f; tSurf = 0.98f; tTrough = 0.26f; tSwash = 4.2f; tSlick = 0.42f;
                tCoh = 0.50f; tBub = 0.48f;
            }
            else if (idx == 3)
            {
                // 3. Moderate Sea (标准海浪 · 默认)
                b = 5; tWind = 14.5f; tFetch = 68000.0f; tChop = 1.68f; tFoam = 0.78f; tCross = 0.24f;
                tSwA = 0.46f; tSwL = 36.0f; tSwSt = 0.48f; tSwSpd = 1.00f; tSharp = 0.58f;
                tFft = 1.18f; tWcap = 1.12f; tSurf = 1.15f; tTrough = 0.32f; tSwash = 4.6f; tSlick = 0.45f;
                tCoh = 0.38f; tBub = 0.78f;
            }
            else if (idx == 4)
            {
                // 4. Long Ocean Groundswell (长涌大浪 · 舒缓大起伏)
                b = 6; tWind = 15.5f; tFetch = 105000.0f; tChop = 1.48f; tFoam = 0.78f; tCross = 0.32f;
                tSwA = 0.68f; tSwL = 58.0f; tSwSt = 0.44f; tSwSpd = 1.00f; tSharp = 0.52f;
                tFft = 1.05f; tWcap = 0.85f; tSurf = 1.28f; tTrough = 0.36f; tSwash = 5.4f; tSlick = 0.50f;
                tCoh = 0.74f; tBub = 0.62f;
            }
            else if (idx == 5)
            {
                // 5. Rough Gale (狂风急浪 · 锐利尖峰)
                b = 7; tWind = 22.0f; tFetch = 115000.0f; tChop = 2.02f; tFoam = 0.81f; tCross = 0.40f;
                tSwA = 0.84f; tSwL = 38.0f; tSwSt = 0.62f; tSwSpd = 1.00f; tSharp = 0.82f;
                tFft = 1.34f; tWcap = 1.36f; tSurf = 1.38f; tTrough = 0.42f; tSwash = 5.8f; tSlick = 0.58f;
                tCoh = 0.30f; tBub = 0.95f;
            }
            else if (idx == 6)
            {
                // 6. Severe Storm (怒海风暴 · 锐利刀锋巨浪)
                b = 9; tWind = 28.5f; tFetch = 175000.0f; tChop = 2.22f; tFoam = 0.84f; tCross = 0.50f;
                tSwA = 1.22f; tSwL = 48.0f; tSwSt = 0.68f; tSwSpd = 1.00f; tSharp = 0.92f;
                tFft = 1.44f; tWcap = 1.66f; tSurf = 1.58f; tTrough = 0.50f; tSwash = 6.6f; tSlick = 0.68f;
                tCoh = 0.25f; tBub = 1.15f;
            }
            else
            {
                // 7. Super Typhoon / Monster Storm (超级大风暴 · 刀锋狂澜巨浪!)
                b = 10; tWind = 32.0f; tFetch = 240000.0f; tChop = 2.35f; tFoam = 0.86f; tCross = 0.64f;
                tSwA = 1.72f; tSwL = 62.0f; tSwSt = 0.72f; tSwSpd = 1.00f; tSharp = 0.98f;
                tFft = 1.58f; tWcap = 1.95f; tSurf = 1.78f; tTrough = 0.58f; tSwash = 7.6f; tSlick = 0.78f;
                tCoh = 0.22f; tBub = 1.35f;
            }

            beaufortScale = b;
            StartFullSeaStateMorphEx(
                tWind, tFetch, tChop, tFoam, tCross, tCoh, tBub,
                tSwA, tSwL, tSwSt, tSwSpd, tSharp,
                tFft, tWcap, tSurf, tTrough, tSwash, tSlick,
                morphDurationSec);
        }

        /// <summary>
        /// Physically calibrated Beaufort 0 (Glassy Calm) to 10 (Super Storm) sea-state table.
        /// Smoothly morphs spectrum & synced Gerstner buoyancy over morphDurationSec seconds!
        /// </summary>
        public void ApplyBeaufortScale(int level, float morphDurationSec)
        {
            int b = Mathf.Clamp(level, 0, 10);
            if (b >= 10)
            {
                ApplySeaStatePreset(7, morphDurationSec);
                return;
            }
            beaufortScale = b;

            float tWind = 14.5f, tFetch = 68000.0f, tChop = 1.65f, tFoam = 0.78f;
            float tSwellA = 0.46f, tSwellL = 36.0f, tSteep = 0.48f, tSpd = 1.0f, tSharp = 0.58f;
            float tCross = 0.24f, tFft = 1.15f, tWcap = 1.05f, tSurf = 1.15f, tTrough = 0.32f, tSwash = 4.6f, tSlick = 0.45f;
            float tCoh = 0.38f, tBub = 0.78f;

            if (b == 0)      { seaStatePresetIndex = 0; tWind = 2.0f;  tFetch = 8000.0f;   tChop = 0.30f; tFoam = 0.42f; tSwellA = 0.03f; tSwellL = 18.0f; tSteep = 0.14f; tSpd = 1.00f; tSharp = 0.14f; tCross = 0.05f; tFft = 0.35f; tWcap = 0.04f; tSurf = 0.18f; tTrough = 0.06f; tSwash = 1.8f; tSlick = 0.25f; tCoh = 0.45f; tBub = 0.00f; }
            else if (b == 1) { seaStatePresetIndex = 0; tWind = 3.4f;  tFetch = 14000.0f;  tChop = 0.62f; tFoam = 0.54f; tSwellA = 0.08f; tSwellL = 20.0f; tSteep = 0.22f; tSpd = 1.00f; tSharp = 0.22f; tCross = 0.08f; tFft = 0.55f; tWcap = 0.12f; tSurf = 0.38f; tTrough = 0.10f; tSwash = 2.4f; tSlick = 0.30f; tCoh = 0.44f; tBub = 0.08f; }
            else if (b == 2) { seaStatePresetIndex = 1; tWind = 5.8f;  tFetch = 24000.0f;  tChop = 0.92f; tFoam = 0.64f; tSwellA = 0.14f; tSwellL = 24.0f; tSteep = 0.28f; tSpd = 1.00f; tSharp = 0.30f; tCross = 0.12f; tFft = 0.72f; tWcap = 0.24f; tSurf = 0.58f; tTrough = 0.14f; tSwash = 3.0f; tSlick = 0.35f; tCoh = 0.42f; tBub = 0.15f; }
            else if (b == 3) { seaStatePresetIndex = 2; tWind = 10.0f; tFetch = 42000.0f;  tChop = 1.28f; tFoam = 0.72f; tSwellA = 0.26f; tSwellL = 30.0f; tSteep = 0.36f; tSpd = 1.00f; tSharp = 0.40f; tCross = 0.17f; tFft = 0.92f; tWcap = 0.55f; tSurf = 0.84f; tTrough = 0.22f; tSwash = 3.8f; tSlick = 0.40f; tCoh = 0.48f; tBub = 0.36f; }
            else if (b == 4) { seaStatePresetIndex = 2; tWind = 12.0f; tFetch = 54000.0f;  tChop = 1.46f; tFoam = 0.75f; tSwellA = 0.36f; tSwellL = 33.0f; tSteep = 0.42f; tSpd = 1.00f; tSharp = 0.48f; tCross = 0.20f; tFft = 1.05f; tWcap = 0.82f; tSurf = 1.02f; tTrough = 0.28f; tSwash = 4.3f; tSlick = 0.42f; tCoh = 0.48f; tBub = 0.55f; }
            else if (b == 5) { seaStatePresetIndex = 3; tWind = 14.5f; tFetch = 68000.0f;  tChop = 1.68f; tFoam = 0.78f; tSwellA = 0.46f; tSwellL = 36.0f; tSteep = 0.48f; tSpd = 1.00f; tSharp = 0.58f; tCross = 0.24f; tFft = 1.18f; tWcap = 1.12f; tSurf = 1.15f; tTrough = 0.32f; tSwash = 4.6f; tSlick = 0.45f; tCoh = 0.38f; tBub = 0.78f; }
            else if (b == 6) { seaStatePresetIndex = 4; tWind = 17.8f; tFetch = 92000.0f;  tChop = 1.84f; tFoam = 0.80f; tSwellA = 0.64f; tSwellL = 46.0f; tSteep = 0.54f; tSpd = 1.00f; tSharp = 0.68f; tCross = 0.32f; tFft = 1.24f; tWcap = 1.22f; tSurf = 1.28f; tTrough = 0.36f; tSwash = 5.2f; tSlick = 0.52f; tCoh = 0.58f; tBub = 0.82f; }
            else if (b == 7) { seaStatePresetIndex = 5; tWind = 22.0f; tFetch = 115000.0f; tChop = 2.02f; tFoam = 0.81f; tSwellA = 0.84f; tSwellL = 38.0f; tSteep = 0.62f; tSpd = 1.00f; tSharp = 0.82f; tCross = 0.40f; tFft = 1.34f; tWcap = 1.36f; tSurf = 1.38f; tTrough = 0.42f; tSwash = 5.8f; tSlick = 0.58f; tCoh = 0.30f; tBub = 0.95f; }
            else if (b == 8) { seaStatePresetIndex = 6; tWind = 25.4f; tFetch = 145000.0f; tChop = 2.12f; tFoam = 0.83f; tSwellA = 1.04f; tSwellL = 44.0f; tSteep = 0.65f; tSpd = 1.00f; tSharp = 0.88f; tCross = 0.45f; tFft = 1.40f; tWcap = 1.52f; tSurf = 1.48f; tTrough = 0.46f; tSwash = 6.2f; tSlick = 0.64f; tCoh = 0.27f; tBub = 1.06f; }
            else             { seaStatePresetIndex = 6; tWind = 28.5f; tFetch = 175000.0f; tChop = 2.22f; tFoam = 0.84f; tSwellA = 1.22f; tSwellL = 48.0f; tSteep = 0.68f; tSpd = 1.00f; tSharp = 0.92f; tCross = 0.50f; tFft = 1.44f; tWcap = 1.66f; tSurf = 1.58f; tTrough = 0.50f; tSwash = 6.6f; tSlick = 0.68f; tCoh = 0.25f; tBub = 1.15f; }

            StartFullSeaStateMorphEx(
                tWind, tFetch, tChop, tFoam, tCross, tCoh, tBub,
                tSwellA, tSwellL, tSteep, tSpd, tSharp,
                tFft, tWcap, tSurf, tTrough, tSwash, tSlick,
                morphDurationSec);
        }

        public void StartWeatherMorph(
            float targetWind,
            float targetFetch,
            float targetChop,
            float targetFoamThresh,
            float targetSwellAmp,
            float targetSwellLen,
            float durationSec)
        {
            EnsurePropertyIds();
            float curSteep = (waterZone != null) ? waterZone.oceanSwellSteepness : 0.48f;
            float curSpd = (waterZone != null) ? waterZone.oceanSwellSpeed : 1.0f;
            float curSharp = (oceanSurfaceMaterial != null && oceanSurfaceMaterial.HasProperty(_idMatCrestSharp)) ? oceanSurfaceMaterial.GetFloat(_idMatCrestSharp) : 0.58f;
            float wcap = Mathf.Clamp((targetChop - 0.55f) * 0.72f, 0.05f, 1.85f);
            float curFft = (oceanSurfaceMaterial != null && oceanSurfaceMaterial.HasProperty(_idMatFftBlend)) ? oceanSurfaceMaterial.GetFloat(_idMatFftBlend) : 1.15f;
            float curSurf = (oceanSurfaceMaterial != null && oceanSurfaceMaterial.HasProperty(_idMatSurfInt)) ? oceanSurfaceMaterial.GetFloat(_idMatSurfInt) : 1.15f;
            float curTrough = (oceanSurfaceMaterial != null && oceanSurfaceMaterial.HasProperty(_idMatSurfTrough)) ? oceanSurfaceMaterial.GetFloat(_idMatSurfTrough) : 0.32f;
            float curSwash = (oceanSurfaceMaterial != null && oceanSurfaceMaterial.HasProperty(_idMatSwashRunup)) ? oceanSurfaceMaterial.GetFloat(_idMatSwashRunup) : 4.6f;
            float curSlick = (oceanSurfaceMaterial != null && oceanSurfaceMaterial.HasProperty(_idMatSlickStr)) ? oceanSurfaceMaterial.GetFloat(_idMatSlickStr) : 0.45f;
            float curBub = (oceanSurfaceMaterial != null && oceanSurfaceMaterial.HasProperty(_idMatBubbleStr)) ? oceanSurfaceMaterial.GetFloat(_idMatBubbleStr) : 0.78f;

            StartFullSeaStateMorphEx(
                targetWind, targetFetch, targetChop, targetFoamThresh, crossSwellStrength, swellCoherence, curBub,
                targetSwellAmp, targetSwellLen, curSteep, curSpd, curSharp,
                curFft, wcap, curSurf, curTrough, curSwash, curSlick,
                durationSec);
        }

        public void StartFullSeaStateMorph(
            float targetWind, float targetFetch, float targetChop, float targetFoamThresh, float targetCrossSwell,
            float targetSwellAmp, float targetSwellLen, float targetSwellSteep, float targetSwellSpeed, float targetCrestSharp,
            float targetFftBlend, float targetWhitecap, float targetSurfInt, float targetSurfTrough, float targetSwashRunup, float targetSlick,
            float durationSec)
        {
            EnsurePropertyIds();
            float curBub = (oceanSurfaceMaterial != null && oceanSurfaceMaterial.HasProperty(_idMatBubbleStr)) ? oceanSurfaceMaterial.GetFloat(_idMatBubbleStr) : 0.78f;
            StartFullSeaStateMorphEx(
                targetWind, targetFetch, targetChop, targetFoamThresh, targetCrossSwell, swellCoherence, curBub,
                targetSwellAmp, targetSwellLen, targetSwellSteep, targetSwellSpeed, targetCrestSharp,
                targetFftBlend, targetWhitecap, targetSurfInt, targetSurfTrough, targetSwashRunup, targetSlick,
                durationSec);
        }

        private void StartFullSeaStateMorphEx(
            float targetWind, float targetFetch, float targetChop, float targetFoamThresh, float targetCrossSwell, float targetCoherence, float targetBubble,
            float targetSwellAmp, float targetSwellLen, float targetSwellSteep, float targetSwellSpeed, float targetCrestSharp,
            float targetFftBlend, float targetWhitecap, float targetSurfInt, float targetSurfTrough, float targetSwashRunup, float targetSlick,
            float durationSec)
        {
            EnsurePropertyIds();
            if (durationSec <= 0.05f)
            {
                windSpeed = targetWind;
                fetch = targetFetch;
                choppiness = targetChop;
                foamThreshold = targetFoamThresh;
                crossSwellStrength = targetCrossSwell;
                swellCoherence = targetCoherence;
                PreserveSwellPhase(targetSwellLen, targetSwellSpeed);
                if (waterZone != null)
                {
                    SyncActiveWaveLayersToZone();
                    waterZone.oceanSwellAmplitude = targetSwellAmp;
                    waterZone.oceanSwellLength = targetSwellLen;
                    waterZone.oceanSwellSteepness = targetSwellSteep;
                    waterZone.oceanSwellSpeed = targetSwellSpeed;
                    waterZone.oceanCrestSharpness = targetCrestSharp;
                }
                SyncGpuOceanSeaStateProperties(
                    targetSwellAmp, targetSwellLen, targetSwellSteep, targetSwellSpeed, targetCrestSharp,
                    targetFftBlend, targetWhitecap, targetBubble, targetSurfInt, targetSurfTrough, targetSwashRunup, targetCrossSwell, targetSlick);
                _morphActive = false;
                _h0Built = false;
                return;
            }

            _mStartWind = windSpeed; _mTargetWind = targetWind;
            _mStartFetch = fetch; _mTargetFetch = targetFetch;
            _mStartChop = choppiness; _mTargetChop = targetChop;
            _mStartFoamT = foamThreshold; _mTargetFoamT = targetFoamThresh;
            _mStartCross = crossSwellStrength; _mTargetCross = targetCrossSwell;
            _mStartCoherence = swellCoherence; _mTargetCoherence = targetCoherence;
            _mStartBubble = (oceanSurfaceMaterial != null && oceanSurfaceMaterial.HasProperty(_idMatBubbleStr)) ? oceanSurfaceMaterial.GetFloat(_idMatBubbleStr) : 0.78f;
            _mTargetBubble = targetBubble;

            _mStartSwellA = (waterZone != null) ? waterZone.oceanSwellAmplitude : 0.46f;
            _mTargetSwellA = targetSwellAmp;
            _mStartSwellL = (waterZone != null) ? waterZone.oceanSwellLength : 36.0f;
            _mTargetSwellL = targetSwellLen;
            _mStartSwellSteep = (waterZone != null) ? waterZone.oceanSwellSteepness : 0.48f;
            _mTargetSwellSteep = targetSwellSteep;
            _mStartSwellSpd = (waterZone != null) ? waterZone.oceanSwellSpeed : 1.0f;
            _mTargetSwellSpd = targetSwellSpeed;
            _mStartSharp = (oceanSurfaceMaterial != null && oceanSurfaceMaterial.HasProperty(_idMatCrestSharp)) ? oceanSurfaceMaterial.GetFloat(_idMatCrestSharp) : 0.58f;
            _mTargetSharp = targetCrestSharp;

            _mStartFftBlend = (oceanSurfaceMaterial != null && oceanSurfaceMaterial.HasProperty(_idMatFftBlend)) ? oceanSurfaceMaterial.GetFloat(_idMatFftBlend) : 1.15f;
            _mTargetFftBlend = targetFftBlend;
            _mStartWhitecap = (oceanSurfaceMaterial != null && oceanSurfaceMaterial.HasProperty(_idMatWhitecap)) ? oceanSurfaceMaterial.GetFloat(_idMatWhitecap) : 1.12f;
            _mTargetWhitecap = targetWhitecap;
            _mStartSurfInt = (oceanSurfaceMaterial != null && oceanSurfaceMaterial.HasProperty(_idMatSurfInt)) ? oceanSurfaceMaterial.GetFloat(_idMatSurfInt) : 1.15f;
            _mTargetSurfInt = targetSurfInt;
            _mStartSurfTrough = (oceanSurfaceMaterial != null && oceanSurfaceMaterial.HasProperty(_idMatSurfTrough)) ? oceanSurfaceMaterial.GetFloat(_idMatSurfTrough) : 0.32f;
            _mTargetSurfTrough = targetSurfTrough;
            _mStartSwash = (oceanSurfaceMaterial != null && oceanSurfaceMaterial.HasProperty(_idMatSwashRunup)) ? oceanSurfaceMaterial.GetFloat(_idMatSwashRunup) : 4.6f;
            _mTargetSwash = targetSwashRunup;
            _mStartSlick = (oceanSurfaceMaterial != null && oceanSurfaceMaterial.HasProperty(_idMatSlickStr)) ? oceanSurfaceMaterial.GetFloat(_idMatSlickStr) : 0.45f;
            _mTargetSlick = targetSlick;

            _morphElapsed = 0.0f;
            _morphDuration = durationSec;
            _morphRebuildCooldown = 0.0f;
            _morphActive = true;
        }

        private void SyncActiveWaveLayersToZone()
        {
            if (waterZone == null) return;
            if (oceanSurfaceMaterial != null && oceanSurfaceMaterial.HasProperty(_idMatWaveLayers))
            {
                int matLayers = Mathf.RoundToInt(oceanSurfaceMaterial.GetFloat(_idMatWaveLayers));
                if (matLayers >= 2)
                {
                    waterZone.oceanWaveLayers = Mathf.Clamp(matLayers, 2, 16);
                    return;
                }
            }
            if (waterZone.oceanWaveLayers < 2)
            {
                waterZone.oceanWaveLayers = 12;
            }
        }

        private void OnEnable()
        {
            _oceanDisabled = false;
        }

        private void Update()
        {
            // UdonManager can dispatch one pending update after OnDisable.
            if (_oceanDisabled) return;
            UpdateWeatherPlane();
            if (!autoUpdate)
            {
                return;
            }

            float dt = Mathf.Clamp(Time.deltaTime, 0.001f, 0.05f);
            UpdateWeatherMorph(dt);
            UpdateInfiniteGridSnap();
            if (Time.frameCount != _lastSteppedFrame)
            {
                _lastSteppedFrame = Time.frameCount;
                StepOceanSimulation(dt, Time.timeSinceLevelLoad);
            }
        }

        private void UpdateWeatherMorph(float dt)
        {
            if (!_morphActive)
            {
                return;
            }

            _morphElapsed += dt;
            float u = Mathf.Clamp01(_morphElapsed / Mathf.Max(_morphDuration, 0.1f));
            float s = u * u * (3.0f - 2.0f * u);

            windSpeed = Mathf.Lerp(_mStartWind, _mTargetWind, s);
            fetch = Mathf.Lerp(_mStartFetch, _mTargetFetch, s);
            choppiness = Mathf.Lerp(_mStartChop, _mTargetChop, s);
            foamThreshold = Mathf.Lerp(_mStartFoamT, _mTargetFoamT, s);
            crossSwellStrength = Mathf.Lerp(_mStartCross, _mTargetCross, s);
            swellCoherence = Mathf.Lerp(_mStartCoherence, _mTargetCoherence, s);

            float curSwellA = Mathf.Lerp(_mStartSwellA, _mTargetSwellA, s);
            float curSwellL = Mathf.Lerp(_mStartSwellL, _mTargetSwellL, s);
            float curSteep  = Mathf.Lerp(_mStartSwellSteep, _mTargetSwellSteep, s);
            float curSpd    = Mathf.Lerp(_mStartSwellSpd, _mTargetSwellSpd, s);
            float curSharp  = Mathf.Lerp(_mStartSharp, _mTargetSharp, s);
            float curFft    = Mathf.Lerp(_mStartFftBlend, _mTargetFftBlend, s);
            float curWcap   = Mathf.Lerp(_mStartWhitecap, _mTargetWhitecap, s);
            float curBub    = Mathf.Lerp(_mStartBubble, _mTargetBubble, s);
            float curSurf   = Mathf.Lerp(_mStartSurfInt, _mTargetSurfInt, s);
            float curTrough = Mathf.Lerp(_mStartSurfTrough, _mTargetSurfTrough, s);
            float curSwash  = Mathf.Lerp(_mStartSwash, _mTargetSwash, s);
            float curSlick  = Mathf.Lerp(_mStartSlick, _mTargetSlick, s);
            PreserveSwellPhase(curSwellL, curSpd);

            if (waterZone != null)
            {
                SyncActiveWaveLayersToZone();
                waterZone.oceanSwellAmplitude = curSwellA;
                waterZone.oceanSwellLength = curSwellL;
                waterZone.oceanSwellSteepness = curSteep;
                waterZone.oceanSwellSpeed = curSpd;
                waterZone.oceanCrestSharpness = curSharp;
            }
            SyncGpuOceanSeaStateProperties(
                curSwellA, curSwellL, curSteep, curSpd, curSharp,
                curFft, curWcap, curBub, curSurf, curTrough, curSwash, crossSwellStrength, curSlick);

            _morphRebuildCooldown -= dt;
            if (_morphRebuildCooldown <= 0.0f || u >= 1.0f)
            {
                _h0Built = false;
                _morphRebuildCooldown = 0.15f;
            }
            if (u >= 1.0f)
            {
                _morphActive = false;
            }
        }

        private void SetPhaseOffset(float offset)
        {
            _phaseOffset = offset;
            if (waterZone != null) waterZone.oceanPhaseOffset = offset;
            if (oceanSurfaceMaterial != null) oceanSurfaceMaterial.SetFloat(_idPhaseOffset, offset);
            if (oceanUnderwaterMaterial != null) oceanUnderwaterMaterial.SetFloat(_idPhaseOffset, offset);
        }

        // All layers share omega proportional to 1/sqrt(baseLength). Preserve
        // their temporal phase at the instant speed or wavelength changes.
        private void PreserveSwellPhase(float nextLength, float nextSpeed)
        {
            if (waterZone == null && oceanSurfaceMaterial == null) return;
            float length = waterZone != null ? waterZone.oceanSwellLength : oceanSurfaceMaterial.GetFloat(_idMatSwellLen);
            float speed = waterZone != null ? waterZone.oceanSwellSpeed : oceanSurfaceMaterial.GetFloat(_idMatSwellSpeed);
            if (speed == nextSpeed && length == nextLength) return;
            float t = Time.timeSinceLevelLoad;
            float ratio = Mathf.Sqrt(Mathf.Max(nextLength, 4f) / Mathf.Max(length, 4f));
            SetPhaseOffset((t * speed + _phaseOffset) * ratio - t * nextSpeed);
        }

        private void SyncGpuOceanSeaStateProperties(
            float swellAmp, float swellLen, float swellSteep, float swellSpeed, float crestSharp,
            float fftBlend, float whitecap, float bubbleStr, float surfInt, float surfTrough, float swashRunup, float crossStr, float slickStr)
        {
            EnsurePropertyIds();
            if (oceanSurfaceMaterial != null)
            {
                oceanSurfaceMaterial.SetFloat(_idMatSwellAmp, swellAmp);
                oceanSurfaceMaterial.SetFloat(_idMatSwellLen, swellLen);
                oceanSurfaceMaterial.SetFloat(_idMatSwellSteep, swellSteep);
                oceanSurfaceMaterial.SetFloat(_idMatSwellSpeed, swellSpeed);
                oceanSurfaceMaterial.SetFloat(_idMatCrestSharp, crestSharp);
                oceanSurfaceMaterial.SetFloat(_idMatFftBlend, fftBlend);
                oceanSurfaceMaterial.SetFloat(_idMatWhitecap, whitecap);
                if (oceanSurfaceMaterial.HasProperty(_idMatBubbleStr))
                    oceanSurfaceMaterial.SetFloat(_idMatBubbleStr, bubbleStr);
                oceanSurfaceMaterial.SetFloat(_idMatSurfInt, surfInt);
                oceanSurfaceMaterial.SetFloat(_idMatSurfTrough, surfTrough);
                oceanSurfaceMaterial.SetFloat(_idMatSwashRunup, swashRunup);
                oceanSurfaceMaterial.SetFloat(_idMatCrossStr, crossStr);
                oceanSurfaceMaterial.SetFloat(_idMatSlickStr, slickStr);
            }
            if (oceanUnderwaterMaterial != null)
            {
                oceanUnderwaterMaterial.SetFloat(_idMatSwellAmp, swellAmp);
                oceanUnderwaterMaterial.SetFloat(_idMatSwellLen, swellLen);
                oceanUnderwaterMaterial.SetFloat(_idMatSwellSteep, swellSteep);
                oceanUnderwaterMaterial.SetFloat(_idMatSwellSpeed, swellSpeed);
                oceanUnderwaterMaterial.SetFloat(_idMatCrestSharp, crestSharp);
                oceanUnderwaterMaterial.SetFloat(_idMatFftBlend, fftBlend);
                oceanUnderwaterMaterial.SetFloat(_idMatSurfInt, surfInt);
                oceanUnderwaterMaterial.SetFloat(_idMatSurfTrough, surfTrough);
                oceanUnderwaterMaterial.SetFloat(_idMatSwashRunup, swashRunup);
            }
        }

        private void UpdateInfiniteGridSnap()
        {
            if (!followCameraXZ)
            {
                return;
            }

            VRCPlayerApi lp = Networking.LocalPlayer;
            if (!Utilities.IsValid(lp))
            {
                return;
            }

            Vector3 headPos = lp.GetTrackingData(VRCPlayerApi.TrackingDataType.Head).position;
            float step = Mathf.Max(gridSnapStep, 0.05f);
            float sx = Mathf.Floor(headPos.x / step + 0.5f) * step;
            float sz = Mathf.Floor(headPos.z / step + 0.5f) * step;

            if (enableCenterClamp)
            {
                sx = Mathf.Clamp(sx, clampCenterMinXZ.x, clampCenterMaxXZ.x);
                sz = Mathf.Clamp(sz, clampCenterMinXZ.y, clampCenterMaxXZ.y);
            }

            if (oceanSurfaceTransform != null)
            {
                Vector3 cur = oceanSurfaceTransform.position;
                oceanSurfaceTransform.position = new Vector3(sx, cur.y, sz);
            }

            // Keep OceanUnderwaterVolume centered on local player XZ so the player can NEVER sail outside the underwater volume!
            if (oceanUnderwaterVolumeTransform != null)
            {
                Vector3 uCur = oceanUnderwaterVolumeTransform.position;
                oceanUnderwaterVolumeTransform.position = new Vector3(sx, uCur.y, sz);
            }
        }

        private bool HasMacroCascade()
        {
            return macroTwiddleLUT != null
                && rtMacroH0 != null && rtMacroPingA != null && rtMacroPingB != null
                && rtMacroDisp != null && rtMacroNormA != null && rtMacroNormB != null;
        }

        private bool HasDetailCascade()
        {
            return detailTwiddleLUT != null
                && rtDetailH0 != null && rtDetailPingA != null && rtDetailPingB != null
                && rtDetailDisp != null && rtDetailNormA != null && rtDetailNormB != null;
        }

        private bool IsSpectrumDirty()
        {
            if (!_h0Built) return true;
            float safeDepth = (oceanDepth > 0.5f) ? Mathf.Clamp(oceanDepth, 2.0f, 500.0f) : 80.0f;
            float safeDetailPatch = (detailPatchSize > 1.0f) ? Mathf.Clamp(detailPatchSize, 3.0f, 24.0f) : 9.3f;
            float safeDetailSplit = (detailSplitWavelength > 0.5f) ? Mathf.Clamp(detailSplitWavelength, 1.8f, 12.0f) : 4.2f;
            // Non-morphed spectrum parameters always rebuild immediately when edited
            if (Mathf.Abs(patchSize - _lastPatchSize) > 1e-3f) return true;
            if (Mathf.Abs(macroPatchSize - _lastMacroPatchSize) > 1e-2f) return true;
            if (Mathf.Abs(safeDetailPatch - _lastDetailPatchSize) > 1e-3f) return true;
            if (Mathf.Abs(cascadeSplitWavelength - _lastSplitWave) > 1e-2f) return true;
            if (Mathf.Abs(safeDetailSplit - _lastDetailSplitWave) > 1e-2f) return true;
            if (Mathf.Abs(safeDepth - _lastOceanDepth) > 0.1f) return true;
            if (Mathf.Abs(gamma - _lastGamma) > 1e-3f) return true;
            if (Mathf.Abs(windAngle - _lastWindAngle) > 1e-2f) return true;
            if (Mathf.Abs(directionality - _lastDirectionality) > 1e-3f) return true;
            if (Mathf.Abs(spreadExp - _lastSpreadExp) > 1e-3f) return true;
            if (Mathf.Abs(amplitude - _lastAmplitude) > 1e-3f) return true;
            if (Mathf.Abs(suppression - _lastSuppression) > 1e-4f) return true;
            if (Mathf.Abs(crossSwellAngle - _lastCrossAng) > 1e-2f) return true;
            // During active weather morphs, UpdateWeatherMorph throttles H0 rebuilds every 0.15s via _h0Built = false (-92% GPU morph cost!)
            if (_morphActive) return false;
            if (Mathf.Abs(swellCoherence - _lastSwellCoherence) > 1e-3f) return true;
            if (Mathf.Abs(windSpeed - _lastWindSpeed) > 1e-3f) return true;
            if (Mathf.Abs(fetch - _lastFetch) > 1.0f) return true;
            if (Mathf.Abs(crossSwellStrength - _lastCrossStr) > 1e-3f) return true;
            return false;
        }

        private void CacheSpectrumParams()
        {
            _lastPatchSize = patchSize;
            _lastMacroPatchSize = macroPatchSize;
            _lastDetailPatchSize = (detailPatchSize > 1.0f) ? Mathf.Clamp(detailPatchSize, 3.0f, 24.0f) : 9.3f;
            _lastSplitWave = cascadeSplitWavelength;
            _lastDetailSplitWave = (detailSplitWavelength > 0.5f) ? Mathf.Clamp(detailSplitWavelength, 1.8f, 12.0f) : 4.2f;
            _lastOceanDepth = (oceanDepth > 0.5f) ? Mathf.Clamp(oceanDepth, 2.0f, 500.0f) : 80.0f;
            _lastSwellCoherence = swellCoherence;
            _lastWindSpeed = windSpeed;
            _lastFetch = fetch;
            _lastGamma = gamma;
            _lastWindAngle = windAngle;
            _lastDirectionality = directionality;
            _lastSpreadExp = spreadExp;
            _lastAmplitude = amplitude;
            _lastSuppression = suppression;
            _lastCrossStr = crossSwellStrength;
            _lastCrossAng = crossSwellAngle;
        }

        private int ComputeStagesFromN(int n)
        {
            if (n >= 1024) return 10;
            if (n >= 512) return 9;
            if (n >= 256) return 8;
            if (n >= 128) return 7;
            return 6;
        }

        private RenderTexture RunSingleCascade(
            Texture2D lut,
            RenderTexture h0RT,
            RenderTexture pingA,
            RenderTexture pingB,
            RenderTexture dispRT,
            RenderTexture normA,
            RenderTexture normB,
            float curPatch,
            float minK,
            float maxK,
            float seedOffset,
            bool rebuildH0,
            bool isCleared,
            bool toggleFlag,
            float dt,
            float simTime)
        {
            int nRes = h0RT.width;
            int stages = ComputeStagesFromN(nRes);

            oceanFftMaterial.SetFloat(_idOceanN, (float)nRes);
            oceanFftMaterial.SetFloat(_idOceanPatchSize, curPatch);
            oceanFftMaterial.SetTexture(_idOceanTwiddleTex, lut);
            oceanFftMaterial.SetFloat(_idOceanCascadeMinK, minK);
            oceanFftMaterial.SetFloat(_idOceanCascadeMaxK, maxK);
            oceanFftMaterial.SetFloat(_idOceanSeedOffset, seedOffset);

            if (rebuildH0)
            {
                VRCGraphics.Blit(lut, h0RT, oceanFftMaterial, 0);
            }

            oceanFftMaterial.SetFloat(_idOceanFoamDecay, isCleared ? Mathf.Clamp(foamDecay, 0.80f, 0.998f) : 0.0f);
            VRCGraphics.Blit(h0RT, pingA, oceanFftMaterial, 1);

            RenderTexture src = pingA;
            RenderTexture dst = pingB;
            for (int s = 0; s < stages; s++)
            {
                oceanFftMaterial.SetFloat(_idFFTStage, (float)s);
                VRCGraphics.Blit(src, dst, oceanFftMaterial, 2);
                RenderTexture tmp = src;
                src = dst;
                dst = tmp;
            }
            for (int s = 0; s < stages; s++)
            {
                oceanFftMaterial.SetFloat(_idFFTStage, (float)s);
                VRCGraphics.Blit(src, dst, oceanFftMaterial, 3);
                RenderTexture tmp = src;
                src = dst;
                dst = tmp;
            }

            VRCGraphics.Blit(src, dispRT, oceanFftMaterial, 4);

            // On first frame (!isCleared), read clean dispRT with decay=0 into nextFoam -> zero NaNs & zero redundant startup blits!
            RenderTexture prevFoam = isCleared ? (toggleFlag ? normB : normA) : dispRT;
            RenderTexture nextFoam = toggleFlag ? normA : normB;
            oceanFftMaterial.SetTexture(_idOceanPrevFoamTex, prevFoam);
            VRCGraphics.Blit(dispRT, nextFoam, oceanFftMaterial, 5);
            return nextFoam;
        }

        private void StepOceanSimulation(float dt, float simTime)
        {
            if (oceanFftMaterial == null || twiddleLUT == null ||
                rtH0 == null || rtPingA == null || rtPingB == null ||
                rtDisp == null || rtNormalFoamA == null || rtNormalFoamB == null)
            {
                return;
            }

            EnsurePropertyIds();

            bool hasMacro = HasMacroCascade();
            bool hasDetail = HasDetailCascade();
            bool rebuildH0 = IsSpectrumDirty();
            float safePatchB = Mathf.Max(patchSize, 8.0f);
            float safePatchA = Mathf.Max(macroPatchSize, 40.0f);
            float safePatchC = (detailPatchSize > 1.0f) ? Mathf.Clamp(detailPatchSize, 3.0f, 24.0f) : 9.3f;
            float safeDepth = (oceanDepth > 0.5f) ? Mathf.Clamp(oceanDepth, 2.0f, 500.0f) : 80.0f;
            float kSplit = 6.28318530718f / Mathf.Clamp(cascadeSplitWavelength, 6.0f, 60.0f);
            float safeSplitC = (detailSplitWavelength > 0.5f) ? Mathf.Clamp(detailSplitWavelength, 1.8f, 12.0f) : 4.2f;
            float kSplitC = Mathf.Max(6.28318530718f / safeSplitC, kSplit * 1.65f);

            if (rebuildH0)
            {
                oceanFftMaterial.SetFloat(_idOceanWindSpeed, Mathf.Clamp(windSpeed, 2.0f, 32.0f));
                oceanFftMaterial.SetFloat(_idOceanFetch, Mathf.Max(fetch, 1000.0f));
                oceanFftMaterial.SetFloat(_idOceanGamma, Mathf.Clamp(gamma, 1.0f, 7.0f));
                oceanFftMaterial.SetFloat(_idOceanSwellCoherence, Mathf.Clamp01(swellCoherence));
                oceanFftMaterial.SetFloat(_idOceanWindAngle, windAngle);
                oceanFftMaterial.SetFloat(_idOceanDirectionality, Mathf.Clamp01(directionality));
                oceanFftMaterial.SetFloat(_idOceanSpreadExp, Mathf.Clamp(spreadExp, 1.0f, 6.0f));
                oceanFftMaterial.SetFloat(_idOceanAmplitude, Mathf.Max(amplitude, 0.0f));
                oceanFftMaterial.SetFloat(_idOceanSuppression, Mathf.Max(suppression, 0.0f));
                oceanFftMaterial.SetFloat(_idOceanCrossSwellStrength, Mathf.Clamp01(crossSwellStrength));
                oceanFftMaterial.SetFloat(_idOceanCrossSwellAngle, crossSwellAngle);
                if (Mathf.Abs(windAngle - _lastWindAngle) > 1e-2f)
                {
                    SyncWindAngleToTargets();
                }
            }

            // TMA depth drives BOTH H0 spectrum attenuation AND Pass 1 finite-depth dispersion omega = sqrt(g*k*tanh(k*h))!
            oceanFftMaterial.SetFloat(_idOceanDepthTMA, safeDepth);
            oceanFftMaterial.SetFloat(_idOceanWaveSpeed, Mathf.Max(waveSpeed, 0.0f));
            oceanFftMaterial.SetFloat(_idOceanChoppiness, Mathf.Max(choppiness, 0.0f));
            oceanFftMaterial.SetFloat(_idOceanSimTime, simTime);
            oceanFftMaterial.SetFloat(_idOceanDeltaTime, dt);
            oceanFftMaterial.SetFloat(_idOceanFoamThreshold, foamThreshold);
            oceanFftMaterial.SetFloat(_idOceanFoamGamma, Mathf.Clamp(foamGamma, 0.4f, 3.0f));

            // Cascade B: Mid Wind Chop (128/256/512/1024; band-split [kSplit .. kSplitC] when A & C active!)
            RenderTexture nextChopNorm = RunSingleCascade(
                twiddleLUT, rtH0, rtPingA, rtPingB, rtDisp, rtNormalFoamA, rtNormalFoamB,
                safePatchB, hasMacro ? kSplit : 0.0f, hasDetail ? kSplitC : 1000.0f, 0.0f,
                rebuildH0, _foamCleared, _foamToggle, dt, simTime);
            _foamCleared = true;
            _foamToggle = !_foamToggle;

            BindTexture(_idGlobalDispTex, rtDisp);
            BindTexture(_idGlobalNormalFoamTex, nextChopNorm);
            BindVector(_idGlobalParams, new Vector4(safePatchB, choppiness, 1.0f, windAngle * Mathf.Deg2Rad));

            // Cascade A: Macro Open-Ocean Swell (128^2, L_A ~ 237m, k <= kSplit -> zero tiling out to 6km!)
            if (hasMacro)
            {
                RenderTexture nextMacroNorm = RunSingleCascade(
                    macroTwiddleLUT, rtMacroH0, rtMacroPingA, rtMacroPingB, rtMacroDisp, rtMacroNormA, rtMacroNormB,
                    safePatchA, 0.0f, kSplit, 11.0f,
                    rebuildH0, _macroFoamCleared, _macroFoamToggle, dt, simTime);
                _macroFoamCleared = true;
                _macroFoamToggle = !_macroFoamToggle;

                BindTexture(_idGlobalMacroDispTex, rtMacroDisp);
                BindTexture(_idGlobalMacroNormTex, nextMacroNorm);
                BindVector(_idGlobalMacroParams, new Vector4(safePatchA, choppiness, 1.0f, crossSwellAngle * Mathf.Deg2Rad));
            }
            else
            {
                BindVector(_idGlobalMacroParams, Vector4.zero);
            }

            // Cascade C: Live Short-Wave Detail (128^2, L_C ~ 9.3m, k >= kSplitC -> true physical dispersion & crisp sun glitter!)
            if (hasDetail)
            {
                RenderTexture nextDetailNorm = RunSingleCascade(
                    detailTwiddleLUT, rtDetailH0, rtDetailPingA, rtDetailPingB, rtDetailDisp, rtDetailNormA, rtDetailNormB,
                    safePatchC, kSplitC, 1000.0f, 23.0f,
                    rebuildH0, _detailFoamCleared, _detailFoamToggle, dt, simTime);
                _detailFoamCleared = true;
                _detailFoamToggle = !_detailFoamToggle;

                BindTexture(_idGlobalDetailDispTex, rtDetailDisp);
                BindTexture(_idGlobalDetailNormTex, nextDetailNorm);
                BindVector(_idGlobalDetailParams, new Vector4(safePatchC, choppiness, 1.0f, windAngle * Mathf.Deg2Rad));
            }
            else
            {
                BindVector(_idGlobalDetailParams, Vector4.zero);
            }

            if (rebuildH0)
            {
                CacheSpectrumParams();
                _h0Built = true;
            }
        }

        // Transparent ocean surfaces do not appear in the opaque camera depth.
        // Publish only the mean plane of an explicitly linked open ocean. Local
        // water bodies must never clip atmospheric fog across the whole world.
        private void UpdateWeatherPlane()
        {
            if (oceanSurfaceTransform == null || oceanSurfaceMaterial == null ||
                !oceanSurfaceMaterial.HasProperty("_LinkVRCWeather") ||
                oceanSurfaceMaterial.GetFloat("_LinkVRCWeather") < 0.5f ||
                !oceanSurfaceMaterial.HasProperty("_UseOceanMode") ||
                oceanSurfaceMaterial.GetFloat("_UseOceanMode") < 0.5f)
            {
                ClearWeatherPlane();
                return;
            }
            VRCShader.SetGlobalVector(_idWeatherPlane, new Vector4(oceanSurfaceTransform.position.y, 0f, 0f, 1f));
            _publishedWeatherPlane = true;
        }

        private void ClearWeatherPlane()
        {
            if (!_publishedWeatherPlane) return;
            VRCShader.SetGlobalVector(_idWeatherPlane, Vector4.zero);
            _publishedWeatherPlane = false;
        }

        private void OnDisable()
        {
            _oceanDisabled = true;
            ResetOceanGlobals();
        }

        private void OnDestroy()
        {
            ResetOceanGlobals();
        }

        // Standard rigs must not sample a neighbouring ocean's FFT. Keep
        // globals for independent effects that have no explicit rig binding.
        private void BindTexture(int id, Texture value)
        {
            if (oceanSurfaceMaterial != null) oceanSurfaceMaterial.SetTexture(id, value);
            if (oceanUnderwaterMaterial != null) oceanUnderwaterMaterial.SetTexture(id, value);
            VRCShader.SetGlobalTexture(id, value);
        }

        private void BindVector(int id, Vector4 value)
        {
            if (oceanSurfaceMaterial != null) oceanSurfaceMaterial.SetVector(id, value);
            if (oceanUnderwaterMaterial != null) oceanUnderwaterMaterial.SetVector(id, value);
            VRCShader.SetGlobalVector(id, value);
        }

        private void ResetOceanGlobals()
        {
            ClearWeatherPlane();
            if (_idGlobalDispTex != 0) BindTexture(_idGlobalDispTex, null);
            if (_idGlobalNormalFoamTex != 0) BindTexture(_idGlobalNormalFoamTex, null);
            if (_idGlobalParams != 0) BindVector(_idGlobalParams, Vector4.zero);
            if (_idGlobalMacroDispTex != 0) BindTexture(_idGlobalMacroDispTex, null);
            if (_idGlobalMacroNormTex != 0) BindTexture(_idGlobalMacroNormTex, null);
            if (_idGlobalMacroParams != 0) BindVector(_idGlobalMacroParams, Vector4.zero);
            if (_idGlobalDetailDispTex != 0) BindTexture(_idGlobalDetailDispTex, null);
            if (_idGlobalDetailNormTex != 0) BindTexture(_idGlobalDetailNormTex, null);
            if (_idGlobalDetailParams != 0) BindVector(_idGlobalDetailParams, Vector4.zero);
        }
    }
}
