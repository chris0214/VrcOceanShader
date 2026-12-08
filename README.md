# VRCWater System

[![Unity](https://img.shields.io/badge/Unity-2022.3%20BIRP%20Forward-222?logo=unity)](https://unity.com/)
[![VRChat](https://img.shields.io/badge/VRChat-SDK3%20PC%2FPCVR%20(VR%20SPI)-1b73e8)](https://vrchat.com/)
[![Version](https://img.shields.io/badge/Release-v0.19.0-2b82c9)](https://github.com/chris0214/VrcOceanShader/releases)
[![License](https://img.shields.io/badge/License-MIT-38a169)](LICENSE)

面向 **Unity 2022.3 LTS（Built-in Render Pipeline · Forward · Linear）+ VRChat Worlds SDK3（PC / PCVR · Single Pass Instanced）** 的开源写实水体系统。


## 安装方式

### 方式一：导入 `.unitypackage`（推荐）
从 [Release 页面](https://github.com/chris0214/VrcOceanShader/releases) 下载 **`VRCWaterSystem-v0.19.0.unitypackage`**（约 5 MB，零冗余 Demo 场景），拖入 Unity 工程的 **Project** 面板或双击导入即可。
> 提示：请下载 `.unitypackage` 文件，**不要**把 `Source code (.zip)` 直接拖进 Unity；如果 Windows 拖拽无反应，请在 Unity 顶部菜单点击 **`Assets -> Import Package -> Custom Package...`** 选择该文件导入。

### 方式二：源码 / VPM 包安装
下载源码压缩包 **`VRCWaterSystem-v0.19.0-Source.zip`**（或克隆仓库）：
- 先解压再放入 `Assets/VRCWaterSystem/`，或直接作为本地 UPM/VPM 包放到 `Packages/com.vrcwater.system/`（已内置 `package.json`）。

---

## 快速上手

1. **打开水体工坊**：在 Unity 顶部菜单点击 **`VRCWater / 打开水体工坊 (VRCWater Studio)`**（或在 Hierarchy 右键 `VRCWater`），建议直接停靠在 Inspector 侧边栏。
2. **环境体检**：切到 **`检查与导出`** 页签，按提示一键补齐 Linear 色彩空间、场景深度图方向光、反射探针与 VR SPI 设置。
3. **一键新建或转换水体**：
   - **空场景快捷创建**：在工坊首页直接点 **`无垠海洋` / `高山湖泊` / `室内泳池`**，即可在当前视角中心立刻生成完整水体。
   - **自定义创建**：切到 **`创建`** 页签，自由选择风格预设、尺寸与模块，点击 **`在视角中心生成水体`**（每个水体在 `Assets/VRCWaterInstances/` 生成独立材质与模拟图，同场景多水池互不干扰）。
   - **转换自定义网格**：在 Hierarchy 选中你的异形水面 Mesh（如 Blender 导出的湖泊/岩石汤池），点击 **`将选中网格转为 VRCWater 水体`**。
4. **实时调参**：切回 **`调参`** 页签，按 **`外观 / 海浪(波浪) / 交互 / 水下与效果 / 调试`** 分类微调，支持 Edit 模式免 Play 实时预览海洋 FFT 与 3D 蒸汽，Play 模式下与 Udon VM 双向实时同步。
5. **自定义海岸线（海洋）**：在 **`调参 -> 海浪 -> 海岸破浪与 SDF 烘焙`** 点击 **`扫描场景并烘焙海岸 SDF`**，自动适配任意地形与自定义 Mesh 岛屿。

---

## 开源协议

本项目基于 **MIT License** 开源，完整条款见 [LICENSE](LICENSE)。欢迎在商业或非商业 VRChat 地图与 Unity BIRP 项目中自由使用、修改与二次分发。
