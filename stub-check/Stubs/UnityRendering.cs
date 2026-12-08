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
    public enum FogMode { Linear, Exponential, ExponentialSquared }
    public enum ShadowQuality { Disable, HardOnly, All }
    public enum VolumeUpdateMode { Automatic, Disabled }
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
}
