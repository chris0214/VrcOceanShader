# Changelog

## v1.0.4-rc.2

- Store signed bank heights for terrain and mesh shorelines. Filter partial coverage and blend into fallback distances at gaps. Keep the observed water path for absorption at the trace limit.
- Offer 1024, 2048 (default) and 4096 lake maps, showing cell spacing before baking. Reduce temporary CPU allocations during capture and packing.
- RC.1 maps and existing materials still load. Re-bake once to capture the dry bank and enable the new resolution.

## v1.0.4-rc.1 (2026-12-18)

- Bake a dedicated per-lake elevation and coverage texture from Terrain and opaque meshes in Studio. The default high setting uses 1024² texels and 48 steps. Standard uses 512² and 24 steps.
- Trace the static bed from the surface or each submerged eye when camera depth is unavailable. Auto preserves valid camera depth. Green in the underwater diagnostic indicates a bed hit.
- Keep unbaked scenes, serialized object references, Udon, weather and lighting unchanged. Rebuild the map after moving the lake or editing its bed. This preview needs PCVR field testing.

## v1.0.3 (2026-12-17)

- Check the size of the GPU depth texture, including stereo arrays, to reject the 16x16 placeholder seen when directional shadows disappear. Valid close geometry keeps its measured depth.
- Restore distance-based underwater fog using the existing volume and fallback limits when depth is unavailable. No light or sky changes are required.
- With Request Screen Depth enabled, recheck local camera depth flags every two seconds and add only a missing depth bit. Keep other camera flags intact.
- Initialize the weather slope on every path to avoid a Direct3D compiler warning with strict shader builds.

## v1.0.2 (2026-12-15)

- Add optional weather controls for rain ripples, wind-driven waves and reflection roughness on pools, lakes and the ocean.
- Leave the local water settings in control when weather sync is disabled. Snow alone does not create rain ripples.

## v1.0.1 (2026-12-14)

- Reject invalid near-plane and placeholder depth samples when looking at submerged geometry. Limit estimated travel to the water volume and keep nearby real objects visible.
- Share the adjustable night-time ambient floor between surface and underwater views. Preserve the direct-light gate for sun shafts and caustics.
- Reduce foreground darkening in lakes and pools when the camera depth texture is unavailable. Keep authored manual depth and open-ocean fallback distances.
- Add an underwater depth-source diagnostic and expose both fallback controls in VRCWater Studio.

## v1.0.0 (2026-12-13)

- Keep visible water when scene depth is missing or incorrectly reports a surface in front of the lake. Water zones request screen depth independently of sunlight. Added optional night scattering and per-eye planar reflection checks.
- Bind interaction and FFT inputs to each standard rig's materials. Maintain temporal swell phase during sea-state changes. Crossfade foam details at flow wrap and correct underwater spotlight scattering.
- Keep mesh size and swell speed consistent after quality changes and bounds alignment. Tie wet materials to their source water. Share dry cabin shape checks across movement, audio and interaction.
- Check that all six Udon programs load after compilation. Requires VRChat Worlds SDK 3.9.0 or newer. Tested with Unity 2022.3.22f1 and Worlds 3.10.6.
- PCVR client validation and multiplayer testing remain pending.

## v0.19.0 (2026-12-03)

### Highlights
- **3-Cascade Real-Time TMA / Hasselmann Ocean FFT**: Independent Cascade A (`128² @ 237m`), Cascade B (`128² / 256² / 512² / 1024² @ 46m`), and Cascade C (`128² @ 9.3m`) with Bouws TMA finite-depth dispersion and frequency-dependent directional spreading.
- **16-Layer Customizable Trochoidal / Stokes Ocean Swells**: 2–16 configurable wave layers with sharpness control, 1:1 CPU/GPU synchronization, pre-cached wave invariants, and single-pass 2×2 Lagrangian Jacobian analytical `dh/dt` (~9–10× faster Udon buoyancy queries).
- **Dual-Layer Ocean Foam & Optics**: Surface whitecaps with downwind advection, foam roughness and backlit scatter + submerged teal-green bubble layer under the reflection layer + dual-phase FlowMap advection + steep-slope specular self-shadowing + wind-aligned Cox-Munk glitter + horizon softening + top-down deep contrast.
- **DX11 16-Sampler Safety, Wave Occlusion & Performance**: Shared samplers (`UNITY_DECLARE_TEX2D_NOSAMPLER`) and packed crest height cut worst-case Pass 1 VR SPI usage to `12/16` hardware DX11 samplers (17 textures) with hardware 8× anisotropic `SampleGrad` and full DXVK/Proton `pow` guards; unified `VRCWater_ComputeShoreContactDepth` prevents distant above-water land/islands behind foreground waves from collapsing shoreline fade alpha to zero while preserving crisp shallow-shore feathering.
- **8 Ocean Styles & 8 Sea-State Presets**: Decoupled water styles (including `蓝眼泪海岸`) and smooth Beaufort 0–10 / 8 sea-state morphs with phase-safe `oceanSwellSpeed = 1.0`, zero lighting/skybox mutation, and `-92%` morph H0 GPU overhead.
- **Clean Lightweight Studio & Material Inspector (Zero Demo Bloat)**: Redesigned `VRCWaterControlWindow` (`调参 / 创建 / 检查与导出` with 5 context-aware sub-tabs, equal-width preset grids, 1-click ocean/lake/pool creation directly in your own scene, `BeginChangeCheck` guards, Play-Mode live Udon VM sync, and automatic `M_OceanFFT.mat` snapshot/restore) and de-cluttered `VRCWaterSurfaceGUI` (`125/125` Shader↔GUI parity).
- **Complete Indoor Pool, Lake, Underwater & Dry Cabin Suite**: 512² bottom-up continuous-depth 120Hz Hugo-Elias indoor pool interaction, VR stereo planar lake reflections, CutMask dry cabins, two-pass seamless AquariumSide glass windows, 14-step shadowed God Rays, 3D volumetric steam, storm-proof player buoyancy, and silent-by-default 3D spatial water audio framework.
