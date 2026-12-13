using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace VRCWater.Udon
{
    /// <summary>
    /// Unified Fluid-Flux Style Shallow-Water & Refractive Splash Controller:
    /// 1. Feeds 8 smooth analytic 3D interaction sources (Player Waist/Bow, Left Foot/Stride,
    ///    Right Foot/Stride, Left Hand, Right Hand, plus 3 Rigidbody Props) directly into the
    ///    512x512 Coupled Shallow-Water Equations (SWE) CustomRenderTexture — zero ortho-cam aliasing!
    /// 2. Drives physically scaled Refractive Liquid Sheets, Ballistic Crystal Water Beads,
    ///    and Underwater Air Bubbles on high-energy surface crossings & wading.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class VRCWaterFluxController : UdonSharpBehaviour
    {
        [Header("Core Shallow-Water References")]
        public VRCWaterZone waterZone;
        public CustomRenderTexture fluxCRT;
        public Material fluxSimMaterial;
        public BoxCollider poolBoundsCollider;
        public Transform waterSurfaceTransform;
        public Material underwaterMaterial;
        private Material _surfaceMaterial;

        [Header("Simulation Domain")]
        [Tooltip("World-space width/length of the primary/inner Shallow-Water simulation domain (meters)")]
        public float windowSize = 16.0f;
        public float waterSurfaceY = 0.0f;
        public bool lockToPoolCenter = true;
        public float simulationHz = 60.0f;

        [Header("Quality, Wave Speed & Vorticity")]
        [Range(0, 1)]
        public int qualityTier = 1;
        [Range(1.0f, 4.0f)]
        public float targetWaveSpeed = 1.55f;
        [Range(1, 8)]
        public int maxSubstepsPerTick = 6;
        [Range(0.0f, 4.0f)]
        public float vorticityStrength = 0.28f;

        [Header("Tier 2 Dual-Layer Nested Simulation (Optional)")]
        public bool enableDualLayerNested = false;
        public CustomRenderTexture outerFluxCRT;
        public Material outerFluxSimMaterial;
        public float outerWindowSize = 36.0f;
        public bool outerLockToPoolCenter = false;
        [Range(1.0f, 4.5f)]
        public float outerTargetWaveSpeed = 1.85f;
        [Range(1, 4)]
        public int outerMaxSubstepsPerTick = 2;
        [Range(0.02f, 0.25f)]
        public float innerBorderBlendFrac = 0.10f;
        [Range(0.0f, 1.0f)]
        public float outerToInnerCoupling = 0.65f;

        [Header("Refractive Liquid Splash Emitters (4-Layer AAA Water-Entry Choreography)")]
        [Tooltip("64-Frame (8x8 SubUV) 3D curved petal hero liquid crown ring (erupts 1.2-2.5m on jump-in, jump-slam & plunges)")]
        public ParticleSystem heroCrownEmitter;

        [Tooltip("64-Frame (8x8 SubUV) vertical Worthington central rebound plume + brisk wading & hand-swipe splash fans")]
        public ParticleSystem reboundJetEmitter;

        [Tooltip("Horizontal expanding creamy whitewater surface impact foam collar (Y = waterY + 0.025m)")]
        public ParticleSystem surfaceFoamEmitter;

        [Tooltip("Legacy refractive SDF liquid sheet emitter (kept as optional fallback)")]
        public ParticleSystem liquidSheetEmitter;

        [Tooltip("Small 2.5-5.5cm refractive spherical crystal water droplets")]
        public ParticleSystem crystalBeadEmitter;

        [Tooltip("Rising translucent underwater air bubbles")]
        public ParticleSystem underwaterBubbleEmitter;

        [Header("Pool Hugo-Elias Ortho Silhouette Mode (iyFale / SilVR Style)")]
        [Tooltip("When enabled on indoor pools, uses the Orthographic Waterline Silhouette Camera + 1-Step Isotropic Hugo-Elias 2D Scalar Wave Equation + Two-Frame Glass Normal")]
        public bool usePoolHugoEliasMode = false;
        [Tooltip("Top-down orthographic waterline silhouette camera capturing real 3D avatars & props slicing the pool surface")]
        public Camera contactSilhouetteCamera;
        [Tooltip("512x512 ARGB32 silhouette feed RenderTexture written by contactSilhouetteCamera")]
        public RenderTexture contactSilhouetteRT;

        [Header("Interactive Rigidbodies (Up to 3 Props in SWE + Splashes)")]
        public Rigidbody[] trackedProps;
        public float[] trackedPropRadii;

        [Header("Multiplayer Remote Players (Zero Bandwidth Local Eval)")]
        [Tooltip("Enable real-time wakes & splashes for up to 4 nearest remote VRChat friends in the pool")]
        public bool enableMultiplayerWakes = true;

        [Header("Interactive Spatial Water Audio")]
        [Tooltip("Optional 3D Spatial Water Audio controller (shoreline/edge loops, continuous swish & dual round-robin foley)")]
        public VRCWaterSpatialAudio spatialAudio;
        [Tooltip("Fallback 3D AudioSource moved to splash impact positions when spatialAudio is unassigned")]
        public AudioSource splashAudioSource;
        public AudioClip plungeClip;
        public AudioClip wadeClip;
        public AudioClip stepClipA;
        public AudioClip stepClipB;
        public AudioClip handSkimClip;
        public AudioClip propDropClip;
        [Range(0.0f, 1.0f)]
        public float audioMasterVolume = 0.72f;

        [Header("Wave 2: Terrain-Coupled Bathymetry & Obstacles")]
        [Tooltip("Baked top-down ground height texture (Mode 1: RG16+BA) or Ocean Coastline SDF texture (Mode 2: G=depth, BA=shoreN)")]
        public Texture groundHeightTexture;
        [Tooltip("0 = Disabled, 1 = RG16 HeightMap (T_*_FluxGround), 2 = Ocean CoastSDF (T_*_CoastSDF)")]
        [Range(0, 2)]
        public int groundHeightMode = 0;
        public Vector4 groundHeightBounds = Vector4.zero;
        public Vector4 groundHeightScaleOffset = new Vector4(1.0f, 0.0f, 0.0f, 0.52f);
        [Range(0.0f, 0.90f)]
        public float terrainObstacleReflectivity = 0.52f;

        [Header("Wave 2: Underwater Volumetric Shadow Casters (Boats / Piers / Docks)")]
        [Tooltip("Overhead hulls, piers, bridges or rafts casting volumetric dark shafts through Underwater God Rays")]
        public Transform[] underwaterShadowCasters;
        [Tooltip("Optional half-extents (halfWidthX, halfLengthZ) in meters for each shadow caster; if empty or zero, auto-estimates")]
        public Vector2[] underwaterShadowHalfExtents;

        private int _idGlobalFluxTex;
        private int _idGlobalFluxArea;
        private int _idGlobalWaterLevel;
        private int _idGlobalOuterFluxTex;
        private int _idGlobalOuterFluxArea;
        private int _idGlobalFluxMode;

        private int[] _idSrcPosRad;
        private int[] _idSrcVelImp;
        private int[] _idSrcShape;
        private int[] _idSrcPrevPos;
        private int _idCamIn;
        private int _idUseContactCam;
        private int _idCamArea;
        private int _idCamDepthParams;
        private int _idGlobalDepthCamPos;
        private int[] _idDropImp;
        private int[] _idGlobalShadowHull;
        private int[] _idGlobalShadowRot;
        private int _idUseGroundHeight;
        private int _idGroundHeightTex;
        private int _idGroundHeightBounds;
        private int _idGroundHeightScaleOffset;
        private int _idAdvectDt;
        private int _idFluxCourant;
        private int _idVorticityStrength;
        private int _idSimModeParams;
        private int _idFluxAreaLocal;
        private int _idFluxShift;
        private int _idOuterFluxTexLocal;
        private int _idOuterFluxAreaLocal;
        private int _idPoolBoundsLocal;

        private Vector2 _currentCenterXZ;
        private Vector2 _currentOuterCenterXZ;
        private float _simAccumulator;
        private bool _initialized;
        private bool _wasDualActive;
        private bool _ownsGlobals;
        private float _farIdleTimer;

        // Player kinematic tracking
        private bool _wasPlayerInWater;
        private float _prevPlayerVertVel;
        private bool _hasPrevVertVel;
        private float _plungeImpulseTimer;
        private float _plungeImpulseStrength;
        private Vector2 _plungeOverrideXZ;
        private bool _hasPlungeOverrideXZ;
        private float _entrySplashCooldown;
        private float _pendingReboundTimer;
        private Vector3 _pendingReboundPos;
        private float _pendingReboundStrength;
        private float _stridePhase;
        private float _wadeBeadAccum;
        private float _bubbleAccum;

        private Vector2 _smoothedHorizVel;
        private bool _prevLeftFootInWater;
        private bool _prevRightFootInWater;
        private float _leftFootEntryTimer;
        private float _rightFootEntryTimer;
        private Vector2 _leftFootEntryXZ;
        private Vector2 _rightFootEntryXZ;
        private bool _limbsInitialized;
        private float _leftHandSplashCd;
        private float _rightHandSplashCd;

        // Exact Humanoid Limb-Segment Waterline Plane Intersection State (Twin Legs + Forearms/Hands + Oriented Torso)
        private Vector2 _smoothLegSliceXZ_L;
        private Vector2 _smoothLegSliceXZ_R;
        private Vector2 _prevLegSliceXZ_L;
        private Vector2 _prevLegSliceXZ_R;
        private Vector2 _smoothLegRelVel_L;
        private Vector2 _smoothLegRelVel_R;
        private bool _legSliceValid_L;
        private bool _legSliceValid_R;
        private float _stepAudioCd_L;
        private float _stepAudioCd_R;

        private Vector2 _smoothArmSliceXZ_L;
        private Vector2 _smoothArmSliceXZ_R;
        private Vector3 _prevArmTip3D_L;
        private Vector3 _prevArmTip3D_R;
        private bool _armSliceValid_L;
        private bool _armSliceValid_R;

        // Scratch outputs for segment-waterline intersection (zero UdonSharp out/ref overhead)
        private Vector2 _sliceHitXZ;
        private float _sliceHitRadius;
        private float _sliceHitWeight;

        // Prop tracking
        private bool[] _propWasInWater;
        private float[] _propPlungeTimer;
        private float[] _propPlungeStrength;
        private float[] _propSplashCd;

        // Cached source arrays (12 analytic sources: 0..4 shaped swept-capsule humanoid, 5..7 props, 8..11 remote friends + 8 delayed splash-down slots)
        private Vector4[] _srcPosRad;
        private Vector4[] _srcVelImp;
        private Vector4[] _srcShape;
        private Vector4[] _srcPrevPos;
        private Vector2[] _lastSrcXZ;
        private bool[] _hadLastSrc;

        // Remote player zero-GC tracking buffers (up to 4 nearest remote players inside the pool)
        private const int MaxRemoteSlots = 4;
        private VRCPlayerApi[] _allPlayersBuffer;
        private int _cachedPlayerCount;
        private int[] _remoteIds;
        private bool[] _remoteWasInWater;
        private float[] _remotePlungeTimer;
        private float[] _remotePlungeStrength;
        private float[] _remoteSplashCd;
        private float _wadeAudioCd;

        private const int MaxDropSlots = 8;
        private Vector2[] _dropXZ;
        private float[] _dropDelay;
        private float[] _dropLife;
        private float[] _dropRadius;
        private float[] _dropStrength;
        private int _dropCursor;
        private float _wadeDropRingCd;
        private Vector4[] _activeDropImp;

        private VRCPlayerApi[] _nearestRemotePlayers;
        private float[] _nearestRemoteDistSq;

        // Ground height dirty-check cache (eliminates redundant material uploads every frame)
        private bool _groundCacheInit;
        private int _lastGroundMode;
        private Texture _lastGroundTex;
        private Vector4 _lastGroundBounds;
        private Vector4 _lastGroundScaleOff;
        private float _lastGroundWaterY;
        private float _lastGroundRefl;
        private bool _lastGroundDual;

        private void Start()
        {
            _idGlobalFluxTex = VRCShader.PropertyToID("_UdonVRCWater_FluxTex");
            _idGlobalFluxArea = VRCShader.PropertyToID("_UdonVRCWater_FluxArea");
            _idGlobalWaterLevel = VRCShader.PropertyToID("_UdonVRCWater_WaterLevel");
            _idGlobalOuterFluxTex = VRCShader.PropertyToID("_UdonVRCWater_OuterFluxTex");
            _idGlobalOuterFluxArea = VRCShader.PropertyToID("_UdonVRCWater_OuterFluxArea");
            _idGlobalFluxMode = VRCShader.PropertyToID("_UdonVRCWater_FluxMode");

            _idSrcPosRad = new int[12];
            _idSrcVelImp = new int[12];
            _idSrcShape = new int[5];
            _idSrcPrevPos = new int[5];
            for (int s = 0; s < 12; s++)
            {
                _idSrcPosRad[s] = VRCShader.PropertyToID("_SrcPosRad" + s);
                _idSrcVelImp[s] = VRCShader.PropertyToID("_SrcVelImp" + s);
            }
            for (int hs = 0; hs < 5; hs++)
            {
                _idSrcShape[hs] = VRCShader.PropertyToID("_SrcShape" + hs);
                _idSrcPrevPos[hs] = VRCShader.PropertyToID("_SrcPrevPos" + hs);
            }
            _idCamIn = VRCShader.PropertyToID("_CamIn");
            _idUseContactCam = VRCShader.PropertyToID("_UseContactCam");
            _idCamArea = VRCShader.PropertyToID("_CamArea");
            _idCamDepthParams = VRCShader.PropertyToID("_CamDepthParams");
            _idGlobalDepthCamPos = VRCShader.PropertyToID("_UdonVRCWater_DepthCamPos");
            _idDropImp = new int[4];
            _idGlobalShadowHull = new int[4];
            _idGlobalShadowRot = new int[4];
            for (int d = 0; d < 4; d++)
            {
                _idDropImp[d] = VRCShader.PropertyToID("_DropImp" + d);
                _idGlobalShadowHull[d] = VRCShader.PropertyToID("_UdonVRCWater_ShadowHull" + d);
                _idGlobalShadowRot[d] = VRCShader.PropertyToID("_UdonVRCWater_ShadowRot" + d);
            }
            _idUseGroundHeight = VRCShader.PropertyToID("_UseGroundHeight");
            _idGroundHeightTex = VRCShader.PropertyToID("_GroundHeightTex");
            _idGroundHeightBounds = VRCShader.PropertyToID("_GroundHeightBounds");
            _idGroundHeightScaleOffset = VRCShader.PropertyToID("_GroundHeightScaleOffset");
            _idAdvectDt = VRCShader.PropertyToID("_AdvectDt");
            _idFluxCourant = VRCShader.PropertyToID("_FluxCourant");
            _idVorticityStrength = VRCShader.PropertyToID("_VorticityStrength");
            _idSimModeParams = VRCShader.PropertyToID("_SimModeParams");
            _idFluxAreaLocal = VRCShader.PropertyToID("_FluxArea");
            _idFluxShift = VRCShader.PropertyToID("_FluxShift");
            _idOuterFluxTexLocal = VRCShader.PropertyToID("_OuterFluxTex");
            _idOuterFluxAreaLocal = VRCShader.PropertyToID("_OuterFluxArea");
            _idPoolBoundsLocal = VRCShader.PropertyToID("_PoolBounds");

            _srcPosRad = new Vector4[12];
            _srcVelImp = new Vector4[12];
            _srcShape = new Vector4[5];
            _srcPrevPos = new Vector4[5];
            _lastSrcXZ = new Vector2[5];
            _hadLastSrc = new bool[5];

            _allPlayersBuffer = new VRCPlayerApi[128];
            _nearestRemotePlayers = new VRCPlayerApi[MaxRemoteSlots];
            _nearestRemoteDistSq = new float[MaxRemoteSlots];
            _remoteIds = new int[MaxRemoteSlots];
            _remoteWasInWater = new bool[MaxRemoteSlots];
            _remotePlungeTimer = new float[MaxRemoteSlots];
            _remotePlungeStrength = new float[MaxRemoteSlots];
            _remoteSplashCd = new float[MaxRemoteSlots];
            for (int r = 0; r < MaxRemoteSlots; r++) _remoteIds[r] = -1;
            RefreshPlayerList();

            _dropXZ = new Vector2[MaxDropSlots];
            _dropDelay = new float[MaxDropSlots];
            _dropLife = new float[MaxDropSlots];
            _dropRadius = new float[MaxDropSlots];
            _dropStrength = new float[MaxDropSlots];
            _activeDropImp = new Vector4[4];

            EnsurePropArrays((trackedProps != null) ? trackedProps.Length : 0);

            if (waterSurfaceTransform != null)
            {
                waterSurfaceY = waterSurfaceTransform.position.y;
            }
            if (heroCrownEmitter != null)
            {
                heroCrownEmitter.transform.localScale = Vector3.one;
                heroCrownEmitter.transform.rotation = Quaternion.identity;
            }
            if (reboundJetEmitter != null)
            {
                reboundJetEmitter.transform.localScale = Vector3.one;
                reboundJetEmitter.transform.rotation = Quaternion.identity;
            }
            if (surfaceFoamEmitter != null)
            {
                surfaceFoamEmitter.transform.localScale = Vector3.one;
            }
            if (liquidSheetEmitter != null)
            {
                liquidSheetEmitter.transform.localScale = Vector3.one;
            }

            if (fluxCRT != null)
            {
                fluxCRT.updateMode = CustomRenderTextureUpdateMode.OnDemand;
                fluxCRT.Initialize();
            }

            if (outerFluxCRT != null)
            {
                outerFluxCRT.updateMode = CustomRenderTextureUpdateMode.OnDemand;
                outerFluxCRT.Initialize();
            }

            _currentCenterXZ = SnapCenterToTexelFor(ComputeTargetCenterXZ(), fluxCRT, windowSize);
            _currentOuterCenterXZ = SnapCenterToTexelFor(ComputeOuterTargetCenterXZ(), outerFluxCRT, outerWindowSize);
            _wasDualActive = IsDualLayerActive();

            PushPoolBounds();
            PushGroundHeightParams();
            ClearAllSources();

            if (waterSurfaceTransform != null)
            {
                Renderer surface = waterSurfaceTransform.GetComponent<Renderer>();
                if (surface != null) _surfaceMaterial = surface.sharedMaterial;
            }
            // Existing rigs predate the explicit underwater material reference.
            if (underwaterMaterial == null && waterZone != null && waterZone.transform.parent != null)
            {
                Transform volume = waterZone.transform.parent.Find("UnderwaterVolume");
                if (volume != null)
                {
                    Renderer under = volume.GetComponent<Renderer>();
                    if (under != null) underwaterMaterial = under.sharedMaterial;
                }
            }
            ClearLocalAreas();
            bool isNearStart = IsLocalPlayerNearPool(8.0f);
            if (fluxSimMaterial != null)
            {
                fluxSimMaterial.SetVector(_idFluxShift, Vector4.zero);
                fluxSimMaterial.SetVector(_idOuterFluxAreaLocal, Vector4.zero);
                if (usePoolHugoEliasMode)
                {
                    SyncPoolSilhouetteCamera(_currentCenterXZ, Mathf.Max(windowSize, 0.1f), isNearStart, isNearStart);
                }
                PushSourcesToMaterial(fluxSimMaterial, 0.0f);
            }
            if (outerFluxSimMaterial != null)
            {
                outerFluxSimMaterial.SetVector(_idFluxShift, Vector4.zero);
                outerFluxSimMaterial.SetVector(_idOuterFluxAreaLocal, Vector4.zero);
                PushSourcesToMaterial(outerFluxSimMaterial, 0.0f);
            }

            if (isNearStart)
            {
                PushGlobalShaderParams(_wasDualActive);
                _ownsGlobals = true;
            }
            _initialized = true;
        }

        private void EnsurePropArrays(int requiredCount)
        {
            int cap = Mathf.Max(requiredCount, 3);
            if (_propWasInWater != null && _propWasInWater.Length >= cap) return;
            _propWasInWater = new bool[cap];
            _propPlungeTimer = new float[cap];
            _propPlungeStrength = new float[cap];
            _propSplashCd = new float[cap];
        }

        // 3D Multi-pool isolation: checks XZ AND vertical water-column proximity so an elevated +4m Onsen
        // and a 0m Ocean (or 2nd-floor pool above a 1st-floor lobby) NEVER fight over _UdonVRCWater_* globals!
        private bool IsLocalPlayerNearPool(float marginMeters)
        {
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (!Utilities.IsValid(lp))
            {
                return true;
            }
            Vector3 p = lp.GetPosition();
            float surfY = (waterSurfaceTransform != null) ? waterSurfaceTransform.position.y : waterSurfaceY;

            if (poolBoundsCollider == null)
            {
                return Mathf.Abs(p.y - surfY) <= Mathf.Max(marginMeters, 4.5f);
            }

            Bounds b = poolBoundsCollider.bounds;
            bool inXZ = p.x >= (b.min.x - marginMeters) && p.x <= (b.max.x + marginMeters)
                     && p.z >= (b.min.z - marginMeters) && p.z <= (b.max.z + marginMeters);
            if (!inXZ) return false;

            float minY = b.min.y - Mathf.Min(marginMeters, 2.5f);
            float maxY = surfY + Mathf.Max(marginMeters * 0.85f, 4.5f);
            return p.y >= minY && p.y <= maxY;
        }

        private bool IsDualLayerActive()
        {
            return !usePoolHugoEliasMode && enableDualLayerNested && outerFluxCRT != null && outerFluxSimMaterial != null;
        }

        private void SyncPoolSilhouetteCamera(Vector2 centerXZ, float spanMeters, bool active, bool canWriteGlobal)
        {
            float depthCamOffsetY = 2.60f;
            if (poolBoundsCollider != null)
            {
                float basinDepth = waterSurfaceY - poolBoundsCollider.bounds.min.y;
                if (basinDepth > 0.35f)
                {
                    // Place upward camera slightly above basin floor so creator-built shallow pools on Default Layer never occlude silhouettes
                    depthCamOffsetY = Mathf.Clamp(basinDepth - 0.12f, 0.55f, 2.60f);
                }
            }
            const float depthNear = 0.05f;
            float depthSpan = Mathf.Max(depthCamOffsetY - depthNear, 0.45f);
            float camY = waterSurfaceY - depthCamOffsetY;

            if (contactSilhouetteCamera != null)
            {
                contactSilhouetteCamera.enabled = active;
                if (active)
                {
                    Transform camTr = contactSilhouetteCamera.transform;
                    camTr.position = new Vector3(centerXZ.x, camY, centerXZ.y);
                    camTr.rotation = Quaternion.Euler(-90.0f, 0.0f, 0.0f);
                    contactSilhouetteCamera.orthographic = true;
                    contactSilhouetteCamera.orthographicSize = spanMeters * 0.5f;
                    contactSilhouetteCamera.nearClipPlane = depthNear;
                    contactSilhouetteCamera.farClipPlane = depthCamOffsetY;
                    contactSilhouetteCamera.depthTextureMode = DepthTextureMode.Depth;
                    if (contactSilhouetteRT != null && contactSilhouetteCamera.targetTexture != contactSilhouetteRT)
                    {
                        contactSilhouetteCamera.targetTexture = contactSilhouetteRT;
                    }
                    if (camTr.childCount > 0)
                    {
                        Transform depthQuad = camTr.GetChild(0);
                        if (depthQuad != null)
                        {
                            depthQuad.localPosition = new Vector3(0.0f, 0.0f, depthNear + 0.05f);
                            depthQuad.localRotation = Quaternion.identity;
                            depthQuad.localScale = new Vector3(spanMeters + 0.5f, spanMeters + 0.5f, 1.0f);
                        }
                    }
                }
            }

            if (_idGlobalDepthCamPos != 0 && canWriteGlobal)
            {
                VRCShader.SetGlobalVector(
                    _idGlobalDepthCamPos,
                    active ? new Vector4(centerXZ.x, camY, centerXZ.y, spanMeters) : Vector4.zero);
            }

            if (fluxSimMaterial != null)
            {
                bool camReady = active && (contactSilhouetteCamera != null) && (contactSilhouetteRT != null);
                fluxSimMaterial.SetFloat(_idUseContactCam, camReady ? 1.0f : 0.0f);
                if (contactSilhouetteRT != null)
                {
                    fluxSimMaterial.SetTexture(_idCamIn, contactSilhouetteRT);
                }
                fluxSimMaterial.SetVector(_idCamArea, new Vector4(centerXZ.x, centerXZ.y, spanMeters, 1.0f / Mathf.Max(spanMeters, 0.1f)));
                fluxSimMaterial.SetVector(_idCamDepthParams, new Vector4(depthSpan, 1.0f, 0.36f, 0.0f));
            }
        }

        private bool HasActiveRemotePlayersInPool()
        {
            if (!enableMultiplayerWakes || _allPlayersBuffer == null || _cachedPlayerCount <= 1)
            {
                return false;
            }
            VRCPlayerApi lp = Networking.LocalPlayer;
            Vector3 refPos = Utilities.IsValid(lp) ? lp.GetPosition() : transform.position;
            const float maxWatchDistSq = 36.0f * 36.0f;

            for (int i = 0; i < _cachedPlayerCount; i++)
            {
                VRCPlayerApi p = _allPlayersBuffer[i];
                if (!Utilities.IsValid(p) || p.isLocal) continue;
                Vector3 pos = p.GetPosition();
                if ((pos - refPos).sqrMagnitude > maxWatchDistSq) continue;
                if (waterZone.ContainsVolume(pos, waterZone.GetWaveTopMargin()) && p.GetVelocity().sqrMagnitude > 0.04f)
                {
                    return true;
                }
            }
            return false;
        }

        private void LateUpdate()
        {
            if (!_initialized || fluxCRT == null || fluxSimMaterial == null || waterZone == null)
            {
                return;
            }

            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            if (dt <= 1e-5f) return;

            bool nearPool = IsLocalPlayerNearPool(6.5f);
            bool remoteSwimmersActive = HasActiveRemotePlayersInPool();
            bool anyActive = nearPool || remoteSwimmersActive || (_plungeImpulseTimer > 0.0f) || (_pendingReboundTimer > 0.0f) || HasActiveTrackedProps();
            if (anyActive)
            {
                _farIdleTimer = 0.0f;
            }
            else
            {
                _farIdleTimer += dt;
                // Distant empty pool settles for 4s then idles (even if never visited -> 0 GPU cost & no camera/CRT leak!)
                if (_farIdleTimer > 4.0f)
                {
                    if (usePoolHugoEliasMode && contactSilhouetteCamera != null && contactSilhouetteCamera.enabled)
                    {
                        contactSilhouetteCamera.enabled = false;
                    }
                    if (_ownsGlobals) ClearLocalAreas();
                    _ownsGlobals = false;
                    return;
                }
            }

            if (waterSurfaceTransform != null)
            {
                waterSurfaceY = waterSurfaceTransform.position.y;
            }

            bool dualActive = IsDualLayerActive();
            if (dualActive && !_wasDualActive)
            {
                outerFluxCRT.updateMode = CustomRenderTextureUpdateMode.OnDemand;
                outerFluxCRT.Initialize();
                _currentOuterCenterXZ = SnapCenterToTexelFor(ComputeOuterTargetCenterXZ(), outerFluxCRT, outerWindowSize);
                PushPoolBounds();
                PushGroundHeightParams();
                outerFluxSimMaterial.SetVector(_idFluxShift, Vector4.zero);
            }
            else if (!dualActive && _wasDualActive)
            {
                fluxSimMaterial.SetVector(_idOuterFluxAreaLocal, Vector4.zero);
            }
            _wasDualActive = dualActive;

            if (_entrySplashCooldown > 0.0f) _entrySplashCooldown -= dt;
            if (_leftHandSplashCd > 0.0f) _leftHandSplashCd -= dt;
            if (_rightHandSplashCd > 0.0f) _rightHandSplashCd -= dt;
            if (_plungeImpulseTimer > 0.0f)
            {
                _plungeImpulseTimer -= dt;
                if (_plungeImpulseTimer <= 0.0f) _hasPlungeOverrideXZ = false;
            }
            if (_pendingReboundTimer > 0.0f)
            {
                _pendingReboundTimer -= dt;
                if (_pendingReboundTimer <= 0.0f)
                {
                    EmitReboundPlume(_pendingReboundPos, _pendingReboundStrength);
                }
            }
            if (_leftFootEntryTimer > 0.0f) _leftFootEntryTimer -= dt;
            if (_rightFootEntryTimer > 0.0f) _rightFootEntryTimer -= dt;
            if (_stepAudioCd_L > 0.0f) _stepAudioCd_L -= dt;
            if (_stepAudioCd_R > 0.0f) _stepAudioCd_R -= dt;
            if (_wadeDropRingCd > 0.0f) _wadeDropRingCd -= dt;
            if (_wadeAudioCd > 0.0f) _wadeAudioCd -= dt;

            ClearAllSources();
            GatherLocalPlayerSourcesAndSplashes(dt);
            GatherPropSourcesAndSplashes(dt);
            if (enableMultiplayerWakes)
            {
                GatherRemotePlayerSourcesAndSplashes(dt);
            }
            UpdateBallisticSplashImpacts(dt);

            float safeOuterSize = Mathf.Max(outerWindowSize, 0.1f);
            float outerRes = GetCRTResolution(outerFluxCRT);
            float simHz = Mathf.Clamp(simulationHz, 30.0f, 120.0f);
            float stepDt = 1.0f / simHz;
            _simAccumulator = Mathf.Min(_simAccumulator + dt, stepDt * 2.0f);

            int ticks = 0;
            while (_simAccumulator >= stepDt && ticks < 2)
            {
                _simAccumulator -= stepDt;
                ticks++;
            }

            // Only pools near the local player may own singleton _UdonVRCWater_* globals (prevents distant remote swimmers from stealing active pool globals!)
            bool shouldOwnGlobals = nearPool;
            if (!shouldOwnGlobals && _ownsGlobals)
            {
                ClearLocalAreas();
                _ownsGlobals = false;
            }
            if (ticks > 0)
            {
                // Finalize swept capsule segments & push sources ONLY on active simulation ticks
                // so 120Hz/90Hz VR frames never drop half of hand/leg swept wake segments!
                FinalizeSweptSourceSegments();
                PushGroundHeightParams();
                PushSourcesToMaterial(fluxSimMaterial, 0.0f);
                if (dualActive)
                {
                    float minOuterRadius = (safeOuterSize / Mathf.Max(outerRes, 64.0f)) * 2.1f;
                    PushSourcesToMaterial(outerFluxSimMaterial, minOuterRadius);
                }
                Vector4 outerArea = Vector4.zero;

                // Step A: Update Outer Far-Field Cascade first when Tier 2 Dual-Layer Nested is active
                if (dualActive)
                {
                    int outerSubsteps = ComputeSubsteps(outerRes, safeOuterSize, simHz, outerTargetWaveSpeed, outerMaxSubstepsPerTick, 0.45f);
                    float outerAlpha = ComputeCourantAlpha(outerRes, safeOuterSize, simHz, outerTargetWaveSpeed, outerSubsteps, 0.45f);
                    int outerTotalSubsteps = ticks * outerSubsteps;

                    Vector2 rawOuterTarget = ComputeOuterTargetCenterXZ();
                    Vector2 targetOuterCenter = outerLockToPoolCenter
                        ? SnapCenterToTexelFor(rawOuterTarget, outerFluxCRT, safeOuterSize)
                        : (_currentOuterCenterXZ + SnapDeltaToSubstepTexelsFor(rawOuterTarget - _currentOuterCenterXZ, outerTotalSubsteps, outerFluxCRT, safeOuterSize));
                    Vector2 outerDeltaXZ = targetOuterCenter - _currentOuterCenterXZ;
                    Vector2 outerUvShift = outerDeltaXZ / safeOuterSize;
                    _currentOuterCenterXZ = targetOuterCenter;

                    outerArea = new Vector4(_currentOuterCenterXZ.x, _currentOuterCenterXZ.y, safeOuterSize, 1.0f / safeOuterSize);
                    float outerInvSteps = 1.0f / (float)outerTotalSubsteps;

                    outerFluxSimMaterial.SetFloat(_idAdvectDt, stepDt / (float)outerSubsteps);
                    outerFluxSimMaterial.SetFloat(_idFluxCourant, outerAlpha);
                    outerFluxSimMaterial.SetFloat(_idVorticityStrength, vorticityStrength * 0.65f);
                    outerFluxSimMaterial.SetVector(_idSimModeParams, new Vector4(safeOuterSize, outerRes, 1.0f, 0.0f));
                    outerFluxSimMaterial.SetVector(_idFluxAreaLocal, outerArea);
                    outerFluxSimMaterial.SetVector(_idFluxShift, new Vector4(outerUvShift.x * outerInvSteps, outerUvShift.y * outerInvSteps, 0.0f, waterSurfaceY));
                    outerFluxSimMaterial.SetVector(_idOuterFluxAreaLocal, Vector4.zero);
                    outerFluxCRT.Update(outerTotalSubsteps);
                }

                // Step B: Update Primary / Inner High-Res Simulation
                float safeInnerSize = Mathf.Max(windowSize, 0.1f);
                float innerRes = GetCRTResolution(fluxCRT);

                if (usePoolHugoEliasMode)
                {
                    // 2 clean substeps per 60Hz tick (120Hz -> c = 3.26 m/s > 2.20 m/s swim speed):
                    // Subsonic wave speed ensures swimming bow waves surge visibly OUT AHEAD of the 1st-person eyes!
                    int poolSubsteps = ticks * 2;
                    Vector2 rawTargetPool = ComputeTargetCenterXZ();
                    Vector2 targetCenterPool = lockToPoolCenter
                        ? SnapCenterToTexelFor(rawTargetPool, fluxCRT, safeInnerSize)
                        : (_currentCenterXZ + SnapDeltaToSubstepTexelsFor(rawTargetPool - _currentCenterXZ, poolSubsteps, fluxCRT, safeInnerSize));
                    Vector2 deltaXZPool = targetCenterPool - _currentCenterXZ;
                    Vector2 uvShiftPool = deltaXZPool / safeInnerSize;
                    _currentCenterXZ = targetCenterPool;

                    Vector4 innerAreaPool = new Vector4(_currentCenterXZ.x, _currentCenterXZ.y, safeInnerSize, 1.0f / safeInnerSize);
                    float invStepsPool = 1.0f / (float)poolSubsteps;

                    SyncPoolSilhouetteCamera(_currentCenterXZ, safeInnerSize, anyActive, shouldOwnGlobals || _ownsGlobals);
                    fluxSimMaterial.SetVector(_idFluxAreaLocal, innerAreaPool);
                    fluxSimMaterial.SetVector(_idFluxShift, new Vector4(uvShiftPool.x * invStepsPool, uvShiftPool.y * invStepsPool, 0.0f, waterSurfaceY));

                    if (shouldOwnGlobals)
                    {
                        PushGlobalShaderParams(false);
                        _ownsGlobals = true;
                    }
                    fluxCRT.Update(poolSubsteps);
                }
                else
                {
                    int innerSubsteps = ComputeSubsteps(innerRes, safeInnerSize, simHz, targetWaveSpeed, maxSubstepsPerTick, 0.48f);
                    float innerAlpha = ComputeCourantAlpha(innerRes, safeInnerSize, simHz, targetWaveSpeed, innerSubsteps, 0.48f);
                    int innerTotalSubsteps = ticks * innerSubsteps;

                    Vector2 rawTarget = ComputeTargetCenterXZ();
                    Vector2 targetCenter = lockToPoolCenter
                        ? SnapCenterToTexelFor(rawTarget, fluxCRT, safeInnerSize)
                        : (_currentCenterXZ + SnapDeltaToSubstepTexelsFor(rawTarget - _currentCenterXZ, innerTotalSubsteps, fluxCRT, safeInnerSize));
                    Vector2 deltaXZ = targetCenter - _currentCenterXZ;
                    Vector2 uvShift = deltaXZ / safeInnerSize;
                    _currentCenterXZ = targetCenter;

                    Vector4 innerArea = new Vector4(_currentCenterXZ.x, _currentCenterXZ.y, safeInnerSize, 1.0f / safeInnerSize);
                    float innerInvSteps = 1.0f / (float)innerTotalSubsteps;

                    fluxSimMaterial.SetFloat(_idAdvectDt, stepDt / (float)innerSubsteps);
                    fluxSimMaterial.SetFloat(_idFluxCourant, innerAlpha);
                    fluxSimMaterial.SetFloat(_idVorticityStrength, vorticityStrength);
                    fluxSimMaterial.SetVector(_idSimModeParams, new Vector4(safeInnerSize, innerRes, 0.0f, dualActive ? outerToInnerCoupling : 0.0f));
                    fluxSimMaterial.SetVector(_idFluxAreaLocal, innerArea);
                    fluxSimMaterial.SetVector(_idFluxShift, new Vector4(uvShift.x * innerInvSteps, uvShift.y * innerInvSteps, 0.0f, waterSurfaceY));

                    if (dualActive)
                    {
                        fluxSimMaterial.SetTexture(_idOuterFluxTexLocal, outerFluxCRT);
                        fluxSimMaterial.SetVector(_idOuterFluxAreaLocal, outerArea);
                    }
                    else
                    {
                        fluxSimMaterial.SetVector(_idOuterFluxAreaLocal, Vector4.zero);
                    }

                    if (shouldOwnGlobals)
                    {
                        PushGlobalShaderParams(dualActive);
                        _ownsGlobals = true;
                    }
                    fluxCRT.Update(innerTotalSubsteps);
                }
            }
            else if (shouldOwnGlobals)
            {
                PushGlobalShaderParams(dualActive);
                _ownsGlobals = true;
            }
        }

        private bool HasActiveTrackedProps()
        {
            if (trackedProps == null) return false;
            int count = Mathf.Min(trackedProps.Length, 3);
            for (int i = 0; i < count; i++)
            {
                Rigidbody rb = trackedProps[i];
                if (rb != null && rb.velocity.sqrMagnitude > 0.09f)
                {
                    return true;
                }
            }
            return false;
        }

        private void OnDisable()
        {
            if (usePoolHugoEliasMode && contactSilhouetteCamera != null)
            {
                contactSilhouetteCamera.enabled = false;
            }
            if (_ownsGlobals)
            {
                ResetGlobalShaderParams();
                _ownsGlobals = false;
            }
        }

        private void OnDestroy()
        {
            if (usePoolHugoEliasMode && contactSilhouetteCamera != null)
            {
                contactSilhouetteCamera.enabled = false;
            }
            if (_ownsGlobals)
            {
                ResetGlobalShaderParams();
                _ownsGlobals = false;
            }
        }

        private void ResetGlobalShaderParams()
        {
            if (_idGlobalFluxArea != 0)
            {
                BindVector(_idGlobalFluxArea, Vector4.zero);
            }
            if (_idGlobalWaterLevel != 0)
            {
                VRCShader.SetGlobalFloat(_idGlobalWaterLevel, 0.0f);
            }
            if (_idGlobalFluxTex != 0)
            {
                BindTexture(_idGlobalFluxTex, null);
            }
            if (_idGlobalOuterFluxArea != 0)
            {
                BindVector(_idGlobalOuterFluxArea, Vector4.zero);
            }
            if (_idGlobalOuterFluxTex != 0)
            {
                BindTexture(_idGlobalOuterFluxTex, null);
            }
            if (_idGlobalFluxMode != 0)
            {
                BindVector(_idGlobalFluxMode, Vector4.zero);
            }
            if (_idGlobalDepthCamPos != 0)
            {
                VRCShader.SetGlobalVector(_idGlobalDepthCamPos, Vector4.zero);
            }
            if (_idGlobalShadowHull != null)
            {
                for (int s = 0; s < 4; s++)
                {
                    if (_idGlobalShadowHull[s] != 0) BindVector(_idGlobalShadowHull[s], Vector4.zero);
                    if (_idGlobalShadowRot[s] != 0) BindVector(_idGlobalShadowRot[s], Vector4.zero);
                }
            }
        }

        public override void OnPlayerJoined(VRCPlayerApi player)
        {
            RefreshPlayerList(-1);
        }

        public override void OnPlayerLeft(VRCPlayerApi player)
        {
            int leavingId = Utilities.IsValid(player) ? player.playerId : -1;
            RefreshPlayerList(leavingId);
        }

        private void RefreshPlayerList(int excludePlayerId)
        {
            int rawCount = VRCPlayerApi.GetPlayerCount();
            if (rawCount <= 0)
            {
                _cachedPlayerCount = 0;
                return;
            }
            if (_allPlayersBuffer == null || rawCount > _allPlayersBuffer.Length)
            {
                _allPlayersBuffer = new VRCPlayerApi[Mathf.Max(rawCount + 16, 128)];
            }
            VRCPlayerApi.GetPlayers(_allPlayersBuffer);
            // VRChat/ClientSim fires OnPlayerLeft BEFORE removing the leaving player from GetPlayers -> filter out leavingId immediately!
            int writeIdx = 0;
            for (int i = 0; i < rawCount; i++)
            {
                VRCPlayerApi p = _allPlayersBuffer[i];
                if (!Utilities.IsValid(p)) continue;
                if (excludePlayerId >= 0 && p.playerId == excludePlayerId) continue;
                _allPlayersBuffer[writeIdx] = p;
                writeIdx++;
            }
            for (int i = writeIdx; i < rawCount; i++)
            {
                _allPlayersBuffer[i] = null;
            }
            _cachedPlayerCount = writeIdx;
        }

        private void RefreshPlayerList()
        {
            RefreshPlayerList(-1);
        }

        private void PlayWaterSfx(AudioClip clip, Vector3 worldPos, float volumeScale, float pitchMin, float pitchMax)
        {
            if (splashAudioSource == null || clip == null || audioMasterVolume <= 1e-3f)
            {
                return;
            }
            splashAudioSource.transform.position = worldPos;
            splashAudioSource.pitch = Random.Range(pitchMin, pitchMax);
            splashAudioSource.PlayOneShot(clip, Mathf.Clamp01(volumeScale * audioMasterVolume));
        }

        private void ClearAllSources()
        {
            for (int i = 0; i < 12; i++)
            {
                _srcPosRad[i] = Vector4.zero;
                _srcVelImp[i] = Vector4.zero;
            }
            for (int hs = 0; hs < 5; hs++)
            {
                _srcShape[hs] = Vector4.zero;
                _srcPrevPos[hs] = Vector4.zero;
            }
            for (int j = 0; j < 4; j++)
            {
                _activeDropImp[j] = Vector4.zero;
            }
        }

        private void ScheduleBallisticSplashImpact(Vector2 landingXZ, float delaySec, float radius, float strength)
        {
            Vector3 probePos = new Vector3(landingXZ.x, waterSurfaceY, landingXZ.y);
            if (waterZone != null && !waterZone.ContainsVolume(probePos, waterZone.GetWaveTopMargin()))
            {
                return;
            }

            int idx = _dropCursor;
            _dropCursor = (_dropCursor + 1) % MaxDropSlots;

            _dropXZ[idx] = landingXZ;
            _dropDelay[idx] = Mathf.Max(delaySec, 0.04f);
            _dropLife[idx] = 0.11f;
            _dropRadius[idx] = Mathf.Clamp(radius, 0.16f, 0.55f);
            _dropStrength[idx] = Mathf.Clamp(strength, 0.15f, 1.35f);
        }

        private void UpdateBallisticSplashImpacts(float dt)
        {
            int activeOut = 0;
            for (int i = 0; i < MaxDropSlots; i++)
            {
                if (_dropStrength[i] <= 1e-4f) continue;

                if (_dropDelay[i] > 0.0f)
                {
                    _dropDelay[i] -= dt;
                    continue;
                }

                if (_dropLife[i] > 0.0f)
                {
                    float normLife = _dropLife[i] / 0.11f;
                    if (activeOut < 4)
                    {
                        _activeDropImp[activeOut] = new Vector4(
                            _dropXZ[i].x,
                            _dropXZ[i].y,
                            _dropRadius[i],
                            _dropStrength[i] * normLife);
                        activeOut++;
                    }
                    _dropLife[i] -= dt;
                    if (_dropLife[i] <= 0.0f)
                    {
                        _dropStrength[i] = 0.0f;
                    }
                }
            }
        }

        private bool IsValidAvatarBone(Vector3 bonePos, Vector3 feetOrigin)
        {
            return bonePos != Vector3.zero && (bonePos - feetOrigin).sqrMagnitude < 6.25f;
        }

        /// <summary>
        /// Exact 3D 2-segment limb chain (pTop -> pMid -> pTip) intersection with Y = waterY plane:
        /// Resolves the exact (x, z) coordinate and interpolated anatomical radius where a thigh, calf,
        /// ankle, forearm, wrist, or fingertip pierces or skims the pool surface!
        /// </summary>
        private bool EvaluateChainWaterlineSlice(
            Vector3 pTop, float rTop,
            Vector3 pMid, float rMid,
            Vector3 pTip, float rTip,
            float waterY, float skimBand)
        {
            float dTop = pTop.y - waterY;
            float dMid = pMid.y - waterY;
            float dTip = pTip.y - waterY;

            // 1. Lower segment (Mid -> Tip, e.g. Knee->Foot or Elbow->Fingertip) pierces Y = waterY
            if ((dMid >= 0.0f && dTip <= 0.0f) || (dMid <= 0.0f && dTip >= 0.0f))
            {
                float denom = pTip.y - pMid.y;
                float t = (Mathf.Abs(denom) > 1e-4f) ? Mathf.Clamp01((waterY - pMid.y) / denom) : 0.5f;
                _sliceHitXZ = new Vector2(Mathf.Lerp(pMid.x, pTip.x, t), Mathf.Lerp(pMid.z, pTip.z, t));
                _sliceHitRadius = Mathf.Lerp(rMid, rTip, t);
                _sliceHitWeight = 1.0f;
                return true;
            }

            // 2. Upper segment (Top -> Mid, e.g. Hip->Knee or Shoulder->Elbow) pierces Y = waterY
            if ((dTop >= 0.0f && dMid <= 0.0f) || (dTop <= 0.0f && dMid >= 0.0f))
            {
                float denom = pMid.y - pTop.y;
                float t = (Mathf.Abs(denom) > 1e-4f) ? Mathf.Clamp01((waterY - pTop.y) / denom) : 0.5f;
                _sliceHitXZ = new Vector2(Mathf.Lerp(pTop.x, pMid.x, t), Mathf.Lerp(pTop.z, pMid.z, t));
                _sliceHitRadius = Mathf.Lerp(rTop, rMid, t);
                _sliceHitWeight = 1.0f;
                return true;
            }

            // 3. Distal tip (Foot sole or Fingertips/Palm) skimming right near the free surface
            if (Mathf.Abs(dTip) <= skimBand)
            {
                _sliceHitXZ = new Vector2(pTip.x, pTip.z);
                _sliceHitRadius = rTip;
                _sliceHitWeight = 1.0f - Mathf.Clamp01(Mathf.Abs(dTip) / Mathf.Max(skimBand, 0.01f));
                return _sliceHitWeight > 0.02f;
            }

            // 4. Shallow horizontal submerged stroke just beneath the water surface (e.g. breaststroke / surface swim)
            if (dTop < 0.0f && dMid < 0.0f && dTip < 0.0f)
            {
                Vector3 bestP = pTip;
                float bestR = rTip;
                if (pMid.y > bestP.y) { bestP = pMid; bestR = rMid; }
                if (pTop.y > bestP.y) { bestP = pTop; bestR = rTop; }
                float subDepth = waterY - bestP.y;
                if (subDepth <= 0.24f)
                {
                    _sliceHitXZ = new Vector2(bestP.x, bestP.z);
                    _sliceHitRadius = bestR;
                    _sliceHitWeight = (1.0f - Mathf.Clamp01(subDepth / 0.24f)) * 0.78f;
                    return _sliceHitWeight > 0.02f;
                }
            }

            return false;
        }

        private void GatherLocalPlayerSourcesAndSplashes(float dt)
        {
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (!Utilities.IsValid(lp)) return;

            Vector3 feet = lp.GetPosition();
            Vector3 vel = lp.GetVelocity();
            VRCPlayerApi.TrackingData head = lp.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);

            if (waterZone.InDryVolume(feet + Vector3.up * 0.25f, spatialAudio != null ? spatialAudio.dryCabinVolumes : null))
            {
                _wasPlayerInWater = false;
                _limbsInitialized = false;
                _legSliceValid_L = false;
                _legSliceValid_R = false;
                _armSliceValid_L = false;
                _armSliceValid_R = false;
                _smoothedHorizVel = Vector2.zero;
                return;
            }

            bool inPool = waterZone.ContainsVolume(feet, waterZone.GetWaveTopMargin());
            float meanWaterY = waterZone.SampleWaterHeight(feet);
            float submersion = meanWaterY - feet.y;
            bool nowInWater = inPool && (submersion > 0.04f);

            float horizSpeed = Mathf.Sqrt(vel.x * vel.x + vel.z * vel.z);
            Vector3 headFwd3 = head.rotation * Vector3.forward;
            Vector3 bodyFwd = new Vector3(headFwd3.x, 0.0f, headFwd3.z);
            if (bodyFwd.sqrMagnitude > 1e-4f) bodyFwd.Normalize();
            else bodyFwd = Vector3.forward;

            Vector3 flatFwd = new Vector3(vel.x, 0.0f, vel.z);
            if (flatFwd.sqrMagnitude > 0.01f)
            {
                flatFwd.Normalize();
            }
            else
            {
                flatFwd = bodyFwd;
            }
            Vector3 bodyRight = new Vector3(bodyFwd.z, 0.0f, -bodyFwd.x);

            // 1. Detect Responsive Water Entry, Deck Hop-In & In-Pool Jump-Slam
            // Slow tiptoeing down stairs (< 0.65 m/s) stays pure calm glass waves; brisk entry, deck hops & Space jumps emit clean droplets & plunge waves!
            if (nowInWater && _entrySplashCooldown <= 0.0f)
            {
                if (!_wasPlayerInWater)
                {
                    float impactSpeed = Mathf.Max(-vel.y, horizSpeed * 0.55f);
                    if (impactSpeed > 0.65f)
                    {
                        float strength = Mathf.Clamp((impactSpeed - 0.35f) / 3.0f, 0.50f, 1.35f);
                        _plungeImpulseTimer = 0.22f;
                        _plungeImpulseStrength = strength * 1.15f;
                        _hasPlungeOverrideXZ = false;
                        _entrySplashCooldown = 0.55f;

                        // Spawn slightly forward of feet so 1st-person players see the splash droplets & plunge ring right ahead!
                        Vector3 splashPos = new Vector3(feet.x + flatFwd.x * 0.55f, meanWaterY + 0.02f, feet.z + flatFwd.z * 0.55f);
                        EmitEntrySplash(splashPos, strength);
                        if (spatialAudio != null)
                        {
                            spatialAudio.PlayPlungeSplash(splashPos, strength * 0.85f, false);
                        }
                        else
                        {
                            PlayWaterSfx(plungeClip, splashPos, Mathf.Clamp(strength * 0.85f, 0.35f, 1.0f), 0.86f, 1.08f);
                        }
                    }
                }
                else
                {
                    // Responsive in-pool jump landing (Space in ClientSim reaches ~1.5-2.6 m/s fall speed despite water drag!)
                    bool impactArrest = _hasPrevVertVel && _prevPlayerVertVel < -1.15f && (vel.y - _prevPlayerVertVel) > 0.55f;
                    bool fastDownPlunge = vel.y < -1.45f && submersion > 0.08f && submersion < 1.35f;
                    if (impactArrest || fastDownPlunge)
                    {
                        float slamSpeed = Mathf.Max(-vel.y, -_prevPlayerVertVel);
                        float strength = Mathf.Clamp((slamSpeed - 0.65f) / 2.6f, 0.55f, 1.35f);
                        _plungeImpulseTimer = 0.22f;
                        _plungeImpulseStrength = strength * 1.15f;
                        _hasPlungeOverrideXZ = false;
                        _entrySplashCooldown = 0.65f;

                        Vector3 splashPos = new Vector3(feet.x + bodyFwd.x * 0.55f, meanWaterY + 0.02f, feet.z + bodyFwd.z * 0.55f);
                        EmitEntrySplash(splashPos, strength);
                        if (spatialAudio != null)
                        {
                            spatialAudio.PlayPlungeSplash(splashPos, strength * 0.85f, false);
                        }
                        else
                        {
                            PlayWaterSfx(plungeClip, splashPos, Mathf.Clamp(strength * 0.85f, 0.35f, 1.0f), 0.86f, 1.08f);
                        }
                    }
                }
            }
            _wasPlayerInWater = nowInWater;
            _prevPlayerVertVel = vel.y;
            _hasPrevVertVel = true;

            if (!inPool && !_hasPlungeOverrideXZ)
            {
                _legSliceValid_L = false;
                _legSliceValid_R = false;
                _smoothedHorizVel = Vector2.zero;

                // Allow VR players leaning over a pool coping / pier edge to splash & trail hands in the water!
                if (IsLocalPlayerNearPool(1.5f))
                {
                    float edgeInnerRes = GetCRTResolution(fluxCRT);
                    float edgeInnerDx = Mathf.Max(windowSize, 0.1f) / edgeInnerRes;
                    float edgeMinRad = Mathf.Max(edgeInnerDx * 4.4f, 0.145f);
                    float edgeEyeH = Mathf.Clamp(head.position.y - feet.y, 0.55f, 2.45f);
                    Vector3 edgeHips = lp.GetBonePosition(HumanBodyBones.Hips);
                    if (!IsValidAvatarBone(edgeHips, feet)) edgeHips = feet + Vector3.up * (edgeEyeH * 0.53f);
                    Vector3 edgeChest = lp.GetBonePosition(HumanBodyBones.Chest);
                    if (!IsValidAvatarBone(edgeChest, feet)) edgeChest = Vector3.Lerp(edgeHips, head.position, 0.52f);

                    VRCPlayerApi.TrackingData lhEdge = lp.GetTrackingData(VRCPlayerApi.TrackingDataType.LeftHand);
                    VRCPlayerApi.TrackingData rhEdge = lp.GetTrackingData(VRCPlayerApi.TrackingDataType.RightHand);
                    Vector3 lUpEdge = lp.GetBonePosition(HumanBodyBones.LeftUpperArm);
                    Vector3 lLoEdge = lp.GetBonePosition(HumanBodyBones.LeftLowerArm);
                    Vector3 rUpEdge = lp.GetBonePosition(HumanBodyBones.RightUpperArm);
                    Vector3 rLoEdge = lp.GetBonePosition(HumanBodyBones.RightLowerArm);
                    if (!IsValidAvatarBone(lUpEdge, feet)) lUpEdge = edgeChest + bodyRight * (-0.18f) + Vector3.up * 0.08f;
                    if (!IsValidAvatarBone(rUpEdge, feet)) rUpEdge = edgeChest + bodyRight * ( 0.18f) + Vector3.up * 0.08f;
                    if (!IsValidAvatarBone(lLoEdge, feet)) lLoEdge = Vector3.Lerp(lUpEdge, lhEdge.position, 0.52f);
                    if (!IsValidAvatarBone(rLoEdge, feet)) rLoEdge = Vector3.Lerp(rUpEdge, rhEdge.position, 0.52f);

                    Vector3 lDirE = lhEdge.position - lLoEdge;
                    if (lDirE.sqrMagnitude > 1e-4f) lDirE.Normalize(); else lDirE = Vector3.down;
                    Vector3 rDirE = rhEdge.position - rLoEdge;
                    if (rDirE.sqrMagnitude > 1e-4f) rDirE.Normalize(); else rDirE = Vector3.down;
                    Vector3 lTipE = lhEdge.position + lDirE * 0.075f;
                    Vector3 rTipE = rhEdge.position + rDirE * 0.075f;

                    float lWaterY = waterZone.SampleWaterHeight(lTipE);
                    float rWaterY = waterZone.SampleWaterHeight(rTipE);
                    UpdateArmWaterlineSlot(3, lUpEdge, Mathf.Max(0.15f, edgeMinRad * 0.92f), lLoEdge, Mathf.Max(0.14f, edgeMinRad * 0.88f), lTipE, Mathf.Max(0.13f, edgeMinRad * 0.85f), lWaterY, dt, true);
                    UpdateArmWaterlineSlot(4, rUpEdge, Mathf.Max(0.15f, edgeMinRad * 0.92f), rLoEdge, Mathf.Max(0.14f, edgeMinRad * 0.88f), rTipE, Mathf.Max(0.13f, edgeMinRad * 0.85f), rWaterY, dt, false);
                    _prevArmTip3D_L = lTipE;
                    _prevArmTip3D_R = rTipE;
                    _limbsInitialized = true;
                    return;
                }

                _limbsInitialized = false;
                _armSliceValid_L = false;
                _armSliceValid_R = false;
                return;
            }
            if (!inPool && _hasPlungeOverrideXZ && _plungeImpulseTimer > 0.0f)
            {
                float pT = Mathf.Clamp01(_plungeImpulseTimer / 0.22f);
                _srcPosRad[0] = new Vector4(_plungeOverrideXZ.x, _plungeOverrideXZ.y, Mathf.Lerp(0.30f, 0.74f, pT), 1.0f);
                _srcVelImp[0] = new Vector4(0.0f, 0.0f, -_plungeImpulseStrength * 1.15f * pT, 0.56f * _plungeImpulseStrength * pT);
                _srcShape[0] = new Vector4(1.05f, 0.0f, 1.0f, 0.42f);
                return;
            }

            // Smooth center-of-mass velocity & detect genuine start/stop acceleration (steady walking emits ZERO concentric rings!)
            Vector2 rawHorizVel = new Vector2(vel.x, vel.z);
            float smoothT = 1.0f - Mathf.Exp(-10.0f * dt);
            Vector2 prevSmoothVel = _smoothedHorizVel;
            _smoothedHorizVel = Vector2.Lerp(_smoothedHorizVel, rawHorizVel, smoothT);
            float smoothSpeed = _smoothedHorizVel.magnitude;
            float accelMag = ((_smoothedHorizVel - prevSmoothVel) / Mathf.Max(dt, 1e-3f)).magnitude;

            float innerRes = GetCRTResolution(fluxCRT);
            float innerDx = Mathf.Max(windowSize, 0.1f) / innerRes;
            // Smooth human boundary-layer minimum radius (>= 4.4 texels & >= 14.5cm -> silky broad pool swells, ZERO corrugated washboard!)
            float minSafeLimbRad = Mathf.Max(innerDx * 4.4f, 0.145f);

            // 2. Gather Humanoid Skeleton Chains (with seamless anatomical fallback for Generic / ClientSim avatars!)
            _stridePhase += horizSpeed * 1.75f * dt;
            Vector3 lFoot = lp.GetBonePosition(HumanBodyBones.LeftFoot);
            Vector3 rFoot = lp.GetBonePosition(HumanBodyBones.RightFoot);
            bool hasAvatarFeet = (lFoot != Vector3.zero || rFoot != Vector3.zero)
                              && IsValidAvatarBone(lFoot, feet)
                              && IsValidAvatarBone(rFoot, feet);

            Vector3 hips = lp.GetBonePosition(HumanBodyBones.Hips);
            Vector3 chest = lp.GetBonePosition(HumanBodyBones.Chest);
            Vector3 lUpLeg = lp.GetBonePosition(HumanBodyBones.LeftUpperLeg);
            Vector3 lLoLeg = lp.GetBonePosition(HumanBodyBones.LeftLowerLeg);
            Vector3 rUpLeg = lp.GetBonePosition(HumanBodyBones.RightUpperLeg);
            Vector3 rLoLeg = lp.GetBonePosition(HumanBodyBones.RightLowerLeg);

            float eyeH = Mathf.Clamp(head.position.y - feet.y, 0.55f, 2.45f);
            if (!IsValidAvatarBone(hips, feet))
            {
                hips = feet + Vector3.up * (eyeH * 0.53f);
            }
            if (!IsValidAvatarBone(chest, feet))
            {
                chest = Vector3.Lerp(hips, head.position, 0.52f);
            }

            // Refine body sagittal orientation from actual pelvis/hip lateral axis when available
            if (IsValidAvatarBone(lUpLeg, feet) && IsValidAvatarBone(rUpLeg, feet))
            {
                Vector3 hipLat = rUpLeg - lUpLeg;
                hipLat.y = 0.0f;
                if (hipLat.sqrMagnitude > 0.002f)
                {
                    hipLat.Normalize();
                    Vector3 pelvFwd = new Vector3(-hipLat.z, 0.0f, hipLat.x);
                    if (Vector3.Dot(pelvFwd, bodyFwd) < 0.0f) pelvFwd = -pelvFwd;
                    bodyFwd = pelvFwd;
                    bodyRight = hipLat;
                }
            }

            if (!hasAvatarFeet)
            {
                float sL = Mathf.Sin(_stridePhase);
                float sR = -sL;
                float strideAmp = Mathf.Clamp01(horizSpeed / 1.8f);
                lFoot = feet + bodyRight * (-0.145f) + flatFwd * (0.22f * sL * strideAmp) + Vector3.up * Mathf.Max(0.0f, sL * 0.09f * strideAmp);
                rFoot = feet + bodyRight * ( 0.145f) + flatFwd * (0.22f * sR * strideAmp) + Vector3.up * Mathf.Max(0.0f, sR * 0.09f * strideAmp);
            }
            if (!IsValidAvatarBone(lUpLeg, feet)) lUpLeg = hips + bodyRight * (-0.135f) + Vector3.down * 0.06f;
            if (!IsValidAvatarBone(rUpLeg, feet)) rUpLeg = hips + bodyRight * ( 0.135f) + Vector3.down * 0.06f;
            if (!IsValidAvatarBone(lLoLeg, feet)) lLoLeg = Vector3.Lerp(lUpLeg, lFoot, 0.50f) + bodyFwd * 0.03f;
            if (!IsValidAvatarBone(rLoLeg, feet)) rLoLeg = Vector3.Lerp(rUpLeg, rFoot, 0.50f) + bodyFwd * 0.03f;

            // 3. Slot 0: Oriented Elliptical Torso/Waist Waterline Slice (in Pool Hugo-Elias mode, always active when submerged for seamless ClientSim fallback!)
            float torsoSubStart = usePoolHugoEliasMode ? 0.05f : Mathf.Min(0.40f, eyeH * 0.36f);
            bool hasPlunge = (_plungeImpulseTimer > 0.0f);
            float accelImp = (!usePoolHugoEliasMode && submersion > 0.14f && accelMag > 2.8f)
                ? -Mathf.Clamp((accelMag - 2.8f) * 0.14f, 0.0f, 0.42f)
                : 0.0f;

            if (submersion > torsoSubStart || hasPlunge || Mathf.Abs(accelImp) > 1e-4f)
            {
                Vector2 torsoXZ = _hasPlungeOverrideXZ ? _plungeOverrideXZ : new Vector2(hips.x, hips.z);
                float torsoSagRad = Mathf.Max(0.24f, minSafeLimbRad * 1.45f);
                float torsoLatAspect = 1.45f; // Smooth human hull bow contour

                if (!_hasPlungeOverrideXZ && EvaluateChainWaterlineSlice(head.position, 0.16f, chest, 0.24f, hips, 0.24f, meanWaterY, 0.07f))
                {
                    torsoXZ = _sliceHitXZ;
                    torsoSagRad = Mathf.Max(_sliceHitRadius, minSafeLimbRad * 1.45f);
                }
                else if (!_hasPlungeOverrideXZ)
                {
                    torsoXZ = new Vector2(feet.x + flatFwd.x * 0.08f, feet.z + flatFwd.z * 0.08f);
                }

                float torsoWeight = hasPlunge
                    ? 1.0f
                    : (usePoolHugoEliasMode
                        ? Mathf.Clamp01((submersion - 0.03f) / 0.18f)
                        : Mathf.Clamp01((submersion - torsoSubStart * 0.70f) / 0.24f));
                if (Mathf.Abs(accelImp) > 1e-4f && torsoWeight < 0.50f)
                {
                    torsoWeight = 0.50f;
                }

                float vertImp0 = accelImp;
                // Crystal-clear glassy water during calm walking; gentle aerated wake froth only when briskly wading/diving!
                float foam0 = Mathf.Clamp01((smoothSpeed - 1.15f) / 1.85f) * 0.24f;
                if (hasPlunge)
                {
                    float pT = Mathf.Clamp01(_plungeImpulseTimer / 0.22f);
                    torsoSagRad = Mathf.Lerp(torsoSagRad, 0.72f, pT);
                    torsoLatAspect = Mathf.Lerp(torsoLatAspect, 1.08f, pT);
                    vertImp0 = -_plungeImpulseStrength * 1.15f * pT;
                    foam0 = Mathf.Max(foam0, 0.56f * _plungeImpulseStrength * pT);
                }

                // In Pool Hugo-Elias mode, keep ClientSim fallback silhouette present even when standing still so deltaM = 0 (zero vanishing pop!)
                float motionGate = (usePoolHugoEliasMode || hasPlunge || Mathf.Abs(vertImp0) > 1e-4f)
                    ? 1.0f
                    : Mathf.Clamp01((smoothSpeed - 0.05f) / 0.28f);
                if (torsoWeight * motionGate > 0.01f)
                {
                    float strokePhaseVal = usePoolHugoEliasMode ? Mathf.Sin(_stridePhase * 1.45f) : 0.50f;
                    _srcPosRad[0] = new Vector4(torsoXZ.x, torsoXZ.y, torsoSagRad, torsoWeight * motionGate);
                    _srcVelImp[0] = new Vector4(_smoothedHorizVel.x, _smoothedHorizVel.y, vertImp0, foam0);
                    _srcShape[0] = new Vector4(torsoLatAspect, bodyFwd.x, bodyFwd.z, strokePhaseVal);

                    // Subtle brisk-swimming forward stroke droplets & bubbles in 1st-person view (0 when idle or slow wading!)
                    if (usePoolHugoEliasMode && submersion > 0.60f && smoothSpeed > 1.05f && _wadeDropRingCd <= 0.0f)
                    {
                        float sideSign = (strokePhaseVal >= 0.0f) ? 1.0f : -1.0f;
                        Vector3 strokePos = new Vector3(
                            torsoXZ.x + flatFwd.x * 0.68f + bodyRight.x * (sideSign * 0.34f),
                            meanWaterY + 0.03f,
                            torsoXZ.y + flatFwd.z * 0.68f + bodyRight.z * (sideSign * 0.34f));
                        if (crystalBeadEmitter != null)
                        {
                            Vector3 aim = (Vector3.up * 0.85f + flatFwd * 0.65f + bodyRight * (sideSign * 0.45f)).normalized;
                            crystalBeadEmitter.transform.position = strokePos;
                            crystalBeadEmitter.transform.rotation = Quaternion.LookRotation(aim);
                            crystalBeadEmitter.Emit(Mathf.Clamp((int)(smoothSpeed * 1.8f), 3, 5));
                        }
                        if (underwaterBubbleEmitter != null)
                        {
                            underwaterBubbleEmitter.transform.position = strokePos - Vector3.up * 0.16f;
                            underwaterBubbleEmitter.Emit(3);
                        }
                        _wadeDropRingCd = 0.36f;
                    }
                }
            }

            // 4. Slots 1 & 2: Smooth Twin-Leg Waterline Slices (silky human boundary layer -> broad glassy V-wake, zero washboard!)
            float rThigh = Mathf.Max(0.20f, minSafeLimbRad);
            float rCalf  = Mathf.Max(0.175f, minSafeLimbRad);
            float rAnkle = Mathf.Max(0.155f, minSafeLimbRad);

            bool lInWater = lFoot.y <= meanWaterY + 0.03f;
            bool rInWater = rFoot.y <= meanWaterY + 0.03f;
            if (_limbsInitialized)
            {
                if (lInWater && !_prevLeftFootInWater && horizSpeed > 0.22f && submersion < 0.52f)
                {
                    _leftFootEntryTimer = 0.08f;
                    _leftFootEntryXZ = new Vector2(lFoot.x, lFoot.z);
                    if (_stepAudioCd_L <= 0.0f)
                    {
                        Vector3 stepPos = new Vector3(lFoot.x, meanWaterY + 0.02f, lFoot.z);
                        float stepGain = Mathf.Clamp(horizSpeed * 0.28f, 0.16f, 0.62f);
                        if (spatialAudio != null) spatialAudio.PlayFootstepSplash(stepPos, stepGain, true);
                        else PlayWaterSfx(stepClipA != null ? stepClipA : wadeClip, stepPos, stepGain, 0.92f, 1.08f);
                        if (horizSpeed > 1.05f && crystalBeadEmitter != null)
                        {
                            crystalBeadEmitter.transform.position = stepPos + Vector3.up * 0.03f;
                            crystalBeadEmitter.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
                            crystalBeadEmitter.Emit(Mathf.Clamp((int)(horizSpeed * 2.2f), 3, 6));
                        }
                        _stepAudioCd_L = 0.22f;
                    }
                }
                if (rInWater && !_prevRightFootInWater && horizSpeed > 0.22f && submersion < 0.52f)
                {
                    _rightFootEntryTimer = 0.08f;
                    _rightFootEntryXZ = new Vector2(rFoot.x, rFoot.z);
                    if (_stepAudioCd_R <= 0.0f)
                    {
                        Vector3 stepPos = new Vector3(rFoot.x, meanWaterY + 0.02f, rFoot.z);
                        float stepGain = Mathf.Clamp(horizSpeed * 0.28f, 0.16f, 0.62f);
                        if (spatialAudio != null) spatialAudio.PlayFootstepSplash(stepPos, stepGain, false);
                        else PlayWaterSfx(stepClipB != null ? stepClipB : wadeClip, stepPos, stepGain, 0.92f, 1.08f);
                        if (horizSpeed > 1.05f && crystalBeadEmitter != null)
                        {
                            crystalBeadEmitter.transform.position = stepPos + Vector3.up * 0.03f;
                            crystalBeadEmitter.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
                            crystalBeadEmitter.Emit(Mathf.Clamp((int)(horizSpeed * 2.2f), 3, 6));
                        }
                        _stepAudioCd_R = 0.22f;
                    }
                }
            }
            _prevLeftFootInWater = lInWater;
            _prevRightFootInWater = rInWater;

            UpdateLegWaterlineSlot(1, lUpLeg, rThigh, lLoLeg, rCalf, lFoot, rAnkle, meanWaterY, dt, bodyFwd, true);
            UpdateLegWaterlineSlot(2, rUpLeg, rThigh, rLoLeg, rCalf, rFoot, rAnkle, meanWaterY, dt, bodyFwd, false);

            // 5. Slots 3 & 4: Exact Left & Right Arm / Hand / Fingertip Waterline Slices
            VRCPlayerApi.TrackingData lh = lp.GetTrackingData(VRCPlayerApi.TrackingDataType.LeftHand);
            VRCPlayerApi.TrackingData rh = lp.GetTrackingData(VRCPlayerApi.TrackingDataType.RightHand);
            Vector3 lUpArm = lp.GetBonePosition(HumanBodyBones.LeftUpperArm);
            Vector3 lLoArm = lp.GetBonePosition(HumanBodyBones.LeftLowerArm);
            Vector3 rUpArm = lp.GetBonePosition(HumanBodyBones.RightUpperArm);
            Vector3 rLoArm = lp.GetBonePosition(HumanBodyBones.RightLowerArm);

            if (!IsValidAvatarBone(lUpArm, feet)) lUpArm = chest + bodyRight * (-0.18f) + Vector3.up * 0.08f;
            if (!IsValidAvatarBone(rUpArm, feet)) rUpArm = chest + bodyRight * ( 0.18f) + Vector3.up * 0.08f;
            if (!IsValidAvatarBone(lLoArm, feet)) lLoArm = Vector3.Lerp(lUpArm, lh.position, 0.52f);
            if (!IsValidAvatarBone(rLoArm, feet)) rLoArm = Vector3.Lerp(rUpArm, rh.position, 0.52f);

            Vector3 lHandDir = (lh.position - lLoArm);
            if (lHandDir.sqrMagnitude > 1e-4f) lHandDir.Normalize(); else lHandDir = Vector3.down;
            Vector3 rHandDir = (rh.position - rLoArm);
            if (rHandDir.sqrMagnitude > 1e-4f) rHandDir.Normalize(); else rHandDir = Vector3.down;
            Vector3 lFingerTip = lh.position + lHandDir * 0.075f;
            Vector3 rFingerTip = rh.position + rHandDir * 0.075f;

            float rUpperArm = Mathf.Max(0.15f, minSafeLimbRad * 0.92f);
            float rForearm  = Mathf.Max(0.14f, minSafeLimbRad * 0.88f);
            float rHandTip  = Mathf.Max(0.13f, minSafeLimbRad * 0.85f);

            UpdateArmWaterlineSlot(3, lUpArm, rUpperArm, lLoArm, rForearm, lFingerTip, rHandTip, meanWaterY, dt, true);
            UpdateArmWaterlineSlot(4, rUpArm, rUpperArm, rLoArm, rForearm, rFingerTip, rHandTip, meanWaterY, dt, false);

            // Report dominant continuous wading/paddling motion to 3D Spatial Water Audio
            if (spatialAudio != null && submersion > 0.02f)
            {
                float handSpd = 0.0f;
                if (_limbsInitialized)
                {
                    if (_armSliceValid_L) handSpd = Mathf.Max(handSpd, ((lFingerTip - _prevArmTip3D_L) / dt).magnitude * 0.65f);
                    if (_armSliceValid_R) handSpd = Mathf.Max(handSpd, ((rFingerTip - _prevArmTip3D_R) / dt).magnitude * 0.65f);
                }
                float reportSpd = Mathf.Max(smoothSpeed, handSpd);
                Vector3 swishPos = new Vector3(feet.x + flatFwd.x * 0.16f, meanWaterY + 0.02f, feet.z + flatFwd.z * 0.16f);
                spatialAudio.ReportContinuousMotion(swishPos, reportSpd, submersion);
            }

            _prevArmTip3D_L = lFingerTip;
            _prevArmTip3D_R = rFingerTip;
            _limbsInitialized = true;

            // Clean, Restrained Wading Spray (THE Swimming Pool style: calm wading = pure glassy 3D waves, ZERO particle spam!)
            // Only brisk running (> 1.45 m/s) kicks sparse, tiny sunlit droplets near the surface — NEVER vertical walls or doily stickers!
            if (submersion > 0.03f && head.position.y > meanWaterY - 0.10f && horizSpeed > 1.45f)
            {
                float spd01 = Mathf.Clamp((horizSpeed - 1.45f) / 2.2f, 0.15f, 1.0f);
                _wadeBeadAccum += dt * (10.0f * spd01);
                if (_wadeBeadAccum >= 1.0f && crystalBeadEmitter != null)
                {
                    int bCount = Mathf.Clamp((int)_wadeBeadAccum, 1, 2);
                    _wadeBeadAccum -= (float)bCount;

                    Vector2 emitOriginXZ = new Vector2(feet.x + flatFwd.x * 0.20f, feet.z + flatFwd.z * 0.20f);
                    if (_legSliceValid_L && _legSliceValid_R)
                    {
                        emitOriginXZ = (Random.value < 0.5f) ? _smoothLegSliceXZ_L : _smoothLegSliceXZ_R;
                    }
                    Vector3 kickPos = new Vector3(
                        emitOriginXZ.x + flatFwd.x * 0.14f + Random.Range(-0.10f, 0.10f),
                        meanWaterY + 0.025f,
                        emitOriginXZ.y + flatFwd.z * 0.14f + Random.Range(-0.10f, 0.10f));
                    Vector3 aim = (Vector3.up * 0.85f + flatFwd * 1.10f).normalized;
                    crystalBeadEmitter.transform.position = kickPos;
                    crystalBeadEmitter.transform.rotation = Quaternion.LookRotation(aim);
                    crystalBeadEmitter.Emit(bCount);

                    if (_wadeAudioCd <= 0.0f)
                    {
                        float sfxVol = Mathf.Clamp(spd01 * 0.42f, 0.15f, 0.55f);
                        if (spatialAudio != null)
                        {
                            spatialAudio.PlayFootstepSplash(kickPos, sfxVol, Random.value < 0.5f);
                        }
                        else
                        {
                            PlayWaterSfx(wadeClip, kickPos, sfxVol, 0.90f, 1.16f);
                        }
                        _wadeAudioCd = Mathf.Lerp(0.42f, 0.25f, Mathf.Clamp01(spd01));
                    }
                }
            }

            // Underwater Swimming Rising Air Bubbles
            if ((head.position.y < meanWaterY - 0.12f || (submersion > 0.85f && horizSpeed > 0.55f)) && underwaterBubbleEmitter != null)
            {
                float bRate = (head.position.y < meanWaterY - 0.12f) ? (4.0f + vel.magnitude * 7.5f) : (horizSpeed * 4.5f);
                _bubbleAccum += dt * bRate;
                if (_bubbleAccum >= 1.0f)
                {
                    int cnt = Mathf.Clamp((int)_bubbleAccum, 1, 4);
                    _bubbleAccum -= (float)cnt;
                    Vector3 hf = head.rotation * Vector3.forward;
                    Vector3 bPos = new Vector3(
                        head.position.x + hf.x * 0.32f + Random.Range(-0.20f, 0.20f),
                        Mathf.Min(head.position.y - 0.16f, meanWaterY - 0.14f),
                        head.position.z + hf.z * 0.32f + Random.Range(-0.20f, 0.20f));
                    underwaterBubbleEmitter.transform.position = bPos;
                    underwaterBubbleEmitter.Emit(cnt);
                }
            }
        }

        private void UpdateLegWaterlineSlot(
            int slot,
            Vector3 pHip, float rHip,
            Vector3 pKnee, float rKnee,
            Vector3 pFoot, float rFoot,
            float waterY, float dt,
            Vector3 bodyFwd,
            bool isLeft)
        {
            float entryTimer = isLeft ? _leftFootEntryTimer : _rightFootEntryTimer;
            Vector2 entryXZ = isLeft ? _leftFootEntryXZ : _rightFootEntryXZ;

            bool hasSlice = EvaluateChainWaterlineSlice(pHip, rHip, pKnee, rKnee, pFoot, rFoot, waterY, 0.045f);
            if (!hasSlice && entryTimer <= 0.0f)
            {
                if (isLeft) { _legSliceValid_L = false; _smoothLegRelVel_L = Vector2.zero; }
                else        { _legSliceValid_R = false; _smoothLegRelVel_R = Vector2.zero; }
                return;
            }

            Vector2 rawXZ = hasSlice ? _sliceHitXZ : entryXZ;
            float rad = hasSlice ? _sliceHitRadius : rFoot;
            float sliceW = hasSlice ? _sliceHitWeight : 0.70f;

            bool wasValid = isLeft ? _legSliceValid_L : _legSliceValid_R;
            Vector2 smoothXZ = isLeft ? _smoothLegSliceXZ_L : _smoothLegSliceXZ_R;
            Vector2 prevXZ = isLeft ? _prevLegSliceXZ_L : _prevLegSliceXZ_R;
            Vector2 smoothRel = isLeft ? _smoothLegRelVel_L : _smoothLegRelVel_R;

            if (!wasValid || (rawXZ - smoothXZ).sqrMagnitude > 0.64f)
            {
                smoothXZ = rawXZ;
                prevXZ = rawXZ;
                smoothRel = Vector2.zero;
            }
            else
            {
                float posLerp = 1.0f - Mathf.Exp(-26.0f * dt);
                smoothXZ = Vector2.Lerp(smoothXZ, rawXZ, posLerp);
                Vector2 rawSliceVel = (smoothXZ - prevXZ) / Mathf.Max(dt, 1e-3f);
                // Filter out violent walk-animation foot swing spikes while retaining smooth FBT leg kicks!
                Vector2 relTarget = rawSliceVel - _smoothedHorizVel;
                float relMag = relTarget.magnitude;
                if (relMag > 0.55f) relTarget *= (0.55f / relMag);
                smoothRel = Vector2.Lerp(smoothRel, relTarget, 1.0f - Mathf.Exp(-7.0f * dt));
                prevXZ = smoothXZ;
            }

            if (isLeft)
            {
                _legSliceValid_L = true;
                _smoothLegSliceXZ_L = smoothXZ;
                _prevLegSliceXZ_L = prevXZ;
                _smoothLegRelVel_L = smoothRel;
            }
            else
            {
                _legSliceValid_R = true;
                _smoothLegSliceXZ_R = smoothXZ;
                _prevLegSliceXZ_R = prevXZ;
                _smoothLegRelVel_R = smoothRel;
            }

            Vector2 effLegVel = _smoothedHorizVel * 0.92f + smoothRel;
            float effLegSpeed = effLegVel.magnitude;
            float vertImp = 0.0f;
            if (entryTimer > 0.0f)
            {
                float fT = entryTimer / 0.08f;
                vertImp = -0.68f * fT;
                sliceW = Mathf.Max(sliceW, 0.85f * fT);
            }
            else if (!usePoolHugoEliasMode && effLegSpeed > 0.28f)
            {
                // Natural alternating wading step displacement for Lake/Ocean SWE mode (Pool mode uses smooth bow/stroke sweeps, zero metronome rings!)
                float phase = isLeft ? _stridePhase : (_stridePhase + 3.14159265f);
                float stepWave = Mathf.Max(0.0f, Mathf.Sin(phase));
                float stridePulse = stepWave * stepWave * stepWave;
                vertImp = -0.26f * stridePulse * Mathf.Clamp(effLegSpeed / 1.35f, 0.25f, 1.25f);
            }

            float motionGate = (usePoolHugoEliasMode || entryTimer > 0.0f) ? 1.0f : Mathf.Clamp01((effLegSpeed - 0.05f) / 0.26f);
            float weight = sliceW * motionGate * 0.96f;
            if (weight <= 0.01f) return;

            float foam = Mathf.Clamp01((effLegSpeed - 1.15f) / 1.80f) * 0.22f + ((entryTimer > 0.0f) ? 0.16f : 0.0f);
            _srcPosRad[slot] = new Vector4(smoothXZ.x, smoothXZ.y, rad, weight);
            _srcVelImp[slot] = new Vector4(
                Mathf.Clamp(effLegVel.x, -3.0f, 3.0f),
                Mathf.Clamp(effLegVel.y, -3.0f, 3.0f),
                vertImp,
                foam);
            // Anatomical leg cross-section + clean trailing Karman shear vortex eddies (0.68)
            _srcShape[slot] = new Vector4(1.08f, bodyFwd.x, bodyFwd.z, 0.68f);
        }

        private void UpdateArmWaterlineSlot(
            int slot,
            Vector3 pShoulder, float rShoulder,
            Vector3 pElbow, float rElbow,
            Vector3 pTip, float rTip,
            float waterY, float dt,
            bool isLeft)
        {
            Vector3 probe3D = new Vector3(pTip.x, waterY, pTip.z);
            if (!waterZone.ContainsVolume(probe3D, waterZone.GetWaveTopMargin())
                || !EvaluateChainWaterlineSlice(pShoulder, rShoulder, pElbow, rElbow, pTip, rTip, waterY, 0.085f))
            {
                if (isLeft) _armSliceValid_L = false;
                else        _armSliceValid_R = false;
                return;
            }

            Vector2 rawXZ = _sliceHitXZ;
            float handRad = _sliceHitRadius;
            float subWeight = _sliceHitWeight;

            bool wasValid = isLeft ? _armSliceValid_L : _armSliceValid_R;
            Vector2 smoothXZ = isLeft ? _smoothArmSliceXZ_L : _smoothArmSliceXZ_R;
            Vector3 prevTip3D = isLeft ? _prevArmTip3D_L : _prevArmTip3D_R;

            Vector3 handVel3D = Vector3.zero;
            if (_limbsInitialized)
            {
                Vector3 handDelta = pTip - prevTip3D;
                // Reject VR teleport / respawn / tracking-drop position jumps (>0.8m in 1 frame)
                if (handDelta.sqrMagnitude <= 0.64f)
                {
                    handVel3D = handDelta / Mathf.Max(dt, 1e-3f);
                }
            }

            if (!wasValid || (rawXZ - smoothXZ).sqrMagnitude > 0.64f)
            {
                smoothXZ = rawXZ;
            }
            else
            {
                smoothXZ = Vector2.Lerp(smoothXZ, rawXZ, 1.0f - Mathf.Exp(-30.0f * dt));
            }

            if (isLeft) { _armSliceValid_L = true; _smoothArmSliceXZ_L = smoothXZ; }
            else        { _armSliceValid_R = true; _smoothArmSliceXZ_R = smoothXZ; }

            float speed = handVel3D.magnitude;
            // Delicate response down to 6 cm/s gentle finger/palm skims + vivid hand-slap impact!
            float moveGate = usePoolHugoEliasMode ? 1.0f : Mathf.Clamp01((speed - 0.06f) / 0.36f);
            float vertSlap = (handVel3D.y < -0.52f && Mathf.Abs(pTip.y - waterY) < 0.22f)
                ? Mathf.Clamp(handVel3D.y * 0.46f, -1.25f, 0.0f)
                : 0.0f;
            float foamAdd = Mathf.Clamp01((speed - 1.15f) / 1.95f) * 0.28f + ((Mathf.Abs(vertSlap) > 0.15f) ? 0.25f : 0.0f);

            Vector2 hDir2 = new Vector2(handVel3D.x, handVel3D.z);
            if (hDir2.sqrMagnitude > 1e-4f) hDir2.Normalize();
            else hDir2 = new Vector2(0.0f, 1.0f);

            if (subWeight * moveGate > 0.01f || Mathf.Abs(vertSlap) > 1e-4f)
            {
                _srcPosRad[slot] = new Vector4(smoothXZ.x, smoothXZ.y, handRad, Mathf.Max(subWeight * moveGate, Mathf.Abs(vertSlap) > 1e-4f ? 0.80f : 0.0f));
                _srcVelImp[slot] = new Vector4(
                    Mathf.Clamp(handVel3D.x, -4.5f, 4.5f),
                    Mathf.Clamp(handVel3D.z, -4.5f, 4.5f),
                    vertSlap,
                    foamAdd);
                // Palm/wrist cross-section + lively trailing finger/hand shear vortices (0.76)
                _srcShape[slot] = new Vector4(1.22f, hDir2.x, hDir2.y, 0.76f);
            }

            // Crisp small arc of sparkling droplets ONLY on genuinely vigorous hand flicks/slaps (no giant spray curtains!)
            float cd = isLeft ? _leftHandSplashCd : _rightHandSplashCd;
            if (speed > 1.55f && cd <= 0.0f)
            {
                Vector3 surfPos = new Vector3(smoothXZ.x, waterY + 0.025f, smoothXZ.y);
                float strength = Mathf.Clamp((speed - 1.0f) / 2.6f, 0.22f, 1.0f);
                Vector3 hDir = new Vector3(handVel3D.x, 0f, handVel3D.z);
                if (hDir.sqrMagnitude > 1e-3f) hDir.Normalize();
                else hDir = Vector3.forward;

                if (crystalBeadEmitter != null)
                {
                    Vector3 aim = (Vector3.up * 0.90f + hDir * 1.15f).normalized;
                    crystalBeadEmitter.transform.position = surfPos;
                    crystalBeadEmitter.transform.rotation = Quaternion.LookRotation(aim);
                    crystalBeadEmitter.Emit(Mathf.Clamp((int)(5.0f + strength * 7.0f), 5, 12));
                }

                float slapThrow = Random.Range(1.25f, 2.65f) * Mathf.Lerp(0.75f, 1.10f, strength);
                Vector2 slapLandXZ = new Vector2(surfPos.x + hDir.x * slapThrow, surfPos.z + hDir.z * slapThrow);
                ScheduleBallisticSplashImpact(slapLandXZ, Random.Range(0.20f, 0.38f), 0.24f, 0.32f * strength);

                float handGain = Mathf.Clamp(strength * 0.55f, 0.18f, 0.68f);
                if (spatialAudio != null)
                {
                    spatialAudio.PlayHandSkim(surfPos, handGain);
                }
                else
                {
                    PlayWaterSfx(handSkimClip != null ? handSkimClip : wadeClip, surfPos, handGain, 1.02f, 1.24f);
                }

                if (isLeft) _leftHandSplashCd = 0.22f;
                else _rightHandSplashCd = 0.22f;
            }
        }

        private void GatherPropSourcesAndSplashes(float dt)
        {
            if (trackedProps == null) return;

            int count = Mathf.Min(trackedProps.Length, 3);
            EnsurePropArrays(count);
            for (int i = 0; i < count; i++)
            {
                if (_propSplashCd[i] > 0.0f) _propSplashCd[i] -= dt;
                if (_propPlungeTimer[i] > 0.0f) _propPlungeTimer[i] -= dt;

                Rigidbody rb = trackedProps[i];
                if (rb == null) continue;

                Vector3 pos = rb.position;
                if (!waterZone.ContainsVolume(pos, waterZone.GetWaveTopMargin()))
                {
                    _propWasInWater[i] = false;
                    continue;
                }

                float radius = (trackedPropRadii != null && i < trackedPropRadii.Length && trackedPropRadii[i] > 0.05f)
                    ? trackedPropRadii[i]
                    : 0.34f;

                float waterY = waterZone.SampleWaterHeight(pos);
                bool nearSurface = (pos.y - radius < waterY + 0.05f) && (pos.y + radius > waterY - 0.35f);
                bool submergedNow = (pos.y < waterY + radius * 0.45f);

                Vector3 v = rb.velocity;
                float speed = v.magnitude;

                if (submergedNow && !_propWasInWater[i] && _propSplashCd[i] <= 0.0f)
                {
                    if (speed > 1.10f)
                    {
                        float strength = Mathf.Clamp((speed - 0.65f) / 4.2f, 0.35f, 1.25f);
                        _propPlungeTimer[i] = 0.18f;
                        _propPlungeStrength[i] = strength;
                        _propSplashCd[i] = 0.55f;

                        Vector3 propSplashPos = new Vector3(pos.x, waterY + 0.025f, pos.z);
                        EmitEntrySplash(propSplashPos, strength);
                        float propGain = Mathf.Clamp(strength * 0.75f, 0.25f, 0.85f);
                        if (spatialAudio != null)
                        {
                            spatialAudio.PlayPlungeSplash(propSplashPos, propGain, true);
                        }
                        else
                        {
                            PlayWaterSfx(propDropClip != null ? propDropClip : plungeClip, propSplashPos, propGain, 0.88f, 1.18f);
                        }
                    }
                }
                _propWasInWater[i] = submergedNow;

                if (nearSurface)
                {
                    int slot = 5 + i;
                    float hSpd = Mathf.Sqrt(v.x * v.x + v.z * v.z);
                    // Strict rest-bobbing deadzone: gently floating props inject ZERO wave energy (kills closed-tank resonance!)
                    // Only actively pushed, dragged, or thrown props disturb the water!
                    float activeMotion = Mathf.Max(hSpd - 0.28f, Mathf.Abs(v.y) - 0.45f);
                    float moveGate = (_propPlungeTimer[i] > 0.0f) ? 1.0f : Mathf.Clamp01(activeMotion / 0.58f);
                    if (moveGate > 0.01f)
                    {
                        float pImp = (_propPlungeTimer[i] > 0.0f)
                            ? (-_propPlungeStrength[i] * 1.05f * (_propPlungeTimer[i] / 0.18f))
                            : 0.0f;
                        float foam = Mathf.Clamp01((hSpd - 0.90f) / 2.0f) * 0.24f + ((_propPlungeTimer[i] > 0.0f) ? 0.50f : 0.0f);

                        _srcPosRad[slot] = new Vector4(pos.x, pos.z, radius * 1.08f, moveGate * 0.90f);
                        _srcVelImp[slot] = new Vector4(
                            Mathf.Clamp(v.x, -4.0f, 4.0f),
                            Mathf.Clamp(v.z, -4.0f, 4.0f),
                            pImp,
                            foam);
                    }
                }
            }
        }

        /// <summary>
        /// Play-Mode Studio 1-click preview: triggers a crisp, restrained THE-Swimming-Pool dive splash + silky 8cm circular pool wave!
        /// </summary>
        public void TriggerDemoBigSplash()
        {
            Vector3 target = new Vector3(_currentCenterXZ.x, waterSurfaceY + 0.025f, _currentCenterXZ.y);
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (Utilities.IsValid(lp))
            {
                VRCPlayerApi.TrackingData head = lp.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
                Vector3 fwd = head.rotation * Vector3.forward;
                fwd.y = 0.0f;
                if (fwd.sqrMagnitude > 1e-4f) fwd.Normalize();
                else fwd = Vector3.forward;

                Vector3 p = lp.GetPosition() + fwd * 3.20f;
                if (poolBoundsCollider != null)
                {
                    Bounds b = poolBoundsCollider.bounds;
                    p.x = Mathf.Clamp(p.x, b.min.x + 1.0f, b.max.x - 1.0f);
                    p.z = Mathf.Clamp(p.z, b.min.z + 1.0f, b.max.z - 1.0f);
                }
                float wY = (waterZone != null) ? waterZone.SampleWaterHeight(p) : waterSurfaceY;
                target = new Vector3(p.x, wY + 0.025f, p.z);
            }

            float demoStrength = 1.20f;
            _plungeImpulseTimer = 0.22f;
            _plungeImpulseStrength = demoStrength * 1.15f;
            _plungeOverrideXZ = new Vector2(target.x, target.z);
            _hasPlungeOverrideXZ = true;
            EmitEntrySplash(target, demoStrength);
            if (spatialAudio != null)
            {
                spatialAudio.PlayPlungeSplash(target, 0.85f, false);
            }
        }

        private void EmitEntrySplash(Vector3 worldPos, float intensity)
        {
            float scale = Mathf.Clamp(intensity, 0.35f, 1.35f);
            float scale01 = Mathf.Clamp01((scale - 0.35f) / 1.00f);
            float sizeMul = Mathf.Lerp(0.68f, 1.15f, scale01);

            // Tiered Splash Calibration:
            // - Lake/Ocean SWE: full refractive 3D petal crown + rebound plume
            // - Indoor Pool: low-profile translucent splash crown + expanding surface foam ring + crisp droplets (ZERO screen blocking!)
            if (usePoolHugoEliasMode)
            {
                if (heroCrownEmitter != null && scale >= 0.48f)
                {
                    int petalCount = Mathf.Clamp((int)(3.5f + scale * 1.8f), 4, 6);
                    float ringRadius = Mathf.Lerp(0.32f, 0.46f, scale01);
                    float baseAng = Random.Range(0.0f, 6.28318f);

                    for (int i = 0; i < petalCount; i++)
                    {
                        float ang = baseAng + ((float)i / (float)petalCount) * 6.283185f + Random.Range(-0.22f, 0.22f);
                        float dirX = Mathf.Sin(ang);
                        float dirZ = Mathf.Cos(ang);
                        float radSpd = Random.Range(0.28f, 0.62f) * Mathf.Lerp(0.80f, 1.12f, scale01);

                        ParticleSystem.EmitParams ep = new ParticleSystem.EmitParams();
                        ep.position = new Vector3(
                            worldPos.x + dirX * ringRadius,
                            worldPos.y - 0.04f,
                            worldPos.z + dirZ * ringRadius);
                        ep.velocity = new Vector3(
                            dirX * radSpd,
                            Random.Range(0.08f, 0.26f) * Mathf.Sqrt(scale),
                            dirZ * radSpd);
                        ep.rotation3D = new Vector3(Random.Range(4.0f, 14.0f), ang * Mathf.Rad2Deg, Random.Range(-5.0f, 5.0f));
                        ep.startSize = Random.Range(0.28f, 0.46f) * sizeMul;
                        ep.startLifetime = Random.Range(0.36f, 0.52f);
                        heroCrownEmitter.Emit(ep, 1);
                    }
                }

                if (surfaceFoamEmitter != null && scale >= 0.45f)
                {
                    int ringCount = (scale > 0.90f) ? 2 : 1;
                    for (int r = 0; r < ringCount; r++)
                    {
                        ParticleSystem.EmitParams fp = new ParticleSystem.EmitParams();
                        fp.position = new Vector3(
                            worldPos.x + Random.Range(-0.06f, 0.06f),
                            worldPos.y + 0.018f,
                            worldPos.z + Random.Range(-0.06f, 0.06f));
                        fp.velocity = Vector3.zero;
                        fp.rotation = Random.Range(0.0f, 360.0f);
                        fp.startSize = Random.Range(0.55f, 0.92f) * sizeMul;
                        fp.startLifetime = Random.Range(0.95f, 1.40f);
                        surfaceFoamEmitter.Emit(fp, 1);
                    }
                }
            }
            else
            {
                if (heroCrownEmitter != null)
                {
                    int petalCount = Mathf.Clamp((int)(4.5f + scale * 2.2f), 5, 7);
                    float ringRadius = Mathf.Lerp(0.46f, 0.64f, scale01);
                    float baseAng = Random.Range(0.0f, 6.28318f);

                    for (int i = 0; i < petalCount; i++)
                    {
                        float ang = baseAng + ((float)i / (float)petalCount) * 6.283185f + Random.Range(-0.20f, 0.20f);
                        float dirX = Mathf.Sin(ang);
                        float dirZ = Mathf.Cos(ang);
                        float radSpd = Random.Range(0.35f, 0.85f) * Mathf.Lerp(0.80f, 1.15f, scale01);

                        ParticleSystem.EmitParams ep = new ParticleSystem.EmitParams();
                        ep.position = new Vector3(
                            worldPos.x + dirX * ringRadius,
                            worldPos.y - 0.03f,
                            worldPos.z + dirZ * ringRadius);
                        ep.velocity = new Vector3(
                            dirX * radSpd,
                            Random.Range(0.14f, 0.42f) * Mathf.Sqrt(scale),
                            dirZ * radSpd);
                        ep.rotation3D = new Vector3(Random.Range(-4.0f, 10.0f), ang * Mathf.Rad2Deg, Random.Range(-6.0f, 6.0f));
                        ep.startSize = Random.Range(0.55f, 0.92f) * sizeMul;
                        ep.startLifetime = Random.Range(0.46f, 0.68f);
                        heroCrownEmitter.Emit(ep, 1);
                    }
                }
                else if (liquidSheetEmitter != null)
                {
                    liquidSheetEmitter.transform.position = worldPos;
                    liquidSheetEmitter.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
                    liquidSheetEmitter.Emit(Mathf.Clamp((int)(5.0f * scale), 4, 8));
                }

                if (reboundJetEmitter != null && scale > 0.72f)
                {
                    _pendingReboundTimer = 0.085f;
                    _pendingReboundPos = worldPos;
                    _pendingReboundStrength = scale;
                }
            }

            // Crisp Tiny Sunlit Water Droplets (8..22mm, 18..36 drops)
            if (crystalBeadEmitter != null)
            {
                crystalBeadEmitter.transform.position = worldPos + Vector3.up * 0.05f;
                crystalBeadEmitter.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
                crystalBeadEmitter.Emit(Mathf.Clamp((int)(26.0f * scale), 18, 36));
            }

            // Delicate Rising Underwater Air Bubbles
            if (underwaterBubbleEmitter != null)
            {
                underwaterBubbleEmitter.transform.position = new Vector3(worldPos.x, worldPos.y - 0.24f, worldPos.z);
                underwaterBubbleEmitter.Emit(Mathf.Clamp((int)(18.0f * scale), 12, 26));
            }

            // Schedule 3 clean secondary droplet landing wave-packet ripples 1.2m - 3.0m away
            float ringBaseAng = Random.Range(0.0f, 6.28318f);
            for (int k = 0; k < 3; k++)
            {
                float ang = ringBaseAng + k * 2.094395f + Random.Range(-0.35f, 0.35f);
                float dist = Random.Range(1.25f, 2.95f) * Mathf.Lerp(0.75f, 1.10f, scale01);
                Vector2 landXZ = new Vector2(worldPos.x + Mathf.Cos(ang) * dist, worldPos.z + Mathf.Sin(ang) * dist);
                float flightTime = 0.22f + dist * 0.070f;
                ScheduleBallisticSplashImpact(landXZ, flightTime, Random.Range(0.24f, 0.38f), 0.48f * scale);
            }
        }

        private void EmitReboundPlume(Vector3 worldPos, float scale)
        {
            float scale01 = Mathf.Clamp01((scale - 0.55f) / 0.85f);
            float sizeMul = Mathf.Lerp(0.75f, 1.12f, scale01);

            // Slender central Worthington rebound plume (1..2 airy wisps, zero screen blocking!)
            if (reboundJetEmitter != null)
            {
                int jetCount = (scale > 1.05f) ? 2 : 1;
                for (int j = 0; j < jetCount; j++)
                {
                    ParticleSystem.EmitParams jep = new ParticleSystem.EmitParams();
                    jep.position = new Vector3(
                        worldPos.x + Random.Range(-0.10f, 0.10f),
                        worldPos.y - 0.02f,
                        worldPos.z + Random.Range(-0.10f, 0.10f));
                    jep.velocity = new Vector3(
                        Random.Range(-0.20f, 0.20f),
                        Random.Range(0.45f, 0.88f) * Mathf.Sqrt(scale),
                        Random.Range(-0.20f, 0.20f));
                    jep.startSize = Random.Range(0.65f, 1.05f) * sizeMul;
                    jep.startLifetime = Random.Range(0.50f, 0.72f);
                    reboundJetEmitter.Emit(jep, 1);
                }
            }

            if (crystalBeadEmitter != null)
            {
                crystalBeadEmitter.transform.position = worldPos + Vector3.up * 0.18f;
                crystalBeadEmitter.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
                crystalBeadEmitter.Emit(Mathf.Clamp((int)(12.0f * scale), 8, 16));
            }
        }

        private int AcquireRemoteSlotForPlayer(int playerId, bool initialInWater)
        {
            for (int s = 0; s < MaxRemoteSlots; s++)
            {
                if (_remoteIds[s] == playerId)
                {
                    return s;
                }
            }
            for (int s = 0; s < MaxRemoteSlots; s++)
            {
                if (_remoteIds[s] == -1)
                {
                    _remoteIds[s] = playerId;
                    _remoteWasInWater[s] = initialInWater;
                    _remotePlungeTimer[s] = 0.0f;
                    _remotePlungeStrength[s] = 0.0f;
                    _remoteSplashCd[s] = 0.0f;
                    return s;
                }
            }
            return 0;
        }

        private void GatherRemotePlayerSourcesAndSplashes(float dt)
        {
            if (_allPlayersBuffer == null || _cachedPlayerCount <= 1)
            {
                return;
            }

            VRCPlayerApi lp = Networking.LocalPlayer;
            Vector3 refPos = Utilities.IsValid(lp) ? lp.GetPosition() : transform.position;

            // 1. Select the 4 NEAREST remote players inside this water zone (zero GC insertion sort)
            int candidateCount = 0;
            for (int s = 0; s < MaxRemoteSlots; s++)
            {
                _nearestRemotePlayers[s] = null;
                _nearestRemoteDistSq[s] = 1e12f;
            }

            for (int i = 0; i < _cachedPlayerCount; i++)
            {
                VRCPlayerApi p = _allPlayersBuffer[i];
                if (!Utilities.IsValid(p) || p.isLocal) continue;

                Vector3 feet = p.GetPosition();
                if (!waterZone.ContainsVolume(feet, waterZone.GetWaveTopMargin())) continue;

                float dSq = (feet - refPos).sqrMagnitude;
                if (candidateCount < MaxRemoteSlots || dSq < _nearestRemoteDistSq[MaxRemoteSlots - 1])
                {
                    int insertPos = Mathf.Min(candidateCount, MaxRemoteSlots - 1);
                    while (insertPos > 0 && dSq < _nearestRemoteDistSq[insertPos - 1])
                    {
                        _nearestRemoteDistSq[insertPos] = _nearestRemoteDistSq[insertPos - 1];
                        _nearestRemotePlayers[insertPos] = _nearestRemotePlayers[insertPos - 1];
                        insertPos--;
                    }
                    _nearestRemoteDistSq[insertPos] = dSq;
                    _nearestRemotePlayers[insertPos] = p;
                    if (candidateCount < MaxRemoteSlots) candidateCount++;
                }
            }

            // Evict state slots whose player is no longer among the 4 nearest in-water players
            for (int s = 0; s < MaxRemoteSlots; s++)
            {
                int slotPid = _remoteIds[s];
                if (slotPid == -1) continue;
                bool stillPresent = false;
                for (int c = 0; c < candidateCount; c++)
                {
                    if (_nearestRemotePlayers[c] != null && _nearestRemotePlayers[c].playerId == slotPid)
                    {
                        stillPresent = true;
                        break;
                    }
                }
                if (!stillPresent)
                {
                    _remoteIds[s] = -1;
                }
            }

            // 2. Update persistent per-playerId slots (player leave/join never shifts another player's cooldown!)
            for (int c = 0; c < candidateCount; c++)
            {
                VRCPlayerApi p = _nearestRemotePlayers[c];
                if (!Utilities.IsValid(p)) continue;

                Vector3 feet = p.GetPosition();
                if (waterZone.InDryVolume(feet + Vector3.up * 0.25f, spatialAudio != null ? spatialAudio.dryCabinVolumes : null)) continue;
                float meanWaterY = waterZone.SampleWaterHeight(feet);
                float submersion = meanWaterY - feet.y;
                bool nowInWater = submersion > 0.04f;
                Vector3 vel = p.GetVelocity();
                float horizSpeed = Mathf.Sqrt(vel.x * vel.x + vel.z * vel.z);

                // If a newly tracked remote player enters already diving downward, initialize as air-borne so their plunge splash triggers!
                bool initInWater = nowInWater && (-vel.y <= 1.15f);
                int slotIdx = AcquireRemoteSlotForPlayer(p.playerId, initInWater);

                if (_remoteSplashCd[slotIdx] > 0.0f) _remoteSplashCd[slotIdx] -= dt;
                if (_remotePlungeTimer[slotIdx] > 0.0f) _remotePlungeTimer[slotIdx] -= dt;

                if (nowInWater && !_remoteWasInWater[slotIdx] && _remoteSplashCd[slotIdx] <= 0.0f)
                {
                    float impactSpeed = Mathf.Max(-vel.y, horizSpeed * 0.45f);
                    if (impactSpeed > 0.85f || submersion > 0.22f)
                    {
                        float strength = Mathf.Clamp(impactSpeed / 4.2f, 0.35f, 1.55f);
                        _remotePlungeTimer[slotIdx] = 0.16f;
                        _remotePlungeStrength[slotIdx] = strength;
                        _remoteSplashCd[slotIdx] = 0.35f;

                        Vector3 splashPos = new Vector3(feet.x, meanWaterY + 0.03f, feet.z);
                        EmitEntrySplash(splashPos, strength * 0.90f);
                        float remGain = Mathf.Clamp(strength * 0.72f, 0.25f, 0.85f);
                        if (spatialAudio != null)
                        {
                            spatialAudio.PlayPlungeSplash(splashPos, remGain, false);
                        }
                        else
                        {
                            PlayWaterSfx(plungeClip, splashPos, remGain, 0.86f, 1.12f);
                        }
                    }
                }
                _remoteWasInWater[slotIdx] = nowInWater;

                if (submersion > 0.03f)
                {
                    float waistWeight = Mathf.Clamp01(submersion / 0.45f);
                    float motionGate = (_remotePlungeTimer[slotIdx] > 0.0f) ? 1.0f : Mathf.Clamp01((horizSpeed - 0.08f) / 0.40f);
                    if (motionGate > 0.01f)
                    {
                        float rad = Mathf.Lerp(0.32f, 0.46f, Mathf.Clamp01(submersion / 1.1f));
                        float vertImp = 0.0f;
                        float foam = Mathf.Clamp01((horizSpeed - 0.45f) / 3.0f) * 0.24f;
                        if (_remotePlungeTimer[slotIdx] > 0.0f)
                        {
                            float pT = _remotePlungeTimer[slotIdx] / 0.16f;
                            rad = Mathf.Lerp(rad, 0.76f, pT);
                            vertImp = -_remotePlungeStrength[slotIdx] * 0.95f * pT;
                            foam = Mathf.Max(foam, 0.42f * _remotePlungeStrength[slotIdx] * pT);
                            waistWeight = 1.0f;
                        }

                        int srcSlot = 8 + slotIdx;
                        _srcPosRad[srcSlot] = new Vector4(feet.x, feet.z, rad, waistWeight * motionGate);
                        _srcVelImp[srcSlot] = new Vector4(
                            Mathf.Clamp(vel.x, -4.5f, 4.5f),
                            Mathf.Clamp(vel.z, -4.5f, 4.5f),
                            vertImp,
                            foam);

                        if (horizSpeed > 1.35f && _remoteSplashCd[slotIdx] <= 0.0f && crystalBeadEmitter != null)
                        {
                            Vector3 fDir = new Vector3(vel.x, 0f, vel.z).normalized;
                            crystalBeadEmitter.transform.position = new Vector3(feet.x + fDir.x * 0.35f, meanWaterY + 0.04f, feet.z + fDir.z * 0.35f);
                            crystalBeadEmitter.transform.rotation = Quaternion.LookRotation((Vector3.up * 0.95f + fDir * 1.0f).normalized);
                            crystalBeadEmitter.Emit(5);
                            _remoteSplashCd[slotIdx] = 0.14f;
                        }
                    }
                }
            }
        }

        private void FinalizeSweptSourceSegments()
        {
            for (int s = 0; s < 5; s++)
            {
                Vector4 pr = _srcPosRad[s];
                if (pr.w > 1e-4f && pr.z > 1e-3f)
                {
                    Vector2 cur = new Vector2(pr.x, pr.y);
                    if (_hadLastSrc[s] && (cur - _lastSrcXZ[s]).sqrMagnitude < 2.25f)
                    {
                        _srcPrevPos[s] = new Vector4(_lastSrcXZ[s].x, _lastSrcXZ[s].y, 0.0f, 1.0f);
                    }
                    else
                    {
                        _srcPrevPos[s] = new Vector4(cur.x, cur.y, 0.0f, 0.0f);
                    }
                    _lastSrcXZ[s] = cur;
                    _hadLastSrc[s] = true;
                }
                else
                {
                    _srcPrevPos[s] = Vector4.zero;
                    _hadLastSrc[s] = false;
                }
            }
        }

        private void PushSourcesToMaterial(Material targetMat, float minWorldRadius)
        {
            if (targetMat == null) return;

            for (int i = 0; i < 12; i++)
            {
                Vector4 pr = _srcPosRad[i];
                if (minWorldRadius > 0.0f && pr.w > 1e-4f && pr.z > 1e-4f && pr.z < minWorldRadius)
                {
                    // Anti-alias sub-texel hand/foot sources on coarse outer cascade while conserving momentum!
                    float atten = pr.z / minWorldRadius;
                    pr.z = minWorldRadius;
                    pr.w *= atten;
                }
                targetMat.SetVector(_idSrcPosRad[i], pr);
                targetMat.SetVector(_idSrcVelImp[i], _srcVelImp[i]);
                if (i < 5)
                {
                    targetMat.SetVector(_idSrcShape[i], _srcShape[i]);
                    targetMat.SetVector(_idSrcPrevPos[i], _srcPrevPos[i]);
                }
            }

            for (int d = 0; d < 4; d++)
            {
                Vector4 dp = _activeDropImp[d];
                if (minWorldRadius > 0.0f && dp.w > 1e-4f && dp.z > 1e-4f && dp.z < minWorldRadius)
                {
                    dp.w *= (dp.z / minWorldRadius);
                    dp.z = minWorldRadius;
                }
                targetMat.SetVector(_idDropImp[d], dp);
            }
        }

        private void PushGroundHeightParams()
        {
            bool hasOuter = (outerFluxSimMaterial != null);
            if (_groundCacheInit
                && _lastGroundMode == groundHeightMode
                && _lastGroundTex == groundHeightTexture
                && _lastGroundBounds == groundHeightBounds
                && _lastGroundScaleOff == groundHeightScaleOffset
                && Mathf.Abs(_lastGroundWaterY - waterSurfaceY) < 1e-4f
                && Mathf.Abs(_lastGroundRefl - terrainObstacleReflectivity) < 1e-4f
                && _lastGroundDual == hasOuter)
            {
                return;
            }
            _groundCacheInit = true;
            _lastGroundMode = groundHeightMode;
            _lastGroundTex = groundHeightTexture;
            _lastGroundBounds = groundHeightBounds;
            _lastGroundScaleOff = groundHeightScaleOffset;
            _lastGroundWaterY = waterSurfaceY;
            _lastGroundRefl = terrainObstacleReflectivity;
            _lastGroundDual = hasOuter;

            bool valid = (groundHeightMode > 0)
                      && (groundHeightTexture != null)
                      && (groundHeightBounds.z > 1e-6f)
                      && (groundHeightBounds.w > 1e-6f);

            float modeVal = valid ? (float)groundHeightMode : 0.0f;
            Vector4 scaleOff = new Vector4(
                groundHeightScaleOffset.x,
                groundHeightScaleOffset.y,
                waterSurfaceY,
                Mathf.Clamp01(terrainObstacleReflectivity));

            if (fluxSimMaterial != null)
            {
                fluxSimMaterial.SetFloat(_idUseGroundHeight, modeVal);
                if (valid)
                {
                    fluxSimMaterial.SetTexture(_idGroundHeightTex, groundHeightTexture);
                    fluxSimMaterial.SetVector(_idGroundHeightBounds, groundHeightBounds);
                    fluxSimMaterial.SetVector(_idGroundHeightScaleOffset, scaleOff);
                }
            }

            if (outerFluxSimMaterial != null)
            {
                outerFluxSimMaterial.SetFloat(_idUseGroundHeight, modeVal);
                if (valid)
                {
                    outerFluxSimMaterial.SetTexture(_idGroundHeightTex, groundHeightTexture);
                    outerFluxSimMaterial.SetVector(_idGroundHeightBounds, groundHeightBounds);
                    outerFluxSimMaterial.SetVector(_idGroundHeightScaleOffset, scaleOff);
                }
            }
        }

        private void PushUnderwaterShadowCasters()
        {
            int slot = 0;
            if (underwaterShadowCasters != null)
            {
                int casterCount = underwaterShadowCasters.Length;
                for (int i = 0; i < casterCount && slot < 4; i++)
                {
                    Transform t = underwaterShadowCasters[i];
                    if (t == null || !t.gameObject.activeInHierarchy) continue;

                    Vector3 pos = t.position;
                    // Only cast underwater God-Ray shadows if object is near or above the water surface (not buried deep on the seabed)
                    if (pos.y < waterSurfaceY - 2.2f || pos.y > waterSurfaceY + 14.0f) continue;

                    float halfW = 0.0f;
                    float halfL = 0.0f;
                    if (underwaterShadowHalfExtents != null && i < underwaterShadowHalfExtents.Length)
                    {
                        Vector2 ext = underwaterShadowHalfExtents[i];
                        if (ext.x > 0.05f && ext.y > 0.05f)
                        {
                            halfW = ext.x;
                            halfL = ext.y;
                        }
                    }
                    if (halfW <= 0.05f || halfL <= 0.05f)
                    {
                        Vector3 ls = t.lossyScale;
                        halfW = Mathf.Max(Mathf.Abs(ls.x) * 0.5f, 0.25f);
                        halfL = Mathf.Max(Mathf.Abs(ls.z) * 0.5f, 0.25f);
                    }

                    Vector3 fwd = t.forward;
                    float fLen = Mathf.Sqrt(fwd.x * fwd.x + fwd.z * fwd.z);
                    float cosY = (fLen > 1e-4f) ? (fwd.z / fLen) : 1.0f;
                    float sinY = (fLen > 1e-4f) ? (fwd.x / fLen) : 0.0f;
                    float heightFade = 1.0f - Mathf.Clamp01((pos.y - waterSurfaceY - 4.0f) / 10.0f);

                    BindVector(_idGlobalShadowHull[slot], new Vector4(pos.x, pos.z, halfW, halfL));
                    BindVector(_idGlobalShadowRot[slot], new Vector4(cosY, sinY, pos.y, 0.82f * heightFade));
                    slot++;
                }
            }

            if (trackedProps != null && slot < 4)
            {
                int propCount = Mathf.Min(trackedProps.Length, 3);
                for (int i = 0; i < propCount && slot < 4; i++)
                {
                    Rigidbody rb = trackedProps[i];
                    if (rb == null || !rb.gameObject.activeInHierarchy) continue;

                    // Avoid duplicating if already explicitly listed in underwaterShadowCasters
                    bool alreadyAdded = false;
                    if (underwaterShadowCasters != null)
                    {
                        for (int k = 0; k < underwaterShadowCasters.Length; k++)
                        {
                            if (underwaterShadowCasters[k] == rb.transform)
                            {
                                alreadyAdded = true;
                                break;
                            }
                        }
                    }
                    if (alreadyAdded) continue;

                    Vector3 pos = rb.position;
                    if (pos.y < waterSurfaceY - 1.5f || pos.y > waterSurfaceY + 2.5f) continue;

                    float rad = (trackedPropRadii != null && i < trackedPropRadii.Length && trackedPropRadii[i] > 0.08f)
                        ? trackedPropRadii[i]
                        : 0.45f;
                    Vector3 ls = rb.transform.lossyScale;
                    float halfW = Mathf.Max(rad * 0.85f, Mathf.Abs(ls.x) * 0.45f);
                    float halfL = Mathf.Max(rad * 0.85f, Mathf.Abs(ls.z) * 0.45f);

                    Vector3 fwd = rb.transform.forward;
                    float fLen = Mathf.Sqrt(fwd.x * fwd.x + fwd.z * fwd.z);
                    float cosY = (fLen > 1e-4f) ? (fwd.z / fLen) : 1.0f;
                    float sinY = (fLen > 1e-4f) ? (fwd.x / fLen) : 0.0f;

                    BindVector(_idGlobalShadowHull[slot], new Vector4(pos.x, pos.z, halfW, halfL));
                    BindVector(_idGlobalShadowRot[slot], new Vector4(cosY, sinY, pos.y, 0.78f));
                    slot++;
                }
            }

            while (slot < 4)
            {
                BindVector(_idGlobalShadowHull[slot], Vector4.zero);
                BindVector(_idGlobalShadowRot[slot], Vector4.zero);
                slot++;
            }
        }

        private float GetCRTResolution(CustomRenderTexture crt)
        {
            return (crt != null && crt.width > 0) ? (float)crt.width : 512.0f;
        }

        private int ComputeSubsteps(float res, float winSize, float simHz, float targetSpeed, int maxSubsteps, float maxSafeCourant)
        {
            float dx = Mathf.Max(winSize, 0.1f) / Mathf.Max(res, 64.0f);
            float denom = Mathf.Max(maxSafeCourant * dx * simHz, 1e-4f);
            int needed = Mathf.CeilToInt(targetSpeed / denom);
            int cap = Mathf.Clamp(maxSubsteps, 1, 8);
            return Mathf.Clamp(needed, 1, cap);
        }

        private float ComputeCourantAlpha(float res, float winSize, float simHz, float targetSpeed, int substeps, float maxSafeCourant)
        {
            float dx = Mathf.Max(winSize, 0.1f) / Mathf.Max(res, 64.0f);
            float alpha = targetSpeed / Mathf.Max(dx * simHz * (float)Mathf.Max(substeps, 1), 1e-4f);
            return Mathf.Clamp(alpha, 0.12f, maxSafeCourant);
        }

        private Vector2 ComputeTargetCenterXZ()
        {
            if (lockToPoolCenter && poolBoundsCollider != null)
            {
                Vector3 c = poolBoundsCollider.bounds.center;
                return new Vector2(c.x, c.z);
            }

            VRCPlayerApi lp = Networking.LocalPlayer;
            if (Utilities.IsValid(lp))
            {
                Vector3 pos = lp.GetPosition();
                return new Vector2(pos.x, pos.z);
            }
            return new Vector2(transform.position.x, transform.position.z);
        }

        private Vector2 ComputeOuterTargetCenterXZ()
        {
            if (outerLockToPoolCenter && poolBoundsCollider != null)
            {
                Vector3 c = poolBoundsCollider.bounds.center;
                return new Vector2(c.x, c.z);
            }

            VRCPlayerApi lp = Networking.LocalPlayer;
            if (Utilities.IsValid(lp))
            {
                Vector3 pos = lp.GetPosition();
                return new Vector2(pos.x, pos.z);
            }
            return new Vector2(transform.position.x, transform.position.z);
        }

        private Vector2 SnapCenterToTexelFor(Vector2 rawXZ, CustomRenderTexture crt, float winSize)
        {
            float res = GetCRTResolution(crt);
            float texelWorld = Mathf.Max(winSize, 0.1f) / res;
            return new Vector2(
                Mathf.Round(rawXZ.x / texelWorld) * texelWorld,
                Mathf.Round(rawXZ.y / texelWorld) * texelWorld);
        }

        private Vector2 SnapDeltaToSubstepTexelsFor(Vector2 rawDeltaXZ, int totalSubsteps, CustomRenderTexture crt, float winSize)
        {
            float res = GetCRTResolution(crt);
            float strideWorld = (Mathf.Max(winSize, 0.1f) / res) * (float)Mathf.Max(totalSubsteps, 1);
            return new Vector2(
                Mathf.Round(rawDeltaXZ.x / strideWorld) * strideWorld,
                Mathf.Round(rawDeltaXZ.y / strideWorld) * strideWorld);
        }

        private void PushPoolBounds()
        {
            Vector4 boundsVec = Vector4.zero;
            if (poolBoundsCollider != null)
            {
                Bounds b = poolBoundsCollider.bounds;
                boundsVec = new Vector4(b.min.x, b.min.z, b.max.x, b.max.z);
            }

            if (fluxSimMaterial != null)
            {
                fluxSimMaterial.SetVector(_idPoolBoundsLocal, boundsVec);
            }
            if (outerFluxSimMaterial != null)
            {
                outerFluxSimMaterial.SetVector(_idPoolBoundsLocal, boundsVec);
            }
        }

        // Material bindings take precedence over the legacy globals used by
        // standalone effects. Each rig owns its own surface and volume pair.
        private void SetLocalVector(int id, Vector4 value)
        {
            if (_surfaceMaterial != null) _surfaceMaterial.SetVector(id, value);
            if (underwaterMaterial != null) underwaterMaterial.SetVector(id, value);
        }

        private void ClearLocalAreas()
        {
            SetLocalVector(_idGlobalFluxArea, Vector4.zero);
            SetLocalVector(_idGlobalOuterFluxArea, Vector4.zero);
            if (underwaterMaterial == null) return;
            for (int i = 0; i < 4; i++)
            {
                underwaterMaterial.SetVector(_idGlobalShadowHull[i], Vector4.zero);
                underwaterMaterial.SetVector(_idGlobalShadowRot[i], Vector4.zero);
            }
        }

        private void BindVector(int id, Vector4 value)
        {
            SetLocalVector(id, value);
            VRCShader.SetGlobalVector(id, value);
        }

        private void BindTexture(int id, Texture value)
        {
            if (_surfaceMaterial != null) _surfaceMaterial.SetTexture(id, value);
            if (underwaterMaterial != null) underwaterMaterial.SetTexture(id, value);
            VRCShader.SetGlobalTexture(id, value);
        }

        private void PushGlobalShaderParams(bool dualActive)
        {
            float safeInnerSize = Mathf.Max(windowSize, 0.1f);
            float innerRes = GetCRTResolution(fluxCRT);
            Vector4 innerArea = new Vector4(_currentCenterXZ.x, _currentCenterXZ.y, safeInnerSize, 1.0f / safeInnerSize);

            BindTexture(_idGlobalFluxTex, fluxCRT);
            BindVector(_idGlobalFluxArea, innerArea);
            VRCShader.SetGlobalFloat(_idGlobalWaterLevel, waterSurfaceY);

            if (dualActive)
            {
                float safeOuterSize = Mathf.Max(outerWindowSize, 0.1f);
                Vector4 outerArea = new Vector4(_currentOuterCenterXZ.x, _currentOuterCenterXZ.y, safeOuterSize, 1.0f / safeOuterSize);
                BindTexture(_idGlobalOuterFluxTex, outerFluxCRT);
                BindVector(_idGlobalOuterFluxArea, outerArea);
            }
            else
            {
                BindTexture(_idGlobalOuterFluxTex, null);
                BindVector(_idGlobalOuterFluxArea, Vector4.zero);
            }

            float modeX = usePoolHugoEliasMode ? 2.0f : (dualActive ? 1.0f : 0.0f);
            Vector4 fluxMode = new Vector4(
                modeX,
                (float)qualityTier,
                Mathf.Clamp(innerBorderBlendFrac, 0.02f, 0.25f),
                innerRes);
            BindVector(_idGlobalFluxMode, fluxMode);
            PushUnderwaterShadowCasters();

            if (fluxSimMaterial != null)
            {
                fluxSimMaterial.SetVector(_idFluxAreaLocal, innerArea);
            }
        }
    }
}
