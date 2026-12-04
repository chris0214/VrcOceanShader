using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace VRCWater.Udon
{
    /// <summary>
    /// VRChat-native 3D Spatial Water Acoustic Controller:
    /// - Closest-point 3D waterline / pool-coping / shoreline emitter tracking
    /// - Stereo shore-tangent rolling surf emitters locked to the 0.215 Hz (4.65s) coastal surf cycle
    /// - Continuous velocity-modulated 3D wading & swimming laminar-bubble swish loop
    /// - Dual round-robin 3D foley emitters (footsteps, hand skims, plunges, prop impacts, surface breach)
    /// - Smooth underwater head-submersion crossfade + CutMask dry-cabin / sunken-observatory acoustic ducking
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class VRCWaterSpatialAudio : UdonSharpBehaviour
    {
        [Header("Core Water References")]
        public VRCWaterZone waterZone;
        [Tooltip("Optional Ocean FFT controller used to scale coastal surf loudness with Beaufort wind")]
        public VRCWaterOceanFFTController oceanController;
        [Tooltip("Optional CutMask dry-cabin / sunken-observatory box transforms (suppresses underwater state & muffles exterior water)")]
        public Transform[] dryCabinVolumes;

        [Header("3D Spatial Looping Sources")]
        [Tooltip("Tracks closest 3D point on pool edge, lakeshore, or ocean surf line")]
        public AudioSource edgeLapSource;
        [Tooltip("Ocean only: left shore-tangent rolling surf source")]
        public AudioSource surfLeftSource;
        [Tooltip("Ocean only: right shore-tangent rolling surf source")]
        public AudioSource surfRightSource;
        [Tooltip("Player waterline continuous wading / swimming movement loop")]
        public AudioSource wadeSwishSource;
        [Tooltip("Sub-aquatic hydrophone loop crossfaded when head is underwater")]
        public AudioSource underwaterLoopSource;

        [Header("3D Round-Robin Foley Sources")]
        public AudioSource foleySourceA;
        public AudioSource foleySourceB;

        [Header("Water Audio Clips (Built-in Bubble Synthesis or Custom Studio WAV/OGG)")]
        public AudioClip edgeLapClip;
        public AudioClip oceanSurfClip;
        public AudioClip wadeSwishClip;
        public AudioClip underwaterClip;
        public AudioClip stepClipA;
        public AudioClip stepClipB;
        public AudioClip handSkimClip;
        public AudioClip plungeClip;
        public AudioClip propSplashClip;
        public AudioClip surfaceBreachClip;

        [Header("Spatial Mix & Attenuation")]
        public bool muteAllWaterAudio = false;
        [Range(0.0f, 1.5f)]
        public float masterVolume = 0.85f;
        [Range(0.0f, 1.5f)]
        public float ambientEdgeVolume = 0.42f;
        [Range(0.0f, 1.5f)]
        public float oceanSurfVolume = 0.58f;
        [Range(0.0f, 1.5f)]
        public float wadeSwishVolume = 0.52f;
        [Range(0.0f, 1.5f)]
        public float foleyVolume = 0.78f;
        [Range(0.0f, 1.5f)]
        public float underwaterVolume = 0.56f;
        [Range(4.0f, 90.0f)]
        public float maxAudibleDistance = 32.0f;

        private VRCPlayerApi _localPlayer;
        private bool _foleyToggle;
        private bool _wasHeadUnderwater;
        private float _underwaterDwellTime;
        private float _underwaterBlend;
        private float _dryCabinMuffle = 1.0f;

        // Smoothed continuous wading/swimming state reported by FluxController or fallback player velocity
        private Vector3 _reportedMotionPos;
        private float _reportedMotionSpeed;
        private float _reportedSubmersion;
        private float _reportFreshTimer;
        private float _smoothSwishGain;
        private float _smoothSwishPitch = 1.0f;

        // Scratch shoreline solver outputs
        private Vector3 _closestEdgePos;
        private Vector3 _shoreTangent = Vector3.right;
        private float _edgeDistance;
        private bool _playerInsideWaterXZ;

        private void Start()
        {
            _localPlayer = Networking.LocalPlayer;
            InitLoopSource(edgeLapSource, edgeLapClip, 0.90f, 1.4f, maxAudibleDistance);
            InitLoopSource(surfLeftSource, oceanSurfClip, 0.92f, 3.5f, Mathf.Max(maxAudibleDistance * 1.6f, 48.0f));
            InitLoopSource(surfRightSource, oceanSurfClip, 0.92f, 3.5f, Mathf.Max(maxAudibleDistance * 1.6f, 48.0f));
            InitLoopSource(wadeSwishSource, wadeSwishClip, 0.78f, 0.85f, 14.0f);
            InitLoopSource(underwaterLoopSource, underwaterClip, 0.0f, 1.0f, 16.0f);
            InitFoleySource(foleySourceA, 0.88f, 1.2f, 22.0f);
            InitFoleySource(foleySourceB, 0.88f, 1.2f, 22.0f);
        }

        private void InitLoopSource(AudioSource src, AudioClip clip, float spatial, float minDist, float maxDist)
        {
            if (src == null) return;
            if (clip != null && src.clip == null)
            {
                src.clip = clip;
            }
            src.loop = true;
            src.playOnAwake = false;
            src.spatialBlend = spatial;
            src.rolloffMode = AudioRolloffMode.Logarithmic;
            src.minDistance = minDist;
            src.maxDistance = maxDist;
            src.dopplerLevel = 0.0f;
            src.volume = 0.0f;
        }

        private void InitFoleySource(AudioSource src, float spatial, float minDist, float maxDist)
        {
            if (src == null) return;
            src.loop = false;
            src.playOnAwake = false;
            src.spatialBlend = spatial;
            src.rolloffMode = AudioRolloffMode.Logarithmic;
            src.minDistance = minDist;
            src.maxDistance = maxDist;
            src.dopplerLevel = 0.0f;
        }

        public bool IsPointInDryCabin(Vector3 worldPos)
        {
            if (dryCabinVolumes == null) return false;
            int count = dryCabinVolumes.Length;
            for (int i = 0; i < count; i++)
            {
                Transform t = dryCabinVolumes[i];
                if (t == null || !t.gameObject.activeInHierarchy) continue;
                Vector3 lp = t.InverseTransformPoint(worldPos);
                if (Mathf.Abs(lp.x) <= 0.50f && Mathf.Abs(lp.y) <= 0.50f && Mathf.Abs(lp.z) <= 0.50f)
                {
                    return true;
                }
            }
            return false;
        }

        public void ReportContinuousMotion(Vector3 waterlineWorldPos, float limbOrBodySpeed, float submersionMeters)
        {
            _reportedMotionPos = waterlineWorldPos;
            _reportedMotionSpeed = Mathf.Clamp(Mathf.Max(_reportedMotionSpeed, limbOrBodySpeed), 0.0f, 6.0f);
            _reportedSubmersion = submersionMeters;
            _reportFreshTimer = 0.12f;
        }

        public void PlayFootstepSplash(Vector3 worldPos, float intensity, bool isLeft)
        {
            AudioClip c = isLeft
                ? (stepClipA != null ? stepClipA : stepClipB)
                : (stepClipB != null ? stepClipB : stepClipA);
            if (c == null) c = handSkimClip;
            PlayFoleyOneShot(c, worldPos, Mathf.Clamp(intensity, 0.14f, 0.88f), 0.91f, 1.09f);
        }

        public void PlayHandSkim(Vector3 worldPos, float intensity)
        {
            AudioClip c = handSkimClip != null ? handSkimClip : stepClipA;
            PlayFoleyOneShot(c, worldPos, Mathf.Clamp(intensity, 0.12f, 0.80f), 0.96f, 1.18f);
        }

        public void PlayPlungeSplash(Vector3 worldPos, float intensity, bool isProp)
        {
            AudioClip c = isProp
                ? (propSplashClip != null ? propSplashClip : plungeClip)
                : (plungeClip != null ? plungeClip : propSplashClip);
            PlayFoleyOneShot(c, worldPos, Mathf.Clamp(intensity, 0.22f, 1.0f), 0.86f, 1.06f);
        }

        private void PlayFoleyOneShot(AudioClip clip, Vector3 worldPos, float gain, float pitchMin, float pitchMax)
        {
            if (muteAllWaterAudio || clip == null || masterVolume <= 1e-3f || foleyVolume <= 1e-3f)
            {
                return;
            }

            AudioSource src = null;
            if (foleySourceA != null && !foleySourceA.isPlaying)
            {
                src = foleySourceA;
                _foleyToggle = false;
            }
            else if (foleySourceB != null && !foleySourceB.isPlaying)
            {
                src = foleySourceB;
                _foleyToggle = true;
            }
            else
            {
                src = _foleyToggle
                    ? (foleySourceA != null ? foleySourceA : foleySourceB)
                    : (foleySourceB != null ? foleySourceB : foleySourceA);
                _foleyToggle = !_foleyToggle;
            }
            if (src == null) return;

            float muffle = (_underwaterBlend > 0.5f) ? 0.52f : _dryCabinMuffle;
            float vol = Mathf.Clamp01(gain * foleyVolume * masterVolume * muffle);
            if (vol <= 0.004f) return;

            src.transform.position = worldPos;
            src.pitch = Random.Range(pitchMin, pitchMax);
            src.PlayOneShot(clip, vol);
        }

        private void Update()
        {
            if (waterZone == null) return;

            if (muteAllWaterAudio || masterVolume <= 1e-3f)
            {
                SilenceAllLoops();
                return;
            }

            if (!Utilities.IsValid(_localPlayer))
            {
                _localPlayer = Networking.LocalPlayer;
                if (!Utilities.IsValid(_localPlayer)) return;
            }

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 1e-5f) return;

            Vector3 feet = _localPlayer.GetPosition();
            VRCPlayerApi.TrackingData head = _localPlayer.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
            Vector3 headPos = head.position;

            bool headInDryCabin = IsPointInDryCabin(headPos);
            bool feetInDryCabin = headInDryCabin || IsPointInDryCabin(feet + Vector3.up * 0.25f);
            float targetCabinMuffle = headInDryCabin ? 0.34f : 1.0f;
            _dryCabinMuffle = Mathf.MoveTowards(_dryCabinMuffle, targetCabinMuffle, dt * 3.5f);

            float waveTopMargin = waterZone.GetWaveTopMargin();
            bool headInZone = waterZone.ContainsVolume(headPos, waveTopMargin + 2.0f);
            float meanWaterY = waterZone.GetMeanWaterLevel();
            // Vertical band early-out: players on high cliffs/piers skip 16-layer wave height evaluation!
            float headWaterY = (headInZone && Mathf.Abs(headPos.y - meanWaterY) < waveTopMargin + 1.5f)
                ? waterZone.SampleWaterHeight(headPos)
                : meanWaterY;
            bool headUnderwater = !headInDryCabin && headInZone && (headPos.y < headWaterY - 0.02f);

            if (headUnderwater)
            {
                _underwaterDwellTime += dt;
            }
            else
            {
                if (_wasHeadUnderwater && _underwaterDwellTime > 0.28f && surfaceBreachClip != null)
                {
                    Vector3 breachPos = new Vector3(headPos.x, headWaterY + 0.04f, headPos.z);
                    PlayFoleyOneShot(surfaceBreachClip, breachPos, Mathf.Clamp01(0.45f + _underwaterDwellTime * 0.35f), 0.94f, 1.08f);
                }
                _underwaterDwellTime = 0.0f;
            }
            _wasHeadUnderwater = headUnderwater;

            float targetUw = headUnderwater ? 1.0f : 0.0f;
            _underwaterBlend = Mathf.MoveTowards(_underwaterBlend, targetUw, dt * 3.8f);
            float surfaceDuck = Mathf.Lerp(1.0f, 0.16f, _underwaterBlend) * _dryCabinMuffle;

            // 1. Solve Closest 3D Water Edge / Shoreline Point & Tangent
            SolveClosestWaterEdge(headPos, head.rotation, meanWaterY);

            float maxDist = Mathf.Max(maxAudibleDistance, 6.0f);
            float distFade = 1.0f - Mathf.Clamp01((_edgeDistance - 1.5f) / Mathf.Max(maxDist - 1.5f, 2.0f));
            distFade = distFade * distFade * (3.0f - 2.0f * distFade);

            // 2. Drive 3D Edge / Shoreline Lapping Loop
            if (edgeLapSource != null)
            {
                SyncClipIfAssigned(edgeLapSource, edgeLapClip);
                edgeLapSource.transform.position = _closestEdgePos;
                // Directional 3D edge on dry land (0.90) -> enveloping surrounding water field inside pool/lake (0.32)
                float targetSpatial = _playerInsideWaterXZ ? 0.34f : 0.90f;
                edgeLapSource.spatialBlend = Mathf.MoveTowards(edgeLapSource.spatialBlend, targetSpatial, dt * 1.8f);

                float lapGain = distFade * ambientEdgeVolume * masterVolume * surfaceDuck;
                DriveLoopSource(edgeLapSource, lapGain, 1.0f);
            }

            // 3. Drive Ocean Stereo Phased Rolling Surf Sources (0.215 Hz = 4.65s GPU Coastal Surf Cycle!)
            bool isOcean = (waterZone.waterMode == 3);
            if (isOcean && (surfLeftSource != null || surfRightSource != null))
            {
                float beaufortFactor = 0.72f;
                if (oceanController != null)
                {
                    // Smoothly scale surf loudness from continuous windSpeed (zero step jump during weather morphs!)
                    beaufortFactor = Mathf.Lerp(0.32f, 1.25f, Mathf.Clamp01((oceanController.windSpeed - 2.0f) / 26.0f));
                }
                else
                {
                    beaufortFactor = Mathf.Lerp(0.35f, 1.20f, Mathf.Clamp01(waterZone.oceanSwellAmplitude / 1.1f));
                }

                float surfDistMax = Mathf.Max(maxDist * 1.65f, 48.0f);
                float surfFade = 1.0f - Mathf.Clamp01((_edgeDistance - 3.0f) / Mathf.Max(surfDistMax - 3.0f, 4.0f));
                surfFade = surfFade * surfFade * (3.0f - 2.0f * surfFade);

                // 0.215 Hz synced to Time.timeSinceLevelLoad matching VRCWater_Ocean.cginc breaking surf swell frequency!
                float surfPhase = Time.timeSinceLevelLoad * (0.215f * 6.2831853f);
                float envL = 0.62f + 0.38f * Mathf.Sin(surfPhase - 0.55f);
                float envR = 0.62f + 0.38f * Mathf.Sin(surfPhase + 0.55f);
                float baseSurfGain = surfFade * beaufortFactor * oceanSurfVolume * masterVolume * surfaceDuck;

                if (surfLeftSource != null)
                {
                    SyncClipIfAssigned(surfLeftSource, oceanSurfClip);
                    surfLeftSource.transform.position = _closestEdgePos - _shoreTangent * 13.5f;
                    DriveLoopSource(surfLeftSource, baseSurfGain * envL, 0.96f + 0.06f * envL);
                }
                if (surfRightSource != null)
                {
                    SyncClipIfAssigned(surfRightSource, oceanSurfClip);
                    surfRightSource.transform.position = _closestEdgePos + _shoreTangent * 13.5f;
                    DriveLoopSource(surfRightSource, baseSurfGain * envR, 0.98f + 0.06f * envR);
                }
            }
            else
            {
                DriveLoopSource(surfLeftSource, 0.0f, 1.0f);
                DriveLoopSource(surfRightSource, 0.0f, 1.0f);
            }

            // 4. Drive Continuous 3D Wading / Swimming Laminar-Bubble Swish Loop
            float activeMoveSpeed = 0.0f;
            Vector3 swishPos = new Vector3(feet.x, meanWaterY, feet.z);
            if (_reportFreshTimer > 0.0f)
            {
                _reportFreshTimer -= dt;
                if (!feetInDryCabin && _reportedSubmersion > 0.02f)
                {
                    activeMoveSpeed = _reportedMotionSpeed;
                    swishPos = _reportedMotionPos;
                }
                _reportedMotionSpeed = Mathf.MoveTowards(_reportedMotionSpeed, 0.0f, dt * 6.0f);
                if (_reportFreshTimer <= 0.0f)
                {
                    _reportedSubmersion = 0.0f;
                }
            }
            else if (!feetInDryCabin && waterZone.ContainsVolume(feet, waveTopMargin))
            {
                float sub = waterZone.SampleWaterHeight(feet) - feet.y;
                if (sub > 0.05f)
                {
                    Vector3 pv = _localPlayer.GetVelocity();
                    activeMoveSpeed = Mathf.Sqrt(pv.x * pv.x + pv.z * pv.z);
                    swishPos = new Vector3(feet.x, meanWaterY, feet.z);
                }
            }

            float targetSwish = (activeMoveSpeed > 0.09f)
                ? Mathf.Clamp01((activeMoveSpeed - 0.09f) / 2.25f) * wadeSwishVolume * masterVolume * Mathf.Lerp(1.0f, 0.55f, _underwaterBlend)
                : 0.0f;
            _smoothSwishGain = Mathf.MoveTowards(_smoothSwishGain, targetSwish, dt * 3.2f);
            float targetPitch = Mathf.Lerp(0.88f, 1.14f, Mathf.Clamp01(activeMoveSpeed / 2.8f));
            _smoothSwishPitch = Mathf.Lerp(_smoothSwishPitch, targetPitch, 1.0f - Mathf.Exp(-8.0f * dt));

            if (wadeSwishSource != null)
            {
                SyncClipIfAssigned(wadeSwishSource, wadeSwishClip);
                wadeSwishSource.transform.position = swishPos;
                DriveLoopSource(wadeSwishSource, _smoothSwishGain, _smoothSwishPitch);
            }

            // 5. Drive Sub-Aquatic Underwater Hydrophone Loop
            if (underwaterLoopSource != null)
            {
                SyncClipIfAssigned(underwaterLoopSource, underwaterClip);
                underwaterLoopSource.transform.position = headPos;
                float uwGain = _underwaterBlend * underwaterVolume * masterVolume;
                DriveLoopSource(underwaterLoopSource, uwGain, 1.0f);
            }
        }

        private void SolveClosestWaterEdge(Vector3 headPos, Quaternion headRot, float waterY)
        {
            // Ocean shoreline tracking via 64x64 Coastline Shoal LUT gradient walk
            if (waterZone.waterMode == 3
                && waterZone.oceanShoalLut64 != null
                && waterZone.oceanShoalLut64.Length >= 4096
                && waterZone.oceanCoastBounds.z > 1e-6f)
            {
                float px = headPos.x;
                float pz = headPos.z;
                float s0 = waterZone.SampleOceanShoalDamp(px, pz);
                _playerInsideWaterXZ = (s0 > 0.12f);

                const float eps = 4.5f;
                float sx1 = waterZone.SampleOceanShoalDamp(px + eps, pz);
                float sx0 = waterZone.SampleOceanShoalDamp(px - eps, pz);
                float sz1 = waterZone.SampleOceanShoalDamp(px, pz + eps);
                float sz0 = waterZone.SampleOceanShoalDamp(px, pz - eps);

                Vector2 grad = new Vector2(sx1 - sx0, sz1 - sz0) / (2.0f * eps);
                float gLen = grad.magnitude;
                if (gLen > 1e-4f)
                {
                    Vector2 nDir = grad / gLen;
                    _shoreTangent = new Vector3(-nDir.y, 0.0f, nDir.x);
                    // Walk along gradient toward surf breaking contour (shoalDamp ~ 0.28)
                    float stepMeters = Mathf.Clamp((0.28f - s0) / Mathf.Max(gLen, 0.012f), -22.0f, 22.0f);
                    float ex = px + nDir.x * stepMeters;
                    float ez = pz + nDir.y * stepMeters;
                    _closestEdgePos = new Vector3(ex, waterY + 0.08f, ez);
                    _edgeDistance = Vector3.Distance(headPos, _closestEdgePos);
                    if (_playerInsideWaterXZ)
                    {
                        _edgeDistance = Mathf.Min(_edgeDistance, Mathf.Abs(headPos.y - waterY));
                    }
                    return;
                }

                // Zero local gradient inside Ocean mode:
                // - s0 <= 0.50 -> inland beach OR flat shallow lagoon; run wide 14m/28m probe toward nearest surf contour
                //   instead of falling through to the 640m Ocean BoxCollider!
                if (s0 <= 0.50f)
                {
                    for (int r = 0; r < 2; r++)
                    {
                        float pr = (r == 0) ? 14.0f : 28.0f;
                        float rx1 = waterZone.SampleOceanShoalDamp(px + pr, pz);
                        float rx0 = waterZone.SampleOceanShoalDamp(px - pr, pz);
                        float rz1 = waterZone.SampleOceanShoalDamp(px, pz + pr);
                        float rz0 = waterZone.SampleOceanShoalDamp(px, pz - pr);
                        Vector2 rg = new Vector2(rx1 - rx0, rz1 - rz0);
                        float rLen = rg.magnitude;
                        if (rLen > 1e-3f)
                        {
                            Vector2 rDir = rg / rLen;
                            _shoreTangent = new Vector3(-rDir.y, 0.0f, rDir.x);
                            _closestEdgePos = new Vector3(px + rDir.x * pr, waterY + 0.08f, pz + rDir.y * pr);
                            _edgeDistance = Vector3.Distance(headPos, _closestEdgePos);
                            _playerInsideWaterXZ = (s0 > 0.12f);
                            return;
                        }
                    }
                    _playerInsideWaterXZ = (s0 > 0.12f);
                    _closestEdgePos = new Vector3(px, waterY, pz);
                    _edgeDistance = _playerInsideWaterXZ
                        ? Mathf.Max(0.0f, Mathf.Abs(headPos.y - waterY) - 1.2f)
                        : Mathf.Max(maxAudibleDistance * 1.65f, 52.0f);
                    return;
                }

                // Far offshore in open deep water (s0 > 0.50 everywhere): smooth open-water lapping without BoxCollider distortion
                if (s0 > 0.50f)
                {
                    _playerInsideWaterXZ = true;
                    Vector3 fFwd = headRot * Vector3.forward;
                    fFwd.y = 0.0f;
                    if (fFwd.sqrMagnitude > 1e-4f) fFwd.Normalize();
                    else fFwd = Vector3.forward;
                    _closestEdgePos = new Vector3(px + fFwd.x * 2.0f, waterY + 0.05f, pz + fFwd.z * 2.0f);
                    _edgeDistance = Mathf.Max(0.0f, Mathf.Abs(headPos.y - waterY) - 1.5f);
                    _shoreTangent = new Vector3(-fFwd.z, 0.0f, fFwd.x);
                    return;
                }
            }

            // Pool / Lake BoxCollider boundary closest-point tracking
            BoxCollider box = waterZone.volumeBounds;
            if (box != null)
            {
                Bounds b = box.bounds;
                float minX = b.min.x + 0.12f;
                float maxX = b.max.x - 0.12f;
                float minZ = b.min.z + 0.12f;
                float maxZ = b.max.z - 0.12f;
                if (minX > maxX) { float mid = 0.5f * (b.min.x + b.max.x); minX = mid; maxX = mid; }
                if (minZ > maxZ) { float mid = 0.5f * (b.min.z + b.max.z); minZ = mid; maxZ = mid; }

                bool insideXZ = (headPos.x >= b.min.x && headPos.x <= b.max.x && headPos.z >= b.min.z && headPos.z <= b.max.z);
                bool insideVert = (headPos.y >= b.min.y - 1.0f && headPos.y <= b.max.y + 4.5f);
                _playerInsideWaterXZ = insideXZ && insideVert;

                if (!insideXZ)
                {
                    float cx = Mathf.Clamp(headPos.x, minX, maxX);
                    float cz = Mathf.Clamp(headPos.z, minZ, maxZ);
                    _closestEdgePos = new Vector3(cx, waterY + 0.04f, cz);
                    _edgeDistance = Vector3.Distance(headPos, _closestEdgePos);
                    Vector3 toWater = _closestEdgePos - new Vector3(headPos.x, waterY + 0.04f, headPos.z);
                    if (toWater.sqrMagnitude > 1e-4f)
                    {
                        toWater.Normalize();
                        _shoreTangent = new Vector3(-toWater.z, 0.0f, toWater.x);
                    }
                    return;
                }
                else
                {
                    Vector3 fwd = headRot * Vector3.forward;
                    fwd.y = 0.0f;
                    if (fwd.sqrMagnitude > 1e-4f) fwd.Normalize();
                    else fwd = Vector3.forward;
                    float cx = Mathf.Clamp(headPos.x + fwd.x * 1.35f, minX, maxX);
                    float cz = Mathf.Clamp(headPos.z + fwd.z * 1.35f, minZ, maxZ);
                    _closestEdgePos = new Vector3(cx, waterY + 0.04f, cz);
                    _edgeDistance = insideVert ? Mathf.Max(0.0f, Mathf.Abs(headPos.y - waterY) - 1.2f) : Vector3.Distance(headPos, _closestEdgePos);
                    _shoreTangent = new Vector3(-fwd.z, 0.0f, fwd.x);
                    return;
                }
            }

            // Unbounded open water fallback
            _playerInsideWaterXZ = true;
            Vector3 flatFwd = headRot * Vector3.forward;
            flatFwd.y = 0.0f;
            if (flatFwd.sqrMagnitude > 1e-4f) flatFwd.Normalize();
            else flatFwd = Vector3.forward;
            _closestEdgePos = new Vector3(headPos.x + flatFwd.x * 2.0f, waterY + 0.05f, headPos.z + flatFwd.z * 2.0f);
            _edgeDistance = Mathf.Max(0.0f, Mathf.Abs(headPos.y - waterY) - 1.5f);
            _shoreTangent = new Vector3(-flatFwd.z, 0.0f, flatFwd.x);
        }

        private void SyncClipIfAssigned(AudioSource src, AudioClip clip)
        {
            if (src != null && clip != null && src.clip != clip)
            {
                bool wasPlaying = src.isPlaying;
                src.clip = clip;
                if (wasPlaying) src.Play();
            }
        }

        private void DriveLoopSource(AudioSource src, float targetVol, float pitch)
        {
            if (src == null) return;
            float clamped = (src.clip != null) ? Mathf.Clamp01(targetVol) : 0.0f;
            src.volume = clamped;
            src.pitch = pitch;

            if (clamped > 0.003f)
            {
                if (!src.isPlaying)
                {
                    src.Play();
                }
            }
            else if (src.isPlaying)
            {
                src.Stop();
            }
        }

        private void SilenceAllLoops()
        {
            DriveLoopSource(edgeLapSource, 0.0f, 1.0f);
            DriveLoopSource(surfLeftSource, 0.0f, 1.0f);
            DriveLoopSource(surfRightSource, 0.0f, 1.0f);
            DriveLoopSource(wadeSwishSource, 0.0f, 1.0f);
            DriveLoopSource(underwaterLoopSource, 0.0f, 1.0f);
        }

        private void OnDisable()
        {
            SilenceAllLoops();
        }
    }
}
