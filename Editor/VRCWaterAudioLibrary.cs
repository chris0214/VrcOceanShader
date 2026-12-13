using UnityEditor;
using UnityEngine;
using VRCWater.Udon;

namespace VRCWater.Editor
{
    /// <summary>
    /// Clean 3D Spatial Water Audio Rig Assembler (Silent by Default — Zero Synthetic WAV Generation):
    /// Provisions VRChat-native 3D spatial AudioSources (closest-edge shoreline tracking, stereo coastal surf,
    /// velocity-modulated wading swish, dual round-robin foley, underwater crossfade & CutMask dry-cabin ducking)
    /// with clean empty (null) AudioClip slots so creators can drop in real-world studio recordings (WAV/OGG).
    /// </summary>
    public static class VRCWaterAudioLibrary
    {
        /// <summary>
        /// Creates or updates the child SpatialWaterAudio rig under waterRoot with clean empty (null) AudioClip slots,
        /// wires VRCWaterFluxController + CutMask dry cabins, and syncs UdonSharp backing data.
        /// </summary>
        public static VRCWaterSpatialAudio CreateOrConfigureSpatialAudioForRig(
            Transform waterRoot,
            VRCWaterZone waterZone,
            VRCWaterFluxController fluxCtrl,
            VRCWaterPlayerSwim swimCtrl,
            VRCWaterOceanFFTController oceanCtrl,
            WaterPresetKind preset,
            bool clearExistingClips = false)
        {
            if (waterRoot == null || waterZone == null) return null;

            VRCWaterSpatialAudio spatial = waterRoot.GetComponentInChildren<VRCWaterSpatialAudio>(true);
            GameObject hostGO;
            if (spatial == null)
            {
                Transform existingT = waterRoot.Find("SpatialWaterAudio");
                hostGO = (existingT != null) ? existingT.gameObject : new GameObject("SpatialWaterAudio");
                hostGO.transform.SetParent(waterRoot, false);
                hostGO.transform.localPosition = Vector3.zero;
                spatial = UdonSharpEditor.UdonSharpUndo.AddComponent<VRCWaterSpatialAudio>(hostGO);
            }
            else
            {
                hostGO = spatial.gameObject;
            }

            spatial.waterZone = waterZone;
            spatial.oceanController = oceanCtrl;

            spatial.edgeLapSource = GetOrCreateChildAudioSource(hostGO.transform, "Audio_EdgeLap3D", true, 0.90f, 1.4f, 32.0f);
            spatial.surfLeftSource = GetOrCreateChildAudioSource(hostGO.transform, "Audio_OceanSurfLeft3D", true, 0.92f, 3.5f, 56.0f);
            spatial.surfRightSource = GetOrCreateChildAudioSource(hostGO.transform, "Audio_OceanSurfRight3D", true, 0.92f, 3.5f, 56.0f);
            spatial.wadeSwishSource = GetOrCreateChildAudioSource(hostGO.transform, "Audio_WadeSwish3D", true, 0.78f, 0.85f, 14.0f);
            spatial.underwaterLoopSource = GetOrCreateChildAudioSource(hostGO.transform, "Audio_UnderwaterHydrophone", true, 0.0f, 1.0f, 16.0f);
            spatial.foleySourceA = GetOrCreateChildAudioSource(hostGO.transform, "Audio_FoleySplashA_3D", false, 0.88f, 1.2f, 22.0f);
            spatial.foleySourceB = GetOrCreateChildAudioSource(hostGO.transform, "Audio_FoleySplashB_3D", false, 0.88f, 1.2f, 22.0f);

            if (clearExistingClips)
            {
                ClearAllAudioClips(spatial, fluxCtrl);
            }

            ApplyPresetAudioProfile(spatial, fluxCtrl, preset);
            RefreshDryCabinCutMaskBindings(waterRoot, spatial, swimCtrl);

            if (fluxCtrl != null)
            {
                VRCWaterAssetLibrary.MutateUdonProxySafe(fluxCtrl, () => { fluxCtrl.spatialAudio = spatial; });
            }

            VRCWaterAssetLibrary.SyncUdonProxyToBacking(spatial);
            return spatial;
        }

        public static void ClearAllAudioClips(VRCWaterSpatialAudio spatial, VRCWaterFluxController fluxCtrl)
        {
            if (spatial != null)
            {
                VRCWaterAssetLibrary.MutateUdonProxySafe(spatial, () =>
                {
                    spatial.edgeLapClip = null;
                    spatial.oceanSurfClip = null;
                    spatial.wadeSwishClip = null;
                    spatial.underwaterClip = null;
                    spatial.stepClipA = null;
                    spatial.stepClipB = null;
                    spatial.handSkimClip = null;
                    spatial.plungeClip = null;
                    spatial.propSplashClip = null;
                    spatial.surfaceBreachClip = null;

                    if (spatial.edgeLapSource != null) spatial.edgeLapSource.clip = null;
                    if (spatial.surfLeftSource != null) spatial.surfLeftSource.clip = null;
                    if (spatial.surfRightSource != null) spatial.surfRightSource.clip = null;
                    if (spatial.wadeSwishSource != null) spatial.wadeSwishSource.clip = null;
                    if (spatial.underwaterLoopSource != null) spatial.underwaterLoopSource.clip = null;
                });
            }

            if (fluxCtrl != null)
            {
                VRCWaterAssetLibrary.MutateUdonProxySafe(fluxCtrl, () =>
                {
                    fluxCtrl.plungeClip = null;
                    fluxCtrl.wadeClip = null;
                    fluxCtrl.stepClipA = null;
                    fluxCtrl.stepClipB = null;
                    fluxCtrl.handSkimClip = null;
                    fluxCtrl.propDropClip = null;
                });
            }
        }

        public static void ApplyPresetAudioProfile(
            VRCWaterSpatialAudio spatial,
            VRCWaterFluxController fluxCtrl,
            WaterPresetKind preset)
        {
            if (spatial == null) return;

            bool isOcean = VRCWaterRigBuilder.IsOceanPreset(preset);
            bool isLake = !isOcean && ((int)preset >= (int)WaterPresetKind.AlpineLake);

            if (isOcean)
            {
                spatial.ambientEdgeVolume = 0.35f;
                spatial.oceanSurfVolume = (preset == WaterPresetKind.StormySea) ? 0.80f : 0.60f;
                spatial.maxAudibleDistance = 52.0f;
            }
            else if (isLake)
            {
                spatial.ambientEdgeVolume = (preset == WaterPresetKind.SunsetMirrorLake) ? 0.28f : 0.42f;
                spatial.oceanSurfVolume = 0.0f;
                spatial.maxAudibleDistance = 36.0f;
            }
            else
            {
                spatial.ambientEdgeVolume = (preset == WaterPresetKind.MirrorPool) ? 0.20f : 0.38f;
                spatial.oceanSurfVolume = 0.0f;
                spatial.maxAudibleDistance = 24.0f;
            }

            if (fluxCtrl != null)
            {
                fluxCtrl.spatialAudio = spatial;
            }
        }

        /// <summary>
        /// Scans scene for VRCWater/CutMask dry-cabin / sunken-observatory meshes and registers their transforms
        /// on both VRCWaterSpatialAudio and VRCWaterPlayerSwim so dry air pockets stay dry & acoustically muffled.
        /// </summary>
        public static void RefreshDryCabinCutMaskBindings(
            Transform waterRoot,
            VRCWaterSpatialAudio spatial,
            VRCWaterPlayerSwim swim)
        {
            MeshRenderer[] allRenderers = UnityEngine.Object.FindObjectsOfType<MeshRenderer>(true);
            System.Collections.Generic.List<Transform> cutTransforms = new System.Collections.Generic.List<Transform>();
            for (int i = 0; i < allRenderers.Length; i++)
            {
                MeshRenderer mr = allRenderers[i];
                if (mr == null || mr.sharedMaterial == null || mr.sharedMaterial.shader == null) continue;
                if (mr.sharedMaterial.shader.name == VRCWaterAssetLibrary.CutMaskShaderName)
                {
                    cutTransforms.Add(mr.transform);
                }
            }

            Transform[] arr = cutTransforms.ToArray();
            VRCWaterZone zone = waterRoot != null ? waterRoot.GetComponentInChildren<VRCWaterZone>(true) : null;
            if (zone != null)
                VRCWaterAssetLibrary.MutateUdonProxySafe(zone, () => { zone.dryCabinVolumes = arr; });
            if (spatial != null)
            {
                VRCWaterAssetLibrary.MutateUdonProxySafe(spatial, () => { spatial.dryCabinVolumes = arr; });
            }
            if (swim != null)
            {
                VRCWaterAssetLibrary.MutateUdonProxySafe(swim, () => { swim.dryCabinVolumes = arr; });
            }
        }

        private static AudioSource GetOrCreateChildAudioSource(
            Transform parent,
            string childName,
            bool isLoop,
            float spatialBlend,
            float minDist,
            float maxDist)
        {
            Transform child = parent.Find(childName);
            GameObject go = (child != null) ? child.gameObject : new GameObject(childName);
            go.transform.SetParent(parent, false);
            AudioSource src = go.GetComponent<AudioSource>();
            if (src == null) src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = isLoop;
            src.spatialBlend = spatialBlend;
            src.rolloffMode = AudioRolloffMode.Logarithmic;
            src.minDistance = minDist;
            src.maxDistance = maxDist;
            src.dopplerLevel = 0.0f;
            src.volume = isLoop ? 0.0f : 1.0f;
            return src;
        }
    }
}
