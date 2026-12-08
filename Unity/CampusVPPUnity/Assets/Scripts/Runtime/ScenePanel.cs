// ScenePanel.cs
// 右侧场景面板：标题、附加控件（教室策略下拉 / 储能外壳开关）、实时数据行、
// SOC/负载条、曲线图（Charts）、返回按钮。只留图表与实时数据行，不写介绍文字段落。
// 移植自 Godot 版 scripts/scene_panel.gd + main.gd _refresh_panel() 各场景的行。
//
// 权威数（E 套，2026-11-29 第三轮包，data/strategies.json + data/bill.json）：
//   现状：日外购 2866.1 kWh、电费 1328.55 元、碳 1670.06 kg、峰值 335.0 kW、
//         自用率 78.7%、保供 7.91h；
//   本研究：日外购 2778.3 kWh、电费 1279.56 元、碳 1618.93 kg、峰值 280.5 kW、
//         自用率 81.8%、保供 4.40h；
//   差值：日减外购 87.8 kWh、日省 48.99 元、日减碳 51.13 kg、削峰 54.5 kW、
//         扣损耗 30.7 元/日后净 18.3 元/日；年化（250 教学日）：年省电 22,000 kWh、
//         年减碳 12,783 kg（12.8 吨）、年净收益 4,563 元。
//   保留线 119.57 kWh（55.61%）、日可调 95.43 kWh、储能 215 kWh / 100 kW、
//   主变总容量 3000 kVA、峰电价 0.5583 / 谷电价 0.3583 元/kWh、碳因子 0.5827。
//   峰段外购 / 峰段占比：strategies.json 未给拆分数，现场由 sim 数组算出
//   （峰段 8:00–21:00 的购电积分；现状购电 = max(0, 负荷-光伏)）。
//   满负荷小时 = strategies.json 的 backup_h（现状 7.91h / 本研究 4.40h），
//   直接取常量，不得用日外购/峰值另算（那会得出 8.56/9.90，与权威数不符）。
//   教室三策略的温度与能耗：classroom.json 只有模型参数（热惯性 k=0.14、
//   降温速率 3.1℃/h、6:00–19:00、步长 5 分钟、2 台 5 匹、单台输入 3.5 kW），
//   kWh/费用/舒适率是模型算出的量，由 SimEngine.Classroom(strategy) 提供。
//
// 对接契约（与 SimEngine.cs / WeatherSystem.cs / ClassroomModel.cs 对表，
// 详见 UIManager.cs 顶部）：SimEngine 提供 StateAt(hour)、Load/Pv/Grid/Batt/
// Soc/EvDis、PvGen、SelfUse、FloorSoc；WeatherSystem 提供 CurrentKey 与
// Current（WeatherPreset：Name/PvFactor/Rise/Set）；教室用本文件自持的
// ClassroomModel 实例（Show() 时按当前天气 SetWeather，见 WxToutDelta 表）。

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace CampusVPP
{
    public class ScenePanel : MonoBehaviour
    {
        // ---------- E 套权威常量（来源见文件头；D 套旧数已废弃，绝不用） ----------
        const float BaseGridKwh = 2866.1f;   // 现状日外购 kWh
        const float StudyGridKwh = 2778.3f;  // 本研究日外购 kWh
        const float BaseCostYuan = 1328.55f;
        const float StudyCostYuan = 1279.56f;
        const float BaseCo2Kg = 1670.06f;
        const float StudyCo2Kg = 1618.93f;
        const float BasePeakKw = 335.0f;
        const float StudyPeakKw = 280.5f;
        const float BaseSelfUsePct = 78.7f;
        const float StudySelfUsePct = 81.8f;
        const float BaseBackupH = 7.91f;
        const float StudyBackupH = 4.40f;
        const float DeltaGridKwh = 87.8f;    // 日减外购
        const float DeltaCostYuan = 48.99f;  // 日省电费
        const float DeltaCo2Kg = 51.13f;     // 日减碳
        const float DeltaPeakKw = 54.5f;     // 削峰
        const float NetYuanDay = 18.3f;      // 扣损耗后净收益 元/日
        const int AnnualSaveKwh = 22000;     // 年省电 kWh（250 教学日）
        const int AnnualSaveCo2Kg = 12783;   // 年减碳 kg（12.8 吨）
        const int AnnualNetYuan = 4563;      // 年净收益 元
        const float ReserveKwh = 119.57f;    // 保留线 kWh
        const float ReservePct = 55.61f;     // 保留线 %
        const float DailyUsableKwh = 95.43f; // 日可调 kWh
        const float BatteryKwh = 215f;       // 储能容量 kWh
        const float TransformerKva = 3000f;  // 主变总容量 kVA
        const float PricePeak = 0.5583f;
        const float PriceValley = 0.3583f;

        // 场景标题（data/scenes.json 的 title/name）。
        static readonly Dictionary<string, string> Titles = new Dictionary<string, string>
        {
            { "overview", "校园总览" },
            { "pv", "光伏屋顶（好学屋顶）" },
            { "storage", "储能站（储能柜）" },
            { "classroom", "教室舒适度（模型一 · 好学）" },
            { "charge", "充电区（V2G）" },
            { "dist", "配电房 · 调度中心" },
        };

        static readonly string[] ClsKeys = { "opt", "const", "gate" };
        static readonly string[] ClsNames = { "预冷 + 峰段间歇", "恒温 26 ℃", "拉闸无节制（现状）" };

        Font _font;
        WeatherSystem _weather;
        Action<string> _onClassroomStrategy;
        Action<bool> _onShellToggle;
        Action _onBack;

        RectTransform _rect;
        Text _titleLabel;
        Transform _extraBox;
        Transform _liveBox;
        Charts _chart;
        Button _minBtn;
        Button _backBtn;
        ScrollRect _scroll;
        bool _minimized;
        string _sceneKey = "overview";
        string _clsStrategy = "opt";
        bool _shellOpen;
        Dropdown _clsSel;
        Button _shellBtn;
        SimEngine _sim;
        float _hour = 12f;
        readonly ClassroomModel _clsModel = new ClassroomModel();

        // Setup 在 Show 之前调一次。回调可传 null（下拉/开关只改本地显示）。
        public void Setup(Font font, WeatherSystem weather,
            Action<string> onClassroomStrategy, Action<bool> onShellToggle, Action onBack)
        {
            _font = font;
            _weather = weather;
            _onClassroomStrategy = onClassroomStrategy;
            _onShellToggle = onShellToggle;
            _onBack = onBack;
            BuildLayout();
        }

        void BuildLayout()
        {
            _rect = gameObject.GetComponent<RectTransform>();
            if (_rect == null) _rect = gameObject.AddComponent<RectTransform>();
            _rect.anchorMin = new Vector2(1, 0);
            _rect.anchorMax = new Vector2(1, 1);
            _rect.offsetMin = new Vector2(-412, 12);
            _rect.offsetMax = new Vector2(-12, -124);
            var bg = gameObject.AddComponent<Image>();
            bg.sprite = VppUiKit.RoundedSprite(12);
            bg.color = new Color(1, 1, 1, 0.93f);
            bg.type = Image.Type.Sliced;

            // ScrollRect：内容超出时可滚（Godot 用 ScrollContainer 同款作用）。
            var scrollGO = new GameObject("Scroll", typeof(RectTransform), typeof(ScrollRect));
            scrollGO.transform.SetParent(transform, false);
            var scrollRt = scrollGO.GetComponent<RectTransform>();
            scrollRt.anchorMin = Vector2.zero; scrollRt.anchorMax = Vector2.one;
            scrollRt.offsetMin = new Vector2(8, 8); scrollRt.offsetMax = new Vector2(-8, -8);
            _scroll = scrollGO.GetComponent<ScrollRect>();
            _scroll.horizontal = false;
            _scroll.scrollSensitivity = 24f;

            var vpGO = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(Mask));
            vpGO.transform.SetParent(scrollGO.transform, false);
            var vpRt = vpGO.GetComponent<RectTransform>();
            vpRt.anchorMin = Vector2.zero; vpRt.anchorMax = Vector2.one;
            vpRt.offsetMin = Vector2.zero; vpRt.offsetMax = Vector2.zero;
            vpGO.GetComponent<Image>().color = new Color(0, 0, 0, 0);
            _scroll.viewport = vpRt;

            var contentGO = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            contentGO.transform.SetParent(vpGO.transform, false);
            var cRt = contentGO.GetComponent<RectTransform>();
            cRt.anchorMin = new Vector2(0, 1); cRt.anchorMax = new Vector2(1, 1);
            cRt.pivot = new Vector2(0.5f, 1);
            cRt.sizeDelta = new Vector2(0, 0);
            var vlg = contentGO.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 8; vlg.padding = new RectOffset(8, 8, 8, 8);
            vlg.childControlWidth = true; vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true; vlg.childForceExpandHeight = false;
            var csf = contentGO.GetComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            _scroll.content = cRt;

            // 标题行：标题 + 收起按钮。
            var titleRow = VppUiKit.Row(contentGO.transform, 8);
            _titleLabel = VppUiKit.Label(titleRow, "校园总览", 20, VppUiKit.ColTitle, TextAnchor.MiddleLeft, true);
            VppUiKit.Flex(_titleLabel.gameObject);
            _minBtn = VppUiKit.Button(titleRow, "收起详情", _font, 14, OnMinPressed);
            VppUiKit.SetSize(_minBtn.gameObject, 96, 36);

            // 附加控件行（教室下拉 / 储能外壳开关）。
            _extraBox = VppUiKit.Row(contentGO.transform, 8).transform;

            // 实时数据行容器。
            var liveGO = new GameObject("Live", typeof(RectTransform), typeof(VerticalLayoutGroup));
            liveGO.transform.SetParent(contentGO.transform, false);
            var liveVlg = liveGO.GetComponent<VerticalLayoutGroup>();
            liveVlg.spacing = 6; liveVlg.childControlWidth = true; liveVlg.childControlHeight = true;
            liveVlg.childForceExpandWidth = true; liveVlg.childForceExpandHeight = false;
            VppUiKit.Flex(liveGO);
            _liveBox = liveGO.transform;

            // 曲线图。
            var chartGO = new GameObject("Chart", typeof(RectTransform));
            chartGO.transform.SetParent(contentGO.transform, false);
            var chartRt = chartGO.GetComponent<RectTransform>();
            // 图表高 = 纹理高 + 图例高：368 * 400/720 = 204，图例 44 * 368/720 ≈ 22，合计 226。
            // 必须与 Charts.Setup(368f) 算出的容器高一致，否则 RawImage 会被纵向拉伸、
            // 图例/刻度文字对位错开。
            chartRt.sizeDelta = new Vector2(368, 226);
            VppUiKit.Flex(chartGO);
            var le = chartGO.AddComponent<LayoutElement>();
            le.preferredHeight = 226;
            _chart = chartGO.AddComponent<Charts>();
            _chart.Setup(_font, 368f);

            // 返回按钮。
            _backBtn = VppUiKit.Button(contentGO.transform, "返回总览", _font, 16,
                () => { if (_onBack != null) _onBack(); });
            VppUiKit.SetSize(_backBtn.gameObject, 0, 44);
            VppUiKit.Flex(_backBtn.gameObject);
        }

        void OnMinPressed() { SetMinimized(!_minimized); }

        public void SetMinimized(bool m)
        {
            _minimized = m;
            _liveBox.gameObject.SetActive(!m);
            _chart.gameObject.SetActive(!m);
            _extraBox.gameObject.SetActive(!m);
            VppUiKit.SetText(_minBtn, m ? "展开详情" : "收起详情");
        }

        public void SetStrategySel(string value)
        {
            _clsStrategy = value;
            if (_clsSel != null)
                _clsSel.SetValueWithoutNotify(Array.IndexOf(ClsKeys, value));
        }

        public void SetShellOpen(bool open)
        {
            _shellOpen = open;
            if (_shellBtn != null)
            {
                VppUiKit.SetText(_shellBtn, "外壳半透明：" + (open ? "开" : "关"));
                VppUiKit.SetToggleActive(_shellBtn, open);
            }
        }

        // 主入口：切场景并刷新全部行与图表。sim/hour 会缓存，供策略下拉切换时重刷。
        public void Show(string sceneKey, SimEngine sim, float hour)
        {
            if (sim == null) return;
            _sceneKey = sceneKey;
            _sim = sim;
            _hour = Mathf.Clamp(hour, 0f, 24f);
            _clsModel.SetWeather(WxToutDelta(), WxFactor(), WxRise(), WxSet());
            string title;
            _titleLabel.text = Titles.TryGetValue(sceneKey, out title) ? title : sceneKey;
            if (_backBtn != null) VppUiKit.SetText(_backBtn, "返回总览");
            _scroll.verticalNormalizedPosition = 1f;
            BuildExtra(sceneKey);
            switch (sceneKey)
            {
                case "pv": ShowPv(); break;
                case "storage": ShowStorage(); break;
                case "classroom": ShowClassroom(); break;
                case "charge": ShowCharge(); break;
                case "dist": ShowDist(); break;
                default: ShowOverview(); break;
            }
            _chart.gameObject.SetActive(!_minimized);
        }

        void BuildExtra(string sceneKey)
        {
            foreach (Transform c in _extraBox) Destroy(c.gameObject);
            _clsSel = null;
            _shellBtn = null;
            if (sceneKey == "classroom")
            {
                VppUiKit.Label(_extraBox, "演示策略", 16, VppUiKit.ColDark, TextAnchor.MiddleLeft);
                _clsSel = VppUiKit.Dropdown(_extraBox, _font, ClsNames, Array.IndexOf(ClsKeys, _clsStrategy),
                    idx =>
                    {
                        _clsStrategy = ClsKeys[idx];
                        if (_onClassroomStrategy != null) _onClassroomStrategy(_clsStrategy);
                        Show(_sceneKey, _sim, _hour); // 本地立即重刷
                    });
            }
            else if (sceneKey == "storage")
            {
                _shellBtn = VppUiKit.Button(_extraBox, "外壳半透明：" + (_shellOpen ? "开" : "关"), _font, 16,
                    () =>
                    {
                        _shellOpen = !_shellOpen;
                        SetShellOpen(_shellOpen);
                        if (_onShellToggle != null) _onShellToggle(_shellOpen);
                    });
                VppUiKit.SetToggleActive(_shellBtn, _shellOpen);
                VppUiKit.SetSize(_shellBtn.gameObject, 0, 44);
                VppUiKit.Flex(_shellBtn.gameObject);
            }
        }

        // ---------- 行 / 条 ----------
        void ClearLive()
        {
            foreach (Transform c in _liveBox) Destroy(c.gameObject);
        }

        void Row(string key, string value, Color? valueColor = null)
        {
            var row = VppUiKit.Row(_liveBox, 8);
            VppUiKit.Label(row, key, 16, VppUiKit.ColMid, TextAnchor.MiddleLeft);
            var v = VppUiKit.Label(row, value, 16, valueColor ?? VppUiKit.ColDark, TextAnchor.MiddleRight);
            VppUiKit.Flex(v.gameObject);
        }

        void Bar(float pct, Color color, string note = null)
        {
            var barGO = new GameObject("Bar", typeof(RectTransform), typeof(Image));
            barGO.transform.SetParent(_liveBox, false);
            var bg = barGO.GetComponent<Image>();
            bg.sprite = VppUiKit.RoundedSprite(5);
            bg.color = new Color32(0xE2, 0xE8, 0xF0, 255);
            bg.type = Image.Type.Sliced;
            var le = barGO.AddComponent<LayoutElement>();
            le.preferredHeight = 10;
            var fillGO = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fillGO.transform.SetParent(barGO.transform, false);
            var fill = fillGO.GetComponent<Image>();
            fill.sprite = VppUiKit.RoundedSprite(5);
            fill.color = color;
            fill.type = Image.Type.Sliced;
            var frt = fillGO.GetComponent<RectTransform>();
            frt.anchorMin = new Vector2(0, 0);
            frt.anchorMax = new Vector2(Mathf.Clamp01(pct / 100f), 1);
            frt.offsetMin = Vector2.zero; frt.offsetMax = Vector2.zero;
            if (!string.IsNullOrEmpty(note))
                VppUiKit.Label(_liveBox, note, 14, VppUiKit.ColDanger, TextAnchor.MiddleLeft);
        }

        // ---------- 各场景 ----------
        void ShowOverview()
        {
            // 峰段外购 / 峰段占比由 sim 数组现场算（见文件头说明）。
            float peakStudy, totalStudy, peakBase, totalBase;
            PeakSplit(_sim.Grid, out peakStudy, out totalStudy);
            PeakSplit(BaseGridArray(), out peakBase, out totalBase);
            ClearLive();
            Row("日外购", string.Format("现状 {0:0.0} kWh · 本研究 {1:0.0} kWh", BaseGridKwh, StudyGridKwh));
            Row("峰段外购", string.Format("现状 {0:0.0} kWh · 本研究 {1:0.0} kWh", peakBase, peakStudy));
            Row("碳排", string.Format("现状 {0:0.00} kg/日 · 本研究 {1:0.00} kg/日", BaseCo2Kg, StudyCo2Kg));
            Row("峰值", string.Format("现状 {0:0.0} kW · 本研究 {1:0.0} kW", BasePeakKw, StudyPeakKw));
            Row("峰段占比", string.Format("现状 {0:0.0}% · 本研究 {1:0.0}%", 100f * peakBase / totalBase, 100f * peakStudy / totalStudy));
            Row("满负荷小时", string.Format("现状 {0:0.00} h · 本研究 {1:0.00} h", BaseBackupH, StudyBackupH));
            Row("日减碳", string.Format("{0:0.00} kg", DeltaCo2Kg), VppUiKit.ColAccentText);
            Row("日省电费", string.Format("{0:0.00} 元", DeltaCostYuan), VppUiKit.ColAccentText);
            Row("年减碳", string.Format("{0:N0} kg（12.8 吨）", AnnualSaveCo2Kg), VppUiKit.ColAccentText);
            Row("年净收益", string.Format("{0:N0} 元/年", AnnualNetYuan), VppUiKit.ColAccentText);
            Row("运行方式", "本研究 · 保留线内调度", VppUiKit.ColAccentText);
            _chart.Draw(_sim, "day", _hour);
        }

        // 峰段（8:00–21:00）购电积分与全日购电积分。
        void PeakSplit(float[] grid, out float peak, out float total)
        {
            peak = 0f; total = 0f;
            if (grid == null) return;
            for (int i = 0; i < grid.Length && i < 96; i++)
            {
                float h = i * 0.25f;
                total += grid[i] * 0.25f;
                if (h >= 8f && h < 21f) peak += grid[i] * 0.25f;
            }
        }

        // 现状购电数组 = max(0, 负荷 - 光伏)，与 sim_engine.gd 的 g_b 同口径。
        float[] BaseGridArray()
        {
            var arr = new float[96];
            for (int i = 0; i < 96; i++)
            {
                float load = (_sim.Load != null && i < _sim.Load.Length) ? _sim.Load[i] : 0f;
                float pv = (_sim.Pv != null && i < _sim.Pv.Length) ? _sim.Pv[i] : 0f;
                arr[i] = Mathf.Max(0f, load - pv);
            }
            return arr;
        }

        void ShowPv()
        {
            SimState st = _sim.StateAt(_hour);
            float pvPeak = 0f;
            if (_sim.Pv != null) foreach (float v in _sim.Pv) pvPeak = Mathf.Max(pvPeak, v);
            ClearLive();
            Row("当前光伏出力", string.Format("{0:0} kW", st.Pv));
            Row("装机容量", "800 kWp（规划）");
            Row("当前天气 / 光伏系数", WxName() + " ×" + WxFactor().ToString("0.00"));
            Row("有效日照时段（情景设定）",
                string.Format("{0}–{1} · {2:0.0} 小时", SimEngine.FormatHour(WxRise()), SimEngine.FormatHour(WxSet()), WxSet() - WxRise()));
            Row("今日累计发电", string.Format("{0:N0} kWh", _sim.PvGen));
            Row("自用率", string.Format("{0:0.0}%", _sim.SelfUse * 100f));
            Row("峰值功率", string.Format("{0:0} kW", pvPeak));
            Row("逆变器状态", st.Pv > 2f ? "DC 转 AC 转换中" : "待机（无光照）");
            _chart.Draw(_sim, "day", _hour);
        }

        void ShowStorage()
        {
            SimState st = _sim.StateAt(_hour);
            float socPct = st.Soc * 100f;
            float socKwh = Mathf.Min(st.Soc * BatteryKwh, BatteryKwh);
            ClearLive();
            Row("储能 SOC", string.Format("{0:0}% · {1:0} / 215 kWh", socPct, socKwh));
            Row("应急保留线（红区）", string.Format("{0:0.00}% · {1:0.00} kWh", ReservePct, ReserveKwh));
            Row("当前状态", st.Batt > 1f ? string.Format("放电 {0:0} kW", st.Batt)
                : (st.Batt < -1f ? string.Format("充电 {0:0} kW", -st.Batt) : "待机"));
            Row("散热风扇", Mathf.Abs(st.Batt) > 1f ? "高速运转" : "低速待机");
            Row("日常放电", "条件触发：午间光伏富余才放电");
            Row("日可调电量", string.Format("{0:0.00} kWh（保留线以上）", DailyUsableKwh));
            Bar(socPct, socPct > 50f ? VppUiKit.ColSocGreen : VppUiKit.ColDanger,
                string.Format("应急保留线 {0:0.00}% · {1:0} kWh", ReservePct, ReserveKwh));
            _chart.Draw(_sim, "day", _hour);
        }

        void ShowClassroom()
        {
            ClsSnap cur = SnapCls(_clsStrategy);
            float t = TempAt(cur.Temps, _hour);
            bool on = AcOnAt(cur.AcOn, _hour);
            string band = t < 24f ? "偏冷（过冷不舒适）" : (t > 28f ? "偏热（不舒适）" : "舒适带内");
            ClearLive();
            Row("当前室温（模型一）", string.Format("{0:0.0} ℃", t));
            Row("室外温度", string.Format("{0:0.0} ℃ · {1}", _clsModel.Tout(_hour), WxName()));
            Row("空调状态", on ? "2 台运行制冷中" : "停机（靠热惯性维持）");
            Row("舒适度判定", string.Format("{0}（舒适带 24–28 ℃）", band));
            Row("本策略今日空调电量", string.Format("{0:0.0} kWh · {1:0.00} 元", cur.Kwh, cur.Cost));
            // 三策略对比（数由模型算出，classroom.json 只给参数）。
            Row("— 三策略对比 —", "");
            for (int i = 0; i < ClsKeys.Length; i++)
            {
                ClsSnap r = SnapCls(ClsKeys[i]);
                Row(ClsNames[i], string.Format("{0:0.0} kWh · {1:0.00} 元 · 舒适 {2:0.0}%",
                    r.Kwh, r.Cost, r.Comfort),
                    ClsKeys[i] == _clsStrategy ? VppUiKit.ColAccentText : (Color?)null);
            }
            _chart.Draw(_sim, "temp", _hour, _clsStrategy, _clsModel);
        }

        // Simulate 后立即取 LastTemps/LastAcOn（下一次 Simulate 会覆盖它们）。
        struct ClsSnap
        {
            public float[] Temps;
            public int[] AcOn;
            public float Kwh, Cost, Comfort;
        }

        ClsSnap SnapCls(string strategy)
        {
            var d = _clsModel.Simulate(strategy);
            return new ClsSnap
            {
                Temps = _clsModel.LastTemps,
                AcOn = _clsModel.LastAcOn,
                Kwh = d["kwh"],
                Cost = d["cost"],
                Comfort = d["comfort_pct"]
            };
        }

        void ShowCharge()
        {
            SimState st = _sim.StateAt(_hour);
            float evDay = 0f;
            if (_sim.EvDis != null) foreach (float v in _sim.EvDis) evDay += v * 0.25f;
            ClearLive();
            Row("V2G 当前放电", string.Format("{0:0} kW", st.Ev));
            Row("V2G 今日放电量", string.Format("{0:0.0} kWh", evDay));
            Row("教职工参与率", "30%");
            Row("在场车辆", "3 辆");
            Row("离校要求", "参与车辆离校电量须达 80%");
            _chart.Draw(_sim, "day", _hour);
        }

        void ShowDist()
        {
            SimState st = _sim.StateAt(_hour);
            float rate = 100f * st.Grid / TransformerKva;
            bool peak = st.Price >= PricePeak - 0.001f;
            ClearLive();
            Row("母线购电功率", string.Format("{0:0} kW", st.Grid));
            Row("变压器负载率", string.Format("{0:0}%（总容量 3000 kVA）", rate));
            Row("储能 SOC", string.Format("{0:0}% · 保留线 {1:0.00}%", st.Soc * 100f, ReservePct));
            Row("运行模式", "日常调度 · " + (peak ? "峰段" : "谷段"));
            Row("峰段电价 / 谷段电价", string.Format("{0:0.0000} / {1:0.0000} 元/kWh", PricePeak, PriceValley));
            Bar(rate, rate > 90f ? VppUiKit.ColDanger : VppUiKit.ColBlue);
            _chart.Draw(_sim, "day", _hour);
        }

        // ---------- 小工具 ----------
        float TempAt(float[] temps, float h)
        {
            if (temps == null || temps.Length == 0) return 0f;
            int i = Mathf.Clamp((int)Math.Round((h - _clsModel.StartH) / _clsModel.StepH), 0, temps.Length - 1);
            return temps[i];
        }

        bool AcOnAt(int[] acOn, float h)
        {
            if (acOn == null || acOn.Length == 0) return false;
            int i = Mathf.Clamp((int)Math.Round((h - _clsModel.StartH) / _clsModel.StepH), 0, acOn.Length - 1);
            return acOn[i] == 1;
        }

        WeatherPreset Wx() { return _weather != null ? _weather.Current : null; }
        string WxName() { var w = Wx(); return w != null ? w.Name : "晴天"; }
        float WxFactor() { var w = Wx(); return w != null ? w.PvFactor : 1f; }
        float WxRise() { var w = Wx(); return w != null ? w.Rise : 6f; }
        float WxSet() { var w = Wx(); return w != null ? w.Set : 19f; }

        // tout_delta 不在 WeatherSystem 契约内（见其文件头说明），按 weather.json 自带：
        // 晴 0 / 多云 -1.5 / 阴 -3 / 雨 -4.5 / 暴雨 -5.5。
        float WxToutDelta()
        {
            switch (_weather != null ? _weather.CurrentKey : "sunny")
            {
                case "cloudy": return -1.5f;
                case "overcast": return -3f;
                case "rain": return -4.5f;
                case "storm": return -5.5f;
                default: return 0f;
            }
        }
    }
}
