using System.Collections.Generic;
using System.IO;
using UdonSharpEditor;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using VRC.SDK3.Components;
using VRCWater.Udon;

namespace VRCWater.Editor
{
    public enum WaterPresetKind
    {
        IndoorPool = 0,
        IndoorOnsen = 1,
        KoiPond = 2,
        MirrorPool = 3,
        DeepStill = 4,
        AlpineLake = 5,
        ForestLake = 6,
        SunsetMirrorLake = 7,
        DeepOcean = 8,
        TropicalReef = 9,
        StormySea = 10,
        AegeanSapphire = 11,
        GoldenSunsetSea = 12,
        ArcticGlacialSea = 13,
        EmeraldCliffSea = 14,
        BioluminescentSea = 15
    }

    public struct WaterRigCreateOptions
    {
        public string waterName;
        public WaterPresetKind preset;
        public Vector3 worldPosition;
        public float sizeX;
        public float sizeZ;
        public float waterDepth;
        public bool enableFluidInteraction;
        public bool enableUnderwaterAndSwim;
        public bool enableVolumetricSteam;
        public bool enablePlanarReflection;
        public bool usePerformanceTier;
        public bool use512FluxResolution;
        public bool enableDualLayerNested;
        public bool disableSpatialAudio;
    }

    public class DiscoveredWaterRig
    {
        public GameObject root;
        public string displayName;
        public MeshRenderer waterRenderer;
        public MeshRenderer underwaterRenderer;
        public MeshRenderer steamRenderer;
        public VRCWaterZone waterZone;
        public VRCWaterFluxController fluxController;
        public VRCWaterPlayerSwim swimController;
        public VRCWaterOceanFFTController oceanController;
        public VRCWaterSpatialAudio spatialAudio;

        public bool IsValid => waterRenderer != null && waterRenderer.sharedMaterial != null;
    }

    public struct SceneDoctorStatus
    {
        public bool isLinearColorSpace;
        public bool hasRealtimeShadowDirLight;
        public bool mainCamDepthEnabled;
        public bool hasReflectionProbe;
        public bool udonAssetsReady;
        public bool isStereoSPI;
        public bool activeRigSynced;
        public string activeRigSyncNote;
    }

    /// <summary>
    /// Open-source Creator Workflow Builder for VRCWaterSystem:
    /// - 1-click isolated multi-pool creation (zero cross-pool asset collisions)
    /// - 1-click conversion of arbitrary custom meshes (e.g. Blender rock onsen, irregular koi pond, lake surface)
    /// - 1-click prop buoyancy & wet-surface enchantment
    /// - Zero-custom-MonoBehaviour VRChat SDK3 compliant rigs
    /// - Scene Doctor health checks, 1-click fixes & clean package export
    /// </summary>
    public static class VRCWaterRigBuilder
    {
        private const int LayerWater = 4;

        public static List<DiscoveredWaterRig> FindAllWaterRigsInScene()
        {
            List<DiscoveredWaterRig> results = new List<DiscoveredWaterRig>();
            Shader surfaceShader = Shader.Find("VRCWater/Surface");
            MeshRenderer[] allMR = Object.FindObjectsOfType<MeshRenderer>(true);
            HashSet<GameObject> visitedRoots = new HashSet<GameObject>();

            for (int i = 0; i < allMR.Length; i++)
            {
                MeshRenderer mr = allMR[i];
                if (mr == null || mr.sharedMaterial == null) continue;
                bool isWaterSurf = (surfaceShader != null && mr.sharedMaterial.shader == surfaceShader)
                                || (mr.sharedMaterial.shader != null && mr.sharedMaterial.shader.name == "VRCWater/Surface");
                // Auto-heal only genuine VRCWater rigs if VRCMirrorReflection previously overwrote the material shader to FX/MirrorReflection
                if (!isWaterSurf && mr.name == "WaterSurface" && mr.GetComponent<VRCMirrorReflection>() != null && surfaceShader != null)
                {
                    Transform candRoot = ResolveRigRootTransform(mr.transform);
                    bool belongsToVrcWater = candRoot.GetComponentInChildren<VRCWaterZone>(true) != null
                                          || candRoot.GetComponentInChildren<VRCWaterFluxController>(true) != null
                                          || candRoot.name.StartsWith("VRCWater");
                    if (belongsToVrcWater)
                    {
                        ConfigurePlanarMirrorReflection(mr.gameObject);
                        mr.sharedMaterial.shader = surfaceShader;
                        EditorUtility.SetDirty(mr.sharedMaterial);
                        isWaterSurf = true;
                    }
                }
                if (!isWaterSurf) continue;

                Transform rootT = ResolveRigRootTransform(mr.transform);
                if (visitedRoots.Contains(rootT.gameObject)) continue;
                visitedRoots.Add(rootT.gameObject);

                DiscoveredWaterRig rig = InspectRigUnderRoot(rootT, mr);
                results.Add(rig);
            }

            results.Sort((a, b) => string.CompareOrdinal(a.displayName, b.displayName));
            return results;
        }

        public static DiscoveredWaterRig ResolveRigFromSelection(GameObject selected, List<DiscoveredWaterRig> allRigs)
        {
            if (selected == null || allRigs == null || allRigs.Count == 0) return null;
            Transform t = selected.transform;
            while (t != null)
            {
                for (int i = 0; i < allRigs.Count; i++)
                {
                    if (allRigs[i].root == t.gameObject || (allRigs[i].waterRenderer != null && allRigs[i].waterRenderer.gameObject == t.gameObject))
                    {
                        return allRigs[i];
                    }
                }
                t = t.parent;
            }
            return null;
        }

        private static Transform ResolveRigRootTransform(Transform surfaceTransform)
        {
            if (surfaceTransform.parent != null)
            {
                Transform p = surfaceTransform.parent;
                if (p.GetComponentInChildren<VRCWaterZone>(true) != null
                    || p.GetComponentInChildren<VRCWaterFluxController>(true) != null
                    || p.name.StartsWith("VRCWater"))
                {
                    return p;
                }
            }
            return surfaceTransform;
        }

        private static DiscoveredWaterRig InspectRigUnderRoot(Transform rootT, MeshRenderer surfaceMR)
        {
            DiscoveredWaterRig rig = new DiscoveredWaterRig();
            rig.root = rootT.gameObject;
            rig.displayName = rootT.name;
            rig.waterRenderer = surfaceMR;
            rig.waterZone = rootT.GetComponentInChildren<VRCWaterZone>(true);
            rig.fluxController = rootT.GetComponentInChildren<VRCWaterFluxController>(true);
            rig.swimController = rootT.GetComponentInChildren<VRCWaterPlayerSwim>(true);
            rig.oceanController = rootT.GetComponentInChildren<VRCWaterOceanFFTController>(true);
            rig.spatialAudio = rootT.GetComponentInChildren<VRCWaterSpatialAudio>(true);

            MeshRenderer[] mrs = rootT.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < mrs.Length; i++)
            {
                MeshRenderer m = mrs[i];
                if (m == null || m == surfaceMR || m.sharedMaterial == null || m.sharedMaterial.shader == null) continue;
                string shName = m.sharedMaterial.shader.name;
                if (shName == "VRCWater/UnderwaterOverlay" && rig.underwaterRenderer == null)
                {
                    rig.underwaterRenderer = m;
                }
                else if (shName == "VRCWater/HotWaterSteam" && rig.steamRenderer == null)
                {
                    rig.steamRenderer = m;
                }
            }

            if (rig.underwaterRenderer == null && rig.swimController != null && rig.swimController.underwaterVolumeObject != null)
            {
                rig.underwaterRenderer = rig.swimController.underwaterVolumeObject.GetComponent<MeshRenderer>();
            }
            return rig;
        }

        public static bool IsOceanPreset(WaterPresetKind preset)
        {
            return (int)preset >= (int)WaterPresetKind.DeepOcean
                && (int)preset <= (int)WaterPresetKind.BioluminescentSea;
        }

        public static DiscoveredWaterRig CreateStandardWaterRig(WaterRigCreateOptions opt)
        {
            bool isOcean = IsOceanPreset(opt.preset);
            if ((opt.enableFluidInteraction || opt.enableUnderwaterAndSwim || isOcean) && !VRCWaterAssetLibrary.EnsureUdonSharpProgramAssets(true))
            {
                EditorUtility.DisplayDialog("VRCWater 提示", "UdonSharp 程序资产未能成功编译，请先查看 Console 面板排除脚本报错。", "好的");
                return null;
            }

            Shader surfaceShader = Shader.Find("VRCWater/Surface");
            if (surfaceShader == null)
            {
                EditorUtility.DisplayDialog("VRCWater 提示", "未找到核心着色器 VRCWater/Surface。", "好的");
                return null;
            }

            string cleanName = VRCWaterAssetLibrary.SanitizeAssetName(string.IsNullOrEmpty(opt.waterName) ? "WaterBody" : opt.waterName);
            string instanceFolder = VRCWaterAssetLibrary.MakeUniqueInstanceFolder(cleanName);

            GameObject root = new GameObject("VRCWater_" + cleanName);
            Undo.RegisterCreatedObjectUndo(root, "Create VRCWater Rig");
            root.transform.position = opt.worldPosition;

            float sx = Mathf.Max(0.5f, opt.sizeX);
            float sz = Mathf.Max(0.5f, opt.sizeZ);
            float depth = isOcean ? Mathf.Max(24.0f, opt.waterDepth) : Mathf.Max(0.3f, opt.waterDepth);
            bool usePlanar = opt.enablePlanarReflection && !isOcean;
            WaterQualityTier qTier = opt.usePerformanceTier ? WaterQualityTier.Performance : WaterQualityTier.High;
            float oceanGridSnapStep = 0.75f;

            Mesh gridMesh;
            if (isOcean)
            {
                float coreSpan = opt.usePerformanceTier ? 165.0f : 185.0f;
                int halfGrid = opt.usePerformanceTier ? 96 : 160;
                gridMesh = VRCWaterAssetLibrary.CreateInfiniteOceanMesh(
                    instanceFolder + "/Mesh_WaterSurface.asset",
                    coreSpan,
                    6000.0f,
                    halfGrid,
                    out oceanGridSnapStep);
            }
            else if (usePlanar)
            {
                gridMesh = VRCWaterAssetLibrary.CreatePlanarMirrorWaterMesh(
                    instanceFolder + "/Mesh_WaterSurface.asset", sx, sz, opt.enableFluidInteraction, qTier);
            }
            else
            {
                gridMesh = VRCWaterAssetLibrary.CreateSubdividedWaterMesh(
                    instanceFolder + "/Mesh_WaterSurface.asset", sx, sz, opt.enableFluidInteraction, qTier);
            }

            Material waterMat = CreateInstanceWaterSurfaceMaterial(
                instanceFolder + "/M_WaterSurface.mat",
                surfaceShader,
                opt.enableFluidInteraction);

            if (isOcean)
            {
                if (waterMat.HasProperty("_OceanFollowCameraXZ")) waterMat.SetFloat("_OceanFollowCameraXZ", 1.0f);
                if (waterMat.HasProperty("_OceanCameraSnapStep")) waterMat.SetFloat("_OceanCameraSnapStep", oceanGridSnapStep);
            }
            if (usePlanar)
            {
                waterMat.SetFloat("_UsePlanarReflection", 1f);
                waterMat.EnableKeyword("_USE_PLANAR_REFLECTION");
            }

            GameObject surfaceGO = new GameObject("WaterSurface");
            surfaceGO.transform.SetParent(root.transform, false);
            surfaceGO.transform.localPosition = Vector3.zero;
            surfaceGO.transform.localRotation = usePlanar ? Quaternion.Euler(90f, 0f, 0f) : Quaternion.identity;
            surfaceGO.layer = LayerWater;

            MeshFilter mf = surfaceGO.AddComponent<MeshFilter>();
            mf.sharedMesh = gridMesh;
            MeshRenderer waterMR = surfaceGO.AddComponent<MeshRenderer>();
            waterMR.sharedMaterial = waterMat;
            waterMR.shadowCastingMode = ShadowCastingMode.Off;
            waterMR.receiveShadows = true;

            if (usePlanar)
            {
                ConfigurePlanarMirrorReflection(surfaceGO);
            }

            Bounds worldBounds = new Bounds(
                new Vector3(opt.worldPosition.x, opt.worldPosition.y, opt.worldPosition.z),
                new Vector3(isOcean ? Mathf.Max(sx, 240.0f) : sx, 0.1f, isOcean ? Mathf.Max(sz, 240.0f) : sz));

            DiscoveredWaterRig rig = AttachOptionalModulesToRig(root, surfaceGO, waterMR, worldBounds, depth, instanceFolder, opt, oceanGridSnapStep);
            ApplyPresetToRig(rig, opt.preset, opt.enableVolumetricSteam);

            AssetDatabase.SaveAssets();
            Selection.activeGameObject = root;
            SceneView.RepaintAll();
            return rig;
        }

        public static DiscoveredWaterRig ConvertSelectedMeshToWater(GameObject targetMeshGO, WaterRigCreateOptions opt)
        {
            if (targetMeshGO == null)
            {
                EditorUtility.DisplayDialog("VRCWater 提示", "请先在 Hierarchy 中选中一个带有 MeshFilter 和 MeshRenderer 的水面物体。", "好的");
                return null;
            }

            MeshFilter mf = targetMeshGO.GetComponent<MeshFilter>();
            MeshRenderer mr = targetMeshGO.GetComponent<MeshRenderer>();
            if (mf == null || mr == null || mf.sharedMesh == null)
            {
                EditorUtility.DisplayDialog("VRCWater 提示", "选中的物体缺少有效的 MeshFilter / MeshRenderer / Mesh。", "好的");
                return null;
            }

            bool isOcean = IsOceanPreset(opt.preset);
            if ((opt.enableFluidInteraction || opt.enableUnderwaterAndSwim || isOcean) && !VRCWaterAssetLibrary.EnsureUdonSharpProgramAssets(true))
            {
                EditorUtility.DisplayDialog("VRCWater 提示", "UdonSharp 程序资产未能成功编译，请先检查 Console。", "好的");
                return null;
            }

            Shader surfaceShader = Shader.Find("VRCWater/Surface");
            if (surfaceShader == null) return null;

            Bounds b = mr.bounds;
            float waterY = b.center.y;
            float depth = isOcean ? Mathf.Max(12.0f, opt.waterDepth) : Mathf.Max(0.3f, opt.waterDepth);
            string cleanName = VRCWaterAssetLibrary.SanitizeAssetName(
                string.IsNullOrEmpty(opt.waterName) ? targetMeshGO.name : opt.waterName);
            string instanceFolder = VRCWaterAssetLibrary.MakeUniqueInstanceFolder(cleanName);

            GameObject root = new GameObject("VRCWater_" + cleanName);
            Undo.RegisterCreatedObjectUndo(root, "Convert Custom Mesh to VRCWater");
            root.transform.position = new Vector3(b.center.x, waterY, b.center.z);
            if (targetMeshGO.transform.parent != null)
            {
                root.transform.SetParent(targetMeshGO.transform.parent, true);
            }

            Undo.SetTransformParent(targetMeshGO.transform, root.transform, "Reparent Custom Water Mesh");
            Undo.RecordObject(mr, "Assign VRCWater Material");

            Material waterMat = CreateInstanceWaterSurfaceMaterial(
                instanceFolder + "/M_WaterSurface.mat",
                surfaceShader,
                opt.enableFluidInteraction);

            bool usePlanar = opt.enablePlanarReflection && !isOcean;
            if (usePlanar)
            {
                // VRCMirrorReflection reflects across -transform.forward! If a custom mesh is authored in standard
                // horizontal XZ space (rotation = 0,0,0 -> -forward = -Z South!), re-express its vertices in an
                // Euler(90, yaw, 0) local frame so world-space geometry stays 100% identical while -forward == +Y Up!
                if (Vector3.Dot(-targetMeshGO.transform.forward, Vector3.up) < 0.95f)
                {
                    Mesh rotatedCopy = BakePlanarMirrorCompatibleMesh(
                        mf.sharedMesh,
                        targetMeshGO.transform,
                        instanceFolder + "/Mesh_CustomPlanarMirror.asset");
                    if (rotatedCopy != null)
                    {
                        Undo.RecordObject(mf, "Adapt Custom Mesh Frame for VRCMirror");
                        mf.sharedMesh = rotatedCopy;
                        EditorUtility.SetDirty(mf);
                    }
                }
                waterMat.SetFloat("_UsePlanarReflection", 1f);
                waterMat.EnableKeyword("_USE_PLANAR_REFLECTION");
            }
            else
            {
                waterMat.SetFloat("_UsePlanarReflection", 0f);
                waterMat.DisableKeyword("_USE_PLANAR_REFLECTION");
            }

            mr.sharedMaterial = waterMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = true;
            targetMeshGO.layer = LayerWater;

            if (usePlanar)
            {
                ConfigurePlanarMirrorReflection(targetMeshGO);
            }

            DiscoveredWaterRig rig = AttachOptionalModulesToRig(root, targetMeshGO, mr, b, depth, instanceFolder, opt, 0.75f, true);
            ApplyPresetToRig(rig, opt.preset, opt.enableVolumetricSteam);

            AssetDatabase.SaveAssets();
            Selection.activeGameObject = root;
            SceneView.RepaintAll();
            return rig;
        }

        private static Mesh BakePlanarMirrorCompatibleMesh(Mesh srcMesh, Transform targetTransform, string assetPath)
        {
            if (srcMesh == null || targetTransform == null) return null;

            Undo.RecordObject(targetTransform, "Rotate Custom Water Transform for VRCMirror");
            Matrix4x4 oldL2W = targetTransform.localToWorldMatrix;
            float yaw = targetTransform.eulerAngles.y;
            targetTransform.rotation = Quaternion.Euler(90f, yaw, 0f);
            Matrix4x4 toNewLocal = targetTransform.worldToLocalMatrix * oldL2W;
            Matrix4x4 normalMat = toNewLocal.inverse.transpose;

            Mesh copy = Object.Instantiate(srcMesh);
            copy.name = srcMesh.name + "_PlanarMirror";

            Vector3[] verts = copy.vertices;
            for (int i = 0; i < verts.Length; i++)
            {
                verts[i] = toNewLocal.MultiplyPoint3x4(verts[i]);
            }
            copy.vertices = verts;

            Vector3[] norms = copy.normals;
            if (norms != null && norms.Length == verts.Length)
            {
                for (int i = 0; i < norms.Length; i++)
                {
                    Vector3 n = normalMat.MultiplyVector(norms[i]);
                    norms[i] = (n.sqrMagnitude > 1e-8f) ? n.normalized : new Vector3(0f, 0f, -1f);
                }
                copy.normals = norms;
            }

            Vector4[] tangs = copy.tangents;
            if (tangs != null && tangs.Length == verts.Length)
            {
                for (int i = 0; i < tangs.Length; i++)
                {
                    Vector3 t = toNewLocal.MultiplyVector(new Vector3(tangs[i].x, tangs[i].y, tangs[i].z));
                    t = (t.sqrMagnitude > 1e-8f) ? t.normalized : Vector3.right;
                    tangs[i] = new Vector4(t.x, t.y, t.z, tangs[i].w);
                }
                copy.tangents = tangs;
            }

            copy.RecalculateBounds();
            AssetDatabase.CreateAsset(copy, assetPath);
            return copy;
        }

        private static DiscoveredWaterRig AttachOptionalModulesToRig(
            GameObject root,
            GameObject surfaceGO,
            MeshRenderer waterMR,
            Bounds surfaceWorldBounds,
            float depth,
            string instanceFolder,
            WaterRigCreateOptions opt,
            float oceanGridSnapStep = 0.75f,
            bool isCustomMesh = false)
        {
            DiscoveredWaterRig rig = new DiscoveredWaterRig();
            rig.root = root;
            rig.displayName = root.name;
            rig.waterRenderer = waterMR;

            bool isOcean = IsOceanPreset(opt.preset);
            float waterY = surfaceWorldBounds.center.y;
            float sizeX = Mathf.Max(0.5f, surfaceWorldBounds.size.x);
            float sizeZ = Mathf.Max(0.5f, surfaceWorldBounds.size.z);
            Vector4 boundsXZ = new Vector4(
                surfaceWorldBounds.min.x - 0.15f,
                surfaceWorldBounds.min.z - 0.15f,
                surfaceWorldBounds.max.x + 0.15f,
                surfaceWorldBounds.max.z + 0.15f);

            // 1. VRCWaterZone (needed for fluid, swimming, ocean FFT, or prop buoyancy)
            BoxCollider zoneBox = null;
            if (opt.enableFluidInteraction || opt.enableUnderwaterAndSwim || isOcean)
            {
                GameObject zoneGO = new GameObject("WaterZone");
                zoneGO.transform.SetParent(root.transform, false);
                zoneGO.transform.position = new Vector3(surfaceWorldBounds.center.x, waterY - depth * 0.5f + 0.15f, surfaceWorldBounds.center.z);
                zoneBox = zoneGO.AddComponent<BoxCollider>();
                zoneBox.isTrigger = true;
                zoneBox.size = new Vector3(sizeX, depth + 0.30f, sizeZ);

                VRCWaterZone zone = UdonSharpUndo.AddComponent<VRCWaterZone>(zoneGO);
                zone.waterMode = isOcean ? 3 : ((int)opt.preset >= 5 ? 1 : 0);
                zone.volumeBounds = zoneBox;
                zone.surfaceTransform = surfaceGO.transform;
                zone.defaultWaterLevel = waterY;
                zone.waterDensity = isOcean ? 1025f : 1000f;
                zone.flowVelocity = Vector3.zero;
                rig.waterZone = zone;
            }

            // 1b. Dual-Cascade Real-Time JONSWAP Ocean FFT Controller (Cascade A 128^2 Macro + Cascade B 256^2 Wind Chop)
            if (isOcean)
            {
                Shader oceanFftShader = Shader.Find(VRCWaterAssetLibrary.OceanFftShaderName);
                if (oceanFftShader != null)
                {
                    VRCWaterAssetLibrary.EnsureFolderPath(instanceFolder + "/Textures");
                    Material fftMat = new Material(oceanFftShader);
                    AssetDatabase.CreateAsset(fftMat, instanceFolder + "/M_OceanFFT.mat");

                    GameObject oceanCtrlGO = new GameObject("OceanFFTController");
                    oceanCtrlGO.transform.SetParent(root.transform, false);
                    VRCWaterOceanFFTController oceanCtrl = UdonSharpUndo.AddComponent<VRCWaterOceanFFTController>(oceanCtrlGO);
                    oceanCtrl.oceanFftMaterial = fftMat;
                    VRCWaterAssetLibrary.EnsureDualCascadeOceanFFTAssets(
                        oceanCtrl,
                        instanceFolder + "/Textures",
                        opt.usePerformanceTier ? 256 : 512);
                    oceanCtrl.oceanSurfaceTransform = surfaceGO.transform;
                    oceanCtrl.oceanSurfaceMaterial = waterMR != null ? waterMR.sharedMaterial : null;
                    oceanCtrl.waterZone = rig.waterZone;
                    oceanCtrl.followCameraXZ = !isCustomMesh;
                    oceanCtrl.gridSnapStep = Mathf.Max(oceanGridSnapStep, 0.04f);
                    oceanCtrl.enableCenterClamp = false;
                    oceanCtrl.patchSize = 46.0f;
                    oceanCtrl.macroPatchSize = 237.0f;
                    oceanCtrl.detailPatchSize = 9.3f;
                    oceanCtrl.cascadeSplitWavelength = 18.0f;
                    oceanCtrl.detailSplitWavelength = 4.2f;
                    oceanCtrl.oceanDepth = 80.0f;
                    oceanCtrl.swellCoherence = 0.38f;
                    oceanCtrl.beaufortScale = 5;
                    oceanCtrl.windSpeed = 14.5f;
                    oceanCtrl.fetch = 68000.0f;
                    oceanCtrl.gamma = 3.3f;
                    oceanCtrl.windAngle = 222.0f;
                    oceanCtrl.directionality = 0.84f;
                    oceanCtrl.spreadExp = 2.0f;
                    oceanCtrl.amplitude = 1.0f;
                    oceanCtrl.suppression = 0.018f;
                    oceanCtrl.crossSwellStrength = 0.24f;
                    oceanCtrl.crossSwellAngle = 158.0f;
                    oceanCtrl.waveSpeed = 1.0f;
                    oceanCtrl.choppiness = 1.68f;
                    oceanCtrl.foamThreshold = 0.74f;
                    oceanCtrl.foamDecay = 0.968f;
                    oceanCtrl.foamGamma = 1.15f;
                    oceanCtrl.autoUpdate = true;
                    VRCWaterAssetLibrary.SyncUdonProxyToBacking(oceanCtrl);
                    rig.oceanController = oceanCtrl;
                }
            }

            // 2. Fluid-Flux Coupled Shallow-Water Simulation (1024² default / 512² optional) + 3D Refractive Splash Emitters
            WaterQualityTier qualityTier = opt.usePerformanceTier ? WaterQualityTier.Performance : WaterQualityTier.High;
            int qTier = (qualityTier == WaterQualityTier.Performance) ? 0 : 1;
            if (waterMR != null && waterMR.sharedMaterial != null && waterMR.sharedMaterial.HasProperty("_QualityTier"))
            {
                waterMR.sharedMaterial.SetFloat("_QualityTier", qTier);
            }

            if (opt.enableFluidInteraction)
            {
                Shader fluxShader = Shader.Find(VRCWaterAssetLibrary.FluxSimShaderName);
                Shader poolWaveShader = Shader.Find(VRCWaterAssetLibrary.PoolWaveSimShaderName);
                Shader splashShader = Shader.Find("VRCWater/SplashParticle");
                if (fluxShader != null && splashShader != null)
                {
                    bool isLargeBody = Mathf.Max(sizeX, sizeZ) > 22.0f;
                    bool isPoolBody = ((int)opt.preset < 5) && !isLargeBody;
                    bool useNested = opt.enableDualLayerNested;
                    bool usePoolHugoElias = isPoolBody && !useNested && (poolWaveShader != null);
                    int simRes = (usePoolHugoElias || opt.use512FluxResolution) ? 512 : 1024;
                    float initInnerWin = useNested
                        ? (isPoolBody ? 8.5f : 10.0f)
                        : (isLargeBody ? 16.0f : Mathf.Clamp(Mathf.Max(sizeX, sizeZ) + 2.0f, 12.0f, 22.0f));

                    Vector4 poolBoundsVec = new Vector4(surfaceWorldBounds.min.x, surfaceWorldBounds.min.z, surfaceWorldBounds.max.x, surfaceWorldBounds.max.z);
                    RenderTexture contactRT = null;
                    Material fluxSimMat;
                    if (usePoolHugoElias)
                    {
                        contactRT = VRCWaterAssetLibrary.CreateOrUpdatePoolContactRT(instanceFolder + "/RT_PoolContactSilhouette.renderTexture", 512);
                        fluxSimMat = VRCWaterAssetLibrary.CreateOrUpdatePoolWaveSimMaterial(
                            instanceFolder + "/M_PoolWaveSim.mat",
                            poolWaveShader,
                            contactRT,
                            poolBoundsVec,
                            new Vector2(surfaceWorldBounds.center.x, surfaceWorldBounds.center.z),
                            initInnerWin,
                            0.65f);
                    }
                    else
                    {
                        fluxSimMat = CreateOrUpdateFluxSimMaterialAsset(
                            instanceFolder + "/M_FluxSim.mat",
                            fluxShader,
                            ((int)opt.preset >= 5) ? 0.0f : 0.24f,
                            poolBoundsVec,
                            initInnerWin,
                            simRes,
                            false,
                            false);
                    }

                    CustomRenderTexture fluxCRT = VRCWaterAssetLibrary.CreateOrUpdateFluxCRT(
                        instanceFolder + "/CRT_FluxState.asset", simRes, fluxSimMat);

                    Texture2D splashSdf = VRCWaterAssetLibrary.GetOrCreateSplashLiquidSDFTexture();

                    GameObject ctrlGO = new GameObject("FluxAndSplashController");
                    ctrlGO.transform.SetParent(root.transform, false);
                    ctrlGO.transform.position = new Vector3(surfaceWorldBounds.center.x, waterY, surfaceWorldBounds.center.z);

                    Camera silhouetteCam = null;
                    if (usePoolHugoElias)
                    {
                        silhouetteCam = VRCWaterAssetLibrary.CreatePoolSilhouetteCamera(
                            ctrlGO.transform, contactRT, surfaceWorldBounds.center, waterY, initInnerWin);
                    }

                    VRCWaterFluxController fluxCtrl = UdonSharpUndo.AddComponent<VRCWaterFluxController>(ctrlGO);
                    fluxCtrl.waterZone = rig.waterZone;
                    fluxCtrl.fluxCRT = fluxCRT;
                    fluxCtrl.fluxSimMaterial = fluxSimMat;
                    fluxCtrl.poolBoundsCollider = zoneBox;
                    fluxCtrl.waterSurfaceTransform = surfaceGO.transform;
                    fluxCtrl.waterSurfaceY = waterY;
                    fluxCtrl.qualityTier = qTier;
                    fluxCtrl.usePoolHugoEliasMode = usePoolHugoElias;
                    fluxCtrl.contactSilhouetteCamera = silhouetteCam;
                    fluxCtrl.contactSilhouetteRT = contactRT;
                    fluxCtrl.targetWaveSpeed = 1.55f;
                    fluxCtrl.maxSubstepsPerTick = usePoolHugoElias ? 1 : (useNested && isPoolBody ? 7 : 6);
                    fluxCtrl.vorticityStrength = usePoolHugoElias ? 0.0f : 0.28f;

                    if (useNested)
                    {
                        float outerWin = isPoolBody
                            ? Mathf.Clamp(Mathf.Max(sizeX, sizeZ) + 4.0f, 14.0f, 24.0f)
                            : Mathf.Max(36.0f, Mathf.Max(sizeX, sizeZ) * 0.55f);
                        int outerRes = opt.usePerformanceTier ? 256 : 512;
                        float outerWallRefl = ((int)opt.preset >= 5) ? 0.0f : 0.24f;
                        Material outerSimMat = CreateOrUpdateFluxSimMaterialAsset(
                            instanceFolder + "/M_OuterFluxSim.mat",
                            fluxShader,
                            outerWallRefl,
                            new Vector4(surfaceWorldBounds.min.x, surfaceWorldBounds.min.z, surfaceWorldBounds.max.x, surfaceWorldBounds.max.z),
                            outerWin,
                            outerRes,
                            true);
                        CustomRenderTexture outerCRT = VRCWaterAssetLibrary.CreateOrUpdateFluxCRT(
                            instanceFolder + "/CRT_OuterFluxState.asset", outerRes, outerSimMat);

                        fluxCtrl.windowSize = initInnerWin;
                        fluxCtrl.lockToPoolCenter = false;
                        fluxCtrl.enableDualLayerNested = true;
                        fluxCtrl.outerFluxCRT = outerCRT;
                        fluxCtrl.outerFluxSimMaterial = outerSimMat;
                        fluxCtrl.outerWindowSize = outerWin;
                        fluxCtrl.outerLockToPoolCenter = isPoolBody;
                        fluxCtrl.outerTargetWaveSpeed = isPoolBody ? 1.55f : 1.85f;
                        fluxCtrl.outerMaxSubstepsPerTick = 2;
                        fluxCtrl.innerBorderBlendFrac = 0.10f;
                        fluxCtrl.outerToInnerCoupling = isPoolBody ? 0.68f : 0.65f;
                    }
                    else
                    {
                        fluxCtrl.enableDualLayerNested = false;
                        fluxCtrl.windowSize = initInnerWin;
                        fluxCtrl.lockToPoolCenter = !isLargeBody;
                        fluxCtrl.outerWindowSize = 36.0f;
                        fluxCtrl.outerToInnerCoupling = 0.65f;
                        fluxCtrl.innerBorderBlendFrac = 0.10f;
                    }

                    fluxCtrl.simulationHz = 60.0f;
                    fluxCtrl.enableMultiplayerWakes = true;
                    fluxCtrl.trackedProps = new Rigidbody[0];
                    fluxCtrl.trackedPropRadii = new float[0];

                    Material crownMat = VRCWaterAssetLibrary.CreateOrUpdateSplashMaterial(
                        instanceFolder + "/M_SplashHeroCrown.mat", splashShader, splashSdf, 3,
                        new Color(0.86f, 0.96f, 1.0f, 1f), 0.058f, 0.72f, 2.55f);
                    Material foamRingMat = VRCWaterAssetLibrary.CreateOrUpdateSplashMaterial(
                        instanceFolder + "/M_SplashSurfaceFoam.mat", splashShader, splashSdf, 4,
                        new Color(0.92f, 0.98f, 1.0f, 1f), 0.020f, 0.85f, 1.20f);
                    Material sheetMat = VRCWaterAssetLibrary.CreateOrUpdateSplashMaterial(
                        instanceFolder + "/M_SplashLiquidSheet.mat", splashShader, splashSdf, 0,
                        new Color(0.80f, 0.93f, 1.0f, 1f), 0.060f, 0.36f, 1.65f);
                    Material beadMat = VRCWaterAssetLibrary.CreateOrUpdateSplashMaterial(
                        instanceFolder + "/M_SplashCrystalBead.mat", splashShader, splashSdf, 1,
                        new Color(0.84f, 0.96f, 1.0f, 1f), 0.072f, 0.42f, 2.45f);
                    Material bubbleMat = VRCWaterAssetLibrary.CreateOrUpdateSplashMaterial(
                        instanceFolder + "/M_SplashUnderwaterBubble.mat", splashShader, splashSdf, 2,
                        new Color(0.84f, 0.96f, 1.0f, 1f), 0.050f, 0.16f, 1.75f);

                    fluxCtrl.heroCrownEmitter = VRCWaterAssetLibrary.CreateHeroCrownFlipbookEmitter(
                        ctrlGO.transform, "PS_SplashHeroCrown", crownMat, true,
                        new Vector2(0.46f, 0.68f), new Vector2(0.55f, 1.02f), new Vector2(0.35f, 0.85f));
                    fluxCtrl.reboundJetEmitter = VRCWaterAssetLibrary.CreateHeroCrownFlipbookEmitter(
                        ctrlGO.transform, "PS_SplashReboundJet", crownMat, false,
                        new Vector2(0.50f, 0.72f), new Vector2(0.65f, 1.12f), new Vector2(0.45f, 0.90f));
                    fluxCtrl.surfaceFoamEmitter = VRCWaterAssetLibrary.CreateSurfaceFoamBurstEmitter(
                        ctrlGO.transform, "PS_SplashSurfaceFoam", foamRingMat);
                    fluxCtrl.liquidSheetEmitter = VRCWaterAssetLibrary.CreateRefractiveSplashEmitter(
                        ctrlGO.transform, "PS_SplashLiquidSheet", sheetMat,
                        new Vector2(0.30f, 0.58f), new Vector2(1.8f, 3.8f), new Vector2(0.16f, 0.30f),
                        1.08f, ParticleSystemRenderMode.Stretch, 0.68f, 1.15f, 34f, 0.16f, 0.018f, 1.15f, 0.045f, 5.4f);
                    fluxCtrl.crystalBeadEmitter = VRCWaterAssetLibrary.CreateRefractiveSplashEmitter(
                        ctrlGO.transform, "PS_SplashCrystalBead", beadMat,
                        new Vector2(0.45f, 0.95f), new Vector2(2.2f, 5.0f), new Vector2(0.008f, 0.022f),
                        1.15f, ParticleSystemRenderMode.Stretch, 1.0f, 0.70f, 44f, 0.18f, 0.012f, 1.25f, 0.028f, 6.8f);
                    fluxCtrl.underwaterBubbleEmitter = VRCWaterAssetLibrary.CreateRefractiveSplashEmitter(
                        ctrlGO.transform, "PS_SplashUnderwaterBubble", bubbleMat,
                        new Vector2(0.80f, 1.65f), new Vector2(0.18f, 0.48f), new Vector2(0.012f, 0.032f),
                        -0.24f, ParticleSystemRenderMode.Billboard, 0.85f, 1.18f, 26f, 0.16f, 0.0f, 1.0f, 0.08f, 2.8f);

                    GameObject audioGO = new GameObject("SplashAudioSource");
                    audioGO.transform.SetParent(ctrlGO.transform, false);
                    AudioSource splashAudio = audioGO.AddComponent<AudioSource>();
                    splashAudio.playOnAwake = false;
                    splashAudio.spatialBlend = 1.0f;
                    splashAudio.minDistance = 1.4f;
                    splashAudio.maxDistance = 18.0f;
                    fluxCtrl.splashAudioSource = splashAudio;

                    rig.fluxController = fluxCtrl;
                }
            }

            // 3. Underwater Volume + Player Swim Controller
            if (opt.enableUnderwaterAndSwim)
            {
                Shader underShader = Shader.Find("VRCWater/UnderwaterOverlay");
                if (underShader != null)
                {
                    Material underMat = new Material(underShader);
                    underMat.SetFloat("_WaterLevel", waterY);
                    underMat.SetFloat("_UseGlobalWaterLevel", 0f);
                    underMat.SetVector("_PoolBounds", (isOcean && !isCustomMesh) ? Vector4.zero : boundsXZ);
                    underMat.SetFloat("_UseCaustics", 1f);
                    underMat.EnableKeyword("_USE_CAUSTICS");
                    if (opt.enableFluidInteraction)
                    {
                        underMat.SetFloat("_UseInteractiveRipples", 1f);
                        underMat.EnableKeyword("_USE_INTERACTIVE_RIPPLES");
                    }
                    underMat.SetFloat("_WaterlineThickness", 0.014f);
                    underMat.SetFloat("_WaterlineRippleAmp", 1.0f);
                    underMat.SetFloat("_GodRaysIntensity", 0.55f);
                    underMat.SetFloat("_GodRaysScale", 0.52f);
                    underMat.SetFloat("_LensDropletStrength", 0.95f);
                    underMat.SetFloat("_LensDropletSize", 0.66f);
                    underMat.SetFloat("_LensDropletScale", 9.5f);
                    underMat.SetFloat("_LensFogStrength", 0.85f);
                    underMat.SetFloat("_LensTrailPersistence", 1.0f);
                    underMat.SetFloat("_CausticsIntensity", 0.42f);
                    underMat.SetFloat("_CausticsScale", 1.15f);
                    underMat.SetFloat("_CausticsSpeed", 0.75f);
                    underMat.SetFloat("_CausticsSharpness", 1.55f);
                    underMat.SetFloat("_CausticsChromaticSplit", 0.026f);
                    underMat.SetFloat("_CausticsShallowFade", 0.12f);
                    underMat.SetFloat("_CausticsShadowGate", 0.88f);
                    underMat.SetFloat("_CausticsRippleDistort", 0.95f);
                    underMat.SetFloat("_CausticsRippleFocus", 1.05f);
                    underMat.SetFloat("_RippleVertexHeight", 1.05f);
                    underMat.SetFloat("_RippleNormalStrength", 1.38f);
                    AssetDatabase.CreateAsset(underMat, instanceFolder + "/M_Underwater.mat");

                    GameObject underGO = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    underGO.name = "UnderwaterVolume";
                    underGO.transform.SetParent(root.transform, false);
                    // Extend top to waterY + 6.5m; infinite oceans use a 2400m camera-following volume so camera NEVER exits underwater bounds!
                    float uBot = waterY - (isOcean ? Mathf.Max(depth, 68.0f) : depth) - 0.5f;
                    float uTop = waterY + (isOcean ? 12.0f : 5.5f);
                    float boxH = uTop - uBot;
                    float capUnderX = (isOcean && !isCustomMesh) ? 2400.0f : sizeX;
                    float capUnderZ = (isOcean && !isCustomMesh) ? 2400.0f : sizeZ;
                    underGO.transform.position = new Vector3(surfaceWorldBounds.center.x, 0.5f * (uTop + uBot), surfaceWorldBounds.center.z);
                    underGO.transform.localScale = new Vector3(capUnderX + 12.0f, boxH, capUnderZ + 12.0f);
                    underGO.layer = LayerWater;
                    Object.DestroyImmediate(underGO.GetComponent<Collider>());
                    MeshRenderer underMR = underGO.GetComponent<MeshRenderer>();
                    underMR.sharedMaterial = underMat;
                    underMR.shadowCastingMode = ShadowCastingMode.Off;
                    underMR.receiveShadows = false;
                    rig.underwaterRenderer = underMR;
                    if (rig.fluxController != null)
                    {
                        rig.fluxController.underwaterMaterial = underMat;
                        EditorUtility.SetDirty(rig.fluxController);
                    }
                    if (rig.oceanController != null)
                    {
                        rig.oceanController.oceanUnderwaterVolumeTransform = underGO.transform;
                        rig.oceanController.oceanUnderwaterMaterial = underMat;
                        EditorUtility.SetDirty(rig.oceanController);
                    }

                    GameObject swimGO = new GameObject("PlayerSwimController");
                    swimGO.transform.SetParent(root.transform, false);
                    AudioSource underAudio = swimGO.AddComponent<AudioSource>();
                    underAudio.playOnAwake = false;
                    underAudio.loop = true;
                    underAudio.spatialBlend = 0f;
                    VRCWaterPlayerSwim swim = UdonSharpUndo.AddComponent<VRCWaterPlayerSwim>(swimGO);
                    swim.waterZone = rig.waterZone;
                    swim.underwaterVolumeObject = underGO;
                    swim.underwaterAmbienceSource = underAudio;
                    swim.lensDropletDuration = 4.2f;
                    swim.disableAutoWorldJump = false;
                    swim.defaultJumpImpulse = 3.2f;
                    swim.surfaceHopSpeed = 3.65f;
                    rig.swimController = swim;
                }
            }

            // 4. True 3D Volumetric Raymarched Hot-Water Steam Volume (always created when requested or Onsen)
            if (opt.enableVolumetricSteam || opt.preset == WaterPresetKind.IndoorOnsen)
            {
                Shader steamShader = Shader.Find("VRCWater/HotWaterSteam");
                if (steamShader != null)
                {
                    Texture3D steamTex3D = VRCWaterAssetLibrary.GetOrCreateSteamVolume3DTexture();
                    Material steamMat = new Material(steamShader);
                    float steamH = 2.35f;
                    float edgeSpill = Mathf.Clamp(Mathf.Min(sizeX, sizeZ) * 0.08f, 0.25f, 0.65f);
                    steamMat.SetTexture("_SteamNoise3D", steamTex3D);
                    steamMat.SetFloat("_WaterLevel", waterY);
                    steamMat.SetFloat("_UseGlobalWaterLevel", 0.0f);
                    steamMat.SetVector("_PoolBounds", boundsXZ);
                    steamMat.SetFloat("_EdgeSpill", edgeSpill);
                    steamMat.SetFloat("_SteamHeight", steamH);
                    steamMat.SetFloat("_SteamDensity", 1.05f);
                    steamMat.SetFloat("_SurfaceBlanketDensity", 0.95f);
                    steamMat.SetFloat("_PlumeDensity", 1.10f);
                    steamMat.SetFloat("_MacroPatchScale", 0.065f);
                    steamMat.SetFloat("_MacroPatchContrast", 0.68f);
                    steamMat.SetFloat("_NoiseScale", 0.19f);
                    steamMat.SetFloat("_CurlStrength", 0.78f);
                    steamMat.SetFloat("_RiseSpeed", 0.34f);
                    steamMat.SetVector("_WindDriftXZ", new Vector4(0.22f, 0.11f, 0f, 0f));
                    steamMat.SetColor("_SteamColor", new Color(0.98f, 0.97f, 0.94f, 1.0f));
                    steamMat.SetColor("_SteamShadowTint", new Color(0.68f, 0.79f, 0.89f, 1.0f));
                    steamMat.SetColor("_WaterBounceColor", new Color(0.48f, 0.86f, 0.82f, 1.0f));
                    steamMat.SetFloat("_BacklightScatter", 1.25f);
                    steamMat.SetFloat("_SelfShadowStrength", 1.35f);
                    steamMat.SetFloat("_NearCameraFade", 1.05f);
                    steamMat.SetFloat("_WakeDriftStrength", opt.enableFluidInteraction ? 0.95f : 0.0f);
                    AssetDatabase.CreateAsset(steamMat, instanceFolder + "/M_HotWaterSteam.mat");

                    GameObject steamGO = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    steamGO.name = "OnsenSteamVolume";
                    steamGO.transform.SetParent(root.transform, false);
                    float pad = edgeSpill + 0.45f;
                    float boxH = steamH + 0.20f;
                    steamGO.transform.position = new Vector3(surfaceWorldBounds.center.x, waterY + boxH * 0.5f - 0.08f, surfaceWorldBounds.center.z);
                    steamGO.transform.localScale = new Vector3(sizeX + pad * 2f, boxH, sizeZ + pad * 2f);
                    steamGO.layer = LayerWater;
                    Object.DestroyImmediate(steamGO.GetComponent<Collider>());
                    MeshRenderer steamMR = steamGO.GetComponent<MeshRenderer>();
                    steamMR.sharedMaterial = steamMat;
                    steamMR.shadowCastingMode = ShadowCastingMode.Off;
                    steamMR.receiveShadows = false;
                    steamGO.SetActive(opt.enableVolumetricSteam);
                    rig.steamRenderer = steamMR;
                }
            }

            // 5. 3D Spatial Water Audio (Physical Minnaert Bubble Library + Closest-Edge / Coastal Surf Tracking)
            if (rig.waterZone != null && !opt.disableSpatialAudio)
            {
                rig.spatialAudio = VRCWaterAudioLibrary.CreateOrConfigureSpatialAudioForRig(
                    root.transform,
                    rig.waterZone,
                    rig.fluxController,
                    rig.swimController,
                    rig.oceanController,
                    opt.preset,
                    false);
            }

            if (rig.waterZone != null && rig.spatialAudio == null)
                VRCWaterAudioLibrary.RefreshDryCabinCutMaskBindings(root.transform, null, rig.swimController);
            VRCWaterAssetLibrary.SyncUdonProxyToBacking(rig.waterZone);
            VRCWaterAssetLibrary.SyncUdonProxyToBacking(rig.oceanController);
            VRCWaterAssetLibrary.SyncUdonProxyToBacking(rig.fluxController);
            VRCWaterAssetLibrary.SyncUdonProxyToBacking(rig.swimController);
            VRCWaterAssetLibrary.SyncUdonProxyToBacking(rig.spatialAudio);
            return rig;
        }

        public static void ApplyPresetToRig(DiscoveredWaterRig rig, WaterPresetKind preset, bool? forceSteamState = null)
        {
            if (rig == null || !rig.IsValid) return;
            Material waterMat = rig.waterRenderer.sharedMaterial;
            Material underMat = (rig.underwaterRenderer != null) ? rig.underwaterRenderer.sharedMaterial : null;

            Undo.RecordObject(waterMat, "Apply VRCWater Preset");
            if (underMat != null) Undo.RecordObject(underMat, "Apply VRCWater Underwater Preset");
            if (rig.waterZone != null) Undo.RecordObject(rig.waterZone, "Apply VRCWaterZone Preset");

            bool syncZoneLive = EditorApplication.isPlaying && rig.waterZone != null
                             && UdonSharpEditorUtility.GetBackingUdonBehaviour(rig.waterZone) != null;
            if (syncZoneLive)
            {
                UdonSharpEditorUtility.CopyUdonToProxy(rig.waterZone, ProxySerializationPolicy.All);
            }

            bool defaultSteam = false;
            bool isLakePreset = (rig.waterZone != null && rig.waterZone.waterMode == 1);
            bool isOceanPreset = (rig.waterZone != null && rig.waterZone.waterMode == 3);
            float oceanWind = 14.5f;
            float oceanFetch = 68000.0f;
            float oceanChop = 1.68f;
            float oceanFoamThresh = 0.78f;
            float oceanFoamDecay = 0.946f;
            int oceanBeaufort = 5;

            switch (preset)
            {
                case WaterPresetKind.IndoorPool:
                    VRCWaterSurfaceGUI.ApplyIndoorPoolPreset(waterMat);
                    ApplyUnderwaterOptics(underMat, new Color(0.66f, 0.89f, 0.985f, 1f), 0.48f, new Color(0.04f, 0.26f, 0.52f, 1f), 0.38f, 0.55f);
                    isLakePreset = false;
                    isOceanPreset = false;
                    break;
                case WaterPresetKind.IndoorOnsen:
                    VRCWaterSurfaceGUI.ApplyIndoorOnsenPreset(waterMat);
                    ApplyUnderwaterOptics(underMat, new Color(0.56f, 0.82f, 0.80f, 1f), 0.85f, new Color(0.24f, 0.46f, 0.44f, 1f), 0.62f, 0.38f);
                    defaultSteam = true;
                    isLakePreset = false;
                    isOceanPreset = false;
                    break;
                case WaterPresetKind.KoiPond:
                    VRCWaterSurfaceGUI.ApplyKoiPondPreset(waterMat);
                    ApplyUnderwaterOptics(underMat, new Color(0.34f, 0.68f, 0.56f, 1f), 0.95f, new Color(0.04f, 0.22f, 0.16f, 1f), 0.52f, 0.42f);
                    isLakePreset = false;
                    isOceanPreset = false;
                    break;
                case WaterPresetKind.MirrorPool:
                    VRCWaterSurfaceGUI.ApplyMirrorPoolPreset(waterMat);
                    ApplyUnderwaterOptics(underMat, new Color(0.44f, 0.64f, 0.76f, 1f), 0.72f, new Color(0.02f, 0.08f, 0.14f, 1f), 0.35f, 0.28f);
                    isLakePreset = false;
                    isOceanPreset = false;
                    break;
                case WaterPresetKind.DeepStill:
                    VRCWaterSurfaceGUI.ApplyDeepStillWaterPreset(waterMat);
                    ApplyUnderwaterOptics(underMat, new Color(0.26f, 0.56f, 0.72f, 1f), 1.15f, new Color(0.02f, 0.10f, 0.20f, 1f), 0.45f, 0.48f);
                    isLakePreset = false;
                    isOceanPreset = false;
                    break;
                case WaterPresetKind.AlpineLake:
                    VRCWaterSurfaceGUI.ApplyAlpineLakePreset(waterMat);
                    ApplyUnderwaterOptics(underMat, new Color(0.38f, 0.76f, 0.84f, 1f), 0.56f, new Color(0.06f, 0.29f, 0.37f, 1f), 0.50f, 0.68f);
                    isLakePreset = true;
                    isOceanPreset = false;
                    break;
                case WaterPresetKind.ForestLake:
                    VRCWaterSurfaceGUI.ApplyForestLakePreset(waterMat);
                    ApplyUnderwaterOptics(underMat, new Color(0.30f, 0.66f, 0.56f, 1f), 0.68f, new Color(0.055f, 0.31f, 0.23f, 1f), 0.54f, 0.52f);
                    isLakePreset = true;
                    isOceanPreset = false;
                    break;
                case WaterPresetKind.SunsetMirrorLake:
                    VRCWaterSurfaceGUI.ApplySunsetMirrorLakePreset(waterMat);
                    ApplyUnderwaterOptics(underMat, new Color(0.35f, 0.64f, 0.78f, 1f), 0.62f, new Color(0.058f, 0.27f, 0.38f, 1f), 0.44f, 0.44f);
                    isLakePreset = true;
                    isOceanPreset = false;
                    break;
                case WaterPresetKind.DeepOcean:
                    VRCWaterSurfaceGUI.ApplyDeepOceanPreset(waterMat);
                    ApplyUnderwaterOptics(underMat, new Color(0.22f, 0.68f, 0.82f, 1f), 0.44f, new Color(0.055f, 0.28f, 0.40f, 1f), 0.56f, 0.85f);
                    isLakePreset = false;
                    isOceanPreset = true;
                    oceanWind = 14.5f; oceanFetch = 68000.0f; oceanChop = 1.68f; oceanFoamThresh = 0.78f; oceanFoamDecay = 0.946f; oceanBeaufort = 5;
                    break;
                case WaterPresetKind.TropicalReef:
                    VRCWaterSurfaceGUI.ApplyTropicalReefOceanPreset(waterMat);
                    ApplyUnderwaterOptics(underMat, new Color(0.34f, 0.84f, 0.90f, 1f), 0.35f, new Color(0.07f, 0.38f, 0.42f, 1f), 0.52f, 0.95f);
                    isLakePreset = false;
                    isOceanPreset = true;
                    oceanWind = 9.8f; oceanFetch = 38000.0f; oceanChop = 1.32f; oceanFoamThresh = 0.72f; oceanFoamDecay = 0.935f; oceanBeaufort = 3;
                    break;
                case WaterPresetKind.StormySea:
                    VRCWaterSurfaceGUI.ApplyStormyOceanPreset(waterMat);
                    ApplyUnderwaterOptics(underMat, new Color(0.11f, 0.30f, 0.38f, 1f), 0.64f, new Color(0.024f, 0.14f, 0.20f, 1f), 0.56f, 0.35f);
                    isLakePreset = false;
                    isOceanPreset = true;
                    oceanWind = 22.0f; oceanFetch = 115000.0f; oceanChop = 1.92f; oceanFoamThresh = 0.81f; oceanFoamDecay = 0.952f; oceanBeaufort = 7;
                    break;
                case WaterPresetKind.AegeanSapphire:
                    VRCWaterSurfaceGUI.ApplyAegeanSapphireOceanPreset(waterMat);
                    ApplyUnderwaterOptics(underMat, new Color(0.16f, 0.58f, 0.92f, 1f), 0.40f, new Color(0.03f, 0.20f, 0.48f, 1f), 0.56f, 0.92f);
                    isLakePreset = false;
                    isOceanPreset = true;
                    oceanWind = 11.8f; oceanFetch = 52000.0f; oceanChop = 1.52f; oceanFoamThresh = 0.75f; oceanFoamDecay = 0.942f; oceanBeaufort = 4;
                    break;
                case WaterPresetKind.GoldenSunsetSea:
                    VRCWaterSurfaceGUI.ApplyGoldenSunsetOceanPreset(waterMat);
                    ApplyUnderwaterOptics(underMat, new Color(0.20f, 0.56f, 0.74f, 1f), 0.48f, new Color(0.042f, 0.20f, 0.31f, 1f), 0.48f, 0.76f);
                    isLakePreset = false;
                    isOceanPreset = true;
                    oceanWind = 9.6f; oceanFetch = 72000.0f; oceanChop = 1.28f; oceanFoamThresh = 0.70f; oceanFoamDecay = 0.935f; oceanBeaufort = 3;
                    break;
                case WaterPresetKind.ArcticGlacialSea:
                    VRCWaterSurfaceGUI.ApplyArcticGlacialOceanPreset(waterMat);
                    ApplyUnderwaterOptics(underMat, new Color(0.30f, 0.70f, 0.78f, 1f), 0.52f, new Color(0.032f, 0.18f, 0.24f, 1f), 0.56f, 0.64f);
                    isLakePreset = false;
                    isOceanPreset = true;
                    oceanWind = 15.5f; oceanFetch = 58000.0f; oceanChop = 1.76f; oceanFoamThresh = 0.79f; oceanFoamDecay = 0.948f; oceanBeaufort = 5;
                    break;
                case WaterPresetKind.EmeraldCliffSea:
                    VRCWaterSurfaceGUI.ApplyEmeraldCoastOceanPreset(waterMat);
                    ApplyUnderwaterOptics(underMat, new Color(0.24f, 0.74f, 0.62f, 1f), 0.48f, new Color(0.042f, 0.32f, 0.25f, 1f), 0.60f, 0.80f);
                    isLakePreset = false;
                    isOceanPreset = true;
                    oceanWind = 15.0f; oceanFetch = 74000.0f; oceanChop = 1.70f; oceanFoamThresh = 0.79f; oceanFoamDecay = 0.948f; oceanBeaufort = 5;
                    break;
                case WaterPresetKind.BioluminescentSea:
                    VRCWaterSurfaceGUI.ApplyBioluminescentOceanPreset(waterMat);
                    ApplyUnderwaterOptics(underMat, new Color(0.12f, 0.32f, 0.50f, 1f), 0.64f, new Color(0.016f, 0.08f, 0.18f, 1f), 0.48f, 0.42f);
                    isLakePreset = false;
                    isOceanPreset = true;
                    oceanWind = 10.5f; oceanFetch = 48000.0f; oceanChop = 1.38f; oceanFoamThresh = 0.72f; oceanFoamDecay = 0.938f; oceanBeaufort = 4;
                    break;
            }

            // Single source of truth: mirror exact wave, ripple, and caustics parameters from waterMat to underMat & VRCWaterZone
            float swellAmp   = waterMat.HasProperty("_SwellAmplitude")      ? waterMat.GetFloat("_SwellAmplitude")      : 0.018f;
            float swellScale = waterMat.HasProperty("_SwellScale")          ? waterMat.GetFloat("_SwellScale")          : 1.65f;
            float swellSpeed = waterMat.HasProperty("_SwellSpeed")          ? waterMat.GetFloat("_SwellSpeed")          : 1.05f;
            float microAmp   = waterMat.HasProperty("_MicroVertexAmplitude") ? waterMat.GetFloat("_MicroVertexAmplitude") : 0.004f;
            float microScale = waterMat.HasProperty("_MicroRippleScale")    ? waterMat.GetFloat("_MicroRippleScale")    : 2.15f;
            float microSpeed = waterMat.HasProperty("_MicroRippleSpeed")    ? waterMat.GetFloat("_MicroRippleSpeed")    : 1.00f;
            float timeScale  = waterMat.HasProperty("_WaveTimeScale")       ? waterMat.GetFloat("_WaveTimeScale")       : 1.00f;

            if (underMat != null)
            {
                SyncUnderwaterMaterialFromSurface(waterMat, underMat, isOceanPreset);

                // Lock Surface Pass 2 (FORWARD_BACK) underwater medium 1:1 with UnderwaterOverlay!
                if (waterMat.HasProperty("_UnderwaterAbsorptionColor") && underMat.HasProperty("_UnderwaterAbsorptionColor"))
                    waterMat.SetColor("_UnderwaterAbsorptionColor", underMat.GetColor("_UnderwaterAbsorptionColor"));
                if (waterMat.HasProperty("_UnderwaterAbsorptionDensity") && underMat.HasProperty("_UnderwaterAbsorptionDensity"))
                    waterMat.SetFloat("_UnderwaterAbsorptionDensity", underMat.GetFloat("_UnderwaterAbsorptionDensity"));
                if (waterMat.HasProperty("_UnderwaterScatterColor") && underMat.HasProperty("_UnderwaterScatterColor"))
                    waterMat.SetColor("_UnderwaterScatterColor", underMat.GetColor("_UnderwaterScatterColor"));
                if (waterMat.HasProperty("_UnderwaterScatterIntensity") && underMat.HasProperty("_UnderwaterScatterIntensity"))
                    waterMat.SetFloat("_UnderwaterScatterIntensity", underMat.GetFloat("_UnderwaterScatterIntensity"));
                if (waterMat.HasProperty("_GodRaysIntensity") && underMat.HasProperty("_GodRaysIntensity"))
                    waterMat.SetFloat("_GodRaysIntensity", underMat.GetFloat("_GodRaysIntensity"));
                if (waterMat.HasProperty("_GodRaysScale") && underMat.HasProperty("_GodRaysScale"))
                    waterMat.SetFloat("_GodRaysScale", underMat.GetFloat("_GodRaysScale"));
                if (waterMat.HasProperty("_UnderwaterDustIntensity") && underMat.HasProperty("_UnderwaterDustIntensity"))
                    waterMat.SetFloat("_UnderwaterDustIntensity", underMat.GetFloat("_UnderwaterDustIntensity"));
                if (waterMat.HasProperty("_UnderwaterDustScale") && underMat.HasProperty("_UnderwaterDustScale"))
                    waterMat.SetFloat("_UnderwaterDustScale", underMat.GetFloat("_UnderwaterDustScale"));
            }

            if (rig.waterZone != null)
            {
                rig.waterZone.waterMode = isOceanPreset ? 3 : (isLakePreset ? 1 : 0);
                rig.waterZone.waterDensity = isOceanPreset ? 1025.0f : 1000.0f;
                rig.waterZone.swellAmplitude = swellAmp;
                rig.waterZone.swellScale = swellScale;
                rig.waterZone.waveTimeScale = (timeScale > 1e-4f) ? timeScale : 1.0f;
                rig.waterZone.swellSpeed = (timeScale > 1e-4f) ? swellSpeed : 0.0f;
                rig.waterZone.microWaveAmplitude = microAmp;
                rig.waterZone.microRippleScale = microScale;
                rig.waterZone.microRippleSpeed = (timeScale > 1e-4f) ? microSpeed : 0.0f;

                if (waterMat.HasProperty("_OceanSwellAmplitude")) rig.waterZone.oceanSwellAmplitude = waterMat.GetFloat("_OceanSwellAmplitude");
                if (waterMat.HasProperty("_OceanSwellLength")) rig.waterZone.oceanSwellLength = waterMat.GetFloat("_OceanSwellLength");
                if (waterMat.HasProperty("_OceanSwellSteepness")) rig.waterZone.oceanSwellSteepness = waterMat.GetFloat("_OceanSwellSteepness");
                if (waterMat.HasProperty("_OceanSwellSpeed")) rig.waterZone.oceanSwellSpeed = waterMat.GetFloat("_OceanSwellSpeed");
                if (waterMat.HasProperty("_OceanWaveLayers"))
                {
                    float wl = waterMat.GetFloat("_OceanWaveLayers");
                    rig.waterZone.oceanWaveLayers = (wl >= 1.5f) ? Mathf.Clamp(Mathf.RoundToInt(wl), 2, 16) : 12;
                }
                if (waterMat.HasProperty("_OceanCrestSharpness")) rig.waterZone.oceanCrestSharpness = waterMat.GetFloat("_OceanCrestSharpness");
                if (waterMat.HasProperty("_OceanWindDirection")) rig.waterZone.oceanWindDirection = waterMat.GetFloat("_OceanWindDirection");
            }

            // Sync VRCMirrorReflection component & _UsePlanarReflection keyword cleanly across Pool / Lake / Ocean switches
            VRCMirrorReflection mir = (rig.waterRenderer != null) ? rig.waterRenderer.GetComponent<VRCMirrorReflection>() : null;
            bool wantPlanar = (isLakePreset || preset == WaterPresetKind.MirrorPool) && mir != null;
            if (mir != null && mir.enabled != wantPlanar)
            {
                Undo.RecordObject(mir, "Toggle VRCMirrorReflection on Preset");
                mir.enabled = wantPlanar;
                EditorUtility.SetDirty(mir);
            }
            waterMat.SetFloat("_UsePlanarReflection", wantPlanar ? 1.0f : 0.0f);
            if (wantPlanar) waterMat.EnableKeyword("_USE_PLANAR_REFLECTION");
            else waterMat.DisableKeyword("_USE_PLANAR_REFLECTION");

            // Auto-provision OceanFFTController if switching a Pool/Lake rig into an Ocean preset in Edit Mode
            if (isOceanPreset && rig.oceanController == null && !EditorApplication.isPlaying && rig.root != null)
            {
                EnsureOceanControllerOnRig(rig);
            }
            if (rig.oceanController != null && rig.oceanController.gameObject.activeSelf != isOceanPreset)
            {
                Undo.RecordObject(rig.oceanController.gameObject, "Toggle OceanFFTController on Preset");
                rig.oceanController.gameObject.SetActive(isOceanPreset);
                EditorUtility.SetDirty(rig.oceanController.gameObject);
            }

            if (isOceanPreset && rig.oceanController != null)
            {
                bool syncOceanLive = EditorApplication.isPlaying
                                  && UdonSharpEditorUtility.GetBackingUdonBehaviour(rig.oceanController) != null;
                if (syncOceanLive)
                {
                    UdonSharpEditorUtility.CopyUdonToProxy(rig.oceanController, ProxySerializationPolicy.All);
                }
                Undo.RecordObject(rig.oceanController, "Apply Ocean FFT Preset");
                rig.oceanController.oceanSurfaceMaterial = waterMat;
                rig.oceanController.oceanUnderwaterMaterial = underMat;
                rig.oceanController.windSpeed = oceanWind;
                rig.oceanController.fetch = oceanFetch;
                rig.oceanController.choppiness = oceanChop;
                rig.oceanController.foamThreshold = oceanFoamThresh;
                rig.oceanController.foamDecay = oceanFoamDecay;
                rig.oceanController.foamGamma = (preset == WaterPresetKind.TropicalReef) ? 1.40f : 1.32f;
                if (waterMat.HasProperty("_OceanPatchSize")) rig.oceanController.patchSize = waterMat.GetFloat("_OceanPatchSize");
                if (waterMat.HasProperty("_OceanMacroPatchSize")) rig.oceanController.macroPatchSize = waterMat.GetFloat("_OceanMacroPatchSize");
                if (waterMat.HasProperty("_OceanDetailPatchSize")) rig.oceanController.detailPatchSize = waterMat.GetFloat("_OceanDetailPatchSize");
                if (rig.oceanController.detailSplitWavelength <= 0.5f) rig.oceanController.detailSplitWavelength = 4.2f;
                switch (preset)
                {
                    case WaterPresetKind.TropicalReef:
                        rig.oceanController.oceanDepth = 16.0f; rig.oceanController.swellCoherence = 0.44f; break;
                    case WaterPresetKind.EmeraldCliffSea:
                        rig.oceanController.oceanDepth = 28.0f; rig.oceanController.swellCoherence = 0.40f; break;
                    case WaterPresetKind.StormySea:
                        rig.oceanController.oceanDepth = 120.0f; rig.oceanController.swellCoherence = 0.28f; break;
                    case WaterPresetKind.GoldenSunsetSea:
                        rig.oceanController.oceanDepth = 95.0f; rig.oceanController.swellCoherence = 0.62f; break;
                    case WaterPresetKind.ArcticGlacialSea:
                        rig.oceanController.oceanDepth = 90.0f; rig.oceanController.swellCoherence = 0.34f; break;
                    case WaterPresetKind.AegeanSapphire:
                        rig.oceanController.oceanDepth = 85.0f; rig.oceanController.swellCoherence = 0.46f; break;
                    case WaterPresetKind.BioluminescentSea:
                        rig.oceanController.oceanDepth = 42.0f; rig.oceanController.swellCoherence = 0.50f; break;
                    default:
                        rig.oceanController.oceanDepth = 80.0f; rig.oceanController.swellCoherence = 0.38f; break;
                }
                if (waterMat.HasProperty("_OceanWindDirection")) rig.oceanController.windAngle = waterMat.GetFloat("_OceanWindDirection");
                if (waterMat.HasProperty("_OceanCrossSwellStrength")) rig.oceanController.crossSwellStrength = waterMat.GetFloat("_OceanCrossSwellStrength");
                if (waterMat.HasProperty("_OceanCrossSwellAngle")) rig.oceanController.crossSwellAngle = waterMat.GetFloat("_OceanCrossSwellAngle");
                rig.oceanController.beaufortScale = oceanBeaufort;
                rig.oceanController.seaStatePresetIndex = (oceanBeaufort <= 1) ? 0
                    : (oceanBeaufort <= 2 ? 1 : (oceanBeaufort <= 4 ? 2 : (oceanBeaufort <= 5 ? 3 : (oceanBeaufort <= 6 ? 4 : (oceanBeaufort <= 7 ? 5 : 6)))));
                if (waterMat.HasProperty("_OceanFollowCameraXZ"))
                    waterMat.SetFloat("_OceanFollowCameraXZ", rig.oceanController.followCameraXZ ? 1.0f : 0.0f);
                if (waterMat.HasProperty("_OceanCameraSnapStep"))
                    waterMat.SetFloat("_OceanCameraSnapStep", Mathf.Max(rig.oceanController.gridSnapStep, 0.04f));
                VRCWaterAssetLibrary.SyncUdonProxyToBacking(rig.oceanController);
                if (!syncOceanLive)
                {
                    AssetDatabase.SaveAssets();
                    VRCWaterAssetLibrary.WarmupOceanFFTPreview(rig.oceanController, 6);
                    VRCWaterControlWindow.InvalidateEditOceanPreview();
                }
            }
            else if (!isOceanPreset && !EditorApplication.isPlaying)
            {
                Shader.SetGlobalVector("_UdonVRCWater_OceanParams", Vector4.zero);
                Shader.SetGlobalVector("_UdonVRCWater_OceanMacroParams", Vector4.zero);
                Shader.SetGlobalVector("_UdonVRCWater_OceanDetailParams", Vector4.zero);
            }

            // Reconcile Pool Hugo-Elias depth camera vs Lake/Ocean coupled SWE when switching presets across water families
            bool isIndoorPreset = !isOceanPreset && ((int)preset < (int)WaterPresetKind.AlpineLake);
            if (rig.fluxController != null && !isIndoorPreset && rig.fluxController.usePoolHugoEliasMode)
            {
                VRCWaterAssetLibrary.MutateUdonProxySafe(rig.fluxController, () =>
                {
                    rig.fluxController.usePoolHugoEliasMode = false;
                    if (rig.fluxController.contactSilhouetteCamera != null)
                    {
                        rig.fluxController.contactSilhouetteCamera.enabled = false;
                    }
                    Shader sweShader = Shader.Find(VRCWaterAssetLibrary.FluxSimShaderName);
                    if (sweShader != null && rig.fluxController.fluxSimMaterial != null &&
                        rig.fluxController.fluxSimMaterial.shader != sweShader)
                    {
                        rig.fluxController.fluxSimMaterial.shader = sweShader;
                        EditorUtility.SetDirty(rig.fluxController.fluxSimMaterial);
                    }
                });
            }

            if (rig.steamRenderer != null)
            {
                bool targetSteam = forceSteamState.HasValue ? forceSteamState.Value : defaultSteam;
                Undo.RecordObject(rig.steamRenderer.gameObject, "Toggle Steam on Preset");
                rig.steamRenderer.gameObject.SetActive(targetSteam);
            }

            EditorUtility.SetDirty(waterMat);
            if (underMat != null) EditorUtility.SetDirty(underMat);
            VRCWaterCoastlineBaker.SyncCoastalWetSandFromSurface(rig.root != null ? rig.root.transform : null, waterMat);
            SyncEnvironmentWetSurfacesFromOcean(rig, waterMat);
            if (rig.waterZone != null)
            {
                VRCWaterAssetLibrary.SyncUdonProxyToBacking(rig.waterZone);
            }
            if (rig.spatialAudio != null && !EditorApplication.isPlaying)
            {
                Undo.RecordObject(rig.spatialAudio, "Apply Spatial Water Audio Preset");
                rig.spatialAudio.oceanController = rig.oceanController;
                VRCWaterAudioLibrary.ApplyPresetAudioProfile(rig.spatialAudio, rig.fluxController, preset);
                EditorUtility.SetDirty(rig.spatialAudio);
                VRCWaterAssetLibrary.SyncUdonProxyToBacking(rig.spatialAudio);
            }
            SceneView.RepaintAll();
        }

        private static void EnsureOceanControllerOnRig(DiscoveredWaterRig rig)
        {
            if (rig == null || rig.root == null || rig.waterRenderer == null) return;
            if (!VRCWaterAssetLibrary.EnsureUdonSharpProgramAssets(true)) return;
            Shader oceanFftShader = Shader.Find(VRCWaterAssetLibrary.OceanFftShaderName);
            if (oceanFftShader == null) return;

            string matPath = AssetDatabase.GetAssetPath(rig.waterRenderer.sharedMaterial).Replace("\\", "/");
            string folder = !string.IsNullOrEmpty(matPath) ? Path.GetDirectoryName(matPath).Replace("\\", "/") : "";
            if (string.IsNullOrEmpty(folder) || folder.StartsWith("Packages/"))
            {
                folder = VRCWaterAssetLibrary.MakeUniqueInstanceFolder(rig.displayName + "_OceanFFT");
            }
            string texDir = folder.EndsWith("/Materials")
                ? (folder.Substring(0, folder.Length - "/Materials".Length) + "/Textures")
                : (folder + "/Textures");
            VRCWaterAssetLibrary.EnsureFolderPath(texDir);

            string fftMatPath = folder + "/M_OceanFFT.mat";
            Material fftMat = AssetDatabase.LoadAssetAtPath<Material>(fftMatPath);
            if (fftMat == null)
            {
                fftMat = new Material(oceanFftShader);
                AssetDatabase.CreateAsset(fftMat, fftMatPath);
            }

            GameObject oceanCtrlGO = new GameObject("OceanFFTController");
            Undo.RegisterCreatedObjectUndo(oceanCtrlGO, "Provision OceanFFTController");
            oceanCtrlGO.transform.SetParent(rig.root.transform, false);
            VRCWaterOceanFFTController oceanCtrl = UdonSharpUndo.AddComponent<VRCWaterOceanFFTController>(oceanCtrlGO);
            oceanCtrl.oceanFftMaterial = fftMat;
            int initFftRes = (rig.waterRenderer.sharedMaterial != null
                && rig.waterRenderer.sharedMaterial.HasProperty("_QualityTier")
                && rig.waterRenderer.sharedMaterial.GetFloat("_QualityTier") < 0.5f) ? 256 : 512;
            VRCWaterAssetLibrary.EnsureDualCascadeOceanFFTAssets(oceanCtrl, texDir, initFftRes);
            oceanCtrl.oceanSurfaceTransform = rig.waterRenderer.transform;
            oceanCtrl.oceanSurfaceMaterial = rig.waterRenderer.sharedMaterial;
            if (rig.underwaterRenderer != null)
            {
                oceanCtrl.oceanUnderwaterVolumeTransform = rig.underwaterRenderer.transform;
                oceanCtrl.oceanUnderwaterMaterial = rig.underwaterRenderer.sharedMaterial;
            }
            oceanCtrl.waterZone = rig.waterZone;
            oceanCtrl.followCameraXZ = false; // Finite existing mesh stays anchored in place
            oceanCtrl.gridSnapStep = 0.12f;
            oceanCtrl.patchSize = 46.0f;
            oceanCtrl.macroPatchSize = 237.0f;
            oceanCtrl.detailPatchSize = 9.3f;
            oceanCtrl.detailSplitWavelength = 4.2f;
            oceanCtrl.oceanDepth = 80.0f;
            oceanCtrl.swellCoherence = 0.38f;
            oceanCtrl.suppression = 0.018f;
            oceanCtrl.autoUpdate = true;
            VRCWaterAssetLibrary.SyncUdonProxyToBacking(oceanCtrl);
            rig.oceanController = oceanCtrl;
        }

        /// <summary>
        /// Resizes Cascade B (Wind Chop) pre-allocated FFT RenderTextures & Twiddle LUT (128 / 256 / 512 / 1024)
        /// while ensuring Cascade A (Macro Swell 128x128) is provisioned, then warms up Edit-Mode preview!
        /// </summary>
        public static void ChangeOceanFFTResolution(VRCWaterOceanFFTController ctrl, int newChopResolution)
        {
            if (ctrl == null || EditorApplication.isPlaying) return;
            int safeRes = (newChopResolution >= 1024) ? 1024 : ((newChopResolution >= 512) ? 512 : ((newChopResolution <= 128) ? 128 : 256));
            string rtPath = (ctrl.rtH0 != null) ? AssetDatabase.GetAssetPath(ctrl.rtH0).Replace("\\", "/") : "";
            string texDir = !string.IsNullOrEmpty(rtPath) ? Path.GetDirectoryName(rtPath).Replace("\\", "/") : "";
            if (string.IsNullOrEmpty(texDir) || texDir.StartsWith("Packages/"))
            {
                texDir = VRCWaterAssetLibrary.MakeUniqueInstanceFolder("OceanFFT_" + safeRes) + "/Textures";
            }
            Undo.RecordObject(ctrl, "Change Ocean FFT Resolution");
            VRCWaterAssetLibrary.EnsureDualCascadeOceanFFTAssets(ctrl, texDir, safeRes);
            AssetDatabase.SaveAssets();
            VRCWaterAssetLibrary.WarmupOceanFFTPreview(ctrl, 6);
            VRCWaterControlWindow.InvalidateEditOceanPreview();
            SceneView.RepaintAll();
        }

        // The water material GUID persists when a scene is renamed or a rig is reparented.
        // Untagged legacy surfaces can be assigned explicitly with the existing Wet Surface tool.
        private static string WaterOwner(Material water)
        {
            return water == null ? "" : AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(water));
        }

        internal static bool OwnsWetMaterial(Material wet, Material water)
        {
            if (wet == null || wet.shader == null || wet.shader.name != "VRCWater/EnvironmentWetSurface") return false;
            string owner = wet.GetTag("VRCWaterOwner", false, "");
            return !string.IsNullOrEmpty(owner) && owner == WaterOwner(water);
        }

        public static void SyncEnvironmentWetSurfacesFromOcean(DiscoveredWaterRig rig, Material waterMat)
        {
            if (waterMat == null) return;
            bool isOcean = waterMat.HasProperty("_UseOceanMode") && waterMat.GetFloat("_UseOceanMode") > 0.5f;
            float swA = (isOcean && waterMat.HasProperty("_OceanSwellAmplitude")) ? waterMat.GetFloat("_OceanSwellAmplitude") : 0.0f;
            float swL = waterMat.HasProperty("_OceanSwellLength") ? waterMat.GetFloat("_OceanSwellLength") : 36.0f;
            float swSpd = waterMat.HasProperty("_OceanSwellSpeed") ? waterMat.GetFloat("_OceanSwellSpeed") : 1.0f;
            float windDeg = waterMat.HasProperty("_OceanWindDirection") ? waterMat.GetFloat("_OceanWindDirection") : 222.0f;
            float surfInt = waterMat.HasProperty("_OceanSurfIntensity") ? waterMat.GetFloat("_OceanSurfIntensity") : 1.15f;
            float swash = waterMat.HasProperty("_OceanSwashRunup") ? waterMat.GetFloat("_OceanSwashRunup") : 4.6f;

            var seen = new HashSet<Material>();
            MeshRenderer[] renderers = Object.FindObjectsOfType<MeshRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                MeshRenderer mr = renderers[i];
                if (mr == null) continue;
                Material[] mats = mr.sharedMaterials;
                if (mats == null) continue;
                for (int j = 0; j < mats.Length; j++)
                {
                    Material m = mats[j];
                    if (!OwnsWetMaterial(m, waterMat) || !seen.Add(m)) continue;
                    Undo.RecordObject(m, "Sync EnvironmentWetSurface From Ocean");
                    if (m.HasProperty("_OceanWetSwellAmplitude")) m.SetFloat("_OceanWetSwellAmplitude", swA);
                    if (m.HasProperty("_OceanWetSwellLength")) m.SetFloat("_OceanWetSwellLength", swL);
                    if (m.HasProperty("_OceanWetSwellSpeed")) m.SetFloat("_OceanWetSwellSpeed", swSpd);
                    if (m.HasProperty("_OceanWetWindDirection")) m.SetFloat("_OceanWetWindDirection", windDeg);
                    if (m.HasProperty("_OceanSurfIntensity")) m.SetFloat("_OceanSurfIntensity", surfInt);
                    if (m.HasProperty("_OceanSwashRunup")) m.SetFloat("_OceanSwashRunup", swash);
                    EditorUtility.SetDirty(m);
                }
            }
        }

        public static void SyncUnderwaterMaterialFromSurface(Material waterMat, Material underMat, bool? forceOceanMode = null)
        {
            if (waterMat == null || underMat == null) return;

            VRCWaterLakeDepth.Sync(waterMat, underMat);

            bool isOcean = forceOceanMode.HasValue
                ? forceOceanMode.Value
                : (waterMat.HasProperty("_UseOceanMode") && waterMat.GetFloat("_UseOceanMode") > 0.5f);

            if (waterMat.HasProperty("_NightAmbientFloor") && underMat.HasProperty("_NightAmbientFloor"))
                underMat.SetFloat("_NightAmbientFloor", waterMat.GetFloat("_NightAmbientFloor"));
            if (waterMat.HasProperty("_SwellAmplitude") && underMat.HasProperty("_SwellAmplitude"))
                underMat.SetFloat("_SwellAmplitude", waterMat.GetFloat("_SwellAmplitude"));
            if (waterMat.HasProperty("_SwellScale") && underMat.HasProperty("_SwellScale"))
                underMat.SetFloat("_SwellScale", waterMat.GetFloat("_SwellScale"));
            if (waterMat.HasProperty("_SwellSpeed") && underMat.HasProperty("_SwellSpeed"))
                underMat.SetFloat("_SwellSpeed", waterMat.GetFloat("_SwellSpeed"));
            if (waterMat.HasProperty("_MicroVertexAmplitude") && underMat.HasProperty("_MicroVertexAmplitude"))
                underMat.SetFloat("_MicroVertexAmplitude", waterMat.GetFloat("_MicroVertexAmplitude"));
            if (waterMat.HasProperty("_MicroRippleScale") && underMat.HasProperty("_MicroRippleScale"))
                underMat.SetFloat("_MicroRippleScale", waterMat.GetFloat("_MicroRippleScale"));
            if (waterMat.HasProperty("_MicroRippleSpeed") && underMat.HasProperty("_MicroRippleSpeed"))
                underMat.SetFloat("_MicroRippleSpeed", waterMat.GetFloat("_MicroRippleSpeed"));
            if (waterMat.HasProperty("_WaveTimeScale") && underMat.HasProperty("_WaveTimeScale"))
                underMat.SetFloat("_WaveTimeScale", waterMat.GetFloat("_WaveTimeScale"));

            if (waterMat.HasProperty("_UseInteractiveRipples") && underMat.HasProperty("_UseInteractiveRipples"))
            {
                bool useRipples = waterMat.GetFloat("_UseInteractiveRipples") > 0.5f;
                underMat.SetFloat("_UseInteractiveRipples", useRipples ? 1.0f : 0.0f);
                if (useRipples) underMat.EnableKeyword("_USE_INTERACTIVE_RIPPLES");
                else underMat.DisableKeyword("_USE_INTERACTIVE_RIPPLES");
            }
            if (waterMat.HasProperty("_RippleVertexHeight") && underMat.HasProperty("_RippleVertexHeight"))
                underMat.SetFloat("_RippleVertexHeight", waterMat.GetFloat("_RippleVertexHeight"));
            if (waterMat.HasProperty("_RippleNormalStrength") && underMat.HasProperty("_RippleNormalStrength"))
                underMat.SetFloat("_RippleNormalStrength", waterMat.GetFloat("_RippleNormalStrength"));
            if (waterMat.HasProperty("_InteractChoppiness") && underMat.HasProperty("_InteractChoppiness"))
                underMat.SetFloat("_InteractChoppiness", waterMat.GetFloat("_InteractChoppiness"));

            if (waterMat.HasProperty("_UseCaustics") && underMat.HasProperty("_UseCaustics"))
            {
                bool useC = waterMat.GetFloat("_UseCaustics") > 0.5f;
                underMat.SetFloat("_UseCaustics", useC ? 1.0f : 0.0f);
                if (useC) underMat.EnableKeyword("_USE_CAUSTICS");
                else underMat.DisableKeyword("_USE_CAUSTICS");
            }
            if (waterMat.HasProperty("_UseCausticsTexture") && underMat.HasProperty("_UseCausticsTexture"))
            {
                bool useCTex = waterMat.GetFloat("_UseCausticsTexture") > 0.5f;
                underMat.SetFloat("_UseCausticsTexture", useCTex ? 1.0f : 0.0f);
                if (useCTex) underMat.EnableKeyword("_USE_CAUSTICS_TEXTURE");
                else underMat.DisableKeyword("_USE_CAUSTICS_TEXTURE");
            }
            if (waterMat.HasProperty("_CausticsTex") && underMat.HasProperty("_CausticsTex"))
                underMat.SetTexture("_CausticsTex", waterMat.GetTexture("_CausticsTex"));
            if (waterMat.HasProperty("_CausticsTint") && underMat.HasProperty("_CausticsTint"))
                underMat.SetColor("_CausticsTint", waterMat.GetColor("_CausticsTint"));
            if (waterMat.HasProperty("_CausticsConservation") && underMat.HasProperty("_CausticsConservation"))
                underMat.SetFloat("_CausticsConservation", waterMat.GetFloat("_CausticsConservation"));
            if (waterMat.HasProperty("_CausticsIntensity") && underMat.HasProperty("_CausticsIntensity"))
                underMat.SetFloat("_CausticsIntensity", waterMat.GetFloat("_CausticsIntensity") * 0.92f);
            if (waterMat.HasProperty("_CausticsScale") && underMat.HasProperty("_CausticsScale"))
                underMat.SetFloat("_CausticsScale", waterMat.GetFloat("_CausticsScale"));
            if (waterMat.HasProperty("_CausticsSpeed") && underMat.HasProperty("_CausticsSpeed"))
                underMat.SetFloat("_CausticsSpeed", waterMat.GetFloat("_CausticsSpeed"));
            if (waterMat.HasProperty("_CausticsSharpness") && underMat.HasProperty("_CausticsSharpness"))
                underMat.SetFloat("_CausticsSharpness", waterMat.GetFloat("_CausticsSharpness"));
            if (waterMat.HasProperty("_CausticsChromaticSplit") && underMat.HasProperty("_CausticsChromaticSplit"))
                underMat.SetFloat("_CausticsChromaticSplit", waterMat.GetFloat("_CausticsChromaticSplit"));
            if (waterMat.HasProperty("_CausticsShallowFade") && underMat.HasProperty("_CausticsShallowFade"))
                underMat.SetFloat("_CausticsShallowFade", waterMat.GetFloat("_CausticsShallowFade"));
            if (waterMat.HasProperty("_CausticsDepthFade") && underMat.HasProperty("_CausticsDepthFade"))
                underMat.SetFloat("_CausticsDepthFade", waterMat.GetFloat("_CausticsDepthFade"));
            if (waterMat.HasProperty("_CausticsShadowGate") && underMat.HasProperty("_CausticsShadowGate"))
                underMat.SetFloat("_CausticsShadowGate", waterMat.GetFloat("_CausticsShadowGate"));
            if (waterMat.HasProperty("_CausticsRippleDistort") && underMat.HasProperty("_CausticsRippleDistort"))
                underMat.SetFloat("_CausticsRippleDistort", waterMat.GetFloat("_CausticsRippleDistort"));
            if (waterMat.HasProperty("_CausticsRippleFocus") && underMat.HasProperty("_CausticsRippleFocus"))
                underMat.SetFloat("_CausticsRippleFocus", waterMat.GetFloat("_CausticsRippleFocus"));
            if (waterMat.HasProperty("_GodRaysScale") && underMat.HasProperty("_GodRaysScale"))
                underMat.SetFloat("_GodRaysScale", waterMat.GetFloat("_GodRaysScale"));

            if (underMat.HasProperty("_UseOceanMode"))
            {
                underMat.SetFloat("_UseOceanMode", isOcean ? 1.0f : 0.0f);
                if (isOcean) underMat.EnableKeyword("_USE_OCEAN_MODE");
                else underMat.DisableKeyword("_USE_OCEAN_MODE");
            }
            if (waterMat.HasProperty("_OceanPatchSize") && underMat.HasProperty("_OceanPatchSize"))
                underMat.SetFloat("_OceanPatchSize", waterMat.GetFloat("_OceanPatchSize"));
            if (waterMat.HasProperty("_OceanMacroPatchSize") && underMat.HasProperty("_OceanMacroPatchSize"))
                underMat.SetFloat("_OceanMacroPatchSize", waterMat.GetFloat("_OceanMacroPatchSize"));
            if (waterMat.HasProperty("_OceanDetailPatchRatio") && underMat.HasProperty("_OceanDetailPatchRatio"))
                underMat.SetFloat("_OceanDetailPatchRatio", waterMat.GetFloat("_OceanDetailPatchRatio"));
            if (waterMat.HasProperty("_OceanFFTBlend") && underMat.HasProperty("_OceanFFTBlend"))
                underMat.SetFloat("_OceanFFTBlend", waterMat.GetFloat("_OceanFFTBlend"));
            if (waterMat.HasProperty("_OceanSwellAmplitude") && underMat.HasProperty("_OceanSwellAmplitude"))
                underMat.SetFloat("_OceanSwellAmplitude", waterMat.GetFloat("_OceanSwellAmplitude"));
            if (waterMat.HasProperty("_OceanSwellLength") && underMat.HasProperty("_OceanSwellLength"))
                underMat.SetFloat("_OceanSwellLength", waterMat.GetFloat("_OceanSwellLength"));
            if (waterMat.HasProperty("_OceanSwellSteepness") && underMat.HasProperty("_OceanSwellSteepness"))
                underMat.SetFloat("_OceanSwellSteepness", waterMat.GetFloat("_OceanSwellSteepness"));
            if (waterMat.HasProperty("_OceanSwellSpeed") && underMat.HasProperty("_OceanSwellSpeed"))
                underMat.SetFloat("_OceanSwellSpeed", waterMat.GetFloat("_OceanSwellSpeed"));
            if (waterMat.HasProperty("_OceanWaveLayers") && underMat.HasProperty("_OceanWaveLayers"))
                underMat.SetFloat("_OceanWaveLayers", waterMat.GetFloat("_OceanWaveLayers"));
            if (waterMat.HasProperty("_OceanCrestSharpness") && underMat.HasProperty("_OceanCrestSharpness"))
                underMat.SetFloat("_OceanCrestSharpness", waterMat.GetFloat("_OceanCrestSharpness"));
            if (waterMat.HasProperty("_OceanWindDirection") && underMat.HasProperty("_OceanWindDirection"))
                underMat.SetFloat("_OceanWindDirection", waterMat.GetFloat("_OceanWindDirection"));
            if (waterMat.HasProperty("_OceanSurfIntensity") && underMat.HasProperty("_OceanSurfIntensity"))
                underMat.SetFloat("_OceanSurfIntensity", waterMat.GetFloat("_OceanSurfIntensity"));
            if (waterMat.HasProperty("_OceanSurfWidth") && underMat.HasProperty("_OceanSurfWidth"))
                underMat.SetFloat("_OceanSurfWidth", waterMat.GetFloat("_OceanSurfWidth"));
            if (waterMat.HasProperty("_OceanSurfTroughDepth") && underMat.HasProperty("_OceanSurfTroughDepth"))
                underMat.SetFloat("_OceanSurfTroughDepth", waterMat.GetFloat("_OceanSurfTroughDepth"));
            if (waterMat.HasProperty("_OceanSwashRunup") && underMat.HasProperty("_OceanSwashRunup"))
                underMat.SetFloat("_OceanSwashRunup", waterMat.GetFloat("_OceanSwashRunup"));
            if (waterMat.HasProperty("_OceanHorizonFadeDist") && underMat.HasProperty("_OceanHorizonFadeDist"))
                underMat.SetFloat("_OceanHorizonFadeDist", waterMat.GetFloat("_OceanHorizonFadeDist"));
            if (waterMat.HasProperty("_OceanCoastSDFTex") && underMat.HasProperty("_OceanCoastSDFTex"))
                underMat.SetTexture("_OceanCoastSDFTex", waterMat.GetTexture("_OceanCoastSDFTex"));
            if (waterMat.HasProperty("_OceanCoastBounds") && underMat.HasProperty("_OceanCoastBounds"))
                underMat.SetVector("_OceanCoastBounds", waterMat.GetVector("_OceanCoastBounds"));
            if (waterMat.HasProperty("_UnderwaterDustIntensity") && underMat.HasProperty("_UnderwaterDustIntensity"))
                underMat.SetFloat("_UnderwaterDustIntensity", waterMat.GetFloat("_UnderwaterDustIntensity"));
            if (waterMat.HasProperty("_UnderwaterDustScale") && underMat.HasProperty("_UnderwaterDustScale"))
                underMat.SetFloat("_UnderwaterDustScale", waterMat.GetFloat("_UnderwaterDustScale"));
        }

        private static void ApplyUnderwaterOptics(
            Material underMat,
            Color absCol, float absDens, Color scatCol, float scatInt, float godRays)
        {
            if (underMat != null)
            {
                underMat.SetColor("_UnderwaterAbsorptionColor", absCol);
                underMat.SetFloat("_UnderwaterAbsorptionDensity", absDens);
                underMat.SetColor("_UnderwaterScatterColor", scatCol);
                underMat.SetFloat("_UnderwaterScatterIntensity", scatInt);
                underMat.SetFloat("_GodRaysIntensity", godRays);
            }
        }

        public static void SyncRigBoundsFromSurface(DiscoveredWaterRig rig, float overrideDepth = -1f)
        {
            if (rig == null || !rig.IsValid) return;

            Bounds b = rig.waterRenderer.bounds;
            float waterY = b.center.y;
            float rawSizeX = Mathf.Max(0.5f, b.size.x);
            float rawSizeZ = Mathf.Max(0.5f, b.size.z);
            bool isInfiniteOcean = (rig.oceanController != null && rig.oceanController.followCameraXZ)
                                || (rig.waterZone != null && rig.waterZone.waterMode == 3 && Mathf.Max(rawSizeX, rawSizeZ) > 1000.0f);
            float sizeX = isInfiniteOcean ? Mathf.Min(rawSizeX, 640.0f) : rawSizeX;
            float sizeZ = isInfiniteOcean ? Mathf.Min(rawSizeZ, 640.0f) : rawSizeZ;
            float depth = overrideDepth > 0.1f ? overrideDepth
                        : (rig.waterZone != null && rig.waterZone.volumeBounds != null ? Mathf.Max(0.4f, rig.waterZone.volumeBounds.size.y - 0.30f) : (isInfiniteOcean ? 24.0f : 2.0f));

            Vector4 tightBounds = new Vector4(b.center.x - sizeX * 0.5f, b.center.z - sizeZ * 0.5f, b.center.x + sizeX * 0.5f, b.center.z + sizeZ * 0.5f);
            Vector4 padBounds = new Vector4(tightBounds.x - 0.18f, tightBounds.y - 0.18f, tightBounds.z + 0.18f, tightBounds.w + 0.18f);
            Material waterMat = rig.waterRenderer.sharedMaterial;

            if (rig.waterZone != null)
            {
                bool syncZone = EditorApplication.isPlaying && UdonSharpEditorUtility.GetBackingUdonBehaviour(rig.waterZone) != null;
                if (syncZone) UdonSharpEditorUtility.CopyUdonToProxy(rig.waterZone, ProxySerializationPolicy.All);

                Undo.RecordObject(rig.waterZone, "Sync WaterZone");
                rig.waterZone.defaultWaterLevel = waterY;
                rig.waterZone.surfaceTransform = rig.waterRenderer.transform;
                float tScale = waterMat.HasProperty("_WaveTimeScale") ? waterMat.GetFloat("_WaveTimeScale") : 1.0f;
                rig.waterZone.waveTimeScale = tScale > 1e-4f ? tScale : 1f;
                if (waterMat.HasProperty("_SwellAmplitude")) rig.waterZone.swellAmplitude = waterMat.GetFloat("_SwellAmplitude");
                if (waterMat.HasProperty("_SwellScale")) rig.waterZone.swellScale = waterMat.GetFloat("_SwellScale");
                if (waterMat.HasProperty("_SwellSpeed")) rig.waterZone.swellSpeed = tScale > 1e-4f ? waterMat.GetFloat("_SwellSpeed") : 0f;
                if (waterMat.HasProperty("_MicroVertexAmplitude")) rig.waterZone.microWaveAmplitude = waterMat.GetFloat("_MicroVertexAmplitude");
                if (waterMat.HasProperty("_MicroRippleScale")) rig.waterZone.microRippleScale = waterMat.GetFloat("_MicroRippleScale");
                if (waterMat.HasProperty("_MicroRippleSpeed")) rig.waterZone.microRippleSpeed = tScale > 1e-4f ? waterMat.GetFloat("_MicroRippleSpeed") : 0f;
                if (waterMat.HasProperty("_OceanSwellAmplitude")) rig.waterZone.oceanSwellAmplitude = waterMat.GetFloat("_OceanSwellAmplitude");
                if (waterMat.HasProperty("_OceanSwellLength")) rig.waterZone.oceanSwellLength = waterMat.GetFloat("_OceanSwellLength");
                if (waterMat.HasProperty("_OceanSwellSteepness")) rig.waterZone.oceanSwellSteepness = waterMat.GetFloat("_OceanSwellSteepness");
                if (waterMat.HasProperty("_OceanSwellSpeed")) rig.waterZone.oceanSwellSpeed = waterMat.GetFloat("_OceanSwellSpeed");
                if (waterMat.HasProperty("_OceanWaveLayers"))
                {
                    float wl = waterMat.GetFloat("_OceanWaveLayers");
                    rig.waterZone.oceanWaveLayers = (wl >= 1.5f) ? Mathf.Clamp(Mathf.RoundToInt(wl), 2, 16) : 12;
                }
                if (waterMat.HasProperty("_OceanCrestSharpness")) rig.waterZone.oceanCrestSharpness = waterMat.GetFloat("_OceanCrestSharpness");
                if (waterMat.HasProperty("_OceanWindDirection")) rig.waterZone.oceanWindDirection = waterMat.GetFloat("_OceanWindDirection");

                if (rig.waterZone.volumeBounds != null)
                {
                    Undo.RecordObject(rig.waterZone.volumeBounds.transform, "Sync WaterZone Bounds");
                    Undo.RecordObject(rig.waterZone.volumeBounds, "Sync WaterZone Box");
                    rig.waterZone.volumeBounds.transform.position = new Vector3(b.center.x, waterY - depth * 0.5f + 0.15f, b.center.z);
                    rig.waterZone.volumeBounds.center = Vector3.zero;
                    rig.waterZone.volumeBounds.size = new Vector3(sizeX, depth + 0.30f, sizeZ);
                }
                VRCWaterAssetLibrary.SyncUdonProxyToBacking(rig.waterZone);
            }

            if (rig.fluxController != null)
            {
                bool syncFlux = EditorApplication.isPlaying && UdonSharpEditorUtility.GetBackingUdonBehaviour(rig.fluxController) != null;
                if (syncFlux) UdonSharpEditorUtility.CopyUdonToProxy(rig.fluxController, ProxySerializationPolicy.All);

                Undo.RecordObject(rig.fluxController, "Sync FluxController");
                rig.fluxController.waterSurfaceY = waterY;
                rig.fluxController.waterSurfaceTransform = rig.waterRenderer.transform;
                rig.fluxController.underwaterMaterial = rig.underwaterRenderer != null
                    ? rig.underwaterRenderer.sharedMaterial : null;
                bool isLargeBody = Mathf.Max(sizeX, sizeZ) > 20.0f;
                if (!rig.fluxController.enableDualLayerNested && !isLargeBody)
                {
                    rig.fluxController.windowSize = Mathf.Clamp(Mathf.Max(sizeX, sizeZ) + 3.0f, 6.0f, 20.0f);
                    rig.fluxController.lockToPoolCenter = true;
                }
                else
                {
                    rig.fluxController.lockToPoolCenter = false;
                    if (rig.fluxController.windowSize <= 0.1f)
                    {
                        rig.fluxController.windowSize = rig.fluxController.enableDualLayerNested ? 10.0f : 16.0f;
                    }
                }
                if (rig.fluxController.fluxSimMaterial != null)
                {
                    Undo.RecordObject(rig.fluxController.fluxSimMaterial, "Sync FluxSim Bounds");
                    rig.fluxController.fluxSimMaterial.SetVector("_PoolBounds", tightBounds);
                    if (rig.fluxController.usePoolHugoEliasMode)
                    {
                        float camSpan = Mathf.Max(rig.fluxController.windowSize, 2.0f);
                        Vector4 camArea = new Vector4(b.center.x, b.center.z, camSpan, 1.0f / camSpan);
                        rig.fluxController.fluxSimMaterial.SetVector("_CamArea", camArea);
                        rig.fluxController.fluxSimMaterial.SetVector("_FluxArea", camArea);
                    }
                    EditorUtility.SetDirty(rig.fluxController.fluxSimMaterial);
                }
                if (rig.fluxController.usePoolHugoEliasMode && rig.fluxController.contactSilhouetteCamera != null)
                {
                    Camera cam = rig.fluxController.contactSilhouetteCamera;
                    Undo.RecordObject(cam.transform, "Sync Pool Silhouette Cam Transform");
                    Undo.RecordObject(cam, "Sync Pool Silhouette Cam Ortho");
                    float camSpan = Mathf.Max(rig.fluxController.windowSize, 2.0f);
                    float camY = waterY - 2.60f;
                    cam.transform.position = new Vector3(b.center.x, camY, b.center.z);
                    cam.transform.rotation = Quaternion.Euler(-90.0f, 0.0f, 0.0f);
                    cam.orthographic = true;
                    cam.orthographicSize = camSpan * 0.5f;
                    cam.nearClipPlane = 0.05f;
                    cam.farClipPlane = 2.60f;
                    cam.depthTextureMode = DepthTextureMode.Depth;
                    if (cam.transform.childCount > 0)
                    {
                        Transform dq = cam.transform.GetChild(0);
                        if (dq != null)
                        {
                            dq.localPosition = new Vector3(0.0f, 0.0f, 0.10f);
                            dq.localRotation = Quaternion.identity;
                            dq.localScale = new Vector3(camSpan + 0.5f, camSpan + 0.5f, 1.0f);
                            MeshRenderer dqMr = dq.GetComponent<MeshRenderer>();
                            if (dqMr != null && dqMr.sharedMaterial != null)
                            {
                                dqMr.sharedMaterial.SetVector("_FallbackCamPos", new Vector4(b.center.x, camY, b.center.z, camSpan));
                                EditorUtility.SetDirty(dqMr.sharedMaterial);
                            }
                        }
                    }
                    EditorUtility.SetDirty(cam);
                }
                if (rig.fluxController.outerFluxSimMaterial != null)
                {
                    Undo.RecordObject(rig.fluxController.outerFluxSimMaterial, "Sync Outer FluxSim Bounds");
                    rig.fluxController.outerFluxSimMaterial.SetVector("_PoolBounds", tightBounds);
                    EditorUtility.SetDirty(rig.fluxController.outerFluxSimMaterial);
                }
                VRCWaterAssetLibrary.SyncUdonProxyToBacking(rig.fluxController);
            }

            if (rig.underwaterRenderer != null)
            {
                Undo.RecordObject(rig.underwaterRenderer.transform, "Sync Underwater Bounds");
                float uBot = waterY - (isInfiniteOcean ? Mathf.Max(depth, 68.0f) : depth) - 0.5f;
                float uTop = waterY + (isInfiniteOcean ? 12.0f : 5.5f);
                float uScaleX = isInfiniteOcean ? 2400.0f : (sizeX + 12.0f);
                float uScaleZ = isInfiniteOcean ? 2400.0f : (sizeZ + 12.0f);
                rig.underwaterRenderer.transform.position = new Vector3(b.center.x, 0.5f * (uTop + uBot), b.center.z);
                rig.underwaterRenderer.transform.localScale = new Vector3(uScaleX, uTop - uBot, uScaleZ);
                Material underMat = rig.underwaterRenderer.sharedMaterial;
                if (underMat != null)
                {
                    Undo.RecordObject(underMat, "Sync Underwater Material");
                    underMat.SetFloat("_WaterLevel", waterY);
                    underMat.SetVector("_PoolBounds", isInfiniteOcean ? Vector4.zero : padBounds);
                    SyncUnderwaterMaterialFromSurface(waterMat, underMat);
                    EditorUtility.SetDirty(underMat);
                }
            }

            if (rig.steamRenderer != null)
            {
                Material steamMat = rig.steamRenderer.sharedMaterial;
                float steamH = (steamMat != null && steamMat.HasProperty("_SteamHeight")) ? steamMat.GetFloat("_SteamHeight") : 2.35f;
                float edgeSpill = (steamMat != null && steamMat.HasProperty("_EdgeSpill")) ? steamMat.GetFloat("_EdgeSpill") : 0.55f;
                float pad = edgeSpill + 0.45f;
                float boxH = steamH + 0.20f;

                Undo.RecordObject(rig.steamRenderer.transform, "Sync Steam Bounds");
                rig.steamRenderer.transform.position = new Vector3(b.center.x, waterY + boxH * 0.5f - 0.08f, b.center.z);
                rig.steamRenderer.transform.localScale = new Vector3(sizeX + pad * 2f, boxH, sizeZ + pad * 2f);
                if (steamMat != null)
                {
                    Undo.RecordObject(steamMat, "Sync Steam Material");
                    steamMat.SetFloat("_WaterLevel", waterY);
                    steamMat.SetVector("_PoolBounds", padBounds);
                    EditorUtility.SetDirty(steamMat);
                }
            }

            SceneView.RepaintAll();
        }

        public static int EnchantSelectedPropsBuoyancy(GameObject[] targets, DiscoveredWaterRig rig, float objectDensity, bool addVrcPickup)
        {
            if (targets == null || targets.Length == 0 || rig == null || rig.waterZone == null) return 0;
            if (!VRCWaterAssetLibrary.EnsureUdonSharpProgramAssets(true)) return 0;

            int count = 0;
            List<Rigidbody> existingProps = new List<Rigidbody>();
            List<float> existingRadii = new List<float>();
            if (rig.fluxController != null && rig.fluxController.trackedProps != null)
            {
                for (int i = 0; i < rig.fluxController.trackedProps.Length; i++)
                {
                    if (rig.fluxController.trackedProps[i] == null) continue;
                    existingProps.Add(rig.fluxController.trackedProps[i]);
                    float r = (rig.fluxController.trackedPropRadii != null && i < rig.fluxController.trackedPropRadii.Length)
                        ? rig.fluxController.trackedPropRadii[i] : 0.35f;
                    existingRadii.Add(r);
                }
            }

            for (int i = 0; i < targets.Length; i++)
            {
                GameObject go = targets[i];
                if (go == null || go == rig.root || (rig.waterRenderer != null && go == rig.waterRenderer.gameObject)) continue;

                Collider col = go.GetComponent<Collider>();
                if (col == null) col = Undo.AddComponent<BoxCollider>(go);

                Renderer rend = go.GetComponentInChildren<Renderer>();
                Bounds b = (rend != null) ? rend.bounds : col.bounds;
                float approxRadius = Mathf.Clamp(Mathf.Max(b.extents.x, b.extents.z), 0.16f, 0.85f);
                float vol = Mathf.Max(0.02f, b.size.x * b.size.y * b.size.z);

                Rigidbody rb = go.GetComponent<Rigidbody>();
                if (rb == null)
                {
                    rb = Undo.AddComponent<Rigidbody>(go);
                    rb.mass = Mathf.Clamp(vol * objectDensity * 0.15f, 1.5f, 60f);
                    rb.drag = 0.08f;
                    rb.angularDrag = 0.25f;
                }

                VRCWaterBuoyancy buoy = go.GetComponent<VRCWaterBuoyancy>();
                if (buoy == null) buoy = UdonSharpUndo.AddComponent<VRCWaterBuoyancy>(go);
                Undo.RecordObject(buoy, "Configure VRCWaterBuoyancy");
                buoy.waterZone = rig.waterZone;
                buoy.objectDensity = objectDensity;
                buoy.pontoonRadius = Mathf.Clamp(approxRadius * 0.55f, 0.12f, 0.45f);

                // Auto-create 4 corner pontoons if none assigned
                if (buoy.pontoons == null || buoy.pontoons.Length == 0)
                {
                    // Transform the local box itself. World AABB extents are not a direction.
                    Bounds source = rend != null ? rend.localBounds : b;
                    Matrix4x4 toBody = go.transform.worldToLocalMatrix * (rend != null ? rend.localToWorldMatrix : Matrix4x4.identity);
                    Vector3 center = toBody.MultiplyPoint3x4(source.center);
                    Vector3 localExt = Vector3.zero;
                    for (int axis = 0; axis < 3; axis++)
                    {
                        Vector3 edge = toBody.GetColumn(axis);
                        localExt += new Vector3(Mathf.Abs(edge.x), Mathf.Abs(edge.y), Mathf.Abs(edge.z)) * source.extents[axis];
                    }
                    float hx = Mathf.Max(0.08f, Mathf.Abs(localExt.x) * 0.72f);
                    float hz = Mathf.Max(0.08f, Mathf.Abs(localExt.z) * 0.72f);
                    float ly = -Mathf.Abs(localExt.y) * 0.35f;
                    Vector3[] offsets = new Vector3[]
                    {
                        new Vector3(-hx, ly, -hz), new Vector3(hx, ly, -hz),
                        new Vector3(-hx, ly,  hz), new Vector3(hx, ly,  hz)
                    };
                    Transform[] pts = new Transform[4];
                    for (int p = 0; p < 4; p++)
                    {
                        GameObject pGO = new GameObject("VRCWater_Pontoon_" + p);
                        Undo.RegisterCreatedObjectUndo(pGO, "Create Buoyancy Pontoon");
                        pGO.transform.SetParent(go.transform, false);
                        pGO.transform.localPosition = center + offsets[p];
                        pts[p] = pGO.transform;
                    }
                    buoy.pontoons = pts;
                }

                if (addVrcPickup)
                {
                    if (go.GetComponent<VRCPickup>() == null) Undo.AddComponent<VRCPickup>(go);
                    if (go.GetComponent<VRCObjectSync>() == null) Undo.AddComponent<VRCObjectSync>(go);
                }

                if (rig.fluxController != null && !existingProps.Contains(rb) && existingProps.Count < 3)
                {
                    existingProps.Add(rb);
                    existingRadii.Add(approxRadius);
                }

                VRCWaterAssetLibrary.SyncUdonProxyToBacking(buoy);
                EditorUtility.SetDirty(go);
                count++;
            }

            if (rig.fluxController != null && count > 0)
            {
                Undo.RecordObject(rig.fluxController, "Register Buoyant Props to Flux");
                rig.fluxController.trackedProps = existingProps.ToArray();
                rig.fluxController.trackedPropRadii = existingRadii.ToArray();
                VRCWaterAssetLibrary.SyncUdonProxyToBacking(rig.fluxController);
            }

            return count;
        }

        public static int EnchantSelectedWetSurfaces(GameObject[] targets, float waterLevel, DiscoveredWaterRig activeRig = null)
        {
            Shader wetShader = Shader.Find("VRCWater/EnvironmentWetSurface");
            if (wetShader == null || targets == null || targets.Length == 0) return 0;

            Material rigWaterMat = (activeRig != null && activeRig.waterRenderer != null) ? activeRig.waterRenderer.sharedMaterial : null;
            bool isOceanRig = (rigWaterMat != null && rigWaterMat.HasProperty("_UseOceanMode") && rigWaterMat.GetFloat("_UseOceanMode") > 0.5f)
                           || (activeRig != null && activeRig.waterZone != null && activeRig.waterZone.waterMode == 3);
            float oceanSwAmp = (isOceanRig && rigWaterMat != null && rigWaterMat.HasProperty("_OceanSwellAmplitude")) ? rigWaterMat.GetFloat("_OceanSwellAmplitude") : 0.0f;
            float oceanSwLen = (rigWaterMat != null && rigWaterMat.HasProperty("_OceanSwellLength")) ? rigWaterMat.GetFloat("_OceanSwellLength") : 34.0f;
            float oceanSwSpd = (rigWaterMat != null && rigWaterMat.HasProperty("_OceanSwellSpeed")) ? rigWaterMat.GetFloat("_OceanSwellSpeed") : 1.0f;
            float oceanWind  = (rigWaterMat != null && rigWaterMat.HasProperty("_OceanWindDirection")) ? rigWaterMat.GetFloat("_OceanWindDirection") : 222.0f;

            string folder = VRCWaterAssetLibrary.InstancesRoot + "/WetMaterials";
            VRCWaterAssetLibrary.EnsureFolderPath(folder);

            int count = 0;
            for (int i = 0; i < targets.Length; i++)
            {
                if (targets[i] == null) continue;
                MeshRenderer[] mrs = targets[i].GetComponentsInChildren<MeshRenderer>(true);
                for (int j = 0; j < mrs.Length; j++)
                {
                    MeshRenderer mr = mrs[j];
                    if (mr == null || mr.sharedMaterial == null) continue;
                    Material oldMat = mr.sharedMaterial;
                    if (oldMat.shader != null && oldMat.shader.name.StartsWith("VRCWater/"))
                    {
                        if (oldMat.shader == wetShader)
                        {
                            if (rigWaterMat != null && !OwnsWetMaterial(oldMat, rigWaterMat))
                            {
                                Undo.RecordObject(mr, "Assign Water Owner");
                                oldMat = new Material(oldMat);
                                AssetDatabase.CreateAsset(oldMat, AssetDatabase.GenerateUniqueAssetPath(folder + "/M_Wet_Assigned.mat"));
                                mr.sharedMaterial = oldMat;
                                oldMat.SetOverrideTag("VRCWaterOwner", WaterOwner(rigWaterMat));
                            }
                            Undo.RecordObject(oldMat, "Update Wet WaterLevel");
                            oldMat.SetFloat("_WaterLevel", waterLevel);
                            oldMat.SetFloat("_UseGlobalWaterLevel", 0.0f);
                            oldMat.SetFloat("_OceanWetSwellAmplitude", oceanSwAmp);
                            oldMat.SetFloat("_OceanWetSwellLength", oceanSwLen);
                            oldMat.SetFloat("_OceanWetSwellSpeed", oceanSwSpd);
                            oldMat.SetFloat("_OceanWetWindDirection", oceanWind);
                            EditorUtility.SetDirty(oldMat);
                            count++;
                        }
                        continue;
                    }

                    string matPath = AssetDatabase.GenerateUniqueAssetPath(
                        folder + "/M_Wet_" + VRCWaterAssetLibrary.SanitizeAssetName(oldMat.name) + ".mat");
                    Material wetMat = new Material(wetShader);
                    wetMat.SetOverrideTag("VRCWaterOwner", WaterOwner(rigWaterMat));
                    if (oldMat.HasProperty("_MainTex"))
                    {
                        wetMat.SetTexture("_MainTex", oldMat.GetTexture("_MainTex"));
                        wetMat.SetTextureScale("_MainTex", oldMat.GetTextureScale("_MainTex"));
                        wetMat.SetTextureOffset("_MainTex", oldMat.GetTextureOffset("_MainTex"));
                    }
                    if (oldMat.HasProperty("_Color")) wetMat.SetColor("_Color", oldMat.GetColor("_Color"));
                    if (oldMat.HasProperty("_BumpMap") && wetMat.HasProperty("_BumpMap")) wetMat.SetTexture("_BumpMap", oldMat.GetTexture("_BumpMap"));
                    if (oldMat.HasProperty("_BumpScale") && wetMat.HasProperty("_BumpScale")) wetMat.SetFloat("_BumpScale", oldMat.GetFloat("_BumpScale"));
                    if (oldMat.HasProperty("_Glossiness")) wetMat.SetFloat("_Glossiness", oldMat.GetFloat("_Glossiness"));
                    if (oldMat.HasProperty("_Metallic")) wetMat.SetFloat("_Metallic", oldMat.GetFloat("_Metallic"));

                    wetMat.SetFloat("_WaterLevel", waterLevel);
                    wetMat.SetFloat("_UseGlobalWaterLevel", 0.0f);
                    wetMat.SetFloat("_WetBandHeight", isOceanRig ? 0.65f : 0.16f);
                    wetMat.SetFloat("_WetDarkening", 0.56f);
                    wetMat.SetFloat("_WetSmoothness", 0.92f);
                    wetMat.SetFloat("_WetWaveBoost", 1.35f);
                    wetMat.SetFloat("_OceanWetSwellAmplitude", oceanSwAmp);
                    wetMat.SetFloat("_OceanWetSwellLength", oceanSwLen);
                    wetMat.SetFloat("_OceanWetSwellSpeed", oceanSwSpd);
                    wetMat.SetFloat("_OceanWetWindDirection", oceanWind);

                    AssetDatabase.CreateAsset(wetMat, matPath);
                    Undo.RecordObject(mr, "Upgrade to VRCWater WetSurface");
                    mr.sharedMaterial = wetMat;
                    count++;
                }
            }
            if (count > 0) AssetDatabase.SaveAssets();
            return count;
        }

        // ---- Scene Doctor ----
        public static SceneDoctorStatus EvaluateSceneDoctor(DiscoveredWaterRig activeRig)
        {
            SceneDoctorStatus st = new SceneDoctorStatus();
            st.isLinearColorSpace = (PlayerSettings.colorSpace == ColorSpace.Linear);
            st.isStereoSPI = (PlayerSettings.stereoRenderingPath == StereoRenderingPath.Instancing);
            st.udonAssetsReady = VRCWaterAssetLibrary.AreAllUdonSharpProgramAssetsReady();

            Light[] lights = Object.FindObjectsOfType<Light>(true);
            for (int i = 0; i < lights.Length; i++)
            {
                if (lights[i] != null && lights[i].isActiveAndEnabled
                    && lights[i].type == LightType.Directional
                    && lights[i].shadows != LightShadows.None
                    && lights[i].lightmapBakeType != LightmapBakeType.Baked)
                {
                    st.hasRealtimeShadowDirLight = true;
                    break;
                }
            }

            Camera mainCam = Camera.main;
            st.mainCamDepthEnabled = (mainCam != null) && ((mainCam.depthTextureMode & DepthTextureMode.Depth) != 0);

            ReflectionProbe[] probes = Object.FindObjectsOfType<ReflectionProbe>(true);
            st.hasReflectionProbe = (probes != null && probes.Length > 0);

            st.activeRigSynced = true;
            st.activeRigSyncNote = "已对齐";
            if (activeRig != null && activeRig.IsValid)
            {
                float wy = activeRig.waterRenderer.bounds.center.y;
                if (activeRig.underwaterRenderer != null && activeRig.underwaterRenderer.sharedMaterial != null)
                {
                    float uWy = activeRig.underwaterRenderer.sharedMaterial.GetFloat("_WaterLevel");
                    if (Mathf.Abs(uWy - wy) > 0.05f)
                    {
                        st.activeRigSynced = false;
                        st.activeRigSyncNote = "水下体积 _WaterLevel 与水面高度不一致";
                    }
                }
                if (activeRig.steamRenderer != null && activeRig.steamRenderer.sharedMaterial != null)
                {
                    float sWy = activeRig.steamRenderer.sharedMaterial.GetFloat("_WaterLevel");
                    if (Mathf.Abs(sWy - wy) > 0.05f)
                    {
                        st.activeRigSynced = false;
                        st.activeRigSyncNote = "3D 蒸汽体积 _WaterLevel 与水面高度不一致";
                    }
                }
                if (activeRig.waterZone != null && Mathf.Abs(activeRig.waterZone.defaultWaterLevel - wy) > 0.05f)
                {
                    st.activeRigSynced = false;
                    st.activeRigSyncNote = "VRCWaterZone 默认水位与水面高度不一致";
                }
                if (activeRig.fluxController != null && Mathf.Abs(activeRig.fluxController.waterSurfaceY - wy) > 0.05f)
                {
                    st.activeRigSynced = false;
                    st.activeRigSyncNote = "流体控制器 waterSurfaceY 与水面高度不一致";
                }
            }

            return st;
        }

        public static void FixSceneDepthSupport()
        {
            GameObject go = new GameObject("VRCWater_DepthEnablerLight");
            Undo.RegisterCreatedObjectUndo(go, "Create Zero-Cost Depth Enabler Light");
            go.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            Light l = go.AddComponent<Light>();
            l.type = LightType.Directional;
            l.lightmapBakeType = LightmapBakeType.Realtime;
            l.intensity = 0.0001f;
            l.shadows = LightShadows.Hard;
            l.shadowStrength = 0f;
            l.cullingMask = 0; // Legacy hint for material-only scenes. Confirm actual depth in the client.

            Camera mainCam = Camera.main;
            if (mainCam != null)
            {
                Undo.RecordObject(mainCam, "Enable DepthTextureMode.Depth");
                mainCam.depthTextureMode |= DepthTextureMode.Depth;
            }
            Selection.activeGameObject = go;
        }

        public static void FixAddReflectionProbe(DiscoveredWaterRig activeRig)
        {
            Vector3 pos = (activeRig != null && activeRig.waterRenderer != null)
                ? activeRig.waterRenderer.bounds.center + Vector3.up * 2.2f
                : new Vector3(0f, 2.2f, 0f);
            Vector3 size = (activeRig != null && activeRig.waterRenderer != null)
                ? new Vector3(Mathf.Max(10f, activeRig.waterRenderer.bounds.size.x + 8f), 10f, Mathf.Max(10f, activeRig.waterRenderer.bounds.size.z + 8f))
                : new Vector3(20f, 10f, 20f);

            GameObject go = new GameObject("VRCWater_ReflectionProbe");
            Undo.RegisterCreatedObjectUndo(go, "Create VRCWater ReflectionProbe");
            go.transform.position = pos;
            ReflectionProbe probe = go.AddComponent<ReflectionProbe>();
            bool isOutdoorOpenWater = (activeRig != null && activeRig.waterZone != null
                && (activeRig.waterZone.waterMode == 1 || activeRig.waterZone.waterMode == 3));
            if (isOutdoorOpenWater)
            {
                size = new Vector3(600f, 160f, 600f);
            }
            probe.mode = ReflectionProbeMode.Realtime;
            probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;
            probe.hdr = true;
            probe.boxProjection = !isOutdoorOpenWater;
            probe.farClipPlane = isOutdoorOpenWater ? 2600f : 300f;
            probe.resolution = 512;
            probe.size = size;
            probe.cullingMask = ~(1 << LayerWater);
            probe.RenderProbe();
            Selection.activeGameObject = go;
        }

        public static void ExportCleanUnityPackage(bool includeDemo = false)
        {
            string sysRoot = VRCWaterAssetLibrary.ResolveSystemRoot();
            if (sysRoot.StartsWith("Packages/"))
            {
                EditorUtility.DisplayDialog(
                    "VPM 包模式提示",
                    "当前 VRCWaterSystem 安装在只读的 Packages/com.vrcwater.system 目录下，Unity 无法将 Packages 路径直接导出为跨工程通用的 .unitypackage。\n如需打包分发，请直接分享 VPM 包目录或从 Assets/VRCWaterSystem 源工程导出。",
                    "明白了");
                return;
            }

            string defaultName = includeDemo ? "VRCWaterSystem_WithDemo.unitypackage" : "VRCWaterSystem.unitypackage";
            string outPath = EditorUtility.SaveFilePanel("导出开源 VRCWaterSystem UnityPackage", "", defaultName, "unitypackage");
            if (string.IsNullOrEmpty(outPath)) return;

            // Ensure all shipped shared core textures & meshes exist in Assets/VRCWaterSystem/Textures/ before exporting!
            VRCWaterAssetLibrary.GetOrCreateFoamLaceTexture();
            VRCWaterAssetLibrary.GetOrCreateSplashLiquidSDFTexture();
            VRCWaterAssetLibrary.GetOrCreateSplashCrownFlipbookTextures(out _, out _);
            VRCWaterAssetLibrary.GetOrCreateSplashFoamRingTexture();
            VRCWaterAssetLibrary.GetOrCreateSplashCrownPetalMesh();
            VRCWaterAssetLibrary.GetOrCreateSteamVolume3DTexture();
            VRCWaterAssetLibrary.GetOrCreateFFTDetailNormalTexture();
            VRCWaterAssetLibrary.GetOrCreateOceanTwiddleTexture(128);
            VRCWaterAssetLibrary.GetOrCreateOceanTwiddleTexture(256);
            VRCWaterAssetLibrary.GetOrCreateOceanTwiddleTexture(512);
            VRCWaterAssetLibrary.GetOrCreateOceanTwiddleTexture(1024);
            VRCWaterAssetLibrary.EnsureUdonSharpProgramAssets(false);

            List<string> paths = new List<string>();
            string[] guids = AssetDatabase.FindAssets("", new string[] { sysRoot });
            for (int i = 0; i < guids.Length; i++)
            {
                string p = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (string.IsNullOrEmpty(p)) continue;
                if (p == sysRoot + "/Meshes") continue;
                if (!includeDemo && (
                    p == sysRoot + "/Demo" || p.StartsWith(sysRoot + "/Demo/") ||
                    p == sysRoot + "/Demo_Lake" || p.StartsWith(sysRoot + "/Demo_Lake/") ||
                    p == sysRoot + "/Demo_Ocean" || p.StartsWith(sysRoot + "/Demo_Ocean/") ||
                    p == sysRoot + "/Demo_CoastBakeTest" || p.StartsWith(sysRoot + "/Demo_CoastBakeTest/") ||
                    p == sysRoot + "/Demo_Wave2Lab" || p.StartsWith(sysRoot + "/Demo_Wave2Lab/") ||
                    p.EndsWith("DemoBuilder.cs") || p.EndsWith("Wave2LabBuilder.cs") || p.EndsWith("CoastBakeTestBuilder.cs")))
                {
                    continue;
                }
                paths.Add(p);
            }

            AssetDatabase.ExportPackage(paths.ToArray(), outPath, ExportPackageOptions.Default);
            EditorUtility.DisplayDialog("导出成功", "已成功导出 " + paths.Count + " 项资产到：\n" + outPath, "太棒了");
        }

        public static void ConfigurePlanarMirrorReflection(GameObject surfaceGO)
        {
            if (surfaceGO == null) return;
            VRCMirrorReflection mirror = surfaceGO.GetComponent<VRCMirrorReflection>();
            if (mirror == null)
            {
                mirror = surfaceGO.AddComponent<VRCMirrorReflection>();
            }
            SerializedObject so = new SerializedObject(mirror);
            SerializedProperty disablePix = so.FindProperty("m_DisablePixelLights");
            if (disablePix != null) disablePix.boolValue = true;
            SerializedProperty turnOffOcc = so.FindProperty("TurnOffMirrorOcclusion");
            if (turnOffOcc != null) turnOffOcc.boolValue = true;
            SerializedProperty reflectLayers = so.FindProperty("m_ReflectLayers");
            if (reflectLayers != null) reflectLayers.intValue = ~(1 << LayerWater);
            SerializedProperty resProp = so.FindProperty("mirrorResolution");
            if (resProp != null) resProp.intValue = 0; // Auto (VRChat adapts cleanly to PC/PCVR)
            // CRITICAL: Without customShader set, VRCMirrorReflection overwrites the MeshRenderer material
            // shader with FX/MirrorReflection (flat opaque mirror)! Setting customShader to VRCWater/Surface
            // keeps our full water shader while still writing live stereo _ReflectionTex0 / _ReflectionTex1!
            SerializedProperty customSh = so.FindProperty("customShader");
            if (customSh != null) customSh.objectReferenceValue = Shader.Find("VRCWater/Surface");
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void ConfigureFluxSimulationTier(
            DiscoveredWaterRig rig,
            bool dualLayerNested,
            int innerRes,
            int outerRes,
            float innerWindowSize,
            float outerWindowSize,
            float outerToInnerCoupling = 0.65f,
            float innerBorderBlendFrac = 0.10f,
            bool lockCenterWhenSingle = false)
        {
            if (rig == null || rig.fluxController == null) return;
            VRCWaterFluxController fc = rig.fluxController;

            bool syncFlux = EditorApplication.isPlaying && UdonSharpEditorUtility.GetBackingUdonBehaviour(fc) != null;
            if (syncFlux)
            {
                UdonSharpEditorUtility.CopyUdonToProxy(fc, ProxySerializationPolicy.All);
            }

            Undo.RecordObject(fc, "Configure Flux Simulation Tier");
            int safeInnerRes = Mathf.Clamp(Mathf.ClosestPowerOfTwo(Mathf.Max(256, innerRes)), 256, 2048);
            int safeOuterRes = Mathf.Clamp(Mathf.ClosestPowerOfTwo(Mathf.Max(256, outerRes)), 256, 1024);

            if (!EditorApplication.isPlaying && fc.fluxCRT != null)
            {
                string crtPath = AssetDatabase.GetAssetPath(fc.fluxCRT);
                if (!string.IsNullOrEmpty(crtPath))
                {
                    fc.fluxCRT = VRCWaterAssetLibrary.CreateOrUpdateFluxCRT(crtPath, safeInnerRes, fc.fluxSimMaterial);
                }

                if (dualLayerNested)
                {
                    string folder = Path.GetDirectoryName(crtPath).Replace("\\", "/");
                    if (string.IsNullOrEmpty(folder))
                    {
                        folder = VRCWaterAssetLibrary.MakeUniqueInstanceFolder(rig.displayName);
                    }
                    string matFolder = folder;
                    if (folder.EndsWith("/Textures"))
                    {
                        string parentDir = folder.Substring(0, folder.Length - "/Textures".Length);
                        if (AssetDatabase.IsValidFolder(parentDir + "/Materials"))
                        {
                            matFolder = parentDir + "/Materials";
                        }
                    }

                    Shader fluxShader = Shader.Find(VRCWaterAssetLibrary.FluxSimShaderName);
                    bool isEnclosedPool = (rig.waterZone != null && rig.waterZone.waterMode == 0
                                        && rig.waterRenderer != null && Mathf.Max(rig.waterRenderer.bounds.size.x, rig.waterRenderer.bounds.size.z) <= 22.0f);
                    float outerRefl = isEnclosedPool ? 0.24f : 0.0f;
                    if (fc.outerFluxSimMaterial == null && fluxShader != null)
                    {
                        Vector4 bounds = (fc.fluxSimMaterial != null && fc.fluxSimMaterial.HasProperty("_PoolBounds"))
                            ? fc.fluxSimMaterial.GetVector("_PoolBounds")
                            : new Vector4(-58f, -58f, 58f, 58f);
                        string outerMatName = crtPath.Contains("CRT_Lake") ? "/M_LakeOuterFluxSim.mat" : "/M_OuterFluxSim.mat";
                        fc.outerFluxSimMaterial = CreateOrUpdateFluxSimMaterialAsset(
                            matFolder + outerMatName, fluxShader, outerRefl, bounds, outerWindowSize, safeOuterRes, true);
                    }
                    else if (fc.outerFluxSimMaterial != null && fc.outerFluxSimMaterial.HasProperty("_WallReflectivity"))
                    {
                        fc.outerFluxSimMaterial.SetFloat("_WallReflectivity", outerRefl);
                        EditorUtility.SetDirty(fc.outerFluxSimMaterial);
                    }

                    string outerCrtPath = fc.outerFluxCRT != null ? AssetDatabase.GetAssetPath(fc.outerFluxCRT) : "";
                    if (string.IsNullOrEmpty(outerCrtPath))
                    {
                        string outerCrtName = crtPath.Contains("CRT_Lake") ? "/CRT_LakeOuterFluxState.asset" : "/CRT_OuterFluxState.asset";
                        outerCrtPath = folder + outerCrtName;
                    }
                    fc.outerFluxCRT = VRCWaterAssetLibrary.CreateOrUpdateFluxCRT(outerCrtPath, safeOuterRes, fc.outerFluxSimMaterial);
                }
                AssetDatabase.SaveAssets();
            }

            fc.enableDualLayerNested = dualLayerNested;
            fc.windowSize = Mathf.Clamp(innerWindowSize, 4.0f, 64.0f);
            fc.outerWindowSize = Mathf.Clamp(outerWindowSize, 12.0f, 128.0f);
            fc.outerToInnerCoupling = Mathf.Clamp01(outerToInnerCoupling);
            fc.innerBorderBlendFrac = Mathf.Clamp(innerBorderBlendFrac, 0.02f, 0.25f);
            bool isSmallEnclosedPool = (rig.waterZone != null && rig.waterZone.waterMode == 0
                                     && rig.waterRenderer != null && Mathf.Max(rig.waterRenderer.bounds.size.x, rig.waterRenderer.bounds.size.z) <= 22.0f);
            if (dualLayerNested)
            {
                fc.lockToPoolCenter = false;
                fc.outerLockToPoolCenter = isSmallEnclosedPool;
                fc.outerTargetWaveSpeed = isSmallEnclosedPool ? fc.targetWaveSpeed : 1.85f;
                fc.maxSubstepsPerTick = isSmallEnclosedPool ? Mathf.Max(fc.maxSubstepsPerTick, 7) : fc.maxSubstepsPerTick;
            }
            else if (lockCenterWhenSingle)
            {
                fc.lockToPoolCenter = true;
            }
            VRCWaterAssetLibrary.SyncUdonProxyToBacking(fc);
            SceneView.RepaintAll();
        }

        public static void ConfigureQualityAndFluxMatrix(
            DiscoveredWaterRig rig,
            WaterQualityTier qualityTier,
            bool dualLayerNested,
            int innerRes = 1024,
            int outerRes = 512,
            bool rebuildProceduralMesh = false)
        {
            if (rig == null || !rig.IsValid) return;
            ApplyQualityTierToRig(rig, qualityTier, rebuildProceduralMesh);
            if (rig.fluxController != null)
            {
                Bounds b = rig.waterRenderer.bounds;
                bool isSmallPool = (rig.waterZone != null && rig.waterZone.waterMode == 0 && Mathf.Max(b.size.x, b.size.z) <= 22.0f);
                float poolSizedWin = Mathf.Clamp(Mathf.Max(b.size.x, b.size.z) + 3.0f, 6.0f, 20.0f);
                float targetInnerWin = dualLayerNested
                    ? (isSmallPool ? 8.5f : 10.0f)
                    : (isSmallPool
                        ? (rig.fluxController.lockToPoolCenter ? rig.fluxController.windowSize : poolSizedWin)
                        : 16.0f);
                float targetOuterWin = isSmallPool
                    ? Mathf.Clamp(Mathf.Max(b.size.x, b.size.z) + 4.0f, 14.0f, 24.0f)
                    : Mathf.Max(24.0f, rig.fluxController.outerWindowSize > 1f ? rig.fluxController.outerWindowSize : 36.0f);
                int resolvedOuterRes = (qualityTier == WaterQualityTier.Performance) ? Mathf.Min(outerRes, 256) : Mathf.Max(outerRes, 512);
                ConfigureFluxSimulationTier(
                    rig,
                    dualLayerNested,
                    innerRes,
                    resolvedOuterRes,
                    targetInnerWin,
                    targetOuterWin,
                    rig.fluxController.outerToInnerCoupling,
                    rig.fluxController.innerBorderBlendFrac,
                    isSmallPool);
            }
        }

        // Generated grids reserve extra culling space. Rebuild only from local vertices.
        private static Vector2 GridSize(Mesh mesh, bool planar)
        {
            var points = mesh.vertices;
            Vector3 span = points[points.Length - 1] - points[0];
            return new Vector2(Mathf.Abs(span.x), Mathf.Abs(planar ? span.y : span.z));
        }

        public static void ApplyQualityTierToRig(DiscoveredWaterRig rig, int qualityTier, bool rebuildProceduralMesh = false)
        {
            ApplyQualityTierToRig(rig, qualityTier <= 0 ? WaterQualityTier.Performance : WaterQualityTier.High, rebuildProceduralMesh);
        }

        public static void ApplyQualityTierToRig(DiscoveredWaterRig rig, WaterQualityTier qualityTier, bool rebuildProceduralMesh = false)
        {
            if (rig == null || !rig.IsValid) return;
            int clampedTier = (qualityTier == WaterQualityTier.Performance) ? 0 : 1;

            Material waterMat = rig.waterRenderer.sharedMaterial;
            if (waterMat != null && waterMat.HasProperty("_QualityTier"))
            {
                Undo.RecordObject(waterMat, "Change Quality Tier");
                waterMat.SetFloat("_QualityTier", clampedTier);
                EditorUtility.SetDirty(waterMat);
            }

            if (rig.fluxController != null)
            {
                bool syncFlux = EditorApplication.isPlaying && UdonSharpEditorUtility.GetBackingUdonBehaviour(rig.fluxController) != null;
                if (syncFlux)
                {
                    UdonSharpEditorUtility.CopyUdonToProxy(rig.fluxController, ProxySerializationPolicy.All);
                }
                Undo.RecordObject(rig.fluxController, "Change Flux Quality Tier");
                rig.fluxController.qualityTier = clampedTier;
                VRCWaterAssetLibrary.SyncUdonProxyToBacking(rig.fluxController);
            }

            if (!EditorApplication.isPlaying && rig.oceanController != null)
            {
                int targetFftRes = (qualityTier == WaterQualityTier.Performance) ? 256 : 512;
                if (rig.oceanController.rtH0 == null || rig.oceanController.rtH0.width != targetFftRes)
                {
                    ChangeOceanFFTResolution(rig.oceanController, targetFftRes);
                }
            }

            if (!EditorApplication.isPlaying && rebuildProceduralMesh && rig.waterRenderer != null)
            {
                MeshFilter mf = rig.waterRenderer.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null)
                {
                    string meshPath = AssetDatabase.GetAssetPath(mf.sharedMesh).Replace("\\", "/");
                    string stemCheck = Path.GetFileNameWithoutExtension(meshPath);
                    bool isKnownProceduralMesh = stemCheck == "Mesh_WaterSurface"
                                              || stemCheck.StartsWith("OceanInfinite")
                                              || stemCheck.StartsWith("AlpineLakeGrid")
                                              || stemCheck.StartsWith("PoolWaterGrid")
                                              || mf.sharedMesh.name.StartsWith("VRCWaterGrid_")
                                              || mf.sharedMesh.name.StartsWith("VRCWaterMirrorGrid_");
                    bool isOceanRig = (rig.oceanController != null && rig.oceanController.followCameraXZ)
                                   || (rig.waterZone != null && rig.waterZone.waterMode == 3 && stemCheck.StartsWith("OceanInfinite"));
                    if (!string.IsNullOrEmpty(meshPath) && isKnownProceduralMesh && !meshPath.StartsWith("Packages/"))
                    {
                        if (isOceanRig && meshPath.StartsWith(VRCWaterAssetLibrary.InstancesRoot + "/"))
                        {
                            float coreSpan = (qualityTier == WaterQualityTier.Performance) ? 165.0f : 185.0f;
                            int halfGrid = (qualityTier == WaterQualityTier.Performance) ? 96 : 160;
                            Mesh rebuiltOcean = VRCWaterAssetLibrary.CreateInfiniteOceanMesh(meshPath, coreSpan, 6000.0f, halfGrid, out float snapStep);
                            if (rebuiltOcean != null)
                            {
                                Undo.RecordObject(mf, "Rebuild Ocean Mesh Tier");
                                mf.sharedMesh = rebuiltOcean;
                                EditorUtility.SetDirty(mf);
                                if (rig.oceanController != null)
                                {
                                    float safeSnap = Mathf.Max(snapStep, 0.04f);
                                    Undo.RecordObject(rig.oceanController, "Sync Ocean GridSnap Step");
                                    rig.oceanController.gridSnapStep = safeSnap;
                                    VRCWaterAssetLibrary.SyncUdonProxyToBacking(rig.oceanController);
                                    if (waterMat != null && waterMat.HasProperty("_OceanCameraSnapStep"))
                                    {
                                        waterMat.SetFloat("_OceanCameraSnapStep", safeSnap);
                                        EditorUtility.SetDirty(waterMat);
                                    }
                                }
                            }
                        }
                        else if (meshPath.StartsWith(VRCWaterAssetLibrary.InstancesRoot + "/"))
                        {
                            if (!mf.sharedMesh.isReadable || mf.sharedMesh.vertexCount < 4) return;
                            bool usePlanar = rig.waterRenderer.GetComponent<VRCMirrorReflection>() != null;
                            Vector2 extent = GridSize(mf.sharedMesh, usePlanar);
                            Mesh rebuilt = usePlanar
                                ? VRCWaterAssetLibrary.CreatePlanarMirrorWaterMesh(meshPath, extent.x, extent.y, rig.fluxController != null, qualityTier)
                                : VRCWaterAssetLibrary.CreateSubdividedWaterMesh(meshPath, extent.x, extent.y, rig.fluxController != null, qualityTier);
                            if (rebuilt != null)
                            {
                                Undo.RecordObject(mf, "Rebuild Water Mesh Tier");
                                mf.sharedMesh = rebuilt;
                                EditorUtility.SetDirty(mf);
                            }
                        }
                        else
                        {
                            string dir = Path.GetDirectoryName(meshPath).Replace("\\", "/");
                            string stem = Path.GetFileNameWithoutExtension(meshPath);
                            string ext = Path.GetExtension(meshPath);
                            if (string.IsNullOrEmpty(ext)) ext = ".asset";

                            string baseStem = stem;
                            if (baseStem.EndsWith("_Perf")) baseStem = baseStem.Substring(0, baseStem.Length - "_Perf".Length);
                            else if (baseStem.EndsWith("_160x140")) baseStem = baseStem.Substring(0, baseStem.Length - "_160x140".Length);
                            else if (baseStem.EndsWith("_High")) baseStem = baseStem.Substring(0, baseStem.Length - "_High".Length);

                            Mesh candidate = null;
                            if (qualityTier == WaterQualityTier.Performance)
                            {
                                string perfPath = dir + "/" + baseStem + "_Perf" + ext;
                                candidate = AssetDatabase.LoadAssetAtPath<Mesh>(perfPath);
                                if (candidate == null && rig.waterZone != null && !isOceanRig)
                                {
                                    if (!mf.sharedMesh.isReadable || mf.sharedMesh.vertexCount < 4) return;
                                    bool usePlanar = rig.waterRenderer.GetComponent<VRCMirrorReflection>() != null;
                                    Vector2 extent = GridSize(mf.sharedMesh, usePlanar);
                                    candidate = usePlanar
                                        ? VRCWaterAssetLibrary.CreatePlanarMirrorWaterMesh(perfPath, extent.x, extent.y, rig.fluxController != null, WaterQualityTier.Performance)
                                        : VRCWaterAssetLibrary.CreateSubdividedWaterMesh(perfPath, extent.x, extent.y, rig.fluxController != null, WaterQualityTier.Performance);
                                }
                            }
                            else
                            {
                                string[] highCandidates = new string[]
                                {
                                    dir + "/" + baseStem + "_160x140" + ext,
                                    dir + "/" + baseStem + "_High" + ext,
                                    dir + "/" + baseStem + ext
                                };
                                for (int i = 0; i < highCandidates.Length; i++)
                                {
                                    candidate = AssetDatabase.LoadAssetAtPath<Mesh>(highCandidates[i]);
                                    if (candidate != null) break;
                                }
                                if (candidate == null && rig.waterZone != null && !isOceanRig)
                                {
                                    string highPath = dir + "/" + baseStem + "_High" + ext;
                                    if (!mf.sharedMesh.isReadable || mf.sharedMesh.vertexCount < 4) return;
                                    bool usePlanar = rig.waterRenderer.GetComponent<VRCMirrorReflection>() != null;
                                    Vector2 extent = GridSize(mf.sharedMesh, usePlanar);
                                    candidate = usePlanar
                                        ? VRCWaterAssetLibrary.CreatePlanarMirrorWaterMesh(highPath, extent.x, extent.y, rig.fluxController != null, WaterQualityTier.High)
                                        : VRCWaterAssetLibrary.CreateSubdividedWaterMesh(highPath, extent.x, extent.y, rig.fluxController != null, WaterQualityTier.High);
                                }
                            }

                            if (candidate != null && candidate != mf.sharedMesh)
                            {
                                Undo.RecordObject(mf, "Switch Water Mesh Quality Tier");
                                mf.sharedMesh = candidate;
                                EditorUtility.SetDirty(mf);

                                if (rig.oceanController != null)
                                {
                                    float tierSnap = (qualityTier == WaterQualityTier.Performance) ? 0.12f : 0.05f;
                                    Undo.RecordObject(rig.oceanController, "Sync Ocean GridSnap Step");
                                    rig.oceanController.gridSnapStep = tierSnap;
                                    VRCWaterAssetLibrary.SyncUdonProxyToBacking(rig.oceanController);
                                    if (waterMat != null && waterMat.HasProperty("_OceanCameraSnapStep"))
                                    {
                                        waterMat.SetFloat("_OceanCameraSnapStep", tierSnap);
                                        EditorUtility.SetDirty(waterMat);
                                    }
                                }
                            }
                        }
                    }
                }
            }

            SceneView.RepaintAll();
        }

        // ---- Internal Material & Particle helpers ----
        private static Material CreateOrUpdateFluxSimMaterialAsset(
            string path,
            Shader fluxShader,
            float wallReflectivity,
            Vector4 poolBounds,
            float windowSize,
            int simRes,
            bool isOuterLayer,
            bool silkyPoolMode = false)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(fluxShader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.shader = fluxShader;
            }
            mat.SetFloat("_FluxCourant", silkyPoolMode ? 0.28f : 0.32f);
            mat.SetFloat("_FluxImpedance", 0.036f);
            mat.SetFloat("_VelocityDamping", silkyPoolMode ? 0.9978f : 0.9948f);
            mat.SetFloat("_HeightDamping", silkyPoolMode ? 0.9982f : 0.9958f);
            mat.SetFloat("_FluxViscosity", silkyPoolMode ? 0.06f : 0.12f);
            mat.SetFloat("_DispersionStrength", silkyPoolMode ? 0.0f : 0.18f);
            mat.SetFloat("_HyperViscosity", silkyPoolMode ? 0.0044f : 0.0048f);
            mat.SetFloat("_FoamGenerate", silkyPoolMode ? 0.32f : 0.38f);
            mat.SetFloat("_FoamDecay", silkyPoolMode ? 0.986f : 0.988f);
            mat.SetFloat("_WallReflectivity", wallReflectivity);
            mat.SetFloat("_VorticityStrength", silkyPoolMode ? 0.14f : 0.22f);
            mat.SetVector("_PoolBounds", poolBounds);
            mat.SetVector("_FluxArea", new Vector4(0f, 0f, windowSize, 1.0f / Mathf.Max(windowSize, 0.1f)));
            mat.SetVector("_SimModeParams", new Vector4(windowSize, simRes, isOuterLayer ? 1.0f : 0.0f, (isOuterLayer || silkyPoolMode) ? 0.0f : 0.65f));
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateInstanceWaterSurfaceMaterial(string path, Shader shader, bool enableRipples)
        {
            Material mat = new Material(shader);
            mat.SetFloat("_UseSceneDepth", 1f);
            mat.EnableKeyword("_USE_SCENE_DEPTH");
            mat.SetFloat("_UseChromaticAberration", 1f);
            mat.EnableKeyword("_USE_CHROMATIC_ABERRATION");
            mat.SetFloat("_UseBackfaceSnell", 1f);
            mat.EnableKeyword("_USE_BACKFACE_SNELL");
            mat.SetFloat("_UseCaustics", 1f);
            mat.EnableKeyword("_USE_CAUSTICS");
            if (enableRipples)
            {
                mat.SetFloat("_UseInteractiveRipples", 1f);
                mat.EnableKeyword("_USE_INTERACTIVE_RIPPLES");
            }
            else
            {
                mat.SetFloat("_UseInteractiveRipples", 0f);
                mat.DisableKeyword("_USE_INTERACTIVE_RIPPLES");
            }
            mat.SetTexture("_FluxFoamTex", VRCWaterAssetLibrary.GetOrCreateFoamLaceTexture());
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        // =========================================================================
        // Wave 2 Track 6: Creator Studio 1-Click CutMask, Aquarium & Spotlight Assembly
        // =========================================================================
        public static GameObject CreateDryCabinCutMaskVolume(
            Transform parent,
            string matAssetPath,
            string objName,
            int cutShape,
            Vector3 localPos,
            Vector3 localScale)
        {
            Shader cutShader = Shader.Find(VRCWaterAssetLibrary.CutMaskShaderName);
            if (cutShader == null) return null;

            VRCWaterAssetLibrary.EnsureFolderPath(Path.GetDirectoryName(matAssetPath).Replace("\\", "/"));
            Material cutMat = AssetDatabase.LoadAssetAtPath<Material>(matAssetPath);
            if (cutMat == null)
            {
                cutMat = new Material(cutShader);
                AssetDatabase.CreateAsset(cutMat, matAssetPath);
            }
            else
            {
                cutMat.shader = cutShader;
            }

            cutMat.SetFloat("_CutShape", Mathf.Clamp(cutShape, 0, 2));
            cutMat.SetFloat("_ShellMargin", 0.08f);
            cutMat.SetFloat("_BowTaper", (cutShape == 1) ? 0.78f : 0.0f);
            cutMat.SetFloat("_BilgeCurve", (cutShape == 1) ? 0.42f : 0.0f);
            EditorUtility.SetDirty(cutMat);

            GameObject maskGO = GameObject.CreatePrimitive(PrimitiveType.Cube);
            maskGO.name = objName;
            Undo.RegisterCreatedObjectUndo(maskGO, "Create Dry Cabin CutMask");
            if (parent != null)
            {
                maskGO.transform.SetParent(parent, false);
                maskGO.transform.localPosition = localPos;
                maskGO.transform.localRotation = Quaternion.identity;
                maskGO.transform.localScale = localScale;
            }
            else
            {
                maskGO.transform.position = localPos;
                maskGO.transform.localScale = localScale;
            }
            maskGO.layer = 4; // Water layer
            Collider col = maskGO.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);

            MeshRenderer mr = maskGO.GetComponent<MeshRenderer>();
            mr.sharedMaterial = cutMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            EditorUtility.SetDirty(maskGO);
            if (!EditorApplication.isPlaying)
            {
                List<DiscoveredWaterRig> allRigs = FindAllWaterRigsInScene();
                for (int r = 0; r < allRigs.Count; r++)
                {
                    DiscoveredWaterRig wr = allRigs[r];
                    if (wr != null && wr.root != null)
                    {
                        VRCWaterAudioLibrary.RefreshDryCabinCutMaskBindings(wr.root.transform, wr.spatialAudio, wr.swimController);
                    }
                }
            }
            return maskGO;
        }

        public static GameObject CreateGlassAquariumSideWindow(
            DiscoveredWaterRig rig,
            string matAssetPath,
            Transform parent,
            string objName,
            Vector3 worldPos,
            Quaternion worldRot,
            Vector3 scale)
        {
            Shader aqShader = Shader.Find(VRCWaterAssetLibrary.AquariumSideShaderName);
            if (aqShader == null) return null;

            VRCWaterAssetLibrary.EnsureFolderPath(Path.GetDirectoryName(matAssetPath).Replace("\\", "/"));
            Material aqMat = AssetDatabase.LoadAssetAtPath<Material>(matAssetPath);
            if (aqMat == null)
            {
                aqMat = new Material(aqShader);
                AssetDatabase.CreateAsset(aqMat, matAssetPath);
            }
            else
            {
                aqMat.shader = aqShader;
            }

            if (rig != null && rig.IsValid)
            {
                float waterY = rig.waterRenderer.transform.position.y;
                aqMat.SetFloat("_WaterLevel", waterY);
                Material surfMat = rig.waterRenderer.sharedMaterial;
                Material underMat = (rig.underwaterRenderer != null) ? rig.underwaterRenderer.sharedMaterial : null;
                aqMat.SetColor("_GlassTint", new Color(0.94f, 0.98f, 1.00f, 1.0f));
                aqMat.SetFloat("_GlassReflectivity", 0.34f);
                aqMat.SetFloat("_GlassRefraction", 0.012f);
                SyncUnderwaterMaterialFromSurface(surfMat, aqMat);
                if (underMat != null)
                {
                    if (underMat.HasProperty("_UnderwaterAbsorptionColor"))
                        aqMat.SetColor("_UnderwaterAbsorptionColor", underMat.GetColor("_UnderwaterAbsorptionColor"));
                    if (underMat.HasProperty("_UnderwaterAbsorptionDensity"))
                        aqMat.SetFloat("_UnderwaterAbsorptionDensity", underMat.GetFloat("_UnderwaterAbsorptionDensity"));
                    if (underMat.HasProperty("_UnderwaterScatterColor"))
                        aqMat.SetColor("_UnderwaterScatterColor", underMat.GetColor("_UnderwaterScatterColor"));
                    if (underMat.HasProperty("_UnderwaterScatterIntensity"))
                        aqMat.SetFloat("_UnderwaterScatterIntensity", underMat.GetFloat("_UnderwaterScatterIntensity"));
                    if (underMat.HasProperty("_GodRaysIntensity"))
                        aqMat.SetFloat("_GodRaysIntensity", underMat.GetFloat("_GodRaysIntensity"));
                    if (underMat.HasProperty("_GodRaysScale"))
                        aqMat.SetFloat("_GodRaysScale", underMat.GetFloat("_GodRaysScale"));
                    if (underMat.HasProperty("_UnderwaterDustIntensity"))
                        aqMat.SetFloat("_UnderwaterDustIntensity", underMat.GetFloat("_UnderwaterDustIntensity"));
                    if (underMat.HasProperty("_UnderwaterDustScale"))
                        aqMat.SetFloat("_UnderwaterDustScale", underMat.GetFloat("_UnderwaterDustScale"));
                }
                aqMat.EnableKeyword("_USE_CAUSTICS");
                aqMat.SetFloat("_UseCaustics", 1.0f);
            }
            EditorUtility.SetDirty(aqMat);

            GameObject paneGO = GameObject.CreatePrimitive(PrimitiveType.Quad);
            paneGO.name = objName;
            Undo.RegisterCreatedObjectUndo(paneGO, "Create Aquarium Glass Window");
            if (parent != null) paneGO.transform.SetParent(parent, true);
            paneGO.transform.position = worldPos;
            paneGO.transform.rotation = worldRot;
            paneGO.transform.localScale = scale;
            paneGO.layer = 4;
            Collider col = paneGO.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);

            MeshRenderer mr = paneGO.GetComponent<MeshRenderer>();
            mr.sharedMaterial = aqMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            EditorUtility.SetDirty(paneGO);
            return paneGO;
        }

        public static GameObject CreateUnderwaterSpotlight(
            DiscoveredWaterRig rig,
            string matAssetPath,
            Transform parent,
            string objName,
            Vector3 worldPos,
            Quaternion worldRot,
            float rangeMeters,
            float spotAngleDeg,
            Color beamColor,
            float intensity)
        {
            Shader spotShader = Shader.Find(VRCWaterAssetLibrary.UnderwaterSpotlightShaderName);
            if (spotShader == null) return null;

            VRCWaterAssetLibrary.EnsureFolderPath(Path.GetDirectoryName(matAssetPath).Replace("\\", "/"));
            Material spotMat = AssetDatabase.LoadAssetAtPath<Material>(matAssetPath);
            if (spotMat == null)
            {
                spotMat = new Material(spotShader);
                AssetDatabase.CreateAsset(spotMat, matAssetPath);
            }
            else
            {
                spotMat.shader = spotShader;
            }

            float waterY = (rig != null && rig.IsValid) ? rig.waterRenderer.transform.position.y : 0.0f;
            spotMat.SetColor("_SpotColor", beamColor);
            spotMat.SetFloat("_SpotIntensity", intensity);
            spotMat.SetFloat("_SourceRadius", 0.065f);
            spotMat.SetFloat("_EdgeSoftness", 1.65f);
            spotMat.SetFloat("_BeamExtinction", 0.20f);
            spotMat.SetFloat("_AnisotropyG", 0.56f);
            spotMat.SetFloat("_CausticShimmer", 0.35f);
            spotMat.SetFloat("_BeamDustIntensity", 0.85f);
            spotMat.SetFloat("_WaterLevel", waterY);
            spotMat.SetFloat("_UseGlobalWaterLevel", 1.0f);
            EditorUtility.SetDirty(spotMat);

            GameObject rootGO = new GameObject(objName);
            Undo.RegisterCreatedObjectUndo(rootGO, "Create Underwater Volumetric Spotlight");
            if (parent != null) rootGO.transform.SetParent(parent, true);
            rootGO.transform.position = worldPos;
            rootGO.transform.rotation = worldRot;

            float safeRange = Mathf.Max(rangeMeters, 0.5f);
            float halfAngleRad = Mathf.Clamp(spotAngleDeg * 0.5f, 8.0f, 65.0f) * Mathf.Deg2Rad;
            float endDiameter = Mathf.Max(2.0f * safeRange * Mathf.Tan(halfAngleRad), 0.35f);

            GameObject beamGO = GameObject.CreatePrimitive(PrimitiveType.Cube);
            beamGO.name = "VolumetricBeamCone";
            beamGO.transform.SetParent(rootGO.transform, false);
            beamGO.transform.localPosition = new Vector3(0f, 0f, safeRange * 0.5f);
            beamGO.transform.localRotation = Quaternion.identity;
            beamGO.transform.localScale = new Vector3(endDiameter, endDiameter, safeRange);
            beamGO.layer = 4;
            Collider col = beamGO.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);

            MeshRenderer mr = beamGO.GetComponent<MeshRenderer>();
            mr.sharedMaterial = spotMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            EditorUtility.SetDirty(rootGO);
            return rootGO;
        }

        public static string ResolveRigMaterialFolder(DiscoveredWaterRig rig)
        {
            Material waterMat = (rig != null && rig.waterRenderer != null) ? rig.waterRenderer.sharedMaterial : null;
            string matPath = (waterMat != null) ? AssetDatabase.GetAssetPath(waterMat).Replace("\\", "/") : "";
            string folder = !string.IsNullOrEmpty(matPath) ? Path.GetDirectoryName(matPath).Replace("\\", "/") : "";
            if (string.IsNullOrEmpty(folder) || folder.StartsWith("Packages/"))
            {
                string safeName = (rig != null && !string.IsNullOrEmpty(rig.displayName)) ? rig.displayName : "WaterRig";
                folder = VRCWaterAssetLibrary.MakeUniqueInstanceFolder(safeName + "_Wave2") + "/Materials";
            }
            VRCWaterAssetLibrary.EnsureFolderPath(folder);
            return folder;
        }
    }
}
