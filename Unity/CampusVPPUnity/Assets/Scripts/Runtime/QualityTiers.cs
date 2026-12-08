// QualityTiers.cs
// Unity 移植：demo-godot/scripts/quality_settings.gd
// （Godot 4.4 → Unity 6000.3 / URP 17.3）。
//
// 画质四档：高 / 均衡 / 流畅 / 核显，默认均衡。
// 核显档（Intel 核显启动自动进）：实时太阳阴影全关（只用烘焙光照打底）、
// MSAA 关、各向异性关、分辨率 0.5、雾关、草密度减半。画面糙一点，但核显
// 能打开、能操作、能看清楼和路。软件渲染器也自动进核显档，原因同上。
// 启动按显卡自动选档（Intel 核显→核显；认不出→均衡，绝不默认最高）；
// 选择持久化到 PlayerPrefs（GD 的 user://quality.cfg 的 Unity 等价物）。
//
// 档位表数值说明（GD 值 → URP 值）：
//  - msaa：GD 是 Viewport MSAA 枚举（0 关/1 2x/2 4x/3 8x）；URP 用采样数
//    msaaSampleCount（1/2/4/8），表中 MsaaSamples 已换算好，MsaaLevel 保留 GD 原值备查。
//  - aniso：GD 是 ProjectSettings 各向异性等级（0 关/2 4x/3 8x/4 16x）；
//    Unity 没有全局“各向异性等级”——只有 QualitySettings.anisotropicFiltering
//    （Disable / Enable / ForceEnable）+ 每张贴图的 Texture.anisoLevel。
//    本文件只按 Aniso>0 与否开关全局项；贴图级的 anisoLevel 须由调用方在建贴图时
//    按表里的值设置（见 ApplyTier 注释）。
//  - pssm：GD 是 DirectionalLight3D 分割数（1 = 2 分割 / 2 = 4 分割）；
//    URP 对应 UniversalRenderPipelineAsset.shadowCascadeCount（2 或 4）。
//  - shadow_dist：URP 对应 UniversalRenderPipelineAsset.shadowDistance（米）。
//    注意：均衡档保持 PSSM 4 分割 + 420 m（GD verify 有锁死的太阳断言，
//    均衡档阴影距离绝不能改成 300 m）——本文件照搬。
//  - scale：URP 对应 UniversalRenderPipelineAsset.renderScale（0.1–2.0）。
//  - shadows：太阳实时阴影开关 → Light.shadows（Soft / None）。
//  - fog：雾效开关 → RenderSettings.fog。注意调用顺序：weather.Setup 会把雾开关
//    重新打开，所以 ApplyTier 必须在 weather.Setup 之后调；天气切换只改
//    fogDensity、不动 fog_enabled，关了就一直关着，切回别的档再打开。
//    （与 quality_settings.gd 的 apply_scene_tier 注释一致。）
//  - grass_frac：草密度比例。草由调用方按该值自行处理（GD 是改
//    MultiMesh.visible_instance_count；Unity 里对应改草的实例数/密度），
//    本文件只在表里保留该值，不直接操作草。

using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace CampusVPP
{
    /// <summary>画质四档（静态类）。</summary>
    public static class QualityTiers
    {
        private const string PrefsKey = "CampusVPP.QualityTier";

        /// <summary>一档画质（GD TIERS 表的直译 + URP 换算值）。</summary>
        public class Tier
        {
            public string Key;          // high / balanced / smooth / igpu
            public string Label;        // 高画质 / 均衡 / 流畅 / 核显
            public int MsaaLevel;       // GD 原值：0 关/1 2x/2 4x/3 8x
            public int MsaaSamples;     // URP：msaaSampleCount（1/2/4/8）
            public int Aniso;           // GD 原值：0 关/2 4x/3 8x/4 16x（贴图级，见文件头注释）
            public int Pssm;            // GD 原值：1 = 2 分割 / 2 = 4 分割
            public int ShadowCascades;  // URP：shadowCascadeCount（2 或 4）
            public float ShadowDist;    // 米（URP shadowDistance；igpu 为 0）
            public float Scale;         // 分辨率缩放（URP renderScale）
            public bool Shadows;        // 太阳实时阴影开关
            public bool Fog;            // 雾效开关
            public float GrassFrac;     // 草密度比例（调用方自行处理）
        }

        public static readonly Tier High = new Tier
        {
            Key = "high", Label = "高画质",
            MsaaLevel = 3, MsaaSamples = 8, Aniso = 4, Pssm = 2, ShadowCascades = 4,
            ShadowDist = 420f, Scale = 1.0f, Shadows = true, Fog = true, GrassFrac = 1.0f
        };
        public static readonly Tier Balanced = new Tier
        {
            Key = "balanced", Label = "均衡",
            MsaaLevel = 2, MsaaSamples = 4, Aniso = 3, Pssm = 2, ShadowCascades = 4,
            ShadowDist = 420f, Scale = 1.0f, Shadows = true, Fog = true, GrassFrac = 1.0f
        };
        public static readonly Tier Smooth = new Tier
        {
            Key = "smooth", Label = "流畅",
            MsaaLevel = 1, MsaaSamples = 2, Aniso = 2, Pssm = 1, ShadowCascades = 2,
            ShadowDist = 200f, Scale = 0.75f, Shadows = true, Fog = true, GrassFrac = 1.0f
        };
        public static readonly Tier Igpu = new Tier
        {
            Key = "igpu", Label = "核显",
            MsaaLevel = 0, MsaaSamples = 1, Aniso = 0, Pssm = 1, ShadowCascades = 2,
            ShadowDist = 0f, Scale = 0.5f, Shadows = false, Fog = false, GrassFrac = 0.5f
        };

        public static readonly string[] Order = { "high", "balanced", "smooth", "igpu" };

        public static Tier GetTier(string tier)
        {
            switch (tier)
            {
                case "high": return High;
                case "smooth": return Smooth;
                case "igpu": return Igpu;
                default: return Balanced;
            }
        }

        public static bool IsValidTier(string tier)
        {
            return tier == "high" || tier == "balanced" || tier == "smooth" || tier == "igpu";
        }

        public static string TierLabel(string tier)
        {
            return GetTier(tier).Label;
        }

        /// <summary>
        /// 启动按显卡自动选档：Intel 核显→核显；软件渲染器→核显；认不出→均衡，绝不默认最高。
        /// GD 认的是 RenderingServer.get_video_adapter_name() 含 "intel"/"software"；
        /// Unity 里软件渲染没有单独的 GraphicsDeviceType 枚举，改认设备名含
        /// "software"/"llvmpipe"/"swiftshader"（macOS GL Compatibility 下的
        /// Apple Software Renderer、Linux llvmpipe 都落在这里）。
        /// </summary>
        public static string DetectTier()
        {
            string adapter = SystemInfo.graphicsDeviceName.ToLowerInvariant();
            if (adapter.Contains("intel")) return "igpu";
            if (adapter.Contains("software") || adapter.Contains("llvmpipe") || adapter.Contains("swiftshader"))
                return "igpu";
            return "balanced";
        }

        /// <summary>读已保存的选择；没有或非法返回 ""（调用方再用 DetectTier）。</summary>
        public static string LoadSavedTier()
        {
            string t = PlayerPrefs.GetString(PrefsKey, "");
            return IsValidTier(t) ? t : "";
        }

        /// <summary>保存选择（非法档位不存）。</summary>
        public static void SaveTier(string tier)
        {
            if (!IsValidTier(tier)) return;
            PlayerPrefs.SetString(PrefsKey, tier);
            PlayerPrefs.Save();
        }

        /// <summary>
        /// 优先级：强制档位 &gt; 已保存的选择 &gt; 显卡自动检测（对应 GD resolve_tier，
        /// GD 的 ?quality= 由调用方传 forced 进来）。
        /// </summary>
        public static string ResolveTier(string forced)
        {
            if (!string.IsNullOrEmpty(forced) && IsValidTier(forced.ToLowerInvariant()))
                return forced.ToLowerInvariant();
            string saved = LoadSavedTier();
            if (saved != "") return saved;
            return DetectTier();
        }

        /// <summary>
        /// 应用画质档，返回实际档位名（非法档位回落均衡）。
        /// URP 下：MSAA 与 renderScale 改 UniversalRenderPipelineAsset
        /// （msaaSampleCount、renderScale、shadowCascadeCount、shadowDistance），
        /// 阴影开关改 sun.shadows，雾开关改 RenderSettings.fog。
        /// cam 参数：URP 下 MSAA/renderScale 走全局 asset，cam 只在 asset 拿不到时
        /// 用于降级——改该相机 UniversalAdditionalCameraData.renderScale
        /// （asset 正常时不用，避免与 asset 的 renderScale 相乘成 0.25）。
        /// 调用顺序：必须在 weather.Setup 之后调（否则雾开关会被 Setup 重新打开）。
        /// 各向异性：本函数只开关 QualitySettings.anisotropicFiltering（Aniso&gt;0 则
        /// ForceEnable，否则 Disable）；贴图级的 anisoLevel（4x/8x/16x）须由调用方
        /// 在创建贴图/材质时按 Tier.Aniso 设置，Unity 没有全局等级可写。
        /// </summary>
        public static string ApplyTier(string tier, Camera cam, Light sun)
        {
            Tier t = GetTier(IsValidTier(tier) ? tier : "balanced");

            var asset = QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
            if (asset == null)
                asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;

            if (asset != null)
            {
                asset.msaaSampleCount = t.MsaaSamples;
                asset.renderScale = t.Scale;
                asset.shadowCascadeCount = t.ShadowCascades;
                asset.shadowDistance = t.ShadowDist;
            }
            else if (cam != null)
            {
                // 降级：拿不到 URP Asset 时只改本相机的 renderScale（MSAA/阴影距离改不了）。
                var camData = cam.GetUniversalAdditionalCameraData();
                if (camData != null) camData.renderScale = t.Scale;
            }

            if (sun != null)
                sun.shadows = t.Shadows ? LightShadows.Soft : LightShadows.None;

            QualitySettings.anisotropicFiltering =
                t.Aniso > 0 ? AnisotropicFiltering.ForceEnable : AnisotropicFiltering.Disable;

            RenderSettings.fog = t.Fog;

            return t.Key;
        }

        /// <summary>
        /// 草密度（GD apply_scene_tier 的草半段）：调用方按 Tier.GrassFrac 自行处理。
        /// frac &gt;= 1 时全量；否则按比例取整。返回应保留的实例数（-1 表示全量）。
        /// </summary>
        public static int GrassInstanceCount(string tier, int instanceCount)
        {
            Tier t = GetTier(IsValidTier(tier) ? tier : "balanced");
            if (t.GrassFrac >= 1.0f) return -1;
            return (int)(instanceCount * t.GrassFrac);
        }
    }
}

// ================================================================
// 移植说明（没法原样移植的地方）
// ================================================================
// 1. 各向异性：GD 是 ProjectSettings 全局等级（0/2/3/4 = 关/4x/8x/16x），
//    Unity 没有全局等级；本文件只开关 anisotropicFiltering，贴图级 anisoLevel
//    须调用方在建贴图时按 Tier.Aniso 设置。
// 2. PSSM 分割：GD 直接写 DirectionalLight3D.directional_shadow_mode；
//    URP 的分割数是管线全局的 shadowCascadeCount（2/4），不是每盏灯的，
//    本文件改 asset 级；若场景有多盏方向光共用同一份级联设置，与 GD 逐灯设置不等价。
// 3. 分辨率缩放：GD 是 Viewport.scaling_3d_scale（双线性缩放）；URP 是 asset.renderScale，
//    实际缩放算法由 URP 的 UpscalingFilter 决定（默认双线性，URP Asset 里可改 FSR 等），
//    与 GD 的 SCALING_3D_MODE_BILINEAR 不完全等价。
// 4. 软件渲染检测：GD 认适配器名含 "software"；Unity 没有 GraphicsDeviceType.Software
//    这类枚举，本文件改认设备名含 software/llvmpipe/swiftshader。macOS 上 Unity
//    走 Metal 而非 GL Compatibility，一般不会命中这条；Intel 核显那条仍有效。
// 5. 保存位置：GD 是 user://quality.cfg（ConfigFile）；本文件用 PlayerPrefs。
//    PlayerPrefs 在各平台的落盘位置不同，但 API 行为一致。
// 6. 不确定的 API（需在 Unity 6000.3 + URP 17.3 下实测，见汇报清单）：
//    UniversalRenderPipelineAsset.msaaSampleCount / renderScale /
//    shadowCascadeCount / shadowDistance 的可写性与取值范围；
//    Camera.GetUniversalAdditionalCameraData() 扩展方法是否存在于 17.3；
//    QualitySettings.anisotropicFiltering 与 URP 的实际关系。
