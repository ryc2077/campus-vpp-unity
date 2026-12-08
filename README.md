# 校园虚拟电厂 Demo —— Unity URP 重构试验

苏州大学附属中学校园的 Unity URP + ProBuilder 重构试验。

## 这是什么

对着航拍效果图（`reference-aerial.jpg`）和 Blender v6h 总览渲染，用 Unity URP + ProBuilder
把校园重建一遍，并把 Godot 版的全部 VPP 仿真逻辑搬过来，验证 Unity 这条路线能不能跑、
跑得稳不稳、性能是不是比 Godot 版更好。

**这是试验线，不是对现有线的替代。** Blender + Godot 版（`ryc2077/campus-vpp-demo`）
一动不动。数字口径以 E 套为准（2026-11-29 第三轮材料包）：现状日外购 2866.1 kWh、
本研究 2778.3 kWh、日减碳 51.13 kg、年减碳 12,783 kg、年净收益 4,563 元；
峰谷电价 0.5583 / 0.3583 元/kWh；保留线 119.57 kWh（55.61%）。

Demo 是全真模拟，对外一律用“打开/运行/启动模拟”，不用“玩/游戏”。

## 已搬过来的 VPP 逻辑（以 Godot 版 Demo 为蓝本，只读、不改原版）

- 6 个场景：校园总览、光伏屋顶、储能站、教室舒适、充电区 V2G、配电房；场景原地放大飞入，不瞬切。
- 天气五档：晴 / 多云 / 阴 / 雨 / 暴雨（光伏系数 1.00 / 0.75 / 0.45 / 0.30 / 0.15）。
- 时间仿真：96 点典型日（光伏全天约 3400 kWh、峰值约 500 kW；充电靠午间光伏富余，
  放电 18:00–18:45 约 87.8 kWh；保留线 119.57 kWh，SOC 只在 0.5561–1.0 之间调度）。
- 各场景面板与图表（日负荷/光伏/购电/SOC 曲线、教室温度曲线）、地下电缆模式（5 条电缆 +
  管沟 + 井 + 走向小图）、画质四档（含核显档：实时阴影全关、只用烘焙光照、渲染倍率 0.5）。
- 相机：轨道 + 飞入（强 ease-out 三次方，弧线 el +0.13、dist +26m，单段 1000ms）；
  Godot 的 az 在 Unity 里须做南北镜像换算（az' = π - az），否则总览相机落在北侧，与
  v6h 航拍（南侧高空朝北看）呈镜像——已修正并数值验算过。

## 目标效果

- 参考图：航拍效果图，相机南向偏东高空斜视，高度角约 40–45°，太阳正午偏南，影子朝北。
- 对照：Blender v6h 总览渲染（`campus-stage3-aerial-v6h.png`）。
- 布局与尺寸以《参考图拆解与重建规格》与 .blend 实测为准：跑道 176×92、教学五翼约 88×17、
  塔约 28×28 高 32、体育馆约 100×16、餐厅约 60×55（中心 124,105）、宿舍约 43×15、
  池塘约 54×26。注意：.blend 实测与规格有几处出入（餐厅/报告厅北移 10–15m），以 .blend 为准。

## 工程结构

```
Unity/CampusVPPUnity/     Unity 工程（URP 17.3.0 + ProBuilder 6.1.4）
  Packages/manifest.json  包清单
  Assets/Scripts/Editor/  程序化建场景脚本（ProBuilder API，CI 可批处理）
  Assets/Scripts/Runtime/ VPP 运行时：仿真引擎、天气、画质、UI、图表、面板、
                          相机、细节场景、地下模式、3D 标签、教室模型、主控制器
  Assets/Scenes/          生成的场景（由脚本生成，CI 里现建）
stub-check/               本地 C# 编译检查（无 Unity 也能验；.NET 8 + 桩 API）
.github/workflows/        GitHub Actions：生成场景、渲染截图、编 Windows 播放器
```

## 构建

GitHub Actions（game-ci/unity-builder）编 Windows 播放器，tag `v*` 时挂 Release。
需要先在仓库 Secrets 里配好 Unity 许可证（见 `.github/workflows/unity-build.yml` 注释）。

**当前阻塞：Unity 许可证。** CI 与本地构建都需要 Unity 许可证（Personal 免费版即可），
须由仓库所有者本人办理：本机装 Unity Hub → 登录 Unity ID → Preferences → Licenses →
Add → Get a free personal license → 激活后立即在 Hub 里退出登录（归还席位）→ 把
`.ulf` 文件全文存进仓库 Secrets（`UNITY_LICENSE`，另加 `UNITY_EMAIL` / `UNITY_PASSWORD`）。
`.ulf` 路径：Windows `C:\ProgramData\Unity\Unity_lic.ulf`、
macOS `/Library/Application Support/Unity/Unity_lic.ulf`、
Linux `~/.local/share/unity3d/Unity/Unity_lic.ulf`。
在许可证到位之前，CI 构建无法跑；本地只能做 C# 编译检查（见下）。

## 本地编译检查（无 Unity）

```bash
cd stub-check
DOTNET_CLI_TELEMETRY_OPTOUT=1 ~/.dotnet/dotnet build stub-check.csproj -p:IncludeRuntime=true
```

用 .NET 8 + 桩 API 编全部编辑器与运行时脚本，只拦拼写错误、缺失 using、签名不匹配；
数值与运行时行为以 Unity 编辑器与 CI 构建为准。注意：Roslyn 会把单个缺失类型
（如 `ParticleSystemRenderer`）的连带报错压掉——修掉一个错后要重编，看有没有新错冒出来。

## 现状（2026-12-08）

- [x] 仓库骨架（公开仓库，已确认 Public）
- [x] 程序化建场景脚本（校园：楼、跑道、路、池塘、树约 970 棵、草 12000 丛）
- [x] 全部 VPP 逻辑移植（仿真、天气、画质、UI、图表、面板、相机、细节、地下、标签、教室）
- [x] 本地 C# 编译检查通过（0 警告 0 错误，含一次探针验证：故意写错能被拦住）
- [ ] Unity 许可证（阻塞 CI，须本人办理，见上）
- [ ] CI 航拍截图与 v6h 图并排对比（等许可证）
- [ ] Windows 播放器挂 Release（等许可证）
- [ ] 真机验证：L14 核显与 3050 双击运行、帧率看 perf.log

## 已知缺口（发版后补）

- 背景林带只做了远景底面、没布远景树（343 株在地面外）；路灯 44 盏、车辆 10 辆未建；
  大美轩屋顶梯房位置未单独提取；草按 Godot Demo 量 12000 丛（.blend 实测 8362 丛）。
- 天空盒 / 云贴图 / 雾衰减 / 太阳绝对亮度是近似移植，须渲染探针核对。
- 按压弹簧与面板进出场动效、液态玻璃未移植（功能不受影响）。

Godot 版已知数：总面约 1320 万、Draw Call 约 1650、exe 228MB、.pck 142MB。
