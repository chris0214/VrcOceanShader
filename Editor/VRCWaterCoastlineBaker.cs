using System.Collections.Generic;
using System.IO;
using UdonSharpEditor;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using VRCWater.Udon;

namespace VRCWater.Editor
{
    /// <summary>
    /// Universal Arbitrary-Terrain & Scene-Mesh Coastline Auto-Baker (Wave 1 / Track 2, Clean-Room MIT).
    /// Scans ANY Unity scene geometry (Unity Terrain, imported Blender islands, cliffs, rocks, piers)
    /// using an offscreen orthographic top-down height capture pass -> exact O(W*H) Felzenszwalb-Huttenlocher
    /// 2D Signed Euclidean Distance Transform ([-8m inland .. +64m offshore]) + Gaussian contour smoothing +
    /// bathymetry depth + inward shore normal + 64x64 CPU shoaling LUT, and auto-binds onto the entire ocean rig
    /// plus Plan A universal receding wet-sand volume (VRCWater/CoastalWetSand)!
    /// </summary>
    public static class VRCWaterCoastlineBaker
    {
        public struct CoastBakeResult
        {
            public Texture2D coastSdfTexture;
            public Vector4 coastBounds;       // xy = minXZ, zw = invSpanXZ
            public byte[] shoalLut64;
            public int scannedLandPixels;
            public int scannedWaterPixels;
            public int scannedTerrainPixels;
            public int scannedMeshPixels;
        }

        /// <summary>
        /// Computes an optimal coastline scan center and square span from active Terrains and shoreline-intersecting Meshes.
        /// </summary>
        public static void EstimateSceneCoastScanBounds(float waterY, Vector2 fallbackCenterXZ, float fallbackSpan, out Vector2 outCenterXZ, out float outSpanMeters)
        {
            bool hasBounds = false;
            float minX = 0f, maxX = 0f, minZ = 0f, maxZ = 0f;

            Terrain[] terrains = Terrain.activeTerrains;
            if (terrains != null)
            {
                for (int i = 0; i < terrains.Length; i++)
                {
                    Terrain t = terrains[i];
                    if (t == null || !t.gameObject.activeInHierarchy || t.terrainData == null) continue;
                    Vector3 p = t.transform.position;
                    Vector3 s = t.terrainData.size;
                    if (!hasBounds)
                    {
                        minX = p.x; maxX = p.x + s.x;
                        minZ = p.z; maxZ = p.z + s.z;
                        hasBounds = true;
                    }
                    else
                    {
                        minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x + s.x);
                        minZ = Mathf.Min(minZ, p.z); maxZ = Mathf.Max(maxZ, p.z + s.z);
                    }
                }
            }

            MeshRenderer[] mrs = Object.FindObjectsOfType<MeshRenderer>();
            bool hadMeshHit = false;
            float mMinX = 0f, mMaxX = 0f, mMinZ = 0f, mMaxZ = 0f;
            for (int i = 0; i < mrs.Length; i++)
            {
                MeshRenderer mr = mrs[i];
                if (!ShouldIncludeRendererInCoastBake(mr, waterY)) continue;
                Bounds b = mr.bounds;
                if (b.max.y < waterY - 24.0f || b.min.y > waterY + 1.0f) continue;
                if (!hadMeshHit)
                {
                    mMinX = b.min.x; mMaxX = b.max.x;
                    mMinZ = b.min.z; mMaxZ = b.max.z;
                    hadMeshHit = true;
                }
                else
                {
                    mMinX = Mathf.Min(mMinX, b.min.x); mMaxX = Mathf.Max(mMaxX, b.max.x);
                    mMinZ = Mathf.Min(mMinZ, b.min.z); mMaxZ = Mathf.Max(mMaxZ, b.max.z);
                }
            }
            if (hadMeshHit)
            {
                mMinX -= 36.0f; mMaxX += 36.0f;
                mMinZ -= 36.0f; mMaxZ += 36.0f;
                if (!hasBounds)
                {
                    minX = mMinX; maxX = mMaxX;
                    minZ = mMinZ; maxZ = mMaxZ;
                    hasBounds = true;
                }
                else
                {
                    minX = Mathf.Min(minX, mMinX); maxX = Mathf.Max(maxX, mMaxX);
                    minZ = Mathf.Min(minZ, mMinZ); maxZ = Mathf.Max(maxZ, mMaxZ);
                }
            }

            if (hasBounds)
            {
                outCenterXZ = new Vector2((minX + maxX) * 0.5f, (minZ + maxZ) * 0.5f);
                outSpanMeters = Mathf.Clamp(Mathf.Max(maxX - minX, maxZ - minZ), 64.0f, 1200.0f);
            }
            else
            {
                outCenterXZ = fallbackCenterXZ;
                outSpanMeters = Mathf.Clamp(fallbackSpan, 64.0f, 1200.0f);
            }
        }

        [MenuItem("VRCWater/一键扫描任意地形烘焙海岸线 SDF 与退潮湿沙 (Bake Coastline SDF)", false, 22)]
        public static void MenuBakeActiveOceanCoastline()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                EditorUtility.DisplayDialog("VRCWater 提示", "请先退出 Play 模式，再执行海岸线 SDF 扫描烘焙。", "好的");
                return;
            }

            List<DiscoveredWaterRig> rigs = VRCWaterRigBuilder.FindAllWaterRigsInScene();
            DiscoveredWaterRig oceanRig = null;
            for (int i = 0; i < rigs.Count; i++)
            {
                if (rigs[i].IsValid && rigs[i].waterRenderer.sharedMaterial != null
                    && rigs[i].waterRenderer.sharedMaterial.IsKeywordEnabled("_USE_OCEAN_MODE"))
                {
                    oceanRig = rigs[i];
                    break;
                }
            }
            if (oceanRig == null && rigs.Count > 0)
            {
                oceanRig = rigs[0];
            }
            if (oceanRig == null)
            {
                EditorUtility.DisplayDialog("VRCWater 提示", "当前场景未检测到 VRCWater 水体，请先在「VRCWater 水体工坊」创建海洋或生成演示场景。", "好的");
                return;
            }

            float waterY = oceanRig.waterRenderer.transform.position.y;
            Vector2 fallbackCenter = new Vector2(oceanRig.waterRenderer.transform.position.x, oceanRig.waterRenderer.transform.position.z);
            EstimateSceneCoastScanBounds(waterY, fallbackCenter, 420.0f, out Vector2 centerXZ, out float spanMeters);
            BakeAndBindCoastlineForRig(oceanRig, centerXZ, spanMeters, 512, 4.4f, 1.15f, true);
        }

        /// <summary>
        /// Scans the live scene around centerXZ (covering spanMeters x spanMeters), bakes T_CoastSDF.png +
        /// 64x64 CPU shoal LUT, binds to WaterMat / UnderwaterMat / VRCWaterZone / CoastalWetSand / WetSurface,
        /// and optionally creates/updates the Plan A CoastalWetSandVolume!
        /// </summary>
        public static CoastBakeResult BakeAndBindCoastlineForRig(
            DiscoveredWaterRig rig,
            Vector2 centerXZ,
            float spanMeters,
            int resolution = 512,
            float distSigmaMeters = 4.6f,
            float depthSigmaMeters = 1.15f,
            bool ensureWetSandVolume = true)
        {
            CoastBakeResult res = new CoastBakeResult();
            if (rig == null || !rig.IsValid)
            {
                return res;
            }

            Material waterMat = rig.waterRenderer.sharedMaterial;
            float waterY = rig.waterRenderer.transform.position.y;
            float safeSpan = Mathf.Clamp(spanMeters, 32.0f, 2000.0f);
            int safeRes = Mathf.Clamp(Mathf.ClosestPowerOfTwo(Mathf.Max(128, resolution)), 128, 1024);

            string texFolder = ResolveRigTextureFolder(waterMat, rig.displayName);
            VRCWaterAssetLibrary.EnsureFolderPath(texFolder);
            string sdfAssetPath = texFolder + "/T_OceanCoastSDF.png";

            float surfWidth = (waterMat != null && waterMat.HasProperty("_OceanSurfWidth"))
                ? Mathf.Max(waterMat.GetFloat("_OceanSurfWidth"), 14.0f)
                : 25.0f;
            res = BakeCoastlineFromLiveScene(
                sdfAssetPath, centerXZ, safeSpan, waterY, safeRes, distSigmaMeters, depthSigmaMeters, 180.0f, 90.0f, surfWidth);

            BindCoastlineResultToRig(rig, res, waterY, ensureWetSandVolume, texFolder);
            return res;
        }

        /// <summary>
        /// Filters out water surfaces, overlays, dynamic floating props (Rigidbody / Buoyancy / Pickup),
        /// and overhead non-waterline foliage/bridges (bounds.min.y > waterY + 1.0m) so ONLY real coastline
        /// geometry (islands, cliffs, rocks, seawalls, pilings, sandbars) enters the Mesh height pass!
        /// </summary>
        private static bool ShouldIncludeRendererInCoastBake(Renderer r, float waterY)
        {
            if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) return false;
            if (r.gameObject.layer == 4 || r is ParticleSystemRenderer) return false;

            if (r.sharedMaterial != null && r.sharedMaterial.shader != null)
            {
                if (r.sharedMaterial.renderQueue >= 2500)
                {
                    return false;
                }
                string sName = r.sharedMaterial.shader.name;
                if ((sName.StartsWith("VRCWater/") && sName != "VRCWater/EnvironmentWetSurface")
                    || sName.StartsWith("FX/MirrorReflection"))
                {
                    return false;
                }
            }

            // Exclude dynamic floating boats, buoys, crates & VRCPickup props
            if (r.GetComponentInParent<Rigidbody>() != null
                || r.GetComponentInParent<VRCWaterBuoyancy>() != null
                || r.GetComponentInParent<VRC.SDK3.Components.VRCPickup>() != null)
            {
                return false;
            }

            // Exclude high hovering tree canopies, pier deck planks & bridges above the water plane (bounds.min.y > waterY + 1.0m)
            // Note: grounded islands, cliffs, rocks, breakwaters & pier pilings all touch or sit below waterY + 1.0m!
            Bounds b = r.bounds;
            if (b.min.y > waterY + 1.0f)
            {
                return false;
            }
            return true;
        }

        /// <summary>
        /// Hybrid Universal Scene Height Scanner (Wave 1B):
        /// 1. Exact CPU Terrain.SampleHeight() across ALL active Unity Terrains (100% immune to drawInstanced / shader variants!)
        /// 2. Filtered offscreen orthographic GPU VRCWater/Internal/CoastBakeHeight pass across ALL solid scene Meshes
        ///    (islands, rocks, cliffs, breakwaters, arches, submerged sandbars) taking max(terrainY, meshY)!
        /// </summary>
        internal static bool ScanLiveSceneHeightGrid(
            Vector2 centerXZ,
            float spanMeters,
            float waterY,
            int safeRes,
            float scanTopOffset,
            float scanBottomOffset,
            out float[] heightGrid,
            out bool[] hitValid,
            out int terrainHitCount,
            out int meshHitCount,
            bool lakeBed = false)
        {
            heightGrid = new float[safeRes * safeRes];
            hitValid = new bool[safeRes * safeRes];
            terrainHitCount = 0;
            meshHitCount = 0;

            Shader bakeShader = Shader.Find(VRCWaterAssetLibrary.CoastBakeHeightShaderName);
            if (bakeShader == null)
            {
                Debug.LogError("[VRCWaterCoastlineBaker] Missing shader: " + VRCWaterAssetLibrary.CoastBakeHeightShaderName);
                return false;
            }

            float halfSpan = spanMeters * 0.5f;
            float minX = centerXZ.x - halfSpan;
            float minZ = centerXZ.y - halfSpan;

            for (int i = 0; i < heightGrid.Length; i++)
            {
                heightGrid[i] = waterY - 24.0f;
                hitValid[i] = false;
            }

            // ---- STEP 1: Exact CPU Unity Terrain.SampleHeight pass (immune to drawInstanced & GPU Y-flip!) ----
            Terrain[] activeTerrains = Terrain.activeTerrains;
            List<Terrain> toggledTerrains = new List<Terrain>();
            if (activeTerrains != null && activeTerrains.Length > 0)
            {
                // Texel-center sampling ((i + 0.5) / safeRes) aligns 1:1 with the GPU orthographic mesh pass!
                float invRes = 1.0f / Mathf.Max(safeRes, 1);
                for (int ti = 0; ti < activeTerrains.Length; ti++)
                {
                    Terrain t = activeTerrains[ti];
                    if (t == null || !t.gameObject.activeInHierarchy || t.terrainData == null) continue;
                    if (lakeBed && (!t.drawHeightmap || t.gameObject.layer == 4)) continue;
                    int holes = lakeBed ? t.terrainData.holesResolution : 0;
                    Vector3 tPos = t.transform.position;
                    Vector3 tSize = t.terrainData.size;
                    float tMaxX = tPos.x + tSize.x;
                    float tMaxZ = tPos.z + tSize.z;

                    for (int iz = 0; iz < safeRes; iz++)
                    {
                        float wz = minZ + ((iz + 0.5f) * invRes) * spanMeters;
                        if (wz < tPos.z || wz > tMaxZ) continue;
                        int row = iz * safeRes;
                        for (int ix = 0; ix < safeRes; ix++)
                        {
                            float wx = minX + ((ix + 0.5f) * invRes) * spanMeters;
                            if (wx < tPos.x || wx > tMaxX) continue;
                            if (holes > 0 && t.terrainData.IsHole(
                                Mathf.Clamp((int)((wx - tPos.x) / tSize.x * holes), 0, holes - 1),
                                Mathf.Clamp((int)((wz - tPos.z) / tSize.z * holes), 0, holes - 1))) continue;
                            float ty = t.SampleHeight(new Vector3(wx, 0f, wz)) + tPos.y;
                            int idx = row + ix;
                            if (!hitValid[idx] || ty > heightGrid[idx])
                            {
                                heightGrid[idx] = ty;
                                hitValid[idx] = true;
                            }
                            terrainHitCount++;
                        }
                    }

                    if (t.drawHeightmap) toggledTerrains.Add(t);
                }
            }

            // ---- STEP 2: Filtered Orthographic GPU Mesh Height Pass (arbitrary Blender islands, rocks, piers, sandbars, pool steps!) ----
            List<Renderer> hiddenRenderers = new List<Renderer>();
            List<Renderer> tempEnabledProxies = new List<Renderer>();
            Renderer[] allRenderers = Object.FindObjectsOfType<Renderer>(true);
            for (int i = 0; i < allRenderers.Length; i++)
            {
                Renderer r = allRenderers[i];
                if (r == null) continue;
                if (!r.enabled)
                {
                    if (!lakeBed && r.gameObject.activeInHierarchy && r.name.StartsWith("FluxObstacleProxy_"))
                    {
                        tempEnabledProxies.Add(r);
                    }
                    continue;
                }
                if ((lakeBed && (!(r is MeshRenderer) || r.bounds.min.y > waterY)) || !ShouldIncludeRendererInCoastBake(r, waterY))
                {
                    hiddenRenderers.Add(r);
                }
            }

            GameObject camGO = new GameObject("__VRCWater_CoastBakeCam_Temp");
            camGO.hideFlags = HideFlags.HideAndDontSave;
            RenderTexture rt = new RenderTexture(safeRes, safeRes, 24, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            rt.filterMode = FilterMode.Point;
            rt.wrapMode = TextureWrapMode.Clamp;
            rt.Create();

            Texture2D readTex = new Texture2D(safeRes, safeRes, TextureFormat.RGBAFloat, false, true);
            RenderTexture prevActive = RenderTexture.active;

            try
            {
                foreach (Terrain terrain in toggledTerrains) terrain.drawHeightmap = false;
                foreach (Renderer hidden in hiddenRenderers) hidden.enabled = false;
                foreach (Renderer proxy in tempEnabledProxies) proxy.enabled = true;
                Camera cam = camGO.AddComponent<Camera>();
                cam.orthographic = true;
                cam.orthographicSize = halfSpan;
                cam.aspect = 1.0f;
                // Keep the dry side of meshes crossing the shore. Clipping at water Y
                // exposes the underside of closed meshes and erases the bank of open meshes.
                cam.nearClipPlane = 0.2f;
                cam.farClipPlane = scanTopOffset + scanBottomOffset + 10.0f;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(waterY - 24.0f, 0f, 0f, 0f);
                cam.cullingMask = ~(1 << 4);
                cam.allowHDR = true;
                cam.allowMSAA = false;
                cam.targetTexture = rt;

                // Top-down orthographic orientation: +X right, +Z up (matches Texture2D ReadPixels bottom-up y=0->minZ!)
                cam.transform.position = new Vector3(centerXZ.x, waterY + scanTopOffset, centerXZ.y);
                cam.transform.rotation = Quaternion.Euler(90.0f, 0.0f, 0.0f);

                cam.RenderWithShader(bakeShader, "");

                RenderTexture.active = rt;
                readTex.ReadPixels(new Rect(0, 0, safeRes, safeRes), 0, 0, false);

                // ReadPixels already filled CPU storage. Avoid an upload and a second
                // 256 MiB Color[] at 4096. The view is only used before readTex is destroyed.
                var rawPixels = readTex.GetPixelData<Color>(0);
                for (int i = 0; i < rawPixels.Length; i++)
                {
                    if (rawPixels[i].a > 0.5f)
                    {
                        float meshY = rawPixels[i].r;
                        if (!hitValid[i] || meshY > heightGrid[i])
                        {
                            heightGrid[i] = meshY;
                            hitValid[i] = true;
                        }
                        meshHitCount++;
                    }
                }
            }
            finally
            {
                RenderTexture.active = prevActive;
                Object.DestroyImmediate(camGO);
                rt.Release();
                Object.DestroyImmediate(rt);
                Object.DestroyImmediate(readTex);

                for (int i = 0; i < hiddenRenderers.Count; i++)
                {
                    if (hiddenRenderers[i] != null)
                    {
                        hiddenRenderers[i].enabled = true;
                    }
                }
                for (int i = 0; i < tempEnabledProxies.Count; i++)
                {
                    if (tempEnabledProxies[i] != null)
                    {
                        tempEnabledProxies[i].enabled = false;
                    }
                }
                for (int i = 0; i < toggledTerrains.Count; i++)
                {
                    if (toggledTerrains[i] != null)
                    {
                        toggledTerrains[i].drawHeightmap = true;
                    }
                }
            }

            return true;
        }

        public static CoastBakeResult BakeCoastlineFromLiveScene(
            string assetPath,
            Vector2 centerXZ,
            float spanMeters,
            float waterY,
            int resolution = 512,
            float distSigmaMeters = 4.4f,
            float depthSigmaMeters = 1.15f,
            float scanTopOffset = 180.0f,
            float scanBottomOffset = 90.0f,
            float oceanSurfWidth = 25.0f)
        {
            int safeRes = Mathf.Clamp(resolution, 128, 1024);
            float halfSpan = spanMeters * 0.5f;
            float minX = centerXZ.x - halfSpan;
            float minZ = centerXZ.y - halfSpan;

            if (!ScanLiveSceneHeightGrid(
                centerXZ, spanMeters, waterY, safeRes, scanTopOffset, scanBottomOffset,
                out float[] heightGrid, out bool[] hitValid, out int terrainHitCount, out int meshHitCount))
            {
                return new CoastBakeResult();
            }

            CoastBakeResult result = BuildSignedSdfFromHeightGrid(
                assetPath, heightGrid, hitValid, safeRes, minX, minZ, spanMeters, waterY, distSigmaMeters, depthSigmaMeters, oceanSurfWidth);
            result.scannedTerrainPixels = terrainHitCount;
            result.scannedMeshPixels = meshHitCount;

            Debug.Log(string.Format(
                "[VRCWaterCoastlineBaker] Hybrid Coastline SDF baked ({0}x{0}, center=({1:F1},{2:F1}), span={3:F1}m, terrainPx={4}, meshPx={5}, land={6}px, water={7}px) -> {8}",
                safeRes, centerXZ.x, centerXZ.y, spanMeters, terrainHitCount, meshHitCount, result.scannedLandPixels, result.scannedWaterPixels, assetPath));
            return result;
        }

        /// <summary>
        /// Wave 2 Track 4: Bakes a dedicated RG16 Ground Height + BA Outward Obstacle Normal texture (T_FluxGroundHeight.png)
        /// for ANY VRCWater rig (Pool steps, Fountain plinths, Lake boulders, Islands) and wires it into VRCWaterFluxController (Mode 1)!
        /// </summary>
        public static Texture2D BakeAndBindFluxGroundHeightForRig(
            DiscoveredWaterRig rig,
            int resolution = 256,
            float extraMarginMeters = 2.0f)
        {
            if (rig == null || !rig.IsValid || rig.fluxController == null)
            {
                return null;
            }

            VRCWaterFluxController flux = rig.fluxController;
            // Preserve Ocean Coastline SDF Mode 2 rather than clobbering a 420m bay with a tiny Mode 1 square!
            if (rig.waterZone != null && rig.waterZone.waterMode == 3 && flux.groundHeightMode == 2 && flux.groundHeightTexture != null)
            {
                Vector4 curOff = flux.groundHeightScaleOffset;
                curOff.w = flux.terrainObstacleReflectivity;
                VRCWaterAssetLibrary.MutateUdonProxySafe(flux, () =>
                {
                    Undo.RecordObject(flux, "Refresh Ocean CoastSDF Flux Reflectivity");
                    flux.groundHeightScaleOffset = curOff;
                });
                BindGroundHeightToSimMaterial(flux.fluxSimMaterial, 2.0f, flux.groundHeightTexture, flux.groundHeightBounds, curOff);
                BindGroundHeightToSimMaterial(flux.outerFluxSimMaterial, 2.0f, flux.groundHeightTexture, flux.groundHeightBounds, curOff);
                Debug.Log("[VRCWaterCoastlineBaker] 海洋水体已共享全局海岸线 SDF（Mode 2），已保留海岸绕流源并刷新反射系数；如需更新海底地形请使用「一键扫描 Terrain + Mesh 烘焙海岸 SDF」。");
                return flux.groundHeightTexture as Texture2D;
            }
            float waterY = rig.waterRenderer.transform.position.y;

            Vector2 centerXZ = new Vector2(rig.waterRenderer.transform.position.x, rig.waterRenderer.transform.position.z);
            float spanMeters = Mathf.Max(flux.windowSize, flux.enableDualLayerNested ? flux.outerWindowSize : flux.windowSize) + extraMarginMeters * 2.0f;

            if (flux.poolBoundsCollider != null)
            {
                Bounds b = flux.poolBoundsCollider.bounds;
                centerXZ = new Vector2(b.center.x, b.center.z);
                spanMeters = Mathf.Max(spanMeters, Mathf.Max(b.size.x, b.size.z) + extraMarginMeters * 2.0f);
            }
            else if (rig.waterZone != null && rig.waterZone.volumeBounds != null && rig.waterZone.waterMode != 3)
            {
                Bounds b = rig.waterZone.volumeBounds.bounds;
                centerXZ = new Vector2(b.center.x, b.center.z);
                spanMeters = Mathf.Max(spanMeters, Mathf.Max(b.size.x, b.size.z) + extraMarginMeters * 2.0f);
            }
            spanMeters = Mathf.Clamp(spanMeters, 8.0f, 1200.0f);

            int safeRes = Mathf.Clamp(Mathf.ClosestPowerOfTwo(Mathf.Max(128, resolution)), 128, 1024);
            if (!ScanLiveSceneHeightGrid(
                centerXZ, spanMeters, waterY, safeRes, 60.0f, 40.0f,
                out float[] heightGrid, out bool[] hitValid, out int terrainHits, out int meshHits))
            {
                return null;
            }

            const float minEncodeY = -12.0f;
            const float spanEncodeY = 20.0f; // Encodes [waterY - 12m .. waterY + 8m] at 0.30mm RG16 precision!
            float baseMinY = waterY + minEncodeY;

            // Smooth elevation slightly (sigma = 1.15px) strictly for clean outward obstacle reflection normal BA!
            float[] smoothH = SeparableGaussianBlur(heightGrid, safeRes, 1.15f);
            Texture2D tex = new Texture2D(safeRes, safeRes, TextureFormat.RGBA32, false, true);
            Color[] pixels = new Color[safeRes * safeRes];

            for (int iz = 0; iz < safeRes; iz++)
            {
                int zm = Mathf.Max(iz - 1, 0);
                int zp = Mathf.Min(iz + 1, safeRes - 1);
                for (int ix = 0; ix < safeRes; ix++)
                {
                    int xm = Mathf.Max(ix - 1, 0);
                    int xp = Mathf.Min(ix + 1, safeRes - 1);
                    int idx = iz * safeRes + ix;

                    float h = hitValid[idx] ? heightGrid[idx] : (waterY - 10.0f);
                    float normH = Mathf.Clamp01((h - baseMinY) / spanEncodeY);
                    float scaled = normH * 255.0f;
                    float rHi = Mathf.Floor(scaled) / 255.0f;
                    float gLo = scaled - Mathf.Floor(scaled);

                    // Outward obstacle normal points from high solid obstacle INTO deeper water (-grad(smoothH))!
                    float gx = smoothH[iz * safeRes + xp] - smoothH[iz * safeRes + xm];
                    float gz = smoothH[zp * safeRes + ix] - smoothH[zm * safeRes + ix];
                    float gLen = Mathf.Sqrt(gx * gx + gz * gz);
                    float nx = (gLen > 1e-4f) ? (-gx / gLen) : 0.0f;
                    float nz = (gLen > 1e-4f) ? (-gz / gLen) : 1.0f;

                    pixels[idx] = new Color(rHi, gLo, nx * 0.5f + 0.5f, nz * 0.5f + 0.5f);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, false);

            Material waterMat = rig.waterRenderer.sharedMaterial;
            string texFolder = ResolveRigTextureFolder(waterMat, rig.displayName);
            VRCWaterAssetLibrary.EnsureFolderPath(texFolder);
            string assetPath = texFolder + "/T_FluxGroundHeight.png";

            File.WriteAllBytes(assetPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            TextureImporter ti = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (ti != null)
            {
                ti.sRGBTexture = false;
                ti.mipmapEnabled = false;
                ti.filterMode = FilterMode.Bilinear;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                ti.alphaIsTransparency = false;
                ti.SaveAndReimport();
            }

            Texture2D groundTex = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
            float halfSpan = spanMeters * 0.5f;
            Vector4 bounds = new Vector4(centerXZ.x - halfSpan, centerXZ.y - halfSpan, 1.0f / spanMeters, 1.0f / spanMeters);
            Vector4 scaleOff = new Vector4(spanEncodeY, baseMinY, waterY, flux.terrainObstacleReflectivity);

            VRCWaterAssetLibrary.MutateUdonProxySafe(flux, () =>
            {
                Undo.RecordObject(flux, "Bind Baked Flux Ground Height");
                flux.groundHeightTexture = groundTex;
                flux.groundHeightMode = 1;
                flux.groundHeightBounds = bounds;
                flux.groundHeightScaleOffset = scaleOff;
            });

            BindGroundHeightToSimMaterial(flux.fluxSimMaterial, 1.0f, groundTex, bounds, scaleOff);
            BindGroundHeightToSimMaterial(flux.outerFluxSimMaterial, 1.0f, groundTex, bounds, scaleOff);

            AssetDatabase.SaveAssets();
            Debug.Log(string.Format(
                "[VRCWaterCoastlineBaker] Baked Flux Ground Height ({0}x{0}, span={1:F1}m, terrainPx={2}, meshPx={3}) -> {4}",
                safeRes, spanMeters, terrainHits, meshHits, assetPath));
            return groundTex;
        }

        private static void BindGroundHeightToSimMaterial(Material simMat, float mode, Texture tex, Vector4 bounds, Vector4 scaleOff)
        {
            if (simMat == null) return;
            Undo.RecordObject(simMat, "Bind FluxSim Ground Height");
            if (simMat.HasProperty("_UseGroundHeight")) simMat.SetFloat("_UseGroundHeight", mode);
            if (simMat.HasProperty("_GroundHeightTex")) simMat.SetTexture("_GroundHeightTex", tex);
            if (simMat.HasProperty("_GroundHeightBounds")) simMat.SetVector("_GroundHeightBounds", bounds);
            if (simMat.HasProperty("_GroundHeightScaleOffset")) simMat.SetVector("_GroundHeightScaleOffset", scaleOff);
            EditorUtility.SetDirty(simMat);
        }

        /// <summary>
        /// Exact O(W*H) Felzenszwalb-Huttenlocher 2D Signed EDT + separable Gaussian smoothing +
        /// Sobel inward shore normal + 64x64 CPU shoal LUT.
        /// Encodes:
        ///   R  = (signedDistM + 8.0) / 72.0 ([-8m inland .. +64m offshore]; white 1.0 -> +64m)
        ///   G  = Piecewise-Linear Signed Bathymetry & Inland Beach Elevation (waterY - worldY):
        ///        [-2.4m inland elev .. +2.4m shallow] -> [0.00 .. 0.64] (~2.9cm/step, <0.8cm bilinear!)
        ///        [+2.4m .. +24.0m deep seabed]        -> [0.64 .. 1.00] (unbound white 1.0 -> +24.0m!)
        ///   BA = shoreN * 0.5 + 0.5 (unit vector pointing inland)
        /// </summary>
        public static float EncodeSignedCoastDepth(float signedDepthM)
        {
            if (signedDepthM <= 2.4f)
            {
                return Mathf.Clamp((signedDepthM + 2.4f) * (0.64f / 4.8f), 0.0f, 0.64f);
            }
            return Mathf.Clamp(0.64f + (signedDepthM - 2.4f) * (0.36f / 21.6f), 0.64f, 1.0f);
        }

        public static CoastBakeResult BuildSignedSdfFromHeightGrid(
            string assetPath,
            float[] worldHeightGrid,
            bool[] hitValidGrid,
            int res,
            float minX,
            float minZ,
            float spanMeters,
            float waterY,
            float distSigmaMeters,
            float depthSigmaMeters,
            float oceanSurfWidth = 25.0f)
        {
            const float INF = 1e12f;
            float cellMeters = spanMeters / Mathf.Max(res, 1);

            float[] distOutSq = new float[res * res]; // Distance to nearest land (for water pixels)
            float[] distInSq = new float[res * res];  // Distance to nearest water (for land pixels)
            float[] signedDepthRaw = new float[res * res]; // Signed (waterY - worldY): <0 = inland beach elev, >0 = seabed depth
            int landCount = 0;
            int waterCount = 0;

            for (int i = 0; i < res * res; i++)
            {
                bool hasHit = (hitValidGrid == null || hitValidGrid[i]);
                bool isLand = hasHit && (worldHeightGrid[i] >= waterY);
                if (isLand)
                {
                    distOutSq[i] = 0.0f;
                    distInSq[i] = INF;
                    // Preserve exact inland beach elevation up to +2.4m (signedDepth in [-2.4 .. 0.0]) for physical climbing swash!
                    signedDepthRaw[i] = Mathf.Clamp(waterY - worldHeightGrid[i], -2.4f, 0.0f);
                    landCount++;
                }
                else
                {
                    distOutSq[i] = INF;
                    distInSq[i] = 0.0f;
                    float rawD = hasHit ? (waterY - worldHeightGrid[i]) : 24.0f;
                    signedDepthRaw[i] = Mathf.Clamp(rawD, 0.0f, 24.0f);
                    waterCount++;
                }
            }

            ComputeExactEDT2D(distOutSq, res);
            ComputeExactEDT2D(distInSq, res);

            float[] signedDistUnclamped = new float[res * res];
            for (int i = 0; i < res * res; i++)
            {
                if (distOutSq[i] > 0.0f)
                {
                    float dOff = (distOutSq[i] < INF * 0.5f)
                        ? Mathf.Max(0.0f, (Mathf.Sqrt(distOutSq[i]) - 0.5f) * cellMeters)
                        : 64.0f;
                    signedDistUnclamped[i] = Mathf.Min(dOff, 64.0f);
                }
                else
                {
                    float dIn = (distInSq[i] < INF * 0.5f)
                        ? Mathf.Max(0.0f, (Mathf.Sqrt(distInSq[i]) - 0.5f) * cellMeters)
                        : 64.0f;
                    signedDistUnclamped[i] = -Mathf.Min(dIn, 64.0f);
                }
            }

            // Fluid-Flux 3-Way Coastline Split (R = exact anti-staircase shoreline SDF, G = un-sunk ground clearance + smooth bathymetry, BA = wide wave-refraction normal):
            // 1. Tight 0.75px anti-staircase filter keeps distM == 0 locked within <4cm of true waterY on curved islands & beaches!
            float[] signedDistExact = SeparableGaussianBlur(signedDistUnclamped, res, 0.75f);
            // 2. Wide refraction-normal field bends coastal rollers smoothly around headlands & islands without medial-axis kinks!
            float sigmaDistPx = Mathf.Clamp(distSigmaMeters / Mathf.Max(cellMeters, 0.05f), 0.75f, 18.0f);
            float[] signedDistDirField = SeparableGaussianBlur(signedDistUnclamped, res, sigmaDistPx);

            // 3. Edge-Corrected Ground & Bathymetry (offshore trenches NEVER pull beach elevation underground!):
            float sigmaDepthPx = Mathf.Clamp(depthSigmaMeters / Mathf.Max(cellMeters, 0.05f), 0.50f, 6.0f);
            float[] signedDepthTight = SeparableGaussianBlur(signedDepthRaw, res, 0.65f);
            float[] waterWeightedVal = new float[res * res];
            float[] waterWeightMask = new float[res * res];
            for (int i = 0; i < res * res; i++)
            {
                float w = (signedDepthRaw[i] > 0.0f) ? 1.0f : 0.03f;
                waterWeightedVal[i] = Mathf.Max(signedDepthRaw[i], 0.0f) * w;
                waterWeightMask[i] = w;
            }
            float[] waterValBlur = SeparableGaussianBlur(waterWeightedVal, res, sigmaDepthPx);
            float[] waterWBlur = SeparableGaussianBlur(waterWeightMask, res, sigmaDepthPx);

            Texture2D tex = new Texture2D(res, res, TextureFormat.RGBA32, false, true);
            Color[] pixels = new Color[res * res];

            for (int iz = 0; iz < res; iz++)
            {
                int zm = Mathf.Max(iz - 1, 0);
                int zp = Mathf.Min(iz + 1, res - 1);
                for (int ix = 0; ix < res; ix++)
                {
                    int xm = Mathf.Max(ix - 1, 0);
                    int xp = Mathf.Min(ix + 1, res - 1);
                    int idx = iz * res + ix;

                    float sd = signedDistExact[idx];

            // Local 3x3 minimum signedDepth (= highest terrain elevation) prevents any 1-texel shoreline dip under sloped sand,
            // capped to 0.18m lift so +2.4m vertical concrete breakwaters/seawalls NEVER dilate high walls into water texels!
                    float minNeighborDp = signedDepthRaw[idx];
                    minNeighborDp = Mathf.Min(minNeighborDp, signedDepthRaw[iz * res + xm]);
                    minNeighborDp = Mathf.Min(minNeighborDp, signedDepthRaw[iz * res + xp]);
                    minNeighborDp = Mathf.Min(minNeighborDp, signedDepthRaw[zm * res + ix]);
                    minNeighborDp = Mathf.Min(minNeighborDp, signedDepthRaw[zp * res + ix]);
                    float gentleSlopeMinDp = Mathf.Max(signedDepthRaw[idx] - 0.18f, minNeighborDp);

                    float landProtectedDp = Mathf.Min(signedDepthRaw[idx], Mathf.Lerp(signedDepthTight[idx], gentleSlopeMinDp, 0.35f));
                    float offshoreSmoothDp = waterValBlur[idx] / Mathf.Max(waterWBlur[idx], 1e-4f);
                    float seaBlendT = Mathf.Clamp01((sd - 0.08f) / 2.10f);
                    seaBlendT = seaBlendT * seaBlendT * (3.0f - 2.0f * seaBlendT);
                    float signedDp = (landCount == 0) ? offshoreSmoothDp : Mathf.Lerp(landProtectedDp, offshoreSmoothDp, seaBlendT);

                    // Inward shore normal points toward decreasing wide-smoothed signed distance (-grad(signedDistDirField))
                    float gx = signedDistDirField[iz * res + xp] - signedDistDirField[iz * res + xm];
                    float gz = signedDistDirField[zp * res + ix] - signedDistDirField[zm * res + ix];
                    float len = Mathf.Sqrt(gx * gx + gz * gz);
                    float nx = (len > 1e-4f) ? (-gx / len) : -0.7071f;
                    float nz = (len > 1e-4f) ? (-gz / len) : -0.7071f;

                    // R encodes [-8m inland .. +64m offshore]; G encodes piecewise-linear signed depth [-2.4m .. +24.0m]!
                    float rEnc = Mathf.Clamp01((sd + 8.0f) / 72.0f);
                    float gEnc = EncodeSignedCoastDepth(signedDp);
                    pixels[idx] = new Color(rEnc, gEnc, nx * 0.5f + 0.5f, nz * 0.5f + 0.5f);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, false);

            VRCWaterAssetLibrary.EnsureFolderPath(Path.GetDirectoryName(assetPath));
            File.WriteAllBytes(assetPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);

            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
            TextureImporter ti = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (ti != null)
            {
                ti.sRGBTexture = false;
                ti.mipmapEnabled = false;
                ti.filterMode = FilterMode.Bilinear;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.textureCompression = TextureImporterCompression.Uncompressed;
                ti.alphaIsTransparency = false;
                ti.SaveAndReimport();
            }

            // Build 64x64 CPU shoal-damping LUT matching VRCWater_Ocean.cginc shoalVert 1:1
            float shoalOuterM = Mathf.Max(oceanSurfWidth * 1.10f, 24.0f);
            byte[] shoalLut64 = new byte[64 * 64];
            for (int lz = 0; lz < 64; lz++)
            {
                int iz = Mathf.Clamp(Mathf.RoundToInt((lz / 63.0f) * (res - 1)), 0, res - 1);
                for (int lx = 0; lx < 64; lx++)
                {
                    int ix = Mathf.Clamp(Mathf.RoundToInt((lx / 63.0f) * (res - 1)), 0, res - 1);
                    int idx = iz * res + ix;
                    float dOff = Mathf.Max(0.0f, signedDistExact[idx]);
                    float dp = (landCount == 0) ? 24.0f : Mathf.Max(0.0f, waterValBlur[idx] / Mathf.Max(waterWBlur[idx], 1e-4f));
                    float shoal = SmoothStep01(2.8f, shoalOuterM, dOff) * SmoothStep01(0.40f, 5.8f, dp);
                    shoalLut64[lz * 64 + lx] = (byte)Mathf.Clamp(Mathf.RoundToInt(shoal * 255.0f), 0, 255);
                }
            }

            CoastBakeResult outRes = new CoastBakeResult();
            outRes.coastSdfTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
            outRes.coastBounds = new Vector4(minX, minZ, 1.0f / Mathf.Max(spanMeters, 1.0f), 1.0f / Mathf.Max(spanMeters, 1.0f));
            outRes.shoalLut64 = shoalLut64;
            outRes.scannedLandPixels = landCount;
            outRes.scannedWaterPixels = waterCount;
            return outRes;
        }

        public static void BindCoastlineResultToRig(
            DiscoveredWaterRig rig,
            CoastBakeResult res,
            float waterY,
            bool ensureWetSandVolume,
            string texFolder)
        {
            if (rig == null || !rig.IsValid || res.coastSdfTexture == null)
            {
                return;
            }

            Material waterMat = rig.waterRenderer.sharedMaterial;
            Undo.RecordObject(waterMat, "Bind Baked Coastline SDF");
            if (waterMat.HasProperty("_OceanCoastSDFTex")) waterMat.SetTexture("_OceanCoastSDFTex", res.coastSdfTexture);
            if (waterMat.HasProperty("_OceanCoastBounds")) waterMat.SetVector("_OceanCoastBounds", res.coastBounds);
            EditorUtility.SetDirty(waterMat);

            if (rig.underwaterRenderer != null && rig.underwaterRenderer.sharedMaterial != null)
            {
                Material underMat = rig.underwaterRenderer.sharedMaterial;
                Undo.RecordObject(underMat, "Bind Coastline SDF to Underwater");
                if (underMat.HasProperty("_OceanCoastSDFTex")) underMat.SetTexture("_OceanCoastSDFTex", res.coastSdfTexture);
                if (underMat.HasProperty("_OceanCoastBounds")) underMat.SetVector("_OceanCoastBounds", res.coastBounds);
                EditorUtility.SetDirty(underMat);
            }

            if (rig.waterZone != null)
            {
                VRCWaterAssetLibrary.MutateUdonProxySafe(rig.waterZone, () =>
                {
                    Undo.RecordObject(rig.waterZone, "Bind Coastline LUT to VRCWaterZone");
                    rig.waterZone.oceanCoastBounds = res.coastBounds;
                    rig.waterZone.oceanShoalLut64 = res.shoalLut64;
                });
            }

            // Wave 2 Track 4: Auto-bind Coastline SDF (Mode 2) into VRCWaterFluxController so interactive ripples
            // automatically reflect & refract around arbitrary islands, rocks, beaches & breakwaters!
            if (rig.fluxController != null && rig.fluxController.groundHeightMode != 1)
            {
                VRCWaterFluxController flux = rig.fluxController;
                Vector4 scaleOff = new Vector4(1.0f, 0.0f, waterY, flux.terrainObstacleReflectivity);
                VRCWaterAssetLibrary.MutateUdonProxySafe(flux, () =>
                {
                    Undo.RecordObject(flux, "Bind Coastline SDF to FluxController");
                    flux.groundHeightTexture = res.coastSdfTexture;
                    flux.groundHeightMode = 2;
                    flux.groundHeightBounds = res.coastBounds;
                    flux.groundHeightScaleOffset = scaleOff;
                });

                BindGroundHeightToSimMaterial(flux.fluxSimMaterial, 2.0f, res.coastSdfTexture, res.coastBounds, scaleOff);
                BindGroundHeightToSimMaterial(flux.outerFluxSimMaterial, 2.0f, res.coastSdfTexture, res.coastBounds, scaleOff);
            }

            // Update any VRCWater/EnvironmentWetSurface materials in scene so rocks & piers sync coastal swash memory!
            Renderer[] allRenderers = Object.FindObjectsOfType<Renderer>();
            for (int i = 0; i < allRenderers.Length; i++)
            {
                Material m = allRenderers[i].sharedMaterial;
                if (VRCWaterRigBuilder.OwnsWetMaterial(m, waterMat))
                {
                    Undo.RecordObject(m, "Bind Wet Coastline");
                    if (m.HasProperty("_OceanCoastSDFTex")) m.SetTexture("_OceanCoastSDFTex", res.coastSdfTexture);
                    if (m.HasProperty("_OceanCoastBounds")) m.SetVector("_OceanCoastBounds", res.coastBounds);
                    if (waterMat.HasProperty("_OceanSwellAmplitude") && m.HasProperty("_OceanWetSwellAmplitude"))
                        m.SetFloat("_OceanWetSwellAmplitude", waterMat.GetFloat("_OceanSwellAmplitude"));
                    if (waterMat.HasProperty("_OceanSwellLength") && m.HasProperty("_OceanWetSwellLength"))
                        m.SetFloat("_OceanWetSwellLength", waterMat.GetFloat("_OceanSwellLength"));
                    if (waterMat.HasProperty("_OceanSwellSpeed") && m.HasProperty("_OceanWetSwellSpeed"))
                        m.SetFloat("_OceanWetSwellSpeed", waterMat.GetFloat("_OceanSwellSpeed"));
                    if (waterMat.HasProperty("_OceanWindDirection") && m.HasProperty("_OceanWetWindDirection"))
                        m.SetFloat("_OceanWetWindDirection", waterMat.GetFloat("_OceanWindDirection"));
                    if (waterMat.HasProperty("_OceanSurfIntensity") && m.HasProperty("_OceanSurfIntensity"))
                        m.SetFloat("_OceanSurfIntensity", waterMat.GetFloat("_OceanSurfIntensity"));
                    if (waterMat.HasProperty("_OceanSwashRunup") && m.HasProperty("_OceanSwashRunup"))
                        m.SetFloat("_OceanSwashRunup", waterMat.GetFloat("_OceanSwashRunup"));
                    EditorUtility.SetDirty(m);
                }
            }

            if (ensureWetSandVolume && rig.root != null)
            {
                string matFolder = texFolder.EndsWith("/Textures")
                    ? (texFolder.Substring(0, texFolder.Length - "/Textures".Length) + "/Materials")
                    : texFolder;
                VRCWaterAssetLibrary.EnsureFolderPath(matFolder);
                CreateOrUpdateCoastalWetSandVolume(
                    rig.root.transform,
                    matFolder + "/M_VRCWater_CoastalWetSand.mat",
                    waterMat,
                    res.coastSdfTexture,
                    res.coastBounds,
                    waterY);
            }

            AssetDatabase.SaveAssets();
            // Re-warm ocean FFT RenderTextures AFTER AssetDatabase.SaveAssets() so reimported RTs immediately
            // display live 3D JONSWAP waves instead of cleared (0,0,0,1) buffers, and invalidate Studio H0 cache!
            if (rig.oceanController != null)
            {
                VRCWaterAssetLibrary.WarmupOceanFFTPreview(rig.oceanController, 6);
                VRCWaterControlWindow.InvalidateEditOceanPreview();
            }
            SceneView.RepaintAll();
        }

        /// <summary>
        /// Creates or updates the Plan A universal CoastalWetSandVolume (works on BOTH Unity Terrain and arbitrary Meshes!).
        /// </summary>
        public static MeshRenderer CreateOrUpdateCoastalWetSandVolume(
            Transform parent,
            string matAssetPath,
            Material waterMat,
            Texture2D coastSdfTex,
            Vector4 coastBounds,
            float waterY)
        {
            Shader wetSandShader = Shader.Find(VRCWaterAssetLibrary.CoastalWetSandShaderName);
            if (wetSandShader == null)
            {
                Debug.LogWarning("[VRCWaterCoastlineBaker] Missing shader: " + VRCWaterAssetLibrary.CoastalWetSandShaderName);
                return null;
            }

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matAssetPath);
            if (mat == null)
            {
                mat = new Material(wetSandShader);
                AssetDatabase.CreateAsset(mat, matAssetPath);
            }
            else
            {
                mat.shader = wetSandShader;
            }

            mat.SetFloat("_WaterLevel", waterY);
            mat.SetColor("_WetDarkeningTint", new Color(0.46f, 0.43f, 0.39f, 1.0f));
            mat.SetFloat("_WetDarkeningStrength", 0.86f);
            mat.SetFloat("_WetGlossStrength", 0.88f);
            mat.SetFloat("_WetSmoothness", 0.91f);
            mat.SetFloat("_WetMaxElevation", 1.65f);
            mat.SetTexture("_OceanCoastSDFTex", coastSdfTex);
            mat.SetVector("_OceanCoastBounds", coastBounds);
            if (waterMat != null)
            {
                if (waterMat.HasProperty("_OceanWindDirection")) mat.SetFloat("_OceanWindDirection", waterMat.GetFloat("_OceanWindDirection"));
                if (waterMat.HasProperty("_OceanSurfIntensity")) mat.SetFloat("_OceanSurfIntensity", waterMat.GetFloat("_OceanSurfIntensity"));
                if (waterMat.HasProperty("_OceanSwashRunup")) mat.SetFloat("_OceanSwashRunup", waterMat.GetFloat("_OceanSwashRunup"));
                if (waterMat.HasProperty("_WaveTimeScale")) mat.SetFloat("_WaveTimeScale", waterMat.GetFloat("_WaveTimeScale"));
                if (waterMat.HasProperty("_OceanBioluminescence") && mat.HasProperty("_OceanBioluminescence"))
                    mat.SetFloat("_OceanBioluminescence", waterMat.GetFloat("_OceanBioluminescence"));
                if (waterMat.HasProperty("_OceanBioColor") && mat.HasProperty("_OceanBioColor"))
                    mat.SetColor("_OceanBioColor", waterMat.GetColor("_OceanBioColor"));
            }
            EditorUtility.SetDirty(mat);

            Transform existingT = (parent != null) ? parent.Find("CoastalWetSandVolume") : null;
            GameObject volGO = (existingT != null) ? existingT.gameObject : null;
            if (volGO == null)
            {
                volGO = GameObject.CreatePrimitive(PrimitiveType.Cube);
                volGO.name = "CoastalWetSandVolume";
                if (parent != null) volGO.transform.SetParent(parent, false);
                Collider col = volGO.GetComponent<Collider>();
                if (col != null) Object.DestroyImmediate(col);
            }

            float spanX = (coastBounds.z > 1e-6f) ? (1.0f / coastBounds.z) : 420.0f;
            float spanZ = (coastBounds.w > 1e-6f) ? (1.0f / coastBounds.w) : 420.0f;
            float cx = coastBounds.x + spanX * 0.5f;
            float cz = coastBounds.y + spanZ * 0.5f;

            volGO.transform.position = new Vector3(cx, waterY + 12.0f, cz);
            volGO.transform.localScale = new Vector3(spanX + 4.0f, 38.0f, spanZ + 4.0f);
            volGO.layer = 4; // Water layer (excluded from coast baking & standard raycasts)

            MeshRenderer mr = volGO.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            EditorUtility.SetDirty(volGO);
            return mr;
        }

        /// <summary>
        /// Syncs surf intensity, swash runup, wind direction, and Pingtan Blue Tears from the ocean surface material
        /// onto its sibling CoastalWetSandVolume so receding wet beach sand stays 1:1 locked to ocean presets and sliders.
        /// </summary>
        public static void SyncCoastalWetSandFromSurface(Transform rigRoot, Material waterMat)
        {
            if (waterMat == null) return;
            MeshRenderer wetMr = null;
            if (rigRoot != null)
            {
                Transform t = rigRoot.Find("CoastalWetSandVolume");
                if (t != null) wetMr = t.GetComponent<MeshRenderer>();
            }
            if (wetMr != null && wetMr.sharedMaterial != null)
            {
                ApplySurfaceParamsToWetSandMat(wetMr.sharedMaterial, waterMat);
                return;
            }

        }

        /// <summary>
        /// Backward-compatible wrapper delegating full CoastalWetSand synchronization from ocean surface material.
        /// </summary>
        public static void SyncCoastalWetSandBioluminescence(Transform rigRoot, Material waterMat)
        {
            SyncCoastalWetSandFromSurface(rigRoot, waterMat);
        }

        private static void ApplySurfaceParamsToWetSandMat(Material wetMat, Material waterMat)
        {
            if (wetMat == null || waterMat == null) return;
            bool changed = false;

            if (waterMat.HasProperty("_OceanWindDirection") && wetMat.HasProperty("_OceanWindDirection"))
                changed |= !Mathf.Approximately(wetMat.GetFloat("_OceanWindDirection"), waterMat.GetFloat("_OceanWindDirection"));
            if (waterMat.HasProperty("_OceanSurfIntensity") && wetMat.HasProperty("_OceanSurfIntensity"))
                changed |= !Mathf.Approximately(wetMat.GetFloat("_OceanSurfIntensity"), waterMat.GetFloat("_OceanSurfIntensity"));
            if (waterMat.HasProperty("_OceanSwashRunup") && wetMat.HasProperty("_OceanSwashRunup"))
                changed |= !Mathf.Approximately(wetMat.GetFloat("_OceanSwashRunup"), waterMat.GetFloat("_OceanSwashRunup"));
            if (waterMat.HasProperty("_OceanBioluminescence") && wetMat.HasProperty("_OceanBioluminescence"))
                changed |= !Mathf.Approximately(wetMat.GetFloat("_OceanBioluminescence"), waterMat.GetFloat("_OceanBioluminescence"));
            if (waterMat.HasProperty("_OceanBioColor") && wetMat.HasProperty("_OceanBioColor"))
                changed |= (wetMat.GetColor("_OceanBioColor") != waterMat.GetColor("_OceanBioColor"));
            if (!changed) return;

            Undo.RecordObject(wetMat, "Sync Coastal WetSand From Surface");
            if (waterMat.HasProperty("_OceanWindDirection") && wetMat.HasProperty("_OceanWindDirection"))
                wetMat.SetFloat("_OceanWindDirection", waterMat.GetFloat("_OceanWindDirection"));
            if (waterMat.HasProperty("_OceanSurfIntensity") && wetMat.HasProperty("_OceanSurfIntensity"))
                wetMat.SetFloat("_OceanSurfIntensity", waterMat.GetFloat("_OceanSurfIntensity"));
            if (waterMat.HasProperty("_OceanSwashRunup") && wetMat.HasProperty("_OceanSwashRunup"))
                wetMat.SetFloat("_OceanSwashRunup", waterMat.GetFloat("_OceanSwashRunup"));
            if (waterMat.HasProperty("_OceanBioluminescence") && wetMat.HasProperty("_OceanBioluminescence"))
                wetMat.SetFloat("_OceanBioluminescence", waterMat.GetFloat("_OceanBioluminescence"));
            if (waterMat.HasProperty("_OceanBioColor") && wetMat.HasProperty("_OceanBioColor"))
                wetMat.SetColor("_OceanBioColor", waterMat.GetColor("_OceanBioColor"));
            EditorUtility.SetDirty(wetMat);
        }

        private static string ResolveRigTextureFolder(Material waterMat, string rigName)
        {
            string matPath = (waterMat != null) ? AssetDatabase.GetAssetPath(waterMat).Replace("\\", "/") : "";
            string folder = !string.IsNullOrEmpty(matPath) ? Path.GetDirectoryName(matPath).Replace("\\", "/") : "";
            if (string.IsNullOrEmpty(folder) || folder.StartsWith("Packages/"))
            {
                folder = VRCWaterAssetLibrary.MakeUniqueInstanceFolder((string.IsNullOrEmpty(rigName) ? "Ocean" : rigName) + "_Coast");
            }
            if (folder.EndsWith("/Materials"))
            {
                return folder.Substring(0, folder.Length - "/Materials".Length) + "/Textures";
            }
            return folder + "/Textures";
        }

        // Exact O(N) Felzenszwalb-Huttenlocher 2D Euclidean Distance Transform
        private static void ComputeExactEDT2D(float[] grid, int n)
        {
            float[] f = new float[n];
            float[] d = new float[n];
            int[] v = new int[n];
            float[] z = new float[n + 1];

            for (int y = 0; y < n; y++)
            {
                int row = y * n;
                for (int x = 0; x < n; x++) f[x] = grid[row + x];
                EDT1D(f, d, v, z, n);
                for (int x = 0; x < n; x++) grid[row + x] = d[x];
            }
            for (int x = 0; x < n; x++)
            {
                for (int y = 0; y < n; y++) f[y] = grid[y * n + x];
                EDT1D(f, d, v, z, n);
                for (int y = 0; y < n; y++) grid[y * n + x] = d[y];
            }
        }

        private static void EDT1D(float[] f, float[] d, int[] v, float[] z, int n)
        {
            const float InfGuard = 1e11f;
            int k = 0;
            v[0] = 0;
            z[0] = -1e20f;
            z[1] = 1e20f;

            for (int q = 1; q < n; q++)
            {
                float fq = f[q];
                if (fq >= InfGuard) continue;

                float s;
                while (true)
                {
                    int vk = v[k];
                    float fvk = f[vk];
                    if (fvk >= InfGuard)
                    {
                        v[0] = q;
                        z[0] = -1e20f;
                        z[1] = 1e20f;
                        k = 0;
                        goto NextQ;
                    }
                    s = ((fq + q * q) - (fvk + vk * vk)) / (2.0f * (q - vk));
                    if (s <= z[k])
                    {
                        k--;
                        if (k < 0)
                        {
                            k = 0;
                            v[0] = q;
                            z[0] = -1e20f;
                            z[1] = 1e20f;
                            goto NextQ;
                        }
                    }
                    else
                    {
                        break;
                    }
                }
                k++;
                v[k] = q;
                z[k] = s;
                z[k + 1] = 1e20f;
            NextQ: ;
            }

            if (f[v[0]] >= InfGuard)
            {
                for (int q = 0; q < n; q++) d[q] = 1e12f;
                return;
            }

            k = 0;
            for (int q = 0; q < n; q++)
            {
                while (z[k + 1] < q) k++;
                float diff = q - v[k];
                d[q] = diff * diff + f[v[k]];
            }
        }

        private static float[] SeparableGaussianBlur(float[] src, int n, float sigma)
        {
            int radius = Mathf.Clamp(Mathf.CeilToInt(sigma * 2.5f), 1, 24);
            float[] kernel = new float[radius * 2 + 1];
            float inv2s2 = 1.0f / (2.0f * sigma * sigma);
            float kSum = 0.0f;
            for (int i = -radius; i <= radius; i++)
            {
                float w = Mathf.Exp(-(i * i) * inv2s2);
                kernel[i + radius] = w;
                kSum += w;
            }
            for (int i = 0; i < kernel.Length; i++) kernel[i] /= kSum;

            float[] tmp = new float[n * n];
            float[] dst = new float[n * n];

            for (int y = 0; y < n; y++)
            {
                int row = y * n;
                for (int x = 0; x < n; x++)
                {
                    float acc = 0.0f;
                    for (int k = -radius; k <= radius; k++)
                    {
                        int sx = Mathf.Clamp(x + k, 0, n - 1);
                        acc += src[row + sx] * kernel[k + radius];
                    }
                    tmp[row + x] = acc;
                }
            }
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float acc = 0.0f;
                    for (int k = -radius; k <= radius; k++)
                    {
                        int sy = Mathf.Clamp(y + k, 0, n - 1);
                        acc += tmp[sy * n + x] * kernel[k + radius];
                    }
                    dst[y * n + x] = acc;
                }
            }
            return dst;
        }

        private static float SmoothStep01(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / Mathf.Max(edge1 - edge0, 1e-6f));
            return t * t * (3.0f - 2.0f * t);
        }
    }
}
