using System.Collections.Generic;
using UdonSharp;
using UdonSharpEditor;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using VRC.Udon;
using VRCWater.Udon;

namespace VRCWater.Editor
{
    /// <summary>
    /// VRCWater Studio — Clean, compact, context-aware Unity Editor creator hub for VRCWaterSystem.
    /// Designed for docked 360px+ inspector panels with zero clutter, clear hierarchy, and live Edit/Play sync.
    /// </summary>
    public class VRCWaterControlWindow : EditorWindow
    {
        // Top-level navigation
        private int _activeTab = 0;
        private static readonly string[] TopTabs = new string[] { "调参", "创建", "检查与导出" };

        // Tab 0 sub-navigation (context-aware categories)
        private int _tuneSubTab = 0;
        private static readonly string[] OceanSubTabs = new string[] { "外观", "海浪", "交互", "水下与效果", "调试" };
        private static readonly string[] CalmSubTabs  = new string[] { "外观", "波浪", "交互", "水下与效果", "调试" };

        // Preset category filter inside "外观" (0=海洋, 1=湖泊, 2=室内池)
        private int _presetCategoryTab = 0;
        private static readonly string[] PresetCategoryTabs = new string[] { "海洋", "湖泊", "室内池" };

        // Scene multi-rig discovery
        private List<DiscoveredWaterRig> _sceneRigs = new List<DiscoveredWaterRig>();
        private int _selectedRigIndex = 0;

        // Bound targets of active water rig
        private MeshRenderer _waterRenderer;
        private MeshRenderer _underwaterRenderer;
        private MeshRenderer _steamVolumeRenderer;
        private VRCWaterZone _waterZone;
        private VRCWaterFluxController _fluxCtrl;
        private VRCWaterPlayerSwim _swimCtrl;
        private VRCWaterOceanFFTController _oceanCtrl;
        private VRCWaterSpatialAudio _spatialAudio;
        private readonly List<Material> _sceneWetMats = new List<Material>();

        private Vector2 _scrollPos;
        private int _activePresetIdx = 0;
        private int _activeWavePresetIdx = -1;
        private MaterialPropertyBlock _steamMPB;
        private bool _steamMPBActive;

        // Collapsible section states (kept clean & focused by default)
        private bool _foldBindings = false;
        private bool _foldOptics = true;
        private bool _foldOceanPresets = true;
        private bool _foldOceanWind = true;
        private bool _foldOceanSwell = true;
        private bool _foldOceanFoam = true;
        private bool _foldOceanFft = false;
        private bool _foldOceanCoast = false;
        private bool _foldBuoyancy = true;
        private bool _foldLakeDepth = true;
        private Material _lakeTarget;
        private int _lakeQuality = 1;
        private bool _foldUnderwater = true;
        private bool _foldLens = true;
        private bool _foldWetAndSteam = false;
        private bool _foldDryAccessories = false;
        private bool _foldAudio = false;
        private bool _showAudioClipSlots = false;
        private bool _foldCreateModules = false;

        // Edit-Mode live Ocean FFT preview state
        private static int _oceanPreviewInvalidateGen = 0;
        public static void InvalidateEditOceanPreview() { _oceanPreviewInvalidateGen++; }

        private double _lastOceanEditTick;
        private double _lastSteamEditTick;
        private bool _editOceanH0Built;
        private int _editOceanLastInvalidateGen = -1;
        private bool _editOceanFoamToggle;
        private bool _editOceanMacroFoamToggle;
        private bool _editOceanDetailFoamToggle;
        private int _editOceanLastCtrlId;
        private int _editOceanLastN;
        private float _editOceanLastWind;
        private float _editOceanLastFetch;
        private float _editOceanLastPatch;
        private float _editOceanLastMacroPatch;
        private float _editOceanLastDetailPatch;
        private float _editOceanLastSplitWave;
        private float _editOceanLastDetailSplitWave;
        private bool _editOceanLastHasMacro;
        private bool _editOceanLastHasDetail;
        private float _editOceanLastOceanDepth;
        private float _editOceanLastSwellCoh;
        private float _editOceanLastAngle;
        private float _editOceanLastGamma;
        private float _editOceanLastDir;
        private float _editOceanLastSpread;
        private float _editOceanLastAmp;
        private float _editOceanLastSupp;
        private float _editOceanLastCrossStr;
        private float _editOceanLastCrossAng;
        private Material _editOceanTempMat;
        private float _coastBakeSpanMeters = 420.0f;
        private bool _autoCoastBakeSpan = true;
        private string _lastCoastBakeSummary = "";
        private string _lastCloudSkySyncNote = "";

        // Tab 1: Creation & Conversion options
        private string _newWaterName = "WaterPool";
        private WaterPresetKind _newPreset = WaterPresetKind.IndoorPool;
        private float _newSizeX = 10.0f;
        private float _newSizeZ = 6.0f;
        private float _newDepth = 1.8f;
        private bool _optFluidInteraction = true;
        private bool _optUnderwaterSwim = true;
        private bool _optVolumetricSteam = false;
        private bool _optPlanarReflection = false;
        private bool _optPerformanceTier = false;
        private bool _optUse512Flux = false;
        private bool _optDualLayerNested = false;
        private bool _optSpatialAudio = true;
        private bool _syncMeshOnQualitySwitch = true;
        private float _enchantPropDensity = 420f;
        private bool _enchantAddPickup = true;

        // Unified calm Unity-native palette
        private static readonly Color ColHeaderBg    = new Color(0.15f, 0.17f, 0.20f, 1.0f);
        private static readonly Color ColAccent      = new Color(0.26f, 0.60f, 0.86f, 1.0f);
        private static readonly Color ColAccentSoft  = new Color(0.32f, 0.64f, 0.88f, 1.0f);
        private static readonly Color ColStormActive = new Color(0.84f, 0.40f, 0.32f, 1.0f);
        private static readonly Color ColPlayDot     = new Color(0.38f, 0.84f, 0.52f, 1.0f);
        private static readonly Color ColWarnDot     = new Color(0.92f, 0.58f, 0.34f, 1.0f);
        private static readonly Color ColSectionBg   = new Color(0.19f, 0.20f, 0.22f, 1.0f);
        private static readonly Color ColDivider     = new Color(0.10f, 0.11f, 0.13f, 1.0f);

        private static readonly string[] PoolPresetNames = new string[]
        {
            "阳光泳池", "温泉泡池", "庭院锦鲤池", "建筑镜面池", "深邃静池"
        };
        private static readonly string[] PoolPresetTips = new string[]
        {
            "Indoor Pool · 清透纯水吸收与自然焦散",
            "Onsen / Bath · 暖色微浊温泉与 3D 蒸汽",
            "Koi Pond · 庭院浅碧微浑水体",
            "Mirror Pool · 建筑静镜倒影水景",
            "Deep Still · 深邃低反射静水"
        };

        private static readonly string[] LakePresetNames = new string[]
        {
            "高山翠湖", "森林碧湖", "暮光镜湖"
        };
        private static readonly string[] LakePresetTips = new string[]
        {
            "Alpine Lake · 清冽翠蓝高山湖与立体倒影",
            "Forest Lake · 深碧林间湖泊与阵风波包",
            "Sunset Lake · 平静镜面湖泊"
        };

        private static readonly string[] OceanPresetNames = new string[]
        {
            "蔚蓝太平洋", "马尔代夫玻璃海", "北大西洋风暴海", "爱琴海宝石蓝",
            "丝绸长涌海", "极地冰川海", "翡翠礁岸海", "蓝眼泪海岸"
        };
        private static readonly string[] OceanPresetTips = new string[]
        {
            "Deep Pacific · 经典深海蔚蓝与翠绿逆光透光",
            "Crystal Atoll · 浅海高透亮玻璃绿礁盘",
            "Stormy Gale · 深靛青风暴大浪与强劲白帽",
            "Aegean Sapphire · 地中海纯净钴蓝与锐利闪光",
            "Silk Swell · 顺滑长涌镜面海，百搭黄昏/蓝调天空",
            "Arctic Glacial · 冰川冷青与凌厉细碎浪",
            "Emerald Coast · 翡翠绿矿物质海岸与强劲破浪",
            "Bioluminescent Coast · 近岸破浪带、湿沙星点与脚印生物荧光"
        };

        private static readonly string[] OceanWavePresetNames = new string[]
        {
            "镜面静海", "微风轻涟", "和风柔涌", "标准海浪",
            "长涌大浪", "狂风急浪", "怒海风暴", "超级大风暴"
        };
        private static readonly string[] OceanWavePresetTips = new string[]
        {
            "0 级 · 几乎无浪，仅调浪形与浮力，不改水色与灯光",
            "1 级 · 轻微涟漪，适合休闲浅滩",
            "2 级 · 柔和涌浪与少量近岸白沫",
            "3 级 · 日常标准海况（默认）",
            "4 级 · 舒展大波长外海长涌",
            "5 级 · 狂风尖峰急浪",
            "6 级 · 怒海刀锋巨浪",
            "7 级 · 极限超级风暴巨浪（建议开启风暴锁头浮力）"
        };

        private static readonly string[] OceanWavePresetEvents = new string[]
        {
            "SetSeaStateCalm", "SetSeaStateBreeze", "SetSeaStateGentle", "SetSeaStateModerate",
            "SetSeaStateLongSwell", "SetSeaStateRoughGale", "SetSeaStateSevereStorm", "SetSeaStateSuperStorm"
        };

        private static readonly string[] PresetDropdownNames = new string[]
        {
            "室内池 / 阳光泳池",
            "室内池 / 温泉泡池",
            "室内池 / 庭院锦鲤池",
            "室内池 / 建筑镜面池",
            "室内池 / 深邃静池",
            "湖泊 / 高山翠湖",
            "湖泊 / 森林碧湖",
            "湖泊 / 暮光镜湖",
            "海洋 / 蔚蓝太平洋",
            "海洋 / 马尔代夫玻璃海",
            "海洋 / 北大西洋风暴海",
            "海洋 / 爱琴海宝石蓝",
            "海洋 / 丝绸长涌海",
            "海洋 / 极地冰川海",
            "海洋 / 翡翠礁岸海",
            "海洋 / 蓝眼泪海岸"
        };

        private static readonly string[] DebugModeLabels = new string[]
        {
            "正常渲染", "水深热力", "水底坐标", "世界法线",
            "折射遮罩", "菲涅尔", "纯焦散层", "交互层"
        };

        private static readonly string[] DebugModeKeywords = new string[]
        {
            "_DEBUGVIEW_NONE", "_DEBUGVIEW_OPTICALDEPTH", "_DEBUGVIEW_BOTTOMWORLDPOS", "_DEBUGVIEW_WORLDNORMAL",
            "_DEBUGVIEW_REFRACTIONMASK", "_DEBUGVIEW_FRESNEL", "_DEBUGVIEW_CAUSTICS", "_DEBUGVIEW_INTERACTION"
        };

        [MenuItem("VRCWater/打开水体工坊 (VRCWater Studio)", false, 1)]
        [MenuItem("GameObject/VRCWater/打开 VRCWater 水体工坊", false, 10)]
        public static void OpenWindow()
        {
            VRCWaterControlWindow win = GetWindow<VRCWaterControlWindow>("VRCWater 工坊");
            win.minSize = new Vector2(340f, 520f);
            win.AutoBindSceneTargets();
            win.Show();
        }

        [MenuItem("GameObject/VRCWater/新建写实水体", false, 11)]
        private static void MenuQuickCreatePool()
        {
            VRCWaterControlWindow win = GetWindow<VRCWaterControlWindow>("VRCWater 工坊");
            win._activeTab = 1;
            win.AutoBindSceneTargets();
            win.Show();
        }

        [MenuItem("GameObject/VRCWater/将选中网格转为 VRCWater 水体", false, 12)]
        private static void MenuConvertSelectedMesh()
        {
            GameObject sel = Selection.activeGameObject;
            if (sel == null)
            {
                EditorUtility.DisplayDialog("VRCWater", "请先在 Hierarchy 选中一个带有 MeshFilter 和 MeshRenderer 的水面网格。", "好的");
                return;
            }
            WaterRigCreateOptions opt = new WaterRigCreateOptions
            {
                waterName = sel.name,
                preset = WaterPresetKind.IndoorPool,
                waterDepth = 1.8f,
                enableFluidInteraction = true,
                enableUnderwaterAndSwim = true,
                enableVolumetricSteam = false
            };
            DiscoveredWaterRig rig = VRCWaterRigBuilder.ConvertSelectedMeshToWater(sel, opt);
            if (rig != null)
            {
                VRCWaterControlWindow win = GetWindow<VRCWaterControlWindow>("VRCWater 工坊");
                win._activeTab = 0;
                win.AutoBindSceneTargets();
                win.BindRig(rig);
                win.Show();
            }
        }

        private void OnEnable()
        {
            AutoBindSceneTargets();
            if (_steamMPB == null) _steamMPB = new MaterialPropertyBlock();
            EditorApplication.update -= OnEditorSteamPreviewTick;
            EditorApplication.update += OnEditorSteamPreviewTick;
            Selection.selectionChanged -= OnSelectionChanged;
            Selection.selectionChanged += OnSelectionChanged;
        }

        private void OnDisable()
        {
            EditorApplication.update -= OnEditorSteamPreviewTick;
            Selection.selectionChanged -= OnSelectionChanged;
            ClearSteamEditorTimeOverride();
            if (_editOceanTempMat != null)
            {
                DestroyImmediate(_editOceanTempMat);
                _editOceanTempMat = null;
            }
        }

        private void OnSelectionChanged()
        {
            if (_sceneRigs == null || _sceneRigs.Count == 0)
            {
                RefreshSceneRigList();
            }
            DiscoveredWaterRig hit = VRCWaterRigBuilder.ResolveRigFromSelection(Selection.activeGameObject, _sceneRigs);
            if (hit != null)
            {
                int idx = _sceneRigs.IndexOf(hit);
                if (idx >= 0) _selectedRigIndex = idx;
                BindRig(hit);
            }
            Repaint();
        }

        private void ClearSteamEditorTimeOverride()
        {
            if (_steamMPBActive && _steamVolumeRenderer != null)
            {
                _steamVolumeRenderer.SetPropertyBlock(null);
                _steamMPBActive = false;
            }
        }

        private void TriggerDemoSplashPlayMode()
        {
            if (_fluxCtrl == null || !EditorApplication.isPlaying) return;
            UdonBehaviour backing = UdonSharpEditorUtility.GetBackingUdonBehaviour(_fluxCtrl);
            if (backing != null)
            {
                backing.SendCustomEvent("TriggerDemoBigSplash");
            }
        }

        private void OnEditorSteamPreviewTick()
        {
            if (EditorApplication.isPlaying)
            {
                ClearSteamEditorTimeOverride();
                _editOceanH0Built = false;
                return;
            }

            if (!UnityEditorInternal.InternalEditorUtility.isApplicationActive)
            {
                return;
            }

            bool needRepaint = false;
            double nowTick = EditorApplication.timeSinceStartup;
            if (_steamVolumeRenderer != null && _steamVolumeRenderer.gameObject.activeInHierarchy)
            {
                if (nowTick - _lastSteamEditTick >= 0.033 || !_steamMPBActive)
                {
                    _lastSteamEditTick = nowTick;
                    if (_steamMPB == null) _steamMPB = new MaterialPropertyBlock();
                    _steamMPB.SetFloat("_EditorTimeOverride", (float)(nowTick % 3600.0));
                    _steamVolumeRenderer.SetPropertyBlock(_steamMPB);
                    _steamMPBActive = true;
                    needRepaint = true;
                }
            }
            else
            {
                ClearSteamEditorTimeOverride();
            }

            if (_oceanCtrl != null && _oceanCtrl.isActiveAndEnabled && _oceanCtrl.autoUpdate &&
                _oceanCtrl.oceanFftMaterial != null && _oceanCtrl.twiddleLUT != null &&
                _oceanCtrl.rtH0 != null && _oceanCtrl.rtPingA != null && _oceanCtrl.rtPingB != null &&
                _oceanCtrl.rtDisp != null && _oceanCtrl.rtNormalFoamA != null && _oceanCtrl.rtNormalFoamB != null)
            {
                double now = EditorApplication.timeSinceStartup;
                double dtD = now - _lastOceanEditTick;
                if (dtD >= 0.033 || !_editOceanH0Built)
                {
                    float dt = Mathf.Clamp((float)dtD, 0.016f, 0.05f);
                    _lastOceanEditTick = now;
                    StepOceanEditPreview(_oceanCtrl, dt, (float)(now % 7200.0));
                    needRepaint = true;
                }
            }

            if (needRepaint)
            {
                SceneView.RepaintAll();
            }
        }

        private void StepOceanEditPreview(VRCWaterOceanFFTController ctrl, float dt, float simTime)
        {
            if (_editOceanTempMat == null || _editOceanTempMat.shader != ctrl.oceanFftMaterial.shader)
            {
                if (_editOceanTempMat != null) DestroyImmediate(_editOceanTempMat);
                _editOceanTempMat = new Material(ctrl.oceanFftMaterial);
                _editOceanTempMat.hideFlags = HideFlags.HideAndDontSave;
                _editOceanH0Built = false;
            }

            Material mat = _editOceanTempMat;
            int id = ctrl.GetInstanceID();
            float safePatchB = Mathf.Max(ctrl.patchSize, 8.0f);
            float safePatchA = Mathf.Max(ctrl.macroPatchSize, 40.0f);
            float safePatchC = (ctrl.detailPatchSize > 1.0f) ? Mathf.Clamp(ctrl.detailPatchSize, 3.0f, 24.0f) : 9.3f;
            float safeDepth = (ctrl.oceanDepth > 0.5f) ? Mathf.Clamp(ctrl.oceanDepth, 2.0f, 500.0f) : 80.0f;
            bool hasMacro = ctrl.macroTwiddleLUT != null
                         && ctrl.rtMacroH0 != null && ctrl.rtMacroPingA != null && ctrl.rtMacroPingB != null
                         && ctrl.rtMacroDisp != null && ctrl.rtMacroNormA != null && ctrl.rtMacroNormB != null;
            bool hasDetail = ctrl.detailTwiddleLUT != null
                          && ctrl.rtDetailH0 != null && ctrl.rtDetailPingA != null && ctrl.rtDetailPingB != null
                          && ctrl.rtDetailDisp != null && ctrl.rtDetailNormA != null && ctrl.rtDetailNormB != null;
            float safeSplitB = Mathf.Clamp(ctrl.cascadeSplitWavelength, 6.0f, 60.0f);
            float kSplit = 6.28318530718f / safeSplitB;
            float safeSplitC = (ctrl.detailSplitWavelength > 0.5f) ? Mathf.Clamp(ctrl.detailSplitWavelength, 1.8f, 12.0f) : 4.2f;
            float kSplitC = Mathf.Max(6.28318530718f / safeSplitC, kSplit * 1.65f);

            bool needsFoamReset = !_editOceanH0Built
                               || _editOceanLastInvalidateGen != _oceanPreviewInvalidateGen
                               || !ctrl.rtH0.IsCreated()
                               || !ctrl.rtNormalFoamA.IsCreated()
                               || !ctrl.rtNormalFoamB.IsCreated()
                               || (hasMacro && (!ctrl.rtMacroH0.IsCreated() || !ctrl.rtMacroNormA.IsCreated() || !ctrl.rtMacroNormB.IsCreated()))
                               || (hasDetail && (!ctrl.rtDetailH0.IsCreated() || !ctrl.rtDetailNormA.IsCreated() || !ctrl.rtDetailNormB.IsCreated()))
                               || id != _editOceanLastCtrlId
                               || ctrl.rtH0.width != _editOceanLastN
                               || hasMacro != _editOceanLastHasMacro
                               || hasDetail != _editOceanLastHasDetail;

            bool rebuildH0 = needsFoamReset
                          || Mathf.Abs(ctrl.windSpeed - _editOceanLastWind) > 1e-3f
                          || Mathf.Abs(ctrl.fetch - _editOceanLastFetch) > 1.0f
                          || Mathf.Abs(safePatchB - _editOceanLastPatch) > 1e-3f
                          || Mathf.Abs(safePatchA - _editOceanLastMacroPatch) > 1e-2f
                          || Mathf.Abs(safePatchC - _editOceanLastDetailPatch) > 1e-3f
                          || Mathf.Abs(safeSplitB - _editOceanLastSplitWave) > 1e-3f
                          || Mathf.Abs(safeSplitC - _editOceanLastDetailSplitWave) > 1e-3f
                          || Mathf.Abs(safeDepth - _editOceanLastOceanDepth) > 0.1f
                          || Mathf.Abs(ctrl.swellCoherence - _editOceanLastSwellCoh) > 1e-3f
                          || Mathf.Abs(ctrl.windAngle - _editOceanLastAngle) > 1e-2f
                          || Mathf.Abs(ctrl.gamma - _editOceanLastGamma) > 1e-3f
                          || Mathf.Abs(ctrl.directionality - _editOceanLastDir) > 1e-3f
                          || Mathf.Abs(ctrl.spreadExp - _editOceanLastSpread) > 1e-3f
                          || Mathf.Abs(ctrl.amplitude - _editOceanLastAmp) > 1e-3f
                          || Mathf.Abs(ctrl.suppression - _editOceanLastSupp) > 1e-4f
                          || Mathf.Abs(ctrl.crossSwellStrength - _editOceanLastCrossStr) > 1e-3f
                          || Mathf.Abs(ctrl.crossSwellAngle - _editOceanLastCrossAng) > 1e-2f;

            RenderTexture prevActive = RenderTexture.active;
            RenderTexture nextFoamB = _editOceanFoamToggle ? ctrl.rtNormalFoamA : ctrl.rtNormalFoamB;
            RenderTexture nextFoamA = hasMacro ? (_editOceanMacroFoamToggle ? ctrl.rtMacroNormA : ctrl.rtMacroNormB) : null;
            RenderTexture nextFoamC = hasDetail ? (_editOceanDetailFoamToggle ? ctrl.rtDetailNormA : ctrl.rtDetailNormB) : null;
            try
            {
                if (rebuildH0)
                {
                    mat.SetFloat("_OceanWindSpeed", Mathf.Clamp(ctrl.windSpeed, 2.0f, 32.0f));
                    mat.SetFloat("_OceanFetch", Mathf.Max(ctrl.fetch, 1000.0f));
                    mat.SetFloat("_OceanGamma", Mathf.Clamp(ctrl.gamma, 1.0f, 7.0f));
                    mat.SetFloat("_OceanSwellCoherence", Mathf.Clamp01(ctrl.swellCoherence));
                    mat.SetFloat("_OceanWindAngle", ctrl.windAngle);
                    mat.SetFloat("_OceanDirectionality", Mathf.Clamp01(ctrl.directionality));
                    mat.SetFloat("_OceanSpreadExp", Mathf.Clamp(ctrl.spreadExp, 1.0f, 6.0f));
                    mat.SetFloat("_OceanAmplitude", Mathf.Max(ctrl.amplitude, 0.0f));
                    mat.SetFloat("_OceanSuppression", Mathf.Max(ctrl.suppression, 0.0f));
                    mat.SetFloat("_OceanCrossSwellStrength", Mathf.Clamp01(ctrl.crossSwellStrength));
                    mat.SetFloat("_OceanCrossSwellAngle", ctrl.crossSwellAngle);
                }

                mat.SetFloat("_OceanDepthTMA", safeDepth);
                mat.SetFloat("_OceanWaveSpeed", Mathf.Max(ctrl.waveSpeed, 0.0f));
                mat.SetFloat("_OceanChoppiness", Mathf.Max(ctrl.choppiness, 0.0f));
                mat.SetFloat("_OceanSimTime", simTime);
                mat.SetFloat("_OceanDeltaTime", dt);
                mat.SetFloat("_OceanFoamThreshold", ctrl.foamThreshold);
                mat.SetFloat("_OceanFoamDecay", needsFoamReset ? 0.0f : Mathf.Clamp(ctrl.foamDecay, 0.80f, 0.998f));
                mat.SetFloat("_OceanFoamGamma", Mathf.Clamp(ctrl.foamGamma, 0.4f, 3.0f));

                RenderTexture prevFoamB = _editOceanFoamToggle ? ctrl.rtNormalFoamB : ctrl.rtNormalFoamA;
                RunEditCascadePass(
                    mat, ctrl.twiddleLUT, ctrl.rtH0, ctrl.rtPingA, ctrl.rtPingB, ctrl.rtDisp,
                    prevFoamB, nextFoamB,
                    safePatchB, hasMacro ? kSplit : 0.0f, hasDetail ? kSplitC : 1000.0f, 0.0f, rebuildH0);
                if (needsFoamReset) Graphics.Blit(nextFoamB, prevFoamB);
                _editOceanFoamToggle = !_editOceanFoamToggle;

                if (hasMacro)
                {
                    RenderTexture prevFoamA = _editOceanMacroFoamToggle ? ctrl.rtMacroNormB : ctrl.rtMacroNormA;
                    RunEditCascadePass(
                        mat, ctrl.macroTwiddleLUT, ctrl.rtMacroH0, ctrl.rtMacroPingA, ctrl.rtMacroPingB, ctrl.rtMacroDisp,
                        prevFoamA, nextFoamA,
                        safePatchA, 0.0f, kSplit, 11.0f, rebuildH0);
                    if (needsFoamReset) Graphics.Blit(nextFoamA, prevFoamA);
                    _editOceanMacroFoamToggle = !_editOceanMacroFoamToggle;
                }

                if (hasDetail)
                {
                    RenderTexture prevFoamC = _editOceanDetailFoamToggle ? ctrl.rtDetailNormB : ctrl.rtDetailNormA;
                    RunEditCascadePass(
                        mat, ctrl.detailTwiddleLUT, ctrl.rtDetailH0, ctrl.rtDetailPingA, ctrl.rtDetailPingB, ctrl.rtDetailDisp,
                        prevFoamC, nextFoamC,
                        safePatchC, kSplitC, 1000.0f, 23.0f, rebuildH0);
                    if (needsFoamReset) Graphics.Blit(nextFoamC, prevFoamC);
                    _editOceanDetailFoamToggle = !_editOceanDetailFoamToggle;
                }

                if (rebuildH0)
                {
                    _editOceanLastInvalidateGen = _oceanPreviewInvalidateGen;
                    _editOceanLastCtrlId = id;
                    _editOceanLastN = ctrl.rtH0.width;
                    _editOceanLastHasMacro = hasMacro;
                    _editOceanLastHasDetail = hasDetail;
                    _editOceanLastWind = ctrl.windSpeed;
                    _editOceanLastFetch = ctrl.fetch;
                    _editOceanLastPatch = safePatchB;
                    _editOceanLastMacroPatch = safePatchA;
                    _editOceanLastDetailPatch = safePatchC;
                    _editOceanLastSplitWave = safeSplitB;
                    _editOceanLastDetailSplitWave = safeSplitC;
                    _editOceanLastOceanDepth = safeDepth;
                    _editOceanLastSwellCoh = ctrl.swellCoherence;
                    _editOceanLastAngle = ctrl.windAngle;
                    _editOceanLastGamma = ctrl.gamma;
                    _editOceanLastDir = ctrl.directionality;
                    _editOceanLastSpread = ctrl.spreadExp;
                    _editOceanLastAmp = ctrl.amplitude;
                    _editOceanLastSupp = ctrl.suppression;
                    _editOceanLastCrossStr = ctrl.crossSwellStrength;
                    _editOceanLastCrossAng = ctrl.crossSwellAngle;
                    _editOceanH0Built = true;
                }
            }
            finally
            {
                RenderTexture.active = prevActive;
            }

            Shader.SetGlobalTexture("_UdonVRCWater_OceanDispTex", ctrl.rtDisp);
            Shader.SetGlobalTexture("_UdonVRCWater_OceanNormalFoamTex", nextFoamB);
            Shader.SetGlobalVector("_UdonVRCWater_OceanParams", new Vector4(safePatchB, ctrl.choppiness, 1.0f, ctrl.windAngle * Mathf.Deg2Rad));
            if (hasMacro)
            {
                Shader.SetGlobalTexture("_UdonVRCWater_OceanMacroDispTex", ctrl.rtMacroDisp);
                Shader.SetGlobalTexture("_UdonVRCWater_OceanMacroNormTex", nextFoamA);
                Shader.SetGlobalVector("_UdonVRCWater_OceanMacroParams", new Vector4(safePatchA, ctrl.choppiness, 1.0f, ctrl.crossSwellAngle * Mathf.Deg2Rad));
            }
            else
            {
                Shader.SetGlobalVector("_UdonVRCWater_OceanMacroParams", Vector4.zero);
            }
            if (hasDetail)
            {
                Shader.SetGlobalTexture("_UdonVRCWater_OceanDetailDispTex", ctrl.rtDetailDisp);
                Shader.SetGlobalTexture("_UdonVRCWater_OceanDetailNormTex", nextFoamC);
                Shader.SetGlobalVector("_UdonVRCWater_OceanDetailParams", new Vector4(safePatchC, ctrl.choppiness, 1.0f, ctrl.windAngle * Mathf.Deg2Rad));
            }
            else
            {
                Shader.SetGlobalVector("_UdonVRCWater_OceanDetailParams", Vector4.zero);
            }
        }

        private static void RunEditCascadePass(
            Material mat, Texture2D lut, RenderTexture rtH0, RenderTexture rtPingA, RenderTexture rtPingB,
            RenderTexture rtDisp, RenderTexture prevFoam, RenderTexture nextFoam,
            float patchSize, float minK, float maxK, float seedOffset, bool rebuildH0)
        {
            int nRes = rtH0.width;
            int stages = (nRes >= 1024) ? 10 : ((nRes >= 512) ? 9 : ((nRes <= 128) ? 7 : 8));

            mat.SetFloat("_OceanN", (float)nRes);
            mat.SetFloat("_OceanPatchSize", patchSize);
            mat.SetTexture("_OceanTwiddleTex", lut);
            mat.SetFloat("_OceanCascadeMinK", minK);
            mat.SetFloat("_OceanCascadeMaxK", maxK);
            mat.SetFloat("_OceanSeedOffset", seedOffset);

            if (rebuildH0) Graphics.Blit(lut, rtH0, mat, 0);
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
            mat.SetTexture("_OceanPrevFoamTex", prevFoam);
            Graphics.Blit(rtDisp, nextFoam, mat, 5);
        }

        private void OnHierarchyChange()
        {
            RefreshSceneRigList();
            if (_waterRenderer == null && _sceneRigs.Count > 0)
            {
                _selectedRigIndex = Mathf.Clamp(_selectedRigIndex, 0, _sceneRigs.Count - 1);
                BindRig(_sceneRigs[_selectedRigIndex]);
            }
            Repaint();
        }

        public void AutoBindSceneTargets()
        {
            RefreshSceneRigList();
            if (_sceneRigs.Count > 0)
            {
                DiscoveredWaterRig selRig = VRCWaterRigBuilder.ResolveRigFromSelection(Selection.activeGameObject, _sceneRigs);
                if (selRig != null)
                {
                    _selectedRigIndex = _sceneRigs.IndexOf(selRig);
                    BindRig(selRig);
                }
                else
                {
                    _selectedRigIndex = Mathf.Clamp(_selectedRigIndex, 0, _sceneRigs.Count - 1);
                    BindRig(_sceneRigs[_selectedRigIndex]);
                }
            }
            else
            {
                ClearSteamEditorTimeOverride();
                _waterRenderer = null;
                _underwaterRenderer = null;
                _steamVolumeRenderer = null;
                _waterZone = null;
                _fluxCtrl = null;
                _swimCtrl = null;
                _oceanCtrl = null;
                _spatialAudio = null;
                _editOceanH0Built = false;
            }

            RefreshSceneWetMaterials();
            Repaint();
        }

        private void RefreshSceneWetMaterials()
        {
            _sceneWetMats.Clear();
            if (_waterRenderer == null) return;
            Material owner = _waterRenderer.sharedMaterial;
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
                    if (VRCWaterRigBuilder.OwnsWetMaterial(m, owner) &&
                        m.HasProperty("_WetBandHeight") && !_sceneWetMats.Contains(m))
                    {
                        _sceneWetMats.Add(m);
                    }
                }
            }
        }

        private void RefreshSceneRigList()
        {
            _sceneRigs = VRCWaterRigBuilder.FindAllWaterRigsInScene();
        }

        private void BindRig(DiscoveredWaterRig rig)
        {
            ClearSteamEditorTimeOverride();
            if (rig == null) return;
            _waterRenderer = rig.waterRenderer;
            _underwaterRenderer = rig.underwaterRenderer;
            _steamVolumeRenderer = rig.steamRenderer;
            _waterZone = rig.waterZone;
            _fluxCtrl = rig.fluxController;
            _swimCtrl = rig.swimController;
            _oceanCtrl = rig.oceanController;
            _spatialAudio = rig.spatialAudio;
            _editOceanH0Built = false;

            bool isOceanRig = IsActiveOceanRig(GetActiveWaterMat());
            bool isLakeRig = !isOceanRig && (_waterZone != null && _waterZone.waterMode == 1);
            if (isOceanRig)
            {
                _presetCategoryTab = 0;
                if (_activePresetIdx < 8 || _activePresetIdx > 15) _activePresetIdx = 8;
                _foldBuoyancy = true;
            }
            else if (isLakeRig)
            {
                _presetCategoryTab = 1;
                if (_activePresetIdx < 5 || _activePresetIdx >= 8) _activePresetIdx = 5;
                _foldBuoyancy = false;
            }
            else
            {
                _presetCategoryTab = 2;
                if (_activePresetIdx >= 5) _activePresetIdx = 0;
                _foldBuoyancy = false;
            }
            RefreshSceneWetMaterials();
            Repaint();
        }

        private bool IsActiveOceanRig(Material waterMat)
        {
            if (waterMat != null && waterMat.HasProperty("_UseOceanMode") && waterMat.GetFloat("_UseOceanMode") > 0.5f) return true;
            if (_waterZone != null && _waterZone.waterMode == 3) return true;
            return _oceanCtrl != null && _oceanCtrl.gameObject.activeSelf;
        }

        private bool IsActiveLakeRig(Material waterMat)
        {
            if (IsActiveOceanRig(waterMat)) return false;
            if (_waterZone != null && _waterZone.waterMode == 1) return true;
            return waterMat != null && waterMat.HasProperty("_UsePlanarReflection") && waterMat.GetFloat("_UsePlanarReflection") > 0.5f;
        }

        private DiscoveredWaterRig GetCurrentRigSnapshot()
        {
            if (_waterRenderer == null) return null;
            return new DiscoveredWaterRig
            {
                root = (_selectedRigIndex >= 0 && _selectedRigIndex < _sceneRigs.Count && _sceneRigs[_selectedRigIndex].waterRenderer == _waterRenderer)
                    ? _sceneRigs[_selectedRigIndex].root
                    : (_waterRenderer.transform.parent != null ? _waterRenderer.transform.parent.gameObject : _waterRenderer.gameObject),
                displayName = _waterRenderer.transform.parent != null ? _waterRenderer.transform.parent.name : _waterRenderer.name,
                waterRenderer = _waterRenderer,
                underwaterRenderer = _underwaterRenderer,
                steamRenderer = _steamVolumeRenderer,
                waterZone = _waterZone,
                fluxController = _fluxCtrl,
                swimController = _swimCtrl,
                oceanController = _oceanCtrl,
                spatialAudio = _spatialAudio
            };
        }

        private Material GetActiveWaterMat() => (_waterRenderer != null) ? _waterRenderer.sharedMaterial : null;
        private Material GetActiveUnderwaterMat() => (_underwaterRenderer != null) ? _underwaterRenderer.sharedMaterial : null;

        // =========================================================================
        // ROOT GUI & STYLING HELPERS
        // =========================================================================
        private void OnGUI()
        {
            float prevLabelW = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = Mathf.Clamp(position.width * 0.43f, 114f, 172f);

            try
            {
                DrawHeader();

                EditorGUILayout.Space(4);
                EditorGUILayout.BeginHorizontal();
                GUILayout.Space(6);
                _activeTab = GUILayout.Toolbar(_activeTab, TopTabs, GUILayout.Height(25));
                GUILayout.Space(6);
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.Space(4);

                _scrollPos = EditorGUILayout.BeginScrollView(_scrollPos);
                EditorGUILayout.BeginHorizontal();
                GUILayout.Space(6);
                EditorGUILayout.BeginVertical();

                switch (_activeTab)
                {
                    case 0: DrawLiveTuningTab(); break;
                    case 1: DrawSetupAndToolsTab(); break;
                    case 2: DrawDoctorAndExportTab(); break;
                }

                EditorGUILayout.Space(10);
                EditorGUILayout.EndVertical();
                GUILayout.Space(6);
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.EndScrollView();
            }
            finally
            {
                EditorGUIUtility.labelWidth = prevLabelW;
            }
        }

        private void DrawHeader()
        {
            Rect r = GUILayoutUtility.GetRect(10f, 34f, GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(r, ColHeaderBg);
            EditorGUI.DrawRect(new Rect(r.x, r.yMax - 2f, r.width, 2f), ColAccent);

            GUIStyle titleStyle = new GUIStyle(EditorStyles.boldLabel) { fontSize = 13 };
            titleStyle.normal.textColor = new Color(0.94f, 0.96f, 0.98f, 1f);
            GUI.Label(new Rect(r.x + 10f, r.y + 7f, 110f, 20f), "VRCWater", titleStyle);

            GUIStyle verStyle = new GUIStyle(EditorStyles.miniLabel);
            verStyle.normal.textColor = new Color(0.58f, 0.65f, 0.72f, 1f);
            GUI.Label(new Rect(r.x + 84f, r.y + 10f, 60f, 16f), "v0.19", verStyle);

            bool isPlay = EditorApplication.isPlaying;
            string badgeText = isPlay ? "● Play 实时联动" : "○ Edit 预览";
            GUIStyle badgeStyle = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleRight };
            badgeStyle.normal.textColor = isPlay ? ColPlayDot : new Color(0.68f, 0.72f, 0.76f, 1f);
            GUI.Label(new Rect(r.xMax - 120f, r.y + 8f, 110f, 18f), badgeText, badgeStyle);
        }

        private static bool DrawSectionHeader(bool expanded, string title, string rightBadge = null)
        {
            EditorGUILayout.Space(3);
            Rect r = GUILayoutUtility.GetRect(10f, 23f, GUILayout.ExpandWidth(true));
            EditorGUI.DrawRect(r, ColSectionBg);
            EditorGUI.DrawRect(new Rect(r.x, r.y, r.width, 1f), ColDivider);
            EditorGUI.DrawRect(new Rect(r.x, r.yMax - 1f, r.width, 1f), ColDivider);

            if (Event.current.type == EventType.MouseDown && r.Contains(Event.current.mousePosition))
            {
                expanded = !expanded;
                Event.current.Use();
            }

            GUIStyle lbl = new GUIStyle(EditorStyles.boldLabel) { fontSize = 11, alignment = TextAnchor.MiddleLeft };
            GUI.Label(new Rect(r.x + 8f, r.y, r.width - 96f, r.height), (expanded ? "▾ " : "▸ ") + title, lbl);

            if (!string.IsNullOrEmpty(rightBadge))
            {
                GUIStyle badge = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleRight };
                badge.normal.textColor = new Color(0.62f, 0.76f, 0.88f, 1f);
                GUI.Label(new Rect(r.xMax - 120f, r.y, 112f, r.height), rightBadge, badge);
            }
            return expanded;
        }

        private static void BeginSectionBody()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.Space(2);
        }

        private static void EndSectionBody()
        {
            EditorGUILayout.Space(2);
            EditorGUILayout.EndVertical();
        }

        private static bool DrawSelectButton(string text, string tooltip, bool selected, float height = 24f, Color? activeOverride = null)
        {
            Color prevBg = GUI.backgroundColor;
            if (selected) GUI.backgroundColor = activeOverride ?? ColAccentSoft;
            bool clicked = GUILayout.Button(new GUIContent(text, tooltip), GUILayout.Height(height));
            GUI.backgroundColor = prevBg;
            return clicked;
        }

        // Exact equal-width 2-column button row (prevents uneven IMGUI text-based button widths!)
        private static int DrawEqualTwoColRow(
            string leftText, string leftTip, bool leftSelected, Color? leftCol,
            string rightText, string rightTip, bool rightSelected, Color? rightCol,
            float height = 24f)
        {
            Rect row = GUILayoutUtility.GetRect(10f, height, GUILayout.ExpandWidth(true));
            const float gap = 4f;
            float halfW = Mathf.Max(40f, (row.width - gap) * 0.5f);
            Rect rL = new Rect(row.x, row.y, halfW, height);
            Rect rR = new Rect(row.x + halfW + gap, row.y, row.width - halfW - gap, height);

            int clicked = -1;
            Color prevBg = GUI.backgroundColor;
            if (leftSelected) GUI.backgroundColor = leftCol ?? ColAccentSoft;
            if (GUI.Button(rL, new GUIContent(leftText, leftTip))) clicked = 0;
            GUI.backgroundColor = prevBg;

            if (rightSelected) GUI.backgroundColor = rightCol ?? ColAccentSoft;
            if (GUI.Button(rR, new GUIContent(rightText, rightTip))) clicked = 1;
            GUI.backgroundColor = prevBg;
            EditorGUILayout.Space(2);
            return clicked;
        }

        // =========================================================================
        // TAB 0: LIVE TUNING (Compact Rig Bar + 5 Context-Aware Sub-Tabs)
        // =========================================================================
        private static void PullProxyFromUdonIfPlaying(UdonSharpBehaviour proxy)
        {
            if (proxy == null || !EditorApplication.isPlaying) return;
            UdonBehaviour backing = UdonSharpEditorUtility.GetBackingUdonBehaviour(proxy);
            if (backing != null)
            {
                UdonSharpEditorUtility.CopyUdonToProxy(proxy, ProxySerializationPolicy.All);
            }
        }

        private void CancelActiveOceanMorphIfPlaying()
        {
            if (!EditorApplication.isPlaying || _oceanCtrl == null) return;
            UdonBehaviour backing = UdonSharpEditorUtility.GetBackingUdonBehaviour(_oceanCtrl);
            if (backing != null)
            {
                backing.SendCustomEvent("CancelWeatherMorph");
            }
        }

        private void DrawLiveTuningTab()
        {
            if (EditorApplication.isPlaying && Event.current != null && Event.current.type == EventType.Layout)
            {
                PullProxyFromUdonIfPlaying(_oceanCtrl);
                PullProxyFromUdonIfPlaying(_waterZone);
                PullProxyFromUdonIfPlaying(_fluxCtrl);
                PullProxyFromUdonIfPlaying(_swimCtrl);
                PullProxyFromUdonIfPlaying(_spatialAudio);
            }

            DrawCompactRigBar();

            Material waterMat = GetActiveWaterMat();
            Material underMat = GetActiveUnderwaterMat();

            if (waterMat == null)
            {
                DrawEmptySceneWelcome();
                return;
            }

            bool isOcean = IsActiveOceanRig(waterMat);
            string[] subTabs = isOcean ? OceanSubTabs : CalmSubTabs;

            EditorGUILayout.Space(4);
            _tuneSubTab = GUILayout.Toolbar(_tuneSubTab, subTabs, EditorStyles.miniButton, GUILayout.Height(24));
            EditorGUILayout.Space(4);

            switch (_tuneSubTab)
            {
                case 0: DrawSubTabAppearance(waterMat, underMat); break;
                case 1: DrawSubTabWaves(waterMat, underMat); break;
                case 2: DrawSubTabInteractionAndBuoyancy(waterMat, underMat); break;
                case 3: DrawSubTabUnderwaterAndEffects(waterMat, underMat); break;
                case 4: DrawSubTabDebug(waterMat); break;
            }
        }

        private void DrawCompactRigBar()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.BeginHorizontal();

            if (_sceneRigs.Count > 0)
            {
                string[] labels = new string[_sceneRigs.Count];
                for (int i = 0; i < _sceneRigs.Count; i++)
                {
                    labels[i] = _sceneRigs[i].displayName;
                }
                _selectedRigIndex = Mathf.Clamp(_selectedRigIndex, 0, _sceneRigs.Count - 1);
                int nextIdx = EditorGUILayout.Popup(_selectedRigIndex, labels, GUILayout.ExpandWidth(true));
                if (nextIdx != _selectedRigIndex)
                {
                    _selectedRigIndex = nextIdx;
                    BindRig(_sceneRigs[_selectedRigIndex]);
                    if (_sceneRigs[_selectedRigIndex].root != null)
                    {
                        EditorGUIUtility.PingObject(_sceneRigs[_selectedRigIndex].root);
                    }
                }
            }
            else
            {
                EditorGUILayout.LabelField("未检测到场景水体", EditorStyles.miniLabel);
            }

            if (_waterRenderer != null)
            {
                if (GUILayout.Button(new GUIContent("对齐", "按水面网格尺寸与高度重新同步水下盒、边界与水位"), EditorStyles.miniButtonLeft, GUILayout.Width(40)))
                {
                    VRCWaterRigBuilder.SyncRigBoundsFromSurface(GetCurrentRigSnapshot());
                }
                if (GUILayout.Button(new GUIContent("材质", "在 Project 中定位并选中当前水面材质"), EditorStyles.miniButtonMid, GUILayout.Width(40)))
                {
                    Material wm = GetActiveWaterMat();
                    if (wm != null) { Selection.activeObject = wm; EditorGUIUtility.PingObject(wm); }
                }
            }
            if (GUILayout.Button(new GUIContent("刷新", "重新扫描当前场景中的 VRCWater 水体"), EditorStyles.miniButtonRight, GUILayout.Width(40)))
            {
                AutoBindSceneTargets();
            }
            EditorGUILayout.EndHorizontal();

            _foldBindings = EditorGUILayout.Foldout(_foldBindings, "组件绑定 (手动覆盖引用)", true);
            if (_foldBindings)
            {
                EditorGUI.indentLevel++;
                EditorGUI.BeginChangeCheck();
                _waterRenderer = (MeshRenderer)EditorGUILayout.ObjectField("水面网格", _waterRenderer, typeof(MeshRenderer), true);
                _underwaterRenderer = (MeshRenderer)EditorGUILayout.ObjectField("水下体积", _underwaterRenderer, typeof(MeshRenderer), true);
                _steamVolumeRenderer = (MeshRenderer)EditorGUILayout.ObjectField("体积蒸汽盒", _steamVolumeRenderer, typeof(MeshRenderer), true);
                _waterZone = (VRCWaterZone)EditorGUILayout.ObjectField("水体区域", _waterZone, typeof(VRCWaterZone), true);
                _fluxCtrl = (VRCWaterFluxController)EditorGUILayout.ObjectField("交互控制器", _fluxCtrl, typeof(VRCWaterFluxController), true);
                _oceanCtrl = (VRCWaterOceanFFTController)EditorGUILayout.ObjectField("海洋 FFT", _oceanCtrl, typeof(VRCWaterOceanFFTController), true);
                _spatialAudio = (VRCWaterSpatialAudio)EditorGUILayout.ObjectField("空间水声", _spatialAudio, typeof(VRCWaterSpatialAudio), true);
                if (EditorGUI.EndChangeCheck())
                {
                    _editOceanH0Built = false;
                    RefreshSceneWetMaterials();
                }
                EditorGUI.indentLevel--;
            }

            EditorGUILayout.EndVertical();
        }

        private void DrawEmptySceneWelcome()
        {
            EditorGUILayout.Space(8);
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("当前场景还没有水体", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("可以在当前场景一键新建水体，或在「创建」页签自定义尺寸与转换异形网格。", EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.Space(6);

            if (DrawSelectButton("前往创建 / 转换水体", "切换到创建页签，自定义参数或转换选中网格", true, 28f))
            {
                _activeTab = 1;
            }

            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("快速在视角中心新建", EditorStyles.miniBoldLabel);
            GUI.enabled = !EditorApplication.isPlaying;
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("无垠海洋", GUILayout.Height(25)))
            {
                QuickSpawnRigInScene("OpenOcean", WaterPresetKind.DeepOcean, 240f, 240f, 30f, true, true, false, false);
            }
            if (GUILayout.Button("高山湖泊", GUILayout.Height(25)))
            {
                QuickSpawnRigInScene("AlpineLake", WaterPresetKind.AlpineLake, 40f, 30f, 4.5f, true, true, false, true);
            }
            if (GUILayout.Button("室内泳池", GUILayout.Height(25)))
            {
                QuickSpawnRigInScene("SwimPool", WaterPresetKind.IndoorPool, 16f, 10f, 1.95f, true, true, false, false);
            }
            EditorGUILayout.EndHorizontal();
            GUI.enabled = true;
            EditorGUILayout.EndVertical();
        }

        private void QuickSpawnRigInScene(
            string name, WaterPresetKind preset, float sx, float sz, float depth,
            bool fluid, bool swim, bool steam, bool planar)
        {
            Vector3 spawnPos = (SceneView.lastActiveSceneView != null) ? SceneView.lastActiveSceneView.pivot : Vector3.zero;
            WaterRigCreateOptions opt = new WaterRigCreateOptions
            {
                waterName = name,
                preset = preset,
                worldPosition = spawnPos,
                sizeX = sx,
                sizeZ = sz,
                waterDepth = depth,
                enableFluidInteraction = fluid,
                enableUnderwaterAndSwim = swim,
                enableVolumetricSteam = steam,
                enablePlanarReflection = planar,
                disableSpatialAudio = false
            };
            DiscoveredWaterRig rig = VRCWaterRigBuilder.CreateStandardWaterRig(opt);
            if (rig != null)
            {
                AutoBindSceneTargets();
                BindRig(rig);
            }
        }

        // ---- SUB-TAB 0: APPEARANCE (Presets + Quality + Core Optics) ----
        private void DrawSubTabAppearance(Material waterMat, Material underMat)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("水体风格预设", EditorStyles.boldLabel);
            _presetCategoryTab = GUILayout.Toolbar(_presetCategoryTab, PresetCategoryTabs, EditorStyles.miniButton, GUILayout.Width(168), GUILayout.Height(20));
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.Space(3);

            if (_presetCategoryTab == 0)
            {
                for (int row = 0; row < 4; row++)
                {
                    int iL = row * 2;
                    int iR = iL + 1;
                    int hit = DrawEqualTwoColRow(
                        OceanPresetNames[iL], OceanPresetTips[iL], _activePresetIdx == (8 + iL), null,
                        OceanPresetNames[iR], OceanPresetTips[iR], _activePresetIdx == (8 + iR), null,
                        25f);
                    if (hit == 0) ApplyPresetIndex(8 + iL);
                    else if (hit == 1) ApplyPresetIndex(8 + iR);
                }
            }
            else if (_presetCategoryTab == 1)
            {
                EditorGUILayout.BeginHorizontal();
                for (int i = 0; i < 3; i++)
                {
                    int presetId = 5 + i;
                    if (DrawSelectButton(LakePresetNames[i], LakePresetTips[i], _activePresetIdx == presetId, 26f))
                    {
                        ApplyPresetIndex(presetId);
                    }
                }
                EditorGUILayout.EndHorizontal();
            }
            else
            {
                EditorGUILayout.BeginHorizontal();
                for (int i = 0; i < 3; i++)
                {
                    if (DrawSelectButton(PoolPresetNames[i], PoolPresetTips[i], _activePresetIdx == i, 25f))
                    {
                        ApplyPresetIndex(i);
                    }
                }
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.BeginHorizontal();
                for (int i = 3; i < 5; i++)
                {
                    if (DrawSelectButton(PoolPresetNames[i], PoolPresetTips[i], _activePresetIdx == i, 25f))
                    {
                        ApplyPresetIndex(i);
                    }
                }
                EditorGUILayout.EndHorizontal();
            }

            EditorGUILayout.Space(5);
            int curQuality = waterMat.HasProperty("_QualityTier") ? Mathf.RoundToInt(waterMat.GetFloat("_QualityTier")) : 1;
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(new GUIContent("画质分级", "高清档使用 512² FFT 与高密网格；性能档降为 256²"), GUILayout.Width(64));
            if (DrawSelectButton("高清", "512² FFT + 全精度微碎波", curQuality >= 1, 21f))
            {
                VRCWaterRigBuilder.ApplyQualityTierToRig(GetCurrentRigSnapshot(), WaterQualityTier.High, _syncMeshOnQualitySwitch);
            }
            if (DrawSelectButton("性能", "256² FFT + 轻量网格", curQuality <= 0, 21f))
            {
                VRCWaterRigBuilder.ApplyQualityTierToRig(GetCurrentRigSnapshot(), WaterQualityTier.Performance, _syncMeshOnQualitySwitch);
            }
            if (!EditorApplication.isPlaying)
            {
                _syncMeshOnQualitySwitch = EditorGUILayout.ToggleLeft(new GUIContent("同步网格", "切画质档时自动重切水面网格密度"), _syncMeshOnQualitySwitch, GUILayout.Width(74));
            }
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndVertical();

            _foldOptics = DrawSectionHeader(_foldOptics, "水色、光学与焦散");
            if (_foldOptics)
            {
                BeginSectionBody();
                DrawMatColor(waterMat, "_AbsorptionColor", "透射水色", false, "纯水 1 米光谱透射色（红衰减最快、蓝最慢）");
                DrawMatSlider(waterMat, "_AbsorptionDensity", "水体吸收", 0.0f, 5.0f, "越低越清澈透底，越高越深沉");
                DrawMatSlider(waterMat, "_ScatterIntensity", "浑浊散射", 0.0f, 2.0f, "水体内部散射亮度（温泉/浅滩可适当提高）");
                DrawMatSlider(waterMat, "_SubsurfaceIntensity", "逆光透光", 0.0f, 2.0f, "浪尖迎光时的翠绿/蔚蓝次表面散射");
                DrawMatSlider(waterMat, "_ToneConvergence", "高光收敛", 0.0f, 1.0f, "BIRP Linear 空间高光柔和收敛，防止过曝发白");
                EditorGUILayout.Space(3);
                DrawMatSlider(waterMat, "_RefractionStrength", "折射强度", 0.0f, 3.5f, "水下斯涅尔定律折射偏移倍率");
                DrawMatSliderSynced(waterMat, underMat, "_NightAmbientFloor", "夜间环境光下限", 0f, 0.08f, 1f, "同步水面与水下的夜间散射，设为 0 关闭");
                if (!waterMat.HasProperty("_UseOceanMode") || waterMat.GetFloat("_UseOceanMode") < 0.5f)
                    DrawMatSlider(waterMat, "_NearFallbackDepth", "近处备用水深上限 (m)", 0f, 2f, "仅在自动深度失效时限制近处吸收。设为 0 使用原备用水深。");
                DrawMatSlider(waterMat, "_ReflectionIntensity", "环境反射", 0.0f, 3.0f, "天空盒与反射探针的镜面反射倍率");
                DrawMatSlider(waterMat, "_DirectSpecularIntensity", "太阳高光", 0.0f, 3.0f, "直射光在水面的高光强度");
                EditorGUILayout.Space(3);
                DrawMatSliderSynced(waterMat, underMat, "_CausticsIntensity", "焦散亮度", 0.0f, 4.0f, 0.92f, "水底折射光网强度，自动同步水下视角");
                DrawMatSliderSynced(waterMat, underMat, "_CausticsConservation", "焦散暗谷", 0.0f, 1.0f, 1.0f, "亮纹聚光时压暗波谷，保持能量守恒");
                DrawMatSliderSynced(waterMat, underMat, "_CausticsShadowGate", "阴影遮蔽", 0.0f, 1.0f, 1.0f, "自动压低阴影区内的假焦散");
                EndSectionBody();
            }
        }

        // ---- SUB-TAB 1: WAVES (Ocean vs Lake vs Pool) ----
        private void DrawSubTabWaves(Material waterMat, Material underMat)
        {
            if (waterMat.HasProperty("_LinkVRCWeather"))
            {
                bool current = waterMat.GetFloat("_LinkVRCWeather") > 0.5f;
                bool linked = EditorGUILayout.Toggle(new GUIContent("跟随心雨 / 凛冬", "读取实时降雨和近地风，室内水面请关闭。"), current);
                if (linked != current)
                {
                    Undo.RecordObject(waterMat, "Link VRC weather");
                    waterMat.SetFloat("_LinkVRCWeather", linked ? 1f : 0f);
                    EditorUtility.SetDirty(waterMat);
                    SceneView.RepaintAll();
                }
                if (linked)
                {
                    DrawMatSlider(waterMat, "_WeatherRainStrength", "雨滴涟漪强度", 0f, 2f, "只读取心雨当前雨量，纯雪不会产生雨圈。");
                    DrawMatSlider(waterMat, "_WeatherWindStrength", "风吹细纹强度", 0f, 2f, "只影响水面细纹，主浪方向和浮力仍由水体控制。");
                }
                EditorGUILayout.Space(4);
            }
            bool oceanModeOn = waterMat.HasProperty("_UseOceanMode") && waterMat.GetFloat("_UseOceanMode") > 0.5f;
            if (oceanModeOn || _oceanCtrl != null)
            {
                DrawOceanWavesPanel(waterMat, underMat, oceanModeOn);
            }
            else if (IsActiveLakeRig(waterMat))
            {
                DrawLakeWavesPanel(waterMat, underMat);
            }
            else
            {
                DrawPoolWavesPanel(waterMat, underMat);
            }
        }

        private void DrawOceanWavesPanel(Material waterMat, Material underMat, bool oceanModeOn)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUI.BeginChangeCheck();
            bool nextOcean = EditorGUILayout.Toggle(new GUIContent("海洋波浪模式", "启用 3 级联实时 FFT 与 16 层与浮力联动的涌浪"), oceanModeOn);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(waterMat, "Toggle Ocean Mode");
                if (nextOcean) VRCWaterLakeDepth.Clear(waterMat);
                waterMat.SetFloat("_UseOceanMode", nextOcean ? 1.0f : 0.0f);
                if (nextOcean) waterMat.EnableKeyword("_USE_OCEAN_MODE");
                else waterMat.DisableKeyword("_USE_OCEAN_MODE");
                EditorUtility.SetDirty(waterMat);
                if (underMat != null && underMat.HasProperty("_UseOceanMode"))
                {
                    Undo.RecordObject(underMat, "Sync Underwater Ocean Mode");
                    if (nextOcean) VRCWaterLakeDepth.Clear(underMat);
                    underMat.SetFloat("_UseOceanMode", nextOcean ? 1.0f : 0.0f);
                    if (nextOcean) underMat.EnableKeyword("_USE_OCEAN_MODE");
                    else underMat.DisableKeyword("_USE_OCEAN_MODE");
                    EditorUtility.SetDirty(underMat);
                }
                if (_waterZone != null)
                    MutateUdonProxy(_waterZone, () => { _waterZone.waterMode = nextOcean ? 3 : 0; });
                if (_oceanCtrl != null && _oceanCtrl.gameObject.activeSelf != nextOcean)
                {
                    Undo.RecordObject(_oceanCtrl.gameObject, "Toggle Ocean Simulation");
                    _oceanCtrl.gameObject.SetActive(nextOcean);
                }
                if (!nextOcean && !EditorApplication.isPlaying)
                {
                    Shader.SetGlobalVector("_UdonVRCWater_OceanParams", Vector4.zero);
                    Shader.SetGlobalVector("_UdonVRCWater_OceanMacroParams", Vector4.zero);
                    Shader.SetGlobalVector("_UdonVRCWater_OceanDetailParams", Vector4.zero);
                }
                SceneView.RepaintAll();
            }
            EditorGUILayout.EndVertical();

            if (!nextOcean) return;

            // 1. Sea-State Wave Presets + Layers & Sharpness
            _foldOceanPresets = DrawSectionHeader(_foldOceanPresets, "海浪规模预设", EditorApplication.isPlaying ? "3s 平滑过渡" : null);
            if (_foldOceanPresets)
            {
                BeginSectionBody();
                int curWaveIdx = (_oceanCtrl != null) ? Mathf.Clamp(_oceanCtrl.seaStatePresetIndex, 0, 7) : _activeWavePresetIdx;
                for (int row = 0; row < 4; row++)
                {
                    int wL = row * 2;
                    int wR = wL + 1;
                    Color? colR = (wR == 7) ? (Color?)ColStormActive : null;
                    int hit = DrawEqualTwoColRow(
                        OceanWavePresetNames[wL], OceanWavePresetTips[wL], curWaveIdx == wL, null,
                        OceanWavePresetNames[wR], OceanWavePresetTips[wR], curWaveIdx == wR, colR,
                        24f);
                    if (hit == 0) ApplySeaStatePresetToActiveOcean(wL, waterMat, underMat);
                    else if (hit == 1) ApplySeaStatePresetToActiveOcean(wR, waterMat, underMat);
                }

                EditorGUILayout.Space(4);
                DrawOceanLayersAndSharpnessControls(waterMat, underMat);
                EndSectionBody();
            }

            // 2. Beaufort & CloudSky Wind Sync (always show wind angle even if controller is unbound)
            string windBadge = (_oceanCtrl != null) ? ("B" + _oceanCtrl.beaufortScale) : null;
            _foldOceanWind = DrawSectionHeader(_foldOceanWind, "风级与风向", windBadge);
            if (_foldOceanWind)
            {
                BeginSectionBody();
                if (_oceanCtrl != null)
                {
                    EditorGUILayout.BeginHorizontal();
                    for (int b = 0; b <= 5; b++)
                    {
                        if (DrawSelectButton(b.ToString(), "蒲福 " + b + " 级风浪", _oceanCtrl.beaufortScale == b, 21f))
                        {
                            ApplyBeaufortToActiveOcean(b, waterMat, underMat);
                        }
                    }
                    EditorGUILayout.EndHorizontal();
                    EditorGUILayout.BeginHorizontal();
                    for (int b = 6; b <= 10; b++)
                    {
                        Color? c = (b == 10) ? (Color?)ColStormActive : null;
                        string lbl = (b == 10) ? "10 极暴" : b.ToString();
                        if (DrawSelectButton(lbl, "蒲福 " + b + " 级风浪", _oceanCtrl.beaufortScale == b, 21f, c))
                        {
                            ApplyBeaufortToActiveOcean(b, waterMat, underMat);
                        }
                    }
                    EditorGUILayout.EndHorizontal();
                    EditorGUILayout.Space(3);
                }

                float curWindDeg = waterMat.HasProperty("_OceanWindDirection") ? waterMat.GetFloat("_OceanWindDirection") : 222.0f;
                EditorGUI.BeginChangeCheck();
                float nextWindDeg = EditorGUILayout.Slider(new GUIContent("主风向角度", "控制涌浪推进、白帽拖尾与碎钻反光轴向 (度)"), curWindDeg, 0.0f, 360.0f);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(waterMat, "Change Ocean Wind Direction");
                    waterMat.SetFloat("_OceanWindDirection", nextWindDeg);
                    EditorUtility.SetDirty(waterMat);
                    SyncUnderFloat(underMat, "_OceanWindDirection", nextWindDeg);
                    SyncOceanWetFloat("_OceanWetWindDirection", nextWindDeg);
                    DiscoveredWaterRig wRig = GetCurrentRigSnapshot();
                    VRCWaterCoastlineBaker.SyncCoastalWetSandFromSurface(wRig != null && wRig.root != null ? wRig.root.transform : null, waterMat);
                    if (_waterZone != null) MutateUdonProxy(_waterZone, () => { _waterZone.oceanWindDirection = nextWindDeg; });
                    if (_oceanCtrl != null)
                    {
                        MutateUdonProxy(_oceanCtrl, () => { _oceanCtrl.windAngle = nextWindDeg; });
                        _editOceanH0Built = false;
                    }
                    SceneView.RepaintAll();
                }

                if (GUILayout.Button(new GUIContent("从 CloudSky 天空同步风向与风级", "可选：读取当前天空盒 _Wind 参数，不会修改灯光或天空盒"), GUILayout.Height(22)))
                {
                    TrySyncOceanWindFromCloudSky(waterMat, underMat);
                }
                if (!string.IsNullOrEmpty(_lastCloudSkySyncNote))
                {
                    EditorGUILayout.LabelField(_lastCloudSkySyncNote, EditorStyles.wordWrappedMiniLabel);
                }
                EndSectionBody();
            }

            // 3. Swell & Surface Micro Detail
            _foldOceanSwell = DrawSectionHeader(_foldOceanSwell, "涌浪形态与碎波");
            if (_foldOceanSwell)
            {
                BeginSectionBody();
                DrawMatSliderSynced(waterMat, underMat, "_OceanFFTBlend", "FFT 权重", 0.0f, 2.0f, 1.0f, "实时 FFT 浪形与法线叠加权重");

                float curSwAmp = waterMat.HasProperty("_OceanSwellAmplitude") ? waterMat.GetFloat("_OceanSwellAmplitude") : 0.46f;
                EditorGUI.BeginChangeCheck();
                float nextSwAmp = EditorGUILayout.Slider(new GUIContent("涌浪高度 (m)", "同步驱动角色和船只浮力的主涌浪幅值"), curSwAmp, 0.0f, 2.5f);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(waterMat, "Change Ocean Swell Amplitude");
                    waterMat.SetFloat("_OceanSwellAmplitude", nextSwAmp);
                    EditorUtility.SetDirty(waterMat);
                    SyncUnderFloat(underMat, "_OceanSwellAmplitude", nextSwAmp);
                    SyncOceanWetFloat("_OceanWetSwellAmplitude", nextSwAmp);
                    CancelActiveOceanMorphIfPlaying();
                    if (_waterZone != null) MutateUdonProxy(_waterZone, () => { _waterZone.oceanSwellAmplitude = nextSwAmp; });
                    SceneView.RepaintAll();
                }

                float curSwLen = waterMat.HasProperty("_OceanSwellLength") ? waterMat.GetFloat("_OceanSwellLength") : 36.0f;
                EditorGUI.BeginChangeCheck();
                float nextSwLen = EditorGUILayout.Slider(new GUIContent("涌浪波长 (m)", "主涌浪波长，越小浪坡越急越碎"), curSwLen, 8.0f, 120.0f);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(waterMat, "Change Ocean Swell Length");
                    waterMat.SetFloat("_OceanSwellLength", nextSwLen);
                    EditorUtility.SetDirty(waterMat);
                    SyncUnderFloat(underMat, "_OceanSwellLength", nextSwLen);
                    SyncOceanWetFloat("_OceanWetSwellLength", nextSwLen);
                    CancelActiveOceanMorphIfPlaying();
                    if (_waterZone != null) MutateUdonProxy(_waterZone, () => { _waterZone.oceanSwellLength = nextSwLen; });
                    SceneView.RepaintAll();
                }

                float curSwSteep = waterMat.HasProperty("_OceanSwellSteepness") ? waterMat.GetFloat("_OceanSwellSteepness") : 0.48f;
                EditorGUI.BeginChangeCheck();
                float nextSwSteep = EditorGUILayout.Slider(new GUIContent("浪尖陡度", "Trochoidal 水平向浪尖聚拢程度"), curSwSteep, 0.0f, 0.80f);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(waterMat, "Change Ocean Swell Steepness");
                    waterMat.SetFloat("_OceanSwellSteepness", nextSwSteep);
                    EditorUtility.SetDirty(waterMat);
                    SyncUnderFloat(underMat, "_OceanSwellSteepness", nextSwSteep);
                    CancelActiveOceanMorphIfPlaying();
                    if (_waterZone != null) MutateUdonProxy(_waterZone, () => { _waterZone.oceanSwellSteepness = nextSwSteep; });
                    SceneView.RepaintAll();
                }

                float curSwSpd = waterMat.HasProperty("_OceanSwellSpeed") ? waterMat.GetFloat("_OceanSwellSpeed") : 1.0f;
                EditorGUI.BeginChangeCheck();
                float nextSwSpd = EditorGUILayout.Slider(new GUIContent("推进速度", "建议保持 1.0 使用物理色散速度"), curSwSpd, 0.0f, 2.5f);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(waterMat, "Change Ocean Swell Speed");
                    waterMat.SetFloat("_OceanSwellSpeed", nextSwSpd);
                    EditorUtility.SetDirty(waterMat);
                    SyncUnderFloat(underMat, "_OceanSwellSpeed", nextSwSpd);
                    SyncOceanWetFloat("_OceanWetSwellSpeed", nextSwSpd);
                    CancelActiveOceanMorphIfPlaying();
                    if (_waterZone != null) MutateUdonProxy(_waterZone, () => { _waterZone.oceanSwellSpeed = nextSwSpd; });
                    SceneView.RepaintAll();
                }

                EditorGUILayout.Space(3);
                DrawMatSlider(waterMat, "_OceanMicroCrispness", "毛细碎波", 0.0f, 2.0f, "近景高频细碎棱面锐度");
                DrawMatSlider(waterMat, "_OceanTileBreakStrength", "远海去平铺", 0.0f, 1.0f, "远景六边形随机旋转混合，消除大面积重复感");
                DrawMatSlider(waterMat, "_OceanTileBreakStart", "去平铺距离", 8.0f, 180.0f, "开始启用去平铺混合的距离 (米)");
                DrawMatSlider(waterMat, "_OceanSlickStrength", "风带反差", 0.0f, 1.0f, "远海海流与风带带来的明暗层次");
                EndSectionBody();
            }

            // 4. Foam, Bubbles, Horizon & Blue Tears
            _foldOceanFoam = DrawSectionHeader(_foldOceanFoam, "白帽泡沫、远海与蓝眼泪");
            if (_foldOceanFoam)
            {
                BeginSectionBody();
                DrawMatSlider(waterMat, "_OceanWhitecapIntensity", "浪尖白帽", 0.0f, 2.5f, "大洋浪峰翻卷产生的表层白沫强度");
                DrawMatSlider(waterMat, "_OceanBubbleStrength", "水下潜泡", 0.0f, 2.0f, "破浪压入水面折射层下、缓慢消散的青绿潜泡云团");
                DrawMatColor(waterMat, "_OceanBubbleColor", "潜泡色调", false, "水下潜泡云团颜色");
                DrawMatSlider(waterMat, "_OceanFoamRoughness", "泡沫粗糙度", 0.15f, 0.95f, "表层白沫哑光程度与高光压制");
                DrawMatSlider(waterMat, "_OceanFoamScatter", "泡沫透光", 0.0f, 1.5f, "表层白沫逆光次表面柔光");
                EditorGUILayout.Space(3);
                DrawMatSlider(waterMat, "_OceanHorizonSoftness", "地平线柔化", 0.0f, 1.0f, "远海法线柔化与掠射角抗闪烁");
                DrawMatSlider(waterMat, "_OceanTopDownDarken", "深海压暗", 0.0f, 1.0f, "俯视深海时的深蓝反差（浅滩自动保持透亮）");
                EditorGUILayout.Space(3);

                float prevBio = waterMat.HasProperty("_OceanBioluminescence") ? waterMat.GetFloat("_OceanBioluminescence") : 0f;
                Color prevBioCol = waterMat.HasProperty("_OceanBioColor") ? waterMat.GetColor("_OceanBioColor") : Color.cyan;
                DrawMatSlider(waterMat, "_OceanBioluminescence", "蓝眼泪强度", 0.0f, 3.0f, "蓝眼泪海岸：仅在近岸破浪带、湿沙星点与涉水脚印发光");
                if (waterMat.HasProperty("_OceanBioluminescence") && waterMat.GetFloat("_OceanBioluminescence") > 0.01f)
                {
                    DrawMatColor(waterMat, "_OceanBioColor", "蓝眼泪颜色", true, "生物荧光 HDR 核心色");
                }
                if (waterMat.HasProperty("_OceanBioluminescence")
                    && (!Mathf.Approximately(prevBio, waterMat.GetFloat("_OceanBioluminescence"))
                        || (waterMat.HasProperty("_OceanBioColor") && prevBioCol != waterMat.GetColor("_OceanBioColor"))))
                {
                    DiscoveredWaterRig bioRig = GetCurrentRigSnapshot();
                    VRCWaterCoastlineBaker.SyncCoastalWetSandFromSurface(
                        bioRig != null && bioRig.root != null ? bioRig.root.transform : null, waterMat);
                }
                EndSectionBody();
            }

            // 5. Advanced FFT Spectrum & Resolution (Collapsed by default!)
            if (_oceanCtrl != null)
            {
                int curRes = (_oceanCtrl.rtH0 != null) ? _oceanCtrl.rtH0.width : 256;
                bool hasDetailLive = (_oceanCtrl.detailTwiddleLUT != null
                                   && _oceanCtrl.rtDetailH0 != null && _oceanCtrl.rtDetailPingA != null && _oceanCtrl.rtDetailPingB != null
                                   && _oceanCtrl.rtDetailDisp != null && _oceanCtrl.rtDetailNormA != null && _oceanCtrl.rtDetailNormB != null);
                string fftBadge = curRes + "² · " + (hasDetailLive ? "3级联" : "2级联");
                _foldOceanFft = DrawSectionHeader(_foldOceanFft, "FFT 频谱与分辨率 (高级)", fftBadge);
                if (_foldOceanFft)
                {
                    BeginSectionBody();
                    EditorGUILayout.BeginHorizontal();
                    EditorGUILayout.LabelField(new GUIContent("风浪分辨率", "级联 A 大涌与级联 C 短波固定 128²，此处切换级联 B 分辨率"), GUILayout.Width(68));
                    GUI.enabled = !EditorApplication.isPlaying;
                    int[] resOpts = new int[] { 128, 256, 512, 1024 };
                    for (int r = 0; r < resOpts.Length; r++)
                    {
                        int ro = resOpts[r];
                        string tip = (ro >= 1024) ? "1024² 极清 (4.5cm/px，~64MB 显存，推荐中高端显卡)" : (ro + "² 实时 FFT");
                        if (DrawSelectButton(ro + "²", tip, curRes == ro, 21f))
                        {
                            VRCWaterRigBuilder.ChangeOceanFFTResolution(_oceanCtrl, ro);
                            _editOceanH0Built = false;
                        }
                    }
                    GUI.enabled = true;
                    EditorGUILayout.EndHorizontal();

                    if (!hasDetailLive && !EditorApplication.isPlaying)
                    {
                        if (GUILayout.Button("补齐第 3 级独立短波 FFT (128²)", GUILayout.Height(22)))
                        {
                            VRCWaterRigBuilder.ChangeOceanFFTResolution(_oceanCtrl, curRes);
                            _editOceanH0Built = false;
                        }
                    }

                    EditorGUILayout.Space(3);
                    EditorGUI.BeginChangeCheck();
                    float nextWind = EditorGUILayout.Slider(new GUIContent("海面风速 (m/s)", "驱动 TMA/JONSWAP 频谱能量与主波长"), _oceanCtrl.windSpeed, 2.0f, 32.0f);
                    if (EditorGUI.EndChangeCheck())
                    {
                        Undo.RecordObject(_oceanCtrl, "Change Ocean WindSpeed");
                        CancelActiveOceanMorphIfPlaying();
                        MutateUdonProxy(_oceanCtrl, () => { _oceanCtrl.windSpeed = nextWind; });
                        _editOceanH0Built = false;
                    }

                    EditorGUI.BeginChangeCheck();
                    float nextFetch = EditorGUILayout.Slider(new GUIContent("有效风区 (km)", "海风吹拂距离，越大长涌越厚重"), _oceanCtrl.fetch * 0.001f, 5.0f, 260.0f);
                    if (EditorGUI.EndChangeCheck())
                    {
                        Undo.RecordObject(_oceanCtrl, "Change Ocean Fetch");
                        CancelActiveOceanMorphIfPlaying();
                        MutateUdonProxy(_oceanCtrl, () => { _oceanCtrl.fetch = nextFetch * 1000.0f; });
                        _editOceanH0Built = false;
                    }

                    EditorGUI.BeginChangeCheck();
                    float nextSwellCoh = EditorGUILayout.Slider(new GUIContent("涌浪凝聚度", "0 = 杂乱风浪，1 = 整齐定向长涌"), _oceanCtrl.swellCoherence, 0.0f, 1.0f);
                    if (EditorGUI.EndChangeCheck())
                    {
                        Undo.RecordObject(_oceanCtrl, "Change Ocean Swell Coherence");
                        CancelActiveOceanMorphIfPlaying();
                        MutateUdonProxy(_oceanCtrl, () => { _oceanCtrl.swellCoherence = nextSwellCoh; });
                        _editOceanH0Built = false;
                    }

                    float curDepthTma = (_oceanCtrl.oceanDepth > 0.5f) ? _oceanCtrl.oceanDepth : 80.0f;
                    EditorGUI.BeginChangeCheck();
                    float nextDepthTma = EditorGUILayout.Slider(new GUIContent("海域水深 (m)", "TMA 有限水深色散：6~20m 浅海礁盘，80m+ 深洋"), curDepthTma, 2.0f, 500.0f);
                    if (EditorGUI.EndChangeCheck())
                    {
                        Undo.RecordObject(_oceanCtrl, "Change Ocean TMA Depth");
                        CancelActiveOceanMorphIfPlaying();
                        MutateUdonProxy(_oceanCtrl, () => { _oceanCtrl.oceanDepth = nextDepthTma; });
                        _editOceanH0Built = false;
                    }

                    EditorGUI.BeginChangeCheck();
                    float nextChop = EditorGUILayout.Slider(new GUIContent("浪尖聚拢", "FFT 水平位移 Choppiness 锐度"), _oceanCtrl.choppiness, 0.0f, 2.5f);
                    if (EditorGUI.EndChangeCheck())
                    {
                        Undo.RecordObject(_oceanCtrl, "Change Ocean Choppiness");
                        CancelActiveOceanMorphIfPlaying();
                        MutateUdonProxy(_oceanCtrl, () => { _oceanCtrl.choppiness = nextChop; });
                    }

                    EditorGUILayout.Space(2);
                    EditorGUI.BeginChangeCheck();
                    float nextMacroPatch = EditorGUILayout.Slider(new GUIContent("级联 A 边长 (m)", "大涌浪 FFT 周期边长"), _oceanCtrl.macroPatchSize, 80.0f, 480.0f);
                    if (EditorGUI.EndChangeCheck())
                    {
                        Undo.RecordObject(_oceanCtrl, "Change Ocean MacroPatchSize");
                        Undo.RecordObject(waterMat, "Sync Ocean MacroPatchSize");
                        MutateUdonProxy(_oceanCtrl, () => { _oceanCtrl.macroPatchSize = nextMacroPatch; });
                        if (waterMat.HasProperty("_OceanMacroPatchSize")) waterMat.SetFloat("_OceanMacroPatchSize", nextMacroPatch);
                        EditorUtility.SetDirty(waterMat);
                        SyncUnderFloat(underMat, "_OceanMacroPatchSize", nextMacroPatch);
                        _editOceanH0Built = false;
                    }

                    EditorGUI.BeginChangeCheck();
                    float nextPatch = EditorGUILayout.Slider(new GUIContent("级联 B 边长 (m)", "中频风浪 FFT 周期边长"), _oceanCtrl.patchSize, 16.0f, 256.0f);
                    if (EditorGUI.EndChangeCheck())
                    {
                        Undo.RecordObject(_oceanCtrl, "Change Ocean PatchSize");
                        Undo.RecordObject(waterMat, "Sync Ocean PatchSize");
                        MutateUdonProxy(_oceanCtrl, () => { _oceanCtrl.patchSize = nextPatch; });
                        waterMat.SetFloat("_OceanPatchSize", nextPatch);
                        EditorUtility.SetDirty(waterMat);
                        SyncUnderFloat(underMat, "_OceanPatchSize", nextPatch);
                        _editOceanH0Built = false;
                    }

                    float curDetailPatch = (_oceanCtrl.detailPatchSize > 1.0f) ? _oceanCtrl.detailPatchSize : 9.3f;
                    EditorGUI.BeginChangeCheck();
                    float nextDetailPatch = EditorGUILayout.Slider(new GUIContent("级联 C 边长 (m)", "高频独立短波 FFT 周期边长"), curDetailPatch, 3.0f, 24.0f);
                    if (EditorGUI.EndChangeCheck())
                    {
                        Undo.RecordObject(_oceanCtrl, "Change Ocean DetailPatchSize");
                        Undo.RecordObject(waterMat, "Sync Ocean DetailPatchSize");
                        MutateUdonProxy(_oceanCtrl, () => { _oceanCtrl.detailPatchSize = nextDetailPatch; });
                        if (waterMat.HasProperty("_OceanDetailPatchSize")) waterMat.SetFloat("_OceanDetailPatchSize", nextDetailPatch);
                        EditorUtility.SetDirty(waterMat);
                        _editOceanH0Built = false;
                    }

                    EditorGUILayout.Space(2);
                    EditorGUI.BeginChangeCheck();
                    float nextCrossStr = EditorGUILayout.Slider(new GUIContent("交叉涌浪强度", "次级方向交叉涌浪混合权重"), _oceanCtrl.crossSwellStrength, 0.0f, 1.0f);
                    if (EditorGUI.EndChangeCheck())
                    {
                        Undo.RecordObject(_oceanCtrl, "Change Cross-Swell Strength");
                        Undo.RecordObject(waterMat, "Sync Cross-Swell Strength");
                        CancelActiveOceanMorphIfPlaying();
                        MutateUdonProxy(_oceanCtrl, () => { _oceanCtrl.crossSwellStrength = nextCrossStr; });
                        if (waterMat.HasProperty("_OceanCrossSwellStrength")) waterMat.SetFloat("_OceanCrossSwellStrength", nextCrossStr);
                        EditorUtility.SetDirty(waterMat);
                        _editOceanH0Built = false;
                    }

                    EditorGUI.BeginChangeCheck();
                    float nextCrossAng = EditorGUILayout.Slider(new GUIContent("交叉涌浪角度", "次级涌浪来向角度 (度)"), _oceanCtrl.crossSwellAngle, 0.0f, 360.0f);
                    if (EditorGUI.EndChangeCheck())
                    {
                        Undo.RecordObject(_oceanCtrl, "Change Cross-Swell Angle");
                        Undo.RecordObject(waterMat, "Sync Cross-Swell Angle");
                        MutateUdonProxy(_oceanCtrl, () => { _oceanCtrl.crossSwellAngle = nextCrossAng; });
                        if (waterMat.HasProperty("_OceanCrossSwellAngle")) waterMat.SetFloat("_OceanCrossSwellAngle", nextCrossAng);
                        EditorUtility.SetDirty(waterMat);
                        _editOceanH0Built = false;
                    }

                    EditorGUI.BeginChangeCheck();
                    float nextThresh = EditorGUILayout.Slider(new GUIContent("白帽触发阈值", "雅可比破碎触发阈值，越大白帽越多"), _oceanCtrl.foamThreshold, -0.5f, 1.5f);
                    if (EditorGUI.EndChangeCheck())
                    {
                        Undo.RecordObject(_oceanCtrl, "Change Ocean FoamThreshold");
                        CancelActiveOceanMorphIfPlaying();
                        MutateUdonProxy(_oceanCtrl, () => { _oceanCtrl.foamThreshold = nextThresh; });
                    }

                    EditorGUI.BeginChangeCheck();
                    float nextDecay = EditorGUILayout.Slider(new GUIContent("白帽留存时间", "每帧白帽衰减系数，越大拖尾越长"), _oceanCtrl.foamDecay, 0.80f, 0.998f);
                    if (EditorGUI.EndChangeCheck())
                    {
                        Undo.RecordObject(_oceanCtrl, "Change Ocean FoamDecay");
                        CancelActiveOceanMorphIfPlaying();
                        MutateUdonProxy(_oceanCtrl, () => { _oceanCtrl.foamDecay = nextDecay; });
                    }
                    EndSectionBody();
                }
            }

            // 6. Coastal Surf & SDF Baking (Collapsed by default!)
            Texture sdfTex = waterMat.HasProperty("_OceanCoastSDFTex") ? waterMat.GetTexture("_OceanCoastSDFTex") : null;
            Vector4 cBounds = waterMat.HasProperty("_OceanCoastBounds") ? waterMat.GetVector("_OceanCoastBounds") : Vector4.zero;
            bool hasCoastSdf = (sdfTex != null && cBounds.z > 1e-6f && cBounds.w > 1e-6f);
            _foldOceanCoast = DrawSectionHeader(_foldOceanCoast, "海岸破浪与 SDF 烘焙", hasCoastSdf ? (Mathf.RoundToInt(1f / cBounds.z) + "m") : "未烘焙");
            if (_foldOceanCoast)
            {
                BeginSectionBody();
                float prevSurfInt = waterMat.HasProperty("_OceanSurfIntensity") ? waterMat.GetFloat("_OceanSurfIntensity") : 1.15f;
                DrawMatSliderSynced(waterMat, underMat, "_OceanSurfIntensity", "破浪强度", 0.0f, 2.0f, 1.0f, "海岸浅滩卷浪与冲滩泡沫强度");
                if (waterMat.HasProperty("_OceanSurfIntensity") && !Mathf.Approximately(prevSurfInt, waterMat.GetFloat("_OceanSurfIntensity")))
                {
                    SyncOceanWetFloat("_OceanSurfIntensity", waterMat.GetFloat("_OceanSurfIntensity"));
                    DiscoveredWaterRig sRig = GetCurrentRigSnapshot();
                    VRCWaterCoastlineBaker.SyncCoastalWetSandFromSurface(sRig != null && sRig.root != null ? sRig.root.transform : null, waterMat);
                }

                DrawMatSliderSynced(waterMat, underMat, "_OceanSurfWidth", "破浪带宽 (m)", 4.0f, 48.0f, 1.0f, "近岸破浪区离岸宽度");
                DrawMatSliderSynced(waterMat, underMat, "_OceanSurfTroughDepth", "波谷下陷", 0.0f, 0.80f, 1.0f, "破浪前波谷抽槽深度");

                float prevSwash = waterMat.HasProperty("_OceanSwashRunup") ? waterMat.GetFloat("_OceanSwashRunup") : 4.6f;
                DrawMatSliderSynced(waterMat, underMat, "_OceanSwashRunup", "冲滩上溯 (m)", 0.5f, 10.0f, 1.0f, "浪花冲上沙滩的距离，同步退潮湿沙");
                if (waterMat.HasProperty("_OceanSwashRunup") && !Mathf.Approximately(prevSwash, waterMat.GetFloat("_OceanSwashRunup")))
                {
                    SyncOceanWetFloat("_OceanSwashRunup", waterMat.GetFloat("_OceanSwashRunup"));
                    DiscoveredWaterRig swRig = GetCurrentRigSnapshot();
                    VRCWaterCoastlineBaker.SyncCoastalWetSandFromSurface(swRig != null && swRig.root != null ? swRig.root.transform : null, waterMat);
                }

                DrawMatSliderSynced(waterMat, underMat, "_OceanHorizonFadeDist", "远景消隐 (m)", 120.0f, 3600.0f, 1.0f, "远海波浪渐隐防闪烁距离");

                EditorGUILayout.Space(4);
                _autoCoastBakeSpan = EditorGUILayout.Toggle("自动匹配地形范围", _autoCoastBakeSpan);
                using (new EditorGUI.DisabledScope(_autoCoastBakeSpan))
                {
                    _coastBakeSpanMeters = EditorGUILayout.Slider("烘焙跨度 (m)", _coastBakeSpanMeters, 64.0f, 1200.0f);
                }

                GUI.enabled = !EditorApplication.isPlaying;
                if (GUILayout.Button(new GUIContent("扫描场景并烘焙海岸 SDF", "自动扫描 Terrain 与自定义 Mesh 岛屿/礁石并生成退潮湿沙"), GUILayout.Height(25)))
                {
                    DiscoveredWaterRig activeRig = GetCurrentRigSnapshot();
                    if (activeRig != null && activeRig.IsValid)
                    {
                        float waterY = activeRig.waterRenderer.transform.position.y;
                        Vector2 fallbackCenter = new Vector2(activeRig.waterRenderer.transform.position.x, activeRig.waterRenderer.transform.position.z);
                        VRCWaterCoastlineBaker.EstimateSceneCoastScanBounds(waterY, fallbackCenter, _coastBakeSpanMeters, out Vector2 scanCenter, out float autoSpan);
                        float useSpan = _autoCoastBakeSpan ? autoSpan : Mathf.Clamp(_coastBakeSpanMeters, 64.0f, 1200.0f);
                        _coastBakeSpanMeters = useSpan;
                        VRCWaterCoastlineBaker.CoastBakeResult bakeRes = VRCWaterCoastlineBaker.BakeAndBindCoastlineForRig(
                            activeRig, scanCenter, useSpan, 512, 4.4f, 1.15f, true);
                        _lastCoastBakeSummary = string.Format("中心({0:F0},{1:F0}) 跨度 {2:F0}m · 陆地 {3}px / 海域 {4}px",
                            scanCenter.x, scanCenter.y, useSpan, bakeRes.scannedLandPixels, bakeRes.scannedWaterPixels);
                    }
                }
                GUI.enabled = true;

                if (hasCoastSdf)
                {
                    EditorGUILayout.Space(3);
                    EditorGUILayout.BeginHorizontal();
                    Rect prevRect = GUILayoutUtility.GetRect(64f, 64f, GUILayout.Width(64f), GUILayout.Height(64f));
                    EditorGUI.DrawPreviewTexture(prevRect, sdfTex, null, ScaleMode.ScaleToFit);
                    EditorGUILayout.BeginVertical();
                    float spanX = 1.0f / cBounds.z;
                    float spanZ = 1.0f / cBounds.w;
                    EditorGUILayout.LabelField(string.Format("覆盖 {0:F0}m × {1:F0}m", spanX, spanZ), EditorStyles.miniBoldLabel);
                    EditorGUILayout.LabelField(string.Format("X[{0:F0}..{1:F0}] Z[{2:F0}..{3:F0}]",
                        cBounds.x, cBounds.x + spanX, cBounds.y, cBounds.y + spanZ), EditorStyles.miniLabel);
                    if (!string.IsNullOrEmpty(_lastCoastBakeSummary))
                    {
                        EditorGUILayout.LabelField(_lastCoastBakeSummary, EditorStyles.wordWrappedMiniLabel);
                    }
                    EditorGUILayout.EndVertical();
                    EditorGUILayout.EndHorizontal();
                }
                EndSectionBody();
            }
        }

        private void DrawLakeWavesPanel(Material waterMat, Material underMat)
        {
            BeginSectionBody();
            EditorGUILayout.LabelField("平面镜倒影", EditorStyles.boldLabel);
            bool planarOn = waterMat.HasProperty("_UsePlanarReflection") && waterMat.GetFloat("_UsePlanarReflection") > 0.5f;
            EditorGUI.BeginChangeCheck();
            bool nextPlanar = EditorGUILayout.Toggle(new GUIContent("启用立体平面镜", "需在水面挂载 VRCMirrorReflection 组件"), planarOn);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(waterMat, "Toggle Planar Reflection");
                waterMat.SetFloat("_UsePlanarReflection", nextPlanar ? 1f : 0f);
                if (nextPlanar) waterMat.EnableKeyword("_USE_PLANAR_REFLECTION");
                else waterMat.DisableKeyword("_USE_PLANAR_REFLECTION");
                if (_waterRenderer != null)
                {
                    VRC.SDK3.Components.VRCMirrorReflection mir = _waterRenderer.GetComponent<VRC.SDK3.Components.VRCMirrorReflection>();
                    if (mir != null) mir.enabled = nextPlanar;
                }
                EditorUtility.SetDirty(waterMat);
                SceneView.RepaintAll();
            }
            if (nextPlanar)
            {
                DrawMatSlider(waterMat, "_PlanarReflectionBlend", "倒影占比", 0.0f, 1.0f, "平面镜倒影与环境探针的混合比例");
                DrawMatSlider(waterMat, "_PlanarReflectionDistortion", "倒影晃动", 0.0f, 0.25f, "随湖波扭曲倒影的强度");
            }
            EndSectionBody();

            EditorGUILayout.Space(4);
            BeginSectionBody();
            EditorGUILayout.LabelField("湖浪与岸线", EditorStyles.boldLabel);
            DrawCommonCalmWaveSliders(waterMat, underMat);
            DrawMatSlider(waterMat, "_LakeWindGustStrength", "阵风波包", 0.0f, 1.0f, "湖面静镜区与微澜区的明暗反差");
            DrawMatSlider(waterMat, "_EdgeFadeDistance", "岸边柔化", 0.01f, 0.5f, "浅滩贴边渐隐距离 (米)");
            DrawMatSlider(waterMat, "_ShoreWaveDamping", "浅滩消浪", 0.0f, 2.0f, "近岸浅水浪高衰减距离 (米)");
            DrawMatSlider(waterMat, "_ShoreFoamIntensity", "岸边细沫", 0.0f, 2.0f);
            DrawMatSlider(waterMat, "_ShoreFoamWidth", "细沫宽度", 0.02f, 1.2f);
            DrawMatColor(waterMat, "_ShallowTintColor", "浅滩色调");
            EndSectionBody();
        }

        private void DrawPoolWavesPanel(Material waterMat, Material underMat)
        {
            BeginSectionBody();
            EditorGUILayout.LabelField("静水底浪与细纹", EditorStyles.boldLabel);
            DrawCommonCalmWaveSliders(waterMat, underMat);
            DrawMatSlider(waterMat, "_EdgeFadeDistance", "贴边柔化", 0.001f, 0.5f, "池壁贴边渐隐距离 (米)");
            EndSectionBody();
        }

        private void DrawCommonCalmWaveSliders(Material waterMat, Material underMat)
        {
            float curSwell = waterMat.HasProperty("_SwellAmplitude") ? waterMat.GetFloat("_SwellAmplitude") : 0.018f;
            EditorGUI.BeginChangeCheck();
            float nextSwell = EditorGUILayout.Slider(new GUIContent("底浪高度 (m)", "自然平缓涌浪高度，同步驱动浮力"), curSwell, 0.0f, 0.25f);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(waterMat, "Change Swell Amplitude");
                waterMat.SetFloat("_SwellAmplitude", nextSwell);
                EditorUtility.SetDirty(waterMat);
                SyncUnderFloat(underMat, "_SwellAmplitude", nextSwell);
                if (_waterZone != null)
                {
                    Undo.RecordObject(_waterZone, "Sync Swell Amplitude");
                    MutateUdonProxy(_waterZone, () => { _waterZone.swellAmplitude = nextSwell; });
                }
                SceneView.RepaintAll();
            }

            DrawMatSlider(waterMat, "_MicroRippleStrength", "毛细波强度", 0.0f, 0.6f, "细碎表面波纹的法线立体感");

            if (waterMat.HasProperty("_WaveTimeScale"))
            {
                float curTimeScale = waterMat.GetFloat("_WaveTimeScale");
                EditorGUI.BeginChangeCheck();
                float nextTimeScale = EditorGUILayout.Slider(new GUIContent("波浪流速", "全局波浪时间缩放倍率"), curTimeScale, 0.0f, 3.0f);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(waterMat, "Change Wave Time Scale");
                    waterMat.SetFloat("_WaveTimeScale", nextTimeScale);
                    EditorUtility.SetDirty(waterMat);
                    SyncUnderFloat(underMat, "_WaveTimeScale", nextTimeScale);
                    if (_waterZone != null)
                    {
                        float baseSwSpd = waterMat.HasProperty("_SwellSpeed") ? waterMat.GetFloat("_SwellSpeed") : _waterZone.swellSpeed;
                        float baseMcSpd = waterMat.HasProperty("_MicroRippleSpeed") ? waterMat.GetFloat("_MicroRippleSpeed") : _waterZone.microRippleSpeed;
                        Undo.RecordObject(_waterZone, "Sync Wave Time Scale");
                        MutateUdonProxy(_waterZone, () =>
                        {
                            if (nextTimeScale > 1e-4f)
                            {
                                _waterZone.waveTimeScale = nextTimeScale;
                                if (waterMat.HasProperty("_SwellSpeed")) _waterZone.swellSpeed = baseSwSpd;
                                if (waterMat.HasProperty("_MicroRippleSpeed")) _waterZone.microRippleSpeed = baseMcSpd;
                            }
                            else
                            {
                                _waterZone.waveTimeScale = 1.0f;
                                _waterZone.swellSpeed = 0.0f;
                                _waterZone.microRippleSpeed = 0.0f;
                            }
                        });
                    }
                    SceneView.RepaintAll();
                }
            }
        }

        // ---- SUB-TAB 2: INTERACTION, SPLASH & PLAYER BUOYANCY ----
        private void DrawSubTabInteractionAndBuoyancy(Material waterMat, Material underMat)
        {
            BeginSectionBody();
            bool ripEnabled = waterMat.HasProperty("_UseInteractiveRipples") && waterMat.GetFloat("_UseInteractiveRipples") > 0.5f;
            EditorGUI.BeginChangeCheck();
            bool nextRip = EditorGUILayout.Toggle("启用流体交互推浪", ripEnabled);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(waterMat, "Toggle Interactive Ripples");
                waterMat.SetFloat("_UseInteractiveRipples", nextRip ? 1f : 0f);
                if (nextRip) waterMat.EnableKeyword("_USE_INTERACTIVE_RIPPLES");
                else waterMat.DisableKeyword("_USE_INTERACTIVE_RIPPLES");
                EditorUtility.SetDirty(waterMat);
                if (underMat != null && underMat.HasProperty("_UseInteractiveRipples"))
                {
                    Undo.RecordObject(underMat, "Sync Underwater Interactive Ripples");
                    underMat.SetFloat("_UseInteractiveRipples", nextRip ? 1f : 0f);
                    if (nextRip) underMat.EnableKeyword("_USE_INTERACTIVE_RIPPLES");
                    else underMat.DisableKeyword("_USE_INTERACTIVE_RIPPLES");
                    EditorUtility.SetDirty(underMat);
                }
                SceneView.RepaintAll();
            }

            if (nextRip)
            {
                float curRipH = waterMat.HasProperty("_RippleVertexHeight") ? waterMat.GetFloat("_RippleVertexHeight") : 1.0f;
                EditorGUI.BeginChangeCheck();
                float nextRipH = EditorGUILayout.Slider(new GUIContent("推浪高度", "交互水波的 3D 顶点起伏倍率"), curRipH, 0.0f, 3.0f);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(waterMat, "Change Ripple Height");
                    waterMat.SetFloat("_RippleVertexHeight", nextRipH);
                    EditorUtility.SetDirty(waterMat);
                    SyncUnderFloat(underMat, "_RippleVertexHeight", nextRipH);
                    SceneView.RepaintAll();
                }

                DrawMatSliderSynced(waterMat, underMat, "_RippleNormalStrength", "波纹法线", 0.0f, 4.0f, 1.0f, "交互涟漪法线锐度");
                DrawMatSlider(waterMat, "_RippleFoamStrength", "交互白沫", 0.0f, 3.0f, "涉水与划水激起的流速拉丝白沫");
            }

            if (_fluxCtrl != null)
            {
                EditorGUILayout.Space(4);
                if (_fluxCtrl.usePoolHugoEliasMode)
                {
                    EditorGUILayout.LabelField("室内池轮廓波动模拟", EditorStyles.miniBoldLabel);
                    Material waveMat = _fluxCtrl.fluxSimMaterial;
                    if (waveMat != null)
                    {
                        DrawMatSlider(waveMat, "_WaveDamping", "水波阻尼", 0.94f, 0.996f, "越大回波传得越远越持久");
                        DrawMatSlider(waveMat, "_WaveSmoothing", "液面平滑", 0.0f, 0.05f, "液态玻璃法线平滑度");
                        DrawMatSlider(waveMat, "_SilhouetteGain", "推波增益", 0.001f, 0.020f, "人物与浮具轮廓推水幅度");
                        DrawMatSlider(waveMat, "_SilhouetteDeadzone", "防抖死区", 0.04f, 0.22f, "屏蔽静止微小抖动，防止出现同心杂纹");
                        DrawMatSlider(waveMat, "_WallReflectivity", "池壁反弹", 0.0f, 0.95f, "水波撞到池壁后的反射系数");
                    }
                }
                else
                {
                    int innerRes = (_fluxCtrl.fluxCRT != null) ? _fluxCtrl.fluxCRT.width : 1024;
                    int outerRes = (_fluxCtrl.outerFluxCRT != null) ? _fluxCtrl.outerFluxCRT.width : 512;
                    bool isDual = _fluxCtrl.enableDualLayerNested;

                    EditorGUILayout.BeginHorizontal();
                    if (DrawSelectButton("单层窗口", "单层滑动流体窗口，省显存", !isDual, 22f) && isDual)
                    {
                        Bounds b = (_waterRenderer != null) ? _waterRenderer.bounds : new Bounds(Vector3.zero, new Vector3(16f, 0.1f, 16f));
                        float spanXZ = Mathf.Max(b.size.x, b.size.z);
                        bool isSmallPool = (_waterRenderer != null && _waterZone != null && _waterZone.waterMode == 0 && spanXZ <= 20.0f);
                        float nextWin = isSmallPool ? (_fluxCtrl.lockToPoolCenter ? _fluxCtrl.windowSize : Mathf.Clamp(spanXZ + 3.0f, 6.0f, 20.0f)) : 16.0f;
                        VRCWaterRigBuilder.ConfigureFluxSimulationTier(
                            GetCurrentRigSnapshot(), false, innerRes, outerRes, nextWin, _fluxCtrl.outerWindowSize,
                            _fluxCtrl.outerToInnerCoupling, _fluxCtrl.innerBorderBlendFrac, isSmallPool);
                    }
                    if (DrawSelectButton("双层嵌套", "近场高精 + 远场大范围耦合模拟", isDual, 22f) && !isDual)
                    {
                        Bounds b = (_waterRenderer != null) ? _waterRenderer.bounds : new Bounds(Vector3.zero, new Vector3(16f, 0.1f, 10f));
                        float spanXZ = Mathf.Max(b.size.x, b.size.z);
                        bool isSmallPool = (_waterRenderer != null && _waterZone != null && _waterZone.waterMode == 0 && spanXZ <= 22.0f);
                        float nextInner = isSmallPool ? 8.5f : 10.0f;
                        float nextOuter = isSmallPool ? Mathf.Clamp(spanXZ + 4.0f, 14.0f, 24.0f) : Mathf.Max(24.0f, _fluxCtrl.outerWindowSize);
                        VRCWaterRigBuilder.ConfigureFluxSimulationTier(
                            GetCurrentRigSnapshot(), true, innerRes, outerRes, nextInner, nextOuter,
                            isSmallPool ? 0.68f : _fluxCtrl.outerToInnerCoupling, _fluxCtrl.innerBorderBlendFrac);
                    }
                    EditorGUILayout.EndHorizontal();

                    GUI.enabled = !EditorApplication.isPlaying;
                    EditorGUILayout.BeginHorizontal();
                    EditorGUILayout.LabelField("模拟分辨率", GUILayout.Width(68));
                    if (DrawSelectButton("512²", "轻量模拟贴图", innerRes <= 512, 20f) && innerRes != 512)
                    {
                        VRCWaterRigBuilder.ConfigureFluxSimulationTier(GetCurrentRigSnapshot(), isDual, 512, outerRes,
                            _fluxCtrl.windowSize, _fluxCtrl.outerWindowSize, _fluxCtrl.outerToInnerCoupling, _fluxCtrl.innerBorderBlendFrac);
                    }
                    if (DrawSelectButton("1024²", "高清尾迹模拟贴图", innerRes >= 1024, 20f) && innerRes != 1024)
                    {
                        VRCWaterRigBuilder.ConfigureFluxSimulationTier(GetCurrentRigSnapshot(), isDual, 1024, outerRes,
                            _fluxCtrl.windowSize, _fluxCtrl.outerWindowSize, _fluxCtrl.outerToInnerCoupling, _fluxCtrl.innerBorderBlendFrac);
                    }
                    EditorGUILayout.EndHorizontal();
                    GUI.enabled = true;

                    EditorGUI.BeginChangeCheck();
                    float nextWinVal = EditorGUILayout.Slider("近场窗口 (m)", _fluxCtrl.windowSize, 6.0f, 32.0f);
                    if (EditorGUI.EndChangeCheck())
                    {
                        Undo.RecordObject(_fluxCtrl, "Change Flux Window Size");
                        MutateUdonProxy(_fluxCtrl, () => { _fluxCtrl.windowSize = nextWinVal; });
                    }

                    EditorGUI.BeginChangeCheck();
                    float nextVort = EditorGUILayout.Slider("涡量约束", _fluxCtrl.vorticityStrength, 0.0f, 4.0f);
                    if (EditorGUI.EndChangeCheck())
                    {
                        Undo.RecordObject(_fluxCtrl, "Change Vorticity Strength");
                        MutateUdonProxy(_fluxCtrl, () => { _fluxCtrl.vorticityStrength = nextVort; });
                    }

                    if (isDual)
                    {
                        GUI.enabled = !EditorApplication.isPlaying;
                        EditorGUILayout.BeginHorizontal();
                        EditorGUILayout.LabelField("外圈分辨率", GUILayout.Width(68));
                        if (DrawSelectButton("256²", "轻量外圈", outerRes <= 256, 19f) && outerRes != 256)
                        {
                            VRCWaterRigBuilder.ConfigureFluxSimulationTier(GetCurrentRigSnapshot(), true, innerRes, 256,
                                _fluxCtrl.windowSize, _fluxCtrl.outerWindowSize, _fluxCtrl.outerToInnerCoupling, _fluxCtrl.innerBorderBlendFrac);
                        }
                        if (DrawSelectButton("512²", "高清外圈", outerRes >= 512, 19f) && outerRes != 512)
                        {
                            VRCWaterRigBuilder.ConfigureFluxSimulationTier(GetCurrentRigSnapshot(), true, innerRes, 512,
                                _fluxCtrl.windowSize, _fluxCtrl.outerWindowSize, _fluxCtrl.outerToInnerCoupling, _fluxCtrl.innerBorderBlendFrac);
                        }
                        EditorGUILayout.EndHorizontal();
                        GUI.enabled = true;

                        EditorGUI.BeginChangeCheck();
                        float nextOutWin = EditorGUILayout.Slider("外圈窗口 (m)", _fluxCtrl.outerWindowSize, 20.0f, 64.0f);
                        if (EditorGUI.EndChangeCheck())
                        {
                            Undo.RecordObject(_fluxCtrl, "Change Outer Window Size");
                            MutateUdonProxy(_fluxCtrl, () => { _fluxCtrl.outerWindowSize = nextOutWin; });
                        }

                        EditorGUI.BeginChangeCheck();
                        float nextCoup = EditorGUILayout.Slider("外圈注入耦合", _fluxCtrl.outerToInnerCoupling, 0.0f, 1.0f);
                        if (EditorGUI.EndChangeCheck())
                        {
                            Undo.RecordObject(_fluxCtrl, "Change Outer To Inner Coupling");
                            MutateUdonProxy(_fluxCtrl, () => { _fluxCtrl.outerToInnerCoupling = nextCoup; });
                        }

                        EditorGUI.BeginChangeCheck();
                        float nextBlend = EditorGUILayout.Slider("边界过渡比例", _fluxCtrl.innerBorderBlendFrac, 0.02f, 0.25f);
                        if (EditorGUI.EndChangeCheck())
                        {
                            Undo.RecordObject(_fluxCtrl, "Change Inner Border Blend");
                            MutateUdonProxy(_fluxCtrl, () => { _fluxCtrl.innerBorderBlendFrac = nextBlend; });
                        }
                    }

                    EditorGUILayout.Space(3);
                    EditorGUI.BeginChangeCheck();
                    float nextTerrainRefl = EditorGUILayout.Slider(new GUIContent("礁石绕流反射", "地形/礁石/台阶对水波的反射强度"), _fluxCtrl.terrainObstacleReflectivity, 0.0f, 0.85f);
                    if (EditorGUI.EndChangeCheck())
                    {
                        Undo.RecordObject(_fluxCtrl, "Change Terrain Obstacle Reflectivity");
                        MutateUdonProxy(_fluxCtrl, () => { _fluxCtrl.terrainObstacleReflectivity = nextTerrainRefl; });
                    }
                    GUI.enabled = !EditorApplication.isPlaying;
                    string ghLabel = (_fluxCtrl.groundHeightTexture != null && _fluxCtrl.groundHeightMode == 2)
                        ? "刷新海岸绕流反射 (共享 SDF)"
                        : "烘焙流体地形绕流图";
                    if (GUILayout.Button(ghLabel, GUILayout.Height(21)))
                    {
                        VRCWaterCoastlineBaker.BakeAndBindFluxGroundHeightForRig(GetCurrentRigSnapshot(), 256);
                    }
                    GUI.enabled = true;
                }

                EditorGUILayout.Space(4);
                bool splashOn = (_fluxCtrl.heroCrownEmitter != null && _fluxCtrl.heroCrownEmitter.gameObject.activeSelf)
                             || (_fluxCtrl.crystalBeadEmitter != null && _fluxCtrl.crystalBeadEmitter.gameObject.activeSelf)
                             || (_fluxCtrl.underwaterBubbleEmitter != null && _fluxCtrl.underwaterBubbleEmitter.gameObject.activeSelf);
                EditorGUI.BeginChangeCheck();
                bool nextSplash = EditorGUILayout.Toggle("入水飞溅水花与气泡", splashOn);
                if (EditorGUI.EndChangeCheck())
                {
                    SetEmitterActive(_fluxCtrl.heroCrownEmitter, nextSplash);
                    SetEmitterActive(_fluxCtrl.reboundJetEmitter, nextSplash);
                    SetEmitterActive(_fluxCtrl.surfaceFoamEmitter, nextSplash);
                    SetEmitterActive(_fluxCtrl.liquidSheetEmitter, nextSplash);
                    SetEmitterActive(_fluxCtrl.crystalBeadEmitter, nextSplash);
                    SetEmitterActive(_fluxCtrl.underwaterBubbleEmitter, nextSplash);
                }

                EditorGUI.BeginChangeCheck();
                bool nextMp = EditorGUILayout.Toggle("多人远端尾迹 (4人)", _fluxCtrl.enableMultiplayerWakes);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(_fluxCtrl, "Toggle Multiplayer Wakes");
                    MutateUdonProxy(_fluxCtrl, () => { _fluxCtrl.enableMultiplayerWakes = nextMp; });
                }

                EditorGUILayout.Space(3);
                EditorGUILayout.BeginHorizontal();
                GUI.enabled = EditorApplication.isPlaying;
                if (GUILayout.Button("测试水波", GUILayout.Height(22))) TriggerDemoSplashPlayMode();
                GUI.enabled = EditorApplication.isPlaying && _fluxCtrl.trackedProps != null && _fluxCtrl.trackedProps.Length > 0;
                if (GUILayout.Button("抛落浮具", GUILayout.Height(22))) DropTrackedPropsForTest();
                GUI.enabled = true;
                if (GUILayout.Button("清空波纹", GUILayout.Height(22))) ClearFluxBuffers();
                EditorGUILayout.EndHorizontal();
            }
            EndSectionBody();

            // Player Surface Buoyancy Card
            if (_swimCtrl != null)
            {
                bool floatOn = !_swimCtrl.disableWaveBuoyancy;
                _foldBuoyancy = DrawSectionHeader(_foldBuoyancy, "角色水面浮力", floatOn ? "已开启" : "已关闭");
                if (_foldBuoyancy)
                {
                    BeginSectionBody();
                    EditorGUI.BeginChangeCheck();
                    bool nextFloatOn = EditorGUILayout.Toggle("随浪起伏漂浮", floatOn);
                    if (EditorGUI.EndChangeCheck())
                    {
                        Undo.RecordObject(_swimCtrl, "Toggle Player Wave Buoyancy");
                        MutateUdonProxy(_swimCtrl, () => { _swimCtrl.disableWaveBuoyancy = !nextFloatOn; });
                    }

                    if (nextFloatOn)
                    {
                        bool isLegacyCfg = (_swimCtrl.buoyancyConfigVersion < 2);
                        float curClr   = isLegacyCfg ? 0.18f : Mathf.Clamp(_swimCtrl.floatHeadClearanceRatio, 0.06f, 0.40f);
                        float curExtra = isLegacyCfg ? 0.05f : Mathf.Clamp(_swimCtrl.extraHeadClearanceMeters, 0.0f, 0.45f);
                        float curSnap  = isLegacyCfg ? 0.80f : Mathf.Clamp01(_swimCtrl.waveFollowSnappiness);
                        float curStiff = isLegacyCfg ? 28.0f : Mathf.Clamp(_swimCtrl.waveBuoyancyStiffness, 6.0f, 40.0f);
                        float curDamp  = isLegacyCfg ? 10.5f : Mathf.Clamp(_swimCtrl.waveBuoyancyDamping, 2.0f, 16.0f);
                        float curOrb   = (isLegacyCfg && _swimCtrl.waveBuoyancyStiffness <= 0.5f && _swimCtrl.oceanWaveOrbitalFollow <= 1e-4f)
                            ? 0.42f : Mathf.Clamp01(_swimCtrl.oceanWaveOrbitalFollow);
                        bool curHeadGuard = !_swimCtrl.disableHeadAboveGuard;
                        bool curAllowDive = !_swimCtrl.disableVoluntaryDive;

                        int bRow1 = DrawEqualTwoColRow(
                            "柔和真实", "柔和弹簧感，允许轻微没头再浮起", false, null,
                            "实时贴浪", "默认推荐：贴合海浪起伏，不卡顿不晕", false, null, 22f);
                        if (bRow1 == 0) ApplyBuoyancyFeel(0.35f, 0.15f, 0.02f, 16.0f, 7.4f, 0.45f, false, false);
                        else if (bRow1 == 1) ApplyBuoyancyFeel(0.80f, 0.18f, 0.05f, 28.0f, 10.5f, 0.42f, false, false);

                        int bRow2 = DrawEqualTwoColRow(
                            "风暴锁头不淹没", "超级风暴巨浪下仍牢牢保持头部露水", false, null,
                            "水面专用·禁下潜", "禁止低头下潜，始终漂浮在海面", false, null, 22f);
                        if (bRow2 == 0) ApplyBuoyancyFeel(0.96f, 0.24f, 0.12f, 36.0f, 13.0f, 0.55f, false, false);
                        else if (bRow2 == 1) ApplyBuoyancyFeel(0.92f, 0.22f, 0.10f, 34.0f, 12.5f, 0.60f, false, true);

                        EditorGUILayout.Space(3);
                        EditorGUI.BeginChangeCheck();
                        bool nextHeadGuard = EditorGUILayout.Toggle("防浪峰淹没保护", curHeadGuard);
                        bool nextAllowDive = EditorGUILayout.Toggle("允许低头下潜", curAllowDive);
                        float nextSnap  = EditorGUILayout.Slider(new GUIContent("贴浪响应", "0 = 柔和弹簧，1 = 零延迟贴浪"), curSnap, 0.0f, 1.0f);
                        float nextClr   = EditorGUILayout.Slider(new GUIContent("露头比例", "按角色身高自适应的头部露水高度"), curClr, 0.06f, 0.40f);
                        float nextExtra = EditorGUILayout.Slider(new GUIContent("额外余量 (m)", "额外绝对露水安全距离，防风暴拍脸"), curExtra, 0.0f, 0.45f);
                        float nextStiff = EditorGUILayout.Slider("浮力刚度", curStiff, 6.0f, 40.0f);
                        float nextDamp  = EditorGUILayout.Slider("入水阻尼", curDamp, 2.0f, 16.0f);
                        float nextOrb   = EditorGUILayout.Slider(new GUIContent("水平随动", "海浪水平推涌对玩家的轻柔带动"), curOrb, 0.0f, 1.0f);
                        if (EditorGUI.EndChangeCheck())
                        {
                            Undo.RecordObject(_swimCtrl, "Tune Player Wave Buoyancy");
                            MutateUdonProxy(_swimCtrl, () =>
                            {
                                _swimCtrl.buoyancyConfigVersion = 2;
                                _swimCtrl.disableHeadAboveGuard = !nextHeadGuard;
                                _swimCtrl.disableVoluntaryDive = !nextAllowDive;
                                _swimCtrl.waveFollowSnappiness = nextSnap;
                                _swimCtrl.floatHeadClearanceRatio = nextClr;
                                _swimCtrl.extraHeadClearanceMeters = nextExtra;
                                _swimCtrl.waveBuoyancyStiffness = nextStiff;
                                _swimCtrl.waveBuoyancyDamping = nextDamp;
                                _swimCtrl.oceanWaveOrbitalFollow = nextOrb;
                            });
                        }
                    }
                    EndSectionBody();
                }
            }
        }

        // ---- SUB-TAB 3: UNDERWATER, LENS, WETNESS, STEAM, ACCESSORIES & AUDIO ----
        private void DrawLakeDepth(Material surface, Material volume)
        {
            if (!VRCWaterLakeDepth.Supports(surface) || IsActiveOceanRig(surface)) return;
            bool baked = surface.GetVector(VRCWaterLakeDepth.BoundsId).z > 0f;
            if (!baked && (_waterZone != null ? _waterZone.waterMode != 1 : !IsActiveLakeRig(surface))) return;
            _foldLakeDepth = DrawSectionHeader(_foldLakeDepth, "湖底独立深度");
            if (!_foldLakeDepth) return;
            BeginSectionBody();
            var map = surface.GetTexture(VRCWaterLakeDepth.Map);
            bool ready = baked && map != null;
            int mode = Mathf.Clamp(Mathf.RoundToInt(surface.GetFloat(VRCWaterLakeDepth.Mode)), 0, 2);
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            {
                int next = EditorGUILayout.Popup("深度来源", mode, new[] { "关闭湖底图", "自动（相机优先）", "湖底图优先（排查用）" });
                if (next != mode)
                {
                    Undo.RecordObject(surface, "Change Lake Depth");
                    surface.SetFloat(VRCWaterLakeDepth.Mode, next);
                    EditorUtility.SetDirty(surface);
                    if (VRCWaterLakeDepth.Supports(volume))
                    {
                        Undo.RecordObject(volume, "Change Lake Depth");
                        volume.SetFloat(VRCWaterLakeDepth.Mode, next);
                        EditorUtility.SetDirty(volume);
                    }
                    SceneView.RepaintAll();
                    mode = next;
                }
                if (!ready)
                    EditorGUILayout.HelpBox("未绑定湖底图，保持原有渲染。烘焙会扫描当前场景中的地形和不透明网格。移动湖面或修改湖底后请重新烘焙。", MessageType.Info);
                else
                {
                    using (new EditorGUI.DisabledScope(true))
                        EditorGUILayout.ObjectField("已绑定湖底图", map, typeof(Texture2D), false);
                    Vector4 expected = VRCWaterLakeDepth.Projection(_waterRenderer.bounds);
                    if (surface.GetVector(VRCWaterLakeDepth.BoundsId) != expected ||
                        (VRCWaterLakeDepth.Supports(volume) && volume.GetTexture(VRCWaterLakeDepth.Map) != map))
                        EditorGUILayout.HelpBox("湖面位置、范围或水下绑定已变化。请重新烘焙。", MessageType.Warning);
                    else
                        EditorGUILayout.HelpBox("已绑定 " + map.width + " × " + map.height + "。修改湖底后请重新烘焙。新图保存在水面材质旁，旧图不会被覆盖。", MessageType.Info);
                }
                if (mode == 2)
                    EditorGUILayout.HelpBox("优先使用静态湖底，可能忽略玩家和移动物体。测试完请切回自动。", MessageType.Warning);
                if (mode == 1 && !surface.IsKeywordEnabled("_USE_SCENE_DEPTH"))
                    EditorGUILayout.HelpBox("水面材质关闭了场景深度。请开启「使用场景深度图」以启用水面自动模式。", MessageType.Warning);
                if (mode != 0)
                {
                    if (_lakeTarget != surface)
                    {
                        _lakeTarget = surface;
                        _lakeQuality = Mathf.Clamp(Mathf.RoundToInt(surface.GetFloat(VRCWaterLakeDepth.Quality)), 0, 2);
                    }
                    _lakeQuality = EditorGUILayout.Popup("烘焙画质", _lakeQuality,
                        new[] { "标准 · 1024 / 4 MiB", "高画质 · 2048 / 16 MiB", "极致 · 4096 / 64 MiB" });
                    int size = VRCWaterLakeDepth.Resolution(_lakeQuality);
                    float span = 1f / VRCWaterLakeDepth.Projection(_waterRenderer.bounds).z;
                    EditorGUILayout.LabelField($"扫描宽度 {span:F0} 米，每格约 {span / size:F2} 米");
                    if (ready && surface.GetFloat(VRCWaterLakeDepth.SignedBed) < 0.5f)
                        EditorGUILayout.HelpBox("当前使用旧版湖底图。请重新烘焙以补全岸线两侧的高度。", MessageType.Warning);
                    else if (ready && map.width != size)
                        EditorGUILayout.HelpBox("画质将在重新烘焙后生效。", MessageType.Info);
                    if (GUILayout.Button(ready ? "重新烘焙并绑定湖底" : "烘焙并绑定湖底", GUILayout.Height(26f)))
                    {
                        try
                        {
                            EditorUtility.DisplayProgressBar("VRCWater", "正在扫描湖底并绑定材质…", 0.5f);
                            var result = VRCWaterLakeDepth.Bake(GetCurrentRigSnapshot(), _lakeQuality, out string error);
                            if (result == null) EditorUtility.DisplayDialog("湖底烘焙", error, "知道了");
                            else
                            {
                                EditorGUIUtility.PingObject(result);
                                SceneView.RepaintAll();
                            }
                        }
                        finally { EditorUtility.ClearProgressBar(); }
                    }
                }
            }
            EndSectionBody();
        }

        private void DrawSubTabUnderwaterAndEffects(Material waterMat, Material underMat)
        {
            DrawLakeDepth(waterMat, underMat);
            if (underMat != null)
            {
                _foldUnderwater = DrawSectionHeader(_foldUnderwater, "水下光学与丁达尔光束");
                if (_foldUnderwater)
                {
                    BeginSectionBody();
                    DrawMatSlider(underMat, "_FallbackUnderwaterDist", "水下备用距离 (m)", 1f, 65f, "水底深度不可用时的最大视线距离。可按场景的典型能见距离调整。");
                    DrawMatSliderSynced(underMat, waterMat, "_UnderwaterAbsorptionDensity", "水下吸收", 0.1f, 2.0f, 1.0f, "水下深度变暗速度，水面背面自动同步");
                    DrawMatSliderSynced(underMat, waterMat, "_GodRaysIntensity", "丁达尔光束", 0.0f, 1.8f, 1.0f, "水下体积光幕强度，水面背面自动同步");
                    DrawMatSliderSynced(underMat, waterMat, "_GodRaysScale", "光束尺度", 0.2f, 1.6f);
                    DrawMatSliderSynced(underMat, waterMat, "_UnderwaterDustIntensity", "水下浮尘", 0.0f, 1.6f, 1.0f, "水下 3D 悬浮微粒强度");
                    EndSectionBody();
                }

                _foldLens = DrawSectionHeader(_foldLens, "出水镜头水珠");
                if (_foldLens)
                {
                    BeginSectionBody();
                    DrawMatSlider(underMat, "_LensDropletStrength", "水珠强度", 0.0f, 1.4f);
                    DrawMatSlider(underMat, "_LensDropletSize", "水珠尺寸", 0.35f, 1.80f, "越小越细腻");
                    DrawMatSlider(underMat, "_LensFogStrength", "水雾虚化", 0.0f, 1.4f);
                    DrawMatSlider(underMat, "_LensDropletScale", "水珠密度", 4.0f, 16.0f);
                    DrawMatSlider(underMat, "_LensTrailPersistence", "滑落尾迹", 0.0f, 1.4f);

                    GUI.enabled = EditorApplication.isPlaying && _swimCtrl != null;
                    if (GUILayout.Button("触发镜头水珠测试 (Play)", GUILayout.Height(22)))
                    {
                        UdonBehaviour backing = UdonSharpEditorUtility.GetBackingUdonBehaviour(_swimCtrl);
                        if (backing != null) backing.SendCustomEvent("TriggerLensSplash");
                        else _swimCtrl.TriggerLensSplash();
                    }
                    GUI.enabled = true;
                    EndSectionBody();
                }
            }

            // Wet Band + Optional Volumetric Steam
            Material primaryWet = FindPrimaryWetMaterial();
            bool hasSteam = (_steamVolumeRenderer != null);
            if (primaryWet != null || hasSteam)
            {
                string wsTitle = (primaryWet != null && hasSteam) ? "潮湿水线与温泉蒸汽"
                               : (hasSteam ? "3D 体积蒸汽" : "周边潮湿水线");
                _foldWetAndSteam = DrawSectionHeader(_foldWetAndSteam, wsTitle);
                if (_foldWetAndSteam)
                {
                    BeginSectionBody();
                    if (primaryWet != null && primaryWet.HasProperty("_WetBandHeight"))
                    {
                        bool isOceanRig = IsActiveOceanRig(waterMat);
                        bool isLakeRig = IsActiveLakeRig(waterMat);
                        float curBand = primaryWet.GetFloat("_WetBandHeight");
                        float maxWetBand = isOceanRig ? 1.80f : (isLakeRig ? 1.20f : 0.60f);
                        EditorGUI.BeginChangeCheck();
                        float nextBand = EditorGUILayout.Slider("潮湿水线高度 (m)", curBand, 0.02f, maxWetBand);
                        if (EditorGUI.EndChangeCheck())
                        {
                            for (int i = 0; i < _sceneWetMats.Count; i++)
                            {
                                Material m = _sceneWetMats[i];
                                if (m == null) continue;
                                float bandVal = (!isLakeRig && !isOceanRig && m.name.Contains("Coping")) ? (nextBand + 0.02f) : nextBand;
                                ApplyWetBand(m, bandVal);
                            }
                            SceneView.RepaintAll();
                        }
                    }

                    if (hasSteam)
                    {
                        if (primaryWet != null) EditorGUILayout.Space(4);
                        bool steamOn = _steamVolumeRenderer.gameObject.activeSelf;
                        EditorGUI.BeginChangeCheck();
                        bool nextSteam = EditorGUILayout.Toggle("启用 3D 体积蒸汽", steamOn);
                        if (EditorGUI.EndChangeCheck()) SetSteamEnabled(nextSteam);

                        if (nextSteam && _steamVolumeRenderer.sharedMaterial != null)
                        {
                            Material steamMat = _steamVolumeRenderer.sharedMaterial;
                            DrawMatColor(steamMat, "_SteamColor", "蒸汽主色");
                            DrawMatColor(steamMat, "_SteamShadowTint", "背光阴影色");
                            DrawMatColor(steamMat, "_WaterBounceColor", "水面反光色");

                            EditorGUILayout.BeginHorizontal();
                            if (GUILayout.Button("暖白", EditorStyles.miniButtonLeft))
                                ApplySteamPalette(steamMat, new Color(0.98f, 0.97f, 0.94f, 1f), new Color(0.68f, 0.79f, 0.89f, 1f), new Color(0.48f, 0.86f, 0.82f, 1f));
                            if (GUILayout.Button("硫磺青", EditorStyles.miniButtonMid))
                                ApplySteamPalette(steamMat, new Color(0.92f, 0.98f, 0.96f, 1f), new Color(0.56f, 0.78f, 0.82f, 1f), new Color(0.42f, 0.90f, 0.84f, 1f));
                            if (GUILayout.Button("绯樱暖", EditorStyles.miniButtonMid))
                                ApplySteamPalette(steamMat, new Color(1.00f, 0.92f, 0.94f, 1f), new Color(0.78f, 0.66f, 0.76f, 1f), new Color(0.86f, 0.64f, 0.72f, 1f));
                            if (GUILayout.Button("幽蓝夜", EditorStyles.miniButtonRight))
                                ApplySteamPalette(steamMat, new Color(0.82f, 0.91f, 1.00f, 1f), new Color(0.32f, 0.46f, 0.68f, 1f), new Color(0.24f, 0.62f, 0.86f, 1f));
                            EditorGUILayout.EndHorizontal();

                            EditorGUILayout.Space(2);
                            DrawMatSlider(steamMat, "_SteamDensity", "蒸汽浓淡", 0.15f, 2.2f);
                            if (steamMat.HasProperty("_SteamHeight"))
                            {
                                float curH = steamMat.GetFloat("_SteamHeight");
                                EditorGUI.BeginChangeCheck();
                                float nextH = EditorGUILayout.Slider("升腾高度 (m)", curH, 0.8f, 3.6f);
                                if (EditorGUI.EndChangeCheck())
                                {
                                    Undo.RecordObject(steamMat, "Change Steam Height");
                                    Undo.RecordObject(_steamVolumeRenderer.transform, "Resize Steam Volume Box");
                                    steamMat.SetFloat("_SteamHeight", nextH);
                                    float waterY = steamMat.HasProperty("_WaterLevel") ? steamMat.GetFloat("_WaterLevel") : 0f;
                                    float boxH = nextH + 0.20f;
                                    Vector3 pos = _steamVolumeRenderer.transform.position;
                                    Vector3 scl = _steamVolumeRenderer.transform.localScale;
                                    _steamVolumeRenderer.transform.position = new Vector3(pos.x, waterY + boxH * 0.5f - 0.08f, pos.z);
                                    _steamVolumeRenderer.transform.localScale = new Vector3(scl.x, boxH, scl.z);
                                    EditorUtility.SetDirty(steamMat);
                                    SceneView.RepaintAll();
                                }
                            }
                            DrawMatSlider(steamMat, "_SurfaceBlanketDensity", "低空雾毯", 0.0f, 1.8f);
                            DrawMatSlider(steamMat, "_PlumeDensity", "上升汽丝", 0.0f, 1.8f);
                            DrawMatSlider(steamMat, "_MacroPatchContrast", "虚实对比", 0.0f, 1.0f);
                            DrawMatSlider(steamMat, "_RiseSpeed", "上升速度", 0.08f, 0.90f);
                            DrawMatSlider(steamMat, "_CurlStrength", "涡流卷曲", 0.0f, 1.6f);
                            DrawMatSlider(steamMat, "_BacklightScatter", "逆光光晕", 0.0f, 2.4f);
                            DrawMatSlider(steamMat, "_SelfShadowStrength", "体积阴影", 0.0f, 2.6f);
                            DrawMatSlider(steamMat, "_WakeDriftStrength", "尾迹拨散", 0.0f, 1.8f);
                        }
                    }
                    EndSectionBody();
                }
            }

            // Dry Cabin, Aquarium & Underwater Spotlight
            if (underMat != null)
            {
                _foldDryAccessories = DrawSectionHeader(_foldDryAccessories, "干船舱、观景窗与水下灯");
                if (_foldDryAccessories)
                {
                    BeginSectionBody();
                    GUI.enabled = !EditorApplication.isPlaying;
                    EditorGUILayout.BeginHorizontal();
                    if (GUILayout.Button("+ 船舱干空间", GUILayout.Height(23))) SpawnCutMask(1, "BoatDryCabin_CutMask", "M_VRCWater_BoatCutMask.mat", new Vector3(1.8f, 0.7f, 3.6f));
                    if (GUILayout.Button("+ 水下干房间", GUILayout.Height(23))) SpawnCutMask(0, "SubmergedRoom_CutMask", "M_VRCWater_RoomCutMask.mat", new Vector3(4.0f, 2.8f, 4.0f));
                    EditorGUILayout.EndHorizontal();

                    EditorGUILayout.BeginHorizontal();
                    if (GUILayout.Button("+ 玻璃观景窗", GUILayout.Height(23)))
                    {
                        DiscoveredWaterRig rig = GetCurrentRigSnapshot();
                        string matFolder = VRCWaterRigBuilder.ResolveRigMaterialFolder(rig);
                        float wy = (_waterRenderer != null) ? _waterRenderer.transform.position.y : 0f;
                        Vector3 piv = (SceneView.lastActiveSceneView != null) ? SceneView.lastActiveSceneView.pivot : Vector3.zero;
                        GameObject win = VRCWaterRigBuilder.CreateGlassAquariumSideWindow(
                            rig, matFolder + "/M_VRCWater_AquariumSide.mat",
                            rig != null && rig.root != null ? rig.root.transform : null,
                            "AquariumGlassWindow", new Vector3(piv.x, wy - 0.35f, piv.z), Quaternion.identity, new Vector3(3.0f, 1.8f, 1.0f));
                        if (win != null) Selection.activeGameObject = win;
                    }
                    if (GUILayout.Button("+ 水下聚光灯", GUILayout.Height(23)))
                    {
                        DiscoveredWaterRig rig = GetCurrentRigSnapshot();
                        string matFolder = VRCWaterRigBuilder.ResolveRigMaterialFolder(rig);
                        float wy = (_waterRenderer != null) ? _waterRenderer.transform.position.y : 0f;
                        Vector3 piv = (SceneView.lastActiveSceneView != null) ? SceneView.lastActiveSceneView.pivot : Vector3.zero;
                        GameObject sp = VRCWaterRigBuilder.CreateUnderwaterSpotlight(
                            rig, matFolder + "/M_VRCWater_UnderwaterSpotlight.mat",
                            rig != null && rig.root != null ? rig.root.transform : null,
                            "UnderwaterVolumetricSpotlight", new Vector3(piv.x, wy - 0.65f, piv.z),
                            Quaternion.Euler(22f, 0f, 0f), 7.5f, 36.0f, new Color(0.42f, 0.94f, 1.0f, 1f), 1.65f);
                        if (sp != null) Selection.activeGameObject = sp;
                    }
                    EditorGUILayout.EndHorizontal();
                    GUI.enabled = true;
                    EndSectionBody();
                }
            }

            // Spatial Water Audio
            _foldAudio = DrawSectionHeader(_foldAudio, "3D 空间水声", _spatialAudio == null ? "未挂载" : (_spatialAudio.muteAllWaterAudio ? "静音" : "就绪"));
            if (_foldAudio)
            {
                BeginSectionBody();
                if (_spatialAudio == null)
                {
                    EditorGUILayout.LabelField("默认静音，挂载后可拖入实录 WAV/OGG 音频。", EditorStyles.miniLabel);
                    GUI.enabled = !EditorApplication.isPlaying && _waterZone != null && _waterRenderer != null;
                    if (GUILayout.Button("挂载空间水声组件", GUILayout.Height(24)))
                    {
                        DiscoveredWaterRig snap = GetCurrentRigSnapshot();
                        if (snap != null && snap.root != null)
                        {
                            WaterPresetKind p = (WaterPresetKind)Mathf.Clamp(_activePresetIdx, 0, 15);
                            _spatialAudio = VRCWaterAudioLibrary.CreateOrConfigureSpatialAudioForRig(
                                snap.root.transform, _waterZone, _fluxCtrl, _swimCtrl, _oceanCtrl, p, false);
                            AutoBindSceneTargets();
                        }
                    }
                    GUI.enabled = true;
                }
                else
                {
                    EditorGUILayout.LabelField("默认留空静音，拖入实录 WAV/OGG 后自动空间化播放。", EditorStyles.miniLabel);
                    EditorGUI.BeginChangeCheck();
                    bool nextMute = EditorGUILayout.Toggle("静音全部水声", _spatialAudio.muteAllWaterAudio);
                    if (EditorGUI.EndChangeCheck())
                    {
                        Undo.RecordObject(_spatialAudio, "Toggle Water Audio Mute");
                        MutateUdonProxy(_spatialAudio, () => { _spatialAudio.muteAllWaterAudio = nextMute; });
                    }

                    DrawSpatialAudioSlider("总音量", _spatialAudio.masterVolume, 0.0f, 1.5f, v => _spatialAudio.masterVolume = v);
                    DrawSpatialAudioSlider("岸边轻拍", _spatialAudio.ambientEdgeVolume, 0.0f, 1.5f, v => _spatialAudio.ambientEdgeVolume = v);
                    if (IsActiveOceanRig(waterMat))
                    {
                        DrawSpatialAudioSlider("海岸浪声", _spatialAudio.oceanSurfVolume, 0.0f, 1.5f, v => _spatialAudio.oceanSurfVolume = v);
                    }
                    DrawSpatialAudioSlider("涉水划水", _spatialAudio.wadeSwishVolume, 0.0f, 1.5f, v => _spatialAudio.wadeSwishVolume = v);
                    DrawSpatialAudioSlider("水花音效", _spatialAudio.foleyVolume, 0.0f, 1.5f, v => _spatialAudio.foleyVolume = v);
                    DrawSpatialAudioSlider("水下环境", _spatialAudio.underwaterVolume, 0.0f, 1.5f, v => _spatialAudio.underwaterVolume = v);
                    DrawSpatialAudioSlider("可听距离 (m)", _spatialAudio.maxAudibleDistance, 6.0f, 90.0f, v => _spatialAudio.maxAudibleDistance = v);

                    GUI.enabled = !EditorApplication.isPlaying;
                    _showAudioClipSlots = EditorGUILayout.Foldout(_showAudioClipSlots, "音频槽 (WAV / OGG)", true);
                    if (_showAudioClipSlots)
                    {
                        EditorGUI.indentLevel++;
                        DrawSpatialClipSlot("岸边循环", _spatialAudio.edgeLapClip, c =>
                        {
                            _spatialAudio.edgeLapClip = c;
                            if (_spatialAudio.edgeLapSource != null) _spatialAudio.edgeLapSource.clip = c;
                        });
                        DrawSpatialClipSlot("海岸海浪", _spatialAudio.oceanSurfClip, c =>
                        {
                            _spatialAudio.oceanSurfClip = c;
                            if (_spatialAudio.surfLeftSource != null) _spatialAudio.surfLeftSource.clip = c;
                            if (_spatialAudio.surfRightSource != null) _spatialAudio.surfRightSource.clip = c;
                        });
                        DrawSpatialClipSlot("涉水划水", _spatialAudio.wadeSwishClip, c =>
                        {
                            _spatialAudio.wadeSwishClip = c;
                            if (_spatialAudio.wadeSwishSource != null) _spatialAudio.wadeSwishSource.clip = c;
                        });
                        DrawSpatialClipSlot("水下耳畔", _spatialAudio.underwaterClip, c =>
                        {
                            _spatialAudio.underwaterClip = c;
                            if (_spatialAudio.underwaterLoopSource != null) _spatialAudio.underwaterLoopSource.clip = c;
                        });
                        DrawSpatialClipSlot("左脚踏水", _spatialAudio.stepClipA, c =>
                        {
                            _spatialAudio.stepClipA = c;
                            if (_fluxCtrl != null) MutateUdonProxy(_fluxCtrl, () => { _fluxCtrl.stepClipA = c; });
                        });
                        DrawSpatialClipSlot("右脚踏水", _spatialAudio.stepClipB, c =>
                        {
                            _spatialAudio.stepClipB = c;
                            if (_fluxCtrl != null) MutateUdonProxy(_fluxCtrl, () => { _fluxCtrl.stepClipB = c; });
                        });
                        DrawSpatialClipSlot("手部拨水", _spatialAudio.handSkimClip, c =>
                        {
                            _spatialAudio.handSkimClip = c;
                            if (_fluxCtrl != null) MutateUdonProxy(_fluxCtrl, () => { _fluxCtrl.handSkimClip = c; });
                        });
                        DrawSpatialClipSlot("跳水重物", _spatialAudio.plungeClip, c =>
                        {
                            _spatialAudio.plungeClip = c;
                            _spatialAudio.propSplashClip = c;
                            if (_fluxCtrl != null) MutateUdonProxy(_fluxCtrl, () => { _fluxCtrl.plungeClip = c; _fluxCtrl.propDropClip = c; });
                        });
                        DrawSpatialClipSlot("浮出滴落", _spatialAudio.surfaceBreachClip, c => _spatialAudio.surfaceBreachClip = c);
                        EditorGUI.indentLevel--;
                    }

                    EditorGUILayout.Space(2);
                    EditorGUILayout.BeginHorizontal();
                    if (GUILayout.Button("清空全部音频槽", GUILayout.Height(21)))
                    {
                        Undo.RecordObject(_spatialAudio, "Clear Spatial Water Audio Clips");
                        if (_fluxCtrl != null) Undo.RecordObject(_fluxCtrl, "Clear Flux Water Audio Clips");
                        VRCWaterAudioLibrary.ClearAllAudioClips(_spatialAudio, _fluxCtrl);
                    }
                    if (GUILayout.Button("刷新隔音绑定", GUILayout.Height(21)))
                    {
                        DiscoveredWaterRig snap = GetCurrentRigSnapshot();
                        if (snap != null && snap.root != null)
                            VRCWaterAudioLibrary.RefreshDryCabinCutMaskBindings(snap.root.transform, _spatialAudio, _swimCtrl);
                    }
                    EditorGUILayout.EndHorizontal();
                    GUI.enabled = true;
                }
                EndSectionBody();
            }
        }

        // ---- SUB-TAB 4: DEBUG & UTILITIES ----
        private void DrawSubTabDebug(Material waterMat)
        {
            BeginSectionBody();
            EditorGUILayout.LabelField("渲染通道视图", EditorStyles.boldLabel);
            EditorGUILayout.Space(2);
            Material underMat = GetActiveUnderwaterMat();
            if (underMat != null && underMat.HasProperty("_UnderwaterDepthDebug"))
            {
                bool showDepth = underMat.GetFloat("_UnderwaterDepthDebug") > 0.5f;
                bool nextDepth = EditorGUILayout.Toggle("显示水下深度来源", showDepth);
                if (nextDepth != showDepth)
                {
                    SyncUnderFloat(underMat, "_UnderwaterDepthDebug", nextDepth ? 1f : 0f);
                    SceneView.RepaintAll();
                }
                if (nextDepth)
                    EditorGUILayout.HelpBox("潜入水中看水底。青色表示相机深度，绿色表示命中湖底图，橙色表示使用备用距离。测试后请关闭。", MessageType.Info);
            }
            int curMode = waterMat.HasProperty("_DebugView") ? Mathf.Clamp(Mathf.RoundToInt(waterMat.GetFloat("_DebugView")), 0, 7) : 0;
            int nextMode = GUILayout.SelectionGrid(curMode, DebugModeLabels, 4, GUILayout.Height(46));
            if (nextMode != curMode)
            {
                Undo.RecordObject(waterMat, "Change VRCWater Debug View");
                waterMat.SetFloat("_DebugView", nextMode);
                for (int i = 0; i < DebugModeKeywords.Length; i++)
                {
                    if (i == nextMode) waterMat.EnableKeyword(DebugModeKeywords[i]);
                    else waterMat.DisableKeyword(DebugModeKeywords[i]);
                }
                EditorUtility.SetDirty(waterMat);
                SceneView.RepaintAll();
            }
            EditorGUILayout.Space(6);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("选中水面材质", GUILayout.Height(24)))
            {
                Selection.activeObject = waterMat;
                EditorGUIUtility.PingObject(waterMat);
            }
            if (GUILayout.Button("清空流体波纹", GUILayout.Height(24))) ClearFluxBuffers();
            EditorGUILayout.EndHorizontal();
            EndSectionBody();
        }

        // =========================================================================
        // TAB 1: CREATE, CONVERT, ENCHANT & DEMOS
        // =========================================================================
        private void DrawSetupAndToolsTab()
        {
            BeginSectionBody();
            EditorGUILayout.LabelField("新建独立水体", EditorStyles.boldLabel);
            EditorGUILayout.Space(2);

            _newWaterName = EditorGUILayout.TextField("名称", _newWaterName);
            WaterPresetKind nextPreset = (WaterPresetKind)EditorGUILayout.Popup("风格预设", (int)_newPreset, PresetDropdownNames);
            if (nextPreset != _newPreset)
            {
                _newPreset = nextPreset;
                _optVolumetricSteam = (_newPreset == WaterPresetKind.IndoorOnsen);
                _optPlanarReflection = (((int)_newPreset >= 5 && (int)_newPreset <= 7) || _newPreset == WaterPresetKind.MirrorPool);
                if (VRCWaterRigBuilder.IsOceanPreset(_newPreset)) _newDepth = Mathf.Max(_newDepth, 24.0f);
                _optUnderwaterSwim = (_newPreset != WaterPresetKind.MirrorPool && _newPreset != WaterPresetKind.KoiPond);
            }

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("无垠海洋", EditorStyles.miniButtonLeft))
            {
                _newWaterName = "OpenOcean"; _newPreset = WaterPresetKind.DeepOcean;
                _newSizeX = 60.0f; _newSizeZ = 60.0f; _newDepth = 30.0f;
                _optFluidInteraction = true; _optUnderwaterSwim = true; _optVolumetricSteam = false; _optPlanarReflection = false;
            }
            if (GUILayout.Button("高山湖", EditorStyles.miniButtonMid))
            {
                _newWaterName = "AlpineLake"; _newPreset = WaterPresetKind.AlpineLake;
                _newSizeX = 40.0f; _newSizeZ = 30.0f; _newDepth = 4.5f;
                _optFluidInteraction = true; _optUnderwaterSwim = true; _optVolumetricSteam = false; _optPlanarReflection = true;
            }
            if (GUILayout.Button("泳池", EditorStyles.miniButtonMid))
            {
                _newWaterName = "SwimPool"; _newPreset = WaterPresetKind.IndoorPool;
                _newSizeX = 16.0f; _newSizeZ = 10.0f; _newDepth = 1.95f;
                _optFluidInteraction = true; _optUnderwaterSwim = true; _optVolumetricSteam = false; _optPlanarReflection = false;
            }
            if (GUILayout.Button("温泉", EditorStyles.miniButtonMid))
            {
                _newWaterName = "OnsenPool"; _newPreset = WaterPresetKind.IndoorOnsen;
                _newSizeX = 7.0f; _newSizeZ = 5.0f; _newDepth = 1.35f;
                _optFluidInteraction = true; _optUnderwaterSwim = true; _optVolumetricSteam = true; _optPlanarReflection = false;
            }
            if (GUILayout.Button("镜池", EditorStyles.miniButtonRight))
            {
                _newWaterName = "MirrorPool"; _newPreset = WaterPresetKind.MirrorPool;
                _newSizeX = 10.0f; _newSizeZ = 6.0f; _newDepth = 0.45f;
                _optFluidInteraction = false; _optUnderwaterSwim = false; _optVolumetricSteam = false; _optPlanarReflection = true;
            }
            EditorGUILayout.EndHorizontal();

            bool isNewOcean = VRCWaterRigBuilder.IsOceanPreset(_newPreset);
            if (!isNewOcean)
            {
                _newSizeX = EditorGUILayout.Slider("长度 X (m)", _newSizeX, 1.0f, 60.0f);
                _newSizeZ = EditorGUILayout.Slider("宽度 Z (m)", _newSizeZ, 1.0f, 60.0f);
            }
            else
            {
                EditorGUILayout.LabelField("海洋预设自动生成 6000m 相机随动无垠海面网格。", EditorStyles.miniLabel);
            }
            _newDepth = EditorGUILayout.Slider("水深 Y (m)", _newDepth, 0.35f, 40.0f);

            _foldCreateModules = EditorGUILayout.Foldout(_foldCreateModules, "模块与性能配置", true);
            if (_foldCreateModules)
            {
                EditorGUI.indentLevel++;
                _optFluidInteraction = EditorGUILayout.ToggleLeft("实时流体推浪与水花", _optFluidInteraction);
                _optUnderwaterSwim   = EditorGUILayout.ToggleLeft("水下视角、丁达尔光束与游泳", _optUnderwaterSwim);
                _optVolumetricSteam  = EditorGUILayout.ToggleLeft("3D 体积温泉蒸汽", _optVolumetricSteam);
                _optPlanarReflection = EditorGUILayout.ToggleLeft("VR 立体平面镜倒影 (VRCMirror)", _optPlanarReflection);
                _optSpatialAudio     = EditorGUILayout.ToggleLeft("3D 空间水声框架 (默认静音)", _optSpatialAudio);
                _optPerformanceTier  = EditorGUILayout.ToggleLeft("默认使用性能档 (256²)", _optPerformanceTier);
                if (_optFluidInteraction)
                {
                    _optUse512Flux      = EditorGUILayout.ToggleLeft("交互模拟降为 512²", _optUse512Flux);
                    _optDualLayerNested = EditorGUILayout.ToggleLeft("双层嵌套交互模拟", _optDualLayerNested);
                }
                EditorGUI.indentLevel--;
            }

            EditorGUILayout.Space(4);
            GUI.enabled = !EditorApplication.isPlaying;
            if (DrawSelectButton("在视角中心生成水体", "在 Assets/VRCWaterInstances/ 创建独立材质与资产", true, 28f))
            {
                Vector3 spawnPos = (SceneView.lastActiveSceneView != null) ? SceneView.lastActiveSceneView.pivot : Vector3.zero;
                DiscoveredWaterRig rig = VRCWaterRigBuilder.CreateStandardWaterRig(BuildCreateOptions(_newWaterName, spawnPos));
                if (rig != null)
                {
                    AutoBindSceneTargets();
                    BindRig(rig);
                    _activeTab = 0;
                }
            }
            GUI.enabled = true;
            EndSectionBody();

            EditorGUILayout.Space(4);
            BeginSectionBody();
            EditorGUILayout.LabelField("转换自定义网格", EditorStyles.boldLabel);
            GameObject sel = Selection.activeGameObject;
            MeshRenderer selMR = (sel != null) ? sel.GetComponent<MeshRenderer>() : null;
            MeshFilter selMF = (sel != null) ? sel.GetComponent<MeshFilter>() : null;
            bool canConvert = !EditorApplication.isPlaying && sel != null && selMR != null && selMF != null && selMF.sharedMesh != null;

            if (canConvert)
            {
                Bounds sb = selMR.bounds;
                EditorGUILayout.LabelField(string.Format("已选中：{0} ({1:F1}m × {2:F1}m)", sel.name, sb.size.x, sb.size.z), EditorStyles.miniLabel);
            }
            else
            {
                EditorGUILayout.LabelField("在 Hierarchy 中选中任意自定义水面网格即可转换。", EditorStyles.miniLabel);
            }
            GUI.enabled = canConvert;
            if (GUILayout.Button("将选中网格转为 VRCWater 水体", GUILayout.Height(26)))
            {
                DiscoveredWaterRig rig = VRCWaterRigBuilder.ConvertSelectedMeshToWater(sel, BuildCreateOptions(sel.name, Vector3.zero));
                if (rig != null)
                {
                    AutoBindSceneTargets();
                    BindRig(rig);
                    _activeTab = 0;
                }
            }
            GUI.enabled = true;
            EndSectionBody();

            EditorGUILayout.Space(4);
            BeginSectionBody();
            int selCount = (Selection.gameObjects != null) ? Selection.gameObjects.Length : 0;
            EditorGUILayout.LabelField("道具浮力与湿润材质 (" + selCount + " 个已选)", EditorStyles.boldLabel);
            _enchantPropDensity = EditorGUILayout.Slider(new GUIContent("道具密度", "<1000 漂浮，>1000 下沉 (kg/m³)"), _enchantPropDensity, 120f, 1800f);
            _enchantAddPickup = EditorGUILayout.ToggleLeft("附加 VRCPickup + VRCObjectSync", _enchantAddPickup);

            EditorGUILayout.BeginHorizontal();
            GUI.enabled = !EditorApplication.isPlaying && selCount > 0 && _waterZone != null;
            if (GUILayout.Button("设为漂浮道具", GUILayout.Height(25)))
            {
                int done = VRCWaterRigBuilder.EnchantSelectedPropsBuoyancy(
                    Selection.gameObjects, GetCurrentRigSnapshot(), _enchantPropDensity, _enchantAddPickup);
                EditorUtility.DisplayDialog("VRCWater", "已为 " + done + " 个物体配置浮力并接入当前水体。", "好的");
            }
            GUI.enabled = !EditorApplication.isPlaying && selCount > 0;
            if (GUILayout.Button("应用湿润水线", GUILayout.Height(25)))
            {
                float wy = (_waterRenderer != null) ? _waterRenderer.bounds.center.y : 0f;
                int done = VRCWaterRigBuilder.EnchantSelectedWetSurfaces(Selection.gameObjects, wy, GetCurrentRigSnapshot());
                EditorUtility.DisplayDialog("VRCWater", "已为 " + done + " 个材质启用动态湿润水线。", "好的");
            }
            GUI.enabled = true;
            EditorGUILayout.EndHorizontal();
            EndSectionBody();
        }

        // =========================================================================
        // TAB 2: SCENE DOCTOR & EXPORT
        // =========================================================================
        private void DrawDoctorAndExportTab()
        {
            DiscoveredWaterRig activeRig = GetCurrentRigSnapshot();
            SceneDoctorStatus doc = VRCWaterRigBuilder.EvaluateSceneDoctor(activeRig);

            BeginSectionBody();
            EditorGUILayout.LabelField("工程环境检查", EditorStyles.boldLabel);
            EditorGUILayout.Space(2);

            DrawDoctorRow("色彩空间 (Linear)", doc.isLinearColorSpace,
                doc.isLinearColorSpace ? "Linear 色彩空间正常" : "当前为 Gamma，水色和高光会偏白失真",
                "切到 Linear", () => { PlayerSettings.colorSpace = ColorSpace.Linear; });

            bool depthRequested = activeRig != null && activeRig.waterZone != null
                && activeRig.waterZone.isActiveAndEnabled && activeRig.waterZone.requestScreenDepth;
            bool depthOk = depthRequested || doc.hasRealtimeShadowDirLight || doc.mainCamDepthEnabled;
            DrawDoctorRow("场景深度图支持", depthOk,
                depthRequested ? "水域启动时会请求玩家相机深度，请在 VRChat 中检查双眼水深"
                : depthOk ? "检测到相机或阴影灯配置，客户端深度仍需实测" : "缺少深度来源，将使用材质的备用水深",
                "补齐深度", () => {
                    if (activeRig != null && activeRig.waterZone != null)
                    {
                        Undo.RecordObject(activeRig.waterZone, "Request VRChat Camera Depth");
                        activeRig.waterZone.requestScreenDepth = true;
                        VRCWaterAssetLibrary.SyncUdonProxyToBacking(activeRig.waterZone);
                    }
                    else VRCWaterRigBuilder.FixSceneDepthSupport();
                });

            DrawDoctorRow("环境反射探针", doc.hasReflectionProbe,
                doc.hasReflectionProbe ? "场景反射探针就绪" : "缺少反射探针，暗处水面反射易发黑",
                "生成并烘焙", () => { VRCWaterRigBuilder.FixAddReflectionProbe(activeRig); });

            DrawDoctorRow("UdonSharp 程序资产", doc.udonAssetsReady,
                doc.udonAssetsReady ? "6 份 UdonSharp 程序资产齐全" : "缺少配对 .asset 文件",
                "自动补齐", () => { VRCWaterAssetLibrary.EnsureUdonSharpProgramAssets(true); });

            DrawDoctorRow("水体边界与水位", doc.activeRigSynced,
                doc.activeRigSynced ? "水面、水下与区域水位已同步" : doc.activeRigSyncNote,
                "立即对齐", () => { VRCWaterRigBuilder.SyncRigBoundsFromSurface(activeRig); });

            DrawDoctorRow("VR 单通道渲染 (SPI)", doc.isStereoSPI,
                doc.isStereoSPI ? "Single Pass Instanced 已开启" : "建议在 PCVR 下启用 Single Pass Instanced",
                "切到 SPI", () => { PlayerSettings.stereoRenderingPath = StereoRenderingPath.Instancing; });
            EndSectionBody();

            EditorGUILayout.Space(4);
            BeginSectionBody();
            EditorGUILayout.LabelField("导出分享包 (.unitypackage)", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("导出纯净插件包（含全部核心着色器、UdonSharp、工坊面板与共享贴图）。", EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.Space(4);
            GUI.enabled = !EditorApplication.isPlaying;
            if (GUILayout.Button("导出 VRCWaterSystem.unitypackage", GUILayout.Height(26)))
            {
                VRCWaterRigBuilder.ExportCleanUnityPackage(false);
            }
            GUI.enabled = true;
            EndSectionBody();
        }

        private static void DrawDoctorRow(string title, bool ok, string detail, string fixLabel, System.Action onFix)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.BeginHorizontal();
            Color oldCol = GUI.color;
            GUI.color = ok ? ColPlayDot : ColWarnDot;
            GUILayout.Label(ok ? "●" : "▲", EditorStyles.boldLabel, GUILayout.Width(14));
            GUI.color = oldCol;
            EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
            if (!ok && onFix != null && !EditorApplication.isPlaying)
            {
                if (GUILayout.Button(fixLabel, EditorStyles.miniButton, GUILayout.Width(82))) onFix();
            }
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.LabelField("   " + detail, EditorStyles.miniLabel);
            EditorGUILayout.EndVertical();
        }

        // =========================================================================
        // SHARED ACTIONS & LOGIC
        // =========================================================================
        private WaterRigCreateOptions BuildCreateOptions(string name, Vector3 pos)
        {
            return new WaterRigCreateOptions
            {
                waterName = name,
                preset = _newPreset,
                worldPosition = pos,
                sizeX = _newSizeX,
                sizeZ = _newSizeZ,
                waterDepth = _newDepth,
                enableFluidInteraction = _optFluidInteraction,
                enableUnderwaterAndSwim = _optUnderwaterSwim,
                enableVolumetricSteam = _optVolumetricSteam,
                enablePlanarReflection = _optPlanarReflection,
                usePerformanceTier = _optPerformanceTier,
                use512FluxResolution = _optUse512Flux,
                enableDualLayerNested = _optDualLayerNested,
                disableSpatialAudio = !_optSpatialAudio
            };
        }

        private void ApplyPresetIndex(int index)
        {
            _activePresetIdx = index;
            _editOceanH0Built = false;
            DiscoveredWaterRig rig = GetCurrentRigSnapshot();
            VRCWaterRigBuilder.ApplyPresetToRig(rig, (WaterPresetKind)index);
            if (rig != null && rig.oceanController != null && _oceanCtrl == null) _oceanCtrl = rig.oceanController;
            if (rig != null && rig.steamRenderer != null && !rig.steamRenderer.gameObject.activeSelf) ClearSteamEditorTimeOverride();
            SceneView.RepaintAll();
        }

        private void TrySyncOceanWindFromCloudSky(Material waterMat, Material underMat)
        {
            Material sky = RenderSettings.skybox;
            if (sky == null || !sky.HasProperty("_Wind"))
            {
                _lastCloudSkySyncNote = "未检测到 CloudSky 天空材质，海面独立运行。";
                return;
            }

            Vector4 w = sky.GetVector("_Wind");
            Vector2 dirXZ = new Vector2(w.x, w.y);
            float windAngleDeg = (dirXZ.sqrMagnitude > 1e-5f)
                ? Mathf.Repeat(Mathf.Atan2(dirXZ.y, dirXZ.x) * Mathf.Rad2Deg, 360.0f)
                : (waterMat.HasProperty("_OceanWindDirection") ? waterMat.GetFloat("_OceanWindDirection") : 222.0f);

            float cloudWindMps = Mathf.Clamp(Mathf.Abs(w.z), 2.0f, 40.0f);
            float cloudCov = sky.HasProperty("_CloudCoverage") ? Mathf.Clamp(sky.GetFloat("_CloudCoverage"), 0.0f, 10.0f) : 3.5f;
            float seaWindMps = Mathf.Clamp(cloudWindMps * 0.55f + cloudCov * 0.65f, 5.0f, 22.0f);

            int targetBeaufort = 2;
            if (seaWindMps >= 19.5f) targetBeaufort = 7;
            else if (seaWindMps >= 16.0f) targetBeaufort = 6;
            else if (seaWindMps >= 12.5f) targetBeaufort = 5;
            else if (seaWindMps >= 9.5f) targetBeaufort = 4;
            else if (seaWindMps >= 6.8f) targetBeaufort = 3;

            if (_oceanCtrl != null)
            {
                ApplyBeaufortToActiveOcean(targetBeaufort, waterMat, underMat);
                Undo.RecordObject(_oceanCtrl, "Sync OceanFFT Wind From CloudSky");
                CancelActiveOceanMorphIfPlaying();
                MutateUdonProxy(_oceanCtrl, () =>
                {
                    _oceanCtrl.windAngle = windAngleDeg;
                    _oceanCtrl.windSpeed = seaWindMps;
                    _oceanCtrl.beaufortScale = targetBeaufort;
                });
                _editOceanH0Built = false;
            }

            Undo.RecordObject(waterMat, "Sync Ocean Wind From CloudSky");
            if (waterMat.HasProperty("_OceanWindDirection")) waterMat.SetFloat("_OceanWindDirection", windAngleDeg);
            float rad = windAngleDeg * Mathf.Deg2Rad;
            if (waterMat.HasProperty("_MicroRippleDirection"))
                waterMat.SetVector("_MicroRippleDirection", new Vector4(Mathf.Cos(rad), Mathf.Sin(rad), 0f, 0f));
            EditorUtility.SetDirty(waterMat);
            SyncUnderFloat(underMat, "_OceanWindDirection", windAngleDeg);
            SyncOceanWetFloat("_OceanWetWindDirection", windAngleDeg);
            DiscoveredWaterRig skyRig = GetCurrentRigSnapshot();
            VRCWaterCoastlineBaker.SyncCoastalWetSandFromSurface(skyRig != null && skyRig.root != null ? skyRig.root.transform : null, waterMat);

            if (_waterZone != null)
            {
                Undo.RecordObject(_waterZone, "Sync WaterZone Wind From CloudSky");
                MutateUdonProxy(_waterZone, () => { _waterZone.oceanWindDirection = windAngleDeg; });
            }

            _lastCloudSkySyncNote = string.Format("已同步：风向 {0:F0}° / 风速 {1:F1} m/s（蒲福 {2} 级）", windAngleDeg, seaWindMps, targetBeaufort);
            SceneView.RepaintAll();
        }

        private void DrawOceanLayersAndSharpnessControls(Material waterMat, Material underMat)
        {
            if (waterMat == null) return;
            float rawLayers = waterMat.HasProperty("_OceanWaveLayers") ? waterMat.GetFloat("_OceanWaveLayers") : 12.0f;
            int curLayers = (rawLayers >= 1.5f) ? Mathf.Clamp(Mathf.RoundToInt(rawLayers), 2, 16) : 12;
            EditorGUI.BeginChangeCheck();
            int nextLayers = EditorGUILayout.IntSlider(new GUIContent("海浪层数", "2~16 层多向叠加涌浪，同时驱动多人浮力"), curLayers, 2, 16);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(waterMat, "Change Ocean Wave Layers");
                if (waterMat.HasProperty("_OceanWaveLayers")) waterMat.SetFloat("_OceanWaveLayers", nextLayers);
                EditorUtility.SetDirty(waterMat);
                SyncUnderFloat(underMat, "_OceanWaveLayers", nextLayers);
                if (_waterZone != null)
                {
                    Undo.RecordObject(_waterZone, "Sync Ocean Wave Layers");
                    MutateUdonProxy(_waterZone, () => { _waterZone.oceanWaveLayers = nextLayers; });
                }
                SceneView.RepaintAll();
            }

            float curSharp = waterMat.HasProperty("_OceanCrestSharpness") ? waterMat.GetFloat("_OceanCrestSharpness") : 0.58f;
            EditorGUI.BeginChangeCheck();
            float nextSharp = EditorGUILayout.Slider(new GUIContent("浪尖锐度", "0 = 平缓柔涌，1 = 风暴刀锋尖峰"), curSharp, 0.0f, 1.0f);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(waterMat, "Change Ocean Crest Sharpness");
                if (waterMat.HasProperty("_OceanCrestSharpness")) waterMat.SetFloat("_OceanCrestSharpness", nextSharp);
                EditorUtility.SetDirty(waterMat);
                SyncUnderFloat(underMat, "_OceanCrestSharpness", nextSharp);
                CancelActiveOceanMorphIfPlaying();
                if (_waterZone != null)
                {
                    Undo.RecordObject(_waterZone, "Sync Ocean Crest Sharpness");
                    MutateUdonProxy(_waterZone, () =>
                    {
                        if (_waterZone.oceanWaveLayers < 2) _waterZone.oceanWaveLayers = curLayers;
                        _waterZone.oceanCrestSharpness = nextSharp;
                    });
                }
                SceneView.RepaintAll();
            }
        }

        private void ApplySeaStatePresetToActiveOcean(int presetIndex, Material waterMat, Material underMat)
        {
            int idx = Mathf.Clamp(presetIndex, 0, 7);
            _activeWavePresetIdx = idx;

            if (_oceanCtrl != null && EditorApplication.isPlaying)
            {
                _oceanCtrl.seaStatePresetIndex = idx;
                UdonBehaviour backing = UdonSharpEditorUtility.GetBackingUdonBehaviour(_oceanCtrl);
                if (backing != null) backing.SendCustomEvent(OceanWavePresetEvents[idx]);
                else _oceanCtrl.ApplySeaStatePreset(idx, 3.0f);
                return;
            }

            if (waterMat != null)
            {
                Undo.RecordObject(waterMat, "Apply Ocean Wave Preset " + idx);
                VRCWaterSurfaceGUI.ApplyOceanWavePreset(waterMat, idx);
                EditorUtility.SetDirty(waterMat);

                if (underMat != null)
                {
                    Undo.RecordObject(underMat, "Sync Underwater Wave Preset");
                    SyncUnderFloat(underMat, "_OceanFFTBlend", waterMat.GetFloat("_OceanFFTBlend"));
                    SyncUnderFloat(underMat, "_OceanSwellAmplitude", waterMat.GetFloat("_OceanSwellAmplitude"));
                    SyncUnderFloat(underMat, "_OceanSwellLength", waterMat.GetFloat("_OceanSwellLength"));
                    SyncUnderFloat(underMat, "_OceanSwellSteepness", waterMat.GetFloat("_OceanSwellSteepness"));
                    SyncUnderFloat(underMat, "_OceanSwellSpeed", waterMat.GetFloat("_OceanSwellSpeed"));
                    if (waterMat.HasProperty("_OceanCrestSharpness")) SyncUnderFloat(underMat, "_OceanCrestSharpness", waterMat.GetFloat("_OceanCrestSharpness"));
                    SyncUnderFloat(underMat, "_OceanSurfIntensity", waterMat.GetFloat("_OceanSurfIntensity"));
                    SyncUnderFloat(underMat, "_OceanSurfTroughDepth", waterMat.GetFloat("_OceanSurfTroughDepth"));
                    SyncUnderFloat(underMat, "_OceanSwashRunup", waterMat.GetFloat("_OceanSwashRunup"));
                }

                SyncOceanWetFloat("_OceanWetSwellAmplitude", waterMat.GetFloat("_OceanSwellAmplitude"));
                SyncOceanWetFloat("_OceanWetSwellLength", waterMat.GetFloat("_OceanSwellLength"));
                SyncOceanWetFloat("_OceanWetSwellSpeed", waterMat.GetFloat("_OceanSwellSpeed"));
                if (waterMat.HasProperty("_OceanSurfIntensity")) SyncOceanWetFloat("_OceanSurfIntensity", waterMat.GetFloat("_OceanSurfIntensity"));
                if (waterMat.HasProperty("_OceanSwashRunup")) SyncOceanWetFloat("_OceanSwashRunup", waterMat.GetFloat("_OceanSwashRunup"));
                DiscoveredWaterRig ssRig = GetCurrentRigSnapshot();
                VRCWaterCoastlineBaker.SyncCoastalWetSandFromSurface(ssRig != null && ssRig.root != null ? ssRig.root.transform : null, waterMat);

                if (_waterZone != null)
                {
                    Undo.RecordObject(_waterZone, "Sync WaterZone Wave Preset");
                    MutateUdonProxy(_waterZone, () =>
                    {
                        if (_waterZone.oceanWaveLayers < 2)
                        {
                            float wl = waterMat.HasProperty("_OceanWaveLayers") ? waterMat.GetFloat("_OceanWaveLayers") : 12.0f;
                            _waterZone.oceanWaveLayers = (wl >= 1.5f) ? Mathf.Clamp(Mathf.RoundToInt(wl), 2, 16) : 12;
                        }
                        _waterZone.oceanSwellAmplitude = waterMat.GetFloat("_OceanSwellAmplitude");
                        _waterZone.oceanSwellLength = waterMat.GetFloat("_OceanSwellLength");
                        _waterZone.oceanSwellSteepness = waterMat.GetFloat("_OceanSwellSteepness");
                        _waterZone.oceanSwellSpeed = waterMat.GetFloat("_OceanSwellSpeed");
                        if (waterMat.HasProperty("_OceanCrestSharpness")) _waterZone.oceanCrestSharpness = waterMat.GetFloat("_OceanCrestSharpness");
                    });
                }
            }

            if (_oceanCtrl != null)
            {
                Undo.RecordObject(_oceanCtrl, "Apply Ocean FFT Sea State " + idx);
                if (_oceanCtrl.oceanSurfaceMaterial == null && waterMat != null) _oceanCtrl.oceanSurfaceMaterial = waterMat;
                if (_oceanCtrl.oceanUnderwaterMaterial == null && underMat != null) _oceanCtrl.oceanUnderwaterMaterial = underMat;
                if (_oceanCtrl.waterZone == null && _waterZone != null) _oceanCtrl.waterZone = _waterZone;
                _oceanCtrl.ApplySeaStatePreset(idx, 0.0f);
                VRCWaterAssetLibrary.SyncUdonProxyToBacking(_oceanCtrl);
                _editOceanH0Built = false;
                if (_waterZone != null) VRCWaterAssetLibrary.SyncUdonProxyToBacking(_waterZone);
                VRCWaterAssetLibrary.WarmupOceanFFTPreview(_oceanCtrl, 6);
                InvalidateEditOceanPreview();
            }
            SceneView.RepaintAll();
        }

        private void ApplyBeaufortToActiveOcean(int level, Material waterMat, Material underMat)
        {
            if (_oceanCtrl == null) return;
            int b = Mathf.Clamp(level, 0, 10);
            if (EditorApplication.isPlaying)
            {
                _oceanCtrl.beaufortScale = b;
                UdonBehaviour backing = UdonSharpEditorUtility.GetBackingUdonBehaviour(_oceanCtrl);
                if (backing != null) backing.SendCustomEvent("SetBeaufort" + b);
                else _oceanCtrl.ApplyBeaufortScale(b, 4.0f);
                return;
            }

            if (waterMat != null) Undo.RecordObject(waterMat, "Sync Beaufort Swell to Surface");
            if (underMat != null) Undo.RecordObject(underMat, "Sync Beaufort Swell to Underwater");
            Undo.RecordObject(_oceanCtrl, "Apply Beaufort Scale " + b);
            if (_oceanCtrl.oceanSurfaceMaterial == null && waterMat != null) _oceanCtrl.oceanSurfaceMaterial = waterMat;
            if (_oceanCtrl.oceanUnderwaterMaterial == null && underMat != null) _oceanCtrl.oceanUnderwaterMaterial = underMat;
            if (_oceanCtrl.waterZone == null && _waterZone != null) _oceanCtrl.waterZone = _waterZone;
            _oceanCtrl.ApplyBeaufortScale(b, 0.0f);
            VRCWaterAssetLibrary.SyncUdonProxyToBacking(_oceanCtrl);
            _editOceanH0Built = false;

            if (waterMat != null)
            {
                EditorUtility.SetDirty(waterMat);
                if (waterMat.HasProperty("_OceanSwellAmplitude")) SyncOceanWetFloat("_OceanWetSwellAmplitude", waterMat.GetFloat("_OceanSwellAmplitude"));
                if (waterMat.HasProperty("_OceanSwellLength")) SyncOceanWetFloat("_OceanWetSwellLength", waterMat.GetFloat("_OceanSwellLength"));
                if (waterMat.HasProperty("_OceanSwellSpeed")) SyncOceanWetFloat("_OceanWetSwellSpeed", waterMat.GetFloat("_OceanSwellSpeed"));
                if (waterMat.HasProperty("_OceanSurfIntensity")) SyncOceanWetFloat("_OceanSurfIntensity", waterMat.GetFloat("_OceanSurfIntensity"));
                if (waterMat.HasProperty("_OceanSwashRunup")) SyncOceanWetFloat("_OceanSwashRunup", waterMat.GetFloat("_OceanSwashRunup"));
                DiscoveredWaterRig bRig = GetCurrentRigSnapshot();
                VRCWaterCoastlineBaker.SyncCoastalWetSandFromSurface(bRig != null && bRig.root != null ? bRig.root.transform : null, waterMat);
            }
            if (underMat != null) EditorUtility.SetDirty(underMat);
            if (_waterZone != null) VRCWaterAssetLibrary.SyncUdonProxyToBacking(_waterZone);
            VRCWaterAssetLibrary.WarmupOceanFFTPreview(_oceanCtrl, 6);
            InvalidateEditOceanPreview();
            SceneView.RepaintAll();
        }

        private void ApplyBuoyancyFeel(float snap, float clr, float extra, float stiff, float damp, float orb, bool disableGuard, bool disableDive)
        {
            if (_swimCtrl == null) return;
            Undo.RecordObject(_swimCtrl, "Apply Player Buoyancy Feel");
            MutateUdonProxy(_swimCtrl, () =>
            {
                _swimCtrl.buoyancyConfigVersion = 2;
                _swimCtrl.waveFollowSnappiness = snap;
                _swimCtrl.floatHeadClearanceRatio = clr;
                _swimCtrl.extraHeadClearanceMeters = extra;
                _swimCtrl.waveBuoyancyStiffness = stiff;
                _swimCtrl.waveBuoyancyDamping = damp;
                _swimCtrl.oceanWaveOrbitalFollow = orb;
                _swimCtrl.disableHeadAboveGuard = disableGuard;
                _swimCtrl.disableVoluntaryDive = disableDive;
            });
        }

        private void SpawnCutMask(int mode, string goName, string matFile, Vector3 scale)
        {
            DiscoveredWaterRig rig = GetCurrentRigSnapshot();
            string matFolder = VRCWaterRigBuilder.ResolveRigMaterialFolder(rig);
            bool useSelParent = (mode == 1 && Selection.activeTransform != null && Selection.activeTransform != _waterRenderer?.transform);
            Transform parent = useSelParent ? Selection.activeTransform : (rig != null && rig.root != null ? rig.root.transform : null);
            Vector3 worldPivot = (SceneView.lastActiveSceneView != null) ? SceneView.lastActiveSceneView.pivot : (mode == 0 ? new Vector3(0f, -2.0f, 0f) : Vector3.zero);
            Vector3 localPos = useSelParent ? new Vector3(0f, 0.35f, 0f) : ((parent != null) ? parent.InverseTransformPoint(worldPivot) : worldPivot);
            GameObject cm = VRCWaterRigBuilder.CreateDryCabinCutMaskVolume(parent, matFolder + "/" + matFile, goName, mode, localPos, scale);
            if (cm != null) Selection.activeGameObject = cm;
        }

        private Material FindPrimaryWetMaterial()
        {
            Material primary = null;
            for (int i = 0; i < _sceneWetMats.Count; i++)
            {
                Material m = _sceneWetMats[i];
                if (m == null) continue;
                if (primary == null) primary = m;
                if (!m.name.Contains("Coping")) return m;
            }
            return primary;
        }

        private void ClearFluxBuffers()
        {
            if (_fluxCtrl == null) return;
            bool cleared = false;
            if (_fluxCtrl.fluxCRT != null) { _fluxCtrl.fluxCRT.Initialize(); cleared = true; }
            if (_fluxCtrl.outerFluxCRT != null) { _fluxCtrl.outerFluxCRT.Initialize(); cleared = true; }
            if (cleared) SceneView.RepaintAll();
        }

        private void DropTrackedPropsForTest()
        {
            if (_fluxCtrl == null || _fluxCtrl.trackedProps == null) return;
            Vector3 center = (_waterRenderer != null) ? _waterRenderer.bounds.center : Vector3.zero;
            for (int i = 0; i < _fluxCtrl.trackedProps.Length; i++)
            {
                Rigidbody rb = _fluxCtrl.trackedProps[i];
                if (rb == null) continue;
                rb.velocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
                rb.position = center + new Vector3((i - 1) * 2.2f, 1.35f, 0f);
                rb.rotation = Quaternion.identity;
            }
        }

        private static void SetEmitterActive(ParticleSystem ps, bool active)
        {
            if (ps == null) return;
            Undo.RecordObject(ps.gameObject, "Toggle Splash Emitter");
            ps.gameObject.SetActive(active);
            EditorUtility.SetDirty(ps.gameObject);
        }

        private void SetSteamEnabled(bool enabled)
        {
            if (_steamVolumeRenderer == null) return;
            Undo.RecordObject(_steamVolumeRenderer.gameObject, "Toggle 3D Volumetric Steam");
            _steamVolumeRenderer.gameObject.SetActive(enabled);
            if (!enabled) ClearSteamEditorTimeOverride();
            EditorUtility.SetDirty(_steamVolumeRenderer.gameObject);
            SceneView.RepaintAll();
        }

        // ---- Material & Udon proxy helpers ----
        private static void MutateUdonProxy(UdonSharpBehaviour proxy, System.Action mutate)
        {
            VRCWaterAssetLibrary.MutateUdonProxySafe(proxy, mutate);
        }

        private void DrawSpatialAudioSlider(string label, float currentVal, float minVal, float maxVal, System.Action<float> setter)
        {
            EditorGUI.BeginChangeCheck();
            float nextVal = EditorGUILayout.Slider(label, currentVal, minVal, maxVal);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(_spatialAudio, "Adjust Spatial Water Audio");
                MutateUdonProxy(_spatialAudio, () => setter(nextVal));
            }
        }

        private void DrawSpatialClipSlot(string label, AudioClip currentClip, System.Action<AudioClip> setter)
        {
            AudioClip nextClip = (AudioClip)EditorGUILayout.ObjectField(label, currentClip, typeof(AudioClip), false);
            if (nextClip != currentClip)
            {
                Undo.RecordObject(_spatialAudio, "Assign Custom Water AudioClip");
                if (_fluxCtrl != null) Undo.RecordObject(_fluxCtrl, "Assign Custom Water AudioClip");
                MutateUdonProxy(_spatialAudio, () => setter(nextClip));
            }
        }

        private static void ApplyWetBand(Material mat, float val)
        {
            if (mat != null && mat.HasProperty("_WetBandHeight"))
            {
                Undo.RecordObject(mat, "Change Wet Band");
                mat.SetFloat("_WetBandHeight", val);
                EditorUtility.SetDirty(mat);
            }
        }

        private static void DrawMatColor(Material mat, string prop, string label, bool hdr = false, string tooltip = null)
        {
            if (mat == null || !mat.HasProperty(prop)) return;
            Color cur = mat.GetColor(prop);
            EditorGUI.BeginChangeCheck();
            Color next = EditorGUILayout.ColorField(new GUIContent(label, tooltip), cur, true, false, hdr);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(mat, "Adjust " + prop);
                mat.SetColor(prop, next);
                EditorUtility.SetDirty(mat);
                SceneView.RepaintAll();
            }
        }

        private static void ApplySteamPalette(Material mat, Color mainCol, Color shadowCol, Color bounceCol)
        {
            if (mat == null) return;
            Undo.RecordObject(mat, "Apply Steam Color Palette");
            if (mat.HasProperty("_SteamColor")) mat.SetColor("_SteamColor", mainCol);
            if (mat.HasProperty("_SteamShadowTint")) mat.SetColor("_SteamShadowTint", shadowCol);
            if (mat.HasProperty("_WaterBounceColor")) mat.SetColor("_WaterBounceColor", bounceCol);
            EditorUtility.SetDirty(mat);
            SceneView.RepaintAll();
        }

        private static void SyncUnderFloat(Material underMat, string prop, float val)
        {
            if (underMat != null && underMat.HasProperty(prop))
            {
                Undo.RecordObject(underMat, "Sync Underwater " + prop);
                underMat.SetFloat(prop, val);
                EditorUtility.SetDirty(underMat);
            }
        }

        private void SyncOceanWetFloat(string prop, float val)
        {
            for (int i = 0; i < _sceneWetMats.Count; i++)
            {
                Material m = _sceneWetMats[i];
                if (m != null && m.HasProperty(prop))
                {
                    Undo.RecordObject(m, "Sync Ocean Wet " + prop);
                    m.SetFloat(prop, val);
                    EditorUtility.SetDirty(m);
                }
            }
        }

        private static void DrawMatSliderSynced(Material mat, Material underMat, string prop, string label, float minVal, float maxVal, float underScale = 1.0f, string tooltip = null)
        {
            if (mat == null || !mat.HasProperty(prop)) return;
            float cur = mat.GetFloat(prop);
            EditorGUI.BeginChangeCheck();
            float next = string.IsNullOrEmpty(tooltip)
                ? EditorGUILayout.Slider(label, cur, minVal, maxVal)
                : EditorGUILayout.Slider(new GUIContent(label, tooltip), cur, minVal, maxVal);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(mat, "Adjust " + prop);
                mat.SetFloat(prop, next);
                EditorUtility.SetDirty(mat);
                SyncUnderFloat(underMat, prop, next * underScale);
                SceneView.RepaintAll();
            }
        }

        private static void DrawMatSlider(Material mat, string prop, string label, float minVal, float maxVal, string tooltip = null)
        {
            if (mat == null || !mat.HasProperty(prop)) return;
            float cur = mat.GetFloat(prop);
            EditorGUI.BeginChangeCheck();
            float next = string.IsNullOrEmpty(tooltip)
                ? EditorGUILayout.Slider(label, cur, minVal, maxVal)
                : EditorGUILayout.Slider(new GUIContent(label, tooltip), cur, minVal, maxVal);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(mat, "Adjust " + prop);
                mat.SetFloat(prop, next);
                EditorUtility.SetDirty(mat);
                SceneView.RepaintAll();
            }
        }
    }
}
