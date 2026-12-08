// UIManager.cs
// 校园综合能源协同调度 · 全真模拟 —— 顶栏 / 场景栏 / 天气胶囊 / 时间控制 /
// 运行方式对照面板（ABC）/ 右侧场景面板（ScenePanel）的总装。
// 移植自 Godot 版 scripts/ui_controller.gd + main.gd _setup_ui()。
// 全部控件运行时用代码创建（不用预制体、不依赖 .unity 场景文件）；
// 只发回调、不算数、不直接引用 CameraFly / UndergroundMode 等其他类，
// 场景切换、天气、画质、时间、播放、地下模式全部走 Setup 传入的回调解耦。
//
// 统一 key（全项目约定，勿改）：
//   场景：overview（校园总览）、pv（光伏屋顶）、storage（储能站）、
//         classroom（教室舒适）、charge（充电区 V2G）、dist（配电房）；
//   天气：sunny、cloudy、overcast、rain、storm（晴/多云/阴/雨/暴雨）；
//   画质：high、balanced、smooth、igpu（高画质/均衡/流畅/核显）。
//
// 对接契约 —— 与仿真子线已落地的 SimEngine.cs / WeatherSystem.cs /
// ClassroomModel.cs 对表（本 UI 线只读这些成员，不自创名字）：
//   SimEngine（SimEngine.cs）：
//     float[] Load, Pv, Grid, Batt, Soc, EvDis  // 96 点，15 分钟一步
//     float PvGen      // 当日光伏发电量 kWh（晴天约 3400）
//     float SelfUse    // 光伏自用率 0..1
//     float FloorSoc   // 保留线 SOC，0.5561（未 Build 时为 0，UI 用 0.5561 兜底）
//     SimState StateAt(float hour)   // 字段 Soc/Pv/Load/Grid/Batt/Ev/Hour/Price/Cf
//     static string FormatHour(float h)  // "HH:MM"
//     （储能容量 215 kWh / 主变 3000 kVA 用本文件与 ScenePanel.cs 的常量，
//      与 MainController.RebuildSim 的 SimParams 一致。）
//   WeatherSystem（WeatherSystem.cs，MonoBehaviour）：
//     string CurrentKey              // "sunny" 等
//     WeatherPreset Current          // 字段 Key/Name/PvFactor/LoadFactor/Rise/Set/
//                                    //   LightFactor/CloudCover/Rain
//     （tout_delta 不在 WeatherSystem 契约内：ScenePanel.cs 按 weather.json
//      自带一张 key→tout_delta 表：晴 0 / 多云 -1.5 / 阴 -3 / 雨 -4.5 / 暴雨 -5.5。）
//   ClassroomModel（ClassroomModel.cs，纯计算类）：
//     Dictionary<string,float> Simulate(string strategy)  // "gate"/"const"/"opt"，
//       // 键 kwh/cost/comfort_pct；温度序列须紧接着读 LastTemps/LastAcOn
//       //（下一次 Simulate 会覆盖）。ScenePanel 与 Charts 各持一个实例，
//       // 天气由 ScenePanel.Show() 时按当前 WeatherPreset 同步。
//
// 字体：uiFont 由调用方传入（NotoSansSC）；为 null 时回退系统字体
// （Windows "Microsoft YaHei"，macOS "PingFang SC"，再退 Noto Sans CJK SC，
// 最后退 Unity 内置 LegacyRuntime）。所有 Label/Button/Dropdown 都显式挂字体。

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace CampusVPP
{
    // 注意：SimState / ClassroomModel 由仿真子线提供（SimEngine.cs / ClassroomModel.cs），
    // 本文件不自创 DTO。SimState 字段：Soc/Pv/Load/Grid/Batt/Ev/Hour/Price/Cf；
    // 教室用 ClassroomModel.Simulate(strategy)（返回 Dictionary<string,float>，
    // 含 kwh/cost/comfort_pct；温度序列见 LastTemps/LastAcOn，每次 Simulate 后立即取，
    // 因为下一次 Simulate 会覆盖它们）。
    // ---------- uGUI 代码建 UI 的小工具（UIManager / ScenePanel 共用） ----------
    internal static class VppUiKit
    {
        public static Font Font;

        public static readonly Color ColDark = new Color32(0x1E, 0x29, 0x3B, 255);
        public static readonly Color ColTitle = new Color32(0x0F, 0x17, 0x2A, 255);
        public static readonly Color ColMid = new Color32(0x47, 0x55, 0x69, 255);
        public static readonly Color ColAccent = new Color32(0x0F, 0x76, 0x6E, 255);
        public static readonly Color ColAccentText = new Color32(0x04, 0x78, 0x57, 255);
        public static readonly Color ColBorder = new Color32(0xE2, 0xE8, 0xF0, 255);
        public static readonly Color ColDanger = new Color32(0xDC, 0x26, 0x26, 255);
        public static readonly Color ColBlue = new Color32(0x02, 0x84, 0xC7, 255);
        public static readonly Color ColSocGreen = new Color32(0x05, 0x96, 0x69, 255);
        public static readonly Color ColDarkPill = new Color32(0x33, 0x41, 0x55, 255);
        public static readonly Color ColWhite = Color.white;

        static readonly Dictionary<int, Sprite> RoundedCache = new Dictionary<int, Sprite>();
        static readonly Dictionary<Button, bool> DarkButtons = new Dictionary<Button, bool>();

        // 圆角矩形 sprite（白底、透明圆角，9 切片；radius=0 为直角）。
        // Godot 的 10px 圆角按钮 / 22px 胶囊在 Unity 里没有现成样式，用这张程序化贴图代替。
        public static Sprite RoundedSprite(int radius)
        {
            Sprite s;
            if (RoundedCache.TryGetValue(radius, out s)) return s;
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;
            var px = new Color32[size * size];
            float r = radius <= 0 ? 0f : radius / 10f * 16f; // radius 以 10px 设计稿为基准换算
            r = Mathf.Min(r, size / 2f - 1f);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Min(x, size - 1 - x);
                    float dy = Mathf.Min(y, size - 1 - y);
                    bool inside = true;
                    if (r > 0f && dx < r && dy < r)
                    {
                        float cx = r - dx, cy = r - dy;
                        inside = cx * cx + cy * cy <= r * r;
                    }
                    px[y * size + x] = inside ? new Color32(255, 255, 255, 255) : new Color32(255, 255, 255, 0);
                }
            tex.SetPixels32(px);
            tex.Apply(false);
            s = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(16, 16, 16, 16));
            RoundedCache[radius] = s;
            return s;
        }

        public static GameObject Row(Transform parent, int spacing)
        {
            var go = new GameObject("Row", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            go.transform.SetParent(parent, false);
            var g = go.GetComponent<HorizontalLayoutGroup>();
            g.spacing = spacing;
            g.childControlWidth = true; g.childControlHeight = true;
            g.childForceExpandWidth = false; g.childForceExpandHeight = false;
            g.childAlignment = TextAnchor.MiddleLeft;
            return go;
        }
        public static GameObject Row(GameObject parent, int spacing) { return Row(parent.transform, spacing); }

        public static Text Label(Transform parent, string text, int size, Color color, TextAnchor align, bool bold = false)
        {
            var go = new GameObject("Label", typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>();
            t.font = Font;
            t.fontSize = size;
            t.text = text;
            t.color = color;
            t.alignment = align;
            t.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            return t;
        }
        public static Text Label(GameObject parent, string text, int size, Color color, TextAnchor align, bool bold = false)
        {
            return Label(parent.transform, text, size, color, align, bold);
        }

        public static void Flex(GameObject go)
        {
            var le = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
            le.flexibleWidth = 1f;
        }

        public static void SetSize(GameObject go, float w, float h)
        {
            var le = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
            if (w > 0) le.preferredWidth = w; else le.flexibleWidth = 1f;
            if (h > 0) le.preferredHeight = h;
            le.minHeight = h > 0 ? h : le.minHeight;
        }

        // 实色按钮：白底 + 细描边（Godot UITokens.style_solid_button 同款 token）。
        // transition 关掉、颜色由 SetButtonActive 全权管理，避免 Button 的 ColorTint
        // 把 Image.color 盖掉。按压动效（Godot 的弹簧）本版不做，见汇报。
        public static Button Button(Transform parent, string text, Font font, int size, Action onClick, bool dark = false)
        {
            var go = new GameObject("Button", typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            var img = go.GetComponent<Image>();
            img.sprite = RoundedSprite(10);
            img.type = Image.Type.Sliced;
            img.color = dark ? ColDarkPill : ColWhite;
            var btn = go.GetComponent<Button>();
            btn.targetGraphic = img;
            btn.transition = Selectable.Transition.None;
            var le = go.AddComponent<LayoutElement>();
            le.minHeight = 44; le.preferredHeight = 44;
            var label = Label(go.transform, text, size, dark ? ColWhite : ColDark, TextAnchor.MiddleCenter);
            label.GetComponent<RectTransform>().anchorMin = Vector2.zero;
            label.GetComponent<RectTransform>().anchorMax = Vector2.one;
            label.GetComponent<RectTransform>().offsetMin = Vector2.zero;
            label.GetComponent<RectTransform>().offsetMax = Vector2.zero;
            DarkButtons[btn] = dark;
            if (onClick != null) btn.onClick.AddListener(() => onClick());
            return btn;
        }
        public static Button Button(GameObject parent, string text, Font font, int size, Action onClick, bool dark = false)
        {
            return Button(parent.transform, text, font, size, onClick, dark);
        }

        public static void SetText(Button b, string text)
        {
            var t = b.GetComponentInChildren<Text>();
            if (t != null) t.text = text;
        }

        // 激活态 = 深绿 #0f766e + 白字（与 Godot 玻璃/实色按钮的激活态一致）；
        // 非激活：深色按钮回深灰底白字，浅色按钮回白底深色字。
        public static void SetButtonActive(Button b, bool active)
        {
            if (b == null) return;
            bool dark = false;
            DarkButtons.TryGetValue(b, out dark);
            b.GetComponent<Image>().color = active ? ColAccent : (dark ? ColDarkPill : ColWhite);
            var t = b.GetComponentInChildren<Text>();
            if (t != null) t.color = active || dark ? ColWhite : ColDark;
        }
        public static void SetToggleActive(Button b, bool active) { SetButtonActive(b, active); }

        // 下拉框（教室策略用）：白底 + 描边，弹层模板代码搭建。
        public static Dropdown Dropdown(Transform parent, Font font, string[] options, int selected, Action<int> onSelect)
        {
            var go = new GameObject("Dropdown", typeof(RectTransform), typeof(Image), typeof(Dropdown));
            go.transform.SetParent(parent, false);
            var bg = go.GetComponent<Image>();
            bg.sprite = RoundedSprite(10);
            bg.type = Image.Type.Sliced;
            bg.color = ColWhite;
            var le = go.AddComponent<LayoutElement>();
            le.minHeight = 44; le.preferredHeight = 44; le.flexibleWidth = 1f;
            var dd = go.GetComponent<Dropdown>();

            var capGO = new GameObject("Label", typeof(RectTransform), typeof(Text));
            capGO.transform.SetParent(go.transform, false);
            var cap = capGO.GetComponent<Text>();
            cap.font = font ?? Font; cap.fontSize = 16; cap.color = ColDark;
            cap.alignment = TextAnchor.MiddleLeft;
            var capRt = capGO.GetComponent<RectTransform>();
            capRt.anchorMin = Vector2.zero; capRt.anchorMax = Vector2.one;
            capRt.offsetMin = new Vector2(12, 2); capRt.offsetMax = new Vector2(-12, -2);
            dd.captionText = cap;

            // 弹层模板：Template > Viewport > Content > Item(Toggle)。
            var tplGO = new GameObject("Template", typeof(RectTransform), typeof(Image), typeof(ScrollRect));
            tplGO.transform.SetParent(go.transform, false);
            var tplImg = tplGO.GetComponent<Image>();
            tplImg.sprite = RoundedSprite(10); tplImg.type = Image.Type.Sliced; tplImg.color = ColWhite;
            var tplRt = tplGO.GetComponent<RectTransform>();
            tplRt.anchorMin = new Vector2(0, 0); tplRt.anchorMax = new Vector2(1, 0);
            tplRt.pivot = new Vector2(0.5f, 1);
            tplRt.sizeDelta = new Vector2(0, 132);
            var tplScroll = tplGO.GetComponent<ScrollRect>();

            var vpGO = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(Mask));
            vpGO.transform.SetParent(tplGO.transform, false);
            vpGO.GetComponent<Image>().color = new Color(0, 0, 0, 0);
            var vpRt = vpGO.GetComponent<RectTransform>();
            vpRt.anchorMin = Vector2.zero; vpRt.anchorMax = Vector2.one;
            vpRt.offsetMin = Vector2.zero; vpRt.offsetMax = Vector2.zero;
            tplScroll.viewport = vpRt;

            var contentGO = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            contentGO.transform.SetParent(vpGO.transform, false);
            var cRt = contentGO.GetComponent<RectTransform>();
            cRt.anchorMin = new Vector2(0, 1); cRt.anchorMax = new Vector2(1, 1);
            cRt.pivot = new Vector2(0.5f, 1); cRt.sizeDelta = new Vector2(0, 0);
            var cvlg = contentGO.GetComponent<VerticalLayoutGroup>();
            cvlg.childControlWidth = true; cvlg.childControlHeight = true;
            cvlg.childForceExpandWidth = true; cvlg.childForceExpandHeight = false;
            contentGO.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            tplScroll.content = cRt;
            tplScroll.horizontal = false;

            var itemGO = new GameObject("Item", typeof(RectTransform), typeof(Toggle));
            itemGO.transform.SetParent(contentGO.transform, false);
            var itemRt = itemGO.GetComponent<RectTransform>();
            itemRt.sizeDelta = new Vector2(0, 40);
            var itemBg = itemGO.AddComponent<Image>();
            itemBg.color = ColWhite;
            var itemTgl = itemGO.GetComponent<Toggle>();
            var checkGO = new GameObject("Checkmark", typeof(RectTransform), typeof(Image));
            checkGO.transform.SetParent(itemGO.transform, false);
            var checkImg = checkGO.GetComponent<Image>();
            checkImg.color = ColAccent;
            var checkRt = checkGO.GetComponent<RectTransform>();
            checkRt.anchorMin = new Vector2(0, 0.5f); checkRt.anchorMax = new Vector2(0, 0.5f);
            checkRt.sizeDelta = new Vector2(16, 16); checkRt.anchoredPosition = new Vector2(14, 0);
            itemTgl.graphic = checkImg;
            itemTgl.targetGraphic = itemBg;
            var itemLabelGO = new GameObject("Label", typeof(RectTransform), typeof(Text));
            itemLabelGO.transform.SetParent(itemGO.transform, false);
            var itemLabel = itemLabelGO.GetComponent<Text>();
            itemLabel.font = font ?? Font; itemLabel.fontSize = 16; itemLabel.color = ColDark;
            itemLabel.alignment = TextAnchor.MiddleLeft;
            var itemLabelRt = itemLabelGO.GetComponent<RectTransform>();
            itemLabelRt.anchorMin = Vector2.zero; itemLabelRt.anchorMax = Vector2.one;
            itemLabelRt.offsetMin = new Vector2(38, 0); itemLabelRt.offsetMax = Vector2.zero;
            itemTgl.isOn = true;

            dd.template = tplRt;
            dd.itemText = itemLabel;
            dd.options = new List<Dropdown.OptionData>();
            foreach (string o in options) dd.options.Add(new Dropdown.OptionData(o));
            dd.value = Mathf.Clamp(selected, 0, options.Length - 1);
            dd.RefreshShownValue();
            tplGO.SetActive(false);
            if (onSelect != null) dd.onValueChanged.AddListener(i => onSelect(i));
            return dd;
        }

        // 时间滑杆 0–24（步长 0.25 由调用方在 Slider 上设 wholeNumbers=false 后处理；
        // 这里直接建 0–24 连续杆，onChanged 回调里由调用方取整到 0.25）。
        public static Slider Slider(Transform parent, float width, Action<float> onChanged)
        {
            var go = new GameObject("Slider", typeof(RectTransform), typeof(Slider));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(width, 24);
            var le = go.AddComponent<LayoutElement>();
            le.preferredWidth = width; le.preferredHeight = 24;
            var s = go.GetComponent<Slider>();
            s.minValue = 0f; s.maxValue = 24f;
            s.transition = Selectable.Transition.None;

            var bgGO = new GameObject("Background", typeof(RectTransform), typeof(Image));
            bgGO.transform.SetParent(go.transform, false);
            var bgImg = bgGO.GetComponent<Image>();
            bgImg.sprite = RoundedSprite(5); bgImg.type = Image.Type.Sliced;
            bgImg.color = ColBorder;
            var bgRt = bgGO.GetComponent<RectTransform>();
            bgRt.anchorMin = new Vector2(0, 0.5f); bgRt.anchorMax = new Vector2(1, 0.5f);
            bgRt.offsetMin = new Vector2(0, -4); bgRt.offsetMax = new Vector2(0, 4);

            var fillAreaGO = new GameObject("Fill Area", typeof(RectTransform));
            fillAreaGO.transform.SetParent(go.transform, false);
            var faRt = fillAreaGO.GetComponent<RectTransform>();
            faRt.anchorMin = new Vector2(0, 0.5f); faRt.anchorMax = new Vector2(1, 0.5f);
            faRt.offsetMin = new Vector2(0, -4); faRt.offsetMax = new Vector2(0, 4);
            var fillGO = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fillGO.transform.SetParent(fillAreaGO.transform, false);
            var fillImg = fillGO.GetComponent<Image>();
            fillImg.sprite = RoundedSprite(5); fillImg.type = Image.Type.Sliced;
            fillImg.color = ColAccent;
            var fillRt = fillGO.GetComponent<RectTransform>();
            fillRt.anchorMin = new Vector2(0, 0); fillRt.anchorMax = new Vector2(0, 1);
            fillRt.offsetMin = Vector2.zero; fillRt.offsetMax = Vector2.zero;
            s.fillRect = fillRt;

            var handleAreaGO = new GameObject("Handle Slide Area", typeof(RectTransform));
            handleAreaGO.transform.SetParent(go.transform, false);
            var haRt = handleAreaGO.GetComponent<RectTransform>();
            haRt.anchorMin = new Vector2(0, 0.5f); haRt.anchorMax = new Vector2(1, 0.5f);
            haRt.offsetMin = new Vector2(0, -10); haRt.offsetMax = new Vector2(0, 10);
            var handleGO = new GameObject("Handle", typeof(RectTransform), typeof(Image));
            handleGO.transform.SetParent(handleAreaGO.transform, false);
            var handleImg = handleGO.GetComponent<Image>();
            handleImg.sprite = RoundedSprite(10); handleImg.type = Image.Type.Sliced;
            handleImg.color = ColWhite;
            var handleRt = handleGO.GetComponent<RectTransform>();
            handleRt.sizeDelta = new Vector2(20, 20);
            s.handleRect = handleRt;
            s.targetGraphic = handleImg;
            if (onChanged != null) s.onValueChanged.AddListener(v => onChanged(v));
            return s;
        }
    }

    // ---------- 总装：Canvas + 顶栏 + 场景栏 + 天气胶囊 + ABC 对照面板 + 场景面板 ----------
    public class UIManager : MonoBehaviour
    {
        // E 套对照数（data/strategies.json，2026-11-29 第三轮包；D 套旧数已废弃）。
        // ABC 面板直接显示精确数（Godot 版为展示模糊到十位，本版按任务书用权威精确数）。
        const float BaseGridKwh = 2866.1f, StudyGridKwh = 2778.3f;
        const float BaseCostYuan = 1328.55f, StudyCostYuan = 1279.56f;
        const float BaseCo2Kg = 1670.06f, StudyCo2Kg = 1618.93f;
        const float BasePeakKw = 335.0f, StudyPeakKw = 280.5f;
        const float BaseSelfUsePct = 78.7f, StudySelfUsePct = 81.8f;
        const float BaseBackupH = 7.91f, StudyBackupH = 4.40f;

        static readonly string[] SceneKeys = { "overview", "pv", "storage", "classroom", "charge", "dist" };
        static readonly string[] SceneNames = { "校园总览", "光伏屋顶", "储能站", "教室舒适", "充电区 V2G", "配电房" };
        static readonly string[] WeatherKeys = { "sunny", "cloudy", "overcast", "rain", "storm" };
        static readonly string[] WeatherNames = { "晴", "多云", "阴", "雨", "暴雨" };
        static readonly string[] QualityKeys = { "high", "balanced", "smooth", "igpu" };
        static readonly string[] QualityNames = { "高画质", "均衡", "流畅", "核显" };

        const float TopBarH = 56f;
        const float SceneBarH = 56f;
        const float AbcH = 300f;

        SimEngine _sim;
        WeatherSystem _weather;
        Font _font;
        Action<string> _onScene, _onWeather, _onQuality;
        Action<float> _onHour;
        Action<bool> _onPlay, _onUnderground;

        RectTransform _panelRect;
        ScenePanel _panel;
        GameObject _abcPanel;
        bool _abcVisible;
        string _sceneKey = "overview";
        string _weatherKey = "sunny";
        string _qualityTier = "high";
        bool _playing;
        bool _underground;
        float _hour = 12f;

        Text _clockLabel, _timeLabel, _modeChip;
        Slider _slider;
        Button _playBtn, _underBtn, _abcBtn;
        readonly Dictionary<string, Button> _sceneButtons = new Dictionary<string, Button>();
        readonly Dictionary<string, Button> _wxButtons = new Dictionary<string, Button>();
        readonly Dictionary<string, Button> _qualityButtons = new Dictionary<string, Button>();

        // 附加事件（Setup 签名之外，供主控制器按需订阅；不订阅也不影响）：
        // 储能外壳开关、教室策略下拉——ScenePanel 内部状态已同步，3D 联动走这里。
        public event Action<bool> ShellToggled;
        public event Action<string> ClassroomStrategyChanged;

        public void Setup(SimEngine sim, WeatherSystem weather, Font uiFont,
            Action<string> onScene, Action<string> onWeather, Action<string> onQuality,
            Action<float> onHour, Action<bool> onPlay, Action<bool> onUnderground)
        {
            _sim = sim;
            _weather = weather;
            _onScene = onScene; _onWeather = onWeather; _onQuality = onQuality;
            _onHour = onHour; _onPlay = onPlay; _onUnderground = onUnderground;
            _font = ResolveFont(uiFont);
            VppUiKit.Font = _font;
            if (_weather != null && !string.IsNullOrEmpty(_weather.CurrentKey))
                _weatherKey = _weather.CurrentKey;

            EnsureEventSystem();
            var canvas = BuildCanvas();
            BuildTopBar(canvas.transform);
            BuildSceneBar(canvas.transform);
            BuildAbcPanel(canvas.transform);
            BuildScenePanel(canvas.transform);
            SetScene(_sceneKey);
            SetWeather(_weatherKey);
            SetQualityTier(_qualityTier);
            SetPlaying(false);
            Refresh(_hour);
        }

        Font ResolveFont(Font uiFont)
        {
            if (uiFont != null) return uiFont;
            // 回退：Windows "Microsoft YaHei"，macOS "PingFang SC"。
            string[] candidates;
            if (Application.platform == RuntimePlatform.OSXPlayer || Application.platform == RuntimePlatform.OSXEditor)
                candidates = new[] { "PingFang SC", "Noto Sans CJK SC", "Microsoft YaHei" };
            else
                candidates = new[] { "Microsoft YaHei", "Noto Sans CJK SC", "PingFang SC" };
            foreach (string name in candidates)
            {
                try
                {
                    Font f = Font.CreateDynamicFontFromOSFont(name, 16);
                    if (f != null) return f;
                }
                catch { /* 该名字不可用，试下一个 */ }
            }
            Font builtin = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            return builtin != null ? builtin : Font.CreateDynamicFontFromOSFont("Arial", 16);
        }

        void EnsureEventSystem()
        {
            if (UnityEngine.Object.FindFirstObjectByType<EventSystem>() == null)
                new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        }

        Canvas BuildCanvas()
        {
            var go = new GameObject("VppCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(transform, false);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            return canvas;
        }

        GameObject Bar(Transform parent, float top, float height, Color bg)
        {
            var go = new GameObject("Bar", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = bg;
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0, 1); rt.anchorMax = new Vector2(1, 1);
            rt.offsetMin = new Vector2(0, -top - height); rt.offsetMax = new Vector2(0, -top);
            return go;
        }

        void BuildTopBar(Transform canvas)
        {
            var topGO = Bar(canvas, 0, TopBarH, new Color(1, 1, 1, 0.95f));
            var g = topGO.AddComponent<HorizontalLayoutGroup>();
            g.padding = new RectOffset(16, 16, 6, 6);
            g.spacing = 8;
            g.childControlWidth = true; g.childControlHeight = true;
            g.childForceExpandWidth = false; g.childForceExpandHeight = true;
            g.childAlignment = TextAnchor.MiddleLeft;

            var title = VppUiKit.Label(topGO, "校园综合能源协同调度 · 全真模拟", 20, VppUiKit.ColTitle, TextAnchor.MiddleLeft, true);
            VppUiKit.Flex(title.gameObject);
            _modeChip = VppUiKit.Label(topGO, "本研究 · 保留线内调度", 14, VppUiKit.ColMid, TextAnchor.MiddleLeft);

            _playBtn = VppUiKit.Button(topGO, "开始仿真", _font, 16, OnPlayPressed);
            VppUiKit.SetSize(_playBtn.gameObject, 120, 44);
            _clockLabel = VppUiKit.Label(topGO, "12:00", 18, VppUiKit.ColDark, TextAnchor.MiddleCenter, true);
            _slider = VppUiKit.Slider(topGO.transform, 220, OnSliderChanged);
            _timeLabel = VppUiKit.Label(topGO, "12:00", 16, VppUiKit.ColDark, TextAnchor.MiddleCenter);

            _underBtn = VppUiKit.Button(topGO, "地下模式", _font, 16, OnUndergroundPressed);
            VppUiKit.SetSize(_underBtn.gameObject, 110, 44);

            // 画质：4 个按钮一组。
            var qRow = VppUiKit.Row(topGO, 4);
            for (int i = 0; i < QualityKeys.Length; i++)
            {
                string key = QualityKeys[i];
                var b = VppUiKit.Button(qRow, QualityNames[i], _font, 14, () => OnQualityPressed(key));
                VppUiKit.SetSize(b.gameObject, 64, 44);
                _qualityButtons[key] = b;
            }

            _abcBtn = VppUiKit.Button(topGO, "运行方式对照", _font, 16, OnAbcToggle);
            VppUiKit.SetSize(_abcBtn.gameObject, 132, 44);
        }

        void BuildSceneBar(Transform canvas)
        {
            var barGO = Bar(canvas, TopBarH, SceneBarH, new Color(1, 1, 1, 0.93f));
            var g = barGO.AddComponent<HorizontalLayoutGroup>();
            g.padding = new RectOffset(8, 8, 6, 6);
            g.spacing = 6;
            g.childControlWidth = true; g.childControlHeight = true;
            g.childForceExpandWidth = false; g.childForceExpandHeight = true;
            g.childAlignment = TextAnchor.MiddleCenter;

            for (int i = 0; i < SceneKeys.Length; i++)
            {
                string key = SceneKeys[i];
                var b = VppUiKit.Button(barGO, SceneNames[i], _font, 16, () => OnScenePressed(key));
                VppUiKit.SetSize(b.gameObject, key == "classroom" ? 112 : 92, 44);
                _sceneButtons[key] = b;
            }
            // 分隔线。
            var sep = new GameObject("Sep", typeof(RectTransform), typeof(Image));
            sep.transform.SetParent(barGO.transform, false);
            sep.GetComponent<Image>().color = VppUiKit.ColBorder;
            var sepLe = sep.AddComponent<LayoutElement>();
            sepLe.preferredWidth = 1; sepLe.preferredHeight = 24;

            for (int i = 0; i < WeatherKeys.Length; i++)
            {
                string key = WeatherKeys[i];
                var b = VppUiKit.Button(barGO, WeatherNames[i], _font, 16, () => OnWeatherPressed(key), true);
                VppUiKit.SetSize(b.gameObject, 48, 44);
                _wxButtons[key] = b;
            }
            var wxTag = VppUiKit.Label(barGO, "天气", 14, VppUiKit.ColMid, TextAnchor.MiddleLeft);
            wxTag.transform.SetAsFirstSibling();
        }

        void BuildAbcPanel(Transform canvas)
        {
            var go = new GameObject("AbcPanel", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(canvas, false);
            var bg = go.GetComponent<Image>();
            bg.sprite = VppUiKit.RoundedSprite(12);
            bg.type = Image.Type.Sliced;
            bg.color = new Color(1, 1, 1, 0.97f);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(1, 1); rt.anchorMax = new Vector2(1, 1);
            rt.offsetMin = new Vector2(-712, -(TopBarH + SceneBarH + AbcH));
            rt.offsetMax = new Vector2(-12, -(TopBarH + SceneBarH));
            var vlg = go.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(12, 12, 10, 10);
            vlg.spacing = 6;
            vlg.childControlWidth = true; vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true; vlg.childForceExpandHeight = false;

            var titleRow = VppUiKit.Row(go, 8);
            var title = VppUiKit.Label(titleRow, "运行方式对照（现状 vs 本研究）", 18, VppUiKit.ColTitle, TextAnchor.MiddleLeft, true);
            VppUiKit.Flex(title.gameObject);
            var close = VppUiKit.Button(titleRow, "关闭", _font, 14, OnAbcToggle);
            VppUiKit.SetSize(close.gameObject, 64, 36);

            AbcGridRow(go, new[] { "运行方式", "外购\nkWh/日", "电费\n元/日", "碳\nkg/日", "峰值\nkW", "自用率", "保供" }, true, null);
            AbcGridRow(go, new[]
            {
                "现状（仅应急备用）",
                BaseGridKwh.ToString("0.0"), BaseCostYuan.ToString("0.00"), BaseCo2Kg.ToString("0.00"),
                BasePeakKw.ToString("0.0"), BaseSelfUsePct.ToString("0.0") + "%", BaseBackupH.ToString("0.00") + "h 达标"
            }, false, VppUiKit.ColDark);
            AbcGridRow(go, new[]
            {
                "本研究（保留线内调度）",
                StudyGridKwh.ToString("0.0"), StudyCostYuan.ToString("0.00"), StudyCo2Kg.ToString("0.00"),
                StudyPeakKw.ToString("0.0"), StudySelfUsePct.ToString("0.0") + "%", StudyBackupH.ToString("0.00") + "h 达标"
            }, false, VppUiKit.ColAccentText);

            var note = VppUiKit.Label(go, "日减外购 87.8 kWh、日省电费 48.99 元、日减碳 51.13 kg、削峰 54.5 kW；" +
                "扣损耗后净收益约 18.3 元/日；年省电约 22,000 kWh、年减碳约 12.8 吨、年净收益约 4,563 元。", 14, VppUiKit.ColMid, TextAnchor.MiddleLeft);
            note.GetComponent<RectTransform>().sizeDelta = new Vector2(0, 40);
            var price = VppUiKit.Label(go, "峰段 8:00–21:00 0.5583 元/kWh · 谷段 21:00–次日 8:00 0.3583 元/kWh（无平段）", 14, VppUiKit.ColMid, TextAnchor.MiddleLeft);
            price.GetComponent<RectTransform>().sizeDelta = new Vector2(0, 20);
            _abcPanel = go;
            _abcPanel.SetActive(false);
        }

        void AbcGridRow(GameObject parent, string[] cells, bool header, Color? nameColor)
        {
            var row = VppUiKit.Row(parent, 4);
            for (int i = 0; i < cells.Length; i++)
            {
                Color c = header ? VppUiKit.ColTitle
                    : (i == 0 ? (nameColor ?? VppUiKit.ColDark) : VppUiKit.ColDark);
                var t = VppUiKit.Label(row, cells[i], header ? 15 : 15, c,
                    i == 0 ? TextAnchor.MiddleLeft : TextAnchor.MiddleCenter, header || i == 0);
                var le = t.gameObject.GetComponent<LayoutElement>() ?? t.gameObject.AddComponent<LayoutElement>();
                le.flexibleWidth = i == 0 ? 1.6f : 1f;
            }
        }

        void BuildScenePanel(Transform canvas)
        {
            var go = new GameObject("ScenePanel", typeof(RectTransform));
            go.transform.SetParent(canvas, false);
            _panelRect = go.GetComponent<RectTransform>();
            _panel = go.AddComponent<ScenePanel>();
            _panel.Setup(_font, _weather,
                strategy => { if (ClassroomStrategyChanged != null) ClassroomStrategyChanged(strategy); },
                open => { if (ShellToggled != null) ShellToggled(open); },
                () => { SetScene("overview"); if (_onScene != null) _onScene("overview"); });
        }

        // ---------- 回调入口 ----------
        void OnScenePressed(string key)
        {
            SetScene(key);
            if (_onScene != null) _onScene(key);
        }

        void OnWeatherPressed(string key)
        {
            SetWeather(key);
            if (_onWeather != null) _onWeather(key);
        }

        void OnQualityPressed(string tier)
        {
            SetQualityTier(tier);
            if (_onQuality != null) _onQuality(tier);
        }

        void OnSliderChanged(float v)
        {
            _hour = Mathf.Clamp(Mathf.Round(v * 4f) / 4f, 0f, 24f);
            if (_timeLabel != null) _timeLabel.text = SimEngine.FormatHour(_hour);
            if (_clockLabel != null) _clockLabel.text = SimEngine.FormatHour(_hour);
            if (_onHour != null) _onHour(_hour);
        }

        void OnPlayPressed()
        {
            SetPlaying(!_playing);
            if (_onPlay != null) _onPlay(_playing);
        }

        void OnUndergroundPressed()
        {
            _underground = !_underground;
            VppUiKit.SetButtonActive(_underBtn, _underground);
            if (_onUnderground != null) _onUnderground(_underground);
        }

        void OnAbcToggle()
        {
            _abcVisible = !_abcVisible;
            if (_abcPanel != null) _abcPanel.SetActive(_abcVisible);
            LayoutPanels();
        }

        // ABC 打开时场景面板下移（Godot ui_controller.layout_panels 同款逻辑）；
        // 只剩一个可见时恢复原位（顶 124）。
        void LayoutPanels()
        {
            if (_panelRect == null) return;
            float top = TopBarH + SceneBarH + 12f;
            if (_abcVisible) top += AbcH + 12f;
            _panelRect.offsetMax = new Vector2(-12, -top);
        }

        void RefreshGroup(Dictionary<string, Button> group, string activeKey, bool dark)
        {
            foreach (var kv in group) VppUiKit.SetButtonActive(kv.Value, kv.Key == activeKey);
        }

        // ---------- 主控制器调用的同步入口 ----------
        public void Refresh(float hour)
        {
            if (_sim == null) return;
            _hour = Mathf.Clamp(hour, 0f, 24f);
            string t = SimEngine.FormatHour(_hour);
            if (_clockLabel != null) _clockLabel.text = t;
            if (_timeLabel != null) _timeLabel.text = t;
            if (_slider != null) _slider.SetValueWithoutNotify(_hour);
            if (_panel != null) _panel.Show(_sceneKey, _sim, _hour);
        }

        public void SetScene(string sceneKey)
        {
            if (!_sceneButtons.ContainsKey(sceneKey)) return;
            _sceneKey = sceneKey;
            RefreshGroup(_sceneButtons, sceneKey, false);
            if (_panel != null && _sim != null) _panel.Show(sceneKey, _sim, _hour);
        }

        public void SetQualityTier(string tier)
        {
            if (!_qualityButtons.ContainsKey(tier)) return;
            _qualityTier = tier;
            RefreshGroup(_qualityButtons, tier, false);
        }

        // 天气按钮状态同步（主控制器切天气后调；不在任务书方法表里，属补充）。
        public void SetWeather(string weatherKey)
        {
            if (!_wxButtons.ContainsKey(weatherKey)) return;
            _weatherKey = weatherKey;
            RefreshGroup(_wxButtons, weatherKey, true);
        }

        // 时间播到 24:00 自动停播时主控制器调此方法，只同步按钮状态，不触发 onPlay 回调。
        public void SetPlaying(bool playing)
        {
            _playing = playing;
            if (_playBtn != null)
                VppUiKit.SetText(_playBtn, playing ? "暂停仿真" : "开始仿真");
        }

        // 地下模式开关状态同步（与 SetPlaying 同款：只同步，不触发回调）。
        public void SetUnderground(bool on)
        {
            _underground = on;
            if (_underBtn != null) VppUiKit.SetButtonActive(_underBtn, on);
        }

        // 面板外壳开关同步（ScenePanel.SetShellOpen 的转发；主控制器进/出储能场景时调）。
        public void SetShellOpen(bool open)
        {
            if (_panel != null) _panel.SetShellOpen(open);
        }
    }
}
