using UnityEditor;
using UnityEngine;

namespace VRCWater.Editor
{
    public class VRCWaterSurfaceGUI : ShaderGUI
    {
        private const string DetailNormalKeyword = "_" + "USE_DETAIL_NORMAL_MAP";
        private const string OceanModeKeyword = "_" + "USE_OCEAN_MODE";
        private const string PlanarReflectionKeyword = "_" + "USE_PLANAR_REFLECTION";

        private bool _foldPresets = false;
        private int _presetTab = 0;
        private static readonly string[] PresetTabs = new string[] { "海洋", "湖泊", "室内池" };

        private bool _foldOptics = true;
        private bool _foldCaustics = false;
        private bool _foldRefraction = false;
        private bool _foldReflection = false;
        private bool _foldRipples = false;
        private bool _foldInteraction = false;
        private bool _foldLake = false;
        private bool _foldOcean = true;
        private bool _foldUnderwater = false;
        private bool _foldDebug = false;
        private bool _foldDefaultsInit = false;

        public override void OnGUI(MaterialEditor materialEditor, MaterialProperty[] props)
        {
            Material mat = materialEditor.target as Material;
            bool isOceanMat = (mat != null && mat.HasProperty("_UseOceanMode") && mat.GetFloat("_UseOceanMode") > 0.5f);
            bool isLakeMat = !isOceanMat && (mat != null && mat.HasProperty("_UsePlanarReflection") && mat.GetFloat("_UsePlanarReflection") > 0.5f);

            if (!_foldDefaultsInit)
            {
                _foldDefaultsInit = true;
                _foldOcean = isOceanMat;
                _foldLake = isLakeMat;
                _foldRipples = !isOceanMat;
                _presetTab = isOceanMat ? 0 : (isLakeMat ? 1 : 2);
            }

            DrawHeader(mat);

            _foldPresets = DrawFoldout(_foldPresets, "快速预设");
            if (_foldPresets)
            {
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                DrawQuickPresets(materialEditor, mat);
                EditorGUILayout.EndVertical();
            }

            // Quality & Core Optics
            _foldOptics = DrawFoldout(_foldOptics, "水色与光学");
            if (_foldOptics)
            {
                EditorGUI.indentLevel++;
                DrawProp(materialEditor, props, "_QualityTier", "画质分级", "0 = 性能档，1 = 高清档");
                DrawProp(materialEditor, props, "_UseSceneDepth", "使用场景深度图", "水域可在启动时请求玩家相机深度。关闭后使用备用水深。");
                DrawProp(materialEditor, props, "_AbsorptionColor", "透射水色", "纯水 1 米透射光谱（红快、绿中、蓝慢）");
                DrawProp(materialEditor, props, "_AbsorptionDensity", "水体吸收", "越低越清澈，越高越深沉");
                DrawProp(materialEditor, props, "_ScatterColor", "体散射色", "水体内部浑浊散射颜色");
                DrawProp(materialEditor, props, "_ScatterIntensity", "散射强度");
                DrawProp(materialEditor, props, "_SubsurfaceColor", "逆光透光色", "浪尖背光时的次表面散射颜色");
                DrawProp(materialEditor, props, "_SubsurfaceIntensity", "逆光透光强度");
                DrawProp(materialEditor, props, "_ToneConvergence", "高光收敛", "Linear 空间高光柔和收敛，防过曝发白");
                DrawProp(materialEditor, props, "_EdgeFadeDistance", "贴边柔化 (m)", "水面与岸边/池壁接触处的软过渡宽度");
                DrawProp(materialEditor, props, "_FallbackDepth", "备用水深 (m)", "关闭场景深度或读数不可用时的默认水深");
                if (!isOceanMat) DrawProp(materialEditor, props, "_NearFallbackDepth", "近处备用水深上限 (m)", "仅在非海洋水体自动深度失效时生效。设为 0 取消上限。");
                DrawProp(materialEditor, props, "_MaxDepthClamp", "最大光学深度 (m)");
                EditorGUI.indentLevel--;
            }

            // Ocean (shown prominently when Ocean mode is active)
            _foldOcean = DrawFoldout(_foldOcean, "海洋与海岸");
            if (_foldOcean)
            {
                EditorGUI.indentLevel++;
                DrawProp(materialEditor, props, "_UseOceanMode", "启用海洋模式", "启用 3 级联实时 FFT、16 层与浮力联动的涌浪与海岸破浪");
                if (mat != null && mat.GetFloat("_UseOceanMode") > 0.5f)
                {
                    DrawProp(materialEditor, props, "_OceanWaveLayers", "海浪层数", "2~16 层多向涌浪，同步驱动多人浮力");
                    DrawProp(materialEditor, props, "_OceanCrestSharpness", "浪尖锐度", "0 = 平缓柔涌，1 = 风暴刀锋尖峰");
                    DrawProp(materialEditor, props, "_OceanWindDirection", "主风向 (度)");
                    DrawProp(materialEditor, props, "_OceanSwellAmplitude", "涌浪高度 (m)", "驱动船只与角色浮力的主涌浪幅值");
                    DrawProp(materialEditor, props, "_OceanSwellLength", "涌浪波长 (m)");
                    DrawProp(materialEditor, props, "_OceanSwellSteepness", "浪尖陡度");
                    DrawProp(materialEditor, props, "_OceanSwellSpeed", "推进速度", "建议保持 1.0 使用物理色散速度");
                    DrawProp(materialEditor, props, "_OceanFFTBlend", "FFT 权重");

                    EditorGUILayout.Space(2);
                    DrawProp(materialEditor, props, "_OceanWhitecapIntensity", "浪尖白帽");
                    DrawProp(materialEditor, props, "_OceanBubbleStrength", "水下潜泡", "破浪压入水面折射层下的青绿潜泡云团");
                    DrawProp(materialEditor, props, "_OceanBubbleColor", "潜泡色调");
                    DrawProp(materialEditor, props, "_OceanFoamRoughness", "泡沫粗糙度");
                    DrawProp(materialEditor, props, "_OceanFoamScatter", "泡沫逆光透光");
                    DrawProp(materialEditor, props, "_OceanBioluminescence", "蓝眼泪强度", "仅在近岸破浪带、湿沙与脚印发光");
                    DrawProp(materialEditor, props, "_OceanBioColor", "蓝眼泪颜色");

                    EditorGUILayout.Space(2);
                    DrawProp(materialEditor, props, "_OceanCoastSDFTex", "海岸 SDF 贴图", "R=离岸距离 G=水深 BA=岸线法线");
                    DrawProp(materialEditor, props, "_OceanCoastBounds", "海岸 SDF 范围", "MinXZ, InvSpanXZ");
                    DrawProp(materialEditor, props, "_OceanSurfIntensity", "海岸破浪强度");
                    DrawProp(materialEditor, props, "_OceanSurfWidth", "破浪带宽 (m)");
                    DrawProp(materialEditor, props, "_OceanSurfTroughDepth", "波谷下陷");
                    DrawProp(materialEditor, props, "_OceanSwashRunup", "冲滩上溯 (m)");

                    EditorGUILayout.Space(2);
                    DrawProp(materialEditor, props, "_OceanMacroPatchSize", "级联 A 边长 (m)", "大涌浪周期边长，默认 237m");
                    DrawProp(materialEditor, props, "_OceanPatchSize", "级联 B 边长 (m)", "风浪周期边长，高清默认 46m");
                    DrawProp(materialEditor, props, "_OceanDetailPatchSize", "级联 C 边长 (m)", "独立短波周期边长，默认 9.3m");
                    DrawProp(materialEditor, props, "_OceanDetailPatchRatio", "旧版细波回退比", "仅未绑定级联 C 时生效");
                    DrawProp(materialEditor, props, "_OceanMicroCrispness", "毛细碎波锐度");
                    DrawProp(materialEditor, props, "_OceanCrossSwellStrength", "交叉涌浪强度");
                    DrawProp(materialEditor, props, "_OceanCrossSwellAngle", "交叉涌浪角度");
                    DrawProp(materialEditor, props, "_OceanTileBreakStart", "去平铺起始 (m)");
                    DrawProp(materialEditor, props, "_OceanTileBreakRange", "去平铺过渡 (m)");
                    DrawProp(materialEditor, props, "_OceanTileBreakStrength", "远海去平铺");
                    DrawProp(materialEditor, props, "_OceanSlickStrength", "风带反差");
                    DrawProp(materialEditor, props, "_OceanHorizonFadeDist", "远景消隐 (m)");
                    DrawProp(materialEditor, props, "_OceanHorizonSoftness", "地平线柔化");
                    DrawProp(materialEditor, props, "_OceanTopDownDarken", "俯视深海压暗");
                    DrawProp(materialEditor, props, "_OceanFollowCameraXZ", "GPU 锁定相机核心", "无限海面高密中心随镜头移动");
                    DrawProp(materialEditor, props, "_OceanCameraSnapStep", "相机量化步长 (m)");
                }
                EditorGUI.indentLevel--;
            }

            // Reflection & Refraction
            _foldReflection = DrawFoldout(_foldReflection, "反射与高光");
            if (_foldReflection)
            {
                EditorGUI.indentLevel++;
                DrawProp(materialEditor, props, "_Smoothness", "液面光滑度");
                DrawProp(materialEditor, props, "_SpecularAntiAliasing", "VR 高光抗闪烁");
                DrawProp(materialEditor, props, "_FresnelF0", "菲涅尔 F0", "纯水物理基准 0.02");
                DrawProp(materialEditor, props, "_FresnelPower", "菲涅尔指数", "标准 Schlick 为 5.0");
                DrawProp(materialEditor, props, "_NightAmbientFloor", "夜间环境光下限", "控制水面正反两面的散射。要同步水下体积请在水体工坊中调整。");
            DrawProp(materialEditor, props, "_ReflectionIntensity", "环境反射强度");
                DrawProp(materialEditor, props, "_DirectSpecularIntensity", "直射高光强度");
                EditorGUI.indentLevel--;
            }

            _foldRefraction = DrawFoldout(_foldRefraction, "折射与色散");
            if (_foldRefraction)
            {
                EditorGUI.indentLevel++;
                DrawProp(materialEditor, props, "_RefractionStrength", "斯涅尔折射倍率");
                DrawProp(materialEditor, props, "_RefractionEdgeFade", "边缘折射渐隐 (m)");
                DrawProp(materialEditor, props, "_UseChromaticAberration", "启用 RGB 色散");
                if (mat != null && mat.GetFloat("_UseChromaticAberration") > 0.5f)
                {
                    DrawProp(materialEditor, props, "_ChromaticAberration", "色散偏移强度");
                }
                EditorGUI.indentLevel--;
            }

            // Caustics
            _foldCaustics = DrawFoldout(_foldCaustics, "水底焦散");
            if (_foldCaustics)
            {
                EditorGUI.indentLevel++;
                DrawProp(materialEditor, props, "_UseCaustics", "启用水底焦散");
                if (mat != null && mat.GetFloat("_UseCaustics") > 0.5f)
                {
                    DrawProp(materialEditor, props, "_CausticsTint", "焦散色调");
                    DrawProp(materialEditor, props, "_CausticsIntensity", "焦散亮度");
                    DrawProp(materialEditor, props, "_CausticsConservation", "暗谷能量补偿");
                    DrawProp(materialEditor, props, "_CausticsShadowGate", "阴影区消隐");
                    DrawProp(materialEditor, props, "_CausticsScale", "焦散尺度");
                    DrawProp(materialEditor, props, "_CausticsSpeed", "流动速度");
                    DrawProp(materialEditor, props, "_CausticsSharpness", "光丝锐度");
                    DrawProp(materialEditor, props, "_CausticsChromaticSplit", "焦散色散");
                    DrawProp(materialEditor, props, "_CausticsShallowFade", "浅水渐入 (m)");
                    DrawProp(materialEditor, props, "_CausticsDepthFade", "深水衰减 (m)");
                    DrawProp(materialEditor, props, "_CausticsRippleDistort", "涟漪扭曲");
                    DrawProp(materialEditor, props, "_CausticsRippleFocus", "波峰聚光");
                    DrawProp(materialEditor, props, "_UseCausticsTexture", "使用自定义贴图");
                    if (mat.GetFloat("_UseCausticsTexture") > 0.5f)
                    {
                        DrawProp(materialEditor, props, "_CausticsTex", "焦散贴图");
                    }
                }
                EditorGUI.indentLevel--;
            }

            // Calm Waves & Detail Normal
            _foldRipples = DrawFoldout(_foldRipples, "底浪与细节法线");
            if (_foldRipples)
            {
                EditorGUI.indentLevel++;
                DrawProp(materialEditor, props, "_WaveTimeScale", "时间流速倍率");
                DrawProp(materialEditor, props, "_SwellAmplitude", "底浪高度 (m)");
                DrawProp(materialEditor, props, "_SwellScale", "底浪频率");
                DrawProp(materialEditor, props, "_SwellSpeed", "底浪速度");
                EditorGUILayout.Space(2);
                DrawProp(materialEditor, props, "_WavePacketContrast", "波包疏密反差");
                DrawProp(materialEditor, props, "_MicroRippleScale", "毛细波密度");
                DrawProp(materialEditor, props, "_MicroRippleSpeed", "毛细波速度");
                DrawProp(materialEditor, props, "_MicroRippleStrength", "毛细波强度");
                DrawProp(materialEditor, props, "_MicroRippleDirection", "微飘方向 (XY)");
                DrawProp(materialEditor, props, "_MicroVertexAmplitude", "微幅顶点高度 (m)");

                EditorGUILayout.Space(3);
                DrawProp(materialEditor, props, "_LinkVRCWeather", "跟随心雨 / 凛冬");
                if (mat != null && mat.GetFloat("_LinkVRCWeather") > 0.5f)
                {
                    DrawProp(materialEditor, props, "_WeatherRainStrength", "雨滴涟漪强度");
                    DrawProp(materialEditor, props, "_WeatherWindStrength", "风吹细纹强度");
                    EditorGUILayout.HelpBox("心雨提供雨滴，心雨和凛冬提供近地风。只影响水面细纹，室内水面请关闭。", MessageType.Info);
                }

                EditorGUILayout.Space(3);
                DrawProp(materialEditor, props, "_UseDetailNormalMap", "启用细节法线贴图");
                if (mat != null && mat.GetFloat("_UseDetailNormalMap") > 0.5f)
                {
                    DrawProp(materialEditor, props, "_DetailNormalMap", "法线贴图");
                    DrawProp(materialEditor, props, "_DetailNormalScale", "平铺密度");
                    DrawProp(materialEditor, props, "_DetailNormalMicroScale", "高频倍率");
                    DrawProp(materialEditor, props, "_DetailNormalSpeed", "滚动速度");
                    DrawProp(materialEditor, props, "_DetailNormalStrength", "法线强度");
                }
                EditorGUI.indentLevel--;
            }

            // Shallow-Water Interaction
            _foldInteraction = DrawFoldout(_foldInteraction, "流体交互与泡沫");
            if (_foldInteraction)
            {
                EditorGUI.indentLevel++;
                DrawProp(materialEditor, props, "_UseInteractiveRipples", "启用实时流体交互");
                if (mat != null && mat.GetFloat("_UseInteractiveRipples") > 0.5f)
                {
                    DrawProp(materialEditor, props, "_RippleVertexHeight", "推浪高度倍率");
                    DrawProp(materialEditor, props, "_InteractChoppiness", "浪尖聚拢度");
                    DrawProp(materialEditor, props, "_RippleNormalStrength", "交互法线强度");
                    DrawProp(materialEditor, props, "_FluxFoamTex", "气泡蕾丝贴图");
                    DrawProp(materialEditor, props, "_RippleFoamColor", "泡沫色调");
                    DrawProp(materialEditor, props, "_RippleFoamStrength", "交互白沫强度");
                    DrawProp(materialEditor, props, "_FoamLaceScale", "气泡平铺密度");
                }
                EditorGUI.indentLevel--;
            }

            // Lake & Planar Mirror
            _foldLake = DrawFoldout(_foldLake, "湖泊与平面镜");
            if (_foldLake)
            {
                EditorGUI.indentLevel++;
                DrawProp(materialEditor, props, "_UsePlanarReflection", "启用 VR 平面镜倒影", "需在水面挂载 VRCMirrorReflection 组件");
                if (mat != null && mat.GetFloat("_UsePlanarReflection") > 0.5f)
                {
                    DrawProp(materialEditor, props, "_PlanarReflectionBlend", "平面镜混合占比");
                    DrawProp(materialEditor, props, "_PlanarReflectionDistortion", "倒影波动扭曲");
                    bool hasReflTex = FindProperty("_ReflectionTex0", props, false) != null
                                   && FindProperty("_ReflectionTex1", props, false) != null;
                    if (hasReflTex)
                    {
                        EditorGUILayout.LabelField("左右眼倒影纹理将由 VRCMirrorReflection 自动写入。", EditorStyles.miniLabel);
                    }
                }
                EditorGUILayout.Space(2);
                DrawProp(materialEditor, props, "_LakeWindGustStrength", "阵风波包反差");
                DrawProp(materialEditor, props, "_LakeWindGustScale", "阵风空间尺度");
                DrawProp(materialEditor, props, "_ShoreWaveDamping", "浅滩消浪距离 (m)");
                EditorGUILayout.Space(2);
                DrawProp(materialEditor, props, "_ShallowTintColor", "浅滩透光色调");
                DrawProp(materialEditor, props, "_ShallowTintDepth", "浅滩过渡水深 (m)");
                DrawProp(materialEditor, props, "_ShoreFoamIntensity", "岸边细沫强度");
                DrawProp(materialEditor, props, "_ShoreFoamWidth", "岸线细沫宽度 (m)");
                DrawProp(materialEditor, props, "_ShoreFoamColor", "岸线细沫颜色");
                EditorGUI.indentLevel--;
            }

            // Underwater Backface & Synced Medium
            _foldUnderwater = DrawFoldout(_foldUnderwater, "水下背面与同步介质");
            if (_foldUnderwater)
            {
                EditorGUI.indentLevel++;
                DrawProp(materialEditor, props, "_UseBackfaceSnell", "启用水下全反射与斯涅尔窗");
                DrawProp(materialEditor, props, "_UnderwaterTint", "背面反射色调");
                DrawProp(materialEditor, props, "_SnellCriticalCos", "临界角余弦", "水对空气约 0.661");
                DrawProp(materialEditor, props, "_SnellWindowSoftness", "斯涅尔窗柔化");
                EditorGUILayout.Space(2);
                DrawProp(materialEditor, props, "_UnderwaterAbsorptionColor", "水下透射色");
                DrawProp(materialEditor, props, "_UnderwaterAbsorptionDensity", "水下吸收浓度");
                DrawProp(materialEditor, props, "_UnderwaterScatterColor", "水下散射色");
                DrawProp(materialEditor, props, "_UnderwaterScatterIntensity", "水下散射强度");
                DrawProp(materialEditor, props, "_GodRaysIntensity", "丁达尔光束强度");
                DrawProp(materialEditor, props, "_GodRaysScale", "光束空间尺度");
                DrawProp(materialEditor, props, "_UnderwaterDustIntensity", "水下浮尘强度");
                DrawProp(materialEditor, props, "_UnderwaterDustScale", "浮尘空间尺度");
                EditorGUI.indentLevel--;
            }

            // Debug
            _foldDebug = DrawFoldout(_foldDebug, "调试视图");
            if (_foldDebug)
            {
                EditorGUI.indentLevel++;
                DrawProp(materialEditor, props, "_DebugView", "输出通道");
                EditorGUI.indentLevel--;
            }

            EditorGUILayout.Space(6);
            materialEditor.RenderQueueField();
            materialEditor.EnableInstancingField();
        }

        private static void DrawHeader(Material mat)
        {
            EditorGUILayout.BeginHorizontal();
            GUIStyle titleStyle = new GUIStyle(EditorStyles.boldLabel) { fontSize = 12 };
            EditorGUILayout.LabelField("VRCWater Surface", titleStyle);
            if (GUILayout.Button("打开水体工坊", EditorStyles.miniButton, GUILayout.Width(86)))
            {
                VRCWaterControlWindow.OpenWindow();
            }
            EditorGUILayout.EndHorizontal();
            string modeLabel = (mat != null && mat.HasProperty("_UseOceanMode") && mat.GetFloat("_UseOceanMode") > 0.5f)
                ? "海洋模式 · BIRP PC/PCVR"
                : "BIRP PC/PCVR 写实水体材质";
            EditorGUILayout.LabelField(modeLabel, EditorStyles.miniLabel);
            EditorGUILayout.Space(3);
        }

        private void DrawQuickPresets(MaterialEditor editor, Material mat)
        {
            if (mat == null) return;

            _presetTab = GUILayout.Toolbar(_presetTab, PresetTabs, EditorStyles.miniButton, GUILayout.Height(20));
            EditorGUILayout.Space(3);

            if (_presetTab == 0)
            {
                DrawPresetRow2(editor, mat, "蔚蓝太平洋", ApplyDeepOceanPreset, "马尔代夫玻璃海", ApplyTropicalReefOceanPreset);
                DrawPresetRow2(editor, mat, "北大西洋风暴海", ApplyStormyOceanPreset, "爱琴海宝石蓝", ApplyAegeanSapphireOceanPreset);
                DrawPresetRow2(editor, mat, "丝绸长涌海", ApplyGoldenSunsetOceanPreset, "极地冰川海", ApplyArcticGlacialOceanPreset);
                DrawPresetRow2(editor, mat, "翡翠礁岸海", ApplyEmeraldCoastOceanPreset, "蓝眼泪海岸", ApplyBioluminescentOceanPreset);

                EditorGUILayout.Space(4);
                EditorGUILayout.LabelField("海浪规模（保留当前水色与蓝眼泪）", EditorStyles.miniLabel);
                string[] waveNames = new string[] { "镜面静海", "微风轻涟", "和风柔涌", "标准海浪", "长涌大浪", "狂风急浪", "怒海风暴", "超级大风暴" };
                for (int row = 0; row < 2; row++)
                {
                    EditorGUILayout.BeginHorizontal();
                    for (int col = 0; col < 4; col++)
                    {
                        int w = row * 4 + col;
                        if (GUILayout.Button(waveNames[w], GUILayout.Height(20)))
                        {
                            Undo.RecordObject(mat, "Apply Ocean Wave Preset " + waveNames[w]);
                            ApplyOceanWavePreset(mat, w);
                            editor.PropertiesChanged();
                        }
                    }
                    EditorGUILayout.EndHorizontal();
                }
            }
            else if (_presetTab == 1)
            {
                EditorGUILayout.BeginHorizontal();
                DrawPresetBtn(editor, mat, "高山翠湖", ApplyAlpineLakePreset);
                DrawPresetBtn(editor, mat, "森林碧湖", ApplyForestLakePreset);
                DrawPresetBtn(editor, mat, "暮光镜湖", ApplySunsetMirrorLakePreset);
                EditorGUILayout.EndHorizontal();
            }
            else
            {
                EditorGUILayout.BeginHorizontal();
                DrawPresetBtn(editor, mat, "阳光泳池", ApplyIndoorPoolPreset);
                DrawPresetBtn(editor, mat, "温泉泡池", ApplyIndoorOnsenPreset);
                DrawPresetBtn(editor, mat, "庭院锦鲤池", ApplyKoiPondPreset);
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.BeginHorizontal();
                DrawPresetBtn(editor, mat, "建筑镜面池", ApplyMirrorPoolPreset);
                DrawPresetBtn(editor, mat, "深邃静池", ApplyDeepStillWaterPreset);
                EditorGUILayout.EndHorizontal();
            }
        }

        private static void DrawPresetRow2(
            MaterialEditor editor, Material mat,
            string leftLabel, System.Action<Material> leftApply,
            string rightLabel, System.Action<Material> rightApply)
        {
            Rect row = GUILayoutUtility.GetRect(10f, 22f, GUILayout.ExpandWidth(true));
            const float gap = 4f;
            float halfW = Mathf.Max(40f, (row.width - gap) * 0.5f);
            if (GUI.Button(new Rect(row.x, row.y, halfW, 22f), leftLabel))
            {
                Undo.RecordObject(mat, "Apply " + leftLabel);
                leftApply(mat);
                editor.PropertiesChanged();
            }
            if (GUI.Button(new Rect(row.x + halfW + gap, row.y, row.width - halfW - gap, 22f), rightLabel))
            {
                Undo.RecordObject(mat, "Apply " + rightLabel);
                rightApply(mat);
                editor.PropertiesChanged();
            }
            EditorGUILayout.Space(2);
        }

        private static void DrawPresetBtn(MaterialEditor editor, Material mat, string label, System.Action<Material> apply)
        {
            if (GUILayout.Button(label, GUILayout.Height(22)))
            {
                Undo.RecordObject(mat, "Apply " + label);
                apply(mat);
                editor.PropertiesChanged();
            }
        }

        private static void ConfigureDetailNormalMap(Material mat, bool enabled, float scale, float microScale, float speed, float strength)
        {
            if (mat == null) return;
            mat.SetFloat("_UseDetailNormalMap", enabled ? 1.0f : 0.0f);
            mat.SetFloat("_DetailNormalScale", scale);
            mat.SetFloat("_DetailNormalMicroScale", microScale);
            mat.SetFloat("_DetailNormalSpeed", speed);
            mat.SetFloat("_DetailNormalStrength", strength);
            if (enabled)
            {
                mat.EnableKeyword(DetailNormalKeyword);
                if (mat.GetTexture("_DetailNormalMap") == null)
                {
                    Texture2D fftTex = VRCWaterAssetLibrary.GetOrCreateFFTDetailNormalTexture();
                    if (fftTex != null)
                    {
                        mat.SetTexture("_DetailNormalMap", fftTex);
                    }
                }
            }
            else
            {
                mat.DisableKeyword(DetailNormalKeyword);
            }
        }

        private static bool MaterialHasPlanarMirrorRenderer(Material mat)
        {
            if (mat == null) return false;
            MeshRenderer[] mrs = Object.FindObjectsOfType<MeshRenderer>(true);
            for (int i = 0; i < mrs.Length; i++)
            {
                MeshRenderer mr = mrs[i];
                if (mr != null && mr.sharedMaterial == mat
                    && mr.GetComponent<VRC.SDK3.Components.VRCMirrorReflection>() != null)
                {
                    return true;
                }
            }
            return false;
        }

        private static void ResetOceanOverrides(Material mat)
        {
            if (mat == null) return;
            if (mat.HasProperty("_UseOceanMode")) mat.SetFloat("_UseOceanMode", 0.0f);
            if (mat.HasProperty("_OceanFollowCameraXZ")) mat.SetFloat("_OceanFollowCameraXZ", 0.0f);
            if (mat.HasProperty("_OceanBioluminescence")) mat.SetFloat("_OceanBioluminescence", 0.0f);
            mat.DisableKeyword(OceanModeKeyword);
        }

        private static void ResetLakeOverridesForIndoor(Material mat)
        {
            ResetOceanOverrides(mat);
            VRCWaterLakeDepth.Clear(mat);
            mat.SetFloat("_UsePlanarReflection", 0.0f);
            mat.DisableKeyword(PlanarReflectionKeyword);
            mat.SetFloat("_PlanarReflectionBlend", 0.0f);
            mat.SetFloat("_EdgeFadeDistance", 0.020f);
            mat.SetFloat("_FallbackDepth", 2.0f);
            mat.SetFloat("_MaxDepthClamp", 18.0f);
            mat.SetFloat("_LakeWindGustStrength", 0.0f);
            mat.SetFloat("_ShoreWaveDamping", 0.0f);
            mat.SetColor("_ShallowTintColor", new Color(0.95f, 0.97f, 0.95f, 1f));
            mat.SetFloat("_ShallowTintDepth", 1.6f);
            mat.SetFloat("_ShoreFoamIntensity", 0.0f);
            // Reset foam/underwater baselines so switching from BioluminescentSea -> DeepStill never leaks neon tint
            mat.SetColor("_RippleFoamColor", new Color(0.92f, 0.97f, 1.0f, 1f));
            mat.SetFloat("_RippleFoamStrength", 0.52f);
            mat.SetFloat("_FoamLaceScale", 1.85f);
            mat.SetColor("_UnderwaterTint", new Color(0.72f, 0.88f, 0.94f, 1f));
        }

        public static void ApplyDeepOceanPreset(Material mat)
        {
            VRCWaterLakeDepth.Clear(mat);
            // GT-3 Photorealistic Ultra-HD Deep Pacific Ocean (Jerlov IB):
            // 3-Cascade live TMA/Hasselmann FFT + 1024^2 Phillips capillary-gravity detail + diamond GGX sun glitter!
            mat.SetColor("_AbsorptionColor", new Color(0.20f, 0.66f, 0.80f, 1f));
            mat.SetFloat("_AbsorptionDensity", 0.44f);
            mat.SetColor("_ScatterColor", new Color(0.045f, 0.27f, 0.38f, 1f));
            mat.SetFloat("_ScatterIntensity", 0.56f);
            mat.SetColor("_SubsurfaceColor", new Color(0.05f, 0.66f, 0.56f, 1f));
            mat.SetFloat("_SubsurfaceIntensity", 0.95f);
            mat.SetFloat("_ToneConvergence", 0.26f);
            mat.SetFloat("_EdgeFadeDistance", 0.12f);
            mat.SetFloat("_FallbackDepth", 18.0f);
            mat.SetFloat("_MaxDepthClamp", 60.0f);
            mat.SetFloat("_RefractionStrength", 1.35f);
            mat.SetFloat("_RefractionEdgeFade", 0.24f);
            mat.SetFloat("_ChromaticAberration", 0.020f);
            mat.SetFloat("_Smoothness", 0.972f);
            mat.SetFloat("_SpecularAntiAliasing", 0.38f);
            mat.SetFloat("_FresnelF0", 0.02f);
            mat.SetFloat("_FresnelPower", 5.0f);
            mat.SetFloat("_ReflectionIntensity", 1.20f);
            mat.SetFloat("_DirectSpecularIntensity", 1.56f);

            // 3-Cascade live Ocean FFT + 1024x1024 Lagrangian capillary-gravity detail normal!
            mat.SetFloat("_WaveTimeScale", 1.0f);
            mat.SetFloat("_SwellAmplitude", 0.0f);
            mat.SetFloat("_SwellScale", 0.72f);
            mat.SetFloat("_SwellSpeed", 0.80f);
            mat.SetFloat("_WavePacketContrast", 0.32f);
            mat.SetFloat("_MicroRippleScale", 1.85f);
            mat.SetFloat("_MicroRippleSpeed", 0.98f);
            mat.SetFloat("_MicroRippleStrength", 0.076f);
            mat.SetVector("_MicroRippleDirection", new Vector4(-0.743f, -0.669f, 0f, 0f));
            mat.SetFloat("_MicroVertexAmplitude", 0.0f);
            ConfigureDetailNormalMap(mat, true, 1.65f, 2.25f, 0.68f, 0.22f);

            mat.SetColor("_CausticsTint", new Color(1.0f, 0.94f, 0.80f, 1f));
            mat.SetFloat("_CausticsIntensity", 0.72f);
            mat.SetFloat("_CausticsConservation", 0.80f);
            mat.SetFloat("_CausticsScale", 0.88f);
            mat.SetFloat("_CausticsSpeed", 0.65f);
            mat.SetFloat("_CausticsSharpness", 1.55f);
            mat.SetFloat("_CausticsChromaticSplit", 0.024f);
            mat.SetFloat("_CausticsShallowFade", 0.12f);
            mat.SetFloat("_CausticsDepthFade", 9.0f);
            mat.SetFloat("_CausticsShadowGate", 0.42f);
            mat.SetFloat("_CausticsRippleDistort", 0.95f);
            mat.SetFloat("_CausticsRippleFocus", 1.05f);

            mat.SetFloat("_RippleVertexHeight", 1.05f);
            mat.SetFloat("_InteractChoppiness", 0.26f);
            mat.SetFloat("_RippleNormalStrength", 1.40f);
            mat.SetColor("_RippleFoamColor", new Color(0.92f, 0.97f, 1.0f, 1f));
            mat.SetFloat("_RippleFoamStrength", 0.68f);
            mat.SetFloat("_FoamLaceScale", 2.35f);
            mat.SetColor("_UnderwaterTint", new Color(0.36f, 0.76f, 0.86f, 1f));

            // Open ocean uses sky/probe reflection across 3D swells (disable flat planar mirror override)
            mat.SetFloat("_UsePlanarReflection", 0.0f);
            mat.DisableKeyword(PlanarReflectionKeyword);
            mat.SetFloat("_PlanarReflectionBlend", 0.0f);
            mat.SetFloat("_PlanarReflectionDistortion", 0.04f);
            mat.SetFloat("_LakeWindGustStrength", 0.16f);
            mat.SetFloat("_LakeWindGustScale", 0.032f);
            mat.SetFloat("_ShoreWaveDamping", 0.85f);
            mat.SetColor("_ShallowTintColor", new Color(0.94f, 0.98f, 0.95f, 1f));
            mat.SetFloat("_ShallowTintDepth", 2.8f);
            mat.SetFloat("_ShoreFoamIntensity", 0.20f);
            mat.SetFloat("_ShoreFoamWidth", 0.28f);
            mat.SetColor("_ShoreFoamColor", new Color(0.95f, 0.98f, 1.0f, 1f));

            // Enable Ultra-HD 3-Cascade Ocean FFT + Hex Anti-Tiling + Cnoidal Surf module
            mat.SetFloat("_UseOceanMode", 1.0f);
            mat.EnableKeyword(OceanModeKeyword);
            mat.SetFloat("_OceanPatchSize", 46.0f);
            if (mat.HasProperty("_OceanMacroPatchSize")) mat.SetFloat("_OceanMacroPatchSize", 237.0f);
            if (mat.HasProperty("_OceanDetailPatchSize")) mat.SetFloat("_OceanDetailPatchSize", 9.3f);
            mat.SetFloat("_OceanDetailPatchRatio", 0.26f);
            if (mat.HasProperty("_OceanMicroCrispness")) mat.SetFloat("_OceanMicroCrispness", 1.20f);
            mat.SetFloat("_OceanFFTBlend", 1.18f);
            if (mat.HasProperty("_OceanTileBreakStart")) mat.SetFloat("_OceanTileBreakStart", 28.0f);
            if (mat.HasProperty("_OceanTileBreakRange")) mat.SetFloat("_OceanTileBreakRange", 110.0f);
            if (mat.HasProperty("_OceanTileBreakStrength")) mat.SetFloat("_OceanTileBreakStrength", 0.92f);
            if (mat.HasProperty("_OceanSlickStrength")) mat.SetFloat("_OceanSlickStrength", 0.45f);
            if (mat.HasProperty("_OceanCrossSwellStrength")) mat.SetFloat("_OceanCrossSwellStrength", 0.24f);
            if (mat.HasProperty("_OceanCrossSwellAngle")) mat.SetFloat("_OceanCrossSwellAngle", 158.0f);
            mat.SetFloat("_OceanSwellAmplitude", 0.46f);
            mat.SetFloat("_OceanSwellLength", 36.0f);
            mat.SetFloat("_OceanSwellSteepness", 0.48f);
            mat.SetFloat("_OceanSwellSpeed", 1.0f);
            if (mat.HasProperty("_OceanWaveLayers")) mat.SetFloat("_OceanWaveLayers", 12.0f);
            if (mat.HasProperty("_OceanCrestSharpness")) mat.SetFloat("_OceanCrestSharpness", 0.58f);
            mat.SetFloat("_OceanWindDirection", 222.0f);
            mat.SetFloat("_OceanWhitecapIntensity", 1.12f);
            if (mat.HasProperty("_OceanBubbleStrength")) mat.SetFloat("_OceanBubbleStrength", 0.85f);
            if (mat.HasProperty("_OceanBubbleColor")) mat.SetColor("_OceanBubbleColor", new Color(0.36f, 0.78f, 0.82f, 1.0f));
            if (mat.HasProperty("_OceanFoamRoughness")) mat.SetFloat("_OceanFoamRoughness", 0.58f);
            if (mat.HasProperty("_OceanFoamScatter")) mat.SetFloat("_OceanFoamScatter", 0.55f);
            mat.SetFloat("_OceanSurfIntensity", 1.15f);
            mat.SetFloat("_OceanSurfWidth", 28.0f);
            if (mat.HasProperty("_OceanSurfTroughDepth")) mat.SetFloat("_OceanSurfTroughDepth", 0.32f);
            if (mat.HasProperty("_OceanSwashRunup")) mat.SetFloat("_OceanSwashRunup", 4.6f);
            mat.SetFloat("_OceanHorizonFadeDist", 1400.0f);
            if (mat.HasProperty("_OceanHorizonSoftness")) mat.SetFloat("_OceanHorizonSoftness", 0.55f);
            if (mat.HasProperty("_OceanTopDownDarken")) mat.SetFloat("_OceanTopDownDarken", 0.42f);
            if (mat.HasProperty("_OceanBioluminescence")) mat.SetFloat("_OceanBioluminescence", 0.0f);
            if (mat.HasProperty("_OceanBioColor")) mat.SetColor("_OceanBioColor", new Color(0.06f, 0.82f, 1.0f, 1.0f));
            ApplySyncedUnderwaterMedium(mat, new Color(0.22f, 0.68f, 0.82f, 1f), 0.44f, new Color(0.055f, 0.28f, 0.40f, 1f), 0.56f, 0.85f);
        }

        public static void ApplySyncedUnderwaterMedium(
            Material mat,
            Color absCol,
            float absDens,
            Color scatCol,
            float scatInt,
            float godRays,
            float godRaysScale = 0.58f,
            float dustIntensity = 0.38f,
            float dustScale = 1.0f)
        {
            if (mat == null) return;
            if (mat.HasProperty("_UnderwaterAbsorptionColor")) mat.SetColor("_UnderwaterAbsorptionColor", absCol);
            if (mat.HasProperty("_UnderwaterAbsorptionDensity")) mat.SetFloat("_UnderwaterAbsorptionDensity", absDens);
            if (mat.HasProperty("_UnderwaterScatterColor")) mat.SetColor("_UnderwaterScatterColor", scatCol);
            if (mat.HasProperty("_UnderwaterScatterIntensity")) mat.SetFloat("_UnderwaterScatterIntensity", scatInt);
            if (mat.HasProperty("_GodRaysIntensity")) mat.SetFloat("_GodRaysIntensity", godRays);
            if (mat.HasProperty("_GodRaysScale")) mat.SetFloat("_GodRaysScale", godRaysScale);
            if (mat.HasProperty("_UnderwaterDustIntensity")) mat.SetFloat("_UnderwaterDustIntensity", dustIntensity);
            if (mat.HasProperty("_UnderwaterDustScale")) mat.SetFloat("_UnderwaterDustScale", dustScale);
        }

        public static void ApplyTropicalReefOceanPreset(Material mat)
        {
            // Photorealistic Tropical Turquoise Bay & Coral Shelf (Okinawa / Maldives optics)
            ApplyDeepOceanPreset(mat);
            mat.SetColor("_AbsorptionColor", new Color(0.34f, 0.82f, 0.88f, 1f));
            mat.SetFloat("_AbsorptionDensity", 0.35f);
            mat.SetColor("_ScatterColor", new Color(0.065f, 0.36f, 0.40f, 1f));
            mat.SetFloat("_ScatterIntensity", 0.52f);
            mat.SetColor("_SubsurfaceColor", new Color(0.08f, 0.72f, 0.64f, 1f));
            mat.SetFloat("_SubsurfaceIntensity", 0.88f);
            mat.SetFloat("_ToneConvergence", 0.24f);
            mat.SetColor("_ShallowTintColor", new Color(0.88f, 1.0f, 0.96f, 1f));
            mat.SetFloat("_ShallowTintDepth", 4.0f);
            mat.SetFloat("_CausticsIntensity", 0.92f);
            mat.SetFloat("_CausticsDepthFade", 12.0f);
            mat.SetColor("_UnderwaterTint", new Color(0.46f, 0.88f, 0.92f, 1f));
            mat.SetFloat("_OceanFFTBlend", 0.82f);
            mat.SetFloat("_OceanSwellAmplitude", 0.28f);
            mat.SetFloat("_OceanSwellLength", 32.0f);
            mat.SetFloat("_OceanSwellSteepness", 0.28f);
            if (mat.HasProperty("_OceanCrestSharpness")) mat.SetFloat("_OceanCrestSharpness", 0.36f);
            mat.SetFloat("_OceanWhitecapIntensity", 0.78f);
            if (mat.HasProperty("_OceanBubbleStrength")) mat.SetFloat("_OceanBubbleStrength", 0.92f);
            if (mat.HasProperty("_OceanBubbleColor")) mat.SetColor("_OceanBubbleColor", new Color(0.42f, 0.90f, 0.88f, 1.0f));
            if (mat.HasProperty("_OceanFoamScatter")) mat.SetFloat("_OceanFoamScatter", 0.72f);
            if (mat.HasProperty("_OceanTopDownDarken")) mat.SetFloat("_OceanTopDownDarken", 0.26f);
            mat.SetFloat("_OceanSurfIntensity", 0.95f);
            mat.SetFloat("_OceanSurfWidth", 22.0f);
            if (mat.HasProperty("_OceanSurfTroughDepth")) mat.SetFloat("_OceanSurfTroughDepth", 0.24f);
            if (mat.HasProperty("_OceanSwashRunup")) mat.SetFloat("_OceanSwashRunup", 3.6f);
            if (mat.HasProperty("_OceanCrossSwellStrength")) mat.SetFloat("_OceanCrossSwellStrength", 0.16f);
            ApplySyncedUnderwaterMedium(mat, new Color(0.34f, 0.84f, 0.90f, 1f), 0.35f, new Color(0.07f, 0.38f, 0.42f, 1f), 0.52f, 0.95f);
        }

        public static void ApplyStormyOceanPreset(Material mat)
        {
            // Cinematic North Atlantic Stormy Sea (Wave 1B Rework):
            // Brooding deep Prussian slate-indigo troughs, selective wind-streaked breaking crests (14-22% whitecaps,
            // NEVER an 85% white snow blanket!), metallic overcast sky Fresnel & jewel-emerald backlit thin crest lips!
            ApplyDeepOceanPreset(mat);
            mat.SetColor("_AbsorptionColor", new Color(0.11f, 0.29f, 0.37f, 1f));
            mat.SetFloat("_AbsorptionDensity", 0.62f);
            mat.SetColor("_ScatterColor", new Color(0.026f, 0.135f, 0.185f, 1f));
            mat.SetFloat("_ScatterIntensity", 0.52f);
            mat.SetColor("_SubsurfaceColor", new Color(0.035f, 0.42f, 0.36f, 1f));
            mat.SetFloat("_SubsurfaceIntensity", 0.78f);
            mat.SetFloat("_ToneConvergence", 0.32f);
            mat.SetFloat("_Smoothness", 0.946f);
            mat.SetFloat("_ReflectionIntensity", 1.26f);
            mat.SetFloat("_DirectSpecularIntensity", 1.25f);
            ConfigureDetailNormalMap(mat, true, 1.38f, 1.85f, 0.72f, 0.16f);
            mat.SetFloat("_CausticsIntensity", 0.18f);
            mat.SetColor("_UnderwaterTint", new Color(0.18f, 0.38f, 0.46f, 1f));
            mat.SetColor("_ShoreFoamColor", new Color(0.86f, 0.91f, 0.95f, 1f));
            mat.SetFloat("_OceanFFTBlend", 1.32f);
            mat.SetFloat("_OceanSwellAmplitude", 0.84f);
            mat.SetFloat("_OceanSwellLength", 38.0f);
            mat.SetFloat("_OceanSwellSteepness", 0.62f);
            mat.SetFloat("_OceanSwellSpeed", 1.00f);
            if (mat.HasProperty("_OceanCrestSharpness")) mat.SetFloat("_OceanCrestSharpness", 0.88f);
            mat.SetFloat("_OceanWhitecapIntensity", 1.18f);
            if (mat.HasProperty("_OceanBubbleStrength")) mat.SetFloat("_OceanBubbleStrength", 1.05f);
            if (mat.HasProperty("_OceanBubbleColor")) mat.SetColor("_OceanBubbleColor", new Color(0.24f, 0.54f, 0.60f, 1.0f));
            if (mat.HasProperty("_OceanFoamRoughness")) mat.SetFloat("_OceanFoamRoughness", 0.66f);
            if (mat.HasProperty("_OceanFoamScatter")) mat.SetFloat("_OceanFoamScatter", 0.48f);
            if (mat.HasProperty("_OceanHorizonSoftness")) mat.SetFloat("_OceanHorizonSoftness", 0.68f);
            if (mat.HasProperty("_OceanTopDownDarken")) mat.SetFloat("_OceanTopDownDarken", 0.58f);
            mat.SetFloat("_OceanSurfIntensity", 1.35f);
            mat.SetFloat("_OceanSurfWidth", 28.0f);
            if (mat.HasProperty("_OceanSurfTroughDepth")) mat.SetFloat("_OceanSurfTroughDepth", 0.40f);
            if (mat.HasProperty("_OceanSwashRunup")) mat.SetFloat("_OceanSwashRunup", 6.0f);
            if (mat.HasProperty("_OceanCrossSwellStrength")) mat.SetFloat("_OceanCrossSwellStrength", 0.38f);
            if (mat.HasProperty("_OceanSlickStrength")) mat.SetFloat("_OceanSlickStrength", 0.58f);
            ApplySyncedUnderwaterMedium(mat, new Color(0.11f, 0.30f, 0.38f, 1f), 0.64f, new Color(0.024f, 0.14f, 0.20f, 1f), 0.56f, 0.35f);
        }

        /// <summary>
        /// Applies one of 8 Ocean Wave / Sea-State Presets (0=Glassy Calm .. 7=Super Typhoon 5-6m monster storm)
        /// strictly to wave dynamics, whitecaps, coastal surf & wind slicks — preserving current water color, Blue Tears & scene lighting!
        /// </summary>
        public static void ApplyOceanWavePreset(Material mat, int wavePresetIndex)
        {
            if (mat == null) return;
            int idx = Mathf.Clamp(wavePresetIndex, 0, 7);

            float swA = 0.46f, swL = 36.0f, swSt = 0.48f, swSpd = 1.00f, sharp = 0.58f;
            float fft = 1.18f, wcap = 1.12f, bubble = 0.78f, surf = 1.15f, trough = 0.32f, swash = 4.6f, cross = 0.24f, slick = 0.45f;

            if (idx == 0)
            {
                // 0. 镜面静海 (Glassy Calm)
                swA = 0.03f; swL = 18.0f; swSt = 0.14f; swSpd = 1.00f; sharp = 0.14f;
                fft = 0.35f; wcap = 0.04f; bubble = 0.00f; surf = 0.18f; trough = 0.06f; swash = 1.8f; cross = 0.05f; slick = 0.25f;
            }
            else if (idx == 1)
            {
                // 1. 微风轻涟 (Light Breeze)
                swA = 0.14f; swL = 24.0f; swSt = 0.28f; swSpd = 1.00f; sharp = 0.30f;
                fft = 0.72f; wcap = 0.24f; bubble = 0.15f; surf = 0.58f; trough = 0.14f; swash = 3.0f; cross = 0.12f; slick = 0.35f;
            }
            else if (idx == 2)
            {
                // 2. 和风柔涌 (Gentle Swell)
                swA = 0.34f; swL = 33.0f; swSt = 0.40f; swSpd = 1.00f; sharp = 0.44f;
                fft = 1.02f; wcap = 0.72f; bubble = 0.48f; surf = 0.98f; trough = 0.26f; swash = 4.2f; cross = 0.20f; slick = 0.42f;
            }
            else if (idx == 3)
            {
                // 3. 标准海浪 (Moderate Sea)
                swA = 0.46f; swL = 36.0f; swSt = 0.48f; swSpd = 1.00f; sharp = 0.58f;
                fft = 1.18f; wcap = 1.12f; bubble = 0.78f; surf = 1.15f; trough = 0.32f; swash = 4.6f; cross = 0.24f; slick = 0.45f;
            }
            else if (idx == 4)
            {
                // 4. 长涌大浪 (Long Ocean Groundswell)
                swA = 0.68f; swL = 58.0f; swSt = 0.44f; swSpd = 1.00f; sharp = 0.52f;
                fft = 1.05f; wcap = 0.85f; bubble = 0.62f; surf = 1.28f; trough = 0.36f; swash = 5.4f; cross = 0.32f; slick = 0.50f;
            }
            else if (idx == 5)
            {
                // 5. 狂风急浪 (Rough Gale · 锐利尖峰)
                swA = 0.84f; swL = 38.0f; swSt = 0.62f; swSpd = 1.00f; sharp = 0.82f;
                fft = 1.34f; wcap = 1.36f; bubble = 0.95f; surf = 1.38f; trough = 0.42f; swash = 5.8f; cross = 0.40f; slick = 0.58f;
            }
            else if (idx == 6)
            {
                // 6. 怒海风暴 (Severe Storm · 锐利刀锋巨浪)
                swA = 1.22f; swL = 48.0f; swSt = 0.68f; swSpd = 1.00f; sharp = 0.92f;
                fft = 1.44f; wcap = 1.66f; bubble = 1.15f; surf = 1.58f; trough = 0.50f; swash = 6.6f; cross = 0.50f; slick = 0.68f;
            }
            else
            {
                // 7. 超级大风暴 (Super Typhoon · 刀锋狂澜巨浪!)
                swA = 1.72f; swL = 62.0f; swSt = 0.72f; swSpd = 1.00f; sharp = 0.98f;
                fft = 1.58f; wcap = 1.95f; bubble = 1.35f; surf = 1.78f; trough = 0.58f; swash = 7.6f; cross = 0.64f; slick = 0.78f;
            }

            if (mat.HasProperty("_UseOceanMode"))
            {
                mat.SetFloat("_UseOceanMode", 1.0f);
                mat.EnableKeyword("_USE_OCEAN_MODE");
            }
            if (mat.HasProperty("_OceanFFTBlend")) mat.SetFloat("_OceanFFTBlend", fft);
            if (mat.HasProperty("_OceanSwellAmplitude")) mat.SetFloat("_OceanSwellAmplitude", swA);
            if (mat.HasProperty("_OceanSwellLength")) mat.SetFloat("_OceanSwellLength", swL);
            if (mat.HasProperty("_OceanSwellSteepness")) mat.SetFloat("_OceanSwellSteepness", swSt);
            if (mat.HasProperty("_OceanSwellSpeed")) mat.SetFloat("_OceanSwellSpeed", swSpd);
            if (mat.HasProperty("_OceanCrestSharpness")) mat.SetFloat("_OceanCrestSharpness", sharp);
            if (mat.HasProperty("_OceanWhitecapIntensity")) mat.SetFloat("_OceanWhitecapIntensity", wcap);
            if (mat.HasProperty("_OceanBubbleStrength")) mat.SetFloat("_OceanBubbleStrength", bubble);
            if (mat.HasProperty("_OceanSurfIntensity")) mat.SetFloat("_OceanSurfIntensity", surf);
            if (mat.HasProperty("_OceanSurfTroughDepth")) mat.SetFloat("_OceanSurfTroughDepth", trough);
            if (mat.HasProperty("_OceanSwashRunup")) mat.SetFloat("_OceanSwashRunup", swash);
            if (mat.HasProperty("_OceanCrossSwellStrength")) mat.SetFloat("_OceanCrossSwellStrength", cross);
            if (mat.HasProperty("_OceanSlickStrength")) mat.SetFloat("_OceanSlickStrength", slick);
            EditorUtility.SetDirty(mat);
        }

        public static void ApplyAlpineLakePreset(Material mat)
        {
            ResetOceanOverrides(mat);
            mat.SetFloat("_FallbackDepth", 2.0f); // Reset a previous ocean preset's 18 m fallback.
            // Photorealistic Glacial Alpine Lake: crystal clear sand shore -> cool slate-teal mid -> luminous glacial sapphire center
            mat.SetColor("_AbsorptionColor", new Color(0.38f, 0.75f, 0.83f, 1f));
            mat.SetFloat("_AbsorptionDensity", 0.56f);
            mat.SetColor("_ScatterColor", new Color(0.055f, 0.28f, 0.35f, 1f));
            mat.SetFloat("_ScatterIntensity", 0.46f);
            mat.SetColor("_SubsurfaceColor", new Color(0.07f, 0.44f, 0.48f, 1f));
            mat.SetFloat("_SubsurfaceIntensity", 0.34f);
            mat.SetFloat("_ToneConvergence", 0.26f);
            mat.SetFloat("_EdgeFadeDistance", 0.08f);
            mat.SetFloat("_MaxDepthClamp", 45.0f);
            mat.SetFloat("_RefractionStrength", 1.50f);
            mat.SetFloat("_RefractionEdgeFade", 0.22f);
            mat.SetFloat("_ChromaticAberration", 0.022f);
            mat.SetFloat("_Smoothness", 0.978f);
            mat.SetFloat("_SpecularAntiAliasing", 0.60f);
            mat.SetFloat("_FresnelF0", 0.02f);
            mat.SetFloat("_FresnelPower", 5.0f);
            mat.SetFloat("_ReflectionIntensity", 1.25f);
            mat.SetFloat("_DirectSpecularIntensity", 1.32f);
            mat.SetFloat("_WaveTimeScale", 0.85f);
            mat.SetFloat("_SwellAmplitude", 0.022f);
            mat.SetFloat("_SwellScale", 0.72f);
            mat.SetFloat("_SwellSpeed", 0.78f);
            mat.SetFloat("_WavePacketContrast", 0.45f);
            mat.SetFloat("_MicroRippleScale", 1.25f);
            mat.SetFloat("_MicroRippleSpeed", 0.80f);
            mat.SetFloat("_MicroRippleStrength", 0.085f);
            mat.SetVector("_MicroRippleDirection", new Vector4(0.45f, 0.22f, 0f, 0f));
            mat.SetFloat("_MicroVertexAmplitude", 0.004f);
            ConfigureDetailNormalMap(mat, true, 1.0f, 1.65f, 0.42f, 0.14f);
            mat.SetColor("_CausticsTint", new Color(1.0f, 0.92f, 0.78f, 1f));
            mat.SetFloat("_CausticsIntensity", 0.64f);
            mat.SetFloat("_CausticsConservation", 0.85f);
            mat.SetFloat("_CausticsScale", 1.05f);
            mat.SetFloat("_CausticsSpeed", 0.62f);
            mat.SetFloat("_CausticsSharpness", 1.52f);
            mat.SetFloat("_CausticsChromaticSplit", 0.026f);
            mat.SetFloat("_CausticsShallowFade", 0.10f);
            mat.SetFloat("_CausticsDepthFade", 6.2f);
            mat.SetFloat("_CausticsShadowGate", 0.48f);
            mat.SetFloat("_CausticsRippleDistort", 0.95f);
            mat.SetFloat("_CausticsRippleFocus", 1.05f);
            mat.SetFloat("_RippleVertexHeight", 1.00f);
            mat.SetFloat("_InteractChoppiness", 0.24f);
            mat.SetFloat("_RippleNormalStrength", 1.38f);
            mat.SetColor("_RippleFoamColor", new Color(0.90f, 0.96f, 0.99f, 1f));
            mat.SetFloat("_RippleFoamStrength", 0.62f);
            mat.SetFloat("_FoamLaceScale", 1.75f);
            mat.SetColor("_UnderwaterTint", new Color(0.56f, 0.82f, 0.88f, 1f));

            bool hasPlanarMirror = MaterialHasPlanarMirrorRenderer(mat);
            mat.SetFloat("_UsePlanarReflection", hasPlanarMirror ? 1.0f : 0.0f);
            if (hasPlanarMirror) mat.EnableKeyword(PlanarReflectionKeyword);
            else mat.DisableKeyword(PlanarReflectionKeyword);
            mat.SetFloat("_PlanarReflectionBlend", 0.92f);
            mat.SetFloat("_PlanarReflectionDistortion", 0.045f);
            mat.SetFloat("_LakeWindGustStrength", 0.72f);
            mat.SetFloat("_LakeWindGustScale", 0.058f);
            mat.SetFloat("_ShoreWaveDamping", 0.65f);
            mat.SetColor("_ShallowTintColor", new Color(0.95f, 0.97f, 0.95f, 1f));
            mat.SetFloat("_ShallowTintDepth", 1.2f);
            mat.SetFloat("_ShoreFoamIntensity", 0.48f);
            mat.SetFloat("_ShoreFoamWidth", 0.24f);
            mat.SetColor("_ShoreFoamColor", new Color(0.92f, 0.95f, 0.97f, 1f));
            ApplySyncedUnderwaterMedium(mat, new Color(0.38f, 0.76f, 0.84f, 1f), 0.56f, new Color(0.06f, 0.29f, 0.37f, 1f), 0.50f, 0.68f);
        }

        public static void ApplyForestLakePreset(Material mat)
        {
            // Photorealistic Woodland Emerald Lake: rich pine-green volume scattering + calm mirror bays
            ApplyAlpineLakePreset(mat);
            mat.SetColor("_AbsorptionColor", new Color(0.30f, 0.66f, 0.56f, 1f));
            mat.SetFloat("_AbsorptionDensity", 0.66f);
            mat.SetColor("_ScatterColor", new Color(0.050f, 0.31f, 0.23f, 1f));
            mat.SetFloat("_ScatterIntensity", 0.52f);
            mat.SetColor("_SubsurfaceColor", new Color(0.07f, 0.38f, 0.26f, 1f));
            mat.SetFloat("_SubsurfaceIntensity", 0.30f);
            mat.SetFloat("_ToneConvergence", 0.26f);
            mat.SetFloat("_SwellAmplitude", 0.015f);
            mat.SetFloat("_MicroRippleStrength", 0.068f);
            ConfigureDetailNormalMap(mat, true, 0.95f, 1.65f, 0.38f, 0.11f);
            mat.SetFloat("_LakeWindGustStrength", 0.78f);
            mat.SetColor("_ShallowTintColor", new Color(0.90f, 0.94f, 0.88f, 1f));
            mat.SetFloat("_ShallowTintDepth", 1.5f);
            mat.SetFloat("_ShoreFoamIntensity", 0.40f);
            mat.SetFloat("_ShoreFoamWidth", 0.22f);
            mat.SetFloat("_CausticsIntensity", 0.50f);
            mat.SetFloat("_CausticsShadowGate", 0.38f);
            mat.SetColor("_UnderwaterTint", new Color(0.42f, 0.70f, 0.60f, 1f));
            ApplySyncedUnderwaterMedium(mat, new Color(0.30f, 0.66f, 0.56f, 1f), 0.68f, new Color(0.055f, 0.31f, 0.23f, 1f), 0.54f, 0.52f);
        }

        public static void ApplySunsetMirrorLakePreset(Material mat)
        {
            // Ultra-calm glassy mountain mirror lake catching golden sky & silhouette ridges
            ApplyAlpineLakePreset(mat);
            mat.SetColor("_AbsorptionColor", new Color(0.35f, 0.64f, 0.78f, 1f));
            mat.SetFloat("_AbsorptionDensity", 0.60f);
            mat.SetColor("_ScatterColor", new Color(0.058f, 0.27f, 0.38f, 1f));
            mat.SetFloat("_ScatterIntensity", 0.46f);
            mat.SetColor("_SubsurfaceColor", new Color(0.07f, 0.34f, 0.44f, 1f));
            mat.SetFloat("_SubsurfaceIntensity", 0.24f);
            mat.SetFloat("_ToneConvergence", 0.30f);
            mat.SetFloat("_Smoothness", 0.985f);
            mat.SetFloat("_FresnelF0", 0.02f);
            mat.SetFloat("_FresnelPower", 5.0f);
            mat.SetFloat("_ReflectionIntensity", 1.32f);
            mat.SetFloat("_SwellAmplitude", 0.008f);
            mat.SetFloat("_MicroRippleStrength", 0.036f);
            ConfigureDetailNormalMap(mat, true, 0.85f, 1.55f, 0.28f, 0.07f);
            mat.SetFloat("_WaveTimeScale", 0.55f);
            mat.SetFloat("_PlanarReflectionBlend", 0.96f);
            mat.SetFloat("_PlanarReflectionDistortion", 0.024f);
            mat.SetFloat("_LakeWindGustStrength", 0.82f);
            mat.SetFloat("_ShoreFoamIntensity", 0.40f);
            mat.SetFloat("_ShoreFoamWidth", 0.32f);
            mat.SetFloat("_CausticsIntensity", 0.36f);
            mat.SetFloat("_CausticsShadowGate", 0.44f);
            ApplySyncedUnderwaterMedium(mat, new Color(0.35f, 0.64f, 0.78f, 1f), 0.62f, new Color(0.058f, 0.27f, 0.38f, 1f), 0.44f, 0.44f);
        }

        public static void ApplyIndoorPoolPreset(Material mat)
        {
            ResetLakeOverridesForIndoor(mat);
            mat.SetColor("_AbsorptionColor", new Color(0.64f, 0.91f, 0.985f, 1f));
            mat.SetFloat("_AbsorptionDensity", 0.64f);
            mat.SetColor("_ScatterColor", new Color(0.055f, 0.24f, 0.36f, 1f));
            mat.SetFloat("_ScatterIntensity", 0.24f);
            mat.SetColor("_SubsurfaceColor", new Color(0.10f, 0.50f, 0.68f, 1f));
            mat.SetFloat("_SubsurfaceIntensity", 0.18f);
            mat.SetFloat("_ToneConvergence", 0.24f);
            mat.SetFloat("_RefractionStrength", 1.95f);
            mat.SetFloat("_RefractionEdgeFade", 0.10f);
            mat.SetFloat("_ChromaticAberration", 0.032f);
            mat.SetFloat("_Smoothness", 0.962f);
            mat.SetFloat("_SpecularAntiAliasing", 0.48f);
            mat.SetFloat("_FresnelF0", 0.02f);
            mat.SetFloat("_FresnelPower", 5.0f);
            // Serene architectural blue-glass idle surface (Mochie / THE Swimming Pool feel):
            // Subtle calm dual-scroll shimmer at rest so Hugo-Elias ortho-camera ripples bend lane lines cleanly!
            mat.SetFloat("_ReflectionIntensity", 0.96f);
            mat.SetFloat("_DirectSpecularIntensity", 1.18f);
            mat.SetFloat("_WaveTimeScale", 1.0f);
            mat.SetFloat("_SwellAmplitude", 0.0040f);
            mat.SetFloat("_SwellScale", 1.25f);
            mat.SetFloat("_SwellSpeed", 0.72f);
            mat.SetFloat("_WavePacketContrast", 0.25f);
            mat.SetFloat("_MicroRippleScale", 1.55f);
            mat.SetFloat("_MicroRippleSpeed", 0.68f);
            mat.SetFloat("_MicroRippleStrength", 0.018f);
            mat.SetVector("_MicroRippleDirection", new Vector4(0.08f, 0.05f, 0f, 0f));
            mat.SetFloat("_MicroVertexAmplitude", 0.0008f);
            ConfigureDetailNormalMap(mat, true, 0.85f, 1.45f, 0.26f, 0.014f);
            mat.SetColor("_CausticsTint", new Color(1.0f, 0.93f, 0.82f, 1f));
            mat.SetFloat("_CausticsIntensity", 0.42f);
            mat.SetFloat("_CausticsConservation", 0.65f);
            mat.SetFloat("_CausticsScale", 1.15f);
            mat.SetFloat("_CausticsSpeed", 0.72f);
            mat.SetFloat("_CausticsSharpness", 1.55f);
            mat.SetFloat("_CausticsChromaticSplit", 0.024f);
            mat.SetFloat("_CausticsShallowFade", 0.12f);
            mat.SetFloat("_CausticsDepthFade", 6.5f);
            mat.SetFloat("_CausticsShadowGate", 0.88f);
            mat.SetFloat("_CausticsRippleDistort", 1.15f);
            mat.SetFloat("_CausticsRippleFocus", 1.25f);
            mat.SetFloat("_RippleVertexHeight", 1.15f);
            mat.SetFloat("_InteractChoppiness", 0.30f);
            mat.SetFloat("_RippleNormalStrength", 1.45f);
            mat.SetColor("_RippleFoamColor", new Color(0.92f, 0.97f, 1.0f, 1f));
            mat.SetFloat("_RippleFoamStrength", 0.52f);
            mat.SetFloat("_FoamLaceScale", 1.85f);
            mat.SetColor("_UnderwaterTint", new Color(0.74f, 0.90f, 0.96f, 1f));
            ApplySyncedUnderwaterMedium(mat, new Color(0.66f, 0.89f, 0.985f, 1f), 0.48f, new Color(0.04f, 0.26f, 0.52f, 1f), 0.38f, 0.55f);
        }

        public static void ApplyDeepStillWaterPreset(Material mat)
        {
            ResetLakeOverridesForIndoor(mat);
            mat.SetColor("_AbsorptionColor", new Color(0.28f, 0.58f, 0.68f, 1f));
            mat.SetFloat("_AbsorptionDensity", 0.90f);
            mat.SetColor("_ScatterColor", new Color(0.05f, 0.24f, 0.32f, 1f));
            mat.SetFloat("_ScatterIntensity", 0.42f);
            mat.SetColor("_SubsurfaceColor", new Color(0.07f, 0.36f, 0.46f, 1f));
            mat.SetFloat("_SubsurfaceIntensity", 0.22f);
            mat.SetFloat("_ToneConvergence", 0.28f);
            mat.SetFloat("_RefractionStrength", 0.90f);
            mat.SetFloat("_RefractionEdgeFade", 0.20f);
            mat.SetFloat("_ChromaticAberration", 0.024f);
            mat.SetFloat("_Smoothness", 0.975f);
            mat.SetFloat("_SpecularAntiAliasing", 0.55f);
            mat.SetFloat("_FresnelF0", 0.02f);
            mat.SetFloat("_FresnelPower", 5.0f);
            mat.SetFloat("_ReflectionIntensity", 1.25f);
            mat.SetFloat("_DirectSpecularIntensity", 1.15f);
            mat.SetFloat("_WaveTimeScale", 1.0f);
            mat.SetFloat("_SwellAmplitude", 0.016f);
            mat.SetFloat("_SwellScale", 1.25f);
            mat.SetFloat("_SwellSpeed", 0.75f);
            mat.SetFloat("_WavePacketContrast", 0.55f);
            mat.SetFloat("_MicroRippleScale", 1.55f);
            mat.SetFloat("_MicroRippleSpeed", 0.70f);
            mat.SetFloat("_MicroRippleStrength", 0.052f);
            mat.SetFloat("_MicroVertexAmplitude", 0.003f);
            ConfigureDetailNormalMap(mat, true, 0.90f, 1.55f, 0.32f, 0.06f);
            mat.SetColor("_CausticsTint", new Color(1.0f, 0.92f, 0.78f, 1f));
            mat.SetFloat("_CausticsIntensity", 0.26f);
            mat.SetFloat("_CausticsConservation", 0.70f);
            mat.SetFloat("_CausticsScale", 1.00f);
            mat.SetFloat("_CausticsSpeed", 0.58f);
            mat.SetFloat("_CausticsShadowGate", 0.92f);
            mat.SetFloat("_CausticsRippleDistort", 0.70f);
            mat.SetFloat("_CausticsRippleFocus", 0.80f);
            ApplySyncedUnderwaterMedium(mat, new Color(0.26f, 0.56f, 0.72f, 1f), 1.15f, new Color(0.02f, 0.10f, 0.20f, 1f), 0.45f, 0.48f);
        }

        public static void ApplyIndoorOnsenPreset(Material mat)
        {
            ResetLakeOverridesForIndoor(mat);
            // Warm mineral hot-spring / bathtub water: soft milky-jade translucency + tight gentle bath ripples
            mat.SetColor("_AbsorptionColor", new Color(0.54f, 0.78f, 0.76f, 1f));
            mat.SetFloat("_AbsorptionDensity", 1.10f);
            mat.SetColor("_ScatterColor", new Color(0.24f, 0.44f, 0.42f, 1f));
            mat.SetFloat("_ScatterIntensity", 0.68f);
            mat.SetColor("_SubsurfaceColor", new Color(0.32f, 0.62f, 0.56f, 1f));
            mat.SetFloat("_SubsurfaceIntensity", 0.30f);
            mat.SetFloat("_ToneConvergence", 0.28f);
            mat.SetFloat("_RefractionStrength", 1.45f);
            mat.SetFloat("_RefractionEdgeFade", 0.08f);
            mat.SetFloat("_ChromaticAberration", 0.018f);
            mat.SetFloat("_Smoothness", 0.945f);
            mat.SetFloat("_SpecularAntiAliasing", 0.50f);
            mat.SetFloat("_FresnelF0", 0.02f);
            mat.SetFloat("_FresnelPower", 5.0f);
            mat.SetFloat("_ReflectionIntensity", 1.15f);
            mat.SetFloat("_DirectSpecularIntensity", 1.10f);
            mat.SetFloat("_WaveTimeScale", 0.85f);
            mat.SetFloat("_SwellAmplitude", 0.008f);
            mat.SetFloat("_SwellScale", 2.40f);
            mat.SetFloat("_SwellSpeed", 0.80f);
            mat.SetFloat("_WavePacketContrast", 0.25f);
            mat.SetFloat("_MicroRippleScale", 3.10f);
            mat.SetFloat("_MicroRippleSpeed", 0.78f);
            mat.SetFloat("_MicroRippleStrength", 0.068f);
            mat.SetVector("_MicroRippleDirection", new Vector4(0.08f, 0.05f, 0f, 0f));
            mat.SetFloat("_MicroVertexAmplitude", 0.002f);
            ConfigureDetailNormalMap(mat, true, 1.0f, 1.55f, 0.36f, 0.05f);
            mat.SetColor("_CausticsTint", new Color(1.0f, 0.92f, 0.78f, 1f));
            mat.SetFloat("_CausticsIntensity", 0.22f);
            mat.SetFloat("_CausticsConservation", 0.65f);
            mat.SetFloat("_CausticsScale", 1.45f);
            mat.SetFloat("_CausticsSpeed", 0.55f);
            mat.SetFloat("_CausticsSharpness", 1.35f);
            mat.SetFloat("_CausticsChromaticSplit", 0.012f);
            mat.SetFloat("_CausticsShadowGate", 0.90f);
            mat.SetFloat("_CausticsRippleDistort", 0.85f);
            mat.SetFloat("_CausticsRippleFocus", 0.75f);
            mat.SetFloat("_RippleVertexHeight", 0.65f);
            mat.SetFloat("_InteractChoppiness", 0.18f);
            mat.SetFloat("_RippleNormalStrength", 1.35f);
            mat.SetColor("_RippleFoamColor", new Color(0.92f, 0.96f, 0.95f, 1f));
            mat.SetFloat("_RippleFoamStrength", 0.65f);
            mat.SetFloat("_FoamLaceScale", 2.20f);
            mat.SetColor("_UnderwaterTint", new Color(0.66f, 0.84f, 0.82f, 1f));
            ApplySyncedUnderwaterMedium(mat, new Color(0.56f, 0.82f, 0.80f, 1f), 0.85f, new Color(0.24f, 0.46f, 0.44f, 1f), 0.62f, 0.38f);
        }

        public static void ApplyKoiPondPreset(Material mat)
        {
            ResetLakeOverridesForIndoor(mat);
            // Indoor courtyard koi pond / garden basin: rich emerald-jade absorption, crisp mirror reflections, gentle breeze
            mat.SetColor("_AbsorptionColor", new Color(0.28f, 0.60f, 0.50f, 1f));
            mat.SetFloat("_AbsorptionDensity", 1.15f);
            mat.SetColor("_ScatterColor", new Color(0.06f, 0.28f, 0.20f, 1f));
            mat.SetFloat("_ScatterIntensity", 0.48f);
            mat.SetColor("_SubsurfaceColor", new Color(0.08f, 0.38f, 0.28f, 1f));
            mat.SetFloat("_SubsurfaceIntensity", 0.22f);
            mat.SetFloat("_ToneConvergence", 0.28f);
            mat.SetFloat("_RefractionStrength", 1.35f);
            mat.SetFloat("_RefractionEdgeFade", 0.10f);
            mat.SetFloat("_ChromaticAberration", 0.015f);
            mat.SetFloat("_Smoothness", 0.972f);
            mat.SetFloat("_SpecularAntiAliasing", 0.45f);
            mat.SetFloat("_FresnelF0", 0.02f);
            mat.SetFloat("_FresnelPower", 5.0f);
            mat.SetFloat("_ReflectionIntensity", 1.55f);
            mat.SetFloat("_DirectSpecularIntensity", 1.35f);
            mat.SetFloat("_WaveTimeScale", 0.78f);
            mat.SetFloat("_SwellAmplitude", 0.006f);
            mat.SetFloat("_SwellScale", 2.10f);
            mat.SetFloat("_SwellSpeed", 0.68f);
            mat.SetFloat("_WavePacketContrast", 0.50f);
            mat.SetFloat("_MicroRippleScale", 2.50f);
            mat.SetFloat("_MicroRippleSpeed", 0.65f);
            mat.SetFloat("_MicroRippleStrength", 0.056f);
            mat.SetVector("_MicroRippleDirection", new Vector4(0.10f, 0.06f, 0f, 0f));
            mat.SetFloat("_MicroVertexAmplitude", 0.0015f);
            ConfigureDetailNormalMap(mat, true, 0.90f, 1.55f, 0.32f, 0.055f);
            mat.SetColor("_CausticsTint", new Color(1.0f, 0.92f, 0.78f, 1f));
            mat.SetFloat("_CausticsIntensity", 0.30f);
            mat.SetFloat("_CausticsConservation", 0.65f);
            mat.SetFloat("_CausticsScale", 1.35f);
            mat.SetFloat("_CausticsSpeed", 0.50f);
            mat.SetFloat("_CausticsSharpness", 1.50f);
            mat.SetFloat("_CausticsChromaticSplit", 0.015f);
            mat.SetFloat("_CausticsShadowGate", 0.92f);
            mat.SetFloat("_CausticsRippleDistort", 0.90f);
            mat.SetFloat("_CausticsRippleFocus", 0.85f);
            mat.SetFloat("_RippleVertexHeight", 0.55f);
            mat.SetFloat("_InteractChoppiness", 0.15f);
            mat.SetFloat("_RippleNormalStrength", 1.40f);
            mat.SetColor("_RippleFoamColor", new Color(0.84f, 0.92f, 0.88f, 1f));
            mat.SetFloat("_RippleFoamStrength", 0.35f);
            mat.SetFloat("_FoamLaceScale", 2.10f);
            mat.SetColor("_UnderwaterTint", new Color(0.52f, 0.76f, 0.68f, 1f));
            ApplySyncedUnderwaterMedium(mat, new Color(0.34f, 0.68f, 0.56f, 1f), 0.95f, new Color(0.04f, 0.22f, 0.16f, 1f), 0.52f, 0.42f);
        }

        public static void ApplyMirrorPoolPreset(Material mat)
        {
            ResetLakeOverridesForIndoor(mat);
            // Ultra-calm architectural reflection pool / gallery atrium water feature
            mat.SetColor("_AbsorptionColor", new Color(0.36f, 0.56f, 0.68f, 1f));
            mat.SetFloat("_AbsorptionDensity", 1.00f);
            mat.SetColor("_ScatterColor", new Color(0.04f, 0.16f, 0.24f, 1f));
            mat.SetFloat("_ScatterIntensity", 0.32f);
            mat.SetColor("_SubsurfaceColor", new Color(0.06f, 0.22f, 0.30f, 1f));
            mat.SetFloat("_SubsurfaceIntensity", 0.12f);
            mat.SetFloat("_ToneConvergence", 0.30f);
            mat.SetFloat("_RefractionStrength", 0.95f);
            mat.SetFloat("_RefractionEdgeFade", 0.06f);
            mat.SetFloat("_ChromaticAberration", 0.010f);
            mat.SetFloat("_Smoothness", 0.985f);
            mat.SetFloat("_SpecularAntiAliasing", 0.40f);
            mat.SetFloat("_FresnelF0", 0.02f);
            mat.SetFloat("_FresnelPower", 5.0f);
            mat.SetFloat("_ReflectionIntensity", 1.75f);
            mat.SetFloat("_DirectSpecularIntensity", 1.25f);
            mat.SetFloat("_WaveTimeScale", 0.60f);
            mat.SetFloat("_SwellAmplitude", 0.003f);
            mat.SetFloat("_SwellScale", 1.45f);
            mat.SetFloat("_SwellSpeed", 0.55f);
            mat.SetFloat("_WavePacketContrast", 0.65f);
            mat.SetFloat("_MicroRippleScale", 1.80f);
            mat.SetFloat("_MicroRippleSpeed", 0.50f);
            mat.SetFloat("_MicroRippleStrength", 0.024f);
            mat.SetVector("_MicroRippleDirection", new Vector4(0.05f, 0.03f, 0f, 0f));
            mat.SetFloat("_MicroVertexAmplitude", 0.0005f);
            ConfigureDetailNormalMap(mat, true, 0.85f, 1.50f, 0.25f, 0.025f);
            mat.SetColor("_CausticsTint", new Color(1.0f, 0.91f, 0.76f, 1f));
            mat.SetFloat("_CausticsIntensity", 0.18f);
            mat.SetFloat("_CausticsConservation", 1.0f);
            mat.SetFloat("_CausticsScale", 1.00f);
            mat.SetFloat("_CausticsSpeed", 0.42f);
            mat.SetFloat("_CausticsSharpness", 1.40f);
            mat.SetFloat("_CausticsChromaticSplit", 0.010f);
            mat.SetFloat("_CausticsShadowGate", 0.95f);
            mat.SetFloat("_CausticsRippleDistort", 0.85f);
            mat.SetFloat("_CausticsRippleFocus", 0.70f);
            mat.SetFloat("_RippleVertexHeight", 0.45f);
            mat.SetFloat("_InteractChoppiness", 0.12f);
            mat.SetFloat("_RippleNormalStrength", 1.25f);
            mat.SetColor("_RippleFoamColor", new Color(0.86f, 0.92f, 0.96f, 1f));
            mat.SetFloat("_RippleFoamStrength", 0.25f);
            mat.SetFloat("_FoamLaceScale", 2.00f);
            bool hasPlanarMirror = MaterialHasPlanarMirrorRenderer(mat);
            mat.SetFloat("_UsePlanarReflection", hasPlanarMirror ? 1.0f : 0.0f);
            if (hasPlanarMirror)
            {
                mat.EnableKeyword(PlanarReflectionKeyword);
                mat.SetFloat("_PlanarReflectionBlend", 0.95f);
                mat.SetFloat("_PlanarReflectionDistortion", 0.015f);
            }
            mat.SetColor("_UnderwaterTint", new Color(0.58f, 0.74f, 0.84f, 1f));
            ApplySyncedUnderwaterMedium(mat, new Color(0.44f, 0.64f, 0.76f, 1f), 0.72f, new Color(0.02f, 0.08f, 0.14f, 1f), 0.35f, 0.28f);
        }

        public static void ApplyAegeanSapphireOceanPreset(Material mat)
        {
            // Mediterranean / Greek Cyclades / Capri Royal Sapphire Sea (Jerlov IA):
            // Ultra-pure cobalt-ultramarine deep water + dazzling diamond-sharp summer Meltemi sun glitter!
            ApplyDeepOceanPreset(mat);
            mat.SetColor("_AbsorptionColor", new Color(0.14f, 0.56f, 0.92f, 1f));
            mat.SetFloat("_AbsorptionDensity", 0.40f);
            mat.SetColor("_ScatterColor", new Color(0.025f, 0.19f, 0.46f, 1f));
            mat.SetFloat("_ScatterIntensity", 0.58f);
            mat.SetColor("_SubsurfaceColor", new Color(0.05f, 0.58f, 0.78f, 1f));
            mat.SetFloat("_SubsurfaceIntensity", 0.86f);
            mat.SetFloat("_Smoothness", 0.976f);
            mat.SetFloat("_SpecularAntiAliasing", 0.34f);
            mat.SetFloat("_DirectSpecularIntensity", 1.66f);
            ConfigureDetailNormalMap(mat, true, 1.75f, 2.35f, 0.64f, 0.23f);
            mat.SetColor("_ShallowTintColor", new Color(0.88f, 0.97f, 1.0f, 1f));
            mat.SetFloat("_ShallowTintDepth", 3.4f);
            mat.SetFloat("_CausticsIntensity", 0.86f);
            mat.SetFloat("_CausticsDepthFade", 11.5f);
            mat.SetColor("_UnderwaterTint", new Color(0.28f, 0.68f, 0.94f, 1f));
            if (mat.HasProperty("_OceanMicroCrispness")) mat.SetFloat("_OceanMicroCrispness", 1.35f);
            mat.SetFloat("_OceanFFTBlend", 1.04f);
            mat.SetFloat("_OceanSwellAmplitude", 0.34f);
            mat.SetFloat("_OceanSwellLength", 32.0f);
            mat.SetFloat("_OceanSwellSteepness", 0.38f);
            if (mat.HasProperty("_OceanCrestSharpness")) mat.SetFloat("_OceanCrestSharpness", 0.48f);
            mat.SetFloat("_OceanWhitecapIntensity", 0.92f);
            if (mat.HasProperty("_OceanBubbleStrength")) mat.SetFloat("_OceanBubbleStrength", 0.68f);
            if (mat.HasProperty("_OceanBubbleColor")) mat.SetColor("_OceanBubbleColor", new Color(0.26f, 0.72f, 0.96f, 1.0f));
            if (mat.HasProperty("_OceanTopDownDarken")) mat.SetFloat("_OceanTopDownDarken", 0.46f);
            mat.SetFloat("_OceanSurfIntensity", 1.05f);
            mat.SetFloat("_OceanSurfWidth", 24.0f);
            ApplySyncedUnderwaterMedium(mat, new Color(0.16f, 0.58f, 0.92f, 1f), 0.40f, new Color(0.03f, 0.20f, 0.48f, 1f), 0.56f, 0.92f);
        }

        public static void ApplyGoldenSunsetOceanPreset(Material mat)
        {
            // Pure Water Material Preset — Silk-Glassy Long-Swell Sea (丝绸长涌海 / 落日与蓝调百搭镜面海):
            // Zero baked sky/sun color bias in foam or caustics! Ultra-smooth long swells & high Fresnel reflectance
            // naturally mirror whatever skybox/weather system (CloudSky sunset, blue hour, noon, or default sky) is active!
            ApplyDeepOceanPreset(mat);
            mat.SetColor("_AbsorptionColor", new Color(0.18f, 0.54f, 0.72f, 1f));
            mat.SetFloat("_AbsorptionDensity", 0.46f);
            mat.SetColor("_ScatterColor", new Color(0.036f, 0.19f, 0.30f, 1f));
            mat.SetFloat("_ScatterIntensity", 0.46f);
            mat.SetColor("_SubsurfaceColor", new Color(0.06f, 0.54f, 0.58f, 1f));
            mat.SetFloat("_SubsurfaceIntensity", 0.88f);
            mat.SetFloat("_ToneConvergence", 0.26f);
            mat.SetFloat("_Smoothness", 0.982f);
            mat.SetFloat("_SpecularAntiAliasing", 0.36f);
            mat.SetFloat("_ReflectionIntensity", 1.42f);
            mat.SetFloat("_DirectSpecularIntensity", 1.65f);
            ConfigureDetailNormalMap(mat, true, 1.45f, 2.05f, 0.52f, 0.16f);
            mat.SetColor("_CausticsTint", new Color(1.0f, 0.96f, 0.90f, 1f));
            mat.SetFloat("_CausticsIntensity", 0.62f);
            mat.SetColor("_ShoreFoamColor", new Color(0.96f, 0.98f, 1.0f, 1f));
            mat.SetColor("_RippleFoamColor", new Color(0.94f, 0.97f, 1.0f, 1f));
            mat.SetColor("_ShallowTintColor", new Color(0.95f, 0.98f, 0.96f, 1f));
            if (mat.HasProperty("_OceanMicroCrispness")) mat.SetFloat("_OceanMicroCrispness", 0.92f);
            mat.SetFloat("_OceanFFTBlend", 0.88f);
            mat.SetFloat("_OceanSwellAmplitude", 0.34f);
            mat.SetFloat("_OceanSwellLength", 48.0f);
            mat.SetFloat("_OceanSwellSteepness", 0.34f);
            mat.SetFloat("_OceanSwellSpeed", 1.00f);
            if (mat.HasProperty("_OceanCrestSharpness")) mat.SetFloat("_OceanCrestSharpness", 0.34f);
            mat.SetFloat("_OceanWhitecapIntensity", 0.55f);
            if (mat.HasProperty("_OceanBubbleStrength")) mat.SetFloat("_OceanBubbleStrength", 0.42f);
            if (mat.HasProperty("_OceanBubbleColor")) mat.SetColor("_OceanBubbleColor", new Color(0.32f, 0.68f, 0.78f, 1.0f));
            if (mat.HasProperty("_OceanHorizonSoftness")) mat.SetFloat("_OceanHorizonSoftness", 0.64f);
            if (mat.HasProperty("_OceanTopDownDarken")) mat.SetFloat("_OceanTopDownDarken", 0.44f);
            mat.SetFloat("_OceanSurfIntensity", 0.96f);
            ApplySyncedUnderwaterMedium(mat, new Color(0.20f, 0.56f, 0.74f, 1f), 0.48f, new Color(0.042f, 0.20f, 0.31f, 1f), 0.48f, 0.76f);
        }

        public static void ApplyArcticGlacialOceanPreset(Material mat)
        {
            // Nordic / Iceland / Patagonia Glacial Fjord Sea:
            // Icy pale-cyan glacial melt transmittance + cold steel-slate abyss + razor-crisp capillary chop & snow-white foam!
            ApplyDeepOceanPreset(mat);
            mat.SetColor("_AbsorptionColor", new Color(0.30f, 0.70f, 0.78f, 1f));
            mat.SetFloat("_AbsorptionDensity", 0.52f);
            mat.SetColor("_ScatterColor", new Color(0.032f, 0.18f, 0.24f, 1f));
            mat.SetFloat("_ScatterIntensity", 0.54f);
            mat.SetColor("_SubsurfaceColor", new Color(0.10f, 0.68f, 0.74f, 1f));
            mat.SetFloat("_SubsurfaceIntensity", 0.88f);
            mat.SetFloat("_Smoothness", 0.968f);
            mat.SetFloat("_SpecularAntiAliasing", 0.35f);
            mat.SetFloat("_ReflectionIntensity", 1.28f);
            ConfigureDetailNormalMap(mat, true, 1.85f, 2.45f, 0.74f, 0.25f);
            mat.SetColor("_CausticsTint", new Color(0.88f, 0.96f, 1.0f, 1f));
            mat.SetFloat("_CausticsIntensity", 0.52f);
            mat.SetColor("_ShoreFoamColor", new Color(0.96f, 0.99f, 1.0f, 1f));
            mat.SetColor("_ShallowTintColor", new Color(0.86f, 0.95f, 0.98f, 1f));
            if (mat.HasProperty("_OceanMicroCrispness")) mat.SetFloat("_OceanMicroCrispness", 1.42f);
            mat.SetFloat("_OceanFFTBlend", 1.24f);
            mat.SetFloat("_OceanSwellAmplitude", 0.52f);
            mat.SetFloat("_OceanSwellLength", 34.0f);
            mat.SetFloat("_OceanSwellSteepness", 0.50f);
            if (mat.HasProperty("_OceanCrestSharpness")) mat.SetFloat("_OceanCrestSharpness", 0.72f);
            mat.SetFloat("_OceanWhitecapIntensity", 1.20f);
            if (mat.HasProperty("_OceanBubbleStrength")) mat.SetFloat("_OceanBubbleStrength", 0.92f);
            if (mat.HasProperty("_OceanBubbleColor")) mat.SetColor("_OceanBubbleColor", new Color(0.42f, 0.82f, 0.88f, 1.0f));
            if (mat.HasProperty("_OceanTopDownDarken")) mat.SetFloat("_OceanTopDownDarken", 0.50f);
            mat.SetFloat("_OceanSurfIntensity", 1.22f);
            ApplySyncedUnderwaterMedium(mat, new Color(0.30f, 0.70f, 0.78f, 1f), 0.52f, new Color(0.032f, 0.18f, 0.24f, 1f), 0.56f, 0.64f);
        }

        public static void ApplyEmeraldCoastOceanPreset(Material mat)
        {
            // Big Sur / Kerama / New Zealand Mineral-Rich Emerald Cliff Coast (Jerlov II):
            // Luminous jade-emerald scattering + glowing chartreuse-jade backlit wave-crest SSS & energetic coastal surf!
            ApplyDeepOceanPreset(mat);
            mat.SetColor("_AbsorptionColor", new Color(0.24f, 0.74f, 0.62f, 1f));
            mat.SetFloat("_AbsorptionDensity", 0.48f);
            mat.SetColor("_ScatterColor", new Color(0.042f, 0.32f, 0.25f, 1f));
            mat.SetFloat("_ScatterIntensity", 0.60f);
            mat.SetColor("_SubsurfaceColor", new Color(0.10f, 0.76f, 0.48f, 1f));
            mat.SetFloat("_SubsurfaceIntensity", 1.08f);
            mat.SetColor("_ShallowTintColor", new Color(0.90f, 0.98f, 0.91f, 1f));
            mat.SetFloat("_ShallowTintDepth", 3.2f);
            mat.SetFloat("_CausticsIntensity", 0.68f);
            mat.SetColor("_UnderwaterTint", new Color(0.34f, 0.78f, 0.66f, 1f));
            if (mat.HasProperty("_OceanMicroCrispness")) mat.SetFloat("_OceanMicroCrispness", 1.24f);
            mat.SetFloat("_OceanFFTBlend", 1.20f);
            mat.SetFloat("_OceanSwellAmplitude", 0.56f);
            mat.SetFloat("_OceanSwellLength", 38.0f);
            mat.SetFloat("_OceanSwellSteepness", 0.52f);
            if (mat.HasProperty("_OceanCrestSharpness")) mat.SetFloat("_OceanCrestSharpness", 0.66f);
            mat.SetFloat("_OceanWhitecapIntensity", 1.16f);
            if (mat.HasProperty("_OceanBubbleStrength")) mat.SetFloat("_OceanBubbleStrength", 0.94f);
            if (mat.HasProperty("_OceanBubbleColor")) mat.SetColor("_OceanBubbleColor", new Color(0.34f, 0.84f, 0.72f, 1.0f));
            if (mat.HasProperty("_OceanFoamScatter")) mat.SetFloat("_OceanFoamScatter", 0.66f);
            if (mat.HasProperty("_OceanTopDownDarken")) mat.SetFloat("_OceanTopDownDarken", 0.36f);
            mat.SetFloat("_OceanSurfIntensity", 1.32f);
            mat.SetFloat("_OceanSurfWidth", 30.0f);
            if (mat.HasProperty("_OceanSurfTroughDepth")) mat.SetFloat("_OceanSurfTroughDepth", 0.38f);
            if (mat.HasProperty("_OceanSwashRunup")) mat.SetFloat("_OceanSwashRunup", 5.2f);
            ApplySyncedUnderwaterMedium(mat, new Color(0.24f, 0.74f, 0.62f, 1f), 0.48f, new Color(0.042f, 0.32f, 0.25f, 1f), 0.60f, 0.80f);
        }

        public static void ApplyBioluminescentOceanPreset(Material mat)
        {
            // Authentic Pingtan Nearshore "Blue Tears" Bioluminescent Sea (平潭近岸蓝眼泪):
            // Pure water optics (NEVER touches scene lights/skybox!): deep calm pelagic dark-navy sea with neutral natural foam,
            // while 475nm Noctiluca scintillans algae glow STRICTLY along 2-3 parallel nearshore breaking surf rollers,
            // swash leading rim, rocky reef impacts & active player wading footsteps!
            ApplyDeepOceanPreset(mat);
            mat.SetColor("_AbsorptionColor", new Color(0.10f, 0.30f, 0.48f, 1f));
            mat.SetFloat("_AbsorptionDensity", 0.64f);
            mat.SetColor("_ScatterColor", new Color(0.014f, 0.072f, 0.15f, 1f));
            mat.SetFloat("_ScatterIntensity", 0.44f);
            mat.SetColor("_SubsurfaceColor", new Color(0.04f, 0.44f, 0.62f, 1f));
            mat.SetFloat("_SubsurfaceIntensity", 0.62f);
            mat.SetFloat("_ToneConvergence", 0.22f);
            mat.SetFloat("_Smoothness", 0.976f);
            mat.SetFloat("_SpecularAntiAliasing", 0.36f);
            mat.SetFloat("_ReflectionIntensity", 1.24f);
            mat.SetFloat("_DirectSpecularIntensity", 1.38f);
            mat.SetColor("_CausticsTint", new Color(0.92f, 0.97f, 1.0f, 1f));
            mat.SetFloat("_CausticsIntensity", 0.36f);
            mat.SetColor("_ShoreFoamColor", new Color(0.90f, 0.95f, 0.98f, 1f));
            mat.SetColor("_RippleFoamColor", new Color(0.88f, 0.95f, 0.99f, 1f));
            mat.SetFloat("_RippleFoamStrength", 0.95f);
            mat.SetColor("_UnderwaterTint", new Color(0.16f, 0.42f, 0.60f, 1f));
            mat.SetFloat("_OceanFFTBlend", 0.96f);
            mat.SetFloat("_OceanSwellAmplitude", 0.34f);
            mat.SetFloat("_OceanSwellLength", 36.0f);
            mat.SetFloat("_OceanSwellSteepness", 0.40f);
            if (mat.HasProperty("_OceanCrestSharpness")) mat.SetFloat("_OceanCrestSharpness", 0.42f);
            mat.SetFloat("_OceanWhitecapIntensity", 0.65f);
            if (mat.HasProperty("_OceanBubbleStrength")) mat.SetFloat("_OceanBubbleStrength", 0.45f);
            if (mat.HasProperty("_OceanBubbleColor")) mat.SetColor("_OceanBubbleColor", new Color(0.14f, 0.36f, 0.52f, 1.0f));
            if (mat.HasProperty("_OceanFoamScatter")) mat.SetFloat("_OceanFoamScatter", 0.40f);
            if (mat.HasProperty("_OceanTopDownDarken")) mat.SetFloat("_OceanTopDownDarken", 0.56f);
            mat.SetFloat("_OceanSurfIntensity", 1.24f);
            mat.SetFloat("_OceanSurfWidth", 24.0f);
            if (mat.HasProperty("_OceanBioluminescence")) mat.SetFloat("_OceanBioluminescence", 1.85f);
            if (mat.HasProperty("_OceanBioColor")) mat.SetColor("_OceanBioColor", new Color(0.05f, 0.72f, 1.55f, 1.0f));
            ApplySyncedUnderwaterMedium(
                mat,
                new Color(0.12f, 0.32f, 0.50f, 1f),
                0.64f,
                new Color(0.016f, 0.08f, 0.18f, 1f),
                0.48f,
                0.42f,
                0.58f,
                0.62f,
                0.90f);
        }

        private static bool DrawFoldout(bool state, string title)
        {
            EditorGUILayout.Space(2);
            return EditorGUILayout.Foldout(state, title, true, EditorStyles.foldoutHeader);
        }

        private static void DrawProp(MaterialEditor editor, MaterialProperty[] props, string name, string label, string tooltip = null)
        {
            MaterialProperty p = FindProperty(name, props, false);
            if (p != null)
            {
                if (string.IsNullOrEmpty(tooltip)) editor.ShaderProperty(p, label);
                else editor.ShaderProperty(p, new GUIContent(label, tooltip));
            }
        }
    }
}
