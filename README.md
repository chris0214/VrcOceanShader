# VRCWater System

[![Unity](https://img.shields.io/badge/Unity-2022.3%20BIRP%20Forward-222?logo=unity)](https://unity.com/)
[![VRChat](https://img.shields.io/badge/VRChat-SDK3%20PC%2FPCVR%20(VR%20SPI)-1b73e8)](https://vrchat.com/)
[![Version](https://img.shields.io/badge/Release-v0.19.0-2b82c9)](https://github.com/chris0214/VrcOceanShader/releases)
[![License](https://img.shields.io/badge/License-MIT-38a169)](LICENSE)

面向 **Unity 2022.3 LTS（Built-in Render Pipeline · Forward · Linear）+ VRChat Worlds SDK3（PC / PCVR · Single Pass Instanced）** 的开源写实水体系统。

100% 净室自研代码与程序化资产，基于 **MIT License** 开源，零 Compute Shader、零 GPU 回读、零 Post-Processing v2 依赖，专注 **写实海洋、自然湖泊、室内泳池与静水** 三大水体类型。

---

## 核心特性

### 1. 写实海洋（3 级联实时 FFT + 16 层同步涌浪 + 海岸破浪）
- **纯片元 3 级联实时 TMA / Hasselmann FFT**：无需 Compute Shader，直接通过 `VRCGraphics.Blit` 运行三套独立物理色散级联——**级联 A 大涌（`128² @ 237m`）+ 级联 B 风浪（`128² / 256² / 512² / 1024² @ 46m`）+ 级联 C 独立短波（`128² @ 9.3m`）**，支持自由调节海域水深（TMA 有限水深色散）与涌浪凝聚度（Hasselmann 分频方向扩展）。
- **2~16 层可定制锐利涌浪（CPU / GPU 1:1 同步）**：多向 Trochoidal + 二阶斯托克斯（Stokes 2nd-Order）尖峰塑形，同时驱动水面顶点、水下水线与多人浮力；UdonSharp 端内置波浪表预缓存与 **2×2 拉格朗日雅可比解析 `dh/dt`**，极省 Udon VM 开销。
- **双层泡沫光学与远海抗闪烁**：表层白帽（顺风拖尾平流 + 粗糙度 + 逆光次表面透光）叠加复合在水面折射层之下的**水下青绿潜泡云团** + 双相位 FlowMap 连续平流；配备硬件 8× 各向异性 `SampleGrad`、六边形远海去平铺、陡坡高光自遮蔽、风向拉长 Cox-Munk 碎钻阳光大道与俯视深海压暗反差。
- **8 套海洋水色风格 + 8 套海浪规模预设**：水色与浪形完全解耦自由组合，**绝不篡改场景灯光、天空盒或雾效**；包含 **蔚蓝太平洋、马尔代夫玻璃海、北大西洋风暴海、爱琴海宝石蓝、丝绸长涌海、极地冰川海、翡翠礁岸海、蓝眼泪海岸**，以及 **镜面静海 → 超级大风暴** 8 档海浪与 **蒲福 0~10 级** 平滑过渡（Play 模式 3~4 秒无相位倒流渐变）。
- **混合 Terrain + Mesh 一键海岸 SDF 烘焙 & 退潮湿沙**：自动扫描场景中的 Unity Terrain 与任意自定义 Mesh 岛屿/礁石，通过 $O(N)$ 精确欧氏距离变换生成海岸距离场与水深图，驱动多波列近岸卷浪、冲滩蕾丝与仅贴合沙滩的退潮湿沙（不误染栈桥、船只或角色）。

### 2. 自然湖泊（原生 VR 平面镜倒影）
- 原生集成 `VRCMirrorReflection` 左右眼立体平面镜倒影（自动保护自定义水体 Shader 不被覆写），搭配湖面阵风波包、浅滩消浪、矿物透色与柔和岸边细沫；内置 **高山翠湖、森林碧湖、暮光镜湖** 3 套预设。

### 3. 室内泳池与静水（水下仰拍深度 + 120Hz 波动交互）
- **水下仰拍连续深度相机 + 120Hz Hugo-Elias 2D 波动方程**：从水下向上正交拍摄并硬件裁切水面以上干衣物/上半身，消除静止木箱同心杂纹；`120Hz` 双子步亚音速传播让推浪与划水涟漪自然涌到第一人称视野前方，搭配双帧液态玻璃法线与分级克制水花。
- 内置 **阳光泳池、温泉泡池、庭院锦鲤池、建筑镜面池、深邃静池** 5 套预设；温泉预设自带离线烘焙 `64³` 真 **3D 体积光线步进蒸汽**（太阳自阴影 + 走水尾迹拨散 + 自由配色）。

### 4. 水下视角、浮力、干船舱与空间水声
- **水下光学与无缝水线**：零 PPv2 依赖的水下体积着色器，提供与实时波浪严格锁定的弯曲水线、14 步船体阴影丁达尔光束、3D 海洋浮尘、水底色散焦散与出水镜头水珠（水上自动关闭水下抓屏零开销）。
- **风暴防淹没角色浮力 & 多浮筒道具浮力**：支持角色随海浪起伏漂浮（含 4 套手感预设：柔和真实 / 实时贴浪 / 风暴锁头不淹没 / 水面专用禁下潜）、Space 跳跃与 3D 游泳；多浮筒阿基米德道具浮力兼容 `VRCPickup` + `VRCObjectSync`。
- **干船舱 `CutMask` 与双通道半潜玻璃窗**：支持船舱/水下干房间硬件模板挖空不漏水、跨水线无缝 `AquariumSide` 玻璃观景窗与水下体积聚光灯。
- **默认静音 3D 空间水声框架**：零内置合成音效，在工坊直接拖入实录 WAV/OGG 即可启用岸线最近点追踪、立体声海浪与干舱自动隔音。
- **DX11 采样器安全预算**：全功能同时开启（海洋 3 级联 + 平面镜 + 自定义焦散 + 交互 + 细节法线 + 深度 + 阴影 + VR SPI）经 FXC 反汇编实测仅占 **`12/16` 硬件采样器**，无编译越界风险，并全量补齐 DXVK / Proton 安全防护。

---

## 环境要求

| 项目 | 要求 |
|---|---|
| **Unity** | `2022.3.22f1`（或其他 `2022.3 LTS`） |
| **渲染管线** | Built-in Render Pipeline (BIRP · Forward) |
| **色彩空间** | **Linear**（Gamma 会导致水色与高光发白） |
| **VRChat SDK** | `com.vrchat.worlds >= 3.7.0`（含 UdonSharp） |
| **目标平台** | PC / PCVR（支持 Desktop、VR Single Pass Instanced 与原生镜子；不含 Quest 移动端） |

---

## 安装方式

### 方式一：导入 `.unitypackage`（推荐）
从 Release 下载 **`VRCWaterSystem-v0.19.0.unitypackage`**（仅约 5 MB，零冗余 Demo 场景），直接拖入 Unity 工程即可使用。

### 方式二：源码 / VPM 包安装
下载源码压缩包 **`VRCWaterSystem-v0.19.0-Source.zip`**（或克隆仓库）：
- 解压到 `Assets/VRCWaterSystem/`，或直接作为本地 UPM/VPM 包放到 `Packages/com.vrcwater.system/`（已内置 `package.json`）。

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

## 性能与模块按需配置（PC / PCVR）

| 使用场景 | 推荐配置 | 说明 |
|---|---|---|
| **镜面水景 / 观赏池** | 仅水面光学 + 焦散（关闭交互/水下/蒸汽） | 零 Udon、零模拟 RT，极轻量 |
| **浴缸 / 温泉池** | 水面 + 室内池轮廓波动 + 3D 体积蒸汽 | 单个 12 面体积盒，支持 Edit 实时预览 |
| **室内泳池** | 水面 + 512² 水下深度相机 + 120Hz 波动 + 水下丁达尔 + 游泳 | 玩家离开水池 4 秒自动休眠零开销 |
| **高山湖泊** | 湖泊预设 + VR 平面镜倒影 + 耦合 SWE 尾迹（512²/1024²） | 随身滑动窗口，支持双层嵌套 |
| **写实开放海洋** | 3 级联 FFT（性能档 `256²` / 高清档 `512²` / 极清 `1024²`）+ 同步涌浪 + 海岸 SDF | 干地玩家与未开启的蓝眼泪/远岸分支自动零开销早退 |

---

## 可选零依赖生态适配

- **CloudSky / CloudSkyLite**：在海洋工坊点击 **`从 CloudSky 天空同步风向与风级`** 即可读取天空风场，着色器也会自动响应云影与日出日落太阳高度门控（未安装 CloudSky 时完全零依赖独立运行）。
- **自定义水声**：`VRCWaterSpatialAudio` 默认 100% 静音，按需将自己录制的 WAV/OGG 拖入 **`水下与效果 -> 3D 空间水声 -> 音频槽`** 即可。

---

## 目录结构

```text
VRCWaterSystem/
├── Shaders/              # 15 份核心 .shader + 7 份共享 .cginc 物理模块
│   ├── Core/             # 光学 BSDF、焦散、波浪、交互、湿润表面、共享水下介质
│   ├── Ocean/            # 3 级联 TMA/Hasselmann FFT、海洋波浪库、海岸烘焙与退潮湿沙
│   ├── Interaction/      # 耦合浅水 SWE、室内池波动与深度覆盖、折射水花、3D 体积蒸汽
│   └── Underwater/       # 水下体积、干船舱 CutMask、半潜玻璃窗、水下体积聚光灯
├── Udon/                 # 6 份 UdonSharp 运行时脚本 + 预编译 .asset + asmdef
├── Editor/               # 6 份核心编辑器脚本（水体工坊、125 项材质面板、多池构建、海岸烘焙与空间水声）
├── Textures/             # 共享预烘焙核心纹理、蝶形 LUT (128..1024) 与水花图集
├── package.json          # UPM / VPM 包清单 (com.vrcwater.system)
├── README.md             # 项目说明
└── LICENSE               # MIT License
```

---

## 开源协议

本项目基于 **MIT License** 开源，完整条款见 [LICENSE](LICENSE)。欢迎在商业或非商业 VRChat 地图与 Unity BIRP 项目中自由使用、修改与二次分发。
