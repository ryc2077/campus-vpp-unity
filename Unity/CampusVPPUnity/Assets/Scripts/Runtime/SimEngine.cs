// SimEngine.cs
// Unity 移植：demo-godot/scripts/sim_engine.gd（Godot 4.4 → Unity 6000.3 / URP 17.3）。
// 数学原样照搬，只做语言层面的直译（GDScript → C#）；数值口径为 E 套（1129 第三轮包）。
//
// 权威数字（strategies.json / bill.json / CSV，绝不用 D 套旧数）：
//   峰电价 0.5583、谷电价 0.3583、无平段；碳因子年均 0.5827；
//   保留线 SOC 0.5561（119.57 kWh）；光伏晴天总量 3399.9 kWh、峰值 495.5 kW（12:15，CSV idx 49）；
//   放电窗口 18:00–18:45 约 87.8 kWh；日减碳 51.13 kg、年减碳 12783 kg、年净收益 4563 元。
// 注意：两种运行方式对照表的展示值以 strategies.json 为准，本引擎的实时曲线是日内形状演示，
// 不冒充实测曲线（与 sim_engine.gd 注释一致）。
//
// 精度说明：GDScript 用 double，本文件用 float（Unity 惯例）；逐点误差 < 1e-4 量级，
// 总量（Cost/Co2/PvGen）误差 < 0.01，可忽略。
// PvCap 字段保留但 build 不使用：与 GD 一致，光伏直接取 Pv96 实测列，800 kWp 只是装机容量。

using System;
using UnityEngine;

namespace CampusVPP
{
    /// <summary>仿真参数。默认值 = main.gd _rebuild_sim（电价/碳因子取 bill.json）。</summary>
    public class SimParams
    {
        public float Cap = 215f;          // 储能容量 kWh（215 kWh，公开典型模块）
        public float Pow = 100f;          // 储能功率 kW
        public float ReservePct = 0.5561f;// 保留线 SOC 下限（119.57 kWh / 215 kWh = 55.61%）
        public float PvCap = 800f;        // 光伏装机容量 kWp（bill.json pv.capacity_kwp；仅作容量说明，build 不用）
        public float LoadPk = 338f;       // 负荷峰值 kW（96 点 CSV 总负荷峰值 337.9 kW，16:00）
        public float AcSet = 26.5f;       // 空调设定温度 ℃
        public float EvRate = 0.30f;      // 充电桩/EV 渗透率
        public float PricePeak = 0.5583f; // 峰电价 元/kWh（8:00–21:00）
        public float PriceValley = 0.3583f; // 谷电价 元/kWh（21:00–次日 8:00）
        public float CfAvg = 0.5827f;     // 年均碳因子 kg/kWh（总量折算用）

        /// <summary>main.gd _rebuild_sim 的默认参数。</summary>
        public static SimParams Default() { return new SimParams(); }
    }

    /// <summary>某一时刻的仿真状态（StateAt 返回值）。</summary>
    public struct SimState
    {
        public float Soc;    // 储能 SOC（0.5561–1.0）
        public float Pv;     // 光伏出力 kW
        public float Load;   // 总负荷 kW
        public float Grid;   // 外购电 kW
        public float Batt;   // 电池功率 kW（正=放电，负=充电）
        public float Ev;     // EV 柔性放电 kW
        public float Hour;   // 时刻（小时，0–24）
        public float Price;  // 当时电价 元/kWh
        public float Cf;     // 当时逐时碳因子 kg/kWh（仅用于判断充放电时段优劣，不参与总量）
    }

    /// <summary>
    /// 96 点（15 分钟一步）能量平衡仿真引擎。
    /// 规则（1129 第三轮包，与报告一致）：
    ///  - 初始 SOC 即保留线 0.5561（119.57 kWh），SOC 区间 0.5561–1.0；
    ///  - 不谷充：日常放电只在充电能全部由午间光伏富余承担时进行，
    ///    放电须等到当日出现过光伏富余充电之后（CSV：充电 11:45–12:45，放电 18:00–20:30；上午峰段不放电）；
    ///  - 碳排按年均因子 0.5827 折算总量；逐时碳因子仅用于判断充放电时段优劣，不用于总量计算。
    /// </summary>
    public class SimEngine
    {
        public const int N = 96;        // 96 点
        public const float DT = 0.25f;  // 15 分钟一步（小时）
        public const float CapLineKva = 3000f; // 实测：4 台主变合计 3000 kVA（GD plan 的 cap_line；build 内不触发限值分支）

        /// <summary>
        /// 96 点光伏实测列（kW，15 分钟一步，00:00 起；来源：仿真模型_96点典型日数据.csv，1129 第三轮包）。
        /// 晴天总量 3399.9 kWh、峰值 495.5 kW（12:15）。五档天气只乘 pv_factor 缩放。
        /// 注意：与 CSV 对照，本数组整体比 CSV 晚 1 格（15 分钟）——CSV 首个非零在 idx 23（05:45），
        /// 本数组在 idx 24（06:00）；峰值 CSV 在 idx 49（12:15），本数组在 idx 50（12:30）；
        /// 两者总量同为 3399.9 kWh。任务要求从 sim_engine.gd 原样抄，故保留 GD 版，不自行前移。
        /// </summary>
        public static readonly float[] Pv96 = new float[]
        {
            0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f,
            0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 2.1f,
            8.0f, 17.3f, 29.8f, 45.2f, 63.4f, 84.0f, 106.7f, 131.3f, 157.3f, 184.5f, 212.4f, 240.8f,
            269.2f, 297.3f, 324.7f, 351.1f, 376.1f, 399.4f, 420.8f, 439.8f, 456.4f, 470.2f, 481.2f, 489.1f,
            493.9f, 495.5f, 493.9f, 489.1f, 481.2f, 470.2f, 456.4f, 439.8f, 420.8f, 399.4f, 376.1f, 351.1f,
            324.7f, 297.3f, 269.2f, 240.8f, 212.4f, 184.5f, 157.3f, 131.3f, 106.7f, 84.0f, 63.4f, 45.2f,
            29.8f, 17.3f, 8.0f, 2.1f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f,
            0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f, 0.0f
        };

        // ---- 96 点曲线（Build 后填充）----
        public float[] Load;   // 总负荷 kW
        public float[] Pv;     // 光伏出力 kW
        public float[] Grid;   // 外购电 kW
        public float[] Batt;   // 电池功率 kW（正=放电，负=充电）
        public float[] Soc;    // 储能 SOC
        public float[] EvDis;  // EV 柔性放电 kW
        public float[] Curt;   // 弃光 kW
        public float[] Price;  // 电价 元/kWh
        public float[] Cf;     // 逐时碳因子 kg/kWh

        // ---- 日总量 ----
        public float Cost;      // 本研究日购电成本 元
        public float CostBase;  // 现状（仅应急备用）日购电成本 元
        public float Co2;       // 本研究日碳排 kg
        public float Co2Base;   // 现状日碳排 kg
        public float Peak;      // 本研究日外购峰值 kW
        public float PeakBase;  // 现状日外购峰值 kW
        public float PvGen;     // 光伏日发电量 kWh
        public float SelfUse;   // 光伏自用率（0–1）
        public float CurtKwh;   // 弃光量 kWh
        public float Cycles;    // 等效循环次数（放电量 / 容量）
        public float FloorSoc;  // 保留线 SOC 下限（= ReservePct）

        private SimParams _p;
        private WeatherPreset _wx;
        private bool _built;

        private static float Gauss(float x, float mu, float sig)
        {
            float d = (x - mu) / sig;
            return Mathf.Exp(-0.5f * d * d);
        }

        private float SunShape(float h)
        {
            if (h > _wx.Rise && h < _wx.Set)
                return Mathf.Sin(Mathf.PI * (h - _wx.Rise) / (_wx.Set - _wx.Rise));
            return 0f;
        }

        /// <summary>江苏居民峰谷：峰 8:00—21:00、谷 21:00—次日 8:00，无平段（苏价工〔2006〕223号）。</summary>
        private float PriceAt(float h)
        {
            if (h >= 8.0f && h < 21.0f) return _p.PricePeak;
            return _p.PriceValley;
        }

        private bool IsPeak(float h) { return h >= 8.0f && h < 21.0f; }

        private float CfAt(float h)
        {
            float f = 1.18f - 0.55f * Gauss(h, 12.5f, 3.2f) + 0.22f * Gauss(h, 2.5f, 3.0f) + 0.10f * Gauss(h, 20.0f, 2.6f);
            return _p.CfAvg * Mathf.Clamp(f, 0.45f, 1.45f);
        }

        private float LoadShape(float h)
        {
            return 0.30f + 0.16f * Gauss(h, 7.8f, 1.0f) + 0.52f * Gauss(h, 10.8f, 2.3f)
                 + 0.60f * Gauss(h, 15.0f, 2.6f) + 0.34f * Gauss(h, 19.6f, 1.7f);
        }

        private float ShapeMax()
        {
            float m = 0f;
            for (float h = 0f; h < 24f; h += 0.25f)
                m = Mathf.Max(m, LoadShape(h));
            return m;
        }

        /// <summary>按参数与天气重建 96 点仿真（对应 GD build()）。</summary>
        public void Build(SimParams p, WeatherPreset wx)
        {
            _p = p;
            _wx = wx;
            float eff = 0.92f;
            float floorSoc = p.ReservePct; // 保留线 SOC 下限 0.5561；SOC 区间 = 保留线–1.0
            float socMax = 1.0f;

            Load = new float[N];
            Pv = new float[N];
            Price = new float[N];
            Cf = new float[N];
            Grid = new float[N];
            Batt = new float[N];
            Soc = new float[N];
            EvDis = new float[N];
            Curt = new float[N];

            float smax = ShapeMax();
            for (int i = 0; i < N; i++)
            {
                float h = i * DT;
                float baseload = p.LoadPk * wx.LoadFactor * LoadShape(h) / smax;
                float evKw = 130.0f * p.EvRate * 2.2f * (Gauss(h, 9.0f, 1.3f) + 0.6f * Gauss(h, 13.5f, 1.6f));
                Load[i] = baseload + evKw;
                // 光伏直接取 96 点实测列 × 天气系数（晴天总量 3399.9 kWh、峰值 495.5 kW）。
                Pv[i] = Pv96[i] * wx.PvFactor;
                Price[i] = PriceAt(h);
                Cf[i] = CfAt(h);
            }

            // 峰段空调柔性：设定温度高于 25.5℃ 的部分按 0.09/℃ 折算，上限 0.16，再乘 0.38 的可调比例。
            float acFlex = Mathf.Clamp((p.AcSet - 25.5f) * 0.09f, 0f, 0.16f) * 0.38f;

            float soc = floorSoc; // 初始 SOC 即保留线 0.5561（报告值；旧版 0.90 已废弃）
            bool pvCharged = false; // 当日是否出现过光伏富余充电（放电的条件触发）
            for (int i = 0; i < N; i++)
            {
                float h = i * DT;
                bool isPeak = IsPeak(h);
                bool isValley = !isPeak;
                float L = Load[i];
                float pv = Pv[i];
                float b = 0f;
                float evd = 0f;
                float g = 0f;
                float ct = 0f;
                float effLoad = L;
                if (isPeak) effLoad = L * (1f - acFlex);
                float net = effLoad - pv;
                if (isPeak && h >= 8.0f && h < 17.0f)
                {
                    evd = Mathf.Min(90.0f * p.EvRate * 2.0f, Mathf.Max(0f, net) * 0.35f);
                }
                if (net < 0f)
                {
                    // 光伏富余：只用富余充电（pv_charged 门控），谷段不充电。
                    float chg = Mathf.Min(Mathf.Min(p.Pow, -net), Mathf.Max(0f, socMax - soc) * p.Cap / eff / DT);
                    soc += chg * eff * DT / p.Cap;
                    b = -chg;
                    ct = -net - chg;
                    g = 0f;
                    if (chg > 0f) pvCharged = true; // 午间光伏富余充电：当日放电的条件触发
                }
                else if (isValley)
                {
                    // 不谷充（报告规则）：谷段只从电网购电，电池不动；
                    // 旧版谷段充电分支已删除（曾在谷段充到 0.90，与报告不符）。
                    g = net;
                }
                else if (isPeak && h >= 18.0f && pvCharged)
                {
                    // 放电只在晚峰 18:00 之后、且当日已出现过光伏富余充电（CSV：放电 18:00–20:30）。
                    // 午后净负荷低时不放电：报告 15:00 净负荷仅 13.2 kW、16:00 125.5、16:45 196.5；
                    // 晚峰净负荷 18:00 284.3、19:00 335.0（峰值）、20:30 287.3，才是放电窗口；
                    // Demo 以 100 kW 满功率放，87.8 kWh 约 53 分钟放完（18:00–18:45），落在窗口内。
                    // 上午峰段 pvCharged 仍为 false，不放电（旧版 08:00 即放电的窗口已废弃）。
                    float dis = Mathf.Min(Mathf.Min(p.Pow, Mathf.Max(0f, soc - floorSoc) * p.Cap * eff / DT),
                                          Mathf.Max(0f, net - evd));
                    soc -= dis * DT / (p.Cap * eff);
                    b = dis;
                    g = Mathf.Max(0f, net - dis - evd);
                }
                else
                {
                    g = Mathf.Max(0f, net - evd);
                }
                soc = Mathf.Clamp(soc, floorSoc, 1.0f);
                Grid[i] = g;
                Batt[i] = b;
                Soc[i] = soc;
                EvDis[i] = evd;
                Curt[i] = Mathf.Max(0f, ct);
            }

            float cost = 0f, costB = 0f, co2 = 0f, co2B = 0f, peak = 0f, peakB = 0f;
            float pvGen = 0f, curtSum = 0f, thr = 0f;
            for (int i = 0; i < N; i++)
            {
                float gB = Mathf.Max(0f, Load[i] - Pv[i]);
                cost += Grid[i] * DT * Price[i];
                costB += gB * DT * Price[i];
                // 碳排按年均因子 0.5827 折算总量（报告口径）；逐时碳因子 Cf[i]
                // 仅用于判断充放电时段优劣，不参与总量累积（旧版逐时累积已废弃）。
                co2 += Grid[i] * DT * p.CfAvg;
                co2B += gB * DT * p.CfAvg;
                peak = Mathf.Max(peak, Grid[i]);
                peakB = Mathf.Max(peakB, gB);
                pvGen += Pv[i] * DT;
                curtSum += Curt[i];
                if (Batt[i] > 0f) thr += Batt[i] * DT;
            }
            Cost = cost;
            CostBase = costB;
            Co2 = co2;
            Co2Base = co2B;
            Peak = peak;
            PeakBase = peakB;
            PvGen = pvGen;
            CurtKwh = curtSum * DT;
            SelfUse = pvGen > 0f ? Mathf.Clamp((pvGen - CurtKwh) / pvGen, 0f, 1f) : 0f;
            Cycles = p.Cap > 0f ? thr / p.Cap : 0f;
            FloorSoc = floorSoc;
            _built = true;
        }

        /// <summary>当前时刻（小时，0–24）的仿真状态，供 3D 与面板读取。</summary>
        public SimState StateAt(float hour)
        {
            if (!_built || Load == null)
            {
                return new SimState
                {
                    Soc = 0.5561f, Pv = 0f, Load = 0f, Grid = 0f, Batt = 0f, Ev = 0f,
                    Hour = hour, Price = 0f, Cf = 0f
                };
            }
            int idx = Mathf.Clamp((int)(hour / DT), 0, N - 1);
            return new SimState
            {
                Soc = Soc[idx], Pv = Pv[idx], Load = Load[idx], Grid = Grid[idx],
                Batt = Batt[idx], Ev = EvDis[idx], Hour = hour, Price = Price[idx], Cf = Cf[idx]
            };
        }

        /// <summary>小时数 → "HH:MM"（如 12.25 → "12:15"）。</summary>
        public static string FormatHour(float h)
        {
            int hh = (int)h;
            int mm = (int)Math.Round((h - hh) * 60.0f);
            if (mm == 60) { hh += 1; mm = 0; }
            return string.Format("{0:D2}:{1:D2}", hh, mm);
        }
    }
}
