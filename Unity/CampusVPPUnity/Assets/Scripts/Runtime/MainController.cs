// MainController.cs
// Unity 版 VPP 全真模拟主控制器：接线仿真引擎、天气、相机、UI、地下模式与细节场景。
// 对应 Godot 版 main.gd 的职责（只读蓝本移植）。时间播放速率照搬 Godot：2 秒推进 1 仿真小时。
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace CampusVPP
{
    public class MainController : MonoBehaviour
    {
        public static MainController Instance { get; private set; }

        // 教室三种策略的实时结果（供面板读取）
        public static Dictionary<string, Dictionary<string, float>> ClassroomResults { get; private set; }

        SimEngine sim;
        WeatherSystem weather;
        UIManager ui;
        CameraFly camFly;
        UndergroundMode underground;
        DetailScenes details;
        Labels3D labels;
        ClassroomModel classroom;
        Light sun;
        Camera mainCam;

        string currentWeather = "sunny";
        string currentScene = "overview";
        string classroomStrategy = "opt";
        string acDriveKey = "";
        float hour = 9f;
        bool playing;
        string qualityTier = "balanced";
        float refreshTimer;
        float perfTimer;
        int perfFrames;
        string perfPath;

        void Awake()
        {
            Instance = this;
            mainCam = GameObject.Find("Campus/AerialCamera")?.GetComponent<Camera>() ?? Camera.main;
            sun = GameObject.Find("Campus/Sun")?.GetComponent<Light>();
        }

        void Start()
        {
            // 仿真引擎（参数在 RebuildSim 里填；首次 Build 在天气建好后做）
            sim = new SimEngine();

            // 天气
            var weatherGO = new GameObject("Weather");
            weather = weatherGO.AddComponent<WeatherSystem>();
            weather.Setup(sun);
            weather.SetWeather(currentWeather);
            RebuildSim();

            // 相机
            camFly = mainCam.gameObject.AddComponent<CameraFly>();
            camFly.SnapTo(CameraFly.Overview);

            // 地下模式与细节场景
            underground = new GameObject("Underground").AddComponent<UndergroundMode>();
            underground.Setup();
            details = new GameObject("DetailScenes").AddComponent<DetailScenes>();
            details.Setup();
            details.SetVisible(currentScene);

            // 教室模型：三种策略各算一次（按当前天气；切天气后在 OnWeatherSelected 里重算）
            classroom = new ClassroomModel();
            RebuildClassroomResults();

            // 3D 标签
            Font uiFont = LoadCJKFont();
            labels = new GameObject("Labels").AddComponent<Labels3D>();
            labels.Setup(uiFont, mainCam);

            // UI
            ui = new GameObject("UI").AddComponent<UIManager>();
            ui.Setup(sim, weather, uiFont,
                OnSceneSelected, OnWeatherSelected, OnQualitySelected,
                OnHourChanged, OnPlayToggled, OnUndergroundToggled);
            ui.ShellToggled += open => details.SetStorageShellTransparent(open);
            ui.ClassroomStrategyChanged += s => classroomStrategy = s;
            ui.SetScene(currentScene);

            // 画质：已保存的选择 > 显卡自动检测（照搬 quality_settings.gd 的优先级）
            qualityTier = QualityTiers.LoadSavedTier();
            if (string.IsNullOrEmpty(qualityTier)) qualityTier = QualityTiers.DetectTier();
            QualityTiers.ApplyTier(qualityTier, mainCam, sun);
            ui.SetQualityTier(qualityTier);

            // 性能日志（照搬 Godot perf.log：启动行 + 每 2 秒一行 fps/frame_ms）
            perfPath = Path.Combine(Application.persistentDataPath, "perf.log");
            try
            {
                File.AppendAllText(perfPath,
                    $"[CampusVPP] start gpu={SystemInfo.graphicsDeviceName} tier={qualityTier} res={Screen.width}x{Screen.height}\n");
            }
            catch (System.Exception) { /* 写不下就跳过，不影响运行 */ }

            ui.Refresh(hour);
        }

        void RebuildSim()
        {
            var p = new SimParams
            {
                Cap = 215f, Pow = 100f, ReservePct = 0.5561f, PvCap = 800f,
                LoadPk = 338f, AcSet = 26.5f, EvRate = 0.30f,
                PricePeak = 0.5583f, PriceValley = 0.3583f, CfAvg = 0.5827f
            };
            sim.Build(p, weather.CurrentPreset);
        }

        // 教室三策略重算（按当前天气设室外温度偏移；切天气后必须重算，否则是晴天旧数）。
        void RebuildClassroomResults()
        {
            var w = weather != null ? weather.CurrentPreset : null;
            classroom.SetWeather(ToutDeltaFor(currentWeather),
                w != null ? w.PvFactor : 1f, w != null ? w.Rise : 6f, w != null ? w.Set : 19f);
            ClassroomResults = new Dictionary<string, Dictionary<string, float>>
            {
                { "gate", classroom.Simulate("gate") },
                { "const", classroom.Simulate("const") },
                { "opt", classroom.Simulate("opt") }
            };
        }

        // tout_delta 不在 WeatherPreset 契约内，按 weather.json 自带：
        // 晴 0 / 多云 -1.5 / 阴 -3 / 雨 -4.5 / 暴雨 -5.5（与 ScenePanel 同表）。
        static float ToutDeltaFor(string key)
        {
            switch (key)
            {
                case "cloudy": return -1.5f;
                case "overcast": return -3f;
                case "rain": return -4.5f;
                case "storm": return -5.5f;
                default: return 0f;
            }
        }

        void Update()
        {
            float delta = Time.deltaTime;
            if (playing)
            {
                hour += delta * 0.5f; // 2 秒推进 1 仿真小时（照搬 Godot）
                if (hour >= 24f)
                {
                    hour = 24f;
                    playing = false;
                    ui.SetPlaying(false);
                }
            }
            weather.UpdateFrame(hour, delta);

            refreshTimer += delta;
            if (refreshTimer >= 0.25f)
            {
                refreshTimer = 0f;
                ui.Refresh(hour);
                // 细节场景实时驱动：储能 SOC 指示/风扇流光 + 3D 标签 SOC。
                var st = sim.StateAt(hour);
                details.SetSoc(st.Soc);
                details.UpdateStorageFrame(st.Batt, 0.25f);
                labels.SetSoc(st.Soc);
                // 教室 3D 内景：按当前策略的逐点温度/空调开关驱动导风板与温度计
                //（策略或天气变了才重算一次序列，否则直接取缓存的逐点值）。
                string acKey = classroomStrategy + "|" + currentWeather;
                if (acKey != acDriveKey)
                {
                    acDriveKey = acKey;
                    classroom.Simulate(classroomStrategy);
                }
                details.SetAc(classroom.AcOnAt(hour), classroom.TempAt(hour), Time.time);
            }

            perfTimer += delta;
            perfFrames++;
            if (perfTimer >= 2f)
            {
                float fps = perfFrames / perfTimer;
                perfTimer = 0f;
                perfFrames = 0;
                try
                {
                    File.AppendAllText(perfPath,
                        $"fps={fps:F1} frame_ms={(1000f / Mathf.Max(fps, 0.01f)):F1} hour={hour:F2} scene={currentScene} wx={currentWeather}\n");
                }
                catch (System.Exception) { /* 忽略 */ }
            }
        }

        // ---- UI 回调 ----

        void OnSceneSelected(string key)
        {
            currentScene = key;
            details.SetVisible(key); // 进储能场景时自动开壳，出场景时关壳
            ui.SetScene(key);
            ui.SetShellOpen(key == "storage"); // 面板开关文案与壳体状态同步
            switch (key)
            {
                case "pv": camFly.FlyTo(CameraFly.PV); break;
                case "storage": camFly.FlyTo(CameraFly.Storage); break;
                case "classroom": camFly.FlyTo(CameraFly.Classroom); break;
                case "charge": camFly.FlyTo(CameraFly.Charge); break;
                case "dist": camFly.FlyTo(CameraFly.Dist); break;
                default: camFly.FlyTo(CameraFly.Overview); break;
            }
        }

        void OnWeatherSelected(string key)
        {
            currentWeather = key;
            weather.SetWeather(key);
            RebuildSim();
            RebuildClassroomResults();
            ui.Refresh(hour);
        }

        void OnQualitySelected(string tier)
        {
            qualityTier = tier;
            QualityTiers.ApplyTier(tier, mainCam, sun);
            QualityTiers.SaveTier(tier);
            ui.SetQualityTier(tier);
        }

        void OnHourChanged(float h)
        {
            hour = Mathf.Clamp(h, 0f, 24f);
            ui.Refresh(hour);
        }

        void OnPlayToggled(bool play)
        {
            playing = play;
            if (playing && hour >= 24f) hour = 0f; // 播完重播从 0 点开始
        }

        void OnUndergroundToggled(bool on)
        {
            underground.SetVisible(on);
            if (on) camFly.FlyTo(CameraFly.Underground);
            else camFly.FlyTo(CameraFly.Overview);
        }

        // ---- 字体 ----

        // 中文字体：运行时从操作系统取（Windows 微软雅黑 / macOS 苹方 / Linux Noto Sans CJK），
        // 找不到就返回 null，由 UIManager/Labels3D 回退默认字体。
        static Font LoadCJKFont()
        {
            string[] names = { "Microsoft YaHei", "PingFang SC", "Noto Sans CJK SC", "Noto Sans SC" };
            foreach (var n in names)
            {
                try
                {
                    var f = Font.CreateDynamicFontFromOSFont(n, 16);
                    if (f != null) return f;
                }
                catch (System.Exception) { /* 试下一个 */ }
            }
            return null;
        }
    }
}
