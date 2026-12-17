# VRCWater System

[![Unity](https://img.shields.io/badge/Unity-2022.3%20BIRP%20Forward-222?logo=unity)](https://unity.com/)
[![VRChat](https://img.shields.io/badge/VRChat-SDK3%20PC%2FPCVR%20(VR%20SPI)-1b73e8)](https://vrchat.com/)
[![Version](https://img.shields.io/badge/Release-v1.0.3-2b82c9)](https://github.com/chris0214/VrcOceanShader/releases)
[![License](https://img.shields.io/badge/License-MIT-38a169)](LICENSE)

面向 **Unity 2022.3 LTS（Built-in Render Pipeline · Forward · Linear）+ VRChat Worlds SDK3 3.9.0 或更新版本（PC / PCVR · Single Pass Instanced）** 的开源写实水体系统。

**[v1.0.3 · 夜间水下雾修复](https://github.com/chris0214/VrcOceanShader/releases/tag/v1.0.3)**

太阳强度降到 0 时，水体会在缺少有效深度图的情况下估算水下雾量。无需为水体额外添加灯光。

**[v1.0.2 · 雨圈、风浪与水面反射](https://github.com/chris0214/VrcOceanShader/releases/tag/v1.0.2)**

在水面材质中开启「跟随心雨 / 凛冬」，即可让雨圈、风浪和水面反射随天气变化。只有降雨会触发雨圈。

泳池、湖泊和海洋支持天气联动。天气联动只作用于水面。

由龙娘ChatGPT6.3Astra 协助DEBUG~爱你喵

## v1.0.3 昼夜切换与升级

- 太阳强度可以降到 0，水体不会修改天空或灯光。保留水域组件 `VRCWaterZone` 的 `Request Screen Depth` 勾选。水域启用时会请求玩家相机深度，并每 2 秒复查，缺少深度标志时才补上。其他系统管理相机深度时可取消勾选，水体不会清除已有标志。
- 在 Direct3D 11 下，水体直接检查显卡绑定的深度图尺寸。全黑、全白或长宽都不超过 16 像素的占位图会触发备用计算。水下抬头时按到水面的距离估算，低头时受水下区域边界和「水下备用距离」限制。该值默认 18 米，可在工坊的「水下与效果」中调整。
- 夜间环境光下限同时用于水面正反两面和水下。旧场景如有自定义值，请在工坊「外观」里重新调整一次，确保水面和水下材质一致。
- 湖泊和泳池在自动深度失效时，近处最多按 0.35 米水程估算吸收，视距从 8 米到 40 米时逐渐恢复到材质的备用水深。这个估计无法分辨真实的浅滩和深坑。「近处备用水深上限」设为 0 可恢复原有备用值。手动关闭场景深度和海洋模式不使用这项限制。
- 「水深热力」用于从岸上看水面。蓝到黄表示浅到深，红色表示正在用备用水深。要检查水下，请选回「正常渲染」，在工坊「调参 → 调试」勾选「显示水下深度来源」，潜入水中朝湖底看。蓝绿色表示采样通过检查，橙色表示使用备用距离。天空和过远的物体也可能显示橙色。测试完请关闭。

- 使用 Unity 2022.3.22f1、VRChat Worlds SDK 3.10.6 验证。使用旧版 SDK 的项目请先备份并升级，保留原来安装的位置，避免同时安装两份。
- 只有水面材质的场景也能使用备用水深。缺失真实深度时，岸线渐隐、折射避让、近物雾量和水底焦散可能不准确。尺寸正常但内容过期的深度图仍可能通过检查。「夜间环境光下限」设为 0 可关闭补光。
- 旧场景若有湿润材质，请在工坊选对水体，选中对应物体，重新点击「应用湿润水线」。不同水域请使用独立材质。外接的全局特效仍可能共用最近更新的水体数据。
- 验收时请固定环境亮度，让太阳从地平线上方转到下方再转回，比较左右眼、岸边和真实遮挡物。桌面渲染和着色器编译不能代替头显验证。

## 安装方式

### 方式一：导入 `.unitypackage`（推荐）
从 [Release 页面](https://github.com/chris0214/VrcOceanShader/releases) 下载 **`VRCWaterSystem-v1.0.3.unitypackage`**（约 5 MB，零冗余 Demo 场景），拖入 Unity 工程的 **Project** 面板或双击导入即可。
> 提示：请下载 `.unitypackage` 文件，**不要**把 `Source code (.zip)` 直接拖进 Unity；如果 Windows 拖拽无反应，请在 Unity 顶部菜单点击 **`Assets -> Import Package -> Custom Package...`** 选择该文件导入。

### 方式二：源码 / VPM 包安装
下载源码压缩包 **`VRCWaterSystem-v1.0.3-Source.zip`**（或克隆仓库）：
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
