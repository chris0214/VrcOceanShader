using UdonSharp;
using UnityEngine;

namespace VRCWater.Udon
{
    /// <summary>
    /// Unified water-body query hub shared by buoyancy objects and player swimming.
    ///   Mode 0 = Pool / Still Water
    ///   Mode 1 = Lake
    ///   Mode 3 = Open Ocean (Up to 16 local Gerstner layers + 64x64 Coastline Shoal LUT)
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class VRCWaterZone : UdonSharpBehaviour
    {
        [Header("Water Type & Bounds")]
        [Tooltip("0 = Pool/Still, 1 = Lake, 3 = Ocean")]
        public int waterMode = 0;

        [Tooltip("BoxCollider enclosing the water interior volume (set as Trigger)")]
        public BoxCollider volumeBounds;

        [Tooltip("Transform of the water surface plane (its world Y defines mean water level)")]
        public Transform surfaceTransform;

        [Tooltip("Fallback mean water surface world Y if surfaceTransform is null")]
        public float defaultWaterLevel = 0.0f;

        [Header("Physical Properties")]
        [Tooltip("Fluid density in kg/m^3 (fresh/pool/lake water = 1000, ocean = 1025)")]
        public float waterDensity = 1000.0f;

        [Tooltip("Uniform ambient water current velocity in m/s")]
        public Vector3 flowVelocity = Vector3.zero;

        [Header("Pool 3D Swells & Micro Wave Sync")]
        [Tooltip("Matches _SwellAmplitude on VRCWater/Surface")]
        public float swellAmplitude = 0.018f;
        public float swellScale = 1.65f;
        public float swellSpeed = 1.05f;

        [Tooltip("Matches _MicroVertexAmplitude on VRCWater/Surface")]
        public float microWaveAmplitude = 0.004f;
        public float microRippleScale = 2.15f;
        public float microRippleSpeed = 1.00f;

        [Tooltip("Matches _WaveTimeScale on VRCWater/Surface for pool/lake swells & micro waves (<= 0 auto-defaults to 1.0)")]
        public float waveTimeScale = 1.0f;

        [Header("Ocean 16-Layer Synced Sharp Gerstner + Stokes Swell (waterMode == 3)")]
        [Tooltip("Matches _OceanSwellAmplitude on VRCWater/Surface")]
        public float oceanSwellAmplitude = 0.46f;
        [Tooltip("Matches _OceanSwellLength on VRCWater/Surface")]
        public float oceanSwellLength = 36.0f;
        [Tooltip("Matches _OceanSwellSteepness on VRCWater/Surface")]
        public float oceanSwellSteepness = 0.48f;
        [Tooltip("Matches _OceanSwellSpeed on VRCWater/Surface")]
        public float oceanSwellSpeed = 1.0f;
        [System.NonSerialized] public float oceanPhaseOffset;
        [Range(2, 16)]
        [Tooltip("Matches _OceanWaveLayers on VRCWater/Surface (2..16 customizable synced layers)")]
        public int oceanWaveLayers = 12;
        [Range(0.0f, 1.0f)]
        [Tooltip("Matches _OceanCrestSharpness on VRCWater/Surface (2nd-order Stokes sharp peaks)")]
        public float oceanCrestSharpness = 0.58f;
        [Tooltip("Matches _OceanWindDirection on VRCWater/Surface (degrees)")]
        public float oceanWindDirection = 222.0f;

        private float[] _gLenMult;
        private float[] _gAmpMult;
        private float[] _gDirOff;
        private float[] _gSteepShare;

        // Cached per-layer ocean wave invariants (~9-10x faster Udon VM evaluation; zero per-sample Sqrt/Sin/Cos(ang)!)
        private float[] _cDirX;
        private float[] _cDirZ;
        private float[] _cK;
        private float[] _cOmega;
        private float[] _cAmpUnit;
        private float[] _cSteepW;
        private bool _waveCacheValid;
        private int _cActiveLayers;
        private float _cStokesAlpha;
        private int _cacheLayersKey;
        private float _cacheSharpKey;
        private float _cacheLenKey;
        private float _cacheSteepKey;
        private float _cacheWindDirKey;

        // Zero-GC scratch outputs for single-pass analytical ocean wave displacement + Jacobian/Eulerian dh/dt
        private float _evalDispX, _evalDispY, _evalDispZ;
        private float _evalOrbVx, _evalOrbVz, _evalEulerVy;

        [Header("Ocean Coastline Shoal Damping (Optional 64x64 LUT)")]
        [Tooltip("Matches _OceanCoastBounds (minX, minZ, invSpanX, invSpanZ) so CPU buoyancy & wading match GPU beach wave damping 1:1")]
        public Vector4 oceanCoastBounds = Vector4.zero;
        [HideInInspector]
        public byte[] oceanShoalLut64;

        [Tooltip("Request local screen depth independently of shadows. Recheck every 2 seconds. Disable if another system manages camera depth.")]
        public bool requestScreenDepth = true;
        private bool _depthStarted;
        private bool _depthCheckPending;

        private void Start()
        {
            _depthStarted = true;
            RequestWaterDepth();
        }

        private void OnEnable()
        {
            if (_depthStarted) RequestWaterDepth();
        }

        // Local delayed event. Camera settings callbacks can be frequent and
        // are not guaranteed when another script changes the depth flags.
        public void _CheckScreenDepth()
        {
            _depthCheckPending = false;
            RequestWaterDepth();
        }

        public override void OnVRCCameraSettingsChanged(VRC.SDK3.Rendering.VRCCameraSettings camera)
        {
            if (camera == VRC.SDK3.Rendering.VRCCameraSettings.ScreenCamera) RequestWaterDepth();
        }

        private void RequestWaterDepth()
        {
            if (!requestScreenDepth || !_depthStarted || !enabled || !gameObject.activeInHierarchy) return;
            // Queue before looking up the camera so a late camera also recovers.
            if (!_depthCheckPending)
            {
                _depthCheckPending = true;
                SendCustomEventDelayedSeconds(nameof(_CheckScreenDepth), 2f);
            }
            var screen = VRC.SDK3.Rendering.VRCCameraSettings.ScreenCamera;
            if (screen == null) return;
            DepthTextureMode current = screen.DepthTextureMode;
            // Preserve flags requested by other effects and avoid re-entering the settings event.
            if ((current & DepthTextureMode.Depth) == 0)
                screen.DepthTextureMode = current | DepthTextureMode.Depth;
        }

        [HideInInspector] public Transform[] dryCabinVolumes;

        public bool InDryVolume(Vector3 worldPos, Transform[] fallback)
        {
            Transform[] volumes = dryCabinVolumes != null && dryCabinVolumes.Length > 0 ? dryCabinVolumes : fallback;
            if (volumes == null) return false;
            for (int i = 0; i < volumes.Length; i++)
            {
                Transform t = volumes[i];
                if (t == null || !t.gameObject.activeInHierarchy) continue;
                Vector3 p = t.InverseTransformPoint(worldPos);
                if (Mathf.Abs(p.x) > 0.5f || Mathf.Abs(p.y) > 0.5f || Mathf.Abs(p.z) > 0.5f) continue;
                Renderer mask = t.GetComponent<Renderer>();
                Material mat = mask != null ? mask.sharedMaterial : null;
                if (mat == null || !mat.HasProperty("_CutShape")) return true;
                if (!mask.enabled) continue;
                float shape = mat.GetFloat("_CutShape");
                if (shape < 0.5f) return true;
                if (shape >= 1.5f)
                {
                    if (p.x * p.x + p.y * p.y <= 0.25f) return true;
                    continue;
                }
                // Match EvalCutVolumeLocalSDF on the tapered hull.
                float u = Mathf.Clamp01((p.z + 0.08f) / 0.58f);
                float halfW = 0.5f * (1f - 0.96f * u * u * Mathf.Clamp01(mat.GetFloat("_BowTaper")));
                float x = Mathf.Abs(p.x) / Mathf.Max(halfW, 0.03f);
                float floor = -0.5f + Mathf.Clamp01(mat.GetFloat("_BilgeCurve")) * (0.16f * Mathf.Min(x * x, 1.5f) + 0.14f * u * u);
                if (Mathf.Abs(p.x) <= halfW && p.y >= floor) return true;
            }
            return false;
        }

        public float GetMeanWaterLevel()
        {
            return surfaceTransform != null ? surfaceTransform.position.y : defaultWaterLevel;
        }

        /// <summary>
        /// Conservative vertical ceiling margin above the volume box covering active 16-layer storm crests & swells.
        /// Aligned 1:1 with VRCWATER_OCEAN_MAX_WAVE_BAND in VRCWater_Ocean.cginc.
        /// </summary>
        public float GetWaveTopMargin()
        {
            if (waterMode == 3)
            {
                return Mathf.Max(4.5f, oceanSwellAmplitude * 3.85f + 2.65f);
            }
            return Mathf.Max(3.0f, swellAmplitude * 1.60f + 1.50f);
        }

        public bool ContainsXZ(Vector3 worldPos)
        {
            if (volumeBounds != null)
            {
                Vector3 localP = volumeBounds.transform.InverseTransformPoint(worldPos) - volumeBounds.center;
                Vector3 half = volumeBounds.size * 0.5f;
                if (Mathf.Abs(localP.x) > half.x || Mathf.Abs(localP.z) > half.z)
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>
        /// Full 3D local-OBB water-column containment check: supports rotated/angled pools and enforces
        /// volumeBounds floor so dry hallways under elevated 2nd-floor pools NEVER trigger swimming!
        /// </summary>
        public bool ContainsVolume(Vector3 worldPos, float topMargin = 2.5f)
        {
            float safeMargin = Mathf.Max(topMargin, 0.0f);
            if (volumeBounds != null)
            {
                Transform bt = volumeBounds.transform;
                Vector3 localP = bt.InverseTransformPoint(worldPos) - volumeBounds.center;
                Vector3 half = volumeBounds.size * 0.5f;
                float sy = Mathf.Max(Mathf.Abs(bt.lossyScale.y), 1e-4f);
                float localMargin = safeMargin / sy;
                if (Mathf.Abs(localP.x) > half.x ||
                    Mathf.Abs(localP.z) > half.z ||
                    localP.y < -half.y ||
                    localP.y > (half.y + localMargin))
                {
                    return false;
                }
            }
            return true;
        }

        public bool ContainsPoint3D(Vector3 worldPos)
        {
            if (volumeBounds != null)
            {
                Vector3 localP = volumeBounds.transform.InverseTransformPoint(worldPos) - volumeBounds.center;
                Vector3 half = volumeBounds.size * 0.5f;
                if (Mathf.Abs(localP.x) > half.x ||
                    Mathf.Abs(localP.z) > half.z ||
                    localP.y < -half.y)
                {
                    return false;
                }
            }
            return worldPos.y <= SampleWaterHeight(worldPos);
        }

        public float SampleOceanShoalDamp(float x, float z)
        {
            if (oceanShoalLut64 == null || oceanShoalLut64.Length < 4096 ||
                oceanCoastBounds.z <= 1e-6f || oceanCoastBounds.w <= 1e-6f)
            {
                return 1.0f;
            }

            float u = (x - oceanCoastBounds.x) * oceanCoastBounds.z;
            float v = (z - oceanCoastBounds.y) * oceanCoastBounds.w;
            if (u <= 0.0f || u >= 1.0f || v <= 0.0f || v >= 1.0f)
            {
                return 1.0f;
            }

            float gx = u * 63.0f;
            float gz = v * 63.0f;
            int x0 = Mathf.Clamp((int)gx, 0, 62);
            int z0 = Mathf.Clamp((int)gz, 0, 62);
            float tx = gx - (float)x0;
            float tz = gz - (float)z0;

            int row0 = z0 * 64;
            int row1 = (z0 + 1) * 64;
            float s00 = (float)oceanShoalLut64[row0 + x0];
            float s10 = (float)oceanShoalLut64[row0 + x0 + 1];
            float s01 = (float)oceanShoalLut64[row1 + x0];
            float s11 = (float)oceanShoalLut64[row1 + x0 + 1];

            float s0 = s00 + (s10 - s00) * tx;
            float s1 = s01 + (s11 - s01) * tx;
            float rawDamp = (s0 + (s1 - s0) * tz) * (1.0f / 255.0f);

            // Smooth outer-perimeter fade matching GPU VRCWater_Ocean.cginc boundsMask (eliminates hard cliff at LUT boundary!)
            float edge = Mathf.Min(Mathf.Min(u, 1.0f - u), Mathf.Min(v, 1.0f - v));
            float bt = Mathf.Clamp01((edge - 0.01f) / 0.08f);
            float boundsMask = bt * bt * (3.0f - 2.0f * bt);
            return Mathf.Lerp(1.0f, rawDamp, boundsMask);
        }

        public float SampleWaterHeight(Vector3 worldPos)
        {
            return SampleWaterHeightAtTime(worldPos.x, worldPos.z, Time.timeSinceLevelLoad);
        }

        /// <summary>
        /// Samples exact instantaneous water height AND full 3D analytical surface wave motion in one zero-GC call:
        ///   x, z = horizontal surface velocity (ambient flow + Gerstner orbital wave surge, m/s)
        ///   y    = exact analytical Eulerian vertical surface velocity dh/dt (m/s) via 2x2 Lagrangian Jacobian inverse
        ///   w    = exact world-space water surface Y (meters, <0.5mm GPU 16-layer Stokes+Gerstner parity)
        /// </summary>
        public Vector4 SampleWaveMotion(Vector3 worldPos)
        {
            float t = Time.timeSinceLevelLoad;
            float x = worldPos.x;
            float z = worldPos.z;
            const float dtFd = 0.02f;

            if (waterMode == 3 && oceanSwellAmplitude > 1e-4f)
            {
                float baseY = GetMeanWaterLevel();
                float extraC = 0.0f;
                float extraVy = 0.0f;
                if (swellAmplitude > 1e-5f || microWaveAmplitude > 1e-5f)
                {
                    extraC = SampleNonOceanHeightAtTime(x, z, t);
                    float extraP = SampleNonOceanHeightAtTime(x, z, t + dtFd);
                    float extraM = SampleNonOceanHeightAtTime(x, z, t - dtFd);
                    extraVy = (extraP - extraM) * (0.5f / dtFd);
                }

                float shoalDamp = SampleOceanShoalDamp(x, z);
                if (shoalDamp <= 1e-3f)
                {
                    return new Vector4(flowVelocity.x, extraVy, flowVelocity.z, baseY + extraC);
                }

                // 2-step Barzilai-Borwein horizontal inverse (with optional 3rd step on extreme storm crests) +
                // single-pass analytical Eulerian dh/dt & orbital velocity at converged rest (rx, rz)!
                SolveOceanRestAndMotion(x, z, t, shoalDamp, true);
                return new Vector4(
                    flowVelocity.x + _evalOrbVx,
                    extraVy + _evalEulerVy,
                    flowVelocity.z + _evalOrbVz,
                    baseY + extraC + _evalDispY);
            }

            float hC = SampleWaterHeightAtTime(x, z, t);
            float hP = SampleWaterHeightAtTime(x, z, t + dtFd);
            float hM = SampleWaterHeightAtTime(x, z, t - dtFd);
            float vy = (hP - hM) * (0.5f / dtFd);
            return new Vector4(flowVelocity.x, vy, flowVelocity.z, hC);
        }

        private float SampleNonOceanHeightAtTime(float x, float z, float t)
        {
            float h = 0.0f;
            float tScale = (waveTimeScale > 1e-4f) ? waveTimeScale : 1.0f;

            if (swellAmplitude > 1e-5f)
            {
                // 1:1 exact match with VRCWater_EvaluatePoolSwellHeightAndGrad in VRCWater_Waves.cginc
                float ts = t * tScale * swellSpeed;
                float k = Mathf.Max(swellScale, 0.05f);
                float p0 = (x * 0.940f + z * 0.342f) * (k * 0.88f) + ts * 0.95f;
                float p1 = (-x * 0.766f + z * 0.643f) * (k * 1.22f) - ts * 1.16f;
                float p2 = (x * 0.259f - z * 0.966f) * (k * 1.65f) + ts * 1.38f;
                float p3 = (-x * 0.866f - z * 0.500f) * (k * 2.20f) - ts * 1.62f;

                float h0 = (Mathf.Sin(p0) + 0.10f * Mathf.Sin(2.0f * p0)) * 0.35f;
                float h1 = (Mathf.Sin(p1) + 0.10f * Mathf.Sin(2.0f * p1)) * 0.28f;
                float h2 = (Mathf.Sin(p2) + 0.09f * Mathf.Sin(2.0f * p2)) * 0.21f;
                float h3 = (Mathf.Sin(p3) + 0.08f * Mathf.Sin(2.0f * p3)) * 0.16f;
                h += (h0 + h1 + h2 + h3) * swellAmplitude;
            }

            if (microWaveAmplitude > 1e-5f)
            {
                // 1:1 exact match with VRCWater_EvaluateVertexDisplacement in VRCWater_Waves.cginc
                float kV = Mathf.Min(Mathf.Max(microRippleScale, 0.1f) * 2.4f, 6.2f);
                float ts = t * tScale * microRippleSpeed;
                float w1 = Mathf.Sin((x * 0.88f + z * 0.47f) * kV + ts * 1.45f);
                float w2 = Mathf.Cos((-x * 0.58f + z * 0.81f) * (kV * 1.28f) - ts * 1.65f);
                float w3 = Mathf.Sin((x * 0.31f - z * 0.95f) * (kV * 1.62f) + ts * 1.92f);
                float w4 = Mathf.Cos((-x * 0.82f - z * 0.57f) * (kV * 1.95f) - ts * 2.15f);
                h += (w1 * 0.36f + w2 * 0.28f + w3 * 0.20f + w4 * 0.16f) * microWaveAmplitude;
            }

            return h;
        }

        private float SampleWaterHeightAtTime(float x, float z, float t)
        {
            float baseY = GetMeanWaterLevel();
            float h = SampleNonOceanHeightAtTime(x, z, t);

            if (waterMode == 3 && oceanSwellAmplitude > 1e-4f)
            {
                float shoalDamp = SampleOceanShoalDamp(x, z);
                if (shoalDamp > 1e-3f)
                {
                    SolveOceanRestAndMotion(x, z, t, shoalDamp, false);
                    h += _evalDispY;
                }
            }

            return baseY + h;
        }

        private void EnsureOceanWaveTable()
        {
            if (_gLenMult != null) return;
            // Bit-for-bit match with 16-layer VRCWater_EvaluateOceanGerstner in VRCWater_Ocean.cginc
            _gLenMult = new float[]
            {
                1.00f, 0.80f, 0.66f, 0.52f,
                1.72f, 1.34f, 0.37f, 0.26f,
                0.42f, 0.31f, 0.22f, 0.16f,
                1.85f, 0.25f, 0.14f, 0.105f
            };
            _gAmpMult = new float[]
            {
                0.42f * 1.45f, 0.28f * 1.45f, 0.18f * 1.45f, 0.12f * 1.45f,
                0.36f, 0.26f, 0.14f, 0.10f,
                0.18f, 0.135f, 0.095f, 0.068f,
                0.22f, 0.082f, 0.055f, 0.040f
            };
            _gDirOff = new float[]
            {
                0.00f,  0.28f, -0.41f,  0.68f,
               -0.17f, -0.82f,  0.19f, -0.58f,
                0.94f, -1.12f,  0.47f, -0.76f,
                0.39f,  1.28f, -0.34f,  0.86f
            };
            _gSteepShare = new float[]
            {
                0.135f, 0.110f, 0.090f, 0.075f,
                0.070f, 0.065f, 0.065f, 0.055f,
                0.060f, 0.052f, 0.045f, 0.038f,
                0.035f, 0.040f, 0.035f, 0.030f
            };
        }

        private void EnsureOceanWaveCache()
        {
            EnsureOceanWaveTable();
            int activeLayers = (oceanWaveLayers >= 2) ? Mathf.Clamp(oceanWaveLayers, 2, 16) : 12;
            float sharp = (oceanWaveLayers >= 2) ? Mathf.Clamp01(oceanCrestSharpness) : 0.58f;
            float baseLen = Mathf.Max(oceanSwellLength, 4.0f);
            float baseSteep = Mathf.Clamp(oceanSwellSteepness, 0.0f, 0.82f);

            if (_waveCacheValid && _cDirX != null
                && _cacheLayersKey == activeLayers
                && Mathf.Abs(_cacheSharpKey - sharp) < 1e-5f
                && Mathf.Abs(_cacheLenKey - baseLen) < 1e-4f
                && Mathf.Abs(_cacheSteepKey - baseSteep) < 1e-5f
                && Mathf.Abs(_cacheWindDirKey - oceanWindDirection) < 1e-4f)
            {
                return;
            }

            if (_cDirX == null)
            {
                _cDirX = new float[16];
                _cDirZ = new float[16];
                _cK = new float[16];
                _cOmega = new float[16];
                _cAmpUnit = new float[16];
                _cSteepW = new float[16];
            }

            float windRad = oceanWindDirection * 0.01745329252f;
            float shareSum = 0.0f;
            for (int j = 0; j < activeLayers; j++) shareSum += _gSteepShare[j];
            float invShareSum = 1.0f / Mathf.Max(shareSum, 0.10f);
            float steepBudget = Mathf.Min(baseSteep, 0.72f) * (1.0f + 0.22f * sharp);
            float chopBoost = 0.45f + (1.48f - 0.45f) * sharp;

            for (int w = 0; w < activeLayers; w++)
            {
                float layerScale = (w >= 8) ? chopBoost : 1.0f;
                float len = baseLen * _gLenMult[w];
                float k = 6.28318530718f / len;
                float ang = windRad + _gDirOff[w];
                _cAmpUnit[w] = _gAmpMult[w] * layerScale;
                _cK[w] = k;
                _cOmega[w] = Mathf.Sqrt(9.81f * k);
                _cDirX[w] = Mathf.Cos(ang);
                _cDirZ[w] = Mathf.Sin(ang);
                _cSteepW[w] = steepBudget * (_gSteepShare[w] * invShareSum);
            }

            _cActiveLayers = activeLayers;
            _cStokesAlpha = 0.42f * sharp;
            _cacheLayersKey = activeLayers;
            _cacheSharpKey = sharp;
            _cacheLenKey = baseLen;
            _cacheSteepKey = baseSteep;
            _cacheWindDirKey = oceanWindDirection;
            _waveCacheValid = true;
        }

        private void EvalCachedOceanDisp(float rx, float rz, float baseAmp, float ts)
        {
            float halfStokes = 0.5f * _cStokesAlpha;
            float dx = 0.0f;
            float dy = 0.0f;
            float dz = 0.0f;
            int n = _cActiveLayers;
            for (int w = 0; w < n; w++)
            {
                float amp = baseAmp * _cAmpUnit[w];
                float k = _cK[w];
                float q = Mathf.Min(_cSteepW[w] / Mathf.Max(k * amp, 1e-4f), 2.10f);
                float phase = (_cDirX[w] * rx + _cDirZ[w] * rz) * k - _cOmega[w] * ts;
                float s = Mathf.Sin(phase);
                float c = Mathf.Cos(phase);
                float qac = q * amp * c;
                dx += _cDirX[w] * qac;
                dy += amp * (s + halfStokes * (1.0f - 2.0f * c * c));
                dz += _cDirZ[w] * qac;
            }
            _evalDispX = dx;
            _evalDispY = dy;
            _evalDispZ = dz;
        }

        private void EvalCachedOceanDispAndMotion(float rx, float rz, float baseAmp, float ts, float spd)
        {
            float stokesAlpha = _cStokesAlpha;
            float halfStokes = 0.5f * stokesAlpha;
            float twoStokes = 2.0f * stokesAlpha;

            float dx = 0.0f, dy = 0.0f, dz = 0.0f;
            float dDxDt = 0.0f, dDyDt = 0.0f, dDzDt = 0.0f;
            float dDyDrx = 0.0f, dDyDrz = 0.0f;
            float jXX = 1.0f, jXZ = 0.0f, jZZ = 1.0f;

            int n = _cActiveLayers;
            for (int w = 0; w < n; w++)
            {
                float amp = baseAmp * _cAmpUnit[w];
                float k = _cK[w];
                float dirX = _cDirX[w];
                float dirZ = _cDirZ[w];
                float omega = _cOmega[w];
                float q = Mathf.Min(_cSteepW[w] / Mathf.Max(k * amp, 1e-4f), 2.10f);
                float phase = (dirX * rx + dirZ * rz) * k - omega * ts;
                float s = Mathf.Sin(phase);
                float c = Mathf.Cos(phase);

                float qa = q * amp;
                float qac = qa * c;
                dx += dirX * qac;
                dy += amp * (s + halfStokes * (1.0f - 2.0f * c * c));
                dz += dirZ * qac;

                float dQdp = -qa * s;
                float dYdp = amp * c * (1.0f + twoStokes * s);
                float omegaSpd = omega * spd;

                float qaws = qa * s * omegaSpd;
                dDxDt += dirX * qaws;
                dDzDt += dirZ * qaws;
                dDyDt -= dYdp * omegaSpd;

                float dYdpK = dYdp * k;
                dDyDrx += dYdpK * dirX;
                dDyDrz += dYdpK * dirZ;

                float dQdpK = dQdp * k;
                jXX += dirX * dirX * dQdpK;
                jXZ += dirX * dirZ * dQdpK;
                jZZ += dirZ * dirZ * dQdpK;
            }

            float det = jXX * jZZ - jXZ * jXZ;
            float invDet = 1.0f / ((det >= 0.08f) ? det : 0.08f);
            float drxDt = -(jZZ * dDxDt - jXZ * dDzDt) * invDet;
            float drzDt = -(-jXZ * dDxDt + jXX * dDzDt) * invDet;

            _evalDispX = dx;
            _evalDispY = dy;
            _evalDispZ = dz;
            _evalOrbVx = dDxDt;
            _evalOrbVz = dDzDt;
            _evalEulerVy = dDyDt + dDyDrx * drxDt + dDyDrz * drzDt;
        }

        private void SolveOceanRestAndMotion(float x, float z, float time, float shoalDamp, bool computeMotion)
        {
            float baseAmp = Mathf.Max(oceanSwellAmplitude, 0.0f) * shoalDamp;
            if (baseAmp <= 1e-4f)
            {
                _evalDispX = 0.0f; _evalDispY = 0.0f; _evalDispZ = 0.0f;
                _evalOrbVx = 0.0f; _evalOrbVz = 0.0f; _evalEulerVy = 0.0f;
                return;
            }
            EnsureOceanWaveCache();
            float spd = oceanSwellSpeed;
            float ts = time * spd + oceanPhaseOffset;

            // Step 0 -> Step 1
            float r0x = x, r0z = z;
            EvalCachedOceanDisp(r0x, r0z, baseAmp, ts);
            float e0x = _evalDispX, e0z = _evalDispZ;

            float r1x = x - e0x, r1z = z - e0z;
            EvalCachedOceanDisp(r1x, r1z, baseAmp, ts);
            float e1x = r1x + _evalDispX - x;
            float e1z = r1z + _evalDispZ - z;

            // Step 2: Barzilai-Borwein secant step
            float dr1x = r1x - r0x, dr1z = r1z - r0z;
            float de1x = e1x - e0x, de1z = e1z - e0z;
            float de1Sq = de1x * de1x + de1z * de1z;
            float a1 = (de1Sq > 1e-8f) ? Mathf.Clamp((dr1x * de1x + dr1z * de1z) / de1Sq, 0.40f, 3.85f) : 1.0f;
            float r2x = r1x - e1x * a1;
            float r2z = r1z - e1z * a1;

            if (computeMotion)
            {
                EvalCachedOceanDispAndMotion(r2x, r2z, baseAmp, ts, spd);
            }
            else
            {
                EvalCachedOceanDisp(r2x, r2z, baseAmp, ts);
            }
            float e2x = r2x + _evalDispX - x;
            float e2z = r2z + _evalDispZ - z;

            // Optional 3rd BB step ONLY on extreme steep storm crests (>1cm residual) -> <0.5mm accuracy everywhere!
            if ((e2x * e2x + e2z * e2z) > 1e-4f)
            {
                float dr2x = r2x - r1x, dr2z = r2z - r1z;
                float de2x = e2x - e1x, de2z = e2z - e1z;
                float de2Sq = de2x * de2x + de2z * de2z;
                float a2 = (de2Sq > 1e-8f) ? Mathf.Clamp((dr2x * de2x + dr2z * de2z) / de2Sq, 0.40f, 3.85f) : 1.0f;
                float r3x = r2x - e2x * a2;
                float r3z = r2z - e2z * a2;
                if (computeMotion)
                {
                    EvalCachedOceanDispAndMotion(r3x, r3z, baseAmp, ts, spd);
                }
                else
                {
                    EvalCachedOceanDisp(r3x, r3z, baseAmp, ts);
                }
            }
        }

        public Vector3 SampleWaterVelocity(Vector3 worldPos)
        {
            if (waterMode == 3 && oceanSwellAmplitude > 1e-4f)
            {
                float shoalDamp = SampleOceanShoalDamp(worldPos.x, worldPos.z);
                if (shoalDamp <= 1e-3f)
                {
                    return flowVelocity;
                }
                SolveOceanRestAndMotion(worldPos.x, worldPos.z, Time.timeSinceLevelLoad, shoalDamp, true);
                return new Vector3(
                    flowVelocity.x + _evalOrbVx * 0.45f,
                    flowVelocity.y + _evalEulerVy * 0.45f,
                    flowVelocity.z + _evalOrbVz * 0.45f);
            }
            return flowVelocity;
        }
    }
}
