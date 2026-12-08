// Charts.cs
// 校园综合能源协同调度 · 全真模拟 —— 24 小时运行曲线 / 教室温度曲线。
// 移植自 Godot 版 scripts/charts.gd（_draw_day / _draw_temp），画法照搬：
// 把曲线画进 Texture2D 再挂到 RawImage 上（不用 LineRenderer 做 UI 图表）。
// 文字（图例/刻度）不进纹理，改用 uGUI Text 叠加在 RawImage 上方/左侧，
// 因为 Texture2D 里没有现成的字体光栅化接口。
// 配色与线型与 Godot 一致：负荷实线、光伏实线、购电实线、储能虚线、SOC 面积+实线；
// 温度图：拉闸虚线、恒温点线、当前策略实线+关键点圆点。图表不只靠颜色区分。
//
// 对接契约（与 SimEngine.cs / ClassroomModel.cs 对表）：
//   SimEngine：float[] Load, Pv, Grid, Batt, Soc；float PvGen, SelfUse, FloorSoc；
//   SimState StateAt(float hour)；static string FormatHour(float h)。
//   教室温度图：调用方传 ClassroomModel（ScenePanel 持有并已按当前天气同步）；
//   不传时本文件用默认晴天参数现算一个（仅兜底）。
// 天气缩放已由 SimEngine 在建 plan 时做完（五档天气只乘 pv_factor），
// 本图只画 sim 给出的数组；切天气后调用方重建 plan 再调 Draw 即可重算。

using System;
using UnityEngine;
using UnityEngine.UI;

namespace CampusVPP
{
    public class Charts : MonoBehaviour
    {
        int _texW = 720, _texH = 400, _legendH = 44;
        int _padL = 80, _padR = 16, _padT = 72, _padB = 40;

        // Godot charts.gd 的色板（原样）。
        static readonly Color32 ColLoad = new Color32(0xDB, 0x27, 0x77, 255); // 负荷 #db2777
        static readonly Color32 ColPv = new Color32(0xCA, 0x8A, 0x04, 255);   // 光伏 #ca8a04
        static readonly Color32 ColGrid = new Color32(0x02, 0x84, 0xC7, 255); // 购电 #0284c7
        static readonly Color32 ColBatt = new Color32(0xEA, 0x58, 0x0C, 255); // 储能 #ea580c
        static readonly Color32 ColSoc = new Color32(0x05, 0x96, 0x69, 255);  // SOC #059669
        static readonly Color32 ColAxis = new Color32(0x64, 0x74, 0x8B, 255); // 轴字 #64748b
        static readonly Color32 ColGridLine = new Color32(0xDD, 0xE9, 0xF2, 255);
        static readonly Color32 ColText = new Color32(0x1E, 0x29, 0x3B, 255);
        static readonly Color32 ColDanger = new Color32(0xDC, 0x26, 0x26, 255);
        static readonly Color32 ColPlayhead = new Color32(0x03, 0x84, 0xC7, 140);
        static readonly Color32 ColWhite = new Color32(255, 255, 255, 255);

        Font _font;
        Texture2D _tex;
        Color32[] _px;
        RawImage _image;
        RectTransform _rect;

        // 图例：两行，每项 = 色块 Image + 文字 Text。
        Image[] _swatches = new Image[5];
        Text[] _legendTexts = new Text[5];
        // 刻度文字：纵轴 5 个 + 横轴 9 个（温度图复用其中一部分）。
        Text[] _yLabels = new Text[5];
        Text[] _xLabels = new Text[9];
        Text _reserveLabel; // 保留线标注（日图）/ 舒适带标注（温度图）

        // 绘图区 pad：Godot 360x200 的 pad 按纹理等比缩放。
        int PadL { get { return _padL; } }
        int PadR { get { return _padR; } }
        int PadT { get { return _padT; } }
        int PadB { get { return _padB; } }
        int TexW { get { return _texW; } }
        int TexH { get { return _texH; } }

        // displayWidth: 图表在界面上的实际宽度（px）。纹理按此宽生成（高按 400/720
        // 等比），图例/刻度文字是 uGUI Text，与纹理 1:1 对位，字号保持 13px 可读。
        // 面板宽约 368px 时传 368，不要传 720 再缩放，否则图例字会被压到约 7px。
        public void Setup(Font font, float displayWidth = 720f)
        {
            _font = font;
            _texW = Mathf.Max(200, (int)displayWidth);
            _texH = (int)(_texW * 400f / 720f);
            float s = _texW / 720f;
            _padL = (int)(80f * s); _padR = (int)(16f * s);
            _padT = (int)(72f * s); _padB = (int)(40f * s);
            _legendH = (int)(44f * s);
            _rect = gameObject.GetComponent<RectTransform>();
            if (_rect == null) _rect = gameObject.AddComponent<RectTransform>();
            _rect.sizeDelta = new Vector2(_texW, _texH + _legendH); // 纹理 + 顶部两行图例

            _tex = new Texture2D(_texW, _texH, TextureFormat.RGBA32, false);
            _tex.filterMode = FilterMode.Bilinear;
            _px = new Color32[_texW * _texH];

            var imgGO = new GameObject("ChartImage", typeof(RectTransform), typeof(RawImage));
            imgGO.transform.SetParent(transform, false);
            var imgRt = imgGO.GetComponent<RectTransform>();
            imgRt.anchorMin = new Vector2(0, 0);
            imgRt.anchorMax = new Vector2(1, 1);
            imgRt.offsetMin = new Vector2(0, 0);
            imgRt.offsetMax = new Vector2(0, -_legendH);
            _image = imgGO.GetComponent<RawImage>();
            _image.texture = _tex;
            _image.color = Color.white;

            for (int i = 0; i < 5; i++)
            {
                var swGO = new GameObject("Swatch" + i, typeof(RectTransform), typeof(Image));
                swGO.transform.SetParent(transform, false);
                _swatches[i] = swGO.GetComponent<Image>();
                var swRt = swGO.GetComponent<RectTransform>();
                swRt.sizeDelta = new Vector2(10, 10);
                swRt.anchorMin = swRt.anchorMax = new Vector2(0, 1);
                _legendTexts[i] = MakeOverlayText("Legend" + i, 13);
            }
            for (int i = 0; i < 5; i++) _yLabels[i] = MakeOverlayText("Y" + i, 13);
            for (int i = 0; i < 9; i++) _xLabels[i] = MakeOverlayText("X" + i, 13);
            _reserveLabel = MakeOverlayText("Reserve", 13);
            _reserveLabel.color = ColDanger;
        }

        Text MakeOverlayText(string name, int size)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(transform, false);
            var t = go.GetComponent<Text>();
            t.font = _font;
            t.fontSize = size;
            t.color = ColText;
            t.alignment = TextAnchor.MiddleLeft;
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1);
            rt.sizeDelta = new Vector2(120, 18);
            return t;
        }

        ClassroomModel _fallbackCls;

        // mode: "day" | "temp"。hour 为播放头位置；classroomStrategy 仅 temp 模式用；
        // classroom 由 ScenePanel 传入（已按当前天气 SetWeather 过），不传则用默认晴天现算。
        public void Draw(SimEngine sim, string mode, float hour = 12f, string classroomStrategy = "opt", ClassroomModel classroom = null)
        {
            if (_tex == null || sim == null) return;
            if (mode == "temp") DrawTemp(sim, hour, classroomStrategy, classroom);
            else DrawDay(sim, hour);
            _tex.SetPixels32(_px);
            _tex.Apply(false);
        }

        static float ReservePctOf(SimEngine sim)
        {
            return sim.FloorSoc > 0.01f ? sim.FloorSoc : 0.5561f;
        }

        // ---------------- 像素绘制基础 ----------------

        void SetPx(int x, int yDown, Color32 c)
        {
            // yDown: 以左上角为原点的屏坐标；纹理 y=0 在底部，需翻转。
            if (x < 0 || x >= _texW || yDown < 0 || yDown >= _texH) return;
            int y = _texH - 1 - yDown;
            int idx = y * _texW + x;
            if (c.a >= 255) { _px[idx] = c; return; }
            Color32 d = _px[idx];
            float a = c.a / 255f;
            _px[idx] = new Color32(
                (byte)(c.r * a + d.r * (1f - a)),
                (byte)(c.g * a + d.g * (1f - a)),
                (byte)(c.b * a + d.b * (1f - a)), 255);
        }

        void FillRect(int x, int y, int w, int h, Color32 c)
        {
            for (int j = y; j < y + h; j++)
                for (int i = x; i < x + w; i++) SetPx(i, j, c);
        }

        void FillRectF(float x, float y, float w, float h, Color32 c)
        {
            FillRect((int)x, (int)y, Mathf.Max(1, (int)w), Mathf.Max(1, (int)h), c);
        }

        void PlotThick(int cx, int cy, int half, Color32 c)
        {
            for (int j = -half; j <= half; j++)
                for (int i = -half; i <= half; i++) SetPx(cx + i, cy + j, c);
        }

        void DrawLine(float x0, float y0, float x1, float y1, Color32 c, float width)
        {
            int steps = Mathf.Max(1, (int)Mathf.Ceil(Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0))));
            int half = width <= 1.5f ? 0 : 1;
            for (int s = 0; s <= steps; s++)
            {
                float t = (float)s / steps;
                PlotThick((int)Mathf.Round(Mathf.Lerp(x0, x1, t)), (int)Mathf.Round(Mathf.Lerp(y0, y1, t)), half, c);
            }
        }

        void DrawPolyline(Vector2[] pts, Color32 c, float width)
        {
            for (int i = 1; i < pts.Length; i++)
                DrawLine(pts[i - 1].x, pts[i - 1].y, pts[i].x, pts[i].y, c, width);
        }

        // 照搬 charts.gd _draw_dashed_series：沿折线按 dash/gap 切分。
        void DrawDashedPolyline(Vector2[] pts, Color32 c, float width, float dashLen = 6f, float gapLen = 4f)
        {
            bool drawing = true;
            float remain = dashLen;
            for (int i = 1; i < pts.Length; i++)
            {
                Vector2 prev = pts[i - 1], p = pts[i];
                Vector2 seg = p - prev;
                float segLen = seg.magnitude;
                if (segLen < 0.001f) continue;
                Vector2 dir = seg / segLen;
                Vector2 pos = prev;
                float left = segLen;
                while (left > 0.001f)
                {
                    float step = Mathf.Min(remain, left);
                    Vector2 nxt = pos + dir * step;
                    if (drawing) DrawLine(pos.x, pos.y, nxt.x, nxt.y, c, width);
                    pos = nxt;
                    left -= step;
                    remain -= step;
                    if (remain <= 0.001f)
                    {
                        drawing = !drawing;
                        remain = drawing ? dashLen : gapLen;
                    }
                }
            }
        }

        // SOC 面积：扫描线填充（多边形 = 曲线 + 底边闭合）。
        void FillAreaUnder(Vector2[] pts, float baseY, Color32 c)
        {
            for (int x = 0; x < _texW; x++)
            {
                float fx = x;
                int j = -1;
                for (int i = 1; i < pts.Length; i++)
                {
                    if (fx >= pts[i - 1].x && fx <= pts[i].x)
                    {
                        float t = (pts[i].x - pts[i - 1].x) > 0.001f
                            ? (fx - pts[i - 1].x) / (pts[i].x - pts[i - 1].x) : 0f;
                        float yTop = Mathf.Lerp(pts[i - 1].y, pts[i].y, t);
                        j = (int)yTop;
                        break;
                    }
                }
                if (j < 0) continue;
                for (int y = j; y <= (int)baseY; y++) SetPx(x, y, c);
            }
        }

        void Clear(Color32 c)
        {
            for (int i = 0; i < _px.Length; i++) _px[i] = c;
        }

        float Clamp01(float v) { return Mathf.Clamp01(v); }

        // ---------------- 日图 ----------------

        void DrawDay(SimEngine sim, float hour)
        {
            Clear(ColWhite);
            float iw = _texW - PadL - PadR;
            float ih = _texH - PadT - PadB;
            float maxP = 300f;
            foreach (float[] arr in new[] { sim.Load, sim.Pv, sim.Grid, sim.Batt })
            {
                if (arr == null) continue;
                foreach (float v in arr) maxP = Mathf.Max(maxP, v);
            }
            maxP *= 1.08f;
            Func<int, float> xOf = i => PadL + iw * i / 95f;
            Func<float, float> yOf = v => PadT + ih * (1f - v / maxP);
            Func<float, float> ySoc = s => PadT + ih * (1f - s);

            // 峰谷底色带（按 15 分钟点；谷 21:00–8:00 绿，峰 8:00–21:00 红）。
            for (int i = 0; i < 96; i++)
            {
                float h = i * 0.25f;
                bool valley = h >= 21f || h < 8f;
                Color32 col = valley ? new Color32(5, 150, 107, 18) : new Color32(220, 38, 38, 13);
                FillRectF(xOf(i), PadT, iw / 96f + 1f, ih, col);
            }
            // 网格 + 纵轴刻度。
            for (int gi = 0; gi < 5; gi++)
            {
                float v = maxP * gi / 4f;
                float y = yOf(v);
                DrawLine(PadL, y, PadL + iw, y, ColGridLine, 1f);
                PlaceYLabel(gi, (int)v, y);
            }
            // 横轴：宽图 0/3/6/.../24（Godot _x_ticks 原样）；窄图（<560px，如面板内 368px）
            // 只标 0/6/12/18/24，否则 9 个刻度字挤在一起。
            int[] ticks = _texW < 560 ? new[] { 0, 6, 12, 18, 24 } : new[] { 0, 3, 6, 9, 12, 15, 18, 21, 24 };
            for (int k = 0; k < ticks.Length; k++)
            {
                int hx = ticks[k];
                float x = PadL + iw * hx / 24f;
                PlaceXLabel(k, string.Format("{0:00}:00", hx), x - 13f);
            }
            for (int k = ticks.Length; k < 9; k++) _xLabels[k].text = "";
            // 保留线（SOC 0.5561，红色虚线）+ 标注。
            float resY = ySoc(ReservePctOf(sim));
            DrawDashedLineH(PadL, resY, PadL + iw, new Color32(220, 38, 38, 178), 5f);
            _reserveLabel.text = string.Format("保留线 {0:0.00}%", ReservePctOf(sim) * 100f);
            _reserveLabel.color = ColDanger;
            PlaceOverlay(_reserveLabel, PadL + 4, resY - 22);

            // 图例（两行，色块 + 深色文字 + 当前值；不只靠颜色）。
            int idx = Mathf.Clamp((int)Math.Round(Mathf.Clamp(hour, 0f, 24f) * 4f), 0, 95);
            float lx = PadL + 4;
            lx = LegendItem(0, lx, 0, string.Format("负荷 {0}", Val(sim.Load, idx)), ColLoad);
            lx = LegendItem(1, lx, 0, string.Format("光伏 {0}", Val(sim.Pv, idx)), ColPv);
            lx = LegendItem(2, lx, 0, string.Format("购电 {0}", Val(sim.Grid, idx)), ColGrid);
            lx = PadL + 4;
            lx = LegendItem(3, lx, 1, string.Format("储能 {0}（虚线）", Val(sim.Batt, idx)), ColBatt);
            lx = LegendItem(4, lx, 1, string.Format("SOC {0}%", (int)Math.Round(Val(sim.Soc, idx) * 100f)), ColSoc);

            // SOC 面积 + 五条曲线。
            if (sim.Soc != null && sim.Soc.Length >= 96)
            {
                var socPts = new Vector2[96];
                for (int i = 0; i < 96; i++) socPts[i] = new Vector2(xOf(i), ySoc(sim.Soc[i]));
                FillAreaUnder(socPts, PadT + ih, new Color32(5, 150, 107, 26));
                DrawPolyline(socPts, ColSoc, 1.6f);
            }
            DrawSeries(sim.Load, xOf, yOf, ColLoad, 1.8f);
            DrawSeries(sim.Pv, xOf, yOf, ColPv, 1.8f);
            DrawSeries(sim.Grid, xOf, yOf, ColGrid, 1.8f);
            DrawDashedSeries(sim.Batt, xOf, yOf, ColBatt, 1.8f);
            // 播放头。
            float xi = PadL + iw * Mathf.Clamp(hour, 0f, 24f) / 24f;
            DrawLine(xi, PadT, xi, PadT + ih, ColPlayhead, 1.2f);
        }

        void DrawDashedLineH(float x0, float y, float x1, Color32 c, float dash)
        {
            bool on = true;
            float x = x0;
            while (x < x1)
            {
                float nx = Mathf.Min(x + dash, x1);
                if (on) DrawLine(x, y, nx, y, c, 1.5f);
                x = nx + 4f;
                on = !on;
            }
        }

        void DrawSeries(float[] arr, Func<int, float> xOf, Func<float, float> yOf, Color32 c, float w)
        {
            if (arr == null || arr.Length < 2) return;
            var pts = new Vector2[arr.Length];
            for (int i = 0; i < arr.Length; i++) pts[i] = new Vector2(xOf(i), yOf(arr[i]));
            DrawPolyline(pts, c, w);
        }

        void DrawDashedSeries(float[] arr, Func<int, float> xOf, Func<float, float> yOf, Color32 c, float w)
        {
            if (arr == null || arr.Length < 2) return;
            var pts = new Vector2[arr.Length];
            for (int i = 0; i < arr.Length; i++) pts[i] = new Vector2(xOf(i), yOf(arr[i]));
            DrawDashedPolyline(pts, c, w);
        }

        int Val(float[] arr, int idx)
        {
            if (arr == null || arr.Length == 0) return 0;
            return (int)Math.Round(arr[Mathf.Clamp(idx, 0, arr.Length - 1)]);
        }

        // 图例行 row: 0 = 上行，1 = 下行；返回画完后的 x。
        // 宽度按字形估：ASCII 约 7.5px，中文约 13px（13px 字号）。
        static float TextWidth(string s)
        {
            float w = 0f;
            foreach (char c in s) w += c < 128 ? 7.5f : 13f;
            return w;
        }

        float LegendItem(int slot, float x, int row, string text, Color32 col)
        {
            float yTop = row == 0 ? 4f : 24f; // 距容器顶部
            _swatches[slot].color = col;
            var swRt = _swatches[slot].GetComponent<RectTransform>();
            swRt.anchoredPosition = new Vector2(x, -yTop - 9f);
            _legendTexts[slot].text = text;
            var txRt = _legendTexts[slot].GetComponent<RectTransform>();
            txRt.sizeDelta = new Vector2(TextWidth(text) + 8f, 18);
            txRt.anchoredPosition = new Vector2(x + 14f, -yTop - 9f);
            return x + 14f + TextWidth(text) + 14f;
        }

        void PlaceYLabel(int slot, int value, float yInTex)
        {
            // 纹理 y（左上原点）→ 容器坐标：容器高 TexH+44，纹理区顶部在 -44。
            var rt = _yLabels[slot].GetComponent<RectTransform>();
            _yLabels[slot].text = value.ToString();
            _yLabels[slot].color = ColAxis;
            rt.sizeDelta = new Vector2(64, 18);
            rt.anchoredPosition = new Vector2(4f, -(_legendH + yInTex) - 9f);
        }

        void PlaceXLabel(int slot, string text, float xInTex)
        {
            var rt = _xLabels[slot].GetComponent<RectTransform>();
            _xLabels[slot].text = text;
            _xLabels[slot].color = ColAxis;
            rt.sizeDelta = new Vector2(64, 18);
            rt.anchoredPosition = new Vector2(Mathf.Min(xInTex, _texW - 64f), -(_legendH + _texH - PadB + 2f) - 9f);
        }

        void PlaceOverlay(Text t, float xInTex, float yInTex)
        {
            var rt = t.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(160, 18);
            rt.anchoredPosition = new Vector2(xInTex, -(_legendH + yInTex) - 9f);
        }

        // ---------------- 温度图 ----------------

        void DrawTemp(SimEngine sim, float hour, string strategy, ClassroomModel classroom)
        {
            ClassroomModel m = classroom ?? (_fallbackCls ?? (_fallbackCls = new ClassroomModel()));
            float[] gateT = SnapTemps(m, "gate");
            float[] constT = SnapTemps(m, "const");
            float[] curT = SnapTemps(m, strategy);
            if (gateT == null || constT == null || curT == null) return;
            Clear(ColWhite);
            float iw = _texW - PadL - PadR;
            float ih = _texH - PadT - PadB;
            const float tMin = 20f, tMax = 37f;
            Func<float, float> xOf = h => PadL + iw * (h - 6f) / 13f;
            Func<float, float> yOf = t => PadT + ih * (1f - (t - tMin) / (tMax - tMin));
            // 舒适带 24–28。
            FillRectF(PadL, yOf(28f), iw, yOf(24f) - yOf(28f), new Color32(5, 150, 107, 26));
            // 纵轴 22/26/30/34。
            int yi = 0;
            for (int tv = 22; tv <= 34; tv += 4)
            {
                DrawLine(PadL, yOf(tv), PadL + iw, yOf(tv), ColGridLine, 1f);
                if (yi < 5) PlaceYLabel(yi++, tv, yOf(tv));
                _yLabels[yi - 1].text = tv + "°";
            }
            for (int k = yi; k < 5; k++) _yLabels[k].text = "";
            // 横轴 6/9/12/15/18 时。
            int xi = 0;
            for (int hx = 6; hx <= 18; hx += 3)
            {
                if (xi < 9) PlaceXLabel(xi++, hx + "时", xOf(hx) - 10f);
            }
            for (int k = xi; k < 9; k++) _xLabels[k].text = "";
            _reserveLabel.text = "24–28℃ 舒适带";
            _reserveLabel.color = new Color32(0x04, 0x78, 0x57, 255);
            PlaceOverlay(_reserveLabel, PadL + 4, yOf(28f) - 22f);

            float gateTv = TempAt(gateT, m, hour), constTv = TempAt(constT, m, hour), curTv = TempAt(curT, m, hour);
            float lx = PadL + 4;
            lx = LegendItem(0, lx, 0, string.Format("拉闸 {0:0.0}℃（虚线）", gateTv), ColDanger);
            lx = LegendItem(1, lx, 0, string.Format("恒温26℃ {0:0.0}℃（点线）", constTv), new Color32(0xD9, 0x77, 0x06, 255));
            lx = PadL + 4;
            lx = LegendItem(2, lx, 1, string.Format("预冷+间歇 {0:0.0}℃（实线）", curTv), ColSoc);
            _legendTexts[3].text = ""; _legendTexts[4].text = "";
            _swatches[3].color = new Color(0, 0, 0, 0);
            _swatches[4].color = new Color(0, 0, 0, 0);

            DrawDashedTemps(gateT, m, xOf, yOf, new Color32(220, 38, 38, 115), 6f, 4f);
            DrawDashedTemps(constT, m, xOf, yOf, new Color32(217, 119, 6, 140), 2f, 3f);
            DrawTemps(curT, m, xOf, yOf, ColSoc, 2.4f);
            foreach (float mh in new[] { 8f, 12f, 14f, 17.5f })
            {
                float mt = TempAt(curT, m, mh);
                PlotThick((int)xOf(mh), (int)yOf(Mathf.Clamp(mt, tMin, tMax)), 2, ColSoc);
            }
            float px = xOf(Mathf.Clamp(hour, 6f, 19f));
            DrawLine(px, PadT, px, PadT + ih, new Color32(3, 132, 199, 153), 1.6f);
        }

        // Simulate 后立即取 LastTemps（下一次 Simulate 会覆盖它，故不能只存引用后算）。
        static float[] SnapTemps(ClassroomModel m, string strategy)
        {
            m.Simulate(strategy);
            return m.LastTemps;
        }

        float TempAt(float[] temps, ClassroomModel m, float h)
        {
            if (temps == null || temps.Length == 0) return 0f;
            int i = Mathf.Clamp((int)Math.Round((h - m.StartH) / m.StepH), 0, temps.Length - 1);
            return temps[i];
        }

        Vector2[] TempsPts(float[] temps, ClassroomModel m, Func<float, float> xOf, Func<float, float> yOf)
        {
            var pts = new Vector2[temps.Length];
            for (int i = 0; i < temps.Length; i++)
            {
                float h = m.StartH + i * m.StepH;
                pts[i] = new Vector2(xOf(h), yOf(Mathf.Clamp(temps[i], 20f, 37f)));
            }
            return pts;
        }

        void DrawTemps(float[] temps, ClassroomModel m, Func<float, float> xOf, Func<float, float> yOf, Color32 c, float w)
        {
            if (temps == null || temps.Length < 2) return;
            DrawPolyline(TempsPts(temps, m, xOf, yOf), c, w);
        }

        void DrawDashedTemps(float[] temps, ClassroomModel m, Func<float, float> xOf, Func<float, float> yOf, Color32 c, float dash, float gap)
        {
            if (temps == null || temps.Length < 2) return;
            DrawDashedPolyline(TempsPts(temps, m, xOf, yOf), c, 1.8f, dash, gap);
        }
    }
}
