using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon.Common;

namespace VRCWater.Udon
{
    /// <summary>
    /// Local player water interaction: shallow wading resistance, deep-water gentle buoyancy,
    /// head-gaze 3D swimming, and Jump-to-surface. Restores original player locomotion cleanly on exit.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class VRCWaterPlayerSwim : UdonSharpBehaviour
    {
        [Header("Underwater Ambience & Lens Droplets")]
        [Tooltip("Optional looping AudioSource for muffled underwater ambience")]
        public AudioSource underwaterAmbienceSource;

        [Range(0.0f, 1.0f)]
        public float maxUnderwaterAudioVolume = 0.55f;

        [Tooltip("Duration (seconds) wet glass bokeh mist & sliding water droplets cling to lens after surfacing")]
        public float lensDropletDuration = 4.2f;

        [Header("Water Reference")]
        public VRCWaterZone waterZone;

        [Tooltip("Optional UnderwaterVolume GameObject: automatically culled when player head is far above water in Play Mode")]
        public GameObject underwaterVolumeObject;

        [Tooltip("Optional CutMask dry-cabin / sunken-observatory box transforms (keeps dry air pockets walkable & dry below water level)")]
        public Transform[] dryCabinVolumes;

        [Header("Wading & Swimming Thresholds")]
        [Tooltip("Foot submersion depth above which wading resistance starts (meters)")]
        public float wadeStartDepth = 0.10f;

        [Tooltip("Foot submersion depth above which free 3D swimming activates (meters)")]
        public float swimStartDepth = 1.05f;

        [Header("Locomotion & Jump Tuning")]
        [Tooltip("Check this box to PREVENT this script from enabling jumping when a world leaves JumpImpulse at 0. Leave unchecked (default) for automatic Space-bar jumping.")]
        public bool disableAutoWorldJump = false;

        [Tooltip("Default VRChat JumpImpulse applied when the world has Jump disabled (0). Standard VRChat world jump is 3.0.")]
        public float defaultJumpImpulse = 3.2f;

        [Range(0.2f, 1.0f)]
        public float maxWadeSpeedMultiplier = 0.62f;

        [Tooltip("Forward/strafe swim speed in m/s (subsonic relative to 3.26 m/s pool waves so bow waves roll ahead!)")]
        public float swimSpeed = 2.2f;

        [Tooltip("Upward swim velocity while holding Jump in deep water (m/s)")]
        public float swimUpSpeed = 2.2f;

        [Tooltip("Upward vault/hop speed when pressing Jump right at the water surface (helps climb onto pool coping or splash-hop)")]
        public float surfaceHopSpeed = 3.65f;

        [Tooltip("Gentle upward buoyancy acceleration when idle underwater")]
        public float passiveBuoyancyAccel = 1.35f;

        [Tooltip("Reduced gravity multiplier while swimming (0 = weightless)")]
        public float swimGravityStrength = 0.08f;

        [Tooltip("Water velocity smoothing rate")]
        public float velocityResponse = 5.5f;

        [Header("Ocean & Surface Real-Time Wave Buoyancy (Creator Configurable)")]
        [Tooltip("Check this box to DISABLE physical wave-bobbing buoyancy and fall back to simple low-gravity swimming. Unchecked (default) floats live with waves.")]
        public bool disableWaveBuoyancy = false;

        [Tooltip("Target eye clearance above the instantaneous wave surface as a fraction of avatar eye height (0.18 = head & chin cleanly above waves for all avatar sizes!)")]
        [Range(0.06f, 0.40f)]
        public float floatHeadClearanceRatio = 0.18f;

        [Tooltip("Extra fixed vertical clearance (meters) above waves so storm crests & chop never splash over the camera.")]
        [Range(0.0f, 0.45f)]
        public float extraHeadClearanceMeters = 0.05f;

        [Tooltip("Real-time wave tracking snappiness (0 = soft cushioned spring bobbing, 0.80 = responsive real-time default, 1.0 = ultra-tight instant storm wave lock!).")]
        [Range(0.0f, 1.0f)]
        public float waveFollowSnappiness = 0.80f;

        [Tooltip("Archimedes buoyant restoring stiffness (1/s^2). Higher tracks steep storm swells tighter; 24-36 keeps head locked over 3-4m storm crests.")]
        [Range(6.0f, 40.0f)]
        public float waveBuoyancyStiffness = 28.0f;

        [Tooltip("Hydrodynamic vertical velocity damping (1/s) relative to moving wave surface dh/dt (prevents pogo bouncing after jumping in!).")]
        [Range(2.0f, 16.0f)]
        public float waveBuoyancyDamping = 10.5f;

        [Tooltip("Fraction of Gerstner horizontal orbital wave surge applied while floating on ocean swells (forward on crests, back in troughs).")]
        [Range(0.0f, 1.0f)]
        public float oceanWaveOrbitalFollow = 0.42f;

        [Tooltip("Check to DISABLE storm anti-submersion head rescue (allows huge storm crests to temporarily wash over the player's head). Unchecked (default) keeps head above storm waves!")]
        public bool disableHeadAboveGuard = false;

        [Tooltip("Check to PREVENT players from diving underwater by looking down + W (locks players to floating on the surface — great for ocean hangouts & storm survival maps!).")]
        public bool disableVoluntaryDive = false;

        [HideInInspector]
        public int buoyancyConfigVersion = 2;

        private VRCPlayerApi _localPlayer;
        private bool _savedDefaults;
        private bool _wasInWater;
        private bool _isSwimming;
        private bool _isDivingUnderwater;

        private float _origWalkSpeed;
        private float _origRunSpeed;
        private float _origStrafeSpeed;
        private float _origJumpImpulse;
        private float _origGravity;

        private float _moveForwardInput;
        private float _moveRightInput;
        private bool _jumpHeld;
        private bool _jumpJustPressed;
        private float _surfaceHopCooldown;
        private bool _ensuredWorldJump;

        private int _idGlobalLensWetness;
        private float _lensWetness;
        private bool _pushedLensWetness;
        private float _underwaterAudioBlend;
        private bool _hasAppliedLocomotion;
        private float _lastAppliedWalk;
        private float _lastAppliedRun;
        private float _lastAppliedStrafe;
        private float _lastAppliedJump;
        private float _lastAppliedGrav;

        private void Start()
        {
            _localPlayer = Networking.LocalPlayer;
            _idGlobalLensWetness = VRCShader.PropertyToID("_UdonVRCWater_LensWetness");
            CachePlayerDefaults();

            if (underwaterAmbienceSource != null)
            {
                underwaterAmbienceSource.volume = 0.0f;
                underwaterAmbienceSource.loop = true;
            }
        }

        private void CachePlayerDefaults(bool forceRefresh = false)
        {
            if (!Utilities.IsValid(_localPlayer))
            {
                return;
            }
            if (_savedDefaults && !forceRefresh && _origRunSpeed > 0.05f)
            {
                return;
            }
            float walk = _localPlayer.GetWalkSpeed();
            float run = _localPlayer.GetRunSpeed();
            float curGrav = _localPlayer.GetGravityStrength();
            if (run <= 0.05f && _savedDefaults)
            {
                return;
            }
            // Multi-pool transition guard: never snapshot another pool's swimming OR wading speeds/gravity as dry-land defaults!
            if (forceRefresh && _savedDefaults)
            {
                if (curGrav <= (swimGravityStrength + 0.08f) && _origGravity > (swimGravityStrength + 0.15f))
                {
                    return;
                }
                if (_origWalkSpeed > 0.1f && walk < _origWalkSpeed * 0.92f && run < _origRunSpeed * 0.92f)
                {
                    return;
                }
            }
            _origWalkSpeed = walk;
            _origRunSpeed = run;
            _origStrafeSpeed = _localPlayer.GetStrafeSpeed();
            float curJump = _localPlayer.GetJumpImpulse();
            if (!disableAutoWorldJump && curJump <= 0.05f)
            {
                float safeJump = (defaultJumpImpulse > 0.05f) ? defaultJumpImpulse : 3.2f;
                _localPlayer.SetJumpImpulse(safeJump);
                curJump = safeJump;
                if (_localPlayer.GetJumpImpulse() > 0.05f)
                {
                    _ensuredWorldJump = true;
                }
            }
            _origJumpImpulse = curJump;
            _origGravity = curGrav;
            _savedDefaults = true;
        }

        public override void OnPlayerRespawn(VRCPlayerApi player)
        {
            if (!Utilities.IsValid(player) || !player.isLocal) return;
            _localPlayer = player;
            _ensuredWorldJump = false;
            if (!disableAutoWorldJump && _localPlayer.GetJumpImpulse() <= 0.05f)
            {
                float safeJump = (defaultJumpImpulse > 0.05f) ? defaultJumpImpulse : 3.2f;
                _localPlayer.SetJumpImpulse(safeJump);
                _origJumpImpulse = safeJump;
                if (_localPlayer.GetJumpImpulse() > 0.05f)
                {
                    _ensuredWorldJump = true;
                }
            }
        }

        public override void InputMoveVertical(float value, UdonInputEventArgs args)
        {
            _moveForwardInput = value;
        }

        public override void InputMoveHorizontal(float value, UdonInputEventArgs args)
        {
            _moveRightInput = value;
        }

        public override void InputJump(bool value, UdonInputEventArgs args)
        {
            if (value && !_jumpHeld)
            {
                _jumpJustPressed = true;
            }
            _jumpHeld = value;
        }

        private void FixedUpdate()
        {
            if (waterZone == null) return;

            if (!Utilities.IsValid(_localPlayer))
            {
                _localPlayer = Networking.LocalPlayer;
                if (!Utilities.IsValid(_localPlayer)) return;
            }

            CachePlayerDefaults();

            // ClientSim / VRChat safety: if world starts with JumpImpulse=0 after Start(), enable standard jump automatically
            if (!disableAutoWorldJump && !_ensuredWorldJump && _localPlayer.GetJumpImpulse() <= 0.05f)
            {
                float safeJump = (defaultJumpImpulse > 0.05f) ? defaultJumpImpulse : 3.2f;
                _localPlayer.SetJumpImpulse(safeJump);
                _origJumpImpulse = safeJump;
                if (_localPlayer.GetJumpImpulse() > 0.05f)
                {
                    _ensuredWorldJump = true;
                }
            }

            float dt = Time.fixedDeltaTime;
            if (_surfaceHopCooldown > 0.0f)
            {
                _surfaceHopCooldown = Mathf.Max(0.0f, _surfaceHopCooldown - dt);
            }

            Vector3 feetPos = _localPlayer.GetPosition();
            VRCPlayerApi.TrackingData head = _localPlayer.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);

            bool headInDryCabin = IsPointInDryCabin(head.position);
            bool feetInDryCabin = headInDryCabin || IsPointInDryCabin(feetPos + Vector3.up * 0.25f);

            // 3D floor-aware containment: scales top ceiling with Ocean swell amplitude so 5-6m Super Typhoon crests never exit volume!
            float waveTopMargin = waterZone.GetWaveTopMargin();
            bool inWaterVolume = !feetInDryCabin && waterZone.ContainsVolume(feetPos, waveTopMargin);
            bool headInPool = waterZone.ContainsVolume(head.position, waveTopMargin + 2.5f);

            // Fast zero-wave-cost dry-land exit when both feet & head are completely outside this water volume!
            if (!inWaterVolume && !headInPool)
            {
                if (_lensWetness > 0.0f)
                {
                    float drainRate = 1.0f / Mathf.Max(lensDropletDuration, 0.4f);
                    _lensWetness = Mathf.Max(0.0f, _lensWetness - dt * drainRate);
                    VRCShader.SetGlobalFloat(_idGlobalLensWetness, _lensWetness);
                    _pushedLensWetness = (_lensWetness > 0.0f);
                }
                else if (_pushedLensWetness)
                {
                    VRCShader.SetGlobalFloat(_idGlobalLensWetness, 0.0f);
                    _pushedLensWetness = false;
                }
                if (underwaterAmbienceSource != null && _underwaterAudioBlend > 0.0f)
                {
                    _underwaterAudioBlend = Mathf.MoveTowards(_underwaterAudioBlend, 0.0f, dt * 2.2f);
                    underwaterAmbienceSource.volume = _underwaterAudioBlend;
                    if (_underwaterAudioBlend <= 0.005f && underwaterAmbienceSource.isPlaying)
                    {
                        underwaterAmbienceSource.Stop();
                    }
                }
                if (underwaterVolumeObject != null)
                {
                    bool showDryDrops = (_lensWetness > 0.004f);
                    if (underwaterVolumeObject.activeSelf != showDryDrops)
                    {
                        underwaterVolumeObject.SetActive(showDryDrops);
                    }
                }
                if (_wasInWater)
                {
                    RestorePlayerDefaults();
                    _wasInWater = false;
                    _isSwimming = false;
                    _isDivingUnderwater = false;
                }
                _jumpJustPressed = false;
                return;
            }

            // Single zero-GC sample for exact instantaneous wave height (w), analytical dh/dt (y), and orbital surge (x, z)
            Vector4 waveMotion = waterZone.SampleWaveMotion(headInPool ? head.position : feetPos);
            float headWaterY = waveMotion.w;
            float waveVelY = waveMotion.y;
            Vector2 waveOrbitalXZ = new Vector2(waveMotion.x, waveMotion.z);

            float dxFeet = feetPos.x - head.position.x;
            float dzFeet = feetPos.z - head.position.z;
            float waterY = (headInPool && (dxFeet * dxFeet + dzFeet * dzFeet) < 0.04f)
                ? headWaterY
                : waterZone.SampleWaterHeight(feetPos);
            float submersion = waterY - feetPos.y;
            bool headUnderwater = !headInDryCabin && headInPool && (head.position.y < headWaterY - 0.02f);

            // Post-surfacing refractive lens water droplets (fades smoothly over lensDropletDuration).
            // Multi-pool safe: only writes _UdonVRCWater_LensWetness while THIS pool is actively wetting/draining.
            if (headUnderwater)
            {
                _lensWetness = 1.0f;
                VRCShader.SetGlobalFloat(_idGlobalLensWetness, _lensWetness);
                _pushedLensWetness = true;
            }
            else if (_lensWetness > 0.0f)
            {
                float drainRate = 1.0f / Mathf.Max(lensDropletDuration, 0.4f);
                _lensWetness = Mathf.Max(0.0f, _lensWetness - dt * drainRate);
                VRCShader.SetGlobalFloat(_idGlobalLensWetness, _lensWetness);
                _pushedLensWetness = (_lensWetness > 0.0f);
            }
            else if (_pushedLensWetness)
            {
                VRCShader.SetGlobalFloat(_idGlobalLensWetness, 0.0f);
                _pushedLensWetness = false;
            }

            // Smooth underwater muffled ambience audio crossfade
            if (underwaterAmbienceSource != null)
            {
                float targetVol = headUnderwater ? maxUnderwaterAudioVolume : 0.0f;
                _underwaterAudioBlend = Mathf.MoveTowards(_underwaterAudioBlend, targetVol, dt * 2.2f);
                underwaterAmbienceSource.volume = _underwaterAudioBlend;
                if (_underwaterAudioBlend > 0.005f)
                {
                    if (!underwaterAmbienceSource.isPlaying) underwaterAmbienceSource.Play();
                }
                else if (underwaterAmbienceSource.isPlaying)
                {
                    underwaterAmbienceSource.Stop();
                }
            }

            // PCVR GrabPass Optimization: disable UnderwaterVolume (and its full-screen GrabPass!)
            // when camera is safely above water waves and post-surfacing glass droplets have finished draining.
            if (underwaterVolumeObject != null)
            {
                float surfaceMargin = (waterZone.waterMode == 3)
                    ? Mathf.Max(3.20f, waterZone.oceanSwellAmplitude * 2.60f + 2.20f)
                    : 0.45f;
                bool nearOrBelowSurface = headInPool && (head.position.y < headWaterY + surfaceMargin);
                bool showingLensDrops = (_lensWetness > 0.004f) && (head.position.y < headWaterY + 5.20f);
                bool shouldShowUnderwater = nearOrBelowSurface || showingLensDrops;
                if (underwaterVolumeObject.activeSelf != shouldShowUnderwater)
                {
                    underwaterVolumeObject.SetActive(shouldShowUnderwater);
                }
            }

            // Avatar-height-proportional thresholds: supports 0.45m..1.05m chibi VRChat avatars seamlessly!
            float avatarEyeHeight = Mathf.Clamp(head.position.y - feetPos.y, 0.35f, 2.60f);
            float effectiveSwimDepth = Mathf.Min(swimStartDepth, avatarEyeHeight * 0.68f);
            float effectiveWadeDepth = Mathf.Min(wadeStartDepth, effectiveSwimDepth * 0.25f);
            bool isGrounded = _localPlayer.IsPlayerGrounded();

            // Precompute creator buoyancy clearance so swim-exit hysteresis NEVER fights high extraHeadClearanceMeters or chibi heights!
            bool isLegacyCfg = (buoyancyConfigVersion < 2);
            float effClearRatio = isLegacyCfg ? 0.18f : Mathf.Clamp(floatHeadClearanceRatio, 0.06f, 0.40f);
            float effExtraClr   = isLegacyCfg ? 0.05f : Mathf.Clamp(extraHeadClearanceMeters, 0.0f, 0.45f);
            float effSnap       = isLegacyCfg ? 0.80f : Mathf.Clamp01(waveFollowSnappiness);
            float effStiff      = isLegacyCfg ? 28.0f : Mathf.Clamp(waveBuoyancyStiffness, 6.0f, 40.0f);
            float effDamp       = isLegacyCfg ? 10.5f : Mathf.Clamp(waveBuoyancyDamping, 2.0f, 16.0f);
            float effOrbFollow  = (isLegacyCfg && waveBuoyancyStiffness <= 0.5f && oceanWaveOrbitalFollow <= 1e-4f)
                ? 0.42f
                : Mathf.Clamp01(oceanWaveOrbitalFollow);

            bool keepHeadAbove = !disableHeadAboveGuard;
            bool allowDive = !disableVoluntaryDive;

            float stormAutoCushion = (waterZone.waterMode == 3 && keepHeadAbove)
                ? Mathf.Clamp(waterZone.oceanSwellAmplitude * 0.14f, 0.0f, 0.26f)
                : 0.0f;
            float minHeadClr = (waterZone.waterMode == 3) ? 0.14f : 0.08f;
            float floatHeadClearance = Mathf.Clamp(
                Mathf.Clamp(avatarEyeHeight * effClearRatio, minHeadClr, 0.65f) + effExtraClr + stormAutoCushion,
                0.06f,
                avatarEyeHeight * 0.62f);

            // Prevent sudden exit from ocean wave-floating if a steep trough briefly dips below feet in deep water!
            bool keepOceanFloat = _isSwimming && !isGrounded && inWaterVolume
                               && (waterZone.waterMode == 3) && (submersion > -0.35f);

            if (!inWaterVolume || (!keepOceanFloat && submersion <= effectiveWadeDepth))
            {
                if (_wasInWater)
                {
                    RestorePlayerDefaults();
                    _wasInWater = false;
                    _isSwimming = false;
                    _isDivingUnderwater = false;
                }
                _jumpJustPressed = false;
                return;
            }

            if (!_wasInWater)
            {
                // Re-snapshot dry-land speeds right on water entry in case another world script modified them after Start()
                CachePlayerDefaults(true);
                _wasInWater = true;
            }

            // Hysteresis band tied to floatHeadClearance prevents pogo loops when floating high over storm swells!
            if (_isSwimming)
            {
                float swimExitDepth = isGrounded
                    ? (effectiveSwimDepth - 0.14f)
                    : Mathf.Min(effectiveSwimDepth - 0.42f, (avatarEyeHeight - floatHeadClearance) - 0.30f);
                if (!keepOceanFloat && submersion < swimExitDepth && !headUnderwater)
                {
                    _isSwimming = false;
                }
            }
            else
            {
                if (submersion >= effectiveSwimDepth || headUnderwater)
                {
                    _isSwimming = true;
                }
            }

            if (!_isSwimming)
            {
                _isDivingUnderwater = false;
                // Shallow wading: proportional water drag on walk/run speed, normal gravity
                float wadeT = Mathf.Clamp01((submersion - effectiveWadeDepth) / Mathf.Max(effectiveSwimDepth - effectiveWadeDepth, 0.1f));
                float speedScale = Mathf.Lerp(1.0f, maxWadeSpeedMultiplier, wadeT);

                ApplyLocomotionIfChanged(
                    _origWalkSpeed * speedScale,
                    _origRunSpeed * speedScale,
                    _origStrafeSpeed * speedScale,
                    _origJumpImpulse * Mathf.Lerp(1.0f, 0.88f, wadeT),
                    _origGravity);
                _jumpJustPressed = false;
            }
            else
            {
                // Deep water floating & 3D swimming:
                //   - Surface Archimedes wave-bobbing: rides ocean swells smoothly UP over crests & DOWN into troughs + gentle orbital surge!
                //   - Voluntary diving: look down + press W to dive cleanly underwater with zero fight!
                //   - Surface Space-bar hop: vaults effortlessly onto piers, decks & pool edges!
                Vector3 headFwd = head.rotation * Vector3.forward;
                Vector3 headRight = head.rotation * Vector3.right;
                headRight.y = 0.0f;
                if (headRight.sqrMagnitude > 1e-4f) headRight.Normalize();

                Vector3 flatFwd = new Vector3(headFwd.x, 0.0f, headFwd.z);
                if (flatFwd.sqrMagnitude > 1e-4f) flatFwd.Normalize();
                else flatFwd = Vector3.forward;

                Vector2 moveInput = new Vector2(_moveRightInput, _moveForwardInput);
                if (moveInput.sqrMagnitude > 1.0f)
                {
                    moveInput.Normalize();
                }

                float headSubmersion = headWaterY - head.position.y;
                bool nearSurface = (headSubmersion <= 0.48f);
                bool doSurfaceHop = _jumpJustPressed && nearSurface && (_surfaceHopCooldown <= 0.0f);
                bool doUnderwaterKick = _jumpJustPressed && !nearSurface;
                _jumpJustPressed = false;

                // Explicit diving state: jumping off a pier or hitting a steep 4m storm wave NEVER kicks the player
                // out of real-time surface buoyancy! Only deliberate look-down + W enters free 3D underwater diving.
                bool voluntaryDive = allowDive && (headFwd.y < -0.28f) && (moveInput.y > 0.15f);
                if (!allowDive)
                {
                    _isDivingUnderwater = false;
                }
                else if (voluntaryDive)
                {
                    _isDivingUnderwater = true;
                }
                else if (_isDivingUnderwater && headSubmersion < 0.25f)
                {
                    _isDivingUnderwater = false;
                }

                bool useSurfaceBuoyancy = !disableWaveBuoyancy
                                       && !_isDivingUnderwater
                                       && !_jumpHeld
                                       && !doSurfaceHop;

                Vector3 curVel = _localPlayer.GetVelocity();
                Vector3 nextVel;

                if (useSurfaceBuoyancy)
                {
                    // Disable VRChat's internal residual gravity so predictive velocity-feedforward buoyancy
                    // tracks EVERY crest & trough in real time with ZERO double-gravity sag or trough moon-hovering!
                    ApplyLocomotionIfChanged(_origWalkSpeed * 0.5f, _origRunSpeed * 0.5f, _origStrafeSpeed * 0.5f, _origJumpImpulse, 0.0f);

                    // Horizontal motion: smooth surface swimming + creator-tunable Gerstner orbital wave sway
                    Vector3 horizSwim = (flatFwd * moveInput.y + headRight * moveInput.x) * swimSpeed;
                    float inputBlend = Mathf.Clamp01(moveInput.magnitude);
                    float orbWeight = (waterZone.waterMode == 3)
                        ? Mathf.Lerp(effOrbFollow, effOrbFollow * 0.45f, inputBlend)
                        : 0.35f;
                    Vector3 baseFlow = waterZone.flowVelocity;
                    Vector2 pureOrbitalXZ = waveOrbitalXZ - new Vector2(baseFlow.x, baseFlow.z);
                    Vector3 desiredHoriz = horizSwim + new Vector3(
                        baseFlow.x + pureOrbitalXZ.x * orbWeight,
                        0.0f,
                        baseFlow.z + pureOrbitalXZ.y * orbWeight);

                    float horizLerp = Mathf.Clamp01(velocityResponse * dt);
                    float nextVx = Mathf.Lerp(curVel.x, desiredHoriz.x, horizLerp);
                    float nextVz = Mathf.Lerp(curVel.z, desiredHoriz.z, horizLerp);

                    // Half-step predictive wave surface eliminates 1-frame FixedUpdate phase lag on fast storm swells!
                    float predWaveY = headWaterY + waveVelY * (dt * 0.5f);
                    float idleBreath = (inputBlend < 0.08f) ? (Mathf.Sin(Time.timeSinceLevelLoad * 2.0f) * 0.012f * (1.0f - effSnap * 0.65f)) : 0.0f;
                    float targetHeadY = predWaveY + floatHeadClearance + idleBreath;
                    float floatError = targetHeadY - head.position.y;

                    float gravMag = Mathf.Max(Mathf.Abs(Physics.gravity.y), 1.0f);

                    // Branch A: Cushioned Archimedes spring-damper velocity
                    float maxUpAccel = Mathf.Lerp(16.0f, 34.0f, effSnap);
                    float buoyAccelY = effStiff * floatError + effDamp * (waveVelY - curVel.y);
                    buoyAccelY = Mathf.Clamp(buoyAccelY, -gravMag * 1.15f, maxUpAccel);
                    float vySpring = curVel.y + buoyAccelY * dt;

                    // Branch B: Instant velocity-feedforward real-time wave lock:
                    // Wave speed (waveVelY) is fed forward 1:1 (0ms lag!), while relative error catch-up is smoothly bounded
                    // to [-3.0, +2.4] m/s so surfacing from a dive or jumping off a pier NEVER dolphin-launches above water!
                    float posGain = Mathf.Lerp(5.5f, 15.0f, effSnap);
                    float relCatchup = Mathf.Clamp(floatError * posGain, -3.0f, 2.4f);
                    float vyDirectRaw = waveVelY + relCatchup;

                    // Hard Storm Anti-Submersion Head Guard: smooth bounded rescue speed above waveVelY if head dips too low
                    if (keepHeadAbove)
                    {
                        float minSafeHeadY = predWaveY + Mathf.Max(0.11f, floatHeadClearance * 0.55f);
                        if (head.position.y < minSafeHeadY)
                        {
                            float rescueErr = minSafeHeadY - head.position.y;
                            float rescueRel = Mathf.Clamp(rescueErr * Mathf.Lerp(6.0f, 12.0f, effSnap), 0.0f, 2.6f);
                            vyDirectRaw = Mathf.Max(vyDirectRaw, Mathf.Max(waveVelY, 0.0f) + rescueRel);
                        }
                    }

                    // Smooth slew-rate limits eliminate single-frame velocity kinks on pier impact & dive surfacing,
                    // while scaling up cleanly to track 5-6m Super Typhoon monster swells in real time!
                    float maxDropStep = gravMag * Mathf.Lerp(1.05f, 1.95f, effSnap) * dt;
                    float maxRiseStep = Mathf.Lerp(18.0f, 46.0f, effSnap) * dt;
                    float vyDirect = Mathf.Clamp(vyDirectRaw, curVel.y - maxDropStep, curVel.y + maxRiseStep);

                    float nextVy = Mathf.Clamp(Mathf.Lerp(vySpring, vyDirect, effSnap), -8.5f, 9.5f);
                    if (isGrounded && curVel.y > 0.0f && _moveForwardInput >= -0.05f)
                    {
                        nextVy = Mathf.Max(nextVy, curVel.y);
                    }
                    nextVel = new Vector3(nextVx, nextVy, nextVz);
                }
                else
                {
                    // Free 3D underwater diving / ascending / Space-bar surface hop
                    ApplyLocomotionIfChanged(_origWalkSpeed * 0.5f, _origRunSpeed * 0.5f, _origStrafeSpeed * 0.5f, _origJumpImpulse, swimGravityStrength);

                    Vector3 desiredVel = (headFwd * moveInput.y + headRight * moveInput.x) * swimSpeed;
                    desiredVel += waterZone.SampleWaterVelocity(feetPos);

                    if (_jumpHeld)
                    {
                        desiredVel.y = Mathf.Max(desiredVel.y, swimUpSpeed);
                    }
                    else if (Mathf.Abs(moveInput.y) < 0.1f && !voluntaryDive)
                    {
                        // Gentle passive deep-water buoyancy floats calmly back up to the wave surface when hands-free
                        if (headSubmersion > -0.15f)
                        {
                            float riseFactor = disableWaveBuoyancy ? 0.28f : 0.58f;
                            desiredVel.y += passiveBuoyancyAccel * riseFactor;
                        }
                    }

                    // Prevent launching violently above the water surface unless jumping out
                    if (head.position.y > headWaterY + floatHeadClearance + 0.08f && desiredVel.y > 0.0f && !_jumpHeld && !doSurfaceHop)
                    {
                        desiredVel.y = 0.0f;
                    }

                    nextVel = Vector3.Lerp(curVel, desiredVel, Mathf.Clamp01(velocityResponse * dt));
                    if (isGrounded && curVel.y > 0.0f && _moveForwardInput >= -0.05f)
                    {
                        nextVel.y = Mathf.Max(nextVel.y, curVel.y);
                    }
                    if (doSurfaceHop)
                    {
                        float hopSpd = (surfaceHopSpeed > 0.1f) ? surfaceHopSpeed : 3.65f;
                        nextVel.y = Mathf.Max(nextVel.y, hopSpd);
                        _surfaceHopCooldown = 0.45f;
                    }
                    else if (doUnderwaterKick)
                    {
                        nextVel.y = Mathf.Max(nextVel.y, swimUpSpeed * 1.15f);
                    }
                }

                _localPlayer.SetVelocity(nextVel);
            }
        }

        public void TriggerLensSplash()
        {
            _lensWetness = 1.0f;
            if (_idGlobalLensWetness != 0)
            {
                VRCShader.SetGlobalFloat(_idGlobalLensWetness, 1.0f);
                _pushedLensWetness = true;
            }
            if (underwaterVolumeObject != null && !underwaterVolumeObject.activeSelf)
            {
                underwaterVolumeObject.SetActive(true);
            }
        }

        private void OnDisable()
        {
            if (_pushedLensWetness && _idGlobalLensWetness != 0)
            {
                VRCShader.SetGlobalFloat(_idGlobalLensWetness, 0.0f);
                _pushedLensWetness = false;
            }
            if (_wasInWater)
            {
                RestorePlayerDefaults();
            }
            _wasInWater = false;
            _isSwimming = false;
            _isDivingUnderwater = false;
            _hasAppliedLocomotion = false;
            _lensWetness = 0.0f;
            _moveForwardInput = 0.0f;
            _moveRightInput = 0.0f;
            _jumpHeld = false;
            _jumpJustPressed = false;
            _underwaterAudioBlend = 0.0f;
            if (underwaterAmbienceSource != null && underwaterAmbienceSource.isPlaying)
            {
                underwaterAmbienceSource.Stop();
            }
        }

        private void ApplyLocomotionIfChanged(float walk, float run, float strafe, float jump, float grav)
        {
            if (!_hasAppliedLocomotion || Mathf.Abs(walk - _lastAppliedWalk) > 1e-3f)
            {
                _localPlayer.SetWalkSpeed(walk);
                _lastAppliedWalk = walk;
            }
            if (!_hasAppliedLocomotion || Mathf.Abs(run - _lastAppliedRun) > 1e-3f)
            {
                _localPlayer.SetRunSpeed(run);
                _lastAppliedRun = run;
            }
            if (!_hasAppliedLocomotion || Mathf.Abs(strafe - _lastAppliedStrafe) > 1e-3f)
            {
                _localPlayer.SetStrafeSpeed(strafe);
                _lastAppliedStrafe = strafe;
            }
            if (!_hasAppliedLocomotion || Mathf.Abs(jump - _lastAppliedJump) > 1e-3f)
            {
                _localPlayer.SetJumpImpulse(jump);
                _lastAppliedJump = jump;
            }
            if (!_hasAppliedLocomotion || Mathf.Abs(grav - _lastAppliedGrav) > 1e-3f)
            {
                _localPlayer.SetGravityStrength(grav);
                _lastAppliedGrav = grav;
            }
            _hasAppliedLocomotion = true;
        }

        private bool IsPointInDryCabin(Vector3 worldPos)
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

        private void RestorePlayerDefaults()
        {
            _hasAppliedLocomotion = false;
            if (!_savedDefaults || !Utilities.IsValid(_localPlayer)) return;
            // Guard ClientSim Play-Mode teardown where ClientSimPlayerController is destroyed before OnDisable() runs
            if (VRCPlayerApi.GetPlayerCount() <= 0 || !Utilities.IsValid(Networking.LocalPlayer)) return;
            _localPlayer.SetWalkSpeed(_origWalkSpeed);
            _localPlayer.SetRunSpeed(_origRunSpeed);
            _localPlayer.SetStrafeSpeed(_origStrafeSpeed);
            _localPlayer.SetJumpImpulse(_origJumpImpulse);
            _localPlayer.SetGravityStrength(_origGravity);
        }
    }
}
