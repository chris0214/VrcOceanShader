using System.IO;
using UnityEditor;
using UnityEngine;

namespace VRCWater.Editor
{
    // Per-lake static geometry. No runtime cameras, scene components or Udon references.
    public static class VRCWaterLakeDepth
    {
        internal const string Map = "_LakeBedMap";
        internal const string BoundsId = "_LakeBedBounds";
        internal const string Mode = "_LakeDepthMode";
        internal const string Quality = "_LakeDepthQuality";
        internal const string SignedBed = "_LakeBedSigned";
        internal static int Resolution(int tier) => 1024 << Mathf.Clamp(tier, 0, 2);

        internal static bool Supports(Material m)
        {
            return m != null && m.HasProperty(Map) && m.HasProperty(BoundsId)
                && m.HasProperty(Mode) && m.HasProperty(Quality) && m.HasProperty(SignedBed);
        }

        internal static Vector4 Projection(Bounds b)
        {
            // Keep a border for the bilinear footprint. Match SyncRigBoundsFromSurface's water level.
            float span = Mathf.Max(0.5f, b.size.x, b.size.z) + 2f;
            return new Vector4(b.center.x - span * 0.5f, b.center.z - span * 0.5f, 1f / span, b.center.y);
        }

        internal static void Clear(Material m)
        {
            if (!Supports(m) || (m.GetTexture(Map) == null && m.GetVector(BoundsId) == Vector4.zero)) return;
            m.SetTexture(Map, null);
            m.SetVector(BoundsId, Vector4.zero);
            m.SetFloat(SignedBed, 0f);
        }

        internal static void Sync(Material surface, Material volume)
        {
            if (!Supports(surface) || !Supports(volume)) return;
            if (surface.GetVector(BoundsId).z <= 0f && volume.GetVector(BoundsId).z <= 0f) return;
            volume.SetTexture(Map, surface.GetTexture(Map));
            volume.SetVector(BoundsId, surface.GetVector(BoundsId));
            volume.SetFloat(Mode, surface.GetFloat(Mode));
            volume.SetFloat(Quality, surface.GetFloat(Quality));
            volume.SetFloat(SignedBed, surface.GetFloat(SignedBed));
        }

        static bool IsShared(DiscoveredWaterRig rig, Material surface, Material volume)
        {
            foreach (MeshRenderer r in Object.FindObjectsOfType<MeshRenderer>(true))
            {
                if (r == rig.waterRenderer || r == rig.underwaterRenderer) continue;
                if (r.sharedMaterial == surface || (volume != null && r.sharedMaterial == volume)) return true;
            }
            return false;
        }

        static bool Editable(Material m)
        {
            string path = AssetDatabase.GetAssetPath(m);
            return path.StartsWith("Assets/") && path.EndsWith(".mat") && AssetDatabase.IsOpenForEdit(m);
        }

        // Called only on an explicit authoring action. Rebuilding creates a new asset
        // so Undo and any older scene referencing a previous bake keep their data.
        public static Texture2D Bake(DiscoveredWaterRig rig, bool highQuality, out string error)
        {
            return Bake(rig, highQuality ? 1 : 0, out error);
        }

        public static Texture2D Bake(DiscoveredWaterRig rig, int tier, out string error)
        {
            error = null;
            if (EditorApplication.isPlayingOrWillChangePlaymode || rig == null || !rig.IsValid ||
                (rig.waterZone != null && rig.waterZone.waterMode != 1))
            {
                error = "请在编辑模式下选中湖泊。";
                return null;
            }

            Material surface = rig.waterRenderer.sharedMaterial;
            Material volume = rig.underwaterRenderer != null ? rig.underwaterRenderer.sharedMaterial : null;
            if (!Supports(surface) || (rig.underwaterRenderer != null && !Supports(volume)) ||
                surface.IsKeywordEnabled("_USE_OCEAN_MODE") || surface.GetFloat("_UseOceanMode") > 0.5f)
            {
                error = "请使用同版本的湖泊水面和水下材质，并关闭海洋模式。";
                return null;
            }
            if (!Editable(surface) || (volume != null && !Editable(volume)))
            {
                error = "请先将水面和水下材质保存为 Assets 下可编辑的 .mat 文件。";
                return null;
            }
            if (IsShared(rig, surface, volume))
            {
                error = "其他网格也在使用这组材质。请先为这片湖分配独立的水面和水下材质，避免影响其他水体。";
                return null;
            }

            Bounds b = rig.waterRenderer.bounds;
            Vector4 bounds = Projection(b);
            tier = Mathf.Clamp(tier, 0, 2);
            int size = Resolution(tier);
            float top = Mathf.Max(2f, 2f / (bounds.z * size)) + 0.2f;
            var center = new Vector2(b.center.x, b.center.z);
            if (!VRCWaterCoastlineBaker.ScanLiveSceneHeightGrid(center, 1f / bounds.z, bounds.w, size, top, 40f,
                out float[] heights, out bool[] valid, out _, out _, true))
            {
                error = "湖底扫描失败，请检查 Console。已保留原来的设置。";
                return null;
            }

            // A dry bank is a valid measurement. Only actual holes have zero coverage.
            // Still refuse a scan with no submerged samples so it cannot replace a good bake.
            int hits = 0;
            for (int i = 0; i < heights.Length; ++i)
            {
                float y = heights[i] - bounds.w;
                if (!valid[i] || !(Mathf.Abs(y) <= 65504f)) valid[i] = false;
                else if (y < 0f) ++hits;
                heights[i] = y;
            }
            if (hits == 0)
            {
                error = "未扫到水面以下的湖底。请确认地形或不透明网格已启用，且不在 Water 层。已保留上次烘焙。";
                return null;
            }

            string folder = Path.GetDirectoryName(AssetDatabase.GetAssetPath(surface)).Replace('\\', '/');
            string path = AssetDatabase.GenerateUniqueAssetPath(folder + "/T_LakeBed.asset");
            var map = new Texture2D(size, size, TextureFormat.RGHalf, false, true)
            {
                name = Path.GetFileNameWithoutExtension(path),
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            try
            {
                // All supported resolutions are multiples of 32. Pack in strips to
                // avoid a full-resolution, four-channel staging buffer in the editor.
                const int rows = 32;
                var strip = new Color[size * rows];
                for (int row = 0; row < size; row += rows)
                {
                    for (int j = 0; j < strip.Length; ++j)
                    {
                        int i = row * size + j;
                        strip[j] = valid[i] ? new Color(heights[i], 1f, 0f, 0f) : Color.clear;
                    }
                    map.SetPixels(0, row, size, rows, strip);
                }
                map.Apply(false, true);
                AssetDatabase.CreateAsset(map, path);
                if (!AssetDatabase.Contains(map))
                {
                    error = "无法写入湖底图，请检查材质所在目录的写入权限。";
                    return null;
                }

                Undo.RecordObject(surface, "Bake Lake Depth");
                if (volume != null) Undo.RecordObject(volume, "Bake Lake Depth");
                surface.SetTexture(Map, map);
                surface.SetVector(BoundsId, bounds);
                surface.SetFloat(Quality, tier);
                surface.SetFloat(SignedBed, 1f);
                Sync(surface, volume);
                EditorUtility.SetDirty(surface);
                AssetDatabase.SaveAssetIfDirty(surface);
                if (volume != null)
                {
                    EditorUtility.SetDirty(volume);
                    AssetDatabase.SaveAssetIfDirty(volume);
                }
                return map;
            }
            finally
            {
                if (!AssetDatabase.Contains(map)) Object.DestroyImmediate(map);
            }
        }
    }
}
