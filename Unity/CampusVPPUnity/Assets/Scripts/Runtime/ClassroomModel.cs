// ClassroomModel.cs
// 教室舒适模型（模型一）：Godot classroom_model.gd 的 Unity 移植（纯计算类，非 MonoBehaviour）。
// 教室 2 台 5 匹空调 · 一阶热惯性 · 三种策略同台对比。
// 参数来源 data/classroom.json + bill.json（江苏居民峰谷电价）：
//   铭牌单台制冷 12.15 kW / 输入 3.5 kW，每间 2 台；降温速率 3.1 ℃/h 为模型参数，
//   温度序列未实测、待校准。舒适带 24–28 ℃；作息 8–12、14–17.5 上课（情景设定）。
// 电价：峰 8:00–21:00 为 0.5583 元/kWh，谷 21:00–次日 8:00 为 0.3583 元/kWh，无平段。

using System.Collections.Generic;
using UnityEngine;

namespace CampusVPP
{
    public class ClassroomModel
    {
        // ---- 模型参数（classroom.json model / ac）----
        public float StepH = 0.0833333333f;   // 步长 5 分钟
        public float StartH = 6f;
        public float EndH = 19f;
        public float ThermalK = 0.14f;        // 一阶热惯性系数
        public float OccupancyGain = 0.55f;   // 人员得热
        public float SolarGain = 0.45f;       // 太阳得热
        public float CoolRateCPerH = 3.1f;    // 降温速率 ℃/h（模型参数）
        public int UnitsPerRoom = 2;          // 每间 2 台
        public float CoolInputKwEach = 3.5f;  // 单台制冷输入 3.5 kW
        public float CoolKwEach = 12.15f;     // 单台制冷 12.15 kW（铭牌，耗电计算用输入功率）

        // ---- 天气 / 电价输入（由主控制器按当前天气设置；默认晴天）----
        // weather.json 晴天：pv_factor 1.0、tout_delta 0、rise 6.0、set 19.0。
        public float ToutDelta = 0f;          // 室外峰值温度修正（多云 -1.5、阴 -3、雨 -4.5、暴雨 -5.5）
        public float PvFactor = 1f;           // 光伏系数，同时缩放太阳得热
        public float SunriseH = 6f;
        public float SunsetH = 19f;
        public float PricePeak = 0.5583f;     // 峰段电价 元/kWh
        public float PriceValley = 0.3583f;   // 谷段电价 元/kWh

        public const float ComfortLow = 24f;
        public const float ComfortHigh = 28f;

        // 最近一次 Simulate 的逐点序列（供教室面板画温度曲线用；Godot 返回的 temps/ac_on 同口径）。
        public float[] LastTemps { get; private set; }
        public int[] LastAcOn { get; private set; }

        public void SetWeather(float toutDelta, float pvFactor, float riseH, float setH)
        {
            ToutDelta = toutDelta;
            PvFactor = pvFactor;
            SunriseH = riseH;
            SunsetH = setH;
        }

        // 室外温度（classroom_model.tout）：日间正弦峰 35+tout_delta，夜间峰值-8.5。
        public float Tout(float h)
        {
            float peak = 35f + ToutDelta;
            if (h >= 6f && h <= 21f)
            {
                float s = Mathf.Sin(Mathf.PI * (h - 8.5f) / 13f);
                if (s < 0f) s *= 0.4f;
                return peak - 7f + 7f * s;
            }
            return peak - 8.5f;
        }

        // 人员占用率（classroom_model.occ）。
        public float Occ(float h)
        {
            if (h >= 8f && h < 12f) return 1f;
            if (h >= 12f && h < 14f) return 0.15f;
            if (h >= 14f && h < 17.5f) return 1f;
            if (h >= 7f && h < 8f) return 0.1f;
            return 0.05f;
        }

        // 日照形状（sim_engine.sun_shape）：日出-日落间正弦，否则 0。
        public float SunShape(float h)
        {
            if (h > SunriseH && h < SunsetH)
                return Mathf.Sin(Mathf.PI * (h - SunriseH) / (SunsetH - SunriseH));
            return 0f;
        }

        // 峰谷电价（sim_engine.price_at）：峰 8–21h，否则谷。
        public float PriceAt(float h)
        {
            return h >= 8f && h < 21f ? PricePeak : PriceValley;
        }

        public bool IsPeak(float h)
        {
            return h >= 8f && h < 21f;
        }

        // 三种策略（classroom_model.simulate 原样移植）：
        //   gate  上课时段开闸、设定 23℃ 过冷，午休断电；
        //   const 7.5–17.5h 恒温 26℃，不优化；
        //   opt   7–8h 预冷至 24.8℃，峰段放宽至 27.4℃、平段 26.2℃。
        //   （Godot 里 else 分支即 opt：非 gate/const 的 strategy 一律按 opt 算。）
        // 返回 Dictionary<string, float>：
        //   kwh         空调耗电 kWh；cost  电费 元；comfort_pct 上课时段舒适占比 %；
        //   discomfort  不舒适度（℃·h 累计）；temp_min/max/mean/end 温度统计；
        //   temp_12h    12:00 温度；temp_17h 17:00 温度；temp_start 起始温度。
        // 逐点温度 / 空调开关序列见 LastTemps / LastAcOn。
        public Dictionary<string, float> Simulate(string strategy)
        {
            float dt = StepH;
            float startH = StartH;
            int steps = Mathf.RoundToInt((EndH - startH) / dt);
            float t = Tout(startH) - 1f;
            bool on = false;
            var temps = new List<float>();
            var acOn = new List<int>();
            float kwh = 0f, cost = 0f;
            int classSteps = 0, comfortSteps = 0;
            float discomfort = 0f;
            float elecKw = UnitsPerRoom * CoolInputKwEach; // 2 台 x 3.5 = 7.0 kW
            float tempMin = float.MaxValue, tempMax = float.MinValue, tempSum = 0f;

            for (int s = 0; s <= steps; s++)
            {
                float h = startH + s * dt;
                temps.Add(t);
                acOn.Add(on ? 1 : 0);
                tempMin = Mathf.Min(tempMin, t);
                tempMax = Mathf.Max(tempMax, t);
                tempSum += t;
                if (s == steps) break;

                bool inClass = (h >= 8f && h < 12f) || (h >= 14f && h < 17.5f);
                bool allowed = false;
                float set = 26f;
                if (strategy == "gate")
                {
                    allowed = inClass;
                    set = 23f;
                }
                else if (strategy == "const")
                {
                    allowed = h >= 7.5f && h < 17.5f;
                    set = 26f;
                }
                else // "opt"（及 Godot 原样的其他 strategy 值）
                {
                    if (h >= 7f && h < 8f)
                    {
                        allowed = true;
                        set = 24.8f;
                    }
                    else if (h >= 8f && h < 17.5f)
                    {
                        allowed = true;
                        set = IsPeak(h) ? 27.4f : 26.2f;
                    }
                }

                if (!allowed)
                {
                    on = false;
                }
                else
                {
                    if (!on && t > set + 0.35f) on = true;
                    if (on && t < set - 0.35f) on = false;
                }

                float daylight = SunShape(h);
                t += (ThermalK * (Tout(h) - t) + OccupancyGain * Occ(h)
                    + SolarGain * daylight * PvFactor
                    - (on ? CoolRateCPerH : 0f)) * dt;

                if (on)
                {
                    float e = elecKw * dt;
                    kwh += e;
                    cost += e * PriceAt(h);
                }
                if (inClass)
                {
                    classSteps++;
                    if (t >= ComfortLow && t <= ComfortHigh) comfortSteps++;
                    discomfort += Mathf.Max(0f, Mathf.Max(ComfortLow - t, t - ComfortHigh)) * dt;
                }
            }

            LastTemps = temps.ToArray();
            LastAcOn = acOn.ToArray();
            return new Dictionary<string, float>
            {
                { "kwh", kwh },
                { "cost", cost },
                { "comfort_pct", classSteps > 0 ? 100f * comfortSteps / classSteps : 0f },
                { "discomfort", discomfort },
                { "temp_min", tempMin },
                { "temp_max", tempMax },
                { "temp_mean", temps.Count > 0 ? tempSum / temps.Count : 0f },
                { "temp_start", temps.Count > 0 ? temps[0] : 0f },
                { "temp_end", temps.Count > 0 ? temps[temps.Count - 1] : 0f },
                { "temp_12h", At(StartH, StepH, temps, 12f) },
                { "temp_17h", At(StartH, StepH, temps, 17f) },
            };
        }

        // Godot ClassroomModel.at：取指定时刻的温度（最近步索引）。
        public float At(float startH, float stepH, List<float> temps, float h)
        {
            int idx = Mathf.Clamp(Mathf.RoundToInt((h - startH) / stepH), 0, temps.Count - 1);
            return temps[idx];
        }

        public float TempAt(float h)
        {
            if (LastTemps == null || LastTemps.Length == 0) return 0f;
            int idx = Mathf.Clamp(Mathf.RoundToInt((h - StartH) / StepH), 0, LastTemps.Length - 1);
            return LastTemps[idx];
        }

        public bool AcOnAt(float h)
        {
            if (LastAcOn == null || LastAcOn.Length == 0) return false;
            int idx = Mathf.Clamp(Mathf.RoundToInt((h - StartH) / StepH), 0, LastAcOn.Length - 1);
            return LastAcOn[idx] == 1;
        }
    }
}
