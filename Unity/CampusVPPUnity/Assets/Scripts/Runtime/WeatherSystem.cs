// WeatherSystem.cs
// Unity 移植：demo-godot/scripts/weather_system.gd + data/weather.json
// （Godot 4.4 → Unity 6000.3 / URP 17.3）。
//
// 五档天气预设从 weather.json 原样转录（时长与强度为情景设定、非实测）。
// 坐标换算：Godot (x, y, z) → Unity (x, y, -z)；欧拉角换算：Unity = (-rx, -ry, -rz)
// （绕 z 轴镜像：R_unity = M · R_godot · M，M = diag(1,1,-1)，x/y/z 三个分量都取反；
//  已用正午/清晨太阳方向验算：Unity 光向 = Godot 光向的 z 镜像，与场景镜像一致）。
// 光伏出力系数 pv_factor 由仿真引擎共用同一份数据（SimEngine.Build 取 WeatherPreset.PvFactor）。
//
// Unity 与 Godot 的差异（见文件末尾“移植说明”）：
//  - Godot ProceduralSkyMaterial 的 sky/ground energy → 本文件折进天空盒 tint 亮度与
//    RenderSettings.ambientIntensity；天空盒只用内置 Skybox/Procedural（只有顶色/地色两个颜色槽，
//    地平线混白 0.16 无法单独表达，近似进顶色）。
//  - Godot 雾密度 0.0002–0.0008 直接抄进 RenderSettings.fogDensity（FogMode.Exponential）；
//    指数雾的衰减曲线与 Godot 是否完全一致需探针核对。
//  - Godot 太阳 light_energy（0.15–0.95 量级）直接抄进 Light.intensity；Unity 物理光单位下
//    绝对亮度需以渲染探针核对后再标定。
//  - 云用程序化 Texture2D（本文件现画），不用 Godot 的实拍云照片贴图（assets/external/clouds/）。

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CampusVPP
{
    /// <summary>
    /// 一档天气预设（weather.json 一条 preset 的直译；字段名按主控制器集成契约固定为
    /// Key、Name、PvFactor、LoadFactor、Rise、Set、LightFactor、CloudCover、Rain。
    /// weather.json 里其余字段（sun_hours、rain_rate、lightning、tout_delta）不在契约内：
    /// rain_rate 的行为已折进 SetWeather 的雨强分支（雨 -55 / 暴雨 -82 重力），
    /// lightning 等价于 Key == "storm"，sun_hours / tout_delta 只是情景设定、不参与运行时逻辑。
    /// </summary>
    public class WeatherPreset
    {
        public string Key;         // sunny / cloudy / overcast / rain / storm
        public string Name;        // 晴天 / 多云 / 阴天 / 雨天 / 暴雨
        public float PvFactor;     // 光伏出力系数（晴 1.00 / 多云 0.75 / 阴 0.45 / 雨 0.30 / 暴雨 0.15）
        public float LoadFactor;   // 负荷系数
        public float Rise;         // 日出（小时）
        public float Set;          // 日落（小时）
        public float LightFactor;  // 光照系数
        public float CloudCover;   // 云量 0–1
        public bool Rain;          // 是否下雨
    }

    /// <summary>
    /// 天气系统：晴/多云/阴/雨/暴雨五档（weather.json）。
    /// 联动：太阳光强度与颜色、天空/雾色、云层颜色与漂移、云影、雨幕粒子、暴雨闪电。
    /// 用法：挂在场景空物体上 → Setup(sun) → SetWeather("sunny") → 每帧 UpdateFrame(hour, delta)。
    /// 全部对象运行时自建，不用 Inspector 字段、不用外部贴图。
    /// </summary>
    public class WeatherSystem : MonoBehaviour
    {
        // ---- 五档预设（weather.json 原样转录）----
        public static readonly WeatherPreset Sunny = new WeatherPreset
        {
            Key = "sunny", Name = "晴天", PvFactor = 1.00f, LoadFactor = 1.00f,
            Rise = 6.0f, Set = 19.0f, LightFactor = 1.00f,
            CloudCover = 0.08f, Rain = false
        };
        public static readonly WeatherPreset Cloudy = new WeatherPreset
        {
            Key = "cloudy", Name = "多云", PvFactor = 0.75f, LoadFactor = 1.00f,
            Rise = 6.5f, Set = 18.5f, LightFactor = 0.86f,
            CloudCover = 0.45f, Rain = false
        };
        public static readonly WeatherPreset Overcast = new WeatherPreset
        {
            Key = "overcast", Name = "阴天", PvFactor = 0.45f, LoadFactor = 1.01f,
            Rise = 7.0f, Set = 18.0f, LightFactor = 0.70f,
            CloudCover = 0.75f, Rain = false
        };
        public static readonly WeatherPreset Rain = new WeatherPreset
        {
            Key = "rain", Name = "雨天", PvFactor = 0.30f, LoadFactor = 0.97f,
            Rise = 7.5f, Set = 17.5f, LightFactor = 0.55f,
            CloudCover = 0.92f, Rain = true
        };
        public static readonly WeatherPreset Storm = new WeatherPreset
        {
            Key = "storm", Name = "暴雨", PvFactor = 0.15f, LoadFactor = 0.95f,
            Rise = 8.0f, Set = 17.0f, LightFactor = 0.58f,
            CloudCover = 1.00f, Rain = true
        };

        public static readonly string[] Order = { "sunny", "cloudy", "overcast", "rain", "storm" };

        public static readonly Dictionary<string, WeatherPreset> Presets = new Dictionary<string, WeatherPreset>
        {
            { "sunny", Sunny }, { "cloudy", Cloudy }, { "overcast", Overcast },
            { "rain", Rain }, { "storm", Storm }
        };

        // 云量由少到多时按中心向外显现（GD CLOUD_SHOW_ORDER 原样）。
        private static readonly int[] CloudShowOrder = { 3, 0, 5, 1, 6, 2, 4 };

        // ---- 运行态 ----
        public string CurrentKey { get; private set; }
        public WeatherPreset Current { get; private set; }
        /// <summary>当前天气档的预设（主控制器换天气后拿它重建仿真；与 Current 同一对象）。</summary>
        public WeatherPreset CurrentPreset { get { return Current; } }
        public float BakeFactor { get; private set; } // 烘焙光因子（每帧算，供调用方传给烘焙光）
        public bool ReducedMotion { get; set; } // 减弱动效时停闪电、云漂移与云影漂移（对应 GD reduced_motion）

        private Light _sun;
        private Material _skyMat;
        private ParticleSystem _rain;
        private ParticleSystemRenderer _rainRenderer;
        private Material _rainMat;
        private Mesh _rainQuadMesh;
        private readonly List<Transform> _clouds = new List<Transform>();
        private readonly List<Material> _cloudMats = new List<Material>();
        private readonly List<Transform> _cloudSats = new List<Transform>();
        private readonly List<Vector3> _cloudSatOff = new List<Vector3>();
        private readonly List<Vector3> _cloudSatBaseScale = new List<Vector3>();
        private readonly List<Transform> _shadowBlobs = new List<Transform>();
        private readonly List<Material> _shadowBlobMats = new List<Material>();
        private Light _flashLight;
        private Texture2D _puffTex;
        private Texture2D _stormTex;
        private Camera _mainCam;

        private float _flashUntil = -1f;
        private float _nextFlash = 6f;
        private float _t;

        // ================================================================
        // 颜色常量（GD Color("#rrggbb") 原样）
        // ================================================================
        private static readonly Color SkyTopDay = new Color(0x63 / 255f, 0xa9 / 255f, 0xb4 / 255f); // #63a9b4（B 通道 230→180 定夺版）
        private static readonly Color SkyNight = new Color(0x33 / 255f, 0x50 / 255f, 0x7c / 255f);  // #33507c
        private static readonly Color SkyDusk = new Color(0xf6 / 255f, 0xbd / 255f, 0x8a / 255f);   // #f6bd8a
        private static readonly Color SkyGrey = new Color(0x52 / 255f, 0x5c / 255f, 0x66 / 255f);   // #525c66
        private static readonly Color GroundHorizonBase = new Color(0xa9 / 255f, 0xc6 / 255f, 0xe0 / 255f); // #a9c6e0
        private static readonly Color GroundHorizonGrey = new Color(0x75 / 255f, 0x82 / 255f, 0x8d / 255f); // #75828d
        private static readonly Color GroundBottomBase = new Color(0x4a / 255f, 0x6b / 255f, 0x38 / 255f);  // #4a6b38
        private static readonly Color GroundBottomGrey = new Color(0x3a / 255f, 0x4c / 255f, 0x34 / 255f);  // #3a4c34
        private static readonly Color FogGrey = new Color(0x9a / 255f, 0xa0 / 255f, 0xa6 / 255f);   // #9aa0a6
        private static readonly Color SunWarm = new Color(0xff / 255f, 0xb3 / 255f, 0x47 / 255f);   // #ffb347
        private static readonly Color SunNoon = new Color(0xff / 255f, 0xf3 / 255f, 0xd6 / 255f);   // #fff3d6
        private static readonly Color SunGrey = new Color(0xc9 / 255f, 0xd1 / 255f, 0xd8 / 255f);   // #c9d1d8
        private static readonly Color RainStreak = new Color(0.86f, 0.94f, 1.0f, 0.70f);           // 雨丝默认色
        private static readonly Color RainStreakDark = new Color(0.70f, 0.80f, 0.92f, 0.85f);      // 雨天加深一档

        // ================================================================
        // Setup：运行时自建天空、云、雨、云影、闪电
        // ================================================================
        public void Setup(Light sun)
        {
            _sun = sun;
            CurrentKey = "sunny";
            Current = Sunny;
            BakeFactor = 1f;
            _mainCam = Camera.main;

            BuildSky();
            _puffTex = GenerateCloudTexture(seed: 11, blobs: 9, tint: Color.white, alphaScale: 1f);
            _stormTex = GenerateCloudTexture(seed: 23, blobs: 16, tint: new Color(0.82f, 0.86f, 0.92f), alphaScale: 1f);
            BuildClouds();
            BuildRain();
            BuildShadowBlobs();

            _flashLight = new GameObject("FlashLight").AddComponent<Light>();
            _flashLight.type = LightType.Directional;
            _flashLight.intensity = 0f;
            // GD rotation_degrees (-60, 30, 0) → Unity (60, -30, 0)。
            _flashLight.transform.rotation = Quaternion.Euler(60f, -30f, 0f);
            _flashLight.transform.SetParent(transform, false);

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogDensity = 0.0002f;
            RenderSettings.fogColor = new Color(0xcf / 255f, 0xe0 / 255f, 0xee / 255f); // #cfe0ee

            SetWeather("sunny");
        }

        private void BuildSky()
        {
            // 内置程序化天空盒（Skybox/Procedural）：顶色 _SkyTint、地色 _GroundColor。
            // 若 URP 工程里找不到该内置 shader，回退为纯色背景（见移植说明）。
            Shader skyShader = Shader.Find("Skybox/Procedural");
            if (skyShader != null)
            {
                _skyMat = new Material(skyShader);
                _skyMat.SetColor("_SkyTint", new Color(0x4f / 255f, 0x9f / 255f, 0xe8 / 255f)); // #4f9fe8（总览偏淡修复版）
                _skyMat.SetColor("_GroundColor", GroundHorizonBase);
                _skyMat.SetFloat("_Exponent", 1.0f);
                _skyMat.SetFloat("_SunDisk", 1.0f);
                _skyMat.SetFloat("_SunSize", 0.04f);
                _skyMat.SetFloat("_AtmosphereThickness", 1.0f);
                RenderSettings.skybox = _skyMat;
            }
            else
            {
                RenderSettings.skybox = null;
                RenderSettings.backgroundColor = new Color(0x4f / 255f, 0x9f / 255f, 0xe8 / 255f);
            }
            RenderSettings.ambientMode = AmbientMode.Skybox;
            RenderSettings.ambientIntensity = 0.55f; // GD setup：ambient_light_energy = 0.55
        }

        /// <summary>
        /// 程序化云朵贴图：多团径向渐隐椭圆叠成云团（替代 GD 的实拍云照片贴图）。
        /// 固定种子，同一档每次运行长一个样。
        /// </summary>
        private Texture2D GenerateCloudTexture(int seed, int blobs, Color tint, float alphaScale)
        {
            const int w = 256, h = 128;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            var px = new Color[w * h];
            var rnd = new System.Random(seed);
            var centers = new Vector2[blobs];
            var radii = new Vector2[blobs];
            for (int i = 0; i < blobs; i++)
            {
                centers[i] = new Vector2((float)(0.15 + 0.7 * rnd.NextDouble()), (float)(0.30 + 0.4 * rnd.NextDouble()));
                radii[i] = new Vector2((float)(0.10 + 0.16 * rnd.NextDouble()), (float)(0.14 + 0.18 * rnd.NextDouble()));
            }
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float u = (float)x / (w - 1), v = (float)y / (h - 1);
                    float a = 0f;
                    for (int i = 0; i < blobs; i++)
                    {
                        float dx = (u - centers[i].x) / radii[i].x;
                        float dy = (v - centers[i].y) / radii[i].y;
                        float d2 = dx * dx + dy * dy;
                        if (d2 < 1f) a += (1f - d2) * (1f - d2);
                    }
                    a = Mathf.Clamp01(a * 0.55f * alphaScale);
                    px[y * w + x] = new Color(tint.r, tint.g, tint.b, a);
                }
            }
            tex.SetPixels(px);
            tex.Apply();
            return tex;
        }

        private Material MakeUnlitTransparent(Texture2D tex, Color color)
        {
            // URP Unlit + 透明（_Surface=1, _Blend=0 Alpha）。无贴图时只用纯色。
            var mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            if (tex != null) mat.SetTexture("_BaseMap", tex);
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.SetInt("_Cull", (int)CullMode.Off);
            mat.renderQueue = (int)RenderQueue.Transparent;
            return mat;
        }

        private void BuildClouds()
        {
            // 7 组云（GD _build_clouds 原样，Godot z 取反转 Unity z）。
            // 云基位置一律放在校园以北的天空（Unity z ≥ +35 侧，对应 GD z ≤ -35），抬高到 y 135–155；
            // v6h 总览机位下云不盖校园中部。
            for (int i = 0; i < 7; i++)
            {
                var pos = new Vector3(-260f + i * 85f, 135f + (i % 3) * 10f, 200f - (i % 4) * 55f);
                float w = 66f + i * 7f; // 主云片宽 66–108 m
                float h = w * 0.72f;
                var mat = MakeUnlitTransparent(_puffTex, new Color(1f, 1f, 1f, 0.85f));
                _cloudMats.Add(mat);
                _clouds.Add(MakeCloudQuad(mat, w, h, pos, "Cloud_" + i));
                // 两张小云片拼云团：左右错开、略低、尺寸 0.55–0.62×，一张水平翻转换形。
                var offA = new Vector3(-w * 0.32f, -h * 0.18f, 4f); // GD (-w*0.32, -h*0.18, -4) 的 z 取反
                var satA = MakeCloudQuad(mat, w, h, pos + offA, "CloudSat_" + i + "a");
                satA.localScale = new Vector3(0.62f, 0.62f, 1f);
                _cloudSats.Add(satA);
                _cloudSatOff.Add(offA);
                _cloudSatBaseScale.Add(satA.localScale);
                var offB = new Vector3(w * 0.30f, -h * 0.12f, -5f); // GD (w*0.30, -h*0.12, 5) 的 z 取反
                var satB = MakeCloudQuad(mat, w, h, pos + offB, "CloudSat_" + i + "b");
                satB.localScale = new Vector3(-0.55f, 0.55f, 1f); // 负 x 翻转贴图，同组两朵不重样
                _cloudSats.Add(satB);
                _cloudSatOff.Add(offB);
                _cloudSatBaseScale.Add(satB.localScale);
            }
        }

        private Transform MakeCloudQuad(Material mat, float w, float h, Vector3 pos, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.position = pos;
            var mf = go.AddComponent<MeshFilter>();
            mf.mesh = BuildQuadMesh(w, h);
            var mr = go.AddComponent<MeshRenderer>();
            mr.material = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go.transform;
        }

        private static Mesh BuildQuadMesh(float w, float h)
        {
            var m = new Mesh();
            float hw = w * 0.5f, hh = h * 0.5f;
            m.vertices = new[]
            {
                new Vector3(-hw, -hh, 0f), new Vector3(hw, -hh, 0f),
                new Vector3(hw, hh, 0f), new Vector3(-hw, hh, 0f)
            };
            m.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
            m.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            m.RecalculateNormals();
            return m;
        }

        private void BuildRain()
        {
            // 雨丝：ParticleSystem，发射盒 340×260 m（x ±170、z ±130），节点在 (0, 45, 0)，
            // 雨丝下落约 50 m。GD 的 visibility_aabb 教训在 Unity 不适用：Unity 粒子包围盒
            // 由存活粒子自动算出，不会定死在 8 m 立方（见移植说明）。
            var go = new GameObject("Rain");
            go.transform.SetParent(transform, false);
            go.transform.position = new Vector3(0f, 45f, 0f);
            _rain = go.AddComponent<ParticleSystem>();
            var main = _rain.main;
            main.loop = true;
            _rain.playOnAwake = false; // playOnAwake 属 ParticleSystem 本体，MainModule 里没有。
            main.maxParticles = 2200;
            main.startLifetime = 0.9f;
            main.startSpeed = new ParticleSystem.MinMaxCurve(42f, 68f);
            main.startSize3D = true;
            main.startSizeX = 0.12f;
            main.startSizeY = 1.6f;
            main.startSizeZ = 0.12f;
            main.startColor = RainStreak;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            // 重力：GD 雨 -55 / 暴雨 -82；Unity 重力 -9.81 × gravityModifier。
            main.gravityModifier = 55f / 9.81f;
            // 初速度沿局部 +Y（默认发射方向）；把局部 +Y 旋到 GD 的雨向 (0.12, -1, 0.05)，
            // 即以 0.12/-1/0.05 的斜度落下。
            go.transform.rotation = Quaternion.FromToRotation(Vector3.up, new Vector3(0.12f, -1f, 0.05f).normalized);

            var emission = _rain.emission;
            emission.rateOverTime = 2200f;

            var shape = _rain.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(340f, 2f, 260f); // GD emission_box_extents (170, 1, 130) 的两倍
            shape.randomDirectionAmount = 0.4f; // GD randomness 0.4（近似）

            // 雨丝贴图：程序化竖向细丝（8×32 白色渐隐），替代 GD 的 QuadMesh 雨丝。
            var streak = new Texture2D(8, 32, TextureFormat.RGBA32, false);
            streak.wrapMode = TextureWrapMode.Clamp;
            streak.filterMode = FilterMode.Bilinear;
            var px = new Color[8 * 32];
            for (int y = 0; y < 32; y++)
                for (int x = 0; x < 8; x++)
                {
                    float edge = 1f - Mathf.Abs(x - 3.5f) / 4f;
                    float vert = Mathf.Sin(Mathf.PI * (y + 0.5f) / 32f);
                    px[y * 8 + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(edge * vert));
                }
            streak.SetPixels(px);
            streak.Apply();
            _rainMat = MakeUnlitTransparent(streak, RainStreak);
            _rainRenderer = go.GetComponent<ParticleSystemRenderer>();
            _rainRenderer.material = _rainMat;
            _rainRenderer.renderMode = ParticleSystemRenderMode.Billboard;
            _rain.Stop();
        }

        private void BuildShadowBlobs()
        {
            // 云影 blob：前 5 组云的地面投影（云 x/z 各 ×0.5 收入校园范围），扁圆柱，y = 0.15。
            for (int i = 0; i < 5; i++)
            {
                Vector3 gp = i < _clouds.Count ? _clouds[i].position : new Vector3(-120f + i * 55f, 95f, 60f - (i % 3) * 55f);
                var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                go.name = "CloudShadow_" + i;
                go.transform.SetParent(transform, false);
                float r = 24f + i * 6f;
                go.transform.localScale = new Vector3(r * 2f, 0.05f, r * 2f); // 圆柱默认高 2 m → 0.1 m
                // GD：x clamp ±110、z clamp ±55；Unity z = -GD z。
                go.transform.position = new Vector3(
                    Mathf.Clamp(gp.x * 0.5f, -110f, 110f), 0.15f,
                    -Mathf.Clamp(gp.z * 0.5f, -55f, 55f));
                Destroy(go.GetComponent<Collider>());
                var mat = MakeUnlitTransparent(null, new Color(0.11f, 0.19f, 0.25f, 0f));
                var mr = go.GetComponent<MeshRenderer>();
                mr.material = mat;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                _shadowBlobs.Add(go.transform);
                _shadowBlobMats.Add(mat);
            }
        }

        // ================================================================
        // SetWeather：切换天气档
        // ================================================================
        public void SetWeather(string key)
        {
            if (!Presets.TryGetValue(key, out var preset)) return;
            CurrentKey = key;
            Current = preset;

            // 雨：雨天 1800 粒、丝 0.15×1.9 m、alpha 0.85、颜色压深一档蓝灰；
            // 暴雨 2200 粒（2026-12-04 由 2800 下调，减雨幕遮挡）、丝与色原样。
            if (_rain != null)
            {
                var main = _rain.main;
                if (key == "rain")
                {
                    main.maxParticles = 1800;
                    main.startSizeX = 0.15f;
                    main.startSizeY = 1.9f;
                    main.startColor = RainStreakDark;
                    main.gravityModifier = 55f / 9.81f;
                }
                else if (key == "storm")
                {
                    main.maxParticles = 2200;
                    main.startSizeX = 0.12f;
                    main.startSizeY = 1.6f;
                    main.startColor = RainStreak;
                    main.gravityModifier = 82f / 9.81f; // GD 暴雨重力 -82
                }
                else
                {
                    main.gravityModifier = 55f / 9.81f;
                }
                if (preset.Rain)
                {
                    if (!_rain.isPlaying) _rain.Play();
                }
                else
                {
                    _rain.Stop();
                }
            }

            // 云颜色：晴 #ffffff / 多云 #f2f5f7 / 阴 #9fb2c0 / 雨 #8296a8 / 暴雨 #5f7488；
            // 晴天 alpha 0.85，其余 0.95。雨/暴雨换积雨云贴图，其余用积云贴图。
            Color cloudCol = Color.white;
            switch (key)
            {
                case "sunny": cloudCol = Color.white; break;
                case "cloudy": cloudCol = new Color(0xf2 / 255f, 0xf5 / 255f, 0xf7 / 255f); break;
                case "overcast": cloudCol = new Color(0x9f / 255f, 0xb2 / 255f, 0xc0 / 255f); break;
                case "rain": cloudCol = new Color(0x82 / 255f, 0x96 / 255f, 0xa8 / 255f); break;
                case "storm": cloudCol = new Color(0x5f / 255f, 0x74 / 255f, 0x88 / 255f); break;
            }
            float cloudAlpha = key == "sunny" ? 0.85f : 0.95f;
            Texture2D tex = (key == "rain" || key == "storm") ? _stormTex : _puffTex;
            for (int i = 0; i < _cloudMats.Count; i++)
            {
                _cloudMats[i].SetColor("_BaseColor", new Color(cloudCol.r, cloudCol.g, cloudCol.b, cloudAlpha));
                if (tex != null) _cloudMats[i].SetTexture("_BaseMap", tex);
            }

            // 云量按 cloud_cover 显隐（晴 1 / 多云 3 / 阴 5 / 雨 6 / 暴雨 7 组，中心向外）；
            // 云团随档放大（阴天盖顶、雨天压暗已由 tint 负责，缩放只改覆盖感）。
            float cover = Mathf.Clamp01(preset.CloudCover);
            int nShow = Mathf.Clamp(Mathf.RoundToInt(cover * 7f), 1, 7);
            float f = key == "sunny" ? 0.9f : key == "cloudy" ? 1.0f : key == "overcast" ? 1.12f : key == "rain" ? 1.18f : 1.25f;
            for (int i = 0; i < _clouds.Count; i++)
            {
                bool vis = Array.IndexOf(CloudShowOrder, i) < nShow;
                _clouds[i].gameObject.SetActive(vis);
                _clouds[i].localScale = Vector3.one * f;
                for (int j = 0; j < 2; j++)
                {
                    int si = i * 2 + j;
                    if (si < _cloudSats.Count)
                    {
                        _cloudSats[si].gameObject.SetActive(vis);
                        _cloudSats[si].localScale = Vector3.Scale(_cloudSatBaseScale[si], Vector3.one * f);
                    }
                }
            }
        }

        // ================================================================
        // UpdateFrame：每帧按仿真时刻与天气调光（hour 0–24）
        // ================================================================
        public void UpdateFrame(float hour, float delta)
        {
            _t += delta;
            if (_mainCam == null) _mainCam = Camera.main;
            float rise = Current.Rise;
            float setH = Current.Set;
            float sa = Mathf.PI * (hour - rise) / Mathf.Max(0.1f, setH - rise);
            float sunEl = Mathf.Sin(sa);
            float daylight = Mathf.Clamp01(sunEl * 1.7f);
            float wxDim = 0.45f + 0.55f * Current.PvFactor;
            float lf = Current.LightFactor;

            // 烘焙光因子：与太阳光同公式归一化（晴天正午分子 0.95 / 0.95 = 1.0），
            // 供调用方传给烘焙光；暴雨清晨下限 0.05 钳住，烤光不灭。
            BakeFactor = Mathf.Clamp((0.15f + 0.80f * daylight) * wxDim * lf / 0.95f, 0.05f, 1.2f);

            // 太阳光：晴天正午总光照保持 F4 标定（太阳 0.83→0.95、天光 1.0→0.85）。
            if (_sun != null)
            {
                _sun.intensity = (0.15f + 0.80f * daylight) * wxDim * lf;
                Color sunCol = Color.Lerp(SunWarm, SunNoon, daylight);
                // 雨/暴雨太阳发灰，不再暖白（去饱和向 #c9d1d8 走 (1-pv)*0.45）。
                sunCol = Color.Lerp(sunCol, SunGrey, (1f - Current.PvFactor) * 0.45f);
                _sun.color = sunCol;
                // 太阳方位：东升西落。GD rotation_degrees (-55*max(el,0.05)-8, -35+70*frac, 0)
                // → Unity 欧拉角取反：(55*max(el,0.05)+8, 35-70*frac, 0)。
                float frac = Mathf.Clamp01((hour - rise) / Mathf.Max(0.1f, setH - rise));
                _sun.transform.rotation = Quaternion.Euler(
                    55f * Mathf.Max(sunEl, 0.05f) + 8f, 35f - 70f * frac, 0f);
            }

            // 天空颜色：昼夜 + 天气压暗（白天顶色 #63a9b4，B 通道 230→180 定夺版）。
            Color skyCol = Color.Lerp(SkyNight, SkyTopDay, daylight);
            float duskF = (sunEl > -0.05f && sunEl < 0.38f) ? (1f - Mathf.Abs(sunEl - 0.16f) / 0.24f) : 0f;
            skyCol = Color.Lerp(skyCol, SkyDusk, Mathf.Clamp01(duskF) * 0.45f);
            if (CurrentKey != "sunny")
                skyCol = Color.Lerp(skyCol, SkyGrey, (1f - Current.PvFactor) * 0.55f);

            // 天光能量随天气 + 昼夜（之前恒 1.0）。昼夜系数放缓（0.45+0.55*daylight，
            // 暴雨清晨 daylight 0.58 时天光约 0.77，不死黑）。
            float skyE = 0.85f, gndE = 0.65f;
            switch (CurrentKey)
            {
                case "cloudy": skyE = 0.72f; gndE = 0.55f; break;
                case "overcast": skyE = 0.58f; gndE = 0.45f; break;
                case "rain": skyE = 0.48f; gndE = 0.35f; break;
                case "storm": skyE = 0.53f; gndE = 0.40f; break; // 暴雨提亮（2026-12-04 窄幅修复 #4a）
            }
            float dayF = 0.45f + 0.55f * daylight;
            if (_skyMat != null)
            {
                // GD：sky_top_color = sky_col（地平线 = sky_col 混白 0.16）、
                // ground_horizon/bottom 随天气由蓝白/亮绿向灰走。
                // Skybox/Procedural 只有顶色/地色两个槽：顶色 = 天空色 × 天光能量，
                // 地色 = 地平线色 × 地面能量；地平线混白 0.16 无法单独表达，近似进顶色。
                _skyMat.SetColor("_SkyTint", skyCol * (skyE * dayF));
                _skyMat.SetColor("_GroundColor", Color.Lerp(GroundHorizonBase, GroundHorizonGrey, (1f - Current.PvFactor) * 0.8f) * (gndE * dayF));
            }
            // GD ambient_light_energy = 0.12 + 0.16*daylight（注：GD 注释称该值在 GL Compatibility
            // 下对 SKY 天光源不起作用；Unity 里 ambientIntensity 确实起作用，数值照搬，探针核对）。
            RenderSettings.ambientIntensity = 0.12f + 0.16f * daylight;

            // 雾密度随天气加厚；雾色 tint 由白 → 灰（雨/暴雨远景不再漂蓝）。
            float fogD = 0.0002f;
            switch (CurrentKey)
            {
                case "cloudy": fogD = 0.00035f; break;
                case "overcast": fogD = 0.0005f; break;
                case "rain": fogD = 0.0008f; break;
                case "storm": fogD = 0.0008f; break; // 暴雨雾 0.0011→0.0008（与雨天同档）
            }
            RenderSettings.fogDensity = fogD;
            Color fogTint = Color.Lerp(Color.white, FogGrey, (1f - Current.PvFactor) * 0.7f);
            RenderSettings.fogColor = Color.Lerp(skyCol, fogTint, 0.10f);

            // 云漂移 + 云影（减弱动效时冻结）。云只沿 x 漂移（y/z 不变）。
            if (!ReducedMotion)
            {
                float spd = CurrentKey == "storm" ? 2.6f : (CurrentKey == "cloudy" || CurrentKey == "overcast") ? 1.5f : 1.0f;
                for (int i = 0; i < _clouds.Count; i++)
                {
                    var c = _clouds[i];
                    Vector3 p = c.position;
                    p.x += delta * (1f + i * 0.17f) * spd * 2f;
                    if (p.x > 300f) p.x = -300f;
                    c.position = p;
                    // 小云片跟主云片走（由主云片位置 + 固定偏移重算，云团不散开）。
                    for (int j = 0; j < 2; j++)
                    {
                        int si = i * 2 + j;
                        if (si < _cloudSats.Count)
                            _cloudSats[si].position = p + _cloudSatOff[si];
                    }
                }
                // 云影加深一档（阴天云影是太阳阴影关闭后唯一的地面明暗变化；雨/暴雨保持 0）。
                float blobTarget = CurrentKey == "cloudy" ? 0.18f : CurrentKey == "overcast" ? 0.24f : 0f;
                for (int i = 0; i < _shadowBlobs.Count; i++)
                {
                    var mat = _shadowBlobMats[i];
                    Color col = mat.GetColor("_BaseColor");
                    col.a += (blobTarget - col.a) * 0.03f;
                    mat.SetColor("_BaseColor", col);
                    _shadowBlobs[i].gameObject.SetActive(col.a > 0.01f);
                    Vector3 bp = _shadowBlobs[i].position;
                    bp.x += delta * 3.2f * spd;
                    if (bp.x > 240f) bp.x = -240f;
                    _shadowBlobs[i].position = bp;
                }
            }

            // Billboard：云片始终面向主相机（GD BILLBOARD_ENABLED 的等价做法）。
            // 与漂移分开：减弱动效冻结漂移时，朝向仍跟相机走（GD 的 billboard 是材质属性，常开）。
            if (_mainCam != null)
            {
                for (int i = 0; i < _clouds.Count; i++)
                {
                    var c = _clouds[i];
                    c.rotation = Quaternion.LookRotation(c.position - _mainCam.transform.position, Vector3.up);
                    for (int j = 0; j < 2; j++)
                    {
                        int si = i * 2 + j;
                        if (si < _cloudSats.Count)
                            _cloudSats[si].rotation = Quaternion.LookRotation(_cloudSats[si].position - _mainCam.transform.position, Vector3.up);
                    }
                }
            }

            // 暴雨闪电（减弱动效时不闪）。
            if (CurrentKey == "storm" && !ReducedMotion)
            {
                if (_t > _nextFlash)
                {
                    _flashUntil = _t + 0.14f;
                    _nextFlash = _t + 3f + UnityEngine.Random.value * 6f;
                }
                _flashLight.intensity = _t < _flashUntil ? 2.2f : 0f;
            }
            else if (_flashLight != null)
            {
                _flashLight.intensity = 0f;
            }
        }
    }
}

// ================================================================
// 移植说明（没法原样移植的地方）
// ================================================================
// 1. 天空盒：Godot ProceduralSkyMaterial 有 sky_top / sky_horizon / ground_bottom /
//    ground_horizon 四个颜色 + sky/ground energy 两个乘子；Unity 内置 Skybox/Procedural
//    只有 _SkyTint / _GroundColor 两个颜色槽。本文件把 horizon 混白 0.16 近似进顶色，
//    sky/ground energy 折进 tint 亮度（skyE*dayF、gndE*dayF）。想要四色渐变须写自定义
//    skybox shader（不在本次范围），或改用程序化 cubemap。
// 2. 云贴图：Godot 用实拍云照片（assets/external/clouds/wikimedia-commons/，CC0/CC-BY）；
//    本文件用程序化 Texture2D 现画（GenerateCloudTexture），云形是近似，不是实拍。
//    若要原样，需把两张 png 导进 Unity 工程并在 Setup 里用 Resources/Addressables 加载。
// 3. 雾：Godot 雾密度数值照搬进 FogMode.Exponential；指数雾衰减曲线（exp vs exp2）
//    与 Godot 是否一致未验证，需渲染探针核对（总览 235–380 m 透过率）。
// 4. 太阳光强：Godot light_energy 数值照搬进 Light.intensity；Unity 物理光单位下绝对亮度
//    需以探针核对（GD 注释：晴天正午地面总光照约 1.0× 反照率 SPEC #69B45E）。
// 5. 色调映射：Godot 保持 LINEAR、不用 ACES（R2-T7 探针证伪）；Unity URP 默认 ACES 的话
//    会全帧提亮，须在 URP Asset 里把 Tonemapping 设为 None（或 Linear）才能对上。
// 6. 环境光：GD 注释称 ambient_light_energy 在 GL Compatibility 下对 SKY 天光源不起作用，
//    数值只保留；Unity 里 RenderSettings.ambientIntensity 确实起作用，照搬的 0.12–0.28
//    是否偏亮/偏暗需探针核对。
// 7. 雨丝初速度方向：假定 ParticleSystem 盒形发射的初速度沿局部 +Y（Unity 默认发射方向），
//    故用 FromToRotation 把 +Y 旋到 GD 雨向 (0.12,-1,0.05)。若实测雨丝横飞，改旋转即可。
// 8. 雨 visibility_aabb：GD 曾因 8 m 立方 AABB 导致细节机位零雨丝；Unity 粒子包围盒由存活
//    粒子自动计算，无需手动设 AABB（若仍被裁剪，再查 ParticleSystemRenderer 的 bounds）。
// 9. 云的 BILLBOARD：Godot 是材质 billboard_mode；Unity 无等价材质开关，本文件每帧
//    LookRotation 面向主相机（7 组 + 14 张小云片，共 21 次 LookAt/帧，开销可忽略）。
// 10. 天空盒 shader 查找：Shader.Find("Skybox/Procedural") 与
//     Shader.Find("Universal Render Pipeline/Unlit") 在 URP 工程里是否可用，
//     需在 Unity 6000.3 + URP 17.3 下实测；找不到时天空回退纯色、云/雨材质会是 null
//     （MakeUnlitTransparent 未做 null 保护——若 Unlit 找不到，须改用内置 Unlit/Transparent）。
