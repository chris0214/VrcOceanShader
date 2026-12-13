using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UdonSharp;
using UdonSharpEditor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using VRCWater.Udon;

namespace VRCWater.Editor
{
    public enum WaterQualityTier
    {
        Performance = 0,
        High = 1
    }

    /// <summary>
    /// Shared open-source core asset library for VRCWaterSystem.
    /// Keeps all reusable procedural textures (Foam Lace, Liquid Splash SDF, 64^3 3D Steam Volume)
    /// cleanly inside Assets/VRCWaterSystem/Textures/ so deleting Demo/ never breaks any user world.
    /// Also resets transient Play-Mode global shader uniforms on Edit-Mode return / scene change.
    /// </summary>
    [InitializeOnLoad]
    public static class VRCWaterAssetLibrary
    {
        public const string SystemRoot = "Assets/VRCWaterSystem";
        public const string SharedTexturesRoot = SystemRoot + "/Textures";
        public const string InstancesRoot = "Assets/VRCWaterInstances";
        public const string FluxSimShaderName = "VRCWater/Internal/FluxSim";
        public const string OceanFftShaderName = "VRCWater/Internal/OceanFFT";
        public const string CoastBakeHeightShaderName = "VRCWater/Internal/CoastBakeHeight";
        public const string CoastalWetSandShaderName = "VRCWater/CoastalWetSand";
        public const string CutMaskShaderName = "VRCWater/CutMask";
        public const string AquariumSideShaderName = "VRCWater/AquariumSide";
        public const string UnderwaterSpotlightShaderName = "VRCWater/UnderwaterSpotlight";
        public const string PoolWaveSimShaderName = "VRCWater/Internal/PoolWaveSim";

        static VRCWaterAssetLibrary()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
            EditorSceneManager.sceneOpened -= OnSceneOpened;
            EditorSceneManager.sceneOpened += OnSceneOpened;
            if (!EditorApplication.isPlayingOrWillChangePlaymode)
            {
                ResetTransientShaderGlobals();
            }
        }

        private const string PlayModeFftSnapshotKey = "VRCWater_PlayModeFftMatSnapshot_v1";

        private static void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.ExitingEditMode)
            {
                SnapshotOceanFftMaterialsBeforePlay();
            }
            else if (state == PlayModeStateChange.EnteredEditMode)
            {
                RestoreOceanFftMaterialsAfterPlay();
                ResetTransientShaderGlobals();
            }
        }

        private static void SnapshotOceanFftMaterialsBeforePlay()
        {
            VRCWaterOceanFFTController[] ctrls = Object.FindObjectsOfType<VRCWaterOceanFFTController>(true);
            if (ctrls == null || ctrls.Length == 0)
            {
                SessionState.EraseString(PlayModeFftSnapshotKey);
                return;
            }
            var seen = new HashSet<string>();
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < ctrls.Length; i++)
            {
                VRCWaterOceanFFTController c = ctrls[i];
                if (c == null || c.oceanFftMaterial == null || c.oceanFftMaterial.shader == null) continue;
                Material mat = c.oceanFftMaterial;
                if (EditorUtility.IsDirty(mat)) continue;
                string path = AssetDatabase.GetAssetPath(mat);
                if (string.IsNullOrEmpty(path) || !seen.Add(path)) continue;

                if (sb.Length > 0) sb.Append('\n');
                sb.Append(path);
                Shader sh = mat.shader;
                int pCount = ShaderUtil.GetPropertyCount(sh);
                for (int p = 0; p < pCount; p++)
                {
                    ShaderUtil.ShaderPropertyType pType = ShaderUtil.GetPropertyType(sh, p);
                    string pName = ShaderUtil.GetPropertyName(sh, p);
                    if (pType == ShaderUtil.ShaderPropertyType.Float || pType == ShaderUtil.ShaderPropertyType.Range)
                    {
                        sb.Append('|').Append('F').Append(pName).Append('=')
                          .Append(mat.GetFloat(pName).ToString("R", System.Globalization.CultureInfo.InvariantCulture));
                    }
                    else if (pType == ShaderUtil.ShaderPropertyType.TexEnv)
                    {
                        Texture tex = mat.GetTexture(pName);
                        string texPath = (tex != null) ? AssetDatabase.GetAssetPath(tex) : "";
                        sb.Append('|').Append('T').Append(pName).Append('=').Append(texPath);
                    }
                }
            }
            if (sb.Length > 0) SessionState.SetString(PlayModeFftSnapshotKey, sb.ToString());
            else SessionState.EraseString(PlayModeFftSnapshotKey);
        }

        private static void RestoreOceanFftMaterialsAfterPlay()
        {
            string raw = SessionState.GetString(PlayModeFftSnapshotKey, "");
            SessionState.EraseString(PlayModeFftSnapshotKey);
            if (string.IsNullOrEmpty(raw)) return;

            string[] lines = raw.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                if (string.IsNullOrEmpty(lines[i])) continue;
                string[] parts = lines[i].Split('|');
                if (parts.Length < 1) continue;
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(parts[0]);
                if (mat == null) continue;

                for (int k = 1; k < parts.Length; k++)
                {
                    string entry = parts[k];
                    if (entry.Length < 3) continue;
                    char kind = entry[0];
                    int eq = entry.IndexOf('=');
                    if (eq <= 1) continue;
                    string pName = entry.Substring(1, eq - 1);
                    string pVal = entry.Substring(eq + 1);
                    if (!mat.HasProperty(pName)) continue;

                    if (kind == 'F')
                    {
                        if (float.TryParse(pVal, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float fVal))
                        {
                            mat.SetFloat(pName, fVal);
                        }
                    }
                    else if (kind == 'T')
                    {
                        Texture tex = string.IsNullOrEmpty(pVal) ? null : AssetDatabase.LoadAssetAtPath<Texture>(pVal);
                        mat.SetTexture(pName, tex);
                    }
                }
                EditorUtility.ClearDirty(mat);
            }
        }

        private static void OnSceneOpened(Scene scene, OpenSceneMode mode)
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode)
            {
                ResetTransientShaderGlobals();
            }
        }

        /// <summary>
        /// Clears runtime-only _UdonVRCWater_* global uniforms so exiting Play Mode or opening
        /// another scene never leaves a stale FluxArea square or stuck lens-wetness overlay in Edit Mode.
        /// </summary>
        public static void ResetTransientShaderGlobals()
        {
            Shader.SetGlobalVector("_UdonVRCWater_FluxArea", Vector4.zero);
            Shader.SetGlobalFloat("_UdonVRCWater_LensWetness", 0.0f);
            Shader.SetGlobalFloat("_UdonVRCWater_WaterLevel", 0.0f);
            Shader.SetGlobalTexture("_UdonVRCWater_FluxTex", null);
            Shader.SetGlobalTexture("_UdonVRCWater_OuterFluxTex", null);
            Shader.SetGlobalVector("_UdonVRCWater_OuterFluxArea", Vector4.zero);
            Shader.SetGlobalVector("_UdonVRCWater_FluxMode", Vector4.zero);
            Shader.SetGlobalVector("_UdonVRCWater_DepthCamPos", Vector4.zero);
            Shader.SetGlobalTexture("_UdonVRCWater_OceanDispTex", null);
            Shader.SetGlobalTexture("_UdonVRCWater_OceanNormalFoamTex", null);
            Shader.SetGlobalVector("_UdonVRCWater_OceanParams", Vector4.zero);
            Shader.SetGlobalTexture("_UdonVRCWater_OceanMacroDispTex", null);
            Shader.SetGlobalTexture("_UdonVRCWater_OceanMacroNormTex", null);
            Shader.SetGlobalVector("_UdonVRCWater_OceanMacroParams", Vector4.zero);
            Shader.SetGlobalTexture("_UdonVRCWater_OceanDetailDispTex", null);
            Shader.SetGlobalTexture("_UdonVRCWater_OceanDetailNormTex", null);
            Shader.SetGlobalVector("_UdonVRCWater_OceanDetailParams", Vector4.zero);
            for (int i = 0; i < 4; i++)
            {
                Shader.SetGlobalVector("_UdonVRCWater_ShadowHull" + i, Vector4.zero);
                Shader.SetGlobalVector("_UdonVRCWater_ShadowRot" + i, Vector4.zero);
            }
        }

        public static string ResolveSystemRoot()
        {
            if (AssetDatabase.IsValidFolder(SystemRoot + "/Shaders") && AssetDatabase.IsValidFolder(SystemRoot + "/Udon"))
            {
                return SystemRoot;
            }
            string[] guids = AssetDatabase.FindAssets("VRCWater_Surface t:Shader");
            if (guids != null && guids.Length > 0)
            {
                string p = AssetDatabase.GUIDToAssetPath(guids[0]).Replace("\\", "/");
                int idx = p.IndexOf("/Shaders/");
                if (idx > 0) return p.Substring(0, idx);
            }
            return SystemRoot;
        }

        public static string GetWritableDemoRoot(string demoFolderName)
        {
            string root = ResolveSystemRoot();
            if (root.StartsWith("Packages/"))
            {
                return "Assets/VRCWaterDemos/" + demoFolderName;
            }
            return root + "/" + demoFolderName;
        }

        public static string GetWritableSharedTexturesRoot()
        {
            string root = ResolveSystemRoot();
            if (root.StartsWith("Packages/"))
            {
                return InstancesRoot + "/SharedTextures";
            }
            return root + "/Textures";
        }

        private static T TryLoadPackagedSharedAsset<T>(string fileName) where T : UnityEngine.Object
        {
            string pkgPath = ResolveSystemRoot() + "/Textures/" + fileName;
            return AssetDatabase.LoadAssetAtPath<T>(pkgPath);
        }

        public static void EnsureFolderPath(string assetFolder)
        {
            if (string.IsNullOrEmpty(assetFolder)) return;
            string normalized = assetFolder.Replace("\\", "/").TrimEnd('/');
            if (AssetDatabase.IsValidFolder(normalized)) return;

            string[] parts = normalized.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }
                current = next;
            }
        }

        public static string MakeUniqueInstanceFolder(string rawName)
        {
            EnsureFolderPath(InstancesRoot);
            string safe = SanitizeAssetName(string.IsNullOrEmpty(rawName) ? "WaterBody" : rawName);
            string candidate = InstancesRoot + "/" + safe;
            int suffix = 2;
            while (AssetDatabase.IsValidFolder(candidate))
            {
                candidate = InstancesRoot + "/" + safe + "_" + suffix;
                suffix++;
            }
            EnsureFolderPath(candidate);
            return candidate;
        }

        public static string SanitizeAssetName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "WaterBody";
            char[] invalid = Path.GetInvalidFileNameChars();
            string s = raw.Trim();
            for (int i = 0; i < invalid.Length; i++)
            {
                s = s.Replace(invalid[i], '_');
            }
            s = s.Replace(' ', '_').Replace('/', '_').Replace('\\', '_');
            return string.IsNullOrEmpty(s) ? "WaterBody" : s;
        }

        public static Texture2D GetOrCreateFoamLaceTexture()
        {
            Texture2D pkg = TryLoadPackagedSharedAsset<Texture2D>("T_VRCWater_FoamLace.png");
            if (pkg != null && pkg.width >= 512) return pkg;
            string texDir = GetWritableSharedTexturesRoot();
            EnsureFolderPath(texDir);
            string pngPath = texDir + "/T_VRCWater_FoamLace.png";
            Texture2D existing = AssetDatabase.LoadAssetAtPath<Texture2D>(pngPath);
            // Auto-upgrade any legacy broken 256x256 solid-white texture generated before the SmoothStep01 fix!
            if (existing != null && existing.width >= 512) return existing;

            const int size = 512;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true, true);
            Color[] pixels = new Color[size * size];
            const float twoPi = 6.2831853f;

            for (int y = 0; y < size; y++)
            {
                float v = (y + 0.5f) / size;
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size;
                    // Mild periodic organic warp curves Voronoi walls into natural frothy bubble webs
                    float wu = Mathf.Sin(v * twoPi * 3.0f + 0.7f) * 0.012f + Mathf.Cos((u * 5.0f - v * 4.0f) * twoPi) * 0.007f;
                    float wv = Mathf.Cos(u * twoPi * 3.0f - 1.1f) * 0.012f + Mathf.Sin((v * 5.0f + u * 4.0f) * twoPi) * 0.007f;
                    float uw = Mathf.Repeat(u + wu, 1.0f);
                    float vw = Mathf.Repeat(v + wv, 1.0f);

                    float w1 = TileableWorleyEdge(uw, vw, 8, 0.20f);
                    float w2 = TileableWorleyEdge(uw, vw, 18, 0.22f);
                    float w3 = TileableWorleyEdge(uw, vw, 36, 0.26f);
                    float lace = Mathf.Clamp01(w1 * 0.52f + w2 * 0.34f + w3 * 0.24f);
                    pixels[y * size + x] = new Color(lace, lace, lace, 1f);
                }
            }
            tex.SetPixels(pixels);
            tex.Apply();
            File.WriteAllBytes(pngPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(pngPath, ImportAssetOptions.ForceUpdate);

            TextureImporter imp = AssetImporter.GetAtPath(pngPath) as TextureImporter;
            if (imp != null)
            {
                imp.sRGBTexture = false;
                imp.wrapMode = TextureWrapMode.Repeat;
                imp.anisoLevel = 8;
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(pngPath);
        }

        public static Texture2D GetOrCreateSplashLiquidSDFTexture()
        {
            Texture2D pkg = TryLoadPackagedSharedAsset<Texture2D>("T_VRCWater_SplashSDF.png");
            if (pkg != null) return pkg;
            string texDir = GetWritableSharedTexturesRoot();
            EnsureFolderPath(texDir);
            string pngPath = texDir + "/T_VRCWater_SplashSDF.png";
            Texture2D existing = AssetDatabase.LoadAssetAtPath<Texture2D>(pngPath);
            if (existing != null) return existing;

            const int size = 256;
            float[] field = new float[size * size];
            float[] froth = new float[size * size];

            for (int y = 0; y < size; y++)
            {
                float v = (float)y / size;
                for (int x = 0; x < size; x++)
                {
                    float u = (float)x / size;
                    float c1 = TileableWorleyCellDist(u, v, 5);
                    float c2 = TileableWorleyCellDist(u, v, 11);
                    field[y * size + x] = Mathf.Clamp01(1.05f - (c1 * 0.68f + c2 * 0.42f));
                    froth[y * size + x] = TileableWorleyEdge(u, v, 16);
                }
            }

            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true, true);
            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                int yU = (y + 1) % size;
                int yD = (y - 1 + size) % size;
                for (int x = 0; x < size; x++)
                {
                    int xR = (x + 1) % size;
                    int xL = (x - 1 + size) % size;
                    float dx = (field[y * size + xR] - field[y * size + xL]) * 2.5f;
                    float dy = (field[yU * size + x] - field[yD * size + x]) * 2.5f;
                    pixels[y * size + x] = new Color(
                        field[y * size + x],
                        Mathf.Clamp01(dx * 0.5f + 0.5f),
                        Mathf.Clamp01(dy * 0.5f + 0.5f),
                        froth[y * size + x]);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            File.WriteAllBytes(pngPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(pngPath, ImportAssetOptions.ForceUpdate);

            TextureImporter imp = AssetImporter.GetAtPath(pngPath) as TextureImporter;
            if (imp != null)
            {
                imp.sRGBTexture = false;
                imp.wrapMode = TextureWrapMode.Repeat;
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(pngPath);
        }

        /// <summary>
        /// Clean-Room MIT 64-Frame (8x8 SubUV, 1024x1024) Ballistic Liquid Eruption Crown Flipbook:
        /// Simulates 18 radiating gravity-arced liquid jets, Rayleigh-Taylor tearing web cavities,
        /// and 44 detached falling droplets into paired Alpha/Thickness/Froth (A) & 3D Normal (N) atlases.
        /// </summary>
        public static void GetOrCreateSplashCrownFlipbookTextures(
            out Texture2D crownAtlasA,
            out Texture2D crownAtlasN,
            bool forceRegenerate = false)
        {
            if (!forceRegenerate)
            {
                Texture2D pkgA = TryLoadPackagedSharedAsset<Texture2D>("T_VRCWater_SplashCrown_A.png");
                Texture2D pkgN = TryLoadPackagedSharedAsset<Texture2D>("T_VRCWater_SplashCrown_N.png");
                if (pkgA != null && pkgN != null && pkgA.width >= 1024 && pkgN.width >= 1024)
                {
                    crownAtlasA = pkgA;
                    crownAtlasN = pkgN;
                    return;
                }
            }
            string texDir = GetWritableSharedTexturesRoot();
            EnsureFolderPath(texDir);
            string pathA = texDir + "/T_VRCWater_SplashCrown_A.png";
            string pathN = texDir + "/T_VRCWater_SplashCrown_N.png";

            Texture2D exA = AssetDatabase.LoadAssetAtPath<Texture2D>(pathA);
            Texture2D exN = AssetDatabase.LoadAssetAtPath<Texture2D>(pathN);
            if (!forceRegenerate && exA != null && exN != null && exA.width >= 1024 && exN.width >= 1024)
            {
                crownAtlasA = exA;
                crownAtlasN = exN;
                return;
            }

            const int Grid = 8;
            const int Cell = 128;
            const int AtlasSize = Grid * Cell; // 1024x1024
            const float InvCell = 1.0f / Cell;

            Color32[] pixA = new Color32[AtlasSize * AtlasSize];
            Color32[] pixN = new Color32[AtlasSize * AtlasSize];
            float[] thick = new float[Cell * Cell];
            float[] froth = new float[Cell * Cell];

            // Deterministic ballistic parameters for 24 organically-clustered arching liquid plumes + 56 pinched droplets
            const int JetCount = 24;
            float[] jBaseX = new float[JetCount];
            float[] jVx = new float[JetCount];
            float[] jVy = new float[JetCount];
            float[] jRad = new float[JetCount];
            float[] jPhase = new float[JetCount];
            for (int j = 0; j < JetCount; j++)
            {
                float frac = (j + 0.5f) / JetCount;
                float h1 = Hash1D(j * 17.3f + 3.1f);
                float h2 = Hash1D(j * 31.7f + 8.9f);
                float h3 = Hash1D(j * 53.1f + 1.7f);
                float h4 = Hash1D(j * 89.3f + 11.4f);
                // Organic non-uniform angular clumping (real splashes cluster into irregular liquid fingers!)
                float signed = (frac - 0.5f) * 2.0f + (h4 - 0.5f) * 0.24f;
                signed = Mathf.Clamp(signed, -1.0f, 1.0f);
                float bell = Mathf.Exp(-2.25f * signed * signed);
                float spikeBoost = (h1 > 0.62f) ? (0.38f + 0.42f * h3) : (0.14f * h1);
                jBaseX[j] = 0.50f + signed * (0.14f + 0.08f * h2) + (h1 - 0.5f) * 0.04f;
                // Wide parabolic outward flare on wing plumes, dramatic upward reach near center
                jVx[j] = signed * (0.46f + 0.34f * h2) + (h3 - 0.5f) * 0.12f;
                jVy[j] = (1.15f + 1.05f * bell + spikeBoost) * (0.82f + 0.36f * h2);
                jRad[j] = Mathf.Lerp(0.024f, 0.056f, bell * 0.55f + h3 * 0.45f);
                jPhase[j] = h2 * 0.07f;
            }

            const int DropCount = 56;
            float[] dX0 = new float[DropCount];
            float[] dY0 = new float[DropCount];
            float[] dVx = new float[DropCount];
            float[] dVy = new float[DropCount];
            float[] dT0 = new float[DropCount];
            float[] dRad = new float[DropCount];
            for (int d = 0; d < DropCount; d++)
            {
                int hostJet = d % JetCount;
                float h1 = Hash1D(d * 23.7f + 41.2f);
                float h2 = Hash1D(d * 47.9f + 13.5f);
                float h3 = Hash1D(d * 71.3f + 5.9f);
                float dt0 = 0.05f + h1 * 0.26f;
                float dragT = (1.0f - Mathf.Exp(-0.55f * dt0)) / 0.55f;
                dT0[d] = dt0;
                dX0[d] = jBaseX[hostJet] + jVx[hostJet] * dragT + (h2 - 0.5f) * 0.055f;
                dY0[d] = Mathf.Max(0.06f, jVy[hostJet] * dragT - 1.25f * dt0 * dt0);
                dVx[d] = jVx[hostJet] * (1.12f + 0.38f * h2) + (h3 - 0.5f) * 0.20f;
                dVy[d] = (jVy[hostJet] - 2.15f * dt0) * (0.95f + 0.32f * h3) + 0.28f;
                dRad[d] = Mathf.Lerp(0.013f, 0.030f, h1 * h2);
            }

            const float Gravity = 2.65f;
            for (int f = 0; f < Grid * Grid; f++)
            {
                System.Array.Clear(thick, 0, thick.Length);
                System.Array.Clear(froth, 0, froth.Length);

                // Frame 0 already begins erupting (t = 0.055..0.995) so impact has zero blank lag frames!
                float t = 0.055f + (f / 63.0f) * 0.940f;
                float lifeFade = 1.0f - SmoothStep01(0.72f, 0.98f, t);
                float eruptRamp = SmoothStep01(0.00f, 0.14f, t);
                float tearProgress = SmoothStep01(0.10f, 0.68f, t);

                // 1. Splat 24 arching ballistic liquid plumes + beaded Rayleigh-Taylor tips
                for (int j = 0; j < JetCount; j++)
                {
                    float tj = Mathf.Max(0.0f, t - jPhase[j] * 0.45f);
                    if (tj <= 0.004f) continue;

                    float sStart = Mathf.Clamp((tj - 0.26f) * 0.94f, 0.0f, tj * 0.88f);
                    const int Segs = 15;
                    for (int s = 0; s <= Segs; s++)
                    {
                        float uSeg = (float)s / Segs;
                        float ts = Mathf.Lerp(sStart, tj, uSeg);
                        float dragS = (1.0f - Mathf.Exp(-0.55f * ts)) / 0.55f;
                        float cx = jBaseX[j] + jVx[j] * dragS;
                        float cy = 0.04f + jVy[j] * dragS - 0.5f * Gravity * ts * ts;
                        if (cy < 0.01f || cy > 0.97f || cx < 0.035f || cx > 0.965f) continue;

                        float beadMod = 1.0f + 0.38f * tearProgress * Mathf.Sin(uSeg * 20.5f + j * 2.1f);
                        float tipSwell = Mathf.Lerp(1.12f, 0.64f, uSeg) + 0.42f * SmoothStep01(0.76f, 1.0f, uSeg);
                        float thinWithAge = Mathf.Lerp(1.18f, 0.44f, tearProgress);
                        float rad = jRad[j] * tipSwell * thinWithAge * beadMod;
                        float strength = Mathf.Lerp(1.02f, 0.60f, tearProgress) * (0.68f + 0.46f * uSeg) * lifeFade * eruptRamp;
                        float frothBoost = (0.30f + 0.85f * SmoothStep01(0.42f, 1.0f, uSeg)) * (1.0f - 0.30f * tearProgress);

                        SplatMetaball(thick, froth, Cell, cx, cy, rad, strength, frothBoost);
                    }
                }

                // 2. Organic Gaussian-domed liquid splash web bridging adjacent plumes (ZERO boxy trapezoid sides!)
                float veilAlpha = (1.0f - SmoothStep01(0.24f, 0.56f, t)) * eruptRamp;
                if (veilAlpha > 0.01f)
                {
                    float veilPeakH = Mathf.Clamp(0.08f + t * 1.65f - 0.85f * t * t, 0.06f, 0.50f);
                    float veilSigmaX = Mathf.Lerp(0.14f, 0.25f, SmoothStep01(0.05f, 0.45f, t));
                    int maxY = Mathf.Min(Cell - 3, Mathf.CeilToInt((veilPeakH + 0.14f) * Cell));
                    for (int py = 2; py < maxY; py++)
                    {
                        float v = (py + 0.5f) * InvCell;
                        for (int px = 3; px < Cell - 3; px++)
                        {
                            float u = (px + 0.5f) * InvCell;
                            float ux = (u - 0.50f) / Mathf.Max(veilSigmaX * (0.76f + 0.62f * v), 0.05f);
                            float domeProfile = Mathf.Exp(-1.65f * ux * ux);
                            float organicCrest = 0.84f + 0.22f * Mathf.Sin(u * 25.0f + t * 6.0f) + 0.12f * Mathf.Cos(u * 47.0f - t * 9.0f);
                            float localH = veilPeakH * domeProfile * organicCrest;
                            if (v > localH) continue;
                            float hv = (1.0f - SmoothStep01(localH * 0.35f, localH, v)) * SmoothStep01(0.02f, 0.11f, v);
                            float baseSheet = hv * domeProfile * veilAlpha * 0.86f;
                            int idx = py * Cell + px;
                            thick[idx] = Mathf.Max(thick[idx], baseSheet) + baseSheet * 0.20f;
                            froth[idx] += baseSheet * (0.42f + 0.48f * SmoothStep01(0.45f, 1.0f, v / Mathf.Max(localH, 0.05f)));
                        }
                    }
                }

                // 3. Rayleigh-Taylor cellular sheet tearing (rips expanding liquid sheet into gleaming lace filaments!)
                if (tearProgress > 0.02f)
                {
                    float tearCut = tearProgress * 0.78f;
                    for (int py = 1; py < Cell - 1; py++)
                    {
                        float v = (py + 0.5f) * InvCell;
                        float advV = v - t * 0.56f;
                        for (int px = 1; px < Cell - 1; px++)
                        {
                            int idx = py * Cell + px;
                            if (thick[idx] <= 0.05f) continue;
                            float u = (px + 0.5f) * InvCell;
                            float c1 = TileableWorleyCellDist(Mathf.Repeat(u * 1.45f, 1f), Mathf.Repeat(advV * 1.45f, 1f), 6);
                            float c2 = TileableWorleyCellDist(Mathf.Repeat(u * 2.4f + 0.37f, 1f), Mathf.Repeat(advV * 2.2f + 0.19f, 1f), 11);
                            float holeMask = 1.0f - SmoothStep01(0.14f, 0.48f, c1 * 0.66f + c2 * 0.34f);
                            float carved = holeMask * tearCut * (0.50f + 0.50f * SmoothStep01(0.06f, 0.42f, v));
                            thick[idx] = Mathf.Max(0.0f, thick[idx] - carved);
                            if (thick[idx] > 0.16f && thick[idx] < 0.44f)
                            {
                                froth[idx] += 0.46f * tearProgress;
                            }
                        }
                    }
                }

                // 4. Splat 56 detached ballistic sparkling water droplets
                for (int d = 0; d < DropCount; d++)
                {
                    float td = t - dT0[d];
                    if (td <= 0.002f) continue;
                    float dragD = (1.0f - Mathf.Exp(-0.42f * td)) / 0.42f;
                    float cx = dX0[d] + dVx[d] * dragD;
                    float cy = 0.04f + dY0[d] + dVy[d] * dragD - 0.5f * Gravity * td * td;
                    if (cy < 0.02f || cy > 0.965f || cx < 0.03f || cx > 0.97f) continue;
                    float dropLife = 1.0f - SmoothStep01(0.64f, 0.97f, t);
                    float rDrop = dRad[d] * Mathf.Lerp(1.0f, 0.56f, td);
                    SplatMetaball(thick, froth, Cell, cx, cy, rDrop, 1.08f * dropLife, 0.88f);
                }

                // 5. Write frame cell into 1024x1024 atlas (Unity TextureSheetAnimation reads Top-to-Bottom!)
                int tileCol = f % Grid;
                int tileRowFromTop = f / Grid;
                int ox = tileCol * Cell;
                int oy = (Grid - 1 - tileRowFromTop) * Cell;

                for (int py = 0; py < Cell; py++)
                {
                    float v = (py + 0.5f) * InvCell;
                    float edgeV = 1.0f - SmoothStep01(0.93f, 0.985f, v);
                    int yU = Mathf.Min(py + 1, Cell - 1);
                    int yD = Mathf.Max(py - 1, 0);
                    for (int px = 0; px < Cell; px++)
                    {
                        float u = (px + 0.5f) * InvCell;
                        float edgeU = SmoothStep01(0.015f, 0.065f, u) * (1.0f - SmoothStep01(0.935f, 0.985f, u));
                        // Organic undulating base feathering (eliminates straight horizontal cutoff line!)
                        float baseWave = 0.045f + 0.030f * Mathf.Sin(u * 29.0f + f * 0.25f) + 0.018f * Mathf.Cos(u * 53.0f);
                        float baseSoft = SmoothStep01(0.008f, baseWave + 0.045f, v);
                        float border = edgeU * edgeV * baseSoft;

                        int idx = py * Cell + px;
                        float hC = thick[idx] * border;
                        int xR = Mathf.Min(px + 1, Cell - 1);
                        int xL = Mathf.Max(px - 1, 0);
                        float hR = thick[py * Cell + xR] * border;
                        float hL = thick[py * Cell + xL] * border;
                        float hU = thick[yU * Cell + px] * border;
                        float hD = thick[yD * Cell + px] * border;

                        float alpha = SmoothStep01(0.18f, 0.34f, hC);
                        float optThick = Mathf.Clamp01((hC - 0.16f) * 0.88f);
                        float rimFroth = (1.0f - SmoothStep01(0.24f, 0.62f, hC)) * SmoothStep01(0.16f, 0.28f, hC);
                        float foam = Mathf.Clamp01(froth[idx] * 0.42f * border + rimFroth * 0.72f);
                        float crisp = Mathf.Clamp01(alpha * (0.55f + 0.45f * optThick));

                        // 3D liquid filament + droplet normal from thickness gradient + gentle crown curve
                        float nx = -(hR - hL) * 4.2f + (u - 0.5f) * 0.38f;
                        float ny = -(hU - hD) * 4.2f + (v - 0.35f) * 0.22f;
                        float nz = 0.72f;
                        float invLen = 1.0f / Mathf.Sqrt(nx * nx + ny * ny + nz * nz);
                        nx *= invLen; ny *= invLen; nz *= invLen;

                        int dst = (oy + py) * AtlasSize + (ox + px);
                        pixA[dst] = new Color32(
                            (byte)Mathf.Clamp(Mathf.RoundToInt(alpha * 255f), 0, 255),
                            (byte)Mathf.Clamp(Mathf.RoundToInt(optThick * 255f), 0, 255),
                            (byte)Mathf.Clamp(Mathf.RoundToInt(foam * 255f), 0, 255),
                            (byte)Mathf.Clamp(Mathf.RoundToInt(crisp * 255f), 0, 255));
                        pixN[dst] = new Color32(
                            (byte)Mathf.Clamp(Mathf.RoundToInt((nx * 0.5f + 0.5f) * 255f), 0, 255),
                            (byte)Mathf.Clamp(Mathf.RoundToInt((ny * 0.5f + 0.5f) * 255f), 0, 255),
                            (byte)Mathf.Clamp(Mathf.RoundToInt((nz * 0.5f + 0.5f) * 255f), 0, 255),
                            255);
                    }
                }
            }

            WriteLinearRGBA32Texture(pathA, AtlasSize, AtlasSize, pixA, TextureWrapMode.Clamp, 4);
            WriteLinearRGBA32Texture(pathN, AtlasSize, AtlasSize, pixN, TextureWrapMode.Clamp, 4);
            crownAtlasA = AssetDatabase.LoadAssetAtPath<Texture2D>(pathA);
            crownAtlasN = AssetDatabase.LoadAssetAtPath<Texture2D>(pathN);
        }

        private static void SplatMetaball(
            float[] thick, float[] froth, int cellSize,
            float cx, float cy, float rad, float strength, float frothWeight)
        {
            float rPx = Mathf.Max(rad * cellSize, 1.25f);
            int x0 = Mathf.Max(1, Mathf.FloorToInt(cx * cellSize - rPx));
            int x1 = Mathf.Min(cellSize - 2, Mathf.CeilToInt(cx * cellSize + rPx));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(cy * cellSize - rPx));
            int y1 = Mathf.Min(cellSize - 2, Mathf.CeilToInt(cy * cellSize + rPx));
            float invR2 = 1.0f / (rPx * rPx);

            for (int py = y0; py <= y1; py++)
            {
                float dy = (py + 0.5f) - cy * cellSize;
                float dy2 = dy * dy;
                int row = py * cellSize;
                for (int px = x0; px <= x1; px++)
                {
                    float dx = (px + 0.5f) - cx * cellSize;
                    float q2 = (dx * dx + dy2) * invR2;
                    if (q2 >= 1.0f) continue;
                    float om = 1.0f - q2;
                    float w = om * om * strength;
                    int idx = row + px;
                    thick[idx] += w;
                    froth[idx] += w * frothWeight;
                }
            }
        }

        /// <summary>
        /// 512x512 Expanding Radial Surface Whitewater Foam Collar texture for water-entry impact bursts.
        /// R = dense creamy impact ring, G = lacy Voronoi foam web, B = radial burst streaks, A = soft radial alpha.
        /// </summary>
        public static Texture2D GetOrCreateSplashFoamRingTexture(bool forceRegenerate = false)
        {
            if (!forceRegenerate)
            {
                Texture2D pkg = TryLoadPackagedSharedAsset<Texture2D>("T_VRCWater_SplashFoamRing.png");
                if (pkg != null && pkg.width >= 512) return pkg;
            }
            string texDir = GetWritableSharedTexturesRoot();
            EnsureFolderPath(texDir);
            string pngPath = texDir + "/T_VRCWater_SplashFoamRing.png";
            Texture2D existing = AssetDatabase.LoadAssetAtPath<Texture2D>(pngPath);
            if (!forceRegenerate && existing != null && existing.width >= 512) return existing;

            const int N = 512;
            Color32[] pixels = new Color32[N * N];
            const float TwoPi = 6.2831853f;

            for (int y = 0; y < N; y++)
            {
                float v = (y + 0.5f) / N;
                float dy = v * 2.0f - 1.0f;
                for (int x = 0; x < N; x++)
                {
                    float u = (x + 0.5f) / N;
                    float dx = u * 2.0f - 1.0f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float ang = Mathf.Atan2(dy, dx);
                    float ang01 = Mathf.Repeat(ang / TwoPi, 1.0f);

                    // Gate angular scallops smoothly out of the center (r < 0.22) so center is 100% isotropic boiling froth (ZERO starburst pinwheel!)
                    float outerRadialMask = SmoothStep01(0.22f, 0.60f, r);
                    float spoke = 0.5f + 0.5f * Mathf.Sin(ang * 11.0f + Mathf.Sin(ang * 4.0f) * 1.6f + r * 3.8f);
                    float spokeFine = 0.5f + 0.5f * Mathf.Cos(ang * 21.0f - r * 5.2f + 1.1f);
                    float rWarp = r + ((spoke - 0.5f) * 0.14f + (spokeFine - 0.5f) * 0.06f) * outerRadialMask;

                    // Smooth organic curl warp breaks straight polygonal Worley edges into natural creamy bubble clouds
                    float wx = 0.028f * Mathf.Sin(v * TwoPi * 3.0f + 0.7f) + 0.014f * Mathf.Cos((u + v) * TwoPi * 5.0f);
                    float wy = 0.028f * Mathf.Cos(u * TwoPi * 3.0f - 0.5f) + 0.014f * Mathf.Sin((u - v) * TwoPi * 5.0f);
                    float uw = Mathf.Repeat(u + wx, 1.0f);
                    float vw = Mathf.Repeat(v + wy, 1.0f);

                    float ringProfile = SmoothStep01(0.06f, 0.34f, rWarp) * (1.0f - SmoothStep01(0.56f, 0.95f, rWarp));
                    float centerBoil = (1.0f - SmoothStep01(0.0f, 0.58f, rWarp)) * 0.82f;
                    float w1 = TileableWorleyEdge(uw, vw, 11, 0.28f);
                    float w2 = TileableWorleyEdge(uw, vw, 24, 0.32f);
                    float lace = Mathf.Clamp01(w1 * 0.56f + w2 * 0.50f);

                    float radialStreak = Mathf.Lerp(0.65f, Mathf.Clamp01(spoke * 0.62f + spokeFine * 0.38f), outerRadialMask);
                    float denseCore = Mathf.Clamp01((ringProfile * 1.10f + centerBoil) * (0.68f + 0.32f * radialStreak));
                    float alpha = Mathf.Clamp01((ringProfile + centerBoil * 0.92f) * (1.0f - SmoothStep01(0.82f, 0.985f, r)));
                    float angNoise = Hash1D(Mathf.Floor(ang01 * 48f) * 13.7f) * outerRadialMask;
                    float lacyField = Mathf.Clamp01(lace * (0.72f + 0.28f * radialStreak) + denseCore * 0.38f + angNoise * 0.03f);

                    pixels[y * N + x] = new Color32(
                        (byte)Mathf.Clamp(Mathf.RoundToInt(denseCore * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(lacyField * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(radialStreak * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(alpha * 255f), 0, 255));
                }
            }

            WriteLinearRGBA32Texture(pngPath, N, N, pixels, TextureWrapMode.Clamp, 4);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(pngPath);
        }

        /// <summary>
        /// Creates a bottom-pivoted 3D curved Splash Crown Petal mesh (Y in [0..1], flaring outward along +Z).
        /// Arranged radially in a 360-degree ring, this produces a true 3D hollow liquid crown from any VR angle!
        /// </summary>
        public static Mesh GetOrCreateSplashCrownPetalMesh()
        {
            Mesh pkg = TryLoadPackagedSharedAsset<Mesh>("Mesh_VRCWater_SplashCrownPetal.asset");
            if (pkg != null && pkg.vertexCount >= 20) return pkg;
            string texDir = GetWritableSharedTexturesRoot();
            EnsureFolderPath(texDir);
            string meshPath = texDir + "/Mesh_VRCWater_SplashCrownPetal.asset";
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (existing != null && existing.vertexCount >= 20) return existing;

            const int segU = 6;
            const int segV = 8;
            int vCount = (segU + 1) * (segV + 1);
            Vector3[] verts = new Vector3[vCount];
            Vector3[] norms = new Vector3[vCount];
            Vector2[] uvs = new Vector2[vCount];

            for (int iv = 0; iv <= segV; iv++)
            {
                float v = (float)iv / segV; // 0 = water surface base, 1 = crown crest tip
                float halfWidth = Mathf.Lerp(0.38f, 0.68f, Mathf.Pow(v, 0.72f));
                float flareZ = 0.30f * v * v;
                float archDepth = Mathf.Lerp(0.08f, 0.14f, v);
                for (int iu = 0; iu <= segU; iu++)
                {
                    float u = (float)iu / segU;
                    float su = (u - 0.5f) * 2.0f; // -1..+1
                    float x = su * halfWidth;
                    float z = flareZ - (1.0f - su * su) * archDepth;
                    float y = v;
                    int idx = iv * (segU + 1) + iu;
                    verts[idx] = new Vector3(x, y, z);
                    norms[idx] = new Vector3(su * 0.45f, 0.25f, 1.0f).normalized;
                    uvs[idx] = new Vector2(u, v);
                }
            }

            int[] tris = new int[segU * segV * 6];
            int tIdx = 0;
            for (int iv = 0; iv < segV; iv++)
            {
                for (int iu = 0; iu < segU; iu++)
                {
                    int i0 = iv * (segU + 1) + iu;
                    int i1 = i0 + 1;
                    int i2 = i0 + (segU + 1);
                    int i3 = i2 + 1;
                    tris[tIdx++] = i0; tris[tIdx++] = i2; tris[tIdx++] = i1;
                    tris[tIdx++] = i1; tris[tIdx++] = i2; tris[tIdx++] = i3;
                }
            }

            Mesh m = new Mesh();
            m.name = "Mesh_VRCWater_SplashCrownPetal";
            m.vertices = verts;
            m.normals = norms;
            m.uv = uvs;
            m.triangles = tris;
            m.RecalculateBounds();
            if (File.Exists(meshPath)) AssetDatabase.DeleteAsset(meshPath);
            AssetDatabase.CreateAsset(m, meshPath);
            return m;
        }

        private static void WriteLinearRGBA32Texture(
            string pngPath, int width, int height, Color32[] pixels, TextureWrapMode wrap, int aniso)
        {
            Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, true, true);
            tex.SetPixels32(pixels);
            tex.Apply();
            File.WriteAllBytes(pngPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(pngPath, ImportAssetOptions.ForceUpdate);

            TextureImporter imp = AssetImporter.GetAtPath(pngPath) as TextureImporter;
            if (imp != null)
            {
                imp.sRGBTexture = false;
                imp.wrapMode = wrap;
                imp.filterMode = FilterMode.Bilinear;
                imp.anisoLevel = aniso;
                imp.maxTextureSize = Mathf.Max(width, height);
                imp.textureCompression = TextureImporterCompression.Uncompressed;
                imp.SaveAndReimport();
            }
        }

        private static float Hash1D(float x)
        {
            return Mathf.Repeat(Mathf.Sin(x * 12.9898f + 78.233f) * 43758.5453f, 1.0f);
        }

        public static Texture3D GetOrCreateSteamVolume3DTexture()
        {
            Texture3D pkg = TryLoadPackagedSharedAsset<Texture3D>("T_VRCWater_SteamVolume3D.asset");
            if (pkg != null && pkg.width == 64 && pkg.height == 64 && pkg.depth == 64)
            {
                return pkg;
            }
            string texDir = GetWritableSharedTexturesRoot();
            EnsureFolderPath(texDir);
            string assetPath = texDir + "/T_VRCWater_SteamVolume3D.asset";
            Texture3D existing = AssetDatabase.LoadAssetAtPath<Texture3D>(assetPath);
            if (existing != null && existing.width == 64 && existing.height == 64 && existing.depth == 64)
            {
                return existing;
            }

            const int N = 64;
            float[] gridR4 = BuildPeriodicGrid3D(4, 1013);
            float[] gridR8 = BuildPeriodicGrid3D(8, 2027);
            float[] gridR16 = BuildPeriodicGrid3D(16, 4051);
            float[] gridC4 = BuildPeriodicGrid3D(4, 7919);
            float[] gridC8 = BuildPeriodicGrid3D(8, 9341);
            Vector3[] worley5 = BuildPeriodicWorleyPoints3D(5, 3137);
            Vector3[] worley10 = BuildPeriodicWorleyPoints3D(10, 6271);

            Color32[] pixels = new Color32[N * N * N];
            float invN = 1.0f / N;

            for (int iz = 0; iz < N; iz++)
            {
                float fz = (iz + 0.5f) * invN;
                for (int iy = 0; iy < N; iy++)
                {
                    float fy = (iy + 0.5f) * invN;
                    int rowBase = (iz * N + iy) * N;
                    for (int ix = 0; ix < N; ix++)
                    {
                        float fx = (ix + 0.5f) * invN;

                        float r4 = SamplePeriodicValue3D(gridR4, 4, fx, fy, fz);
                        float r8 = SamplePeriodicValue3D(gridR8, 8, fx, fy, fz);
                        float r16 = SamplePeriodicValue3D(gridR16, 16, fx, fy, fz);
                        float fbm = Mathf.Clamp01(r4 * 0.55f + r8 * 0.30f + r16 * 0.15f);

                        float w5 = SamplePeriodicWorley3D(worley5, 5, fx, fy, fz);
                        float w10 = SamplePeriodicWorley3D(worley10, 10, fx, fy, fz);
                        float worley = Mathf.Clamp01(w5 * 0.65f + w10 * 0.35f);

                        SamplePeriodicGradXZ3D(gridC4, 4, fx, fy, fz, out float d4x, out float d4z);
                        SamplePeriodicGradXZ3D(gridC8, 8, fx, fy, fz, out float d8x, out float d8z);
                        float curlX = d4z * 0.68f + d8z * 0.32f;
                        float curlZ = -(d4x * 0.68f + d8x * 0.32f);

                        float encCurlX = 0.5f + 0.5f * (curlX / (1.0f + Mathf.Abs(curlX)));
                        float encCurlZ = 0.5f + 0.5f * (curlZ / (1.0f + Mathf.Abs(curlZ)));

                        pixels[rowBase + ix] = new Color32(
                            (byte)Mathf.RoundToInt(fbm * 255f),
                            (byte)Mathf.RoundToInt(worley * 255f),
                            (byte)Mathf.RoundToInt(Mathf.Clamp01(encCurlX) * 255f),
                            (byte)Mathf.RoundToInt(Mathf.Clamp01(encCurlZ) * 255f));
                    }
                }
            }

            Texture3D tex3D = new Texture3D(N, N, N, TextureFormat.RGBA32, false);
            tex3D.name = "T_VRCWater_SteamVolume3D";
            tex3D.wrapMode = TextureWrapMode.Repeat;
            tex3D.filterMode = FilterMode.Bilinear;
            tex3D.anisoLevel = 0;
            tex3D.SetPixels32(pixels);
            tex3D.Apply(false, false);

            if (existing != null)
            {
                EditorUtility.CopySerialized(tex3D, existing);
                Object.DestroyImmediate(tex3D);
                EditorUtility.SetDirty(existing);
                AssetDatabase.SaveAssets();
                return existing;
            }
            AssetDatabase.CreateAsset(tex3D, assetPath);
            AssetDatabase.SaveAssets();
            return tex3D;
        }

        public static Texture2D GetOrCreateFFTDetailNormalTexture(bool forceRegenerate = false)
        {
            if (!forceRegenerate)
            {
                Texture2D pkgN = TryLoadPackagedSharedAsset<Texture2D>("T_VRCWater_FFTDetail_N.png");
                if (pkgN != null && pkgN.width >= 1024) return pkgN;
            }
            string texDir = GetWritableSharedTexturesRoot();
            EnsureFolderPath(texDir);
            string normalPath = texDir + "/T_VRCWater_FFTDetail_N.png";
            string heightPath = texDir + "/T_VRCWater_FFTDetail_H.png";
            Texture2D existingN = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);
            if (!forceRegenerate && existingN != null && existingN.width >= 1024)
            {
                return existingN;
            }
            BakeFFTDetailTextures(normalPath, heightPath);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);
        }

        public static Texture2D GetOrCreateFFTDetailHeightTexture(bool forceRegenerate = false)
        {
            string texDir = GetWritableSharedTexturesRoot();
            EnsureFolderPath(texDir);
            string normalPath = texDir + "/T_VRCWater_FFTDetail_N.png";
            string heightPath = texDir + "/T_VRCWater_FFTDetail_H.png";
            Texture2D existingN = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);
            Texture2D existingH = AssetDatabase.LoadAssetAtPath<Texture2D>(heightPath);
            if (!forceRegenerate && existingN != null && existingN.width >= 1024 && existingH != null && existingH.width >= 1024)
            {
                return existingH;
            }
            BakeFFTDetailTextures(normalPath, heightPath);
            return AssetDatabase.LoadAssetAtPath<Texture2D>(heightPath);
        }

        private static void BakeFFTDetailTextures(string normalPath, string heightPath)
        {
            const int N = 1024;
            const float twoPi = 6.28318530718f;
            int total = N * N;
            float[] specRe = new float[total];
            float[] specIm = new float[total];

            // Ultra-HD 1024x1024 Hermitian-symmetric Phillips + Capillary-Gravity wind-wave spectrum (k = 2.0 .. 168 cycles/tile):
            // Captures continuous crisp water facets from 1.4m wind wavelets all the way down to 1.7cm capillary ripples!
            const float kLow = 2.0f;
            const float kHigh = 72.0f;
            const float kMax = 168.0f;

            for (int iy = 0; iy < N; iy++)
            {
                int ky = (iy <= N / 2) ? iy : (iy - N);
                for (int ix = 0; ix < N; ix++)
                {
                    int kx = (ix <= N / 2) ? ix : (ix - N);
                    int idx = iy * N + ix;

                    // Compute only canonical half-plane and mirror conjugates
                    int negIx = (N - ix) & (N - 1);
                    int negIy = (N - iy) & (N - 1);
                    int conjIdx = negIy * N + negIx;
                    if (idx > conjIdx) continue;

                    if (kx == 0 && ky == 0)
                    {
                        specRe[idx] = 0f;
                        specIm[idx] = 0f;
                        continue;
                    }

                    float kMag = Mathf.Sqrt((float)(kx * kx + ky * ky));
                    float bandIn = SmoothStep01(kLow * 0.65f, kLow * 1.45f, kMag);
                    float bandOut = 1.0f - SmoothStep01(kHigh, kMax, kMag);
                    // Wind directional spreading: crests stretch smoothly perpendicular to wind direction
                    float align = Mathf.Abs((kx * 0.866f + ky * 0.500f) / Mathf.Max(kMag, 1e-4f));
                    float windSpread = 0.26f + 0.74f * (align * align);
                    float phillips = bandIn * bandOut * windSpread / Mathf.Pow(Mathf.Max(kMag, 1.0f), 1.88f);

                    // Deterministic Box-Muller Gaussian sample from integer hash
                    float u1 = Mathf.Max(Hash3D01(kx, ky, 13, 419), 1e-6f);
                    float u2 = Hash3D01(kx, ky, 37, 883);
                    float gMag = Mathf.Sqrt(-2.0f * Mathf.Log(u1));
                    float gAng = u2 * twoPi;
                    float zRe = gMag * Mathf.Cos(gAng) * phillips;
                    float zIm = gMag * Mathf.Sin(gAng) * phillips;

                    if (idx == conjIdx)
                    {
                        // Self-conjugate modes (0, N/2) must be purely real
                        specRe[idx] = zRe;
                        specIm[idx] = 0f;
                    }
                    else
                    {
                        specRe[idx] = zRe;
                        specIm[idx] = zIm;
                        specRe[conjIdx] = zRe;
                        specIm[conjIdx] = -zIm;
                    }
                }
            }

            // 2D Radix-2 Inverse FFT (rows then columns)
            Radix2IFFT2D(specRe, specIm, N);

            // Normalize heightfield by RMS
            float sumSq = 0f;
            for (int i = 0; i < total; i++) sumSq += specRe[i] * specRe[i];
            float invRms = 1.0f / Mathf.Max(Mathf.Sqrt(sumSq / total), 1e-6f);

            float[] height = new float[total];
            Color[] hPixels = new Color[total];
            for (int i = 0; i < total; i++)
            {
                float h = specRe[i] * invRms;
                height[i] = h;
                float enc = Mathf.Clamp01(0.5f + h * 0.16f);
                hPixels[i] = new Color(enc, enc, enc, 1f);
            }

            // Compute periodic central-difference tangent-space normals normalized to realistic liquid slope RMS
            float[] gradX = new float[total];
            float[] gradY = new float[total];
            float gradSqSum = 0f;
            for (int y = 0; y < N; y++)
            {
                int yU = (y + 1) & (N - 1);
                int yD = (y - 1 + N) & (N - 1);
                int row = y * N;
                for (int x = 0; x < N; x++)
                {
                    int xR = (x + 1) & (N - 1);
                    int xL = (x - 1 + N) & (N - 1);
                    float dx = (height[row + xR] - height[row + xL]) * 0.5f;
                    float dy = (height[yU * N + x] - height[yD * N + x]) * 0.5f;
                    gradX[row + x] = dx;
                    gradY[row + x] = dy;
                    gradSqSum += dx * dx + dy * dy;
                }
            }
            float rmsGrad = Mathf.Sqrt(gradSqSum / total);
            float normalSlopeGain = 0.28f / Mathf.Max(rmsGrad, 1e-6f);

            Color[] nPixels = new Color[total];
            for (int i = 0; i < total; i++)
            {
                float dx = gradX[i] * normalSlopeGain;
                float dy = gradY[i] * normalSlopeGain;
                Vector3 nrm = new Vector3(-dx, -dy, 1.0f).normalized;
                nPixels[i] = new Color(nrm.x * 0.5f + 0.5f, nrm.y * 0.5f + 0.5f, nrm.z * 0.5f + 0.5f, 1f);
            }

            Texture2D hTex = new Texture2D(N, N, TextureFormat.RGBA32, true, true);
            hTex.SetPixels(hPixels);
            hTex.Apply();
            File.WriteAllBytes(heightPath, hTex.EncodeToPNG());
            Object.DestroyImmediate(hTex);

            Texture2D nTex = new Texture2D(N, N, TextureFormat.RGBA32, true, true);
            nTex.SetPixels(nPixels);
            nTex.Apply();
            File.WriteAllBytes(normalPath, nTex.EncodeToPNG());
            Object.DestroyImmediate(nTex);

            AssetDatabase.ImportAsset(heightPath, ImportAssetOptions.ForceUpdate);
            AssetDatabase.ImportAsset(normalPath, ImportAssetOptions.ForceUpdate);

            TextureImporter hImp = AssetImporter.GetAtPath(heightPath) as TextureImporter;
            if (hImp != null)
            {
                hImp.textureType = TextureImporterType.Default;
                hImp.sRGBTexture = false;
                hImp.wrapMode = TextureWrapMode.Repeat;
                hImp.filterMode = FilterMode.Trilinear;
                hImp.anisoLevel = 8;
                hImp.maxTextureSize = 1024;
                hImp.SaveAndReimport();
            }

            TextureImporter nImp = AssetImporter.GetAtPath(normalPath) as TextureImporter;
            if (nImp != null)
            {
                nImp.textureType = TextureImporterType.NormalMap;
                nImp.convertToNormalmap = false;
                nImp.sRGBTexture = false;
                nImp.wrapMode = TextureWrapMode.Repeat;
                nImp.filterMode = FilterMode.Trilinear;
                nImp.anisoLevel = 8;
                nImp.maxTextureSize = 1024;
                nImp.SaveAndReimport();
            }
        }

        private static void Radix2IFFT1D(float[] re, float[] im, int offset, int stride, int n)
        {
            // Bit-reversal permutation
            int j = 0;
            for (int i = 0; i < n; i++)
            {
                if (i < j)
                {
                    int idxA = offset + i * stride;
                    int idxB = offset + j * stride;
                    float tr = re[idxA]; re[idxA] = re[idxB]; re[idxB] = tr;
                    float ti = im[idxA]; im[idxA] = im[idxB]; im[idxB] = ti;
                }
                int bit = n >> 1;
                while ((j & bit) != 0)
                {
                    j ^= bit;
                    bit >>= 1;
                }
                j |= bit;
            }

            // Cooley-Tukey butterfly stages (+2*PI*k/len for inverse DFT)
            for (int len = 2; len <= n; len <<= 1)
            {
                int half = len >> 1;
                float angStep = 6.28318530718f / len;
                float wStepRe = Mathf.Cos(angStep);
                float wStepIm = Mathf.Sin(angStep);

                for (int start = 0; start < n; start += len)
                {
                    float wRe = 1.0f;
                    float wIm = 0.0f;
                    for (int k = 0; k < half; k++)
                    {
                        int idxEven = offset + (start + k) * stride;
                        int idxOdd = offset + (start + k + half) * stride;
                        float oRe = re[idxOdd];
                        float oIm = im[idxOdd];
                        float tRe = wRe * oRe - wIm * oIm;
                        float tIm = wRe * oIm + wIm * oRe;
                        float eRe = re[idxEven];
                        float eIm = im[idxEven];

                        re[idxEven] = eRe + tRe;
                        im[idxEven] = eIm + tIm;
                        re[idxOdd] = eRe - tRe;
                        im[idxOdd] = eIm - tIm;

                        float nextWRe = wRe * wStepRe - wIm * wStepIm;
                        wIm = wRe * wStepIm + wIm * wStepRe;
                        wRe = nextWRe;
                    }
                }
            }

            float invN = 1.0f / n;
            for (int i = 0; i < n; i++)
            {
                int idx = offset + i * stride;
                re[idx] *= invN;
                im[idx] *= invN;
            }
        }

        private static void Radix2IFFT2D(float[] re, float[] im, int n)
        {
            for (int y = 0; y < n; y++)
            {
                Radix2IFFT1D(re, im, y * n, 1, n);
            }
            for (int x = 0; x < n; x++)
            {
                Radix2IFFT1D(re, im, x, n, n);
            }
        }

        public static Mesh CreateSubdividedWaterMesh(string assetPath, float sizeX, float sizeZ, bool highDensityForFluid)
        {
            return CreateSubdividedWaterMesh(
                assetPath,
                sizeX,
                sizeZ,
                highDensityForFluid,
                highDensityForFluid ? WaterQualityTier.High : WaterQualityTier.Performance);
        }

        public static Mesh CreateSubdividedWaterMesh(string assetPath, float sizeX, float sizeZ, bool highDensityForFluid, int qualityTier)
        {
            return CreateSubdividedWaterMesh(
                assetPath,
                sizeX,
                sizeZ,
                highDensityForFluid,
                qualityTier <= 0 ? WaterQualityTier.Performance : WaterQualityTier.High);
        }

        public static Mesh CreateSubdividedWaterMesh(string assetPath, float sizeX, float sizeZ, bool highDensityForFluid, WaterQualityTier qualityTier)
        {
            return CreateSubdividedWaterMeshInternal(assetPath, sizeX, sizeZ, highDensityForFluid, false, qualityTier);
        }

        /// <summary>
        /// Builds a subdivided water grid in local XY plane (normal = -Z) so rotating the Transform
        /// by Quaternion.Euler(90, 0, 0) aligns -transform.forward straight UP (+Y) for native VRCMirrorReflection!
        /// </summary>
        public static Mesh CreatePlanarMirrorWaterMesh(string assetPath, float sizeX, float sizeZ, bool highDensityForFluid)
        {
            return CreatePlanarMirrorWaterMesh(
                assetPath,
                sizeX,
                sizeZ,
                highDensityForFluid,
                highDensityForFluid ? WaterQualityTier.High : WaterQualityTier.Performance);
        }

        public static Mesh CreatePlanarMirrorWaterMesh(string assetPath, float sizeX, float sizeZ, bool highDensityForFluid, int qualityTier)
        {
            return CreatePlanarMirrorWaterMesh(
                assetPath,
                sizeX,
                sizeZ,
                highDensityForFluid,
                qualityTier <= 0 ? WaterQualityTier.Performance : WaterQualityTier.High);
        }

        public static Mesh CreatePlanarMirrorWaterMesh(string assetPath, float sizeX, float sizeZ, bool highDensityForFluid, WaterQualityTier qualityTier)
        {
            return CreateSubdividedWaterMeshInternal(assetPath, sizeX, sizeZ, highDensityForFluid, true, qualityTier);
        }

        private static Mesh CreateSubdividedWaterMeshInternal(string assetPath, float sizeX, float sizeZ, bool highDensityForFluid, bool mirrorXYPlane, WaterQualityTier qualityTier)
        {
            float maxSpan = Mathf.Max(sizeX, sizeZ);
            float targetStep;
            int maxSeg;
            int maxVerts;
            int minSeg = highDensityForFluid ? 32 : 16;

            if (highDensityForFluid)
            {
                if (maxSpan > 35f)
                {
                    if (qualityTier == WaterQualityTier.Performance)
                    {
                        targetStep = 0.38f;
                        maxSeg = 320;
                        maxVerts = 90000;
                    }
                    else
                    {
                        targetStep = 0.24f;
                        maxSeg = 480;
                        maxVerts = 220000;
                    }
                }
                else
                {
                    if (qualityTier == WaterQualityTier.Performance)
                    {
                        targetStep = 0.16f;
                        maxSeg = 160;
                        maxVerts = 32000;
                    }
                    else
                    {
                        targetStep = 0.085f;
                        maxSeg = 240;
                        maxVerts = 65000;
                    }
                }
            }
            else
            {
                targetStep = (maxSpan > 35f) ? 0.75f : 0.25f;
                maxSeg = 120;
                maxVerts = 16384;
            }

            int segX = Mathf.Clamp(Mathf.RoundToInt(sizeX / targetStep), minSeg, maxSeg);
            int segZ = Mathf.Clamp(Mathf.RoundToInt(sizeZ / targetStep), minSeg, maxSeg);

            while ((segX + 1) * (segZ + 1) > maxVerts && segX > minSeg && segZ > minSeg)
            {
                segX = Mathf.Max(minSeg, Mathf.RoundToInt(segX * 0.88f));
                segZ = Mathf.Max(minSeg, Mathf.RoundToInt(segZ * 0.88f));
            }

            Mesh mesh = new Mesh();
            mesh.indexFormat = IndexFormat.UInt32;
            mesh.name = (mirrorXYPlane ? "VRCWaterMirrorGrid_" : "VRCWaterGrid_") + segX + "x" + segZ;

            int vCountX = segX + 1;
            int vCountZ = segZ + 1;
            Vector3[] verts = new Vector3[vCountX * vCountZ];
            Vector3[] normals = new Vector3[verts.Length];
            Vector4[] tangents = new Vector4[verts.Length];
            Vector2[] uvs = new Vector2[verts.Length];

            Vector3 nrm = mirrorXYPlane ? new Vector3(0f, 0f, -1f) : Vector3.up;
            Vector4 tan = new Vector4(1f, 0f, 0f, -1f);

            for (int z = 0; z < vCountZ; z++)
            {
                float tz = (float)z / segZ;
                float pz = (tz - 0.5f) * sizeZ;
                for (int x = 0; x < vCountX; x++)
                {
                    float tx = (float)x / segX;
                    float px = (tx - 0.5f) * sizeX;
                    int idx = z * vCountX + x;
                    verts[idx] = mirrorXYPlane ? new Vector3(px, pz, 0f) : new Vector3(px, 0f, pz);
                    normals[idx] = nrm;
                    tangents[idx] = tan;
                    uvs[idx] = new Vector2(tx, tz);
                }
            }

            int[] tris = new int[segX * segZ * 6];
            int t = 0;
            for (int z = 0; z < segZ; z++)
            {
                for (int x = 0; x < segX; x++)
                {
                    int i0 = z * vCountX + x;
                    int i1 = i0 + 1;
                    int i2 = i0 + vCountX;
                    int i3 = i2 + 1;
                    tris[t++] = i0; tris[t++] = i2; tris[t++] = i1;
                    tris[t++] = i1; tris[t++] = i2; tris[t++] = i3;
                }
            }

            mesh.vertices = verts;
            mesh.normals = normals;
            mesh.tangents = tangents;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateBounds();
            Bounds b = mesh.bounds;
            b.Expand(mirrorXYPlane ? new Vector3(0.5f, 0.5f, 1.0f) : new Vector3(0.5f, 1.0f, 0.5f));
            mesh.bounds = b;

            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (existing != null)
            {
                existing.Clear();
                EditorUtility.CopySerialized(mesh, existing);
                Object.DestroyImmediate(mesh);
                EditorUtility.SetDirty(existing);
                return existing;
            }
            AssetDatabase.CreateAsset(mesh, assetPath);
            return mesh;
        }

        public static CustomRenderTexture CreateOrUpdateFluxCRT(string assetPath, int resolution, Material simMat)
        {
            int safeRes = Mathf.Clamp(Mathf.ClosestPowerOfTwo(Mathf.Max(64, resolution)), 64, 2048);
            CustomRenderTexture crt = AssetDatabase.LoadAssetAtPath<CustomRenderTexture>(assetPath);
            if (crt == null)
            {
                crt = new CustomRenderTexture(safeRes, safeRes, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
                crt.doubleBuffered = true;
                crt.initializationSource = CustomRenderTextureInitializationSource.TextureAndColor;
                crt.initializationColor = new Color(0f, 0f, 0f, 0f);
                crt.initializationMode = CustomRenderTextureUpdateMode.OnDemand;
                crt.updateMode = CustomRenderTextureUpdateMode.OnDemand;
                crt.material = simMat;
                crt.filterMode = FilterMode.Bilinear;
                crt.wrapMode = TextureWrapMode.Clamp;
                crt.Create();
                AssetDatabase.CreateAsset(crt, assetPath);
            }
            else
            {
                bool needsResize = (crt.width != safeRes || crt.height != safeRes || crt.format != RenderTextureFormat.ARGBHalf);
                if (needsResize)
                {
                    crt.Release();
                    crt.width = safeRes;
                    crt.height = safeRes;
                    crt.format = RenderTextureFormat.ARGBHalf;
                }
                crt.material = simMat;
                crt.doubleBuffered = true;
                crt.initializationSource = CustomRenderTextureInitializationSource.TextureAndColor;
                crt.initializationColor = new Color(0f, 0f, 0f, 0f);
                crt.initializationMode = CustomRenderTextureUpdateMode.OnDemand;
                crt.updateMode = CustomRenderTextureUpdateMode.OnDemand;
                crt.filterMode = FilterMode.Bilinear;
                crt.wrapMode = TextureWrapMode.Clamp;
                if (needsResize || !crt.IsCreated())
                {
                    crt.Create();
                }
                crt.Initialize();
                EditorUtility.SetDirty(crt);
            }
            return crt;
        }

        /// <summary>
        /// Unified refractive splash material builder using exact VRCWater/SplashParticle property names.
        /// </summary>
        public static Material CreateOrUpdateSplashMaterial(
            string assetPath,
            Shader splashShader,
            Texture2D sdfTex,
            int mode,
            Color liquidTint,
            float refrDistort,
            float foamRim,
            float sunGlint)
        {
            Shader bubbleShader = (mode == 2) ? Shader.Find("VRCWater/UnderwaterBubble") : null;
            Shader targetShader = (bubbleShader != null) ? bubbleShader : splashShader;

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (mat == null)
            {
                mat = new Material(targetShader);
                AssetDatabase.CreateAsset(mat, assetPath);
            }
            else
            {
                mat.shader = targetShader;
            }

            mat.SetTexture("_SplashSDFTex", sdfTex);
            mat.SetColor("_LiquidTint", liquidTint);
            mat.SetColor("_FoamRimColor", new Color(0.96f, 0.99f, 1.0f, 1.0f));
            if (mat.HasProperty("_RefractionDistort")) mat.SetFloat("_RefractionDistort", refrDistort);
            mat.SetFloat("_FoamRimAmount", foamRim);
            mat.SetFloat("_SunGlintIntensity", sunGlint);
            mat.SetFloat("_SoftParticlesFactor", 4.5f);
            if (mat.HasProperty("_SplashMode")) mat.SetFloat("_SplashMode", (float)mode);

            mat.DisableKeyword("_SPLASHMODE_LIQUIDSHEET");
            mat.DisableKeyword("_SPLASHMODE_CRYSTALBEAD");
            mat.DisableKeyword("_SPLASHMODE_UNDERWATERBUBBLE");
            mat.DisableKeyword("_SPLASHMODE_CROWNFLIPBOOK");
            mat.DisableKeyword("_SPLASHMODE_SURFACEFOAM");
            if (bubbleShader == null)
            {
                if (mode == 1) mat.EnableKeyword("_SPLASHMODE_CRYSTALBEAD");
                else if (mode == 2) mat.EnableKeyword("_SPLASHMODE_UNDERWATERBUBBLE");
                else if (mode == 3) mat.EnableKeyword("_SPLASHMODE_CROWNFLIPBOOK");
                else if (mode == 4) mat.EnableKeyword("_SPLASHMODE_SURFACEFOAM");
                else mat.EnableKeyword("_SPLASHMODE_LIQUIDSHEET");
            }

            if (mode == 3)
            {
                Texture2D crownA, crownN;
                GetOrCreateSplashCrownFlipbookTextures(out crownA, out crownN, false);
                if (mat.HasProperty("_SplashCrownAtlasA")) mat.SetTexture("_SplashCrownAtlasA", crownA);
                if (mat.HasProperty("_SplashCrownAtlasN")) mat.SetTexture("_SplashCrownAtlasN", crownN);
                if (mat.HasProperty("_SplashSSSColor")) mat.SetColor("_SplashSSSColor", new Color(0.18f, 0.78f, 0.88f, 1.0f));
                if (mat.HasProperty("_SplashSSSStrength")) mat.SetFloat("_SplashSSSStrength", 0.58f);
            }
            else if (mode == 4)
            {
                Texture2D ringTex = GetOrCreateSplashFoamRingTexture(false);
                if (mat.HasProperty("_SplashFoamRingTex")) mat.SetTexture("_SplashFoamRingTex", ringTex);
            }

            // Underwater bubbles use dedicated GrabPass-free VRCWater/UnderwaterBubble at Queue 2990 (before Surface 2996)
            // Surface foam renders right above Surface (3006), Crown/Droplet splashes render at 3012.
            mat.renderQueue = (mode == 2) ? 2990 : ((mode == 4) ? 3006 : 3012);

            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>
        /// Creates a 64-Frame (8x8 SubUV) Hero Crown Splash ParticleSystem (3D Curved Petal Mesh or Vertical Rebound Plume).
        /// </summary>
        public static ParticleSystem CreateHeroCrownFlipbookEmitter(
            Transform parent,
            string name,
            Material crownMat,
            bool use3DPetalMesh,
            Vector2 lifeMinMax,
            Vector2 sizeMinMax,
            Vector2 speedMinMax)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.layer = 4; // Water layer: visible to MainCam & Mirrors, excluded from underwater PoolContactSilhouetteCam!

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 256;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMinMax.x, lifeMinMax.y);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speedMinMax.x, speedMinMax.y);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMinMax.x, sizeMinMax.y);
            main.gravityModifier = use3DPetalMesh ? 0.08f : 0.04f;
            if (use3DPetalMesh)
            {
                main.startRotation3D = true;
            }

            var emission = ps.emission;
            emission.enabled = false;

            var shape = ps.shape;
            shape.enabled = false;

            var tsa = ps.textureSheetAnimation;
            tsa.enabled = true;
            tsa.mode = ParticleSystemAnimationMode.Grid;
            tsa.numTilesX = 8;
            tsa.numTilesY = 8;
            tsa.animation = ParticleSystemAnimationType.WholeSheet;
            tsa.timeMode = ParticleSystemAnimationTimeMode.Lifetime;
            tsa.frameOverTime = new ParticleSystem.MinMaxCurve(1.0f, AnimationCurve.Linear(0f, 0f, 1f, 0.999f));
            tsa.cycleCount = 1;

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            AnimationCurve sizeCurve = new AnimationCurve(
                new Keyframe(0.00f, 0.42f),
                new Keyframe(0.18f, 0.96f),
                new Keyframe(0.55f, 1.18f),
                new Keyframe(1.00f, 1.08f));
            sol.size = new ParticleSystem.MinMaxCurve(1.0f, sizeCurve);

            var col = ps.colorOverLifetime;
            col.enabled = true;
            Gradient grad = new Gradient();
            grad.SetKeys(
                new GradientColorKey[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new GradientAlphaKey[]
                {
                    new GradientAlphaKey(0.85f, 0.00f),
                    new GradientAlphaKey(1.00f, 0.12f),
                    new GradientAlphaKey(0.95f, 0.65f),
                    new GradientAlphaKey(0.00f, 1.00f)
                });
            col.color = new ParticleSystem.MinMaxGradient(grad);

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = crownMat;
            if (use3DPetalMesh)
            {
                psr.renderMode = ParticleSystemRenderMode.Mesh;
                psr.mesh = GetOrCreateSplashCrownPetalMesh();
                psr.alignment = ParticleSystemRenderSpace.Local;
                psr.pivot = Vector3.zero;
            }
            else
            {
                psr.renderMode = ParticleSystemRenderMode.VerticalBillboard;
                psr.pivot = new Vector3(0.0f, 0.46f, 0.0f);
            }
            psr.SetActiveVertexStreams(new List<ParticleSystemVertexStream>
            {
                ParticleSystemVertexStream.Position,
                ParticleSystemVertexStream.Color,
                ParticleSystemVertexStream.UV,
                ParticleSystemVertexStream.UV2,
                ParticleSystemVertexStream.AnimBlend,
                ParticleSystemVertexStream.StableRandomX
            });
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            return ps;
        }

        /// <summary>
        /// Creates a Horizontal Expanding Surface Whitewater Foam Collar emitter right at Y = waterY + 0.025m.
        /// </summary>
        public static ParticleSystem CreateSurfaceFoamBurstEmitter(Transform parent, string name, Material foamRingMat)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = Vector3.zero;
            go.layer = 4; // Water layer: excluded from underwater PoolContactSilhouetteCam!

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 128;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.65f, 2.45f);
            main.startSpeed = 0.0f;
            main.startSize = new ParticleSystem.MinMaxCurve(1.25f, 2.10f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28318f);
            main.gravityModifier = 0.0f;

            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            AnimationCurve expandCurve = new AnimationCurve(
                new Keyframe(0.00f, 0.30f),
                new Keyframe(0.22f, 0.92f),
                new Keyframe(0.65f, 1.38f),
                new Keyframe(1.00f, 1.65f));
            sol.size = new ParticleSystem.MinMaxCurve(1.0f, expandCurve);

            var col = ps.colorOverLifetime;
            col.enabled = true;
            Gradient grad = new Gradient();
            grad.SetKeys(
                new GradientColorKey[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new GradientAlphaKey[]
                {
                    new GradientAlphaKey(0.95f, 0.00f),
                    new GradientAlphaKey(0.92f, 0.25f),
                    new GradientAlphaKey(0.55f, 0.65f),
                    new GradientAlphaKey(0.00f, 1.00f)
                });
            col.color = new ParticleSystem.MinMaxGradient(grad);

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = foamRingMat;
            psr.renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            psr.SetActiveVertexStreams(new List<ParticleSystemVertexStream>
            {
                ParticleSystemVertexStream.Position,
                ParticleSystemVertexStream.Color,
                ParticleSystemVertexStream.UV,
                ParticleSystemVertexStream.StableRandomX
            });
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            return ps;
        }

        /// <summary>
        /// Unified ballistic refractive splash particle emitter (cone launch, air drag, StableRandomX SDF seed).
        /// </summary>
        public static ParticleSystem CreateRefractiveSplashEmitter(
            Transform parent,
            string name,
            Material mat,
            Vector2 lifeMinMax,
            Vector2 speedMinMax,
            Vector2 sizeMinMax,
            float gravityMod,
            ParticleSystemRenderMode renderMode,
            float startScale,
            float endScale,
            float coneAngle,
            float coneRadius,
            float velStretch,
            float lenStretch,
            float dragDampen,
            float maxSpeedLimit)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
            go.layer = 4; // Water layer: excludes droplets/bubbles from PoolContactSilhouetteCam self-feedback!

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 1200;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifeMinMax.x, lifeMinMax.y);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speedMinMax.x, speedMinMax.y);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMinMax.x, sizeMinMax.y);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, 6.28318f);
            main.gravityModifier = gravityMod;

            var emission = ps.emission;
            emission.enabled = false;

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = coneAngle;
            shape.radius = coneRadius;

            var limitVel = ps.limitVelocityOverLifetime;
            limitVel.enabled = true;
            limitVel.dampen = dragDampen;
            limitVel.limit = maxSpeedLimit;

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            AnimationCurve sizeCurve = new AnimationCurve(
                new Keyframe(0.0f, startScale),
                new Keyframe(0.32f, Mathf.Lerp(startScale, endScale, 0.68f)),
                new Keyframe(1.0f, endScale));
            sol.size = new ParticleSystem.MinMaxCurve(1.0f, sizeCurve);

            var col = ps.colorOverLifetime;
            col.enabled = true;
            Gradient grad = new Gradient();
            grad.SetKeys(
                new GradientColorKey[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new GradientAlphaKey[]
                {
                    new GradientAlphaKey(0.95f, 0.0f),
                    new GradientAlphaKey(1.00f, 0.15f),
                    new GradientAlphaKey(0.60f, 0.60f),
                    new GradientAlphaKey(0.00f, 1.0f)
                });
            col.color = new ParticleSystem.MinMaxGradient(grad);

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = mat;
            psr.renderMode = renderMode;
            if (renderMode == ParticleSystemRenderMode.Stretch)
            {
                psr.velocityScale = velStretch;
                psr.lengthScale = lenStretch;
            }
            psr.SetActiveVertexStreams(new List<ParticleSystemVertexStream>
            {
                ParticleSystemVertexStream.Position,
                ParticleSystemVertexStream.Color,
                ParticleSystemVertexStream.UV,
                ParticleSystemVertexStream.StableRandomX
            });
            psr.shadowCastingMode = ShadowCastingMode.Off;
            psr.receiveShadows = false;
            return ps;
        }

        public static Texture2D GetOrCreateOceanTwiddleTexture(bool forceRegenerate = false)
        {
            return GetOrCreateOceanTwiddleTexture(256, forceRegenerate);
        }

        public static Texture2D GetOrCreateOceanTwiddleTexture(int resolution, bool forceRegenerate = false)
        {
            int N = (resolution >= 1024) ? 1024 : ((resolution >= 512) ? 512 : ((resolution <= 128) ? 128 : 256));
            int stages = (N == 1024) ? 10 : ((N == 512) ? 9 : ((N == 128) ? 7 : 8));

            if (!forceRegenerate)
            {
                Texture2D pkg = TryLoadPackagedSharedAsset<Texture2D>("T_VRCWater_OceanTwiddle" + N + ".asset");
                if (pkg != null && pkg.width == N && pkg.height == stages) return pkg;
            }
            string texDir = GetWritableSharedTexturesRoot();
            EnsureFolderPath(texDir);
            string assetPath = texDir + "/T_VRCWater_OceanTwiddle" + N + ".asset";
            Texture2D existing = AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
            if (!forceRegenerate && existing != null && existing.width == N && existing.height == stages)
            {
                return existing;
            }

            Texture2D lut = new Texture2D(N, stages, TextureFormat.RGBAFloat, false, true);
            lut.name = "T_VRCWater_OceanTwiddle" + N;
            lut.wrapMode = TextureWrapMode.Clamp;
            lut.filterMode = FilterMode.Point;

            Color[] pixels = new Color[N * stages];
            for (int s = 0; s < stages; s++)
            {
                int half = 1 << s;
                int m = half << 1;
                for (int t = 0; t < N; t++)
                {
                    int kInBlock = t % m;
                    bool isUpper = kInBlock < half;
                    int j = isUpper ? kInBlock : (kInBlock - half);
                    int baseIdx = (t / m) * m;
                    int evenIdx = baseIdx + j;
                    int oddIdx = baseIdx + j + half;

                    int evenSrc = (s == 0) ? BitReverseN(evenIdx, stages) : evenIdx;
                    int oddSrc = (s == 0) ? BitReverseN(oddIdx, stages) : oddIdx;

                    float ang = (6.28318530718f * j) / m;
                    float wr = Mathf.Cos(ang);
                    float wi = Mathf.Sin(ang);
                    if (!isUpper)
                    {
                        wr = -wr;
                        wi = -wi;
                    }
                    pixels[s * N + t] = new Color(wr, wi, (float)evenSrc, (float)oddSrc);
                }
            }

            lut.SetPixels(pixels);
            lut.Apply(false, false);

            if (existing != null)
            {
                EditorUtility.CopySerialized(lut, existing);
                Object.DestroyImmediate(lut);
                EditorUtility.SetDirty(existing);
                AssetDatabase.SaveAssets();
                return existing;
            }
            AssetDatabase.CreateAsset(lut, assetPath);
            EditorUtility.SetDirty(lut);
            AssetDatabase.SaveAssets();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        private static int BitReverseN(int x, int bits)
        {
            int r = 0;
            for (int i = 0; i < bits; i++)
            {
                r = (r << 1) | (x & 1);
                x >>= 1;
            }
            return r;
        }

        /// <summary>
        /// Pre-allocates & binds BOTH Cascade B (Wind Chop 128/256/512/1024) and Cascade A (Macro Swell 128x128)
        /// RenderTextures & Twiddle LUTs onto a VRCWaterOceanFFTController (zero runtime RenderTexture allocation!).
        /// </summary>
        public static void EnsureDualCascadeOceanFFTAssets(
            VRCWaterOceanFFTController ctrl,
            string texDir,
            int chopResolution = 512)
        {
            if (ctrl == null) return;
            EnsureFolderPath(texDir);
            int safeChopRes = (chopResolution >= 1024) ? 1024 : ((chopResolution >= 512) ? 512 : ((chopResolution <= 128) ? 128 : 256));

            // Cascade B (Wind Chop: 512x512 default on High Tier; hardware Trilinear Mipmaps + Aniso 8 on Normal/Foam!)
            ctrl.twiddleLUT = GetOrCreateOceanTwiddleTexture(safeChopRes);
            ctrl.rtH0 = CreateOrUpdateOceanRT(texDir + "/RT_OceanH0.renderTexture", safeChopRes, RenderTextureFormat.ARGBFloat, FilterMode.Point, TextureWrapMode.Repeat, false);
            ctrl.rtPingA = CreateOrUpdateOceanRT(texDir + "/RT_OceanPingA.renderTexture", safeChopRes, RenderTextureFormat.ARGBFloat, FilterMode.Point, TextureWrapMode.Repeat, false);
            ctrl.rtPingB = CreateOrUpdateOceanRT(texDir + "/RT_OceanPingB.renderTexture", safeChopRes, RenderTextureFormat.ARGBFloat, FilterMode.Point, TextureWrapMode.Repeat, false);
            ctrl.rtDisp = CreateOrUpdateOceanRT(texDir + "/RT_OceanDisp.renderTexture", safeChopRes, RenderTextureFormat.ARGBHalf, FilterMode.Bilinear, TextureWrapMode.Repeat, false);
            ctrl.rtNormalFoamA = CreateOrUpdateOceanRT(texDir + "/RT_OceanNormalFoamA.renderTexture", safeChopRes, RenderTextureFormat.ARGBHalf, FilterMode.Trilinear, TextureWrapMode.Repeat, true);
            ctrl.rtNormalFoamB = CreateOrUpdateOceanRT(texDir + "/RT_OceanNormalFoamB.renderTexture", safeChopRes, RenderTextureFormat.ARGBHalf, FilterMode.Trilinear, TextureWrapMode.Repeat, true);

            // Cascade A (Macro Swell: fixed 128x128 -> only 1/16 pixels of 512^2, <0.08ms; hardware Trilinear Mipmaps on Normal/Foam!)
            ctrl.macroTwiddleLUT = GetOrCreateOceanTwiddleTexture(128);
            ctrl.rtMacroH0 = CreateOrUpdateOceanRT(texDir + "/RT_OceanMacroH0.renderTexture", 128, RenderTextureFormat.ARGBFloat, FilterMode.Point, TextureWrapMode.Repeat, false);
            ctrl.rtMacroPingA = CreateOrUpdateOceanRT(texDir + "/RT_OceanMacroPingA.renderTexture", 128, RenderTextureFormat.ARGBFloat, FilterMode.Point, TextureWrapMode.Repeat, false);
            ctrl.rtMacroPingB = CreateOrUpdateOceanRT(texDir + "/RT_OceanMacroPingB.renderTexture", 128, RenderTextureFormat.ARGBFloat, FilterMode.Point, TextureWrapMode.Repeat, false);
            ctrl.rtMacroDisp = CreateOrUpdateOceanRT(texDir + "/RT_OceanMacroDisp.renderTexture", 128, RenderTextureFormat.ARGBHalf, FilterMode.Bilinear, TextureWrapMode.Repeat, false);
            ctrl.rtMacroNormA = CreateOrUpdateOceanRT(texDir + "/RT_OceanMacroNormA.renderTexture", 128, RenderTextureFormat.ARGBHalf, FilterMode.Trilinear, TextureWrapMode.Repeat, true);
            ctrl.rtMacroNormB = CreateOrUpdateOceanRT(texDir + "/RT_OceanMacroNormB.renderTexture", 128, RenderTextureFormat.ARGBHalf, FilterMode.Trilinear, TextureWrapMode.Repeat, true);

            // Cascade C (Live Short-Wave & Capillary Detail: fixed 128x128, L_C ~ 9.3m, <0.07ms; true physical dispersion!)
            ctrl.detailTwiddleLUT = ctrl.macroTwiddleLUT;
            ctrl.rtDetailH0 = CreateOrUpdateOceanRT(texDir + "/RT_OceanDetailH0.renderTexture", 128, RenderTextureFormat.ARGBFloat, FilterMode.Point, TextureWrapMode.Repeat, false);
            ctrl.rtDetailPingA = CreateOrUpdateOceanRT(texDir + "/RT_OceanDetailPingA.renderTexture", 128, RenderTextureFormat.ARGBFloat, FilterMode.Point, TextureWrapMode.Repeat, false);
            ctrl.rtDetailPingB = CreateOrUpdateOceanRT(texDir + "/RT_OceanDetailPingB.renderTexture", 128, RenderTextureFormat.ARGBFloat, FilterMode.Point, TextureWrapMode.Repeat, false);
            ctrl.rtDetailDisp = CreateOrUpdateOceanRT(texDir + "/RT_OceanDetailDisp.renderTexture", 128, RenderTextureFormat.ARGBHalf, FilterMode.Bilinear, TextureWrapMode.Repeat, false);
            ctrl.rtDetailNormA = CreateOrUpdateOceanRT(texDir + "/RT_OceanDetailNormA.renderTexture", 128, RenderTextureFormat.ARGBHalf, FilterMode.Trilinear, TextureWrapMode.Repeat, true);
            ctrl.rtDetailNormB = CreateOrUpdateOceanRT(texDir + "/RT_OceanDetailNormB.renderTexture", 128, RenderTextureFormat.ARGBHalf, FilterMode.Trilinear, TextureWrapMode.Repeat, true);
            if (ctrl.detailPatchSize <= 1.0f) ctrl.detailPatchSize = 9.3f;
            if (ctrl.detailSplitWavelength <= 0.5f) ctrl.detailSplitWavelength = 4.2f;
            if (ctrl.oceanDepth <= 0.5f)
            {
                ctrl.oceanDepth = 80.0f;
                if (ctrl.swellCoherence <= 1e-4f) ctrl.swellCoherence = 0.38f;
            }
            SyncUdonProxyToBacking(ctrl);
        }

        public static RenderTexture CreateOrUpdateOceanRT(
            string assetPath,
            int resolution,
            RenderTextureFormat format,
            FilterMode filterMode,
            TextureWrapMode wrapMode,
            bool enableAutoMips = false)
        {
            EnsureFolderPath(Path.GetDirectoryName(assetPath));
            RenderTexture rt = AssetDatabase.LoadAssetAtPath<RenderTexture>(assetPath);
            int targetAniso = enableAutoMips ? 8 : ((filterMode != FilterMode.Point) ? 4 : 0);
            bool needsCreate = (rt == null || rt.width != resolution || rt.height != resolution
                             || rt.format != format || rt.useMipMap != enableAutoMips || rt.autoGenerateMips != enableAutoMips);
            if (rt == null)
            {
                rt = new RenderTexture(resolution, resolution, 0, format, RenderTextureReadWrite.Linear);
                rt.name = Path.GetFileNameWithoutExtension(assetPath);
                rt.useMipMap = enableAutoMips;
                rt.autoGenerateMips = enableAutoMips;
                rt.wrapMode = wrapMode;
                rt.filterMode = filterMode;
                rt.anisoLevel = targetAniso;
                rt.Create();
                AssetDatabase.CreateAsset(rt, assetPath);
            }
            else if (needsCreate)
            {
                if (RenderTexture.active == rt) RenderTexture.active = null;
                rt.Release();
                rt.width = resolution;
                rt.height = resolution;
                rt.format = format;
                rt.useMipMap = enableAutoMips;
                rt.autoGenerateMips = enableAutoMips;
                rt.wrapMode = wrapMode;
                rt.filterMode = filterMode;
                rt.anisoLevel = targetAniso;
                rt.Create();
            }
            else
            {
                bool propChanged = (rt.wrapMode != wrapMode)
                                || (rt.filterMode != filterMode)
                                || (rt.anisoLevel != targetAniso);
                if (propChanged)
                {
                    rt.wrapMode = wrapMode;
                    rt.filterMode = filterMode;
                    rt.anisoLevel = targetAniso;
                    EditorUtility.SetDirty(rt);
                }
                if (!rt.IsCreated())
                {
                    rt.Create();
                }
            }
            if (needsCreate)
            {
                EditorUtility.SetDirty(rt);
            }
            return rt;
        }

        /// <summary>
        /// Runs N offscreen Dual-Cascade JONSWAP FFT Blit passes in Edit Mode so newly created or preset-switched
        /// open-ocean rigs display live 3D waves and Jacobian whitecaps immediately in Scene View.
        /// </summary>
        public static void WarmupOceanFFTPreview(VRCWaterOceanFFTController ctrl, int frames = 6)
        {
            if (ctrl == null || ctrl.oceanFftMaterial == null || ctrl.twiddleLUT == null
                || ctrl.rtH0 == null || ctrl.rtPingA == null || ctrl.rtPingB == null
                || ctrl.rtDisp == null || ctrl.rtNormalFoamA == null || ctrl.rtNormalFoamB == null)
            {
                return;
            }

            bool hasMacro = ctrl.macroTwiddleLUT != null
                         && ctrl.rtMacroH0 != null && ctrl.rtMacroPingA != null && ctrl.rtMacroPingB != null
                         && ctrl.rtMacroDisp != null && ctrl.rtMacroNormA != null && ctrl.rtMacroNormB != null;
            bool hasDetail = ctrl.detailTwiddleLUT != null
                          && ctrl.rtDetailH0 != null && ctrl.rtDetailPingA != null && ctrl.rtDetailPingB != null
                          && ctrl.rtDetailDisp != null && ctrl.rtDetailNormA != null && ctrl.rtDetailNormB != null;

            float safePatchB = Mathf.Max(ctrl.patchSize, 8.0f);
            float safePatchA = Mathf.Max(ctrl.macroPatchSize, 40.0f);
            float safePatchC = (ctrl.detailPatchSize > 1.0f) ? Mathf.Clamp(ctrl.detailPatchSize, 3.0f, 24.0f) : 9.3f;
            float safeDepth = (ctrl.oceanDepth > 0.5f) ? Mathf.Clamp(ctrl.oceanDepth, 2.0f, 500.0f) : 80.0f;
            float kSplit = 6.28318530718f / Mathf.Clamp(ctrl.cascadeSplitWavelength, 6.0f, 60.0f);
            float safeSplitC = (ctrl.detailSplitWavelength > 0.5f) ? Mathf.Clamp(ctrl.detailSplitWavelength, 1.8f, 12.0f) : 4.2f;
            float kSplitC = Mathf.Max(6.28318530718f / safeSplitC, kSplit * 1.65f);

            RenderTexture prevActive = RenderTexture.active;
            Material mat = new Material(ctrl.oceanFftMaterial);
            mat.hideFlags = HideFlags.HideAndDontSave;
            RenderTexture lastNormB = ctrl.rtNormalFoamA;
            RenderTexture lastNormA = ctrl.rtMacroNormA;
            RenderTexture lastNormC = ctrl.rtDetailNormA;
            try
            {
                mat.SetFloat("_OceanWindSpeed", Mathf.Clamp(ctrl.windSpeed, 2.0f, 32.0f));
                mat.SetFloat("_OceanFetch", Mathf.Max(ctrl.fetch, 1000.0f));
                mat.SetFloat("_OceanGamma", Mathf.Clamp(ctrl.gamma, 1.0f, 7.0f));
                mat.SetFloat("_OceanDepthTMA", safeDepth);
                mat.SetFloat("_OceanSwellCoherence", Mathf.Clamp01(ctrl.swellCoherence));
                mat.SetFloat("_OceanWindAngle", ctrl.windAngle);
                mat.SetFloat("_OceanDirectionality", Mathf.Clamp01(ctrl.directionality));
                mat.SetFloat("_OceanSpreadExp", Mathf.Clamp(ctrl.spreadExp, 1.0f, 6.0f));
                mat.SetFloat("_OceanAmplitude", Mathf.Max(ctrl.amplitude, 0.0f));
                mat.SetFloat("_OceanSuppression", Mathf.Max(ctrl.suppression, 0.0f));
                mat.SetFloat("_OceanCrossSwellStrength", Mathf.Clamp01(ctrl.crossSwellStrength));
                mat.SetFloat("_OceanCrossSwellAngle", ctrl.crossSwellAngle);
                mat.SetFloat("_OceanWaveSpeed", Mathf.Max(ctrl.waveSpeed, 0.0f));
                mat.SetFloat("_OceanChoppiness", Mathf.Max(ctrl.choppiness, 0.0f));
                mat.SetFloat("_OceanDeltaTime", 0.15f);
                mat.SetFloat("_OceanFoamThreshold", ctrl.foamThreshold);
                mat.SetFloat("_OceanFoamGamma", Mathf.Clamp(ctrl.foamGamma, 0.4f, 3.0f));

                int steps = Mathf.Clamp(frames, 1, 12);

                // Warm up Cascade B (Wind Chop: [kSplit .. kSplitC] when A & C active)
                lastNormB = WarmupSingleCascadeEdit(
                    mat, ctrl.twiddleLUT, ctrl.rtH0, ctrl.rtPingA, ctrl.rtPingB, ctrl.rtDisp,
                    ctrl.rtNormalFoamA, ctrl.rtNormalFoamB,
                    safePatchB, hasMacro ? kSplit : 0.0f, hasDetail ? kSplitC : 1000.0f, 0.0f, ctrl.foamDecay, steps);

                // Warm up Cascade A (Macro Swell 128^2)
                if (hasMacro)
                {
                    lastNormA = WarmupSingleCascadeEdit(
                        mat, ctrl.macroTwiddleLUT, ctrl.rtMacroH0, ctrl.rtMacroPingA, ctrl.rtMacroPingB, ctrl.rtMacroDisp,
                        ctrl.rtMacroNormA, ctrl.rtMacroNormB,
                        safePatchA, 0.0f, kSplit, 11.0f, ctrl.foamDecay, steps);
                }

                // Warm up Cascade C (Live Short-Wave Detail 128^2)
                if (hasDetail)
                {
                    lastNormC = WarmupSingleCascadeEdit(
                        mat, ctrl.detailTwiddleLUT, ctrl.rtDetailH0, ctrl.rtDetailPingA, ctrl.rtDetailPingB, ctrl.rtDetailDisp,
                        ctrl.rtDetailNormA, ctrl.rtDetailNormB,
                        safePatchC, kSplitC, 1000.0f, 23.0f, ctrl.foamDecay, steps);
                }
            }
            finally
            {
                RenderTexture.active = prevActive;
                Object.DestroyImmediate(mat);
            }

            Shader.SetGlobalTexture("_UdonVRCWater_OceanDispTex", ctrl.rtDisp);
            Shader.SetGlobalTexture("_UdonVRCWater_OceanNormalFoamTex", lastNormB);
            Shader.SetGlobalVector("_UdonVRCWater_OceanParams", new Vector4(safePatchB, ctrl.choppiness, 1.0f, ctrl.windAngle * Mathf.Deg2Rad));
            if (hasMacro)
            {
                Shader.SetGlobalTexture("_UdonVRCWater_OceanMacroDispTex", ctrl.rtMacroDisp);
                Shader.SetGlobalTexture("_UdonVRCWater_OceanMacroNormTex", lastNormA);
                Shader.SetGlobalVector("_UdonVRCWater_OceanMacroParams", new Vector4(safePatchA, ctrl.choppiness, 1.0f, ctrl.crossSwellAngle * Mathf.Deg2Rad));
            }
            else
            {
                Shader.SetGlobalVector("_UdonVRCWater_OceanMacroParams", Vector4.zero);
            }
            if (hasDetail)
            {
                Shader.SetGlobalTexture("_UdonVRCWater_OceanDetailDispTex", ctrl.rtDetailDisp);
                Shader.SetGlobalTexture("_UdonVRCWater_OceanDetailNormTex", lastNormC);
                Shader.SetGlobalVector("_UdonVRCWater_OceanDetailParams", new Vector4(safePatchC, ctrl.choppiness, 1.0f, ctrl.windAngle * Mathf.Deg2Rad));
            }
            else
            {
                Shader.SetGlobalVector("_UdonVRCWater_OceanDetailParams", Vector4.zero);
            }
        }

        private static RenderTexture WarmupSingleCascadeEdit(
            Material mat,
            Texture2D lut,
            RenderTexture rtH0,
            RenderTexture rtPingA,
            RenderTexture rtPingB,
            RenderTexture rtDisp,
            RenderTexture rtNormA,
            RenderTexture rtNormB,
            float patchSize,
            float minK,
            float maxK,
            float seedOffset,
            float foamDecay,
            int steps)
        {
            int nRes = rtH0.width;
            int stages = (nRes >= 1024) ? 10 : ((nRes >= 512) ? 9 : ((nRes <= 128) ? 7 : 8));

            mat.SetFloat("_OceanN", (float)nRes);
            mat.SetFloat("_OceanPatchSize", patchSize);
            mat.SetTexture("_OceanTwiddleTex", lut);
            mat.SetFloat("_OceanCascadeMinK", minK);
            mat.SetFloat("_OceanCascadeMaxK", maxK);
            mat.SetFloat("_OceanSeedOffset", seedOffset);
            Graphics.Blit(lut, rtH0, mat, 0);

            bool toggle = false;
            RenderTexture lastNorm = rtNormA;
            for (int f = 0; f < steps; f++)
            {
                mat.SetFloat("_OceanSimTime", 12.0f + f * 0.15f);
                Graphics.Blit(rtH0, rtPingA, mat, 1);

                RenderTexture src = rtPingA;
                RenderTexture dst = rtPingB;
                for (int s = 0; s < stages; s++)
                {
                    mat.SetFloat("_FFTStage", (float)s);
                    Graphics.Blit(src, dst, mat, 2);
                    RenderTexture tmp = src; src = dst; dst = tmp;
                }
                for (int s = 0; s < stages; s++)
                {
                    mat.SetFloat("_FFTStage", (float)s);
                    Graphics.Blit(src, dst, mat, 3);
                    RenderTexture tmp = src; src = dst; dst = tmp;
                }
                Graphics.Blit(src, rtDisp, mat, 4);

                RenderTexture prevF = toggle ? rtNormB : rtNormA;
                RenderTexture nextF = toggle ? rtNormA : rtNormB;
                mat.SetTexture("_OceanPrevFoamTex", prevF);
                mat.SetFloat("_OceanFoamDecay", (f == 0) ? 0.0f : Mathf.Clamp(foamDecay, 0.80f, 0.998f));
                Graphics.Blit(rtDisp, nextF, mat, 5);
                if (f == 0)
                {
                    Graphics.Blit(nextF, prevF);
                }
                toggle = !toggle;
                lastNorm = nextF;
            }
            return lastNorm;
        }

        /// <summary>
        /// Builds a crack-free 3-zone C1-smooth concentric graded infinite ocean mesh:
        /// - Zone 1 (0 .. ~1.68m): Ultra-fine uniform near-lens core (0.06m High / 0.12m Perf -> <1.1mm waterline chord error!)
        /// - Zone 2 (~1.68m .. coreHalfSpan): Smooth C1 quadratic ramp for crisp 3D curling coastal breaking waves
        /// - Zone 3 (coreHalfSpan .. outerRadius 6,000m+): Smooth C1 cubic stretch to distant ocean horizon
        /// Emits rings strictly outer-to-inner for ZWrite-Off back-to-front painter's order!
        /// </summary>
        public static Mesh CreateInfiniteOceanMesh(
            string assetPath,
            float coreHalfSpan,
            float outerRadius,
            int halfGridCount,
            out float gridStepMeters)
        {
            EnsureFolderPath(Path.GetDirectoryName(assetPath));
            int M = Mathf.Clamp(halfGridCount, 48, 176);

            // Zone 1: Ultra-fine near-lens waterline core (0.05m Ultra-HD / 0.06m High / 0.12m Perf -> razor-flush waterline!)
            float lensStep = (M >= 152) ? 0.05f : ((M >= 112) ? 0.06f : 0.12f);
            int lensSteps = Mathf.Clamp(Mathf.RoundToInt(M * 0.15f), 12, 26);
            float lensSpan = lensSteps * lensStep;
            gridStepMeters = lensStep;

            // Zone 2: Extended wide coastal & bay surf LOD core (up to 185m+ radius at 4x finer density -> eliminates distant shore sawteeth!)
            int coreSteps = Mathf.Max(lensSteps + 24, Mathf.RoundToInt(M * 0.75f));
            float midSteps = (float)(coreSteps - lensSteps);
            float safeCoreSpan = Mathf.Max(coreHalfSpan, lensSpan + lensStep * midSteps * 1.5f);
            float midRem = safeCoreSpan - lensSpan - lensStep * midSteps;
            float slopeAtCore = lensStep + 2.0f * midRem / Mathf.Max(midSteps, 1.0f);

            // Zone 3: Smooth C1 cubic radial stretch out to 6,000m+ horizon matching slopeAtCore at coreSteps!
            float outerSteps = (float)(M - coreSteps);
            float safeOuterRadius = Mathf.Max(outerRadius, safeCoreSpan + slopeAtCore * outerSteps + 200.0f);
            float outerSpan = safeOuterRadius - safeCoreSpan;

            int side = M * 2 + 1;
            float[] axisCoords = new float[side];
            for (int i = -M; i <= M; i++)
            {
                int absI = Mathf.Abs(i);
                float sign = (i < 0) ? -1.0f : 1.0f;
                float dist;
                if (absI <= lensSteps)
                {
                    dist = absI * lensStep;
                }
                else if (absI <= coreSteps)
                {
                    float u = (absI - lensSteps) / midSteps;
                    dist = lensSpan + lensStep * midSteps * u + midRem * (u * u);
                }
                else
                {
                    float t = (absI - coreSteps) / outerSteps;
                    float linTerm = slopeAtCore * outerSteps * t;
                    float remSpan = Mathf.Max(outerSpan - slopeAtCore * outerSteps, 0.0f);
                    dist = safeCoreSpan + linTerm + remSpan * (t * t * t);
                }
                axisCoords[i + M] = sign * dist;
            }

            int vCount = side * side;
            Vector3[] verts = new Vector3[vCount];
            Vector3[] norms = new Vector3[vCount];
            Vector4[] tangs = new Vector4[vCount];
            Vector2[] uvs = new Vector2[vCount];

            float invOuter = 0.5f / Mathf.Max(safeOuterRadius, 1.0f);
            for (int iz = 0; iz < side; iz++)
            {
                float wz = axisCoords[iz];
                for (int ix = 0; ix < side; ix++)
                {
                    int idx = iz * side + ix;
                    float wx = axisCoords[ix];
                    verts[idx] = new Vector3(wx, 0f, wz);
                    norms[idx] = Vector3.up;
                    tangs[idx] = new Vector4(1f, 0f, 0f, -1f);
                    uvs[idx] = new Vector2(wx * invOuter + 0.5f, wz * invOuter + 0.5f);
                }
            }

            int quadSide = side - 1;
            int[] tris = new int[quadSide * quadSide * 6];
            int ti = 0;
            // Emit concentric Chebyshev rings strictly outer-to-inner (horizon -> camera feet)
            // so ZWrite-Off transparent swells always render in back-to-front painter's order!
            for (int r = M - 1; r >= 0; r--)
            {
                int minQ = M - 1 - r;
                int maxQ = M + r;
                for (int iz = minQ; iz <= maxQ; iz++)
                {
                    for (int ix = minQ; ix <= maxQ; ix++)
                    {
                        if (iz > minQ && iz < maxQ && ix > minQ && ix < maxQ) continue;
                        int bl = iz * side + ix;
                        int br = bl + 1;
                        int tl = bl + side;
                        int tr = tl + 1;
                        // Alternating checkerboard diamond split eliminates 45-degree diagonal sawtooth bias on coastal waves!
                        if (((ix + iz) & 1) == 0)
                        {
                            tris[ti++] = bl; tris[ti++] = tl; tris[ti++] = tr;
                            tris[ti++] = bl; tris[ti++] = tr; tris[ti++] = br;
                        }
                        else
                        {
                            tris[ti++] = bl; tris[ti++] = tl; tris[ti++] = br;
                            tris[ti++] = tl; tris[ti++] = tr; tris[ti++] = br;
                        }
                    }
                }
            }

            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (mesh == null)
            {
                mesh = new Mesh();
                mesh.name = Path.GetFileNameWithoutExtension(assetPath);
                AssetDatabase.CreateAsset(mesh, assetPath);
            }
            else
            {
                mesh.Clear();
            }

            mesh.indexFormat = (vCount > 65000) ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.vertices = verts;
            mesh.normals = norms;
            mesh.tangents = tangs;
            mesh.uv = uvs;
            mesh.triangles = tris;
            // Expanded bounds (+/-7000m) ensure GPU camera-locked ocean mesh never frustum-culls in Scene View or VR!
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(safeOuterRadius * 2.4f, 60.0f, safeOuterRadius * 2.4f));
            EditorUtility.SetDirty(mesh);
            return mesh;
        }

        private static bool IsUdonProgramAssetReady(System.Type scriptType, bool requireLoaded)
        {
            UdonSharpProgramAsset prog = UdonSharpEditorUtility.GetUdonSharpProgramAsset(scriptType);
            return prog != null
                && prog.ScriptVersion >= UdonSharpProgramVersion.CurrentVersion
                && prog.CompiledVersion >= UdonSharpProgramVersion.CurrentVersion
                && (prog.GetRealProgram() != null || (!requireLoaded && prog.GetSerializedUdonProgramAsset() != null));
        }

        public static bool AreAllUdonSharpProgramAssetsReady()
        {
            return CheckUdonPrograms(false);
        }

        private static bool CheckUdonPrograms(bool requireLoaded)
        {
            return IsUdonProgramAssetReady(typeof(VRCWaterZone), requireLoaded)
                && IsUdonProgramAssetReady(typeof(VRCWaterFluxController), requireLoaded)
                && IsUdonProgramAssetReady(typeof(VRCWaterBuoyancy), requireLoaded)
                && IsUdonProgramAssetReady(typeof(VRCWaterPlayerSwim), requireLoaded)
                && IsUdonProgramAssetReady(typeof(VRCWaterOceanFFTController), requireLoaded)
                && IsUdonProgramAssetReady(typeof(VRCWaterSpatialAudio), requireLoaded);
        }

        public static bool EnsureUdonSharpProgramAssets(bool blockUntilCompiled)
        {
            string root = ResolveSystemRoot();
            string[] scriptPaths = new string[]
            {
                root + "/Udon/VRCWaterZone.cs",
                root + "/Udon/VRCWaterFluxController.cs",
                root + "/Udon/VRCWaterBuoyancy.cs",
                root + "/Udon/VRCWaterPlayerSwim.cs",
                root + "/Udon/VRCWaterOceanFFTController.cs",
                root + "/Udon/VRCWaterSpatialAudio.cs",
            };

            bool changed = false;

            // Ensure UdonSharpAssemblyDefinition (.asset) exists alongside VRCWater.Udon.asmdef!
            string asmdefPath = root + "/Udon/VRCWater.Udon.asmdef";
            AssemblyDefinitionAsset asmDefAsset = AssetDatabase.LoadAssetAtPath<AssemblyDefinitionAsset>(asmdefPath);
            if (asmDefAsset != null)
            {
                string uSharpAsmPath = root + "/Udon/VRCWater.Udon.asset";
                UdonSharpAssemblyDefinition uSharpAsm = AssetDatabase.LoadAssetAtPath<UdonSharpAssemblyDefinition>(uSharpAsmPath);
                if (uSharpAsm == null && !root.StartsWith("Packages/"))
                {
                    uSharpAsm = ScriptableObject.CreateInstance<UdonSharpAssemblyDefinition>();
                    uSharpAsm.sourceAssembly = asmDefAsset;
                    AssetDatabase.CreateAsset(uSharpAsm, uSharpAsmPath);
                    EditorUtility.SetDirty(uSharpAsm);
                    changed = true;
                }
                else if (uSharpAsm != null && uSharpAsm.sourceAssembly != asmDefAsset)
                {
                    uSharpAsm.sourceAssembly = asmDefAsset;
                    EditorUtility.SetDirty(uSharpAsm);
                    changed = true;
                }
            }

            for (int i = 0; i < scriptPaths.Length; i++)
            {
                string csPath = scriptPaths[i];
                string assetPath = Path.ChangeExtension(csPath, ".asset").Replace("\\", "/");
                MonoScript monoScript = AssetDatabase.LoadAssetAtPath<MonoScript>(csPath);
                if (monoScript == null)
                {
                    Debug.LogError("[VRCWater] Missing UdonSharp script: " + csPath);
                    return false;
                }

                System.Type scriptType = monoScript.GetClass();
                UdonSharpProgramAsset prog = (scriptType != null) ? UdonSharpEditorUtility.GetUdonSharpProgramAsset(scriptType) : null;
                if (prog == null)
                {
                    prog = AssetDatabase.LoadAssetAtPath<UdonSharpProgramAsset>(assetPath);
                }
                if (prog == null)
                {
                    string writePath = assetPath;
                    if (root.StartsWith("Packages/"))
                    {
                        string fallbackDir = InstancesRoot + "/UdonPrograms";
                        EnsureFolderPath(fallbackDir);
                        writePath = fallbackDir + "/" + Path.GetFileNameWithoutExtension(csPath) + ".asset";
                        prog = AssetDatabase.LoadAssetAtPath<UdonSharpProgramAsset>(writePath);
                    }
                    if (prog == null)
                    {
                        prog = ScriptableObject.CreateInstance<UdonSharpProgramAsset>();
                        prog.sourceCsScript = monoScript;
                        prog.ScriptVersion = UdonSharpProgramVersion.CurrentVersion;
                        AssetDatabase.CreateAsset(prog, writePath);
                        EditorUtility.SetDirty(prog);
                        changed = true;
                    }
                }
                else
                {
                    if (prog.sourceCsScript != monoScript)
                    {
                        prog.sourceCsScript = monoScript;
                        EditorUtility.SetDirty(prog);
                        changed = true;
                    }
                    if (prog.ScriptVersion < UdonSharpProgramVersion.CurrentVersion)
                    {
                        prog.ScriptVersion = UdonSharpProgramVersion.CurrentVersion;
                        EditorUtility.SetDirty(prog);
                        changed = true;
                    }
                }
            }

            if (changed)
            {
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

                MethodInfo clearCache = typeof(UdonSharpProgramAsset).GetMethod(
                    "ClearProgramAssetCache",
                    BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static);
                if (clearCache != null)
                {
                    clearCache.Invoke(null, null);
                }
            }

            if (blockUntilCompiled || changed)
            {
                // SDK 3.10 may lazily query the AssetDatabase on its compiler worker
                // during a cold import. Resolve the assembly list here on the main thread.
                System.Type cache = typeof(UdonSharpProgramAsset).Assembly.GetType(
                    "UdonSharp.Compiler.Udon.CompilerUdonInterface");
                cache?.GetProperty("UdonSharpAssemblyDefinitions",
                    BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
                UdonSharpProgramAsset.CompileAllCsPrograms(true);
                if (blockUntilCompiled)
                {
                    System.Type compilerType = typeof(UdonSharpProgramAsset).Assembly.GetType("UdonSharp.Compiler.UdonSharpCompilerV1");
                    if (compilerType != null)
                    {
                        MethodInfo waitMethod = compilerType.GetMethod(
                            "WaitForCompile",
                            BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static);
                        if (waitMethod != null)
                        {
                            waitMethod.Invoke(null, null);
                        }
                    }
                }
            }

            return CheckUdonPrograms(blockUntilCompiled);
        }

        // ---- Noise helpers ----
        // HLSL-equivalent smoothstep(edge0, edge1, x) returning [0, 1].
        // NOTE: Unity's Mathf.SmoothStep(from, to, t) interpolates FROM->TO by t, NOT edge-remapping!
        private static float SmoothStep01(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / Mathf.Max(edge1 - edge0, 1e-6f));
            return t * t * (3.0f - 2.0f * t);
        }

        private static float TileableWorleyEdge(float u, float v, int cells, float edgeWidth = 0.24f)
        {
            float px = u * cells;
            float py = v * cells;
            int ix = Mathf.FloorToInt(px);
            int iy = Mathf.FloorToInt(py);
            float f1 = 10f, f2 = 10f;

            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    int cx = ((ix + dx) % cells + cells) % cells;
                    int cy = ((iy + dy) % cells + cells) % cells;
                    Vector2 jitter = Hash22(cx, cy, cells);
                    float sx = (ix + dx + jitter.x) - px;
                    float sy = (iy + dy + jitter.y) - py;
                    float d = Mathf.Sqrt(sx * sx + sy * sy);
                    if (d < f1) { f2 = f1; f1 = d; }
                    else if (d < f2) { f2 = d; }
                }
            }
            return 1.0f - SmoothStep01(0.0f, edgeWidth, f2 - f1);
        }

        private static float TileableWorleyCellDist(float u, float v, int cells)
        {
            float px = u * cells;
            float py = v * cells;
            int ix = Mathf.FloorToInt(px);
            int iy = Mathf.FloorToInt(py);
            float f1 = 10f;

            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    int cx = ((ix + dx) % cells + cells) % cells;
                    int cy = ((iy + dy) % cells + cells) % cells;
                    Vector2 jitter = Hash22(cx, cy, cells);
                    float sx = (ix + dx + jitter.x) - px;
                    float sy = (iy + dy + jitter.y) - py;
                    float d = Mathf.Sqrt(sx * sx + sy * sy);
                    if (d < f1) f1 = d;
                }
            }
            return Mathf.Clamp01(f1);
        }

        private static Vector2 Hash22(int x, int y, int seed)
        {
            float h1 = Mathf.Repeat(Mathf.Sin(x * 127.1f + y * 311.7f + seed * 17.3f) * 43758.5453f, 1f);
            float h2 = Mathf.Repeat(Mathf.Sin(x * 269.5f + y * 183.3f + seed * 31.7f) * 43758.5453f, 1f);
            return new Vector2(0.12f + 0.76f * h1, 0.12f + 0.76f * h2);
        }

        private static float[] BuildPeriodicGrid3D(int p, int seed)
        {
            float[] g = new float[p * p * p];
            for (int z = 0; z < p; z++)
                for (int y = 0; y < p; y++)
                    for (int x = 0; x < p; x++)
                        g[(z * p + y) * p + x] = Hash3D01(x, y, z, seed);
            return g;
        }

        private static Vector3[] BuildPeriodicWorleyPoints3D(int p, int seed)
        {
            Vector3[] pts = new Vector3[p * p * p];
            for (int z = 0; z < p; z++)
                for (int y = 0; y < p; y++)
                    for (int x = 0; x < p; x++)
                        pts[(z * p + y) * p + x] = new Vector3(
                            0.12f + 0.76f * Hash3D01(x, y, z, seed + 17),
                            0.12f + 0.76f * Hash3D01(x, y, z, seed + 53),
                            0.12f + 0.76f * Hash3D01(x, y, z, seed + 97));
            return pts;
        }

        private static float Hash3D01(int x, int y, int z, int seed)
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + z * 2147483647 + seed * 1274126177);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= (h >> 16);
            return (h & 0x00FFFFFFu) / 16777215.0f;
        }

        private static float SamplePeriodicValue3D(float[] g, int p, float fx, float fy, float fz)
        {
            float sx = fx * p, sy = fy * p, sz = fz * p;
            int x0 = ((int)Mathf.Floor(sx)) % p; if (x0 < 0) x0 += p;
            int y0 = ((int)Mathf.Floor(sy)) % p; if (y0 < 0) y0 += p;
            int z0 = ((int)Mathf.Floor(sz)) % p; if (z0 < 0) z0 += p;
            int x1 = (x0 + 1) % p, y1 = (y0 + 1) % p, z1 = (z0 + 1) % p;

            float tx = sx - Mathf.Floor(sx), ty = sy - Mathf.Floor(sy), tz = sz - Mathf.Floor(sz);
            float ux = tx * tx * tx * (tx * (tx * 6f - 15f) + 10f);
            float uy = ty * ty * ty * (ty * (ty * 6f - 15f) + 10f);
            float uz = tz * tz * tz * (tz * (tz * 6f - 15f) + 10f);

            float c000 = g[(z0 * p + y0) * p + x0], c100 = g[(z0 * p + y0) * p + x1];
            float c010 = g[(z0 * p + y1) * p + x0], c110 = g[(z0 * p + y1) * p + x1];
            float c001 = g[(z1 * p + y0) * p + x0], c101 = g[(z1 * p + y0) * p + x1];
            float c011 = g[(z1 * p + y1) * p + x0], c111 = g[(z1 * p + y1) * p + x1];

            return Mathf.Lerp(
                Mathf.Lerp(Mathf.Lerp(c000, c100, ux), Mathf.Lerp(c010, c110, ux), uy),
                Mathf.Lerp(Mathf.Lerp(c001, c101, ux), Mathf.Lerp(c011, c111, ux), uy),
                uz);
        }

        private static void SamplePeriodicGradXZ3D(float[] g, int p, float fx, float fy, float fz, out float dX, out float dZ)
        {
            float sx = fx * p, sy = fy * p, sz = fz * p;
            int x0 = ((int)Mathf.Floor(sx)) % p; if (x0 < 0) x0 += p;
            int y0 = ((int)Mathf.Floor(sy)) % p; if (y0 < 0) y0 += p;
            int z0 = ((int)Mathf.Floor(sz)) % p; if (z0 < 0) z0 += p;
            int x1 = (x0 + 1) % p, y1 = (y0 + 1) % p, z1 = (z0 + 1) % p;

            float tx = sx - Mathf.Floor(sx), ty = sy - Mathf.Floor(sy), tz = sz - Mathf.Floor(sz);
            float ux = tx * tx * tx * (tx * (tx * 6f - 15f) + 10f);
            float uy = ty * ty * ty * (ty * (ty * 6f - 15f) + 10f);
            float uz = tz * tz * tz * (tz * (tz * 6f - 15f) + 10f);
            float dux = 30f * tx * tx * (tx - 1f) * (tx - 1f);
            float duz = 30f * tz * tz * (tz - 1f) * (tz - 1f);

            float c000 = g[(z0 * p + y0) * p + x0], c100 = g[(z0 * p + y0) * p + x1];
            float c010 = g[(z0 * p + y1) * p + x0], c110 = g[(z0 * p + y1) * p + x1];
            float c001 = g[(z1 * p + y0) * p + x0], c101 = g[(z1 * p + y0) * p + x1];
            float c011 = g[(z1 * p + y1) * p + x0], c111 = g[(z1 * p + y1) * p + x1];

            dX = dux * Mathf.Lerp(Mathf.Lerp(c100 - c000, c110 - c010, uy), Mathf.Lerp(c101 - c001, c111 - c011, uy), uz) * 1.45f;
            dZ = duz * Mathf.Lerp(Mathf.Lerp(c001 - c000, c101 - c100, ux), Mathf.Lerp(c011 - c010, c111 - c110, ux), uy) * 1.45f;
        }

        private static float SamplePeriodicWorley3D(Vector3[] pts, int p, float fx, float fy, float fz)
        {
            float sx = fx * p, sy = fy * p, sz = fz * p;
            int cx = (int)Mathf.Floor(sx), cy = (int)Mathf.Floor(sy), cz = (int)Mathf.Floor(sz);
            float lx = sx - cx, ly = sy - cy, lz = sz - cz;

            float minDist2 = 10f;
            for (int dz = -1; dz <= 1; dz++)
            {
                int nz = (cz + dz) % p; if (nz < 0) nz += p;
                for (int dy = -1; dy <= 1; dy++)
                {
                    int ny = (cy + dy) % p; if (ny < 0) ny += p;
                    int zRow = (nz * p + ny) * p;
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int nx = (cx + dx) % p; if (nx < 0) nx += p;
                        Vector3 fp = pts[zRow + nx];
                        float vx = (dx + fp.x) - lx, vy = (dy + fp.y) - ly, vz = (dz + fp.z) - lz;
                        float d2 = vx * vx + vy * vy + vz * vz;
                        if (d2 < minDist2) minDist2 = d2;
                    }
                }
            }
            return Mathf.Clamp01(1.0f - Mathf.Sqrt(minDist2) * 0.92f);
        }

        /// <summary>
        /// Creates or updates a serialized RenderTexture asset for the bottom-up underwater Orthographic Depth + Silhouette Camera
        /// (512x512 ARGBHalf Linear, Bilinear, Clamp) so real 3D submerged depth feeds directly into PoolWaveSim with sub-mm precision.
        /// </summary>
        public static RenderTexture CreateOrUpdatePoolContactRT(string assetPath, int resolution)
        {
            int safeRes = Mathf.Clamp(Mathf.ClosestPowerOfTwo(Mathf.Max(128, resolution)), 128, 1024);
            RenderTexture rt = AssetDatabase.LoadAssetAtPath<RenderTexture>(assetPath);
            if (rt == null)
            {
                rt = new RenderTexture(safeRes, safeRes, 16, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
                rt.filterMode = FilterMode.Bilinear;
                rt.wrapMode = TextureWrapMode.Clamp;
                rt.antiAliasing = 1;
                rt.useMipMap = false;
                rt.autoGenerateMips = false;
                rt.Create();
                AssetDatabase.CreateAsset(rt, assetPath);
            }
            else
            {
                bool needsResize = (rt.width != safeRes || rt.height != safeRes || rt.format != RenderTextureFormat.ARGBHalf || rt.depth < 16);
                if (needsResize)
                {
                    if (RenderTexture.active == rt) RenderTexture.active = null;
                    rt.Release();
                    rt.width = safeRes;
                    rt.height = safeRes;
                    rt.depth = 16;
                    rt.format = RenderTextureFormat.ARGBHalf;
                }
                rt.filterMode = FilterMode.Bilinear;
                rt.wrapMode = TextureWrapMode.Clamp;
                rt.antiAliasing = 1;
                rt.useMipMap = false;
                rt.autoGenerateMips = false;
                if (needsResize || !rt.IsCreated())
                {
                    rt.Create();
                }
                EditorUtility.SetDirty(rt);
            }
            return rt;
        }

        /// <summary>
        /// Creates or updates a PoolWaveSim (Clean-Room Bottom-Up Depth + Isotropic 2D Pool Wave + Wave-Packet) material asset
        /// paired with the Underwater Orthographic Depth & Silhouette Camera RT.
        /// </summary>
        public static Material CreateOrUpdatePoolWaveSimMaterial(
            string assetPath,
            Shader poolWaveShader,
            RenderTexture contactRT,
            Vector4 poolBounds,
            Vector2 centerXZ,
            float winSize,
            float wallReflectivity)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (mat == null)
            {
                mat = new Material(poolWaveShader);
                AssetDatabase.CreateAsset(mat, assetPath);
            }
            else
            {
                mat.shader = poolWaveShader;
            }

            float safeSpan = Mathf.Max(winSize, 1.0f);
            Vector4 area = new Vector4(centerXZ.x, centerXZ.y, safeSpan, 1.0f / safeSpan);
            mat.SetTexture("_CamIn", contactRT);
            mat.SetFloat("_UseContactCam", (contactRT != null) ? 1.0f : 0.0f);
            mat.SetVector("_CamArea", area);
            mat.SetVector("_CamDepthParams", new Vector4(2.55f, 1.0f, 0.36f, 0.0f));
            mat.SetVector("_FluxArea", area);
            mat.SetVector("_PoolBounds", poolBounds);
            mat.SetVector("_FluxShift", Vector4.zero);
            mat.SetFloat("_WaveDamping", 0.9955f);
            mat.SetFloat("_WaveSmoothing", 0.0035f);
            mat.SetFloat("_WaveStepPixels", 1.00f);
            mat.SetFloat("_WallReflectivity", Mathf.Clamp(wallReflectivity, 0.0f, 0.95f));
            mat.SetFloat("_SilhouetteBlurPx", 1.00f);
            mat.SetFloat("_SilhouetteDeadzone", 0.158f);
            mat.SetFloat("_SilhouetteGain", 0.0044f);
            mat.SetFloat("_MaxWaveHeight", 0.090f);
            mat.SetFloat("_FoamDecay", 0.968f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>
        /// Builds the bottom-up Underwater Orthographic Depth + Silhouette Camera looking straight UP through [waterY-2.55m .. waterY+0.00m],
        /// hardware-clipping 100% of above-water torso/clothing/prop dry tops (zero false wakes!) and copying linear hardware depth into RT Alpha.
        /// </summary>
        public static Camera CreatePoolSilhouetteCamera(
            Transform parent,
            RenderTexture targetRT,
            Vector3 poolCenter,
            float waterY,
            float orthoSpan,
            string depthOverlayMatPath = null)
        {
            const float depthCamOffsetY = 2.60f;
            const float depthNear = 0.05f;
            float safeSpan = Mathf.Max(orthoSpan, 2.0f);
            float camY = waterY - depthCamOffsetY;

            GameObject camGO = new GameObject("PoolContactSilhouetteCam");
            camGO.transform.SetParent(parent, false);
            camGO.transform.position = new Vector3(poolCenter.x, camY, poolCenter.z);
            camGO.transform.rotation = Quaternion.Euler(-90.0f, 0.0f, 0.0f);

            Camera cam = camGO.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = safeSpan * 0.5f;
            cam.nearClipPlane = depthNear;
            cam.farClipPlane = depthCamOffsetY;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(1.0f, 0.0f, 1.0f, 0.0f);
            cam.depthTextureMode = DepthTextureMode.Depth;
            cam.allowHDR = false;
            cam.allowMSAA = false;
            cam.useOcclusionCulling = false;
            cam.depth = -10.0f;
            cam.targetTexture = targetRT;
            // Default (0), Player (9), PlayerLocal (10), Pickup (13), PickupNoEnvironment (14), MirrorReflection (18)
            // Excludes Water (4) and Environment (11) so ceiling/walls/water/splash particles never pollute the depth feed!
            cam.cullingMask = (1 << 0) | (1 << 9) | (1 << 10) | (1 << 13) | (1 << 14) | (1 << 18);
            EditorUtility.SetDirty(cam);

            // Attach camera-guarded fullscreen depth copy quad (writes linear submerged depth into Alpha ONLY inside this ortho camera)
            Shader depthOverlayShader = Shader.Find("VRCWater/Internal/PoolDepthOverlay");
            if (depthOverlayShader != null)
            {
                string matPath = depthOverlayMatPath;
                if (string.IsNullOrEmpty(matPath) && targetRT != null)
                {
                    string rtPath = AssetDatabase.GetAssetPath(targetRT);
                    if (!string.IsNullOrEmpty(rtPath))
                    {
                        string dir = Path.GetDirectoryName(rtPath);
                        if (!string.IsNullOrEmpty(dir))
                        {
                            matPath = dir.Replace('\\', '/') + "/M_PoolDepthOverlay.mat";
                        }
                    }
                }
                if (string.IsNullOrEmpty(matPath))
                {
                    matPath = GetWritableSharedTexturesRoot() + "/M_PoolDepthOverlay.mat";
                }

                Material depthMat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (depthMat == null)
                {
                    string dir = Path.GetDirectoryName(matPath);
                    if (!string.IsNullOrEmpty(dir)) EnsureFolderPath(dir.Replace('\\', '/'));
                    depthMat = new Material(depthOverlayShader);
                    AssetDatabase.CreateAsset(depthMat, matPath);
                }
                else
                {
                    depthMat.shader = depthOverlayShader;
                }
                depthMat.SetVector("_FallbackCamPos", new Vector4(poolCenter.x, camY, poolCenter.z, safeSpan));
                EditorUtility.SetDirty(depthMat);

                GameObject quadGO = GameObject.CreatePrimitive(PrimitiveType.Quad);
                quadGO.name = "PoolDepthCopyQuad";
                quadGO.transform.SetParent(camGO.transform, false);
                quadGO.transform.localPosition = new Vector3(0.0f, 0.0f, depthNear + 0.05f);
                quadGO.transform.localRotation = Quaternion.identity;
                quadGO.transform.localScale = new Vector3(safeSpan + 0.5f, safeSpan + 0.5f, 1.0f);
                quadGO.layer = 14; // PickupNoEnvironment (included in depth cam mask; guarded in vertex shader for all other cameras)
                Collider col = quadGO.GetComponent<Collider>();
                if (col != null) Object.DestroyImmediate(col);
                MeshRenderer mr = quadGO.GetComponent<MeshRenderer>();
                mr.sharedMaterial = depthMat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                mr.lightProbeUsage = LightProbeUsage.Off;
                mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }
            return cam;
        }

        /// <summary>
        /// Safely flushes C# UdonSharpBehaviour proxy fields into its backing UdonBehaviour (Proxy -> Udon, NEVER reversed!).
        /// Marks both proxy and backing UdonBehaviour dirty so Edit Mode scene saves & Play Mode VM startup match 1:1.
        /// </summary>
        public static void SyncUdonProxyToBacking(UdonSharpBehaviour proxy)
        {
            if (proxy == null) return;
            var backing = UdonSharpEditorUtility.GetBackingUdonBehaviour(proxy);
            if (backing != null)
            {
                if (!EditorApplication.isPlaying) Undo.RecordObject(backing, "Sync Udon Backing");
                UdonSharpEditorUtility.CopyProxyToUdon(
                    proxy,
                    EditorApplication.isPlaying ? ProxySerializationPolicy.All : ProxySerializationPolicy.Default);
                EditorUtility.SetDirty(backing);
            }
            EditorUtility.SetDirty(proxy);
        }

        /// <summary>
        /// Safely mutates an existing UdonSharpBehaviour: pulls live Udon VM state first ONLY when already in Play Mode,
        /// applies C# field mutations, then flushes Proxy -> Udon cleanly.
        /// </summary>
        public static void MutateUdonProxySafe(UdonSharpBehaviour proxy, System.Action mutate)
        {
            if (proxy == null || mutate == null) return;
            var backing = UdonSharpEditorUtility.GetBackingUdonBehaviour(proxy);
            if (EditorApplication.isPlaying && backing != null)
            {
                UdonSharpEditorUtility.CopyUdonToProxy(proxy, ProxySerializationPolicy.All);
            }
            mutate();
            if (backing != null)
            {
                if (!EditorApplication.isPlaying) Undo.RecordObject(backing, "Sync Udon Backing");
                UdonSharpEditorUtility.CopyProxyToUdon(
                    proxy,
                    EditorApplication.isPlaying ? ProxySerializationPolicy.All : ProxySerializationPolicy.Default);
                EditorUtility.SetDirty(backing);
            }
            EditorUtility.SetDirty(proxy);
        }
    }
}
