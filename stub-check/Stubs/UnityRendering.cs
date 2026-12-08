// UnityEngine.Rendering / URP 桩：仅供本地编译检查。
using UnityEngine;

namespace UnityEngine.Rendering
{
    public abstract class RenderPipelineAsset : ScriptableObject { }

    public static class GraphicsSettings
    {
        public static RenderPipelineAsset currentRenderPipeline;
        public static RenderPipelineAsset defaultRenderPipeline;
        public static RenderPipelineAsset renderPipelineAsset;
    }

    public enum DefaultReflectionMode { Skybox, Custom }
    public enum AmbientMode { Skybox, Trilight, Flat, Custom }
    public enum ShadowQuality { Disable, HardOnly, All }
    public enum VolumeUpdateMode { Automatic, Disabled }

    // 混合/剔除/渲染队列（真实 Unity 均在 UnityEngine.Rendering）。
    public enum BlendMode { Zero, One, DstColor, SrcColor, OneMinusDstColor, SrcAlpha, OneMinusSrcAlpha, DstAlpha, OneMinusDstAlpha, SrcAlphaSaturate, OneMinusSrcColor }
    public enum CullMode { Off, Front, Back }
    public enum RenderQueue { Background = 1000, Geometry = 2000, AlphaTest = 2450, Transparent = 3000, Overlay = 4000 }
}

namespace UnityEngine.Rendering.Universal
{
    public class UniversalRenderPipelineAsset : RenderPipelineAsset
    {
        public int msaaSampleCount = 4;
        public float renderScale = 1f;
        public float shadowDistance = 100f;
        public bool supportsHDR = true;
        public int shadowCascadeCount = 4;
        public float shadowCascade2Split;
        public float shadowCascade4Split;
        public bool supportsCameraDepthTexture;
        public bool supportsCameraOpaqueTexture;
    }

    public class UniversalRendererData : ScriptableObject { }

    public class UniversalAdditionalCameraData : Component
    {
        public float renderScale = 1f;
        public bool renderShadows = true;
    }

    public static class UniversalAdditionalCameraDataExtensions
    {
        public static UniversalAdditionalCameraData GetUniversalAdditionalCameraData(this Camera cam)
        {
            return cam == null ? null : cam.GetComponent<UniversalAdditionalCameraData>();
        }
    }
}
