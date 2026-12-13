# VRCWater System

[![Unity](https://img.shields.io/badge/Unity-2022.3%20BIRP%20Forward-222?logo=unity)](https://unity.com/)
[![VRChat](https://img.shields.io/badge/VRChat-SDK3%20PC%2FPCVR%20(VR%20SPI)-1b73e8)](https://vrchat.com/)
[![Version](https://img.shields.io/badge/Release-v1.0.0-2b82c9)](https://github.com/chris0214/VrcOceanShader/releases)
[![License](https://img.shields.io/badge/License-MIT-38a169)](LICENSE)

面向 **Unity 2022.3 LTS（Built-in Render Pipeline · Forward · Linear）+ VRChat Worlds SDK3 3.9.0 或更新版本（PC / PCVR · Single Pass Instanced）** 的开源写实水体系统。
感谢龙娘GPT6.3Astra协助DEBUG

## v1.0.0 昼夜切换与升级

- 使用 Unity 2022.3.22f1、VRChat Worlds SDK 3.10.6 验证。使用旧版 SDK 的项目请先备份并升级，保留原来安装的位置，避免同时安装两份。
- 带有 `VRCWaterZone` 的水域默认会向本地玩家相机请求深度图。深度图用来判断水底离水面多远。它缺失或与可见水面冲突时，水面会按材质的 `_FallbackDepth` 计算，不需要专门加月光。只有水面材质的场景也能使用备用水深。
- 深度图不可用期间，岸线渐隐、折射避让和水底焦散可能变得不准确。若地图已有独立的相机深度管理，在各水域关闭 `Request Screen Depth` 即可。夜间散射可用「夜间环境光下限」调整，设为 0 关闭补光。
- 旧场景若有湿润材质，请在工坊选对水体，选中对应物体，重新点击「应用湿润水线」。不同水域请使用独立材质。外接的全局特效仍可能共用最近更新的水体数据。
- 验收时请固定环境亮度，让太阳从地平线上方转到下方再转回，比较左右眼、岸边和真实遮挡物。桌面渲染和着色器编译不能代替头显验证。

## 安装方式

### 方式一：导入 `.unitypackage`（推荐）
从 [Release 页面](https://github.com/chris0214/VrcOceanShader/releases) 下载 **`VRCWaterSystem-v1.0.0.unitypackage`**（约 5 MB，零冗余 Demo 场景），拖入 Unity 工程的 **Project** 面板或双击导入即可。
> 提示：请下载 `.unitypackage` 文件，**不要**把 `Source code (.zip)` 直接拖进 Unity；如果 Windows 拖拽无反应，请在 Unity 顶部菜单点击 **`Assets -> Import Package -> Custom Package...`** 选择该文件导入。

### 方式二：源码 / VPM 包安装
下载源码压缩包 **`VRCWaterSystem-v1.0.0-Source.zip`**（或克隆仓库）：
- 先解压再放入 `Assets/VRCWaterSystem/`，或直接作为本地 UPM/VPM 包放到 `Packages/com.vrcwater.system/`（已内置 `package.json`）。

---

## 快速上手

1. **打开水体工坊**：在 Unity 顶部菜单点击 **`VRCWater / 打开水体工坊 (VRCWater Studio)`**（或在 Hierarchy 右键 `VRCWater`），建议直接停靠在 Inspector 侧边栏。
2. **环境体检**：切到 **`检查与导出`** 页签，检查 Linear 色彩空间、场景深度图来源、反射探针与 VR 双眼渲染设置。
3. **一键新建或转换水体**：
   - **空场景快捷创建**：在工坊首页直接点 **`无垠海洋` / `高山湖泊` / `室内泳池`**，即可在当前视角中心立刻生成完整水体。
   - **自定义创建**：切到 **`创建`** 页签，自由选择风格预设、尺寸与模块，点击 **`在视角中心生成水体`**（每个水体在 `Assets/VRCWaterInstances/` 生成独立材质与模拟图）。
   - **转换自定义网格**：在 Hierarchy 选中你的异形水面 Mesh（如 Blender 导出的湖泊/岩石汤池），点击 **`将选中网格转为 VRCWater 水体`**。
4. **实时调参**：切回 **`调参`** 页签，按 **`外观 / 海浪(波浪) / 交互 / 水下与效果 / 调试`** 分类微调，支持 Edit 模式免 Play 实时预览海洋 FFT 与 3D 蒸汽，Play 模式下与 Udon VM 双向实时同步。
5. **自定义海岸线（海洋）**：在 **`调参 -> 海浪 -> 海岸破浪与 SDF 烘焙`** 点击 **`扫描场景并烘焙海岸 SDF`**，自动适配任意地形与自定义 Mesh 岛屿。

---

## 开源协议

本项目基于 **MIT License** 开源，完整条款见 [LICENSE](LICENSE)。欢迎在商业或非商业 VRChat 地图与 Unity BIRP 项目中自由使用、修改与二次分发。
