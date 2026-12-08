# 校园虚拟电厂 Demo —— Unity URP 重构试验

苏州大学附属中学校园的 Unity URP + ProBuilder 重构试验。

## 这是什么

对着航拍效果图（`reference-aerial.jpg`）和 Blender v6h 总览渲染，用 Unity URP + ProBuilder
把校园重建一遍，验证 Unity 这条路线能不能跑、跑得稳不稳、性能是不是比 Godot 版更好。

**这是试验线，不是对现有线的替代。** Blender + Godot 版（`ryc2077/campus-vpp-demo`）
一动不动；VPP 仿真逻辑（图表、天气系统、6 场景、地下电缆）不在本轮范围内，先证明
Unity URP 能把校园本身跑起来再谈移植。

## 目标效果

- 参考图：航拍效果图，相机南向偏东高空斜视，高度角约 40–45°，太阳正午偏南，影子朝北。
- 对照：Blender v6h 总览渲染（`campus-stage3-aerial-v6h.png`）。
- 布局与尺寸以《参考图拆解与重建规格》为准：跑道 176×92、教学五翼约 88×17、塔约 28×28 高 32、
  体育馆约 100×16、餐厅约 60×55、宿舍约 43×15、池塘约 54×26。

## 工程结构

```
Unity/CampusVPPUnity/     Unity 工程（URP + ProBuilder）
  Packages/manifest.json  包清单
  Assets/Scripts/Editor/  程序化建场景脚本（ProBuilder API，CI 可批处理）
  Assets/Scenes/          生成的场景（由脚本生成）
.github/workflows/        GitHub Actions：生成场景、渲染截图、编 Windows 播放器
```

## 构建

GitHub Actions（game-ci/unity-builder）编 Windows 播放器并挂 Release。
需要先在仓库 Secrets 里配好 Unity 许可证（见 `.github/workflows/build.yml` 注释）。

## 现状

- [ ] 仓库骨架
- [ ] 程序化建场景脚本
- [ ] 航拍截图与效果图并排对比
- [ ] Windows 播放器构建
- [ ] 性能对照（三角面数、Draw Call、内存、包体）vs Godot 版

Godot 版已知数：总面约 1320 万、Draw Call 约 1650、exe 228MB、.pck 142MB。
